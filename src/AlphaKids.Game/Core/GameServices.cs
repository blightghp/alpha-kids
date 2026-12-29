using System.Reflection;
using AlphaKids.AI;
using AlphaKids.Application.Abstractions;
using AlphaKids.Application.Services;
using AlphaKids.Domain.Adaptive;
using AlphaKids.Domain.Common;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Simulation;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
using AlphaKids.Infrastructure.Audio;
using AlphaKids.Infrastructure.Persistence;
using AlphaKids.Infrastructure.Updates;

namespace AlphaKids.Game.Core;

/// <summary>
/// Thread-safe static read-only view of the active frame's resolved graphics features so static art helpers
/// (<see cref="Art.WorldBackgrounds"/>, <see cref="Art.CastRenderer"/>, <see cref="Rendering.AmbientFaunaLayer"/>)
/// scale cleanly across Low / Medium / High / Ultra and live Dynamic Quality Governor steps with zero allocations.
/// </summary>
public static class GraphicsQualityRuntime
{
    public static GraphicsFeatureSet Features { get; internal set; } =
        HardwareTierAdvisor.BuildPresetFeatures(GraphicsQualityTier.Medium, isIntegratedOrSoftwareGpu: true);

    /// <summary>Zero-allocation read-only view of the active 4-profile strict quality specification (T-GDD §3 / A.1).</summary>
    public static GraphicsQualityProfile ActiveProfile { get; internal set; } =
        GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.Medium);

    /// <summary>Zero-allocation per-frame 3D telemetry reported by <c>BrazilianMap3D</c> / <c>TreasureChest3D</c> to <c>PerfOverlayRenderer</c>.</summary>
    public static int Last3DTriangles { get; internal set; }
    public static int Last3DDrawCalls { get; internal set; }
    public static int Last3DCulledObjects { get; internal set; }
    public static long Last3DMeshVramBytes { get; internal set; }
    public static int Last3DUmaRingUsedBytes { get; internal set; }

    public static void Reset3DTelemetry()
    {
        Last3DTriangles = 0;
        Last3DDrawCalls = 0;
        Last3DCulledObjects = 0;
        Last3DMeshVramBytes = 0;
        Last3DUmaRingUsedBytes = 0;
    }
}

/// <summary>
/// Service container handed to every scene. Created once by <see cref="GameApp"/>.
/// </summary>
public sealed class GameServices
{
    private SceneManager _scenes = null!;
    private PaintedBackdrop? _backdrop;

    private ProfileSettings _activeSettings = new();
    private HardwareCapabilities _hardware = new(8.0, Math.Max(1, Environment.ProcessorCount), "");
    private LexiconIconAtlas? _lexiconIcons;
    private int _lastAppliedPacerLevel = -1;
    private WorldTheme? _sessionPreferredTheme;
    private bool _sessionVoiceModifiedBeforeProfile;
    private bool _sessionDeviceSettingsModifiedBeforeProfile;

    public required AppServices App { get; init; }
    public required ISpeechService Speech { get; init; }
    public required ISoundEffects Sfx { get; init; }
    public AudioManifestCatalog AudioManifest { get; init; } = AudioManifestCatalog.Empty();
    public required SceneManager Scenes
    {
        get => _scenes;
        init
        {
            _scenes = value;
            value.BeforeEnter = ReleaseUnusedBackdrop;
        }
    }
    public required LaunchOptions Options { get; init; }
    public required Random Random { get; init; }

    /// <summary>Detected host hardware profile (RAM, CPU cores, local OpenGL GPU renderer/vendor).</summary>
    public HardwareCapabilities Hardware
    {
        get => _hardware;
        init
        {
            _hardware = value ?? throw new ArgumentNullException(nameof(value));
            QualityManager.SetHardware(_hardware);
        }
    }

