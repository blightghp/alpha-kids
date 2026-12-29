using System.Numerics;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
using Raylib_cs;

namespace AlphaKids.Game.MiniGames.AdivinhaSaci;

/// <summary>
/// Peças pintadas de <c>mg_13</c>: rolos do pergaminho, o Saci que apresenta a adivinha, o botão de ouvir, as cartas de
/// resposta e os enfeites. O texto continua no creme opaco (Zona A e chapas), com a mesma letra.
/// </summary>
public sealed partial class AdivinhaSaciMiniGame
{
    private const float OopsSeconds = 1.3f;
    private const float ArtCardHeight = 196f;

    private static readonly NineSliceMargins ButtonSlices = new(46, 14, 14, 14);
    private static readonly Color InkBrown = Theme.Hex(0x633308);

    private float _oopsTimer;
    private int _chosenIndex = -1;
    private float[] _labelWidths = [];

    private static ToonSprite AnswerCardArt(MiniGameStageArt art, string? imageKey)
    {
        if (Art.IconLibrary.HasPaintedWord(imageKey))
            return art.Prop("mg_13_card_frame_blank");

        var fruit = imageKey switch
        {
            "abacaxi" => art.Prop("mg_13_card_abacaxi"),
            "banana" => art.Prop("mg_13_card_banana"),
            "caju" => art.Prop("mg_13_card_caju"),
            _ => default,
        };
        return fruit.IsAlive ? fruit : art.Prop("mg_13_card_frame_blank");
    }

    // Retângulo da carta pintada (retrato) dentro do retângulo de toque
    private static Rectangle CardFootprint(ToonSprite piece, Rectangle rect)
    {
        var size = piece.LogicalSize;
        if (size.X <= 0f || size.Y <= 0f)
            return rect;

        var scale = MathF.Min(rect.Width / size.X, ArtCardHeight / size.Y);
        var w = size.X * scale;
        var h = size.Y * scale;
        return new Rectangle(rect.X + ((rect.Width - w) * 0.5f), rect.Y + ((rect.Height - h) * 0.5f), w, h);
    }

    // Plaquinha do nome: a largura da palavra (medida uma vez), nunca mais larga que o alvo
    private float LabelPlateWidth(int index, string label, float cardWidth, float rectWidth)
    {
        if (index >= _labelWidths.Length)
            return cardWidth;

        if (_labelWidths[index] <= 0f)
            _labelWidths[index] = Text.Measure(label, 25f, bold: true).X;
        return Math.Clamp(_labelWidths[index] + 28f, cardWidth - 14f, rectWidth - 8f);
    }

    private static void DrawScrollRollers(MiniGameStageArt? art)
    {
        var scroll = art?.Prop("mg_13_scroll_riddle") ?? default;
        // Só as colunas dos rolos: o texto fica no creme da Zona A, sem as linhas do pergaminho por trás
        if (!Mg11To15ArtKit.Crop(scroll, new Rectangle(0f, 0f, 33f, 204f), new Rectangle(96f, 162f, 35f, 216f)))
            Raylib.DrawRectangleRounded(new Rectangle(102f, 168f, 24f, 202f), 0.45f, 8, ToonPalette.WoodFrame);
        if (!Mg11To15ArtKit.Crop(scroll, new Rectangle(214f, 0f, 33f, 204f), new Rectangle(1149f, 162f, 35f, 216f)))
            Raylib.DrawRectangleRounded(new Rectangle(1154f, 168f, 24f, 202f), 0.45f, 8, ToonPalette.WoodFrame);
    }

