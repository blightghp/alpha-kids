using System.Numerics;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Core;
using AlphaKids.Game.Debug;
using AlphaKids.Game.Map3D;
using AlphaKids.Game.Scenes;
using AlphaKids.Infrastructure.Speech;
using Xunit;

namespace AlphaKids.Game.Tests;

public sealed class StageP05BiomeTerrainsTests
{
    [Theory]
    [InlineData(2, 8)]
    [InlineData(3, 7)]
    [InlineData(4, 7)]
    [InlineData(5, 6)]
    public void BiomeIslandTerrain3D_MapsEveryStageDistinctlyAboveWater(int worldId, int expectedStageCount)
    {
        var map = IslandStageCatalog.Get(worldId);
        Assert.Equal(expectedStageCount, map.Nodes.Count);

        var distinct = new HashSet<Vector3>();
        foreach (var node in map.Nodes)
        {
            var pos = BiomeIslandTerrain3D.GetStationWorldPos(node.Id);
            Assert.True(float.IsFinite(pos.X) && float.IsFinite(pos.Y) && float.IsFinite(pos.Z));
            Assert.True(pos.Y > 0.35f, $"Stage {node.Id} must sit above water level.");
            distinct.Add(pos);
        }

        Assert.Equal(expectedStageCount, distinct.Count);

        using var terrain = new BiomeIslandTerrain3D(worldId);
        Assert.Equal(worldId, terrain.WorldId);
        Assert.Equal(map.Theme, terrain.ThemeKind);

        terrain.ApplyDragPan(new Vector2(-99_999f, 99_999f));
        Assert.InRange(terrain.PanOffset.X, -2.41f, 2.41f);
        Assert.InRange(terrain.PanOffset.Y, -1.11f, 1.11f);
        terrain.ResetPan();
        Assert.Equal(Vector2.Zero, terrain.PanOffset);
    }

    [Theory]
    [InlineData("island_floresta", typeof(IslandMapScene))]
    [InlineData("island_arraial", typeof(IslandMapScene))]
    [InlineData("island_rio", typeof(IslandMapScene))]
    [InlineData("island_folclore", typeof(IslandMapScene))]
    [InlineData("boss_praia", typeof(SessionScene))]
    [InlineData("boss_arraial", typeof(SessionScene))]
    [InlineData("album", typeof(StickerAlbumScene))]
    [InlineData("map", typeof(WorldMapScene))]
    public void DevSceneLauncher_ResolvesAllStageP05ScenesCleanly(string sceneName, Type expectedType)
    {
        var rng = new Random(42);
        var services = new GameServices
        {
            App = DevAppServices.Create(rng),
            Speech = new SilentSpeechService(),
            Sfx = new NoOpSfx(),
            Scenes = new SceneManager(),
            Options = LaunchOptions.Parse(["--dev", "--hidden"]),
            Random = rng,
            UsingDevServices = true,
        };

        var scene = DevSceneLauncher.TryCreate(sceneName, services);
        Assert.NotNull(scene);
        Assert.IsType(expectedType, scene);
    }

    private sealed class NoOpSfx : Audio.ISoundEffects
    {
        public float EffectsVolume { get; set; } = 0.75f;
        public float MusicVolume { get; set; } = 0.55f;
        public bool MusicEnabled { get; set; }
        public WorldTheme ActiveMusicTheme { get; private set; } = WorldTheme.Praia;
        public MusicIntensityTier ActiveMusicIntensity { get; private set; } = MusicIntensityTier.Stem3Full;
        public void Play(Audio.SfxId id) { }
        public void SetMusicTheme(WorldTheme theme) => ActiveMusicTheme = theme;
        public void SetMusicIntensity(MusicIntensityTier intensity) => ActiveMusicIntensity = intensity;
        public void Update(float dt, bool speechActive) { }
        public void Dispose() { }
    }
}
