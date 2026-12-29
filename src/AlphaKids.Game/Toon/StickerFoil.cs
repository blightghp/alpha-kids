using System.Numerics;
using AlphaKids.Game.Rendering;
using Raylib_cs;

namespace AlphaKids.Game.Toon;

/// <summary>
/// Figurinha ampliada como se estivesse na mão: inclina em perspectiva, com sombra que se desloca ao contrário e brilho
/// furta-cor que acompanha a inclinação. Sem o shader, desenha só a figurinha inclinada.
/// </summary>
internal static class StickerFoil
{
    private const int Columns = 6;
    private const int Rows = 8;

    /// <summary>Tinta da sombra: a textura escurecida mantém o recorte exato da figurinha.</summary>
    internal static readonly Color ShadowTint = new((byte)30, (byte)16, (byte)4, (byte)58);

    /// <param name="tilt">Inclinação em -1..1 (x: lado direito se afasta; y: base se afasta).</param>
    /// <param name="sweep">Lampejo único em 0..1; negativo desliga.</param>
    /// <param name="shine">Intensidade do brilho furta-cor (0 desliga o shader).</param>
    public static void Draw(
        ShaderLibrary? shaders,
        Texture2D texture,
        Rectangle source,
        Rectangle destination,
        Vector2 tilt,
        float sweep,
        float shine)
    {
        // Sombra no formato recortado da própria figurinha, deslocando-se ao contrário da inclinação.
        var shadow = new Rectangle(
            destination.X + (destination.Width * (0.025f - (tilt.X * 0.033f))),
            destination.Y + (destination.Height * (0.031f - (tilt.Y * 0.016f))),
            destination.Width,
            destination.Height);
        DrawTilted(texture, source, shadow, tilt, ShadowTint);

        var foil = (shine > 0f || sweep >= 0f)
            && shaders is not null
            && shaders.TryBeginStickerFoil(texture, source, tilt, sweep, shine);
        DrawTilted(texture, source, destination, tilt, Color.White);
        if (foil)
            Raylib.EndShaderMode();
    }

    private static void DrawTilted(Texture2D texture, Rectangle source, Rectangle destination, Vector2 tilt, Color tint)
    {
        if (texture.Width <= 0 || texture.Height <= 0)
            return;

        TexturedQuads.Begin(texture);
        for (var row = 0; row < Rows; row++)
        {
            for (var col = 0; col < Columns; col++)
            {
                var fx0 = col / (float)Columns;
                var fx1 = (col + 1) / (float)Columns;
                var fy0 = row / (float)Rows;
                var fy1 = (row + 1) / (float)Rows;

                TexturedQuads.Add(
                    Project(destination, tilt, fx0, fy0),
                    Project(destination, tilt, fx0, fy1),
                    Project(destination, tilt, fx1, fy1),
                    Project(destination, tilt, fx1, fy0),
                    Uv(texture, source, fx0, fy0),
                    Uv(texture, source, fx0, fy1),
                    Uv(texture, source, fx1, fy1),
                    Uv(texture, source, fx1, fy0),
                    tint);
            }
        }

        TexturedQuads.End();
    }

    private static Vector2 Uv(Texture2D texture, Rectangle source, float fx, float fy) =>
        new((source.X + (source.Width * fx)) / texture.Width, (source.Y + (source.Height * fy)) / texture.Height);

    private static Vector2 Project(Rectangle destination, Vector2 tilt, float fx, float fy)
    {
        var x = (fx - 0.5f) * destination.Width;
        var y = (fy - 0.5f) * destination.Height;
        var (sinY, cosY) = MathF.SinCos(tilt.X * 0.22f);
        var (sinX, cosX) = MathF.SinCos(tilt.Y * 0.18f);

        var turnedX = x * cosY;
        var depth = -x * sinY;
        var turnedY = y * cosX;
        depth = (depth * cosX) - (y * sinX);

        var distance = destination.Height * 2.6f;
        var scale = distance / (distance - depth);
        return new Vector2(
            destination.X + (destination.Width * 0.5f) + (turnedX * scale),
            destination.Y + (destination.Height * 0.5f) + (turnedY * scale));
    }
}
