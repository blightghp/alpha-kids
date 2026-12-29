using System.Numerics;
using Raylib_cs;

namespace AlphaKids.Game.Toon;

/// <summary>
/// Folha do álbum virando em torno da lombada. A mesma geometria curva o papel e tudo o que está colado nele: cada peça é
/// dividida em colunas e mapeada ponto a ponto. 0 B/quadro.
/// </summary>
internal sealed class AlbumPageLeaf
{
    private const int Segments = 20;
    private const float CurlRad = 0.6f;
    private const float Perspective = 0.0004f;
    private const float Lift = 0.045f;

    private readonly float[] _x = new float[Segments + 1];
    private readonly float[] _z = new float[Segments + 1];
    private readonly float[] _angle = new float[Segments];

    private float _spineX;
    private float _width;
    private float _centerY;
    private int _side = 1;

    /// <summary>
    /// Posiciona a folha. <paramref name="side"/> é o lado em que ela repousa no começo (+1 direita, -1 esquerda) e
    /// <paramref name="theta"/> vai de 0 (repouso) a π (deitada do outro lado).
    /// </summary>
    public void Build(float spineX, float pageWidth, float centerY, float theta, int side)
    {
        _spineX = spineX;
        _width = pageWidth;
        _centerY = centerY;
        _side = side >= 0 ? 1 : -1;

        var segment = pageWidth / Segments;
        _x[0] = 0f;
        _z[0] = 0f;
        for (var i = 0; i < Segments; i++)
        {
            var u = (i + 0.5f) / Segments;
            var angle = Math.Clamp(theta - (CurlRad * MathF.Sin(theta) * u), 0f, MathF.PI);
            _angle[i] = angle;
            _x[i + 1] = _x[i] + (segment * MathF.Cos(angle));
            _z[i + 1] = _z[i] + (segment * MathF.Sin(angle));
        }
    }

    /// <summary>Posição horizontal na tela, escala e ângulo do ponto da folha a <paramref name="u"/> (0 na lombada, 1 na borda).</summary>
    public Vector2 PointAt(float u, float flatY, out float angle)
    {
        var scaled = Math.Clamp(u, 0f, 1f) * Segments;
        var index = Math.Min(Segments - 1, (int)scaled);
        var f = scaled - index;
        var x = _spineX + (_side * float.Lerp(_x[index], _x[index + 1], f));
        var z = float.Lerp(_z[index], _z[index + 1], f);
        angle = _angle[index];
        return new Vector2(x, _centerY + ((flatY - _centerY) * (1f + (z * Perspective))) - (z * Lift));
    }

    /// <summary>
    /// Desenha uma peça colada na folha. <paramref name="flat"/> é onde ela fica com o livro aberto, na página do lado
    /// <paramref name="restingSide"/>; só as colunas cuja face está visível daquele lado são desenhadas.
    /// </summary>
    public void Draw(Texture2D texture, Rectangle source, Rectangle flat, int restingSide, Color tint, float rotationDeg = 0f, int columns = 8)
    {
        if (texture.Width <= 0 || texture.Height <= 0 || _width <= 0f)
            return;

        var front = restingSide == _side;
        var center = new Vector2(flat.X + (flat.Width * 0.5f), flat.Y + (flat.Height * 0.5f));
        var (sin, cos) = MathF.SinCos(rotationDeg * MathF.PI / 180f);
        var uvScale = new Vector2(1f / texture.Width, 1f / texture.Height);

        TexturedQuads.Begin(texture);
        for (var c = 0; c < columns; c++)
        {
            var fx0 = c / (float)columns;
            var fx1 = (c + 1) / (float)columns;

            var middle = Corner(flat, center, sin, cos, (fx0 + fx1) * 0.5f, 0.5f);
            PointAt(U(middle.X, restingSide), middle.Y, out var angle);
            if (angle <= MathF.PI * 0.5f != front)
                continue;

            var p00 = Corner(flat, center, sin, cos, fx0, 0f);
            var p01 = Corner(flat, center, sin, cos, fx0, 1f);
            var p11 = Corner(flat, center, sin, cos, fx1, 1f);
            var p10 = Corner(flat, center, sin, cos, fx1, 0f);

            var shade = (byte)Math.Clamp(255f * (1f - (0.20f * MathF.Sin(angle))), 0f, 255f);
            var shaded = new Color((byte)(tint.R * shade / 255), (byte)(tint.G * shade / 255), (byte)(tint.B * shade / 255), tint.A);

            var s0 = (source.X + (source.Width * fx0)) * uvScale.X;
            var s1 = (source.X + (source.Width * fx1)) * uvScale.X;
            var t0 = source.Y * uvScale.Y;
            var t1 = (source.Y + source.Height) * uvScale.Y;

            TexturedQuads.Add(
                PointAt(U(p00.X, restingSide), p00.Y, out _),
                PointAt(U(p01.X, restingSide), p01.Y, out _),
                PointAt(U(p11.X, restingSide), p11.Y, out _),
                PointAt(U(p10.X, restingSide), p10.Y, out _),
                new Vector2(s0, t0),
                new Vector2(s0, t1),
                new Vector2(s1, t1),
                new Vector2(s1, t0),
                shaded);
        }

        TexturedQuads.End();
    }

    private float U(float flatX, int restingSide) => (flatX - _spineX) * restingSide / _width;

    private static Vector2 Corner(Rectangle flat, Vector2 center, float sin, float cos, float fx, float fy)
    {
        var local = new Vector2((fx - 0.5f) * flat.Width, (fy - 0.5f) * flat.Height);
        return center + new Vector2((local.X * cos) - (local.Y * sin), (local.X * sin) + (local.Y * cos));
    }
}
