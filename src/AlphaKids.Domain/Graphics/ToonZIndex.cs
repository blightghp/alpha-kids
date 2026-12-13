namespace AlphaKids.Domain.Graphics;

/// <summary>
/// As 12 faixas canônicas de Z-Index (0..1100) do pipeline Toon 2D (T-GDD §2.3 / Micro-Fase A.2).
/// As faixas 0..799 pertencem ao FBO de mundo (MSAA/SSAA e pós-processo opcional);
/// as faixas 800..1100 (Zona A de leitura/dislexia, HUD infantil e legendas) rodam
/// estritamente fora do FBO de mundo, em escala nativa 1.0× sem pós-processamento.
/// </summary>
public enum ToonZBand
{
    /// <summary>Z 0..99 (Pass 1): Céu, sol, horizonte marítimo e textura de papel artesanal.</summary>
    ParallaxSkyBackdrop = 0,

    /// <summary>Z 100..199 (Pass 1): Promontório, Farol das Vogais e veleiros distantes.</summary>
    ParallaxMidBackground = 1,

    /// <summary>Z 200..299 (Pass 2): Píer, ondas em loop, jangadas e interior de caverna secreta.</summary>
    ParallaxMidground = 2,

    /// <summary>Z 300..399 (Pass 2): Terreno modular 32×32, rampas, andaimes e blocos móveis.</summary>
    ModularStageGrid = 3,

    /// <summary>Z 400..499 (Pass 2): Props interativos, placas, alavancas, lentes, castelos e NPCs.</summary>
    InteractivePropsAndNpcs = 4,

    /// <summary>Z 500..599 (Pass 2): Protagonista Lalá Rig 2D (sombra 500, corpo/bússola/asas/topete 520..580).</summary>
    ProtagonistLalaRig = 5,

    /// <summary>Z 600..699 (Pass 2): Primeiro plano (coqueiros ao vento, Tico, notas musicais e brisa FlowField).</summary>
    ParallaxForegroundAndFx = 6,

    /// <summary>Z 700..749 (Pass 3): Iluminação atmosférica 2D (feixe do farol, brilho da bússola e névoa do mapa).</summary>
    AtmosphericLighting2D = 7,

    /// <summary>Z 750..799 (Pass 3.5): Pós-processo cinematográfico de mundo (encerra o FBO de mundo aqui).</summary>
    WorldPostProcess = 8,

    /// <summary>Z 800..899 (Pass 4 — ZONA A INVIOLÁVEL): Cartões ToonZoneA (#FBF5E6), placa de sílabas e balões.</summary>
    ZoneAReadingSurface = 9,

    /// <summary>Z 900..999 (Pass 4 — NATIVO 1:1): HUD infantil, retratos dourados e botões touch ≥ 96 px.</summary>
    ChildHudAndControls = 10,

    /// <summary>Z 1000..1100 (Pass 5 — NATIVO 1:1): Legendas sincronizadas WCAG AAA, íris e telemetria F3.</summary>
    SubtitlesIrisAndTelemetry = 11,
}

/// <summary>Metadados canônicos de uma faixa de Z-Index do <c>ToonStage</c>.</summary>
public sealed record ToonZBandSpec(
    ToonZBand Band,
    int MinZ,
    int MaxZ,
    int PassOrder,
    bool IsWorldPass,
    bool AffectedByWorldPostProcess)
{
    /// <summary>Verdadeiro quando a faixa está estruturalmente protegida contra MSAA/SSAA e pós-processo de mundo.</summary>
    public bool IsZoneANativeProtected => !IsWorldPass && !AffectedByWorldPostProcess;
}

/// <summary>
/// Catálogo e validador puro das 12 faixas canônicas de Z-Index (0..1100) do pipeline Toon 2D (T-GDD §2.3).
/// </summary>
public static class ToonZIndex
{
    public const int MinAllowed = 0;
    public const int MaxAllowed = 1100;

    /// <summary>Último Z-Index dentro do palco de mundo (Pass 1..3.5).</summary>
    public const int WorldMaxZ = 799;

    /// <summary>Último Z-Index de conteúdo de mundo antes do Pass 3.5 (pós-processo).</summary>
    public const int WorldPrePostProcessMaxZ = 749;

    /// <summary>Início do Pass 3.5 (pós-processo opcional de mundo).</summary>
    public const int WorldPostProcessMinZ = 750;

    /// <summary>Fronteira arquitetural intransponível: Z ≥ 800 pertence exclusivamente ao Pass 4/5 nativo 1.0×.</summary>
    public const int ZoneANativeBoundaryZ = 800;

    /// <summary>Início do Pass 5 (legendas sincronizadas, transição de íris e telemetria F3).</summary>
    public const int SubtitlesPassMinZ = 1000;

