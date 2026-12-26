using System.Numerics;
using AlphaKids.Application.Services;
using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Toon.Lala;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Animation;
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

    // Textos com o nome da criança e o resultado: montados uma vez, não a cada quadro
    private string _welcomeText = "";
    private string _stageLine = "";
    private string _islandsLine = "";
    private readonly LalaTutorStageView _tutorView = new();

    public override SubtitleDockMode SubtitleDock =>
        _phase == Phase.Playing ? SubtitleDockMode.MinigameSafe : SubtitleDockMode.BottomCenter;

    public override void Enter()
    {
        _profile = Services.CurrentProfile;
        if (_profile is null)
        {
            Services.Scenes.Go(new ProfileSelectScene(Services));
            return;
        }

        _session = Services.App.Placement.Start(_profile);
        _tutorView.UseTexturedGuides(Services);
        _currentMiniGame = null;
        _phase = Phase.Intro;
        _revealPop = 0f;
        _welcomeText = $"Oi, {_profile.Name}! Antes de viajar pelo Brasil, vamos fazer uma pequena aventura para eu conhecer o que você já sabe. Não tem problema errar — é só brincar!";
        Services.Sfx.SetMusicTheme(Services.ActivePreferredTheme);

        Services.Speech.Speak(
            $"Oi, {_profile.Name}! Antes de viajar pelo Brasil, vamos fazer uma pequena aventura para eu conhecer o que você já sabe!",
            interrupt: true);
    }

    public override void Exit()
    {
        Services.Speech.Stop();
        Toon.MiniGameStageArt.Release(Services.ToonAtlases);
    }

    protected override void OnUpdate(float dt)
    {
        var qualityProfile = Services.QualityManager.ActiveProfile;

        if (_phase == Phase.Intro)
        {
            var expr = Services.Speech.IsSpeaking ? LalaExpression.Speaking : LalaExpression.Encouraging;
            _tutorView.Update(
                dt,
                perchAnchor: new Vector2(305f, 434f),
                scale: 2.55f,
                theme: Services.ActivePreferredTheme,
                expression: expr,
                speechAmplitude: Services.Speech.CurrentSpeechAmplitude,
                profile: qualityProfile,
                plaqueLabel: "boas-vindas",
                persona: Services.Speech.Persona);
            return;
        }

        if (_phase == Phase.Complete)
        {
            _tutorView.Update(
                dt,
                perchAnchor: new Vector2(335f, 428f),
                scale: 2.45f,
                theme: Services.ActivePreferredTheme,
                expression: LalaExpression.Victory,
                speechAmplitude: Services.Speech.CurrentSpeechAmplitude,
                profile: qualityProfile,
                plaqueLabel: "vitória!",
                persona: Services.Speech.Persona);
            return;
        }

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
        if (!Raylib.IsWindowReady())
            return;

        var motionAmp = Math.Clamp(Services.QualityManager.ActiveProfile.MotionAmplitude, 0f, 1f);
        WorldBackgrounds.Draw(Services.ActivePreferredTheme, Time);
        Raylib.DrawRectangle(0, 0, VirtualScreen.Width, VirtualScreen.Height, ToonPalette.ReadBackground.WithAlpha(0.45f));

        // Botão discreto de educador para pular/encerrar
        if (ToonUiKit.LabelButton(new Rectangle(976f, 20f, 276f, 48f), "Pular / Encerrar agora", ToonButtonStyle.Wood, Time, fontSize: 16.5f, motionAmplitude: motionAmp))
        {
            Services.Sfx.Play(SfxId.Click);
            FinishPlacement();
            return;
        }

        // Painel principal em madeira PR-G3 + interior creme de leitura Zona A (#FBF5E6)
        var card = new Rectangle(150f, 86f, 980f, 514f);
        ToonUiKit.WoodPanel(card, readingSurface: true);

        // Cabeçalho acolhedor
        var header = new Rectangle(card.X + 34f, card.Y + 26f, card.Width - 68f, 64f);
        ToonShapes.InkRoundedRect(header, 0.40f, ToonPalette.CreamPanel, 2.2f);
        Text.DrawInRect("Aventura de Boas-Vindas!", header, 34f, ToonPalette.ReadText, bold: true);

        // Botão de áudio infantil
        var mutedIntro = !Services.Speech.Enabled;
        if (Widgets.SpeakerButton(new Vector2(card.X + 76f, card.Y + 58f), 26f, Services.Speech.IsSpeaking, Time, muted: mutedIntro))
        {
            Services.Sfx.Play(SfxId.Click);
            if (mutedIntro) Services.ToggleNarration();
            Services.Speech.Speak(
                $"Oi, {_profile!.Name}! Antes de viajar pelo Brasil, vamos fazer uma pequena aventura para eu conhecer o que você já sabe!",
                interrupt: true);
        }

        // Lalá Rig 2D pousada na placa lateral (PR-RIG-LALA)
        _tutorView.Draw(
            Services.Speech.Persona,
            Services.Speech.IsSpeaking ? MascotMood.Talking : MascotMood.Happy,
            Time,
            Services.Speech.CurrentSpeechAmplitude,
            feedbackBanner: null);

        // Balão de boas-vindas em Zona A (creme #FBF5E6, Lexend 1.0×, quebra à esquerda)
        var bubble = new Rectangle(456f, 198f, 624f, 204f);
        ToonZoneA.SpeechBalloon(
            bubble,
            new Vector2(408f, 326f),
            _welcomeText,
            fontSize: 22.5f);

        // CTA verde cartum (>= 96 px altura infantil, tinta escura #2B2B2B — nunca branco sobre verde!)
        if (ToonUiKit.LabelButton(new Rectangle(495f, 454f, 400f, 96f), "Começar!", ToonButtonStyle.ActionGreen, Time, fontSize: 34f, motionAmplitude: motionAmp))
        {
            Services.Sfx.Play(SfxId.Sparkle);
            _phase = Phase.Playing;
            LoadCurrentExercise();
        }
    }

    private void DrawPlaying()
    {
        _currentMiniGame?.Draw();

        var motionAmp = Math.Clamp(Services.QualityManager.ActiveProfile.MotionAmplitude, 0f, 1f);
        var currentNum = Math.Min(_session!.Answered + 1, Math.Max(1, _session.MaxItems));
        if (LessonHudKit.DrawPlacementTopBar(currentNum, _session.MaxItems, Time, motionAmp))
        {
            Services.Sfx.Play(SfxId.Click);
            FinishPlacement();
        }
    }

    private void DrawComplete()
    {
        if (!Raylib.IsWindowReady())
            return;

        var motionAmp = Math.Clamp(Services.QualityManager.ActiveProfile.MotionAmplitude, 0f, 1f);
        WorldBackgrounds.Draw(Services.ActivePreferredTheme, Time);
        Raylib.DrawRectangle(0, 0, VirtualScreen.Width, VirtualScreen.Height, ToonPalette.ReadBackground.WithAlpha(0.45f));

        var scale = Math.Clamp(_revealPop, 0.25f, 1.03f);
        var cardW = 940f * scale;
        var cardH = 524f * scale;
        var card = new Rectangle((VirtualScreen.Width - cardW) * 0.5f, ((VirtualScreen.Height - cardH) * 0.5f) - 26f, cardW, cardH);
        ToonUiKit.WoodPanel(card, readingSurface: true);

        if (_revealPop < 0.65f) return;

        Text.DrawCentered("Aventura Concluída!", new Vector2(640f, card.Y + 56f), 42f, ToonPalette.ReadText, bold: true);

        // Lalá Rig 2D em Vitória! (pupilas estrela + 3 estrelas douradas + asas em V!)
        _tutorView.Draw(
            Services.Speech.Persona,
            MascotMood.Celebrating,
            Time,
            Services.Speech.CurrentSpeechAmplitude,
            feedbackBanner: null);

        // Caixa do título de explorador
        var badgeCard = new Rectangle(card.X + 305f, card.Y + 112f, card.Width - 348f, 166f);
        ToonShapes.InkRoundedRect(badgeCard, 0.16f, ToonPalette.GoldLight.WithAlpha(0.35f), 2.8f);

        ToonShapes.InkStar(new Vector2(badgeCard.X + 58f, badgeCard.Y + 83f), 32f, ToonPalette.Star, Time * 18f * motionAmp);
        Text.Draw("Seu título de explorador:", badgeCard.X + 108f, badgeCard.Y + 26f, 20f, Theme.TextSoft, bold: true);
        Text.Draw(_resultLevel.ChildTitle(), badgeCard.X + 108f, badgeCard.Y + 62f, 30f, ToonPalette.ReadText, bold: true);
        Text.Draw(_stageLine, badgeCard.X + 108f, badgeCard.Y + 114f, 19f, Theme.TextSoft);

        var islandsBox = new Rectangle(card.X + 305f, card.Y + 298f, card.Width - 348f, 96f);
        ToonShapes.InkRoundedRect(islandsBox, 0.20f, ToonPalette.ReadBackground, 2.2f);
        Text.DrawWrapped(
            _islandsLine,
            new Vector2(islandsBox.X + 20f, islandsBox.Y + 18f),
            islandsBox.Width - 40f,
            20.5f,
            ToonPalette.ReadText,
            bold: true,
            lineSpacing: 1.35f);

        var mutedDone = !Services.Speech.Enabled;
        if (Widgets.SpeakerButton(new Vector2(card.X + card.Width - 58f, card.Y + 56f), 26f, Services.Speech.IsSpeaking, Time, muted: mutedDone))
        {
            Services.Sfx.Play(SfxId.Click);
            if (mutedDone) Services.ToggleNarration();
            Services.Speech.Speak(
                $"Parabéns, {_profile!.Name}! Você é {_resultLevel.ChildTitle()}! Vamos explorar o mapa do Brasil!",
                interrupt: true);
        }

        if (ToonUiKit.LabelButton(new Rectangle(640f - 210f, card.Y + card.Height - 108f, 420f, 88f), "Ir para o Mapa!", ToonButtonStyle.ActionGreen, Time, fontSize: 30f, motionAmplitude: motionAmp))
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
        _stageLine = $"Etapa: {_resultLevel.DisplayName()}";
        var unlockedNames = _profile.UnlockedWorlds
            .OrderBy(id => id)
            .Select(id => WorldCatalog.Get(id).Name)
            .ToArray();
        _islandsLine = unlockedNames.Length == 1
            ? $"Ilha pronta para explorar: {unlockedNames[0]}!"
            : $"Ilhas abertas no mapa: {string.Join(", ", unlockedNames)}!";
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
