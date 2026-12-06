using System.Numerics;
using AlphaKids.Domain.Adaptive;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Simulation;
using AlphaKids.Domain.Worlds;
using Xunit;

namespace AlphaKids.Domain.Tests;

public sealed class Stage3GraphKinematicsXpbdFlowTests
{
    [Fact]
    public void IslandStageCatalog_AllFiveIslands_AreValidConnectedGraphsWithValidSkills()
    {
        Assert.Equal(5, IslandStageCatalog.All.Count);

        foreach (var map in IslandStageCatalog.All)
        {
            Assert.InRange(map.Nodes.Count, 6, 10);
            Assert.Contains(map.Nodes, n => n.Kind == StageNodeKind.BossGate);
            Assert.Contains(map.Nodes, n => n.Kind == StageNodeKind.Bonus);

            var nodeIds = map.Nodes.Select(n => n.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            Assert.Equal(map.Nodes.Count, nodeIds.Count); // unique IDs

            // Every edge references valid nodes and produces a valid non-zero Bézier arc-length LUT
            foreach (var edge in map.Edges)
            {
                Assert.Contains(edge.FromId, nodeIds);
                Assert.Contains(edge.ToId, nodeIds);
                Assert.NotEqual(edge.FromId, edge.ToId);

                var curve = map.BuildEdgeCurve(edge, new Vector2(64f, 108f), new Vector2(1152f, 444f));
                Assert.True(curve.TotalLength > 20f);
            }

            // Every station is reachable from the StartNode via BFS (no orphaned nodes!)
            foreach (var node in map.Nodes)
            {
                Assert.InRange(node.NormalizedPos.X, 0.05f, 0.95f);
                Assert.InRange(node.NormalizedPos.Y, 0.10f, 0.85f);
                Assert.NotEmpty(node.Skills);

                foreach (var skill in node.Skills)
                    Assert.NotNull(Curriculum.Curriculum.TryGet(skill.Value));

                var path = map.FindShortestPath(map.StartNode.Id, node.Id);
                Assert.NotEmpty(path);
                Assert.Equal(map.StartNode.Id, path[0]);
                Assert.Equal(node.Id, path[^1]);
            }
        }
    }

    [Fact]
    public void IslandStageMap_UnlocksRegularBonusAndRemediationStationsAdaptively()
    {
        var profile = new ChildProfile { Name = "Bia" };
        var praia = IslandStageCatalog.Get(1);

        // Fresh child: only the first station is open
        var initial = praia.GetUnlockedStageIds(profile);
        Assert.Single(initial);
        Assert.Contains("p1_rimas", initial);
        Assert.Equal("p1_rimas", praia.GetRecommendedStageId(profile));

        // Completing stage 1 opens stage 2
        profile.Stages["p1_rimas"] = new StageProgressRecord { StageId = "p1_rimas", WorldId = 1, BestStars = 2 };
        var after1 = praia.GetUnlockedStageIds(profile);
        Assert.Contains("p2_silabas", after1);
        Assert.Equal("p2_silabas", praia.GetRecommendedStageId(profile));

        // Earning >= 2 stars on p4_vogais_ae opens the golden Bonus detour!
        profile.Stages["p2_silabas"] = new StageProgressRecord { StageId = "p2_silabas", WorldId = 1, BestStars = 2 };
        profile.Stages["p3_som_inicial"] = new StageProgressRecord { StageId = "p3_som_inicial", WorldId = 1, BestStars = 2 };
        profile.Stages["p4_vogais_ae"] = new StageProgressRecord { StageId = "p4_vogais_ae", WorldId = 1, BestStars = 2 };
        var after4 = praia.GetUnlockedStageIds(profile);
        Assert.Contains("p_bonus_estrelas", after4);
        Assert.Contains("p5_vogais_iou", after4);

        // Flagged mirror error pattern unlocks Remediation bridge automatically when parent is open!
        var floresta = IslandStageCatalog.Get(2);
        profile.Stages["f1_labiais"] = new StageProgressRecord { StageId = "f1_labiais", WorldId = 2, BestStars = 1 };
        for (var i = 0; i < 4; i++)
        {
            profile.RecentAnswers.Add(new AnswerRecord
            {
                At = DateTimeOffset.UtcNow,
                SkillId = "D.ESPELHADAS",
                Expected = "B",
                Wrong = ["D"],
                FirstTryCorrect = false,
            });
        }

        var flUnlocked = floresta.GetUnlockedStageIds(profile);
        Assert.Contains("f2_liquidas", flUnlocked);
        Assert.Contains("f4_remed_espelho", flUnlocked);
    }

    [Fact]
    public void InverseKinematics2D_TwoBoneAndFabrik_PreserveBoneLengthsAndReachTarget()
    {
        var root = new Vector2(100f, 500f);
        var target = new Vector2(138f, 472f);
        const float l1 = 30f;
        const float l2 = 28f;

        var res = InverseKinematics2D.SolveTwoBone(root, target, l1, l2, bendClockwise: false);

        Assert.Equal(l1, Vector2.Distance(res.Root, res.Elbow), 3);
        Assert.Equal(l2, Vector2.Distance(res.Elbow, res.EndEffector), 3);
        Assert.True(Vector2.Distance(res.EndEffector, target) < 0.05f);

        // Safety against NaN / Infinity
        var safeNan = InverseKinematics2D.SolveTwoBone(new Vector2(float.NaN, 0f), target, l1, l2);
        Assert.Equal(Vector2.Zero, safeNan.EndEffector);

        // FABRIK 5-joint flexible spine chain converges within 4 iterations with zero heap allocation
        Vector2[] init = [new(0, 0), new(20, 0), new(40, 0), new(60, 0), new(80, 0)];
        var chain = new FabrikChain2D(init);
        chain.Solve(Vector2.Zero, new Vector2(52f, 34f), iterations: 6); // warm-up JIT

        var before = GC.GetAllocatedBytesForCurrentThread();
        chain.Solve(Vector2.Zero, new Vector2(46f, -38f), iterations: 6);
        var after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, after - before);

        Assert.True(Vector2.Distance(chain.Joints[^1], new Vector2(46f, -38f)) < 0.5f);
        for (var i = 0; i < chain.JointCount - 1; i++)
            Assert.Equal(20f, Vector2.Distance(chain.Joints[i], chain.Joints[i + 1]), 2);
    }

