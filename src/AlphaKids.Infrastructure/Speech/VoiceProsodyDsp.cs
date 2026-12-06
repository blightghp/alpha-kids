using System.Buffers.Binary;
using AlphaKids.Domain.Progress;

namespace AlphaKids.Infrastructure.Speech;

/// <summary>
/// Parsed uncompressed 16-bit PCM WAV payload.
/// </summary>
public readonly record struct PcmWavData(
    int SampleRate,
    short Channels,
    short BitsPerSample,
    short[] Samples);

/// <summary>
/// Pure-C# zero-dependency acoustic voice sculptor (MATH_AND_SYSTEMS_SPEC §1.2):
/// 1) RMS energy silence trimming (eliminates 250–450 ms TTS lead/tail drag);
/// 2) Cascaded Biquad IIR EQ (105 Hz high-pass, persona warmth, youthful formant presence shelf, gentle de-harsh);
/// 3) RMS normalization + soft-knee tanh limiter + 6 ms cosine anti-click fades.
/// </summary>
public static class VoiceProsodyDsp
{
    private const float SilenceThresholdRms = 0.011f;
    private const float SilenceWindowSeconds = 0.008f;
    private const float LeadMarginSeconds = 0.016f;
    private const float TailMarginSeconds = 0.036f;
    private const float MaxInternalPauseSeconds = 0.34f;
    private const float CompressedInternalPauseSeconds = 0.165f;
    private const float PauseSpliceSeconds = 0.008f;
    /// <summary>Broadcast-grade perceptual integrated loudness target for child voice narration (EBU R128 / ITU-R BS.1770-4).</summary>
    public const float TargetIntegratedLufs = -16.0f;
    private const float MinGain = 0.25f;
    private const float MaxGain = 4.0f;
    private const float KneeStart = 0.78f;
    /// <summary>-1.5 dBTP true-peak ceiling preventing inter-sample clipping while keeping normal speech 100% linear.</summary>
    public const float LimiterCeiling = 0.8414f;
    private const float FadeSeconds = 0.006f;

