namespace AlphaKids.Domain.Progress;

/// <summary>Detected local GPU performance class (ADR-0011).</summary>
public enum GpuClass
{
    /// <summary>Software renderer, very old integrated graphics (&lt; UHD 600), or ultra-low-power netbook GPU.</summary>
    LegacyOrSoftware = 0,

    /// <summary>Baseline integrated GPU (Intel UHD 600/620/630, Vega 3/8 integrated, mobile iGPU) — official Medium tier.</summary>
    BaselineIntegrated = 1,

    /// <summary>Modern high-throughput integrated GPU (Iris Xe, Radeon 680M/780M/890M) or entry discrete GPU (GTX 1650, RTX 3050).</summary>
    ModernIntegratedOrEntryDiscrete = 2,

    /// <summary>Performance discrete GPU (RTX 3060+/40xx/50xx, RX 6600+/7xxx/9xxx, Arc A750+/B580).</summary>
    PerformanceDiscrete = 3,
}

/// <summary>Snapshot of host hardware capabilities used to auto-tune rendering, diorama, and AI budgets.</summary>
public sealed record HardwareCapabilities(
    double TotalRamGb,
    int LogicalCpuCores,
    string GpuRenderer,
    string GpuVendor = "",
    string GlVersion = "");

/// <summary>
/// Concrete per-feature graphics configuration produced from the active preset, optional user overrides,
/// and the live Performance-First Dynamic Quality Governor (ADR-0011).
/// 2D Lexend typography, reading contrast, input responsiveness, and voice audio are NEVER degraded.
/// </summary>
public sealed record GraphicsFeatureSet(
    GraphicsQualityTier EffectiveTier,
    float RenderScale,
    int BackdropLayers,
    int BackdropCacheWidth,
    int BackdropCacheHeight,
    bool CastShadows,
    bool WaterReflections,
    bool AtmosphericEffects,
    bool MicroAtmosphere,
    bool RadianceCascadesEnabled,
    int RadianceWidth,
    int RadianceHeight,
    int RadianceCascadeCount,
    bool XpbdPhysicsEnabled,
    int XpbdSubSteps,
    bool AmbientFaunaEnabled,
    float FaunaDensityMultiplier,
    int MaterialAtlasSize,
    bool UseRealTimeNeuralShader,
    int Max3DIslandTriangles,
    int MaxOceanOctaves,
    bool Enable3DTaa,
    bool UseMsaa4x,
    int DynamicDownshiftLevel);

/// <summary>
/// Concrete runtime budget derived for the host machine, ensuring smooth 60 FPS operation on
/// 8 GB RAM systems with integrated GPUs (official <see cref="GraphicsQualityTier.Medium"/> baseline)
/// while scaling down gracefully to <see cref="GraphicsQualityTier.Low"/> and scaling up richly to
/// <see cref="GraphicsQualityTier.High"/> and <see cref="GraphicsQualityTier.Ultra"/>.
/// </summary>
public sealed record ResolvedHardwareProfile(
    GraphicsQualityTier EffectiveTier,
    GpuClass DetectedGpuClass,
    string DetectedGpuLabel,
    GraphicsFeatureSet BaseFeatures,
    float RenderScale,
    bool UseMsaa4x,
    bool UseRealTimeNeuralShader,
    int MaterialAtlasSize,
    bool AllowLocalLlm270M,
    bool AllowLocalLlm1B,
    int RecommendedLlmThreads,
    bool IsIntegratedOrSoftwareGpu,
    string SummaryLabel);

/// <summary>
/// Deterministic hardware advisor &amp; GPU classifier (pure Domain, zero OS dependency) implementing ADR-0011.
/// </summary>
public static class HardwareTierAdvisor
{
    private static readonly string[] SoftwareOrLegacyMarkers =
    [
        "microsoft basic",
        "llvmpipe",
        "swiftshader",
        "software",
        "gdi generic",
        "intel(r) gma",
        "hd graphics 2000",
        "hd graphics 2500",
        "hd graphics 3000",
        "hd graphics 4000",
        "hd graphics 4400",
        "hd graphics 4600",
        "hd graphics 500",
        "hd graphics 505",
        "hd graphics 510",
        "hd graphics 515",
        "hd graphics 520",
        "hd graphics 530",
        "hd graphics 610",
        "radeon r2",
        "radeon r3",
        "radeon r4",
        "radeon r5",
        "vega 2",
        "vega 3",
    ];

