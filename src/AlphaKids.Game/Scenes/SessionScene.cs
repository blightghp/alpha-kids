using System.Numerics;
using AlphaKids.Application.Services;
using AlphaKids.Domain.Toon.Lala;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Art;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.MiniGames;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.Scenes;

/// <summary>
/// Adaptive learning session scene hosting a sequence of minigames for a selected world.
/// Keeps its top HUD strictly within y: 0..74 so <see cref="MiniGameBase.DrawInstructionBar"/> (y: 86+) never overlaps.
/// </summary>
public sealed class SessionScene(GameServices services, int worldId, string? stageId = null) : Scene(services), IPaintedBackdropScene
{
    private readonly int _worldId = Math.Clamp(worldId, 1, 5);
    private readonly string? _stageId = stageId;

    private World _world = WorldCatalog.Get(1);
    private StageNode? _stageNode;
    private ILearningSession? _session;
    private IMiniGame? _currentMiniGame;
    private int _firstTryCount;
    private bool _confirmExit;
    private bool _completed;
    private BossLoreVignette? _bossVignette;
    private bool _showBossIntro;

    /// <summary>Relógio dos enfeites da abertura do chefe: parado no modo de conforto visual.</summary>
    private float AmbientTime => Services.QualityManager.ActiveProfile.VisualComfortModeActive ? 0f : Time;
    private readonly LalaTutorStageView _bossTutorView = new();

    public override SubtitleDockMode SubtitleDock => SubtitleDockMode.MinigameSafe;

    public override void Enter()
    {
        var profile = Services.CurrentProfile;
        if (profile is null)
        {
            Services.Scenes.Go(new ProfileSelectScene(Services));
            return;
        }

        _bossTutorView.UseTexturedGuides(Services);
        _bossTutorView.PerchGroundY = 586f; // base do cartão do desafio
        _world = WorldCatalog.Get(_worldId);
        _stageNode = IslandStageCatalog.FindStage(_worldId, _stageId);
        Services.Sfx.SetMusicTheme(_world.Theme);
        _session = _stageNode is not null
            ? Services.App.Learning.StartStage(profile, _worldId, _stageNode.Id)
            : Services.App.Learning.Start(profile, _worldId);
        _firstTryCount = 0;
        _confirmExit = false;
        _completed = false;
        _bossVignette = _stageNode?.Kind == StageNodeKind.BossGate ? BossLoreCatalog.GetForWorld(_worldId) : null;
        _showBossIntro = _bossVignette is not null;

        if (_showBossIntro && _bossVignette is not null)
        {
            Services.Sfx.SetMusicIntensity(MusicIntensityTier.Stem3Full);
            Services.Sfx.Play(SfxId.Drum);
            Services.Speech.Speak(_bossVignette.IntroSpeech, interrupt: true);
        }
        else
        {
            LoadNextExercise();
        }
    }

    public override void Exit()
    {
        Services.Speech.Stop();
        Toon.MiniGameStageArt.Release(Services.ToonAtlases);
        if (ReferenceEquals(Art.IconLibrary.ActiveLexicon, Services.LexiconIcons))
            Art.IconLibrary.ActiveLexicon = null;
        Services.LexiconIcons.Release();
    }

    protected override void OnUpdate(float dt)
    {
        if (_completed || _session is null) return;

        // Stage P-05: Comedic zero-violence BossGate villain intro vignette
        if (_showBossIntro && _bossVignette is not null)
        {
            var profile = Services.QualityManager.ActiveProfile;
            var bossExpr = Services.Speech.IsSpeaking ? LalaExpression.Speaking : LalaExpression.Encouraging;
            _bossTutorView.Update(
                dt,
                perchAnchor: new Vector2(386f, 510f),
                scale: 1.50f,
                theme: _world.Theme,
                expression: bossExpr,
                speechAmplitude: Services.Speech.CurrentSpeechAmplitude,
                profile: profile,
                plaqueLabel: "desafio",
                persona: Services.Speech.Persona);

            if ((!KeyboardFocusNav.IsKeyboardMode && (Input.KeyPressed(KeyboardKey.Enter) || Input.KeyPressed(KeyboardKey.Space)))
                || Input.ClickedIn(BossStartRect))
            {
                Services.Sfx.Play(SfxId.Sparkle);
                _showBossIntro = false;
                LoadNextExercise();
                return;
            }

            if (Input.KeyPressed(KeyboardKey.Escape))
            {
                _confirmExit = true;
                _showBossIntro = false;
                return;
            }

            Input.ConsumeClick();
            return;
        }

        if (_confirmExit)
        {
            if (Input.KeyPressed(KeyboardKey.Escape) || Input.ClickedIn(ExitContinueRect))
            {
                Services.Sfx.Play(SfxId.Click);
                _confirmExit = false;
                return;
            }

            if (Input.ClickedIn(ExitMapRect))
            {
                Services.Sfx.Play(SfxId.Click);
                Services.Speech.Stop();
                if (_stageNode is not null)
                    Services.Scenes.Go(new IslandMapScene(Services, _worldId));
                else
                    Services.Scenes.Go(new WorldMapScene(Services));
                return;
            }

            Input.ConsumeClick();
            return;
        }

        if (Input.KeyPressed(KeyboardKey.Escape))
        {
            _confirmExit = true;
            return;
        }

        if (_currentMiniGame is null) return;

        _currentMiniGame.Update(dt);

        if (_currentMiniGame.IsFinished && _currentMiniGame.Result is { } result)
        {
            if (result.FirstTryCorrect) _firstTryCount++;
            _session.Submit(result);

            if (_session.IsComplete)
                CompleteSession();
            else
                LoadNextExercise();
        }
    }

