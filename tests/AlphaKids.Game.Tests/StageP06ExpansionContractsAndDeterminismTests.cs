using System.Numerics;
using AlphaKids.Application;
using AlphaKids.Application.Abstractions;
using AlphaKids.Application.Expansion;
using AlphaKids.Application.Services;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Simulation;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;

namespace AlphaKids.Game.Tests;

/// <summary>
/// Stage P-06 (v3.0.0) Expansion-Readiness &amp; Determinism Verification Suite:
/// <list type="bullet">
///   <item>Clean v4.0 plug-and-play contracts (<see cref="IStoryUnlockPolicy"/>, <see cref="IPlatformerStageCatalog"/>, <see cref="IPlatformerLauncher"/>).</item>
///   <item><see cref="RenderPassGraph"/> Pass 3.5 ordering strictly BEFORE Pass 4 (Zone A Lexend 1.0×) and Dyslexia Comfort gate (ADR-0022).</item>
///   <item>Deterministic <see cref="FixedTimestepClock"/> (1/60 s), <c>alpha ∈ [0, 1)</c>, <see cref="GameApp.StepFixedClock"/>, <see cref="XpbdSolver2D"/>, and <see cref="InverseKinematics2D"/> / <see cref="FabrikChain2D"/> (0 B GC).</item>
///   <item>WCAG AAA &amp; Daltonism (<c>colord</c> Protanopia/Deuteranopia/Tritanopia) automated verification of Theme Zone A &amp; Syllable pairs.</item>
/// </list>
/// </summary>
[Collection("HeadlessInput")]
public sealed class StageP06ExpansionContractsAndDeterminismTests
{
    [Fact]
    public void ExpansionContracts_DefaultToSafeNoOpsInV3_AndAcceptPlugAndPlayImplementationsForV4()
    {
        var profile = new ChildProfile { Name = "Lucas" };

        // 1. Default ApplicationFactory wiring in v3.0.0 uses safe no-op contracts
        var defaultApp = ApplicationFactory.Create(
            new InMemoryProfileRepo(),
            new NoOpExporter(),
            new SystemClock(),
            new SystemRandomSource(42));

        Assert.False(defaultApp.StoryUnlocks.IsExpansionActive);
        Assert.False(defaultApp.PlatformerCatalog.HasStages);
        Assert.False(defaultApp.PlatformerLauncher.IsAvailable);

        var eval = defaultApp.StoryUnlocks.Evaluate(profile, "1-A");
        Assert.False(eval.IsMainStoryUnlocked);
        Assert.Equal("EXPANSION_V4_NOT_INSTALLED", eval.ReasonCode);
        Assert.Empty(defaultApp.StoryUnlocks.GetUnlockedExtraStageIds(profile));
        Assert.Empty(defaultApp.PlatformerCatalog.GetAll());
        Assert.Empty(defaultApp.PlatformerCatalog.GetForWorld(1));
        Assert.Null(defaultApp.PlatformerCatalog.TryGet("1-A"));

        var launch = defaultApp.PlatformerLauncher.TryLaunch(new PlatformerLaunchRequest(profile, "1-A", "lala"));
        Assert.Equal(PlatformerLaunchStatus.NotAvailableInCurrentVersion, launch.Status);

        // 2. Plug-and-play v4.0 injection works with zero refactoring of existing layers
        var customPolicy = new StubV4StoryUnlockPolicy();
        var customCatalog = new StubV4Catalog();
        var customLauncher = new StubV4Launcher();

        var v4App = ApplicationFactory.Create(
            new InMemoryProfileRepo(),
            new NoOpExporter(),
            new SystemClock(),
            new SystemRandomSource(42),
            storyUnlockPolicy: customPolicy,
            platformerStageCatalog: customCatalog,
            platformerLauncher: customLauncher);

        Assert.True(v4App.StoryUnlocks.IsExpansionActive);
        Assert.True(v4App.StoryUnlocks.Evaluate(profile, "1-A").IsMainStoryUnlocked);
        Assert.Single(v4App.PlatformerCatalog.GetForWorld(1));
        Assert.Equal(
            PlatformerLaunchStatus.Launched,
            v4App.PlatformerLauncher.TryLaunch(new PlatformerLaunchRequest(profile, "1-A", "tico")).Status);
    }

