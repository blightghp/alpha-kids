using AlphaKids.Domain.Graphics;

namespace AlphaKids.Domain.Tests;

/// <summary>Estatística dos quadros medidos e montagem do relatório do <c>--bench-json</c> (esquema 2).</summary>
public sealed class BenchmarkReportTests
{
    [Fact]
    public void FrameTimeStats_ComputesPercentilesAndOnePercentLowFromMeasuredFrames()
    {
        // 200 quadros de 200 ms a 1 ms: a ordem de chegada não importa
        var samples = Enumerable.Range(1, 200).Reverse().Select(i => (double)i).ToArray();

        var stats = FrameTimeStats.FromSamples(samples);

        Assert.Equal(200, stats.Frames);
        Assert.Equal(100.5, stats.AverageMs);
        Assert.Equal(Math.Round(1000.0 / 100.5, 3), stats.AverageFps);
        Assert.Equal(100, stats.P50Ms);
        Assert.Equal(190, stats.P95Ms);
        Assert.Equal(198, stats.P99Ms);
        Assert.Equal(200, stats.MaxMs);
        // 1% de 200 = os 2 quadros mais lentos (199 e 200 ms)
        Assert.Equal(Math.Round(2000.0 / 399, 3), stats.OnePercentLowFps);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void FrameTimeStats_RejectsImpossibleSamples(double bad)
    {
        Assert.Throws<ArgumentException>(() => FrameTimeStats.FromSamples([16.0, bad]));
        Assert.Throws<ArgumentException>(() => FrameTimeStats.FromSamples([]));
    }

    [Fact]
    public void FrameTargets_OnlyCountTheRecommendedProfileAndBelow()
    {
        var low = Profile(GraphicsQualityLevel.Low, meets: true);
        var medium = Profile(GraphicsQualityLevel.Medium, meets: true);
        var veryHigh = Profile(GraphicsQualityLevel.VeryHigh, meets: false);

        Assert.True(BenchmarkAuditReport.EvaluateFrameTargets([low, medium, veryHigh], GraphicsQualityLevel.Medium));
        Assert.False(BenchmarkAuditReport.EvaluateFrameTargets([low, medium, veryHigh], GraphicsQualityLevel.VeryHigh));
        Assert.Null(BenchmarkAuditReport.EvaluateFrameTargets([veryHigh], GraphicsQualityLevel.Medium));
        Assert.Null(BenchmarkAuditReport.EvaluateFrameTargets(
            [Profile(GraphicsQualityLevel.Low, meets: null)], GraphicsQualityLevel.Medium));
        Assert.Null(BenchmarkAuditReport.EvaluateFrameTargets([low], recommended: null));
    }

    [Fact]
    public void Merge_JoinsOneReportPerProfileAndRecomputesTheVerdicts()
    {
        var merged = BenchmarkAuditReport.Merge(
        [
            Report(Profile(GraphicsQualityLevel.Low, meets: true), compliant: true),
            Report(Profile(GraphicsQualityLevel.Medium, meets: false), compliant: true),
            Report(Profile(GraphicsQualityLevel.High, meets: true), compliant: false),
        ]);

        Assert.Equal(
            [GraphicsQualityLevel.Low, GraphicsQualityLevel.Medium, GraphicsQualityLevel.High],
            merged.Profiles.Select(p => p.ProfileLevel));
        Assert.False(merged.AllProfilesCompliant);
        Assert.False(merged.FrameTargetsMet);
        Assert.False(merged.Passed);
    }

    [Fact]
    public void Passed_RequiresBudgetsAndFrameTargetsWhenMeasured()
    {
        var ok = Report(Profile(GraphicsQualityLevel.Low, meets: true), compliant: true);

        Assert.True(ok.Passed);
        Assert.True((ok with { FrameTargetsMet = null }).Passed);
        Assert.False((ok with { FrameTargetsMet = false }).Passed);
        Assert.False((ok with { AllProfilesCompliant = false }).Passed);
    }

    [Fact]
    public void ParseFromConsoleOutput_SkipsLogLinesAroundTheJsonObject()
    {
        var report = Report(Profile(GraphicsQualityLevel.Medium, meets: true), compliant: true);
        var output = "WARNING: algo do driver\r\n{ não é o relatório\r\n" + report.ToJson() + "\r\nINFO: fim\r\n";

        var parsed = BenchmarkAuditReport.ParseFromConsoleOutput(output);

        Assert.Equal(BenchmarkAuditReport.CurrentSchemaVersion, parsed.SchemaVersion);
        Assert.Equal(BenchmarkMode.Measured, parsed.Mode);
        Assert.Equal(GraphicsQualityLevel.Medium, Assert.Single(parsed.Profiles).ProfileLevel);
        Assert.Throws<FormatException>(() => BenchmarkAuditReport.ParseFromConsoleOutput("sem relatório"));
    }

    private static BenchmarkAuditReport Report(BenchmarkProfileResult profile, bool compliant) => new(
        AppVersion: "0.0.0",
        SchemaVersion: BenchmarkAuditReport.CurrentSchemaVersion,
        Mode: BenchmarkMode.Measured,
        Summary: BenchmarkAuditReport.MeasuredSummary,
        HardwareGpuLabel: "GPU de teste",
        DetectedRamGb: 8,
        DetectedLogicalCores: 8,
        BootRecommendedProfile: GraphicsQualityLevel.Medium,
        AllProfilesCompliant: compliant,
        FrameTargetsMet: profile.MeetsFrameTarget,
        Measurement: new BenchmarkRunSettings("GPU", "Vendor", "3.3", "Windows", 1280, 720, true, false, 120, 600),
        Profiles: [profile]);

    private static BenchmarkProfileResult Profile(GraphicsQualityLevel level, bool? meets) => new(
        ProfileLevel: level,
        ProfileNamePtBr: level.ToString(),
        VisualComfortMode: false,
        RenderScale: 1f,
        ManagedHeapMb: 10,
        ProcessWorkingSetMb: 200,
        MaxRamBudgetMb: 320,
        RamWithinBudget: true,
        TotalVramMb: 40,
        ToonAtlasVramMb: 40,
        PlannedWorldFboVramMb: 0,
        MaxVramBudgetMb: 96,
        VramWithinBudget: true,
        StageDrawCommands: 8,
        MaxDrawCallsPerFrame: 120,
        StageDrawCommandsWithinBudget: true,
        LalaMeshVertices: 0,
        LalaMeshTriangles: 0,
        XpbdEnabled: false,
        XpbdSubSteps: 0,
        UseBakedCrestFallback: true,
        PreloadStrategy: MemoryPreloadStrategy.SingleContextStrict,
        LoadedAtlasContexts: 1,
        StagedRamContexts: 0,
        StagingRamMb: 0,
        PreloadHits: 0,
        LastContextSwapMs: 0,
        BptcSupported: true,
        ZoneAIsolated: true,
        IsFullyBudgetCompliant: true,
        FrameTargetP95Ms: 16.67,
        WorstSceneP95Ms: meets is null ? null : 10,
        WorstSceneP99Ms: meets is null ? null : 12,
        MeetsFrameTarget: meets,
        Scenes: null);
}
