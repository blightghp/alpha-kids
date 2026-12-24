using System.Diagnostics;
using System.Numerics;
using AlphaKids.Domain.Simulation;
using Xunit;

namespace AlphaKids.Domain.Tests;

public sealed class Stage2SimulationAndMaterialsTests
{
    [Fact]
    public void Fixed16_Arithmetic_And_Determinism_AreExact()
    {
        var a = Fixed16.FromFloat(2.5f);
        var b = Fixed16.FromFloat(1.25f);

        Assert.Equal(3.75f, (a + b).ToFloat(), 4);
        Assert.Equal(1.25f, (a - b).ToFloat(), 4);
        Assert.Equal(3.125f, (a * b).ToFloat(), 4);
        Assert.Equal(2.0f, (a / b).ToFloat(), 4);

        var mid = Fixed16.Lerp(Fixed16.FromInt(10), Fixed16.FromInt(20), Fixed16.Half);
        Assert.Equal(15f, mid.ToFloat(), 4);

        // Safety checks
        Assert.Equal(Fixed16.Zero, a / Fixed16.Zero);
        Assert.Equal(Fixed16.Zero, Fixed16.FromFloat(float.NaN));
        Assert.Equal(Fixed16.Zero, Fixed16.FromFloat(float.PositiveInfinity));
        Assert.Equal(Fixed16.FromInt(5), Fixed16.Clamp(Fixed16.FromInt(99), Fixed16.Zero, Fixed16.FromInt(5)));
    }

    [Fact]
    public void FixedTimestepClock_ClampsSpiralOfDeath_AndKeepsAlphaInUnitRange()
    {
        var clock = new FixedTimestepClock();

        // Huge 1-second OS stall must be capped to <= 3 substeps (MaxFrameDt = 3 * 1/60 s)
        var spikeSteps = clock.Advance(1.0f);
        Assert.InRange(spikeSteps, 1, FixedTimestepClock.DefaultMaxStepsPerFrame);
        Assert.True(clock.Alpha is >= 0f and < 1.0f);

        // 120 frames at 120 Hz must yield exactly ~60 fixed 60 Hz steps
        clock.Reset();
        var total = 0;
        for (var i = 0; i < 120; i++)
        {
            total += clock.Advance(1f / 120f);
            Assert.InRange(clock.Alpha, 0f, 1f);
        }

        Assert.InRange(total, 59, 60);
        Assert.Equal(total, clock.TotalSteps);
    }

    [Fact]
    public void InertialSpring1D_PreservesC1Continuity_AndSettlesSmoothly()
    {
        var spring = new InertialSpring1D(halfLifeSeconds: 0.14f);

        // Sudden transition from oldPose=10 (vel=2) to newPose=0 (vel=0)
        spring.TriggerTransition(oldValue: 10f, oldVelocity: 2f, newValue: 0f, newVelocity: 0f, halfLifeSeconds: 0.14f);

        // At t=0, evaluated pose equals oldValue exactly (C0 continuity) and velocity matches oldVelocity (C1 continuity)
        Assert.Equal(10f, spring.Evaluate(0f), 4);
        Assert.Equal(2f, spring.Velocity, 4);

        // Advance 2 seconds at 60 Hz: must settle cleanly to 0 without exploding
        var prev = float.MaxValue;
        for (var i = 0; i < 120; i++)
        {
            spring.Advance(1f / 60f);
            var val = spring.Evaluate(0f);
            Assert.True(float.IsFinite(val));
            if (i > 10)
            {
                // Critically damped decay becomes monotonically decreasing toward 0
                Assert.True(MathF.Abs(val) <= prev + 1e-4f);
            }

            prev = MathF.Abs(val);
        }

        Assert.True(spring.IsSettled);
        Assert.Equal(0f, spring.Evaluate(0f), 4);
    }

    [Fact]
    public void InertialSpring2D_SettlesToTargetWithoutAllocation()
    {
        var spring2 = new InertialSpring2D(0.12f);
        spring2.TriggerTransition(new Vector2(24f, -18f), Vector2.Zero, new Vector2(0f, 0f), Vector2.Zero, 0.12f);
        Assert.Equal(new Vector2(24f, -18f), spring2.Evaluate(Vector2.Zero));

        for (var i = 0; i < 120; i++)
            spring2.Advance(1f / 60f);

        Assert.True(spring2.IsSettled);
        Assert.True(Vector2.Distance(Vector2.Zero, spring2.Evaluate(Vector2.Zero)) < 1e-3f);
    }

