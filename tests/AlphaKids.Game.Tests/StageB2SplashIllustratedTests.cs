using System.Numerics;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Toon;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Debug;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Scenes;
using AlphaKids.Game.Toon;
using AlphaKids.Infrastructure.Audio;
using AlphaKids.Infrastructure.Speech;
using Raylib_cs;

namespace AlphaKids.Game.Tests;

/// <summary>
/// Lote 2 (WBS 0.5): a Tela Inicial da Ilha 1 desenhada com a arte pintada — atlas residentes nos 4 perfis e no Modo
/// Conforto, mesma contagem de comandos do palco, 0 B por quadro, zonas de exclusão, a Lalá e o caminho procedural
/// quando a arte falta. Roda em modo headless com os atlas empacotados copiados para a saída dos testes.
/// </summary>
[Collection("HeadlessInput")]
public sealed class StageB2SplashIllustratedTests : IDisposable
{
    private const string RigFile = "Toon/rig/lala.rig.json";
    private const string Praia = "Toon/atlas/splash_ilha1.atlas.json";
    private const string Fx = "Toon/atlas/splash_fx.atlas.json";
    private const string RigAtlasFile = "Toon/atlas/lala_rig.atlas.json";
    private const string WorldMap = "Toon/atlas/world_map.atlas.json";

    private static readonly string[] SplashContexts = ["splash_ilha1", "splash_fx", "lala_rig", "world_map"];

    // Pés em (150, 600): meio do tronco da Lalá
    private static readonly Vector2 LalaTorso = new(162f, 518f);

    public void Dispose() => Input.ResetHeadlessForTest();

