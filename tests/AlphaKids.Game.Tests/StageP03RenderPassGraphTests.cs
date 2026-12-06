using System.Numerics;
using AlphaKids.Game.Core;
using AlphaKids.Game.Debug;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Scenes;
using AlphaKids.Infrastructure.Speech;
using Raylib_cs;
using Xunit;

namespace AlphaKids.Game.Tests;

public sealed class StageP03RenderPassGraphTests
{
    [Fact]
    public void CreateOrthographic25DCamera_EnforcesTileMetricsAndSanitizesNaN()
    {
        var cam = RenderPassGraph.CreateOrthographic25DCamera(new Vector2(4f, 2f), verticalVisibleTiles: 12f);
        Assert.Equal(CameraProjection.Orthographic, cam.Projection);
        Assert.Equal(12f, cam.FovY);
        Assert.Equal(4f, cam.Target.X);
        Assert.Equal(2f, cam.Target.Y);
        Assert.Equal(0f, cam.Target.Z);

        var safe = RenderPassGraph.CreateOrthographic25DCamera(Vector2.Zero, verticalVisibleTiles: float.NaN);
        Assert.True(float.IsFinite(safe.FovY) && safe.FovY >= 6f);
    }

    [Fact]
    public void RenderPassGraph_DefaultStateReportsNativeAndFiveCanonicalPasses()
    {
        var graph = new RenderPassGraph();
        Assert.Equal(5, RenderPassGraph.CanonicalPassCount);
        Assert.Equal(Render3DUpscaleMode.DirectNative, graph.ActiveMode);
        Assert.Equal("3D:NATIVE", graph.FormatPerfTag());
    }

    [Theory]
    [InlineData("style_pilot")]
    [InlineData("style_pilot_cast")]
    [InlineData("style_pilot_palette")]
    public void DevSceneLauncher_ResolvesAllStageP03StyleGuideScenes(string sceneName)
    {
        var services = CreateHeadlessServices();
        var scene = DevSceneLauncher.TryCreate(sceneName, services);
        Assert.NotNull(scene);
        Assert.IsType<StyleGuidePilotScene>(scene);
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
        public Domain.Worlds.WorldTheme ActiveMusicTheme { get; private set; } = Domain.Worlds.WorldTheme.Praia;
        public Domain.Worlds.MusicIntensityTier ActiveMusicIntensity { get; private set; } = Domain.Worlds.MusicIntensityTier.Stem3Full;
        public void Play(Audio.SfxId id) { }
        public void SetMusicTheme(Domain.Worlds.WorldTheme theme) => ActiveMusicTheme = theme;
        public void SetMusicIntensity(Domain.Worlds.MusicIntensityTier intensity) => ActiveMusicIntensity = intensity;
        public void Update(float dt, bool speechActive) { }
        public void Dispose() { }
    }
}
