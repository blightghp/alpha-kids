using System.Numerics;
using Raylib_cs;

namespace AlphaKids.Game.Toon;

/// <summary>Sombra de contato macia (duas elipses) sob personagens apoiados no chão; encolhe quando eles pulam.</summary>
public static class GroundShadow
{
    public static void Draw(Vector2 feet, float bodyWidth, float lift = 0f)
    {
        if (!Raylib.IsWindowReady() || !(bodyWidth > 0f))
            return;

        var shrink = 1f - Math.Clamp(lift * 4f, 0f, 0.45f);
        var half = bodyWidth * 0.36f * shrink;
        var x = (int)feet.X;
        var y = (int)feet.Y;
        Raylib.DrawEllipse(x, y, half, half * 0.22f, new Color(40, 26, 14, 46));
        Raylib.DrawEllipse(x, y, half * 0.66f, half * 0.14f, new Color(40, 26, 14, 52));
    }
}