    protected override void OnDraw()
    {
        if (!Raylib.IsWindowReady())
            return;

        if (_showBossIntro && _bossVignette is not null)
        {
            Services.Backdrop.Draw(_world.Theme, Services.QualityManager.ActiveProfile, AmbientTime);
            var prevBossInteract = Input.InteractionEnabled;
            Input.InteractionEnabled = false;
            try
            {
                if (_session is not null)
                    DrawSessionHud(_session);
            }
            finally
            {
                Input.InteractionEnabled = prevBossInteract;
            }

            DrawBossIntroModal(_bossVignette);
            return;
        }

        var prevInteract = Input.InteractionEnabled;
        if (_confirmExit)
            Input.InteractionEnabled = false;
        try
        {
            _currentMiniGame?.Draw();

            if (_session is not null)
                DrawSessionHud(_session);
        }
        finally
        {
            Input.InteractionEnabled = prevInteract;
        }

        if (_confirmExit)
            DrawExitConfirmModal();
    }

    private void DrawSessionHud(ILearningSession session)
    {
        var profile = Services.QualityManager.ActiveProfile;
        var motionAmp = profile.DecorativeMotionAmplitude;
        var total = Math.Max(1, session.Total);
        var currentNum = Math.Min(session.Answered + 1, total);
        var badgeLabel = _stageNode is not null ? _stageNode.Title : _world.Name;
        var earnedVisualStars = session.Answered == 0
            ? 0
            : Math.Clamp((int)Math.Ceiling((double)_firstTryCount / total * 3.0), 1, 3);

        var actions = LessonHudKit.DrawSessionTopBar(
            stageTitle: badgeLabel,
            currentChallenge: currentNum,
            totalChallenges: total,
            earnedStars: earnedVisualStars,
            speechEnabled: Services.Speech.Enabled,
            musicEnabled: Services.Sfx.MusicEnabled,
            interactive: !_confirmExit,
            time: Time,
            motionAmplitude: motionAmp);

        if (actions.BackClicked)
        {
            Services.Sfx.Play(SfxId.Click);
            _confirmExit = true;
        }

        if (actions.VoiceToggled)
        {
            Services.Sfx.Play(SfxId.Click);
            Services.ToggleNarration();
        }

        if (actions.MusicToggled)
        {
            Services.ToggleMusic();
            Services.Sfx.Play(SfxId.Click);
        }
    }

    private static readonly Rectangle ExitContinueRect = new(406, 404, 224, 66);
    private static readonly Rectangle ExitMapRect = new(650, 404, 224, 66);
    private static readonly Rectangle BossStartRect = new(480, 490, 320, 74);

