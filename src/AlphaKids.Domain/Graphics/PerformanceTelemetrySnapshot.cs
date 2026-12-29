namespace AlphaKids.Domain.Graphics;

/// <summary>
/// Instantâneo estruturado da telemetria dos 4 perfis estritos (LOW / MÉDIO / ALTO / MUITO ALTO),
/// exibido no <c>PerfOverlayRenderer</c> (<c>F3</c>/<c>--perf</c>) e usado pelo <c>--bench-json</c> para ler
/// VRAM, draw calls e orçamentos das cenas medidas (Micro-Fase A.3 / T-GDD §3.2).
/// </summary>
public sealed record PerformanceTelemetrySnapshot(
    GraphicsQualityLevel ProfileLevel,
    string ProfileNamePtBr,
    bool IsAutoMode,
    bool VisualComfortMode,
    int GovernorDegradeStep,
    float Fps,
    float EwmaMs,
    float P95Ms,
    float P99Ms,
    float LastCpuMs,
    double ProcessRamMb,
    int MaxRamBudgetMb,
    bool RamWithinBudget,
    double TotalVramMb,
    double ToonAtlasVramMb,
    double WorldFboVramMb,
    int MaxVramBudgetMb,
    bool VramWithinBudget,
    int DrawCalls,
    int MaxDrawCallsPerFrame,
    bool DrawCallsWithinBudget,
    int LalaMeshVertices,
    int LalaMeshTriangles,
    bool XpbdEnabled,
    int XpbdSubSteps,
    bool UseBakedCrestFallback,
    MemoryPreloadStrategy PreloadStrategy,
    int LoadedAtlasContexts,
    int StagedRamContexts,
    double StagingRamMb,
    long PreloadHits,
    double LastContextSwapMs,
    bool BptcSupported,
    bool ZoneAIsolated,
    bool IsFullyBudgetCompliant);
