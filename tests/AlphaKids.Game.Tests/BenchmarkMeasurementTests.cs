using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Progress;
using AlphaKids.Game.Core;
using AlphaKids.Game.Debug;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Scenes;
using Raylib_cs;

namespace AlphaKids.Game.Tests;

/// <summary>
/// <c>--bench-json</c>: a medição precisa de janela, então aqui se testa o que decide o que é medido (opções,
/// processos por perfil, gravador de quadros, cenas) e que o modo sem GPU não informa tempo de quadro nenhum.
/// </summary>
[Collection("HeadlessInput")]
public sealed class BenchmarkMeasurementTests
{
    [Fact]
    public void BudgetAudit_ReportsNoFrameTimingAtAll()
    {
        var report = BenchmarkAuditRunner.RunBudgetAudit(new HardwareCapabilities(8.0, 8, ""));
        var json = report.ToJson();

        Assert.Equal(BenchmarkMode.BudgetAuditOnly, report.Mode);
        Assert.Equal(BenchmarkAuditReport.BudgetAuditSummary, report.Summary);
        Assert.Null(report.Measurement);
        Assert.Null(report.FrameTargetsMet);
        Assert.Equal(4, report.Profiles.Count);
        // Sem GPU não há o que recomendar nem BPTC para afirmar; o FBO previsto aparece com nome próprio
        Assert.Null(report.BootRecommendedProfile);
        Assert.Contains("\"bptcSupported\": null", json, StringComparison.Ordinal);
        Assert.Contains("\"frameTargetP95Ms\": 16.67,", json, StringComparison.Ordinal); // sem resto de float
        Assert.True(report.Profiles[^1].PlannedWorldFboVramMb > 0);
        Assert.NotNull(BenchmarkAuditRunner
            .RunBudgetAudit(new HardwareCapabilities(8.0, 8, "Intel(R) UHD Graphics")).BootRecommendedProfile);
        Assert.All(report.Profiles, p =>
        {
            Assert.Null(p.Scenes);
            Assert.Null(p.WorstSceneP95Ms);
            Assert.Null(p.WorstSceneP99Ms);
            Assert.Null(p.MeetsFrameTarget);
            Assert.Null(p.ProcessWorkingSetMb);
            Assert.Null(p.RamWithinBudget);
            Assert.True(p.IsFullyBudgetCompliant); // VRAM e comandos continuam julgados
        });
        Assert.Contains("\"ramWithinBudget\": null", json, StringComparison.Ordinal);
        foreach (var invented in new[] { "\"fps\"", "\"averageFps\"", "\"ewmaMs\"", "\"lastCpuMs\"", "\"frameTime\"", "\"processRamMb\"" })
            Assert.DoesNotContain(invented, json, StringComparison.Ordinal);
    }

    [Fact]
    public void BenchJson_MeasuresInAHiddenWindowWithoutTouchingUserData()
    {
        var measured = LaunchOptions.Parse(["--bench-json", "bench.json"]);
        Assert.True(measured.IsBenchmarkMeasurement);
        Assert.True(measured.DevServices);
        Assert.True(measured.Hidden);
        Assert.Equal(LaunchOptions.DefaultBenchFrames, measured.BenchFrames);
        Assert.Equal(LaunchOptions.DefaultBenchWarmupFrames, measured.BenchWarmupFrames);

        var visible = LaunchOptions.Parse(["--bench-json", "--bench-visible", "--bench-frames", "1", "--bench-warmup", "99999"]);
        Assert.False(visible.Hidden);
        Assert.Equal(60, visible.BenchFrames);
        Assert.Equal(3_600, visible.BenchWarmupFrames);

        var headless = LaunchOptions.Parse(["--bench-json", "--bench-headless"]);
        Assert.False(headless.IsBenchmarkMeasurement);
        Assert.False(headless.DevServices);

        var withShot = LaunchOptions.Parse(["--bench-json", "--screenshot", "a.png", "--frames", "5"]);
        Assert.False(withShot.IsScreenshotMode);
    }

