using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using AlphaKids.Domain.Graphics;
using AlphaKids.Game.Core;
using Raylib_cs;

namespace AlphaKids.Game.Rendering;

/// <summary>
/// Non-intrusive live performance &amp; memory telemetry HUD toggled via <c>--perf</c> or <c>F3</c>
/// (ADR-0009, Pillar 5.2, Micro-Fase A.3 / T-GDD §3.2). Refreshes formatted labels at 4 Hz so it adds
/// virtually zero CPU/GC overhead while exposing the strict 4-profile RAM/VRAM/Mesh/XPBD/P95/P99 audit.
/// </summary>
public sealed class PerfOverlayRenderer
{
    private double _lastRefreshTime = -1;
    private string _line1 = "PERF: inicializando...";
    private string _line2 = "";
    private string _line3 = "";
    private string _line4 = "";
    private string _line5 = "";
    private string _line6 = "";
    private int _prevGen0;
    private int _gen0Delta;
    private bool _lastCompliant = true;

    /// <summary>
    /// Captura um instantâneo auditável completo dos 4 perfis estritos (usado pelo HUD <c>F3</c>,
    /// testes headless e exportação <c>--bench-json</c> — Micro-Fase A.3).
    /// </summary>
    public static PerformanceTelemetrySnapshot CaptureSnapshot(GameServices services)
    {
        ArgumentNullException.ThrowIfNull(services);

        var pacer = services.FramePacer;
        var qm = services.QualityManager;
        var profile = qm.ActiveProfile;
        var fboPlan = services.PassGraph.ActiveWorldFboPlan;
        var preload = services.AtlasPreload;

        var fps = pacer.EwmaMs > 0.01f ? MathF.Min(999f, 1000f / pacer.EwmaMs) : 60f;
        var p95 = qm.SampleCount > 0 ? MathF.Max(pacer.P95Ms, qm.CurrentP95Ms) : pacer.P95Ms;
        var p99 = qm.SampleCount > 0 ? MathF.Max(p95, qm.CurrentP99Ms) : p95;

        long processRamBytes;
        try
        {
            using var proc = Process.GetCurrentProcess();
            processRamBytes = proc.WorkingSet64;
        }
        catch
        {
            processRamBytes = GC.GetTotalMemory(false);
        }

        var toonAtlasVramBytes = services.ToonAtlases.ResidentBytes;
        var worldFboVramBytes = fboPlan.EstimatedExtraFboVramBytes;
        var legacyVramBytes = services.BiomeAtlas.ResidentVramBytes
            + services.IllustrationCache.ResidentVramBytes
            + services.BackdropCache.ResidentVramBytes
            + services.Radiance2D.ResidentVramBytes
            + services.Taa3D.ResidentVramBytes
            + services.Fsr13D.ResidentVramBytes
            + services.MeshPack.ResidentVramBytes
            + GraphicsQualityRuntime.Last3DMeshVramBytes;
        var totalVramBytes = toonAtlasVramBytes + worldFboVramBytes + legacyVramBytes;

        var drawCalls = GraphicsQualityRuntime.Last3DDrawCalls
            + services.PassGraph.LastToonStageWorldCommands
            + services.PassGraph.LastToonStageZoneACommands;

        var audit = qm.EvaluateBudgetCompliance(processRamBytes, totalVramBytes, drawCalls);

        const double bytesToMb = 1024.0 * 1024.0;
        return new PerformanceTelemetrySnapshot(
            ProfileLevel: profile.Level,
            ProfileNamePtBr: profile.DisplayNamePtBr,
            IsAutoMode: qm.IsAutoMode,
            VisualComfortMode: profile.VisualComfortModeActive,
            GovernorDegradeStep: qm.ActiveDegradeStep,
            Fps: fps,
            EwmaMs: pacer.EwmaMs,
            P95Ms: p95,
            P99Ms: p99,
            LastCpuMs: pacer.LastCpuMs,
            ProcessRamMb: Math.Round(processRamBytes / bytesToMb, 2),
            MaxRamBudgetMb: profile.MaxRamBudgetMb,
            RamWithinBudget: audit.RamWithinBudget,
            TotalVramMb: Math.Round(totalVramBytes / bytesToMb, 2),
            ToonAtlasVramMb: Math.Round(toonAtlasVramBytes / bytesToMb, 2),
            WorldFboVramMb: Math.Round(worldFboVramBytes / bytesToMb, 2),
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
            LoadedAtlasContexts: services.ToonAtlases.LoadedContextCount,
            StagedRamContexts: preload.StagedContextCount,
            StagingRamMb: Math.Round(preload.StagingRamBytes / bytesToMb, 2),
            PreloadHits: preload.PreloadHits,
            LastContextSwapMs: Math.Round(preload.LastContextSwapMs, 3),
            BptcSupported: services.PassGraph.IsBptcSupported,
            ZoneAIsolated: services.PassGraph.ZoneAIsolatedFromWorldMsaaAndSsaa,
            IsFullyBudgetCompliant: audit.IsFullyCompliant);
    }

    /// <summary>Formata a linha compacta de auditoria dos 4 perfis (testável sem janela OpenGL).</summary>
    public static string FormatProfileAuditLine(PerformanceTelemetrySnapshot snap)
    {
        ArgumentNullException.ThrowIfNull(snap);
        var xpbdTag = snap.XpbdEnabled ? $"XPBD:{snap.XpbdSubSteps}s" : "XPBD:BAKED";
        var comfortTag = snap.VisualComfortMode ? "+CONF" : "";
        var okTag = snap.IsFullyBudgetCompliant ? "OK" : "OVER";
        return string.Create(
            CultureInfo.InvariantCulture,
            $"[{snap.ProfileNamePtBr}{comfortTag} D{snap.GovernorDegradeStep}] RAM {snap.ProcessRamMb:0}/{snap.MaxRamBudgetMb}MB | VRAM {snap.TotalVramMb:0.0}/{snap.MaxVramBudgetMb}MB | Mesh {snap.LalaMeshVertices}v | {xpbdTag} | Ring {snap.StagedRamContexts} ({snap.LastContextSwapMs:0.0}ms) {okTag}");
    }

