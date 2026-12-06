using System.Buffers.Binary;
using System.Security.Cryptography;
using AlphaKids.AI;
using AlphaKids.Application.Abstractions;
using AlphaKids.Domain.Adaptive;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Worlds;
using AlphaKids.Infrastructure.Audio;
using AlphaKids.Infrastructure.Speech;

namespace AlphaKids.Infrastructure.Tests;

/// <summary>
/// Stage 7 (v2.1.0) Infrastructure verification covering:
/// 1. pt-BR phonics SSML normalization &amp; clean closed-caption subtitles,
/// 2. Natural zero-harmonic-distortion VoiceProsodyDsp + internal pause tightening,
/// 3. Synchronized subtitle capture in WindowsSpeechService &amp; SilentSpeechService (even when muted),
/// 4. All 5 atmospheric Brazilian popular music themes (Bossa Nova, MPB Amazônica, Baião, Samba-Canção, Rock Nacional Acústico),
/// 5. Offline Gemma pedagogy &amp; manifest Latin-1 glyph / pt-BR grammar safety.
/// </summary>
public sealed class Stage7SpeechMusicAndSubtitlesTests
{
    [Fact]
    public void SsmlProsodyBuilder_NormalizesPtBrPhonicsAndPreservesCleanSubtitles()
    {
        // Vowels & consonant cues spoken accurately in pt-BR (never "i de elefante" or "u de ovo")
        Assert.Equal("é, de elefante", SsmlProsodyBuilder.PreprocessForSpeech("E de elefante"));
        Assert.Equal("ó, de ovo", SsmlProsodyBuilder.PreprocessForSpeech("O de ovo"));
        Assert.Equal("á, de abacaxi", SsmlProsodyBuilder.PreprocessForSpeech("A de abacaxi"));
        Assert.Equal("bê, de bola", SsmlProsodyBuilder.PreprocessForSpeech("B de bola"));
        Assert.Equal("cê agá e éle agá", SsmlProsodyBuilder.PreprocessForSpeech("CH e LH"));
        Assert.Contains("éle gê pê dê", SsmlProsodyBuilder.PreprocessForSpeech("LGPD"), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("bê, dê", SsmlProsodyBuilder.PreprocessForSpeech("Atenção ao B/D"), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("_", SsmlProsodyBuilder.PreprocessForSpeech("BA ___ NA"));

        // Display subtitle preserves natural readable pt-BR text and strips control chars (CWE-91)
        Assert.Equal("E de elefante", SsmlProsodyBuilder.BuildDisplaySubtitle("  E\u0001 de   elefante\n"));
        Assert.Equal("Olá, bem-vindo ao Alpha Kids!", SsmlProsodyBuilder.BuildDisplaySubtitle("Olá,   bem-vindo\t ao Alpha Kids!"));
    }

    [Fact]
    public void VoiceProsodyDsp_TightensLongInternalPausesAndPreservesLinearBodyWithoutClipping()
    {
        const int sr = 16000;
        const int wordSamples = 4000;   // 250 ms voiced chunk
        const int deadPause = 11200;    // 700 ms artificial mid-sentence TTS stall
        var samples = new short[(wordSamples * 2) + deadPause];

        for (var i = 0; i < wordSamples; i++)
        {
            var t = (float)i / sr;
            var s = (short)(MathF.Sin(2f * MathF.PI * 320f * t) * 7000f);
            samples[i] = s;
            samples[wordSamples + deadPause + i] = s;
        }

        var wav = VoiceProsodyDsp.EncodePcm16MonoWav(samples, sr);
        var processed = VoiceProsodyDsp.ProcessWav(wav, VoicePersona.LalaJovem);

        Assert.True(VoiceProsodyDsp.TryParsePcm16Wav(processed, out var outPcm));
        Assert.Equal(sr, outPcm.SampleRate);
        // Long 700 ms mid-sentence dead gap must be tightened significantly (< 16000 samples total)
        Assert.True(outPcm.Samples.Length < samples.Length - 4000,
            $"Expected internal 700 ms pause to be tightened (in={samples.Length}, out={outPcm.Samples.Length})");

        // Zero clipping across all samples
        var maxAbs = outPcm.Samples.Max(s => Math.Abs((int)s));
        Assert.True(maxAbs < 32600, $"Expected clean soft-knee ceiling without clipping, peak={maxAbs}");

        // Soft-knee limiter transparency: exact linear identity below 0.78f, bounded <= 0.92f on spikes
        Assert.Equal(0.50f, VoiceProsodyDsp.SoftKneeLimit(0.50f), 5);
        Assert.Equal(-0.75f, VoiceProsodyDsp.SoftKneeLimit(-0.75f), 5);
        Assert.InRange(VoiceProsodyDsp.SoftKneeLimit(3.5f), 0.78f, 0.921f);
        Assert.InRange(VoiceProsodyDsp.SoftKneeLimit(-3.5f), -0.921f, -0.78f);
    }

    [Fact]
    public void SpeechServices_UpdateSynchronizedSubtitlesEvenWhenMutedAndClearOnStop()
    {
        // 1. SilentSpeechService (headless/accessibility fallback)
        using var silent = new SilentSpeechService();
        Assert.Null(silent.CurrentSubtitle);
        var seq0 = silent.SubtitleSequence;
        silent.Enabled = false;
        silent.Speak("Olá! Bem-vindo ao Alpha Kids!");
        Assert.Equal("Olá! Bem-vindo ao Alpha Kids!", silent.CurrentSubtitle);
        Assert.Equal(seq0 + 1, silent.SubtitleSequence);
        silent.Stop();
        Assert.Null(silent.CurrentSubtitle);

        // 2. WindowsSpeechService with mock backend: records subtitle even when narration muted!
        using var fake = new StubBackend();
        using var win = new WindowsSpeechService(fake);
        win.Volume = 0f;
        win.Enabled = false;
        var wSeq0 = win.SubtitleSequence;
        win.Speak("Toque na letra B!", interrupt: true);
        Assert.Equal("Toque na letra B!", win.CurrentSubtitle);
        Assert.Equal(wSeq0 + 1, win.SubtitleSequence);
        Assert.Equal(0, fake.Calls); // did not synthesize audio while muted

        win.Stop();
        Assert.Null(win.CurrentSubtitle);
    }

    [Fact]
    public void BrazilianMusicComposer_SynthesizesFiveDistinctClipFreeAtmosphericBrazilianThemes()
    {
        var themes = Enum.GetValues<WorldTheme>();
        Assert.Equal(5, themes.Length);

        var hashes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var theme in themes)
        {
            var style = BrazilianMusicComposer.GetThemeStyleName(theme);
            Assert.False(string.IsNullOrWhiteSpace(style));

            var wav = BrazilianMusicComposer.ComposeThemeWav(theme);
            Assert.True(wav.Length > 400_000, $"Theme {theme} WAV unexpectedly tiny ({wav.Length} bytes)");
            Assert.True(wav.Length < 1_050_000, $"Theme {theme} must stay < 1.05 MB for strict 8 GB RAM Single-Biome residency ({wav.Length} bytes)");

            // Verify RIFF / WAVE / 22,050 Hz mono PCM16 header
            Assert.Equal((byte)'R', wav[0]);
            Assert.Equal((byte)'I', wav[1]);
            Assert.Equal((byte)'F', wav[2]);
            Assert.Equal((byte)'F', wav[3]);
            Assert.Equal(1, BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(20, 2))); // PCM
            Assert.Equal(1, BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(22, 2))); // Mono
            Assert.Equal(BrazilianMusicComposer.MusicSampleRate, BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(24, 4)));
            Assert.Equal(16, BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(34, 2)));

            // Verify balanced RMS loudness & zero harsh digital clipping
            var sampleCount = (wav.Length - 44) / 2;
            double sumSq = 0;
            int maxAbs = 0;
            for (var i = 0; i < sampleCount; i++)
            {
                var s = BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(44 + (i * 2), 2));
                var abs = Math.Abs((int)s);
                if (abs > maxAbs) maxAbs = abs;
                var f = s / 32768.0;
                sumSq += f * f;
            }

            var rms = Math.Sqrt(sumSq / sampleCount);
            Assert.InRange(rms, 0.08, 0.24);
            Assert.True(maxAbs < 32200, $"Theme {theme} clipped (maxAbs={maxAbs})");

            var hash = Convert.ToHexString(SHA256.HashData(wav));
            Assert.True(hashes.Add(hash), $"Theme {theme} produced duplicate audio hash!");
        }
    }

    [Fact]
    public void GemmaLocalPedagogyAndManifest_UseCleanPtBrAndLatin1Glyphs()
    {
        Assert.DoesNotContain('≥', GemmaModelManifest.Gemma3_1B.DisplayName);
        Assert.Contains(">= 12 GB RAM", GemmaModelManifest.Gemma3_1B.DisplayName);

        using var svc = new GemmaLocalPedagogyService();
        var numericHint = svc.BuildTutorMicroFeedback(new TutorFeedbackRequest(
            ChildName: "Sofia",
            TargetWord: "3",
            ChosenWrongText: "2",
            ErrorPattern: null,
            CognitiveState: CognitiveState.IdealFlow,
            Action: TutorAction.PointWithIkHint,
            Difficulty: 1));
        Assert.True(numericHint.PassedSafetyGate);
        Assert.DoesNotContain("Começa com 3", numericHint.Text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(" pra ", numericHint.Text, StringComparison.OrdinalIgnoreCase);

        var mirrorTip = svc.BuildTutorMicroFeedback(new TutorFeedbackRequest(
            ChildName: "Lucas",
            TargetWord: "BOLA",
            ChosenWrongText: "DOLA",
            ErrorPattern: "espelhamento b/d",
            CognitiveState: CognitiveState.IdealFlow,
            Action: TutorAction.SlowDownAndFocus,
            Difficulty: 2));
        Assert.DoesNotContain(" pra ", mirrorTip.Text, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class StubBackend : IVoiceSynthesizerBackend
    {
        private int _calls;
        public int Calls => Volatile.Read(ref _calls);
        public bool IsAvailable => true;
        public string BackendName => "Stub";
        public string GetVoiceDisplayName(VoicePersona persona) => VoicePersonaCatalog.Get(persona).DisplayName;

        public SynthesizedWav? Synthesize(string text, VoicePersona persona, SpeechSpeed speed)
        {
            Interlocked.Increment(ref _calls);
            return new SynthesizedWav(VoiceProsodyDsp.EncodePcm16MonoWav(new short[160], 16000), GetVoiceDisplayName(persona));
        }

        public void Dispose() { }
    }
}
