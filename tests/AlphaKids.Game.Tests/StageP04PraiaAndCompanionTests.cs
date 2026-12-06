using System.Numerics;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Core;
using AlphaKids.Game.Debug;
using AlphaKids.Game.Map3D;
using AlphaKids.Game.Scenes;
using AlphaKids.Infrastructure.Speech;
using Xunit;

namespace AlphaKids.Game.Tests;

public sealed class StageP04PraiaAndCompanionTests
{
    [Fact]
    public void PraiaIslandTerrain3D_MapsEveryIsland1StageAndElevatesFarolPromontory()
    {
        var praiaMap = IslandStageCatalog.Get(1);
        Assert.Equal(7, praiaMap.Nodes.Count);

        var distinctPositions = new HashSet<Vector3>();
        foreach (var node in praiaMap.Nodes)
        {
            var pos = PraiaIslandTerrain3D.GetStationWorldPos(node.Id);
            Assert.True(float.IsFinite(pos.X) && float.IsFinite(pos.Y) && float.IsFinite(pos.Z));
            Assert.True(pos.Y > 0.35f, $"Stage {node.Id} must sit above ocean plane.");
            distinctPositions.Add(pos);
        }

        Assert.Equal(praiaMap.Nodes.Count, distinctPositions.Count);

        var beachH = PraiaIslandTerrain3D.SampleTerrainHeight(-5.40f, 2.15f);
        var farolH = PraiaIslandTerrain3D.SampleTerrainHeight(5.35f, 0.20f);
        var isletH = PraiaIslandTerrain3D.SampleTerrainHeight(2.55f, -3.15f);
        Assert.True(farolH > beachH, "Farol eastern promontory must rise higher than the western beach.");
        Assert.True(isletH > 0.45f, "Offshore treasure islet must sit cleanly above sea level.");
    }

    [Fact]
    public void PraiaIslandTerrain3D_ApplyDragPanClampsSafelyAndResetPanRestoresOrigin()
    {
        using var terrain = new PraiaIslandTerrain3D();
        terrain.ApplyDragPan(new Vector2(-100_000f, -100_000f));
        Assert.InRange(terrain.PanOffset.X, -2.41f, 2.41f);
        Assert.InRange(terrain.PanOffset.Y, -1.11f, 1.11f);

        terrain.ApplyDragPan(new Vector2(200_000f, 200_000f));
        Assert.InRange(terrain.PanOffset.X, -2.41f, 2.41f);
        Assert.InRange(terrain.PanOffset.Y, -1.11f, 1.11f);

        terrain.ResetPan();
        Assert.Equal(Vector2.Zero, terrain.PanOffset);
    }

    [Fact]
    public void ContinuousInputState_DefaultsNeutralForZeroAllocv4Hook()
    {
        var neutral = new ContinuousInputState();
        Assert.Equal(0f, neutral.MoveX);
        Assert.Equal(0f, neutral.MoveY);
        Assert.False(neutral.JumpPressed);
        Assert.False(neutral.JumpHeld);
        Assert.False(neutral.ActionPressed);
        Assert.False(neutral.GamepadConnected);
    }

    [Theory]
    [InlineData("island_praia", typeof(IslandMapScene))]
    [InlineData("session_lucas", typeof(SessionScene))]
    [InlineData("session_bia", typeof(SessionScene))]
    public void DevSceneLauncher_ResolvesStageP04PilotAndCompanionScenes(string sceneName, Type expectedType)
    {
        var services = CreateHeadlessServices();
        var scene = DevSceneLauncher.TryCreate(sceneName, services);
        Assert.NotNull(scene);
        Assert.IsType(expectedType, scene);

        if (sceneName == "session_lucas")
            Assert.Equal(VoicePersona.LucasJovem, services.Speech.Persona);
        if (sceneName == "session_bia")
            Assert.Equal(VoicePersona.BiaSuave, services.Speech.Persona);
    }

    private static GameServices CreateHeadlessServices()
    {
        var rng = new Random(42);
        return new GameServices
        {
            App = DevAppServices.Create(rng),
            Speech = new SilentSpeechService(),
            Sfx = new NoOpSfx(),
            Scenes = new SceneManager(),
            Options = LaunchOptions.Parse(["--dev", "--hidden"]),
            Random = rng,
            UsingDevServices = true,
        };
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