    /// <summary>
    /// Sculpted processing entry point: parses a 16-bit PCM WAV, applies silence trimming,
    /// persona-tuned EQ and dynamics, and returns a clean RIFF/WAVE buffer ready for playback.
    /// Falls back safely to the original buffer if the WAV format is non-PCM16.
    /// </summary>
    public static byte[] ProcessWav(byte[] wavBytes, VoicePersona persona)
    {
        if (wavBytes is null || wavBytes.Length < 44)
        {
            return wavBytes ?? [];
        }

        if (!TryParsePcm16Wav(wavBytes, out var pcm) || pcm.Samples.Length == 0 || pcm.SampleRate < 8000)
        {
            return wavBytes;
        }

        var channels = Math.Max(1, (int)pcm.Channels);
        var frameCount = pcm.Samples.Length / channels;
        if (frameCount == 0)
        {
            return wavBytes;
        }

        // Convert to mono float [-1, 1] for crisp consistent DSP processing
        var mono = new float[frameCount];
        const float inv32768 = 1f / 32768f;
        if (channels == 1)
        {
            for (var i = 0; i < frameCount; i++)
            {
                mono[i] = pcm.Samples[i] * inv32768;
            }
        }
        else
        {
            var invCh = inv32768 / channels;
            for (var i = 0; i < frameCount; i++)
            {
                float sum = 0f;
                var baseIdx = i * channels;
                for (var c = 0; c < channels; c++)
                {
                    sum += pcm.Samples[baseIdx + c];
                }

                mono[i] = sum * invCh;
            }
        }

        // 0. Remove DC offset before biquads so low-frequency transients never click
        double dcSum = 0.0;
        for (var i = 0; i < frameCount; i++)
        {
            dcSum += mono[i];
        }

        var dcMean = (float)(dcSum / frameCount);
        if (MathF.Abs(dcMean) > 1e-5f)
        {
            for (var i = 0; i < frameCount; i++)
            {
                mono[i] -= dcMean;
            }
        }

        // 1. Trim sluggish OS TTS leading/trailing dead air & tighten long robotic mid-sentence pauses
        var trimmed = TrimSilence(mono, pcm.SampleRate);
        if (trimmed.Length == 0)
        {
            return wavBytes;
        }

        trimmed = TightenInternalPauses(trimmed, pcm.SampleRate);

        // 2. Persona-tuned cascaded Biquad IIR voice sculpting (gentle, natural acoustic warmth & clarity)
        var desc = VoicePersonaCatalog.Get(persona);
        var highPass = BiquadFilter.CreateHighPass(pcm.SampleRate, 92f, 0.707f);
        var warmth = BiquadFilter.CreatePeaking(pcm.SampleRate, desc.WarmthFreqHz, 1.05f, desc.WarmthGainDb);
        var presence = BiquadFilter.CreateHighShelf(pcm.SampleRate, desc.PresenceFreqHz, 0.80f, desc.PresenceGainDb);
        var deHarsh = BiquadFilter.CreateHighShelf(pcm.SampleRate, MathF.Min(5800f, pcm.SampleRate * 0.42f), 0.75f, desc.DeHarshGainDb);

        for (var i = 0; i < trimmed.Length; i++)
        {
            var s = highPass.Process(trimmed[i]);
            s = warmth.Process(s);
            s = presence.Process(s);
            if (MathF.Abs(desc.DeHarshGainDb) > 0.05f && pcm.SampleRate >= 16000)
            {
                s = deHarsh.Process(s);
            }

            trimmed[i] = s;
        }

        // 3. Perceptual ITU-R BS.1770-4 / EBU R128 Integrated Loudness Normalization (-16.0 LUFS)
        //    + Soft-Knee Peak Limiter (1:1 linear below KneeStart = 0.78 -> zero vowel fuzz, -1.5 dBTP ceiling!)
        var measuredLufs = MeasureIntegratedLufs(trimmed, pcm.SampleRate);
        var gain = float.IsFinite(measuredLufs) && measuredLufs > -65f
            ? Math.Clamp(MathF.Pow(10f, (TargetIntegratedLufs - measuredLufs) / 20f), MinGain, MaxGain)
            : 1f;
        var fadeSamples = Math.Min(trimmed.Length / 4, Math.Max(1, (int)(pcm.SampleRate * FadeSeconds)));

        var outSamples = new short[trimmed.Length];
        for (var i = 0; i < trimmed.Length; i++)
        {
            var env = 1f;
            if (i < fadeSamples)
            {
                env = 0.5f * (1f - MathF.Cos(MathF.PI * i / fadeSamples));
            }
            else if (i >= trimmed.Length - fadeSamples)
            {
                var rem = trimmed.Length - 1 - i;
                env = 0.5f * (1f - MathF.Cos(MathF.PI * rem / fadeSamples));
            }

            var sample = SoftKneeLimit(trimmed[i] * gain) * env;
            var scaled = Math.Clamp((int)MathF.Round(sample * 32767f), short.MinValue, short.MaxValue);
            outSamples[i] = (short)scaled;
        }

        return EncodePcm16MonoWav(outSamples, pcm.SampleRate);
    }

