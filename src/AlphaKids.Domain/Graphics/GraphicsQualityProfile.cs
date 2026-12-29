using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Toon;

namespace AlphaKids.Domain.Graphics;

/// <summary>
/// Os 4 perfis estritos de qualidade gráfica e escalabilidade por hardware do Pindorama Sonora
/// (T-GDD §3 / Micro-Fase A.1): garantem 60 FPS estáveis e orçamento rígido de RAM/VRAM sem
/// descaracterizar a estética das pranchas nem tocar na Zona A de leitura/dislexia.
/// </summary>
public enum GraphicsQualityLevel
{
    /// <summary>Perfil 1 — LOW: &lt; 8 GB RAM ou vídeo integrado básico / legado / software.</summary>
    Low = 0,

    /// <summary>Perfil 2 — MÉDIO: 8 GB+ RAM sem GPU dedicada (vídeo integrado moderno).</summary>
    Medium = 1,

    /// <summary>Perfil 3 — ALTO: ≥ 8 GB RAM + GPU dedicada.</summary>
    High = 2,

    /// <summary>Perfil 4 — MUITO ALTO: ≥ 16 GB RAM + GPU dedicada de alto desempenho.</summary>
    VeryHigh = 3,
}

/// <summary>Estratégia de renderização das 4 camadas de parallax da tela inicial e cenários.</summary>
public enum ParallaxRenderMode
{
    /// <summary>Estética 4 camadas preservada em 3 passes CPU (C1+C2 pré-fundidas + C3 + C4, zero shader extra).</summary>
    CpuThreePassComposite = 0,

    /// <summary>Todas as 4 camadas ativas com vertex shader leve de brisa e ondulação.</summary>
    FourLayerLightVertexShader = 1,

    /// <summary>4 camadas completas com shader multi-harmônico de ondas costeiras em loop.</summary>
    FourLayerHarmonicWaves = 2,

    /// <summary>4 camadas em escala Master 3× com ondas completas e micro-atmosfera costeira.</summary>
    FourLayerMaster3xMicroAtmo = 3,
}

/// <summary>Modo de renderização do feixe pulsante do Farol das Vogais.</summary>
public enum LighthouseBeamMode
{
    /// <summary>Sprite aditivo simples com pulso suave em CPU (custo mínimo).</summary>
    SimpleAdditiveSprite = 0,

    /// <summary>Sprite aditivo duplo com gradiente suave.</summary>
    DualAdditiveGradient = 1,

    /// <summary>Pixel shader volumétrico completo com atenuação radial.</summary>
    VolumetricPixelShader = 2,

    /// <summary>Pixel shader volumétrico completo combinado com bloom refinado dual-Kawase.</summary>
    VolumetricShaderWithBloom = 3,
}

/// <summary>Modo de renderização da dissipação da névoa cinzenta no Mapa-Múndi.</summary>
public enum WorldMapFogMode
{
    /// <summary>Cross-fade suave de sprite pré-assado.</summary>
    PrebakedCrossFade = 0,

    /// <summary>Máscara SDF de 1 oitava na abertura de ilha.</summary>
    SdfSingleOctaveMask = 1,

    /// <summary>Shader FBM dinâmico reagindo à bússola da Lalá.</summary>
    DynamicFbmShader = 2,

    /// <summary>Shader FBM multi-oitava com partículas douradas e bloom suave.</summary>
    MultiOctaveFbmWithGoldTrail = 3,
}

/// <summary>Estratégia de residência e pré-carregamento de atlas em RAM/VRAM.</summary>
public enum MemoryPreloadStrategy
{
    /// <summary>Single-context estrito: descarrega o contexto anterior antes de alocar o próximo.</summary>
    SingleContextStrict = 0,

    /// <summary>Mantém global_ui + cast residentes e 1 contexto de cena ativo sob demanda.</summary>
    CorePlusActiveContext = 1,

