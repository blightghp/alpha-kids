using System.Numerics;
using AlphaKids.Application.Services;
using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Graphics;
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
/// Warmly introduces the active guide, uses the illustrated <c>ui_universal</c> shell with Zona A cream
/// <c>typo_zona_a</c> reading blocks (preserving vector fallback in clean clones), allows graceful early
/// finish at any time, and celebrates the earned explorer badge.
/// </summary>
public sealed class PlacementScene(GameServices services, bool illustratedArt = true) : Scene(services), IPaintedBackdropScene
{
    private enum Phase
    {
        Intro,
        Playing,
        Complete,
    }

    private static readonly Color BannerInk = new(96, 48, 14, 255);

    private readonly IllustratedUiKit _kit = new(
        services.ToonAtlases,
        "ui_banner_ribbon_gold", "ui_frame_panel_parchment_reward", "ui_frame_card_inset_cream",
        "ui_btn_round_speaker_blue_idle", "ui_btn_option_wood_idle",
        "ui_btn_rope_green_wide_idle", "ui_treasure_star");
    private readonly bool _illustratedArt = illustratedArt;

    private ToonAtlas? _zonaAtlas;
    private NineSliceSprite? _zonaCard;
    private NineSliceMargins? _zonaMargins;
    private bool _zonaMarginsRead;
    private bool _zonaLoadTried;
    private bool _zonaResident;
    private GraphicsQualityLevel _zonaLevel;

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

    /// <summary>Verdadeiro quando a tela usa a casca ilustrada <c>ui_universal</c>.</summary>
    internal bool IsIllustrated => _illustratedArt && _kit.IsAvailable;

    /// <summary>Verdadeiro quando o bloco creme 9-slice <c>typo_zona_a</c> está residente.</summary>
    internal bool HasZonaABlock => _illustratedArt && _zonaCard is not null && _zonaAtlas is { IsDisposed: false };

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
        _tutorView.PerchGroundY = 588f; // base do cartão, onde o mourão da placa e os guias humanos apoiam
        _currentMiniGame = null;
        _phase = Phase.Intro;
        _revealPop = 0f;
        _welcomeText = $"Oi, {_profile.Name}! Antes de viajar pelo Brasil, vamos fazer uma pequena aventura para eu conhecer o que você já sabe. Não tem problema errar — é só brincar!";
        Services.Sfx.SetMusicTheme(Services.ActivePreferredTheme);
        PrepareArt();