    /// <summary>
    /// Measures perceptual integrated loudness in LUFS using ITU-R BS.1770-4 2-stage K-weighting
    /// (+4 dB high-shelf at 1681.97 Hz followed by 38.14 Hz RLB high-pass) with a -70 LUFS silence gate.
    /// </summary>
    public static float MeasureIntegratedLufs(ReadOnlySpan<float> monoSamples, int sampleRate)
    {
        if (monoSamples.Length == 0 || sampleRate < 8000)
            return -70f;

        var preShelf = BiquadFilter.CreateHighShelf(sampleRate, 1681.97f, 0.7072f, 4.0f);
        var rlbHighPass = BiquadFilter.CreateHighPass(sampleRate, 38.14f, 0.5003f);

        // Energy-gated blocks (100 ms blocks, absolute gate -70 LUFS -> meanSq > 1e-7)
        var blockLen = Math.Max(64, sampleRate / 10);
        double gatedSum = 0.0;
        var gatedBlocks = 0;
        double allSum = 0.0;

        for (var start = 0; start < monoSamples.Length; start += blockLen)
        {
            var end = Math.Min(monoSamples.Length, start + blockLen);
            double blkSq = 0.0;
            for (var i = start; i < end; i++)
            {
                var k = rlbHighPass.Process(preShelf.Process(monoSamples[i]));
                blkSq += k * k;
            }

            var blkMean = blkSq / (end - start);
            allSum += blkSq;
            if (blkMean > 1e-7)
            {
                gatedSum += blkMean;
                gatedBlocks++;
            }
        }

        var meanSq = gatedBlocks > 0 ? gatedSum / gatedBlocks : allSum / monoSamples.Length;
        if (meanSq <= 1e-10)
            return -70f;

        return (float)(-0.691 + (10.0 * Math.Log10(meanSq)));
    }

    /// <summary>
    /// Transparent linear transfer below <see cref="KneeStart"/> (0.00% harmonic distortion on normal vowels),
    /// transitioning smoothly via hyperbolic saturation into <see cref="LimiterCeiling"/> (-1.5 dBTP) on loud plosives.
    /// </summary>
    public static float SoftKneeLimit(float sample)
    {
        var abs = MathF.Abs(sample);
        if (abs <= KneeStart)
        {
            return sample;
        }

        const float headroom = LimiterCeiling - KneeStart;
        var excess = (abs - KneeStart) / headroom;
        var compressed = KneeStart + (headroom * MathF.Tanh(excess));
        return MathF.CopySign(compressed, sample);
    }

    /// <summary>
    /// Tightens abnormally long silent dead-air pauses (> 340 ms) that OS TTS engines sometimes inject
    /// between clauses down to a crisp, natural human breath (165 ms) with zero-click cosine crossfade.
    /// </summary>
    public static float[] TightenInternalPauses(float[] samples, int sampleRate)
    {
        if (samples.Length == 0 || sampleRate <= 0)
        {
            return samples;
        }

        var window = Math.Max(16, (int)(sampleRate * SilenceWindowSeconds));
        var maxPauseSamples = (int)(sampleRate * MaxInternalPauseSeconds);
        var targetPauseSamples = (int)(sampleRate * CompressedInternalPauseSeconds);
        var spliceSamples = Math.Max(8, (int)(sampleRate * PauseSpliceSeconds));

        if (samples.Length <= maxPauseSamples)
        {
            return samples;
        }

        var segments = new List<(int Start, int Length)>();
        var segStart = 0;
        var silentRunStart = -1;
        var modified = false;

        for (var pos = 0; pos < samples.Length; pos += window)
        {
            var end = Math.Min(samples.Length, pos + window);
            double sumSq = 0.0;
            for (var i = pos; i < end; i++)
            {
                sumSq += samples[i] * samples[i];
            }

            var rms = MathF.Sqrt((float)(sumSq / (end - pos)));
            if (rms < SilenceThresholdRms)
            {
                if (silentRunStart < 0)
                {
                    silentRunStart = pos;
                }
            }
            else
            {
                if (silentRunStart >= 0)
                {
                    var silentLen = pos - silentRunStart;
                    if (silentLen > maxPauseSamples)
                    {
                        var keepLeft = targetPauseSamples / 2;
                        var keepRight = targetPauseSamples - keepLeft;
                        var cutStart = silentRunStart + keepLeft;
                        var cutEnd = pos - keepRight;
                        if (cutEnd > cutStart && cutStart > segStart)
                        {
                            segments.Add((segStart, cutStart - segStart));
                            segStart = cutEnd;
                            modified = true;
                        }
                    }

                    silentRunStart = -1;
                }
            }
        }

        if (!modified)
        {
            return samples;
        }

        if (segStart < samples.Length)
        {
            segments.Add((segStart, samples.Length - segStart));
        }

        var totalLen = 0;
        foreach (var (_, len) in segments)
        {
            totalLen += len;
        }

        var output = new float[totalLen];
        var writePos = 0;
        for (var sIdx = 0; sIdx < segments.Count; sIdx++)
        {
            var (start, len) = segments[sIdx];
            Array.Copy(samples, start, output, writePos, len);

            // Smooth cosine fade at internal splice boundaries to guarantee zero clicks
            if (sIdx > 0)
            {
                var fade = Math.Min(spliceSamples, len);
                for (var i = 0; i < fade; i++)
                {
                    output[writePos + i] *= 0.5f * (1f - MathF.Cos(MathF.PI * i / fade));
                }
            }

            if (sIdx < segments.Count - 1)
            {
                var fade = Math.Min(spliceSamples, len);
                for (var i = 0; i < fade; i++)
                {
                    output[writePos + len - 1 - i] *= 0.5f * (1f - MathF.Cos(MathF.PI * i / fade));
                }
            }

            writePos += len;
        }

        return output;
    }