    [Fact]
    public void XpbdSolver2D_FourSubsteps_IsStablePreservesConstraintsAndAllocatesZeroBytes()
    {
        var xpbd = new XpbdSolver2D(maxParticles: 64, maxConstraints: 64);
        var startIdx = xpbd.BuildPinnedChain(new Vector2(100f, 100f), new Vector2(400f, 100f), segments: 8, sagFactor: 1.05f, compliance: 0.0001f);
        Assert.Equal(0, startIdx);
        Assert.Equal(9, xpbd.ParticleCount);
        Assert.Equal(8, xpbd.ConstraintCount);

        // Warm-up JIT
        xpbd.Step(1f / 60f, new Vector2(0f, 360f), new Vector2(40f, 0f));

        // Strict ZERO-ALLOCATION check over 120 frames (480 XPBD substeps!)
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var f = 0; f < 120; f++)
            xpbd.Step(1f / 60f, new Vector2(0f, 360f), new Vector2(30f, 0f), damping: 1.8f);
        var after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, after - before);

        // Pinned endpoints must remain fixed; middle hangs smoothly in finite catenary below y=100
        Assert.Equal(new Vector2(100f, 100f), xpbd.GetPosition(0));
        Assert.Equal(new Vector2(400f, 100f), xpbd.GetPosition(8));
        var mid = xpbd.GetPosition(4);
        Assert.True(float.IsFinite(mid.X) && float.IsFinite(mid.Y));
        Assert.InRange(mid.Y, 102f, 220f);

        // Non-finite inputs must be rejected cleanly
        Assert.Equal(-1, xpbd.AddParticle(float.NaN, 0f, 1f));
        Assert.Equal(-1, xpbd.AddParticle(0f, 0f, -1f));
        Assert.Throws<ArgumentOutOfRangeException>(() => xpbd.GetPosition(999));
    }

    [Fact]
    public void FlowField2D_SteersAroundProtectedReadingZones_WithZeroAllocSampling()
    {
        var ff = new FlowField2D(1280f, 720f);
        // Protect central reading card zone
        ff.AddExclusionRect(320f, 200f, 640f, 300f, cost: 255);
        ff.Rebuild(new Vector2(1180f, 80f), new Vector2(0.4f, 0f));

        Assert.True(ff.IsInsideExclusionZone(640f, 350f));
        Assert.False(ff.IsInsideExclusionZone(60f, 60f));
        Assert.InRange(ff.FixedMemoryBytes, 4_000, 16_000);

        // Warm-up JIT
        var sample0 = ff.SampleDirection(640f, 350f);
        Assert.InRange(sample0.Length(), 0.95f, 1.05f);

        // Strict zero-allocation O(1) sampling across 500 queries
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 500; i++)
        {
            var d = ff.SampleDirection((i * 19f) % 1280f, (i * 13f) % 720f);
            if (!float.IsFinite(d.X)) throw new InvalidOperationException("Non-finite flow");
        }

        var after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, after - before);
    }

    [Fact]
    public void SpatialHashGrid2D_AndMorton2D_MatchBruteForceWithZeroAllocations()
    {
        // Morton Z-order locality check
        Assert.Equal(0u, Morton2D.Encode(0, 0));
        Assert.Equal(1u, Morton2D.Encode(1, 0));
        Assert.Equal(2u, Morton2D.Encode(0, 1));
        Assert.Equal(3u, Morton2D.Encode(1, 1));

        var grid = new SpatialHashGrid2D(cellSize: 48f, maxItems: 128);
        var pts = new Vector2[40];
        var rng = new Random(42);
        for (var i = 0; i < pts.Length; i++)
        {
            pts[i] = new Vector2(100f + (rng.NextSingle() * 600f), 100f + (rng.NextSingle() * 400f));
            Assert.True(grid.Insert(i, pts[i].X, pts[i].Y));
        }

        // Reject NaN cleanly
        Assert.False(grid.Insert(999, float.NaN, 100f));

        // Compare SpatialHashGrid2D results against exact brute-force search
        var queryCenter = new Vector2(360f, 280f);
        const float radius = 95f;
        Span<int> buffer = stackalloc int[64];

        // Warm-up JIT
        var warmCount = grid.QueryRadius(queryCenter.X, queryCenter.Y, radius, buffer);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var count = grid.QueryRadius(queryCenter.X, queryCenter.Y, radius, buffer);
        var after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, after - before);
        Assert.Equal(warmCount, count);

        var expected = Enumerable.Range(0, pts.Length)
            .Where(i => Vector2.Distance(pts[i], queryCenter) <= radius)
            .OrderBy(i => i)
            .ToArray();
        var actual = buffer[..count].ToArray().OrderBy(i => i).ToArray();
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Stage3SecurityHardening_GuardsHugeSpatialQueriesNaNInputsAndPoolOverflow()
    {
        // SEC-19: Extreme radius or far coordinates must never cause integer overflow or duplicate matches across bucket collisions
        var grid = new SpatialHashGrid2D(cellSize: float.NaN, maxItems: 32);
        Assert.True(grid.Insert(7, 100f, 100f));
        Span<int> buf = stackalloc int[16];

        var hugeCount = grid.QueryRadius(100f, 100f, 1e9f, buf);
        Assert.InRange(hugeCount, 0, 1); // Never duplicates item 7 even across 32x32 cell span
        Assert.Equal(0, grid.QueryRadius(1e12f, 1e12f, 50f, buf));

        // SEC-21: BuildPinnedChain must atomically reject overflow & NaN without leaving partial orphan particles
        var smallSolver = new XpbdSolver2D(maxParticles: 6, maxConstraints: 6);
        Assert.Equal(-1, smallSolver.BuildPinnedChain(new Vector2(float.NaN, 0f), new Vector2(100f, 0f), 4));
        Assert.Equal(0, smallSolver.ParticleCount);
        Assert.Equal(-1, smallSolver.BuildPinnedChain(new Vector2(0f, 0f), new Vector2(100f, 0f), 10)); // needs 11 particles > 6
        Assert.Equal(0, smallSolver.ParticleCount);

        // FlowField2D finite constructor guard
        var ff = new FlowField2D(float.NaN, float.PositiveInfinity);
        ff.Rebuild(new Vector2(float.NaN, 0f), new Vector2(float.NaN, 0f));
        var dir = ff.SampleDirection(50f, 50f);
        Assert.True(float.IsFinite(dir.X) && float.IsFinite(dir.Y));
    }
}
