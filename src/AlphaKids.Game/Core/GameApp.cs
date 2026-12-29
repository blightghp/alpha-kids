using System.Diagnostics;
using System.Numerics;
using AlphaKids.AI;
using AlphaKids.Application;
using AlphaKids.Application.Abstractions;
using AlphaKids.Application.Services;
using AlphaKids.Domain.Common;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Simulation;
using AlphaKids.Game.Animation;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Debug;
using AlphaKids.Game.Rendering;
using AlphaKids.Infrastructure.Audio;
using AlphaKids.Infrastructure.Diagnostics;
using AlphaKids.Infrastructure.Persistence;
using AlphaKids.Infrastructure.Reports;
using AlphaKids.Infrastructure.Speech;
using AlphaKids.Infrastructure.Updates;
using Raylib_cs;

namespace AlphaKids.Game.Core;

/// <summary>Window, main loop and composition root of the game.</summary>
public sealed class GameApp(LaunchOptions options)
{
    private RenderTexture2D _target;
    private float _pendingRenderScale;
    private readonly PerfOverlayRenderer _perfOverlay = new();
    private readonly SubtitleOverlayRenderer _subtitleOverlay = new();

    /// <summary>Relatório do <c>--bench-json</c>, preenchido quando a medição percorre todas as cenas.</summary>
    public BenchmarkAuditReport? BenchmarkReport { get; private set; }

