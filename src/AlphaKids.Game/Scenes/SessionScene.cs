using System.Numerics;
using AlphaKids.Application.Services;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Art;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.MiniGames;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.Scenes;

/// <summary>
/// Adaptive learning session scene hosting a sequence of minigames for a selected world.
/// Keeps its top HUD strictly within y: 0..74 so <see cref="MiniGameBase.DrawInstructionBar"/> (y: 86+) never overlaps.
/// </summary>
public sealed class SessionScene(GameServices services, int worldId, string? stageId = null) : Scene(services)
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

    public override SubtitleDockMode SubtitleDock => SubtitleDockMode.MinigameSafe;

    public override void Enter()
    {
        var profile = Services.CurrentProfile;
        if (profile is null)
        {
            Services.Scenes.Go(new ProfileSelectScene(Services));
            return;
        }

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
    }

    protected override void OnUpdate(float dt)
    {
        if (_completed || _session is null) return;

        // Stage P-05: Comedic zero-violence BossGate villain intro vignette
        if (_showBossIntro && _bossVignette is not null)
        {
            if (Input.KeyPressed(KeyboardKey.Enter) || Input.KeyPressed(KeyboardKey.Space) || Input.ClickedIn(BossStartRect))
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
        if (_showBossIntro && _bossVignette is not null)
        {
            WorldBackgrounds.Draw(_world.Theme, Time);
            if (_session is not null)
                DrawSessionHud(_session);
            DrawBossIntroModal(_bossVignette);
            return;
        }

        _currentMiniGame?.Draw();

        if (_session is not null)
            DrawSessionHud(_session);

        if (_confirmExit)
            DrawExitConfirmModal();
    }

    private void DrawSessionHud(ILearningSession session)
    {
        // Strictly within y: 0..74 so MiniGameBase.DrawInstructionBar (y: 86) has clean breathing space
        Raylib.DrawRectangle(0, 0, VirtualScreen.Width, 74, Theme.Panel.WithAlpha(0.95f));
        Raylib.DrawLineEx(new Vector2(0, 74), new Vector2(VirtualScreen.Width, 74), 2.5f, Theme.Primary.WithAlpha(0.32f));

        // Compact Back button
        if (Widgets.CircleButton(
            new Vector2(44, 37),
            26,
            Theme.Background,
            (p, sz) => Shapes.DrawBackArrow(p, sz, Theme.Text),
            enabled: !_confirmExit))
        {
            Services.Sfx.Play(SfxId.Click);
            _confirmExit = true;
        }

        // World / Stage name pill
        var worldBadge = new Rectangle(86, 15, 272, 44);
        var accent = AccentForTheme(_world.Theme);
        Shapes.DrawCard(worldBadge, accent.WithAlpha(0.16f), accent.WithAlpha(0.55f), 0.45f, 1.5f, shadow: false);
        var badgeLabel = _stageNode is not null ? _stageNode.Title : _world.Name;
        Text.DrawInRect(badgeLabel, worldBadge, 18f, accent.Darken(0.25f), bold: true);

        // Progress bar centered
        var total = Math.Max(1, session.Total);
        var currentNum = Math.Min(session.Answered + 1, total);
        var progress = (float)session.Answered / total;
        Widgets.ProgressBar(
            new Rectangle(376, 17, 424, 40),
            progress,
            Theme.Green,
            $"Desafio {currentNum} de {total}");

        // Effort stars indicator on the right (always encouraging!)
        var earnedVisualStars = session.Answered == 0
            ? 0
            : Math.Clamp((int)Math.Ceiling((double)_firstTryCount / total * 3.0), 1, 3);
        for (var i = 0; i < 3; i++)
        {
            var starCenter = new Vector2(834f + (i * 40f), 37f);
            var lit = i < earnedVisualStars;
            Shapes.DrawStar(starCenter, 16f, lit ? Theme.Yellow : Theme.Gray.Lighten(0.25f), outlineOnly: !lit);
        }

        // Quick narration ON/OFF toggle
        var vozText = Services.Speech.Enabled ? "Voz: ON" : "Voz: OFF";
        var vozCol = Services.Speech.Enabled ? Theme.Primary : Theme.Gray;
        if (Widgets.Button(new Rectangle(960, 15, 136, 44), vozText, vozCol, Color.White, fontSize: 15f, enabled: !_confirmExit))
        {
            Services.Sfx.Play(SfxId.Click);
            Services.ToggleNarration();
        }

        // Quick music toggle on far right
        var musicText = Services.Sfx.MusicEnabled ? "Música: ON" : "Música: OFF";
        var musicCol = Services.Sfx.MusicEnabled ? Theme.Sea : Theme.Gray;
        if (Widgets.Button(new Rectangle(1106, 15, 152, 44), musicText, musicCol, Color.White, fontSize: 15f, enabled: !_confirmExit))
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
        Widgets.DimBackdrop(0.42f);

        var accent = Theme.Hex(vignette.AccentColorHex);
        var card = new Rectangle(240, 128, 800, 466);
        Shapes.DrawCard(card, Theme.Panel, accent, 0.10f, 4.5f, shadow: true);

        var badge = new Rectangle(card.X + 260, card.Y + 20, 280, 34);
        Shapes.DrawCard(badge, accent.WithAlpha(0.18f), accent, 0.5f, 2f, shadow: false);
        Text.DrawInRect("PORTÃO MESTRE • DESAFIO", badge, 15f, accent.Darken(0.24f), bold: true);

        // Comedic cartoon villain portrait + friendly active companion guide ready to help!
        var villainCenter = new Vector2(card.X + 148f, card.Y + 214f);
        Raylib.DrawCircleV(villainCenter, 82f, accent.WithAlpha(0.14f));
        Raylib.DrawCircleLinesV(villainCenter, 82f, accent.WithAlpha(0.55f));
        CastRenderer.DrawBossVillainPortrait(vignette.VillainKey, villainCenter, 1.38f, Time);

        Text.Draw(vignette.VillainName, card.X + 266f, card.Y + 84f, 34f, accent.Darken(0.22f), bold: true);
        Text.Draw(vignette.VillainTitle, card.X + 266f, card.Y + 126f, 17f, Theme.TextSoft, bold: true);

        var storyBox = new Rectangle(card.X + 266f, card.Y + 162f, 496f, 168f);
        Shapes.DrawCard(storyBox, Theme.Background, accent.WithAlpha(0.45f), 0.14f, 2f, shadow: false);
        Text.DrawWrapped(
            vignette.IntroBanner,
            new Vector2(storyBox.X + 20f, storyBox.Y + 20f),
            storyBox.Width - 40f,
            22f,
            Theme.Text,
            bold: true,
            lineSpacing: 1.32f);

        CompanionRenderer.DrawActiveGuide(
            Services.Speech.Persona,
            new Vector2(card.X + 148f, card.Y + 382f),
            0.76f,
            Services.Speech.IsSpeaking ? MascotMood.Talking : MascotMood.Encouraging,
            Time,
            speechAmplitude: Services.Speech.CurrentSpeechAmplitude);

        Widgets.Button(BossStartRect, "Vamos Lá!", Theme.Green, Color.White, fontSize: 30f);
    }

    private void DrawExitConfirmModal()
    {
        Widgets.DimBackdrop(0.5f);

        var card = new Rectangle(370, 210, 540, 286);
        Shapes.DrawCard(card, Theme.Panel, Theme.Primary, 0.16f, 4f, shadow: true);

        Text.DrawCentered("Voltar para o mapa?", 640f, 266f, 34f, Theme.PrimaryDark, bold: true);
        Text.DrawWrapped(
            "Você está indo super bem! Quer continuar brincando ou voltar ao mapa agora?",
            new Vector2(card.X + 44f, 314f),
            card.Width - 88f,
            22f,
            Theme.Text,
            lineSpacing: 1.32f,
            centerLines: true);

        // Clicks handled in OnUpdate so the minigame drawn beneath cannot intercept input
        Widgets.Button(ExitContinueRect, "Continuar", Theme.Green, Color.White, fontSize: 24f);
        Widgets.Button(ExitMapRect, "Ir ao Mapa", Theme.Orange, Color.White, fontSize: 24f);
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

    private static Color AccentForTheme(WorldTheme theme) => theme switch
    {
        WorldTheme.Praia => Theme.Orange,
        WorldTheme.Floresta => Theme.Forest,
        WorldTheme.Arraial => Theme.Red,
        WorldTheme.Rio => Theme.Pink,
        WorldTheme.Folclore => Theme.Purple,
        _ => Theme.Primary,
    };
}