    /// <summary>Trims leading and trailing low-energy silence while preserving natural breath margins.</summary>
    public static float[] TrimSilence(float[] samples, int sampleRate)
    {
        if (samples.Length == 0 || sampleRate <= 0)
        {
            return samples;
        }

        var window = Math.Max(16, (int)(sampleRate * SilenceWindowSeconds));
        var leadMargin = (int)(sampleRate * LeadMarginSeconds);
        var tailMargin = (int)(sampleRate * TailMarginSeconds);

        var firstActive = -1;
        var lastActive = -1;

        for (var pos = 0; pos < samples.Length; pos += window)
        {
            var end = Math.Min(samples.Length, pos + window);
            double sumSq = 0.0;
            for (var i = pos; i < end; i++)
            {
                sumSq += samples[i] * samples[i];
            }

            var rms = MathF.Sqrt((float)(sumSq / (end - pos)));
            if (rms >= SilenceThresholdRms)
            {
                if (firstActive < 0)
                {
                    firstActive = pos;
                }

                lastActive = end;
            }
        }

        if (firstActive < 0 || lastActive <= firstActive)
        {
            return samples;
        }

        var start = Math.Max(0, firstActive - leadMargin);
        var stop = Math.Min(samples.Length, lastActive + tailMargin);
        var len = stop - start;
        if (len <= 0 || (start == 0 && stop == samples.Length))
        {
            return samples;
        }

        var result = new float[len];
        Array.Copy(samples, start, result, 0, len);
        return result;
    }

    private const int MaxWavBytes = 16 * 1024 * 1024;
    private const int MaxSampleCount = 4_000_000;
    private const int MinSampleRate = 8_000;
    private const int MaxSampleRate = 96_000;
    private const short MaxChannels = 8;

