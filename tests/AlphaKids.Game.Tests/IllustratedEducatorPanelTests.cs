using System.Numerics;
using AlphaKids.Application.Abstractions;
using AlphaKids.Application.Services;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Debug;
using AlphaKids.Game.Scenes;
using AlphaKids.Game.Toon;
using AlphaKids.Infrastructure.Speech;
using Xunit;

namespace AlphaKids.Game.Tests;

/// <summary>
/// Casca ilustrada do Painel do Educador nas três abas: volta ao desenho vetorial sem a arte, mesmas ações nas duas
/// cascas e zero alocação por quadro. Os testes que precisam do atlas local voltam cedo num clone limpo. Sem janela o
/// desenho é pulado, mas toda a lógica de layout, rótulos e toque de <c>Draw()</c> roda.
/// </summary>
[Collection("HeadlessInput")]
public sealed class IllustratedEducatorPanelTests : IDisposable
{
    private const string UiAtlasFile = "Toon/atlas/ui_universal.atlas.json";
    private const string UiSlicesFile = "Toon/atlas/ui_universal.9slice.json";

    private const float Dt = 1f / 60f;
    private const int Resumo = 0;
    private const int Habilidades = 1;
    private const int Sistema = 2;
    private static readonly Vector2 Rest = new(4f, 4f);

    // Pasta temporária para dados do usuário e para o atlas vazio: nada é lido nem escrito no perfil real
    private readonly string _root = Directory.CreateTempSubdirectory("ak_edu_").FullName;
    private readonly ToonAtlasPreloadCoordinator _noArt;

    public IllustratedEducatorPanelTests()
    {
        var empty = Directory.CreateDirectory(Path.Combine(_root, "sem_arte")).FullName;
        _noArt = new ToonAtlasPreloadCoordinator(new ToonAtlasLibrary(empty), ownsLibrary: true, suggestGcOnLowEvict: false);
    }