    [Theory]
    [InlineData(GraphicsQualityLevel.Low)]
    [InlineData(GraphicsQualityLevel.Medium)]
    [InlineData(GraphicsQualityLevel.High)]
    [InlineData(GraphicsQualityLevel.VeryHigh)]
    public void ChildProcess_ReceivesTheProfileAndTheRequestedScene(GraphicsQualityLevel level)
    {
        var parent = LaunchOptions.Parse(
            ["--bench-json", "out.json", "--bench-frames", "300", "--scene", "album", "--seed", "7"]);

        var child = LaunchOptions.Parse([.. BenchmarkAuditRunner.BuildChildArguments(parent, level)]);

        Assert.True(child.IsBenchmarkMeasurement);
        Assert.Equal(level, GraphicsQualityProfiles.TryFromTier(child.QualityOverride!.Value));
        Assert.Equal(300, child.BenchFrames);
        Assert.Equal(parent.BenchWarmupFrames, child.BenchWarmupFrames);
        Assert.Equal("album", child.SceneName);
        Assert.Equal(7, child.Seed);
        Assert.Null(child.BenchJsonOutputPath);
    }

    [Fact]
    public void ChildProcess_ForwardsTheMinigameAndDifficulty()
    {
        var parent = LaunchOptions.Parse(["--bench-json", "--minigame", "MemoryMatch", "--difficulty", "3"]);

        var child = LaunchOptions.Parse([.. BenchmarkAuditRunner.BuildChildArguments(parent, GraphicsQualityLevel.Low)]);

        Assert.Equal(ExerciseType.MemoryMatch, child.MiniGame);
        Assert.Equal(3, child.Difficulty);
        Assert.Equal(["minigame:MemoryMatch"], BenchmarkSession.ResolveScenes(child));
    }