    /// <summary>Unified 4-profile hardware quality manager (LOW / MÉDIO / ALTO / MUITO ALTO — T-GDD §3 / A.1).</summary>
    public GraphicsQualityManager QualityManager { get; } =
        new(new HardwareCapabilities(8.0, Math.Max(1, Environment.ProcessorCount), ""));

    /// <summary>Currently active resolved hardware profile for rendering and future AI budgets.</summary>
    public ResolvedHardwareProfile ActiveHardwareProfile { get; private set; } =
        HardwareTierAdvisor.Resolve(new HardwareCapabilities(8.0, Math.Max(1, Environment.ProcessorCount), ""), GraphicsQualityTier.Auto);

    /// <summary>Live effective feature set combining active preset, user overrides, and Performance-First governor downshift.</summary>
    public GraphicsFeatureSet EffectiveFeatures { get; private set; } =
        HardwareTierAdvisor.BuildPresetFeatures(GraphicsQualityTier.Medium, isIntegratedOrSoftwareGpu: true);

    /// <summary>Stage 2 deterministic fixed-timestep accumulator (h_fix = 1/60 s).</summary>
    public FixedTimestepClock FixedClock { get; init; } = new();

    /// <summary>Stage 2/3.5 predictive EWMA + P95 frame pacer with 4-tier performance-first scaling.</summary>
    public AdaptiveFramePacer FramePacer { get; init; } = new();

    /// <summary>Stage 2 GLSL 330 analytical SDF &amp; storybook shader library.</summary>
    public ShaderLibrary Shaders { get; init; } = new();

    /// <summary>Stage 2 strict Single-Biome Residency BCF1 pre-decoded GPU atlas manager.</summary>
    public SingleBiomeAtlasManager BiomeAtlas { get; init; } = new();

    /// <summary>Stage 2 Retained GPU Illustration Cache (-75 % CPU tessellation).</summary>
    public RetainedIllustrationCache IllustrationCache { get; init; } = new();

    /// <summary>Stage 3.5 strict Single-Biome Residency Retained Diorama Backdrop Cache (~3.6 MB Medium).</summary>
    public RetainedBackdropCache BackdropCache { get; init; } = new();

    /// <summary>Stage 3/3.5 Economical Multi-Tier 2D Global Illumination renderer (Off / 320×180 / 480×270 / 640×360).</summary>
    public RadianceCascades2D Radiance2D { get; init; } = new();

    /// <summary>Stage 4 GLSL 330 Stylized PBR-Toon + L2 Spherical Harmonics + GPU Wind &amp; Gerstner Ocean shader library.</summary>
    public Stylized3DShaderLibrary Shaders3D { get; init; } = new();

    /// <summary>Stage 4 3D-Only Variance-Clipped TAA + 5-tap CAS pass (High/Ultra only; 0 B VRAM on Low/Medium; 2D text outside TAA).</summary>
    public Taa3DPass Taa3D { get; init; } = new();

    /// <summary>Stage P-03 3D-Only AMD FSR 1.0 (EASU + RCAS) pass (Low/Medium only; 0 B VRAM on High/Ultra; 2D text 1.0× native).</summary>
    public Fsr1Upscaler3DPass Fsr13D { get; init; } = new();

    /// <summary>Stage P-03 lightweight 5-pass RenderPassGraph coordinating 3D Perspective / 2.5D Orthographic passes and VRAM aliasing.</summary>
    public RenderPassGraph PassGraph { get; init; } = new();

    /// <summary>Stage P-03 conditioned CC0/MIT 3D mesh pack loader (.akpak, 4 QEM LODs, CompactVertex16).</summary>
    public MeshPackLoader MeshPack { get; init; } = new();

    /// <summary>Micro-Fase A.3: coordenador de residência estrita (LOW) e Zero-Loading Preload Ring em RAM (MUITO ALTO).</summary>
    public ToonAtlasPreloadCoordinator AtlasPreload { get; init; } =
        new(new ToonAtlasLibrary(ToonAtlasLibrary.DefaultDirectory), ownsLibrary: true);

