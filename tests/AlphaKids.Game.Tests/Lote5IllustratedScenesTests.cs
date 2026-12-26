using System.Numerics;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Toon;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Scenes;
using AlphaKids.Game.Toon;
using Raylib_cs;

namespace AlphaKids.Game.Tests;

/// <summary>
/// Lote 5: mapas de ilha pintados (Ilhas 1–5), Telas Iniciais ilustradas das Ilhas 2–5 e o logo de madeira — uma ilha
/// residente por vez, alvos de 96 px, toque nas etapas, 0 B por quadro e o caminho vetorial sem a arte local.
/// </summary>
[Collection("HeadlessInput")]
public sealed class Lote5IllustratedScenesTests : IDisposable
{
    private const float Step = 1f / 60f;
    private const string Atlas = "Toon/atlas/";
    private const string MapUi = Atlas + "island_map_ui.atlas.json";
    private const string Map1 = Atlas + "island_map_isl01.layout.json";
    private const string Map2 = Atlas + "island_map_isl02.layout.json";
    private const string Map3 = Atlas + "island_map_isl03.layout.json";
    private const string Map4 = Atlas + "island_map_isl04.layout.json";
    private const string Map5 = Atlas + "island_map_isl05.layout.json";
    private const string Medals = Atlas + "typo_medals.atlas.json";
    private const string Splash2 = Atlas + "splash_ilha2.layout.json";
    private const string Splash3 = Atlas + "splash_ilha3.layout.json";
    private const string Splash4 = Atlas + "splash_ilha4.layout.json";
    private const string Splash5 = Atlas + "splash_ilha5.layout.json";
    private const string Logo = Atlas + "typo_logo.layout.json";

    public void Dispose() => Input.ResetHeadlessForTest();

    [PrivateArtTheory(MapUi, Map1, Map2, Map3, Map4, Map5)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void IslandMap_IsPainted_WithTouchTargetsAndOneIslandResident(int worldId)
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 50 + worldId);
        StageP06SwiftHandScenesAndMinigamesTests.SeedRichProfile(services);
        var scene = new IslandMapScene(services, worldId);
        scene.Enter();

        Assert.True(scene.IsPainted);
        Assert.True(scene.PaintedNodeSize >= ToonUiKit.MinChildTargetPx);
        var library = services.ToonAtlases;
        for (var other = 1; other <= 6; other++)
            Assert.Equal(other == worldId, library.TryGetAtlas(IslandMapArt.ContextFor(other), out _));
        Assert.True(library.TryGetAtlas(IslandMapArt.UiContext, out _));
        Assert.True(library.ResidentBytes <= library.BudgetBytes);

        // Nós dentro do mapa e sem sobreposição dos alvos, com folga de 24 px entre vizinhos
        var nodes = IslandStageCatalog.Get(worldId).Nodes;
        for (var i = 0; i < nodes.Count; i++)
        {
            var point = scene.StageScreenPosition(nodes[i].Id);
            Assert.InRange(point.X, 64f + 48f, 1216f - 48f);
            Assert.InRange(point.Y, 108f + 48f, 552f - 40f);
            for (var j = 0; j < i; j++)
            {
                var gap = Vector2.Distance(point, scene.StageScreenPosition(nodes[j].Id));
                Assert.True(gap >= scene.PaintedNodeSize + 24f, $"{nodes[i].Id} e {nodes[j].Id} a {gap:0} px");
            }
        }