    /// <summary>Mantém global_ui + cast + mapa + ilha ativa residentes em VRAM.</summary>
    CoreMapAndActiveIsland = 2,

    /// <summary>Pré-carregamento inteligente em RAM (zero loading): ilha ativa + próxima ilha em staging pool.</summary>
    SmartRamPreloadRing = 3,
}

/// <summary>Política de formato/compressão sem artefatos para atlas de textura 2D.</summary>
public enum TextureCompressionPreference
{
    /// <summary>PNG RGBA8 compacto otimizado (máxima compatibilidade em drivers OpenGL legados).</summary>
    Rgba8Only = 0,

    /// <summary>Compressão leve BC7 com fallback automático para PNG RGBA8 sem perdas.</summary>
    Bc7WithRgba8Fallback = 1,

    /// <summary>BC7 de alta precisão para camadas/personagens e RGBA8 lossless para Zona A/UI.</summary>
    Bc7HighPrecision = 2,

    /// <summary>Master 3× em BC7 de máxima precisão ou RGBA8 sem perdas (zero artefatos de bloco).</summary>
    Master3xBc7OrLossless = 3,
}

/// <summary>Resultado sem alocação da auditoria em tempo real de orçamento de RAM, VRAM e draw calls.</summary>
public readonly record struct BudgetAuditStatus(
    bool RamWithinBudget,
    bool VramWithinBudget,
    bool DrawCallsWithinBudget,
    long UsedRamBytes,
    long MaxRamBytes,
    long UsedVramBytes,
    long MaxVramBytes,
    int DrawCalls,
    int MaxDrawCalls)
{
    /// <summary>Verdadeiro somente quando RAM, VRAM e draw calls respeitam os tetos rígidos do perfil.</summary>
    public bool IsFullyCompliant => RamWithinBudget && VramWithinBudget && DrawCallsWithinBudget;
}

