using System.Numerics;
using AlphaKids.Game.Rendering;
using Raylib_cs;

namespace AlphaKids.Game.Art;

/// <summary>
/// Procedural storybook illustrations for the remaining 28 <see cref="Domain.Art.ArtKeys.Words"/> entries (leite .. zebra).
/// </summary>
internal static class WordIconsPart2
{
    public static bool TryDraw(string key, Vector2 c, float size, float time)
    {
        switch (key)
        {
            case "leite": DrawLeite(c, size); return true;
            case "lua": DrawLua(c, size, time); return true;
            case "macaco": DrawMacaco(c, size); return true;
            case "mala": DrawMala(c, size); return true;
            case "milho": DrawMilho(c, size); return true;
            case "navio": DrawNavio(c, size, time); return true;
            case "ninho": DrawNinho(c, size); return true;
            case "onca": DrawOnca(c, size); return true;
            case "ovo": DrawOvo(c, size); return true;
            case "pao": DrawPao(c, size); return true;
            case "pato": DrawPato(c, size, time); return true;
            case "peixe": DrawPeixe(c, size, time); return true;
            case "peteca": DrawPeteca(c, size); return true;
            case "pipa": DrawPipa(c, size, time); return true;
            case "pipoca": DrawPipoca(c, size); return true;
            case "prato": DrawPrato(c, size); return true;
            case "queijo": DrawQueijo(c, size); return true;
            case "rato": DrawRato(c, size); return true;
            case "sapo": DrawSapo(c, size, time); return true;
            case "sol": DrawSol(c, size, time); return true;
            case "suco": DrawSuco(c, size); return true;
            case "tatu": DrawTatu(c, size); return true;
            case "trem": DrawTrem(c, size, time); return true;
            case "tucano": DrawTucano(c, size); return true;
            case "uva": DrawUva(c, size); return true;
            case "vaca": DrawVaca(c, size); return true;
            case "xicara": DrawXicara(c, size, time); return true;
            case "zebra": DrawZebra(c, size); return true;
            default: return false;
        }
    }

    private static void DrawLeite(Vector2 c, float size)
    {
        var s = size * 0.5f;
        VectorArt.SoftShadow(VectorArt.P(c, s, 0f, 0.78f), 0.64f * s, 0.11f * s);

        var blue = Theme.Primary;
        var blueLight = Theme.Sky;
        var cartonWhite = Theme.Hex(0xF7FBFF);
        var outline = Theme.Hex(0x3B5E8C);

        // Classic gable-top milk carton on left-center
        VectorArt.RoundedBox(VectorArt.P(c, s, -0.18f, 0.16f), 0.70f * s, 1.12f * s, 0.08f, cartonWhite, outline, MathF.Max(1.3f, 0.032f * s));
        // Blue horizontal label band
        VectorArt.RoundedBox(VectorArt.P(c, s, -0.18f, 0.18f), 0.68f * s, 0.44f * s, 0.04f, blue);
        // White milk drop emblem on carton
        VectorArt.Petal(VectorArt.P(c, s, -0.18f, 0.30f), 0.28f * s, 0.20f * s, -90f, Color.White);

        // Gable roof triangle & top fold
        Span<Vector2> roof =
        [
            VectorArt.P(c, s, -0.53f, -0.38f),
            VectorArt.P(c, s, -0.36f, -0.66f),
            VectorArt.P(c, s, 0.00f, -0.66f),
            VectorArt.P(c, s, 0.17f, -0.38f),
        ];
        VectorArt.Poly(roof, blueLight);
        VectorArt.PolyOutline(roof, MathF.Max(1.3f, 0.032f * s), outline);
        VectorArt.RoundedBox(VectorArt.P(c, s, -0.18f, -0.71f), 0.40f * s, 0.11f * s, 0.3f, blue, outline, MathF.Max(1.1f, 0.028f * s));

        // Cute clear glass of creamy white milk beside carton
        Span<Vector2> glass =
        [
            VectorArt.P(c, s, 0.24f, 0.10f),
            VectorArt.P(c, s, 0.68f, 0.10f),
            VectorArt.P(c, s, 0.62f, 0.72f),
            VectorArt.P(c, s, 0.30f, 0.72f),
        ];
        VectorArt.Poly(glass, Theme.Hex(0xDCEEFB));
        Span<Vector2> milk =
        [
            VectorArt.P(c, s, 0.26f, 0.22f),
            VectorArt.P(c, s, 0.66f, 0.22f),
            VectorArt.P(c, s, 0.61f, 0.70f),
            VectorArt.P(c, s, 0.31f, 0.70f),
        ];
        VectorArt.Poly(milk, Color.White);
        Raylib.DrawEllipseV(VectorArt.P(c, s, 0.46f, 0.22f), 0.20f * s, 0.055f * s, Theme.Hex(0xEDF5FA));
        VectorArt.PolyOutline(glass, MathF.Max(1.2f, 0.03f * s), outline);
    }

