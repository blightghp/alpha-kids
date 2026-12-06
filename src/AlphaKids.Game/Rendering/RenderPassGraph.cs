using System.Numerics;
using AlphaKids.Domain.Progress;
using AlphaKids.Game.Core;
using Raylib_cs;

namespace AlphaKids.Game.Rendering;

/// <summary>Active 3D pass execution strategy resolved by <see cref="RenderPassGraph"/>.</summary>
public enum Render3DUpscaleMode
{
    DirectNative = 0,
    Fsr1EasuOnly = 1,
    Fsr1EasuRcas = 2,
    Taa3DWithCas = 3,
}

/// <summary>
/// Stage P-03 Lightweight 5-Pass RenderPassGraph (ADR-0015, Doc 02 §2.1):
/// <list type="number">
///   <item><b>Pass 1 — Sky &amp; Backdrop</b> (opaque atmospheric canvas)</item>
///   <item><b>Pass 2 — 3D / 2.5D World</b> (Perspective 3D OR Orthographic 2.5D ready for v4.0, routed with mutual
///         VRAM aliasing between <see cref="Fsr1Upscaler3DPass"/> on Low/Medium and <see cref="Taa3DPass"/> on High/Ultra)</item>
///   <item><b>Pass 3 — Radiance Cascades 2D</b> (optional soft 2D GI)</item>
///   <item><b>Pass 4 — Calm 2D Zone A Reading &amp; UI</b> (strictly <c>1.0×</c> native, outside all upscalers/TAA)</item>
///   <item><b>Pass 5 — WCAG AAA Subtitles &amp; Telemetry HUD</b></item>
/// </list>
/// Zero per-frame heap allocations; provides unified telemetry for <see cref="PerfOverlayRenderer"/>.
/// </summary>
public sealed class RenderPassGraph
{
    public const int CanonicalPassCount = 5;

    public static RenderPassGraph? Active { get; internal set; }

    public Render3DUpscaleMode ActiveMode { get; private set; } = Render3DUpscaleMode.DirectNative;
    public int Active3DWidth { get; private set; } = VirtualScreen.Width;
    public int Active3DHeight { get; private set; } = VirtualScreen.Height;
    public bool LastPassWasOrthographic25D { get; private set; }

    /// <summary>
    /// Configures mutual VRAM aliasing across the 3D upscaler/AA passes from the current <see cref="GraphicsFeatureSet"/>:
    /// only ONE offscreen 3D pass holds GPU render targets at a time!
    /// </summary>
    public void ConfigureForFeatures(
        GraphicsFeatureSet features,
        Fsr1Upscaler3DPass fsr1,
        Taa3DPass taa3D,
        float dynamic3DScale,
        bool screenshotMode = false)
    {
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(fsr1);
        ArgumentNullException.ThrowIfNull(taa3D);

        if (features.Enable3DTaa)
        {
            // High / Ultra: TAA 3D owns the 3D buffer; FSR 1.0 stays at 0 B VRAM
            fsr1.Configure(enabled: false, renderScale3D: 1.0f, enableRcas: false);
            taa3D.Configure(enabled: true, dynamicScale: dynamic3DScale);
            if (taa3D.IsActive)
            {
                ActiveMode = Render3DUpscaleMode.Taa3DWithCas;
                Active3DWidth = taa3D.ActiveWidth;
                Active3DHeight = taa3D.ActiveHeight;
                return;
            }
        }
        else
        {
            // Low (0.67x EASU) / Medium (0.75x EASU+RCAS): FSR 1.0 owns the 3D pass; TAA stays at 0 B VRAM
            taa3D.Configure(enabled: false, dynamicScale: 1.0f);
            var isLow = features.EffectiveTier <= GraphicsQualityTier.Low || features.DynamicDownshiftLevel >= 2;
            var baseScale = isLow ? 0.67f : 0.75f;
            var scale = Math.Clamp(baseScale * dynamic3DScale, 0.58f, 0.85f);
            var useRcas = !isLow;
            fsr1.Configure(enabled: true, renderScale3D: scale, enableRcas: useRcas);
            if (fsr1.IsActive)
            {
                ActiveMode = useRcas ? Render3DUpscaleMode.Fsr1EasuRcas : Render3DUpscaleMode.Fsr1EasuOnly;
                Active3DWidth = fsr1.InputWidth;
                Active3DHeight = fsr1.InputHeight;
                return;
            }
        }

        ActiveMode = Render3DUpscaleMode.DirectNative;
        Active3DWidth = VirtualScreen.Width;
        Active3DHeight = VirtualScreen.Height;
    }