    [Fact]
    public void RenderPassGraph_Pass3_5_StrictlyPrecedesZoneAPass4_AndHonorsLowMediumAndDyslexiaComfortGates()
    {
        var graph = new RenderPassGraph();
        using var fsr = new Fsr1Upscaler3DPass();
        using var taa = new Taa3DPass();

        // Structural ordering invariant (ADR-0022): Pass 3.5 ALWAYS precedes Pass 4 (Zone A Lexend 1.0x)
        Assert.True(graph.ZoneAIsolatedFromWorldPostProcess);
        var idx35 = Array.IndexOf(RenderPassGraph.CanonicalPassOrder, RenderPassSlot.Pass3_5_OptionalWorldPostProcess);
        var idx4 = Array.IndexOf(RenderPassGraph.CanonicalPassOrder, RenderPassSlot.Pass4_ZoneALexend1xNative);
        Assert.True(idx35 >= 0 && idx4 > idx35);

        // Default v3.0.0: null hook -> strict no-op
        Assert.False(graph.ExecuteOptionalWorldPostProcessPass());
        Assert.False(graph.LastPassExecutedWorldPostProcess);

        var invoked = 0;
        WorldPostProcessContext lastCtx = default;
        graph.OptionalWorldPostProcessHook = ctx =>
        {
            invoked++;
            lastCtx = ctx;
        };

        // Low & Medium (8 GB iGPU baseline): Pass 3.5 disabled by default to preserve >= 60 FPS!
        var medFeatures = HardwareTierAdvisor.BuildPresetFeatures(GraphicsQualityTier.Medium, isIntegratedOrSoftwareGpu: true);
        graph.ConfigureForFeatures(medFeatures, fsr, taa, 1.0f);
        Assert.False(graph.ExecuteOptionalWorldPostProcessPass(dyslexiaComfortActive: false));
        Assert.Equal(0, invoked);

        // High tier: Pass 3.5 eligible when dyslexia comfort is OFF
        var highFeatures = HardwareTierAdvisor.BuildPresetFeatures(GraphicsQualityTier.High, isIntegratedOrSoftwareGpu: false);
        graph.ConfigureForFeatures(highFeatures, fsr, taa, 1.0f);
        Assert.True(graph.ExecuteOptionalWorldPostProcessPass(dyslexiaComfortActive: false));
        Assert.Equal(1, invoked);
        Assert.Equal(GraphicsQualityTier.High, lastCtx.EffectiveTier);
        Assert.True(graph.LastPassExecutedWorldPostProcess);

        // Dyslexia Visual Comfort mode ALWAYS disables Pass 3.5 even on Ultra!
        var ultraFeatures = HardwareTierAdvisor.BuildPresetFeatures(GraphicsQualityTier.Ultra, isIntegratedOrSoftwareGpu: false);
        graph.ConfigureForFeatures(ultraFeatures, fsr, taa, 1.0f);
        Assert.False(graph.ExecuteOptionalWorldPostProcessPass(dyslexiaComfortActive: true, explicitOverrideEnabled: true));
        Assert.Equal(1, invoked);
        Assert.False(graph.LastPassExecutedWorldPostProcess);
    }

    [Fact]
    public void FixedTimestepClock_AndGameAppStepLoop_MaintainStrictHalfOpenAlphaAndFixedStepDeterminism()
    {
        var clock = new FixedTimestepClock();
        var mgr = new SceneManager(drawFadeOverlay: _ => { });
        var fixedStepCount = 0;
        var lastFixedDt = 0f;
        var probe = new FixedStepProbeScene(
            onFixed: dt =>
            {
                fixedStepCount++;
                lastFixedDt = dt;
            });
        mgr.Go(probe);

        // Irregular monitor frame deltas (30Hz, 60Hz, 75Hz, 120Hz, 144Hz, micro-stutters, NaN/0)
        float[] frameDts = [1f / 144f, 1f / 120f, 1f / 75f, 1f / 60f, 1f / 30f, 0.049999f, 0.25f, 0f, -0.01f, float.NaN, 0.0166666f];
        for (var rep = 0; rep < 100; rep++)
        {
            foreach (var rawDt in frameDts)
            {
                var (steps, alpha) = GameApp.StepFixedClock(clock, rawDt, screenshotMode: false);
                Assert.InRange(steps, 0, FixedTimestepClock.DefaultMaxStepsPerFrame);
                Assert.True(alpha >= 0f && alpha < 1f, $"Interpolation alpha must lie strictly in [0, 1); got {alpha}.");

                for (var s = 0; s < steps; s++)
                    mgr.FixedUpdate(clock.FixedStep);
                mgr.Draw(alpha);

                Assert.True(mgr.LastDrawInterpolationAlpha >= 0f && mgr.LastDrawInterpolationAlpha < 1f);
            }
        }

        Assert.True(fixedStepCount > 0);
        Assert.Equal(FixedTimestepClock.DefaultFixedStep, lastFixedDt, 6);
        mgr.Shutdown();
    }

