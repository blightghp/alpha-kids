using System.Runtime.Versioning;
using AlphaKids.Domain.Progress;
using Windows.Media.SpeechSynthesis;

namespace AlphaKids.Infrastructure.Speech;

/// <summary>
/// Primary Windows 10/11 speech backend powered by WinRT OneCore (<see cref="SpeechSynthesizer"/>).
/// Unlocks both <c>Microsoft Maria</c> (female) and <c>Microsoft Daniel</c> (male) pt-BR voices
/// (plus any Windows 11 Natural voices when installed), with continuous SpeakingRate and AudioPitch control.
/// </summary>
[SupportedOSPlatform("windows10.0.19041.0")]
public sealed class WinRtOneCoreSpeechBackend : IVoiceSynthesizerBackend
{
    private readonly object _sync = new();
    private readonly Dictionary<VoicePersona, VoiceInformation> _personaVoices = [];
    private readonly HashSet<VoicePersona> _distinctPersonas = [];
    private SpeechSynthesizer? _synth;
    private bool _disposed;

    public WinRtOneCoreSpeechBackend()
    {
        try
        {
            var allVoices = SpeechSynthesizer.AllVoices;
            if (allVoices is null || allVoices.Count == 0)
            {
                return;
            }

            var ptBr = allVoices
                .Where(v => v.Language.Equals("pt-BR", StringComparison.OrdinalIgnoreCase))
                .ToList();
            var ptAny = ptBr.Count > 0
                ? ptBr
                : allVoices.Where(v => v.Language.StartsWith("pt", StringComparison.OrdinalIgnoreCase)).ToList();

            var pool = ptAny.Count > 0 ? ptAny : allVoices.ToList();
            if (pool.Count == 0)
            {
                return;
            }

            var lalaVoice = PickBestVoice(
                pool,
                VoiceGender.Female,
                ["Thalita", "Giovanna", "Leticia", "Francisca", "Maria"]);
            var lucasVoice = PickBestVoice(
                pool,
                VoiceGender.Male,
                ["Antonio", "Daniel", "Fabio", "Nicolau", "Humberto"]);
            var biaVoice = PickBestVoice(
                pool,
                VoiceGender.Female,
                ["Francisca", "Yara", "Brenda", "Manuela", "Maria"],
                excludeVoiceId: lalaVoice.Id);

            _personaVoices[VoicePersona.LalaJovem] = lalaVoice;
            _personaVoices[VoicePersona.LucasJovem] = lucasVoice;
            _personaVoices[VoicePersona.BiaSuave] = biaVoice;

            // Track ONLY genuinely distinct underlying OS voices (never expose Maria twice as fake "Bia"!)
            var claimedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (claimedIds.Add(lalaVoice.Id))
                _distinctPersonas.Add(VoicePersona.LalaJovem);
            if (lucasVoice.Gender == VoiceGender.Male && claimedIds.Add(lucasVoice.Id))
                _distinctPersonas.Add(VoicePersona.LucasJovem);
            else if (claimedIds.Add(lucasVoice.Id))
                _distinctPersonas.Add(VoicePersona.LucasJovem);
            if (claimedIds.Add(biaVoice.Id))
                _distinctPersonas.Add(VoicePersona.BiaSuave);

            _synth = new SpeechSynthesizer();
            IsAvailable = true;
        }
        catch
        {
            Dispose();
            IsAvailable = false;
        }
    }

    public bool IsAvailable { get; }

    public string BackendName => "Windows OneCore + LUFS";

    public bool HasDistinctVoiceFor(VoicePersona persona) =>
        IsAvailable && _distinctPersonas.Contains(persona);

    public string GetVoiceDisplayName(VoicePersona persona)
    {
        var desc = VoicePersonaCatalog.Get(persona);
        if (_personaVoices.TryGetValue(persona, out var voice))
        {
            return $"{desc.DisplayName} ({voice.DisplayName})";
        }

        return desc.DisplayName;
    }

    public SynthesizedWav? Synthesize(string text, VoicePersona persona, SpeechSpeed speed)
    {
        if (!IsAvailable || _disposed || string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var clean = SsmlProsodyBuilder.PreprocessForSpeech(text);
        if (clean.Length == 0)
        {
            return null;
        }

        var desc = VoicePersonaCatalog.Get(persona);
        var effectiveRate = VoicePersonaCatalog.ComputeEffectiveRate(persona, speed);

        lock (_sync)
        {
            if (_synth is null || _disposed)
            {
                return null;
            }

            try
            {
                if (_personaVoices.TryGetValue(persona, out var voice))
                {
                    _synth.Voice = voice;
                }

                // Configure continuous native OneCore rate & pitch (never doubled in SSML)
                _synth.Options.SpeakingRate = Math.Clamp(effectiveRate, 0.5, 2.0);
                _synth.Options.AudioPitch = Math.Clamp(desc.PitchMultiplier, 0.5, 1.5);
                _synth.Options.AudioVolume = 1.0;

                SpeechSynthesisStream? stream = null;
                var ssml = SsmlProsodyBuilder.BuildSsml(clean, persona, speed, includeRateAndPitchAttributes: false);

                try
                {
                    if (!string.IsNullOrEmpty(ssml))
                    {
                        stream = _synth.SynthesizeSsmlToStreamAsync(ssml).AsTask().GetAwaiter().GetResult();
                    }
                }
                catch
                {
                    // Fallback to direct text synthesis if a specific installed voice rejects SSML tags
                    stream = null;
                }

                stream ??= _synth.SynthesizeTextToStreamAsync(clean).AsTask().GetAwaiter().GetResult();

                using (stream)
                using (var netStream = stream.AsStreamForRead())
                using (var ms = new MemoryStream())
                {
                    netStream.CopyTo(ms);
                    var bytes = ms.ToArray();
                    return bytes.Length >= 44
                        ? new SynthesizedWav(bytes, GetVoiceDisplayName(persona))
                        : null;
                }
            }
            catch
            {
                return null;
            }
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            try
            {
                _synth?.Dispose();
            }
            catch
            {
                // Never throw during cleanup.
            }

            _synth = null;
        }
    }

    private static VoiceInformation PickBestVoice(
        List<VoiceInformation> pool,
        VoiceGender preferredGender,
        string[] preferredNames,
        string? excludeVoiceId = null)
    {
        var candidates = string.IsNullOrWhiteSpace(excludeVoiceId)
            ? pool
            : pool.Where(v => !string.Equals(v.Id, excludeVoiceId, StringComparison.OrdinalIgnoreCase)).ToList();
        var searchPool = candidates.Count > 0 ? candidates : pool;

        // 1. Prefer Natural / named voices matching desired gender
        foreach (var name in preferredNames)
        {
            var match = searchPool.FirstOrDefault(v =>
                v.DisplayName.Contains(name, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
            {
                return match;
            }
        }

        // 2. Any voice matching desired gender
        var byGender = searchPool.FirstOrDefault(v => v.Gender == preferredGender);
        if (byGender is not null)
        {
            return byGender;
        }

        // 3. First available voice in pool
        return searchPool[0];
    }
}