/// <summary>
/// Especificação imutável de um perfil de qualidade gráfica (LOW / MÉDIO / ALTO / MUITO ALTO),
/// reunindo orçamentos de RAM/VRAM, resolução interna, MSAA/SSAA de mundo, densidade de malhas 2D,
/// física XPBD com fallback pré-assado e invariantes inegociáveis da Zona A de leitura/dislexia.
/// </summary>
public sealed record GraphicsQualityProfile(
    GraphicsQualityLevel Level,
    string DisplayNamePtBr,
    int TargetFps,
    float TargetP95Ms,
    int InternalWorldWidth,
    int InternalWorldHeight,
    float WorldRenderScale,
    float MaxWorldRenderScale,
    float SupersamplingFactor,
    int WorldMsaaSamples,
    float TextureResolutionRatio,
    float ToonAtlasScale,
    TextureCompressionPreference Compression,
    int MaxRamBudgetMb,
    int MaxVramBudgetMb,
    int MaxDrawCallsPerFrame,
    int ParallaxLayerCount,
    ParallaxRenderMode ParallaxMode,
    LighthouseBeamMode LighthouseBeam,
    WorldMapFogMode WorldMapFog,
    bool PostProcessingEnabled,
    bool RefinedLightBloomEnabled,
    int MaxParticles,
    bool DeformableMesh2DEnabled,
    int LalaMeshVertexCount,
    int LalaMeshTriangleCount,
    int LalaRigidQuadCount,
    bool XpbdPhysicsEnabled,
    int XpbdSubSteps,
    int XpbdMaxParticles,
    bool UseBakedCrestFallback,
    MemoryPreloadStrategy PreloadStrategy,
    bool InkBoilEnabled,
    bool ScreenShakeEnabled,
    float MotionAmplitude,
    bool VisualComfortModeActive,
    int DynamicDegradeStep)
{
    /// <summary>
    /// Intensidade dos enfeites em movimento (respirar, balançar, pulsar): zero no Modo de Conforto Visual, onde
    /// <see cref="MotionAmplitude"/> continua em 0,35.
    /// </summary>
    public float DecorativeMotionAmplitude => VisualComfortModeActive ? 0f : Math.Clamp(MotionAmplitude, 0f, 1f);

    /// <summary>Orçamento máximo de memória de processo em bytes.</summary>
    public long MaxRamBudgetBytes => (long)MaxRamBudgetMb * 1024L * 1024L;

    /// <summary>Orçamento máximo de memória de vídeo (VRAM) em bytes.</summary>
    public long MaxVramBudgetBytes => (long)MaxVramBudgetMb * 1024L * 1024L;

    /// <summary>Invariante inviolável da Zona A: tipografia Lexend sempre em escala nativa 1.0×.</summary>
    public float ZoneARenderScale => 1.0f;

    /// <summary>Invariante inviolável da Zona A: nenhum pós-processamento de mundo (bloom/vinheta/grão) encosta na leitura.</summary>
    public bool ZoneAExcludedFromPostProcess => true;

    /// <summary>Invariante inviolável da Zona A: cartões de leitura ficam fora do FBO MSAA/SSAA de mundo (pixel 1:1).</summary>
    public bool ZoneAExcludedFromMsaaAndSsaa => true;

    /// <summary>Invariante cromático de dislexia (BDA): creme suave fixo da Zona A (<c>#FBF5E6</c>).</summary>
    public uint ZoneACreamHex => ToonPaletteTokens.ReadBackground.Rgb;

    /// <summary>Invariante cromático de dislexia (WCAG AAA 14,1:1): texto principal (<c>#2B2B2B</c>).</summary>
    public uint ZoneATextHex => ToonPaletteTokens.ReadText.Rgb;

    /// <summary>Converte o perfil para o <see cref="ToonRenderProfile"/> correspondente em sincronia.</summary>
    public ToonRenderProfile ToToonRenderProfile()
    {
        var baseToon = ToonRenderProfiles.ForTier(GraphicsQualityProfiles.ToToonTier(Level));
        var resolved = baseToon with
        {
            AtlasScale = ToonAtlasScale,
            MaxRenderScale = WorldRenderScale,
            ParallaxLayers = ParallaxLayerCount,
            MaxParticles = MaxParticles,
            InkBoil = InkBoilEnabled,
            PaperGrain = Level >= GraphicsQualityLevel.Medium && DynamicDegradeStep < 2,
            FilmGrainAndVignette = PostProcessingEnabled && !VisualComfortModeActive,
            Lighting2D = LighthouseBeam >= LighthouseBeamMode.VolumetricPixelShader,
            SecondaryMotion = XpbdPhysicsEnabled,
            ScreenShake = ScreenShakeEnabled,
            MotionAmplitude = MotionAmplitude,
            DrawCallBudget = MaxDrawCallsPerFrame,
            TextureBudgetMb = MaxVramBudgetMb,
        };

        return VisualComfortModeActive ? ToonRenderProfiles.ApplyComfort(resolved) : resolved;
    }
}

/// <summary>
/// Catálogo canônico dos 4 perfis estritos e detector determinístico de boot do <c>GraphicsQualityManager</c>
/// (T-GDD §3.2 e §3.3). Puro domínio, sem dependências de SO ou Raylib.
/// </summary>
public static class GraphicsQualityProfiles
{
    public const int CanonicalTargetFps = 60;
    public const double LowRamThresholdGb = 7.2;
    public const double VeryHighRamThresholdGb = 15.2;
    public const int LowCoreFloor = 2;
    public const int VeryHighCoreMinimum = 6;
    public const float ComfortMotionAmplitude = ToonRenderProfiles.ComfortMotionAmplitude;
    public const int MaxDynamicDegradeStep = 3;

