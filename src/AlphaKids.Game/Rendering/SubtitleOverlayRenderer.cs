using System.Numerics;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Toon;
using AlphaKids.Game.Core;
using AlphaKids.Game.Toon;
using Raylib_cs;

namespace AlphaKids.Game.Rendering;

/// <summary>Preferred non-overlapping screen dock position for global synchronized subtitles.</summary>
public enum SubtitleDockMode
{
    /// <summary>Centered near bottom margin (y ≈ 626..692), clear of brand footer at y = 704.</summary>
    BottomCenter = 0,

    /// <summary>Centered just below the top navigation/HUD strip (y ≈ 84..136).</summary>
    TopCenter = 1,

    /// <summary>Lower-right safe strip clear of Lalá's bottom-left mascot bubble during minigames.</summary>
    MinigameSafe = 2,

    /// <summary>Lower-left open whitespace (e.g., SettingsScene beside the centered Save button).</summary>
    BottomLeft = 3,

    /// <summary>Canto superior direito, acima do cartão de prêmio (ResultScene ilustrada).</summary>
    TopRight = 4,
}

/// <summary>
/// Global WCAG AAA synchronized closed-caption / subtitle overlay (Alpha Kids v2.1).
/// Renders every spoken cue from <see cref="Application.Abstractions.ISpeechService"/> in crisp,
/// dyslexia-friendly Lexend typography on a calm dark-slate translucent pill (&gt; 13:1 contrast),
/// even when voice narration is muted, without ever blocking pointer input or overlapping primary controls.
/// </summary>
public sealed class SubtitleOverlayRenderer
{
    private long _lastSequence = -1;
    private string _activeText = string.Empty;
    private float _elapsedSinceStart;
    private float _holdTimer;
    private float _alpha;

    /// <summary>Verdadeiro quando o último quadro visível usou o estilo do kit Toon 2D (Zona A, pacote TA-04).</summary>
    internal bool LastRenderedToonKitStyle { get; private set; }

    /// <summary>Último texto ativo formatado para a legenda sincronizada (para auditoria headless).</summary>
    internal string LastCaptionText { get; private set; } = string.Empty;

    /// <summary>Opacidade atual calculada da pílula de legenda.</summary>
    internal float LastAlpha => _alpha;

