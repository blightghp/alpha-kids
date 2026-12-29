using System.Numerics;
using AlphaKids.Domain.Legal;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Animation;
using AlphaKids.Game.Art;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.Scenes;

/// <summary>
/// Animated Brazilian-themed loading transition displaying neurologically crafted literacy insights
/// (42 cards covering reading neuroscience, cognitive science, affective literacy, dyslexia science,
/// history of reading, and practical tips) framed in the illustrated <c>ui_universal</c> shell with
/// Zona A cream reading surface, Lexend AAA typography, Visual Comfort Mode respect, and 0 B/frame GC.
/// </summary>
public sealed class LoadingTransitionScene : Scene, IPaintedBackdropScene
{
    private readonly StageGuide _soaringGuide = new();

    private const float AutoCompleteSeconds = 3.8f;

    private static readonly Color BannerInk = new(96, 48, 14, 255);
    private static readonly string[] FloatingTokens = ["A", "E", "I", "O", "U", "BA", "MA", "LA", "SO", "CA"];

    private readonly IllustratedUiKit _kit;
    private readonly bool _illustratedArt;
    private readonly Func<IScene> _nextFactory;
    private readonly WorldTheme _theme;
    private readonly string _destinationLabel;
    private readonly string? _contextTag;
    private readonly bool _allowAutoAdvance;

    private LiteracyInsight _insight = null!;
    private float _progress;
    private float _cardAppear;
    private bool _pausedForReading;
    private bool _transitioned;
    private float _sparkleTimer;

    public override SubtitleDockMode SubtitleDock => SubtitleDockMode.BottomLeft;

    public override SubtitleSafeBand? SubtitleSafeArea =>
        new(20f, 616f, 374f, 76f, GrowUpward: true, MaxLines: 2);

    /// <summary>Verdadeiro quando a tela está usando a moldura ilustrada <c>ui_universal</c>.</summary>
    internal bool IsIllustrated => _illustratedArt && _kit.IsAvailable;

    /// <summary>Verdadeiro quando o cartão educativo ativo usa pictograma/medalhão ilustrado de <c>lexicon_icons</c>.</summary>
    internal bool HasIllustratedInsightIcon =>
        _illustratedArt && Services.LexiconIcons.IsAvailable
        && (Services.LexiconIcons.HasWord(_insight.IconKey) || Services.LexiconIcons.HasCategory(_insight.Category));

    public LoadingTransitionScene(
        GameServices services,
        Func<IScene> nextFactory,
        WorldTheme theme = WorldTheme.Praia,
        string destinationLabel = "Preparando sua aventura...",
        string? contextTag = "general",
        bool allowAutoAdvance = true,
        bool illustratedArt = true)
        : base(services)
    {
        _nextFactory = nextFactory ?? throw new ArgumentNullException(nameof(nextFactory));
        _theme = theme;
        _destinationLabel = destinationLabel;
        _contextTag = contextTag;
        _allowAutoAdvance = allowAutoAdvance;
        _illustratedArt = illustratedArt;
        _kit = new IllustratedUiKit(
            services.ToonAtlases,
            "ui_banner_ribbon_gold", "ui_frame_panel_parchment_reward", "ui_frame_card_inset_cream",
            "ui_btn_round_speaker_blue_idle", "ui_btn_option_wood_idle",
            "ui_btn_wood_blue_idle", "ui_btn_rope_green_wide_idle", "ui_treasure_star");
    }

    /// <summary>Convenience helper to transition cleanly through the animated neuro-literacy loading screen.</summary>
    public static void Go(
        GameServices services,
        Func<IScene> nextFactory,
        WorldTheme theme,
        string destinationLabel,
        string? contextTag = "general")
    {
        services.Scenes.Go(new LoadingTransitionScene(services, nextFactory, theme, destinationLabel, contextTag));
    }

    public override void Enter()
    {
        _progress = 0f;
        _pausedForReading = !_allowAutoAdvance;
        _transitioned = false;
        _sparkleTimer = 0f;

        PrepareArt();
        PickNextInsight();
        // Pre-decode destination biome BCF1 Shared-Decoder atlas (< 8 ms), run non-blocking Hinted GC (ADR-0015),
        // and begin smooth Brazilian music crossfade!
        Services.BiomeAtlas.EnsureBiomeLoaded(_theme, ecoMode: Services.IsEcoMode && !Services.Options.IsScreenshotMode);
        GC.Collect(2, GCCollectionMode.Optimized, blocking: false, compacting: false);
        Services.Sfx.SetMusicTheme(_theme);

        if (Services.QualityManager.ActiveProfile.VisualComfortModeActive)
        {
            _cardAppear = 1f;
        }
        else
        {
            _cardAppear = 0f;
            Timeline.Tween(0.55f, t => _cardAppear = t, Easing.OutBack, delaySeconds: 0.05f);
        }

        Services.Sfx.Play(SfxId.Sparkle);
    }

