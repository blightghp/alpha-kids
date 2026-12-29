using System.Numerics;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
using Raylib_cs;

namespace AlphaKids.Game.MiniGames.EscadaMagica;

/// <summary>
/// Peças pintadas de <c>mg_15</c>: escada de madeira, fichas de letra, casa da letra que muda, carta do alvo,
/// a Lalá da escada, magia na troca e os enfeites da mata. Letras sempre sobre o creme das fichas.
/// </summary>
public sealed partial class EscadaMagicaMiniGame
{
    private const float OopsSeconds = 1.2f;
    private const float RailLeft = 368f;
    private const float RailRight = 912f;

    private static readonly NineSliceMargins CellSlices = new(12, 12, 12, 12);
    private static readonly NineSliceMargins OptionSlices = new(14, 14, 14, 14);

    // Versões escuras de Theme.Playful (mesma ordem): 7:1 ou mais sobre o creme da ficha
    private static readonly Color[] LetterInks =
    [
        Theme.Hex(0x7A1845), Theme.Hex(0x523A00), Theme.Hex(0x0B4D26), Theme.Hex(0x43258F),
        Theme.Hex(0x6B2C00), Theme.Hex(0x064A44), Theme.Hex(0x123A75),
    ];

    private static readonly Color HintInk = Theme.Hex(0x6B2C00);
    private static readonly Color TargetInk = Theme.Hex(0x0F4D25);
    private static readonly Color StartInk = Theme.Hex(0x6B3006);
    private static readonly Color LabelInk = Theme.Hex(0x4A2F14);

    private float _oopsTimer;
    private float _magicTimer;
    private string[] _startLetters = [];
    private string[] _targetLetters = [];

    private void ResetArtState()
    {
        _oopsTimer = 0f;
        _magicTimer = 0f;
        _startLetters = SplitLetters(_startWord);
        _targetLetters = SplitLetters(_targetWord);
    }

    private static string[] SplitLetters(string word)
    {
        var letters = new string[word.Length];
        for (var i = 0; i < word.Length; i++)
            letters[i] = word[i].ToString();
        return letters;
    }

    // Enfeites da mata, todos fora das letras e das fichas
    private void DrawForestDecor(MiniGameStageArt art)
    {
        MiniGameStageArt.DrawStanding(art.Prop("mg_15_scenery_treehouse"), new Vector2(1196f, 432f), 130f);
        MiniGameStageArt.DrawStanding(art.Prop("mg_15_scenery_monkey"), new Vector2(62f, 386f), 104f);
        MiniGameStageArt.DrawStanding(art.Prop("mg_15_scenery_flowers"), new Vector2(92f, 516f), 88f);
        MiniGameStageArt.DrawStanding(art.Prop("mg_15_ladder_vines_lantern"), new Vector2(250f, 448f), 150f);
        MiniGameStageArt.DrawStanding(art.Prop("mg_15_prop_wand_stump"), new Vector2(1230f, 716f), 104f);

        var flutter = new Vector2(MathF.Sin(Time * 0.7f) * 24f, MathF.Sin(Time * 2f) * 9f) * Motion;
        MiniGameStageArt.DrawFit(art.Prop("mg_15_prop_butterfly"), new Rectangle(96f + flutter.X, 196f + flutter.Y, 40f, 40f));
    }

    // Os montantes e os degraus saem da madeira da escada pintada (recorte do montante, repetido sem esticar)
    private bool DrawArtLadder(MiniGameStageArt? art)
    {
        var wood = art?.Prop("mg_15_ladder_word_slots") ?? default;
        if (!wood.IsAlive)
            return false;

        DrawRung(wood, 230f);
        DrawRung(wood, 308f);
        DrawRung(wood, 382f);
        DrawPost(wood, RailLeft);
        DrawPost(wood, RailRight);
        return true;
    }

    private static void DrawPost(ToonSprite wood, float x)
    {
        const float width = 19f;
        Mg11To15ArtKit.Crop(wood, new Rectangle(1f, 2f, 17f, 128f), new Rectangle(x - (width * 0.5f), 184f, width, 141f));
        Mg11To15ArtKit.Crop(wood, new Rectangle(1f, 57f, 17f, 127f), new Rectangle(x - (width * 0.5f), 294f, width, 140f));
    }

    private static void DrawRung(ToonSprite wood, float y)
    {
        const int pieces = 4;
        const float thickness = 14f;
        var length = (RailRight - RailLeft) / pieces;
        var part = new Rectangle(1f, 10f, 17f, length * (17f / thickness));
        for (var i = 0; i < pieces; i++)
        {
            // Montante deitado (-90 graus): a origem no meio da largura mantém o degrau centrado em y
            var dest = new Rectangle(RailLeft + (i * length), y, thickness, length + 1f);
            Mg11To15ArtKit.Crop(wood, part, dest, new Vector2(thickness * 0.5f, 0f), -90f);
        }
    }