    private void DrawBossIntroModal(BossLoreVignette vignette)
    {
        if (!Raylib.IsWindowReady())
            return;

        Widgets.DimBackdrop(0.45f);

        var motionAmp = Services.QualityManager.ActiveProfile.DecorativeMotionAmplitude;
        var accent = Theme.Hex(vignette.AccentColorHex);
        var card = new Rectangle(240, 128, 800, 466);
        ToonUiKit.WoodPanel(card, readingSurface: true);

        var badge = new Rectangle(card.X + 260, card.Y + 24, 280, 34);
        ToonShapes.InkRoundedRect(badge, 0.5f, ToonPalette.GoldLight, 2f);
        Text.DrawInRect("PORTÃO MESTRE • DESAFIO", badge, 14.5f, ToonPalette.ReadText, bold: true);

        // Retrato cômico do chefe + Lalá Rig 2D pousada pronta para ajudar!
        var villainCenter = new Vector2(card.X + 146f, card.Y + 158f);
        Raylib.DrawCircleV(villainCenter, 66f, accent.WithAlpha(0.14f));
        Raylib.DrawCircleLinesV(villainCenter, 66f, ToonPalette.Ink.WithAlpha(0.55f));
        CastRenderer.DrawBossVillainPortrait(vignette.VillainKey, villainCenter, 1.14f, AmbientTime);

        Text.Draw(vignette.VillainName, card.X + 266f, card.Y + 84f, 34f, ToonPalette.ReadText, bold: true);
        Text.Draw(vignette.VillainTitle, card.X + 266f, card.Y + 126f, 17f, Theme.TextSoft, bold: true);

        // Caixa de narrativa em Zona A (#FBF5E6 / #2B2B2B)
        var storyBox = new Rectangle(card.X + 266f, card.Y + 162f, 496f, 168f);
        ToonShapes.InkRoundedRect(storyBox, 0.14f, ToonPalette.ReadBackground, 2.2f);
        Text.DrawWrapped(
            vignette.IntroBanner,
            new Vector2(storyBox.X + 20f, storyBox.Y + 20f),
            storyBox.Width - 40f,
            21f,
            ToonPalette.ReadText,
            bold: true,
            lineSpacing: 1.35f);

        _bossTutorView.Draw(
            Services.Speech.Persona,
            Services.Speech.IsSpeaking ? MascotMood.Talking : MascotMood.Encouraging,
            Time,
            Services.Speech.CurrentSpeechAmplitude,
            feedbackBanner: null);

        if (ToonUiKit.LabelButton(BossStartRect, "Vamos Lá!", ToonButtonStyle.ActionGreen, Time, fontSize: 28f, motionAmplitude: motionAmp))
        {
            Services.Sfx.Play(SfxId.Click);
            _showBossIntro = false;
            LoadNextExercise();
        }
    }

    private void DrawExitConfirmModal()
    {
        if (!Raylib.IsWindowReady())
            return;

        Widgets.DimBackdrop(0.5f);

        var motionAmp = Services.QualityManager.ActiveProfile.DecorativeMotionAmplitude;
        var card = new Rectangle(370, 210, 540, 286);
        ToonUiKit.WoodPanel(card, readingSurface: true);

        Text.DrawCentered("Voltar para o mapa?", 640f, 266f, 32f, ToonPalette.ReadText, bold: true);
        Text.DrawWrapped(
            "Você está indo super bem! Quer continuar brincando ou voltar ao mapa agora?",
            new Vector2(card.X + 46f, 314f),
            card.Width - 92f,
            21f,
            ToonPalette.ReadText,
            lineSpacing: 1.35f,
            centerLines: true);

        // Cliques tratados em OnUpdate; retorno aqui aciona navegação por teclado (Tab + Enter/Espaço)
        if (ToonUiKit.LabelButton(ExitContinueRect, "Continuar", ToonButtonStyle.ActionGreen, Time, fontSize: 23f, motionAmplitude: motionAmp))
        {
            Services.Sfx.Play(SfxId.Click);
            _confirmExit = false;
        }

        if (ToonUiKit.LabelButton(ExitMapRect, "Ir ao Mapa", ToonButtonStyle.Wood, Time, fontSize: 23f, motionAmplitude: motionAmp))
        {
            Services.Sfx.Play(SfxId.Click);
            Services.Speech.Stop();
            if (_stageNode is not null)
                Services.Scenes.Go(new IslandMapScene(Services, _worldId));
            else
                Services.Scenes.Go(new WorldMapScene(Services));
        }
    }

    private void LoadNextExercise()
    {
        if (_session is null) return;
        var exercise = _session.Next();
        if (exercise is null)
        {
            CompleteSession();
            return;
        }

        _currentMiniGame = MiniGameRegistry.Create(exercise.Type);
        _currentMiniGame.Start(exercise, new MiniGameContext(Services, _world.Theme, IsPlacement: false));
    }

    private void CompleteSession()
    {
        if (_completed || _session is null) return;
        _completed = true;

        var summary = _session.Complete();
        Services.SaveProfile();
        Services.Scenes.Go(new ResultScene(Services, summary));
    }
}