    private static void DrawLua(Vector2 c, float size, float time)
    {
        var s = size * 0.5f;

        // Soft midnight-indigo night sky circle
        Raylib.DrawCircleV(c, 0.82f * s, Theme.Hex(0x2D3561));
        Raylib.DrawCircleV(c, 0.74f * s, Theme.Hex(0x3B457A));

        // Glowing golden crescent moon
        var moonC = VectorArt.P(c, s, -0.02f, 0.02f);
        VectorArt.Crescent(moonC, 0.58f * s, 0.46f, 148f, 118f, Theme.Yellow.Lighten(0.15f), 22);
        VectorArt.Crescent(moonC, 0.56f * s, 0.24f, 148f, 108f, Theme.Hex(0xFFF6C2), 18);

        // Twinkling tiny stars
        var tw1 = 0.11f + (0.03f * MathF.Sin(time * 3.5f));
        var tw2 = 0.09f + (0.03f * MathF.Cos(time * 4.2f));
        Shapes.DrawSparkle(VectorArt.P(c, s, 0.36f, -0.24f), tw1 * s, Color.White, time * 20f);
        Shapes.DrawSparkle(VectorArt.P(c, s, 0.22f, 0.14f), tw2 * s, Theme.Yellow.Lighten(0.35f), -time * 25f);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.48f, 0.06f), 0.035f * s, Color.White.WithAlpha(0.85f));
    }

    private static void DrawMacaco(Vector2 c, float size)
    {
        var s = size * 0.5f;
        var brown = Theme.Hex(0x8C5630);
        var brownDark = Theme.Hex(0x633B1E);
        var tan = Theme.Hex(0xF5D0A9);

        // Big round monkey ears
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.58f, -0.08f), 0.24f * s, brown);
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.58f, -0.08f), 0.15f * s, tan);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.58f, -0.08f), 0.24f * s, brown);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.58f, -0.08f), 0.15f * s, tan);

        // Cute hair tuft on top
        VectorArt.Petal(VectorArt.P(c, s, -0.02f, -0.54f), 0.24f * s, 0.14f * s, -75f, brown);

        // Round brown monkey head
        Raylib.DrawCircleV(VectorArt.P(c, s, 0f, -0.02f), 0.56f * s, brown);

        // Iconic heart-shaped tan face mask & lower muzzle
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.19f, -0.12f), 0.24f * s, tan);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.19f, -0.12f), 0.24f * s, tan);
        Raylib.DrawEllipseV(VectorArt.P(c, s, 0f, 0.24f), 0.44f * s, 0.32f * s, tan);

        // Cute eyes, nostrils & wide cheerful smile
        VectorArt.CuteEye(VectorArt.P(c, s, -0.19f, -0.12f), 0.105f * s, 0f, 0f);
        VectorArt.CuteEye(VectorArt.P(c, s, 0.19f, -0.12f), 0.105f * s, 0f, 0f);
        VectorArt.Cheek(VectorArt.P(c, s, -0.32f, 0.12f), 0.08f * s, 0.05f * s, 0.48f);
        VectorArt.Cheek(VectorArt.P(c, s, 0.32f, 0.12f), 0.08f * s, 0.05f * s, 0.48f);
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.07f, 0.10f), 0.036f * s, brownDark);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.07f, 0.10f), 0.036f * s, brownDark);
        VectorArt.Smile(VectorArt.P(c, s, 0f, 0.22f), 0.24f * s, 0.14f * s, MathF.Max(1.6f, 0.045f * s), brownDark);
    }

    private static void DrawMala(Vector2 c, float size)
    {
        var s = size * 0.5f;
        VectorArt.SoftShadow(VectorArt.P(c, s, 0f, 0.74f), 0.72f * s, 0.11f * s);

        var body = Theme.Hex(0x2B9EB3);
        var bodyDark = Theme.Hex(0x1D778A);
        var strap = Theme.Hex(0x8C522B);
        var buckle = Theme.Yellow;

        // Top suitcase handle arch
        VectorArt.Arc(VectorArt.P(c, s, 0f, -0.38f), 0.28f * s, 180f, 360f, MathF.Max(2.2f, 0.095f * s), strap, 14);

        // Main suitcase body
        VectorArt.RoundedBox(VectorArt.P(c, s, 0f, 0.14f), 1.44f * s, 1.04f * s, 0.20f, body, bodyDark, MathF.Max(1.6f, 0.04f * s));

        // Vertical leather travel straps + golden buckles
        VectorArt.RoundedBox(VectorArt.P(c, s, -0.38f, 0.14f), 0.16f * s, 1.04f * s, 0.15f, strap);
        VectorArt.RoundedBox(VectorArt.P(c, s, 0.38f, 0.14f), 0.16f * s, 1.04f * s, 0.15f, strap);
        VectorArt.RoundedBox(VectorArt.P(c, s, -0.38f, 0.14f), 0.20f * s, 0.16f * s, 0.3f, buckle);
        VectorArt.RoundedBox(VectorArt.P(c, s, 0.38f, 0.14f), 0.20f * s, 0.16f * s, 0.3f, buckle);

        // Cute travel sticker star & sun badge on front
        Raylib.DrawCircleV(VectorArt.P(c, s, 0f, 0.06f), 0.19f * s, Theme.Orange);
        Shapes.DrawStar(VectorArt.P(c, s, 0f, 0.06f), 0.13f * s, Theme.Yellow);
        VectorArt.Gloss(VectorArt.P(c, s, -0.02f, -0.26f), 0.22f * s, 0.05f * s, 0f, 0.3f);
    }

    private static void DrawMilho(Vector2 c, float size)
    {
        var s = size * 0.5f;
        var cob = Theme.Yellow;
        var cobDark = Theme.Hex(0xE09C14);
        var husk = Theme.Green;
        var huskDark = Theme.GreenDark;

        // Silky corn tassel peeking at top
        VectorArt.Petal(VectorArt.P(c, s, 0f, -0.60f), 0.24f * s, 0.10f * s, -108f, Theme.Hex(0xE8B948));
        VectorArt.Petal(VectorArt.P(c, s, 0f, -0.60f), 0.26f * s, 0.10f * s, -90f, Theme.Hex(0xF5CA5C));
        VectorArt.Petal(VectorArt.P(c, s, 0f, -0.60f), 0.24f * s, 0.10f * s, -72f, Theme.Hex(0xE8B948));

        // Plump golden corn cob
        Raylib.DrawEllipseV(VectorArt.P(c, s, 0f, -0.06f), 0.33f * s, 0.64f * s, cobDark);
        Raylib.DrawEllipseV(VectorArt.P(c, s, 0f, -0.08f), 0.30f * s, 0.60f * s, cob);

        // Crisp rounded kernel grid
        for (var row = -2; row <= 1; row++)
        {
            var y = -0.08f + (row * 0.20f);
            var cols = row == -2 ? 2 : 3;
            for (var col = 0; col < cols; col++)
            {
                var x = (col - ((cols - 1) * 0.5f)) * 0.17f;
                Raylib.DrawCircleV(VectorArt.P(c, s, x, y), 0.068f * s, Theme.Hex(0xFFF099));
                VectorArt.Arc(VectorArt.P(c, s, x, y), 0.068f * s, 10f, 170f, MathF.Max(1f, 0.025f * s), cobDark, 8);
            }
        }

        // Lush peeled-back green corn husks wrapping the base
        VectorArt.Petal(VectorArt.P(c, s, -0.02f, 0.72f), 0.92f * s, 0.44f * s, -124f, huskDark);
        VectorArt.Petal(VectorArt.P(c, s, 0.02f, 0.72f), 0.92f * s, 0.44f * s, -56f, huskDark);
        VectorArt.Petal(VectorArt.P(c, s, -0.04f, 0.74f), 0.80f * s, 0.36f * s, -114f, husk);
        VectorArt.Petal(VectorArt.P(c, s, 0.04f, 0.74f), 0.80f * s, 0.36f * s, -66f, husk);
        VectorArt.Petal(VectorArt.P(c, s, 0f, 0.76f), 0.58f * s, 0.36f * s, -90f, husk.Lighten(0.14f));
    }

    private static void DrawNavio(Vector2 c, float size, float time)
    {
        var s = size * 0.5f;
        var rock = MathF.Sin(time * 2.6f) * 0.03f * s;
        var sc = c + new Vector2(0f, rock);

        // Little steam puffs from chimney
        var pShift = (time * 0.35f) % 1f;
        Raylib.DrawCircleV(VectorArt.P(sc, s, 0.06f - (pShift * 0.16f), -0.68f - (pShift * 0.10f)), 0.11f * s, Color.White.WithAlpha(0.9f - (pShift * 0.4f)));
        Raylib.DrawCircleV(VectorArt.P(sc, s, -0.14f - (pShift * 0.16f), -0.74f - (pShift * 0.08f)), 0.14f * s, Color.White.WithAlpha(0.75f - (pShift * 0.35f)));

        // Smokestack funnel
        VectorArt.RoundedBox(VectorArt.P(sc, s, 0.08f, -0.44f), 0.24f * s, 0.34f * s, 0.15f, Theme.Red);
        VectorArt.RoundedBox(VectorArt.P(sc, s, 0.08f, -0.52f), 0.25f * s, 0.09f * s, 0.1f, Theme.Yellow);

        // White passenger deck cabin
        VectorArt.RoundedBox(VectorArt.P(sc, s, -0.02f, -0.14f), 0.90f * s, 0.38f * s, 0.2f, Theme.Panel, Theme.Hex(0xB8C7D6), MathF.Max(1.2f, 0.03f * s));
        // Cabin windows
        for (var i = -1; i <= 1; i++)
            VectorArt.RoundedBox(VectorArt.P(sc, s, -0.02f + (i * 0.24f), -0.15f), 0.15f * s, 0.15f * s, 0.25f, Theme.Sky);

        // Classic ship hull (red lower + dark navy upper stripe)
        Span<Vector2> hull =
        [
            VectorArt.P(sc, s, -0.78f, 0.04f),
            VectorArt.P(sc, s, 0.80f, 0.04f),
            VectorArt.P(sc, s, 0.56f, 0.54f),
            VectorArt.P(sc, s, -0.60f, 0.54f),
        ];
        VectorArt.Poly(hull, Theme.Red);
        Span<Vector2> hullTop =
        [
            VectorArt.P(sc, s, -0.78f, 0.04f),
            VectorArt.P(sc, s, 0.80f, 0.04f),
            VectorArt.P(sc, s, 0.72f, 0.22f),
            VectorArt.P(sc, s, -0.72f, 0.22f),
        ];
        VectorArt.Poly(hullTop, Theme.PrimaryDark);

        // Round golden portholes
        for (var i = -1; i <= 1; i++)
        {
            var ph = VectorArt.P(sc, s, i * 0.32f, 0.34f);
            Raylib.DrawCircleV(ph, 0.085f * s, Theme.Yellow);
            Raylib.DrawCircleV(ph, 0.055f * s, Theme.Sky.Lighten(0.25f));
        }

        // Animated blue ocean waves at bottom
        var wShift = MathF.Sin(time * 3f) * 0.06f;
        VectorArt.RoundedBox(VectorArt.P(c, s, 0f, 0.62f), 1.66f * s, 0.28f * s, 0.6f, Theme.Sea);
        VectorArt.Arc(VectorArt.P(c, s, -0.44f + wShift, 0.72f), 0.26f * s, 210f, 330f, MathF.Max(1.6f, 0.05f * s), Color.White.WithAlpha(0.75f), 8);
        VectorArt.Arc(VectorArt.P(c, s, 0.08f + wShift, 0.72f), 0.26f * s, 210f, 330f, MathF.Max(1.6f, 0.05f * s), Color.White.WithAlpha(0.75f), 8);
        VectorArt.Arc(VectorArt.P(c, s, 0.54f + wShift, 0.72f), 0.22f * s, 210f, 330f, MathF.Max(1.6f, 0.05f * s), Color.White.WithAlpha(0.75f), 8);
    }

    private static void DrawNinho(Vector2 c, float size)
    {
        var s = size * 0.5f;
        var twigDark = Theme.Hex(0x6E4523);
        var twigMid = Theme.Hex(0x9C6838);
        var twigLight = Theme.Hex(0xC28B54);

        // Little green leaf sprig peeking behind nest
        VectorArt.Petal(VectorArt.P(c, s, 0.44f, 0.06f), 0.42f * s, 0.20f * s, -34f, Theme.Green);
        VectorArt.Petal(VectorArt.P(c, s, 0.46f, 0.14f), 0.34f * s, 0.16f * s, -8f, Theme.GreenDark);

        // Dark back rim of woven nest bowl
        Raylib.DrawEllipseV(VectorArt.P(c, s, 0f, 0.12f), 0.68f * s, 0.28f * s, twigDark);

        // Three cute speckled sky-blue eggs nestled snugly inside!
        var eggBlue = Theme.Hex(0x8CD9F8);
        var speckle = Theme.Hex(0x3B7EA8);
        VectorArt.RotatedEllipse(VectorArt.P(c, s, -0.26f, -0.02f), 0.19f * s, 0.25f * s, -16f, eggBlue);
        VectorArt.RotatedEllipse(VectorArt.P(c, s, 0.26f, -0.02f), 0.19f * s, 0.25f * s, 16f, eggBlue);
        VectorArt.RotatedEllipse(VectorArt.P(c, s, 0f, -0.08f), 0.21f * s, 0.27f * s, 0f, eggBlue.Lighten(0.18f));
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.05f, -0.14f), 0.03f * s, speckle);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.06f, -0.05f), 0.025f * s, speckle);
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.28f, -0.06f), 0.025f * s, speckle);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.28f, -0.08f), 0.025f * s, speckle);

        // Front woven twig bowl
        VectorArt.Pie(VectorArt.P(c, s, 0f, 0.12f), 0.72f * s, 0f, 180f, twigMid, 18);
        // Crisscrossed twig texture strokes
        var t = MathF.Max(1.6f, 0.055f * s);
        VectorArt.BezierCurve(VectorArt.P(c, s, -0.74f, 0.10f), VectorArt.P(c, s, 0f, 0.44f), VectorArt.P(c, s, 0.74f, 0.10f), t, twigDark, 10);
        VectorArt.BezierCurve(VectorArt.P(c, s, -0.66f, 0.28f), VectorArt.P(c, s, 0.06f, 0.66f), VectorArt.P(c, s, 0.68f, 0.24f), t, twigLight, 10);
        VectorArt.BezierCurve(VectorArt.P(c, s, -0.52f, 0.44f), VectorArt.P(c, s, -0.04f, 0.74f), VectorArt.P(c, s, 0.54f, 0.46f), t, twigDark, 10);
        // Little protruding twig ends
        VectorArt.Capsule(VectorArt.P(c, s, -0.60f, 0.20f), VectorArt.P(c, s, -0.80f, 0.12f), 0.035f * s, twigDark);
        VectorArt.Capsule(VectorArt.P(c, s, 0.58f, 0.30f), VectorArt.P(c, s, 0.78f, 0.38f), 0.035f * s, twigLight);
    }

    internal static void DrawOnca(Vector2 c, float size)
    {
        var s = size * 0.5f;
        var gold = Theme.Hex(0xF2A63B);
        var goldDeep = Theme.Hex(0xD4801E);
        var spot = Theme.Hex(0x3B2514);
        var cream = Theme.Hex(0xFFF1D4);

        // Round jaguar ears (dark backs, tan insides — distinct from pointy cat ears!)
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.46f, -0.42f), 0.20f * s, spot);
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.44f, -0.40f), 0.13f * s, gold);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.46f, -0.42f), 0.20f * s, spot);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.44f, -0.40f), 0.13f * s, gold);

        // Bold broad jaguar head
        Raylib.DrawEllipseV(VectorArt.P(c, s, 0f, 0.06f), 0.64f * s, 0.58f * s, gold);

        // Unmistakable jaguar rosette spots (dark rings with warm amber centers!)
        DrawRosette(VectorArt.P(c, s, -0.36f, -0.18f), 0.105f * s, spot, goldDeep);
        DrawRosette(VectorArt.P(c, s, 0.36f, -0.18f), 0.105f * s, spot, goldDeep);
        DrawRosette(VectorArt.P(c, s, 0f, -0.34f), 0.095f * s, spot, goldDeep);
        DrawRosette(VectorArt.P(c, s, -0.44f, 0.14f), 0.095f * s, spot, goldDeep);
        DrawRosette(VectorArt.P(c, s, 0.44f, 0.14f), 0.095f * s, spot, goldDeep);
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.18f, -0.38f), 0.045f * s, spot);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.18f, -0.38f), 0.045f * s, spot);

        // Strong creamy feline muzzle & chin
        Raylib.DrawEllipseV(VectorArt.P(c, s, 0f, 0.38f), 0.26f * s, 0.20f * s, cream);
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.16f, 0.26f), 0.17f * s, cream);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.16f, 0.26f), 0.17f * s, cream);

        // Dark jaguar nose & friendly smile
        VectorArt.Tri(VectorArt.P(c, s, -0.13f, 0.10f), VectorArt.P(c, s, 0.13f, 0.10f), VectorArt.P(c, s, 0f, 0.23f), spot);
        var mThick = MathF.Max(1.4f, 0.04f * s);
        VectorArt.Arc(VectorArt.P(c, s, -0.11f, 0.27f), 0.11f * s, 15f, 165f, mThick, spot, 8);
        VectorArt.Arc(VectorArt.P(c, s, 0.11f, 0.27f), 0.11f * s, 15f, 165f, mThick, spot, 8);

        // Bright golden-amber eyes
        VectorArt.CuteEye(VectorArt.P(c, s, -0.22f, -0.02f), 0.115f * s, 0f, 0f, irisColor: Theme.Hex(0xD98218));
        VectorArt.CuteEye(VectorArt.P(c, s, 0.22f, -0.02f), 0.115f * s, 0f, 0f, irisColor: Theme.Hex(0xD98218));
    }

    private static void DrawRosette(Vector2 pos, float r, Color outer, Color inner)
    {
        Raylib.DrawCircleV(pos, r, outer);
        Raylib.DrawCircleV(pos, r * 0.56f, inner);
        Raylib.DrawCircleV(pos, r * 0.24f, outer);
    }

    private static void DrawOvo(Vector2 c, float size)
    {
        var s = size * 0.5f;
        VectorArt.SoftShadow(VectorArt.P(c, s, 0.02f, 0.74f), 0.62f * s, 0.12f * s);

        // Second soft beige egg tilted behind-right
        DrawEggShape(VectorArt.P(c, s, 0.26f, 0.08f), 0.44f * s, 0.56f * s, 14f, Theme.Hex(0xE8D2B5), Theme.Hex(0xC9AC87));

        // Big iconic glossy warm-cream egg in front-left (clear contrast against white cards)
        DrawEggShape(VectorArt.P(c, s, -0.12f, 0.04f), 0.50f * s, 0.66f * s, -8f, Theme.Hex(0xF9E9C8), Theme.Hex(0xC2A378));
        VectorArt.Gloss(VectorArt.P(c, s, -0.28f, -0.16f), 0.10f * s, 0.24f * s, -16f, 0.72f);
    }

    private static void DrawEggShape(Vector2 pos, float rx, float ry, float tiltDeg, Color fill, Color shade)
    {
        // Slightly tapered top + plump bottom egg silhouette
        VectorArt.RotatedEllipse(pos + new Vector2(0f, ry * 0.12f), rx, ry * 0.84f, tiltDeg, shade);
        VectorArt.RotatedEllipse(pos + new Vector2(-rx * 0.04f, ry * 0.09f), rx * 0.94f, ry * 0.80f, tiltDeg, fill);
        VectorArt.RotatedEllipse(pos + VectorArt.Rot(new Vector2(0f, -ry * 0.18f), tiltDeg), rx * 0.78f, ry * 0.76f, tiltDeg, fill);
    }

    private static void DrawPao(Vector2 c, float size)
    {
        var s = size * 0.5f;
        VectorArt.SoftShadow(VectorArt.P(c, s, 0f, 0.56f), 0.76f * s, 0.14f * s);

        var crustDark = Theme.Hex(0xB56A24);
        var crust = Theme.Hex(0xE69A42);
        var crustTop = Theme.Hex(0xF5B95E);
        var crumb = Theme.Hex(0xFFF3CF);

        // Plump golden Brazilian bakery loaf (pão francês / filão)
        VectorArt.RotatedEllipse(VectorArt.P(c, s, 0f, 0.08f), 0.82f * s, 0.48f * s, -10f, crustDark);
        VectorArt.RotatedEllipse(VectorArt.P(c, s, -0.02f, 0.03f), 0.78f * s, 0.43f * s, -10f, crust);
        VectorArt.RotatedEllipse(VectorArt.P(c, s, -0.04f, -0.06f), 0.62f * s, 0.26f * s, -10f, crustTop);

        // Three iconic golden diagonal bakery score slashes!
        for (var i = -1; i <= 1; i++)
        {
            var slashC = VectorArt.P(c, s, (i * 0.34f) - 0.02f, -0.04f - (i * 0.05f));
            VectorArt.RotatedEllipse(slashC, 0.085f * s, 0.22f * s, 26f, crustDark);
            VectorArt.RotatedEllipse(slashC + new Vector2(-0.01f * s, -0.01f * s), 0.055f * s, 0.17f * s, 26f, crumb);
        }
    }

    private static void DrawPato(Vector2 c, float size, float time)
    {
        var s = size * 0.5f;
        var bob = MathF.Sin(time * 3.2f) * 0.03f * s;
        var dc = c + new Vector2(0f, bob);

        var yellow = Theme.Yellow;
        var yellowDeep = Theme.Hex(0xE5A317);
        var bill = Theme.Orange;

        // Cute upturned duck tail
        VectorArt.Petal(VectorArt.P(dc, s, -0.36f, 0.20f), 0.38f * s, 0.22f * s, -150f, yellowDeep);

        // Floating plump duck body
        Raylib.DrawEllipseV(VectorArt.P(dc, s, -0.06f, 0.26f), 0.52f * s, 0.34f * s, yellow);
        // Cute folded wing on side
        VectorArt.RotatedEllipse(VectorArt.P(dc, s, -0.10f, 0.26f), 0.28f * s, 0.17f * s, -8f, yellowDeep);
        VectorArt.RotatedEllipse(VectorArt.P(dc, s, -0.10f, 0.24f), 0.24f * s, 0.14f * s, -8f, yellow.Lighten(0.18f));

        // Round duck head & flat bright orange duck bill
        var headC = VectorArt.P(dc, s, 0.24f, -0.22f);
        Raylib.DrawCircleV(headC, 0.31f * s, yellow);
        VectorArt.Petal(VectorArt.P(dc, s, 0.20f, -0.48f), 0.20f * s, 0.10f * s, -108f, yellow);

        // Iconic flat orange bill
        Raylib.DrawEllipseV(VectorArt.P(dc, s, 0.58f, -0.16f), 0.24f * s, 0.12f * s, bill);
        Raylib.DrawLineEx(VectorArt.P(dc, s, 0.44f, -0.14f), VectorArt.P(dc, s, 0.78f, -0.14f), MathF.Max(1.2f, 0.03f * s), bill.Darken(0.25f));

        VectorArt.CuteEye(VectorArt.P(dc, s, 0.30f, -0.28f), 0.095f * s, 0.25f, 0f);
        VectorArt.Cheek(VectorArt.P(dc, s, 0.20f, -0.14f), 0.07f * s, 0.045f * s, 0.5f);

        // Gentle turquoise water ripples beneath duck
        VectorArt.RoundedBox(VectorArt.P(c, s, 0f, 0.62f), 1.56f * s, 0.22f * s, 0.6f, Theme.Sky);
        VectorArt.Arc(VectorArt.P(c, s, -0.34f, 0.72f), 0.24f * s, 210f, 330f, MathF.Max(1.5f, 0.048f * s), Color.White.WithAlpha(0.75f), 8);
        VectorArt.Arc(VectorArt.P(c, s, 0.24f, 0.72f), 0.24f * s, 210f, 330f, MathF.Max(1.5f, 0.048f * s), Color.White.WithAlpha(0.75f), 8);
    }

    private static void DrawPeixe(Vector2 c, float size, float time)
    {
        var s = size * 0.5f;
        var wag = MathF.Sin(time * 5.5f) * 7f;
        var coral = Theme.Orange;
        var coralDeep = Theme.Red;
        var stripe = Theme.Yellow;

        // Animated tail fin fanning left
        VectorArt.Petal(VectorArt.P(c, s, -0.36f, 0.04f), 0.48f * s, 0.28f * s, -148f + wag, coralDeep);
        VectorArt.Petal(VectorArt.P(c, s, -0.36f, 0.04f), 0.48f * s, 0.28f * s, 148f + wag, coralDeep);

        // Dorsal & ventral fins
        VectorArt.Petal(VectorArt.P(c, s, -0.02f, -0.34f), 0.38f * s, 0.24f * s, -118f, Theme.Yellow);
        VectorArt.Petal(VectorArt.P(c, s, 0.02f, 0.36f), 0.30f * s, 0.18f * s, 128f, Theme.Yellow);

        // Plump oval tropical fish body
        Raylib.DrawEllipseV(VectorArt.P(c, s, 0.10f, 0.04f), 0.58f * s, 0.40f * s, coral);

        // Cheerful vertical yellow & white tropical stripes
        VectorArt.RoundedBox(VectorArt.P(c, s, -0.10f, 0.04f), 0.13f * s, 0.68f * s, 0.5f, stripe);
        VectorArt.RoundedBox(VectorArt.P(c, s, 0.14f, 0.04f), 0.13f * s, 0.74f * s, 0.5f, Color.White.WithAlpha(0.9f));

        // Side swimming fin
        VectorArt.Petal(VectorArt.P(c, s, 0.18f, 0.14f), 0.26f * s, 0.15f * s, 146f, coralDeep);

        // Smiling face & rising water bubbles
        VectorArt.CuteEye(VectorArt.P(c, s, 0.42f, -0.04f), 0.105f * s, 0.25f, 0f);
        VectorArt.Smile(VectorArt.P(c, s, 0.50f, 0.12f), 0.12f * s, 0.07f * s, MathF.Max(1.3f, 0.038f * s), coralDeep.Darken(0.2f));
        VectorArt.Gloss(VectorArt.P(c, s, 0.12f, -0.18f), 0.18f * s, 0.06f * s, -8f, 0.35f);

        // Two cute air bubbles floating near mouth
        var bOff = (time * 0.4f) % 1f;
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.76f, -0.14f - (bOff * 0.24f)), 0.065f * s, Theme.Sky.Lighten(0.35f));
        VectorArt.Arc(VectorArt.P(c, s, 0.76f, -0.14f - (bOff * 0.24f)), 0.065f * s, 0f, 360f, MathF.Max(1f, 0.025f * s), Theme.Sea, 12);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.68f, -0.44f - (bOff * 0.18f)), 0.045f * s, Theme.Sky.Lighten(0.35f));
    }

    internal static void DrawPeteca(Vector2 c, float size)
    {
        var s = size * 0.5f;
        VectorArt.SoftShadow(VectorArt.P(c, s, 0f, 0.78f), 0.44f * s, 0.10f * s);

        // Fan of 5 colorful Brazilian peteca feathers rising proudly!
        var basePt = VectorArt.P(c, s, 0f, 0.26f);
        VectorArt.Petal(basePt, 0.94f * s, 0.24f * s, -122f, Theme.Primary);
        VectorArt.Petal(basePt, 0.94f * s, 0.24f * s, -58f, Theme.Green);
        VectorArt.Petal(basePt, 1.04f * s, 0.26f * s, -106f, Theme.Red);
        VectorArt.Petal(basePt, 1.04f * s, 0.26f * s, -74f, Theme.Orange);
        VectorArt.Petal(basePt, 1.10f * s, 0.28f * s, -90f, Theme.Yellow);

        // Feather central quills
        var qThick = MathF.Max(1.1f, 0.025f * s);
        Raylib.DrawLineEx(basePt, VectorArt.P(c, s, 0f, -0.74f), qThick, Theme.Hex(0xCC9514));
        Raylib.DrawLineEx(basePt, VectorArt.P(c, s, -0.26f, -0.66f), qThick, Theme.Red.Darken(0.25f));
        Raylib.DrawLineEx(basePt, VectorArt.P(c, s, 0.26f, -0.66f), qThick, Theme.Orange.Darken(0.25f));

        // Plump stitched leather peteca cushion base
        Raylib.DrawEllipseV(VectorArt.P(c, s, 0f, 0.50f), 0.40f * s, 0.26f * s, Theme.Hex(0x8C3222));
        Raylib.DrawEllipseV(VectorArt.P(c, s, 0f, 0.46f), 0.37f * s, 0.22f * s, Theme.Hex(0xC9472E));
        // Woven tie collar around waist of peteca
        VectorArt.RoundedBox(VectorArt.P(c, s, 0f, 0.26f), 0.38f * s, 0.14f * s, 0.45f, Theme.Yellow, Theme.Wood, MathF.Max(1.2f, 0.03f * s));
        VectorArt.Gloss(VectorArt.P(c, s, -0.14f, 0.42f), 0.10f * s, 0.06f * s, -20f, 0.35f);
    }

    internal static void DrawPipa(Vector2 c, float size, float time)
    {
        var s = size * 0.5f;
        var sway = MathF.Sin(time * 3.2f) * 0.08f;

        // Curvy animated rabiola tail with colorful little bows
        var tail0 = VectorArt.P(c, s, -0.10f, 0.34f);
        var tail1 = VectorArt.P(c, s, -0.46f + sway, 0.52f);
        var tail2 = VectorArt.P(c, s, -0.14f - sway, 0.78f);
        VectorArt.BezierCurve(tail0, tail1, tail2, MathF.Max(1.4f, 0.04f * s), Theme.Hex(0x5A5248), 12);

        // Little colorful bow ribbons along the tail
        DrawTinyBow(VectorArt.P(c, s, -0.28f + (sway * 0.5f), 0.48f), 0.11f * s, Theme.Pink);
        DrawTinyBow(VectorArt.P(c, s, -0.26f - (sway * 0.4f), 0.68f), 0.11f * s, Theme.Yellow);

        // Diamond Brazilian pipa body (tilted playfully)
        var top = VectorArt.P(c, s, 0.24f, -0.78f);
        var right = VectorArt.P(c, s, 0.72f, -0.10f);
        var bottom = VectorArt.P(c, s, -0.10f, 0.38f);
        var left = VectorArt.P(c, s, -0.42f, -0.34f);
        var mid = VectorArt.P(c, s, 0.14f, -0.22f);

        // 4 cheerful color quadrants!
        VectorArt.Tri(mid, top, right, Theme.Yellow);
        VectorArt.Tri(mid, right, bottom, Theme.Primary);
        VectorArt.Tri(mid, bottom, left, Theme.Green);
        VectorArt.Tri(mid, left, top, Theme.Red);

        // Bamboo cross spars & outer rim
        var spar = MathF.Max(1.4f, 0.036f * s);
        var sparCol = Theme.Hex(0x634526);
        Raylib.DrawLineEx(top, bottom, spar, sparCol);
        Raylib.DrawLineEx(left, right, spar, sparCol);
        Span<Vector2> rim = [top, right, bottom, left];
        VectorArt.PolyOutline(rim, MathF.Max(1.3f, 0.032f * s), Theme.Text.WithAlpha(0.65f));
    }

    private static void DrawTinyBow(Vector2 pos, float r, Color col)
    {
        VectorArt.Tri(pos, pos + new Vector2(-r, -r * 0.65f), pos + new Vector2(-r, r * 0.65f), col);
        VectorArt.Tri(pos, pos + new Vector2(r, -r * 0.65f), pos + new Vector2(r, r * 0.65f), col);
        Raylib.DrawCircleV(pos, r * 0.28f, col.Darken(0.18f));
    }

    private static void DrawPipoca(Vector2 c, float size)
    {
        var s = size * 0.5f;
        VectorArt.SoftShadow(VectorArt.P(c, s, 0f, 0.78f), 0.50f * s, 0.10f * s);

        // Fluffy overflowing golden-cream popcorn puffs on top!
        var puffWhite = Theme.Hex(0xFFFDF0);
        var puffButter = Theme.Hex(0xFFE58A);
        var puffShade = Theme.Hex(0xE8C766);

        ReadOnlySpan<(float X, float Y, float R)> puffs =
        [
            (-0.34f, -0.26f, 0.20f),
            (0.34f, -0.24f, 0.20f),
            (-0.14f, -0.44f, 0.23f),
            (0.16f, -0.42f, 0.22f),
            (0.00f, -0.60f, 0.21f),
            (-0.26f, -0.10f, 0.19f),
            (0.02f, -0.20f, 0.23f),
            (0.28f, -0.10f, 0.19f),
        ];

        for (var i = 0; i < puffs.Length; i++)
        {
            var p = VectorArt.P(c, s, puffs[i].X, puffs[i].Y);
            var r = puffs[i].R * s;
            Raylib.DrawCircleV(p + new Vector2(0f, 0.03f * s), r, puffShade);
            Raylib.DrawCircleV(p, r * 0.90f, i % 2 == 0 ? puffWhite : puffButter);
            Raylib.DrawCircleV(p + new Vector2(-r * 0.22f, -r * 0.22f), r * 0.45f, Color.White);
        }

        // Classic red-and-white striped popcorn bucket
        Span<Vector2> bucket =
        [
            VectorArt.P(c, s, -0.56f, -0.10f),
            VectorArt.P(c, s, 0.56f, -0.10f),
            VectorArt.P(c, s, 0.40f, 0.74f),
            VectorArt.P(c, s, -0.40f, 0.74f),
        ];
        VectorArt.Poly(bucket, Color.White);

        // Red vertical stripes
        Span<Vector2> sLeft =
        [
            VectorArt.P(c, s, -0.52f, -0.10f),
            VectorArt.P(c, s, -0.30f, -0.10f),
            VectorArt.P(c, s, -0.22f, 0.74f),
            VectorArt.P(c, s, -0.38f, 0.74f),
        ];
        Span<Vector2> sMid =
        [
            VectorArt.P(c, s, -0.10f, -0.10f),
            VectorArt.P(c, s, 0.10f, -0.10f),
            VectorArt.P(c, s, 0.08f, 0.74f),
            VectorArt.P(c, s, -0.08f, 0.74f),
        ];
        Span<Vector2> sRight =
        [
            VectorArt.P(c, s, 0.30f, -0.10f),
            VectorArt.P(c, s, 0.52f, -0.10f),
            VectorArt.P(c, s, 0.38f, 0.74f),
            VectorArt.P(c, s, 0.22f, 0.74f),
        ];
        VectorArt.Poly(sLeft, Theme.Red);
        VectorArt.Poly(sMid, Theme.Red);
        VectorArt.Poly(sRight, Theme.Red);

        // Bucket rim & crisp outline
        VectorArt.PolyOutline(bucket, MathF.Max(1.4f, 0.036f * s), Theme.Red.Darken(0.25f));
        VectorArt.RoundedBox(VectorArt.P(c, s, 0f, -0.10f), 1.18f * s, 0.12f * s, 0.5f, Theme.Yellow, Theme.Hex(0xC98614), MathF.Max(1.1f, 0.025f * s));
    }

    private static void DrawPrato(Vector2 c, float size)
    {
        var s = size * 0.5f;
        VectorArt.SoftShadow(VectorArt.P(c, s, 0f, 0.62f), 0.74f * s, 0.26f * s, 0.16f);

        var rimBlue = Theme.Hex(0x4DA6E8);
        var plateWhite = Theme.Hex(0xFAFCFF);
        var wellShade = Theme.Hex(0xDCE8F2);

        // Slightly angled ceramic dinner plate (wide ellipse for instant plate silhouette)
        var pc = VectorArt.P(c, s, 0f, 0.04f);
        Raylib.DrawEllipseV(pc + new Vector2(0f, 0.07f * s), 0.84f * s, 0.58f * s, rimBlue.Darken(0.18f));
        Raylib.DrawEllipseV(pc, 0.84f * s, 0.58f * s, rimBlue);
        Raylib.DrawEllipseV(pc, 0.74f * s, 0.50f * s, plateWhite);
        // Inner recessed dish well
        Raylib.DrawEllipseV(pc + new Vector2(0f, 0.02f * s), 0.54f * s, 0.35f * s, wellShade);
        Raylib.DrawEllipseV(pc + new Vector2(0f, 0.04f * s), 0.49f * s, 0.31f * s, Color.White);
        // Decorative blue rim accent line
        VectorArt.RotatedEllipseOutline(pc, 0.65f * s, 0.43f * s, 0f, MathF.Max(1.2f, 0.03f * s), rimBlue.WithAlpha(0.55f), 28);
        // Glossy ceramic sheen
        VectorArt.Gloss(VectorArt.P(c, s, -0.32f, -0.20f), 0.18f * s, 0.07f * s, -22f, 0.7f);
    }

    private static void DrawQueijo(Vector2 c, float size)
    {
        var s = size * 0.5f;
        VectorArt.SoftShadow(VectorArt.P(c, s, 0f, 0.66f), 0.74f * s, 0.13f * s);

        var topYellow = Theme.Hex(0xFFE059);
        var frontGold = Theme.Yellow;
        var holeCol = Theme.Hex(0xD98B14);
        var outline = Theme.Hex(0xB87010);

        // Top triangular wedge plane
        Span<Vector2> topFace =
        [
            VectorArt.P(c, s, -0.74f, -0.02f),
            VectorArt.P(c, s, 0.48f, -0.56f),
            VectorArt.P(c, s, 0.76f, -0.06f),
        ];
        VectorArt.Poly(topFace, topYellow);

        // Thick front cut wedge face
        Span<Vector2> frontFace =
        [
            VectorArt.P(c, s, -0.74f, -0.02f),
            VectorArt.P(c, s, 0.76f, -0.06f),
            VectorArt.P(c, s, 0.76f, 0.54f),
            VectorArt.P(c, s, -0.74f, 0.54f),
        ];
        VectorArt.Poly(frontFace, frontGold);

        // Classic cheese holes on front & top!
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.34f, 0.24f), 0.14f * s, holeCol);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.12f, 0.34f), 0.11f * s, holeCol);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.46f, 0.18f), 0.13f * s, holeCol);
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.04f, 0.10f), 0.07f * s, holeCol);
        Raylib.DrawEllipseV(VectorArt.P(c, s, 0.16f, -0.22f), 0.12f * s, 0.07f * s, holeCol.WithAlpha(0.75f));

        // Crisp cheese edge outline
        var t = MathF.Max(1.4f, 0.038f * s);
        VectorArt.PolyOutline(topFace, t, outline);
        VectorArt.PolyOutline(frontFace, t, outline);
    }

    private static void DrawRato(Vector2 c, float size)
    {
        var s = size * 0.5f;
        var gray = Theme.Hex(0xA6B0BD);
        var grayDark = Theme.Hex(0x788290);
        var pink = Theme.Hex(0xFF9EB5);

        // Curly pink tail peeking at bottom-right
        VectorArt.BezierCurve(VectorArt.P(c, s, 0.32f, 0.56f), VectorArt.P(c, s, 0.80f, 0.66f), VectorArt.P(c, s, 0.68f, 0.26f), MathF.Max(1.8f, 0.065f * s), pink, 12);

        // Giant signature round mouse ears!
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.48f, -0.38f), 0.34f * s, gray);
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.48f, -0.38f), 0.22f * s, pink);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.48f, -0.38f), 0.34f * s, gray);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.48f, -0.38f), 0.22f * s, pink);

        // Tapered pointed mouse face (pear/teardrop silhouette)
        Raylib.DrawCircleV(VectorArt.P(c, s, 0f, -0.04f), 0.46f * s, gray);
        VectorArt.Tri(VectorArt.P(c, s, -0.42f, 0.08f), VectorArt.P(c, s, 0.42f, 0.08f), VectorArt.P(c, s, 0f, 0.64f), gray);

        // Cute bright pink nose button at pointed tip
        Raylib.DrawCircleV(VectorArt.P(c, s, 0f, 0.56f), 0.12f * s, Theme.Pink);
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.03f, 0.53f), 0.04f * s, Color.White.WithAlpha(0.7f));

        // Whiskers
        var wThick = MathF.Max(1.2f, 0.03f * s);
        Raylib.DrawLineEx(VectorArt.P(c, s, -0.18f, 0.44f), VectorArt.P(c, s, -0.68f, 0.34f), wThick, grayDark);
        Raylib.DrawLineEx(VectorArt.P(c, s, -0.18f, 0.50f), VectorArt.P(c, s, -0.66f, 0.54f), wThick, grayDark);
        Raylib.DrawLineEx(VectorArt.P(c, s, 0.18f, 0.44f), VectorArt.P(c, s, 0.68f, 0.34f), wThick, grayDark);
        Raylib.DrawLineEx(VectorArt.P(c, s, 0.18f, 0.50f), VectorArt.P(c, s, 0.66f, 0.54f), wThick, grayDark);

        // Bright cute eyes
        VectorArt.CuteEye(VectorArt.P(c, s, -0.20f, 0.06f), 0.105f * s, 0f, 0.1f);
        VectorArt.CuteEye(VectorArt.P(c, s, 0.20f, 0.06f), 0.105f * s, 0f, 0.1f);
    }

    private static void DrawSapo(Vector2 c, float size, float time)
    {
        var s = size * 0.5f;
        var hop = MathF.Abs(MathF.Sin(time * 2.5f)) * 0.04f * s;
        var fc = c + new Vector2(0f, -hop);

        var green = Theme.Hex(0x45C45A);
        var greenDark = Theme.Hex(0x288C3B);
        var belly = Theme.Hex(0xCCF088);

        // Lily pad underneath
        Raylib.DrawEllipseV(VectorArt.P(c, s, 0f, 0.68f), 0.78f * s, 0.16f * s, Theme.Hex(0x2EA672));

        // Folded frog hind legs on left & right
        VectorArt.RotatedEllipse(VectorArt.P(fc, s, -0.54f, 0.40f), 0.24f * s, 0.22f * s, -22f, greenDark);
        VectorArt.RotatedEllipse(VectorArt.P(fc, s, 0.54f, 0.40f), 0.24f * s, 0.22f * s, 22f, greenDark);

        // Plump green frog body & pale lime belly
        Raylib.DrawEllipseV(VectorArt.P(fc, s, 0f, 0.30f), 0.56f * s, 0.38f * s, green);
        Raylib.DrawEllipseV(VectorArt.P(fc, s, 0f, 0.38f), 0.36f * s, 0.24f * s, belly);

        // Wide smiling frog head
        Raylib.DrawEllipseV(VectorArt.P(fc, s, 0f, -0.02f), 0.58f * s, 0.38f * s, green);

        // Iconic big bulging eyes perched high on top of head!
        Raylib.DrawCircleV(VectorArt.P(fc, s, -0.30f, -0.40f), 0.24f * s, green);
        Raylib.DrawCircleV(VectorArt.P(fc, s, 0.30f, -0.40f), 0.24f * s, green);
        VectorArt.CuteEye(VectorArt.P(fc, s, -0.30f, -0.40f), 0.16f * s, 0f, 0f);
        VectorArt.CuteEye(VectorArt.P(fc, s, 0.30f, -0.40f), 0.16f * s, 0f, 0f);

        // Rosy cheeks & big wide happy frog grin
        VectorArt.Cheek(VectorArt.P(fc, s, -0.36f, 0.04f), 0.10f * s, 0.06f * s, 0.55f);
        VectorArt.Cheek(VectorArt.P(fc, s, 0.36f, 0.04f), 0.10f * s, 0.06f * s, 0.55f);
        VectorArt.Smile(VectorArt.P(fc, s, 0f, 0.02f), 0.34f * s, 0.18f * s, MathF.Max(1.6f, 0.048f * s), greenDark);
    }

    private static void DrawSol(Vector2 c, float size, float time)
    {
        var s = size * 0.5f;
        var rot = time * 14f;

        // Soft sunlit glow
        Raylib.DrawCircleV(c, 0.84f * s, Theme.Yellow.WithAlpha(0.18f));

        // 12 alternating triangular sun rays
        for (var i = 0; i < 12; i++)
        {
            var a = rot + (i * 30f);
            var len = i % 2 == 0 ? 0.88f * s : 0.74f * s;
            var col = i % 2 == 0 ? Theme.Orange : Theme.Yellow;
            VectorArt.Petal(c, len, 0.22f * s, a, col, 6);
        }

        // Radiant golden sun disc
        Raylib.DrawCircleV(c, 0.52f * s, Theme.Orange);
        Raylib.DrawCircleV(c, 0.45f * s, Theme.Yellow);
        VectorArt.Gloss(VectorArt.P(c, s, -0.14f, -0.18f), 0.14f * s, 0.08f * s, -30f, 0.45f);

        // Sweet warm storybook sun face
        VectorArt.CuteEye(VectorArt.P(c, s, -0.15f, -0.05f), 0.07f * s, 0f, 0f);
        VectorArt.CuteEye(VectorArt.P(c, s, 0.15f, -0.05f), 0.07f * s, 0f, 0f);
        VectorArt.Cheek(VectorArt.P(c, s, -0.24f, 0.07f), 0.07f * s, 0.045f * s, 0.48f);
        VectorArt.Cheek(VectorArt.P(c, s, 0.24f, 0.07f), 0.07f * s, 0.045f * s, 0.48f);
        VectorArt.Smile(VectorArt.P(c, s, 0f, 0.07f), 0.14f * s, 0.09f * s, MathF.Max(1.3f, 0.038f * s), Theme.Hex(0xB85E0B));
    }

    private static void DrawSuco(Vector2 c, float size)
    {
        var s = size * 0.5f;
        VectorArt.SoftShadow(VectorArt.P(c, s, 0f, 0.80f), 0.44f * s, 0.10f * s);

        // Juicy orange citrus slice perched on right rim
        var sliceC = VectorArt.P(c, s, 0.40f, -0.34f);
        Raylib.DrawCircleV(sliceC, 0.28f * s, Theme.Orange);
        Raylib.DrawCircleV(sliceC, 0.22f * s, Theme.Hex(0xFFF3C4));
        Raylib.DrawCircleV(sliceC, 0.18f * s, Theme.Hex(0xFFA929));

        // Bent red-and-white straw sticking out of glass
        VectorArt.Capsule(VectorArt.P(c, s, -0.12f, -0.24f), VectorArt.P(c, s, -0.26f, -0.72f), 0.055f * s, Theme.Red);
        VectorArt.Capsule(VectorArt.P(c, s, -0.26f, -0.72f), VectorArt.P(c, s, -0.54f, -0.76f), 0.055f * s, Theme.Red);
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.20f, -0.50f), 0.045f * s, Color.White);

        // Tall clear glass
        Span<Vector2> glass =
        [
            VectorArt.P(c, s, -0.46f, -0.34f),
            VectorArt.P(c, s, 0.46f, -0.34f),
            VectorArt.P(c, s, 0.34f, 0.74f),
            VectorArt.P(c, s, -0.34f, 0.74f),
        ];
        VectorArt.Poly(glass, Theme.Hex(0xE0F4FF));

        // Vibrant golden-orange juice inside glass!
        Span<Vector2> juice =
        [
            VectorArt.P(c, s, -0.41f, -0.14f),
            VectorArt.P(c, s, 0.41f, -0.14f),
            VectorArt.P(c, s, 0.31f, 0.70f),
            VectorArt.P(c, s, -0.31f, 0.70f),
        ];
        VectorArt.Poly(juice, Theme.Orange);
        Raylib.DrawEllipseV(VectorArt.P(c, s, 0f, -0.14f), 0.41f * s, 0.08f * s, Theme.Yellow);

        // Cute translucent ice cubes & glass reflection
        VectorArt.RotatedRect(VectorArt.P(c, s, -0.12f, 0.10f), 0.20f * s, 0.20f * s, 18f, Color.White.WithAlpha(0.45f));
        VectorArt.RotatedRect(VectorArt.P(c, s, 0.14f, 0.26f), 0.18f * s, 0.18f * s, -14f, Color.White.WithAlpha(0.4f));
        VectorArt.PolyOutline(glass, MathF.Max(1.4f, 0.036f * s), Theme.Hex(0x7DA8C4));
        Raylib.DrawLineEx(VectorArt.P(c, s, -0.32f, -0.20f), VectorArt.P(c, s, -0.24f, 0.56f), MathF.Max(1.6f, 0.055f * s), Color.White.WithAlpha(0.55f));
    }

    internal static void DrawTatu(Vector2 c, float size)
    {
        var s = size * 0.5f;
        var shell = Theme.Hex(0x9E7550);
        var shellDark = Theme.Hex(0x6E4C30);
        var shellLight = Theme.Hex(0xC79C73);
        var skin = Theme.Hex(0xD9B591);

        VectorArt.SoftShadow(VectorArt.P(c, s, 0f, 0.62f), 0.72f * s, 0.12f * s);

        // Tapered armored tail on left
        VectorArt.Petal(VectorArt.P(c, s, -0.44f, 0.32f), 0.42f * s, 0.16f * s, 158f, shellDark);

        // Sturdy little legs
        VectorArt.Capsule(VectorArt.P(c, s, -0.30f, 0.36f), VectorArt.P(c, s, -0.34f, 0.56f), 0.08f * s, shellDark);
        VectorArt.Capsule(VectorArt.P(c, s, 0.16f, 0.36f), VectorArt.P(c, s, 0.20f, 0.56f), 0.08f * s, shellDark);

        // Iconic domed armored carapace shell
        VectorArt.Pie(VectorArt.P(c, s, -0.08f, 0.38f), 0.56f * s, 180f, 360f, shell, 20);
        // Distinct overlapping armored bands across the back!
        var bThick = MathF.Max(1.6f, 0.048f * s);
        VectorArt.BezierCurve(VectorArt.P(c, s, -0.26f, -0.14f), VectorArt.P(c, s, -0.36f, 0.12f), VectorArt.P(c, s, -0.28f, 0.38f), bThick, shellDark, 8);
        VectorArt.BezierCurve(VectorArt.P(c, s, -0.06f, -0.18f), VectorArt.P(c, s, -0.14f, 0.12f), VectorArt.P(c, s, -0.06f, 0.38f), bThick, shellDark, 8);
        VectorArt.BezierCurve(VectorArt.P(c, s, 0.14f, -0.14f), VectorArt.P(c, s, 0.06f, 0.12f), VectorArt.P(c, s, 0.14f, 0.38f), bThick, shellDark, 8);
        VectorArt.Gloss(VectorArt.P(c, s, -0.12f, 0.02f), 0.24f * s, 0.08f * s, -8f, 0.22f);

        // Cute upright armadillo ears & pointed snout on right
        VectorArt.Petal(VectorArt.P(c, s, 0.38f, 0.00f), 0.28f * s, 0.13f * s, -110f, shellLight);
        VectorArt.Petal(VectorArt.P(c, s, 0.46f, 0.00f), 0.26f * s, 0.12f * s, -72f, shell);

        Span<Vector2> head =
        [
            VectorArt.P(c, s, 0.34f, -0.02f),
            VectorArt.P(c, s, 0.80f, 0.24f),
            VectorArt.P(c, s, 0.74f, 0.38f),
            VectorArt.P(c, s, 0.34f, 0.38f),
        ];
        VectorArt.Poly(head, skin);
        // Armor plate on forehead
        VectorArt.RotatedEllipse(VectorArt.P(c, s, 0.46f, 0.06f), 0.14f * s, 0.08f * s, 26f, shell);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.78f, 0.28f), 0.055f * s, shellDark);
        VectorArt.CuteEye(VectorArt.P(c, s, 0.50f, 0.18f), 0.075f * s, 0.2f, 0f);
    }

    private static void DrawTrem(Vector2 c, float size, float time)
    {
        var s = size * 0.5f;
        var puff = (time * 0.5f) % 1f;

        // Drifting white Maria-fumaça steam puffs
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.38f - (puff * 0.22f), -0.60f - (puff * 0.16f)), 0.11f * s, Color.White.WithAlpha(0.9f - (puff * 0.45f)));
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.14f - (puff * 0.24f), -0.68f - (puff * 0.12f)), 0.14f * s, Color.White.WithAlpha(0.75f - (puff * 0.4f)));

        // Smokestack
        Span<Vector2> stack =
        [
            VectorArt.P(c, s, 0.30f, -0.14f),
            VectorArt.P(c, s, 0.24f, -0.54f),
            VectorArt.P(c, s, 0.52f, -0.54f),
            VectorArt.P(c, s, 0.46f, -0.14f),
        ];
        VectorArt.Poly(stack, Theme.Hex(0x2E3542));

        // Red driver's cab on left
        VectorArt.RoundedBox(VectorArt.P(c, s, -0.38f, -0.06f), 0.58f * s, 0.80f * s, 0.12f, Theme.Red);
        VectorArt.RoundedBox(VectorArt.P(c, s, -0.38f, -0.48f), 0.70f * s, 0.14f * s, 0.4f, Theme.Yellow);
        VectorArt.RoundedBox(VectorArt.P(c, s, -0.38f, -0.18f), 0.34f * s, 0.28f * s, 0.2f, Theme.Sky.Lighten(0.25f));

        // Cobalt-blue boiler cylinder in front
        VectorArt.RoundedBox(VectorArt.P(c, s, 0.24f, 0.08f), 0.72f * s, 0.48f * s, 0.22f, Theme.Primary);
        // Yellow stripe & headlight
        VectorArt.RoundedBox(VectorArt.P(c, s, 0.24f, 0.08f), 0.70f * s, 0.09f * s, 0.3f, Theme.Yellow);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.62f, 0.04f), 0.08f * s, Theme.Yellow);

        // Yellow cowcatcher front wedge
        VectorArt.Tri(VectorArt.P(c, s, 0.58f, 0.24f), VectorArt.P(c, s, 0.84f, 0.52f), VectorArt.P(c, s, 0.58f, 0.52f), Theme.Orange);

        // Chassis bar & 3 cheerful train wheels
        VectorArt.RoundedBox(VectorArt.P(c, s, -0.04f, 0.38f), 1.32f * s, 0.16f * s, 0.3f, Theme.Hex(0x2E3542));
        DrawTrainWheel(VectorArt.P(c, s, -0.44f, 0.52f), 0.22f * s);
        DrawTrainWheel(VectorArt.P(c, s, 0.02f, 0.54f), 0.19f * s);
        DrawTrainWheel(VectorArt.P(c, s, 0.42f, 0.54f), 0.19f * s);
        // Connecting rod
        VectorArt.Capsule(VectorArt.P(c, s, -0.44f, 0.54f), VectorArt.P(c, s, 0.42f, 0.54f), 0.04f * s, Theme.Yellow);
    }

    private static void DrawTrainWheel(Vector2 pos, float r)
    {
        Raylib.DrawCircleV(pos, r, Theme.Hex(0x2B303A));
        Raylib.DrawCircleV(pos, r * 0.72f, Theme.Red);
        Raylib.DrawCircleV(pos, r * 0.28f, Theme.Yellow);
    }

    internal static void DrawTucano(Vector2 c, float size)
    {
        var s = size * 0.5f;
        var black = Theme.Hex(0x232833);
        var blackSoft = Theme.Hex(0x3B4354);

        // Tail feathers behind-left
        VectorArt.Petal(VectorArt.P(c, s, -0.34f, 0.34f), 0.52f * s, 0.20f * s, 128f, black);

        // Glossy charcoal-black body & wing
        VectorArt.RotatedEllipse(VectorArt.P(c, s, -0.18f, 0.16f), 0.38f * s, 0.48f * s, -12f, black);
        VectorArt.Petal(VectorArt.P(c, s, -0.34f, -0.02f), 0.54f * s, 0.26f * s, 100f, blackSoft);

        // Round black head & snowy-white throat/bib!
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.06f, -0.30f), 0.32f * s, black);
        VectorArt.RotatedEllipse(VectorArt.P(c, s, -0.02f, 0.04f), 0.22f * s, 0.34f * s, -4f, Color.White);
        VectorArt.RotatedEllipse(VectorArt.P(c, s, -0.02f, 0.08f), 0.18f * s, 0.26f * s, -4f, Theme.Yellow.Lighten(0.55f));

        // HUGE unmistakable vibrant orange-yellow toucan beak!
        Span<Vector2> beak =
        [
            VectorArt.P(c, s, 0.10f, -0.48f),
            VectorArt.P(c, s, 0.56f, -0.44f),
            VectorArt.P(c, s, 0.84f, -0.22f),
            VectorArt.P(c, s, 0.80f, -0.04f),
            VectorArt.P(c, s, 0.48f, -0.12f),
            VectorArt.P(c, s, 0.10f, -0.12f),
        ];
        VectorArt.Poly(beak, Theme.Orange);
        // Sunny yellow upper beak ridge
        VectorArt.BezierCurve(VectorArt.P(c, s, 0.14f, -0.42f), VectorArt.P(c, s, 0.52f, -0.40f), VectorArt.P(c, s, 0.74f, -0.24f), 0.09f * s, Theme.Yellow, 10);
        // Classic black beak tip!
        VectorArt.Tri(VectorArt.P(c, s, 0.68f, -0.34f), VectorArt.P(c, s, 0.84f, -0.22f), VectorArt.P(c, s, 0.80f, -0.04f), black);
        Raylib.DrawLineEx(VectorArt.P(c, s, 0.12f, -0.20f), VectorArt.P(c, s, 0.74f, -0.14f), MathF.Max(1.2f, 0.03f * s), Theme.Hex(0xA64B0F));

        // Bright sky-blue toucan eye ring & eye
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.02f, -0.34f), 0.13f * s, Theme.Sky);
        VectorArt.CuteEye(VectorArt.P(c, s, -0.01f, -0.34f), 0.088f * s, 0.25f, 0f);
    }

    private static void DrawUva(Vector2 c, float size)
    {
        var s = size * 0.5f;
        var purple = Theme.Hex(0x7B42BC);
        var purpleDark = Theme.Hex(0x57288F);
        var sheen = Theme.Hex(0xC9A4F5);

        // Vine stem & lush grape leaf at top
        VectorArt.Capsule(VectorArt.P(c, s, 0f, -0.34f), VectorArt.P(c, s, 0.06f, -0.76f), 0.05f * s, Theme.Wood);
        VectorArt.Petal(VectorArt.P(c, s, 0.04f, -0.58f), 0.46f * s, 0.28f * s, -22f, Theme.Green);
        VectorArt.Petal(VectorArt.P(c, s, -0.02f, -0.58f), 0.34f * s, 0.20f * s, -152f, Theme.GreenDark);

        // Triangular bunch of 10 juicy purple grapes
        ReadOnlySpan<(float X, float Y)> grapes =
        [
            (-0.36f, -0.22f), (-0.12f, -0.24f), (0.12f, -0.24f), (0.36f, -0.22f),
            (-0.24f, 0.04f), (0.00f, 0.04f), (0.24f, 0.04f),
            (-0.13f, 0.30f), (0.13f, 0.30f),
            (0.00f, 0.54f),
        ];

        var r = 0.185f * s;
        for (var i = 0; i < grapes.Length; i++)
        {
            var gp = VectorArt.P(c, s, grapes[i].X, grapes[i].Y);
            Raylib.DrawCircleV(gp, r, purpleDark);
            Raylib.DrawCircleV(gp + new Vector2(-0.02f * s, -0.02f * s), r * 0.88f, purple);
            Raylib.DrawCircleV(gp + new Vector2(-0.06f * s, -0.06f * s), r * 0.28f, sheen);
        }
    }

    private static void DrawVaca(Vector2 c, float size)
    {
        var s = size * 0.5f;
        var white = Theme.Panel;
        var spot = Theme.Hex(0x2F3440);
        var muzzle = Theme.Hex(0xFFADC0);
        var horn = Theme.Hex(0xE8C882);

        // Cute little curved horns & floppy ears
        VectorArt.Petal(VectorArt.P(c, s, -0.32f, -0.44f), 0.30f * s, 0.14f * s, -118f, horn);
        VectorArt.Petal(VectorArt.P(c, s, 0.32f, -0.44f), 0.30f * s, 0.14f * s, -62f, horn);
        VectorArt.RotatedEllipse(VectorArt.P(c, s, -0.58f, -0.22f), 0.24f * s, 0.14f * s, -22f, spot);
        VectorArt.RotatedEllipse(VectorArt.P(c, s, 0.58f, -0.22f), 0.24f * s, 0.14f * s, 22f, white);
        VectorArt.RotatedEllipseOutline(VectorArt.P(c, s, 0.58f, -0.22f), 0.24f * s, 0.14f * s, 22f, MathF.Max(1.2f, 0.03f * s), spot);

        // Friendly oval white cow head
        Raylib.DrawEllipseV(VectorArt.P(c, s, 0f, -0.06f), 0.50f * s, 0.50f * s, white);
        VectorArt.RotatedEllipseOutline(VectorArt.P(c, s, 0f, -0.06f), 0.50f * s, 0.50f * s, 0f, MathF.Max(1.3f, 0.032f * s), Theme.Hex(0xB8B2A7));

        // Signature black dairy-cow eye patch & forehead spot
        VectorArt.RotatedEllipse(VectorArt.P(c, s, -0.22f, -0.20f), 0.22f * s, 0.20f * s, -18f, spot);
        VectorArt.RotatedEllipse(VectorArt.P(c, s, 0.28f, -0.34f), 0.14f * s, 0.12f * s, 22f, spot);

        // Big soft pink cow muzzle with nostrils & happy smile
        Raylib.DrawEllipseV(VectorArt.P(c, s, 0f, 0.34f), 0.56f * s, 0.34f * s, muzzle);
        VectorArt.RotatedEllipse(VectorArt.P(c, s, -0.20f, 0.24f), 0.085f * s, 0.06f * s, -16f, Theme.Hex(0xA64B63));
        VectorArt.RotatedEllipse(VectorArt.P(c, s, 0.20f, 0.24f), 0.085f * s, 0.06f * s, 16f, Theme.Hex(0xA64B63));
        VectorArt.Smile(VectorArt.P(c, s, 0f, 0.38f), 0.24f * s, 0.12f * s, MathF.Max(1.5f, 0.042f * s), Theme.Hex(0x8C3A50));

        // Warm eyes
        VectorArt.CuteEye(VectorArt.P(c, s, -0.20f, -0.14f), 0.105f * s, 0f, 0f);
        VectorArt.CuteEye(VectorArt.P(c, s, 0.20f, -0.14f), 0.105f * s, 0f, 0f);
    }

    private static void DrawXicara(Vector2 c, float size, float time)
    {
        var s = size * 0.5f;
        var cupCol = Theme.Hex(0x2EC4B6);
        var cupDark = Theme.Hex(0x1D968B);
        var drink = Theme.Hex(0x7A4924);

        // Gentle animated warm steam curls rising above cup
        var w = MathF.Sin(time * 3f) * 0.07f;
        var stCol = Theme.Hex(0xB8C7D6).WithAlpha(0.75f);
        var stThick = MathF.Max(1.4f, 0.045f * s);
        VectorArt.BezierCurve(VectorArt.P(c, s, -0.18f, -0.28f), VectorArt.P(c, s, -0.28f + w, -0.50f), VectorArt.P(c, s, -0.12f - w, -0.72f), stThick, stCol, 8);
        VectorArt.BezierCurve(VectorArt.P(c, s, 0.12f, -0.28f), VectorArt.P(c, s, 0.24f - w, -0.52f), VectorArt.P(c, s, 0.08f + w, -0.74f), stThick, stCol, 8);

        // Matching ceramic saucer beneath
        Raylib.DrawEllipseV(VectorArt.P(c, s, -0.04f, 0.62f), 0.74f * s, 0.17f * s, cupDark);
        Raylib.DrawEllipseV(VectorArt.P(c, s, -0.04f, 0.58f), 0.70f * s, 0.14f * s, cupCol.Lighten(0.3f));

        // Rounded cup handle on right
        VectorArt.Arc(VectorArt.P(c, s, 0.44f, 0.18f), 0.24f * s, -80f, 85f, MathF.Max(2.2f, 0.11f * s), cupDark, 14);
        VectorArt.Arc(VectorArt.P(c, s, 0.44f, 0.18f), 0.24f * s, -80f, 85f, MathF.Max(1.5f, 0.065f * s), cupCol, 14);

        // Cup bowl
        VectorArt.RoundedBox(VectorArt.P(c, s, -0.06f, 0.04f), 1.02f * s, 0.44f * s, 0.15f, cupCol);
        VectorArt.Pie(VectorArt.P(c, s, -0.06f, 0.10f), 0.51f * s, 0f, 180f, cupCol, 18);
        // Cute decorative yellow band & shine
        VectorArt.RoundedBox(VectorArt.P(c, s, -0.06f, 0.22f), 0.92f * s, 0.10f * s, 0.4f, Theme.Yellow);
        VectorArt.Gloss(VectorArt.P(c, s, -0.34f, 0.14f), 0.08f * s, 0.22f * s, -8f, 0.35f);

        // Cup top rim & warm cocoa/tea surface
        Raylib.DrawEllipseV(VectorArt.P(c, s, -0.06f, -0.14f), 0.51f * s, 0.15f * s, Color.White);
        Raylib.DrawEllipseV(VectorArt.P(c, s, -0.06f, -0.13f), 0.43f * s, 0.11f * s, drink);
    }

    private static void DrawZebra(Vector2 c, float size)
    {
        var s = size * 0.5f;
        var white = Theme.Hex(0xE8ECF2);
        var outline = Theme.Hex(0x7A8394);
        var black = Theme.Hex(0x232730);
        var muzzle = Theme.Hex(0x464C59);

        // Spiky black-and-white zebra mane along upper-left neck
        for (var i = 0; i < 5; i++)
        {
            var mx = -0.34f + (i * 0.08f);
            var my = 0.22f - (i * 0.17f);
            VectorArt.Petal(VectorArt.P(c, s, mx, my), 0.26f * s, 0.14f * s, -148f, i % 2 == 0 ? black : white);
        }

        // Perky zebra ears
        VectorArt.Petal(VectorArt.P(c, s, -0.14f, -0.38f), 0.34f * s, 0.16f * s, -112f, white);
        VectorArt.Petal(VectorArt.P(c, s, -0.14f, -0.44f), 0.22f * s, 0.09f * s, -112f, black);
        VectorArt.Petal(VectorArt.P(c, s, 0.06f, -0.40f), 0.34f * s, 0.16f * s, -74f, white);
        VectorArt.Petal(VectorArt.P(c, s, 0.06f, -0.46f), 0.22f * s, 0.09f * s, -74f, black);

        // Graceful light-gray-tinted neck & head silhouette (pops clearly on cream cards)
        Span<Vector2> neck =
        [
            VectorArt.P(c, s, -0.46f, 0.76f),
            VectorArt.P(c, s, -0.30f, -0.26f),
            VectorArt.P(c, s, 0.18f, -0.22f),
            VectorArt.P(c, s, 0.08f, 0.76f),
        ];
        VectorArt.Poly(neck, white);
        VectorArt.PolyOutline(neck, MathF.Max(1.3f, 0.035f * s), outline);
        VectorArt.RotatedEllipse(VectorArt.P(c, s, 0.14f, -0.06f), 0.44f * s, 0.28f * s, 26f, white);
        VectorArt.RotatedEllipseOutline(VectorArt.P(c, s, 0.14f, -0.06f), 0.44f * s, 0.28f * s, 26f, MathF.Max(1.3f, 0.035f * s), outline);

        // Bold unmistakable curved black zebra stripes!
        var st = MathF.Max(1.8f, 0.085f * s);
        VectorArt.Capsule(VectorArt.P(c, s, -0.34f, 0.56f), VectorArt.P(c, s, 0.00f, 0.46f), st * 0.5f, black);
        VectorArt.Capsule(VectorArt.P(c, s, -0.30f, 0.30f), VectorArt.P(c, s, 0.04f, 0.20f), st * 0.5f, black);
        VectorArt.Capsule(VectorArt.P(c, s, -0.26f, 0.04f), VectorArt.P(c, s, 0.02f, -0.04f), st * 0.5f, black);
        VectorArt.Capsule(VectorArt.P(c, s, -0.04f, -0.34f), VectorArt.P(c, s, -0.02f, -0.14f), st * 0.42f, black);
        VectorArt.Capsule(VectorArt.P(c, s, 0.16f, -0.28f), VectorArt.P(c, s, 0.10f, -0.10f), st * 0.42f, black);

        // Dark velvety zebra muzzle on right
        VectorArt.RotatedEllipse(VectorArt.P(c, s, 0.50f, 0.12f), 0.24f * s, 0.20f * s, 24f, muzzle);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.58f, 0.06f), 0.045f * s, black);
        VectorArt.Smile(VectorArt.P(c, s, 0.50f, 0.18f), 0.10f * s, 0.06f * s, MathF.Max(1.2f, 0.035f * s), black);

        // Bright expressive eye
        VectorArt.CuteEye(VectorArt.P(c, s, 0.18f, -0.08f), 0.095f * s, 0.25f, 0f);
    }
}