    public override void Exit()
    {
        Services.Speech.Stop();
        if (ReferenceEquals(IconLibrary.ActiveLexicon, Services.LexiconIcons))
            IconLibrary.ActiveLexicon = null;
        Services.LexiconIcons.Release();
    }

    private void PrepareArt()
    {
        if (_illustratedArt)
        {
            _kit.Prepare(Services.QualityManager.ActiveProfile);
            Services.LexiconIcons.Prepare(Services.QualityManager.ActiveProfile);
            IconLibrary.ActiveLexicon = Services.LexiconIcons;
        }
    }

    protected override void OnUpdate(float dt)
    {
        PrepareArt();
        if (_transitioned) return;

        // Goal-gradient non-linear progress feel: smooth quick launch, steady glide, satisfying finish
        if (_progress < 1f)
        {
            var rate = _pausedForReading ? 0.55f : 1f / AutoCompleteSeconds;
            _progress = Math.Min(1f, _progress + (dt * rate));
        }

        // Emit subtle golden magic trail behind flying Lalá (paused in Visual Comfort Mode)
        var comfort = Services.QualityManager.ActiveProfile.VisualComfortModeActive;
        var motion = comfort ? 0f : Services.QualityManager.ActiveProfile.MotionAmplitude;
        if (!comfort && motion > 0f)
        {
            _sparkleTimer += dt;
            if (_sparkleTimer >= 0.14f)
            {
                _sparkleTimer = 0f;
                var lalaPos = GetFlyingLalaPos(motion);
                Particles.Emit(
                    lalaPos + new Vector2(-34f, 14f),
                    new Vector2(-42f, ((float)Services.Random.NextDouble() - 0.5f) * 32f),
                    Theme.Yellow,
                    6.5f,
                    0.7f,
                    ParticleShape.Sparkle,
                    gravity: 10f);
            }
        }

        if (_progress >= 1f && !_pausedForReading)
        {
            FinishLoading();
            return;
        }

        if (!KeyboardFocusNav.IsKeyboardMode && (Input.KeyPressed(KeyboardKey.Enter) || Input.KeyPressed(KeyboardKey.Space)) && _progress >= 0.35f)
            FinishLoading();
    }

    protected override void OnDraw()
    {
        if (!Raylib.IsWindowReady())
            return;

        var motion = Services.QualityManager.ActiveProfile.VisualComfortModeActive
            ? 0f
            : Services.QualityManager.ActiveProfile.MotionAmplitude;
        Services.Backdrop.Draw(_theme, Services.QualityManager.ActiveProfile, Time * motion);

        // Soft calm veil so editorial card stays ultra-readable on dark or bright worlds
        var darkWorld = _theme == WorldTheme.Folclore;
        if (Raylib.IsWindowReady())
        {
            Raylib.DrawRectangle(
                0,
                0,
                VirtualScreen.Width,
                VirtualScreen.Height,
                darkWorld ? new Color(18, 22, 42, 118) : ToonPalette.ReadBackground.WithAlpha(0.42f));
        }

        DrawFloatingMagicLetters(darkWorld, motion);
        DrawHeaderBanner();
        DrawInsightCard(motion);
        DrawFlyingProgressTrack(motion);

        BrandFooter.Draw(lightText: darkWorld, rightAligned: false, y: 704f);
    }

    private void DrawFloatingMagicLetters(bool darkWorld, float motion)
    {
        if (!Raylib.IsWindowReady())
            return;

        var driftTime = Time * motion;
        for (var i = 0; i < FloatingTokens.Length; i++)
        {
            var x = 84f + (i * 124f) + (MathF.Sin((driftTime * 0.9f) + (i * 1.3f)) * 18f);
            var y = 110f + ((i % 2) * 490f) + (MathF.Cos((driftTime * 1.2f) + (i * 0.9f)) * 14f);
            var col = darkWorld
                ? Theme.Yellow.WithAlpha(0.22f)
                : Theme.Primary.WithAlpha(0.14f);
            Text.DrawCentered(FloatingTokens[i], new Vector2(x, y), 30f, col, bold: true);
        }
    }

