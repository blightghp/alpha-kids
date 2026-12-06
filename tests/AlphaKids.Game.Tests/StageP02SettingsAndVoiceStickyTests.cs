using AlphaKids.Application.Abstractions;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Debug;

namespace AlphaKids.Game.Tests;

public sealed class StageP02SettingsAndVoiceStickyTests
{
    [Fact]
    public void VoicePersonaCatalog_UsesExact100PercentNormalRate_AndCyclesOnlyDistinctVoices()
    {
        foreach (var v in VoicePersonaCatalog.All)
        {
            Assert.Equal(1.00f, v.BaseSpeakingRate, 3);
            Assert.Equal(1.00f, v.PitchMultiplier, 3);
            Assert.Equal(0, v.PitchPercent);
            Assert.Equal(0.88f, VoicePersonaCatalog.ComputeEffectiveRate(v.Persona, SpeechSpeed.Slow), 3);
            Assert.Equal(1.00f, VoicePersonaCatalog.ComputeEffectiveRate(v.Persona, SpeechSpeed.Normal), 3);
            Assert.Equal(1.12f, VoicePersonaCatalog.ComputeEffectiveRate(v.Persona, SpeechSpeed.Fast), 3);
        }

        // With 2 distinct voices (Lalá + Lucas), cycling toggles strictly between them (never visits fake Bia!)
        IReadOnlyList<VoicePersona> twoRealVoices = [VoicePersona.LalaJovem, VoicePersona.LucasJovem];
        Assert.Equal(VoicePersona.LucasJovem, VoicePersonaCatalog.Next(VoicePersona.LalaJovem, twoRealVoices));
        Assert.Equal(VoicePersona.LalaJovem, VoicePersonaCatalog.Next(VoicePersona.LucasJovem, twoRealVoices));
    }

    [Fact]
    public void GameServices_VoiceChosenOnSplash_PersistsAcrossProfileSelection_AndWiresNarrationVolume()
    {
        var speech = new FakeTwoVoiceSpeechService();
        var sfx = new FakeSfx();
        var services = new GameServices
        {
            App = DevAppServices.Create(new Random(42)),
            Speech = speech,
            Sfx = sfx,
            Scenes = new SceneManager(drawFadeOverlay: _ => { }),
            Options = LaunchOptions.Parse(["--hidden", "--dev-services"]),
            Random = new Random(42),
            UsingDevServices = true,
        };

        // 1. On Splash (CurrentProfile == null), adult/user selects Lucas and sets NarrationVolume=0.60, Master=0.80
        services.SelectProfile(null);
        services.DeviceSettings.VoicePersona = VoicePersona.LucasJovem;
        services.DeviceSettings.NarrationVolume = 0.60f;
        services.DeviceSettings.MasterVolume = 0.80f;
        services.ApplySettings(services.DeviceSettings);
        services.NotifyDeviceSettingsEdited(voiceEdited: true);

        Assert.Equal(VoicePersona.LucasJovem, speech.Persona);
        Assert.Equal(0.48f, speech.Volume, 3); // 0.60 * 0.80

        // 2. Now child chooses an existing profile whose saved persona was still LalaJovem:
        //    Must NOT silently overwrite Lucas back to Lalá! (Fixes Finding #6)
        var profile = new ChildProfile { Name = "Beto" };
        Assert.Equal(VoicePersona.LalaJovem, profile.Settings.VoicePersona);

        services.SelectProfile(profile);

        Assert.Equal(VoicePersona.LucasJovem, speech.Persona);
        Assert.Equal(VoicePersona.LucasJovem, profile.Settings.VoicePersona);
        Assert.Equal(0.60f, profile.Settings.NarrationVolume, 3);
        Assert.Equal(0.48f, speech.Volume, 3);
    }

    private sealed class FakeTwoVoiceSpeechService : ISpeechService
    {
        private static readonly IReadOnlyList<VoicePersona> Distinct = [VoicePersona.LalaJovem, VoicePersona.LucasJovem];
        public bool IsAvailable => true;
        public bool IsSpeaking => false;
        public bool Enabled { get; set; } = true;
        public VoicePersona Persona { get; set; } = VoicePersona.LalaJovem;
        public IReadOnlyList<VoicePersona> AvailableDistinctPersonas => Distinct;
        public string VoiceName => Persona.ToString();
        public string EngineName => "Fake";
        public SpeechSpeed Speed { get; set; } = SpeechSpeed.Normal;
        public float Volume { get; set; } = 1f;
        public float CurrentSpeechAmplitude => 0f;
        public string? CurrentSubtitle => null;
        public long SubtitleSequence => 0;
        public SpeechDiagnosticsSnapshot GetDiagnostics() => new("Fake", 2, 0, false, "(none)", 0);
        public void Speak(string text, bool interrupt = true) { }
        public void SpeakPreview(VoicePersona persona, bool forceWhenMuted = true) { }
        public void Stop() { }
        public void Dispose() { }
    }

    private sealed class FakeSfx : ISoundEffects
    {
        public float EffectsVolume { get; set; } = 0.8f;
        public float MusicVolume { get; set; } = 0.35f;
        public bool MusicEnabled { get; set; } = true;
        public WorldTheme ActiveMusicTheme { get; private set; } = WorldTheme.Praia;
        public MusicIntensityTier ActiveMusicIntensity { get; private set; } = MusicIntensityTier.Stem3Full;
        public void SetMusicTheme(WorldTheme theme) => ActiveMusicTheme = theme;
        public void SetMusicIntensity(MusicIntensityTier intensity) => ActiveMusicIntensity = intensity;
        public void Play(SfxId sfx) { }
        public void Update(float dt = 1f / 60f, bool voiceActive = false) { }
        public void Dispose() { }
    }
}
