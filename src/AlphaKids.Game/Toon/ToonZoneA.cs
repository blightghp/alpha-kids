using System.Numerics;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Toon;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using Raylib_cs;

namespace AlphaKids.Game.Toon;

/// <summary>Cores resolvidas de um componente de leitura da Zona A — sempre invariantes, com ou sem destaque externo.</summary>
/// <param name="Background">Fundo de leitura (<c>#FBF5E6</c> — <see cref="ToonPaletteTokens.ReadBackground"/>).</param>
/// <param name="Text">Texto de leitura (<c>#2B2B2B</c> — <see cref="ToonPaletteTokens.ReadText"/>).</param>
/// <param name="SyllableA">Sílaba ímpar (<c>#1A66CC</c> — <see cref="ToonPaletteTokens.ReadSyllableA"/>, contraste ≥ 5,0:1 em <c>#FBF5E6</c>).</param>
/// <param name="SyllableB">Sílaba par (<c>#C62828</c> — <see cref="ToonPaletteTokens.ReadSyllableB"/>).</param>
/// <param name="OuterFrame">Moldura externa de madeira (<see cref="ToonPalette.WoodFrame"/>).</param>
/// <param name="OuterHighlight">Aro externo de dica/foco (<see cref="ToonPalette.Gold"/> quando destacado; nunca invade o interior).</param>
public readonly record struct ToonZoneAColors(
    Color Background,
    Color Text,
    Color SyllableA,
    Color SyllableB,
    Color OuterFrame,
    Color? OuterHighlight);

/// <summary>
/// Componentes de leitura da <b>Zona A cartum</b> — pacote TA-04 (Bíblia de Arte Toon 2D §10, UX/UI §6).
/// Garante que cartões de leitura (moldura de madeira por fora, creme por dentro), balões com texto e legendas
/// sincronizadas do kit preservem integralmente as invariantes de acessibilidade para dislexia:
/// <list type="number">
///   <item>Fundo <c>#FBF5E6</c>, texto <c>#2B2B2B</c>, sílabas alternadas <c>#1A66CC</c> / <c>#C62828</c>.</item>
///   <item>Fonte Lexend em escala nativa 1,0×, alinhamento à esquerda em frases (nunca justificado) e entrelinha ≥ 1,5.</item>
///   <item>Superfície estática durante a leitura: zero linha fervendo, zero tremor, zero pós-processo (<c>Pass 4/5</c> estritamente após <c>Pass 3.5</c>).</item>
///   <item>Alvos interativos infantis (ex.: botão de áudio "ouvir de novo") com diâmetro de toque ≥ 96 px.</item>
/// </list>
/// </summary>
public static class ToonZoneA
{
    /// <summary>Tamanho mínimo de fonte para palavras e sílabas isoladas na Zona A (UX/UI §6).</summary>
    public const float MinWordFontSize = 48f;

    /// <summary>Tamanho mínimo de fonte para frases de leitura na Zona A (UX/UI §6).</summary>
    public const float MinSentenceFontSize = 36f;

    /// <summary>Tamanho mínimo de fonte para legendas sincronizadas (WCAG AAA, ≥ 18 px).</summary>
    public const float MinCaptionFontSize = 18.5f;

    /// <summary>Entrelinha mínima para frases e textos quebrados na Zona A (UX/UI §6: ≥ 1,5).</summary>
    public const float MinSentenceLineSpacing = 1.5f;

    /// <summary>Frequência máxima (Hz) do pulso suave do indicador de fala na legenda (&lt; 3 Hz — WCAG 2.3.1).</summary>
    public const float CaptionPulseHz = 1.2f;

    /// <summary>
    /// Resolve as cores de um cartão da Zona A. O interior (<see cref="ToonZoneAColors.Background"/>,
    /// <see cref="ToonZoneAColors.Text"/> e sílabas) é <b>invariante</b> mesmo sob realce de dica nível 2.
    /// </summary>
    public static ToonZoneAColors ResolveColors(bool highlighted = false) =>
        new(
            ToonPalette.ReadBackground,
            ToonPalette.ReadText,
            ToonPalette.ReadSyllableA,
            ToonPalette.ReadSyllableB,
            ToonPalette.WoodFrame,
            highlighted ? ToonPalette.Gold : null);

