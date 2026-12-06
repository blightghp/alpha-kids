using System.Numerics;
using AlphaKids.Domain.Legal;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Animation;
using AlphaKids.Game.Art;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.Scenes;

/// <summary>
/// Animated Brazilian-themed loading transition displaying neurologically crafted literacy insights
/// (reading neuroscience, cognitive science of learning, affective literacy, dyslexia science,
/// history of reading, and practical tips) using ethical neuromarketing framing:
/// Curiosity Hook → Scientific/Cultural Insight → Pillar Tag → Alpha Kids Value Bridge.
/// </summary>
public sealed class LoadingTransitionScene : Scene
{
    private const float AutoCompleteSeconds = 3.8f;

    private static readonly string[] FloatingTokens = ["A", "E", "I", "O", "U", "BA", "MA", "LA", "SO", "CA"];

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

    public override SubtitleDockMode SubtitleDock => SubtitleDockMode.TopCenter;

    public LoadingTransitionScene(
        GameServices services,
        Func<IScene> nextFactory,
        WorldTheme theme = WorldTheme.Praia,
        string destinationLabel = "Preparando sua aventura...",
        string? contextTag = "general",
        bool allowAutoAdvance = true)
        : base(services)
    {
        _nextFactory = nextFactory ?? throw new ArgumentNullException(nameof(nextFactory));
        _theme = theme;
        _destinationLabel = destinationLabel;
        _contextTag = contextTag;
        _allowAutoAdvance = allowAutoAdvance;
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
        _cardAppear = 0f;
        _pausedForReading = !_allowAutoAdvance;
        _transitioned = false;
        _sparkleTimer = 0f;

        PickNextInsight();
        // Pre-decode destination biome BCF1 Shared-Decoder atlas (< 8 ms), run non-blocking Hinted GC (ADR-0015),
        // and begin smooth Brazilian music crossfade!
        Services.BiomeAtlas.EnsureBiomeLoaded(_theme, ecoMode: Services.IsEcoMode && !Services.Options.IsScreenshotMode);
        GC.Collect(2, GCCollectionMode.Optimized, blocking: false, compacting: false);
        Services.Sfx.SetMusicTheme(_theme);
        Timeline.Tween(0.55f, t => _cardAppear = t, Easing.OutBack, delaySeconds: 0.05f);
        Services.Sfx.Play(SfxId.Sparkle);
    }

    public override void Exit()
    {
        Services.Speech.Stop();
    }

    protected override void OnUpdate(float dt)
    {
        if (_transitioned) return;

        // Goal-gradient non-linear progress feel: smooth quick launch, steady glide, satisfying finish
        if (_progress < 1f)
        {
            var rate = _pausedForReading ? 0.55f : 1f / AutoCompleteSeconds;
            _progress = Math.Min(1f, _progress + (dt * rate));
        }

        // Emit subtle golden magic trail behind flying Lalá
        _sparkleTimer += dt;
        if (_sparkleTimer >= 0.14f)
        {
            _sparkleTimer = 0f;
            var lalaPos = GetFlyingLalaPos();
            Particles.Emit(
                lalaPos + new Vector2(-34f, 14f),
                new Vector2(-42f, ((float)Services.Random.NextDouble() - 0.5f) * 32f),
                Theme.Yellow,
                6.5f,
                0.7f,
                ParticleShape.Sparkle,
                gravity: 10f);
        }

        if (_progress >= 1f && !_pausedForReading)
        {
            FinishLoading();
            return;
        }

        if ((Input.KeyPressed(KeyboardKey.Enter) || Input.KeyPressed(KeyboardKey.Space)) && _progress >= 0.35f)
            FinishLoading();
    }

    protected override void OnDraw()
    {
        WorldBackgrounds.Draw(_theme, Time);

        // Soft calm veil so editorial card stays ultra-readable on dark or bright worlds
        var darkWorld = _theme == WorldTheme.Folclore;
        Raylib.DrawRectangle(
            0,
            0,
            VirtualScreen.Width,
            VirtualScreen.Height,
            darkWorld ? new Color(18, 22, 42, 110) : Theme.Background.WithAlpha(0.45f));

        DrawFloatingMagicLetters(darkWorld);
        DrawHeaderBanner();
        DrawInsightCard();
        DrawFlyingProgressTrack();

        BrandFooter.Draw(lightText: darkWorld, rightAligned: false, y: 704f);
    }

