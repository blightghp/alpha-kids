using System.Diagnostics;
using AlphaKids.Application.Abstractions;
using AlphaKids.Domain.Adaptive;
using AlphaKids.Domain.Curriculum;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;

namespace AlphaKids.AI;

/// <summary>
/// Offline-only pedagogical synthesis service implementing ADR-0008:
/// - Layer 1 (always active, &lt; 0.04 ms, 0 B model RAM): empathetic, error-pattern-aware pt-BR pedagogy engine.
/// - Layer 2 (optional local Google Gemma 3 270M/1B GGUF): SHA-256 verified, OWASP LLM01 prompt-guarded,
///   OWASP LLM05 child-safety validated, capped at 96 tokens / 2.5 s timeout, and auto-unloaded after 90 s idle.
/// </summary>
public sealed class GemmaLocalPedagogyService : IGenerativePedagogyService
{
    public static readonly TimeSpan IdleUnloadThreshold = TimeSpan.FromSeconds(90);

    private readonly string _modelsDirectory;
    private readonly ILocalLlmRuntime _runtime;
    private readonly IReadOnlyList<PinnedModelSpec> _catalog;
    private readonly IClock _clock;
    private readonly object _stateLock = new();

    private ResolvedHardwareProfile _hardware;
    private bool _localAiEnabled;
    private ModelValidationResult _verifiedModel;
    private DateTimeOffset? _lastRuntimeUseAt;
    private bool _disposed;

    public GemmaLocalPedagogyService(
        ResolvedHardwareProfile? hardware = null,
        string? modelsDirectory = null,
        ILocalLlmRuntime? runtime = null,
        IReadOnlyList<PinnedModelSpec>? catalog = null,
        IClock? clock = null)
    {
        _modelsDirectory = string.IsNullOrWhiteSpace(modelsDirectory)
            ? GemmaModelManifest.GetDefaultModelsDirectory()
            : modelsDirectory;
        _runtime = runtime ?? new LocalLlamaProcessBackend(_modelsDirectory);
        _catalog = catalog ?? GemmaModelManifest.DefaultCatalog;
        _clock = clock ?? new SystemClock();
        _hardware = hardware ?? HardwareTierAdvisor.Resolve(
            new HardwareCapabilities(8.0, Math.Max(1, Environment.ProcessorCount), ""),
            GraphicsQualityTier.Auto);
        _localAiEnabled = false;
        _verifiedModel = new ModelValidationResult(false, "IA generativa local desligada (Camada 1 determinística ativa).");
    }

    public void Configure(ResolvedHardwareProfile hardwareProfile, bool localAiEnabled)
    {
        ArgumentNullException.ThrowIfNull(hardwareProfile);
        lock (_stateLock)
        {
            _hardware = hardwareProfile;
            _localAiEnabled = localAiEnabled;
            if (!localAiEnabled)
            {
                _runtime.Unload();
                _lastRuntimeUseAt = null;
                _verifiedModel = new ModelValidationResult(false, "IA generativa local opcional desligada.");
            }
            else
            {
                _verifiedModel = GemmaModelManifest.DiscoverVerifiedModel(_modelsDirectory, _hardware, _catalog);
                if (!_verifiedModel.IsValid)
                {
                    _runtime.Unload();
                    _lastRuntimeUseAt = null;
                }
            }
        }
    }

    public GenerativeStatusSnapshot GetStatus()
    {
        lock (_stateLock)
        {
            var available = _verifiedModel.IsValid && _runtime.IsAvailable;
            var loaded = available && _runtime.IsLoaded;
            var modelLabel = available && _verifiedModel.Spec is not null
                ? _verifiedModel.Spec.DisplayName
                : "Camada 1 Determinística (INT8 + IAUS + HTN)";
            var summary = !_localAiEnabled
                ? "Offline • Camada 1 Determinística ativa (Gemma 3 opcional desligado)"
                : available
                    ? (loaded
                        ? $"Offline • {_verifiedModel.Spec!.DisplayName} ativo (auto-descarga 90 s)"
                        : $"Offline • {_verifiedModel.Spec!.DisplayName} verificado (em espera • 0 MB)")
                    : "Offline • Camada 1 Determinística ativa (pacote GGUF opcional ausente)";

            return new GenerativeStatusSnapshot(
                LocalModelEnabled: _localAiEnabled,
                LocalModelAvailable: available,
                LocalModelLoaded: loaded,
                ActiveModelLabel: modelLabel,
                EngineSummary: summary,
                RecommendedThreads: _hardware.RecommendedLlmThreads,
                Allow270M: _hardware.AllowLocalLlm270M,
                Allow1B: _hardware.AllowLocalLlm1B);
        }
    }