    /// <summary>
    /// Verifica se o grafo de passes mantém a Zona A (<see cref="RenderPassSlot.Pass4_ZoneALexend1xNative"/>) e as
    /// legendas (<see cref="RenderPassSlot.Pass5_SubtitlesAndTelemetry"/>) estritamente após o pós-processo de mundo
    /// (<see cref="RenderPassSlot.Pass3_5_OptionalWorldPostProcess"/>).
    /// </summary>
    public static bool IsIsolatedFromWorldPostProcess(RenderPassGraph graph)
    {
        ArgumentNullException.ThrowIfNull(graph);
        var postIdx = Array.IndexOf(RenderPassGraph.CanonicalPassOrder, RenderPassSlot.Pass3_5_OptionalWorldPostProcess);
        var zoneAIdx = Array.IndexOf(RenderPassGraph.CanonicalPassOrder, RenderPassSlot.Pass4_ZoneALexend1xNative);
        var subIdx = Array.IndexOf(RenderPassGraph.CanonicalPassOrder, RenderPassSlot.Pass5_SubtitlesAndTelemetry);
        return graph.ZoneAIsolatedFromWorldPostProcess && postIdx >= 0 && zoneAIdx > postIdx && subIdx > zoneAIdx;
    }

    /// <summary>
    /// Verifica se todos os pares cromáticos da Zona A cumprem os mínimos WCAG 2.1 e BDA (fundo suave não branco).
    /// </summary>
    public static bool VerifyColorInvariants()
    {
        var bg = ToonPaletteTokens.ReadBackground.Rgb;
        var fg = ToonPaletteTokens.ReadText.Rgb;
        var sylA = ToonPaletteTokens.ReadSyllableA.Rgb;
        var sylB = ToonPaletteTokens.ReadSyllableB.Rgb;

        // Sílabas coloridas na Zona A cumprem WCAG AA (>= 4,50:1) mesmo em corpo normal sobre #FBF5E6 (#1A66CC = 5,06:1; #C62828 = 5,32:1).
        return bg == 0xFBF5E6u
            && fg == 0x2B2B2Bu
            && sylA == 0x1A66CCu
            && sylB == 0xC62828u
            && AccessibilityContrastAudit.IsDyslexiaSoftBackground(bg)
            && AccessibilityContrastAudit.ContrastRatio(fg, bg) >= AccessibilityContrastAudit.WcagAaaNormalTextMin
            && AccessibilityContrastAudit.ContrastRatio(sylA, bg) >= AccessibilityContrastAudit.WcagAaNormalTextMin
            && AccessibilityContrastAudit.ContrastRatio(sylB, bg) >= AccessibilityContrastAudit.WcagAaNormalTextMin;
    }

    /// <summary>
    /// Área útil estática de leitura dentro de um cartão <see cref="ToonUiKit.WoodPanel"/>, descontando a moldura de
    /// madeira, o contorno de tinta interno e <paramref name="padding"/>.
    /// </summary>
    public static Rectangle ReadingInnerRect(Rectangle cardRect, float padding = 14f)
    {
        var frame = ToonUiKit.WoodFrameWidth(cardRect);
        var pad = MathF.Max(0f, padding);
        var inset = frame + pad;
        return new Rectangle(
            cardRect.X + inset,
            cardRect.Y + inset,
            MathF.Max(0f, cardRect.Width - (2f * inset)),
            MathF.Max(0f, cardRect.Height - (2f * inset)));
    }

    /// <summary>Garante o piso tipográfico de palavras/sílabas na Zona A (≥ 48 px).</summary>
    public static float ClampWordFontSize(float fontSize) =>
        float.IsNaN(fontSize) || fontSize < MinWordFontSize ? MinWordFontSize : fontSize;

    /// <summary>Garante o piso tipográfico de frases na Zona A (≥ 36 px).</summary>
    public static float ClampSentenceFontSize(float fontSize) =>
        float.IsNaN(fontSize) || fontSize < MinSentenceFontSize ? MinSentenceFontSize : fontSize;

    /// <summary>Garante a entrelinha mínima de frases na Zona A (≥ 1,5).</summary>
    public static float ClampSentenceLineSpacing(float lineSpacing) =>
        float.IsNaN(lineSpacing) || lineSpacing < MinSentenceLineSpacing ? MinSentenceLineSpacing : lineSpacing;