    public void Run()
    {
        var measuring = options.IsBenchmarkMeasurement;
        var startupRamGb = HardwareProfileDetector.GetTotalSystemRamGb();
        var startupCores = Math.Max(1, Environment.ProcessorCount);
        var useMsaa = options.IsScreenshotMode || HardwareTierAdvisor.ShouldEnableMsaaAtStartup(startupRamGb, startupCores);

        // Na medição não há VSync nem limite de quadros: o tempo de cada quadro é o custo dele
        var flags = measuring ? 0 : ConfigFlags.ResizableWindow | ConfigFlags.VSyncHint;
        if (useMsaa) flags |= ConfigFlags.Msaa4xHint;
        if (options.Hidden) flags |= ConfigFlags.HiddenWindow;
        Raylib.SetConfigFlags(flags);
        Raylib.SetTraceLogLevel(TraceLogLevel.Warning);
        Raylib.InitWindow(1280, 720, "Alpha Kids — Aprender a ler brincando (Léxikognos)");
        if (measuring && !Raylib.IsWindowReady())
            throw new InvalidOperationException("Sem janela OpenGL para medir: use --bench-json com --bench-headless.");
        TrySetWindowIcon();
        Raylib.SetWindowMinSize(960, 540);
        Raylib.SetExitKey(KeyboardKey.Null); // children must not quit by accident
        Raylib.SetTargetFPS(measuring ? 0 : 60);
        Raylib.InitAudioDevice();

        var hardwareCaps = HardwareProfileDetector.DetectAfterWindowInit();
        var initialTier = options.QualityOverride ?? Domain.Progress.GraphicsQualityTier.Auto;
        var initialProfile = Domain.Progress.HardwareTierAdvisor.Resolve(hardwareCaps, initialTier);
        var initialScale = options.IsScreenshotMode ? 1.5f : initialProfile.RenderScale;
        var ecoMode = !options.IsScreenshotMode && initialProfile.EffectiveTier <= GraphicsQualityTier.Medium;
        VirtualScreen.SetRenderScale(initialScale);
        _pendingRenderScale = initialScale;

        _target = CreateRenderTarget(initialScale);

        Fonts.Load(ecoMode: ecoMode);
        foreach (var (pos, frame) in options.Clicks) Input.Simulate(pos, frame);

        var services = CreateServices(hardwareCaps);
        try
        {
            if (!options.Hidden && !options.IsScreenshotMode && !options.DevServices)
            {
                UserDataPaths.EnsureTempDirectory();
                TriggerBackgroundUpdateCheck(services);
            }

            services.ShowPerfOverlay = options.ShowPerfHud;
            services.Shaders.Load();
            services.BiomeAtlas.Initialize(ecoMode);
            services.IllustrationCache.Configure(ecoMode);
            services.Radiance2D.Initialize(
                initialProfile.BaseFeatures.RadianceWidth,
                initialProfile.BaseFeatures.RadianceHeight,
                initialProfile.BaseFeatures.RadianceCascadeCount);
            services.Shaders3D.Load();
            services.Taa3D.Initialize();
            services.Fsr13D.Initialize();
            services.PassGraph.ConfigureForFeatures(
                initialProfile.BaseFeatures,
                services.Fsr13D,
                services.Taa3D,
                dynamic3DScale: 1.0f,
                screenshotMode: options.IsScreenshotMode);
            services.MeshPack.TryLoadDefaultPack(initialProfile.EffectiveTier);

            ShaderLibrary.Active = services.Shaders;
            SingleBiomeAtlasManager.Active = services.BiomeAtlas;
            RetainedIllustrationCache.Active = services.IllustrationCache;
            RetainedBackdropCache.Active = services.BackdropCache;
            RadianceCascades2D.Active = services.Radiance2D;
            Stylized3DShaderLibrary.Active = services.Shaders3D;
            Taa3DPass.Active = services.Taa3D;
            Fsr1Upscaler3DPass.Active = services.Fsr13D;
            RenderPassGraph.Active = services.PassGraph;
            MeshPackLoader.Active = services.MeshPack;
            Art.IconLibrary.ActiveLexicon = services.LexiconIcons;

            services.OnRenderScaleRequested = scale => _pendingRenderScale = Math.Clamp(scale, 1.0f, 1.5f);
            services.SelectProfile(null);
            services.Sfx.SetMusicTheme(services.ActivePreferredTheme);
            var benchmark = measuring ? new BenchmarkSession(options) : null;
            services.Scenes.Go(benchmark?.CreateCurrentScene(services) ?? CreateInitialScene(services));

            var fixedTimestep = options.IsScreenshotMode || measuring;
            Input.DevicesIgnored = measuring;
            if (measuring)
                Input.InteractionEnabled = false; // nem realce sob o ponteiro, nem atalho de teclado
            var screenshotIndex = 0;
            var prevTimestamp = Stopwatch.GetTimestamp();
            var tickToMs = 1000.0 / Stopwatch.Frequency;
            var idleCheckAccum = 0f;

            while (!Raylib.WindowShouldClose() && !services.ShouldExit)
            {
                var frameStart = Stopwatch.GetTimestamp();
                var frameElapsedMs = (float)((frameStart - prevTimestamp) * tickToMs);
                prevTimestamp = frameStart;
                var allocatedAtStart = benchmark is null ? 0L : GC.GetAllocatedBytesForCurrentThread();

                if (MathF.Abs(_pendingRenderScale - VirtualScreen.RenderScale) > 0.01f)
                {
                    Raylib.UnloadRenderTexture(_target);
                    VirtualScreen.SetRenderScale(_pendingRenderScale);
                    _target = CreateRenderTarget(_pendingRenderScale);
                }

                if (!measuring && Raylib.IsKeyPressed(KeyboardKey.F3))
                    services.ShowPerfOverlay = !services.ShowPerfOverlay;

                // Passo fixo também na medição: cada quadro medido desenha o mesmo conteúdo em qualquer máquina
                var rawDt = fixedTimestep ? FixedTimestepClock.DefaultFixedStep : Math.Min(Raylib.GetFrameTime(), 1f / 20f);
                var (fixedSteps, alpha) = StepFixedClock(services.FixedClock, rawDt, fixedTimestep);
                var simDt = fixedSteps > 0 ? fixedSteps * services.FixedClock.FixedStep : rawDt;
                RenderClock.Advance(rawDt);

                services.RefreshDynamicFeatures();
                idleCheckAccum += rawDt;
                if (idleCheckAccum >= 5f)
                {
                    idleCheckAccum = 0f;
                    services.GenerativeAi.UnloadIfIdle(DateTimeOffset.Now);
                }
                services.FixedStepsThisFrame = Math.Max(1, fixedSteps);
                services.InterpolationAlpha = alpha;
                ParticleSystem.GlobalInterpolationAlpha = alpha;
                ParticleSystem.GlobalBudgetMultiplier = services.EffectiveFeatures.FaunaDensityMultiplier;
                ParticleSystem.ActiveGlobalParticles = 0;
                GraphicsQualityRuntime.Reset3DTelemetry();
                services.PassGraph.ResetToonStageTelemetry();
                VirtualScreen.SetDynamic3DScale(services.FramePacer.Render3DViewportMultiplier);

                var letterbox = ComputeLetterbox(out var windowToVirtual);
                Input.Update(letterbox, windowToVirtual);
                services.ActiveMinigameBannerText = null;
                if (services.Speech is ManifestSpeechService manifestSpeech)
                    manifestSpeech.Update(simDt);
                Art.MascotRenderer.LiveSpeechAmplitude = services.Speech.CurrentSpeechAmplitude;
                services.Sfx.Update(simDt, services.Speech.IsSpeaking);
                for (var s = 0; s < fixedSteps; s++)
                    services.Scenes.FixedUpdate(services.FixedClock.FixedStep);
                services.Scenes.Update(simDt);

                var updateEnd = Stopwatch.GetTimestamp();
                VirtualScreen.ActiveHostTarget = _target;
                Raylib.BeginTextureMode(_target);
                Raylib.ClearBackground(Theme.Background);
                Raylib.BeginMode2D(VirtualScreen.Camera2D);
                services.Scenes.Draw(alpha);
                _subtitleOverlay.UpdateAndDraw(services, simDt);
                _perfOverlay.Draw(services);
                Raylib.EndMode2D();
                Raylib.EndTextureMode();
                VirtualScreen.ActiveHostTarget = null;

                var cpuEnd = Stopwatch.GetTimestamp();
                var cpuWorkMs = (float)((cpuEnd - frameStart) * tickToMs);

                Raylib.BeginDrawing();
                Raylib.ClearBackground(new Color(20, 18, 32, 255));
                var src = new Rectangle(0, 0, _target.Texture.Width, -_target.Texture.Height);
                // O FBO _target já é composto sobre fundo opaco; blit sem blending impede que o alpha reduzido
                // por glifos de fonte anti-aliased vaze o fundo escuro da janela pelas bordas das letras!
                Rlgl.DrawRenderBatchActive();
                Rlgl.DisableColorBlend();
                Raylib.DrawTexturePro(_target.Texture, src, letterbox, Vector2.Zero, 0, Color.White);
                Rlgl.DrawRenderBatchActive();
                Rlgl.EnableColorBlend();
                Raylib.EndDrawing();

                if (benchmark is not null)
                {
                    GlSync.Finish();
                    var frameEnd = Stopwatch.GetTimestamp();
                    if (benchmark.EndFrame(
                            services,
                            (frameEnd - frameStart) * tickToMs,
                            (updateEnd - frameStart) * tickToMs,
                            (cpuEnd - updateEnd) * tickToMs,
                            GC.GetAllocatedBytesForCurrentThread() - allocatedAtStart))
                    {
                        BenchmarkReport = benchmark.BuildReport(services, hardwareCaps, CreateRunSettings(hardwareCaps));
                        break;
                    }
                }

                services.QualityManager.SetPedagogicalInteractionActive(services.Speech.IsSpeaking);
                if (!fixedTimestep && Input.Frame > 2)
                {
                    services.FramePacer.RecordFrame(frameElapsedMs, cpuWorkMs);
                    services.QualityManager.RecordFrame(frameElapsedMs, rawDt);
                    GraphicsQualityRuntime.ActiveProfile = services.QualityManager.ActiveProfile;
                }

                if (options.IsScreenshotMode && Input.Frame >= options.ScreenshotFrames[screenshotIndex])
                {
                    SaveScreenshot(options.ScreenshotFrames.Count == 1
                        ? options.ScreenshotPath!
                        : InsertSuffix(options.ScreenshotPath!, $"_{options.ScreenshotFrames[screenshotIndex]}"));
                    screenshotIndex++;
                    if (screenshotIndex >= options.ScreenshotFrames.Count) break;
                }
            }
        }
        finally
        {
            // Deterministic native resource teardown under all exit paths (SEC-17 / CWE-404)
            VirtualScreen.ActiveHostTarget = null;
            Art.IconLibrary.ActiveLexicon = null;
            CardDeckRenderer.Clear();
            services.Scenes.Shutdown();
            services.Sfx.Dispose();
            services.Speech.Dispose();
            services.GenerativeAi.Dispose();
            services.UpdateChecker.Dispose();
            if (!options.Hidden && !options.IsScreenshotMode && !options.DevServices)
                UserDataPaths.CleanupTransientTempFiles();
            services.AtlasPreload.Dispose();
            services.MeshPack.Dispose();
            services.Fsr13D.Dispose();
            services.Taa3D.Dispose();
            services.Shaders3D.Dispose();
            services.Radiance2D.Dispose();
            services.BackdropCache.Dispose();
            services.IllustrationCache.Dispose();
            services.BiomeAtlas.Dispose();
            services.Shaders.Dispose();
            Fonts.Unload();
            Raylib.UnloadRenderTexture(_target);
            Raylib.CloseAudioDevice();
            Raylib.CloseWindow();
        }
    }

