using System.Numerics;
using AlphaKids.Game.Rendering;
using Raylib_cs;

namespace AlphaKids.Game.Art;

/// <summary>
/// Procedural storybook illustrations for the first 24 <see cref="Domain.Art.ArtKeys.Words"/> entries (abacaxi .. jacare).
/// </summary>
internal static class WordIconsPart1
{
    public static bool TryDraw(string key, Vector2 c, float size, float time)
    {
        switch (key)
        {
            case "abacaxi": DrawAbacaxi(c, size); return true;
            case "abelha": DrawAbelha(c, size, time); return true;
            case "arara": DrawArara(c, size, time); return true;
            case "banana": DrawBanana(c, size); return true;
            case "bola": DrawBola(c, size); return true;
            case "boneca": DrawBoneca(c, size); return true;
            case "boto": DrawBoto(c, size, time); return true;
            case "caju": DrawCaju(c, size); return true;
            case "carro": DrawCarro(c, size); return true;
            case "casa": DrawCasa(c, size); return true;
            case "chave": DrawChave(c, size, time); return true;
            case "chuva": DrawChuva(c, size, time); return true;
            case "coco": DrawCoco(c, size); return true;
            case "dado": DrawDado(c, size); return true;
            case "elefante": DrawElefante(c, size); return true;
            case "estrela": DrawEstrela(c, size, time); return true;
            case "faca": DrawFaca(c, size); return true;
            case "flor": DrawFlor(c, size, time); return true;
            case "foca": DrawFoca(c, size); return true;
            case "fogueira": DrawFogueira(c, size, time); return true;
            case "gato": DrawGato(c, size); return true;
            case "hipopotamo": DrawHipopotamo(c, size); return true;
            case "ilha": DrawIlha(c, size, time); return true;
            case "jacare": DrawJacare(c, size); return true;
            default: return false;
        }
    }

    private static void DrawAbacaxi(Vector2 c, float size)
    {
        var s = size * 0.5f;
        VectorArt.SoftShadow(VectorArt.P(c, s, 0f, 0.78f), 0.44f * s, 0.12f * s);

        // Lush spiky green crown
        var crownBase = VectorArt.P(c, s, 0f, -0.22f);
        VectorArt.Petal(crownBase, 0.54f * s, 0.22f * s, -135f, Theme.GreenDark);
        VectorArt.Petal(crownBase, 0.54f * s, 0.22f * s, -45f, Theme.GreenDark);
        VectorArt.Petal(crownBase, 0.62f * s, 0.24f * s, -112f, Theme.Green);
        VectorArt.Petal(crownBase, 0.62f * s, 0.24f * s, -68f, Theme.Green);
        VectorArt.Petal(crownBase, 0.68f * s, 0.26f * s, -90f, Theme.Green.Lighten(0.14f));

        // Plump golden pineapple body
        var bodyC = VectorArt.P(c, s, 0f, 0.22f);
        Raylib.DrawEllipseV(bodyC, 0.48f * s, 0.56f * s, Theme.Hex(0xE09018));
        Raylib.DrawEllipseV(bodyC + new Vector2(-0.02f * s, -0.02f * s), 0.44f * s, 0.52f * s, Theme.Yellow);

        // Crisscross diamond pattern
        var lineCol = Theme.Hex(0xC97610).WithAlpha(0.7f);
        var thick = MathF.Max(1.3f, 0.045f * s);
        Raylib.DrawLineEx(VectorArt.P(c, s, -0.32f, -0.05f), VectorArt.P(c, s, 0.28f, 0.56f), thick, lineCol);
        Raylib.DrawLineEx(VectorArt.P(c, s, -0.14f, -0.22f), VectorArt.P(c, s, 0.38f, 0.32f), thick, lineCol);
        Raylib.DrawLineEx(VectorArt.P(c, s, -0.38f, 0.24f), VectorArt.P(c, s, 0.06f, 0.68f), thick, lineCol);
        Raylib.DrawLineEx(VectorArt.P(c, s, 0.32f, -0.05f), VectorArt.P(c, s, -0.28f, 0.56f), thick, lineCol);
        Raylib.DrawLineEx(VectorArt.P(c, s, 0.14f, -0.22f), VectorArt.P(c, s, -0.38f, 0.32f), thick, lineCol);
        Raylib.DrawLineEx(VectorArt.P(c, s, 0.38f, 0.24f), VectorArt.P(c, s, -0.06f, 0.68f), thick, lineCol);

        // Golden highlights
        VectorArt.Gloss(VectorArt.P(c, s, -0.17f, 0.06f), 0.12f * s, 0.24f * s, -16f, 0.35f);
    }

    private static void DrawAbelha(Vector2 c, float size, float time)
    {
        var s = size * 0.5f;
        var flutter = MathF.Sin(time * 18f) * 9f;
        var hover = MathF.Sin(time * 4f) * 0.04f * s;
        var bc = c + new Vector2(0f, hover);

        // Translucent buzzing wings
        VectorArt.RotatedEllipse(VectorArt.P(bc, s, -0.14f, -0.38f), 0.24f * s, 0.34f * s, -22f + flutter, Theme.Sky.Lighten(0.45f).WithAlpha(0.88f));
        VectorArt.RotatedEllipseOutline(VectorArt.P(bc, s, -0.14f, -0.38f), 0.24f * s, 0.34f * s, -22f + flutter, MathF.Max(1.2f, 0.03f * s), Theme.Sky.Darken(0.15f));
        VectorArt.RotatedEllipse(VectorArt.P(bc, s, 0.14f, -0.34f), 0.20f * s, 0.30f * s, 18f - flutter, Color.White.WithAlpha(0.85f));
        VectorArt.RotatedEllipseOutline(VectorArt.P(bc, s, 0.14f, -0.34f), 0.20f * s, 0.30f * s, 18f - flutter, MathF.Max(1.2f, 0.03f * s), Theme.Sky.Darken(0.12f));

        // Little stinger on left
        VectorArt.Tri(
            VectorArt.P(bc, s, -0.54f, 0.02f),
            VectorArt.P(bc, s, -0.54f, 0.20f),
            VectorArt.P(bc, s, -0.78f, 0.11f),
            Theme.Hex(0x3B2B20));

        // Plump sunny-yellow oval body
        var bodyC = VectorArt.P(bc, s, -0.02f, 0.12f);
        Raylib.DrawEllipseV(bodyC, 0.58f * s, 0.42f * s, Theme.Hex(0xE8AA14));
        Raylib.DrawEllipseV(bodyC + new Vector2(0f, -0.02f * s), 0.55f * s, 0.38f * s, Theme.Yellow);

        // Bold dark-brown honeybee stripes
        var stripeCol = Theme.Hex(0x3B2B20);
        VectorArt.RoundedBox(VectorArt.P(bc, s, -0.28f, 0.12f), 0.14f * s, 0.66f * s, 0.5f, stripeCol);
        VectorArt.RoundedBox(VectorArt.P(bc, s, -0.02f, 0.12f), 0.15f * s, 0.74f * s, 0.5f, stripeCol);
        VectorArt.RoundedBox(VectorArt.P(bc, s, 0.24f, 0.12f), 0.14f * s, 0.64f * s, 0.5f, stripeCol);

        // Cheerful head on right
        var headC = VectorArt.P(bc, s, 0.44f, 0.06f);
        Raylib.DrawCircleV(headC, 0.28f * s, Theme.Yellow);
        // Cute antennae
        VectorArt.BezierCurve(VectorArt.P(bc, s, 0.46f, -0.18f), VectorArt.P(bc, s, 0.56f, -0.44f), VectorArt.P(bc, s, 0.70f, -0.46f), MathF.Max(1.4f, 0.045f * s), stripeCol, 8);
        VectorArt.BezierCurve(VectorArt.P(bc, s, 0.36f, -0.20f), VectorArt.P(bc, s, 0.40f, -0.46f), VectorArt.P(bc, s, 0.52f, -0.52f), MathF.Max(1.4f, 0.045f * s), stripeCol, 8);
        Raylib.DrawCircleV(VectorArt.P(bc, s, 0.70f, -0.46f), 0.06f * s, stripeCol);
        Raylib.DrawCircleV(VectorArt.P(bc, s, 0.52f, -0.52f), 0.06f * s, stripeCol);

        VectorArt.CuteEye(VectorArt.P(bc, s, 0.50f, -0.01f), 0.105f * s, 0.25f, -0.1f);
        VectorArt.Cheek(VectorArt.P(bc, s, 0.40f, 0.13f), 0.08f * s, 0.05f * s, 0.55f);
        VectorArt.Smile(VectorArt.P(bc, s, 0.53f, 0.12f), 0.10f * s, 0.08f * s, MathF.Max(1.3f, 0.04f * s), stripeCol);
    }