    /// <summary>
    /// Cartão de leitura de palavra/sílabas: moldura de madeira por fora, creme invariante (<c>#FBF5E6</c>) por dentro,
    /// Lexend estática com sílabas alternadas (<c>#1A66CC</c>/<c>#C62828</c>) e opção de botão de áudio infantil (≥ 96 px).
    /// Retorna <c>true</c> quando o botão de áudio opcional é acionado.
    /// </summary>
    public static bool WordCard(
        Rectangle rect,
        IReadOnlyList<string> syllables,
        float fontSize = MinWordFontSize,
        bool colorSyllables = true,
        bool highlighted = false,
        bool showReplayButton = false,
        float time = 0f,
        float motionAmplitude = 1f)
    {
        ArgumentNullException.ThrowIfNull(syllables);
        var colors = ResolveColors(highlighted);
        var size = ClampWordFontSize(fontSize);
        var inner = ReserveReplayButtonArea(ReadingInnerRect(rect), rect, showReplayButton, out var speakerCenter, out var speakerRadius);

        if (Raylib.IsWindowReady())
        {
            DrawOuterHighlightIfAny(rect, colors.OuterHighlight);
            ToonUiKit.WoodPanel(rect, readingSurface: true);

            if (syllables.Count > 0 && inner.Width > 0f && inner.Height > 0f)
            {
                var textCenter = new Vector2(inner.X + (inner.Width * 0.5f), inner.Y + (inner.Height * 0.5f));
                Text.DrawSyllablesCentered(syllables, textCenter, size, colorSyllables, colors.Text, bold: true);
            }
        }

        if (!showReplayButton)
            return false;

        if (!Raylib.IsWindowReady())
            return Input.ClickedInCircle(speakerCenter, ToonUiKit.HitRadius(speakerRadius));

        return ToonUiKit.RoundButton(
            speakerCenter,
            speakerRadius,
            ToonButtonStyle.ActionTeal,
            ToonIcon.Speaker,
            time,
            motionAmplitude: motionAmplitude);
    }

    /// <summary>
    /// Cartão de leitura de frase/texto: moldura de madeira por fora, creme invariante por dentro, quebra à esquerda
    /// (nunca justificada) em Lexend com entrelinha ≥ 1,5 e botão opcional de áudio infantil (≥ 96 px).
    /// </summary>
    public static bool SentenceCard(
        Rectangle rect,
        string text,
        float fontSize = MinSentenceFontSize,
        bool bold = false,
        float lineSpacing = MinSentenceLineSpacing,
        bool highlighted = false,
        bool showReplayButton = false,
        float time = 0f,
        float motionAmplitude = 1f)
    {
        ArgumentNullException.ThrowIfNull(text);
        var colors = ResolveColors(highlighted);
        var size = ClampSentenceFontSize(fontSize);
        var spacing = ClampSentenceLineSpacing(lineSpacing);
        var inner = ReserveReplayButtonArea(ReadingInnerRect(rect), rect, showReplayButton, out var speakerCenter, out var speakerRadius);

        if (Raylib.IsWindowReady())
        {
            DrawOuterHighlightIfAny(rect, colors.OuterHighlight);
            ToonUiKit.WoodPanel(rect, readingSurface: true);

            if (!string.IsNullOrWhiteSpace(text) && inner.Width > 0f && inner.Height > 0f)
                DrawWrappedInRect(inner, text, size, colors.Text, bold, spacing);
        }

        if (!showReplayButton)
            return false;

        if (!Raylib.IsWindowReady())
            return Input.ClickedInCircle(speakerCenter, ToonUiKit.HitRadius(speakerRadius));

        return ToonUiKit.RoundButton(
            speakerCenter,
            speakerRadius,
            ToonButtonStyle.ActionTeal,
            ToonIcon.Speaker,
            time,
            motionAmplitude: motionAmplitude);
    }

