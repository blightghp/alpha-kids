using System.Numerics;
using AlphaKids.Application.Abstractions;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Toon;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Debug;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Scenes;
using AlphaKids.Game.Toon;
using AlphaKids.Infrastructure.Audio;

namespace AlphaKids.Game.Tests;

/// <summary>
/// Tico anfitrião: o toque na Ilha 1 espirra e acompanha a fala, a chegada acena, a volta de uma etapa comemora, o
/// splash vetorial usa o rig na placa (o pintado não desenha um segundo Tico) e o caminho por quadro aloca 0 B.
/// Os testes que precisam do <c>tico.rig.json</c> e do atlas <c>tico_rig</c> (ambos locais) terminam cedo sem eles ou,
/// com <c>PrivateArtFact</c>, aparecem como ignorados.
/// </summary>
[Collection("HeadlessInput")]
public sealed class Lote3bTicoHostTests : IDisposable
{
    private const string RigFile = "Toon/rig/tico.rig.json";
    private const string RigAtlasFile = "Toon/atlas/tico_rig.atlas.json";

    private const float Step = 1f / 60f;

    public void Dispose() => Input.ResetHeadlessForTest();

    private static string AtlasDirectory => Path.Combine(AppContext.BaseDirectory, "Assets", "Toon", "atlas");

    [Fact]
    public void WithoutTheLocalRig_TheVectorHostStillAnswersTheTap()
    {
        var missing = Path.Combine(Path.GetTempPath(), "alphakids-sem-rig-" + Guid.NewGuid().ToString("N"));
        var services = CreateServices(out var speech, rigDirectory: missing);
        var scene = EnterIsland(services);

        Assert.Null(scene.TicoHost);
        Tap(scene, scene.HostAnchor());

        Assert.Contains("Atchim", speech.LastText, StringComparison.Ordinal);
        Assert.False(Input.ConsumeClick()); // o toque nele não passa adiante
        scene.Exit();
    }

    [PrivateArtFact(RigFile, RigAtlasFile)]
    public void Arrival_WavesWithAClosedBeakAndGoesBackToRest()
    {
        var services = CreateServices(out var speech);
        var scene = EnterIsland(services);
        var tico = Assert.IsType<TicoHostActor>(scene.TicoHost);
        speech.Speaking = true; // o guia narra a chegada: o bico do Tico não se mexe
        speech.Amplitude = 0.9f;

        Assert.True(tico.IsDrawable);
        Assert.Equal("greet", tico.CurrentClipId);
        Run(scene, 30);
        Assert.Equal("chr_tico_wing_far_point", Region(tico, "wing_far"));
        Assert.Equal("chr_tico_jaw_closed", Region(tico, "jaw"));

        Run(scene, 130);
        Assert.Equal("idle", tico.CurrentClipId);
        Assert.Equal("chr_tico_wing_far_closed", Region(tico, "wing_far"));
        scene.Exit();
    }

    [PrivateArtFact(RigFile, RigAtlasFile)]
    public void ReturningFromACompletedStage_Celebrates()
    {
        var services = CreateServices(out _);
        var scene = EnterIsland(services, completedStage: "p1_rimas");
        var tico = Assert.IsType<TicoHostActor>(scene.TicoHost);

        Assert.Equal("celebrate", tico.CurrentClipId);
        Run(scene, 10);
        Assert.Equal("chr_tico_eye_happy", Region(tico, "eye_mood"));
        Run(scene, 100);
        Assert.Equal("idle", tico.CurrentClipId);
        scene.Exit();
    }