    /// <summary>Micro-Fase A.3: biblioteca de atlas Toon 2D gerenciada pelo <see cref="AtlasPreload"/>.</summary>
    public ToonAtlasLibrary ToonAtlases => AtlasPreload.Library;

    /// <summary>Fundo pintado das telas de menu, transição e resultado (um atlas de ilha residente por vez).</summary>
    public PaintedBackdrop Backdrop => _backdrop ??= new PaintedBackdrop(ToonAtlases);

    // Telas que não desenham o fundo pintado não o mantêm ocupando memória de vídeo
    private void ReleaseUnusedBackdrop(IScene next)
    {
        if (next is not IPaintedBackdropScene)
            _backdrop?.Release();
    }

    /// <summary>Lote 8 Pré-v1.0: atlas compacto de pictogramas do léxico e medalhões dos cartões educativos.</summary>
    public LexiconIconAtlas LexiconIcons => _lexiconIcons ??= new LexiconIconAtlas(ToonAtlases);

    /// <summary>Rigs texturizados dos personagens (Lalá, Lucas), lidos uma vez e instanciados por ator.</summary>
    public CharacterRigCatalog CharacterRigs { get; init; } = new();

    /// <summary>Stage 5 Offline-Only Pedagogical Synthesis Service (Layer 1 deterministic pt-BR + optional SHA-256 verified Gemma 3 270M/1B).</summary>
    public IGenerativePedagogyService GenerativeAi { get; init; } = new GemmaLocalPedagogyService();

    /// <summary>Stage 5 Zero-Allocation Continuous Utility Tutor Brain (IAUS) driving empathetic Lalá interventions.</summary>
    public UtilityTutorBrain TutorBrain { get; } = new();

    /// <summary>Stage 6 Windows Registry non-PII user preference &amp; installation metadata store.</summary>
    public IUserRegistryStore RegistryStore { get; init; } = new WindowsUserRegistryStore();

    /// <summary>Stage P-02 device-level non-PII settings store (%USERPROFILE%\.alphakids\device_settings.json).</summary>
    public DevicePreferencesStore? DevicePreferences { get; init; }

    /// <summary>Device-level settings active before any child profile is loaded (Splash Settings &amp; defaults).</summary>
    public ProfileSettings DeviceSettings { get; init; } = new();

    /// <summary>Stage 6 Privacy-preserving, read-only online release update checker.</summary>
    public IUpdateCheckService UpdateChecker { get; init; } = new GitHubUpdateCheckService(AppVersionInfo.Current);

    /// <summary>Canonical semantic version of the running Alpha Kids binary (single source of truth: Directory.Build.props).</summary>
    public string AppVersion { get; } = AppVersionInfo.Current;

    /// <summary>Hidden user data directory inside the user's OS profile (<c>%USERPROFILE%\.alphakids</c>).</summary>
    public string UserDataRoot { get; init; } = UserDataPaths.GetDefaultHiddenDataRoot();

    /// <summary>Number of fixed simulation steps executed in the current display frame.</summary>
    public int FixedStepsThisFrame { get; internal set; } = 1;

    /// <summary>Render interpolation alpha in [0, 1) between previous and current fixed step.</summary>
    public float InterpolationAlpha { get; internal set; } = 1f;

    /// <summary>Toggles the live developer/QA performance telemetry HUD (--perf or F3).</summary>
    public bool ShowPerfOverlay { get; set; }

    /// <summary>Global WCAG AAA closed-caption visibility (persisted per profile &amp; HKCU registry).</summary>
    public bool SubtitlesEnabled { get; private set; } = true;

    /// <summary>
    /// Current frame's active minigame speech-bubble banner (reset each frame by <see cref="GameApp"/>),
    /// used by <see cref="SubtitleOverlayRenderer"/> to avoid duplicate text and dodge the bubble cleanly.
    /// </summary>
    public string? ActiveMinigameBannerText { get; internal set; }