    internal static void DrawArara(Vector2 c, float size, float time)
    {
        var s = size * 0.5f;
        var sway = MathF.Sin(time * 2.5f) * 3f;
        var deepBlue = Theme.PrimaryDark;
        var blue = Theme.Primary;
        var lightBlue = Theme.Hex(0x4D9BFF);

        // Long graceful cobalt tail
        VectorArt.Petal(VectorArt.P(c, s, -0.18f, 0.30f), 0.76f * s, 0.24f * s, 122f + sway, deepBlue);
        VectorArt.Petal(VectorArt.P(c, s, -0.12f, 0.30f), 0.68f * s, 0.19f * s, 114f + sway, blue);

        // Body & folded wing
        VectorArt.RotatedEllipse(VectorArt.P(c, s, -0.04f, 0.20f), 0.36f * s, 0.46f * s, -12f, blue);
        VectorArt.RotatedEllipse(VectorArt.P(c, s, 0.06f, 0.22f), 0.22f * s, 0.32f * s, -8f, lightBlue);
        VectorArt.Petal(VectorArt.P(c, s, -0.22f, -0.02f), 0.60f * s, 0.30f * s, 102f, deepBlue);
        VectorArt.Petal(VectorArt.P(c, s, -0.18f, 0.00f), 0.48f * s, 0.22f * s, 98f, lightBlue);

        // Head & 3-feather crest
        var headC = VectorArt.P(c, s, 0.08f, -0.32f);
        VectorArt.Petal(VectorArt.P(c, s, -0.02f, -0.56f), 0.32f * s, 0.14f * s, -120f, deepBlue);
        VectorArt.Petal(VectorArt.P(c, s, 0.04f, -0.58f), 0.36f * s, 0.15f * s, -98f, blue);
        Raylib.DrawCircleV(headC, 0.33f * s, blue);

        // Signature hyacinth yellow eye ring & chin patch
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.14f, -0.36f), 0.14f * s, Theme.Yellow);
        VectorArt.CuteEye(VectorArt.P(c, s, 0.15f, -0.36f), 0.095f * s, 0.25f, -0.05f);
        VectorArt.RotatedEllipse(VectorArt.P(c, s, 0.28f, -0.16f), 0.14f * s, 0.08f * s, -14f, Theme.Yellow);

        // Curved dark hooked beak
        Span<Vector2> beak =
        [
            VectorArt.P(c, s, 0.24f, -0.34f),
            VectorArt.P(c, s, 0.46f, -0.32f),
            VectorArt.P(c, s, 0.62f, -0.18f),
            VectorArt.P(c, s, 0.56f, -0.04f),
            VectorArt.P(c, s, 0.44f, -0.16f),
            VectorArt.P(c, s, 0.24f, -0.18f),
        ];
        VectorArt.Poly(beak, Theme.Hex(0x282E3A));
        VectorArt.Gloss(VectorArt.P(c, s, 0.42f, -0.26f), 0.09f * s, 0.03f * s, 16f, 0.35f);
    }

    private static void DrawBanana(Vector2 c, float size)
    {
        var s = size * 0.5f;
        VectorArt.SoftShadow(VectorArt.P(c, s, 0.04f, 0.72f), 0.52f * s, 0.12f * s);

        // Back banana in bunch
        var backC = VectorArt.P(c, s, -0.14f, -0.14f);
        VectorArt.Crescent(backC, 0.72f * s, 0.38f, 128f, 70f, Theme.Hex(0xE8B217), 18);

        // Main glossy bright yellow banana in front
        var frontC = VectorArt.P(c, s, -0.04f, -0.18f);
        VectorArt.Crescent(frontC, 0.80f * s, 0.44f, 126f, 74f, Theme.Yellow, 20);
        // Inner creamy highlight curve
        VectorArt.Arc(frontC, 0.66f * s, 72f, 172f, MathF.Max(1.6f, 0.07f * s), Theme.Hex(0xFFF3A8), 14);
        // Subtle warm shading on bottom ridge
        VectorArt.Arc(frontC, 0.76f * s, 80f, 166f, MathF.Max(1.3f, 0.04f * s), Theme.Hex(0xD99A10).WithAlpha(0.55f), 14);

        // Dark brown stem & bottom tip connected cleanly to banana ends
        var stem = Theme.Hex(0x6E4726);
        VectorArt.Capsule(VectorArt.P(c, s, 0.42f, 0.42f), VectorArt.P(c, s, 0.56f, 0.34f), 0.065f * s, stem);
        VectorArt.Capsule(VectorArt.P(c, s, -0.66f, -0.34f), VectorArt.P(c, s, -0.76f, -0.52f), 0.075f * s, stem);
    }

    private static void DrawBola(Vector2 c, float size)
    {
        var s = size * 0.5f;
        var r = 0.78f * s;
        VectorArt.SoftShadow(VectorArt.P(c, s, 0f, 0.80f), 0.56f * s, 0.12f * s);

        // Bright white soccer ball sphere with cool shadow edge
        var dark = Theme.Hex(0x2B303D);
        Raylib.DrawCircleV(c, r, Theme.Hex(0xD8E0EA));
        Raylib.DrawCircleV(c + new Vector2(-0.04f * s, -0.04f * s), r * 0.94f, Theme.Panel);

        // Seam lines radiating from center pentagon
        var seamThick = MathF.Max(1.4f, 0.042f * s);
        for (var i = 0; i < 5; i++)
        {
            var a = (-90f + (i * 72f)) * VectorArt.Deg2Rad;
            var dir = new Vector2(MathF.Cos(a), MathF.Sin(a));
            var pIn = c + (dir * (r * 0.34f));
            var pOut = c + (dir * (r * 0.84f));
            Raylib.DrawLineEx(pIn, pOut, seamThick, dark);

            // Outer pentagon patch along perimeter
            var edgeC = c + (dir * (r * 0.92f));
            var perp = new Vector2(-dir.Y, dir.X);
            VectorArt.Tri(
                pOut,
                edgeC + (perp * (r * 0.25f)),
                edgeC - (perp * (r * 0.25f)),
                dark);
        }

        // Bold central dark pentagon
        Raylib.DrawPoly(c, 5, r * 0.36f, -18f, dark);
        // Clean outer ball outline & glossy sheen
        VectorArt.Arc(c, r, 0f, 360f, MathF.Max(1.5f, 0.045f * s), dark, 28);
        VectorArt.Gloss(VectorArt.P(c, s, -0.26f, -0.32f), 0.20f * s, 0.11f * s, -35f, 0.6f);
    }

    private static void DrawBoneca(Vector2 c, float size)
    {
        var s = size * 0.5f;
        var skin = Theme.Hex(0xF5C29B);
        var hair = Theme.Hex(0x5C3A21);
        var dress = Theme.Pink;
        var bow = Theme.Yellow;

        // Cute shoes & legs
        VectorArt.Capsule(VectorArt.P(c, s, -0.15f, 0.56f), VectorArt.P(c, s, -0.15f, 0.76f), 0.07f * s, skin);
        VectorArt.Capsule(VectorArt.P(c, s, 0.15f, 0.56f), VectorArt.P(c, s, 0.15f, 0.76f), 0.07f * s, skin);
        Raylib.DrawEllipseV(VectorArt.P(c, s, -0.18f, 0.79f), 0.12f * s, 0.08f * s, Theme.Red);
        Raylib.DrawEllipseV(VectorArt.P(c, s, 0.18f, 0.79f), 0.12f * s, 0.08f * s, Theme.Red);

        // Outstretched cute arms
        VectorArt.Capsule(VectorArt.P(c, s, -0.24f, 0.16f), VectorArt.P(c, s, -0.58f, 0.30f), 0.08f * s, skin);
        VectorArt.Capsule(VectorArt.P(c, s, 0.24f, 0.16f), VectorArt.P(c, s, 0.58f, 0.30f), 0.08f * s, skin);

        // Flared pink storybook dress
        Span<Vector2> skirt =
        [
            VectorArt.P(c, s, -0.22f, 0.04f),
            VectorArt.P(c, s, 0.22f, 0.04f),
            VectorArt.P(c, s, 0.48f, 0.64f),
            VectorArt.P(c, s, -0.48f, 0.64f),
        ];
        VectorArt.Poly(skirt, dress);
        // Polka dots & yellow hem
        Raylib.DrawCircleV(VectorArt.P(c, s, 0f, 0.26f), 0.06f * s, Color.White.WithAlpha(0.85f));
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.20f, 0.44f), 0.06f * s, Color.White.WithAlpha(0.85f));
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.20f, 0.44f), 0.06f * s, Color.White.WithAlpha(0.85f));
        VectorArt.Capsule(VectorArt.P(c, s, -0.45f, 0.63f), VectorArt.P(c, s, 0.45f, 0.63f), 0.04f * s, bow);

        // Hair pigtails + yellow bows
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.48f, -0.34f), 0.21f * s, hair);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.48f, -0.34f), 0.21f * s, hair);
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.34f, -0.48f), 0.09f * s, bow);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.34f, -0.48f), 0.09f * s, bow);

        // Round head & bangs
        var headC = VectorArt.P(c, s, 0f, -0.34f);
        Raylib.DrawCircleV(headC, 0.35f * s, hair);
        Raylib.DrawCircleV(headC + new Vector2(0f, 0.04f * s), 0.32f * s, skin);
        VectorArt.Pie(headC, 0.35f * s, 200f, 340f, hair, 14);

        // Expressive face
        VectorArt.CuteEye(VectorArt.P(c, s, -0.12f, -0.32f), 0.075f * s, 0f, 0f);
        VectorArt.CuteEye(VectorArt.P(c, s, 0.12f, -0.32f), 0.075f * s, 0f, 0f);
        VectorArt.Cheek(VectorArt.P(c, s, -0.19f, -0.22f), 0.07f * s, 0.045f * s, 0.55f);
        VectorArt.Cheek(VectorArt.P(c, s, 0.19f, -0.22f), 0.07f * s, 0.045f * s, 0.55f);
        VectorArt.Smile(VectorArt.P(c, s, 0f, -0.21f), 0.11f * s, 0.08f * s, MathF.Max(1.4f, 0.04f * s), Theme.Hex(0x8C3B3B));
    }

    internal static void DrawBoto(Vector2 c, float size, float time)
    {
        var s = size * 0.5f;
        var pink = Theme.Hex(0xFF7CAB);
        var pinkLight = Theme.Hex(0xFFC2DA);
        var pinkDeep = Theme.Hex(0xE05589);
        var bob = MathF.Sin(time * 3f) * 0.04f * s;
        var bc = c + new Vector2(0f, bob);

        // Tail fluke on left
        VectorArt.Petal(VectorArt.P(bc, s, -0.46f, 0.18f), 0.36f * s, 0.18f * s, -145f, pinkDeep);
        VectorArt.Petal(VectorArt.P(bc, s, -0.46f, 0.18f), 0.36f * s, 0.18f * s, 142f, pinkDeep);

        // Arched graceful pink river dolphin body
        VectorArt.RotatedEllipse(VectorArt.P(bc, s, -0.02f, -0.02f), 0.54f * s, 0.34f * s, -12f, pink);
        VectorArt.RotatedEllipse(VectorArt.P(bc, s, -0.26f, 0.12f), 0.32f * s, 0.19f * s, -28f, pink);
        // Soft pale belly curve
        VectorArt.RotatedEllipse(VectorArt.P(bc, s, 0.04f, 0.10f), 0.38f * s, 0.18f * s, -8f, pinkLight);

        // Signature long slender Amazon boto snout / rostrum!
        VectorArt.Capsule(VectorArt.P(bc, s, 0.36f, -0.04f), VectorArt.P(bc, s, 0.78f, 0.08f), 0.095f * s, pink);
        // Rounded forehead melon
        Raylib.DrawCircleV(VectorArt.P(bc, s, 0.28f, -0.14f), 0.24f * s, pink);
        // Flipper
        VectorArt.Petal(VectorArt.P(bc, s, 0.08f, 0.16f), 0.34f * s, 0.16f * s, 118f, pinkDeep);

        // Cute smiling face
        VectorArt.CuteEye(VectorArt.P(bc, s, 0.34f, -0.14f), 0.08f * s, 0.25f, 0f);
        VectorArt.Cheek(VectorArt.P(bc, s, 0.26f, -0.03f), 0.07f * s, 0.04f * s, 0.5f);
        VectorArt.Smile(VectorArt.P(bc, s, 0.52f, 0.03f), 0.15f * s, 0.06f * s, MathF.Max(1.3f, 0.038f * s), pinkDeep);
        VectorArt.Gloss(VectorArt.P(bc, s, -0.04f, -0.22f), 0.20f * s, 0.07f * s, -18f, 0.38f);

        // Turquoise Amazon river ripples underneath
        var waveCol = Theme.Sea;
        VectorArt.Arc(VectorArt.P(c, s, -0.34f, 0.72f), 0.26f * s, 210f, 330f, MathF.Max(1.8f, 0.06f * s), waveCol, 10);
        VectorArt.Arc(VectorArt.P(c, s, 0.10f, 0.72f), 0.26f * s, 210f, 330f, MathF.Max(1.8f, 0.06f * s), waveCol, 10);
        VectorArt.Arc(VectorArt.P(c, s, 0.50f, 0.72f), 0.22f * s, 210f, 330f, MathF.Max(1.8f, 0.06f * s), waveCol, 10);
    }

    internal static void DrawCaju(Vector2 c, float size)
    {
        var s = size * 0.5f;
        VectorArt.SoftShadow(VectorArt.P(c, s, 0.02f, 0.80f), 0.42f * s, 0.10f * s);

        // Iconic brown curved cashew nut hanging at the bottom!
        var nutC = VectorArt.P(c, s, 0.06f, 0.48f);
        VectorArt.Crescent(nutC, 0.32f * s, 0.62f, 82f, 92f, Theme.Hex(0x6E5643), 16);
        VectorArt.Gloss(VectorArt.P(c, s, 0.16f, 0.56f), 0.08f * s, 0.04f * s, 20f, 0.3f);

        // Juicy orange-gold Brazilian cashew apple (pear silhouette)
        VectorArt.RotatedEllipse(VectorArt.P(c, s, -0.04f, -0.22f), 0.28f * s, 0.30f * s, -12f, Theme.Hex(0xF57921));
        VectorArt.RotatedEllipse(VectorArt.P(c, s, 0.02f, 0.08f), 0.44f * s, 0.40f * s, -8f, Theme.Hex(0xFF9F1C));
        VectorArt.RotatedEllipse(VectorArt.P(c, s, 0.10f, 0.06f), 0.32f * s, 0.34f * s, -4f, Theme.Yellow);
        // Warm vermilion blush near top
        VectorArt.RotatedEllipse(VectorArt.P(c, s, -0.14f, -0.14f), 0.22f * s, 0.26f * s, -16f, Theme.Red.WithAlpha(0.55f));
        VectorArt.Gloss(VectorArt.P(c, s, 0.18f, -0.02f), 0.09f * s, 0.20f * s, 12f, 0.42f);

        // Stem & vibrant tropical leaf at top
        VectorArt.Capsule(VectorArt.P(c, s, -0.10f, -0.48f), VectorArt.P(c, s, -0.18f, -0.74f), 0.045f * s, Theme.Wood);
        VectorArt.Petal(VectorArt.P(c, s, -0.12f, -0.56f), 0.52f * s, 0.26f * s, -22f, Theme.Green);
        Raylib.DrawLineEx(VectorArt.P(c, s, -0.08f, -0.57f), VectorArt.P(c, s, 0.28f, -0.70f), MathF.Max(1.2f, 0.03f * s), Theme.GreenDark);
    }

    private static void DrawCarro(Vector2 c, float size)
    {
        var s = size * 0.5f;
        VectorArt.SoftShadow(VectorArt.P(c, s, 0f, 0.58f), 0.80f * s, 0.12f * s);

        var red = Theme.Red;
        var redDark = Theme.Hex(0xB82E33);
        var windowCol = Theme.Sky.Lighten(0.25f);

        // Rounded upper car cabin
        Span<Vector2> cabin =
        [
            VectorArt.P(c, s, -0.48f, 0.04f),
            VectorArt.P(c, s, -0.28f, -0.40f),
            VectorArt.P(c, s, 0.24f, -0.40f),
            VectorArt.P(c, s, 0.48f, 0.04f),
        ];
        VectorArt.Poly(cabin, red);
        VectorArt.RoundedBox(VectorArt.P(c, s, -0.02f, -0.20f), 0.62f * s, 0.40f * s, 0.45f, red);

        // Windows
        Span<Vector2> winBack =
        [
            VectorArt.P(c, s, -0.36f, -0.02f),
            VectorArt.P(c, s, -0.22f, -0.32f),
            VectorArt.P(c, s, -0.03f, -0.32f),
            VectorArt.P(c, s, -0.03f, -0.02f),
        ];
        Span<Vector2> winFront =
        [
            VectorArt.P(c, s, 0.05f, -0.02f),
            VectorArt.P(c, s, 0.05f, -0.32f),
            VectorArt.P(c, s, 0.21f, -0.32f),
            VectorArt.P(c, s, 0.38f, -0.02f),
        ];
        VectorArt.Poly(winBack, windowCol);
        VectorArt.Poly(winFront, windowCol);

        // Lower car body
        VectorArt.RoundedBox(VectorArt.P(c, s, 0f, 0.20f), 1.56f * s, 0.48f * s, 0.45f, red);
        VectorArt.RoundedBox(VectorArt.P(c, s, 0f, 0.34f), 1.54f * s, 0.14f * s, 0.5f, redDark);

        // Headlight & taillight
        Raylib.DrawEllipseV(VectorArt.P(c, s, 0.72f, 0.14f), 0.09f * s, 0.11f * s, Theme.Yellow);
        Raylib.DrawEllipseV(VectorArt.P(c, s, -0.73f, 0.14f), 0.07f * s, 0.10f * s, Theme.Orange);

        // Wheels
        var tire = Theme.Hex(0x2D333E);
        var hub = Theme.Hex(0xE8ECEF);
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.44f, 0.42f), 0.22f * s, tire);
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.44f, 0.42f), 0.11f * s, hub);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.44f, 0.42f), 0.22f * s, tire);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.44f, 0.42f), 0.11f * s, hub);
    }

    private static void DrawCasa(Vector2 c, float size)
    {
        var s = size * 0.5f;

        // Patch of green lawn
        Raylib.DrawEllipseV(VectorArt.P(c, s, 0f, 0.74f), 0.80f * s, 0.14f * s, Theme.Green);

        // Chimney behind roof
        VectorArt.RoundedBox(VectorArt.P(c, s, 0.40f, -0.44f), 0.20f * s, 0.42f * s, 0.15f, Theme.Hex(0xB84A39));

        // Cozy cream cottage walls
        VectorArt.RoundedBox(VectorArt.P(c, s, 0f, 0.34f), 1.12f * s, 0.76f * s, 0.08f, Theme.Hex(0xFFF3D6), Theme.Hex(0xD9C29C), MathF.Max(1.4f, 0.035f * s));

        // Terracotta pitched roof
        VectorArt.Tri(
            VectorArt.P(c, s, -0.76f, 0.02f),
            VectorArt.P(c, s, 0f, -0.70f),
            VectorArt.P(c, s, 0.76f, 0.02f),
            Theme.Hex(0xD95338));
        VectorArt.Capsule(VectorArt.P(c, s, -0.76f, 0.02f), VectorArt.P(c, s, 0f, -0.70f), 0.055f * s, Theme.Hex(0xB33D26));
        VectorArt.Capsule(VectorArt.P(c, s, 0f, -0.70f), VectorArt.P(c, s, 0.76f, 0.02f), 0.055f * s, Theme.Hex(0xB33D26));

        // Wooden door + golden knob
        VectorArt.RoundedBox(VectorArt.P(c, s, -0.22f, 0.46f), 0.32f * s, 0.50f * s, 0.25f, Theme.Wood);
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.12f, 0.48f), 0.04f * s, Theme.Yellow);

        // Bright 4-pane window
        var winC = VectorArt.P(c, s, 0.26f, 0.34f);
        VectorArt.RoundedBox(winC, 0.34f * s, 0.32f * s, 0.15f, Theme.Sky.Lighten(0.2f), Theme.Wood, MathF.Max(1.5f, 0.04f * s));
        Raylib.DrawLineEx(winC + new Vector2(-0.16f * s, 0f), winC + new Vector2(0.16f * s, 0f), MathF.Max(1.2f, 0.035f * s), Theme.Wood);
        Raylib.DrawLineEx(winC + new Vector2(0f, -0.15f * s), winC + new Vector2(0f, 0.15f * s), MathF.Max(1.2f, 0.035f * s), Theme.Wood);
    }

    private static void DrawChave(Vector2 c, float size, float time)
    {
        var s = size * 0.5f;
        var gold = Theme.Yellow;
        var goldDark = Theme.Hex(0xD99416);

        // Angled golden vintage key from upper-left to lower-right
        var bowC = VectorArt.P(c, s, -0.34f, -0.30f);
        var tip = VectorArt.P(c, s, 0.64f, 0.60f);

        // Shaft
        VectorArt.Capsule(bowC + new Vector2(0.16f * s, 0.15f * s), tip, 0.105f * s, goldDark);
        VectorArt.Capsule(bowC + new Vector2(0.16f * s, 0.15f * s), tip, 0.075f * s, gold);

        // Key teeth notches
        VectorArt.Capsule(VectorArt.P(c, s, 0.30f, 0.30f), VectorArt.P(c, s, 0.14f, 0.48f), 0.075f * s, goldDark);
        VectorArt.Capsule(VectorArt.P(c, s, 0.30f, 0.30f), VectorArt.P(c, s, 0.16f, 0.45f), 0.052f * s, gold);
        VectorArt.Capsule(VectorArt.P(c, s, 0.50f, 0.48f), VectorArt.P(c, s, 0.32f, 0.68f), 0.075f * s, goldDark);
        VectorArt.Capsule(VectorArt.P(c, s, 0.50f, 0.48f), VectorArt.P(c, s, 0.34f, 0.65f), 0.052f * s, gold);

        // Ornate circular key bow with hole
        Raylib.DrawCircleV(bowC, 0.38f * s, goldDark);
        Raylib.DrawCircleV(bowC, 0.32f * s, gold);
        Raylib.DrawCircleV(bowC, 0.14f * s, Theme.Panel);
        VectorArt.Arc(bowC, 0.14f * s, 0f, 360f, MathF.Max(1.2f, 0.035f * s), goldDark, 16);

        // Subtle shine sparkle
        Shapes.DrawSparkle(VectorArt.P(c, s, -0.54f, -0.54f), 0.15f * s, Theme.Yellow.Lighten(0.35f), time * 45f);
    }

    private static void DrawChuva(Vector2 c, float size, float time)
    {
        var s = size * 0.5f;

        // Animated falling cyan raindrops below cloud
        var dropCol = Theme.Hex(0x2F9BF2);
        var dropLight = Theme.Sky.Lighten(0.25f);
        ReadOnlySpan<float> dropX = [-0.46f, -0.16f, 0.16f, 0.46f, 0.0f];
        ReadOnlySpan<float> phase = [0.0f, 0.35f, 0.70f, 0.20f, 0.55f];
        for (var i = 0; i < dropX.Length; i++)
        {
            var cycle = ((time * 0.85f) + phase[i]) % 1f;
            var y = 0.08f + (cycle * 0.58f);
            var alpha = cycle < 0.15f ? cycle / 0.15f : cycle > 0.82f ? (1f - cycle) / 0.18f : 1f;
            var tipPos = VectorArt.P(c, s, dropX[i], y);
            VectorArt.Petal(tipPos, 0.24f * s, 0.15f * s, 95f, dropCol.WithAlpha(alpha));
            Raylib.DrawCircleV(tipPos + new Vector2(-0.02f * s, 0.12f * s), 0.025f * s, dropLight.WithAlpha(alpha));
        }

        // Fluffy blue-tinted rain cloud
        var cloudShadow = Theme.Hex(0x9BC3E6);
        var cloudFill = Theme.Hex(0xE8F5FF);
        var cloudY = -0.22f;
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.40f, cloudY + 0.06f), 0.28f * s, cloudShadow);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0f, cloudY - 0.12f), 0.38f * s, cloudShadow);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.40f, cloudY + 0.06f), 0.27f * s, cloudShadow);
        VectorArt.RoundedBox(VectorArt.P(c, s, 0f, cloudY + 0.14f), 1.04f * s, 0.36f * s, 0.6f, cloudShadow);

        Raylib.DrawCircleV(VectorArt.P(c, s, -0.40f, cloudY + 0.01f), 0.26f * s, cloudFill);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0f, cloudY - 0.16f), 0.36f * s, cloudFill);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.40f, cloudY + 0.01f), 0.25f * s, cloudFill);
        VectorArt.RoundedBox(VectorArt.P(c, s, 0f, cloudY + 0.08f), 1.00f * s, 0.32f * s, 0.6f, cloudFill);
    }

    private static void DrawCoco(Vector2 c, float size)
    {
        var s = size * 0.5f;
        VectorArt.SoftShadow(VectorArt.P(c, s, 0.04f, 0.72f), 0.62f * s, 0.12f * s);

        var shellDark = Theme.Hex(0x5E3A1F);
        var shellMid = Theme.Hex(0x82512D);

        // Whole brown coconut behind-left with the 3 iconic dark dimples
        var wholeC = VectorArt.P(c, s, -0.18f, -0.12f);
        Raylib.DrawCircleV(wholeC, 0.52f * s, shellDark);
        Raylib.DrawCircleV(wholeC + new Vector2(-0.03f * s, -0.03f * s), 0.46f * s, shellMid);
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.34f, -0.26f), 0.065f * s, shellDark);
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.16f, -0.34f), 0.065f * s, shellDark);
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.24f, -0.14f), 0.065f * s, shellDark);

        // Halved coconut in front-right showing crisp white coconut meat!
        var halfC = VectorArt.P(c, s, 0.24f, 0.24f);
        VectorArt.RotatedEllipse(halfC + new Vector2(0.04f * s, 0.06f * s), 0.44f * s, 0.40f * s, -22f, shellDark);
        VectorArt.RotatedEllipse(halfC, 0.42f * s, 0.37f * s, -22f, Color.White);
        VectorArt.RotatedEllipse(halfC, 0.27f * s, 0.23f * s, -22f, Theme.Hex(0xDCE7EE));
        VectorArt.RotatedEllipse(halfC + new Vector2(0.03f * s, 0.03f * s), 0.21f * s, 0.17f * s, -22f, Theme.Hex(0xC5D6E0));
    }

    private static void DrawDado(Vector2 c, float size)
    {
        var s = size * 0.5f;
        VectorArt.SoftShadow(VectorArt.P(c, s, 0.04f, 0.78f), 0.58f * s, 0.12f * s);

        var cream = Theme.Panel;
        var sideShade = Theme.Hex(0xE6DFD1);
        var topShade = Theme.Hex(0xF5F0E4);
        var outline = Theme.Hex(0x4A443C);

        // Subtle 3D top & right faces
        Span<Vector2> topFace =
        [
            VectorArt.P(c, s, -0.52f, -0.44f),
            VectorArt.P(c, s, -0.26f, -0.68f),
            VectorArt.P(c, s, 0.64f, -0.68f),
            VectorArt.P(c, s, 0.42f, -0.44f),
        ];
        Span<Vector2> rightFace =
        [
            VectorArt.P(c, s, 0.42f, -0.44f),
            VectorArt.P(c, s, 0.64f, -0.68f),
            VectorArt.P(c, s, 0.64f, 0.36f),
            VectorArt.P(c, s, 0.42f, 0.62f),
        ];
        VectorArt.Poly(topFace, topShade);
        VectorArt.Poly(rightFace, sideShade);
        VectorArt.PolyOutline(topFace, MathF.Max(1.3f, 0.035f * s), outline);
        VectorArt.PolyOutline(rightFace, MathF.Max(1.3f, 0.035f * s), outline);

        // Crisp front face with classic 5 pips
        VectorArt.RoundedBox(VectorArt.P(c, s, -0.05f, 0.10f), 1.02f * s, 1.04f * s, 0.18f, cream, outline, MathF.Max(1.5f, 0.04f * s));
        var pipR = 0.095f * s;
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.32f, -0.18f), pipR, Theme.Text);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.22f, -0.18f), pipR, Theme.Text);
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.05f, 0.10f), pipR * 1.12f, Theme.Red);
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.32f, 0.38f), pipR, Theme.Text);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.22f, 0.38f), pipR, Theme.Text);

        // Two little pips on top face
        Raylib.DrawEllipseV(VectorArt.P(c, s, -0.04f, -0.56f), 0.075f * s, 0.04f * s, Theme.Text);
        Raylib.DrawEllipseV(VectorArt.P(c, s, 0.28f, -0.56f), 0.075f * s, 0.04f * s, Theme.Text);
    }

    private static void DrawElefante(Vector2 c, float size)
    {
        var s = size * 0.5f;
        var gray = Theme.Hex(0x889EB8);
        var grayDark = Theme.Hex(0x6C819C);
        var pink = Theme.Hex(0xF5A8BC);

        // Huge rounded floppy ears
        VectorArt.RotatedEllipse(VectorArt.P(c, s, -0.54f, -0.04f), 0.34f * s, 0.48f * s, 14f, grayDark);
        VectorArt.RotatedEllipse(VectorArt.P(c, s, -0.54f, -0.02f), 0.22f * s, 0.34f * s, 14f, pink);
        VectorArt.RotatedEllipse(VectorArt.P(c, s, 0.54f, -0.04f), 0.34f * s, 0.48f * s, -14f, grayDark);
        VectorArt.RotatedEllipse(VectorArt.P(c, s, 0.54f, -0.02f), 0.22f * s, 0.34f * s, -14f, pink);

        // Big friendly round elephant head
        Raylib.DrawCircleV(VectorArt.P(c, s, 0f, -0.10f), 0.48f * s, gray);
        VectorArt.Gloss(VectorArt.P(c, s, -0.14f, -0.38f), 0.14f * s, 0.08f * s, -18f, 0.28f);

        // Cute tiny white tusks
        VectorArt.Petal(VectorArt.P(c, s, -0.22f, 0.14f), 0.30f * s, 0.11f * s, 128f, Theme.Panel);
        VectorArt.Petal(VectorArt.P(c, s, 0.22f, 0.14f), 0.30f * s, 0.11f * s, 52f, Theme.Panel);

        // Long playful curved trunk
        VectorArt.BezierCurve(
            VectorArt.P(c, s, 0f, 0.06f),
            VectorArt.P(c, s, 0.04f, 0.68f),
            VectorArt.P(c, s, 0.44f, 0.54f),
            0.22f * s,
            gray,
            12);
        VectorArt.Arc(VectorArt.P(c, s, 0.02f, 0.30f), 0.08f * s, 15f, 165f, MathF.Max(1.2f, 0.03f * s), grayDark, 6);
        VectorArt.Arc(VectorArt.P(c, s, 0.06f, 0.46f), 0.07f * s, 15f, 165f, MathF.Max(1.2f, 0.03f * s), grayDark, 6);

        // Expressive eyes & rosy cheeks
        VectorArt.CuteEye(VectorArt.P(c, s, -0.20f, -0.14f), 0.095f * s, 0f, 0f);
        VectorArt.CuteEye(VectorArt.P(c, s, 0.20f, -0.14f), 0.095f * s, 0f, 0f);
        VectorArt.Cheek(VectorArt.P(c, s, -0.30f, 0.04f), 0.08f * s, 0.05f * s, 0.5f);
        VectorArt.Cheek(VectorArt.P(c, s, 0.30f, 0.04f), 0.08f * s, 0.05f * s, 0.5f);
    }

    private static void DrawEstrela(Vector2 c, float size, float time)
    {
        var s = size * 0.5f;
        var pulse = 1f + (0.04f * MathF.Sin(time * 3.5f));
        var rot = MathF.Sin(time * 1.8f) * 6f;

        // Soft glowing aura
        Raylib.DrawCircleV(c, 0.78f * s * pulse, Theme.Yellow.WithAlpha(0.20f));
        Shapes.DrawStar(c, 0.84f * s * pulse, Theme.Hex(0xF09B18), rot);
        Shapes.DrawStar(c, 0.74f * s * pulse, Theme.Yellow, rot);
        Shapes.DrawStar(c + new Vector2(-0.04f * s, -0.05f * s), 0.42f * s * pulse, Theme.Hex(0xFFF1A6), rot);

        // Sweet subtle sparkle accents
        Shapes.DrawSparkle(VectorArt.P(c, s, -0.68f, -0.58f), 0.14f * s, Theme.Yellow, time * 40f);
        Shapes.DrawSparkle(VectorArt.P(c, s, 0.70f, -0.48f), 0.12f * s, Theme.Orange.Lighten(0.25f), -time * 35f);
    }

    private static void DrawFaca(Vector2 c, float size)
    {
        var s = size * 0.5f;
        var steel = Theme.Hex(0xCBD6E2);
        var steelDark = Theme.Hex(0x8E9EAD);
        var steelLight = Theme.Hex(0xF2F7FC);
        var handle = Theme.Hex(0x9C6032);
        var handleDark = Theme.Hex(0x6E401E);

        // Child-friendly rounded kitchen butter/table knife angled diagonally (-42 deg)
        Span<Vector2> blade =
        [
            VectorArt.P(c, s, -0.10f, 0.08f),
            VectorArt.P(c, s, 0.56f, -0.60f),
            VectorArt.P(c, s, 0.74f, -0.68f),
            VectorArt.P(c, s, 0.70f, -0.44f),
            VectorArt.P(c, s, 0.08f, 0.24f),
        ];
        VectorArt.Poly(blade, steel);
        // Glossy beveled cutting edge & spine
        Raylib.DrawLineEx(VectorArt.P(c, s, -0.08f, 0.08f), VectorArt.P(c, s, 0.66f, -0.64f), MathF.Max(1.6f, 0.05f * s), steelDark);
        Raylib.DrawLineEx(VectorArt.P(c, s, 0.08f, 0.20f), VectorArt.P(c, s, 0.66f, -0.44f), MathF.Max(1.6f, 0.05f * s), steelLight);

        // Wooden handle with golden brass rivets
        VectorArt.Capsule(VectorArt.P(c, s, -0.10f, 0.16f), VectorArt.P(c, s, -0.64f, 0.68f), 0.135f * s, handleDark);
        VectorArt.Capsule(VectorArt.P(c, s, -0.10f, 0.16f), VectorArt.P(c, s, -0.64f, 0.68f), 0.105f * s, handle);
        // Brass bolster collar
        VectorArt.RotatedRect(VectorArt.P(c, s, -0.04f, 0.12f), 0.10f * s, 0.28f * s, -45f, Theme.Yellow.Darken(0.1f));
        // Rivets
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.28f, 0.34f), 0.042f * s, Theme.Yellow);
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.50f, 0.55f), 0.042f * s, Theme.Yellow);
    }

    private static void DrawFlor(Vector2 c, float size, float time)
    {
        var s = size * 0.5f;
        var sway = MathF.Sin(time * 2.4f) * 4f;

        // Curved green stem & two lush leaves
        VectorArt.BezierCurve(VectorArt.P(c, s, 0f, -0.10f), VectorArt.P(c, s, -0.08f, 0.40f), VectorArt.P(c, s, 0.02f, 0.82f), MathF.Max(2.2f, 0.09f * s), Theme.GreenDark, 10);
        VectorArt.Petal(VectorArt.P(c, s, -0.02f, 0.52f), 0.44f * s, 0.22f * s, -152f, Theme.Green);
        VectorArt.Petal(VectorArt.P(c, s, 0.02f, 0.46f), 0.44f * s, 0.22f * s, -28f, Theme.Green);

        // 6 cheerful plump pink petals
        var headC = VectorArt.P(c, s, 0f, -0.20f);
        for (var i = 0; i < 6; i++)
        {
            var a = (i * 60f) + sway;
            var rad = a * VectorArt.Deg2Rad;
            var pCenter = headC + (new Vector2(MathF.Cos(rad), MathF.Sin(rad)) * (0.34f * s));
            Raylib.DrawCircleV(pCenter, 0.24f * s, Theme.Pink);
            Raylib.DrawCircleV(pCenter + new Vector2(-0.03f * s, -0.03f * s), 0.16f * s, Theme.Pink.Lighten(0.25f));
        }

        // Sunny golden flower center
        Raylib.DrawCircleV(headC, 0.25f * s, Theme.Hex(0xEB9814));
        Raylib.DrawCircleV(headC, 0.20f * s, Theme.Yellow);
        VectorArt.Gloss(headC + new Vector2(-0.06f * s, -0.07f * s), 0.07f * s, 0.045f * s, -30f, 0.5f);
    }

    private static void DrawFoca(Vector2 c, float size)
    {
        var s = size * 0.5f;
        var coat = Theme.Hex(0x7B90A6);
        var coatLight = Theme.Hex(0xB4C5D6);
        var coatDark = Theme.Hex(0x55687D);

        // Soft blue splash base
        Raylib.DrawEllipseV(VectorArt.P(c, s, 0f, 0.68f), 0.72f * s, 0.13f * s, Theme.Sky.WithAlpha(0.6f));

        // Sweeping tail flipper on left
        VectorArt.Petal(VectorArt.P(c, s, -0.46f, 0.48f), 0.34f * s, 0.16f * s, -155f, coatDark);
        VectorArt.Petal(VectorArt.P(c, s, -0.46f, 0.52f), 0.30f * s, 0.15f * s, 175f, coatDark);

        // Sleek curving seal body & chest
        VectorArt.RotatedEllipse(VectorArt.P(c, s, -0.10f, 0.30f), 0.46f * s, 0.34f * s, -18f, coat);
        VectorArt.RotatedEllipse(VectorArt.P(c, s, 0.12f, 0.18f), 0.30f * s, 0.40f * s, 14f, coat);
        VectorArt.RotatedEllipse(VectorArt.P(c, s, 0.20f, 0.24f), 0.18f * s, 0.28f * s, 14f, coatLight);

        // Front flipper
        VectorArt.Petal(VectorArt.P(c, s, 0.06f, 0.38f), 0.38f * s, 0.18f * s, 152f, coatDark);

        // Cute round seal head & whiskered muzzle
        var headC = VectorArt.P(c, s, 0.24f, -0.28f);
        Raylib.DrawCircleV(headC, 0.30f * s, coat);
        Raylib.DrawEllipseV(VectorArt.P(c, s, 0.42f, -0.18f), 0.20f * s, 0.14f * s, coatLight);
        Raylib.DrawEllipseV(VectorArt.P(c, s, 0.54f, -0.24f), 0.075f * s, 0.055f * s, Theme.Hex(0x2B303A));

        // Whiskers
        var wThick = MathF.Max(1.1f, 0.025f * s);
        Raylib.DrawLineEx(VectorArt.P(c, s, 0.48f, -0.18f), VectorArt.P(c, s, 0.76f, -0.22f), wThick, coatDark);
        Raylib.DrawLineEx(VectorArt.P(c, s, 0.48f, -0.14f), VectorArt.P(c, s, 0.76f, -0.12f), wThick, coatDark);
        Raylib.DrawLineEx(VectorArt.P(c, s, 0.46f, -0.11f), VectorArt.P(c, s, 0.72f, -0.02f), wThick, coatDark);

        VectorArt.CuteEye(VectorArt.P(c, s, 0.26f, -0.34f), 0.09f * s, 0.25f, 0f);
        VectorArt.Smile(VectorArt.P(c, s, 0.42f, -0.12f), 0.09f * s, 0.05f * s, MathF.Max(1.2f, 0.035f * s), coatDark);
    }

    internal static void DrawFogueira(Vector2 c, float size, float time)
    {
        var s = size * 0.5f;
        var flicker = MathF.Sin(time * 9f) * 5f;
        var flicker2 = MathF.Cos(time * 11f) * 4f;

        // Warm campfire glow halo
        Raylib.DrawCircleV(VectorArt.P(c, s, 0f, 0.06f), 0.74f * s, Theme.Orange.WithAlpha(0.16f));

        // Crisscrossed wooden logs at bottom
        var wood = Theme.Hex(0x8C5830);
        var woodDark = Theme.Hex(0x5E381B);
        var woodEnd = Theme.Hex(0xD4A876);
        VectorArt.Capsule(VectorArt.P(c, s, -0.60f, 0.64f), VectorArt.P(c, s, 0.60f, 0.42f), 0.11f * s, woodDark);
        VectorArt.Capsule(VectorArt.P(c, s, -0.60f, 0.42f), VectorArt.P(c, s, 0.60f, 0.64f), 0.11f * s, wood);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.60f, 0.64f), 0.08f * s, woodEnd);
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.60f, 0.64f), 0.075f * s, woodEnd);

        // Layered dancing flames
        var fireBase = VectorArt.P(c, s, 0f, 0.48f);
        VectorArt.Petal(fireBase + new Vector2(-0.18f * s, 0f), 0.80f * s, 0.46f * s, -104f + flicker, Theme.Red);
        VectorArt.Petal(fireBase + new Vector2(0.18f * s, 0f), 0.80f * s, 0.46f * s, -76f - flicker2, Theme.Red);
        VectorArt.Petal(fireBase, 1.18f * s, 0.74f * s, -90f + (flicker * 0.6f), Theme.Orange);
        VectorArt.Petal(fireBase + new Vector2(0f, -0.04f * s), 0.86f * s, 0.48f * s, -90f - (flicker2 * 0.7f), Theme.Yellow);
        VectorArt.Petal(fireBase + new Vector2(0f, -0.06f * s), 0.46f * s, 0.24f * s, -90f, Theme.Hex(0xFFF6C4));

        // Tiny rising glowing sparks
        var e1 = ((time * 0.9f) + 0.1f) % 1f;
        var e2 = ((time * 0.9f) + 0.6f) % 1f;
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.26f + (MathF.Sin(time * 5f) * 0.06f), -0.30f - (e1 * 0.48f)), 0.05f * s * (1f - e1), Theme.Yellow);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.24f + (MathF.Cos(time * 5f) * 0.06f), -0.26f - (e2 * 0.48f)), 0.05f * s * (1f - e2), Theme.Orange);
    }

    private static void DrawGato(Vector2 c, float size)
    {
        var s = size * 0.5f;
        var ginger = Theme.Hex(0xF59638);
        var stripe = Theme.Hex(0xC9661A);
        var cream = Theme.Hex(0xFFF0D4);

        // Pointy cat ears with pink insides
        VectorArt.Tri(VectorArt.P(c, s, -0.58f, -0.10f), VectorArt.P(c, s, -0.54f, -0.78f), VectorArt.P(c, s, -0.08f, -0.44f), ginger);
        VectorArt.Tri(VectorArt.P(c, s, -0.48f, -0.22f), VectorArt.P(c, s, -0.46f, -0.62f), VectorArt.P(c, s, -0.18f, -0.42f), Theme.Pink.Lighten(0.2f));
        VectorArt.Tri(VectorArt.P(c, s, 0.58f, -0.10f), VectorArt.P(c, s, 0.54f, -0.78f), VectorArt.P(c, s, 0.08f, -0.44f), ginger);
        VectorArt.Tri(VectorArt.P(c, s, 0.48f, -0.22f), VectorArt.P(c, s, 0.46f, -0.62f), VectorArt.P(c, s, 0.18f, -0.42f), Theme.Pink.Lighten(0.2f));

        // Fluffy round kitty head
        Raylib.DrawEllipseV(VectorArt.P(c, s, 0f, 0.08f), 0.64f * s, 0.56f * s, ginger);

        // Forehead tabby stripes
        VectorArt.Capsule(VectorArt.P(c, s, 0f, -0.44f), VectorArt.P(c, s, 0f, -0.26f), 0.045f * s, stripe);
        VectorArt.Capsule(VectorArt.P(c, s, -0.16f, -0.40f), VectorArt.P(c, s, -0.12f, -0.26f), 0.04f * s, stripe);
        VectorArt.Capsule(VectorArt.P(c, s, 0.16f, -0.40f), VectorArt.P(c, s, 0.12f, -0.26f), 0.04f * s, stripe);

        // Cream muzzle pads & pink triangle nose
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.13f, 0.24f), 0.16f * s, cream);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.13f, 0.24f), 0.16f * s, cream);
        VectorArt.Tri(VectorArt.P(c, s, -0.10f, 0.10f), VectorArt.P(c, s, 0.10f, 0.10f), VectorArt.P(c, s, 0f, 0.22f), Theme.Pink);

        // Cute W cat mouth
        var mThick = MathF.Max(1.3f, 0.038f * s);
        VectorArt.Arc(VectorArt.P(c, s, -0.10f, 0.24f), 0.10f * s, 15f, 165f, mThick, Theme.Hex(0x5A3A22), 8);
        VectorArt.Arc(VectorArt.P(c, s, 0.10f, 0.24f), 0.10f * s, 15f, 165f, mThick, Theme.Hex(0x5A3A22), 8);

        // Crisp whiskers
        var wThick = MathF.Max(1.2f, 0.03f * s);
        var wCol = Theme.Hex(0x5A3A22);
        Raylib.DrawLineEx(VectorArt.P(c, s, -0.34f, 0.18f), VectorArt.P(c, s, -0.78f, 0.12f), wThick, wCol);
        Raylib.DrawLineEx(VectorArt.P(c, s, -0.34f, 0.26f), VectorArt.P(c, s, -0.78f, 0.28f), wThick, wCol);
        Raylib.DrawLineEx(VectorArt.P(c, s, 0.34f, 0.18f), VectorArt.P(c, s, 0.78f, 0.12f), wThick, wCol);
        Raylib.DrawLineEx(VectorArt.P(c, s, 0.34f, 0.26f), VectorArt.P(c, s, 0.78f, 0.28f), wThick, wCol);

        // Bright emerald eyes
        VectorArt.CuteEye(VectorArt.P(c, s, -0.24f, -0.02f), 0.125f * s, 0f, 0f, irisColor: Theme.Green);
        VectorArt.CuteEye(VectorArt.P(c, s, 0.24f, -0.02f), 0.125f * s, 0f, 0f, irisColor: Theme.Green);
    }

    private static void DrawHipopotamo(Vector2 c, float size)
    {
        var s = size * 0.5f;
        var lilac = Theme.Hex(0x9C86C9);
        var lilacDark = Theme.Hex(0x7A64A8);
        var snoutCol = Theme.Hex(0xBDA9E3);

        // Tiny round ears on top
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.38f, -0.52f), 0.14f * s, lilacDark);
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.38f, -0.52f), 0.08f * s, Theme.Pink.Lighten(0.25f));
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.38f, -0.52f), 0.14f * s, lilacDark);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.38f, -0.52f), 0.08f * s, Theme.Pink.Lighten(0.25f));

        // Upper rounded head
        Raylib.DrawEllipseV(VectorArt.P(c, s, 0f, -0.14f), 0.54f * s, 0.44f * s, lilac);

        // Giant signature chunky hippo snout!
        Raylib.DrawEllipseV(VectorArt.P(c, s, 0f, 0.30f), 0.68f * s, 0.42f * s, snoutCol);
        VectorArt.RotatedEllipseOutline(VectorArt.P(c, s, 0f, 0.30f), 0.68f * s, 0.42f * s, 0f, MathF.Max(1.3f, 0.032f * s), lilacDark);

        // Big cute nostrils
        VectorArt.RotatedEllipse(VectorArt.P(c, s, -0.26f, 0.20f), 0.10f * s, 0.07f * s, -18f, lilacDark);
        VectorArt.RotatedEllipse(VectorArt.P(c, s, 0.26f, 0.20f), 0.10f * s, 0.07f * s, 18f, lilacDark);

        // Wide happy smile + two cute blocky white lower teeth!
        VectorArt.Smile(VectorArt.P(c, s, 0f, 0.36f), 0.36f * s, 0.16f * s, MathF.Max(1.6f, 0.045f * s), lilacDark);
        VectorArt.RoundedBox(VectorArt.P(c, s, -0.22f, 0.54f), 0.13f * s, 0.13f * s, 0.25f, Color.White, lilacDark, MathF.Max(1f, 0.025f * s));
        VectorArt.RoundedBox(VectorArt.P(c, s, 0.22f, 0.54f), 0.13f * s, 0.13f * s, 0.25f, Color.White, lilacDark, MathF.Max(1f, 0.025f * s));

        // Cute eyes sitting high on head
        VectorArt.CuteEye(VectorArt.P(c, s, -0.24f, -0.22f), 0.105f * s, 0f, 0f);
        VectorArt.CuteEye(VectorArt.P(c, s, 0.24f, -0.22f), 0.105f * s, 0f, 0f);
    }

    private static void DrawIlha(Vector2 c, float size, float time)
    {
        var s = size * 0.5f;
        var sway = MathF.Sin(time * 2f) * 5f;

        // Leaning curved coconut palm trunk
        VectorArt.BezierCurve(
            VectorArt.P(c, s, -0.02f, 0.36f),
            VectorArt.P(c, s, -0.08f, -0.06f),
            VectorArt.P(c, s, 0.12f, -0.44f),
            0.13f * s,
            Theme.Wood,
            10);

        // Lush arching palm fronds
        var crown = VectorArt.P(c, s, 0.12f, -0.46f);
        VectorArt.Petal(crown, 0.58f * s, 0.22f * s, -158f + sway, Theme.GreenDark);
        VectorArt.Petal(crown, 0.62f * s, 0.23f * s, -124f + sway, Theme.Green);
        VectorArt.Petal(crown, 0.62f * s, 0.23f * s, -48f + sway, Theme.Green);
        VectorArt.Petal(crown, 0.56f * s, 0.22f * s, -12f + sway, Theme.GreenDark);
        VectorArt.Petal(crown, 0.46f * s, 0.19f * s, -86f + sway, Theme.Green.Lighten(0.12f));

        // Tiny coconuts under crown
        Raylib.DrawCircleV(crown + new Vector2(-0.07f * s, 0.08f * s), 0.075f * s, Theme.Hex(0x6E4222));
        Raylib.DrawCircleV(crown + new Vector2(0.06f * s, 0.09f * s), 0.075f * s, Theme.Hex(0x593419));

        // Golden sandy island mound
        VectorArt.Pie(VectorArt.P(c, s, 0f, 0.58f), 0.68f * s, 180f, 360f, Theme.Sand, 18);
        VectorArt.Pie(VectorArt.P(c, s, -0.08f, 0.58f), 0.50f * s, 195f, 345f, Theme.Sand.Lighten(0.2f), 14);

        // Turquoise ocean ripples at bottom
        VectorArt.RoundedBox(VectorArt.P(c, s, 0f, 0.66f), 1.62f * s, 0.22f * s, 0.7f, Theme.Sea);
        VectorArt.Arc(VectorArt.P(c, s, -0.42f, 0.76f), 0.24f * s, 215f, 325f, MathF.Max(1.6f, 0.05f * s), Color.White.WithAlpha(0.7f), 8);
        VectorArt.Arc(VectorArt.P(c, s, 0.12f, 0.76f), 0.24f * s, 215f, 325f, MathF.Max(1.6f, 0.05f * s), Color.White.WithAlpha(0.7f), 8);
        VectorArt.Arc(VectorArt.P(c, s, 0.54f, 0.76f), 0.18f * s, 215f, 325f, MathF.Max(1.6f, 0.05f * s), Color.White.WithAlpha(0.7f), 8);
    }

    private static void DrawJacare(Vector2 c, float size)
    {
        var s = size * 0.5f;
        var green = Theme.Hex(0x3AA655);
        var greenDark = Theme.Hex(0x23753A);
        var belly = Theme.Hex(0xB8E07B);

        VectorArt.SoftShadow(VectorArt.P(c, s, 0f, 0.56f), 0.76f * s, 0.12f * s);

        // Back scale ridges along tail & back
        for (var i = 0; i < 5; i++)
        {
            var x = -0.64f + (i * 0.18f);
            var y = 0.06f - (i * 0.03f);
            VectorArt.Tri(
                VectorArt.P(c, s, x - 0.08f, y + 0.08f),
                VectorArt.P(c, s, x, y - 0.14f),
                VectorArt.P(c, s, x + 0.08f, y + 0.08f),
                greenDark);
        }

        // Tapered tail curving left
        VectorArt.Petal(VectorArt.P(c, s, -0.26f, 0.24f), 0.62f * s, 0.34f * s, 172f, green);

        // Plump body & striped light belly
        Raylib.DrawEllipseV(VectorArt.P(c, s, -0.06f, 0.20f), 0.46f * s, 0.28f * s, green);
        Raylib.DrawEllipseV(VectorArt.P(c, s, -0.04f, 0.32f), 0.36f * s, 0.14f * s, belly);

        // Short sturdy legs
        VectorArt.Capsule(VectorArt.P(c, s, -0.26f, 0.34f), VectorArt.P(c, s, -0.30f, 0.52f), 0.085f * s, greenDark);
        VectorArt.Capsule(VectorArt.P(c, s, 0.14f, 0.34f), VectorArt.P(c, s, 0.18f, 0.52f), 0.085f * s, greenDark);

        // Long signature alligator snout extending right
        VectorArt.RoundedBox(VectorArt.P(c, s, 0.44f, 0.10f), 0.72f * s, 0.30f * s, 0.55f, green);
        // Nostril bump at tip of snout
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.72f, 0.00f), 0.08f * s, green);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.73f, -0.01f), 0.03f * s, greenDark);

        // Cute white zigzag teeth along smiling mouth!
        Raylib.DrawLineEx(VectorArt.P(c, s, 0.16f, 0.18f), VectorArt.P(c, s, 0.76f, 0.16f), MathF.Max(1.4f, 0.04f * s), greenDark);
        for (var i = 0; i < 4; i++)
        {
            var tx = 0.28f + (i * 0.12f);
            VectorArt.Tri(
                VectorArt.P(c, s, tx - 0.045f, 0.17f),
                VectorArt.P(c, s, tx + 0.045f, 0.17f),
                VectorArt.P(c, s, tx, 0.27f),
                Color.White);
        }

        // Raised bumpy eye domes on top of head
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.26f, -0.14f), 0.13f * s, green);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.12f, -0.16f), 0.15f * s, green);
        VectorArt.CuteEye(VectorArt.P(c, s, 0.14f, -0.16f), 0.105f * s, 0.25f, 0f, irisColor: Theme.Yellow);
    }
}