    private static readonly GraphicsQualityProfile[] Presets =
    [
        // Perfil 1 — LOW (< 8 GB RAM ou sem GPU dedicada / Vídeo Integrado Básico / Software)
        new(
            Level: GraphicsQualityLevel.Low,
            DisplayNamePtBr: "Baixo",
            TargetFps: CanonicalTargetFps,
            TargetP95Ms: 16.67f,
            InternalWorldWidth: 1280,
            InternalWorldHeight: 720,
            WorldRenderScale: 1.0f,
            MaxWorldRenderScale: 1.0f,
            SupersamplingFactor: 1.0f,
            WorldMsaaSamples: 0,
            TextureResolutionRatio: 0.50f,
            ToonAtlasScale: 1.0f,
            Compression: TextureCompressionPreference.Rgba8Only,
            MaxRamBudgetMb: 320,
            MaxVramBudgetMb: 96,
            MaxDrawCallsPerFrame: 120,
            ParallaxLayerCount: 4,
            ParallaxMode: ParallaxRenderMode.CpuThreePassComposite,
            LighthouseBeam: LighthouseBeamMode.SimpleAdditiveSprite,
            WorldMapFog: WorldMapFogMode.PrebakedCrossFade,
            PostProcessingEnabled: false,
            RefinedLightBloomEnabled: false,
            MaxParticles: 48,
            DeformableMesh2DEnabled: false,
            LalaMeshVertexCount: 0,
            LalaMeshTriangleCount: 0,
            LalaRigidQuadCount: 12,
            XpbdPhysicsEnabled: false,
            XpbdSubSteps: 0,
            XpbdMaxParticles: 0,
            UseBakedCrestFallback: true,
            PreloadStrategy: MemoryPreloadStrategy.SingleContextStrict,
            InkBoilEnabled: false,
            ScreenShakeEnabled: true,
            MotionAmplitude: 1.0f,
            VisualComfortModeActive: false,
            DynamicDegradeStep: 0),

        // Perfil 2 — MÉDIO (8 GB+ RAM sem GPU dedicada / Vídeo Integrado Moderno)
        new(
            Level: GraphicsQualityLevel.Medium,
            DisplayNamePtBr: "Médio",
            TargetFps: CanonicalTargetFps,
            TargetP95Ms: 16.67f,
            InternalWorldWidth: 1280,
            InternalWorldHeight: 720,
            WorldRenderScale: 1.0f,
            MaxWorldRenderScale: 1.25f,
            SupersamplingFactor: 1.0f,
            WorldMsaaSamples: 0,
            TextureResolutionRatio: 0.75f,
            ToonAtlasScale: 1.5f,
            Compression: TextureCompressionPreference.Bc7WithRgba8Fallback,
            MaxRamBudgetMb: 512,
            MaxVramBudgetMb: 192,
            MaxDrawCallsPerFrame: 250,
            ParallaxLayerCount: 4,
            ParallaxMode: ParallaxRenderMode.FourLayerLightVertexShader,
            LighthouseBeam: LighthouseBeamMode.DualAdditiveGradient,
            WorldMapFog: WorldMapFogMode.SdfSingleOctaveMask,
            PostProcessingEnabled: false,
            RefinedLightBloomEnabled: false,
            MaxParticles: 200,
            DeformableMesh2DEnabled: true,
            LalaMeshVertexCount: 40,
            LalaMeshTriangleCount: 56,
            LalaRigidQuadCount: 12,
            XpbdPhysicsEnabled: true,
            XpbdSubSteps: 4,
            XpbdMaxParticles: 64,
            UseBakedCrestFallback: false,
            PreloadStrategy: MemoryPreloadStrategy.CorePlusActiveContext,
            InkBoilEnabled: true,
            ScreenShakeEnabled: true,
            MotionAmplitude: 1.0f,
            VisualComfortModeActive: false,
            DynamicDegradeStep: 0),

        // Perfil 3 — ALTO (>= 8 GB RAM + GPU Dedicada)
        new(
            Level: GraphicsQualityLevel.High,
            DisplayNamePtBr: "Alto",
            TargetFps: CanonicalTargetFps,
            TargetP95Ms: 16.67f,
            InternalWorldWidth: 1920,
            InternalWorldHeight: 1080,
            WorldRenderScale: 1.5f,
            MaxWorldRenderScale: 1.5f,
            SupersamplingFactor: 1.0f,
            WorldMsaaSamples: 4,
            TextureResolutionRatio: 1.00f,
            ToonAtlasScale: 2.0f,
            Compression: TextureCompressionPreference.Bc7HighPrecision,
            MaxRamBudgetMb: 850,
            MaxVramBudgetMb: 384,
            MaxDrawCallsPerFrame: 500,
            ParallaxLayerCount: 4,
            ParallaxMode: ParallaxRenderMode.FourLayerHarmonicWaves,
            LighthouseBeam: LighthouseBeamMode.VolumetricPixelShader,
            WorldMapFog: WorldMapFogMode.DynamicFbmShader,
            PostProcessingEnabled: true,
            RefinedLightBloomEnabled: true,
            MaxParticles: 600,
            DeformableMesh2DEnabled: true,
            LalaMeshVertexCount: 112,
            LalaMeshTriangleCount: 168,
            LalaRigidQuadCount: 12,
            XpbdPhysicsEnabled: true,
            XpbdSubSteps: 6,
            XpbdMaxParticles: 192,
            UseBakedCrestFallback: false,
            PreloadStrategy: MemoryPreloadStrategy.CoreMapAndActiveIsland,
            InkBoilEnabled: true,
            ScreenShakeEnabled: true,
            MotionAmplitude: 1.0f,
            VisualComfortModeActive: false,
            DynamicDegradeStep: 0),

        // Perfil 4 — MUITO ALTO (>= 16 GB RAM + GPU Dedicada Performance)
        new(
            Level: GraphicsQualityLevel.VeryHigh,
            DisplayNamePtBr: "Muito Alto",
            TargetFps: CanonicalTargetFps,
            TargetP95Ms: 12.0f,
            InternalWorldWidth: 2560,
            InternalWorldHeight: 1440,
            WorldRenderScale: 2.0f,
            MaxWorldRenderScale: 2.0f,
            SupersamplingFactor: 2.0f,
            WorldMsaaSamples: 8,
            TextureResolutionRatio: 1.00f,
            ToonAtlasScale: 3.0f,
            Compression: TextureCompressionPreference.Master3xBc7OrLossless,
            MaxRamBudgetMb: 1536,
            MaxVramBudgetMb: 768,
            MaxDrawCallsPerFrame: 900,
            ParallaxLayerCount: 4,
            ParallaxMode: ParallaxRenderMode.FourLayerMaster3xMicroAtmo,
            LighthouseBeam: LighthouseBeamMode.VolumetricShaderWithBloom,
            WorldMapFog: WorldMapFogMode.MultiOctaveFbmWithGoldTrail,
            PostProcessingEnabled: true,
            RefinedLightBloomEnabled: true,
            MaxParticles: 1200,
            DeformableMesh2DEnabled: true,
            LalaMeshVertexCount: 208,
            LalaMeshTriangleCount: 320,
            LalaRigidQuadCount: 12,
            XpbdPhysicsEnabled: true,
            XpbdSubSteps: 8,
            XpbdMaxParticles: 384,
            UseBakedCrestFallback: false,
            PreloadStrategy: MemoryPreloadStrategy.SmartRamPreloadRing,
            InkBoilEnabled: true,
            ScreenShakeEnabled: true,
            MotionAmplitude: 1.0f,
            VisualComfortModeActive: false,
            DynamicDegradeStep: 0),
    ];

