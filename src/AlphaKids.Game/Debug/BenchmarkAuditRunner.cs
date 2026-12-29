using System.Diagnostics;
using System.Globalization;
using AlphaKids.Domain.Common;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Progress;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;

namespace AlphaKids.Game.Debug;

/// <summary>
/// Os dois modos do <c>--bench-json [caminho.json]</c> (Micro-Fase A.3 / T-GDD §3.2):
/// <list type="bullet">
/// <item><see cref="RunMeasuredPerProfile"/>: um processo do jogo por perfil, cada um medindo os quadros reais das
/// cenas principais (<see cref="BenchmarkSession"/>), como um jogador que escolheu aquele perfil.</item>
/// <item><see cref="RunBudgetAudit"/> (<c>--bench-headless</c>): só os orçamentos de RAM, VRAM e draw calls, sem
/// janela nem GPU; nenhum tempo de quadro é informado.</item>
/// </list>
/// </summary>
public static class BenchmarkAuditRunner
{
    private static readonly GraphicsQualityLevel[] AllLevels =
        [GraphicsQualityLevel.Low, GraphicsQualityLevel.Medium, GraphicsQualityLevel.High, GraphicsQualityLevel.VeryHigh];

    public static BenchmarkAuditReport RunBudgetAudit(
        HardwareCapabilities? hardware = null,
        string? atlasDirectory = null,
        GraphicsQualityLevel? onlyLevel = null)
    {
        var hw = hardware ?? new HardwareCapabilities(
            HardwareProfileDetector.GetTotalSystemRamGb(),
            Math.Max(1, Environment.ProcessorCount),
            "");

        // Sem GPU informada, não há o que recomendar
        var gpuKnown = !string.IsNullOrWhiteSpace(hw.GpuRenderer) || !string.IsNullOrWhiteSpace(hw.GpuVendor);
        GraphicsQualityLevel? bootRecommended = gpuKnown ? GraphicsQualityProfiles.ResolveBootQualityProfile(hw) : null;
        var gpuLabel = gpuKnown
            ? HardwareTierAdvisor.FormatGpuLabel(hw.GpuRenderer, hw.GpuVendor)
            : "não detectada (sem janela)";
        var dir = string.IsNullOrWhiteSpace(atlasDirectory) ? ToonAtlasLibrary.DefaultDirectory : atlasDirectory;
        var hasLabAtlas = File.Exists(Path.Combine(dir, "toon_lab.atlas.json"));

        GraphicsQualityLevel[] levels = onlyLevel is { } single ? [single] : AllLevels;

        var results = new List<BenchmarkProfileResult>(levels.Length);
        var allCompliant = true;

        foreach (var level in levels)
        {
            var profile = GraphicsQualityProfiles.ForLevel(level);
            var qm = new GraphicsQualityManager(hw, GraphicsQualityProfiles.ToTier(level), visualComfortMode: false, dynamicGovernorEnabled: false);
            var graph = new RenderPassGraph();
            var stage = new ToonStage();
            var bptc = level >= GraphicsQualityLevel.Medium;
            graph.ConfigureForQualityProfile(profile, bptcSupported: bptc);

            using var library = new ToonAtlasLibrary(dir);
            using var preload = new ToonAtlasPreloadCoordinator(library, ownsLibrary: false, suggestGcOnLowEvict: false);

            if (hasLabAtlas)
            {
                if (profile.PreloadStrategy == MemoryPreloadStrategy.SmartRamPreloadRing)
                    preload.PreloadAdjacentAsync("toon_lab", profile).GetAwaiter().GetResult();

                preload.ActivateContext("toon_lab", profile, profile.WorldRenderScale);
            }

            // Palco sintético de 12 faixas: serve para contar os comandos, não para medir tempo
            var commands = 0;
            Action draw = () => commands++;
            stage.Clear();
            stage.Enqueue(ToonZIndex.SkyBackdrop, draw);
            stage.Enqueue(ToonZIndex.LighthouseMidBg, draw);
            stage.Enqueue(ToonZIndex.PierAndWavesMid, draw);
            stage.Enqueue(ToonZIndex.LalaRigBody, draw);
            stage.Enqueue(ToonZIndex.ForegroundPalmsAndNotes, draw);
            stage.Enqueue(ToonZIndex.LighthouseBeamAndFog, draw);
            stage.Enqueue(ToonZIndex.ZoneACardSurface, draw);
            stage.Enqueue(ToonZIndex.SubtitlesCaptionLayer, draw);
            graph.ExecuteToonStagePass(stage, profile);

            var heapBytes = GC.GetTotalMemory(false);
            var atlasBytes = library.ResidentBytes;
            var fboBytes = graph.ActiveWorldFboPlan.EstimatedExtraFboVramBytes;
            var totalVramBytes = atlasBytes + fboBytes;
            var drawCalls = graph.LastToonStageWorldCommands + graph.LastToonStageZoneACommands;
            // Sem o jogo rodando não há RAM a julgar: só VRAM e comandos entram no veredito
            var audit = qm.EvaluateBudgetCompliance(0, totalVramBytes, drawCalls);

            const double mb = 1024.0 * 1024.0;
            var result = new BenchmarkProfileResult(
                ProfileLevel: level,
                ProfileNamePtBr: profile.DisplayNamePtBr,
                VisualComfortMode: profile.VisualComfortModeActive,
                RenderScale: profile.WorldRenderScale,
                ManagedHeapMb: Math.Round(heapBytes / mb, 2),
                ProcessWorkingSetMb: null,
                MaxRamBudgetMb: profile.MaxRamBudgetMb,
                RamWithinBudget: null,
                TotalVramMb: Math.Round(totalVramBytes / mb, 2),
                ToonAtlasVramMb: Math.Round(atlasBytes / mb, 2),
                PlannedWorldFboVramMb: Math.Round(fboBytes / mb, 2),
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
                LoadedAtlasContexts: library.LoadedContextCount,
                StagedRamContexts: preload.StagedContextCount,
                StagingRamMb: Math.Round(preload.StagingRamBytes / mb, 2),
                PreloadHits: preload.PreloadHits,
                LastContextSwapMs: Math.Round(preload.LastContextSwapMs, 3),
                BptcSupported: null,
                ZoneAIsolated: graph.ZoneAIsolatedFromWorldMsaaAndSsaa,
                IsFullyBudgetCompliant: audit.VramWithinBudget && audit.DrawCallsWithinBudget,
                FrameTargetP95Ms: Math.Round(profile.TargetP95Ms, 2),
                WorstSceneP95Ms: null,
                WorstSceneP99Ms: null,
                MeetsFrameTarget: null,
                Scenes: null);

            allCompliant &= result.IsFullyBudgetCompliant && result.ZoneAIsolated;
            results.Add(result);
        }

        return new BenchmarkAuditReport(
            AppVersion: AppVersionInfo.Current,
            SchemaVersion: BenchmarkAuditReport.CurrentSchemaVersion,
            Mode: BenchmarkMode.BudgetAuditOnly,
            Summary: BenchmarkAuditReport.BudgetAuditSummary,
            HardwareGpuLabel: gpuLabel,
            DetectedRamGb: Math.Round(hw.TotalRamGb, 2),
            DetectedLogicalCores: hw.LogicalCpuCores,
            BootRecommendedProfile: bootRecommended,
            AllProfilesCompliant: allCompliant,
            FrameTargetsMet: null,
            Measurement: null,
            Profiles: results);
    }