    [Fact]
    public void XpbdAndInverseKinematics_AreBitForBitDeterministic_AndAllocateZeroBytesInHotPath()
    {
        static (Vector2 XpbdTip, TwoBoneIkResult Ik2, Vector2 FabrikTip) RunRun(int ticks)
        {
            var xpbd = new XpbdSolver2D(maxParticles: 16, maxConstraints: 16);
            var root = xpbd.AddParticle(0f, 0f, invMass: 0f);
            var p1 = xpbd.AddParticle(0f, 0.25f, invMass: 1f);
            var p2 = xpbd.AddParticle(0f, 0.50f, invMass: 1f);
            xpbd.AddDistanceConstraint(root, p1, 0.25f, compliance: 0.0001f);
            xpbd.AddDistanceConstraint(p1, p2, 0.25f, compliance: 0.0001f);

            var chain = new FabrikChain2D([Vector2.Zero, new(0.4f, 0f), new(0.8f, 0f), new(1.2f, 0f)]);
            TwoBoneIkResult lastIk = default;

            // Warm up JIT once before measuring steady-state allocations
            xpbd.Step(1f / 60f, new Vector2(0f, 9.8f), Vector2.Zero);
            lastIk = InverseKinematics2D.SolveTwoBone(Vector2.Zero, new Vector2(0.7f, 0.5f), 0.6f, 0.6f);
            chain.Solve(Vector2.Zero, new Vector2(0.9f, 0.4f));

            var beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (var t = 0; t < ticks; t++)
            {
                var x = MathF.Sin(t * 0.05f) * 0.3f;
                xpbd.SetParticlePosition(root, x, 0f);
                xpbd.Step(1f / 60f, new Vector2(0f, 9.8f), new Vector2(-1.4f, 0f), damping: 1.5f, subSteps: 4);
                lastIk = InverseKinematics2D.SolveTwoBone(new Vector2(x, 0f), new Vector2(x + 0.65f, 0.45f), 0.6f, 0.55f);
                chain.Solve(new Vector2(x, 0f), new Vector2(x + 0.85f, 0.35f), iterations: 4);
            }

            var allocDelta = GC.GetAllocatedBytesForCurrentThread() - beforeBytes;
            Assert.Equal(0, allocDelta);
            return (xpbd.GetPosition(p2), lastIk, chain.Joints[^1]);
        }

        var runA = RunRun(ticks: 300);
        var runB = RunRun(ticks: 300);

        Assert.Equal(runA.XpbdTip, runB.XpbdTip);
        Assert.Equal(runA.Ik2, runB.Ik2);
        Assert.Equal(runA.FabrikTip, runB.FabrikTip);
    }