    private static readonly string[] PerformanceDiscreteMarkers =
    [
        "rtx 2060", "rtx 2070", "rtx 2080", "titan rtx",
        "rtx 3060", "rtx 3070", "rtx 3080", "rtx 3090",
        "rtx 4060", "rtx 4070", "rtx 4080", "rtx 4090",
        "rtx 5060", "rtx 5070", "rtx 5080", "rtx 5090",
        "gtx 1070", "gtx 1080", "gtx 1660",
        "rx 5600", "rx 5700", "rx 6600", "rx 6650", "rx 6700", "rx 6750", "rx 6800", "rx 6900", "rx 6950",
        "rx 7600", "rx 7700", "rx 7800", "rx 7900", "rx 9060", "rx 9070",
        "arc a750", "arc a770", "arc b570", "arc b580",
        "quadro rtx", "rtx a2000", "rtx a4000", "rtx a5000", "rtx a6000",
        "radeon pro w",
    ];

    private static readonly string[] ModernIgpuOrEntryDiscreteMarkers =
    [
        "iris(r) xe",
        "iris xe",
        "iris plus",
        "arc(tm) graphics",
        "radeon 660m",
        "radeon 680m",
        "radeon 740m",
        "radeon 760m",
        "radeon 780m",
        "radeon 880m",
        "radeon 890m",
        "gtx 1050", "gtx 1060", "gtx 1650", "gtx 1630",
        "rtx 2050", "rtx 3050", "rtx 4050",
        "geforce mx",
        "rx 550", "rx 560", "rx 570", "rx 580", "rx 590", "rx 5500", "rx 6400", "rx 6500",
        "arc a310", "arc a380", "arc a580",
        "geforce", "rtx", "gtx", "quadro", "radeon rx", "radeon pro",
    ];

    private static readonly string[] BaselineIntegratedMarkers =
    [
        "intel",
        "uhd",
        "hd graphics",
        "iris",
        "vega",
        "radeon(tm) graphics",
        "radeon graphics",
        "mali",
        "adreno",
    ];

    public static GpuClass ClassifyGpu(string? gpuRenderer, string? gpuVendor = null)
    {
        var rawCombined = string.IsNullOrWhiteSpace(gpuVendor)
            ? (gpuRenderer ?? string.Empty)
            : $"{gpuVendor} {gpuRenderer}";

        if (string.IsNullOrWhiteSpace(rawCombined))
            return GpuClass.BaselineIntegrated; // Conservative baseline for unknown GPU

        // Strip trademark suffixes & collapse whitespace so "Arc(TM) B580" and "Iris(R) Xe" match reliably (SEC-22)
        var combined = SanitizeGpuText(rawCombined);

        foreach (var marker in SoftwareOrLegacyMarkers)
        {
            if (combined.Contains(marker, StringComparison.OrdinalIgnoreCase))
                return GpuClass.LegacyOrSoftware;
        }

        foreach (var marker in PerformanceDiscreteMarkers)
        {
            if (combined.Contains(marker, StringComparison.OrdinalIgnoreCase))
                return GpuClass.PerformanceDiscrete;
        }

        foreach (var marker in ModernIgpuOrEntryDiscreteMarkers)
        {
            if (combined.Contains(marker, StringComparison.OrdinalIgnoreCase))
                return GpuClass.ModernIntegratedOrEntryDiscrete;
        }

        foreach (var marker in BaselineIntegratedMarkers)
        {
            if (combined.Contains(marker, StringComparison.OrdinalIgnoreCase))
                return GpuClass.BaselineIntegrated;
        }

        return GpuClass.BaselineIntegrated;
    }

