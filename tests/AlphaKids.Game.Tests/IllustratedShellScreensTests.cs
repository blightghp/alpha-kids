using System.Numerics;
using System.Text;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Debug;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Scenes;
using AlphaKids.Game.Toon;
using AlphaKids.Infrastructure.Speech;
using Xunit;

namespace AlphaKids.Game.Tests;

/// <summary>
/// Casca ilustrada (atlas <c>ui_universal</c>) das Configurações e do prêmio do baú: leitura segura das margens,
/// volta ao desenho vetorial sem a arte, mesmas ações nas duas cascas e zero alocação por quadro. Os testes que
/// precisam do atlas local usam <see cref="PrivateArtFactAttribute"/> e são ignorados explicitamente (<c>SKIP</c>) num clone limpo. Sem janela o desenho é pulado, mas toda a lógica de
/// layout, rótulos e toque de <c>Draw()</c> roda.
/// </summary>
[Collection("HeadlessInput")]
public sealed class IllustratedShellScreensTests
{
    private const string UiAtlasFile = "Toon/atlas/ui_universal.atlas.json";
    private const string UiSlicesFile = "Toon/atlas/ui_universal.9slice.json";

    private const float Dt = 1f / 60f;
    private static readonly Vector2 Rest = new(4f, 4f);

    private static bool HasLocalUiAtlas() =>
        File.Exists(Path.Combine(ToonAtlasLibrary.DefaultDirectory, "ui_universal.atlas.json"))
        && File.Exists(Path.Combine(ToonAtlasLibrary.DefaultDirectory, IllustratedUiKit.SlicesFileName));

    // ---------------------------------------------------------------- margens