    /// <summary>Notifies <see cref="GameApp"/> when the render scale should be rebuilt cleanly between frames.</summary>
    internal Action<float>? OnRenderScaleRequested { get; set; }

    /// <summary>True when running on in-memory demo services (nothing is persisted).</summary>
    public bool UsingDevServices { get; init; }

    /// <summary>Explicit user-visible notice when storage failed and the app fell back to temporary in-memory mode.</summary>
    public string? PersistenceWarning { get; init; }

    /// <summary>When set to true (e.g., user declines legal terms), the main loop exits cleanly.</summary>
    public bool ShouldExit { get; set; }

    /// <summary>Insight IDs already displayed in loading screens during this run so every loading screen feels fresh.</summary>
    public HashSet<string> ShownInsightIds { get; } = new(StringComparer.Ordinal);

    /// <summary>The child currently playing (null on the profile selection screen).</summary>
    public ChildProfile? CurrentProfile { get; private set; }

    /// <summary>True when running at or below the 8 GB / iGPU Medium baseline (compact caches and 720p base scale).</summary>
    public bool IsEcoMode => ActiveHardwareProfile.EffectiveTier <= GraphicsQualityTier.Medium;

    /// <summary>
    /// Active scenic Brazilian biome honoring CLI override, session choice, profile preference, or triage favorite.
    /// Keeps SplashScene, ProfileSelectScene, and LoadingTransitionScene coherent with the child's chosen world!
    /// </summary>
    public WorldTheme ActivePreferredTheme =>
        Options.ThemeOverride
        ?? _sessionPreferredTheme
        ?? CurrentProfile?.Settings.PreferredTheme
        ?? CurrentProfile?.Triage?.FavoriteTheme
        ?? WorldTheme.Praia;

    /// <summary>Updates the preferred scenic biome for the active session and persists onto device &amp; active profile.</summary>
    public void SetPreferredTheme(WorldTheme theme)
    {
        _sessionPreferredTheme = theme;
        DeviceSettings.PreferredTheme = theme;
        Sfx.SetMusicTheme(theme);
        PersistDeviceSettings();
        if (CurrentProfile is not null)
        {
            CurrentProfile.Settings.PreferredTheme = theme;
            SaveProfile();
        }
    }

    /// <summary>Selects the active child and applies their accessibility, voice, theme, and graphics settings globally.</summary>
    public void SelectProfile(ChildProfile? profile)
    {
        CurrentProfile = profile;
        if (profile is null)
        {
            if (DeviceSettings.PreferredTheme is { } devTheme)
                _sessionPreferredTheme = devTheme;
            ApplySettings(DeviceSettings);
            return;
        }

        // Fix for Stage P-02 (A-06): if the user explicitly switched voice or device settings on Splash
        // before selecting a profile, preserve those choices onto the loaded profile instead of silently reverting!
        var profileUpdated = false;
        if (_sessionVoiceModifiedBeforeProfile)
        {
            profile.Settings.VoicePersona = DeviceSettings.VoicePersona;
            profile.Settings.SpeechSpeed = DeviceSettings.SpeechSpeed;
            profile.Settings.NarrationVolume = DeviceSettings.NarrationVolume;
            profile.Settings.NarrationEnabled = DeviceSettings.NarrationEnabled;
            _sessionVoiceModifiedBeforeProfile = false;
            profileUpdated = true;
        }

        if (_sessionDeviceSettingsModifiedBeforeProfile)
        {
            profile.Settings.MasterVolume = DeviceSettings.MasterVolume;
            profile.Settings.GraphicsQuality = DeviceSettings.GraphicsQuality;
            profile.Settings.DynamicPerformanceProtection = DeviceSettings.DynamicPerformanceProtection;
            profile.Settings.VisualComfortMode = DeviceSettings.VisualComfortMode;
            profile.Settings.MusicEnabled = DeviceSettings.MusicEnabled;
            profile.Settings.SubtitlesEnabled = DeviceSettings.SubtitlesEnabled;
            _sessionDeviceSettingsModifiedBeforeProfile = false;
            profileUpdated = true;
        }

        if (profile.Settings.PreferredTheme is { } pref)
            _sessionPreferredTheme = pref;
        else if (profile.Triage is { } tr)
            _sessionPreferredTheme = tr.FavoriteTheme;

        ApplySettings(profile.Settings);
        if (profileUpdated)
            SaveProfile();
    }