    [PrivateArtFact(RigFile, RigAtlasFile)]
    public void TapOnTheBody_SneezesThenFollowsTheLineItStarted()
    {
        var services = CreateServices(out var speech);
        var scene = EnterIsland(services);
        var tico = Assert.IsType<TicoHostActor>(scene.TicoHost);
        Run(scene, 160);

        Tap(scene, tico.Rig.BonePosition(Bone(tico, "spine_chest")) + new Vector2(300f, 0f));
        Assert.Equal("idle", tico.CurrentClipId);

        speech.Speaking = true;
        speech.Amplitude = 0.9f;
        Tap(scene, tico.Rig.BonePosition(Bone(tico, "head")));
        Assert.Equal("sneeze", tico.CurrentClipId);
        Assert.Contains("Atchim", speech.LastText, StringComparison.Ordinal);
        Assert.False(Input.ConsumeClick());

        Run(scene, 6);
        Assert.Equal("chr_tico_eye_sneeze", Region(tico, "eye_mood"));
        Assert.Equal("chr_tico_jaw_sneeze", Region(tico, "jaw"));

        Run(scene, 66);
        Assert.Equal("speak", tico.CurrentClipId);
        Assert.Equal("chr_tico_jaw_wide", Region(tico, "jaw"));

        // Outra fala (a escolha de uma etapa) não mexe o bico dele
        speech.Speak("Eco das Conchas.");
        Run(scene, 12);
        Assert.Equal("chr_tico_jaw_closed", Region(tico, "jaw"));
        Run(scene, 150);
        Assert.Equal("idle", tico.CurrentClipId);
        scene.Exit();
    }

    [PrivateArtFact("Toon/atlas/tico_rig.atlas.json", "Toon/rig/tico.rig.json")]
    public void Sneeze_RufflesTheFeathersAndThenSmoothsThemDown()
    {
        var services = CreateServices(out _);
        var scene = EnterIsland(services);
        var tico = Assert.IsType<TicoHostActor>(scene.TicoHost);
        Run(scene, 160);
        Assert.Equal(string.Empty, Region(tico, "ruffle_head"));
        Assert.Equal(string.Empty, Region(tico, "ruffle_back"));

        Tap(scene, tico.Rig.BonePosition(Bone(tico, "spine_chest")));
        Run(scene, 6);
        Assert.Equal("chr_tico_eye_sneeze", Region(tico, "eye_mood"));
        Assert.Equal("chr_tico_ruffle_head", Region(tico, "ruffle_head"));
        Assert.Equal("chr_tico_ruffle_back", Region(tico, "ruffle_back"));

        Run(scene, 66);
        Assert.Equal("idle", tico.CurrentClipId);
        Assert.Equal(string.Empty, Region(tico, "eye_mood"));
        Assert.Equal(string.Empty, Region(tico, "ruffle_head"));
        Assert.Equal(string.Empty, Region(tico, "ruffle_back"));
        scene.Exit();
    }

    [PrivateArtFact(RigFile, RigAtlasFile)]
    public void TapBesideTheBody_InsideTheOldCircle_StillSneezes()
    {
        var services = CreateServices(out _);
        var scene = EnterIsland(services);
        var tico = Assert.IsType<TicoHostActor>(scene.TicoHost);
        Run(scene, 160);
        var beside = scene.HostAnchor() + new Vector2(38f, 9f);

        Assert.False(tico.HitTest(beside)); // fora da malha: quem responde é o círculo de 48 px
        Tap(scene, beside);

        Assert.Equal("sneeze", tico.CurrentClipId);
        scene.Exit();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void IslandMap_Update_AllocatesNothingWhenIdle(int worldId)
    {
        var services = CreateServices(out _);
        StageP06SwiftHandScenesAndMinigamesTests.SeedRichProfile(services);
        var scene = new IslandMapScene(services, worldId);
        scene.Enter();
        for (var i = 0; i < 600; i++)
            Frame();

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 600; i++)
            Frame();

        Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
        scene.Exit();

        void Frame()
        {
            Input.SetHeadlessFrameForTest(new Vector2(640f, 300f));
            scene.Update(Step);
        }
    }

    [PrivateArtFact(RigFile, RigAtlasFile)]
    public void TapWithNarrationOff_SneezesAndRests()
    {
        var services = CreateServices(out _);
        var scene = EnterIsland(services);
        var tico = Assert.IsType<TicoHostActor>(scene.TicoHost);

        Tap(scene, tico.Rig.BonePosition(Bone(tico, "spine_chest")));
        Assert.Equal("sneeze", tico.CurrentClipId);
        Run(scene, 66);
        Assert.Equal("idle", tico.CurrentClipId);
        scene.Exit();
    }