    [Fact]
    public void Slices_ValidFileIsReadAndBadFilesGiveFallback()
    {
        var directory = Directory.CreateTempSubdirectory("ak_ui_").FullName;
        try
        {
            var path = Path.Combine(directory, IllustratedUiKit.SlicesFileName);
            Assert.Null(IllustratedUiKit.TryReadSlices(directory));

            const string Valid = """{"schema_version":1,"context":"ui_universal","slices":{"a":{"left":1,"top":2,"right":3,"bottom":4}}}""";
            File.WriteAllText(path, Valid, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            var slices = IllustratedUiKit.TryReadSlices(directory);
            Assert.NotNull(slices);
            Assert.Equal(new NineSliceMargins(1, 2, 3, 4), slices["a"]);

            string[] bad =
            [
                "",
                "{",
                "[]",
                """{"context":"outro","slices":{}}""",
                """{"context":"ui_universal","slices":[]}""",
                """{"context":"ui_universal","slices":{"a":{"left":-1,"top":2,"right":3,"bottom":4}}}""",
                """{"context":"ui_universal","slices":{"a":{"left":1,"top":2,"right":3}}}""",
                """{"context":"ui_universal","slices":{"a":{"left":"1","top":2,"right":3,"bottom":4}}}""",
                Valid + new string(' ', IllustratedUiKit.MaxSlicesBytes),
            ];
            foreach (var content in bad)
            {
                File.WriteAllText(path, content);
                Assert.Null(IllustratedUiKit.TryReadSlices(directory));
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void WithoutAtlas_BothScreensFallBackToVectorDrawing()
    {
        using var empty = new EmptyAtlas();
        var services = CreateServices(empty.Coordinator);
        var settings = Open(services, new SettingsScene(services));
        Run(services, 5);
        Assert.False(settings.IsIllustrated);

        var result = Open(CreateServices(empty.Coordinator), s => new ResultScene(s, Summary()), out var resultServices);
        Run(resultServices, 5);
        Assert.False(result.IsIllustrated);
    }

    [PrivateArtFact(UiAtlasFile, UiSlicesFile)]
    public void WithLocalAtlas_BothScreensUseTheIllustratedShell()
    {
        var settings = Open(CreateServices(), s => new SettingsScene(s), out var services);
        Run(services, 5);
        Assert.True(settings.IsIllustrated);

        var result = Open(CreateServices(), s => new ResultScene(s, Summary()), out var resultServices);
        Run(resultServices, 5);
        Assert.True(result.IsIllustrated);
    }

    [PrivateArtFact(UiAtlasFile, UiSlicesFile, "Toon/atlas/lala_rig.atlas.json", "Toon/rig/lala.rig.json")]
    public void Result_GuideStaysClearOfTheChestAndInsideTheScreen()
    {
        var scene = Open(CreateServices(), s => new ResultScene(s, Summary()), out var services);
        var left = float.MaxValue;
        var right = float.MinValue;
        for (var frame = 0; frame < 300; frame++)
        {
            Run(services, 1);
            var guide = scene.Guide;
            Assert.NotNull(guide);
            var (min, max) = guide.Rig.MeasureVisible();
            left = Math.Min(left, min.X);
            right = Math.Max(right, max.X);
        }

        Assert.True(right < scene.ChestLeftEdge, $"asa chega a x={right:0.0}; o baú começa em x={scene.ChestLeftEdge:0.0}");
        Assert.True(left >= 0f, $"asa sai da tela (x={left:0.0})");
    }

    // ---------------------------------------------------------------- alocação

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Settings_WithoutAtlas_AllocatesNothingPerFrame(int tab)
    {
        using var empty = new EmptyAtlas();
        AssertSteadySettings(CreateServices(empty.Coordinator), tab, illustrated: false);
    }

    [PrivateArtTheory(UiAtlasFile, UiSlicesFile)]
    [InlineData(0)]
    [InlineData(1)]
    public void Settings_WithAtlas_AllocatesNothingPerFrame(int tab)
    {
        AssertSteadySettings(CreateServices(), tab, illustrated: true);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Result_WithoutAtlas_AllocatesNothingPerFrame(bool comfort)
    {
        using var empty = new EmptyAtlas();
        AssertSteadyResult(CreateServices(empty.Coordinator), comfort, illustrated: false);
    }

    [PrivateArtTheory(UiAtlasFile, UiSlicesFile)]
    [InlineData(false)]
    [InlineData(true)]
    public void Result_WithAtlas_AllocatesNothingPerFrame(bool comfort)
    {
        AssertSteadyResult(CreateServices(), comfort, illustrated: true);
    }

    private static void AssertSteadySettings(GameServices services, int tab, bool illustrated)
    {
        var scene = Open(services, new SettingsScene(services, initialTab: tab));
        Run(services, 90);
        Assert.Equal(illustrated, scene.IsIllustrated);
        AssertNoAllocation(services, 300);
    }

    private static void AssertSteadyResult(GameServices services, bool comfort, bool illustrated)
    {
        services.QualityManager.SetVisualComfortMode(comfort);
        var scene = Open(services, new ResultScene(services, Summary()));
        Run(services, 30);
        Assert.Equal(illustrated, scene.IsIllustrated);
        AssertNoAllocation(services, 6);

        // Depois de toda a linha do tempo (abertura, estrelas e figurinha)
        Run(services, 360);
        Assert.True(scene.IsChestOpen);
        AssertNoAllocation(services, 300);
    }

    private static void AssertNoAllocation(GameServices services, int frames)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        Run(services, frames);
        Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    // ---------------------------------------------------------------- prêmio: etapas e toque

    [Fact]
    public void Result_CaptionKeepsAThirdLineInTheNarrowTopRightDock()
    {
        var renderer = new SubtitleOverlayRenderer();
        string[] wrapped = ["primeira", "segunda", "terceira", "quarta"];

        Assert.Equal(3, SubtitleOverlayRenderer.MaxCaptionLines(SubtitleDockMode.TopRight));
        Assert.Equal(2, SubtitleOverlayRenderer.MaxCaptionLines(SubtitleDockMode.TopCenter));
        Assert.Equal(["primeira", "segunda", "terceira..."], renderer.CompactCaption(wrapped, 3));
        Assert.Equal(["primeira", "segunda..."], renderer.CompactCaption(wrapped, 2));
    }

    [PrivateArtFact(UiAtlasFile, UiSlicesFile)]
    public void Result_TimelineRunsThroughTheFourSteps()
    {
        var services = CreateServices();
        var scene = Open(services, new ResultScene(services, Summary()));

        Run(services, 5);
        Assert.Equal(RewardStep.Closed, scene.Step);
        Run(services, 45);
        Assert.Equal(RewardStep.Cracking, scene.Step);
        Run(services, 30);
        Assert.Equal(RewardStep.Open, scene.Step);
        Run(services, 70);
        Assert.Equal(RewardStep.Rewards, scene.Step);
    }

    [PrivateArtFact(UiAtlasFile, UiSlicesFile)]
    public void Result_TouchingTheChestSkipsTheWait()
    {
        var services = CreateServices();
        var scene = Open(services, new ResultScene(services, Summary()));
        Run(services, 3);

        Click(services, new Vector2(366f, 448f));

        Assert.True(scene.IsChestOpen);
        Assert.Equal(RewardStep.Open, scene.Step);
    }

    [Theory]
    [InlineData(150f, 290f, typeof(StickerAlbumScene))]
    [InlineData(480f, 320f, typeof(IslandMapScene))]
    [InlineData(840f, 290f, typeof(SessionScene))]
    public void Result_ButtonsAnswerFromTheFirstFrameInBothShells(float x, float width, Type destination)
    {
        using var empty = new EmptyAtlas();
        foreach (var coordinator in new[] { empty.Coordinator, null })
        {
            foreach (var point in Probes(x, 616f, width, 76f))
            {
                var services = CreateServices(coordinator);
                Open(services, new ResultScene(services, Summary()));

                Click(services, point);
                Leave(services);

                Assert.IsType(destination, services.Scenes.Current);
                services.Scenes.Shutdown();
            }
        }
    }

    [Fact]
    public void Result_SpeakerKeepsItsTouchAreaInBothShells()
    {
        using var empty = new EmptyAtlas();
        foreach (var coordinator in new[] { empty.Coordinator, null })
        {
            foreach (var offset in new[] { Vector2.Zero, new(27f, 0f), new(-27f, 0f), new(0f, 27f), new(0f, -27f) })
            {
                var services = CreateServices(coordinator);
                Open(services, new ResultScene(services, Summary()));
                var clicks = Clicks(services);

                Click(services, new Vector2(1196f, 158f) + offset);

                Assert.Equal(clicks + 1, Clicks(services));
                services.Scenes.Shutdown();
            }
        }
    }

    // ---------------------------------------------------------------- configurações: mesmas ações

    // Retângulos de toque da casca vetorial: a ilustrada tem de responder igual no centro e nos quatro cantos
    public static TheoryData<int, float, float, float, float> SettingsControls => new()
    {
        { 1, 32, 88, 340, 44 },
        { 0, 384, 88, 390, 44 },
        { 0, 336, 212, 266, 44 },
        { 0, 518, 266, 84, 38 },
        { 0, 518, 374, 84, 38 },
        { 0, 518, 430, 84, 38 },
        { 0, 56, 536, 126, 46 },
        { 0, 336, 536, 126, 46 },
        { 0, 476, 536, 126, 46 },
        { 0, 1130, 196, 80, 36 },
        { 0, 678, 268, 546, 82 },
        { 0, 678, 382, 114, 40 },
        { 0, 926, 382, 114, 40 },
        { 0, 1052, 382, 172, 40 },
        { 0, 1148, 532, 76, 34 },
        { 1, 56, 352, 546, 38 },
        { 1, 56, 396, 546, 38 },
        { 1, 56, 440, 546, 38 },
        { 1, 56, 484, 546, 38 },
        { 1, 508, 546, 80, 36 },
        { 1, 1144, 203, 78, 34 },
        { 1, 1144, 249, 78, 34 },
        { 1, 1144, 295, 78, 34 },
        { 1, 1144, 341, 78, 34 },
        { 1, 1144, 387, 78, 34 },
        { 1, 1144, 433, 78, 34 },
        { 1, 789, 548, 102, 44 },
        { 1, 900, 548, 102, 44 },
        { 1, 1011, 548, 102, 44 },
        { 1, 1122, 548, 102, 44 },
    };

    [Theory]
    [MemberData(nameof(SettingsControls))]
    public void Settings_EveryControlActsTheSameInBothShells(int tab, float x, float y, float width, float height)
    {
        using var empty = new EmptyAtlas();
        foreach (var point in Probes(x, y, width, height))
        {
            var vector = Snapshot(empty.Coordinator, tab, point, out var vectorBefore);
            Assert.NotEqual(vectorBefore, vector);

            if (HasLocalUiAtlas())
                Assert.Equal(vector, Snapshot(null, tab, point, out _));
        }
    }

    [Theory]
    [InlineData(460f, 622f, 360f, 56f)]
    [InlineData(28f, 20f, 36f, 36f)]
    public void Settings_SaveAndBackLeaveTheScreenInBothShells(float x, float y, float width, float height)
    {
        using var empty = new EmptyAtlas();
        foreach (var coordinator in new[] { empty.Coordinator, null })
        {
            foreach (var point in Probes(x, y, width, height))
            {
                var services = CreateServices(coordinator);
                Open(services, new SettingsScene(services));

                Click(services, point);
                Leave(services);

                Assert.IsNotType<SettingsScene>(services.Scenes.Current);
                services.Scenes.Shutdown();
            }
        }
    }

    // Estado observável depois de um toque: preferências, aba e sons pedidos
    private static string Snapshot(ToonAtlasPreloadCoordinator? coordinator, int tab, Vector2 point, out string before)
    {
        var services = CreateServices(coordinator);
        var scene = Open(services, new SettingsScene(services, initialTab: tab));
        Run(services, 3);
        before = State(services, scene);

        Click(services, point);
        var after = State(services, scene);
        services.Scenes.Shutdown();
        return after;
    }

    private static string State(GameServices services, SettingsScene scene)
    {
        var s = services.CurrentProfile!.Settings;
        var o = s.GraphicsOverrides;
        return $"{scene.ActiveTab} {s.LetterCase} {s.AlwaysShowSyllableColors} {s.SubtitlesEnabled} {s.VisualComfortMode} {s.SessionLength} "
            + $"{s.NarrationEnabled} {s.VoicePersona} {s.SpeechSpeed} {s.MusicEnabled} {s.GraphicsQuality} "
            + $"{s.DynamicPerformanceProtection} {o.RadianceCascades} {o.WaterReflections} {o.CastShadows} "
            + $"{o.AtmosphericEffects} {o.XpbdPhysics} {o.AmbientFauna} {services.ActivePreferredTheme} {Clicks(services)}";
    }

    // ---------------------------------------------------------------- apoio

    private static int Clicks(GameServices services) => ((CountingSfx)services.Sfx).Played;

    private static Vector2[] Probes(float x, float y, float width, float height) =>
    [
        new(x + (width / 2f), y + (height / 2f)),
        new(x + 1f, y + 1f),
        new(x + width - 1f, y + 1f),
        new(x + 1f, y + height - 1f),
        new(x + width - 1f, y + height - 1f),
    ];

    private static GameServices CreateServices(ToonAtlasPreloadCoordinator? coordinator = null)
    {
        Input.ResetHeadlessForTest();
        var rng = new Random(42);
        var services = new GameServices
        {
            App = DevAppServices.Create(rng),
            Speech = new SilentSpeechService(),
            Sfx = new CountingSfx(),
            Scenes = new SceneManager(drawFadeOverlay: static _ => { }),
            Options = LaunchOptions.Parse(["--hidden", "--dev-services", "--seed", "42"]),
            Random = rng,
            UsingDevServices = true,

            // Sem coordenador próprio vale a pasta padrão, com o atlas local quando ele existe
            AtlasPreload = coordinator
                ?? new ToonAtlasPreloadCoordinator(new ToonAtlasLibrary(ToonAtlasLibrary.DefaultDirectory), ownsLibrary: true),
        };
        var profile = services.App.Profiles.Create("Marina", "avatar_arara");
        profile.PlacementCompleted = true;
        profile.SessionsCompleted = 3;
        services.SelectProfile(profile);
        return services;
    }

    private static T Open<T>(GameServices services, T scene)
        where T : IScene
    {
        services.Scenes.Go(scene);
        return scene;
    }

    private static T Open<T>(GameServices services, Func<GameServices, T> create, out GameServices opened)
        where T : IScene
    {
        opened = services;
        return Open(services, create(services));
    }

    private static void Run(GameServices services, int frames)
    {
        for (var i = 0; i < frames; i++)
        {
            Input.SetHeadlessFrameForTest(Rest);
            services.Scenes.Update(Dt);
            services.Scenes.Draw();
        }
    }

    // A transição corre só no Update: a tela de destino não é desenhada sem janela
    private static void Leave(GameServices services)
    {
        for (var i = 0; i < 60; i++)
        {
            Input.SetHeadlessFrameForTest(Rest);
            services.Scenes.Update(Dt);
        }
    }

    private static void Click(GameServices services, Vector2 point)
    {
        Input.SetHeadlessFrameForTest(point, pressed: true, down: true);
        services.Scenes.Draw();
        Input.SetHeadlessFrameForTest(point, released: true);
        services.Scenes.Update(Dt);
    }

    private static SessionSummary Summary() => new()
    {
        StartedAt = DateTimeOffset.UnixEpoch,
        EndedAt = DateTimeOffset.UnixEpoch.AddMinutes(5),
        WorldId = 1,
        StageId = "p1_rimas",
        Exercises = 8,
        FirstTryCorrect = 7,
        Stars = 3,
        NewStickers = ["fig_tucano"],
        SkillsMastered = ["L.A"],
        LevelBefore = ReadingLevel.Silabico,
        LevelAfter = ReadingLevel.SilabicoAlfabetico,
    };

    private sealed class CountingSfx : ISoundEffects
    {
        public int Played { get; private set; }
        public float EffectsVolume { get; set; } = 0.8f;
        public float MusicVolume { get; set; } = 0.35f;
        public bool MusicEnabled { get; set; } = true;
        public WorldTheme ActiveMusicTheme { get; private set; } = WorldTheme.Praia;
        public MusicIntensityTier ActiveMusicIntensity { get; private set; } = MusicIntensityTier.Stem3Full;
        public void SetMusicTheme(WorldTheme theme) => ActiveMusicTheme = theme;
        public void SetMusicIntensity(MusicIntensityTier intensity) => ActiveMusicIntensity = intensity;
        public void Play(SfxId sfx) => Played++;
        public void Update(float dt = 1f / 60f, bool voiceActive = false) { }
        public void Dispose() { }
    }

    // Pasta de atlas vazia: o mesmo caminho de um clone sem a arte local, sem apagar nada
    private sealed class EmptyAtlas : IDisposable
    {
        private readonly string _directory = Directory.CreateTempSubdirectory("ak_noart_").FullName;

        public EmptyAtlas() =>
            Coordinator = new ToonAtlasPreloadCoordinator(new ToonAtlasLibrary(_directory), ownsLibrary: true, suggestGcOnLowEvict: false);

        public ToonAtlasPreloadCoordinator Coordinator { get; }

        public void Dispose()
        {
            Coordinator.Dispose();
            Directory.Delete(_directory, recursive: true);
        }
    }
}
