using AlphaKids.Application.Abstractions;
using AlphaKids.Domain.Progress;

namespace AlphaKids.Infrastructure.Speech;

/// <summary>No-op speech used when no TTS voice exists (and in tests / headless runs).</summary>
public sealed class SilentSpeechService : ISpeechService
{
    public bool IsAvailable => false;
    public bool IsSpeaking => false;
    public string VoiceName => "(sem voz)";
    public SpeechSpeed Speed { get; set; } = SpeechSpeed.Normal;
    public float Volume { get; set; } = 1f;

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