    public void Draw(GameServices services)
    {
        if (!services.ShowPerfOverlay || !Raylib.IsWindowReady())
            return;

        var now = Raylib.GetTime();
        if (now - _lastRefreshTime >= 0.25)
        {
            _lastRefreshTime = now;
            RefreshLines(services);
        }

        var panel = new Rectangle(12f, 12f, 650f, 158f);
        Raylib.DrawRectangleRounded(panel, 0.14f, 8, new Color(18, 22, 34, 228));
        var borderColor = _lastCompliant ? Theme.Yellow.WithAlpha(0.75f) : Theme.Orange.WithAlpha(0.95f);
        Raylib.DrawRectangleRoundedLinesEx(panel, 0.14f, 8, 1.8f, borderColor);

        var pacer = services.FramePacer;
        var statusColor = !_lastCompliant
            ? Theme.Orange
            : pacer.QualityLevel == 0
                ? Theme.Green
                : pacer.QualityLevel <= 2
                    ? Theme.Yellow
                    : Theme.Orange;

        Raylib.DrawCircleV(new Vector2(28f, 30f), 6f, statusColor);
        Text.Draw(_line1, 42f, 20f, 15f, Color.White, bold: true);
        Text.Draw(_line2, 22f, 44f, 14f, Theme.Hex(0xDCE8FF), bold: false);
        Text.Draw(_line3, 22f, 67f, 14f, Theme.Hex(0xB8F0D2), bold: false);
        Text.Draw(_line4, 22f, 90f, 13.5f, Theme.Hex(0xFFE49E), bold: false);
        Text.Draw(_line5, 22f, 112f, 13.5f, Theme.Hex(0xB4E4FF), bold: false);
        Text.Draw(_line6, 22f, 134f, 13.0f, _lastCompliant ? Theme.Hex(0xA6F5C4) : Theme.Hex(0xFFB380), bold: false);
    }

    private void RefreshLines(GameServices services)
    {
        var snap = CaptureSnapshot(services);
        _lastCompliant = snap.IsFullyBudgetCompliant;

        var gen0 = GC.CollectionCount(0);
        _gen0Delta = Math.Max(0, gen0 - _prevGen0);
        _prevGen0 = gen0;

        var heapMb = GC.GetTotalMemory(false) / (1024.0 * 1024.0);
        var feat = services.EffectiveFeatures;
        var tierName = Domain.Progress.HardwareTierAdvisor.GetTierShortName(feat.EffectiveTier);
        var sdfTag = services.Shaders.IsSdfCardReady ? "SDF:ON" : "SDF:FB";
        var rcTag = feat.RadianceCascadesEnabled && services.Radiance2D.IsShaderReady
            ? $"RC2D:{services.Radiance2D.ActiveWidth}x{services.Radiance2D.ActiveHeight}({services.Radiance2D.ActiveCascadeCount}c)"
            : "RC2D:OFF";
        var upTag = services.PassGraph.FormatPerfTag();
        var sh3dTag = services.Shaders3D.IsStylizedReady
            ? (services.Shaders3D.IsOutlineReady ? "TOON+INK" : "SH-L2:ON")
            : "SH-L2:FB";
        var pakTag = services.MeshPack.IsLoaded ? $"PAK:{services.MeshPack.AssetCount}" : "PAK:0";

        _line1 = string.Create(
            CultureInfo.InvariantCulture,
            $"FPS {snap.Fps:0.0} | EWMA {snap.EwmaMs:0.0}ms | P95 {snap.P95Ms:0.0}ms | P99 {snap.P99Ms:0.0}ms | CPU {snap.LastCpuMs:0.00}ms");
        _line2 = string.Create(
            CultureInfo.InvariantCulture,
            $"Gov L{feat.DynamicDownshiftLevel} | {tierName} ({VirtualScreen.RenderScale:0.00}x) | {sdfTag} {rcTag} | GC0 +{_gen0Delta}");
        _line3 = string.Create(
            CultureInfo.InvariantCulture,
            $"GPU: {services.ActiveHardwareProfile.DetectedGpuLabel} | Diorama {feat.BackdropLayers}L ({services.BackdropCache.LastBakeMs:0.0}ms)");
        var aiStatus = services.GenerativeAi.GetStatus();
        var aiTag = aiStatus.LocalModelLoaded ? "AI:Gemma3" : "AI:INT8";
        _line4 = string.Create(
            CultureInfo.InvariantCulture,
            $"VRAM {snap.TotalVramMb:0.0}MB (Atlas {snap.ToonAtlasVramMb:0.0} FBO {snap.WorldFboVramMb:0.0}) | Heap {heapMb:0.0}MB | {aiTag} | F3");
        _line5 = string.Create(
            CultureInfo.InvariantCulture,
            $"3D {sh3dTag} {upTag} {pakTag} | {GraphicsQualityRuntime.Last3DTriangles} tris / {snap.DrawCalls} DC | Culled {GraphicsQualityRuntime.Last3DCulledObjects}");
        _line6 = FormatProfileAuditLine(snap);
    }
}