    public GeneratedPedagogyText BuildTutorMicroFeedback(TutorFeedbackRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var sw = Stopwatch.StartNew();
        var text = BuildDeterministicTutorFeedback(request);
        var check = ChildSafetyOutputValidator.Validate(text, ChildSafetyOutputValidator.MaxChildSpeechChars);
        sw.Stop();

        var safe = check.IsSafe ? check.SanitizedText : "Muito bem por tentar! Vamos ouvir o som juntinhos e descobrir com calma.";
        return new GeneratedPedagogyText(safe, GenerativeTextSource.DeterministicLayer1, check.IsSafe, sw.Elapsed.TotalMilliseconds);
    }

    public async Task<GeneratedPedagogyText> GenerateTutorMicroFeedbackAsync(
        TutorFeedbackRequest request,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var sw = Stopwatch.StartNew();

        var modelPath = TryGetReadyModelPath(out var threads);
        if (modelPath is not null)
        {
            var prompt = PromptInjectionGuard.BuildTutorFeedbackPrompt(request);
            var raw = await _runtime.CompleteAsync(
                modelPath,
                prompt,
                new LocalLlmInferenceOptions(ContextSize: 512, MaxPredictTokens: 72, Threads: threads, GpuLayerCount: 0, TimeoutMs: 2500),
                ct).ConfigureAwait(false);

            MarkRuntimeUsed();

            var validated = ChildSafetyOutputValidator.Validate(raw, ChildSafetyOutputValidator.MaxChildSpeechChars);
            if (validated.IsSafe)
            {
                sw.Stop();
                return new GeneratedPedagogyText(validated.SanitizedText, GenerativeTextSource.LocalGemma3, true, sw.Elapsed.TotalMilliseconds);
            }
        }

        var fallback = BuildTutorMicroFeedback(request);
        sw.Stop();
        return fallback with { LatencyMs = sw.Elapsed.TotalMilliseconds };
    }

    public GeneratedPedagogyText BuildRiddleHint(RiddleHintRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var sw = Stopwatch.StartNew();
        var safeName = PromptInjectionGuard.SanitizeChildName(request.ChildName);
        var word = PromptInjectionGuard.SanitizeDataToken(request.TargetWord, 28).ToUpperInvariant();
        var lex = Lexicon.Words.FirstOrDefault(w => w.Word.Equals(word, StringComparison.OrdinalIgnoreCase));
        var syllables = lex?.Syllables;

        string raw;
        if (syllables is { Count: >= 2 })
        {
            raw = $"Psiu, {safeName}! Começa com o som de {syllables[0]} e tem {syllables.Count} pedacinhos!";
        }
        else if (word.Length >= 1)
        {
            raw = $"Dica da Lalá, {safeName}: começa com a letra {word[0]}!";
        }
        else
        {
            raw = $"Leia cada pista devagarinho, {safeName}, você está quase lá!";
        }

        var validated = ChildSafetyOutputValidator.Validate(raw, ChildSafetyOutputValidator.MaxChildSpeechChars);
        sw.Stop();
        return new GeneratedPedagogyText(
            validated.IsSafe ? validated.SanitizedText : "Leia cada pista com calma — você consegue!",
            GenerativeTextSource.DeterministicLayer1,
            validated.IsSafe,
            sw.Elapsed.TotalMilliseconds);
    }

