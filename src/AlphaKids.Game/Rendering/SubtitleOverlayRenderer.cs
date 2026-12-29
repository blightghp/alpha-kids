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
/// Faixa retangular livre declarada por uma cena para ancoragem determinística da legenda WCAG AAA sem
/// sobreposição de títulos, Zona A ou botões (0 B alocados por quadro).
/// </summary>
public readonly record struct SubtitleSafeBand(
    float X,
    float Y,
    float Width,
    float Height,
    bool GrowUpward = false,
    int MaxLines = 2);

/// <summary>
/// Global WCAG AAA synchronized closed-caption / subtitle overlay (Alpha Kids v0.4.0-alpha.6 / TA-04).
/// Renders every spoken cue from <see cref="Application.Abstractions.ISpeechService"/> in crisp,
/// dyslexia-friendly Lexend typography on the Zona A warm-cream pill (#FBF5E6 / #2B2B2B, &gt; 13:1 contrast),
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

    /// <summary>Retângulo final da pílula de legenda calculado no último quadro visível (para auditoria de colisão).</summary>
    internal Rectangle LastPillRect { get; private set; }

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
        var count = Math.Max(1, Math.Min(maxLines, lines.Count));
        if (!ReferenceEquals(lines, _compactSource) || _compact.Length != count)
        {
            _compactSource = lines;
            _compact = new string[count];
            for (var i = 0; i < count - 1; i++)
                _compact[i] = lines[i];

            var last = lines[count - 1];
            var clipped = last.Length > 71 ? last[..71].TrimEnd() : last;
            _compact[count - 1] = last.Length > 3 ? clipped + "..." : last;
        }

        return _compact;
    }

    // Refeita só quando muda a voz, o áudio ligado ou a frase
    private readonly CachedText<(string Speaker, bool Voiced, string Caption)> _captionText = new(static k =>
        k.Voiced ? $"{k.Speaker}: {k.Caption}" : $"{k.Speaker} (legenda): {k.Caption}");

    private VoicePersonaDescriptor? _persona;

    /// <summary>
    /// Calcula o retângulo final da pílula de legenda respeitando <paramref name="safeArea"/> quando declarada pela cena,
    /// garantindo matematicamente que a legenda permaneça confinada dentro da faixa livre (0 B alocados).
    /// </summary>
    internal static Rectangle ComputeSafePillRect(
        SubtitleDockMode dock,
        SubtitleSafeBand? safeArea,
        bool hasMinigameBanner,
        float pillW,
        float pillH)
    {
        if (safeArea is { Width: > 40f, Height: > 24f } band)
        {
            var clampedW = Math.Clamp(pillW, MathF.Min(180f, band.Width), band.Width);
            var clampedH = MathF.Min(pillH, band.Height);
            var rx = band.X + ((band.Width - clampedW) * 0.5f);
            var ry = band.GrowUpward
                ? (band.Y + band.Height) - clampedH
                : band.Y + ((band.Height - clampedH) * 0.5f);
            rx = Math.Clamp(rx, band.X, (band.X + band.Width) - clampedW);
            ry = Math.Clamp(ry, band.Y, (band.Y + band.Height) - clampedH);
            return new Rectangle(rx, ry, clampedW, clampedH);
        }

        float maxPillW;
        float centerX;
        float anchorY;
        bool growUpward;

        if (dock == SubtitleDockMode.MinigameSafe)
        {
            if (hasMinigameBanner)
            {
                maxPillW = 468f;
                centerX = 1024f;
                anchorY = 692f;
                growUpward = true;
            }
            else
            {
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
            maxPillW = 680f;
            centerX = VirtualScreen.Width * 0.5f;
            anchorY = 692f;
            growUpward = true;
        }

        var w = Math.Clamp(pillW, 220f, maxPillW);
        var px = Math.Clamp(centerX - (w * 0.5f), 18f, VirtualScreen.Width - w - 18f);
        var py = growUpward ? anchorY - pillH : anchorY;
        return new Rectangle(px, py, w, pillH);
    }

    private void DrawCaptionPill(GameServices services, string caption, float alpha, bool speaking)
    {
        var currentScene = services.Scenes.Current;
        var dock = (currentScene as Scene)?.SubtitleDock ?? SubtitleDockMode.BottomCenter;
        var safeArea = currentScene?.SubtitleSafeArea;
        var hasMinigameBanner = !string.IsNullOrWhiteSpace(services.ActiveMinigameBannerText);

        // A consulta ao catálogo aloca (LINQ no domínio): só quando a voz muda
        var selected = services.Speech.Persona;
        var persona = _persona?.Persona == selected ? _persona : _persona = VoicePersonaCatalog.Get(selected);
        var fullText = _captionText.For((persona.ShortName, services.Speech.Enabled, caption));

        // TA-23 → TA-24: pílula de legenda WCAG AAA no estilo Toon Zona A (#FBF5E6 / #2B2B2B, 14,1:1) consolidada como caminho único
        LastRenderedToonKitStyle = true;
        LastCaptionText = fullText;

        var maxPillW = safeArea is { Width: > 40f } sa
            ? sa.Width
            : dock switch
            {
                SubtitleDockMode.MinigameSafe => hasMinigameBanner ? 468f : 860f,
                SubtitleDockMode.TopCenter => 860f,
                SubtitleDockMode.TopRight => 620f,
                SubtitleDockMode.BottomLeft => 432f,
                _ => 680f,
            };

        var fontSize = (dock == SubtitleDockMode.BottomLeft || maxPillW < 450f)
            ? ToonZoneA.MinCaptionFontSize
            : 18.5f;
        const float padX = 20f;
        const float dotReserve = 44f; // espaço à esquerda para aro + ponto indicador de fala
        var padY = safeArea is { Height: <= 68f } ? 7f : 10f;
        var maxLines = Math.Max(1, safeArea?.MaxLines ?? MaxCaptionLines(dock));
        var lineH = fontSize * 1.20f;
        var effectiveMaxLines = safeArea is { Height: > 24f } vBand
            ? Math.Max(1, Math.Min(maxLines, (int)MathF.Floor((vBand.Height - (padY * 2f)) / lineH)))
            : maxLines;

        if (!Raylib.IsWindowReady())
        {
            var estLines = Math.Clamp((int)MathF.Ceiling((fullText.Length * fontSize * 0.54f) / MathF.Max(120f, maxPillW - dotReserve - padX)), 1, effectiveMaxLines);
            var estW = MathF.Min(maxPillW, MathF.Max(220f, (fullText.Length * fontSize * 0.54f) + dotReserve + padX + 6f));
            var estH = (estLines * lineH) + (padY * 2f);
            LastPillRect = ComputeSafePillRect(dock, safeArea, hasMinigameBanner, estW, estH);
            return;
        }

        var innerMaxW = MathF.Max(120f, maxPillW - dotReserve - padX);

        var lines = Text.WrapLines(fullText, innerMaxW, fontSize, bold: true);
        if (lines.Count > effectiveMaxLines)
            lines = CompactCaption(lines, effectiveMaxLines);

        var longestLineW = 0f;
        for (var i = 0; i < lines.Count; i++)
        {
            var w = Text.Measure(lines[i], fontSize, bold: true).X;
            if (w > longestLineW)
                longestLineW = w;
        }

        var pillW = Math.Clamp(longestLineW + dotReserve + padX + 6f, MathF.Min(220f, maxPillW), maxPillW);
        var pillH = (lines.Count * lineH) + (padY * 2f);
        var rect = ComputeSafePillRect(dock, safeArea, hasMinigameBanner, pillW, pillH);
        LastPillRect = rect;

        var comfort = services.QualityManager.ActiveProfile.VisualComfortModeActive;
        ToonZoneA.DrawKitCaptionPill(rect, lines, fontSize, lineH, padY, alpha, speaking, comfort, _elapsedSinceStart);
    }
}
