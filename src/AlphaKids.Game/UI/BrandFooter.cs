using System.Numerics;
using AlphaKids.Domain.Common;
using AlphaKids.Domain.Legal;
using AlphaKids.Game.Art;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using Raylib_cs;

namespace AlphaKids.Game.UI;

/// <summary>
/// Discreet footer signature ("Desenvolvido por Léxikognos") with miniature brand mark,
/// placed subtly at the bottom of selected screens.
/// </summary>
public static class BrandFooter
{
    // Composed once: the footer is drawn every frame
    private static readonly string CreditWithVersion = LegalDocuments.FooterCredit + "  •  " + AppVersionInfo.DisplayLabel;

    public static void Draw(bool lightText = false, bool rightAligned = false, float y = 702f, bool showVersion = false)
    {
        var col = lightText
            ? Color.White.WithAlpha(0.80f)
            : Theme.TextSoft.WithAlpha(0.82f);

        var credit = showVersion ? CreditWithVersion : LegalDocuments.FooterCredit;
        var textSize = Text.Measure(credit, 14f, bold: false);
        const float markSize = 14f;
        const float gap = 7f;
        var totalW = markSize + gap + textSize.X;

        var startX = rightAligned
            ? VirtualScreen.Width - totalW - 24f
            : (VirtualScreen.Width - totalW) * 0.5f;

        BrandLogoRenderer.DrawLexikognosMark(new Vector2(startX + (markSize * 0.5f), y), markSize, col);
        Text.Draw(credit, new Vector2(startX + markSize + gap, y - (textSize.Y * 0.5f)), 14f, col);
    }
}
