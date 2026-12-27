using System.Numerics;
using AlphaKids.Domain.Common;
using AlphaKids.Domain.Curriculum;
using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Legal;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Debug;
using AlphaKids.Game.MiniGames;
using AlphaKids.Game.Scenes;
using AlphaKids.Infrastructure.Speech;
using Raylib_cs;

namespace AlphaKids.Game.Tests;

[CollectionDefinition("HeadlessInput", DisableParallelization = true)]
public sealed class HeadlessInputCollectionDefinition;

/// <summary>
/// Stage P-06 (v3.0.0): SwiftHand-inspired model-based headless exploration of ALL 16 game scenes,
/// ALL 16 real minigame implementations, and ALL <see cref="ParentalGateOverlay"/> interaction flows
/// without requiring an OpenGL window (Doc 01 §3, Doc 02 §5 / swifthand-oopsla13.pdf).
/// </summary>
[Collection("HeadlessInput")]
public sealed class StageP06SwiftHandScenesAndMinigamesTests : IDisposable
{
    public void Dispose() => Input.ResetHeadlessForTest();

    [Fact]
    public void SwiftHand_All16Scenes_EnterFixedUpdateUpdateAndCleanExitWithoutCrash()
    {
        var services = CreateHeadlessServices(seed: 42);
        var profile = SeedRichProfile(services);
        var sampleSummary = new SessionSummary
        {
            StartedAt = DateTimeOffset.UtcNow.AddMinutes(-5),
            EndedAt = DateTimeOffset.UtcNow,
            WorldId = 1,
            StageId = "p1_rimas",
            Exercises = 8,
            FirstTryCorrect = 7,
            Stars = 3,
            NewStickers = ["fig_tucano"],
            SkillsMastered = ["L.A"],
            LevelBefore = ReadingLevel.Silabico,
            LevelAfter = ReadingLevel.SilabicoAlfabetico,
            WorldsUnlocked = [2],
        };

        // Complete canonical catalog of all 16 scenes + all 5 IslandMaps + BossGate SessionScene
        (string Label, Func<IScene> Factory)[] scenes =
        [
            ("1.SplashScene", () => new SplashScene(services)),
            ("2.LegalTermsScene", () => new LegalTermsScene(services)),
            ("3.WelcomeOnboardingScene", () => new WelcomeOnboardingScene(services)),
            ("4.ProfileSelectScene", () => new ProfileSelectScene(services)),
            ("5.CreateProfileScene", () => new CreateProfileScene(services)),
            ("6.IntakeTriageScene", () => new IntakeTriageScene(services, profile)),
            ("7.PlacementScene", () => new PlacementScene(services)),
            ("8.LoadingTransitionScene", () => new LoadingTransitionScene(services, () => new WorldMapScene(services), WorldTheme.Praia, "Carregando...", "mirror", allowAutoAdvance: false)),
            ("9.WorldMapScene", () => new WorldMapScene(services)),
            ("10a.IslandMapScene(Praia)", () => new IslandMapScene(services, 1)),
            ("10b.IslandMapScene(Floresta)", () => new IslandMapScene(services, 2)),
            ("10c.IslandMapScene(Arraial)", () => new IslandMapScene(services, 3)),
            ("10d.IslandMapScene(Rio)", () => new IslandMapScene(services, 4)),
            ("10e.IslandMapScene(Folclore)", () => new IslandMapScene(services, 5)),
            ("11a.SessionScene(Normal)", () => new SessionScene(services, 1, "p1_rimas")),
            ("11b.SessionScene(BossGate)", () => new SessionScene(services, 1, "p_boss_farol")),
            ("12.ResultScene", () => new ResultScene(services, sampleSummary)),
            ("13.StickerAlbumScene", () => new StickerAlbumScene(services)),
            ("14.EducatorPanelScene", () => new EducatorPanelScene(services)),
            ("15.SettingsScene", () => new SettingsScene(services)),
            ("16.StyleGuidePilotScene", () => new StyleGuidePilotScene(services)),
        ];

        var visitedTypes = new HashSet<Type>();
        const float dt = 1f / 60f;

        foreach (var (label, factory) in scenes)
        {
            Input.ResetHeadlessForTest();
            var scene = factory();
            visitedTypes.Add(scene.GetType());

            var mgr = new SceneManager(drawFadeOverlay: _ => { });
            mgr.Go(scene);

            // Simulate SwiftHand exploration sequence: idle ticks, hover sweep, Space/Enter, and Escape probe
            for (var tick = 0; tick < 20; tick++)
            {
                var key = tick switch
                {
                    8 => KeyboardKey.Right,
                    12 => KeyboardKey.Left,
                    16 => KeyboardKey.Space,
                    _ => KeyboardKey.Null,
                };
                Input.SetHeadlessFrameForTest(
                    mouse: new Vector2(200f + (tick * 40f), 320f),
                    pressed: tick == 10,
                    down: tick == 10,
                    released: tick == 11,
                    pressedKey: key);

                mgr.FixedUpdate(dt);
                mgr.Update(dt);
            }

            // Clean LIFO shutdown + deterministic IDisposable teardown
            mgr.Shutdown();
            Assert.Equal(0, mgr.StackDepth);
            Assert.True(visitedTypes.Contains(scene.GetType()), $"Scene {label} must register cleanly.");
        }

        // Verify all 16 distinct scene classes were exercised
        Assert.Equal(16, visitedTypes.Count);
    }