    private void DrawFloatingMagicLetters(bool darkWorld)
    {
        for (var i = 0; i < FloatingTokens.Length; i++)
        {
            var x = 84f + (i * 124f) + (MathF.Sin((Time * 0.9f) + (i * 1.3f)) * 18f);
            var y = 110f + ((i % 2) * 490f) + (MathF.Cos((Time * 1.2f) + (i * 0.9f)) * 14f);
            var col = darkWorld
                ? Theme.Yellow.WithAlpha(0.22f)
                : Theme.Primary.WithAlpha(0.14f);
            Text.DrawCentered(FloatingTokens[i], new Vector2(x, y), 30f, col, bold: true);
        }
    }

    private void DrawHeaderBanner()
    {
        var pill = new Rectangle(320f, 26f, 640f, 54f);
        Shapes.DrawCard(pill, Theme.Panel.WithAlpha(0.95f), Theme.Yellow, 0.5f, 3f);
        Text.DrawInRect(_destinationLabel, pill, 22f, Theme.PrimaryDark, bold: true);
    }

    private void DrawInsightCard()
    {
        var scale = Math.Clamp(_cardAppear, 0.25f, 1.04f);
        var cardW = 1040f * Math.Min(1f, scale);
        var cardH = 382f * Math.Min(1f, scale);
        var card = new Rectangle(640f - (cardW * 0.5f), 296f - (cardH * 0.5f), cardW, cardH);

        var accent = CategoryColor(_insight.Category);
        Shapes.DrawCard(card, Theme.Panel, accent, 0.08f, 3.5f, shadow: true);

        if (_cardAppear < 0.55f) return;

        // Top accent ribbon
        Raylib.DrawRectangleRounded(
            new Rectangle(card.X + 4f, card.Y + 4f, card.Width - 8f, 12f),
            0.5f,
            8,
            accent);

        // Category badge pill (authority signal)
        var badgeW = MathF.Min(540f, Text.Measure(_insight.CategoryBadge, 15f, bold: true).X + 34f);
        var badgeRect = new Rectangle(card.X + 28f, card.Y + 28f, badgeW, 34f);
        Raylib.DrawRectangleRounded(badgeRect, 0.5f, 10, accent.Lighten(0.82f));
        Raylib.DrawRectangleRoundedLinesEx(badgeRect, 0.5f, 10, 2f, accent);
        Text.DrawInRect(_insight.CategoryBadge, badgeRect, 15f, accent.Darken(0.22f), bold: true);

        // Top-right audio + next-card controls inside card
        var speakCenter = new Vector2(card.X + card.Width - 46f, card.Y + 45f);
        if (Widgets.SpeakerButton(speakCenter, 24f, Services.Speech.IsSpeaking, Time, accent, muted: !Services.Speech.Enabled))
        {
            _pausedForReading = true;
            Services.Sfx.Play(SfxId.Click);
            if (!Services.Speech.Enabled)
                Services.ToggleNarration();
            Services.Speech.Speak($"{_insight.HookQuestion} {_insight.Body} {_insight.AlphaKidsBridge}", interrupt: true);
        }

        var nextBtn = new Rectangle(card.X + card.Width - 284f, card.Y + 25f, 198f, 40f);
        if (Widgets.Button(nextBtn, "Outra Curiosidade", Theme.Background, Theme.PrimaryDark, fontSize: 16f, bold: true))
        {
            _pausedForReading = true;
            Services.Sfx.Play(SfxId.PageTurn);
            Services.Speech.Stop();
            PickNextInsight();
            Particles.BurstSparkles(new Vector2(card.X + 120f, card.Y + 180f), accent, 14, 110f);
        }

        // Left illustrated medallion (visual emotional anchor)
        var iconCenter = new Vector2(card.X + 114f, card.Y + 186f);
        Raylib.DrawCircleV(iconCenter, 72f, accent.Lighten(0.86f));
        Raylib.DrawCircleLinesV(iconCenter, 72f, accent.WithAlpha(0.55f));
        IconLibrary.Draw(_insight.IconKey, iconCenter, 106f, Time);

        // Right editorial content column (Curiosity Hook → Evidence Body → Citation)
        var textX = card.X + 214f;
        var textW = card.Width - 246f;

        var hookHeight = Text.DrawWrapped(
            _insight.HookQuestion,
            new Vector2(textX, card.Y + 76f),
            textW,
            24f,
            accent.Darken(0.18f),
            bold: true,
            lineSpacing: 1.24f);

        var bodyY = card.Y + 84f + hookHeight;
        var bodyHeight = Text.DrawWrapped(
            _insight.Body,
            new Vector2(textX, bodyY),
            textW,
            19f,
            Theme.Text,
            bold: false,
            lineSpacing: 1.32f);

        Text.Draw(
            _insight.SourceCitation,
            new Vector2(textX, MathF.Min(card.Y + 266f, bodyY + bodyHeight + 4f)),
            15f,
            Theme.TextSoft,
            bold: true);

        // Ethical neuromarketing Value Bridge banner at bottom of card
        var bridgeRect = new Rectangle(card.X + 28f, card.Y + card.Height - 86f, card.Width - 56f, 66f);
        Raylib.DrawRectangleRounded(bridgeRect, 0.25f, 10, Theme.Yellow.Lighten(0.76f));
        Raylib.DrawRectangleRoundedLinesEx(bridgeRect, 0.25f, 10, 2f, Theme.Yellow.Darken(0.08f));
        Shapes.DrawSparkle(new Vector2(bridgeRect.X + 26f, bridgeRect.Y + 33f), 13f, Theme.Orange, Time * 40f);
        Text.DrawWrapped(
            _insight.AlphaKidsBridge,
            new Vector2(bridgeRect.X + 48f, bridgeRect.Y + 11f),
            bridgeRect.Width - 66f,
            17f,
            Theme.Text,
            bold: true,
            lineSpacing: 1.22f);
    }

