using System.Diagnostics;
using System.Runtime.InteropServices;
using AlphaKids.Domain.Common;
using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Progress;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;

namespace AlphaKids.Game.Debug;

/// <summary>
/// Medição de um perfil dentro do laço real do jogo (<c>--bench-json</c>): percorre as cenas principais, aquece cada
/// uma e mede os quadros. O <see cref="GameApp"/> chama <see cref="EndFrame"/> depois que a GPU termina o quadro.
/// </summary>
internal sealed class BenchmarkSession
{
    /// <summary>Cenas medidas quando nem <c>--scene</c> nem <c>--minigame</c> escolhem uma.</summary>
    public static readonly IReadOnlyList<string> DefaultScenes =
        ["splash", "map", "island_praia", "session_lucas", "album", "result"];

    private readonly LaunchOptions _options;
    private readonly IReadOnlyList<string> _scenes;
    private readonly BenchmarkFrameRecorder _recorder;
    private readonly List<BenchmarkSceneResult> _results = [];
    private readonly List<PerformanceTelemetrySnapshot> _snapshots = [];
    private int _sceneIndex;
    private IScene? _scene;

    public BenchmarkSession(LaunchOptions options)
    {
        _options = options;
        _scenes = ResolveScenes(options);
        _recorder = new BenchmarkFrameRecorder(options.BenchWarmupFrames, options.BenchFrames);
    }

    public string CurrentScene => _scenes[_sceneIndex];

    /// <exception cref="ArgumentException"><c>--minigame</c> com um nome que não existe.</exception>
    public static IReadOnlyList<string> ResolveScenes(LaunchOptions options)
    {
        // Um nome errado não pode virar, em silêncio, a medição das cenas padrão
        if (options.UnknownMiniGame is { } unknown)
        {
            throw new ArgumentException(
                $"Minijogo desconhecido: '{unknown}'. Use um de: {string.Join(", ", Enum.GetNames<ExerciseType>())}.");
        }

        if (options.MiniGame is { } type)
            return [$"minigame:{type}"];
        return options.SceneName is { } name ? [name] : DefaultScenes;
    }

    public IScene CreateCurrentScene(GameServices services) => _scene = BuildScene(services);

    private IScene BuildScene(GameServices services)
    {
        if (_options.MiniGame is { } type)
            return new MiniGameHarnessScene(services, type, _options.Difficulty);
        if (CurrentScene.Equals("gallery", StringComparison.OrdinalIgnoreCase))
            return new Art.GalleryScene(services);
        return Scenes.DevSceneLauncher.TryCreate(CurrentScene, services)
            ?? throw new ArgumentException($"Cena de benchmark desconhecida: {CurrentScene}");
    }

    /// <summary>Registra o quadro; ao completar a cena, passa para a próxima. Devolve <c>true</c> no fim da medição.</summary>
    /// <exception cref="InvalidOperationException">A cena medida saiu sozinha (os números não seriam dela).</exception>
    public bool EndFrame(GameServices services, double frameMs, double updateMs, double drawMs, long allocatedBytes)
    {
        // No esmaecimento a tela ainda é a da cena anterior: não conta nem como aquecimento
        if (services.Scenes.IsTransitioning)
        {
            _recorder.SkipFrame();
            return false;
        }

        if (!ReferenceEquals(services.Scenes.Current, _scene))
        {
            throw new InvalidOperationException(
                $"A cena '{CurrentScene}' mudou sozinha durante a medição; escolha outra com --scene.");
        }

        _recorder.Add(frameMs, updateMs, drawMs, allocatedBytes);
        if (!_recorder.IsComplete)
            return false;

        CaptureScene(services);
        if (_sceneIndex + 1 >= _scenes.Count)
            return true;

        _sceneIndex++;
        _recorder.Reset();
        services.PassGraph.ResetToonStageTelemetry(); // a cena seguinte não herda os comandos desta
        services.Scenes.Go(CreateCurrentScene(services));
        return false;
    }