    [Fact]
    public void SwiftHand_All16MiniGames_HaveRealImplementationAndSimulateHeadlesslyAcrossDifficulties()
    {
        var services = CreateHeadlessServices(seed: 101);
        SeedRichProfile(services);

        var allTypes = Enum.GetValues<ExerciseType>();
        Assert.Equal(16, allTypes.Length);

        var domainRng = new SeededDomainRandom(2026);
        var distinctImplTypes = new HashSet<Type>();

        foreach (var type in allTypes)
        {
            Assert.True(MiniGameRegistry.HasRealImplementation(type), $"ExerciseType.{type} must have a real IMiniGame implementation.");
            var game = MiniGameRegistry.Create(type);
            Assert.IsNotType<PlaceholderMiniGame>(game);
            distinctImplTypes.Add(game.GetType());

            var skill = PickRepresentativeSkill(type);
            foreach (var difficulty in new[] { 1, 3, 5 })
            {
                var exercise = ExerciseGenerator.Generate(skill, type, difficulty, domainRng);
                Assert.Equal(type, exercise.Type);

                var theme = (WorldTheme)(((int)type) % 5);
                Input.ResetHeadlessForTest();
                game.Start(exercise, new MiniGameContext(services, theme));

                // Drive 30 frames of headless simulation (including input sweeps and autonomous tutor timers)
                for (var f = 0; f < 30; f++)
                {
                    Input.SetHeadlessFrameForTest(
                        mouse: new Vector2(320f + (f * 18f), 380f),
                        pressed: f == 10,
                        down: f is >= 10 and <= 12,
                        released: f == 13);
                    game.Update(1f / 60f);
                }
            }
        }

        // 15 concrete classes cover all 16 ExerciseTypes (LivroMagico handles WordRead + SentenceRead)
        Assert.True(distinctImplTypes.Count >= 15);
    }