    // Âncoras canônicas de conveniência para cenas do Bloco B–D.
    public const int SkyBackdrop = 10;
    public const int LighthouseMidBg = 120;
    public const int PierAndWavesMid = 220;
    public const int TileGridBase = 320;
    public const int PropsAndNpcs = 420;
    public const int LalaGroundShadow = 500;
    public const int LalaRigBody = 540;
    public const int ForegroundPalmsAndNotes = 640;
    public const int LighthouseBeamAndFog = 710;
    public const int WorldPostFxSlot = 760;
    public const int ZoneACardSurface = 820;
    public const int ChildHudLayer = 920;
    public const int SubtitlesCaptionLayer = 1020;
    public const int IrisTransitionLayer = 1060;
    public const int TelemetryOverlayLayer = 1090;

    private static readonly ToonZBandSpec[] Bands =
    [
        new(ToonZBand.ParallaxSkyBackdrop, 0, 99, PassOrder: 10, IsWorldPass: true, AffectedByWorldPostProcess: true),
        new(ToonZBand.ParallaxMidBackground, 100, 199, PassOrder: 10, IsWorldPass: true, AffectedByWorldPostProcess: true),
        new(ToonZBand.ParallaxMidground, 200, 299, PassOrder: 20, IsWorldPass: true, AffectedByWorldPostProcess: true),
        new(ToonZBand.ModularStageGrid, 300, 399, PassOrder: 20, IsWorldPass: true, AffectedByWorldPostProcess: true),
        new(ToonZBand.InteractivePropsAndNpcs, 400, 499, PassOrder: 20, IsWorldPass: true, AffectedByWorldPostProcess: true),
        new(ToonZBand.ProtagonistLalaRig, 500, 599, PassOrder: 20, IsWorldPass: true, AffectedByWorldPostProcess: true),
        new(ToonZBand.ParallaxForegroundAndFx, 600, 699, PassOrder: 20, IsWorldPass: true, AffectedByWorldPostProcess: true),
        new(ToonZBand.AtmosphericLighting2D, 700, 749, PassOrder: 30, IsWorldPass: true, AffectedByWorldPostProcess: true),
        new(ToonZBand.WorldPostProcess, 750, 799, PassOrder: 35, IsWorldPass: true, AffectedByWorldPostProcess: true),
        new(ToonZBand.ZoneAReadingSurface, 800, 899, PassOrder: 40, IsWorldPass: false, AffectedByWorldPostProcess: false),
        new(ToonZBand.ChildHudAndControls, 900, 999, PassOrder: 40, IsWorldPass: false, AffectedByWorldPostProcess: false),
        new(ToonZBand.SubtitlesIrisAndTelemetry, 1000, 1100, PassOrder: 50, IsWorldPass: false, AffectedByWorldPostProcess: false),
    ];

    /// <summary>Todas as 12 faixas canônicas em ordem estritamente crescente de Z-Index.</summary>
    public static IReadOnlyList<ToonZBandSpec> AllBands => Bands;

    /// <summary>Retorna a especificação de uma faixa pelo enum.</summary>
    public static ToonZBandSpec ForBand(ToonZBand band) => Bands[(int)band];

    /// <summary>Verdadeiro quando <paramref name="zIndex"/> está dentro da faixa canônica 0..1100.</summary>
    public static bool IsValid(int zIndex) => zIndex is >= MinAllowed and <= MaxAllowed;

    /// <summary>Verdadeiro quando o Z-Index pertence aos passes de mundo (0..799).</summary>
    public static bool IsWorld(int zIndex) => zIndex is >= MinAllowed and <= WorldMaxZ;

    /// <summary>Verdadeiro quando o Z-Index pertence à área nativa 1.0× protegida (Zona A, HUD ou Legendas: 800..1100).</summary>
    public static bool IsZoneANativeProtected(int zIndex) => zIndex is >= ZoneANativeBoundaryZ and <= MaxAllowed;

    /// <summary>Classifica um Z-Index (0..1100) em sua faixa canônica sem alocações.</summary>
    public static ToonZBand Classify(int zIndex) => zIndex switch
    {
        < MinAllowed or > MaxAllowed => throw new ArgumentOutOfRangeException(nameof(zIndex), zIndex, $"Z-Index fora da faixa canônica {MinAllowed}..{MaxAllowed}."),
        <= 99 => ToonZBand.ParallaxSkyBackdrop,
        <= 199 => ToonZBand.ParallaxMidBackground,
        <= 299 => ToonZBand.ParallaxMidground,
        <= 399 => ToonZBand.ModularStageGrid,
        <= 499 => ToonZBand.InteractivePropsAndNpcs,
        <= 599 => ToonZBand.ProtagonistLalaRig,
        <= 699 => ToonZBand.ParallaxForegroundAndFx,
        <= 749 => ToonZBand.AtmosphericLighting2D,
        <= 799 => ToonZBand.WorldPostProcess,
        <= 899 => ToonZBand.ZoneAReadingSurface,
        <= 999 => ToonZBand.ChildHudAndControls,
        _ => ToonZBand.SubtitlesIrisAndTelemetry,
    };
}

