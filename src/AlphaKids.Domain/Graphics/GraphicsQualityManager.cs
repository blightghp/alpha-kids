using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Toon;

namespace AlphaKids.Domain.Graphics;

/// <summary>
/// Gerenciador unificado (automático no boot + manual + governador dinâmico Performance-First)
/// dos 4 perfis estritos de qualidade gráfica do Pindorama Sonora (T-GDD §3 / Micro-Fase A.1).
/// <para>
/// Garantias invioláveis:
/// 1) 0 B alocados no caminho quente (<see cref="RecordFrame"/> e <see cref="EvaluateBudgetCompliance"/>);
/// 2) Histerese anti-oscilação (<c>p95 &gt; 18,0 ms</c> por <c>2,0 s</c> para degradar; <c>p95 &lt; 12,5 ms</c> por <c>10,0 s</c> para restaurar);
/// 3) Proteção pedagógica: nenhuma troca de degrau visual ocorre durante narração ou item de leitura ativo
///    (<see cref="IsPedagogicalInteractionActive"/>), sendo adiada para a transição entre itens;
/// 4) Modo Conforto Visual/Dislexia ortogonal (preserva 100% da resolução de texturas, escala de atlas e Zona A).
/// </para>
/// </summary>
public sealed class GraphicsQualityManager
{
    /// <summary>Janela móvel de 2,0 s a 60 FPS para cálculo determinístico do P95 sem alocações.</summary>
    public const int WindowSamples = 120;

    /// <summary>Mínimo de quadros antes de o governador poder degradar ou restaurar.</summary>
    public const int MinSamplesForGovernor = 30;

    /// <summary>Limiar P95 (ms) acima do qual inicia a contagem de degradação preventiva.</summary>
    public const float DegradeP95ThresholdMs = 18.0f;

    /// <summary>Duração sustentada (s) acima de <see cref="DegradeP95ThresholdMs"/> para descer 1 degrau.</summary>
    public const float DegradeHoldSeconds = 2.0f;

    /// <summary>Limiar P95 (ms) abaixo do qual inicia a contagem de recuperação gradual.</summary>
    public const float RecoverP95ThresholdMs = 12.5f;

    /// <summary>Duração sustentada (s) abaixo de <see cref="RecoverP95ThresholdMs"/> para subir 1 degrau.</summary>
    public const float RecoverHoldSeconds = 10.0f;

    private const int CacheSlots = GraphicsQualityProfiles.MaxDynamicDegradeStep + 1;

    private readonly float[] _ring = new float[WindowSamples];
    private readonly float[] _scratch = new float[WindowSamples];
    private readonly GraphicsQualityProfile[] _cachedProfiles = new GraphicsQualityProfile[CacheSlots];
    private readonly ToonRenderProfile[] _cachedToonProfiles = new ToonRenderProfile[CacheSlots];

    private int _writeIndex;
    private int _sampleCount;
    private float _overBudgetSeconds;
    private float _underBudgetSeconds;
    private int _activeDegradeStep;
    private int _pendingDegradeStep;

    public GraphicsQualityManager(
        HardwareCapabilities hardware,
        GraphicsQualityTier requestedMode = GraphicsQualityTier.Auto,
        bool visualComfortMode = false,
        bool dynamicGovernorEnabled = true)
    {
        Hardware = hardware ?? throw new ArgumentNullException(nameof(hardware));
        BootRecommendedLevel = GraphicsQualityProfiles.ResolveBootQualityProfile(Hardware);
        RequestedMode = Enum.IsDefined(requestedMode) ? requestedMode : GraphicsQualityTier.Auto;
        VisualComfortMode = visualComfortMode;
        DynamicGovernorEnabled = dynamicGovernorEnabled;
        RebuildCache(resetDegradeStep: true, notify: false);
    }

    /// <summary>Snapshot de hardware detectado no boot (RAM, núcleos lógicos, GPU).</summary>
    public HardwareCapabilities Hardware { get; private set; }

    /// <summary>Perfil recomendado deterministicamente no boot pela regra T-GDD §3.3.</summary>
    public GraphicsQualityLevel BootRecommendedLevel { get; private set; }

    /// <summary>Modo solicitado pelo usuário/dispositivo (<c>Auto</c> ou perfil manual explícito).</summary>
    public GraphicsQualityTier RequestedMode { get; private set; }

