using AlphaKids.Domain.Progress;

namespace AlphaKids.Infrastructure.Speech;

/// <summary>Result of synthesizing one pt-BR utterance to an in-memory RIFF/WAVE buffer.</summary>
public sealed record SynthesizedWav(byte[] WavBytes, string VoiceLabel);

/// <summary>
/// Pluggable synthesis backend contract (ADR-0004 / Stage P-02).
/// Supports strict 3-tier resolution:
/// 1) Closed curated audio bank (.akvox / WAV),
/// 2) Offline neural pt-BR Piper ONNX,
/// 3) Hardened Windows OneCore -> SAPI5 fallback (strict distinct-voice reporting).
/// </summary>
public interface IVoiceSynthesizerBackend : IDisposable
{
    bool IsAvailable { get; }
    string BackendName { get; }
    string GetVoiceDisplayName(VoicePersona persona);

    /// <summary>
    /// True when <paramref name="persona"/> is backed by a genuinely distinct underlying voice
    /// (not a pitch-shifted clone or cross-gender fallback).
    /// </summary>
    bool HasDistinctVoiceFor(VoicePersona persona) => IsAvailable;

    SynthesizedWav? Synthesize(string text, VoicePersona persona, SpeechSpeed speed);
}