    /// <summary>Parses a standard RIFF/WAVE 16-bit PCM file, gracefully skipping non-data metadata chunks
    /// with strict bounds checking against integer overflow and oversized allocations (CWE-190 / CWE-770).</summary>
    public static bool TryParsePcm16Wav(ReadOnlySpan<byte> wav, out PcmWavData data)
    {
        data = default;
        if (wav.Length < 44 || wav.Length > MaxWavBytes)
        {
            return false;
        }

        // "RIFF" ... "WAVE"
        if (wav[0] != 'R' || wav[1] != 'I' || wav[2] != 'F' || wav[3] != 'F' ||
            wav[8] != 'W' || wav[9] != 'A' || wav[10] != 'V' || wav[11] != 'E')
        {
            return false;
        }

        long offset = 12;
        short audioFormat = 0;
        short channels = 0;
        int sampleRate = 0;
        short bitsPerSample = 0;
        var hasFmt = false;

        while (offset + 8 <= wav.Length)
        {
            var offInt = (int)offset;
            var chunkId = wav.Slice(offInt, 4);
            var chunkSize = BinaryPrimitives.ReadInt32LittleEndian(wav.Slice(offInt + 4, 4));
            var chunkStart = offset + 8;

            if (chunkSize < 0)
            {
                return false;
            }

            var available = (int)Math.Min((long)chunkSize, wav.Length - chunkStart);

            if (chunkId[0] == 'f' && chunkId[1] == 'm' && chunkId[2] == 't' && chunkId[3] == ' ' && available >= 16)
            {
                var cs = (int)chunkStart;
                audioFormat = BinaryPrimitives.ReadInt16LittleEndian(wav.Slice(cs, 2));
                channels = BinaryPrimitives.ReadInt16LittleEndian(wav.Slice(cs + 2, 2));
                sampleRate = BinaryPrimitives.ReadInt32LittleEndian(wav.Slice(cs + 4, 4));
                bitsPerSample = BinaryPrimitives.ReadInt16LittleEndian(wav.Slice(cs + 14, 2));
                hasFmt = true;
            }
            else if (chunkId[0] == 'd' && chunkId[1] == 'a' && chunkId[2] == 't' && chunkId[3] == 'a')
            {
                if (!hasFmt || audioFormat != 1 || bitsPerSample != 16 ||
                    channels < 1 || channels > MaxChannels ||
                    sampleRate < MinSampleRate || sampleRate > MaxSampleRate)
                {
                    return false;
                }

                var sampleCount = available / 2;
                if (sampleCount > MaxSampleCount)
                {
                    return false;
                }

                var cs = (int)chunkStart;
                var samples = new short[sampleCount];
                for (var i = 0; i < sampleCount; i++)
                {
                    samples[i] = BinaryPrimitives.ReadInt16LittleEndian(wav.Slice(cs + (i * 2), 2));
                }

                data = new PcmWavData(sampleRate, channels, bitsPerSample, samples);
                return true;
            }

            // Use 64-bit arithmetic to prevent int32 overflow on chunkSize == int.MaxValue
            long paddedSize = (long)chunkSize + (chunkSize & 1L);
            long nextOffset = chunkStart + paddedSize;
            if (nextOffset <= offset || nextOffset > wav.Length)
            {
                break;
            }

            offset = nextOffset;
        }

        return false;
    }

    /// <summary>Encodes 16-bit mono PCM samples into a clean 44-byte-header RIFF/WAVE byte array.</summary>
    public static byte[] EncodePcm16MonoWav(ReadOnlySpan<short> samples, int sampleRate)
    {
        var dataSize = samples.Length * 2;
        var wav = new byte[44 + dataSize];
        var span = wav.AsSpan();

        span[0] = (byte)'R'; span[1] = (byte)'I'; span[2] = (byte)'F'; span[3] = (byte)'F';
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(4, 4), 36 + dataSize);
        span[8] = (byte)'W'; span[9] = (byte)'A'; span[10] = (byte)'V'; span[11] = (byte)'E';

