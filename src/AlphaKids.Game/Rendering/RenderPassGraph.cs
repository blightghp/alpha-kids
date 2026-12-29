using System.Numerics;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Progress;
using AlphaKids.Game.Core;
using AlphaKids.Game.Toon;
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

/// <summary>Canonical ordered render passes enforced by <see cref="RenderPassGraph"/> (ADR-0015 &amp; ADR-0022).</summary>
public enum RenderPassSlot
{
    Pass1_SkyBackdrop = 10,
    Pass2_World3DOr25D = 20,
    Pass3_RadianceCascades2D = 30,
    /// <summary>
    /// Optional classic animation film post-processing slot (<c>v4.0.0</c>, ADR-0022: subtle Film Grain, Vignette,
    /// edge-only Chromatic Aberration). Structurally guaranteed to run STRICTLY BEFORE <see cref="Pass4_ZoneALexend1xNative"/>
    /// and disabled on Low/Medium or when Dyslexia Visual Comfort mode is enabled. No-op (0 B VRAM) in <c>v3.0.0</c>.
    /// </summary>
    Pass3_5_OptionalWorldPostProcess = 35,
    Pass4_ZoneALexend1xNative = 40,
    Pass5_SubtitlesAndTelemetry = 50,
}

/// <summary>Read-only context handed to the optional <c>Pass 3.5</c> world post-process hook (ADR-0022).</summary>
public readonly record struct WorldPostProcessContext(
    GraphicsQualityTier EffectiveTier,
    bool IsOrthographic25D,
    bool DyslexiaComfortActive,
    int TargetWidth,
    int TargetHeight);

/// <summary>
/// Stage P-03 / P-06 Lightweight RenderPassGraph (ADR-0015, ADR-0022, Doc 02 §2.1):
/// <list type="number">
///   <item><b>Pass 1 — Sky &amp; Backdrop</b> (opaque atmospheric canvas)</item>
///   <item><b>Pass 2 — 3D / 2.5D World</b> (Perspective 3D OR Orthographic 2.5D ready for v4.0, routed with mutual
///         VRAM aliasing between <see cref="Fsr1Upscaler3DPass"/> on Low/Medium and <see cref="Taa3DPass"/> on High/Ultra)</item>
///   <item><b>Pass 3 — Radiance Cascades 2D</b> (optional soft 2D GI)</item>
///   <item><b>Pass 3.5 — Optional World Post-Process Hook</b> (v4.0 classic film grain/vignette/edge chromatic aberration;
///         strictly before Pass 4 Zone A; no-op in v3.0 and disabled on Low/Medium or Dyslexia Comfort)</item>
///   <item><b>Pass 4 — Calm 2D Zone A Reading &amp; UI</b> (strictly <c>1.0×</c> native, outside all upscalers/TAA/Pass 3.5)</item>
///   <item><b>Pass 5 — WCAG AAA Subtitles &amp; Telemetry HUD</b></item>
/// </list>
/// Zero per-frame heap allocations; provides unified telemetry for <see cref="PerfOverlayRenderer"/>.
/// </summary>
public sealed class RenderPassGraph
{
    public const int CanonicalPassCount = 5;

    public static readonly RenderPassSlot[] CanonicalPassOrder =
    [
        RenderPassSlot.Pass1_SkyBackdrop,
        RenderPassSlot.Pass2_World3DOr25D,
        RenderPassSlot.Pass3_RadianceCascades2D,
        RenderPassSlot.Pass3_5_OptionalWorldPostProcess,
        RenderPassSlot.Pass4_ZoneALexend1xNative,
        RenderPassSlot.Pass5_SubtitlesAndTelemetry,
    ];

    public static RenderPassGraph? Active { get; internal set; }

    public Render3DUpscaleMode ActiveMode { get; private set; } = Render3DUpscaleMode.DirectNative;
    public int Active3DWidth { get; private set; } = VirtualScreen.Width;
    public int Active3DHeight { get; private set; } = VirtualScreen.Height;
    public bool LastPassWasOrthographic25D { get; private set; }
    public GraphicsQualityTier ActiveTier { get; private set; } = GraphicsQualityTier.Medium;