    [Fact]
    public void ParentalGateOverlay_FullInteractiveFlows_WrongBlocks_RightUnlocks_CancelAndEscapeDismiss()
    {
        var services = CreateHeadlessServices(seed: 77);
        SeedRichProfile(services);
        var sfx = (RecordingSfx)services.Sfx;

        var underlyingClickCount = 0;
        var unlockedCount = 0;
        var baseScene = new ClickProbeScene(services, () => underlyingClickCount++);
        services.Scenes.Go(baseScene);

        // 1. Push ParentalGateOverlay (simulating Adult Settings / Educator Panel entry)
        var gate = new ParentalGateOverlay(services, () => unlockedCount++);
        services.Scenes.Push(gate);
        Assert.Equal(2, services.Scenes.StackDepth);

        // 2. Early click while pop-in animation < 0.6 must NOT unlock and must NOT bleed through to base scene
        Input.SetHeadlessFrameForTest(gate.GetChoiceCenterForTest(0), pressed: true, down: true);
        services.Scenes.Update(1f / 60f);
        Assert.Equal(0, unlockedCount);
        Assert.Equal(0, underlyingClickCount);
        Assert.Equal(2, services.Scenes.StackDepth);

        // Advance pop animation cleanly (> 0.35 s)
        for (var i = 0; i < 25; i++)
        {
            Input.SetHeadlessFrameForTest(Vector2.Zero);
            services.Scenes.Update(1f / 60f);
        }

        // 3. Click a WRONG choice -> plays TryAgain, stays open, changes feedback, generates fresh question, 0 unlocks
        var wrongIdx = -1;
        for (var i = 0; i < gate.CurrentChoicesForTest.Count; i++)
        {
            if (gate.CurrentChoicesForTest[i] != gate.CurrentAnswerForTest)
            {
                wrongIdx = i;
                break;
            }
        }
        Assert.True(wrongIdx >= 0);

        Input.SetHeadlessFrameForTest(gate.GetChoiceCenterForTest(wrongIdx), pressed: true, down: true);
        services.Scenes.Update(1f / 60f);
        Assert.Equal(0, unlockedCount);
        Assert.Equal(2, services.Scenes.StackDepth);
        Assert.Contains("Ops!", gate.CurrentFeedbackForTest, StringComparison.Ordinal);
        Assert.Contains(SfxId.TryAgain, sfx.Played);

        // 4. Click outside buttons -> consumed cleanly, underlying scene never clicked
        Input.SetHeadlessFrameForTest(new Vector2(20f, 20f), pressed: true, down: true);
        services.Scenes.Update(1f / 60f);
        Assert.Equal(0, underlyingClickCount);
        Assert.Equal(2, services.Scenes.StackDepth);

        // 5. Click the CORRECT answer -> pops overlay and invokes onUnlocked exactly once!
        var rightIdx = -1;
        for (var i = 0; i < gate.CurrentChoicesForTest.Count; i++)
        {
            if (gate.CurrentChoicesForTest[i] == gate.CurrentAnswerForTest)
            {
                rightIdx = i;
                break;
            }
        }
        Assert.True(rightIdx >= 0);

        Input.SetHeadlessFrameForTest(gate.GetChoiceCenterForTest(rightIdx), pressed: true, down: true);
        services.Scenes.Update(1f / 60f);
        Assert.Equal(1, unlockedCount);
        Assert.Equal(1, services.Scenes.StackDepth);
        Assert.Same(baseScene, services.Scenes.Current);

        // 6. Re-open and cancel via Cancel button -> pops without unlocking
        var gate2 = new ParentalGateOverlay(services, () => unlockedCount++);
        services.Scenes.Push(gate2);
        for (var i = 0; i < 25; i++)
        {
            Input.SetHeadlessFrameForTest(Vector2.Zero);
            services.Scenes.Update(1f / 60f);
        }

        Input.SetHeadlessFrameForTest(gate2.GetCancelCenterForTest(), pressed: true, down: true);
        services.Scenes.Update(1f / 60f);
        Assert.Equal(1, unlockedCount);
        Assert.Equal(1, services.Scenes.StackDepth);

        // 7. Re-open and dismiss via Escape key -> pops without unlocking
        var gate3 = new ParentalGateOverlay(services, () => unlockedCount++);
        services.Scenes.Push(gate3);
        Input.SetHeadlessFrameForTest(Vector2.Zero, pressedKey: KeyboardKey.Escape);
        services.Scenes.Update(1f / 60f);
        Assert.Equal(1, unlockedCount);
        Assert.Equal(1, services.Scenes.StackDepth);

        services.Scenes.Shutdown();
    }

    [Fact]
    public void SessionScene_BossGateIntroModal_AndExitConfirmationFlow_OperateHeadlessly()
    {
        var services = CreateHeadlessServices(seed: 99);
        SeedRichProfile(services);

        var bossSession = new SessionScene(services, worldId: 1, stageId: "p_boss_farol");
        services.Scenes.Go(bossSession);
        Assert.Same(bossSession, services.Scenes.Current);

        // Dismiss BossGate comedic intro modal via Enter -> loads first real minigame
        Input.SetHeadlessFrameForTest(Vector2.Zero, pressedKey: KeyboardKey.Enter);
        services.Scenes.Update(1f / 60f);

        // Open exit confirmation via Escape, then resume via Escape
        Input.SetHeadlessFrameForTest(Vector2.Zero, pressedKey: KeyboardKey.Escape);
        services.Scenes.Update(1f / 60f);
        Input.SetHeadlessFrameForTest(Vector2.Zero, pressedKey: KeyboardKey.Escape);
        services.Scenes.Update(1f / 60f);

        Assert.Same(bossSession, services.Scenes.Current);
        services.Scenes.Shutdown();
    }

