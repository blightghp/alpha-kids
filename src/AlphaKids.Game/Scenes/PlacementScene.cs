using System.Numerics;
using AlphaKids.Application.Services;
using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Animation;
using AlphaKids.Game.Art;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.MiniGames;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.Scenes;

/// <summary>
/// Initial adaptive placement adventure ("Aventura de boas-vindas").
/// Warmly introduces Lalá, guides the child through adaptive diagnostic exercises with zero pressure,
/// allows graceful early finish at any time, and celebrates the earned explorer badge.
/// </summary>
public sealed class PlacementScene(GameServices services) : Scene(services)
{
    private enum Phase
    {
        Intro,
        Playing,
        Complete,
    }

    private ChildProfile? _profile;
    private IPlacementSession? _session;
    private IMiniGame? _currentMiniGame;
    private Phase _phase = Phase.Intro;
    private ReadingLevel _resultLevel = ReadingLevel.PreSilabico;
    private float _revealPop;

    public override SubtitleDockMode SubtitleDock =>
        _phase == Phase.Playing ? SubtitleDockMode.MinigameSafe : SubtitleDockMode.TopCenter;

    public override void Enter()
    {
        _profile = Services.CurrentProfile;
        if (_profile is null)
        {
            Services.Scenes.Go(new ProfileSelectScene(Services));
            return;
        }

        _session = Services.App.Placement.Start(_profile);
        _currentMiniGame = null;
        _phase = Phase.Intro;
        _revealPop = 0f;
        Services.Sfx.SetMusicTheme(Services.ActivePreferredTheme);

        Services.Speech.Speak(
            $"Oi, {_profile.Name}! Antes de viajar pelo Brasil, vamos fazer uma pequena aventura para eu conhecer o que você já sabe!",
            interrupt: true);
    }

    public override void Exit()
    {
        Services.Speech.Stop();
    }

    protected override void OnUpdate(float dt)
    {
        if (_phase != Phase.Playing || _currentMiniGame is null || _session is null)
            return;

        _currentMiniGame.Update(dt);

        if (_currentMiniGame.IsFinished && _currentMiniGame.Result is { } result)
        {
            _session.Submit(result);
            if (_session.IsComplete || _session.Current is null)
                FinishPlacement();
            else
                LoadCurrentExercise();
        }
    }

    protected override void OnDraw()
    {
        if (_profile is null || _session is null) return;

        switch (_phase)
        {
            case Phase.Intro:
                DrawIntro();
                break;
            case Phase.Playing:
                DrawPlaying();
                break;
            case Phase.Complete:
                DrawComplete();
                break;
        }
    }

    private void DrawIntro()
    {
        WorldBackgrounds.Draw(Services.ActivePreferredTheme, Time);
        Raylib.DrawRectangle(0, 0, VirtualScreen.Width, VirtualScreen.Height, Theme.Background.WithAlpha(0.55f));

        // Discreet top-right educator skip / early finish button
        if (Widgets.Button(new Rectangle(980, 22, 272, 48), "Pular / Encerrar agora", Theme.Panel, Theme.TextSoft, fontSize: 18f))
        {
            Services.Sfx.Play(SfxId.Click);
            FinishPlacement();
            return;
        }

        // Main welcome storybook card
        var card = new Rectangle(150, 118, 980, 504);
        Shapes.DrawCard(card, Theme.Panel, Theme.Primary, 0.12f, 4f, shadow: true);

        // Top banner inside card
        var header = new Rectangle(card.X + 26, card.Y + 24, card.Width - 52, 68);
        Shapes.DrawCard(header, Theme.Primary.WithAlpha(0.14f), null, 0.35f, 0f, shadow: false);
        Text.DrawInRect("Aventura de Boas-Vindas!", header, 36f, Theme.PrimaryDark, bold: true);

        // Speaker button
        var mutedIntro = !Services.Speech.Enabled;
        if (Widgets.SpeakerButton(new Vector2(card.X + 74, card.Y + 58), 28, Services.Speech.IsSpeaking, Time, muted: mutedIntro))
        {
            Services.Sfx.Play(SfxId.Click);
            if (mutedIntro) Services.ToggleNarration();
            Services.Speech.Speak(
                $"Oi, {_profile!.Name}! Antes de viajar pelo Brasil, vamos fazer uma pequena aventura para eu conhecer o que você já sabe!",
                interrupt: true);
        }

        // Lalá
        var mood = Services.Speech.IsSpeaking ? MascotMood.Talking : MascotMood.Happy;
        MascotRenderer.Draw(new Vector2(315, 368), 1.45f, mood, Time);

        // Warm speech bubble
        var bubble = new Rectangle(456, 232, 624, 198);
        Shapes.DrawSpeechBubble(bubble, new Vector2(416, 336), Theme.Background, Theme.Primary);
        Text.DrawWrapped(
            $"Oi, {_profile!.Name}!\nAntes de viajar pelo Brasil, vamos fazer uma pequena aventura para eu conhecer o que você já sabe.\nNão tem problema errar — é só brincar!",
            new Vector2(bubble.X + 26, bubble.Y + 22),
            bubble.Width - 52,
            23f,
            Theme.Text,
            bold: true,
            lineSpacing: 1.35f);

        // Big inviting "Começar!" CTA
        if (Widgets.Button(new Rectangle(505, 488, 390, 90), "Começar!", Theme.Green, Color.White, fontSize: 34f))
        {
            Services.Sfx.Play(SfxId.Sparkle);
            _phase = Phase.Playing;
            LoadCurrentExercise();
        }
    }