        Services.Speech.Speak(
            $"Oi, {_profile.Name}! Antes de viajar pelo Brasil, vamos fazer uma pequena aventura para eu conhecer o que você já sabe!",
            interrupt: true);
    }

    public override void Exit()
    {
        Services.Speech.Stop();
        _zonaCard = null;
        _zonaAtlas = null;
        _zonaResident = false;
        MiniGameStageArt.Release(Services.ToonAtlases);
        if (ReferenceEquals(Art.IconLibrary.ActiveLexicon, Services.LexiconIcons))
            Art.IconLibrary.ActiveLexicon = null;
        Services.LexiconIcons.Release();
    }

    private void PrepareArt()
    {
        if (!_illustratedArt)
            return;

        var profile = Services.QualityManager.ActiveProfile;
        _kit.Prepare(profile);
        PrepareZonaABlock(profile);
    }

    private void PrepareZonaABlock(GraphicsQualityProfile profile)
    {
        var library = Services.ToonAtlases;
        if (!_zonaMarginsRead)
        {
            _zonaMarginsRead = true;
            var slices = IllustratedUiKit.TryReadSlices(library.AtlasDirectory, MiniGameStageArt.ZonaAContext);
            if (slices is not null && slices.TryGetValue(MiniGameStageArt.ZonaARegion, out var m))
                _zonaMargins = m;
        }

        if (_zonaMargins is not { } margins)
            return;

        var resident = library.TryGetAtlas(MiniGameStageArt.ZonaAContext, out var atlas);
        var evicted = _zonaResident && !resident;
        if (!_zonaLoadTried || evicted || profile.Level != _zonaLevel)
        {
            _zonaLoadTried = true;
            _zonaLevel = profile.Level;
            resident = library.Load(MiniGameStageArt.ZonaAContext, profile.ToToonRenderProfile(), profile.WorldRenderScale).IsLoaded
                && library.TryGetAtlas(MiniGameStageArt.ZonaAContext, out atlas);
        }

        _zonaResident = resident;
        if (!resident || atlas is not { IsDisposed: false })
        {
            _zonaAtlas = null;
            _zonaCard = null;
        }
        else if (!ReferenceEquals(atlas, _zonaAtlas))
        {
            _zonaAtlas = atlas;
            _zonaCard = atlas.TryGetRegion(MiniGameStageArt.ZonaARegion, out var region)
                ? new NineSliceSprite(atlas, region, margins)
                : null;
        }
    }

    private void DrawZonaASurface(Rectangle rect)
    {
        if (!Raylib.IsWindowReady())
            return;

        if (HasZonaABlock && _zonaCard is { } skin)
        {
            skin.Draw(rect, Color.White);
            return;
        }

        ToonShapes.InkRoundedRect(rect, 0.20f, ToonPalette.ReadBackground, 2.2f);
    }

    protected override void OnUpdate(float dt)
    {
        PrepareArt();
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
        if (_profile is null || _session is null || !Raylib.IsWindowReady()) return;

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
        var illustrated = IsIllustrated;
        var motionAmp = Services.QualityManager.ActiveProfile.VisualComfortModeActive
            ? 0f
            : Math.Clamp(Services.QualityManager.ActiveProfile.MotionAmplitude, 0f, 1f);
        if (Raylib.IsWindowReady())
        {
            Services.Backdrop.Draw(Services.ActivePreferredTheme, Services.QualityManager.ActiveProfile, Time * motionAmp);
            Raylib.DrawRectangle(0, 0, VirtualScreen.Width, VirtualScreen.Height, ToonPalette.ReadBackground.WithAlpha(0.45f));
        }

        // Botão discreto de educador para pular/encerrar
        var skipRect = new Rectangle(976f, 20f, 276f, 48f);
        var skipClicked = illustrated
            ? _kit.Button(skipRect, "ui_btn_option_wood_idle", "Pular / Encerrar agora", 16f, ToonPalette.ReadText)
            : ToonUiKit.LabelButton(skipRect, "Pular / Encerrar agora", ToonButtonStyle.Wood, Time, fontSize: 16.5f, motionAmplitude: motionAmp);
        if (skipClicked)
        {
            Services.Sfx.Play(SfxId.Click);
            FinishPlacement();
            return;
        }

        // Painel principal ilustrado em pergaminho/madeira + interior creme de leitura Zona A (#FBF5E6)
        var card = new Rectangle(150f, 86f, 980f, 514f);
        if (illustrated)
        {
            _kit.Panel("ui_frame_panel_parchment_reward", card, Color.White);
            IllustratedUiKit.ReadingSurface(card, 22f, 20f, 16f);

            var ribbon = new Rectangle(card.X + 168f, card.Y + 18f, card.Width - 336f, 68f);
            _kit.Panel("ui_banner_ribbon_gold", ribbon, Color.White);
            IllustratedUiKit.Centered("Aventura de Boas-Vindas!", new Rectangle(ribbon.X + 42f, ribbon.Y + 6f, ribbon.Width - 84f, ribbon.Height - 16f), 28f, BannerInk, bold: true);
        }
        else if (Raylib.IsWindowReady())
        {
            ToonUiKit.WoodPanel(card, readingSurface: true);
            var header = new Rectangle(card.X + 34f, card.Y + 26f, card.Width - 68f, 64f);
            ToonShapes.InkRoundedRect(header, 0.40f, ToonPalette.CreamPanel, 2.2f);
            Text.DrawInRect("Aventura de Boas-Vindas!", header, 34f, ToonPalette.ReadText, bold: true);
        }

        // Botão de áudio infantil
        var mutedIntro = !Services.Speech.Enabled;
        var speakClicked = illustrated
            ? _kit.Button(new Rectangle(card.X + 44f, card.Y + 28f, 52f, 52f), "ui_btn_round_speaker_blue_idle", string.Empty, 16f, Color.White)
            : Raylib.IsWindowReady() && Widgets.SpeakerButton(new Vector2(card.X + 76f, card.Y + 58f), 26f, Services.Speech.IsSpeaking, Services.QualityManager.ActiveProfile.VisualComfortModeActive ? 0f : Time, muted: mutedIntro);
        if (speakClicked)
        {
            Services.Sfx.Play(SfxId.Click);
            if (mutedIntro) Services.ToggleNarration();
            Services.Speech.Speak(
                $"Oi, {_profile!.Name}! Antes de viajar pelo Brasil, vamos fazer uma pequena aventura para eu conhecer o que você já sabe!",
                interrupt: true);
        }

        // Guia Rig 2D pousado na placa lateral (Lalá / Lucas / Bia)
        if (Raylib.IsWindowReady())
        {
            _tutorView.Draw(
                Services.Speech.Persona,
                Services.Speech.IsSpeaking ? MascotMood.Talking : MascotMood.Happy,
                Time,
                Services.Speech.CurrentSpeechAmplitude,
                feedbackBanner: null);

            // Bloco creme Zona A (typo_zona_a 9-slice quando disponível, sempre #FBF5E6 + Lexend 1.0x)
            var bubble = new Rectangle(456f, 198f, 624f, 204f);
            if (illustrated && HasZonaABlock)
            {
                DrawZonaASurface(bubble);
                ToonZoneA.DrawBalloonText(bubble, _welcomeText, 22.5f);
            }
            else
            {
                ToonZoneA.SpeechBalloon(
                    bubble,
                    new Vector2(408f, 326f),
                    _welcomeText,
                    fontSize: 22.5f);
            }
        }

        // CTA verde (>= 96 px altura infantil, tinta escura #2B2B2B — nunca branco sobre verde!)
        var startRect = new Rectangle(495f, 454f, 400f, 96f);
        var startClicked = illustrated
            ? _kit.Button(startRect, "ui_btn_rope_green_wide_idle", "Começar!", 32f, ToonPalette.ReadText)
            : ToonUiKit.LabelButton(startRect, "Começar!", ToonButtonStyle.ActionGreen, Time, fontSize: 34f, motionAmplitude: motionAmp);
        if (startClicked)
        {
            Services.Sfx.Play(SfxId.Sparkle);
            _phase = Phase.Playing;
            LoadCurrentExercise();
        }
    }

    private void DrawPlaying()
    {
        _currentMiniGame?.Draw();

        var motionAmp = Services.QualityManager.ActiveProfile.VisualComfortModeActive
            ? 0f
            : Math.Clamp(Services.QualityManager.ActiveProfile.MotionAmplitude, 0f, 1f);
        var currentNum = Math.Min(_session!.Answered + 1, Math.Max(1, _session.MaxItems));
        if (LessonHudKit.DrawPlacementTopBar(currentNum, _session.MaxItems, Time, motionAmp))
        {
            Services.Sfx.Play(SfxId.Click);
            FinishPlacement();
        }
    }

    private void DrawComplete()
    {
        var illustrated = IsIllustrated;
        var motionAmp = Services.QualityManager.ActiveProfile.VisualComfortModeActive
            ? 0f
            : Math.Clamp(Services.QualityManager.ActiveProfile.MotionAmplitude, 0f, 1f);
        if (Raylib.IsWindowReady())
        {
            Services.Backdrop.Draw(Services.ActivePreferredTheme, Services.QualityManager.ActiveProfile, Time * motionAmp);
            Raylib.DrawRectangle(0, 0, VirtualScreen.Width, VirtualScreen.Height, ToonPalette.ReadBackground.WithAlpha(0.45f));
        }

        var scale = Math.Clamp(_revealPop, 0.25f, 1.03f);
        var cardW = 940f * scale;
        var cardH = 524f * scale;
        var card = new Rectangle((VirtualScreen.Width - cardW) * 0.5f, ((VirtualScreen.Height - cardH) * 0.5f) - 26f, cardW, cardH);

        if (illustrated)
        {
            _kit.Panel("ui_frame_panel_parchment_reward", card, Color.White);
            IllustratedUiKit.ReadingSurface(card, 22f, 20f, 16f);
        }
        else if (Raylib.IsWindowReady())
        {
            ToonUiKit.WoodPanel(card, readingSurface: true);
        }

        if (_revealPop < 0.65f) return;

        if (illustrated)
        {
            var ribbon = new Rectangle(card.X + 160f, card.Y + 14f, card.Width - 320f, 68f);
            _kit.Panel("ui_banner_ribbon_gold", ribbon, Color.White);
            IllustratedUiKit.Centered("Aventura Concluída!", new Rectangle(ribbon.X + 42f, ribbon.Y + 6f, ribbon.Width - 84f, ribbon.Height - 16f), 30f, BannerInk, bold: true);
        }
        else
        {
            Text.DrawCentered("Aventura Concluída!", new Vector2(640f, card.Y + 56f), 42f, ToonPalette.ReadText, bold: true);
        }

        if (Raylib.IsWindowReady())
        {
            // Guia Rig 2D em Vitória!
            _tutorView.Draw(
                Services.Speech.Persona,
                MascotMood.Celebrating,
                Time,
                Services.Speech.CurrentSpeechAmplitude,
                feedbackBanner: null);
        }

        // Caixa do título de explorador
        var badgeCard = new Rectangle(card.X + 305f, card.Y + 112f, card.Width - 348f, 166f);
        if (illustrated)
        {
            _kit.Panel("ui_frame_card_inset_cream", badgeCard, Color.White);
            _kit.Image("ui_treasure_star", new Rectangle(badgeCard.X + 24f, badgeCard.Y + 48f, 68f, 68f), Color.White);
        }
        else if (Raylib.IsWindowReady())
        {
            ToonShapes.InkRoundedRect(badgeCard, 0.16f, ToonPalette.GoldLight.WithAlpha(0.35f), 2.8f);
            ToonShapes.InkStar(new Vector2(badgeCard.X + 58f, badgeCard.Y + 83f), 32f, ToonPalette.Star, Time * 18f * motionAmp);
        }

        Text.Draw("Seu título de explorador:", badgeCard.X + 108f, badgeCard.Y + 26f, 20f, Theme.TextSoft, bold: true);
        Text.Draw(_resultLevel.ChildTitle(), badgeCard.X + 108f, badgeCard.Y + 62f, 30f, ToonPalette.ReadText, bold: true);
        Text.Draw(_stageLine, badgeCard.X + 108f, badgeCard.Y + 114f, 19f, Theme.TextSoft);

        var islandsBox = new Rectangle(card.X + 305f, card.Y + 298f, card.Width - 348f, 96f);
        DrawZonaASurface(islandsBox);
        Text.DrawWrapped(
            _islandsLine,
            new Vector2(islandsBox.X + 22f, islandsBox.Y + 18f),
            islandsBox.Width - 44f,
            20.5f,
            ToonPalette.ReadText,
            bold: true,
            lineSpacing: 1.35f);

        var mutedDone = !Services.Speech.Enabled;
        var doneSpeakClicked = illustrated
            ? _kit.Button(new Rectangle(card.X + card.Width - 84f, card.Y + 24f, 52f, 52f), "ui_btn_round_speaker_blue_idle", string.Empty, 16f, Color.White)
            : Raylib.IsWindowReady() && Widgets.SpeakerButton(new Vector2(card.X + card.Width - 58f, card.Y + 56f), 26f, Services.Speech.IsSpeaking, Services.QualityManager.ActiveProfile.VisualComfortModeActive ? 0f : Time, muted: mutedDone);
        if (doneSpeakClicked)
        {
            Services.Sfx.Play(SfxId.Click);
            if (mutedDone) Services.ToggleNarration();
            Services.Speech.Speak(
                $"Parabéns, {_profile!.Name}! Você é {_resultLevel.ChildTitle()}! Vamos explorar o mapa do Brasil!",
                interrupt: true);
        }

        var mapRect = new Rectangle(640f - 210f, card.Y + card.Height - 108f, 420f, 88f);
        var mapClicked = illustrated
            ? _kit.Button(mapRect, "ui_btn_rope_green_wide_idle", "Ir para o Mapa!", 28f, ToonPalette.ReadText)
            : ToonUiKit.LabelButton(mapRect, "Ir para o Mapa!", ToonButtonStyle.ActionGreen, Time, fontSize: 30f, motionAmplitude: motionAmp);
        if (mapClicked)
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

        if (Services.QualityManager.ActiveProfile.VisualComfortModeActive)
        {
            _revealPop = 1f;
        }
        else
        {
            _revealPop = 0f;
            Timeline.Tween(0.55f, t => _revealPop = t, Easing.OutBack);
            Particles.RainConfetti(55);
            Particles.BurstCelebration(new Vector2(640f, 320f), 42);
        }

        Services.Sfx.Play(SfxId.Fanfare);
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