    [Fact]
    public void DefaultScenes_AllExistInTheSceneLauncher()
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 42);

        Assert.Equal(BenchmarkSession.DefaultScenes, BenchmarkSession.ResolveScenes(LaunchOptions.Parse(["--bench-json"])));
        Assert.All(BenchmarkSession.DefaultScenes, name => Assert.NotNull(DevSceneLauncher.TryCreate(name, services)));
    }

    [Fact]
    public void FrameRecorder_DropsTheWarmupAndAveragesOnlyMeasuredFrames()
    {
        var recorder = new BenchmarkFrameRecorder(warmupFrames: 2, measuredFrames: 4);

        recorder.Add(500, 100, 100, 10_000);
        recorder.Add(500, 100, 100, 10_000);
        Assert.Equal(0, recorder.MeasuredCount);
        for (var i = 1; i <= 4; i++)
            recorder.Add(10 * i, i, 2 * i, 8 * i);
        recorder.Add(900, 900, 900, 900);

        Assert.True(recorder.IsComplete);
        Assert.Equal(4, recorder.MeasuredCount);
        Assert.Equal(25, recorder.Stats().AverageMs);
        Assert.Equal(40, recorder.Stats().MaxMs);
        Assert.Equal(2.5, recorder.UpdateAvgMs);
        Assert.Equal(5, recorder.DrawAvgMs);
        Assert.Equal(20, recorder.AllocatedBytesPerFrame);

        recorder.Reset();
        Assert.False(recorder.IsComplete);
        Assert.Equal(0, recorder.MeasuredCount);
    }

    [Fact]
    public void Session_MeasuresEachSceneAfterItsTransitionAndBuildsTheMeasuredReport()
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(
            seed: 42, hardware: new HardwareCapabilities(32.0, 16, "NVIDIA GeForce RTX 4070"));
        var options = LaunchOptions.Parse(["--bench-json", "--bench-frames", "60", "--bench-warmup", "0"]);
        var session = new BenchmarkSession(options);
        var names = BenchmarkSession.DefaultScenes.ToList();
        GraphicsQualityRuntime.Reset3DTelemetry();
        services.Scenes.Go(session.CreateCurrentScene(services));
        // Só a primeira cena passa pelo ToonStage, como a do título no jogo
        var stage = new ToonStage();
        for (var i = 0; i < 3; i++)
            stage.Enqueue(ToonZIndex.SkyBackdrop, () => { });
        services.PassGraph.ExecuteToonStagePass(stage, services.QualityManager.ActiveProfile);

        const int forcedCollections = 200;
        var collectedIn = new HashSet<string>();
        var done = false;
        for (var frame = 0; frame < 2_000 && !done; frame++)
        {
            services.Scenes.Update(1f / 60f);
            var transitioning = services.Scenes.IsTransitioning;
            // Coletas durante o esmaecimento de cada cena não são dela
            if (transitioning && collectedIn.Add(session.CurrentScene))
            {
                for (var i = 0; i < forcedCollections; i++)
                    GC.Collect(0);
            }

            // Cada cena tem o seu tempo; um quadro de transição (500 ms) não pode entrar na estatística
            double ms = transitioning ? 500 : 2 + names.IndexOf(session.CurrentScene);
            done = session.EndFrame(services, ms, 0.5, 0.25, 0);
        }

        Assert.True(done);
        Assert.Equal(names.Count, collectedIn.Count);

        // Um bloco nativo já liberado deixa o pico bem acima do conjunto de trabalho atual
        const int block = 128 * 1024 * 1024;
        var native = Marshal.AllocHGlobal(block);
        for (var offset = 0; offset < block; offset += 4096)
            Marshal.WriteByte(native, offset, 1);
        Marshal.FreeHGlobal(native);

        using var process = Process.GetCurrentProcess();
        var peakBeforeMb = process.PeakWorkingSet64 / 1048576.0;
        var report = session.BuildReport(services, services.Hardware, new BenchmarkRunSettings(
            "GPU", "Vendor", "3.3", "Windows", 1280, 720, options.Hidden, false, 0, 60));

        Assert.Equal(BenchmarkMode.Measured, report.Mode);
        Assert.Equal(BenchmarkAuditReport.MeasuredSummary + BenchmarkAuditReport.HiddenWindowNote, report.Summary);
        Assert.True(report.FrameTargetsMet);
        var profile = Assert.Single(report.Profiles);
        var scenes = Assert.IsAssignableFrom<IReadOnlyList<BenchmarkSceneResult>>(profile.Scenes);
        Assert.Equal(names, scenes.Select(s => s.Scene));
        for (var i = 0; i < scenes.Count; i++)
        {
            Assert.Equal(60, scenes[i].FrameTime.Frames);
            Assert.Equal(2 + i, scenes[i].FrameTime.AverageMs);
            Assert.Equal(2 + i, scenes[i].FrameTime.MaxMs);
            Assert.InRange(scenes[i].Gen0Collections, 0, forcedCollections - 1);
            Assert.Equal(i == 0 ? 3 : 0, scenes[i].StageDrawCommands);
        }

        Assert.Equal(2 + names.Count - 1, profile.WorstSceneP95Ms);

        // RAM é o pico do processo (não o conjunto de trabalho do momento), e o veredito sai dele
        process.Refresh();
        Assert.InRange(
            profile.ProcessWorkingSetMb!.Value,
            peakBeforeMb - 0.01,
            process.PeakWorkingSet64 / 1048576.0 + 0.01);
        Assert.Equal(profile.ProcessWorkingSetMb <= profile.MaxRamBudgetMb, profile.RamWithinBudget);
        var overlay = PerfOverlayRenderer.CaptureSnapshot(services);
        Assert.True(overlay.WorldFboVramMb > 0);
        Assert.Equal(overlay.WorldFboVramMb, profile.PlannedWorldFboVramMb);
        Assert.Equal(Math.Round(overlay.TotalVramMb - overlay.WorldFboVramMb, 2), scenes[^1].TotalVramMb);
        Assert.Equal(scenes.Max(s => s.TotalVramMb), profile.TotalVramMb);
    }

    [Fact]
    public void Session_RefusesToMeasureASceneThatLeftOnItsOwn()
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 42);
        var session = new BenchmarkSession(LaunchOptions.Parse(
            ["--bench-json", "--scene", "album", "--bench-frames", "60", "--bench-warmup", "0"]));
        services.Scenes.Go(session.CreateCurrentScene(services));
        SettleTransition(services);
        Assert.False(session.EndFrame(services, 5, 1, 1, 0));

        services.Scenes.Go(new WorldMapScene(services));
        SettleTransition(services);

        var error = Assert.Throws<InvalidOperationException>(() => session.EndFrame(services, 5, 1, 1, 0));
        Assert.Contains("album", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ToonStageTelemetry_DoesNotCarryOverToTheNextFrame()
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 42);
        var stage = new ToonStage();
        stage.Enqueue(ToonZIndex.SkyBackdrop, () => { });
        services.PassGraph.ExecuteToonStagePass(stage, services.QualityManager.ActiveProfile);
        Assert.Equal(1, PerfOverlayRenderer.CaptureSnapshot(services).DrawCalls);

        services.PassGraph.ResetToonStageTelemetry();

        Assert.Equal(0, PerfOverlayRenderer.CaptureSnapshot(services).DrawCalls);
    }

    [Theory]
    [InlineData("MemoryMach")]
    [InlineData("99")]
    public void UnknownMinigame_IsRefusedInsteadOfMeasuringTheDefaultScenes(string name)
    {
        var options = LaunchOptions.Parse(["--bench-json", "--minigame", name]);

        Assert.Null(options.MiniGame);
        var error = Assert.Throws<ArgumentException>(() => BenchmarkSession.ResolveScenes(options));
        Assert.Contains($"'{name}'", error.Message, StringComparison.Ordinal);
        Assert.Contains(nameof(ExerciseType.MemoryMatch), error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Measurement_IgnoresTheMouseKeyboardAndGamepadOfTheMachine()
    {
        try
        {
            Input.SetHeadlessFrameForTest(new Vector2(10f, 20f), pressed: true, down: true);
            Input.DevicesIgnored = true;

            Input.Update(new Rectangle(0, 0, VirtualScreen.Width, VirtualScreen.Height), 1f);

            Assert.False(Input.Pressed);
            Assert.False(Input.Down);
            Assert.False(Input.Released);
            Assert.Equal(0f, Input.Wheel);
            Assert.Equal(Vector2.Zero, Input.MouseDelta);
            Assert.Equal(new Vector2(VirtualScreen.Width / 2f, VirtualScreen.Height / 2f), Input.Mouse);
            Assert.Equal(default, Input.Continuous);
        }
        finally
        {
            Input.ResetHeadlessForTest();
        }
    }

    [Fact]
    public void ChildTimeout_GrowsWithTheRequestedFrames()
    {
        var standard = BenchmarkAuditRunner.ChildTimeout(LaunchOptions.Parse(["--bench-json"]));
        var longest = BenchmarkAuditRunner.ChildTimeout(LaunchOptions.Parse(["--bench-json", "--bench-frames", "36000"]));

        Assert.True(standard >= TimeSpan.FromMinutes(10));
        // 6 cenas x 36 000 quadros são 1 h a 60 FPS: o limite cobre um jogo três vezes mais lento
        Assert.True(longest >= TimeSpan.FromHours(3));
    }

    [Fact]
    public void Measurement_RunsMutedAndWithTheGovernorOff()
    {
        var reference = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 7);
        var services = new GameServices
        {
            App = DevAppServices.Create(new Random(7)),
            Speech = reference.Speech,
            Sfx = reference.Sfx,
            Scenes = new SceneManager(drawFadeOverlay: _ => { }),
            Options = LaunchOptions.Parse(["--bench-json", "--quality", "high"]),
            Random = new Random(7),
            Hardware = reference.Hardware,
            UsingDevServices = true,
        };

        services.ApplySettings(new ProfileSettings { DynamicPerformanceProtection = true, MasterVolume = 1f });

        Assert.False(services.QualityManager.DynamicGovernorEnabled);
        Assert.Equal(GraphicsQualityLevel.High, services.QualityManager.ActiveProfile.Level);
        Assert.Equal(0f, services.Sfx.EffectsVolume);
        Assert.Equal(0f, services.Sfx.MusicVolume);
        Assert.Equal(0f, services.Speech.Volume);
    }

    private static void SettleTransition(GameServices services)
    {
        for (var i = 0; i < 120 && services.Scenes.IsTransitioning; i++)
            services.Scenes.Update(1f / 60f);
    }
}