    private void DrawPlaying()
    {
        _currentMiniGame?.Draw();

        // Clean top HUD bar strictly within y: 0..74 (MiniGameBase instruction bar starts at y: 86)
        Raylib.DrawRectangle(0, 0, VirtualScreen.Width, 74, Theme.Panel.WithAlpha(0.95f));
        Raylib.DrawLineEx(new Vector2(0, 74), new Vector2(VirtualScreen.Width, 74), 2.5f, Theme.Primary.WithAlpha(0.35f));

        // Left badge
        var leftBadge = new Rectangle(24, 14, 304, 46);
        Shapes.DrawCard(leftBadge, Theme.Primary.WithAlpha(0.14f), Theme.Primary.WithAlpha(0.4f), 0.45f, 1.5f, shadow: false);
        Text.DrawInRect("Aventura de Boas-Vindas", leftBadge, 20f, Theme.PrimaryDark, bold: true);

        // Center progress bar
        var currentNum = Math.Min(_session!.Answered + 1, Math.Max(1, _session.MaxItems));
        var progress = (float)_session.Answered / Math.Max(1, _session.MaxItems);
        Widgets.ProgressBar(
            new Rectangle(370, 17, 540, 40),
            progress,
            Theme.Green,
            $"Desafio {currentNum} de {_session.MaxItems}");

        // Right discreet early-finish button
        if (Widgets.Button(new Rectangle(1022, 14, 234, 46), "Encerrar agora", Theme.Background, Theme.TextSoft, fontSize: 18f))
        {
            Services.Sfx.Play(SfxId.Click);
            FinishPlacement();
        }
    }