    private void DrawFlyingProgressTrack()
    {
        var track = new Rectangle(160f, 578f, 960f, 28f);
        var easedProgress = Easing.OutQuad(_progress);

        // Track background + animated glowing fill
        Raylib.DrawRectangleRounded(track, 0.5f, 12, Theme.Panel.WithAlpha(0.92f));
        Raylib.DrawRectangleRoundedLinesEx(track, 0.5f, 12, 2.5f, Theme.Primary.WithAlpha(0.55f));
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
            Shapes.DrawStar(new Vector2(mx, track.Y + 14f), reached ? 13f : 9f, reached ? Theme.Yellow : Theme.Gray, Time * (reached ? 30f : 0f));
        }

        // Lalá flying smoothly above the progress tip!
        var lalaPos = GetFlyingLalaPos();
        MascotRenderer.Draw(lalaPos, 0.62f, _progress >= 1f ? MascotMood.Happy : MascotMood.Idle, Time);

        // Bottom controls: Pause-to-read or Continue immediately
        if (!_pausedForReading && _progress < 1f)
        {
            var pauseRect = new Rectangle(410f, 622f, 210f, 52f);
            if (Widgets.Button(pauseRect, "Pausar leitura", Theme.Panel, Theme.PrimaryDark, fontSize: 18f))
            {
                _pausedForReading = true;
                Services.Sfx.Play(SfxId.Click);
            }

            var skipRect = new Rectangle(640f, 622f, 230f, 52f);
            if (Widgets.Button(skipRect, "Continuar >", Theme.Green, Color.White, fontSize: 20f))
                FinishLoading();
        }
        else
        {
            var pulse = 1f + (0.025f * MathF.Sin(Time * 5f));
            var w = 310f * pulse;
            var h = 58f * pulse;
            var contRect = new Rectangle(640f - (w * 0.5f), 648f - (h * 0.5f), w, h);
            if (Widgets.Button(contRect, "Continuar Aventura >", Theme.Green, Color.White, fontSize: 22f))
                FinishLoading();
        }
    }

    private Vector2 GetFlyingLalaPos()
    {
        var eased = Easing.OutQuad(_progress);
        var x = 180f + (920f * eased);
        var y = 538f + (MathF.Sin(Time * 5.2f) * 8f);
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
