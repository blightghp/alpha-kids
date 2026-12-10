using System.Numerics;
using AlphaKids.Domain.Toon;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using Raylib_cs;

namespace AlphaKids.Game.Toon;

/// <summary>
/// Transição de íris cartum (fecha num círculo de tinta e reabre na cena seguinte) — substitui o fade escuro quando o
/// visual Toon está ativo (<c>--toon</c>, ADR-0027). Assinatura compatível com <see cref="SceneManager"/>:
/// <c>new SceneManager(IrisTransition.DrawOverlay)</c>, onde 0 = aberta e 1 = fechada.
/// A curva de raio é a função pura <see cref="CartoonMotion.IrisRadius"/> (testada no domínio).
/// </summary>
public static class IrisTransition
{
    /// <summary>Centro padrão da íris (centro da tela virtual).</summary>
    public static Vector2 DefaultCenter => new(VirtualScreen.Width * 0.5f, VirtualScreen.Height * 0.5f);

    /// <summary>Callback de sobreposição para o <see cref="SceneManager"/>.</summary>
    public static void DrawOverlay(float closedness) => Draw(closedness, DefaultCenter);

    /// <summary>Desenha a íris com o fechamento dado em [0, 1] a partir de <paramref name="center"/>.</summary>
    public static void Draw(float closedness, Vector2 center)
    {
        if (!float.IsFinite(closedness) || closedness <= 0.001f)
            return;

        var open = CartoonMotion.IrisOpenRadius(VirtualScreen.Width, VirtualScreen.Height, center.X, center.Y);
        var r = CartoonMotion.IrisRadius(closedness, open);
        if (r < 1f)
        {
            Raylib.DrawRectangle(0, 0, VirtualScreen.Width, VirtualScreen.Height, ToonPalette.Ink);
            return;
        }

        Raylib.DrawRing(center, r, open + 8f, 0f, 360f, 128, ToonPalette.Ink);

        // Aro dourado fino na borda da abertura (assinatura visual da marca nas transições)
        var rim = MathF.Min(7f, r * 0.10f);
        Raylib.DrawRing(center, MathF.Max(0f, r - rim), r, 0f, 360f, 96, ToonPalette.ActionGoldRim.WithAlpha(0.9f));
    }
}
