using AlphaKids.Application.Abstractions;
using AlphaKids.Domain.Progress;

namespace AlphaKids.Infrastructure.Speech;

/// <summary>No-op speech used when no TTS voice exists (and in tests / headless runs).</summary>
public sealed class SilentSpeechService : ISpeechService
{
    private float _volume = 1f;

    public bool IsAvailable => false;
    public bool IsSpeaking => false;
    public string VoiceName => "(sem voz)";
    public SpeechSpeed Speed { get; set; } = SpeechSpeed.Normal;

    public float Volume
    {
        get => _volume;
        set => _volume = Math.Clamp(value, 0f, 1f);
    }

    public void Speak(string text, bool interrupt = true)
    {
    }

    public void Stop()
    {
    }

    public void Dispose()
    {
    }
}