    /// <summary>
    /// Deterministic fixed-step clock bridge separating <c>FixedUpdate(1/60 s)</c> from interpolated <c>Draw(alpha)</c>
    /// with <c>alpha ∈ [0, 1)</c> (Stage P-06 / v4.0 Semi-Implicit Euler readiness; testable headlessly in CI).
    /// </summary>
    internal static (int FixedSteps, float Alpha) StepFixedClock(
        FixedTimestepClock clock,
        float rawDt,
        bool screenshotMode = false)
    {
        ArgumentNullException.ThrowIfNull(clock);
        if (screenshotMode)
            return (1, 0f);

        var steps = clock.Advance(rawDt);
        var alpha = Math.Clamp(clock.Alpha, 0f, MathF.BitDecrement(1f));
        return (steps, alpha);
    }

    private static RenderTexture2D CreateRenderTarget(float scale)
    {
        var rt = Raylib.LoadRenderTexture(
            (int)MathF.Round(VirtualScreen.Width * scale),
            (int)MathF.Round(VirtualScreen.Height * scale));
        Raylib.SetTextureFilter(rt.Texture, TextureFilter.Bilinear);
        return rt;
    }

    private BenchmarkRunSettings CreateRunSettings(Domain.Progress.HardwareCapabilities hardwareCaps) => new(
        GpuRenderer: hardwareCaps.GpuRenderer,
        GpuVendor: hardwareCaps.GpuVendor,
        GlVersion: hardwareCaps.GlVersion,
        OsDescription: System.Runtime.InteropServices.RuntimeInformation.OSDescription,
        WindowWidth: Raylib.GetScreenWidth(),
        WindowHeight: Raylib.GetScreenHeight(),
        WindowHidden: options.Hidden,
        VSync: false,
        WarmupFrames: options.BenchWarmupFrames,
        MeasuredFrames: options.BenchFrames);