    /// <summary>Os 4 perfis canônicos em ordem crescente (LOW → MÉDIO → ALTO → MUITO ALTO).</summary>
    public static IReadOnlyList<GraphicsQualityProfile> All => Presets;

    /// <summary>Retorna o perfil imutável correspondente a um nível concreto.</summary>
    public static GraphicsQualityProfile ForLevel(GraphicsQualityLevel level) =>
        Presets[Math.Clamp((int)level, 0, Presets.Length - 1)];

    /// <summary>
    /// Regra determinística de detecção automática no boot (T-GDD §3.3):
    /// 1. RAM &lt; 7,2 GB ou GPU legada/software ou ≤ 2 núcleos → LOW;
    /// 2. GPU integrada (8 GB+ RAM) → MÉDIO;
    /// 3. GPU dedicada Performance + RAM ≥ 15,2 GB + ≥ 6 núcleos → MUITO ALTO;
    /// 4. Demais GPUs dedicadas com RAM ≥ 7,2 GB → ALTO.
    /// </summary>
    public static GraphicsQualityLevel ResolveBootQualityProfile(HardwareCapabilities caps)
    {
        ArgumentNullException.ThrowIfNull(caps);

        var ramGb = double.IsFinite(caps.TotalRamGb) ? Math.Max(0.5, caps.TotalRamGb) : 8.0;
        var cores = Math.Max(1, caps.LogicalCpuCores);
        var gpuClass = HardwareTierAdvisor.ClassifyGpu(caps.GpuRenderer, caps.GpuVendor);
        var isIntegrated = HardwareTierAdvisor.IsIntegratedOrSoftware(caps.GpuRenderer, caps.GpuVendor);

        if (ramGb < LowRamThresholdGb || gpuClass == GpuClass.LegacyOrSoftware || cores <= LowCoreFloor)
            return GraphicsQualityLevel.Low;

        if (isIntegrated)
            return GraphicsQualityLevel.Medium;

        if (ramGb >= VeryHighRamThresholdGb && gpuClass == GpuClass.PerformanceDiscrete && cores >= VeryHighCoreMinimum)
            return GraphicsQualityLevel.VeryHigh;

        return GraphicsQualityLevel.High;
    }

