using System.Numerics;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Toon;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
using Raylib_cs;

namespace AlphaKids.Game.Tests;

/// <summary>
/// Pacote TA-04 (Zona A cartum): invariantes de leitura (cores, contraste WCAG AAA, isolamento contra pós-processo,
/// pisos tipográficos, entrelinha ≥ 1,5, alvos infantis ≥ 96 px e pílula de legenda no estilo do kit sob <c>--toon</c>).
/// </summary>
[Collection("HeadlessInput")]
public sealed class StageTA04ToonZoneATests : IDisposable
{
    public void Dispose() => Input.ResetHeadlessForTest();

    private static GameServices CreateServices(bool toonPreview) =>
        StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 404, toonPreview: toonPreview);

    [Fact]
    public void ZoneA_ColorTokensAndContrastInvariantsHoldUnderHighlightAndNormalStates()
    {
        Assert.True(ToonZoneA.VerifyColorInvariants());

        var normal = ToonZoneA.ResolveColors(highlighted: false);
        var highlighted = ToonZoneA.ResolveColors(highlighted: true);

        // O destaque de dica nível 2 fica estritamente do lado de fora: nunca altera o creme nem as cores de leitura.
        Assert.Equal(ToonPalette.ReadBackground, normal.Background);
        Assert.Equal(ToonPalette.ReadBackground, highlighted.Background);
        Assert.Equal(ToonPalette.ReadText, normal.Text);
        Assert.Equal(ToonPalette.ReadText, highlighted.Text);
        Assert.Equal(ToonPalette.ReadSyllableA, normal.SyllableA);
        Assert.Equal(ToonPalette.ReadSyllableA, highlighted.SyllableA);
        Assert.Equal(ToonPalette.ReadSyllableB, normal.SyllableB);
        Assert.Equal(ToonPalette.ReadSyllableB, highlighted.SyllableB);
        Assert.Null(normal.OuterHighlight);
        Assert.Equal(ToonPalette.Gold, highlighted.OuterHighlight);

        // Contraste real verificado contra os tokens do domínio:
        var textRatio = AccessibilityContrastAudit.ContrastRatio(ToonPaletteTokens.ReadText.Rgb, ToonPaletteTokens.ReadBackground.Rgb);
        var sylARatio = AccessibilityContrastAudit.ContrastRatio(ToonPaletteTokens.ReadSyllableA.Rgb, ToonPaletteTokens.ReadBackground.Rgb);
        var sylBRatio = AccessibilityContrastAudit.ContrastRatio(ToonPaletteTokens.ReadSyllableB.Rgb, ToonPaletteTokens.ReadBackground.Rgb);

        Assert.True(textRatio >= AccessibilityContrastAudit.WcagAaaNormalTextMin);
        Assert.True(sylARatio >= AccessibilityContrastAudit.WcagAaNormalTextMin, $"Expected SyllableA >= 4.50:1 on #FBF5E6, got {sylARatio:0.00}:1");
        Assert.True(sylBRatio >= AccessibilityContrastAudit.WcagAaNormalTextMin);
        Assert.True(ToonZoneA.CaptionPulseHz < 3.0f, "WCAG 2.3.1 proíbe pulsação > 3 Hz");
    }

    [Fact]
    public void ZoneA_RenderPassGraphStrictlyIsolatesReadingAndSubtitlesFromWorldPostProcess()
    {
        var graph = new RenderPassGraph();
        Assert.True(ToonZoneA.IsIsolatedFromWorldPostProcess(graph));
    }

    [Fact]
    public void ZoneA_TypographyFloorsEnforceArtBibleAndUxRules()
    {
        Assert.Equal(ToonZoneA.MinWordFontSize, ToonZoneA.ClampWordFontSize(22f));
        Assert.Equal(ToonZoneA.MinWordFontSize, ToonZoneA.ClampWordFontSize(float.NaN));
        Assert.Equal(60f, ToonZoneA.ClampWordFontSize(60f));

        Assert.Equal(ToonZoneA.MinSentenceFontSize, ToonZoneA.ClampSentenceFontSize(18f));
        Assert.Equal(ToonZoneA.MinSentenceFontSize, ToonZoneA.ClampSentenceFontSize(float.NaN));
        Assert.Equal(42f, ToonZoneA.ClampSentenceFontSize(42f));

        Assert.Equal(ToonZoneA.MinSentenceLineSpacing, ToonZoneA.ClampSentenceLineSpacing(1.1f));
        Assert.Equal(ToonZoneA.MinSentenceLineSpacing, ToonZoneA.ClampSentenceLineSpacing(float.NaN));
        Assert.Equal(1.65f, ToonZoneA.ClampSentenceLineSpacing(1.65f));
    }

    [Fact]
    public void ZoneA_ReadingInnerRectStaysStrictlyInsideWoodFrame()
    {
        var card = new Rectangle(240f, 180f, 800f, 220f);
        var frame = ToonUiKit.WoodFrameWidth(card);
        var inner = ToonZoneA.ReadingInnerRect(card, padding: 16f);

        Assert.True(inner.X >= card.X + frame + 16f);
        Assert.True(inner.Y >= card.Y + frame + 16f);
        Assert.True(inner.X + inner.Width <= card.X + card.Width - frame - 16f);
        Assert.True(inner.Y + inner.Height <= card.Y + card.Height - frame - 16f);
    }

    [Fact]
    public void ZoneA_WordAndSentenceCards_HeadlessReplayButtonHonors96PxChildTouchTarget()
    {
        var card = new Rectangle(300f, 220f, 680f, 180f);
        string[] syllables = ["BO", "LA"];

        // Fora da área do botão → não aciona.
        Input.SetHeadlessFrameForTest(new Vector2(320f, 300f), pressed: true, down: true);
        Assert.False(ToonZoneA.WordCard(card, syllables, showReplayButton: true));
        Assert.False(ToonZoneA.SentenceCard(card, "A bola rola na praia.", showReplayButton: true));

        // Borda do hit-slop de 96 px (raio 48 px, maior que o raio visual 32 px) → aciona!
        var frame = ToonUiKit.WoodFrameWidth(card);
        var speakerCenter = new Vector2(card.X + card.Width - frame - 42f, card.Y + (card.Height * 0.5f));
        Input.SetHeadlessFrameForTest(speakerCenter + new Vector2(0f, 44f), pressed: true, down: true);
        Assert.True(ToonZoneA.WordCard(card, syllables, showReplayButton: true));

        Input.SetHeadlessFrameForTest(speakerCenter + new Vector2(-44f, 0f), pressed: true, down: true);
        Assert.True(ToonZoneA.SentenceCard(card, "A bola rola na praia.", showReplayButton: true));

        // Balão de fala com sílabas ou texto não lança em modo headless.
        ToonZoneA.SpeechBalloon(new Rectangle(200f, 120f, 360f, 100f), new Vector2(240f, 250f), syllables: syllables);
        ToonZoneA.SpeechBalloon(new Rectangle(200f, 120f, 360f, 100f), new Vector2(240f, 250f), text: "Vamos ler devagar e com calma!");
    }

    [Fact]
    public void SubtitleOverlay_AlwaysUsesToonKitStyleAfterClassicRetirementAndSuppressesDuplicateBanner()
    {
        var legacyFlagServices = CreateServices(toonPreview: false);
        var toon = CreateServices(toonPreview: true);
        var legacyOverlay = new SubtitleOverlayRenderer();
        var toonOverlay = new SubtitleOverlayRenderer();

        legacyFlagServices.Speech.Speak("Toque na sílaba inicial!");
        toon.Speech.Speak("Toque na sílaba inicial!");

        for (var i = 0; i < 10; i++)
        {
            legacyOverlay.UpdateAndDraw(legacyFlagServices, 1f / 60f);
            toonOverlay.UpdateAndDraw(toon, 1f / 60f);
        }

        // TA-23 → TA-24: --classic aposentada, ambos usam a pílula WCAG AAA do kit Zona A
        Assert.True(legacyOverlay.LastRenderedToonKitStyle);
        Assert.True(toonOverlay.LastRenderedToonKitStyle);
        Assert.Contains("Toque na sílaba inicial!", toonOverlay.LastCaptionText, StringComparison.Ordinal);
        Assert.True(toonOverlay.LastAlpha > 0.3f);

        // Quando o minijogo ativo já exibe exatamente a mesma frase no banner, a legenda suprime duplicidade.
        toon.ActiveMinigameBannerText = "Toque na sílaba inicial!";
        for (var i = 0; i < 30; i++)
            toonOverlay.UpdateAndDraw(toon, 1f / 60f);

        Assert.Equal(0f, toonOverlay.LastAlpha, 3);
        Assert.False(toonOverlay.LastRenderedToonKitStyle);
    }

    [Theory]
    [InlineData(1, 22f)]
    [InlineData(2, 18.5f)]
    [InlineData(2, 22f)]
    [InlineData(3, 18.5f)]
    public void SpeechBalloon_GrowsUpwardOnlyWhenTheWrappedTextDoesNotFit(int lines, float fontSize)
    {
        var balloon = new Rectangle(178f, 622f, 624f, 68f);
        var textHeight = ((lines - 1) * fontSize * ToonZoneA.MinSentenceLineSpacing) + fontSize;

        var fitted = ToonZoneA.FitBalloonToLines(balloon, lines, fontSize);

        Assert.Equal(balloon.Y + balloon.Height, fitted.Y + fitted.Height, 3);
        Assert.True(fitted.Height >= textHeight + 16f, "sobra margem em cima e embaixo do texto");
        if (textHeight + 20f <= balloon.Height)
            Assert.Equal(balloon, fitted);
    }
}