    /// <summary>Applies letter case, speech persona/speed/volumes, 5-tier graphics profile, overrides, and syncs device store.</summary>
    public void ApplySettings(ProfileSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _activeSettings = settings;

        // Clamp persona strictly to genuinely distinct voices available on this PC (never silently use a clone/wrong gender)
        var distinct = Speech.AvailableDistinctPersonas;
        if (distinct.Count > 0 && !distinct.Contains(settings.VoicePersona))
            settings.VoicePersona = distinct[0];

        // A medição do --bench-json roda sem som
        var master = Options.IsBenchmarkMeasurement ? 0f : Math.Clamp(settings.MasterVolume, 0f, 1f);
        var narrationVol = Math.Clamp(settings.NarrationVolume, 0f, 1f);
        var fxVol = Math.Clamp(settings.EffectsVolume, 0f, 1f);
        var musVol = Math.Clamp(settings.MusicVolume, 0f, 1f);

        Text.Case = settings.LetterCase;
        Text.AlwaysColorSyllables = settings.AlwaysShowSyllableColors;
        Speech.Speed = settings.SpeechSpeed;
        Speech.Persona = settings.VoicePersona;
        Speech.Enabled = settings.NarrationEnabled;
        Speech.Volume = narrationVol * master;
        SubtitlesEnabled = settings.SubtitlesEnabled;
        Sfx.EffectsVolume = fxVol * master;
        Sfx.MusicVolume = musVol * master;
        Sfx.MusicEnabled = settings.MusicEnabled;

        // Mirror device-scoped audio/voice/graphics defaults
        CopyDeviceScopedSettings(settings, DeviceSettings);

        var requestedTier = Options.QualityOverride ?? settings.GraphicsQuality;
        ActiveHardwareProfile = HardwareTierAdvisor.Resolve(Hardware, requestedTier);
        QualityManager.Configure(
            requestedMode: requestedTier,
            visualComfortMode: settings.VisualComfortMode,
            dynamicGovernorEnabled: settings.DynamicPerformanceProtection
                && !Options.IsScreenshotMode && !Options.IsBenchmarkMeasurement);
        GraphicsQualityRuntime.ActiveProfile = QualityManager.ActiveProfile;
        PassGraph.ConfigureForQualityProfile(QualityManager.ActiveProfile, GpuCompressionSupport.DetectFromActiveGlContext());
        GenerativeAi.Configure(ActiveHardwareProfile, settings.LocalGenerativeAiEnabled);
        IllustrationCache.Configure(IsEcoMode && !Options.IsScreenshotMode);
        _lastAppliedPacerLevel = -1; // Force immediate EffectiveFeatures refresh
        RefreshDynamicFeatures();

        if (!Options.IsScreenshotMode)
        {
            OnRenderScaleRequested?.Invoke(ActiveHardwareProfile.RenderScale);
        }

        if (!UsingDevServices && !Options.IsScreenshotMode && !Options.Hidden)
        {
            RegistryStore.SyncPreferences(CurrentProfile?.Id, settings, AppVersion, UserDataRoot);
        }
    }

