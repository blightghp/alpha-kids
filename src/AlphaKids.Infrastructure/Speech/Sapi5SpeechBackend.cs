using System.Runtime.Versioning;
using System.Speech.Synthesis;
using AlphaKids.Domain.Progress;

namespace AlphaKids.Infrastructure.Speech;

/// <summary>
/// Fallback Windows SAPI5 backend using <see cref="SpeechSynthesizer"/> rendered into an in-memory WAV stream,
/// using corrected non-dragged fluent speaking rates and SSML prosody before DSP voice sculpting.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class Sapi5SpeechBackend : IVoiceSynthesizerBackend
{
    private readonly object _sync = new();
    private readonly Dictionary<VoicePersona, VoiceInfo> _personaVoices = [];
    private SpeechSynthesizer? _synth;
    private bool _disposed;

    public Sapi5SpeechBackend()
    {
        SpeechSynthesizer? synth = null;
        try
        {
            synth = new SpeechSynthesizer();
            var enabledVoices = synth.GetInstalledVoices()
                .Where(v => v.Enabled && v.VoiceInfo is not null)
                .Select(v => v.VoiceInfo)
                .ToList();

            if (enabledVoices.Count == 0)
            {
                synth.Dispose();
                return;
            }

            var ptBr = enabledVoices
                .Where(v => v.Culture is not null && v.Culture.Name.Equals("pt-BR", StringComparison.OrdinalIgnoreCase))
                .ToList();
            var ptAny = ptBr.Count > 0
                ? ptBr
                : enabledVoices.Where(v => v.Culture is not null && v.Culture.TwoLetterISOLanguageName.Equals("pt", StringComparison.OrdinalIgnoreCase)).ToList();

            var pool = ptAny.Count > 0 ? ptAny : enabledVoices;

            var female = pool.FirstOrDefault(v => v.Gender == VoiceGender.Female) ?? pool[0];
            var male = pool.FirstOrDefault(v => v.Gender == VoiceGender.Male) ?? pool[0];

            _personaVoices[VoicePersona.LalaJovem] = female;
            _personaVoices[VoicePersona.LucasJovem] = male;
            _personaVoices[VoicePersona.BiaSuave] = female;

            _synth = synth;
            IsAvailable = true;
        }
        catch
        {
            try
            {
                synth?.Dispose();
            }
            catch
            {
                // Ignore cleanup failure.
            }

            _synth = null;
            IsAvailable = false;
        }
    }

    public bool IsAvailable { get; }

    public string BackendName => "Windows SAPI5 + DSP";

    public string GetVoiceDisplayName(VoicePersona persona)
    {
        var desc = VoicePersonaCatalog.Get(persona);
        if (_personaVoices.TryGetValue(persona, out var voice))
        {
            return $"{desc.DisplayName} ({voice.Name})";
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
                    _synth.SelectVoice(voice.Name);
                }

                // Keep SAPI5 base Rate = 0 when SSML <prosody rate=...> is used so speaking speed is NEVER double-applied!
                _synth.Rate = 0;
                _synth.Volume = 100;

                using var ms = new MemoryStream();
                _synth.SetOutputToWaveStream(ms);

                var ssml = SsmlProsodyBuilder.BuildSsml(clean, persona, speed, includeRateAndPitchAttributes: true);
                try
                {
                    if (!string.IsNullOrEmpty(ssml))
                    {
                        _synth.SpeakSsml(ssml);
                    }
                    else
                    {
                        _synth.Rate = SsmlProsodyBuilder.MapSapi5Rate(persona, speed);
                        _synth.Speak(clean);
                    }
                }
                catch
                {
                    ms.SetLength(0);
                    _synth.Rate = SsmlProsodyBuilder.MapSapi5Rate(persona, speed);
                    _synth.Speak(clean);
                }

                _synth.SetOutputToNull();
                var bytes = ms.ToArray();
                return bytes.Length >= 44
                    ? new SynthesizedWav(bytes, GetVoiceDisplayName(persona))
                    : null;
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
                // Never throw during disposal.
            }

            _synth = null;
        }
    }
}