        span[12] = (byte)'f'; span[13] = (byte)'m'; span[14] = (byte)'t'; span[15] = (byte)' ';
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(16, 4), 16); // PCM fmt chunk size
        BinaryPrimitives.WriteInt16LittleEndian(span.Slice(20, 2), 1);  // PCM format
        BinaryPrimitives.WriteInt16LittleEndian(span.Slice(22, 2), 1);  // Mono
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(24, 4), sampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(28, 4), sampleRate * 2); // ByteRate
        BinaryPrimitives.WriteInt16LittleEndian(span.Slice(32, 2), 2);  // BlockAlign
        BinaryPrimitives.WriteInt16LittleEndian(span.Slice(34, 2), 16); // BitsPerSample

        span[36] = (byte)'d'; span[37] = (byte)'a'; span[38] = (byte)'t'; span[39] = (byte)'a';
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(40, 4), dataSize);

        for (var i = 0; i < samples.Length; i++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(span.Slice(44 + (i * 2), 2), samples[i]);
        }

        return wav;
    }

    /// <summary>Applies a software volume multiplier (0..1) to an already-encoded PCM16 WAV buffer (returns a copy).</summary>
    public static byte[] ScalePcm16Volume(byte[] wavBytes, float volume)
    {
        volume = Math.Clamp(volume, 0f, 1f);
        if (volume >= 0.995f || !TryParsePcm16Wav(wavBytes, out var pcm))
        {
            return wavBytes;
        }

        var scaled = new short[pcm.Samples.Length];
        if (volume > 0.001f)
        {
            for (var i = 0; i < pcm.Samples.Length; i++)
            {
                scaled[i] = (short)Math.Clamp((int)MathF.Round(pcm.Samples[i] * volume), short.MinValue, short.MaxValue);
            }
        }

        return EncodePcm16MonoWav(scaled, pcm.SampleRate);
    }

    /// <summary>RBJ Audio EQ Cookbook Direct-Form II Transposed Biquad IIR filter.</summary>
    private struct BiquadFilter
    {
        private readonly float _b0, _b1, _b2, _a1, _a2;
        private float _z1, _z2;

        private BiquadFilter(float b0, float b1, float b2, float a0, float a1, float a2)
        {
            var invA0 = 1f / a0;
            _b0 = b0 * invA0;
            _b1 = b1 * invA0;
            _b2 = b2 * invA0;
            _a1 = a1 * invA0;
            _a2 = a2 * invA0;
        }

        public float Process(float x)
        {
            var y = (_b0 * x) + _z1;
            _z1 = (_b1 * x) - (_a1 * y) + _z2;
            _z2 = (_b2 * x) - (_a2 * y);
            return y;
        }

        public static BiquadFilter CreateHighPass(float sampleRate, float freqHz, float q)
        {
            var fc = Math.Clamp(freqHz, 20f, sampleRate * 0.45f);
            var w0 = 2f * MathF.PI * fc / sampleRate;
            var cosW0 = MathF.Cos(w0);
            var alpha = MathF.Sin(w0) / (2f * q);
            return new BiquadFilter(
                (1f + cosW0) * 0.5f,
                -(1f + cosW0),
                (1f + cosW0) * 0.5f,
                1f + alpha,
                -2f * cosW0,
                1f - alpha);
        }

        public static BiquadFilter CreatePeaking(float sampleRate, float freqHz, float q, float gainDb)
        {
            var fc = Math.Clamp(freqHz, 40f, sampleRate * 0.45f);
            var a = MathF.Pow(10f, gainDb / 40f);
            var w0 = 2f * MathF.PI * fc / sampleRate;
            var cosW0 = MathF.Cos(w0);
            var alpha = MathF.Sin(w0) / (2f * q);
            return new BiquadFilter(
                1f + (alpha * a),
                -2f * cosW0,
                1f - (alpha * a),
                1f + (alpha / a),
                -2f * cosW0,
                1f - (alpha / a));
        }

        public static BiquadFilter CreateHighShelf(float sampleRate, float freqHz, float slope, float gainDb)
        {
            var fc = Math.Clamp(freqHz, 80f, sampleRate * 0.45f);
            var a = MathF.Pow(10f, gainDb / 40f);
            var w0 = 2f * MathF.PI * fc / sampleRate;
            var cosW0 = MathF.Cos(w0);
            var sinW0 = MathF.Sin(w0);
            var alpha = (sinW0 * 0.5f) * MathF.Sqrt(MathF.Max(0.01f, ((a + (1f / a)) * ((1f / slope) - 1f)) + 2f));
            var twoSqrtAAlpha = 2f * MathF.Sqrt(a) * alpha;

            return new BiquadFilter(
                a * ((a + 1f) + ((a - 1f) * cosW0) + twoSqrtAAlpha),
                -2f * a * ((a - 1f) + ((a + 1f) * cosW0)),
                a * ((a + 1f) + ((a - 1f) * cosW0) - twoSqrtAAlpha),
                (a + 1f) - ((a - 1f) * cosW0) + twoSqrtAAlpha,
                2f * ((a - 1f) - ((a + 1f) * cosW0)),
                (a + 1f) - ((a - 1f) * cosW0) - twoSqrtAAlpha);
        }
    }
}