    [PrivateArtFact(RigFile, RigAtlasFile)]
    public void ProceduralSplash_PutsTheRigOnTheSignAndTalksOnTheTap()
    {
        // Pasta só com o atlas do Tico: sem a arte pintada o palco desenha o cenário vetorial
        var directory = Directory.CreateTempSubdirectory("alphakids-atlas-tico").FullName;
        try
        {
            foreach (var file in Directory.GetFiles(AtlasDirectory, "tico_rig*"))
                File.Copy(file, Path.Combine(directory, Path.GetFileName(file)));

            var services = CreateServices(out var speech, atlasDirectory: directory);
            var profile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
            using var stage = new SplashParallaxStage();
            stage.EnsureSplashAtlasLoaded(services, profile);

            Assert.False(stage.IsIllustratedActive);
            Assert.True(stage.ShowsTexturedHost);
            var tico = Assert.IsType<TicoHostActor>(stage.TexturedHost);
            Assert.Equal(-1, tico.Facing);
            Assert.True(stage.HitsTexturedHost(tico.Rig.BonePosition(Bone(tico, "head"))));

            speech.Speaking = true;
            stage.TriggerHostCheer();
            speech.Speak("Oi! Eu sou o Tico Tucano!"); // a cena fala depois de disparar a comemoração
            speech.Amplitude = 0.9f;
            for (var i = 0; i < 30; i++)
                stage.Update(Step, i * Step, new Vector2(640f, 360f), profile);

            Assert.Equal("speak", tico.CurrentClipId);
            Assert.Equal("chr_tico_jaw_wide", Region(tico, "jaw"));
            services.AtlasPreload.Dispose();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [PrivateArtFact(RigFile, RigAtlasFile, "Toon/atlas/splash_ilha1.atlas.json")]
    public void PaintedSplash_DoesNotAddASecondTico()
    {
        var services = CreateServices(out _);
        using var stage = new SplashParallaxStage();
        stage.EnsureSplashAtlasLoaded(services, GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High));

        Assert.True(stage.IsIllustratedActive);
        Assert.Null(stage.TexturedHost);
        Assert.False(stage.ShowsTexturedHost);
        services.AtlasPreload.Dispose();
    }

    [PrivateArtTheory(RigFile, RigAtlasFile)]
    [InlineData(GraphicsQualityLevel.Low, false)]
    [InlineData(GraphicsQualityLevel.High, false)]
    [InlineData(GraphicsQualityLevel.High, true)]
    public void Host_AllocatesNothingThroughEveryReaction(GraphicsQualityLevel level, bool comfort)
    {
        var services = CreateServices(out var speech);
        services.QualityManager.SetManualLevel(level);
        services.QualityManager.SetVisualComfortMode(comfort);
        var scene = EnterIsland(services);
        var tico = Assert.IsType<TicoHostActor>(scene.TicoHost);
        speech.Speaking = true;
        speech.Amplitude = 0.7f;
        Input.SetHeadlessFrameForTest(new Vector2(640f, 300f));

        for (var i = 0; i < 2400; i++)
            Frame(i);

        Assert.True(tico.IsDrawable);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 2400; i < 9600; i++)
            Frame(i);

        Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
        scene.Exit();

        void Frame(int i)
        {
            switch (i % 1200)
            {
                case 0: tico.Sneeze(); break;
                case 300: tico.Celebrate(); break;
                case 600: tico.Greet(); break;
                case 900: tico.Talk(); break;
            }

            scene.UpdateTicoHost(Step);
            scene.HandleHostTap();
            tico.Draw();
            _ = tico.HitTest(new Vector2(200f, 300f));
        }
    }

    [Theory]
    [InlineData("settings_bia")]
    [InlineData("placement_bia")]
    [InlineData("album_bia")]
    [InlineData("boss_bia")]
    public void BiaDevScenes_SelectHerVoice(string name)
    {
        var services = CreateServices(out var speech);

        Assert.NotNull(DevSceneLauncher.TryCreate(name, services));
        Assert.Equal(VoicePersona.BiaSuave, services.CurrentProfile!.Settings.VoicePersona);
        Assert.Equal(VoicePersona.BiaSuave, speech.Persona);
    }

