using System.Numerics;
using AlphaKids.Domain.Toon;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using Raylib_cs;

namespace AlphaKids.Game.Toon;

/// <summary>
/// Transição de íris cartum (fecha num círculo de tinta e reabre na cena seguinte) — padrão do visual Toon 2D
/// (TA-08 / TA-23 / ADR-0027). Assinatura compatível com <see cref="SceneManager"/>:
/// <c>new SceneManager(IrisTransition.DrawOverlayComfortAware)</c>, onde 0 = aberta e 1 = fechada.
/// Quando <c>VisualComfortModeActive</c> está ligado, substitui o fechamento de íris por corte suave calmo sem
/// movimento circular geométrico.
/// A curva de raio é a função pura <see cref="CartoonMotion.IrisRadius"/> (testada no domínio).
/// </summary>
public static class IrisTransition
{
    /// <summary>Centro padrão da íris (centro da tela virtual).</summary>
    public static Vector2 DefaultCenter => new(VirtualScreen.Width * 0.5f, VirtualScreen.Height * 0.5f);

    /// <summary>Callback de sobreposição para o <see cref="SceneManager"/> (sempre íris cartum).</summary>
    public static void DrawOverlay(float closedness) => Draw(closedness, DefaultCenter);

    /// <summary>
    /// Callback padrão do <see cref="SceneManager"/> (TA-08 / TA-23): usa a íris cartum no modo normal e
    /// troca automaticamente para corte suave creme sem fechamento circular no Modo de Conforto Visual.
    /// </summary>
    public static void DrawOverlayComfortAware(float closedness) =>
        Draw(closedness, DefaultCenter, GraphicsQualityRuntime.ActiveProfile.VisualComfortModeActive);

    /// <summary>Desenha a íris (ou corte suave calmo em modo conforto) com fechamento em [0, 1].</summary>
    public static void Draw(float closedness, Vector2 center, bool visualComfortMode = false)
    {
        if (!float.IsFinite(closedness) || closedness <= 0.001f || !float.IsFinite(center.X) || !float.IsFinite(center.Y))
            return;

        if (!Raylib.IsWindowReady())
            return;

        if (visualComfortMode)
        {
            // Corte suave calmo sobre creme suave: zero movimento de fechamento de íris no Modo de Conforto Visual
            var calmAlpha = Math.Clamp(closedness, 0f, 1f);
            Raylib.DrawRectangle(
                0,
                0,
                VirtualScreen.Width,
                VirtualScreen.Height,
                ToonPalette.ReadBackground.WithAlpha(calmAlpha));
            return;
        }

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
