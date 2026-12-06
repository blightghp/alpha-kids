using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using AlphaKids.Game.Animation;
using AlphaKids.Game.Core;
using Raylib_cs;

namespace AlphaKids.Game.Rendering;

/// <summary>
/// Non-intrusive live performance &amp; memory telemetry HUD toggled via <c>--perf</c> or <c>F3</c>
/// (ADR-0009, Pillar 5.2). Refreshes formatted labels at 4 Hz so it adds virtually zero CPU/GC overhead.
/// </summary>
public sealed class PerfOverlayRenderer
{
    private double _lastRefreshTime = -1;
    private string _line1 = "PERF: inicializando...";
    private string _line2 = "";
    private string _line3 = "";
    private string _line4 = "";
    private int _prevGen0;
    private int _gen0Delta;

    public void Draw(GameServices services)
    {
        if (!services.ShowPerfOverlay)
            return;

        var now = Raylib.GetTime();
        if (now - _lastRefreshTime >= 0.25)
        {
            _lastRefreshTime = now;
            RefreshLines(services);
        }

        var panel = new Rectangle(12f, 12f, 540f, 134f);
        Raylib.DrawRectangleRounded(panel, 0.14f, 8, new Color(18, 22, 34, 224));
        Raylib.DrawRectangleRoundedLinesEx(panel, 0.14f, 8, 1.8f, Theme.Yellow.WithAlpha(0.75f));

        var pacer = services.FramePacer;
        var statusColor = pacer.QualityLevel == 0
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
    }

    private string _line5 = "";

    private void RefreshLines(GameServices services)
    {
        var pacer = services.FramePacer;
        var fps = pacer.EwmaMs > 0.01f ? MathF.Min(999f, 1000f / pacer.EwmaMs) : 60f;
        var gen0 = GC.CollectionCount(0);
        _gen0Delta = Math.Max(0, gen0 - _prevGen0);
        _prevGen0 = gen0;

        var heapMb = GC.GetTotalMemory(false) / (1024.0 * 1024.0);
        var vramMb = (services.BiomeAtlas.ResidentVramBytes
            + services.IllustrationCache.ResidentVramBytes
            + services.BackdropCache.ResidentVramBytes
            + services.Radiance2D.ResidentVramBytes
            + services.Taa3D.ResidentVramBytes
            + services.Fsr13D.ResidentVramBytes
            + services.MeshPack.ResidentVramBytes
            + GraphicsQualityRuntime.Last3DMeshVramBytes) / (1024.0 * 1024.0);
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
            $"FPS {fps:0.0} | EWMA {pacer.EwmaMs:0.0}ms | P95 {pacer.P95Ms:0.0}ms | CPU {pacer.LastCpuMs:0.00}ms");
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
            $"VRAM {vramMb:0.0}MB | Heap {heapMb:0.0}MB | Tiles {services.IllustrationCache.CachedTileCount} | {aiTag} | F3");
        _line5 = string.Create(
            CultureInfo.InvariantCulture,
            $"3D {sh3dTag} {upTag} {pakTag} | {GraphicsQualityRuntime.Last3DTriangles} tris / {GraphicsQualityRuntime.Last3DDrawCalls} DC | Culled {GraphicsQualityRuntime.Last3DCulledObjects}");
    }
}