    public BenchmarkAuditReport BuildReport(GameServices services, HardwareCapabilities hardware, BenchmarkRunSettings settings)
    {
        if (_results.Count != _scenes.Count)
            throw new InvalidOperationException("Medição interrompida antes de percorrer todas as cenas.");

        var profile = services.QualityManager.ActiveProfile;
        long peakWorkingSet;
        using (var process = Process.GetCurrentProcess())
            peakWorkingSet = process.PeakWorkingSet64;

        // O perfil cumpre o orçamento só se a cena mais cara também cumprir
        var heaviest = _snapshots.MaxBy(ResidentVramMb)!;
        var drawCalls = _snapshots.Max(s => s.DrawCalls);
        const double mb = 1024.0 * 1024.0;
        var audit = services.QualityManager.EvaluateBudgetCompliance(
            peakWorkingSet, (long)(ResidentVramMb(heaviest) * mb), drawCalls);
        var zoneAIsolated = _snapshots.All(s => s.ZoneAIsolated);
        var last = _snapshots[^1];

        var result = new BenchmarkProfileResult(
            ProfileLevel: profile.Level,
            ProfileNamePtBr: profile.DisplayNamePtBr,
            VisualComfortMode: profile.VisualComfortModeActive,
            RenderScale: VirtualScreen.RenderScale,
            // Depois da medição: heap vivo, sem o lixo que a carga de atlas deixou
            ManagedHeapMb: Math.Round(GC.GetTotalMemory(forceFullCollection: true) / mb, 2),
            ProcessWorkingSetMb: Math.Round(peakWorkingSet / mb, 2),
            MaxRamBudgetMb: profile.MaxRamBudgetMb,
            RamWithinBudget: audit.RamWithinBudget,
            TotalVramMb: ResidentVramMb(heaviest),
            ToonAtlasVramMb: heaviest.ToonAtlasVramMb,
            PlannedWorldFboVramMb: heaviest.WorldFboVramMb,
            MaxVramBudgetMb: profile.MaxVramBudgetMb,
            VramWithinBudget: audit.VramWithinBudget,
            StageDrawCommands: drawCalls,
            MaxDrawCallsPerFrame: profile.MaxDrawCallsPerFrame,
            StageDrawCommandsWithinBudget: audit.DrawCallsWithinBudget,
            LalaMeshVertices: profile.LalaMeshVertexCount,
            LalaMeshTriangles: profile.LalaMeshTriangleCount,
            XpbdEnabled: profile.XpbdPhysicsEnabled,
            XpbdSubSteps: profile.XpbdSubSteps,
            UseBakedCrestFallback: profile.UseBakedCrestFallback,
            PreloadStrategy: profile.PreloadStrategy,
            LoadedAtlasContexts: last.LoadedAtlasContexts,
            StagedRamContexts: last.StagedRamContexts,
            StagingRamMb: last.StagingRamMb,
            PreloadHits: last.PreloadHits,
            LastContextSwapMs: last.LastContextSwapMs,
            BptcSupported: last.BptcSupported,
            ZoneAIsolated: zoneAIsolated,
            IsFullyBudgetCompliant: audit.IsFullyCompliant,
            FrameTargetP95Ms: Math.Round(profile.TargetP95Ms, 2),
            WorstSceneP95Ms: _results.Max(r => r.FrameTime.P95Ms),
            WorstSceneP99Ms: _results.Max(r => r.FrameTime.P99Ms),
            MeetsFrameTarget: _results.All(r => r.MeetsFrameTarget),
            Scenes: _results);

        var recommended = GraphicsQualityProfiles.ResolveBootQualityProfile(hardware);
        return new BenchmarkAuditReport(
            AppVersion: AppVersionInfo.Current,
            SchemaVersion: BenchmarkAuditReport.CurrentSchemaVersion,
            Mode: BenchmarkMode.Measured,
            Summary: BenchmarkAuditReport.MeasuredSummary
                + (settings.WindowHidden ? BenchmarkAuditReport.HiddenWindowNote : ""),
            HardwareGpuLabel: HardwareTierAdvisor.FormatGpuLabel(hardware.GpuRenderer, hardware.GpuVendor),
            DetectedRamGb: Math.Round(hardware.TotalRamGb, 2),
            DetectedLogicalCores: hardware.LogicalCpuCores,
            BootRecommendedProfile: recommended,
            AllProfilesCompliant: audit.IsFullyCompliant && zoneAIsolated,
            FrameTargetsMet: BenchmarkAuditReport.EvaluateFrameTargets([result], recommended),
            Measurement: settings,
            Profiles: [result]);
    }

    /// <summary>O instantâneo do overlay soma o FBO de mundo previsto pelo perfil, que o jogo não cria: sai da conta.</summary>
    private static double ResidentVramMb(PerformanceTelemetrySnapshot snapshot) =>
        Math.Round(snapshot.TotalVramMb - snapshot.WorldFboVramMb, 2);

    private void CaptureScene(GameServices services)
    {
        var snapshot = PerfOverlayRenderer.CaptureSnapshot(services);
        var stats = _recorder.Stats();
        _snapshots.Add(snapshot);
        _results.Add(new BenchmarkSceneResult(
            Scene: CurrentScene,
            FrameTime: stats,
            UpdateCpuAvgMs: _recorder.UpdateAvgMs,
            DrawCpuAvgMs: _recorder.DrawAvgMs,
            AllocatedBytesPerFrame: _recorder.AllocatedBytesPerFrame,
            Gen0Collections: _recorder.Gen0Collections,
            WorkingSetMb: snapshot.ProcessRamMb,
            TotalVramMb: ResidentVramMb(snapshot),
            StageDrawCommands: snapshot.DrawCalls,
            MeetsFrameTarget: stats.P95Ms <= services.QualityManager.ActiveProfile.TargetP95Ms));
    }
}

/// <summary>
/// <c>glFinish</c> da GL do sistema: bloqueia até a GPU terminar o quadro. Sem isso, com a janela oculta nada é
/// apresentado, a fila de comandos pode crescer e o relógio mediria só o envio pela CPU.
/// </summary>
internal static class GlSync
{
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("opengl32.dll", EntryPoint = "glFinish")]
    public static extern void Finish();
}