        scene.Exit();
        Assert.False(library.TryGetAtlas(IslandMapArt.ContextFor(worldId), out _));
        Assert.False(library.TryGetAtlas(IslandMapArt.UiContext, out _));
        scene.Dispose(); // sair de novo não faz nada
    }

    [PrivateArtTheory(MapUi, Map1, Map2, Map3, Map4, Map5)]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, true)]
    [InlineData(4, false)]
    [InlineData(5, true)]
    public void PaintedMap_KeepsOnlyTheAmbienceThatSuitsThePainting(int worldId, bool fauna)
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 80 + worldId);
        StageP06SwiftHandScenesAndMinigamesTests.SeedRichProfile(services);
        var scene = new IslandMapScene(services, worldId);
        scene.Enter();

        Assert.True(scene.IsPainted);
        Assert.Equal(fauna, scene.DrawsAmbientFauna);
        Assert.False(scene.DrawsVectorBunting);
        scene.Exit();
    }

    [PrivateArtTheory(MapUi, Map1, Map2, Map3, Map4, Map5, Medals)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void PaintedMap_InsigniaIsLockedUntilTheBossFalls(int worldId)
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 90 + worldId);
        var profile = StageP06SwiftHandScenesAndMinigamesTests.SeedRichProfile(services);
        var scene = new IslandMapScene(services, worldId);
        scene.Enter();
        Assert.True(services.ToonAtlases.TryGetAtlas(IslandMapArt.MedalContext, out _));

        var (locked, earnedBefore) = scene.IslandMedal(profile);
        Assert.False(earnedBefore);
        Assert.False(locked.IsEmpty);

        var boss = IslandStageCatalog.Get(worldId).Nodes.Single(n => n.Kind == StageNodeKind.BossGate);
        profile.Stages[boss.Id] = new StageProgressRecord { StageId = boss.Id, WorldId = worldId, BestStars = 1 };
        var (reward, earnedAfter) = scene.IslandMedal(profile);
        Assert.True(earnedAfter);
        Assert.False(reward.IsEmpty);
        Assert.NotEqual(locked, reward);
        Assert.True(services.ToonAtlases.ResidentBytes <= services.ToonAtlases.BudgetBytes);

        scene.Exit();
        Assert.False(services.ToonAtlases.TryGetAtlas(IslandMapArt.MedalContext, out _));
    }

    [PrivateArtTheory(MapUi, Map1, Map2, Map3, Map4, Map5)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void PaintedMap_NamePlates_NeverCoverAStageItsStarsOrAnotherPlate(int worldId)
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 110 + worldId);
        StageP06SwiftHandScenesAndMinigamesTests.SeedRichProfile(services);
        var scene = new IslandMapScene(services, worldId);
        scene.Enter();
        var nodes = IslandStageCatalog.Get(worldId).Nodes;
        var areas = Enumerable.Range(0, nodes.Count).Select(scene.PaintedStageAreasOf).ToArray();

        for (var i = 0; i < nodes.Count; i++)
        {
            var stars = areas[i][1];
            var plate = areas[i][2];
            Assert.InRange(stars.Y, 120f, 552f - stars.Height);
            Assert.InRange(plate.X, 64f, 1216f - plate.Width);
            Assert.InRange(plate.Y, 108f, 552f - plate.Height);
            for (var j = 0; j < nodes.Count; j++)
            {
                var others = j == i ? areas[j].Take(2) : areas[j].Take(3);
                foreach (var area in others)
                {
                    Assert.False(Raylib.CheckCollisionRecs(plate, area),
                        $"ilha {worldId}: a placa de {nodes[i].Id} cobre uma área de {nodes[j].Id}");
                }
            }
        }

        scene.Exit();
    }

    [PrivateArtTheory(MapUi, Map1, Map2, Map3, Map4, Map5)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void PaintedMap_HostAndNameTag_DoNotCoverAnyStage(int worldId)
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 70 + worldId);
        StageP06SwiftHandScenesAndMinigamesTests.SeedRichProfile(services);
        var scene = new IslandMapScene(services, worldId);
        scene.Enter();

        var (body, tag) = scene.PaintedHostAreas;
        var nodes = IslandStageCatalog.Get(worldId).Nodes;
        for (var i = 0; i < nodes.Count; i++)
        {
            foreach (var area in scene.PaintedStageAreasOf(i))
            {
                Assert.False(Intersects(body, area), $"anfitrião sobre {nodes[i].Id}");
                Assert.False(Intersects(tag, area), $"nome do anfitrião sobre {nodes[i].Id}");
            }
        }

        // Dentro do mapa (64..1216 × 108..552)
        foreach (var area in new[] { body, tag })
        {
            Assert.InRange(area.X, 64f, 1216f - area.Width);
            Assert.InRange(area.Y, 108f, 552f - area.Height);
        }

        scene.Exit();

        static bool Intersects(Rectangle a, Rectangle b) =>
            a.X < b.X + b.Width && b.X < a.X + a.Width && a.Y < b.Y + b.Height && b.Y < a.Y + a.Height;
    }

    [PrivateArtFact(MapUi, Map1)]
    public void PaintedMap_TapSelectsAnUnlockedStage_AndALockedOneDoesNot()
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 61);
        var profile = StageP06SwiftHandScenesAndMinigamesTests.SeedRichProfile(services);
        profile.Stages["p1_rimas"] = new StageProgressRecord { BestStars = 3 };
        var scene = new IslandMapScene(services, 1);
        scene.Enter();
        Assert.True(scene.IsPainted);

        var map = IslandStageCatalog.Get(1);
        var unlocked = map.GetUnlockedStageIds(profile);
        var locked = map.Nodes.First(n => !unlocked.Contains(n.Id));
        var before = scene.SelectedStageId;
        Tap(scene, profile, scene.StageScreenPosition(locked.Id));
        Assert.Equal(before, scene.SelectedStageId);

        var other = map.Nodes.First(n => unlocked.Contains(n.Id) && n.Id != before);
        Tap(scene, profile, scene.StageScreenPosition(other.Id));
        Assert.Equal(other.Id, scene.SelectedStageId);
        scene.Exit();
    }

    [PrivateArtTheory(MapUi, Map1, Map2)]
    [InlineData(1)]
    [InlineData(2)]
    public void PaintedMap_Update_AllocatesNothingWhenIdle(int worldId)
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 70 + worldId);
        StageP06SwiftHandScenesAndMinigamesTests.SeedRichProfile(services);
        var scene = new IslandMapScene(services, worldId);
        scene.Enter();
        Assert.True(scene.IsPainted);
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

    [Fact]
    public void IslandMap_WithoutTheLocalArt_KeepsTheTerrain()
    {
        using var empty = new TA02Workspace();
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 62);
        var withoutArt = WithAtlasDirectory(services, empty.Directory);
        StageP06SwiftHandScenesAndMinigamesTests.SeedRichProfile(withoutArt);
        var scene = new IslandMapScene(withoutArt, 2);
        scene.Enter();
        for (var i = 0; i < 30; i++)
        {
            Input.SetHeadlessFrameForTest(new Vector2(640f, 300f));
            scene.Update(Step);
        }

        Assert.False(scene.IsPainted);
        Assert.Equal(0f, scene.PaintedNodeSize);
        Assert.True(scene.HasTerrain);
        scene.Exit();
    }

    [Fact]
    public void MiniGameStage_WithoutTheBackdropArt_KeepsResidentAtlases()
    {
        using var workspace = new TA02Workspace();
        workspace.Write(TA02AtlasKit.MakeDocument("lala_rig"));
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 64);
        var stub = WithLibrary(services, TA02AtlasKit.NewLibrary(workspace, new TA02FakePageSource()));
        TA02AtlasKit.LoadAtlas(stub.ToonAtlases, ToonRenderTier.Standard, "lala_rig");

        var profile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.Medium);
        Assert.Null(MiniGameStageArt.TryLoad(stub, null, "splash_ilha2", profile));
        Assert.True(stub.ToonAtlases.TryGetAtlas("lala_rig", out _));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MiniGameStage_DrawHelpers_CentreTheDrawingWhateverThePivot(bool mirror)
    {
        using var workspace = new TA02Workspace();
        workspace.Write(TA02AtlasKit.MakeDocument("mg_01"));
        var library = TA02AtlasKit.NewLibrary(workspace, new TA02FakePageSource());
        var atlas = TA02AtlasKit.LoadAtlas(library, ToonRenderTier.Standard, "mg_01");
        Assert.True(atlas.TryGetRegion("coin_00", out var region));
        var sprite = atlas.Sprite(region); // pivô (24, 48) num desenho de 64 x 64

        var center = new Vector2(300f, 200f);
        var scale = new Vector2(mirror ? -2f : 2f, 2f);
        var draw = sprite.ComputeDraw(MiniGameStageArt.PivotFor(sprite, center, 2f, mirror), scale, 0f);

        Assert.Equal(center.X, draw.Destination.X - draw.Origin.X + (draw.Destination.Width / 2f), 3);
        Assert.Equal(center.Y, draw.Destination.Y - draw.Origin.Y + (draw.Destination.Height / 2f), 3);
        Assert.True(MiniGameStageArt.DrawFit(sprite, new Raylib_cs.Rectangle(0f, 0f, 96f, 96f), mirror: mirror));
        Assert.False(MiniGameStageArt.DrawFit(default, new Raylib_cs.Rectangle(0f, 0f, 96f, 96f)));
        Assert.False(MiniGameStageArt.DrawStanding(default, center, 100f));
    }

    [PrivateArtTheory(Splash2, Splash3, Splash4, Splash5, Logo)]
    [InlineData(SplashWallpaperId.Ilha2Floresta, "splash_ilha2")]
    [InlineData(SplashWallpaperId.Ilha3Arraial, "splash_ilha3")]
    [InlineData(SplashWallpaperId.Ilha4Rio, "splash_ilha4")]
    [InlineData(SplashWallpaperId.Ilha5Folclore, "splash_ilha5")]
    public void Splash_PaintsIslands2To5_KeepsOneIslandResidentAndAllocatesNothing(SplashWallpaperId id, string context)
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 63);
        var profile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        using var stage = new SplashParallaxStage();
        var renderStage = new ToonStage();
        stage.Configure(id, SplashParallaxStage.DefaultSplashExclusions());

        for (var frame = 0; frame < 120; frame++)
            Tick(frame);

        Assert.True(stage.IsIllustratedActive);
        Assert.True(stage.TryGetHeroLogo(out var logo, out _));
        Assert.False(logo.IsEmpty);
        var library = services.ToonAtlases;
        Assert.True(library.TryGetAtlas(context, out var atlas));
        for (var other = 1; other <= 5; other++)
        {
            var name = $"splash_ilha{other}";
            Assert.Equal(name == context, library.TryGetAtlas(name, out _));
        }

        Assert.True(library.ResidentBytes <= library.BudgetBytes);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 120; frame < 720; frame++)
            Tick(frame);

        Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.True(library.TryGetAtlas(context, out var current));
        Assert.Same(atlas, current);

        // Trocando de ilha no mesmo palco, a anterior sai mesmo no perfil que guarda duas cenas; ao sair, a ilha e o
        // logo também
        var floresta = id == SplashWallpaperId.Ilha2Floresta;
        var otherContext = floresta ? "splash_ilha3" : "splash_ilha2";
        profile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.VeryHigh);
        stage.Configure(floresta ? SplashWallpaperId.Ilha3Arraial : SplashWallpaperId.Ilha2Floresta,
            SplashParallaxStage.DefaultSplashExclusions());
        for (var frame = 720; frame < 760; frame++)
            Tick(frame);

        Assert.True(library.TryGetAtlas(otherContext, out _));
        Assert.False(library.TryGetAtlas(context, out _));
        stage.ReleaseScreenAtlases(library);
        Assert.False(library.TryGetAtlas(otherContext, out _));
        Assert.False(library.TryGetAtlas(SplashParallaxStage.LogoAtlasContext, out _));

        void Tick(int frame)
        {
            var time = frame / 60f;
            stage.Update(Step, time, new Vector2(640f + (MathF.Sin(time) * 300f), 360f), profile);
            renderStage.Clear();
            stage.EnqueueWorldLayers(renderStage, services, profile, time);
            services.PassGraph.ExecuteToonStagePass(renderStage, profile);
        }
    }

    private static void Tap(IslandMapScene scene, ChildProfile profile, Vector2 point)
    {
        Input.SetHeadlessFrameForTest(point, pressed: true, down: true);
        scene.DrawPaintedStageNodes(profile);
        Input.SetHeadlessFrameForTest(point);
    }

    private static GameServices WithAtlasDirectory(GameServices services, string directory) =>
        WithLibrary(services, new ToonAtlasLibrary(directory));

    private static GameServices WithLibrary(GameServices services, ToonAtlasLibrary library) => new()
    {
        App = services.App,
        Speech = services.Speech,
        Sfx = services.Sfx,
        Scenes = services.Scenes,
        Options = services.Options,
        Random = services.Random,
        Hardware = services.Hardware,
        AtlasPreload = new ToonAtlasPreloadCoordinator(library, ownsLibrary: true, suggestGcOnLowEvict: false),
        UsingDevServices = true,
    };
}
