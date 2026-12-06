using AlphaKids.Application.Abstractions;
using AlphaKids.Domain.Progress;
using AlphaKids.Infrastructure.Diagnostics;

namespace AlphaKids.Infrastructure.Speech;

/// <summary>
/// Unified 3-Tier Offline Voice Backend Orchestrator (Stage P-02 / ADR-0012):
/// <list type="number">
///   <item><b>Layer 1 — Closed Curated Audio Bank (<see cref="ClosedAudioBankStore"/>):</b> instant (&lt; 5 ms)
///         curated pronunciation for letters, pure phonemes, isolated syllables ("BA", "LHA"), words, and sentences.</item>
///   <item><b>Layer 2 — Offline Neural TTS (<see cref="PiperOnnxVoiceBackend"/>):</b> optional local pt-BR ONNX
///         synthesis for variable text (child name, dynamic tips) with SHA-256 verification.</item>
///   <item><b>Layer 3 — Hardened OS Fallback:</b> WinRT OneCore (Maria + Daniel) → SAPI5, exposing strictly
///         genuinely distinct personas (never cloning Maria into fake extra voices or spoofing gender).</item>
/// </list>
/// </summary>
public sealed class LayeredVoiceBackend : IVoiceSynthesizerBackend
{
    private readonly ClosedAudioBankStore _closedBank;
    private readonly PiperOnnxVoiceBackend? _neuralBackend;
    private readonly IVoiceSynthesizerBackend? _osFallback;
    private int _fallbackCount;
    private bool _disposed;

    public LayeredVoiceBackend(
        ClosedAudioBankStore closedBank,
        PiperOnnxVoiceBackend? neuralBackend,
        IVoiceSynthesizerBackend? osFallback)
    {
        _closedBank = closedBank ?? new ClosedAudioBankStore();
        _neuralBackend = neuralBackend is { IsAvailable: true } ? neuralBackend : null;
        _osFallback = osFallback is { IsAvailable: true } ? osFallback : null;
    }

    public bool IsAvailable => _closedBank.HasAnyClips || _neuralBackend is not null || _osFallback is not null;

    public int ClosedBankClipCount => _closedBank.TotalClips;

    public bool NeuralOnnxReady => _neuralBackend is not null;

    public string NeuralOnnxModelLabel => _neuralBackend?.Status.ActiveModelsSummary ?? "(não instalado)";

    public int FallbackCount => Volatile.Read(ref _fallbackCount);

    public string BackendName
    {
        get
        {
            if (_closedBank.HasAnyClips && _neuralBackend is not null)
                return "Banco .akvox + Piper ONNX";
            if (_neuralBackend is not null)
                return _neuralBackend.BackendName;
            if (_closedBank.HasAnyClips && _osFallback is not null)
                return $"Banco .akvox + {_osFallback.BackendName}";
            if (_closedBank.HasAnyClips)
                return "Banco Vocal Fechado (.akvox)";
            return _osFallback?.BackendName ?? "(indisponível)";
        }
    }

    public bool HasDistinctVoiceFor(VoicePersona persona)
    {
        if (_closedBank.HasBankForPersona(persona))
            return true;
        if (_neuralBackend is not null && _neuralBackend.HasDistinctVoiceFor(persona))
            return true;
        if (_osFallback is not null && _osFallback.HasDistinctVoiceFor(persona))
            return true;
        return false;
    }

    public IReadOnlyList<VoicePersona> GetAvailableDistinctPersonas()
    {
        var list = new List<VoicePersona>(3);
        foreach (var desc in VoicePersonaCatalog.All)
        {
            if (HasDistinctVoiceFor(desc.Persona))
                list.Add(desc.Persona);
        }

        if (list.Count == 0 && IsAvailable)
            list.Add(VoicePersona.LalaJovem);

        return list;
    }

    public string GetVoiceDisplayName(VoicePersona persona)
    {
        if (_neuralBackend is not null && _neuralBackend.HasDistinctVoiceFor(persona))
            return _neuralBackend.GetVoiceDisplayName(persona);

        if (_osFallback is not null && _osFallback.HasDistinctVoiceFor(persona))
        {
            var baseName = _osFallback.GetVoiceDisplayName(persona);
            return _closedBank.HasBankForPersona(persona) ? $"{baseName} + Banco" : baseName;
        }

        if (_closedBank.HasBankForPersona(persona))
            return $"{VoicePersonaCatalog.Get(persona).DisplayName} (Banco .akvox)";

        return _osFallback?.GetVoiceDisplayName(persona) ?? VoicePersonaCatalog.Get(persona).DisplayName;
    }

    public SynthesizedWav? Synthesize(string text, VoicePersona persona, SpeechSpeed speed)
    {
        if (_disposed || string.IsNullOrWhiteSpace(text))
            return null;

        // 1. Layer 1: Closed Curated Audio Bank (0-latency exact phonics!)
        if (_closedBank.TryGetClip(text, persona, out var bankedWav))
            return new SynthesizedWav(bankedWav, $"{VoicePersonaCatalog.Get(persona).DisplayName} (Banco .akvox)");

        // 2. Layer 2: Offline Neural pt-BR Piper ONNX (for variable text like child's name or dynamic tips)
        if (_neuralBackend is not null && _neuralBackend.HasDistinctVoiceFor(persona))
        {
            var neural = _neuralBackend.Synthesize(text, persona, speed);
            if (neural is not null)
                return neural;

            Interlocked.Increment(ref _fallbackCount);
            CrashFlightRecorder.Instance.RecordEvent("Speech.Fallback", $"Piper->{persona}");
        }

        // 3. Layer 3: Hardened OS Fallback (only if it has a valid voice; logs unexpected fallbacks)
        if (_osFallback is not null)
        {
            var effectivePersona = _osFallback.HasDistinctVoiceFor(persona) ? persona : VoicePersona.LalaJovem;
            if (effectivePersona != persona)
            {
                Interlocked.Increment(ref _fallbackCount);
                CrashFlightRecorder.Instance.RecordEvent("Speech.Fallback", $"{persona}->{effectivePersona}");
            }

            return _osFallback.Synthesize(text, effectivePersona, speed);
        }

        return null;
    }

    public SpeechDiagnosticsSnapshot GetDiagnostics() =>
        new(
            PrimaryEngine: BackendName,
            DistinctVoiceCount: GetAvailableDistinctPersonas().Count,
            ClosedBankClipCount: _closedBank.TotalClips,
            NeuralOnnxReady: NeuralOnnxReady,
            NeuralOnnxModelLabel: NeuralOnnxModelLabel,
            FallbackCount: FallbackCount);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _neuralBackend?.Dispose(); } catch { }
        try { _osFallback?.Dispose(); } catch { }
    }
}