    public void UpdateAndDraw(GameServices services, float dt)
    {
        if (!services.SubtitlesEnabled)
        {
            _alpha = 0f;
            return;
        }

        var speech = services.Speech;
        var seq = speech.SubtitleSequence;
        var current = speech.CurrentSubtitle;

        if (seq != _lastSequence)
        {
            _lastSequence = seq;
            _activeText = current ?? string.Empty;
            _elapsedSinceStart = 0f;
            // Generous dyslexia-friendly reading hold time (~18 chars/sec, min 3.0s, max 8.0s)
            _holdTimer = string.IsNullOrEmpty(_activeText)
                ? 0f
                : Math.Clamp(2.4f + (_activeText.Length * 0.055f), 3.0f, 8.0f);
        }
        else if (string.IsNullOrEmpty(current))
        {
            // Speech.Stop() cleared subtitle explicitly — fade out gently
            _holdTimer = MathF.Min(_holdTimer, 0.25f);
        }

        if (string.IsNullOrWhiteSpace(_activeText))
        {
            _alpha = MathF.Max(0f, _alpha - (dt * 4.5f));
            return;
        }

        _elapsedSinceStart += dt;

        // Suppress duplicate caption when an active minigame is already displaying the exact same FeedbackBanner
        var activeBanner = services.ActiveMinigameBannerText;
        if (!string.IsNullOrWhiteSpace(activeBanner)
            && string.Equals(activeBanner.Trim(), _activeText.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            _alpha = MathF.Max(0f, _alpha - (dt * 6.0f));
            if (_alpha <= 0.02f)
            {
                LastRenderedToonKitStyle = false;
                LastCaptionText = string.Empty;
            }
            return;
        }

        var speaking = speech.IsSpeaking;
        if (speaking)
        {
            // Keep caption fully visible while voice speaks + 1.8 s after voice finishes
            _holdTimer = MathF.Max(_holdTimer, 1.8f);
        }
        else
        {
            _holdTimer = MathF.Max(0f, _holdTimer - dt);
        }

        var targetAlpha = _holdTimer > 0.01f ? 1f : 0f;
        var fadeSpeed = targetAlpha > _alpha ? 6.5f : 3.2f;
        _alpha += (targetAlpha - _alpha) * MathF.Min(1f, dt * fadeSpeed);

        if (_alpha <= 0.02f)
        {
            LastRenderedToonKitStyle = false;
            LastCaptionText = string.Empty;
            return;
        }

        DrawCaptionPill(services, _activeText, _alpha, speaking);
    }

    private IReadOnlyList<string>? _compactSource;
    private string[] _compact = [];

    // O canto superior direito é mais estreito e tem folga até o cartão (y = 108): uma linha a mais
    internal static int MaxCaptionLines(SubtitleDockMode dock) => dock == SubtitleDockMode.TopRight ? 3 : 2;

    // Legenda compacta (sem invadir a cena); refeita só quando o texto ou o limite de linhas muda
    internal string[] CompactCaption(IReadOnlyList<string> lines, int maxLines)
    {
        if (!ReferenceEquals(lines, _compactSource) || _compact.Length != maxLines)
        {
            _compactSource = lines;
            _compact = new string[maxLines];
            for (var i = 0; i < maxLines - 1; i++)
                _compact[i] = lines[i];

            var last = lines[maxLines - 1];
            _compact[maxLines - 1] = last.Length > 3 ? last[..Math.Min(last.Length, 74)] + "..." : last;
        }

        return _compact;
    }

    // Refeita só quando muda a voz, o áudio ligado ou a frase
    private readonly CachedText<(string Speaker, bool Voiced, string Caption)> _captionText = new(static k =>
        k.Voiced ? $"{k.Speaker}: {k.Caption}" : $"{k.Speaker} (legenda): {k.Caption}");

    private VoicePersonaDescriptor? _persona;

    private void DrawCaptionPill(GameServices services, string caption, float alpha, bool speaking)
    {
        var dock = (services.Scenes.Current as Scene)?.SubtitleDock ?? SubtitleDockMode.BottomCenter;
        var hasMinigameBanner = !string.IsNullOrWhiteSpace(services.ActiveMinigameBannerText);

        // A consulta ao catálogo aloca (LINQ no domínio): só quando a voz muda
        var selected = services.Speech.Persona;
        var persona = _persona?.Persona == selected ? _persona : _persona = VoicePersonaCatalog.Get(selected);
        var fullText = _captionText.For((persona.ShortName, services.Speech.Enabled, caption));
        var useToonKit = services.Options.ToonPreview;

        LastRenderedToonKitStyle = useToonKit;
        LastCaptionText = fullText;

        if (!Raylib.IsWindowReady())
        {
            return;
        }

        // Determine non-overlapping horizontal bounds and vertical dock anchor
        float maxPillW;
        float centerX;
        float anchorY;
        bool growUpward;

        if (dock == SubtitleDockMode.MinigameSafe)
        {
            if (hasMinigameBanner)
            {
                // Lalá's speech bubble occupies x: 162..782, y: 622..690 -> dock cleanly on bottom-right!
                maxPillW = 468f;
                centerX = 1024f;
                anchorY = 692f;
                growUpward = true;
            }
            else
            {
                // Right of Lalá (x: 168..1190, y: 626..692)
                maxPillW = 860f;
                centerX = 678f;
                anchorY = 692f;
                growUpward = true;
            }
        }
        else if (dock == SubtitleDockMode.TopCenter)
        {
            maxPillW = 860f;
            centerX = VirtualScreen.Width * 0.5f;
            anchorY = 82f;
            growUpward = false;
        }
        else if (dock == SubtitleDockMode.TopRight)
        {
            maxPillW = 620f;
            centerX = 928f;
            anchorY = 10f;
            growUpward = false;
        }
        else if (dock == SubtitleDockMode.BottomLeft)
        {
            maxPillW = 432f;
            centerX = 236f;
            anchorY = 686f;
            growUpward = true;
        }
        else
        {
            // BottomCenter (e.g., SplashScene wooden deck cleanly between Lalá & Caju, above footer at y=704)
            maxPillW = 680f;
            centerX = VirtualScreen.Width * 0.5f;
            anchorY = 692f;
            growUpward = true;
        }

        var fontSize = dock == SubtitleDockMode.BottomLeft
            ? (useToonKit ? ToonZoneA.MinCaptionFontSize : 16.5f)
            : 18.5f;
        var padX = useToonKit ? 26f : 20f;
        var padY = useToonKit ? 11f : 9f;
        var innerMaxW = maxPillW - (padX * 2f) - 24f; // 24 px reserved for speaker pulse dot on left

        var lines = Text.WrapLines(fullText, innerMaxW, fontSize, bold: false);
        var maxLines = MaxCaptionLines(dock);
        if (lines.Count > maxLines)
            lines = CompactCaption(lines, maxLines);

        var longestLineW = 0f;
        for (var i = 0; i < lines.Count; i++)
        {
            var w = Text.Measure(lines[i], fontSize, bold: false).X;
            if (w > longestLineW)
            {
                longestLineW = w;
            }
        }

        var pillW = Math.Clamp(longestLineW + (padX * 2f) + 26f, 220f, maxPillW);
        var lineH = fontSize * 1.24f;
        var pillH = (lines.Count * lineH) + (padY * 2f);
        var pillX = Math.Clamp(centerX - (pillW * 0.5f), 18f, VirtualScreen.Width - pillW - 18f);
        var pillY = growUpward ? anchorY - pillH : anchorY;

        var rect = new Rectangle(pillX, pillY, pillW, pillH);
        if (useToonKit)
        {
            var comfort = ToonRenderProfiles.FromFeatures(services.EffectiveFeatures).MotionAmplitude < 1f;
            ToonZoneA.DrawKitCaptionPill(rect, lines, fontSize, lineH, padY, alpha, speaking, comfort, _elapsedSinceStart);
            return;
        }

        // High-contrast WCAG AAA dark-slate translucent pill (#1A2133 @ 92% vs #FFFDF7 text -> ~14:1 contrast)
        var bg = new Color(26, 33, 51, (int)(236 * alpha));
        var accent = Theme.Hex(persona.AccentColorHex);
        var border = (speaking ? Theme.Yellow : accent.Lighten(0.25f)).WithAlpha(0.88f * alpha);

        // Subtle soft drop shadow
        Raylib.DrawRectangleRounded(
            new Rectangle(rect.X, rect.Y + 3f, rect.Width, rect.Height),
            0.42f,
            10,
            new Color(10, 14, 24, (int)(95 * alpha)));

        Raylib.DrawRectangleRounded(rect, 0.42f, 10, bg);
        Raylib.DrawRectangleRoundedLinesEx(rect, 0.42f, 10, 2.2f, border);

        // Animated speaking pulse indicator dot on left edge
        var dotCenter = new Vector2(rect.X + 18f, rect.Y + (rect.Height * 0.5f));
        var pulse = speaking ? 0.5f + (0.5f * MathF.Sin(_elapsedSinceStart * 11f)) : 0f;
        if (speaking)
        {
            Raylib.DrawCircleV(dotCenter, 7.5f + (pulse * 2.5f), Theme.Yellow.WithAlpha(0.32f * alpha));
        }

        Raylib.DrawCircleV(dotCenter, 4.8f, (speaking ? Theme.Yellow : accent.Lighten(0.30f)).WithAlpha(alpha));

        // Render crisp cream Lexend caption lines
        var textColor = Theme.Panel.WithAlpha(alpha);
        var textX = rect.X + 34f;
        var textY = rect.Y + padY + 1f;
        for (var i = 0; i < lines.Count; i++)
        {
            Text.Draw(lines[i], textX, textY + (i * lineH), fontSize, textColor, bold: false);
        }
    }
}