    /// <summary>Converte o enum persistido <see cref="GraphicsQualityTier"/> em nível concreto (ou <c>null</c> para Auto).</summary>
    public static GraphicsQualityLevel? TryFromTier(GraphicsQualityTier tier) => tier switch
    {
        GraphicsQualityTier.Low => GraphicsQualityLevel.Low,
        GraphicsQualityTier.Medium => GraphicsQualityLevel.Medium,
        GraphicsQualityTier.High => GraphicsQualityLevel.High,
        GraphicsQualityTier.Ultra => GraphicsQualityLevel.VeryHigh,
        _ => null,
    };

    /// <summary>Converte nível concreto no enum persistido <see cref="GraphicsQualityTier"/>.</summary>
    public static GraphicsQualityTier ToTier(GraphicsQualityLevel level) => level switch
    {
        GraphicsQualityLevel.Low => GraphicsQualityTier.Low,
        GraphicsQualityLevel.Medium => GraphicsQualityTier.Medium,
        GraphicsQualityLevel.High => GraphicsQualityTier.High,
        GraphicsQualityLevel.VeryHigh => GraphicsQualityTier.Ultra,
        _ => GraphicsQualityTier.Medium,
    };

    /// <summary>Mapeia 1:1 para o <see cref="ToonRenderTier"/> do pipeline Toon 2D.</summary>
    public static ToonRenderTier ToToonTier(GraphicsQualityLevel level) => level switch
    {
        GraphicsQualityLevel.Low => ToonRenderTier.Essential,
        GraphicsQualityLevel.Medium => ToonRenderTier.Standard,
        GraphicsQualityLevel.High => ToonRenderTier.Rich,
        GraphicsQualityLevel.VeryHigh => ToonRenderTier.Showcase,
        _ => ToonRenderTier.Standard,
    };

