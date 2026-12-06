using AlphaKids.Domain.Progress;

namespace AlphaKids.Infrastructure.Speech;

/// <summary>Result of synthesizing one pt-BR utterance to an in-memory RIFF/WAVE buffer.</summary>
public sealed record SynthesizedWav(byte[] WavBytes, string VoiceLabel);

/// <summary>
/// Pluggable synthesis backend contract (ADR-0004).
/// Allows seamless tiering: Piper/Sherpa-ONNX (future Stage 6) -> WinRT OneCore (default) -> SAPI5 (fallback).
/// </summary>
public interface IVoiceSynthesizerBackend : IDisposable
{
    bool IsAvailable { get; }
    string BackendName { get; }
    string GetVoiceDisplayName(VoicePersona persona);
    SynthesizedWav? Synthesize(string text, VoicePersona persona, SpeechSpeed speed);
}