    private void DrawHeaderBanner()
    {
        if (IsIllustrated)
        {
            var ribbon = new Rectangle(286f, 16f, 708f, 68f);
            _kit.Panel("ui_banner_ribbon_gold", ribbon, Color.White);
            IllustratedUiKit.Centered(_destinationLabel, new Rectangle(ribbon.X + 46f, ribbon.Y + 6f, ribbon.Width - 92f, ribbon.Height - 16f), 22f, BannerInk, bold: true);
            return;
        }

        var pill = new Rectangle(320f, 26f, 640f, 54f);
        Shapes.DrawCard(pill, Theme.Panel.WithAlpha(0.95f), Theme.Yellow, 0.5f, 3f);
        Text.DrawInRect(_destinationLabel, pill, 22f, Theme.PrimaryDark, bold: true);
    }

    private void DrawInsightCard(float motion)
    {
        var illustrated = IsIllustrated;
        var scale = Math.Clamp(_cardAppear, 0.25f, 1.04f);
        var cardW = 1044f * Math.Min(1f, scale);
        var cardH = 388f * Math.Min(1f, scale);
        var card = new Rectangle(640f - (cardW * 0.5f), 294f - (cardH * 0.5f), cardW, cardH);

        var accent = CategoryColor(_insight.Category);
        if (illustrated)
        {
            _kit.Panel("ui_frame_panel_parchment_reward", card, Color.White);
            // Zona A creme (#FBF5E6) dentro da moldura ilustrada — contraste AAA com Lexend #2B2B2B
            IllustratedUiKit.ReadingSurface(card, 22f, 20f, 16f);
        }
        else
        {
            Shapes.DrawCard(card, ToonPalette.ReadBackground, accent, 0.08f, 3.5f, shadow: true);
        }

        if (_cardAppear < 0.55f) return;

        // Top accent ribbon inside the cream surface
        if (!illustrated && Raylib.IsWindowReady())
        {
            Raylib.DrawRectangleRounded(
                new Rectangle(card.X + 4f, card.Y + 4f, card.Width - 8f, 12f),
                0.5f,
                8,
                accent);
        }

        // Category badge pill (authority signal)
        var badgeW = MathF.Min(520f, Text.Measure(_insight.CategoryBadge, 15f, bold: true).X + 34f);
        var badgeRect = new Rectangle(card.X + 34f, card.Y + 30f, badgeW, 34f);
        if (Raylib.IsWindowReady())
        {
            Raylib.DrawRectangleRounded(badgeRect, 0.5f, 10, accent.Lighten(0.82f));
            Raylib.DrawRectangleRoundedLinesEx(badgeRect, 0.5f, 10, 2f, accent);
        }

        Text.DrawInRect(_insight.CategoryBadge, badgeRect, 15f, accent.Darken(0.24f), bold: true);

        // Top-right audio + next-card controls inside card
        bool speakClicked;
        var muted = !Services.Speech.Enabled;
        if (illustrated)
        {
            var speakRect = new Rectangle(card.X + card.Width - 78f, card.Y + 24f, 46f, 46f);
            var speakCenter = new Vector2(speakRect.X + 23f, speakRect.Y + 23f);
            _kit.Image("ui_btn_round_speaker_blue_idle", speakRect, muted ? Color.LightGray : Color.White);
            if (muted && Raylib.IsWindowReady())
                Raylib.DrawLineEx(speakCenter + new Vector2(-13f, 13f), speakCenter + new Vector2(13f, -13f), 4f, Theme.Red);
            speakClicked = Input.ClickedInCircle(speakCenter, 24f);
        }
        else
        {
            var speakCenter = new Vector2(card.X + card.Width - 46f, card.Y + 45f);
            speakClicked = Widgets.SpeakerButton(speakCenter, 24f, Services.Speech.IsSpeaking, Time * motion, accent, muted: muted);
        }

        if (speakClicked)
        {
            _pausedForReading = true;
            Services.Sfx.Play(SfxId.Click);
            if (!Services.Speech.Enabled)
                Services.ToggleNarration();
            Services.Speech.Speak($"{_insight.HookQuestion} {_insight.Body} {_insight.AlphaKidsBridge}", interrupt: true);
        }

        var nextBtn = new Rectangle(card.X + card.Width - 294f, card.Y + 26f, 206f, 42f);
        var nextClicked = illustrated
            ? _kit.Button(nextBtn, "ui_btn_option_wood_idle", "Outra Curiosidade", 15.5f, ToonPalette.ReadText)
            : Widgets.Button(nextBtn, "Outra Curiosidade", Theme.Background, Theme.PrimaryDark, fontSize: 16f, bold: true);
        if (nextClicked)
        {
            _pausedForReading = true;
            Services.Sfx.Play(SfxId.PageTurn);
            Services.Speech.Stop();
            PickNextInsight();
            if (motion > 0f)
                Particles.BurstSparkles(new Vector2(card.X + 120f, card.Y + 180f), accent, 14, 110f);
        }

        // Left illustrated medallion (visual emotional anchor — 100% pintado via lexicon_icons com fallback vetorial)
        var iconCenter = new Vector2(card.X + 122f, card.Y + 188f);
        if (Raylib.IsWindowReady())
        {
            Raylib.DrawCircleV(iconCenter, 70f, accent.Lighten(0.86f));
            Raylib.DrawCircleLinesV(iconCenter, 70f, accent.WithAlpha(0.55f));
            if (!_illustratedArt
                || (!Services.LexiconIcons.TryDrawWord(_insight.IconKey, iconCenter, 122f)
                    && !Services.LexiconIcons.TryDrawCategory(_insight.Category, iconCenter, 122f)))
            {
                var prevLex = IconLibrary.ActiveLexicon;
                if (!_illustratedArt)
                    IconLibrary.ActiveLexicon = null;
                try
                {
                    IconLibrary.Draw(_insight.IconKey, iconCenter, 102f, Time * motion);
                }
                finally
                {
                    IconLibrary.ActiveLexicon = prevLex;
                }
            }
        }

        // Right editorial content column (Curiosity Hook -> Evidence Body -> Citation — Lexend AAA on #FBF5E6)
        var textX = card.X + 220f;
        var textW = card.Width - 256f;

        var hookHeight = Text.DrawWrapped(
            _insight.HookQuestion,
            new Vector2(textX, card.Y + 78f),
            textW,
            23.5f,
            accent.Darken(0.24f),
            bold: true,
            lineSpacing: 1.24f);

        var bodyY = card.Y + 86f + hookHeight;
        var bodyHeight = Text.DrawWrapped(
            _insight.Body,
            new Vector2(textX, bodyY),
            textW,
            19f,
            ToonPalette.ReadText,
            bold: false,
            lineSpacing: 1.32f);

        Text.Draw(
            _insight.SourceCitation,
            new Vector2(textX, MathF.Min(card.Y + 266f, bodyY + bodyHeight + 4f)),
            15f,
            Theme.TextSoft,
            bold: true);

        // Ethical neuromarketing Value Bridge banner at bottom of card
        var bridgeRect = new Rectangle(card.X + 34f, card.Y + card.Height - 90f, card.Width - 68f, 66f);
        if (illustrated)
        {
            _kit.Panel("ui_frame_card_inset_cream", bridgeRect, Color.White);
            _kit.Image("ui_treasure_star", new Rectangle(bridgeRect.X + 12f, bridgeRect.Y + 16f, 34f, 34f), Color.White);
        }
        else if (Raylib.IsWindowReady())
        {
            Raylib.DrawRectangleRounded(bridgeRect, 0.25f, 10, Theme.Yellow.Lighten(0.76f));
            Raylib.DrawRectangleRoundedLinesEx(bridgeRect, 0.25f, 10, 2f, Theme.Yellow.Darken(0.08f));
            Shapes.DrawSparkle(new Vector2(bridgeRect.X + 26f, bridgeRect.Y + 33f), 13f, Theme.Orange, Time * 40f * motion);
        }

        Text.DrawWrapped(
            _insight.AlphaKidsBridge,
            new Vector2(bridgeRect.X + 52f, bridgeRect.Y + 11f),
            bridgeRect.Width - 70f,
            17f,
            ToonPalette.ReadText,
            bold: true,
            lineSpacing: 1.22f);
    }