    /// <summary>
    /// Called once per frame by <see cref="GameApp"/>. Zero-allocation no-op unless the Performance-First
    /// <see cref="FramePacer"/> changed downshift level (or settings changed).
    /// </summary>
    internal void RefreshDynamicFeatures()
    {
        GraphicsQualityRuntime.ActiveProfile = QualityManager.ActiveProfile;
        PassGraph.ConfigureForQualityProfile(QualityManager.ActiveProfile, PassGraph.IsBptcSupported);
        var pacerLevel = Options.IsScreenshotMode ? 0 : FramePacer.QualityLevel;
        if (pacerLevel == _lastAppliedPacerLevel)
            return;

        _lastAppliedPacerLevel = pacerLevel;
        var protect = _activeSettings.DynamicPerformanceProtection;
        EffectiveFeatures = HardwareTierAdvisor.ApplyOverridesAndDynamicDownshift(
            ActiveHardwareProfile.BaseFeatures,
            _activeSettings.GraphicsOverrides,
            pacerLevel,
            protect);

        GraphicsQualityRuntime.Features = EffectiveFeatures;

        if (EffectiveFeatures.RadianceCascadesEnabled)
            Radiance2D.ConfigureQuality(EffectiveFeatures.RadianceWidth, EffectiveFeatures.RadianceHeight, EffectiveFeatures.RadianceCascadeCount);
        else
            Radiance2D.ConfigureQuality(0, 0, 0);

        PassGraph.ConfigureForFeatures(
            EffectiveFeatures,
            Fsr13D,
            Taa3D,
            VirtualScreen.Dynamic3DScale,
            screenshotMode: Options.IsScreenshotMode);
        MeshPack.EnsureUploadedForTier(EffectiveFeatures.EffectiveTier);
    }

    /// <summary>Marks that settings were explicitly customized on the Splash/device level prior to profile login.</summary>
    public void NotifyDeviceSettingsEdited(bool voiceEdited = false)
    {
        if (CurrentProfile is null)
        {
            _sessionDeviceSettingsModifiedBeforeProfile = true;
            if (voiceEdited) _sessionVoiceModifiedBeforeProfile = true;
        }

        PersistDeviceSettings();
    }

    /// <summary>Cycles child-friendly master output volume (100% -> 70% -> 40% -> 100%) and persists cleanly.</summary>
    public float CycleMasterVolume()
    {
        var cur = _activeSettings.MasterVolume;
        var next = cur > 0.85f ? 0.70f : cur > 0.50f ? 0.40f : 1.00f;
        _activeSettings.MasterVolume = next;
        DeviceSettings.MasterVolume = next;
        if (CurrentProfile is not null)
            CurrentProfile.Settings.MasterVolume = next;
        else
            _sessionDeviceSettingsModifiedBeforeProfile = true;

        ApplySettings(CurrentProfile?.Settings ?? DeviceSettings);
        PersistDeviceSettings();
        if (CurrentProfile is not null) SaveProfile();
        return next;
    }

    /// <summary>Active master volume 0..1.</summary>
    public float MasterVolume => Math.Clamp(_activeSettings.MasterVolume, 0f, 1f);

    /// <summary>Toggles voice narration globally and persists the choice on device and active profile.</summary>
    public bool ToggleNarration()
    {
        var next = !Speech.Enabled;
        Speech.Enabled = next;
        _activeSettings.NarrationEnabled = next;
        DeviceSettings.NarrationEnabled = next;
        if (CurrentProfile is not null)
        {
            CurrentProfile.Settings.NarrationEnabled = next;
            SaveProfile();
        }
        else
        {
            _sessionVoiceModifiedBeforeProfile = true;
            PersistDeviceSettings();
        }

        return next;
    }

