namespace AlphaKids.Domain.Progress;

/// <summary>Snapshot of host hardware capabilities used to auto-tune rendering and AI budgets.</summary>
public sealed record HardwareCapabilities(
    double TotalRamGb,
    int LogicalCpuCores,
    string GpuRenderer);

/// <summary>
/// Concrete runtime budget derived for the host machine, guaranteeing smooth 60 FPS operation
/// on 8 GB RAM systems with integrated GPUs (no dedicated graphics card).
/// </summary>
public sealed record ResolvedHardwareProfile(
    GraphicsQualityTier EffectiveTier,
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
/// Deterministic hardware advisor (pure Domain, zero OS dependency) that maps host RAM, CPU cores,
/// and GPU renderer string onto safe processing budgets for entry-level 8 GB / iGPU PCs through discrete GPUs.
/// </summary>
public static class HardwareTierAdvisor
{
    private static readonly string[] IntegratedOrSoftwareMarkers =
    [
        "intel",
        "uhd",
        "hd graphics",
        "iris",
        "vega",
        "radeon(tm) graphics",
        "radeon graphics",
        "microsoft basic",
        "llvmpipe",
        "swiftshader",
        "software",
        "mali",
        "adreno",
    ];

    private static readonly string[] ModernMidIgpuMarkers =
    [
        "iris(r) xe",
        "iris xe",
        "radeon 680m",
        "radeon 780m",
        "radeon 880m",
        "radeon 890m",
        "arc(tm) graphics",
    ];

    private static readonly string[] DiscreteMarkers =
    [
        "geforce",
        "rtx",
        "gtx",
        "quadro",
        "radeon rx",
        "radeon pro",
        "arc a",
        "arc b",
    ];

    public static bool IsIntegratedOrSoftware(string? gpuRenderer)
    {
        if (string.IsNullOrWhiteSpace(gpuRenderer))
        {
            return true; // Conservative default: assume integrated GPU when unknown
        }

        // Discrete GPU names win unless explicitly matched as software renderer
        foreach (var marker in DiscreteMarkers)
        {
            if (gpuRenderer.Contains(marker, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        foreach (var marker in IntegratedOrSoftwareMarkers)
        {
            if (gpuRenderer.Contains(marker, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsModernMidIgpu(string? gpuRenderer)
    {
        if (string.IsNullOrWhiteSpace(gpuRenderer))
        {
            return false;
        }

        foreach (var marker in ModernMidIgpuMarkers)
        {
            if (gpuRenderer.Contains(marker, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Pre-window heuristic using RAM and CPU cores alone (used before OpenGL context creation to decide MSAA).
    /// </summary>
    public static bool ShouldEnableMsaaAtStartup(double totalRamGb, int logicalCores) =>
        totalRamGb >= 11.5 && logicalCores >= 6;

    public static ResolvedHardwareProfile Resolve(HardwareCapabilities caps, GraphicsQualityTier requestedTier)
    {
        ArgumentNullException.ThrowIfNull(caps);

        var ramGb = Math.Max(0.5, caps.TotalRamGb);
        var cores = Math.Max(1, caps.LogicalCpuCores);
        var isIgpu = IsIntegratedOrSoftware(caps.GpuRenderer);
        var isModernIgpu = isIgpu && IsModernMidIgpu(caps.GpuRenderer);

        // AI memory gates (strictly protecting 8 GB Windows systems from page-file thrashing)
        var allow270M = ramGb >= 6.5;
        var allow1B = ramGb >= 11.5 && cores >= 4;
        var llmThreads = cores <= 4 ? Math.Clamp(cores / 2, 1, 2) : Math.Clamp(cores / 2, 2, 4);

        if (requestedTier == GraphicsQualityTier.Eco)
        {
            return new ResolvedHardwareProfile(
                EffectiveTier: GraphicsQualityTier.Eco,
                RenderScale: 1.0f,
                UseMsaa4x: false,
                UseRealTimeNeuralShader: false,
                MaterialAtlasSize: 512,
                AllowLocalLlm270M: allow270M,
                AllowLocalLlm1B: false,
                RecommendedLlmThreads: llmThreads,
                IsIntegratedOrSoftwareGpu: isIgpu,
                SummaryLabel: "Eco (720p leve • ideal para 8 GB / vídeo integrado)");
        }

        if (requestedTier == GraphicsQualityTier.High)
        {
            return new ResolvedHardwareProfile(
                EffectiveTier: GraphicsQualityTier.High,
                RenderScale: 1.5f,
                UseMsaa4x: !isIgpu,
                UseRealTimeNeuralShader: !isIgpu,
                MaterialAtlasSize: 1024,
                AllowLocalLlm270M: allow270M,
                AllowLocalLlm1B: allow1B,
                RecommendedLlmThreads: llmThreads,
                IsIntegratedOrSoftwareGpu: isIgpu,
                SummaryLabel: isIgpu
                    ? "Alta (1080p • atlas em cache para vídeo integrado)"
                    : "Alta (1080p • shader completo em GPU dedicada)");
        }

        // GraphicsQualityTier.Auto: adapt smoothly to real host RAM + GPU + CPU
        if (ramGb < 11.0 || (isIgpu && !isModernIgpu) || cores <= 4)
        {
            return new ResolvedHardwareProfile(
                EffectiveTier: GraphicsQualityTier.Eco,
                RenderScale: 1.0f,
                UseMsaa4x: false,
                UseRealTimeNeuralShader: false,
                MaterialAtlasSize: 512,
                AllowLocalLlm270M: allow270M,
                AllowLocalLlm1B: false,
                RecommendedLlmThreads: llmThreads,
                IsIntegratedOrSoftwareGpu: isIgpu,
                SummaryLabel: "Auto → Eco (otimizado para 8 GB RAM / vídeo integrado)");
        }

        if (isModernIgpu)
        {
            return new ResolvedHardwareProfile(
                EffectiveTier: GraphicsQualityTier.Auto,
                RenderScale: 1.25f,
                UseMsaa4x: false,
                UseRealTimeNeuralShader: false,
                MaterialAtlasSize: 1024,
                AllowLocalLlm270M: allow270M,
                AllowLocalLlm1B: allow1B,
                RecommendedLlmThreads: llmThreads,
                IsIntegratedOrSoftwareGpu: true,
                SummaryLabel: "Auto → Equilibrado (900p • vídeo integrado moderno)");
        }

        return new ResolvedHardwareProfile(
            EffectiveTier: GraphicsQualityTier.High,
            RenderScale: 1.5f,
            UseMsaa4x: true,
            UseRealTimeNeuralShader: true,
            MaterialAtlasSize: 1024,
            AllowLocalLlm270M: allow270M,
            AllowLocalLlm1B: allow1B,
            RecommendedLlmThreads: llmThreads,
            IsIntegratedOrSoftwareGpu: false,
            SummaryLabel: "Auto → Alta (1080p • GPU dedicada)");
    }
}