    public static bool IsIntegratedOrSoftware(string? gpuRenderer, string? gpuVendor = null)
    {
        var cls = ClassifyGpu(gpuRenderer, gpuVendor);
        if (cls is GpuClass.LegacyOrSoftware or GpuClass.BaselineIntegrated)
            return true;

        if (cls == GpuClass.PerformanceDiscrete)
            return false;

        // ModernIntegratedOrEntryDiscrete: distinguish Iris Xe / Radeon 680M-890M / Arc integrated from GTX/RTX/RX
        var text = gpuRenderer ?? string.Empty;
        return text.Contains("iris", StringComparison.OrdinalIgnoreCase)
            || text.Contains("660m", StringComparison.OrdinalIgnoreCase)
            || text.Contains("680m", StringComparison.OrdinalIgnoreCase)
            || text.Contains("740m", StringComparison.OrdinalIgnoreCase)
            || text.Contains("760m", StringComparison.OrdinalIgnoreCase)
            || text.Contains("780m", StringComparison.OrdinalIgnoreCase)
            || text.Contains("880m", StringComparison.OrdinalIgnoreCase)
            || text.Contains("890m", StringComparison.OrdinalIgnoreCase)
            || text.Contains("arc(tm) graphics", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Formats a concise, PII-free, control-char-sanitized GPU label for SettingsScene and --perf HUD (SEC-22).</summary>
    public static string FormatGpuLabel(string? gpuRenderer, string? gpuVendor = null)
    {
        var raw = !string.IsNullOrWhiteSpace(gpuRenderer) ? gpuRenderer : (gpuVendor ?? string.Empty);
        var cleaned = SanitizeGpuText(raw);
        if (string.IsNullOrWhiteSpace(cleaned))
            return "GPU Integrada Padrão";

        return cleaned.Length > 34 ? cleaned[..34].TrimEnd() + "…" : cleaned;
    }

    private static string SanitizeGpuText(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        var stripped = raw
            .Replace("(R)", "", StringComparison.OrdinalIgnoreCase)
            .Replace("(TM)", "", StringComparison.OrdinalIgnoreCase)
            .Replace("/PCIe/SSE2", "", StringComparison.OrdinalIgnoreCase);

        Span<char> buf = stackalloc char[Math.Min(stripped.Length, 160)];
        var len = 0;
        var prevSpace = false;
        for (var i = 0; i < stripped.Length && len < buf.Length; i++)
        {
            var ch = stripped[i];
            if (char.IsControl(ch))
                continue;
            if (char.IsWhiteSpace(ch))
            {
                if (!prevSpace && len > 0)
                {
                    buf[len++] = ' ';
                    prevSpace = true;
                }
            }
            else
            {
                buf[len++] = ch;
                prevSpace = false;
            }
        }

        return new string(buf[..len]).Trim();
    }

    /// <summary>
    /// Pre-window heuristic using RAM and CPU cores alone (used before OpenGL context creation to decide MSAA).
    /// MSAA 4x is strictly reserved for Ultra-class high-RAM multi-core systems; Medium/High rely on analytical SDF AA + 3D TAA.
    /// </summary>
    public static bool ShouldEnableMsaaAtStartup(double totalRamGb, int logicalCores) =>
        totalRamGb >= 15.0 && logicalCores >= 8;

    /// <summary>Builds the canonical feature set for an explicit concrete tier (Low / Medium / High / Ultra).</summary>
    public static GraphicsFeatureSet BuildPresetFeatures(GraphicsQualityTier concreteTier, bool isIntegratedOrSoftwareGpu) =>
        concreteTier switch
        {
            GraphicsQualityTier.Low => new GraphicsFeatureSet(
                EffectiveTier: GraphicsQualityTier.Low,
                RenderScale: 1.0f,
                BackdropLayers: 3,
                BackdropCacheWidth: 960,
                BackdropCacheHeight: 540,
                CastShadows: false,
                WaterReflections: false,
                AtmosphericEffects: false,
                MicroAtmosphere: false,
                RadianceCascadesEnabled: false,
                RadianceWidth: 0,
                RadianceHeight: 0,
                RadianceCascadeCount: 0,
                XpbdPhysicsEnabled: true,
                XpbdSubSteps: 2,
                AmbientFaunaEnabled: true,
                FaunaDensityMultiplier: 0.40f,
                MaterialAtlasSize: 256,
                UseRealTimeNeuralShader: false,
                Max3DIslandTriangles: 6_000,
                MaxOceanOctaves: 0,
                Enable3DTaa: false,
                UseMsaa4x: false,
                DynamicDownshiftLevel: 0),

            GraphicsQualityTier.Medium => new GraphicsFeatureSet(
                EffectiveTier: GraphicsQualityTier.Medium,
                RenderScale: 1.0f,
                BackdropLayers: 5,
                BackdropCacheWidth: 1280,
                BackdropCacheHeight: 720,
                CastShadows: true,
                WaterReflections: false,
                AtmosphericEffects: false,
                MicroAtmosphere: false,
                RadianceCascadesEnabled: true,
                RadianceWidth: 320,
                RadianceHeight: 180,
                RadianceCascadeCount: 3,
                XpbdPhysicsEnabled: true,
                XpbdSubSteps: 4,
                AmbientFaunaEnabled: true,
                FaunaDensityMultiplier: 1.00f,
                MaterialAtlasSize: 512,
                UseRealTimeNeuralShader: false,
                Max3DIslandTriangles: 10_000,
                MaxOceanOctaves: 2,
                Enable3DTaa: false,
                UseMsaa4x: false,
                DynamicDownshiftLevel: 0),

            GraphicsQualityTier.High => new GraphicsFeatureSet(
                EffectiveTier: GraphicsQualityTier.High,
                RenderScale: 1.25f,
                BackdropLayers: 6,
                BackdropCacheWidth: 1600,
                BackdropCacheHeight: 900,
                CastShadows: true,
                WaterReflections: true,
                AtmosphericEffects: true,
                MicroAtmosphere: false,
                RadianceCascadesEnabled: true,
                RadianceWidth: 480,
                RadianceHeight: 270,
                RadianceCascadeCount: 3,
                XpbdPhysicsEnabled: true,
                XpbdSubSteps: 4,
                AmbientFaunaEnabled: true,
                FaunaDensityMultiplier: 1.35f,
                MaterialAtlasSize: 1024,
                UseRealTimeNeuralShader: false,
                Max3DIslandTriangles: 18_000,
                MaxOceanOctaves: 3,
                Enable3DTaa: true,
                UseMsaa4x: false,
                DynamicDownshiftLevel: 0),

            GraphicsQualityTier.Ultra => new GraphicsFeatureSet(
                EffectiveTier: GraphicsQualityTier.Ultra,
                RenderScale: 1.5f,
                BackdropLayers: 6,
                BackdropCacheWidth: 1920,
                BackdropCacheHeight: 1080,
                CastShadows: true,
                WaterReflections: true,
                AtmosphericEffects: true,
                MicroAtmosphere: true,
                RadianceCascadesEnabled: true,
                RadianceWidth: 640,
                RadianceHeight: 360,
                RadianceCascadeCount: 4,
                XpbdPhysicsEnabled: true,
                XpbdSubSteps: 4,
                AmbientFaunaEnabled: true,
                FaunaDensityMultiplier: 1.60f,
                MaterialAtlasSize: 1024,
                UseRealTimeNeuralShader: !isIntegratedOrSoftwareGpu,
                Max3DIslandTriangles: 24_000,
                MaxOceanOctaves: 4,
                Enable3DTaa: true,
                UseMsaa4x: !isIntegratedOrSoftwareGpu,
                DynamicDownshiftLevel: 0),

            _ => BuildPresetFeatures(GraphicsQualityTier.Medium, isIntegratedOrSoftwareGpu),
        };

    /// <summary>
    /// Applies user per-feature overrides and the live Performance-First Dynamic Quality Governor downshift
    /// (levels 0..4 from <see cref="Simulation.AdaptiveFramePacer"/>) without ever touching 2D typography or audio.
    /// </summary>
    public static GraphicsFeatureSet ApplyOverridesAndDynamicDownshift(
        GraphicsFeatureSet baseSet,
        GraphicsFeatureOverrides? overrides,
        int downshiftLevel,
        bool performanceProtectionEnabled)
    {
        ArgumentNullException.ThrowIfNull(baseSet);

        var rc = overrides?.RadianceCascades ?? baseSet.RadianceCascadesEnabled;
        var rcW = rc ? Math.Max(320, baseSet.RadianceWidth) : 0;
        var rcH = rc ? Math.Max(180, baseSet.RadianceHeight) : 0;
        var rcCascades = rc ? Math.Max(3, baseSet.RadianceCascadeCount) : 0;

        var water = overrides?.WaterReflections ?? baseSet.WaterReflections;
        var shadows = overrides?.CastShadows ?? baseSet.CastShadows;
        var atmo = overrides?.AtmosphericEffects ?? baseSet.AtmosphericEffects;
        var micro = atmo && baseSet.MicroAtmosphere;
        var xpbd = overrides?.XpbdPhysics ?? baseSet.XpbdPhysicsEnabled;
        var xpbdSteps = xpbd ? baseSet.XpbdSubSteps : 0;
        var fauna = overrides?.AmbientFauna ?? baseSet.AmbientFaunaEnabled;
        var faunaMult = fauna ? baseSet.FaunaDensityMultiplier : 0f;
        var oceanOctaves = baseSet.MaxOceanOctaves;
        var taa3D = baseSet.Enable3DTaa;
        var layers = baseSet.BackdropLayers;

        var level = performanceProtectionEnabled ? Math.Clamp(downshiftLevel, 0, 4) : 0;
        if (level >= 1)
        {
            micro = false;
            atmo = false;
            faunaMult *= 0.60f;
        }

        if (level >= 2)
        {
            water = false;
            oceanOctaves = Math.Min(oceanOctaves, 2);
            if (rc)
            {
                if (rcW > 320)
                {
                    rcW = 320;
                    rcH = 180;
                    rcCascades = 3;
                }
                else
                {
                    rc = false;
                    rcW = 0;
                    rcH = 0;
                    rcCascades = 0;
                }
            }
        }

        if (level >= 3)
        {
            shadows = false;
            rc = false;
            rcW = 0;
            rcH = 0;
            rcCascades = 0;
            taa3D = false;
            layers = Math.Min(layers, 4);
        }

        if (level >= 4)
        {
            xpbdSteps = xpbd ? Math.Min(xpbdSteps, 2) : 0;
            faunaMult *= 0.55f;
            layers = Math.Min(layers, 3);
        }

        return baseSet with
        {
            BackdropLayers = layers,
            CastShadows = shadows,
            WaterReflections = water,
            AtmosphericEffects = atmo,
            MicroAtmosphere = micro,
            RadianceCascadesEnabled = rc,
            RadianceWidth = rcW,
            RadianceHeight = rcH,
            RadianceCascadeCount = rcCascades,
            XpbdPhysicsEnabled = xpbd,
            XpbdSubSteps = xpbdSteps,
            AmbientFaunaEnabled = fauna,
            FaunaDensityMultiplier = faunaMult,
            MaxOceanOctaves = oceanOctaves,
            Enable3DTaa = taa3D,
            DynamicDownshiftLevel = level,
        };
    }

    public static ResolvedHardwareProfile Resolve(HardwareCapabilities caps, GraphicsQualityTier requestedTier)
    {
        ArgumentNullException.ThrowIfNull(caps);

        var ramGb = double.IsFinite(caps.TotalRamGb) ? Math.Max(0.5, caps.TotalRamGb) : 8.0;
        var cores = Math.Max(1, caps.LogicalCpuCores);
        var gpuClass = ClassifyGpu(caps.GpuRenderer, caps.GpuVendor);
        var isIgpu = IsIntegratedOrSoftware(caps.GpuRenderer, caps.GpuVendor);
        var gpuLabel = FormatGpuLabel(caps.GpuRenderer, caps.GpuVendor);

        // AI memory gates (protecting 8 GB Windows machines from page-file thrashing)
        var allow270M = ramGb >= 6.5;
        var allow1B = ramGb >= 11.5 && cores >= 4;
        var llmThreads = cores <= 4 ? Math.Clamp(cores / 2, 1, 2) : Math.Clamp(cores / 2, 2, 4);

        var safeRequested = Enum.IsDefined(requestedTier) ? requestedTier : GraphicsQualityTier.Auto;
        GraphicsQualityTier effectiveTier;
        bool isAuto = safeRequested == GraphicsQualityTier.Auto;

        if (!isAuto)
        {
            effectiveTier = safeRequested;
        }
        else
        {
            // Conservative composition min(GPU class, RAM safety cap, CPU core floor) — ADR-0011 §4B.1
            var gpuTier = gpuClass switch
            {
                GpuClass.LegacyOrSoftware => GraphicsQualityTier.Low,
                GpuClass.BaselineIntegrated => GraphicsQualityTier.Medium,
                GpuClass.ModernIntegratedOrEntryDiscrete => GraphicsQualityTier.High,
                GpuClass.PerformanceDiscrete => GraphicsQualityTier.Ultra,
                _ => GraphicsQualityTier.Medium,
            };

            var ramTier = ramGb switch
            {
                < 7.0 => GraphicsQualityTier.Low,
                < 11.5 => GraphicsQualityTier.Medium,
                < 15.0 => GraphicsQualityTier.High,
                _ => GraphicsQualityTier.Ultra,
            };

            var cpuCap = cores switch
            {
                <= 2 => GraphicsQualityTier.Low,
                <= 4 => GraphicsQualityTier.Medium,
                _ => GraphicsQualityTier.Ultra,
            };

            effectiveTier = (GraphicsQualityTier)Math.Min((int)gpuTier, Math.Min((int)ramTier, (int)cpuCap));
        }

        var features = BuildPresetFeatures(effectiveTier, isIgpu);
        var prefix = isAuto ? "Auto → " : "";
        var summary = effectiveTier switch
        {
            GraphicsQualityTier.Low => $"{prefix}Baixo (720p ultra-leve • máxima fluidez)",
            GraphicsQualityTier.Medium => $"{prefix}Médio (720p • linha de base 8 GB / vídeo integrado)",
            GraphicsQualityTier.High => $"{prefix}Alto (900p • reflexos, raios e diorama 6 camadas)",
            GraphicsQualityTier.Ultra => $"{prefix}Ultra (1080p • qualidade máxima em GPU dedicada)",
            _ => $"{prefix}Médio (720p • linha de base 8 GB / vídeo integrado)",
        };

        return new ResolvedHardwareProfile(
            EffectiveTier: effectiveTier,
            DetectedGpuClass: gpuClass,
            DetectedGpuLabel: gpuLabel,
            BaseFeatures: features,
            RenderScale: features.RenderScale,
            UseMsaa4x: features.UseMsaa4x,
            UseRealTimeNeuralShader: features.UseRealTimeNeuralShader,
            MaterialAtlasSize: features.MaterialAtlasSize,
            AllowLocalLlm270M: allow270M,
            AllowLocalLlm1B: effectiveTier >= GraphicsQualityTier.High && allow1B,
            RecommendedLlmThreads: llmThreads,
            IsIntegratedOrSoftwareGpu: isIgpu,
            SummaryLabel: summary);
    }

    /// <summary>Short Portuguese display name for UI pills and telemetry.</summary>
    public static string GetTierShortName(GraphicsQualityTier tier) => tier switch
    {
        GraphicsQualityTier.Auto => "Auto",
        GraphicsQualityTier.Low => "Baixo",
        GraphicsQualityTier.Medium => "Médio",
        GraphicsQualityTier.High => "Alto",
        GraphicsQualityTier.Ultra => "Ultra",
        _ => "Médio",
    };
}