    /// <summary>Verdadeiro quando o usuário está no modo automático de hardware.</summary>
    public bool IsAutoMode => RequestedMode == GraphicsQualityTier.Auto;

    /// <summary>Nível base resolvido (<c>Auto → BootRecommendedLevel</c>, ou perfil manual escolhido).</summary>
    public GraphicsQualityLevel ResolvedLevel =>
        GraphicsQualityProfiles.TryFromTier(RequestedMode) ?? BootRecommendedLevel;

    /// <summary>Modo Conforto Visual / Dislexia (ortogonal aos 4 perfis; nunca reduz resolução de texturas).</summary>
    public bool VisualComfortMode { get; private set; }

    /// <summary>Quando verdadeiro, ativa o governador dinâmico Performance-First para manter 60 FPS.</summary>
    public bool DynamicGovernorEnabled { get; private set; }

    /// <summary>
    /// Quando verdadeiro (narração ou item de leitura em andamento), o governador continua medindo o P95
    /// mas adia qualquer mudança de degrau visual até a transição segura entre itens.
    /// </summary>
    public bool IsPedagogicalInteractionActive { get; private set; }

    /// <summary>Perfil base atual (com Modo Conforto aplicado, antes do degrau do governador).</summary>
    public GraphicsQualityProfile BaseProfile => _cachedProfiles[0];