    public GeneratedPedagogyText BuildEducatorNarrative(EducatorNarrativeRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var sw = Stopwatch.StartNew();
        var text = BuildDeterministicEducatorNarrative(request);
        var validated = ChildSafetyOutputValidator.Validate(text, ChildSafetyOutputValidator.MaxEducatorNarrativeChars);
        sw.Stop();

        var safe = validated.IsSafe
            ? validated.SanitizedText
            : "A criança segue em evolução consistente na trilha de alfabetização com apoio adaptado.";
        return new GeneratedPedagogyText(safe, GenerativeTextSource.DeterministicLayer1, validated.IsSafe, sw.Elapsed.TotalMilliseconds);
    }

    public async Task<GeneratedPedagogyText> GenerateEducatorNarrativeAsync(
        EducatorNarrativeRequest request,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var sw = Stopwatch.StartNew();

        var modelPath = TryGetReadyModelPath(out var threads);
        if (modelPath is not null)
        {
            var prompt = PromptInjectionGuard.BuildEducatorNarrativePrompt(request);
            var raw = await _runtime.CompleteAsync(
                modelPath,
                prompt,
                new LocalLlmInferenceOptions(ContextSize: 512, MaxPredictTokens: 96, Threads: threads, GpuLayerCount: 0, TimeoutMs: 2500),
                ct).ConfigureAwait(false);

            MarkRuntimeUsed();

            var validated = ChildSafetyOutputValidator.Validate(raw, ChildSafetyOutputValidator.MaxEducatorNarrativeChars);
            if (validated.IsSafe)
            {
                sw.Stop();
                return new GeneratedPedagogyText(validated.SanitizedText, GenerativeTextSource.LocalGemma3, true, sw.Elapsed.TotalMilliseconds);
            }
        }

        var fallback = BuildEducatorNarrative(request);
        sw.Stop();
        return fallback with { LatencyMs = sw.Elapsed.TotalMilliseconds };
    }

    public void UnloadIfIdle(DateTimeOffset now)
    {
        lock (_stateLock)
        {
            if (!_runtime.IsLoaded || _lastRuntimeUseAt is null)
                return;

            if (now - _lastRuntimeUseAt.Value >= IdleUnloadThreshold)
            {
                _runtime.Unload();
                _lastRuntimeUseAt = null;
            }
        }
    }

