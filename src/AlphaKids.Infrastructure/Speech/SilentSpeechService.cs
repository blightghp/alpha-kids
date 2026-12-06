using AlphaKids.Application.Abstractions;
using AlphaKids.Domain.Progress;

namespace AlphaKids.Infrastructure.Speech;

/// <summary>
/// Silent speech service used when no OS TTS voice exists (and in tests / headless runs).
/// Still tracks synchronized <see cref="CurrentSubtitle"/> and <see cref="SubtitleSequence"/>
/// so closed captions and accessibility features work seamlessly everywhere.
/// </summary>
public sealed class SilentSpeechService : ISpeechService
{
    private float _volume = 1f;
    private string? _currentSubtitle;
    private long _subtitleSequence;

    private static readonly IReadOnlyList<VoicePersona> DefaultDistinct = [VoicePersona.LalaJovem];

    public bool IsAvailable => false;
    public bool IsSpeaking => false;
    public bool Enabled { get; set; } = true;
    public VoicePersona Persona { get; set; } = VoicePersona.LalaJovem;
    public IReadOnlyList<VoicePersona> AvailableDistinctPersonas => DefaultDistinct;
    public string VoiceName => "(sem voz)";
    public string EngineName => "Silencioso";
    public SpeechSpeed Speed { get; set; } = SpeechSpeed.Normal;
    public float CurrentSpeechAmplitude => 0f;
    public string? CurrentSubtitle => _currentSubtitle;
    public long SubtitleSequence => _subtitleSequence;

    public SpeechDiagnosticsSnapshot GetDiagnostics() =>
        new("Silencioso", 0, 0, false, "(não instalado)", 0);

    public float Volume
    {
        get => _volume;
        set => _volume = Math.Clamp(value, 0f, 1f);
    }

    public void Speak(string text, bool interrupt = true)
    {
        var display = SsmlProsodyBuilder.BuildDisplaySubtitle(text);
        if (display.Length == 0)
        {
            return;
        }

        _currentSubtitle = display;
        _subtitleSequence++;
    }

    public void SpeakPreview(VoicePersona persona, bool forceWhenMuted = true)
    {
        var desc = VoicePersonaCatalog.Get(persona);
        Speak(desc.PreviewPhrase, interrupt: true);
    }

    public void Stop()
    {
        _currentSubtitle = null;
    }

    public void Dispose()
    {
    }
}
