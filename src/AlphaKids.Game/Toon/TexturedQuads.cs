using System.Numerics;
using Raylib_cs;

namespace AlphaKids.Game.Toon;

/// <summary>Envio de quadriláteros texturizados de formato livre ao <c>rlgl</c> (folha que vira, figurinha inclinada).</summary>
internal static class TexturedQuads
{
    public static void Begin(Texture2D texture)
    {
        Rlgl.SetTexture(texture.Id);
        Rlgl.Begin(DrawMode.Quads);
    }

    /// <summary>Cantos na ordem topo-esquerda, base-esquerda, base-direita, topo-direita.</summary>
    public static void Add(
        Vector2 topLeft,
        Vector2 bottomLeft,
        Vector2 bottomRight,
        Vector2 topRight,
        Vector2 uvTopLeft,
        Vector2 uvBottomLeft,
        Vector2 uvBottomRight,
        Vector2 uvTopRight,
        Color tint)
    {
        Rlgl.Color4ub(tint.R, tint.G, tint.B, tint.A);

        // Mantém a frente voltada para a câmera mesmo quando a dobra inverte a coluna (senão o descarte a apagaria).
        var cross = ((bottomLeft.X - topLeft.X) * (bottomRight.Y - topLeft.Y)) - ((bottomLeft.Y - topLeft.Y) * (bottomRight.X - topLeft.X));
        if (cross > 0f)
        {
            (bottomLeft, topRight) = (topRight, bottomLeft);
            (uvBottomLeft, uvTopRight) = (uvTopRight, uvBottomLeft);
        }

        Rlgl.TexCoord2f(uvTopLeft.X, uvTopLeft.Y);
        Rlgl.Vertex2f(topLeft.X, topLeft.Y);
        Rlgl.TexCoord2f(uvBottomLeft.X, uvBottomLeft.Y);
        Rlgl.Vertex2f(bottomLeft.X, bottomLeft.Y);
        Rlgl.TexCoord2f(uvBottomRight.X, uvBottomRight.Y);
        Rlgl.Vertex2f(bottomRight.X, bottomRight.Y);
        Rlgl.TexCoord2f(uvTopRight.X, uvTopRight.Y);
        Rlgl.Vertex2f(topRight.X, topRight.Y);
    }

    public static void End()
    {
        Rlgl.End();

        // SetTexture(0) não troca a textura do lote; volta para a textura padrão para os próximos desenhos.
        Rlgl.SetTexture(Rlgl.GetTextureIdDefault());
    }
}
