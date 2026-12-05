using System.Runtime.Versioning;
using AlphaKids.Application.Abstractions;
using AlphaKids.Domain.Progress;

namespace AlphaKids.Infrastructure.Speech;

/// <summary>
/// pt-BR text-to-speech using System.Speech (SAPI, e.g. "Microsoft Maria Desktop").
/// Owner: Squad Platform (M3). Contract: never throws from Speak/Stop; async; interrupt or queue.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsSpeechService : ISpeechService
{
    public bool IsAvailable => false;
    public bool IsSpeaking => false;
    public string VoiceName => "(não implementado)";
    public SpeechSpeed Speed { get; set; } = SpeechSpeed.Normal;
    public float Volume { get; set; } = 1f;

    public void Speak(string text, bool interrupt = true)
    {
        // Squad Platform: implement in M3.
    }

    public void Stop()
    {
    }

    public void Dispose()
    {
    }
}
