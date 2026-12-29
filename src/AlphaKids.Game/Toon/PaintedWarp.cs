using System.Numerics;
using Raylib_cs;

namespace AlphaKids.Game.Toon;

/// <summary>Personagem pintado dentro de uma camada do cenário: onde estão os pés, o pescoço e a área que ele ocupa.</summary>
/// <param name="Feet">Pés em px de tela: abaixo deles nada se mexe.</param>
/// <param name="Neck">Base do pescoço: acima dela a cabeça gira.</param>
/// <param name="Center">Centro da elipse do personagem.</param>
/// <param name="Radius">Raios da elipse; fora dela a camada fica parada.</param>
public readonly record struct PaintedCharacter(Vector2 Feet, Vector2 Neck, Vector2 Center, Vector2 Radius);

/// <summary>
/// Desenha uma camada pintada numa grade em que só os vértices sobre o personagem respiram e giram a cabeça (o Tico da
/// Ilha 1): a arte continua inteira, sem recorte nem cópia por cima, e os pés não saem do lugar. 0 B por quadro.
/// </summary>
public static class PaintedWarp
{
    private const int Columns = 36;
    private const int Rows = 44;
    private const float EdgeBand = 0.25f;

    /// <summary>Desenha <paramref name="sprite"/> com o personagem deformado. Sem janela ou atlas não faz nada.</summary>
    /// <param name="stretch">Esticar (positivo) ou achatar, em fração da altura acima dos pés.</param>
    /// <param name="headRad">Giro da cabeça em torno do pescoço.</param>
    public static void Draw(
        in ToonSprite sprite,
        Vector2 position,
        float scale,
        in PaintedCharacter character,
        float stretch,
        float headRad)
    {
        var draw = sprite.ComputeDraw(position, scale, 0f);
        if (!draw.IsVisible || sprite.Atlas is not { } atlas || !atlas.TryGetPageTexture(draw.Page, out var texture)
            || texture.Width <= 0 || texture.Height <= 0 || !Raylib.IsWindowReady())
        {
            return;
        }

        var topLeft = new Vector2(draw.Destination.X, draw.Destination.Y) - draw.Origin;
        var size = new Vector2(draw.Destination.Width, draw.Destination.Height);
        var uv0 = new Vector2(draw.Source.X / texture.Width, draw.Source.Y / texture.Height);
        var uvSize = new Vector2(draw.Source.Width / texture.Width, draw.Source.Height / texture.Height);

        Rlgl.SetTexture(texture.Id);
        Rlgl.Begin(DrawMode.Triangles);
        Rlgl.Color4ub(255, 255, 255, 255);
        for (var row = 0; row < Rows; row++)
        {
            var v0 = row / (float)Rows;
            var v1 = (row + 1) / (float)Rows;
            for (var column = 0; column < Columns; column++)
            {
                var u0 = column / (float)Columns;
                var u1 = (column + 1) / (float)Columns;
                var p00 = Warp(topLeft + (size * new Vector2(u0, v0)), character, stretch, headRad);
                var p10 = Warp(topLeft + (size * new Vector2(u1, v0)), character, stretch, headRad);
                var p01 = Warp(topLeft + (size * new Vector2(u0, v1)), character, stretch, headRad);
                var p11 = Warp(topLeft + (size * new Vector2(u1, v1)), character, stretch, headRad);
                var t00 = uv0 + (uvSize * new Vector2(u0, v0));
                var t10 = uv0 + (uvSize * new Vector2(u1, v0));
                var t01 = uv0 + (uvSize * new Vector2(u0, v1));
                var t11 = uv0 + (uvSize * new Vector2(u1, v1));

                Vertex(t00, p00);
                Vertex(t01, p01);
                Vertex(t11, p11);
                Vertex(t00, p00);
                Vertex(t11, p11);
                Vertex(t10, p10);
            }
        }

        Rlgl.End();
        Rlgl.SetTexture(Rlgl.GetTextureIdDefault());
    }

    // Peso 1 no miolo da elipse, caindo a 0 na borda: nada em volta se mexe
    internal static Vector2 Warp(Vector2 point, in PaintedCharacter character, float stretch, float headRad)
    {
        var q = ((point - character.Center) / character.Radius).Length();
        var weight = Math.Clamp((1f - q) / EdgeBand, 0f, 1f);
        if (weight <= 0f)
            return point;

        var moved = point;
        if (moved.Y < character.Feet.Y)
        {
            var d = moved - character.Feet;
            moved = character.Feet + new Vector2(d.X * (1f - (stretch * 0.5f)), d.Y * (1f + stretch));
        }

        var head = Math.Clamp((character.Neck.Y - point.Y) / 30f, 0f, 1f);
        if (head > 0f)
        {
            var (sin, cos) = MathF.SinCos(headRad * head);
            var d = moved - character.Neck;
            moved = character.Neck + new Vector2((d.X * cos) - (d.Y * sin), (d.X * sin) + (d.Y * cos));
        }

        return Vector2.Lerp(point, moved, weight);
    }

    private static void Vertex(Vector2 uv, Vector2 position)
    {
        Rlgl.TexCoord2f(uv.X, uv.Y);
        Rlgl.Vertex2f(position.X, position.Y);
    }
}