    [Fact]
    public void RigGallery_HasARowForEachOfTheFourCharacters()
    {
        var services = CreateServices(out _);
        var gallery = new ToonRigGalleryScene(services);
        gallery.Enter();
        gallery.Update(Step);

        Assert.Equal(24, gallery.Actors.Count);
        var ids = gallery.Actors.OfType<CharacterRigActor>().Select(a => a.CharacterId).Distinct().ToArray();
        foreach (var id in new[] { "lala", "lucas", "bia", "tico" })
        {
            var local = File.Exists(services.CharacterRigs.PathFor(id));
            Assert.Equal(local, ids.Contains(id));
        }
    }

    private static IslandMapScene EnterIsland(GameServices services, string? completedStage = null)
    {
        StageP06SwiftHandScenesAndMinigamesTests.SeedRichProfile(services);
        var scene = new IslandMapScene(services, 1, completedStage);
        scene.Enter();
        return scene;
    }

    private static void Run(IslandMapScene scene, int frames)
    {
        for (var i = 0; i < frames; i++)
        {
            Input.SetHeadlessFrameForTest(new Vector2(640f, 300f));
            scene.UpdateTicoHost(Step);
        }
    }

    private static void Tap(IslandMapScene scene, Vector2 point)
    {
        Input.SetHeadlessFrameForTest(point, pressed: true, down: true);
        scene.HandleHostTap();
    }

    private static string Region(TicoHostActor tico, string slot) =>
        tico.Rig.VisibleRegion(tico.Rig.Document.Slots.Select((s, index) => (s.Id, index)).Single(s => s.Id == slot).index);

    private static int Bone(TicoHostActor tico, string id) =>
        tico.Rig.Document.Bones.Select((bone, index) => (bone.Id, index)).Single(b => b.Id == id).index;

    private static GameServices CreateServices(
        out ScriptedSpeech speech,
        string? rigDirectory = null,
        string? atlasDirectory = null)
    {
        var rng = new Random(42);
        speech = new ScriptedSpeech();
        return new GameServices
        {
            App = DevAppServices.Create(rng),
            Speech = speech,
            Sfx = new SilentSfx(),
            Scenes = new SceneManager(drawFadeOverlay: _ => { }),
            Options = LaunchOptions.Parse(["--hidden", "--dev-services", "--seed", "42"]),
            Random = rng,
            AtlasPreload = new ToonAtlasPreloadCoordinator(
                new ToonAtlasLibrary(atlasDirectory ?? AtlasDirectory),
                ownsLibrary: true,
                suggestGcOnLowEvict: false),
            CharacterRigs = new CharacterRigCatalog(rigDirectory),
            UsingDevServices = true,
        };
    }

    // Narração controlada pelo teste: falando ou não, amplitude fixa e a sequência que muda a cada fala
    private sealed class ScriptedSpeech : ISpeechService
    {
        public bool Speaking { get; set; }
        public float Amplitude { get; set; }
        public string LastText { get; private set; } = string.Empty;
        public bool IsAvailable => true;
        public bool IsSpeaking => Speaking;
        public bool Enabled { get; set; } = true;
        public VoicePersona Persona { get; set; } = VoicePersona.LalaJovem;
        public IReadOnlyList<VoicePersona> AvailableDistinctPersonas { get; } = Enum.GetValues<VoicePersona>();
        public string VoiceName => "teste";
        public string EngineName => "teste";
        public SpeechSpeed Speed { get; set; } = SpeechSpeed.Normal;
        public float Volume { get; set; } = 1f;
        public float CurrentSpeechAmplitude => Speaking ? Amplitude : 0f;
        public string? CurrentSubtitle => LastText;
        public long SubtitleSequence { get; private set; }
        public SpeechDiagnosticsSnapshot GetDiagnostics() => new("teste", 1, 0, false, "teste", 0);

        public void Speak(string text, bool interrupt = true)
        {
            LastText = text;
            SubtitleSequence++;
        }

        public void SpeakPreview(VoicePersona persona, bool forceWhenMuted = true) => Speak("prévia");
        public void Stop() => Speaking = false;
        public void Dispose() { }
    }

    private sealed class SilentSfx : ISoundEffects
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
