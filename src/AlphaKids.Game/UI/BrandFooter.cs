using System.Numerics;
using AlphaKids.Domain.Legal;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using Raylib_cs;

namespace AlphaKids.Game.UI;

/// <summary>
/// Discreet footer signature ("Desenvolvido por Léxikognos") placed subtly at the bottom of selected screens.
/// </summary>
public static class BrandFooter
{
    public static void Draw(bool lightText = false, bool rightAligned = false, float y = 702f)
    {
        var col = lightText
            ? Color.White.WithAlpha(0.76f)
            : Theme.TextSoft.WithAlpha(0.78f);

        if (rightAligned)
        {
            var size = Text.Measure(LegalDocuments.FooterCredit, 14f, bold: false);
            Text.Draw(LegalDocuments.FooterCredit, new Vector2(VirtualScreen.Width - size.X - 24f, y - 8f), 14f, col);
        }
        else
        {
            Text.DrawCentered(LegalDocuments.FooterCredit, VirtualScreen.Width * 0.5f, y, 14f, col);
        }
    }
}