    /// <summary>Cycles strictly between genuinely distinct available pt-BR voice personas and persists cleanly.</summary>
    public VoicePersona CycleVoicePersona()
    {
        var next = VoicePersonaCatalog.Next(Speech.Persona, Speech.AvailableDistinctPersonas);
        Speech.Persona = next;
        _activeSettings.VoicePersona = next;
        DeviceSettings.VoicePersona = next;
        if (CurrentProfile is not null)
        {
            CurrentProfile.Settings.VoicePersona = next;
            SaveProfile();
        }
        else
        {
            _sessionVoiceModifiedBeforeProfile = true;
            PersistDeviceSettings();
        }

        return next;
    }

    /// <summary>Toggles global synchronized WCAG AAA subtitles and persists on device and active profile.</summary>
    public bool ToggleSubtitles()
    {
        var next = !SubtitlesEnabled;
        SubtitlesEnabled = next;
        _activeSettings.SubtitlesEnabled = next;
        DeviceSettings.SubtitlesEnabled = next;
        if (CurrentProfile is not null)
        {
            CurrentProfile.Settings.SubtitlesEnabled = next;
            SaveProfile();
        }
        else
        {
            _sessionDeviceSettingsModifiedBeforeProfile = true;
            PersistDeviceSettings();
            if (!UsingDevServices && !Options.IsScreenshotMode && !Options.Hidden)
                RegistryStore.SyncPreferences(null, _activeSettings, AppVersion, UserDataRoot);
        }

        return next;
    }

    /// <summary>Toggles background Brazilian atmospheric music and persists on device and active profile.</summary>
    public bool ToggleMusic()
    {
        var next = !Sfx.MusicEnabled;
        Sfx.MusicEnabled = next;
        _activeSettings.MusicEnabled = next;
        DeviceSettings.MusicEnabled = next;
        if (CurrentProfile is not null)
        {
            CurrentProfile.Settings.MusicEnabled = next;
            SaveProfile();
        }
        else
        {
            _sessionDeviceSettingsModifiedBeforeProfile = true;
            PersistDeviceSettings();
            if (!UsingDevServices && !Options.IsScreenshotMode && !Options.Hidden)
                RegistryStore.SyncPreferences(null, _activeSettings, AppVersion, UserDataRoot);
        }

        return next;
    }

    /// <summary>Persists device-level settings (never writes disk during headless screenshot or --dev runs).</summary>
    public void PersistDeviceSettings()
    {
        if (!UsingDevServices && !Options.IsScreenshotMode && !Options.Hidden)
        {
            DevicePreferences?.Save(DeviceSettings);
            RegistryStore.SyncPreferences(CurrentProfile?.Id, DeviceSettings, AppVersion, UserDataRoot);
        }
    }

    /// <summary>Persists the current profile (if any) and mirrors device preferences.</summary>
    public void SaveProfile()
    {
        if (CurrentProfile is not null)
        {
            CopyDeviceScopedSettings(CurrentProfile.Settings, DeviceSettings);
            App.Profiles.Save(CurrentProfile);
            PersistDeviceSettings();
        }
        else
        {
            PersistDeviceSettings();
        }
    }

    private static void CopyDeviceScopedSettings(ProfileSettings source, ProfileSettings target)
    {
        if (ReferenceEquals(source, target)) return;
        target.MasterVolume = source.MasterVolume;
        target.NarrationVolume = source.NarrationVolume;
        target.EffectsVolume = source.EffectsVolume;
        target.MusicVolume = source.MusicVolume;
        target.NarrationEnabled = source.NarrationEnabled;
        target.SubtitlesEnabled = source.SubtitlesEnabled;
        target.MusicEnabled = source.MusicEnabled;
        target.VoicePersona = source.VoicePersona;
        target.SpeechSpeed = source.SpeechSpeed;
        target.GraphicsQuality = source.GraphicsQuality;
        target.DynamicPerformanceProtection = source.DynamicPerformanceProtection;
        target.VisualComfortMode = source.VisualComfortMode;
        target.PreferredTheme = source.PreferredTheme;
        target.LocalGenerativeAiEnabled = source.LocalGenerativeAiEnabled;
    }
}