    // O Saci conta a adivinha: gira no começo e ao tocar "Ouvir", tira a carapuça sem pressa no erro, pula no acerto
    private bool DrawSaci(MiniGameStageArt? art)
    {
        if (art is null)
            return false;

        var spinning = !IsCompleting && (_saciCapSpin > 0.15f || RealTime < 0.9f);
        var celebrating = IsCompleting && !RevealedAnswer;
        ToonSprite pose;
        float height;
        if (celebrating)
        {
            // No acerto ele pula no redemoinho (a pose de comemoração da prancha o desenha com duas pernas)
            pose = art.Prop("mg_13_pose_saci_whirlwind");
            height = 156f;
        }
        else if (_oopsTimer > 0f)
        {
            pose = art.Prop("mg_13_pose_saci_tip_hat");
            height = 154f;
        }
        else if (spinning)
        {
            pose = art.Prop("mg_13_pose_saci_whirlwind");
            height = 150f;
        }
        else
        {
            pose = art.Prop("mg_13_pose_saci_show_scroll");
            height = 146f;
        }

        if (!pose.IsAlive)
            return false;

        if (spinning)
            MiniGameStageArt.DrawFit(art.Prop("mg_13_vfx_whirlwind"), new Rectangle(146f, 298f, 116f, 62f), 0.85f);

        var bob = celebrating
            ? -MathF.Abs(MathF.Sin(Time * 6f)) * 14f * Motion
            : MathF.Sin(Time * 2.4f) * 2.5f * Motion;
        return MiniGameStageArt.DrawStanding(pose, new Vector2(204f, 348f + bob), height);
    }

    private bool DrawListenButton(MiniGameStageArt? art, bool hover)
    {
        var rect = _scrollSpeakerRect;
        if (!Mg11To15ArtKit.Slice(art?.Prop("mg_13_button_ouvir") ?? default, ButtonSlices, rect))
            return false;

        Mg11To15ArtKit.Plate(new Rectangle(rect.X + 46f, rect.Y + 6f, rect.Width - 56f, rect.Height - 13f), Mg11To15ArtKit.Cream, roundness: 0.35f);
        if (hover)
            Raylib.DrawRectangleRoundedLinesEx(rect, 0.35f, 8, 3.5f, Theme.Yellow);

        var cx = rect.X + 46f + ((rect.Width - 56f) * 0.5f);
        var cy = rect.Y + (rect.Height * 0.5f);
        Text.DrawCentered("Ouvir", cx, cy - 10f, 19f, InkBrown, bold: true);
        Text.DrawCentered("adivinha", cx, cy + 10f, 19f, InkBrown, bold: true);
        return true;
    }

    // Lampião, toco e bolsa nos cantos livres de baixo; a borboleta voa perto do lampião
    private void DrawProps(MiniGameStageArt art)
    {
        MiniGameStageArt.DrawStanding(art.Prop("mg_13_prop_lantern_fireflies"), new Vector2(1214f, 566f), 112f);
        MiniGameStageArt.DrawStanding(art.Prop("mg_13_prop_hollow_stump"), new Vector2(1192f, 720f), 108f);
        MiniGameStageArt.DrawStanding(art.Prop("mg_13_prop_satchel"), new Vector2(1056f, 716f), 84f);

        var flutter = new Vector2(MathF.Sin(Time * 0.8f) * 18f, MathF.Sin(Time * 2.1f) * 9f) * Motion;
        MiniGameStageArt.DrawFit(art.Prop("mg_13_prop_butterfly"), new Rectangle(1186f + flutter.X, 408f + flutter.Y, 46f, 44f));
    }

    // Acerto: brilho nos cantos de cima da carta escolhida (sem cobrir a figura nem o nome)
    private void DrawAnswerSparkles(MiniGameStageArt? art)
    {
        if (art is null || !IsCompleting || _chosenIndex < 0 || _chosenIndex >= _cardRects.Count)
            return;

        var card = _cardRects[_chosenIndex];
        var top = new Vector2(card.X + (card.Width * 0.5f), card.Y + 20f);
        var burst = art.Prop("mg_13_vfx_sparkle_burst");
        var fade = Math.Clamp(1f - (_saciCapSpin / 1.4f), 0f, 1f);
        MiniGameStageArt.DrawFit(burst, new Rectangle(top.X - 120f, top.Y - 40f, 76f, 76f), fade);
        MiniGameStageArt.DrawFit(burst, new Rectangle(top.X + 48f, top.Y - 28f, 92f, 92f), fade, mirror: true);
    }
}
