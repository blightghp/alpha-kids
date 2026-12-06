using AlphaKids.Application.Abstractions;
using AlphaKids.Application.Services;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Simulation;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Rendering;

namespace AlphaKids.Game.Core;

/// <summary>
/// Service container handed to every scene. Created once by <see cref="GameApp"/>.
/// </summary>
public sealed class GameServices
{
    public required AppServices App { get; init; }
    public required ISpeechService Speech { get; init; }
    public required ISoundEffects Sfx { get; init; }
    public required SceneManager Scenes { get; init; }
    public required LaunchOptions Options { get; init; }
    public required Random Random { get; init; }

    /// <summary>Detected host hardware profile (RAM, CPU cores, iGPU vs dGPU).</summary>
    public HardwareCapabilities Hardware { get; init; } = new(8.0, Math.Max(1, Environment.ProcessorCount), "");

    /// <summary>Currently active resolved hardware profile for rendering and future AI budgets.</summary>
    public ResolvedHardwareProfile ActiveHardwareProfile { get; private set; } =
        HardwareTierAdvisor.Resolve(new HardwareCapabilities(8.0, Math.Max(1, Environment.ProcessorCount), ""), GraphicsQualityTier.Auto);

    /// <summary>Stage 2 deterministic fixed-timestep accumulator (h_fix = 1/60 s).</summary>
    public FixedTimestepClock FixedClock { get; init; } = new();

    /// <summary>Stage 2 predictive EWMA + P95 frame pacer with 4-tier preventive scaling.</summary>
    public AdaptiveFramePacer FramePacer { get; init; } = new();

    /// <summary>Stage 2 GLSL 330 analytical SDF &amp; storybook shader library.</summary>
    public ShaderLibrary Shaders { get; init; } = new();

    /// <summary>Stage 2 strict Single-Biome Residency BCF1 pre-decoded GPU atlas manager.</summary>
    public SingleBiomeAtlasManager BiomeAtlas { get; init; } = new();

    /// <summary>Stage 2 Retained GPU Illustration Cache (-75 % CPU tessellation).</summary>
    public RetainedIllustrationCache IllustrationCache { get; init; } = new();

    /// <summary>Stage 3 Economical 3-Cascade 2D Global Illumination renderer (320×180, ~0.23 MB VRAM).</summary>
    public RadianceCascades2D Radiance2D { get; init; } = new();

    /// <summary>Number of fixed simulation steps executed in the current display frame.</summary>
    public int FixedStepsThisFrame { get; internal set; } = 1;

    /// <summary>Render interpolation alpha in [0, 1) between previous and current fixed step.</summary>
    public float InterpolationAlpha { get; internal set; } = 1f;

    /// <summary>Toggles the live developer/QA performance telemetry HUD (--perf or F3).</summary>
    public bool ShowPerfOverlay { get; set; }

    /// <summary>Notifies <see cref="GameApp"/> when the render scale should be rebuilt cleanly between frames.</summary>
    internal Action<float>? OnRenderScaleRequested { get; set; }

    /// <summary>True when running on in-memory demo services (nothing is persisted).</summary>
    public bool UsingDevServices { get; init; }

    /// <summary>When set to true (e.g., user declines legal terms), the main loop exits cleanly.</summary>
    public bool ShouldExit { get; set; }

    /// <summary>Insight IDs already displayed in loading screens during this run so every loading screen feels fresh.</summary>
    public HashSet<string> ShownInsightIds { get; } = new(StringComparer.Ordinal);

    /// <summary>The child currently playing (null on the profile selection screen).</summary>
    public ChildProfile? CurrentProfile { get; private set; }

    /// <summary>True when running in Eco hardware mode (8 GB RAM / integrated GPU).</summary>
    public bool IsEcoMode => ActiveHardwareProfile.EffectiveTier == GraphicsQualityTier.Eco;

    /// <summary>Selects the active child and applies their accessibility settings globally.</summary>
    public void SelectProfile(ChildProfile? profile)
    {
        CurrentProfile = profile;
        ApplySettings(profile?.Settings ?? new ProfileSettings());
    }

    /// <summary>Applies letter case, speech persona/speed/enabled, graphics quality tier, and volumes.</summary>
    public void ApplySettings(ProfileSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Text.Case = settings.LetterCase;
        Text.AlwaysColorSyllables = settings.AlwaysShowSyllableColors;
        Speech.Speed = settings.SpeechSpeed;
        Speech.Persona = settings.VoicePersona;
        Speech.Enabled = settings.NarrationEnabled;
        Sfx.EffectsVolume = settings.EffectsVolume;
        Sfx.MusicVolume = settings.MusicVolume;

        var requestedTier = Options.QualityOverride ?? settings.GraphicsQuality;
        ActiveHardwareProfile = HardwareTierAdvisor.Resolve(Hardware, requestedTier);
        IllustrationCache.Configure(IsEcoMode && !Options.IsScreenshotMode);
        if (!Options.IsScreenshotMode)
        {
            OnRenderScaleRequested?.Invoke(ActiveHardwareProfile.RenderScale);
        }
    }

    /// <summary>Toggles voice narration globally and persists the choice on the active profile (if any).</summary>
    public bool ToggleNarration()
    {
        var next = !Speech.Enabled;
        Speech.Enabled = next;
        if (CurrentProfile is not null)
        {
            CurrentProfile.Settings.NarrationEnabled = next;
            SaveProfile();
        }

        return next;
    }

    /// <summary>Cycles between the 3 natural pt-BR voice personas and persists on the active profile.</summary>
    public VoicePersona CycleVoicePersona()
    {
        var next = VoicePersonaCatalog.Next(Speech.Persona);
        Speech.Persona = next;
        if (CurrentProfile is not null)
        {
            CurrentProfile.Settings.VoicePersona = next;
            SaveProfile();
        }

        return next;
    }

    /// <summary>Persists the current profile (if any).</summary>
    public void SaveProfile()
    {
        if (CurrentProfile is not null) App.Profiles.Save(CurrentProfile);
    }
}