    /// <summary>
    /// Balão de fala da Zona A com suporte a palavra silabada ou frase quebrada à esquerda sobre fundo <c>#FBF5E6</c>.
    /// </summary>
    public static void SpeechBalloon(
        Rectangle rect,
        Vector2 tailTip,
        string? text = null,
        float fontSize = 26f,
        IReadOnlyList<string>? syllables = null,
        bool colorSyllables = true)
    {
        var hasSyllables = syllables is { Count: > 0 };
        var hasText = !string.IsNullOrWhiteSpace(text);
        var fill = hasSyllables || hasText ? ToonPalette.ReadBackground : ToonPalette.CreamPanel;

        if (!Raylib.IsWindowReady())
            return;

        ToonUiKit.DrawSpeechBalloonShape(rect, tailTip, fill);

        if (hasSyllables)
        {
            var center = new Vector2(rect.X + (rect.Width * 0.5f), rect.Y + (rect.Height * 0.5f));
            Text.DrawSyllablesCentered(syllables!, center, MathF.Max(24f, fontSize), colorSyllables, ToonPalette.ReadText, bold: true);
        }
        else if (hasText)
        {
            DrawBalloonText(rect, text!, fontSize);
        }
    }

    private const float BalloonPadX = 22f;
    private const float BalloonPadY = 10f;

    /// <summary>Balão que cresce para cima quando o texto quebrado não cabe; a base fica onde está.</summary>
    internal static Rectangle FitBalloon(Rectangle rect, string text, float fontSize) =>
        FitBalloonToLines(rect, Text.WrapLines(text, rect.Width - (2f * BalloonPadX), fontSize, bold: true).Count, fontSize);

    internal static Rectangle FitBalloonToLines(Rectangle rect, int lineCount, float fontSize)
    {
        var needed = ((lineCount - 1) * fontSize * MinSentenceLineSpacing) + fontSize + (2f * BalloonPadY);
        return needed <= rect.Height ? rect : rect with { Y = rect.Y + rect.Height - needed, Height = needed };
    }

    /// <summary>Desenha o texto interno de um balão de fala: centralizado se couber numa linha; quebrado à esquerda se multilinha.</summary>
    internal static void DrawBalloonText(Rectangle rect, string text, float fontSize)
    {
        if (!Raylib.IsWindowReady() || string.IsNullOrWhiteSpace(text))
            return;

        const float padX = BalloonPadX;
        const float padY = BalloonPadY;
        var inner = new Rectangle(
            rect.X + padX,
            rect.Y + padY,
            MathF.Max(1f, rect.Width - (2f * padX)),
            MathF.Max(1f, rect.Height - (2f * padY)));

        var lines = Text.WrapLines(text, inner.Width, fontSize, bold: true);
        if (lines.Count <= 1)
        {
            Text.DrawInRect(text, rect, fontSize, ToonPalette.ReadText, bold: true);
            return;
        }

        DrawLinesLeftAlignedVerticallyCentered(inner, lines, fontSize, ToonPalette.ReadText, bold: true, MinSentenceLineSpacing);
    }

    /// <summary>Desenha texto quebrado à esquerda (nunca justificado), centralizado verticalmente dentro de <paramref name="inner"/>.</summary>
    internal static void DrawWrappedInRect(
        Rectangle inner,
        string text,
        float fontSize,
        Color color,
        bool bold,
        float lineSpacing)
    {
        if (!Raylib.IsWindowReady() || string.IsNullOrWhiteSpace(text) || inner.Width <= 0f)
            return;

        var spacing = ClampSentenceLineSpacing(lineSpacing);
        var lines = Text.WrapLines(text, inner.Width, fontSize, bold);
        DrawLinesLeftAlignedVerticallyCentered(inner, lines, fontSize, color, bold, spacing);
    }