    /// <summary>Perfil efetivo ativo no quadro atual (acesso O(1), 0 B alocados).</summary>
    public GraphicsQualityProfile ActiveProfile { get; private set; } = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.Medium);

    /// <summary>Perfil Toon 2D sincronizado 1:1 com <see cref="ActiveProfile"/> (0 B alocados).</summary>
    public ToonRenderProfile ActiveToonProfile { get; private set; } = ToonRenderProfiles.ForTier(ToonRenderTier.Standard);

    /// <summary>Degrau atual aplicado pelo governador dinâmico (0 = nominal, 3 = proteção máxima).</summary>
    public int ActiveDegradeStep => _activeDegradeStep;

    /// <summary>Degrau alvo decidido pelo governador (pode diferir de <see cref="ActiveDegradeStep"/> enquanto há leitura/narração ativa).</summary>
    public int PendingDegradeStep => _pendingDegradeStep;

    /// <summary>Verdadeiro quando existe uma mudança de degrau aguardando o fim seguro da narração/leitura.</summary>
    public bool HasDeferredStepChange => _pendingDegradeStep != _activeDegradeStep;

    /// <summary>Percentil 95 do tempo de quadro (ms) na janela móvel de 2 s.</summary>
    public float CurrentP95Ms { get; private set; } = 8.0f;

    /// <summary>Percentil 99 do tempo de quadro (ms) na janela móvel de 2 s (sem alocações).</summary>
    public float CurrentP99Ms { get; private set; } = 8.0f;

    /// <summary>Última duração de quadro registrada (ms).</summary>
    public float LastFrameMs { get; private set; }

    /// <summary>Quantidade de amostras atualmente no buffer circular (0..120).</summary>
    public int SampleCount => _sampleCount;

    /// <summary>Notificação disparada exclusivamente quando <see cref="ActiveProfile"/> muda efetivamente.</summary>
    public Action<GraphicsQualityProfile>? OnActiveProfileChanged { get; set; }

    /// <summary>Atualiza o snapshot de hardware detectado após inicialização da janela OpenGL.</summary>
    public void SetHardware(HardwareCapabilities hardware)
    {
        ArgumentNullException.ThrowIfNull(hardware);
        Hardware = hardware;
        BootRecommendedLevel = GraphicsQualityProfiles.ResolveBootQualityProfile(hardware);
        RebuildCache(resetDegradeStep: true, notify: true);
    }

    /// <summary>Configura modo (Auto/Manual), Modo Conforto e governador em uma única transição atômica.</summary>
    public void Configure(
        GraphicsQualityTier requestedMode,
        bool visualComfortMode,
        bool dynamicGovernorEnabled)
    {
        var safeMode = Enum.IsDefined(requestedMode) ? requestedMode : GraphicsQualityTier.Auto;
        var tierChanged = safeMode != RequestedMode;
        RequestedMode = safeMode;
        VisualComfortMode = visualComfortMode;
        DynamicGovernorEnabled = dynamicGovernorEnabled;

        if (!DynamicGovernorEnabled)
        {
            _overBudgetSeconds = 0f;
            _underBudgetSeconds = 0f;
        }

        RebuildCache(resetDegradeStep: tierChanged || !DynamicGovernorEnabled, notify: true);
    }

    /// <summary>Seleciona explicitamente um dos 4 perfis estritos (LOW / MÉDIO / ALTO / MUITO ALTO).</summary>
    public void SetManualLevel(GraphicsQualityLevel level)
    {
        Configure(GraphicsQualityProfiles.ToTier(level), VisualComfortMode, DynamicGovernorEnabled);
    }

    /// <summary>Retorna à seleção automática baseada no hardware detectado no boot.</summary>
    public void SetAutoMode()
    {
        Configure(GraphicsQualityTier.Auto, VisualComfortMode, DynamicGovernorEnabled);
    }

    /// <summary>Alterna o Modo Conforto Visual/Dislexia sem alterar resolução de texturas ou escala de atlas.</summary>
    public void SetVisualComfortMode(bool enabled)
    {
        if (VisualComfortMode == enabled)
            return;

        VisualComfortMode = enabled;
        RebuildCache(resetDegradeStep: false, notify: true);
    }

    /// <summary>
    /// Informa se há narração ou leitura ativa. Quando volta para <c>false</c>, aplica imediatamente
    /// qualquer degrau pendente do governador com 0 B alocados.
    /// </summary>
    public void SetPedagogicalInteractionActive(bool active)
    {
        IsPedagogicalInteractionActive = active;
        if (!active && _pendingDegradeStep != _activeDegradeStep)
            ApplyStep(_pendingDegradeStep);
    }

    /// <summary>
    /// Registra um quadro concluído no governador dinâmico com histerese anti-oscilação.
    /// Estritamente 0 B alocados no heap gerenciado.
    /// </summary>
    public void RecordFrame(float frameDurationMs, float deltaSeconds)
    {
        if (!float.IsFinite(frameDurationMs) || frameDurationMs < 0f)
            return;

        var clampedMs = Math.Clamp(frameDurationMs, 0.1f, 100f);
        var clampedDt = float.IsFinite(deltaSeconds) ? Math.Clamp(deltaSeconds, 0f, 0.25f) : (1f / 60f);

        LastFrameMs = clampedMs;
        _ring[_writeIndex] = clampedMs;
        _writeIndex = (_writeIndex + 1) % WindowSamples;
        if (_sampleCount < WindowSamples)
            _sampleCount++;

        ComputePercentilesZeroAlloc(out var p95, out var p99);
        CurrentP95Ms = p95;
        CurrentP99Ms = p99;

        if (!DynamicGovernorEnabled)
        {
            _overBudgetSeconds = 0f;
            _underBudgetSeconds = 0f;
            return;
        }

        if (_sampleCount < MinSamplesForGovernor)
            return;

        if (CurrentP95Ms > DegradeP95ThresholdMs)
        {
            _overBudgetSeconds += clampedDt;
            _underBudgetSeconds = 0f;

            if (_overBudgetSeconds >= DegradeHoldSeconds && _pendingDegradeStep < GraphicsQualityProfiles.MaxDynamicDegradeStep)
            {
                _pendingDegradeStep++;
                _overBudgetSeconds = 0f;
                if (!IsPedagogicalInteractionActive)
                    ApplyStep(_pendingDegradeStep);
            }
        }
        else if (CurrentP95Ms < RecoverP95ThresholdMs)
        {
            _underBudgetSeconds += clampedDt;
            _overBudgetSeconds = 0f;

            if (_underBudgetSeconds >= RecoverHoldSeconds && _pendingDegradeStep > 0)
            {
                _pendingDegradeStep--;
                _underBudgetSeconds = 0f;
                if (!IsPedagogicalInteractionActive)
                    ApplyStep(_pendingDegradeStep);
            }
        }
        else
        {
            // Faixa neutra de histerese [12,5 ms .. 18,0 ms]: evita qualquer oscilação.
            _overBudgetSeconds = 0f;
            _underBudgetSeconds = 0f;
        }
    }

    /// <summary>Audita sem alocações se RAM, VRAM e draw calls atuais respeitam os tetos rígidos do perfil ativo.</summary>
    public BudgetAuditStatus EvaluateBudgetCompliance(long processRamBytes, long gpuVramBytes, int drawCalls)
    {
        var p = ActiveProfile;
        var ram = Math.Max(0L, processRamBytes);
        var vram = Math.Max(0L, gpuVramBytes);
        var draws = Math.Max(0, drawCalls);

        return new BudgetAuditStatus(
            RamWithinBudget: ram <= p.MaxRamBudgetBytes,
            VramWithinBudget: vram <= p.MaxVramBudgetBytes,
            DrawCallsWithinBudget: draws <= p.MaxDrawCallsPerFrame,
            UsedRamBytes: ram,
            MaxRamBytes: p.MaxRamBudgetBytes,
            UsedVramBytes: vram,
            MaxVramBytes: p.MaxVramBudgetBytes,
            DrawCalls: draws,
            MaxDrawCalls: p.MaxDrawCallsPerFrame);
    }

    /// <summary>Zera histórico de quadros e degrau dinâmico (usado em troca de perfil ou reinício de benchmark).</summary>
    public void ResetGovernor()
    {
        Array.Clear(_ring);
        Array.Clear(_scratch);
        _writeIndex = 0;
        _sampleCount = 0;
        _overBudgetSeconds = 0f;
        _underBudgetSeconds = 0f;
        CurrentP95Ms = 8.0f;
        CurrentP99Ms = 8.0f;
        LastFrameMs = 0f;
        _pendingDegradeStep = 0;
        ApplyStep(0);
    }

    private void RebuildCache(bool resetDegradeStep, bool notify)
    {
        var preset = GraphicsQualityProfiles.ForLevel(ResolvedLevel);
        var baseProfile = VisualComfortMode ? GraphicsQualityProfiles.ApplyComfortMode(preset) : preset;

        for (var step = 0; step < CacheSlots; step++)
        {
            var resolved = GraphicsQualityProfiles.ApplyDynamicDegradeStep(baseProfile, step);
            _cachedProfiles[step] = resolved;
            _cachedToonProfiles[step] = resolved.ToToonRenderProfile();
        }

        if (resetDegradeStep)
        {
            _overBudgetSeconds = 0f;
            _underBudgetSeconds = 0f;
            _pendingDegradeStep = 0;
            _activeDegradeStep = 0;
        }
        else
        {
            _pendingDegradeStep = Math.Clamp(_pendingDegradeStep, 0, GraphicsQualityProfiles.MaxDynamicDegradeStep);
            _activeDegradeStep = Math.Clamp(_activeDegradeStep, 0, GraphicsQualityProfiles.MaxDynamicDegradeStep);
        }

        var previous = ActiveProfile;
        ActiveProfile = _cachedProfiles[_activeDegradeStep];
        ActiveToonProfile = _cachedToonProfiles[_activeDegradeStep];

        if (notify && ActiveProfile != previous)
            OnActiveProfileChanged?.Invoke(ActiveProfile);
    }

    private void ApplyStep(int step)
    {
        var clamped = Math.Clamp(step, 0, GraphicsQualityProfiles.MaxDynamicDegradeStep);
        var previous = ActiveProfile;
        _activeDegradeStep = clamped;
        ActiveProfile = _cachedProfiles[clamped];
        ActiveToonProfile = _cachedToonProfiles[clamped];

        if (ActiveProfile != previous)
            OnActiveProfileChanged?.Invoke(ActiveProfile);
    }

    private void ComputePercentilesZeroAlloc(out float p95, out float p99)
    {
        var n = _sampleCount;
        if (n <= 0)
        {
            p95 = 0f;
            p99 = 0f;
            return;
        }

        Array.Copy(_ring, 0, _scratch, 0, n);

        for (var i = 1; i < n; i++)
        {
            var key = _scratch[i];
            var j = i - 1;
            while (j >= 0 && _scratch[j] > key)
            {
                _scratch[j + 1] = _scratch[j];
                j--;
            }

            _scratch[j + 1] = key;
        }

        var idx95 = Math.Clamp((int)MathF.Ceiling(0.95f * n) - 1, 0, n - 1);
        var idx99 = Math.Clamp((int)MathF.Ceiling(0.99f * n) - 1, 0, n - 1);
        p95 = _scratch[idx95];
        p99 = _scratch[idx99];
    }
}