    private GameServices CreateServices(Domain.Progress.HardwareCapabilities hardwareCaps)
    {
        var random = options.Seed is { } seed ? new Random(seed) : new Random();
        ParticleSystem.CaptureSeed = options.IsScreenshotMode ? options.Seed ?? 42 : null;
        var quiet = options.Hidden || options.IsScreenshotMode || options.IsBenchmarkMeasurement;
        var initialProfile = HardwareTierAdvisor.Resolve(hardwareCaps, options.QualityOverride ?? GraphicsQualityTier.Auto);
        var dataRoot = options.DevServices ? UserDataPaths.GetDefaultHiddenDataRoot() : UserDataPaths.EnsureHiddenUserDataRoot();
        var audioCatalog = AudioManifestCatalog.LoadDefault(options.Seed ?? 42);
        ISpeechService speech = quiet
            ? new SilentSpeechService()
            : new ManifestSpeechService(audioCatalog);
        var devicePrefsStore = new DevicePreferencesStore(dataRoot);
        var deviceSettings = options.DevServices || options.IsScreenshotMode
            ? new ProfileSettings()
            : devicePrefsStore.Load();
        var generativeAi = new GemmaLocalPedagogyService(initialProfile, UserDataPaths.GetModelsDirectory(dataRoot));
        var registryStore = new WindowsUserRegistryStore();
        var appVer = AppVersionInfo.Current;
        IUpdateCheckService updateChecker = options.SimulatedUpdateVersion is { } simVer
            ? new SimulatedUpdateCheckService(appVer, simVer)
            : new GitHubUpdateCheckService(appVer, registryStore);

        CrashFlightRecorder.Instance.ConfigureContext(
            appVersion: appVer,
            logsDirectory: UserDataPaths.GetLogsDirectory(dataRoot),
            gpuLabel: initialProfile.DetectedGpuLabel,
            graphicsTier: initialProfile.EffectiveTier.ToString(),
            speechBackend: speech.EngineName,
            seed: options.Seed);

        AppServices? app = null;
        var usingDev = options.DevServices;
        string? persistenceWarning = null;
        if (!usingDev)
        {
            try
            {
                app = ApplicationFactory.Create(
                    new JsonProfileRepository(dataRoot),
                    new HtmlReportExporter(),
                    new SystemClock(),
                    new SystemRandomSource(options.Seed),
                    new JsonLegalConsentRepository(dataRoot),
                    generativeAi);
                app.Profiles.ListProfiles(); // smoke check of persistence
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
            {
                // Explicit recovery mode: log zero-PII diagnostic and notify the user visibly on screen (never silent!)
                CrashFlightRecorder.Instance.WriteCrashReport(ex, "PersistenceInit");
                usingDev = true;
                persistenceWarning = "Aviso: pasta de perfis inacessível — modo temporário (o progresso não será salvo).";
            }
        }

        if (usingDev || app is null)
        {
            app = DevAppServices.Create(random, generativeAi);
            usingDev = true;
        }

        // TA-08 / TA-23 → TA-24: visual Toon 2D consolidado como caminho único (íris cartum com corte calmo no Modo de Conforto Visual).
        var scenes = new SceneManager(Toon.IrisTransition.DrawOverlayComfortAware);
        scenes.OnSceneTransition = static (action, sceneName) =>
            CrashFlightRecorder.Instance.RecordEvent($"Scene.{action}", sceneName);

        return new GameServices
        {
            App = app,
            AudioManifest = audioCatalog,
            Speech = speech,
            Sfx = SoundEffects.Create(audioCatalog),
            Scenes = scenes,
            Options = options,
            Random = random,
            Hardware = hardwareCaps,
            GenerativeAi = generativeAi,
            RegistryStore = registryStore,
            DevicePreferences = devicePrefsStore,
            DeviceSettings = deviceSettings,
            UpdateChecker = updateChecker,
            UserDataRoot = dataRoot,
            UsingDevServices = usingDev,
            PersistenceWarning = persistenceWarning,
        };
    }

    private IScene CreateInitialScene(GameServices services)
    {
        if (options.MiniGame is { } type)
            return new MiniGameHarnessScene(services, type, options.Difficulty);

        if (options.SceneName is { } name)
        {
            if (name.Equals("gallery", StringComparison.OrdinalIgnoreCase))
                return new Art.GalleryScene(services);
            var scene = Scenes.DevSceneLauncher.TryCreate(name, services);
            if (scene is not null) return scene;
        }

        return new Scenes.SplashScene(services);
    }

    private static Rectangle ComputeLetterbox(out float windowToVirtual)
    {
        float w = Raylib.GetScreenWidth();
        float h = Raylib.GetScreenHeight();
        var scale = MathF.Min(w / VirtualScreen.Width, h / VirtualScreen.Height);
        var dw = VirtualScreen.Width * scale;
        var dh = VirtualScreen.Height * scale;
        windowToVirtual = 1f / scale;
        return new Rectangle((w - dw) / 2f, (h - dh) / 2f, dw, dh);
    }

    private void SaveScreenshot(string path)
    {
        if (!LaunchOptions.TryValidateSafeScreenshotPath(path, out var safePath))
            return;

        var dir = Path.GetDirectoryName(safePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var image = Raylib.LoadImageFromTexture(_target.Texture);
        Raylib.ImageFlipVertical(ref image);
        // Garante PNG opaco RGB24 (elimina furos de alpha < 255 deixados pelo blend de fontes no FBO)
        Raylib.ImageFormat(ref image, PixelFormat.UncompressedR8G8B8);
        Raylib.ExportImage(image, safePath);
        Raylib.UnloadImage(image);
    }

    private static string InsertSuffix(string path, string suffix) =>
        Path.Combine(Path.GetDirectoryName(path) ?? "", Path.GetFileNameWithoutExtension(path) + suffix + Path.GetExtension(path));

    private static void TriggerBackgroundUpdateCheck(GameServices services)
    {
        var snap = services.RegistryStore.ReadSnapshot();
        // Rate-limit automatic checks to once every 6 hours (on-demand check in Educator Panel always allowed)
        if (snap.LastUpdateCheckUtc is { } last && (DateTimeOffset.UtcNow - last) < TimeSpan.FromHours(6))
        {
            if (SemanticVersion.TryParse(snap.LastSeenRemoteVersion, out var cachedRemote)
                && SemanticVersion.TryParse(services.AppVersion, out var localVer)
                && cachedRemote > localVer)
            {
                _ = services.UpdateChecker.CheckForUpdatesAsync(services.AppVersion);
            }

            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await services.UpdateChecker.CheckForUpdatesAsync(services.AppVersion).ConfigureAwait(false);
            }
            catch
            {
                // Completely silent on offline/restricted networks.
            }
        });
    }