    private void DrawFlyingProgressTrack(float motion)
    {
        var illustrated = IsIllustrated;
        var track = new Rectangle(160f, 578f, 960f, 28f);
        var easedProgress = Easing.OutQuad(_progress);

        if (Raylib.IsWindowReady())
        {
            // Track background + animated glowing fill
            Raylib.DrawRectangleRounded(track, 0.5f, 12, ToonPalette.ReadBackground.WithAlpha(0.95f));
            Raylib.DrawRectangleRoundedLinesEx(track, 0.5f, 12, 2.5f, illustrated ? ToonPalette.WoodRim : Theme.Primary.WithAlpha(0.55f));
            var fillW = MathF.Max(26f, (track.Width - 6f) * easedProgress);
            Raylib.DrawRectangleRounded(
                new Rectangle(track.X + 3f, track.Y + 3f, fillW, track.Height - 6f),
                0.5f,
                12,
                Theme.Green);

            // Little glowing star milestones along the track
            for (var i = 1; i <= 4; i++)
            {
                var mx = track.X + (track.Width * (i / 4f));
                var reached = easedProgress >= (i / 4f) - 0.02f;
                if (illustrated && reached)
                    _kit.Image("ui_treasure_star", new Rectangle(mx - 15f, track.Y - 1f, 30f, 30f), Color.White);
                else
                    Shapes.DrawStar(new Vector2(mx, track.Y + 14f), reached ? 13f : 9f, reached ? Theme.Yellow : Theme.Gray, Time * motion * (reached ? 30f : 0f));
            }

            // Lalá flying smoothly above the progress tip!
            var lalaPos = GetFlyingLalaPos(motion);
            if (!_soaringGuide.TryShowSoaring(Services, lalaPos, 0.62f, Time))
                MascotRenderer.Draw(lalaPos, 0.62f, _progress >= 1f ? MascotMood.Happy : MascotMood.Idle, Time * motion);
        }

        // Bottom controls: Pause-to-read or Continue immediately
        if (!_pausedForReading && _progress < 1f)
        {
            var pauseRect = new Rectangle(410f, 622f, 210f, 52f);
            var pauseClicked = illustrated
                ? _kit.Button(pauseRect, "ui_btn_wood_blue_idle", "Pausar leitura", 17.5f, Color.White, shadow: true)
                : Widgets.Button(pauseRect, "Pausar leitura", Theme.Panel, Theme.PrimaryDark, fontSize: 18f);
            if (pauseClicked)
            {
                _pausedForReading = true;
                Services.Sfx.Play(SfxId.Click);
            }

            var skipRect = new Rectangle(640f, 622f, 230f, 52f);
            var skipClicked = illustrated
                ? _kit.Button(skipRect, "ui_btn_rope_green_wide_idle", "Continuar >", 20f, ToonPalette.ReadText)
                : Widgets.Button(skipRect, "Continuar >", Theme.Green, Color.White, fontSize: 20f);
            if (skipClicked)
                FinishLoading();
        }
        else
        {
            var pulse = 1f + (0.025f * MathF.Sin(Time * 5f) * motion);
            var w = 320f * pulse;
            var h = 58f * pulse;
            var contRect = new Rectangle(640f - (w * 0.5f), 648f - (h * 0.5f), w, h);
            var contClicked = illustrated
                ? _kit.Button(contRect, "ui_btn_rope_green_wide_idle", "Continuar Aventura >", 21f, ToonPalette.ReadText)
                : Widgets.Button(contRect, "Continuar Aventura >", Theme.Green, Color.White, fontSize: 22f);
            if (contClicked)
                FinishLoading();
        }
    }

    private Vector2 GetFlyingLalaPos(float motion)
    {
        var eased = Easing.OutQuad(_progress);
        var x = 180f + (920f * eased);
        var y = 538f + (MathF.Sin(Time * 5.2f) * 8f * motion);
        return new Vector2(x, y);
    }

    private void PickNextInsight()
    {
        _insight = NeuroLiteracyInsights.PickContextual(
            _contextTag,
            Services.CurrentProfile,
            Services.Random,
            Services.ShownInsightIds);
    }

    private void FinishLoading()
    {
        if (_transitioned) return;
        _transitioned = true;
        Services.Sfx.Play(SfxId.Whoosh);
        Services.Scenes.Go(_nextFactory());
    }

    private static Color CategoryColor(InsightCategory category) => category switch
    {
        InsightCategory.CerebroLeitor => Theme.Primary,
        InsightCategory.CienciaDaAprendizagem => Theme.Purple,
        InsightCategory.LeituraEAfetividade => Theme.Green,
        InsightCategory.HistoriaDaLeitura => Theme.Orange,
        InsightCategory.Dislexia => Theme.Pink,
        InsightCategory.DicaAlfabetizacao => Theme.Sea,
        _ => Theme.Primary,
    };
}