    /// <summary>Perfil estrito de 4 níveis configurado no <see cref="RenderPassGraph"/> (Micro-Fase A.2).</summary>
    public GraphicsQualityProfile ActiveQualityProfile { get; private set; } =
        GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.Medium);

    /// <summary>Plano de alocação de FBO de mundo (0 B no LOW; ≤ 18 MB no MÉDIO; MSAA/SSAA só no mundo).</summary>
    public WorldFboAllocationPlan ActiveWorldFboPlan { get; private set; } =
        WorldFboAllocationPlan.ForProfile(GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.Medium));

    /// <summary>Indica se o contexto OpenGL ativo suporta compressão BC7 (<c>GL_ARB_texture_compression_bptc</c>).</summary>
    public bool IsBptcSupported { get; private set; }

    /// <summary>Telemetria do último passe <see cref="ExecuteToonStagePass"/> (0 B alocados).</summary>
    public bool LastToonStageUsedWorldFbo { get; private set; }
    public bool LastToonStageExecutedPostProcess { get; private set; }
    public int LastToonStageWorldCommands { get; private set; }
    public int LastToonStageZoneACommands { get; private set; }

    /// <summary>Invariante estrutural: Zona A sempre em 1.0× nativo, MSAA 0x e fora de todo pós-processo de mundo.</summary>
    public bool ZoneAIsolatedFromWorldMsaaAndSsaa =>
        ActiveWorldFboPlan.ZoneAIsolatedFromWorldFbo
        && ToonZoneA.IsIsolatedFromWorldPostProcess(this)
        && ZoneAIsolatedFromWorldPostProcess;

    /// <summary>Optional v4.0 <c>Pass 3.5</c> world post-process hook (ADR-0022). Null (0 B VRAM, 0 B GC) in v3.0.0.</summary>
    public Action<WorldPostProcessContext>? OptionalWorldPostProcessHook { get; set; }

    /// <summary>True when <c>Pass 3.5</c> is eligible for the active graphics tier (High/Ultra only) and comfort policy.</summary>
    public bool CanExecuteWorldPostProcess(bool dyslexiaComfortActive = false, bool explicitOverrideEnabled = false) =>
        OptionalWorldPostProcessHook is not null
        && !dyslexiaComfortActive
        && (ActiveTier >= GraphicsQualityTier.High || explicitOverrideEnabled);

    /// <summary>True if the most recent world pass invoked the optional <c>Pass 3.5</c> hook before Pass 4.</summary>
    public bool LastPassExecutedWorldPostProcess { get; private set; }

    /// <summary>Always true: architectural invariant that Pass 4 (Zone A Lexend 1.0x) runs strictly after Pass 3.5.</summary>
    public bool ZoneAIsolatedFromWorldPostProcess =>
        Array.IndexOf(CanonicalPassOrder, RenderPassSlot.Pass3_5_OptionalWorldPostProcess)
        < Array.IndexOf(CanonicalPassOrder, RenderPassSlot.Pass4_ZoneALexend1xNative);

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

        ActiveTier = features.EffectiveTier;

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
    /// Configura o plano de FBO de mundo e isolamento da Zona A para o <see cref="GraphicsQualityProfile"/> ativo
    /// (Micro-Fase A.2 / T-GDD §2.3 e §3.3). Zero alocações no caminho estável.
    /// </summary>
    public void ConfigureForQualityProfile(GraphicsQualityProfile profile, bool bptcSupported = false)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ActiveQualityProfile = profile;
        ActiveTier = GraphicsQualityProfiles.ToTier(profile.Level);
        ActiveWorldFboPlan = WorldFboAllocationPlan.ForProfile(profile);
        IsBptcSupported = bptcSupported;
    }

    /// <summary>Zera a telemetria do <see cref="ToonStage"/> no início do quadro: cena que não o usa informa 0.</summary>
    public void ResetToonStageTelemetry()
    {
        LastToonStageUsedWorldFbo = false;
        LastToonStageExecutedPostProcess = false;
        LastToonStageWorldCommands = 0;
        LastToonStageZoneACommands = 0;
    }

    /// <summary>
    /// Executa um quadro completo do <see cref="ToonStage"/> nas 12 faixas canônicas de Z-Index (0..1100):
    /// <list type="number">
    ///   <item>Abre FBO de mundo (se <see cref="WorldFboAllocationPlan.UsesOffscreenWorldFbo"/> — nunca no LOW)</item>
    ///   <item>Executa Pass 1..3 (Z 0..749: Parallax 1–4, Grade 32×32, Props, Lalá Rig 2D, Iluminação 2D)</item>
    ///   <item>Executa Pass 3.5 (Z 750..799 + hook opcional) estritamente quando permitido pelo perfil e fora do Modo Conforto</item>
    ///   <item><b>FECHA o FBO de mundo / resolve MSAA/SSAA antes de Z 800</b></item>
    ///   <item>Executa Pass 4 (Zona A e HUD: Z 800..999) e Pass 5 (Legendas, Íris e F3: Z 1000..1100) em 1.0× nativo</item>
    /// </list>
    /// Estritamente 0 B alocados por quadro.
    /// </summary>
    public void ExecuteToonStagePass(
        ToonStage stage,
        GraphicsQualityProfile? profile = null,
        Action<WorldFboAllocationPlan>? beginWorldFbo = null,
        Action<WorldFboAllocationPlan>? endWorldFboAndComposite = null)
    {
        ArgumentNullException.ThrowIfNull(stage);

        var activeProfile = profile ?? ActiveQualityProfile;
        var plan = profile is not null ? WorldFboAllocationPlan.ForProfile(activeProfile) : ActiveWorldFboPlan;
        ActiveQualityProfile = activeProfile;
        ActiveWorldFboPlan = plan;
        ActiveTier = GraphicsQualityProfiles.ToTier(activeProfile.Level);

        stage.SortStableZeroAlloc();

        LastToonStageUsedWorldFbo = plan.UsesOffscreenWorldFbo;
        if (plan.UsesOffscreenWorldFbo)
            beginWorldFbo?.Invoke(plan);

        // Pass 1..3: todo o conteúdo de mundo (Z 0..749) dentro do FBO de mundo (MSAA/SSAA).
        var worldCount = stage.ExecuteRange(ToonZIndex.MinAllowed, ToonZIndex.WorldPrePostProcessMaxZ);

        // Pass 3.5: pós-processo cinematográfico de mundo (Z 750..799) — bloqueado no LOW, MÉDIO e Modo Conforto.
        var executedPost = false;
        if (plan.PostProcessEnabledOnWorld)
        {
            var postCmds = stage.ExecuteRange(ToonZIndex.WorldPostProcessMinZ, ToonZIndex.WorldMaxZ);
            var hookRan = ExecuteOptionalWorldPostProcessPass(
                dyslexiaComfortActive: activeProfile.VisualComfortModeActive,
                explicitOverrideEnabled: false);
            worldCount += postCmds;
            executedPost = postCmds > 0 || hookRan;
        }

        LastToonStageExecutedPostProcess = executedPost;

        // BARREIRA ARQUITETURAL: fecha e compõe o FBO de mundo ESTRITAMENTE ANTES de Z 800 (Zona A).
        if (plan.UsesOffscreenWorldFbo)
            endWorldFboAndComposite?.Invoke(plan);

        // Pass 4 (Zona A + HUD: 800..999) e Pass 5 (Legendas + Íris + F3: 1000..1100) sempre 1.0× nativo!
        var zoneACount = stage.ExecuteRange(ToonZIndex.ZoneANativeBoundaryZ, ToonZIndex.MaxAllowed);

        LastToonStageWorldCommands = worldCount;
        LastToonStageZoneACommands = zoneACount;
        stage.RecordFrameSummary(worldCount, zoneACount);
    }

    /// <summary>
    /// Executes Pass 1 (optional 2D sky backdrop) + Pass 2 (3D or Orthographic 2.5D world) + optional Pass 3.5
    /// (world-only post-process hook) through the active upscaler/AA strategy while guaranteeing 2D Zone A
    /// typography (Pass 4) remains strictly outside all world passes.
    /// </summary>
    public void ExecuteWorld3DPass(
        Camera3D camera,
        Action draw3D,
        Action? drawSkyBackdrop2D = null,
        Fsr1Upscaler3DPass? fsr1 = null,
        Taa3DPass? taa3D = null,
        bool dyslexiaComfortActive = false)
    {
        ArgumentNullException.ThrowIfNull(draw3D);
        LastPassWasOrthographic25D = camera.Projection == CameraProjection.Orthographic;
        LastPassExecutedWorldPostProcess = false;

        var resolvedTaa = taa3D ?? Taa3DPass.Active;
        var resolvedFsr = fsr1 ?? Fsr1Upscaler3DPass.Active;

        if (ActiveMode == Render3DUpscaleMode.Taa3DWithCas && resolvedTaa is { IsActive: true })
        {
            resolvedTaa.Execute3DPass(camera, draw3D, drawSkyBackdrop2D);
        }
        else if (ActiveMode is Render3DUpscaleMode.Fsr1EasuOnly or Render3DUpscaleMode.Fsr1EasuRcas && resolvedFsr is { IsActive: true })
        {
            resolvedFsr.Execute3DPass(camera, draw3D, drawSkyBackdrop2D);
        }
        else
        {
            drawSkyBackdrop2D?.Invoke();
            VirtualScreen.Draw3D(camera, draw3D);
        }

        // Pass 3.5: Optional classic film post-process (ADR-0022) — strictly BEFORE Pass 4 (Zone A Lexend 1.0x!)
        ExecuteOptionalWorldPostProcessPass(dyslexiaComfortActive);
    }

    /// <summary>
    /// Executes optional <c>Pass 3.5</c> strictly on world content (never Zone A reading text).
    /// Safe zero-allocation no-op in <c>v3.0.0</c> or when <paramref name="dyslexiaComfortActive"/> is true.
    /// </summary>
    public bool ExecuteOptionalWorldPostProcessPass(bool dyslexiaComfortActive = false, bool explicitOverrideEnabled = false)
    {
        if (!CanExecuteWorldPostProcess(dyslexiaComfortActive, explicitOverrideEnabled))
        {
            LastPassExecutedWorldPostProcess = false;
            return false;
        }

        OptionalWorldPostProcessHook?.Invoke(new WorldPostProcessContext(
            EffectiveTier: ActiveTier,
            IsOrthographic25D: LastPassWasOrthographic25D,
            DyslexiaComfortActive: dyslexiaComfortActive,
            TargetWidth: VirtualScreen.Width,
            TargetHeight: VirtualScreen.Height));
        LastPassExecutedWorldPostProcess = true;
        return true;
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