    // Casa da letra que muda: moldura de madeira com um disco creme para o "?"
    private void DrawMissingSlot(ToonSprite slot, Rectangle rect)
    {
        var pulse = 0.5f + (0.5f * MathF.Sin(Time * 5f));
        var frame = Mg11To15ArtKit.Inset(rect, -7f, -7f);
        Raylib.DrawRectangleRounded(Mg11To15ArtKit.Inset(frame, -5f, -5f), 0.3f, 10, Theme.Yellow.WithAlpha(0.3f + (0.3f * pulse)));
        MiniGameStageArt.DrawFit(slot, frame);

        var center = new Vector2(rect.X + (rect.Width * 0.5f), rect.Y + (rect.Height * 0.5f));
        Raylib.DrawCircleV(center, 27f, Mg11To15ArtKit.Cream);
        Text.DrawCentered("?", center.X, center.Y, 44f, StartInk, bold: true);
    }

    // Carta pintada do alvo (gato ou pato) somente quando a palavra não tem aquarela em lexicon_icons
    private bool DrawArtTargetCard(MiniGameStageArt? art, bool highlighted)
    {
        if (Art.IconLibrary.HasPaintedWord(Exercise.ImageKey))
            return false;

        var card = art is null
            ? default
            : Exercise.ImageKey switch
            {
                "gato" => art.Prop("mg_15_card_gato"),
                "pato" => art.Prop("mg_15_card_pato"),
                _ => default,
            };
        var size = card.LogicalSize;
        if (!card.IsAlive || size.Y <= 0f)
            return false;

        var width = TargetMedallionRect.Height * (size.X / size.Y);
        var rect = new Rectangle(1024f - (width * 0.5f), TargetMedallionRect.Y, width, TargetMedallionRect.Height);
        if (highlighted)
            Raylib.DrawRectangleRounded(Mg11To15ArtKit.Inset(rect, -6f, -6f), 0.18f, 10, Theme.Yellow.WithAlpha(0.85f));
        MiniGameStageArt.DrawFit(card, rect);
        Mg11To15ArtKit.Plate(new Rectangle(1024f - 68f, 302f, 136f, 28f), Mg11To15ArtKit.Cream);
        return true;
    }

    private float ChangedCellCenterX()
    {
        var len = Math.Max(1, _targetLetters.Length);
        var cellW = len >= 6 ? 68f : 82f;
        var totalW = (len * cellW) + ((len - 1) * 12f);
        return 640f - (totalW * 0.5f) + (_diffIndex * (cellW + 12f)) + (cellW * 0.5f);
    }

    // Magia atrás das fichas (as letras ficam livres): redemoinho no meio e rastro de brilho na letra nova
    private void DrawMagicBehind(MiniGameStageArt art)
    {
        if (!_transformed)
            return;

        var alpha = MathF.Min(1f, _magicTimer * 3.5f);
        MiniGameStageArt.DrawFit(art.Prop("mg_15_vfx_magic_swirl"), new Rectangle(520f, 257f, 240f, 99f), alpha);
        MiniGameStageArt.DrawFit(art.Prop("mg_15_vfx_sparkle_trail"), new Rectangle(ChangedCellCenterX() - 80f, 162f, 160f, 132f), alpha);
    }

    // Lalá ao pé da escada: espera, sobe de novo depois de um engano e comemora com a varinha
    private void DrawLadderHost(MiniGameStageArt art)
    {
        if (SuppressStaticLalaHost)
            return;

        var feet = new Vector2(1158f, 614f);
        if (_transformed && !RevealedAnswer)
        {
            var hop = MathF.Abs(MathF.Sin(Time * 5.5f)) * 7f * Motion;
            MiniGameStageArt.DrawStanding(art.Prop("mg_15_pose_lala_celebrate_wand"), new Vector2(feet.X, feet.Y - hop), 132f);
        }
        else if (_oopsTimer > 0f)
        {
            MiniGameStageArt.DrawStanding(art.Prop("mg_15_pose_lala_climb"), new Vector2(feet.X, feet.Y - (MathF.Sin(Time * 4f) * 3f * Motion)), 130f);
        }
        else
        {
            MiniGameStageArt.DrawStanding(art.Prop("mg_15_host_lala_by_ladder"), feet, 130f);
        }
    }
}