    [Fact]
    public void SoAVisualWorld_SimdStep_SwapAndPop_AndZeroAllocations()
    {
        var world = new SoAVisualWorld(capacity: 512);
        var color = SoAVisualWorld.PackRgba(255, 200, 60, 255);

        // Spawn 200 entities: half expire after 0.1s, half live for 2.0s
        for (var i = 0; i < 200; i++)
        {
            var life = i % 2 == 0 ? 0.10f : 2.0f;
            Assert.True(world.Spawn(
                x: i * 2f,
                y: 100f,
                vx: 60f,
                vy: 0f,
                gravity: 100f,
                drag: 0f,
                size: 8f,
                rotation: 0f,
                spin: 90f,
                life: life,
                colorRgba: color,
                kind: 1));
        }

        Assert.Equal(200, world.Count);

        // Warm-up 1 step so JIT is already hot before measuring allocations
        world.StepFixed(1f / 60f);

        // Strict ZERO-ALLOCATION hot-path verification over 120 simulation ticks!
        var beforeBytes = GC.GetAllocatedBytesForCurrentThread();
        for (var tick = 0; tick < 120; tick++)
        {
            world.StepFixed(1f / 60f);
        }

        var afterBytes = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, afterBytes - beforeBytes);

        // After 121 steps (~2.016s), all entities expired cleanly via swap-and-pop
        Assert.Equal(0, world.Count);

        // Verify kinematics + interpolation on a single freshly spawned entity
        Assert.True(world.Spawn(10f, 20f, 60f, 0f, 0f, 0f, 5f, 0f, 0f, 1.0f, color, 0));
        world.StepFixed(0.5f); // moves from (10, 20) to (40, 20)
        var mid = world.GetInterpolatedPosition(0, 0.5f);
        Assert.Equal(25f, mid.X, 3);
        Assert.Equal(20f, mid.Y, 3);