    /// <summary>
    /// Aplica o Modo Conforto Visual / Dislexia de forma estritamente ortogonal aos 4 perfis:
    /// zera tremor de câmera, fervura de linha, pós-processamento e bloom, reduz amplitude para 35%,
    /// mantendo 100% intactos a resolução de texturas, escala de atlas, MSAA/SSAA e densidade de malhas.
    /// </summary>
    public static GraphicsQualityProfile ApplyComfortMode(GraphicsQualityProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return profile with
        {
            VisualComfortModeActive = true,
            ScreenShakeEnabled = false,
            InkBoilEnabled = false,
            PostProcessingEnabled = false,
            RefinedLightBloomEnabled = false,
            MotionAmplitude = Math.Min(profile.MotionAmplitude, ComfortMotionAmplitude),
            LighthouseBeam = profile.LighthouseBeam == LighthouseBeamMode.VolumetricShaderWithBloom
                ? LighthouseBeamMode.VolumetricPixelShader
                : profile.LighthouseBeam,
        };
    }

    /// <summary>
    /// Aplica um degrau (0..3) do governador dinâmico Performance-First sem nunca alterar
    /// a Zona A de leitura nem disparar recargas bruscas de atlas no meio da sessão.
    /// </summary>
    public static GraphicsQualityProfile ApplyDynamicDegradeStep(GraphicsQualityProfile baseProfile, int degradeStep)
    {
        ArgumentNullException.ThrowIfNull(baseProfile);
        var step = Math.Clamp(degradeStep, 0, MaxDynamicDegradeStep);
        if (step == 0)
            return baseProfile with { DynamicDegradeStep = 0 };

        var p = baseProfile with { DynamicDegradeStep = step };

        if (step >= 1)
        {
            p = p with
            {
                RefinedLightBloomEnabled = false,
                InkBoilEnabled = false,
                MaxParticles = Math.Max(32, (int)MathF.Round(baseProfile.MaxParticles * 0.70f)),
                LighthouseBeam = p.LighthouseBeam == LighthouseBeamMode.VolumetricShaderWithBloom
                    ? LighthouseBeamMode.VolumetricPixelShader
                    : p.LighthouseBeam,
            };
        }

        if (step >= 2)
        {
            p = p with
            {
                PostProcessingEnabled = false,
                MaxParticles = Math.Max(32, baseProfile.MaxParticles / 2),
                LighthouseBeam = p.LighthouseBeam switch
                {
                    LighthouseBeamMode.VolumetricShaderWithBloom => LighthouseBeamMode.DualAdditiveGradient,
                    LighthouseBeamMode.VolumetricPixelShader => LighthouseBeamMode.DualAdditiveGradient,
                    _ => LighthouseBeamMode.SimpleAdditiveSprite,
                },
                WorldMapFog = p.WorldMapFog switch
                {
                    WorldMapFogMode.MultiOctaveFbmWithGoldTrail => WorldMapFogMode.SdfSingleOctaveMask,
                    WorldMapFogMode.DynamicFbmShader => WorldMapFogMode.SdfSingleOctaveMask,
                    _ => WorldMapFogMode.PrebakedCrossFade,
                },
                XpbdSubSteps = p.XpbdPhysicsEnabled ? Math.Min(p.XpbdSubSteps, 4) : 0,
            };
        }

        if (step >= 3)
        {
            p = p with
            {
                PostProcessingEnabled = false,
                RefinedLightBloomEnabled = false,
                MaxParticles = Math.Min(baseProfile.MaxParticles, 48),
                LighthouseBeam = LighthouseBeamMode.SimpleAdditiveSprite,
                WorldMapFog = WorldMapFogMode.PrebakedCrossFade,
                XpbdPhysicsEnabled = false,
                XpbdSubSteps = 0,
                XpbdMaxParticles = 0,
                UseBakedCrestFallback = true,
            };
        }

        return baseProfile.VisualComfortModeActive ? ApplyComfortMode(p) with { DynamicDegradeStep = step } : p;
    }
}