    private sealed class SimulatedUpdateCheckService(string currentVersion, string simulatedRemote) : IUpdateCheckService
    {
        public UpdateCheckResult LatestResult { get; } = new(
            UpdateCheckStatus.UpdateAvailable,
            currentVersion,
            GitHubUpdateCheckService.NormalizeVersionString(simulatedRemote),
            GitHubUpdateCheckService.CanonicalReleasesPageUrl,
            $"Alpha Kids v{GitHubUpdateCheckService.NormalizeVersionString(simulatedRemote)}",
            DateTimeOffset.UtcNow);

        public Task<UpdateCheckResult> CheckForUpdatesAsync(string cur, CancellationToken ct = default) =>
            Task.FromResult(LatestResult);

        public void Dispose() { }
    }

    private static void TrySetWindowIcon()
    {
        try
        {
            var bytes = Fonts.ReadEmbeddedBytes("AlphaKids.Assets.AlphaKids_icon.png");
            if (bytes is { Length: > 0 })
            {
                var img = Raylib.LoadImageFromMemory(".png", bytes);
                if (img.Width > 0 && img.Height > 0)
                    Raylib.SetWindowIcon(img);
                Raylib.UnloadImage(img);
                return;
            }

            var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "AlphaKids_icon.png");
            if (!File.Exists(iconPath)) return;
            var diskImg = Raylib.LoadImage(iconPath);
            if (diskImg.Width > 0 && diskImg.Height > 0)
                Raylib.SetWindowIcon(diskImg);
            Raylib.UnloadImage(diskImg);
        }
        catch
        {
            // Safe fallback to OS default icon.
        }
    }
}