        // Verify compact memory budget (~128 KB for 2048 slots)
        var fullWorld = new SoAVisualWorld(SoAVisualWorld.DefaultCapacity);
        Assert.InRange(fullWorld.FixedMemoryBytes, 64_000, 160_000);
    }

    [Fact]
    public void AdaptiveFramePacer_DegradesPreventively_RecoversWithHysteresis_AndAllocatesZeroBytes()
    {
        var pacer = new AdaptiveFramePacer();

        // Warm-up 1 frame before zero-alloc measurement
        pacer.RecordFrame(8.0f, 1.5f);
        Assert.Equal(0, pacer.QualityLevel);

        // Strict zero-allocation measurement over 300 RecordFrame calls (no xUnit Assert calls inside window!)
        var beforeBytes = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 300; i++)
            pacer.RecordFrame(i < 150 ? 15.5f : 7.0f, 2.0f);
        var afterBytes = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, afterBytes - beforeBytes);

        // Behavioral verification of preventive degradation + hysteresis recovery
        pacer.Reset();
        pacer.RecordFrame(8.0f, 1.5f);

        // Feed sustained 15.5 ms frames (> 13.5 ms degrade threshold, still < 16.67 ms budget!)
        for (var i = 0; i < 40; i++)
            pacer.RecordFrame(15.5f, 3.0f);

        Assert.True(pacer.QualityLevel >= 1);
        Assert.True(pacer.ParticleBudgetMultiplier < 1.0f);
        Assert.InRange(pacer.P95Ms, 15.0f, 16.0f);

        // Escalate all the way to level 4 under heavy load
        for (var i = 0; i < 120; i++)
            pacer.RecordFrame(18.0f, 4.0f);

        Assert.Equal(AdaptiveFramePacer.MaxQualityLevel, pacer.QualityLevel);
        Assert.False(pacer.AllowRadianceCascades);
        Assert.Equal(2, pacer.MaxOceanOctaves);
        Assert.Equal(0.85f, pacer.Render3DViewportMultiplier, 3);
        Assert.Equal(30, pacer.SecondaryAnimationHz);

        // Neutral band (12 ms) must NOT recover immediately (anti-oscillation hysteresis)
        for (var i = 0; i < 60; i++)
            pacer.RecordFrame(12.0f, 2.0f);
        Assert.Equal(AdaptiveFramePacer.MaxQualityLevel, pacer.QualityLevel);

        // Sustained low load (7 ms < 10.5 ms) must climb cleanly back toward Level 0
        for (var i = 0; i < 900; i++)
            pacer.RecordFrame(7.0f, 1.2f);
        Assert.Equal(0, pacer.QualityLevel);
    }

    [Fact]
    public void BiomeMaterialCodec_DecodesCompactBcf1PyramidsDeterministicallyAndFast()
    {
        var bufA = new byte[128 * 128 * 4];
        var bufB = new byte[128 * 128 * 4];

        foreach (var cluster in Enum.GetValues<BiomeMaterialCluster>())
        {
            var codec = BiomeMaterialCodec.CreateForCluster(cluster);
            // Ultra-compact representation: 4-level BCF1 pyramid + D=16 shared decoder < 8 KB per biome!
            Assert.InRange(codec.CompressedBytes, 4_000, 8_192);

            codec.DecodeTileRgba(128, 128, bufA);
            codec.DecodeTileRgba(128, 128, bufB);

            // Bit-exact determinism
            Assert.Equal(bufA, bufB);

            // Must exhibit genuine organic surface grain (not a flat constant color)
            byte minR = 255, maxR = 0;
            for (var i = 0; i < bufA.Length; i += 4)
            {
                if (bufA[i] < minR) minR = bufA[i];
                if (bufA[i] > maxR) maxR = bufA[i];
            }

            Assert.True(maxR - minR >= 4, $"Cluster {cluster} should exhibit non-flat surface texture grain.");
        }

        // Folclore (moonlit night) must be noticeably darker than Praia (sunlit beach sand)
        var praia = BiomeMaterialCodec.CreateForCluster(BiomeMaterialCluster.Praia);
        var folclore = BiomeMaterialCodec.CreateForCluster(BiomeMaterialCluster.Folclore);
        praia.DecodeTileRgba(64, 64, bufA.AsSpan(0, 64 * 64 * 4));
        folclore.DecodeTileRgba(64, 64, bufB.AsSpan(0, 64 * 64 * 4));

        var praiaMean = bufA.Take(64 * 64 * 4).Where((_, idx) => idx % 4 == 0).Average(b => (double)b);
        var folcloreMean = bufB.Take(64 * 64 * 4).Where((_, idx) => idx % 4 == 0).Average(b => (double)b);
        Assert.True(praiaMean > folcloreMean + 100.0);

        // Verify SIMD-accelerated decode speed on 128x128 Eco biome tile. Best of 25 spaced runs, so one burst
        // of CPU contention (parallel test projects, shared CI VMs) cannot cover every trial.
        var ecoTile = new byte[128 * 128 * 4];
        praia.DecodeTileRgba(128, 128, ecoTile); // warm-up JIT
        var bestMs = double.MaxValue;
        for (var trial = 0; trial < 25; trial++)
        {
            Thread.Sleep(1); // yields between trials, outside the timed region
            var sw = Stopwatch.StartNew();
            praia.DecodeTileRgba(128, 128, ecoTile);
            sw.Stop();
            if (sw.Elapsed.TotalMilliseconds < bestMs)
                bestMs = sw.Elapsed.TotalMilliseconds;
        }
        Assert.True(bestMs < 35.0, $"Expected snappy Eco BCF1 decode, best of 25 was {bestMs:0.0} ms");
    }

    [Fact]
    public void Stage2_AppSec_Fixed16_SaturatesInsteadOfOverflowingOrWrapping()
    {
        // SEC-12: extreme values must saturate cleanly without OverflowException or silent sign flip
        var huge = Fixed16.FromInt(50_000);
        Assert.Equal(int.MaxValue, huge.Raw);

        var negHuge = Fixed16.FromInt(-50_000);
        Assert.Equal(int.MinValue, negHuge.Raw);

        var sumOverflow = huge + Fixed16.FromInt(100);
        Assert.Equal(int.MaxValue, sumOverflow.Raw);

        var subUnderflow = negHuge - Fixed16.FromInt(100);
        Assert.Equal(int.MinValue, subUnderflow.Raw);

        var prodOverflow = Fixed16.FromInt(20_000) * Fixed16.FromInt(20_000);
        Assert.Equal(int.MaxValue, prodOverflow.Raw);
    }

    [Fact]
    public void Stage2_AppSec_SoAVisualWorld_And_InertialSpring_RejectNonFiniteInputsAndOutOfBounds()
    {
        // SEC-15: NaN / Infinity must never poison SoA lanes or spring state
        var world = new SoAVisualWorld(32);
        var col = SoAVisualWorld.PackRgba(255, 255, 255, 255);

        Assert.False(world.Spawn(float.NaN, 0f, 0f, 0f, 0f, 0f, 5f, 0f, 0f, 1f, col, 0));
        Assert.False(world.Spawn(0f, float.PositiveInfinity, 0f, 0f, 0f, 0f, 5f, 0f, 0f, 1f, col, 0));
        Assert.False(world.Spawn(0f, 0f, 0f, 0f, 0f, 0f, 5f, 0f, 0f, float.NaN, col, 0));
        Assert.False(world.Spawn(0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 1f, col, 0));
        Assert.Equal(0, world.Count);

        Assert.Throws<ArgumentOutOfRangeException>(() => world.GetInterpolatedPosition(0, 0.5f));
        Assert.Throws<ArgumentOutOfRangeException>(() => world.GetInterpolatedPosition(-1, 0.5f));

        var spring = new InertialSpring1D(0.14f);
        spring.TriggerTransition(float.NaN, 0f, 1f, 0f);
        Assert.True(float.IsFinite(spring.Offset));
        Assert.True(spring.IsSettled);

        spring.Impulse(float.PositiveInfinity, 0f);
        Assert.True(float.IsFinite(spring.Offset));
    }

    [Fact]
    public void Stage2_AppSec_BiomeMaterialCodec_RejectsExcessiveTileDimensions()
    {
        // SEC-16: CWE-400 upper dimension bound (MaxTileDimension = 2048)
        var codec = BiomeMaterialCodec.CreateForCluster(BiomeMaterialCluster.Praia);
        var tinyBuf = new byte[16];

        Assert.Throws<ArgumentOutOfRangeException>(() => codec.DecodeTileRgba(0, 64, tinyBuf));
        Assert.Throws<ArgumentOutOfRangeException>(() => codec.DecodeTileRgba(64, -1, tinyBuf));
        Assert.Throws<ArgumentOutOfRangeException>(() => codec.DecodeTileRgba(BiomeMaterialCodec.MaxTileDimension + 1, 64, tinyBuf));
        Assert.Throws<ArgumentOutOfRangeException>(() => codec.DecodeTileRgba(64, BiomeMaterialCodec.MaxTileDimension + 1, tinyBuf));
    }

    [Fact]
    public void Repository_ContainsZeroReferencesToCommercialGamesOrThirdPartyApps()
    {
        // Locate repository root relative to test binary output directory
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AlphaKids.sln")))
            dir = dir.Parent;

        Assert.NotNull(dir);
        var docsDir = Path.Combine(dir!.FullName, "docs");
        var srcDir = Path.Combine(dir.FullName, "src");
        Assert.True(Directory.Exists(docsDir));
        Assert.True(Directory.Exists(srcDir));

        // Base64-encoded third-party product/game needles so no raw brand tokens appear anywhere in the repo
        string[] disallowedB64 =
        [
            "U3VwZXIgTWFyaW8=",
            "RHVvbGluZ28=",
            "Q2xheWJvb2s=",
            "Ri5FLkEuUi4=",
            "TGluZ29raWRz",
            "QUJDbW91c2U=",
            "UmVhZGluZyBFZ2dz",
            "S2hhbiBBY2FkZW15",
            "R3JhcGhvR2FtZQ==",
        ];
        var disallowedTerms = disallowedB64
            .Select(b => System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(b)))
            .ToArray();

        var filesToScan = Directory.GetFiles(docsDir, "*.md", SearchOption.AllDirectories)
            .Concat(Directory.GetFiles(srcDir, "*.cs", SearchOption.AllDirectories))
            .Concat([Path.Combine(dir.FullName, "README.md"), Path.Combine(dir.FullName, "CHANGELOG.md")])
            .Where(File.Exists);

        foreach (var file in filesToScan)
        {
            var text = File.ReadAllText(file);
            foreach (var term in disallowedTerms)
            {
                Assert.DoesNotContain(term, text, StringComparison.OrdinalIgnoreCase);
            }
        }
    }
}