    public void Dispose()
    {
        Input.ResetHeadlessForTest();
        _noArt.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    private static bool HasLocalUiAtlas() =>
        File.Exists(Path.Combine(ToonAtlasLibrary.DefaultDirectory, "ui_universal.atlas.json"))
        && File.Exists(Path.Combine(ToonAtlasLibrary.DefaultDirectory, IllustratedUiKit.SlicesFileName));

    // ---------------------------------------------------------------- casca

    [Theory]
    [InlineData(Resumo)]
    [InlineData(Habilidades)]
    [InlineData(Sistema)]
    public void WithoutAtlas_FallsBackToVectorDrawing(int tab)
    {
        var (services, scene) = Open(illustrated: false, tab);
        Run(services, 5);
        Assert.False(scene.IsIllustrated);
        Assert.Equal(tab, scene.ActiveTabIndex);
    }

    [PrivateArtTheory(UiAtlasFile, UiSlicesFile)]
    [InlineData(Resumo)]
    [InlineData(Habilidades)]
    [InlineData(Sistema)]
    public void WithLocalAtlas_UsesTheIllustratedShell(int tab)
    {
        var (services, scene) = Open(illustrated: true, tab);
        Run(services, 5);
        Assert.True(scene.IsIllustrated);
    }

    // ---------------------------------------------------------------- alocação

    [Theory]
    [InlineData(Resumo)]
    [InlineData(Habilidades)]
    [InlineData(Sistema)]
    public void WithoutAtlas_AllocatesNothingPerFrame(int tab) => AssertSteady(illustrated: false, tab);

    [PrivateArtTheory(UiAtlasFile, UiSlicesFile)]
    [InlineData(Resumo)]
    [InlineData(Habilidades)]
    [InlineData(Sistema)]
    public void WithAtlas_AllocatesNothingPerFrame(int tab)
    {
        AssertSteady(illustrated: true, tab);
    }

    private void AssertSteady(bool illustrated, int tab)
    {
        // Relatório cheio: dois alertas, sessões recentes e lista de habilidades com rolagem
        var (services, scene) = Open(illustrated, tab);
        Run(services, 90);
        Assert.Equal(illustrated, scene.IsIllustrated);
        AssertNoAllocation(services, 300);

        // Com o aviso de exportação e depois com a confirmação aberta
        Click(services, new Vector2(984f, 42f));
        Assert.True(scene.HasExportBanner);
        Run(services, 30);
        AssertNoAllocation(services, 120);

        Click(services, new Vector2(1173f, 42f));
        Assert.True(scene.IsConfirmingRetake);
        Run(services, 30);
        AssertNoAllocation(services, 120);
    }

    private static void AssertNoAllocation(GameServices services, int frames)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        Run(services, frames);
        Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    // ---------------------------------------------------------------- mesmas ações nas duas cascas

    // Retângulos de toque da casca vetorial: a ilustrada tem de responder igual no centro e nos quatro cantos.
    // "Abrir Pasta", "Abrir Logs" e "Verificar Atualização" ficam de fora porque saem do jogo (Explorer e rede).
    public static TheoryData<int, float, float, float, float> Controls => new()
    {
        { Sistema, 466, 17, 114, 50 },      // aba Resumo
        { Resumo, 588, 17, 138, 50 },       // aba Habilidades
        { Resumo, 734, 17, 146, 50 },       // aba Sistema & IA
        { Resumo, 894, 17, 180, 50 },       // Exportar HTML
        { Resumo, 1084, 17, 178, 50 },      // Refazer Avaliação
        { Habilidades, 188, 96, 154, 42 },  // filtro 1. Praia
        { Habilidades, 352, 96, 154, 42 },
        { Habilidades, 516, 96, 154, 42 },
        { Habilidades, 680, 96, 154, 42 },
        { Habilidades, 844, 96, 154, 42 },  // filtro 5. Folclore
        { Sistema, 44, 168, 290, 44 },      // Gemma 3 Local
        { Sistema, 346, 168, 134, 44 },     // Reverificar
    };

    [Theory]
    [MemberData(nameof(Controls))]
    public void EveryControlActsTheSameInBothShells(int tab, float x, float y, float width, float height)
    {
        foreach (var point in Probes(x, y, width, height))
        {
            var vector = Snapshot(illustrated: false, tab, point, out var vectorBefore);
            Assert.NotEqual(vectorBefore, vector);

            if (HasLocalUiAtlas())
                Assert.Equal(vector, Snapshot(illustrated: true, tab, point, out _));
        }
    }

    [Theory]
    [InlineData(Sistema, 686f, 562f, 250f, 40f, null)]                          // Golden Frame
    [InlineData(Sistema, 948f, 562f, 266f, 40f, typeof(StyleGuidePilotScene))]  // Guia de Estilo
    [InlineData(Resumo, 1096f, 684f, 160f, 28f, typeof(LegalTermsScene))]       // Termos Legais
    [InlineData(Resumo, 29f, 23f, 38f, 38f, typeof(WorldMapScene))]             // Voltar
    public void NavigationAndGoldenFrame_ActInBothShells(int tab, float x, float y, float width, float height, Type? destination)
    {
        foreach (var illustrated in Shells())
        {
            // O replay do Golden Frame é caro: basta o centro e um canto
            var points = Probes(x, y, width, height);
            foreach (var point in destination is null ? points[..2] : points)
            {
                var (services, scene) = Open(illustrated, tab);
                Run(services, 3);

                Click(services, point);

                if (destination is null)
                {
                    Assert.StartsWith("Golden Frame verificado", scene.SystemNotice, StringComparison.Ordinal);
                }
                else
                {
                    Leave(services);
                    Assert.IsType(destination, services.Scenes.Current);
                }

                services.Scenes.Shutdown();
            }
        }
    }

    [Fact]
    public void Speaker_KeepsItsTouchAreaInBothShells()
    {
        foreach (var illustrated in Shells())
        {
            foreach (var offset in new[] { Vector2.Zero, new(19f, 0f), new(-19f, 0f), new(0f, 19f), new(0f, -19f) })
            {
                var (services, _) = Open(illustrated, Resumo);
                Run(services, 3);
                var clicks = Clicks(services);

                Click(services, new Vector2(1210f, 332f) + offset);

                Assert.Equal(clicks + 1, Clicks(services));
                services.Scenes.Shutdown();
            }
        }
    }

    [Fact]
    public void ExportBanner_ClosesInBothShells()
    {
        foreach (var illustrated in Shells())
        {
            foreach (var point in Probes(1198f, 100f, 44f, 40f))
            {
                var (services, scene) = Open(illustrated, Resumo);
                Run(services, 3);
                Click(services, new Vector2(984f, 42f));
                Assert.True(scene.HasExportBanner);

                Click(services, point);

                Assert.False(scene.HasExportBanner);
                services.Scenes.Shutdown();
            }
        }
    }

    [Fact]
    public void RetakeConfirmation_BlocksTheScreenAndAnswersInBothShells()
    {
        foreach (var illustrated in Shells())
        {
            var (services, scene) = Open(illustrated, Resumo);
            Run(services, 3);
            Click(services, new Vector2(1173f, 42f));

            // Com a confirmação aberta as abas e o rodapé não respondem
            Click(services, new Vector2(657f, 42f));
            Assert.Equal(Resumo, scene.ActiveTabIndex);
            Click(services, new Vector2(1176f, 698f));
            Assert.True(scene.IsConfirmingRetake);

            foreach (var point in Probes(380f, 412f, 236f, 64f))
            {
                Click(services, point);
                Assert.False(scene.IsConfirmingRetake);
                Click(services, new Vector2(1173f, 42f));
                Assert.True(scene.IsConfirmingRetake);
            }

            Click(services, new Vector2(782f, 444f));
            Leave(services);
            Assert.IsType<PlacementScene>(services.Scenes.Current);
            services.Scenes.Shutdown();
        }
    }

    [Fact]
    public void SkillList_ScrollButtonsWorkInBothShells()
    {
        foreach (var illustrated in Shells())
        {
            var (services, scene) = Open(illustrated, Habilidades);
            Run(services, 3);
            Assert.Equal(0f, scene.SkillScroll);

            // Retângulos vetoriais dos dois botões (o de descer até o topo do "Termos Legais"): a casca ilustrada,
            // que desenha a lista mais curta, tem de responder nos mesmos pontos
            foreach (var down in Probes(1210f, 644f, 36f, 37f))
            {
                Click(services, down);
                Assert.Equal(180f, scene.SkillScroll);

                Click(services, new Vector2(1228f, 220f));
                Assert.Equal(0f, scene.SkillScroll);
            }
            services.Scenes.Shutdown();
        }
    }

    // Estado observável depois de um toque
    private string Snapshot(bool illustrated, int tab, Vector2 point, out string before)
    {
        var (services, scene) = Open(illustrated, tab);
        Run(services, 3);
        before = State(services, scene);

        Click(services, point);
        var after = State(services, scene);
        services.Scenes.Shutdown();
        return after;
    }

    private static string State(GameServices services, EducatorPanelScene scene) =>
        $"{scene.ActiveTabIndex} {scene.WorldFilter} {scene.IsConfirmingRetake} {scene.HasExportBanner} "
        + $"{scene.SystemNotice} {services.CurrentProfile!.Settings.LocalGenerativeAiEnabled} {Clicks(services)}";

    // ---------------------------------------------------------------- apoio

    private static bool[] Shells() => HasLocalUiAtlas() ? [false, true] : [false];

    private static int Clicks(GameServices services) => ((CountingSfx)services.Sfx).Played;

    private static Vector2[] Probes(float x, float y, float width, float height) =>
    [
        new(x + (width / 2f), y + (height / 2f)),
        new(x + 1f, y + 1f),
        new(x + width - 1f, y + 1f),
        new(x + 1f, y + height - 1f),
        new(x + width - 1f, y + height - 1f),
    ];

    private (GameServices Services, EducatorPanelScene Scene) Open(bool illustrated, int tab)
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
            UserDataRoot = _root,

            // Sem arte: pasta vazia (o mesmo caminho de um clone limpo); com arte: a pasta padrão do jogo
            AtlasPreload = illustrated
                ? new ToonAtlasPreloadCoordinator(new ToonAtlasLibrary(ToonAtlasLibrary.DefaultDirectory), ownsLibrary: true)
                : _noArt,
        };