    /// <summary>
    /// Pílula de legenda sincronizada (closed-caption WCAG AAA) no estilo do kit PR-G3: aro de madeira com tinta sépia,
    /// superfície interna em creme de leitura (<c>#FBF5E6</c>, contraste 14,1:1 com <c>#2B2B2B</c>), Lexend estática e
    /// indicador de locução suave (&lt; 3 Hz; estático no modo conforto).
    /// </summary>
    internal static void DrawKitCaptionPill(
        Rectangle rect,
        IReadOnlyList<string> lines,
        float fontSize,
        float lineHeight,
        float padY,
        float alpha,
        bool speaking,
        bool comfortMode,
        float elapsedSeconds)
    {
        if (!Raylib.IsWindowReady() || lines.Count == 0)
            return;

        var a = Math.Clamp(alpha, 0f, 1f);
        var size = MathF.Max(MinCaptionFontSize, fontSize);
        var ink = ToonShapes.InkWidth(rect.Height);

        ToonShapes.DropShadow(
            new Vector2(rect.X + (rect.Width * 0.5f), rect.Y + rect.Height + 3f),
            rect.Width * 0.46f,
            MathF.Max(5f, rect.Height * 0.14f),
            a);

        ToonShapes.InkRoundedRect(rect, 0.46f, ToonPalette.WoodRim.WithAlpha(a), ink, a);

        var rimInset = MathF.Max(4.5f, ink * 1.65f);
        var inner = new Rectangle(
            rect.X + rimInset,
            rect.Y + rimInset,
            MathF.Max(0f, rect.Width - (2f * rimInset)),
            MathF.Max(0f, rect.Height - (2f * rimInset)));
        ToonShapes.InkRoundedRect(inner, 0.42f, ToonPalette.ReadBackground.WithAlpha(a), ink * 0.6f, a);

        // Indicador de voz à esquerda: estático no modo conforto; respiração lenta (1,2 Hz < 3 Hz WCAG 2.3.1) fora dele.
        var dotCenter = new Vector2(inner.X + 16f, rect.Y + (rect.Height * 0.5f));
        if (speaking && !comfortMode)
        {
            var breath = 0.5f + (0.5f * MathF.Sin(elapsedSeconds * CaptionPulseHz * MathF.Tau));
            Raylib.DrawCircleV(dotCenter, 7.2f + (breath * 1.8f), ToonPalette.GoldLight.WithAlpha(0.45f * a));
        }

        ToonShapes.InkCircle(
            dotCenter,
            5.6f,
            (speaking ? ToonPalette.ActionTeal : ToonPalette.WoodRim).WithAlpha(a),
            MathF.Max(1.6f, ink * 0.45f));

        var textColor = ToonPalette.ReadText.WithAlpha(a);
        var textX = inner.X + 30f;
        var textY = rect.Y + padY + 1f;
        for (var i = 0; i < lines.Count; i++)
            Text.Draw(lines[i], textX, textY + (i * lineHeight), size, textColor, bold: true);
    }

    private static void DrawLinesLeftAlignedVerticallyCentered(
        Rectangle inner,
        IReadOnlyList<string> lines,
        float fontSize,
        Color color,
        bool bold,
        float lineSpacing)
    {
        if (lines.Count == 0)
            return;

        var step = fontSize * lineSpacing;
        var blockHeight = ((lines.Count - 1) * step) + fontSize;
        var startY = MathF.Max(inner.Y, inner.Y + ((inner.Height - blockHeight) * 0.5f));
        for (var i = 0; i < lines.Count; i++)
            Text.Draw(lines[i], new Vector2(inner.X, startY + (i * step)), fontSize, color, bold);
    }

    private static void DrawOuterHighlightIfAny(Rectangle rect, Color? outerHighlight)
    {
        if (outerHighlight is not { } ring)
            return;

        var pad = 5f;
        var halo = new Rectangle(rect.X - pad, rect.Y - pad, rect.Width + (2f * pad), rect.Height + (2f * pad));
        Raylib.DrawRectangleRoundedLinesEx(halo, 0.14f, 16, 4f, ring);
    }

    private static Rectangle ReserveReplayButtonArea(
        Rectangle inner,
        Rectangle cardRect,
        bool showReplayButton,
        out Vector2 speakerCenter,
        out float speakerRadius)
    {
        speakerRadius = 32f;
        if (!showReplayButton)
        {
            speakerCenter = Vector2.Zero;
            return inner;
        }

        // Reserva coluna lateral para que o botão de áudio (alvo >= 96 px) nunca cubra glifos da Zona A.
        const float reservedWidth = 84f;
        speakerCenter = new Vector2(
            cardRect.X + cardRect.Width - ToonUiKit.WoodFrameWidth(cardRect) - (reservedWidth * 0.5f),
            cardRect.Y + (cardRect.Height * 0.5f));
        return inner with { Width = MathF.Max(0f, inner.Width - reservedWidth) };
    }
}