    /// <summary>Mede os 4 perfis, um processo por vez, e junta os relatórios.</summary>
    public static BenchmarkAuditReport RunMeasuredPerProfile(LaunchOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var timeout = ChildTimeout(options);
        var parts = new List<BenchmarkAuditReport>(AllLevels.Length);
        foreach (var level in AllLevels)
        {
            Console.Error.WriteLine($"bench: medindo o perfil {GraphicsQualityProfiles.ForLevel(level).DisplayNamePtBr}...");
            parts.Add(RunChild(level, BuildChildArguments(options, level), timeout));
        }

        return BenchmarkAuditReport.Merge(parts);
    }

    /// <summary>Argumentos do processo que mede um perfil (sem o caminho de saída: o relatório volta pela saída padrão).</summary>
    internal static IReadOnlyList<string> BuildChildArguments(LaunchOptions options, GraphicsQualityLevel level)
    {
        var quality = level switch
        {
            GraphicsQualityLevel.Low => "low",
            GraphicsQualityLevel.Medium => "medium",
            GraphicsQualityLevel.High => "high",
            _ => "veryhigh",
        };

        List<string> args =
        [
            "--bench-json", "--quality", quality,
            "--bench-frames", options.BenchFrames.ToString(CultureInfo.InvariantCulture),
            "--bench-warmup", options.BenchWarmupFrames.ToString(CultureInfo.InvariantCulture),
        ];
        if (options.MiniGame is { } type)
            args.AddRange(["--minigame", type.ToString(), "--difficulty", options.Difficulty.ToString(CultureInfo.InvariantCulture)]);
        if (options.SceneName is { } scene)
            args.AddRange(["--scene", scene]);
        if (options.Seed is { } seed)
            args.AddRange(["--seed", seed.ToString(CultureInfo.InvariantCulture)]);
        if (options.ThemeOverride is { } theme)
            args.AddRange(["--theme", theme.ToString()]);
        if (options.BenchVisible)
            args.Add("--bench-visible");
        return args;
    }

    /// <summary>Limite contra travamento: 5 min para abrir e carregar, mais 100 ms (10 FPS) por quadro pedido.</summary>
    internal static TimeSpan ChildTimeout(LaunchOptions options)
    {
        var frames = (long)BenchmarkSession.ResolveScenes(options).Count
            * (options.BenchWarmupFrames + options.BenchFrames);
        return TimeSpan.FromMinutes(5) + TimeSpan.FromMilliseconds(frames * 100L);
    }

    private static BenchmarkAuditReport RunChild(
        GraphicsQualityLevel level, IReadOnlyList<string> args, TimeSpan timeout)
    {
        var host = Environment.ProcessPath
            ?? throw new InvalidOperationException("Caminho do executável indisponível.");
        var info = new ProcessStartInfo(host)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        // Rodando como "dotnet AlphaKids.dll", o host é o dotnet e precisa da dll antes das opções
        if (Path.GetFileNameWithoutExtension(host).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            info.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "AlphaKids.dll"));
        foreach (var arg in args)
            info.ArgumentList.Add(arg);

        using var process = Process.Start(info)
            ?? throw new InvalidOperationException("Não foi possível iniciar o processo de medição.");
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(timeout))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"A medição do perfil {level} passou de {timeout.TotalMinutes:0} minutos.");
        }

        process.WaitForExit();
        if (process.ExitCode is not (0 or 1))
            throw new InvalidOperationException(
                $"A medição do perfil {level} falhou (código {process.ExitCode}). {errors.GetAwaiter().GetResult().Trim()}");

        return BenchmarkAuditReport.ParseFromConsoleOutput(output.GetAwaiter().GetResult());
    }
}