    public void UnloadNow()
    {
        lock (_stateLock)
        {
            _runtime.Unload();
            _lastRuntimeUseAt = null;
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        UnloadNow();
        _runtime.Dispose();
    }

    private string? TryGetReadyModelPath(out int threads)
    {
        lock (_stateLock)
        {
            threads = _hardware.RecommendedLlmThreads;
            if (!_localAiEnabled || !_verifiedModel.IsValid || string.IsNullOrEmpty(_verifiedModel.CanonicalPath) || !_runtime.IsAvailable)
                return null;

            return _verifiedModel.CanonicalPath;
        }
    }

    private void MarkRuntimeUsed()
    {
        lock (_stateLock)
        {
            _lastRuntimeUseAt = _clock.Now;
        }
    }

    private static string BuildDeterministicTutorFeedback(TutorFeedbackRequest req)
    {
        var name = PromptInjectionGuard.SanitizeChildName(req.ChildName);
        var target = PromptInjectionGuard.SanitizeDataToken(req.TargetWord, 24).ToUpperInvariant();
        var pattern = PromptInjectionGuard.SanitizeDataToken(req.ErrorPattern, 32).ToLowerInvariant();

        // Targeted dyslexia-friendly phonological guidance first when an error pattern is present
        if (pattern.Contains("b/d") || pattern.Contains("espelho") || pattern.Contains("p/q"))
        {
            return $"Olhe o formato da letra com calma, {name}: barriguinha para frente ou para trás faz cada som brilhar!";
        }

        if (pattern.Contains("surd") || pattern.Contains("sonor") || pattern.Contains("f/v") || pattern.Contains("p/b") || pattern.Contains("t/d"))
        {
            return $"Sinta a garganta vibrar juntinho comigo, {name}! Vamos escutar esse som bem devagar.";
        }

        if (pattern.Contains("digraf") || pattern.Contains("dígraf"))
        {
            return $"Duas letrinhas de mãos dadas fazem um som só, {name}! Vamos ler {target} por pedacinhos.";
        }

        return req.Action switch
        {
            TutorAction.CelebrateAndChallenge =>
                $"Uau, {name}! Que leitura brilhante! Você mandou super bem!",
            TutorAction.EnableSyllableColors =>
                $"Coloquei as sílabas coloridas para ajudar seus olhos, {name}. Olhe cada pedacinho com calma!",
            TutorAction.ReplaySlowAudioCue =>
                $"Vamos ouvir bem devagarinho, {name}! Escute o primeiro som com atenção.",
            TutorAction.SlowDownAndFocus =>
                $"Respire fundo comigo, {name}! Não precisa de pressa — olhe todas as cartas antes de tocar.",
            TutorAction.PointWithIkHint =>
                string.IsNullOrEmpty(target) || !char.IsLetter(target[0])
                    ? $"Olhe para onde a minha asinha está apontando, {name}! Vamos juntos!"
                    : $"Olhe a dica da minha asinha, {name}! Começa com a letra {target[0]}!",
            TutorAction.SuggestGentleBreak =>
                $"Você já brilhou muito hoje, {name}! Que tal descansar os olhinhos e tomar uma água?",
            _ => req.CognitiveState switch
            {
                CognitiveState.VisualFatigue =>
                    $"Descanse os olhinhos um segundo, {name}, e olhe cada sílaba colorida sem pressa!",
                CognitiveState.AuditoryHesitation =>
                    $"Toque no alto-falante quantas vezes quiser, {name} — eu repito com carinho!",
                CognitiveState.ImpulsiveGuessing =>
                    $"Calma, {name}! Olhe cada opção devagar que você acerta de primeira!",
                CognitiveState.NeedsGentleBreak =>
                    $"Tudo bem ir devagar, {name}! Cada tentativa deixa seu cérebro mais forte!",
                CognitiveState.ReadyToAdvance =>
                    $"Você está voando, {name}! Vamos encarar esse desafio novo!",
                _ => $"Muito bem, {name}! Continue assim no seu ritmo!",
            },
        };
    }

    private static string BuildDeterministicEducatorNarrative(EducatorNarrativeRequest req)
    {
        var name = PromptInjectionGuard.SanitizeChildName(req.ChildName);
        var pct = Math.Clamp((int)Math.Round(req.RecentAccuracy * 100.0), 0, 100);
        var thetaBand = EloIrtCalibrator.FormatThetaBand(req.ChildTheta);
        var stateLabel = DescribeCognitiveState(req.CognitiveState);
        var pattern = PromptInjectionGuard.SanitizeDataToken(req.DominantErrorPattern, 48);
        var arc = PromptInjectionGuard.SanitizeDataToken(req.ActiveArcSummary, 92);

        var detail = !string.IsNullOrWhiteSpace(pattern)
            ? $" O motor adaptativo prioriza reforço gentil em {pattern}."
            : !string.IsNullOrWhiteSpace(arc)
                ? $" Trilha ativa: {arc}."
                : " Sugere-se manter sessões breves de 8 a 12 minutos com elogio ao esforço.";

        return $"{name} está na etapa {req.Level.DisplayName()} ({thetaBand}), com {pct}% de acerto recente e perfil {stateLabel}.{detail}";
    }

    private static string DescribeCognitiveState(CognitiveState state) => state switch
    {
        CognitiveState.IdealFlow => "em fluxo estável",
        CognitiveState.VisualFatigue => "com sinais de fadiga visual (sílabas coloridas recomendadas)",
        CognitiveState.AuditoryHesitation => "com hesitação auditiva (áudio pausado recomendado)",
        CognitiveState.ImpulsiveGuessing => "com ritmo apressado (beneficia-se de pausas guiadas)",
        CognitiveState.NeedsGentleBreak => "precisando de pausa suave e reforço gradual",
        CognitiveState.ReadyToAdvance => "pronto(a) para desafios avançados",
        _ => "em ritmo equilibrado",
    };
}
