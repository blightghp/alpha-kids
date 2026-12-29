using System.Numerics;
using AlphaKids.Domain.Common;
using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Legal;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Art;
using AlphaKids.Game.Core;
using AlphaKids.Game.Debug;
using AlphaKids.Game.MiniGames;
using AlphaKids.Game.MiniGames.Pomar;
using AlphaKids.Game.MiniGames.PonteSilabas;
using AlphaKids.Game.MiniGames.Rimas;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Scenes;
using AlphaKids.Game.Toon;
using Raylib_cs;

namespace AlphaKids.Game.Tests;

/// <summary>
/// Bateria de validação da etapa <c>v0.4.0-alpha.5</c>:
/// <list type="bullet">
///   <item>Miniatura real da figurinha conquistada em <c>ResultScene</c> (residência sob demanda e descarga em <c>Exit</c>);</item>
///   <item>Atlas compacto <c>lexicon_icons</c> (30 palavras + 6 categorias) integrado em <c>IconLibrary</c> e nos 42 cartões de <c>LoadingTransitionScene</c>;</item>
///   <item>Fechamento 100% pintado dos 3 minijogos residuais (<c>mg_polish</c>: <c>Rimas</c>, <c>Pomar</c>, <c>PonteSilabas</c>);</item>
///   <item>Ancoragem segura sem colisão do <c>SubtitleOverlayRenderer</c> nas 16 cenas do cliente (0 px² de interseção e 0 B/quadro GC);</item>
///   <item>Virada padrão Toon 2D (<c>TA-05 / TA-08 / TA-23</c>), <c>IrisTransition</c> com Conforto Visual e benchmark <c>TA-06</c> nos 4 perfis.</item>
/// </list>
/// </summary>
[Collection("HeadlessInput")]
public sealed class StageAlpha5LexiconSubtitlesToonDefaultTests : IDisposable
{
    private const string UiAtlas = "Toon/atlas/ui_universal.atlas.json";
    private const string UiSlices = "Toon/atlas/ui_universal.9slice.json";
    private const string LexiconAtlas = "Toon/atlas/lexicon_icons.atlas.json";
    private const string PolishAtlas = "Toon/atlas/mg_polish.atlas.json";
    private const string AlbumP1Atlas = "Toon/atlas/album_stickers_p1.atlas.json";
    private const string AlbumP3Atlas = "Toon/atlas/album_stickers_p3.atlas.json";
    private const string Mg02Atlas = "Toon/atlas/mg_02.atlas.json";
    private const string Mg04Atlas = "Toon/atlas/mg_04.atlas.json";
    private const string Mg11Atlas = "Toon/atlas/mg_11.atlas.json";

    public void Dispose()
    {
        IconLibrary.ActiveLexicon = null;
        Input.ResetHeadlessForTest();
    }

    // ──────────────────────── 1. ResultScene: Miniatura real sob demanda + liberação em Exit ────────────────────────

    [PrivateArtFact(UiAtlas, UiSlices, AlbumP1Atlas, AlbumP3Atlas)]
    public void ResultScene_LoadsOnlyAwardedStickerSpread_ReleasesOnExit_AndAllocatesZeroBytes()
    {
        var services = CreateServicesWithProfile(seed: 501);
        // Testa uma figurinha regional do spread 3 (Nº 25, album_stickers_p3)
        var awardedKey = StickerCatalog.All[24].Key;
        var summary = new SessionSummary
        {
            StartedAt = DateTimeOffset.UnixEpoch,
            EndedAt = DateTimeOffset.UnixEpoch.AddMinutes(5),
            WorldId = 2,
            StageId = "w2_s1",
            Exercises = 6,
            FirstTryCorrect = 6,
            Stars = 3,
            SkillsMastered = ["S.BA"],
            NewStickers = [awardedKey],
            LevelBefore = ReadingLevel.Silabico,
            LevelAfter = ReadingLevel.Silabico,
        };

        using var scene = new ResultScene(services, summary, illustratedArt: true);
        scene.Enter();
        scene.Update(1f / 60f);

        Assert.True(scene.IsIllustrated);
        Assert.True(scene.HasIllustratedRewardSticker);
        Assert.Equal("album_stickers_p3", scene.ResidentRewardStickerContext);
        Assert.True(services.ToonAtlases.TryGetAtlas("album_stickers_p3", out _));
        Assert.False(services.ToonAtlases.TryGetAtlas("album_stickers_p1", out _));

        // Regime estacionário: 0 B/quadro
        for (var i = 0; i < 15; i++)
        {
            Input.SetHeadlessFrameForTest(new Vector2(-100f, -100f));
            scene.Update(1f / 60f);
            scene.Draw();
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 30; i++)
        {
            Input.SetHeadlessFrameForTest(new Vector2(-100f, -100f));
            scene.Update(1f / 60f);
            scene.Draw();
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, allocated);

        scene.Exit();
        Assert.False(services.ToonAtlases.TryGetAtlas("album_stickers_p3", out _));
    }

