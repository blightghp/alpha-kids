using System.Diagnostics;
using AlphaKids.Domain.Common;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Progress;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;

namespace AlphaKids.Game.Debug;

/// <summary>
/// Executor headless determinístico de auditoria dos 4 perfis estritos (<c>--bench-json [caminho.json]</c>,
/// Micro-Fase A.3 / T-GDD §3.2). Valida orçamentos de RAM/VRAM/FBO/DrawCalls/Mesh/XPBD, isolamento da Zona A
/// e latência do <see cref="ToonAtlasPreloadCoordinator"/> sem precisar de janela OpenGL.
/// </summary>
public static class BenchmarkAuditRunner
{
    public static BenchmarkAuditReport Run(
        HardwareCapabilities? hardware = null,
        string? atlasDirectory = null,
        GraphicsQualityLevel? onlyLevel = null)
    {
        var hw = hardware ?? new HardwareCapabilities(
            HardwareProfileDetector.GetTotalSystemRamGb(),
            Math.Max(1, Environment.ProcessorCount),
            "Headless Benchmark Audit");

        var bootRecommended = GraphicsQualityProfiles.ResolveBootQualityProfile(hw);
        var gpuLabel = HardwareTierAdvisor.FormatGpuLabel(hw.GpuRenderer, hw.GpuVendor);
        var dir = string.IsNullOrWhiteSpace(atlasDirectory) ? ToonAtlasLibrary.DefaultDirectory : atlasDirectory;
        var hasLabAtlas = File.Exists(Path.Combine(dir, "toon_lab.atlas.json"));

        GraphicsQualityLevel[] levels = onlyLevel is { } single
            ? [single]
            : [GraphicsQualityLevel.Low, GraphicsQualityLevel.Medium, GraphicsQualityLevel.High, GraphicsQualityLevel.VeryHigh];

        var snapshots = new List<PerformanceTelemetrySnapshot>(levels.Length);
        var allCompliant = true;

        foreach (var level in levels)
        {
            var profile = GraphicsQualityProfiles.ForLevel(level);
            var qm = new GraphicsQualityManager(hw, GraphicsQualityProfiles.ToTier(level), visualComfortMode: false, dynamicGovernorEnabled: true);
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

            // Simula 60 quadros determinísticos do palco 12 faixas + orçamento do perfil.
            var simFrameMs = level switch
            {
                GraphicsQualityLevel.Low => 9.5f,
                GraphicsQualityLevel.Medium => 10.2f,
                GraphicsQualityLevel.High => 8.4f,
                _ => 6.8f,
            };

            var dummy = 0;
            Action worldDraw = () => dummy++;
            Action zoneADraw = () => dummy++;
            var swFrame = Stopwatch.GetTimestamp();
            for (var f = 0; f < 60; f++)
            {
                stage.Clear();
                stage.Enqueue(ToonZIndex.SkyBackdrop, worldDraw);
                stage.Enqueue(ToonZIndex.LighthouseMidBg, worldDraw);
                stage.Enqueue(ToonZIndex.PierAndWavesMid, worldDraw);
                stage.Enqueue(ToonZIndex.LalaRigBody, worldDraw);
                stage.Enqueue(ToonZIndex.ForegroundPalmsAndNotes, worldDraw);
                stage.Enqueue(ToonZIndex.LighthouseBeamAndFog, worldDraw);
                stage.Enqueue(ToonZIndex.ZoneACardSurface, zoneADraw);
                stage.Enqueue(ToonZIndex.SubtitlesCaptionLayer, zoneADraw);
                graph.ExecuteToonStagePass(stage, profile);
                qm.RecordFrame(simFrameMs, 1f / 60f);
            }

            var cpuPerFrameMs = (float)(((Stopwatch.GetTimestamp() - swFrame) * 1000.0 / Stopwatch.Frequency) / 60.0);
            var managedRamBytes = GC.GetTotalMemory(false);
            var atlasBytes = library.ResidentBytes;
            var fboBytes = graph.ActiveWorldFboPlan.EstimatedExtraFboVramBytes;
            var totalVramBytes = atlasBytes + fboBytes;
            var drawCalls = graph.LastToonStageWorldCommands + graph.LastToonStageZoneACommands;
            var audit = qm.EvaluateBudgetCompliance(managedRamBytes, totalVramBytes, drawCalls);

            const double mb = 1024.0 * 1024.0;
            var snap = new PerformanceTelemetrySnapshot(
                ProfileLevel: level,
                ProfileNamePtBr: profile.DisplayNamePtBr,
                IsAutoMode: false,
                VisualComfortMode: profile.VisualComfortModeActive,
                GovernorDegradeStep: qm.ActiveDegradeStep,
                Fps: 1000f / simFrameMs,
                EwmaMs: simFrameMs,
                P95Ms: qm.CurrentP95Ms,
                P99Ms: qm.CurrentP99Ms,
                LastCpuMs: MathF.Round(cpuPerFrameMs, 3),
                ProcessRamMb: Math.Round(managedRamBytes / mb, 2),
                MaxRamBudgetMb: profile.MaxRamBudgetMb,
                RamWithinBudget: audit.RamWithinBudget,
                TotalVramMb: Math.Round(totalVramBytes / mb, 2),
                ToonAtlasVramMb: Math.Round(atlasBytes / mb, 2),
                WorldFboVramMb: Math.Round(fboBytes / mb, 2),
                MaxVramBudgetMb: profile.MaxVramBudgetMb,
                VramWithinBudget: audit.VramWithinBudget,
                DrawCalls: drawCalls,
                MaxDrawCallsPerFrame: profile.MaxDrawCallsPerFrame,
                DrawCallsWithinBudget: audit.DrawCallsWithinBudget,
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
                BptcSupported: bptc,
                ZoneAIsolated: graph.ZoneAIsolatedFromWorldMsaaAndSsaa,
                IsFullyBudgetCompliant: audit.IsFullyCompliant);

            allCompliant &= snap.IsFullyBudgetCompliant && snap.ZoneAIsolated;
            snapshots.Add(snap);
        }

        return new BenchmarkAuditReport(
            AppVersion: AppVersionInfo.Current,
            SchemaVersion: BenchmarkAuditReport.CurrentSchemaVersion,
            HardwareGpuLabel: gpuLabel,
            DetectedRamGb: Math.Round(hw.TotalRamGb, 2),
            DetectedLogicalCores: hw.LogicalCpuCores,
            BootRecommendedProfile: bootRecommended,
            AllProfilesCompliant: allCompliant,
            Profiles: snapshots);
    }
}