/// <summary>
/// Plano determinístico de alocação do FBO de mundo (Pass 1..3.5) derivado do <see cref="GraphicsQualityProfile"/>
/// (Micro-Fase A.2 / T-GDD §3.3). Garante:
/// 1) 0 B de FBO extra no Perfil LOW;
/// 2) ≤ 18 MB de FBO extra no Perfil MÉDIO;
/// 3) MSAA 4x (ALTO) e MSAA 8x / SSAA 2.0× (MUITO ALTO) confinados exclusivamente ao palco de mundo;
/// 4) Zona A (Pass 4/5) sempre em escala nativa 1.0×, MSAA 0x e 100% isolada de pós-processamento.
/// </summary>
public readonly record struct WorldFboAllocationPlan(
    GraphicsQualityLevel Level,
    bool UsesOffscreenWorldFbo,
    int WorldWidth,
    int WorldHeight,
    int WorldMsaaSamples,
    float WorldSupersamplingFactor,
    bool PostProcessEnabledOnWorld,
    int BloomPingPongTargets,
    long EstimatedExtraFboVramBytes)
{
    /// <summary>Teto de FBO extra exigido pelo DoD de A.2 no Perfil MÉDIO (18 MB).</summary>
    public const long MediumExtraFboBudgetBytes = 18L * 1024L * 1024L;

    /// <summary>Invariante inviolável: Zona A sempre compõe em 1.0× nativo.</summary>
    public float ZoneAScale => 1.0f;

    /// <summary>Invariante inviolável: Zona A nunca entra no FBO multisampled/supersampled de mundo.</summary>
    public int ZoneAMsaaSamples => 0;

    /// <summary>Invariante inviolável: pós-processo de mundo (Pass 3.5) jamais atinge a Zona A.</summary>
    public bool PostProcessAppliedToZoneA => false;

    /// <summary>Verdadeiro quando a Zona A está isolada pixel-a-pixel do FBO de mundo.</summary>
    public bool ZoneAIsolatedFromWorldFbo => ZoneAMsaaSamples == 0 && !PostProcessAppliedToZoneA && ZoneAScale == 1.0f;

    /// <summary>Calcula o plano exato de FBOs de mundo e estimativa de VRAM extra a partir do perfil de qualidade.</summary>
    public static WorldFboAllocationPlan ForProfile(GraphicsQualityProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var postOnWorld = profile.PostProcessingEnabled && !profile.VisualComfortModeActive;

        // Perfil LOW: 0 B de FBO extra — desenha o mundo diretamente no alvo virtual nativo.
        if (profile.Level == GraphicsQualityLevel.Low)
        {
            return new WorldFboAllocationPlan(
                Level: GraphicsQualityLevel.Low,
                UsesOffscreenWorldFbo: false,
                WorldWidth: profile.InternalWorldWidth,
                WorldHeight: profile.InternalWorldHeight,
                WorldMsaaSamples: 0,
                WorldSupersamplingFactor: 1.0f,
                PostProcessEnabledOnWorld: false,
                BloomPingPongTargets: 0,
                EstimatedExtraFboVramBytes: 0L);
        }

        var w = Math.Max(1, profile.InternalWorldWidth);
        var h = Math.Max(1, profile.InternalWorldHeight);
        var msaa = Math.Max(0, profile.WorldMsaaSamples);
        var bloomTargets = (postOnWorld && profile.RefinedLightBloomEnabled) ? 2 : 0;

        // Cor RGBA8 resolvida + renderbuffer MSAA (se houver) + ping-pong meia-resolução de bloom (se ativo).
        long resolveColorBytes = (long)w * h * 4L;
        long msaaBytes = msaa > 1 ? (long)w * h * 4L * msaa : 0L;
        long bloomBytes = bloomTargets > 0 ? (long)(w / 2) * (h / 2) * 4L * bloomTargets : 0L;

        return new WorldFboAllocationPlan(
            Level: profile.Level,
            UsesOffscreenWorldFbo: true,
            WorldWidth: w,
            WorldHeight: h,
            WorldMsaaSamples: msaa,
            WorldSupersamplingFactor: profile.SupersamplingFactor,
            PostProcessEnabledOnWorld: postOnWorld,
            BloomPingPongTargets: bloomTargets,
            EstimatedExtraFboVramBytes: resolveColorBytes + msaaBytes + bloomBytes);
    }
}