        var profile = SeedProfile(services);
        var reports = new EducatorReportService(new NowhereExporter(_root), new SystemClock());
        var scene = new EducatorPanelScene(
            services,
            startOnSystemTab: tab == Sistema,
            startOnSkillsTab: tab == Habilidades,
            reports: reports);
        services.Scenes.Go(scene);
        Assert.NotEmpty(reports.Build(profile).ErrorPatterns);
        return (services, scene);
    }

    private static ChildProfile SeedProfile(GameServices services)
    {
        var profile = services.App.Profiles.Create("Marina", "avatar_arara");
        profile.PlacementCompleted = true;
        profile.PlacementLevel = ReadingLevel.Silabico;
        profile.Level = ReadingLevel.SilabicoAlfabetico;
        profile.SessionsCompleted = 3;
        for (var i = 0; i < 8; i++)
        {
            profile.RecentAnswers.Add(new AnswerRecord
            {
                At = DateTimeOffset.UnixEpoch,
                SkillId = i % 2 == 0 ? "D.ESPELHADAS" : "L.E",
                ExerciseType = i % 2 == 0 ? "MirrorLetters" : "LetterSound",
                Expected = i % 2 == 0 ? "B" : "E",
                Wrong = [i % 2 == 0 ? "D" : "I"],
                Seconds = 10,
            });
        }

        profile.History.Add(new SessionSummary
        {
            StartedAt = DateTimeOffset.UnixEpoch,
            EndedAt = DateTimeOffset.UnixEpoch.AddMinutes(8),
            WorldId = 1,
            Exercises = 8,
            FirstTryCorrect = 6,
            Stars = 2,
        });

        foreach (var skill in WorldCatalog.Get(1).Skills)
            profile.Skills[skill.Value] = new SkillState { SkillId = skill.Value, PKnown = 0.6, Attempts = 4, FirstTryCorrect = 2 };

        services.SelectProfile(profile);
        return profile;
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

    // Mesma ordem do jogo (atualizar, depois desenhar) no quadro do toque e no quadro em que o dedo sai
    private static void Click(GameServices services, Vector2 point)
    {
        Input.SetHeadlessFrameForTest(point, pressed: true, down: true);
        services.Scenes.Update(Dt);
        services.Scenes.Draw();
        Input.SetHeadlessFrameForTest(point, released: true);
        services.Scenes.Update(Dt);
        services.Scenes.Draw();
    }

    // Devolve um caminho que não existe: nada é gravado e nada pode ser aberto
    private sealed class NowhereExporter(string root) : IReportExporter
    {
        private readonly string _path = Path.Combine(root, "relatorio_inexistente.html");

        public string Export(EducatorReport report) => _path;
    }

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
}