    [Fact]
    public void ResultScene_VectorFallback_WorksCleanlyWithoutPrivateArt()
    {
        var services = CreateServicesWithProfile(seed: 502);
        var summary = new SessionSummary
        {
            StartedAt = DateTimeOffset.UnixEpoch,
            EndedAt = DateTimeOffset.UnixEpoch.AddMinutes(4),
            WorldId = 1,
            StageId = "w1_s1",
            Exercises = 4,
            FirstTryCorrect = 4,
            Stars = 3,
            SkillsMastered = [],
            NewStickers = [StickerCatalog.All[0].Key],
            LevelBefore = ReadingLevel.PreSilabico,
            LevelAfter = ReadingLevel.Silabico,
        };

        using var scene = new ResultScene(services, summary, illustratedArt: false);
        scene.Enter();
        for (var i = 0; i < 10; i++)
        {
            scene.Update(1f / 60f);
            scene.Draw();
        }
        Assert.False(scene.IsIllustrated);
        Assert.False(scene.HasIllustratedRewardSticker);
        scene.Exit();
    }

    // ──────────────────────── 2. LexiconIconAtlas + 42 Cartões de LoadingTransitionScene ────────────────────────

    [PrivateArtFact(LexiconAtlas, UiAtlas, UiSlices)]
    public void LexiconIconAtlas_Covers52WordsAndAll6Categories_AndAll42LoadingInsightsHavePaintedArt()
    {
        var services = CreateServicesWithProfile(seed: 503);
        services.LexiconIcons.Prepare(services.QualityManager.ActiveProfile);
        Assert.True(services.LexiconIcons.IsAvailable);
        Assert.Equal(52, LexiconIconAtlas.CatalogedWordCount);

        string[] sampleWords = ["abacaxi", "abelha", "arara", "banana", "bola", "boneca", "boto", "caju", "carro", "casa", "chave", "chuva", "coco", "dado", "elefante", "faca", "foca", "hipopotamo", "jacare", "leite", "milho", "ninho", "ovo", "pipoca", "prato", "queijo", "rato", "sapo", "suco", "trem", "uva", "vaca", "xicara", "zebra"];
        foreach (var w in sampleWords)
            Assert.True(services.LexiconIcons.HasWord(w), $"Palavra ausente em lexicon_icons: {w}");

        // Chave desconhecida fora do vocabulário retorna false sem exceção (fallback vetorial seguro)
        Assert.False(services.LexiconIcons.HasWord("dinossauro_inexistente"));

        foreach (InsightCategory cat in Enum.GetValues<InsightCategory>())
            Assert.True(services.LexiconIcons.HasCategory(cat), $"Categoria ausente em lexicon_icons: {cat}");

        // Todos os 42 cartões neuroeducativos resolvem para arte pintada (palavra ou medalhão da categoria)
        Assert.Equal(42, NeuroLiteracyInsights.All.Count);
        foreach (var insight in NeuroLiteracyInsights.All)
        {
            Assert.True(
                services.LexiconIcons.HasWord(insight.IconKey) || services.LexiconIcons.HasCategory(insight.Category),
                $"Cartão '{insight.Id}' ficou sem arte pintada em lexicon_icons.");
        }

        // LoadingTransitionScene: ilustrado + 0 B/quadro GC
        var loading = new LoadingTransitionScene(services, () => new SplashScene(services), allowAutoAdvance: false, illustratedArt: true);
        loading.Enter();
        loading.Update(1f / 60f);
        Assert.True(loading.IsIllustrated);
        Assert.True(loading.HasIllustratedInsightIcon);

        for (var i = 0; i < 10; i++)
        {
            Input.SetHeadlessFrameForTest(new Vector2(-100f, -100f));
            loading.Update(1f / 60f);
            loading.Draw();
        }
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 30; i++)
        {
            Input.SetHeadlessFrameForTest(new Vector2(-100f, -100f));
            loading.Update(1f / 60f);
            loading.Draw();
        }
        Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
        loading.Exit();
        // Verifica descarga determinística de lexicon_icons ao sair de LoadingTransitionScene
        Assert.False(services.ToonAtlases.TryGetAtlas(LexiconIconAtlas.ContextName, out _));
        Assert.Null(IconLibrary.ActiveLexicon);
    }

    // ──────────────────────── 3. Fechamento 100% Pintado dos 3 Minijogos (mg_polish) ────────────────────────

    [PrivateArtFact(PolishAtlas, Mg02Atlas, Mg04Atlas, Mg11Atlas)]
    public void ThreePolishedMinigames_LoadMgPolishPaintedPieces_AndReleaseCleanly()
    {
        var services = CreateServicesWithProfile(seed: 504);

        // 1) RimasMiniGame (mg_04) — lagoa pintada + tronco + mourões (residência independente + descarga)
        var rimas = new RimasMiniGame();
        var exRhyme = new Exercise
        {
            Type = ExerciseType.Rhyme,
            Skill = new SkillId("S.ATO"),
            Focus = "GATO",
            Instruction = "Qual palavra rima com GATO?",
            PromptText = "GATO",
            PromptSpeech = "gato",
            PromptSyllables = ["GA", "TO"],
            ImageKey = "gato",
            Options = [new("o1", "PATO", true, "pato", "pato"), new("o2", "BOLA", false, "bola", "bola")],
            TargetSequence = ["PATO"],
            Difficulty = 1,
        };
        rimas.Start(exRhyme, new MiniGameContext(services, WorldTheme.Floresta));
        rimas.Update(1f / 60f);
        Assert.True(services.ToonAtlases.TryGetAtlas(MiniGameStageArt.PolishContext, out var pol4));
        Assert.True(pol4.TryGetRegion("mg_04_pond_basin", out _));
        Assert.True(pol4.TryGetRegion("mg_04_scenery_log", out _));
        Assert.True(pol4.TryGetRegion("mg_04_scenery_rope_posts", out _));
        MiniGameStageArt.Release(services.ToonAtlases);
        Assert.False(services.ToonAtlases.TryGetAtlas(MiniGameStageArt.PolishContext, out _));
        Assert.False(services.ToonAtlases.TryGetAtlas(LexiconIconAtlas.ContextName, out _));

        // 2) PomarMiniGame (mg_02) — recarrega mg_polish de forma independente + copa e tronco pintados
        var pomar = new PomarMiniGame();
        var exPomar = new Exercise
        {
            Type = ExerciseType.SyllableHunt,
            Skill = new SkillId("S.CA"),
            Focus = "CA",
            Instruction = "Toque na fruta com CA!",
            PromptText = "CA",
            PromptSpeech = "ca",
            PromptSyllables = ["CA"],
            Options = [new("o1", "CA", true), new("o2", "BO", false)],
            TargetSequence = ["CA"],
            Difficulty = 1,
        };
        pomar.Start(exPomar, new MiniGameContext(services, WorldTheme.Floresta));
        pomar.Update(1f / 60f);
        Assert.True(services.ToonAtlases.TryGetAtlas(MiniGameStageArt.PolishContext, out var pol2));
        Assert.True(pol2.TryGetRegion("mg_02_tree_canopy", out _));
        Assert.True(pol2.TryGetRegion("mg_02_tree_trunk", out _));
        MiniGameStageArt.Release(services.ToonAtlases);
        Assert.False(services.ToonAtlases.TryGetAtlas(MiniGameStageArt.PolishContext, out _));

        // 3) PonteSilabasMiniGame (mg_11) — recarrega mg_polish de forma independente + sapinho e cordas
        var ponte = new PonteSilabasMiniGame();
        var exPonte = new Exercise
        {
            Type = ExerciseType.SyllableCloze,
            Skill = new SkillId("S.NA"),
            Focus = "BANANA",
            Instruction = "Complete a ponte!",
            PromptText = "BA ___ NA",
            PromptSpeech = "banana",
            PromptSyllables = ["BA", "NA", "NA"],
            ImageKey = "banana",
            Options = [new("o1", "NA", true), new("o2", "MA", false)],
            TargetSequence = ["NA", "1"],
            Difficulty = 1,
        };
        ponte.Start(exPonte, new MiniGameContext(services, WorldTheme.Rio));
        ponte.Update(1f / 60f);
        Assert.True(services.ToonAtlases.TryGetAtlas(MiniGameStageArt.PolishContext, out var pol11));
        Assert.True(pol11.TryGetRegion("mg_11_frog_idle", out _));
        Assert.True(pol11.TryGetRegion("mg_11_frog_jump", out _));
        Assert.True(pol11.TryGetRegion("mg_11_rope_hanger", out _));

        MiniGameStageArt.Release(services.ToonAtlases);
        Assert.False(services.ToonAtlases.TryGetAtlas(MiniGameStageArt.PolishContext, out _));
        Assert.False(services.ToonAtlases.TryGetAtlas(LexiconIconAtlas.ContextName, out _));
    }

    // ──────────────────────── 4. Zero Sobreposição de Legendas nas 16 Cenas (+ Multi-estado) + 0 B/quadro ────────────────────────

    [Fact]
    public void SubtitleOverlay_NeverCollidesWithHeadersZoneAOrButtonsAcrossAll16Scenes_AndAllocatesZeroBytes()
    {
        var services = CreateServicesWithProfile(seed: 505);
        var profile = services.CurrentProfile!;
        var summary = new SessionSummary
        {
            StartedAt = DateTimeOffset.UnixEpoch,
            EndedAt = DateTimeOffset.UnixEpoch.AddMinutes(4),
            WorldId = 1,
            StageId = "w1_s1",
            Exercises = 4,
            FirstTryCorrect = 4,
            Stars = 3,
            SkillsMastered = [],
            NewStickers = [StickerCatalog.All[0].Key],
            LevelBefore = ReadingLevel.PreSilabico,
            LevelAfter = ReadingLevel.Silabico,
        };

        var populatedProfiles = new ProfileSelectScene(services, illustratedArt: false);
        populatedProfiles.Enter();

        var triagePlan = services.App.Onboarding.EvaluateTriage(
            new Dictionary<string, string>
            {
                ["q_stage"] = "stage_1",
                ["q_mirror"] = "mirror_high",
                ["q_phonology"] = "phono_mid_risk",
                ["q_visual"] = "vis_bastao_cor",
                ["q_attention"] = "att_short",
                ["q_theme"] = "theme_floresta",
                ["q_goal"] = "goal_dyslexia",
            },
            childAgeYears: 7);

        // Audita as 16 cenas do cliente (+ estados secundários) com as coordenadas REAIS de cabeçalho/Zona A/CTAs
        (string Name, IScene Scene, Rectangle[] ForbiddenZones)[] cases =
        [
            ("SplashScene", new SplashScene(services), [new(304f, 88f, 672f, 276f), new(304f, 356f, 672f, 196f), new(12f, 12f, 1256f, 64f)]),
            ("WelcomeOnboardingScene (Step1)", new WelcomeOnboardingScene(services, illustratedArt: false), [new(90f, 304f, 1100f, 306f), new(460f, 700f, 360f, 20f)]),
            ("WelcomeOnboardingScene (Step2)", new WelcomeOnboardingScene(services, AccessRole.Professor, illustratedArt: false), [new(0f, 0f, 1280f, 98f), new(46f, 118f, 1188f, 494f), new(854f, 620f, 380f, 62f)]),
            ("LegalTermsScene (Normal)", new LegalTermsScene(services, illustratedArt: false), [new(84f, 22f, 1112f, 568f), new(118f, 616f, 224f, 52f), new(832f, 610f, 330f, 58f)]),
            ("LegalTermsScene (ReadOnly)", new LegalTermsScene(services, readOnlyMode: true, illustratedArt: false), [new(84f, 22f, 1112f, 568f), new(122f, 616f, 460f, 36f), new(968f, 610f, 194f, 54f)]),
            ("ProfileSelectScene (Populated)", populatedProfiles, [new(0f, 0f, 1280f, 92f), new(120f, 142f, 1040f, 390f), new(450f, 564f, 380f, 78f)]),
            ("CreateProfileScene", new CreateProfileScene(services, illustratedArt: false), [new(0f, 0f, 1280f, 84f), new(46f, 114f, 1188f, 480f), new(425f, 616f, 430f, 80f)]),
            ("IntakeTriageScene (Questions)", new IntakeTriageScene(services, profile, AccessRole.Responsavel, illustratedArt: false), [new(24f, 10f, 1232f, 70f), new(94f, 92f, 1092f, 118f), new(134f, 216f, 1012f, 404f)]),
            ("IntakeTriageScene (Plan)", new IntakeTriageScene(services, profile, AccessRole.Responsavel, triagePlan, illustratedArt: false), [new(164f, 24f, 558f, 72f), new(1166f, 35f, 50f, 50f), new(46f, 118f, 1188f, 490f)]),
            ("LoadingTransitionScene", new LoadingTransitionScene(services, () => new SplashScene(services), allowAutoAdvance: false, illustratedArt: false), [new(286f, 16f, 708f, 68f), new(118f, 100f, 1044f, 388f), new(410f, 622f, 460f, 56f)]),
            ("PlacementScene", new PlacementScene(services, illustratedArt: false), [new(150f, 96f, 980f, 500f)]),
            ("WorldMapScene", new WorldMapScene(services), [new(12f, 10f, 1256f, 68f), new(328f, 139f, 224f, 85f), new(70f, 556f, 1140f, 148f)]),
            ("IslandMapScene", new IslandMapScene(services, 2), [new(12f, 10f, 1256f, 72f), new(64f, 96f, 1152f, 466f), new(110f, 594f, 382f, 92f), new(902f, 598f, 266f, 82f)]),
            ("StickerAlbumScene (Vector)", new StickerAlbumScene(services, illustratedArt: false), [new(18f, 10f, 1244f, 62f), new(58f, 142f, 1164f, 496f), new(240f, 646f, 800f, 58f)]),
            ("SessionScene", new SessionScene(services, 1, "w1_s1"), [new(90f, 70f, 1100f, 108f), new(210f, 188f, 860f, 412f)]),
            ("ResultScene", new ResultScene(services, summary, illustratedArt: false), [new(35f, 16f, 560f, 76f), new(608f, 108f, 640f, 492f), new(150f, 616f, 980f, 76f)]),
            ("SettingsScene", new SettingsScene(services, illustratedArt: false), [new(80f, 110f, 1120f, 490f), new(470f, 616f, 340f, 72f)]),
            ("EducatorPanelScene", new EducatorPanelScene(services, illustratedArt: false), [new(0f, 0f, 1280f, 84f), new(24f, 96f, 1232f, 578f), new(530f, 694f, 220f, 26f), new(1092f, 681f, 168f, 34f)]),
            ("ParentalGateOverlay", new ParentalGateOverlay(services, () => { }), [new(350f, 137f, 580f, 446f)]),
        ];

        // Também valida o estado vazio de ProfileSelectScene (sem colidir com o cartão de boas-vindas 190..1090 x 145..605)
        var emptyProfilePill = SubtitleOverlayRenderer.ComputeSafePillRect(
            SubtitleDockMode.BottomCenter,
            new ProfileSelectScene(services, illustratedArt: false).SubtitleSafeArea,
            hasMinigameBanner: false,
            pillW: 680f,
            pillH: 66f);
        Assert.False(Intersects(emptyProfilePill, new Rectangle(190f, 145f, 900f, 460f)));

        Assert.Equal(19, cases.Length);
        var overlay = new SubtitleOverlayRenderer();

        // Testa TANTO pílula média (420x56) QUANTO pior caso Toon 2 linhas cheia (680x66) em TODAS as 16 cenas!
        (float W, float H)[] pillSizes = [(420f, 56f), (680f, 66f)];
        foreach (var (name, scene, forbidden) in cases)
        {
            var sc = scene as Scene;
            var dock = sc?.SubtitleDock ?? SubtitleDockMode.BottomCenter;
            var safe = scene.SubtitleSafeArea;
            foreach (var (pw, ph) in pillSizes)
            {
                var pill = SubtitleOverlayRenderer.ComputeSafePillRect(dock, safe, hasMinigameBanner: false, pillW: pw, pillH: ph);

                // 1. Dentro da tela virtual 1280x720
                Assert.True(pill.X >= 0f && pill.Y >= 0f && pill.X + pill.Width <= 1280f && pill.Y + pill.Height <= 720f,
                    $"[{name}] Legenda ({pw}x{ph}) saiu da tela virtual: {pill}");

                // 2. Zero interseção com títulos, Zona A ou botões
                foreach (var zone in forbidden)
                {
                    Assert.False(Intersects(pill, zone),
                        $"[{name}] Legenda {pill} ({pw}x{ph}) colidiu com área protegida {zone}!");
                }
            }

            if (scene is IDisposable d)
                d.Dispose();
        }

        // Regime estacionário do SubtitleOverlayRenderer: 0 B/quadro
        services.Speech.Speak("Olá! Vamos começar nossa leitura com tranquilidade e alegria.");
        for (var i = 0; i < 10; i++)
            overlay.UpdateAndDraw(services, 1f / 60f);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 60; i++)
            overlay.UpdateAndDraw(services, 1f / 60f);
        Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    // ──────────────────────── 5. TA-05 / TA-08 / TA-23 / TA-06 (Virada Toon Padrão, Ilha 6 Bloqueada & Benchmark 4 Perfis) ────────────────────────

    [Fact]
    public void ToonDefault_Island6LockedByDefault_IrisComfort_PaperAndVignetteGuards_AndFourProfileBenchmark_AllComply()
    {
        // TA-23 → TA-24: Toon é o único caminho padrão; --classic é aposentada (ignorada silenciosamente)
        var defaultOpts = LaunchOptions.Parse([]);
        Assert.True(defaultOpts.ToonPreview);
        Assert.False(defaultOpts.DevServices);
        Assert.True(LaunchOptions.Parse(["--classic"]).ToonPreview);

        // Garante que a Ilha 6 NÃO destrava por padrão só porque ToonPreview agora é true
        var prodServices = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 506, toonPreview: true);
        var defaultSplashServices = new GameServices
        {
            App = prodServices.App,
            AudioManifest = prodServices.AudioManifest,
            Speech = prodServices.Speech,
            Sfx = prodServices.Sfx,
            Scenes = prodServices.Scenes,
            Options = defaultOpts,
            Random = prodServices.Random,
            Hardware = prodServices.Hardware,
            GenerativeAi = prodServices.GenerativeAi,
            RegistryStore = prodServices.RegistryStore,
            DevicePreferences = prodServices.DevicePreferences,
            DeviceSettings = prodServices.DeviceSettings,
            UpdateChecker = prodServices.UpdateChecker,
            UserDataRoot = prodServices.UserDataRoot,
            UsingDevServices = false,
            AtlasPreload = prodServices.AtlasPreload,
        };
        var freshSplash = new SplashScene(defaultSplashServices);
        freshSplash.Enter();
        Assert.False(freshSplash.IsIsland6Unlocked);
        freshSplash.Exit();

        // TA-08: IrisTransition em modo normal, Conforto Visual e proteção contra NaN
        IrisTransition.Draw(0.5f, IrisTransition.DefaultCenter, visualComfortMode: false);
        IrisTransition.Draw(0.5f, IrisTransition.DefaultCenter, visualComfortMode: true);
        IrisTransition.Draw(0.5f, new Vector2(float.NaN, 360f), visualComfortMode: false);
        IrisTransition.DrawOverlayComfortAware(0.5f);

        // TA-05: papel (Médio+, degrade < 2, !Conforto) vs vinheta (Alto+, PostProcessingEnabled, degrade == 0, !Conforto)
        var low = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.Low);
        var med = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.Medium);
        var high = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        var highDegraded = high with { DynamicDegradeStep = 1 };
        var medComfort = GraphicsQualityProfiles.ApplyComfortMode(med);
        var highComfort = GraphicsQualityProfiles.ApplyComfortMode(high);

        Assert.False(MiniGameStageArt.ShouldDrawStagePaper(low));
        Assert.False(MiniGameStageArt.ShouldDrawStageVignette(low));
        Assert.True(MiniGameStageArt.ShouldDrawStagePaper(med));
        Assert.False(MiniGameStageArt.ShouldDrawStageVignette(med));
        Assert.True(MiniGameStageArt.ShouldDrawStagePaper(high));
        Assert.True(MiniGameStageArt.ShouldDrawStageVignette(high));
        Assert.True(MiniGameStageArt.ShouldDrawStagePaper(highDegraded));
        Assert.False(MiniGameStageArt.ShouldDrawStageVignette(highDegraded));
        Assert.False(MiniGameStageArt.ShouldDrawStagePaper(medComfort));
        Assert.False(MiniGameStageArt.ShouldDrawStageVignette(medComfort));
        Assert.False(MiniGameStageArt.ShouldDrawStagePaper(highComfort));
        Assert.False(MiniGameStageArt.ShouldDrawStageVignette(highComfort));

        // CWE-59 / ADS guard em LaunchOptions.TryValidateSafeOutputPath
        Assert.False(LaunchOptions.TryValidateSafeOutputPath(@"C:\temp\out.json:ads", ".json", out _));
        Assert.False(LaunchOptions.TryValidateSafeOutputPath(@"CON.test.json", ".json", out _));

        // TA-06: benchmark determinístico nos 4 perfis (Baixo, Médio, Alto, Muito Alto)
        var report = BenchmarkAuditRunner.RunBudgetAudit();
        Assert.Equal(4, report.Profiles.Count);
        Assert.True(report.AllProfilesCompliant);
        Assert.All(report.Profiles, p =>
        {
            Assert.True(p.ZoneAIsolated);
            Assert.True(p.IsFullyBudgetCompliant);
        });
    }

    private static bool Intersects(Rectangle a, Rectangle b) =>
        a.X < (b.X + b.Width) && (a.X + a.Width) > b.X
        && a.Y < (b.Y + b.Height) && (a.Y + a.Height) > b.Y;

    private static GameServices CreateServicesWithProfile(int seed)
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: seed, toonPreview: true);
        var profile = StageP06SwiftHandScenesAndMinigamesTests.SeedRichProfile(services);
        services.SelectProfile(profile);
        return services;
    }
}
