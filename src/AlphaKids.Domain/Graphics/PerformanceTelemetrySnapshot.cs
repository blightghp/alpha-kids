using System.Text.Json;
using System.Text.Json.Serialization;

namespace AlphaKids.Domain.Graphics;

/// <summary>
/// Instantâneo estruturado da telemetria dos 4 perfis estritos (LOW / MÉDIO / ALTO / MUITO ALTO),
/// exibido no <c>PerfOverlayRenderer</c> (<c>F3</c>/<c>--perf</c>) e exportado em JSON via <c>--bench-json</c>
/// (Micro-Fase A.3 / T-GDD §3.2).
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

/// <summary>Relatório consolidado gerado por <c>--bench-json</c> auditando os 4 perfis de hardware.</summary>
public sealed record BenchmarkAuditReport(
    string AppVersion,
    int SchemaVersion,
    string HardwareGpuLabel,
    double DetectedRamGb,
    int DetectedLogicalCores,
    GraphicsQualityLevel BootRecommendedProfile,
    bool AllProfilesCompliant,
    IReadOnlyList<PerformanceTelemetrySnapshot> Profiles)
{
    public const int CurrentSchemaVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    public static BenchmarkAuditReport Parse(string json) =>
        JsonSerializer.Deserialize<BenchmarkAuditReport>(json, JsonOptions)
        ?? throw new FormatException("Relatório JSON de benchmark inválido ou vazio.");
}