    /// <summary>
    /// Executes Pass 1 (optional 2D sky backdrop) + Pass 2 (3D or Orthographic 2.5D world) through the active
    /// upscaler/AA strategy while guaranteeing 2D Zone A typography remains outside the pass.
    /// </summary>
    public void ExecuteWorld3DPass(
        Camera3D camera,
        Action draw3D,
        Action? drawSkyBackdrop2D = null,
        Fsr1Upscaler3DPass? fsr1 = null,
        Taa3DPass? taa3D = null)
    {
        ArgumentNullException.ThrowIfNull(draw3D);
        LastPassWasOrthographic25D = camera.Projection == CameraProjection.Orthographic;

        var resolvedTaa = taa3D ?? Taa3DPass.Active;
        var resolvedFsr = fsr1 ?? Fsr1Upscaler3DPass.Active;

        if (ActiveMode == Render3DUpscaleMode.Taa3DWithCas && resolvedTaa is { IsActive: true })
        {
            resolvedTaa.Execute3DPass(camera, draw3D, drawSkyBackdrop2D);
            return;
        }

        if (ActiveMode is Render3DUpscaleMode.Fsr1EasuOnly or Render3DUpscaleMode.Fsr1EasuRcas && resolvedFsr is { IsActive: true })
        {
            resolvedFsr.Execute3DPass(camera, draw3D, drawSkyBackdrop2D);
            return;
        }

        drawSkyBackdrop2D?.Invoke();
        VirtualScreen.Draw3D(camera, draw3D);
    }

    /// <summary>
    /// Creates a clean Orthographic 2.5D side-scrolling camera aligned to the frozen v4.0 <c>1 unit = 1 tile (32×32 px)</c>
    /// Metrics Sheet (<c>1280×720</c> shows <c>22.5 × 12.66</c> tiles vertically centered without perspective distortion).
    /// </summary>
    public static Camera3D CreateOrthographic25DCamera(Vector2 focusTileXY, float verticalVisibleTiles = 12.0f, float zDistance = 18.0f)
    {
        var safeTiles = Math.Clamp(float.IsFinite(verticalVisibleTiles) ? verticalVisibleTiles : 12.0f, 6.0f, 24.0f);
        return new Camera3D
        {
            Position = new Vector3(focusTileXY.X, focusTileXY.Y, zDistance),
            Target = new Vector3(focusTileXY.X, focusTileXY.Y, 0f),
            Up = Vector3.UnitY,
            FovY = safeTiles, // In Raylib Orthographic mode, FovY specifies vertical world units directly!
            Projection = CameraProjection.Orthographic,
        };
    }

    /// <summary>Formats a compact zero-clutter telemetry tag for <see cref="PerfOverlayRenderer"/>.</summary>
    public string FormatPerfTag() => ActiveMode switch
    {
        Render3DUpscaleMode.Fsr1EasuRcas => $"FSR1:{Active3DWidth}x{Active3DHeight}(RCAS)",
        Render3DUpscaleMode.Fsr1EasuOnly => $"FSR1:{Active3DWidth}x{Active3DHeight}(EASU)",
        Render3DUpscaleMode.Taa3DWithCas => $"TAA3D:{Active3DWidth}x{Active3DHeight}",
        _ => "3D:NATIVE",
    };
}
