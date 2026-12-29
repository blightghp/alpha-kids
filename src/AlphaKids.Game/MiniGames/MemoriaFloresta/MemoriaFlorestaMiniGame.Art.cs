using System.Numerics;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
using Raylib_cs;

namespace AlphaKids.Game.MiniGames.MemoriaFloresta;

/// <summary>
/// Cartas pintadas de <c>mg_12</c> (verso, figuras e papel em branco), moldura dourada do par, a Lalá das cartas e os
/// enfeites da floresta. As cartas mantêm o retângulo de toque; só o desenho usa a proporção da peça (retrato).
/// </summary>
public sealed partial class MemoriaFlorestaMiniGame
{
    private const float ArtCardWidth = 138f;
    private const float MatchCheerSeconds = 1.4f;

    private static readonly NineSliceMargins BlankSlices = new(16, 22, 16, 18);
    private static readonly NineSliceMargins FrameSlices = new(34, 34, 34, 34);

    private float _matchTimer;
    private int _matchA = -1;
    private int _matchB = -1;

    // Palavra com aquarela residente em lexicon_icons: a carta usa o papel em branco e a aquarela
    private static ToonSprite PictureArt(MiniGameStageArt art, string imageKey)
    {
        if (Art.IconLibrary.HasPaintedWord(imageKey))
            return default;

        return imageKey switch
        {
            "gato" => art.Prop("mg_12_card_picture_cat"),
            "sapo" => art.Prop("mg_12_card_picture_frog"),
            "bola" => art.Prop("mg_12_card_picture_ball"),
            "casa" => art.Prop("mg_12_card_picture_house"),
            _ => default,
        };
    }

    // Largura do desenho da carta de frente: a da peça, alargada quando a palavra não caberia (medida uma vez)
    private static float FaceWidth(MemoryCard card)
    {
        if (card.FaceWidth > 0f)
            return card.FaceWidth;

        var needed = ArtCardWidth;
        if (card.Option.ImageKey is null)
        {
            var whole = Text.Measure(Text.FormatReading(card.Option.Text), 30f, bold: true).X;
            var bySyllable = 32f * 0.14f * Math.Max(0, card.Syllables.Count - 1);
            for (var i = 0; i < card.Syllables.Count; i++)
                bySyllable += Text.Measure(Text.FormatReading(card.Syllables[i]), 32f, bold: true).X;
            card.TextWidth = MathF.Max(whole, bySyllable);
            needed = MathF.Max(needed, card.TextWidth + 40f);
        }

        card.FaceWidth = MathF.Min(needed, card.Rect.Width);
        return card.FaceWidth;
    }

    private static void DrawCardArt(ToonSprite piece, Rectangle vis, bool settled)
    {
        // Um filete da moldura de madeira do corpo fica à vista (laranja na dica) e a peça não passa de ~1,2x
        var cover = Mg11To15ArtKit.Inset(vis, 2f, 2f);
        var size = piece.LogicalSize;
        // Parada e alargada, o papel estica só o miolo (9-slice); durante o giro a peça inteira achata junto
        if (settled && size.X > 0f && vis.Width > ArtCardWidth + 6f && Mg11To15ArtKit.Slice(piece, BlankSlices, cover))
            return;

        Mg11To15ArtKit.Crop(piece, new Rectangle(0f, 0f, size.X, size.Y), cover);
    }

    private static void DrawMatchFrame(MiniGameStageArt? art, Rectangle vis) =>
        Mg11To15ArtKit.Slice(art?.Prop("mg_12_frame_golden_glow") ?? default, FrameSlices, Mg11To15ArtKit.Inset(vis, -15f, -15f));

    // Brilho e folhas saindo de trás dos cantos das duas cartas do par; antes das cartas para não cobrir a palavra
    private void DrawMatchBurst(MiniGameStageArt? art)
    {
        if (art is null || _matchTimer <= 0f)
            return;

        var fade = MathF.Min(1f, _matchTimer / 0.6f);
        var sparkle = art.Prop("mg_12_vfx_sparkle_burst");
        var leaf = art.Prop("mg_12_vfx_leaf_burst");
        DrawBurstCorners(sparkle, leaf, _matchA, fade);
        DrawBurstCorners(sparkle, leaf, _matchB, fade);
    }

    private void DrawBurstCorners(ToonSprite sparkle, ToonSprite leaf, int index, float alpha)
    {
        if (index < 0 || index >= _cards.Count)
            return;

        const float size = 124f; // no máximo ~1,2x das peças
        var card = _cards[index];
        var half = FaceWidth(card) * 0.5f;
        var cx = card.Rect.X + (card.Rect.Width * 0.5f);
        var top = card.Rect.Y + 30f;
        var bottom = card.Rect.Y + card.Rect.Height - 30f;
        MiniGameStageArt.DrawFit(sparkle, new Rectangle(cx - half - (size * 0.5f), top - (size * 0.5f), size, size), alpha);
        MiniGameStageArt.DrawFit(leaf, new Rectangle(cx + half - (size * 0.5f), bottom - (size * 0.5f), size, size), alpha);
    }

    // Lalá ao lado das cartas e os bichos da floresta, fora da grade e do poleiro
    private void DrawForestLife(MiniGameStageArt? art)
    {
        if (art is null)
            return;

        MiniGameStageArt.DrawStanding(art.Prop("mg_12_scenery_fern_orchids"), new Vector2(88f, 516f), 124f);
        MiniGameStageArt.DrawStanding(art.Prop("mg_12_scenery_monkey_toucan"), new Vector2(1182f, 718f), 128f);

        var butterfly = art.Prop("mg_12_prop_butterfly");
        var flutter = new Vector2(MathF.Sin(Time * 0.7f) * 26f, MathF.Sin(Time * 1.9f) * 10f) * Motion;
        MiniGameStageArt.DrawFit(butterfly, new Rectangle(96f + flutter.X, 216f + flutter.Y, 42f, 42f));

        if (SuppressStaticLalaHost)
            return;

        if (IsCompleting && !RevealedAnswer)
            MiniGameStageArt.DrawStanding(art.Prop("mg_12_pose_lala_celebrate"), new Vector2(1178f, 556f), 136f);
        else if (_matchTimer > 0f)
            MiniGameStageArt.DrawStanding(art.Prop("mg_12_pose_lala_celebrate"), new Vector2(1178f, 556f), 128f);
        else if (_mismatchHoldTimer > 0f)
            MiniGameStageArt.DrawStanding(art.Prop("mg_12_pose_lala_thinking"), new Vector2(1176f, 560f), 138f);
        else
            MiniGameStageArt.DrawStanding(art.Prop("mg_12_pose_lala_flip_card"), new Vector2(1174f, 560f), 132f);
    }
}