    [Fact]
    public void ColorAndWcagAaaAudit_PassesUnderNormalAndAll3DaltonismSimulations()
    {
        // 1. Official Pindorama Palette Zone A WCAG AAA >= 7:1 under Normal + all 3 dichromatic vision modes
        foreach (var mode in Enum.GetValues<ColorVisionMode>())
        {
            var simInk = ColorAccessibilityAudit.Simulate(PindoramaPalette.ZoneAInkPrimary, mode);
            var simCream = ColorAccessibilityAudit.Simulate(PindoramaPalette.ZoneACream, mode);
            var ratio = ColorAccessibilityAudit.ContrastRatio(simInk, simCream);
            Assert.True(ratio >= ColorAccessibilityAudit.WcagAaaNormalText,
                $"Pindorama Zone A contrast failed WCAG AAA under {mode}: {ratio:F2}:1.");
        }

        // 2. Active runtime Theme Zone A reading surface vs primary ink >= 7:1 WCAG AAA
        var zoneABg = new SrgbColor(Theme.Background.R, Theme.Background.G, Theme.Background.B);
        var zoneAText = new SrgbColor(Theme.Text.R, Theme.Text.G, Theme.Text.B);
        var aaaRatio = ColorAccessibilityAudit.ContrastRatio(zoneAText, zoneABg);
        Assert.True(aaaRatio >= ColorAccessibilityAudit.WcagAaaNormalText,
            $"Runtime Theme Zone A reading contrast must meet WCAG AAA (>= 7:1); got {aaaRatio:F2}:1.");

        // 3. Walkable surface vs Hazard vs Parallax remain perceptually distinct across all 4 vision modes
        Assert.True(
            ColorAccessibilityAudit.MinimumSeparationAcrossVisionModes(PindoramaPalette.PraiaSand, PindoramaPalette.HazardSpikyViolet) >= 120.0,
            "Walkable sand and hazard violet must stay sharply distinct under all vision modes.");
        Assert.True(
            ColorAccessibilityAudit.MinimumSeparationAcrossVisionModes(PindoramaPalette.WalkableTopHighlight, PindoramaPalette.ParallaxDistantHill) >= 90.0,
            "Walkable top edge and distant parallax hill must stay clearly separated.");

        // 4. Runtime Theme SyllableA vs SyllableB stay perceptually distinguishable under Protanopia, Deuteranopia & Tritanopia
        var sylA = new SrgbColor(Theme.SyllableA.R, Theme.SyllableA.G, Theme.SyllableA.B);
        var sylB = new SrgbColor(Theme.SyllableB.R, Theme.SyllableB.G, Theme.SyllableB.B);
        var minSylDelta = ColorAccessibilityAudit.MinimumSeparationAcrossVisionModes(sylA, sylB);
        Assert.True(minSylDelta >= 60.0, $"SyllableA/B must remain distinguishable under all vision modes (minDelta={minSylDelta:F1}).");
    }

    private sealed class FixedStepProbeScene(Action<float> onFixed) : IScene
    {
        public void Enter() { }
        public void Exit() { }
        public void FixedUpdate(float fixedDt) => onFixed(fixedDt);
        public void Update(float dt) { }
        public void Draw() { }
    }

    private sealed class InMemoryProfileRepo : IProfileRepository
    {
        private readonly Dictionary<Guid, ChildProfile> _store = [];
        public IReadOnlyList<ChildProfile> LoadAll() => _store.Values.ToList();
        public ChildProfile? Load(Guid id) => _store.TryGetValue(id, out var p) ? p : null;
        public void Save(ChildProfile profile) => _store[profile.Id] = profile;
        public void Delete(Guid id) => _store.Remove(id);
    }

    private sealed class NoOpExporter : IReportExporter
    {
        public string Export(EducatorReport report) => "report.html";
    }

    private sealed class StubV4StoryUnlockPolicy : IStoryUnlockPolicy
    {
        public bool IsExpansionActive => true;
        public StoryUnlockEvaluation Evaluate(ChildProfile profile, string extraStageId) =>
            new(extraStageId, IsMainStoryUnlocked: true, IsSecretRouteUnlocked: false, RequiresDailyExerciseForReplay: true, "UNLOCKED_BY_EXERCISES");
        public IReadOnlyList<string> GetUnlockedExtraStageIds(ChildProfile profile) => ["1-A"];
    }

    private sealed class StubV4Catalog : IPlatformerStageCatalog
    {
        private static readonly PlatformerStageDescriptor Stage1A = new("1-A", 1, "Orla das Jangadas", "praia", null, false);
        public bool HasStages => true;
        public IReadOnlyList<PlatformerStageDescriptor> GetAll() => [Stage1A];
        public IReadOnlyList<PlatformerStageDescriptor> GetForWorld(int worldId) => worldId == 1 ? [Stage1A] : [];
        public PlatformerStageDescriptor? TryGet(string stageId) => string.Equals(stageId, "1-A", StringComparison.OrdinalIgnoreCase) ? Stage1A : null;
    }

    private sealed class StubV4Launcher : IPlatformerLauncher
    {
        public bool IsAvailable => true;
        public PlatformerLaunchResult TryLaunch(PlatformerLaunchRequest request) =>
            new(PlatformerLaunchStatus.Launched, $"Launching {request.ExtraStageId} with {request.HeroId}");
    }
}