    private void DrawComplete()
    {
        WorldBackgrounds.Draw(Services.ActivePreferredTheme, Time);
        Raylib.DrawRectangle(0, 0, VirtualScreen.Width, VirtualScreen.Height, Theme.Background.WithAlpha(0.55f));

        var scale = Math.Clamp(_revealPop, 0.25f, 1.03f);
        var cardW = 940f * scale;
        var cardH = 540f * scale;
        var card = new Rectangle((VirtualScreen.Width - cardW) * 0.5f, (VirtualScreen.Height - cardH) * 0.5f, cardW, cardH);
        Shapes.DrawCard(card, Theme.Panel, Theme.Yellow, 0.12f, 5f, shadow: true);

        if (_revealPop < 0.65f) return;

        // Golden header
        Text.DrawShadowed("Aventura Concluída!", new Vector2(640f, card.Y + 58f), 46f, Theme.Primary, bold: true);

        // Lalá celebrating
        MascotRenderer.Draw(new Vector2(card.X + 165f, card.Y + 275f), 1.35f, MascotMood.Celebrating, Time);

        // Badge reveal box
        var badgeCard = new Rectangle(card.X + 305f, card.Y + 114f, card.Width - 345f, 166f);
        Shapes.DrawCard(badgeCard, Theme.Yellow.WithAlpha(0.22f), Theme.Orange, 0.16f, 3.5f, shadow: false);

        Shapes.DrawStar(new Vector2(badgeCard.X + 58f, badgeCard.Y + 83f), 32f, Theme.Yellow, Time * 18f);
        Text.Draw("Seu título de explorador:", badgeCard.X + 108f, badgeCard.Y + 26f, 20f, Theme.TextSoft, bold: true);
        Text.Draw(_resultLevel.ChildTitle(), badgeCard.X + 108f, badgeCard.Y + 62f, 32f, Theme.PrimaryDark, bold: true);
        Text.Draw($"Etapa: {_resultLevel.DisplayName()}", badgeCard.X + 108f, badgeCard.Y + 114f, 19f, Theme.TextSoft);

        // Unlocked islands preview
        var unlockedNames = _profile!.UnlockedWorlds
            .OrderBy(id => id)
            .Select(id => WorldCatalog.Get(id).Name)
            .ToArray();
        var islandsLine = unlockedNames.Length == 1
            ? $"Ilha pronta para explorar: {unlockedNames[0]}!"
            : $"Ilhas abertas no mapa: {string.Join(", ", unlockedNames)}!";

        var islandsBox = new Rectangle(card.X + 305f, card.Y + 302f, card.Width - 345f, 96f);
        Shapes.DrawCard(islandsBox, Theme.Sea.WithAlpha(0.14f), Theme.Sea.WithAlpha(0.5f), 0.2f, 2f, shadow: false);
        Text.DrawWrapped(
            islandsLine,
            new Vector2(islandsBox.X + 20f, islandsBox.Y + 18f),
            islandsBox.Width - 40f,
            21f,
            Theme.Text,
            bold: true,
            lineSpacing: 1.32f);

        // Speaker replay button
        var mutedDone = !Services.Speech.Enabled;
        if (Widgets.SpeakerButton(new Vector2(card.X + card.Width - 54f, card.Y + 52f), 28, Services.Speech.IsSpeaking, Time, muted: mutedDone))
        {
            Services.Sfx.Play(SfxId.Click);
            if (mutedDone) Services.ToggleNarration();
            Services.Speech.Speak(
                $"Parabéns, {_profile.Name}! Você é {_resultLevel.ChildTitle()}! Vamos explorar o mapa do Brasil!",
                interrupt: true);
        }

        // Go to Map CTA
        if (Widgets.Button(new Rectangle(640f - 210f, card.Y + card.Height - 102f, 420f, 80f), "Ir para o Mapa!", Theme.Green, Color.White, fontSize: 32f))
        {
            Services.Sfx.Play(SfxId.Click);
            Services.Scenes.Go(new WorldMapScene(Services));
        }
    }

    private void LoadCurrentExercise()
    {
        if (_session is null) return;
        var exercise = _session.Current;
        if (exercise is null)
        {
            FinishPlacement();
            return;
        }

        var exTheme = ThemeForExercise(exercise.Type);
        Services.Sfx.SetMusicTheme(exTheme);
        _currentMiniGame = MiniGameRegistry.Create(exercise.Type);
        _currentMiniGame.Start(exercise, new MiniGameContext(Services, exTheme, IsPlacement: true));
    }

    private void FinishPlacement()
    {
        if (_phase == Phase.Complete || _session is null || _profile is null) return;
        _resultLevel = _session.Complete();
        Services.SaveProfile();
        _phase = Phase.Complete;
        _currentMiniGame = null;
        _revealPop = 0f;
        Timeline.Tween(0.55f, t => _revealPop = t, Easing.OutBack);

        Services.Sfx.Play(SfxId.Fanfare);
        Particles.RainConfetti(55);
        Particles.BurstCelebration(new Vector2(640f, 320f), 42);
        Services.Speech.Speak(
            $"Aventura concluída! Parabéns, {_profile.Name}! Você é {_resultLevel.ChildTitle()}! Vamos ver o mapa do Brasil!",
            interrupt: true);
    }

    private static WorldTheme ThemeForExercise(ExerciseType type) => type switch
    {
        ExerciseType.LetterSound or ExerciseType.Rhyme or ExerciseType.LetterTrace or ExerciseType.PhonemeBlend => WorldTheme.Praia,
        ExerciseType.SyllableHunt or ExerciseType.SyllableCount or ExerciseType.SyllableCloze or ExerciseType.MemoryMatch => WorldTheme.Floresta,
        ExerciseType.WordBuild or ExerciseType.WordListen or ExerciseType.MirrorLetters or ExerciseType.WordLadder => WorldTheme.Arraial,
        ExerciseType.WordRead => WorldTheme.Rio,
        ExerciseType.SentenceRead or ExerciseType.RiddleRead or ExerciseType.SentenceBuild => WorldTheme.Folclore,
        _ => WorldTheme.Praia,
    };
}
