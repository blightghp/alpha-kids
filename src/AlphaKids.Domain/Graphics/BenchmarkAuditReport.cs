using System.Text.Json;
using System.Text.Json.Serialization;

namespace AlphaKids.Domain.Graphics;

/// <summary>Como o relatório do <c>--bench-json</c> foi obtido.</summary>
public enum BenchmarkMode
{
    /// <summary>Quadros medidos numa janela OpenGL real rodando as cenas do jogo.</summary>
    Measured,

    /// <summary>Só os orçamentos de recursos, sem janela nem GPU: nenhum tempo de quadro é medido.</summary>
    BudgetAuditOnly,
}

/// <summary>Condições em que os quadros foram medidos.</summary>
public sealed record BenchmarkRunSettings(
    string GpuRenderer,
    string GpuVendor,
    string GlVersion,
    string OsDescription,
    int WindowWidth,
    int WindowHeight,
    bool WindowHidden,
    bool VSync,
    int WarmupFrames,
    int MeasuredFrames);

/// <summary>Medição de uma cena em um perfil.</summary>
public sealed record BenchmarkSceneResult(
    string Scene,
    FrameTimeStats FrameTime,
    double UpdateCpuAvgMs,
    double DrawCpuAvgMs,
    double AllocatedBytesPerFrame,
    int Gen0Collections,
    double WorkingSetMb,
    double TotalVramMb,
    int StageDrawCommands,
    bool MeetsFrameTarget);

/// <summary>Resultado de um dos 4 perfis: orçamentos de recursos e, quando medido, o tempo de quadro por cena.</summary>
public sealed record BenchmarkProfileResult(
    GraphicsQualityLevel ProfileLevel,
    string ProfileNamePtBr,
    bool VisualComfortMode,
    float RenderScale,
    double ManagedHeapMb,
    double? ProcessWorkingSetMb,
    int MaxRamBudgetMb,
    bool? RamWithinBudget,
    double TotalVramMb,
    double ToonAtlasVramMb,
    double PlannedWorldFboVramMb,
    int MaxVramBudgetMb,
    bool VramWithinBudget,
    int StageDrawCommands,
    int MaxDrawCallsPerFrame,
    bool StageDrawCommandsWithinBudget,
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
    bool? BptcSupported,
    bool ZoneAIsolated,
    bool IsFullyBudgetCompliant,
    double FrameTargetP95Ms,
    double? WorstSceneP95Ms,
    double? WorstSceneP99Ms,
    bool? MeetsFrameTarget,
    IReadOnlyList<BenchmarkSceneResult>? Scenes);

/// <summary>
/// Relatório gerado por <c>--bench-json</c>. Esquema 2: tudo o que aparece como tempo de quadro foi medido; o que
/// não foi medido vem <c>null</c> (o esquema 1 trazia constantes nesses campos).
/// </summary>
public sealed record BenchmarkAuditReport(
    string AppVersion,
    int SchemaVersion,
    BenchmarkMode Mode,
    string Summary,
    string HardwareGpuLabel,
    double DetectedRamGb,
    int DetectedLogicalCores,
    GraphicsQualityLevel? BootRecommendedProfile,
    bool AllProfilesCompliant,
    bool? FrameTargetsMet,
    BenchmarkRunSettings? Measurement,
    IReadOnlyList<BenchmarkProfileResult> Profiles)
{
    public const int CurrentSchemaVersion = 2;

    /// <summary>Resumo do modo medido, repetido no JSON para quem lê o arquivo sem o código.</summary>
    public const string MeasuredSummary =
        "Tempos de quadro medidos em janela OpenGL real, sem VSync nem limite de quadros, esperando a GPU terminar " +
        "cada quadro. frameTargetsMet (e o código de saída) só consideram a meta de quadro do perfil recomendado no " +
        "boot e dos abaixo; os orçamentos contam em todos os perfis medidos. RAM = pico do conjunto de trabalho do " +
        "processo. VRAM = atlas, alvos auxiliares e malhas que o " +
        "jogo contabiliza; não inclui o alvo principal nem as fontes. plannedWorldFboVramMb é o FBO de mundo previsto " +
        "pelo perfil, que o jogo não cria: fica fora do total e do veredito. stageDrawCommands conta os comandos do " +
        "ToonStage e as chamadas das malhas 3D, não as chamadas de desenho da OpenGL. Malha, XPBD, estratégia de " +
        "carga e tetos são a configuração do perfil, não medições.";

    /// <summary>Acrescentado ao resumo quando a janela fica oculta.</summary>
    public const string HiddenWindowNote =
        " Janela oculta: a apresentação na tela não entra no tempo (--bench-visible inclui).";

    /// <summary>Resumo do modo sem GPU.</summary>
    public const string BudgetAuditSummary =
        "Auditoria de orçamentos sem janela nem GPU: nenhum tempo de quadro é medido e nenhum hardware gráfico é " +
        "detectado (o que dependeria dele vem null). O teto de RAM não é julgado (ramWithinBudget null), porque o " +
        "jogo não roda; managedHeapMb é só o heap da própria auditoria. VRAM = atlas de laboratório, se houver, " +
        "mais o FBO de mundo previsto pelo perfil; os comandos de desenho vêm de um palco sintético.";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Orçamentos julgados cumpridos e, quando medidas, metas de quadro cumpridas (código de saída 0).</summary>
    public bool Passed => AllProfilesCompliant && FrameTargetsMet != false;

    /// <summary>
    /// Metas de quadro: valem para o perfil recomendado no boot e os abaixo dele; perfis acima são informativos.
    /// <c>null</c> quando nenhum desses perfis foi medido.
    /// </summary>
    public static bool? EvaluateFrameTargets(
        IReadOnlyList<BenchmarkProfileResult> profiles,
        GraphicsQualityLevel? recommended)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        bool? met = null;
        foreach (var profile in profiles)
        {
            if (recommended is null || profile.ProfileLevel > recommended || profile.MeetsFrameTarget is not { } profileMet)
                continue;
            met = (met ?? true) && profileMet;
        }

        return met;
    }

    /// <summary>Junta os relatórios de um perfil cada (um processo por perfil) em um só.</summary>
    public static BenchmarkAuditReport Merge(IReadOnlyList<BenchmarkAuditReport> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        if (parts.Count == 0)
            throw new ArgumentException("Nenhum relatório para juntar.", nameof(parts));

        var first = parts[0];
        var profiles = parts.SelectMany(p => p.Profiles).ToList();
        return first with
        {
            AllProfilesCompliant = parts.All(p => p.AllProfilesCompliant),
            FrameTargetsMet = EvaluateFrameTargets(profiles, first.BootRecommendedProfile),
            Profiles = profiles,
        };
    }

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    public static BenchmarkAuditReport Parse(string json) =>
        JsonSerializer.Deserialize<BenchmarkAuditReport>(json, JsonOptions)
        ?? throw new FormatException("Relatório JSON de benchmark inválido ou vazio.");

    /// <summary>
    /// Lê o relatório da saída padrão de um processo filho, ignorando linhas de log antes e depois do objeto
    /// (o JSON indentado abre com uma linha <c>{</c> e fecha com uma linha <c>}</c>).
    /// </summary>
    public static BenchmarkAuditReport ParseFromConsoleOutput(string output)
    {
        ArgumentNullException.ThrowIfNull(output);
        var lines = output.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var start = Array.IndexOf(lines, "{");
        var end = Array.LastIndexOf(lines, "}");
        if (start < 0 || end <= start)
            throw new FormatException("A saída não contém um relatório JSON de benchmark.");

        return Parse(string.Join('\n', lines, start, end - start + 1));
    }
}
