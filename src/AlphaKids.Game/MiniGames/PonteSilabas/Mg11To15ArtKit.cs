using System.Numerics;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
using Raylib_cs;

namespace AlphaKids.Game.MiniGames;

/// <summary>
/// Apoio de desenho da arte ilustrada dos minijogos 11 a 15 (peças do <c>mg_NN</c>): 9-slice para as chapas em branco,
/// recorte de um pedaço da peça e o creme que fica atrás do texto de leitura. Cada método devolve falso sem a peça, e o
/// jogo cai no desenho vetorial. Nada aqui aloca.
/// </summary>
internal static class Mg11To15ArtKit
{
    /// <summary>Creme opaco das chapas de leitura: AAA para o texto e para as cores de sílaba escurecidas.</summary>
    public static readonly Color Cream = Theme.Hex(0xFFF6E3);

    public static Color Tint(float alpha) =>
        new((byte)255, (byte)255, (byte)255, (byte)(Math.Clamp(alpha, 0f, 1f) * 255f));

    /// <summary>Peça esticada em 9-slice: os cantos saem 1:1 (px lógicos) e só o miolo estica.</summary>
    public static bool Slice(ToonSprite sprite, NineSliceMargins margins, Rectangle dest, float alpha = 1f)
    {
        if (sprite.Atlas is not { IsDisposed: false } atlas)
            return false;

        var nine = new NineSliceSprite(atlas, sprite.RegionIndex, margins);
        if (!nine.IsValid)
            return false;

        nine.Draw(dest, Tint(alpha));
        return true;
    }

    /// <summary>
    /// Pedaço da peça (<paramref name="part"/>, em px lógicos do desenho) desenhado em <paramref name="dest"/> e girado em
    /// torno de <paramref name="origin"/> (relativo ao canto de <paramref name="dest"/>). Também serve para achatar.
    /// </summary>
    public static bool Crop(ToonSprite sprite, Rectangle part, Rectangle dest, Vector2 origin = default, float degrees = 0f, float alpha = 1f)
    {
        if (sprite.Atlas is not { IsDisposed: false } atlas)
            return false;

        var region = sprite.RegionIndex;
        var size = sprite.LogicalSize;
        if (size.X <= 0f || size.Y <= 0f
            || part.Width <= 0f || part.Height <= 0f
            || part.X < 0f || part.Y < 0f
            || part.X + part.Width > size.X + 0.01f
            || part.Y + part.Height > size.Y + 0.01f
            || !atlas.TryGetPageTexture(atlas.GetPage(region), out var texture))
            return false;

        var src = atlas.GetSourceRect(region);
        var sx = src.Width / size.X;
        var sy = src.Height / size.Y;
        Raylib.DrawTexturePro(
            texture,
            new Rectangle(src.X + (part.X * sx), src.Y + (part.Y * sy), part.Width * sx, part.Height * sy),
            dest,
            origin,
            degrees,
            Tint(alpha));
        return true;
    }

    /// <summary>Creme quente, no tom da madeira pintada, para a chapa sobre tábuas (ainda AAA com as sílabas).</summary>
    public static readonly Color PlankCream = Theme.Hex(0xFDEECF);

    /// <summary>Chapa arredondada atrás de um texto de leitura sobre arte, com a borda esmaecida para não parecer adesivo.</summary>
    public static void Plate(Rectangle rect, Color fill, float alpha = 1f, float roundness = 0.45f)
    {
        Raylib.DrawRectangleRounded(Inset(rect, -3f, -3f), roundness, 8, fill.WithAlpha(0.45f * alpha));
        Raylib.DrawRectangleRounded(rect, roundness, 8, fill.WithAlpha(alpha));
    }

    public static Rectangle Inset(Rectangle rect, float x, float y) =>
        new(rect.X + x, rect.Y + y, rect.Width - (x * 2f), rect.Height - (y * 2f));
}