    [PrivateArtFact(RigFile, Praia, Fx, RigAtlasFile, WorldMap)]
    public void IllustratedSplash_KeepsStageCommandCountsAndTextureBudgetInEveryProfile()
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 42);
        using var scene = new SplashScene(services);
        scene.Enter();

        (GraphicsQualityLevel Level, bool Comfort, int WorldCommands)[] cases =
        [
            (GraphicsQualityLevel.Low, false, 5),
            (GraphicsQualityLevel.Medium, false, 5),
            (GraphicsQualityLevel.High, false, 6),
            (GraphicsQualityLevel.VeryHigh, false, 6),
            (GraphicsQualityLevel.VeryHigh, true, 5),
        ];

        foreach (var (level, comfort, worldCommands) in cases)
        {
            services.QualityManager.SetManualLevel(level);
            services.QualityManager.SetVisualComfortMode(comfort);
            scene.Update(1f / 60f);
            scene.Draw();

            Assert.True(scene.ParallaxStage.IsIllustratedActive, $"arte pintada inativa em {level} (conforto={comfort})");
            Assert.Equal(worldCommands, services.PassGraph.LastToonStageWorldCommands);
            Assert.Equal(2, services.PassGraph.LastToonStageZoneACommands);
            Assert.True(services.PassGraph.ZoneAIsolatedFromWorldMsaaAndSsaa);
            foreach (var context in SplashContexts)
                Assert.True(services.ToonAtlases.TryGetAtlas(context, out _), $"{context} ausente em {level}");
            Assert.True(services.ToonAtlases.ResidentBytes <= services.ToonAtlases.BudgetBytes, $"orçamento estourado em {level}");
        }

        scene.Exit();
    }

    [PrivateArtTheory(RigFile, Praia, Fx, RigAtlasFile, WorldMap)]
    [InlineData(GraphicsQualityLevel.Low, false)]
    [InlineData(GraphicsQualityLevel.Medium, false)]
    [InlineData(GraphicsQualityLevel.High, false)]
    [InlineData(GraphicsQualityLevel.VeryHigh, false)]
    [InlineData(GraphicsQualityLevel.VeryHigh, true)]
    public void IllustratedStage_SteadyState_AllocatesNothingAndNeverReloads(GraphicsQualityLevel level, bool comfort)
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 42);
        var profile = GraphicsQualityProfiles.ForLevel(level);
        if (comfort)
            profile = GraphicsQualityProfiles.ApplyComfortMode(profile);

        using var stage = new SplashParallaxStage();
        var renderStage = new ToonStage();

        for (var frame = 0; frame < 120; frame++)
            Tick(frame);

        Assert.True(stage.IsIllustratedActive);
        Assert.True(services.ToonAtlases.TryGetAtlas("splash_ilha1", out var atlas));
        var swaps = services.AtlasPreload.TotalSwaps;

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 120; frame < 1_120; frame++)
            Tick(frame);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, allocated);
        Assert.Equal(swaps, services.AtlasPreload.TotalSwaps);
        Assert.True(services.ToonAtlases.TryGetAtlas("splash_ilha1", out var current));
        Assert.Same(atlas, current);

        void Tick(int frame)
        {
            var time = frame / 60f;
            stage.Update(1f / 60f, time, new Vector2(640f + (MathF.Sin(time) * 300f), 360f), profile);
            renderStage.Clear();
            stage.EnqueueWorldLayers(renderStage, services, profile, time);
            services.PassGraph.ExecuteToonStagePass(renderStage, profile);
        }
    }

    [PrivateArtFact(RigFile, Praia, Fx, RigAtlasFile, WorldMap)]
    public void IllustratedScene_SteadyState_AllocatesNothingWithLalaRunningHerClips()
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 42);
        using var scene = new SplashScene(services);
        services.QualityManager.SetManualLevel(GraphicsQualityLevel.High);
        scene.Enter();
        Input.SetHeadlessFrameForTest(new Vector2(640f, 360f));

        // O brilho de entrada (0,26 s) precisa sumir antes do primeiro Draw: sem janela, partículas não são desenháveis
        for (var i = 0; i < 150; i++)
            scene.Update(1f / 60f);
        for (var i = 0; i < 30; i++)
        {
            scene.Update(1f / 60f);
            scene.Draw();
        }

        // 15 s: cobre a volta ao repouso e o apontar o JOGAR por tempo
        var lala = Assert.IsType<LalaSplashActor>(scene.Lala);
        var pointed = false;
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 900; i++)
        {
            scene.Update(1f / 60f);
            scene.Draw();
            pointed |= lala.CurrentClipId == "point_cta";
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, allocated);
        Assert.True(pointed, "a Lalá deveria ter apontado o JOGAR nesse intervalo");
    }

    [PrivateArtFact(RigFile, Praia, Fx, RigAtlasFile, WorldMap)]
    public void ExclusionZones_FollowThePaintedArtOnlyWhileItIsDrawn()
    {
        var high = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 42);
        using var stage = new SplashParallaxStage();

        stage.EnsureSplashAtlasLoaded(services, high);
        Assert.True(stage.IsIllustratedActive);
        Assert.True(IsExcluded(stage, 150f, 520f), "Lalá no poleiro");
        Assert.True(IsExcluded(stage, 262f, 150f), "Farol das Vogais");
        Assert.True(IsExcluded(stage, 1200f, 660f), "Tico pintado");
        Assert.Equal(470f, stage.HostClickAnchor.Y);

        // Outra ilha: zonas de sempre; de volta à praia, as da arte pintada
        stage.Configure(SplashWallpaperId.Ilha2Floresta, SplashParallaxStage.DefaultSplashExclusions());
        stage.EnsureSplashAtlasLoaded(services, high);
        Assert.False(IsExcluded(stage, 150f, 520f));
        stage.Configure(SplashWallpaperId.Ilha1Praia, SplashParallaxStage.DefaultSplashExclusions());
        stage.EnsureSplashAtlasLoaded(services, high);
        Assert.True(IsExcluded(stage, 150f, 520f));

        // Sem a arte, o desenho procedural segue com as zonas informadas em Configure
        using var empty = new TA02Workspace();
        var noArt = HeadlessServicesWithAtlasDirectory(empty.Directory);
        using var fallback = new SplashParallaxStage();
        fallback.EnsureSplashAtlasLoaded(noArt, high);
        Assert.False(fallback.IsIllustratedActive);
        Assert.False(IsExcluded(fallback, 150f, 520f));
        Assert.False(IsExcluded(fallback, 262f, 150f));
        Assert.True(IsExcluded(fallback, 1075f, 540f), "Tico procedural");
        Assert.Equal(515f, fallback.HostClickAnchor.Y);
    }

    [Fact]
    public void IllustratedSplash_WithoutTheAtlases_DrawsTheProceduralScreenAndHidesLala()
    {
        using var empty = new TA02Workspace();
        var services = HeadlessServicesWithAtlasDirectory(empty.Directory);
        using var scene = new SplashScene(services);
        services.QualityManager.SetManualLevel(GraphicsQualityLevel.High);
        scene.Enter();
        scene.Update(1f / 60f);
        scene.Draw();

        Assert.False(scene.ParallaxStage.IsIllustratedActive);
        Assert.Equal(6, services.PassGraph.LastToonStageWorldCommands);
        Assert.Equal(2, services.PassGraph.LastToonStageZoneACommands);
        if (scene.Lala is not null)
            Assert.False(scene.Lala.HitTest(LalaTorso));
        scene.Exit();
    }

    [PrivateArtFact(RigFile, Praia, Fx, RigAtlasFile, WorldMap)]
    public void SpeakerButton_TurningNarrationBackOn_MakesLalaGreetWithTheWelcomeLine()
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 42);
        using var scene = new SplashScene(services);
        scene.Enter();
        var lala = Assert.IsType<LalaSplashActor>(scene.Lala);
        Assert.Equal("greet", lala.CurrentClipId);

        // Sem voz (serviço silencioso) a saudação termina depois da espera
        for (var i = 0; i < 90; i++)
            scene.Update(1f / 60f);
        Assert.Equal("idle", lala.CurrentClipId);

        scene.ToggleNarrationFromSpeaker();
        Assert.False(services.Speech.Enabled);
        Assert.Equal("idle", lala.CurrentClipId);

        scene.ToggleNarrationFromSpeaker();
        Assert.True(services.Speech.Enabled);
        Assert.Equal("greet", lala.CurrentClipId);
        Assert.Contains("Jogar", services.Speech.CurrentSubtitle, StringComparison.Ordinal);
    }

    [PrivateArtFact(RigFile, Praia, Fx, RigAtlasFile, WorldMap)]
    public void TapOnLala_StartlesHerAndStartingTheGameMakesHerCheer()
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 42);
        using var scene = new SplashScene(services);
        scene.Enter();
        scene.Update(1f / 60f);
        scene.Draw();
        var lala = Assert.IsType<LalaSplashActor>(scene.Lala);

        Input.SetHeadlessFrameForTest(new Vector2(900f, 300f), pressed: true, down: true);
        scene.HandleLalaTap();
        Assert.NotEqual("startle", lala.CurrentClipId);

        Input.SetHeadlessFrameForTest(LalaTorso, pressed: true, down: true);
        scene.HandleLalaTap();
        Assert.Equal("startle", lala.CurrentClipId);
        Assert.False(Input.ConsumeClick()); // o toque nela não passa adiante

        Input.SetHeadlessFrameForTest(new Vector2(640f, 360f), pressedKey: KeyboardKey.Enter);
        scene.Update(1f / 60f);
        Assert.Equal("cheer", lala.CurrentClipId);
        AssertCheering(lala);
    }

    [PrivateArtFact(RigFile, Praia, Fx, RigAtlasFile, WorldMap)]
    public void Jogar_LetsLalaCheerOnScreenBeforeTheSplashLeaves()
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 42);
        services.QualityManager.SetManualLevel(GraphicsQualityLevel.High);
        var splash = new SplashScene(services);
        services.Scenes.Go(splash);
        var lala = Assert.IsType<LalaSplashActor>(splash.Lala);
        Frames(services, 30);

        Input.SetHeadlessFrameForTest(new Vector2(640f, 360f), pressedKey: KeyboardKey.Enter);
        services.Scenes.Update(1f / 60f);
        Input.SetHeadlessFrameForTest(new Vector2(640f, 360f));

        Assert.False(services.Scenes.IsTransitioning);
        AssertCheering(lala);
        Frames(services, 30);
        Assert.False(services.Scenes.IsTransitioning);
        Assert.Same(splash, services.Scenes.Current);
        AssertCheering(lala);

        Frames(services, 40);
        Assert.IsNotType<SplashScene>(services.Scenes.Current);
        services.Scenes.Shutdown();
    }

    [PrivateArtFact(RigFile, Praia, Fx, RigAtlasFile, WorldMap)]
    public void Jogar_InComfortModeLeavesAtOnceWithTheCheerAlreadyPosed()
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 42);
        services.QualityManager.SetManualLevel(GraphicsQualityLevel.High);
        services.QualityManager.SetVisualComfortMode(true);
        var splash = new SplashScene(services);
        services.Scenes.Go(splash);
        var lala = Assert.IsType<LalaSplashActor>(splash.Lala);
        Frames(services, 30);

        Input.SetHeadlessFrameForTest(new Vector2(640f, 360f), pressedKey: KeyboardKey.Enter);
        services.Scenes.Update(1f / 60f);
        Input.SetHeadlessFrameForTest(new Vector2(640f, 360f));

        // A tela que sai no fade não é mais atualizada: a arte da comemoração precisa estar aplicada
        Assert.True(services.Scenes.IsTransitioning);
        AssertCheering(lala);
        Frames(services, 25);
        Assert.IsNotType<SplashScene>(services.Scenes.Current);
        services.Scenes.Shutdown();
    }

    private static void Frames(GameServices services, int count)
    {
        for (var i = 0; i < count; i++)
            services.Scenes.Update(1f / 60f);
    }

    // Cabeça de vitória e asa da frente aberta: é o que a criança vê, não só o id do clipe
    private static void AssertCheering(LalaSplashActor lala)
    {
        var document = lala.Rig.Document;
        Assert.Equal("chr_lala_head_victory", lala.Rig.VisibleRegion(document.HeadSlot));
        var openWing = document.Slots.Select((slot, index) => (slot.Id, index)).Single(s => s.Id == "wing_near_open").index;
        Assert.Equal("chr_lala_wing_front_open", lala.Rig.VisibleRegion(openWing));
    }

    private static bool IsExcluded(SplashParallaxStage stage, float x, float y) =>
        stage.FlowField.IsInsideExclusionZone(x, y);

    private static GameServices HeadlessServicesWithAtlasDirectory(string atlasDirectory)
    {
        var rng = new Random(42);
        return new GameServices
        {
            App = DevAppServices.Create(rng),
            Speech = new SilentSpeechService(),
            Sfx = new SilentSfx(),
            Scenes = new SceneManager(drawFadeOverlay: _ => { }),
            Options = LaunchOptions.Parse(["--hidden", "--dev-services", "--seed", "42"]),
            Random = rng,
            AtlasPreload = new ToonAtlasPreloadCoordinator(new ToonAtlasLibrary(atlasDirectory), ownsLibrary: true, suggestGcOnLowEvict: false),
            UsingDevServices = true,
        };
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