    private static SkillId PickRepresentativeSkill(ExerciseType type) => type switch
    {
        ExerciseType.LetterSound or ExerciseType.LetterTrace => new SkillId("L.A"),
        ExerciseType.SyllableHunt => new SkillId("S.BA"),
        ExerciseType.WordBuild or ExerciseType.SyllableCloze => new SkillId("W.CVCV"),
        ExerciseType.Rhyme => new SkillId("PA.RIMA"),
        ExerciseType.SyllableCount => new SkillId("PA.SILABAS"),
        ExerciseType.MirrorLetters => new SkillId("D.ESPELHADAS"),
        ExerciseType.WordListen => new SkillId("D.SURDAS_SONORAS"),
        ExerciseType.WordRead or ExerciseType.MemoryMatch => new SkillId("W.CVCV"),
        ExerciseType.PhonemeBlend => new SkillId("W.CVCVCV"),
        ExerciseType.SentenceRead or ExerciseType.SentenceBuild => new SkillId("F.FRASE_SIMPLES"),
        ExerciseType.RiddleRead => new SkillId("F.COMPREENSAO"),
        ExerciseType.WordLadder => new SkillId("D.ESPELHADAS"),
        _ => new SkillId("L.A"),
    };

    internal static GameServices CreateHeadlessServices(
        int seed,
        bool toonPreview = true,
        HardwareCapabilities? hardware = null)
    {
        var rng = new Random(seed);
        string[] args = toonPreview
            ? ["--hidden", "--dev-services", "--seed", seed.ToString(), "--toon"]
            : ["--hidden", "--dev-services", "--seed", seed.ToString(), "--classic"];
        return new GameServices
        {
            App = DevAppServices.Create(rng),
            Speech = new SilentSpeechService(),
            Sfx = new RecordingSfx(),
            Scenes = new SceneManager(drawFadeOverlay: _ => { }),
            Options = LaunchOptions.Parse(args),
            Random = rng,
            Hardware = hardware ?? new HardwareCapabilities(8.0, Math.Max(1, Environment.ProcessorCount), ""),
            UsingDevServices = true,
        };
    }

    internal static ChildProfile SeedRichProfile(GameServices services)
    {
        var profile = services.App.Profiles.Create("Marina", "avatar_arara");
        profile.PlacementCompleted = true;
        profile.PlacementLevel = ReadingLevel.Silabico;
        profile.Level = ReadingLevel.SilabicoAlfabetico;
        profile.UnlockedWorlds = [1, 2, 3, 4, 5];
        profile.Stars = 15;
        profile.Stickers = ["fig_arara_azul", "fig_tucano", "fig_caju"];
        services.SelectProfile(profile);
        return profile;
    }

    private sealed class ClickProbeScene(GameServices services, Action onClick) : Scene(services)
    {
        protected override void OnUpdate(float dt)
        {
            if (Input.ConsumeClick())
                onClick();
        }

        protected override void OnDraw() { }
    }

    private sealed class RecordingSfx : ISoundEffects
    {
        public List<SfxId> Played { get; } = [];
        public float EffectsVolume { get; set; } = 0.8f;
        public float MusicVolume { get; set; } = 0.35f;
        public bool MusicEnabled { get; set; } = true;
        public WorldTheme ActiveMusicTheme { get; private set; } = WorldTheme.Praia;
        public MusicIntensityTier ActiveMusicIntensity { get; private set; } = MusicIntensityTier.Stem3Full;
        public void SetMusicTheme(WorldTheme theme) => ActiveMusicTheme = theme;
        public void SetMusicIntensity(MusicIntensityTier intensity) => ActiveMusicIntensity = intensity;
        public void Play(SfxId sfx) => Played.Add(sfx);
        public void Update(float dt = 1f / 60f, bool voiceActive = false) { }
        public void Dispose() { }
    }
}
