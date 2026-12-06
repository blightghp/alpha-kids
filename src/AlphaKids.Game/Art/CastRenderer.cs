using System.Numerics;
using AlphaKids.Game.Rendering;
using Raylib_cs;

namespace AlphaKids.Game.Art;

/// <summary>
/// Rich animated supporting cast and living tropical Brazilian scenery elements
/// (Tico Tucano, Caju Sapinho, Pipoca Boto, Brazilian jangada sailboat, Morpho butterflies,
/// and floating wooden ABC blocks) used on the redesigned Title Menu and celebration screens.
/// </summary>
public static class CastRenderer
{
    /// <summary>Draws a joyful Brazilian jangada / sailboat gliding across the ocean horizon.</summary>
    public static void DrawSailboat(Vector2 pos, float scale, float time)
    {
        var bob = MathF.Sin(time * 2.6f) * 3.5f * scale;
        var c = pos + new Vector2(0f, bob);
        var s = scale;

        // Soft shimmering water reflection beneath the sailboat when WaterReflections is enabled (ADR-0011)
        if (Core.GraphicsQualityRuntime.Features.WaterReflections)
        {
            var rCol = Theme.Panel.WithAlpha(0.22f);
            for (var r = 0; r < 4; r++)
            {
                var ry = c.Y + ((22f + (r * 7f)) * s);
                var rw = (36f - (r * 6f)) * s;
                var rx = c.X + (MathF.Sin((time * 3.4f) + r) * 5f * s);
                VectorArt.Capsule(new Vector2(rx - rw, ry), new Vector2(rx + rw, ry), 2.4f * s, r % 2 == 0 ? rCol : Theme.Yellow.WithAlpha(0.18f));
            }
        }

        // Soft foam wake beneath hull
        Raylib.DrawEllipseV(c + new Vector2(0f, 18f * s), 48f * s, 7f * s, Color.White.WithAlpha(0.55f));

        // Wooden mast
        VectorArt.Capsule(c + new Vector2(-2f * s, 8f * s), c + new Vector2(-2f * s, -54f * s), 3.2f * s, Theme.Wood);

        // Big curved Brazilian tropical sail (white + sunny yellow & green stripes)
        VectorArt.Tri(c + new Vector2(0f, -52f * s), c + new Vector2(0f, 2f * s), c + new Vector2(44f * s, -4f * s), Theme.Panel);
        VectorArt.Tri(c + new Vector2(0f, -34f * s), c + new Vector2(0f, -14f * s), c + new Vector2(30f * s, -18f * s), Theme.Yellow);
        VectorArt.Tri(c + new Vector2(0f, -14f * s), c + new Vector2(0f, 2f * s), c + new Vector2(44f * s, -4f * s), Theme.Green);

        // Secondary jib sail on left
        VectorArt.Tri(c + new Vector2(-5f * s, -44f * s), c + new Vector2(-34f * s, -2f * s), c + new Vector2(-5f * s, 2f * s), Theme.Orange.Lighten(0.15f));

        // Little top pennant fluttering
        var flagWave = MathF.Sin(time * 7f) * 3f * s;
        VectorArt.Tri(
            c + new Vector2(-2f * s, -55f * s),
            c + new Vector2(-2f * s, -45f * s),
            c + new Vector2(14f * s, -50f * s + flagWave),
            Theme.Red);

        // Warm wooden boat hull
        VectorArt.Quad(
            c + new Vector2(-42f * s, 2f * s),
            c + new Vector2(46f * s, 2f * s),
            c + new Vector2(32f * s, 18f * s),
            c + new Vector2(-30f * s, 18f * s),
            Theme.Hex(0xB86228));
        Raylib.DrawLineEx(c + new Vector2(-38f * s, 7f * s), c + new Vector2(42f * s, 7f * s), 3f * s, Theme.Yellow);
    }

    /// <summary>Draws Pipoca, the pink Amazon dolphin leaping in periodic joyful arcs across the water.</summary>
    public static void DrawLeapingBoto(Vector2 waterCenter, float scale, float time)
    {
        var cycle = (time * 0.24f) % 1f;
        if (cycle > 0.42f) return; // gentle resting pause between leaps

        var u = cycle / 0.42f; // 0..1 across leap
        var arcX = (u - 0.5f) * 140f * scale;
        var arcY = -MathF.Sin(u * MathF.PI) * 56f * scale;
        var pos = waterCenter + new Vector2(arcX, arcY);
        var alpha = MathF.Sin(u * MathF.PI);

        var pink = Theme.Hex(0xFF7EB3).WithAlpha(Math.Clamp(alpha * 1.4f, 0f, 1f));
        var belly = Theme.Hex(0xFFC2DC).WithAlpha(Math.Clamp(alpha * 1.4f, 0f, 1f));
        var pitch = (u - 0.5f) * 58f;

        VectorArt.RotatedEllipse(pos, 28f * scale, 14f * scale, pitch, pink);
        VectorArt.RotatedEllipse(pos + new Vector2(0f, 4f * scale), 18f * scale, 7f * scale, pitch, belly);
        // Cute rounded boto snout + dorsal fin + tail
        var dir = new Vector2(MathF.Cos(pitch * VectorArt.Deg2Rad), MathF.Sin(pitch * VectorArt.Deg2Rad));
        VectorArt.Capsule(pos + (dir * 20f * scale), pos + (dir * 34f * scale), 4.5f * scale, pink);
        VectorArt.Tri(pos - (dir * 24f * scale), pos - (dir * 36f * scale) + new Vector2(0, -10f * scale), pos - (dir * 34f * scale) + new Vector2(0, 8f * scale), pink);

        // Water splash droplets & concentric expanding ripples at entry/exit
        if (u < 0.28f || u > 0.72f)
        {
            var splashX = u < 0.28f ? waterCenter.X - (66f * scale) : waterCenter.X + (66f * scale);
            var ringT = u < 0.28f ? u / 0.28f : (u - 0.72f) / 0.28f;
            Raylib.DrawEllipseLinesV(
                new Vector2(splashX, waterCenter.Y + (2f * scale)),
                (14f + (ringT * 28f)) * scale,
                (4f + (ringT * 6f)) * scale,
                Color.White.WithAlpha(0.65f * (1f - ringT)));

            for (var i = -1; i <= 1; i++)
                Raylib.DrawCircleV(new Vector2(splashX + (i * 10f * scale), waterCenter.Y - ((8f + (MathF.Sin(ringT * MathF.PI) * 10f)) * scale)), 3.5f * scale, Color.White.WithAlpha(0.78f * (1f - (ringT * 0.4f))));
        }
    }

    /// <summary>Draws Tico, the friendly Brazilian toucan waving/bobbing on the side of the menu or hosting Island 1.</summary>
    public static void DrawTicoTucano(Vector2 perchPos, float scale, float time, bool flipX = false, bool sneezing = false)
    {
        var s = scale;
        var dir = flipX ? -1f : 1f;
        var sneezeShake = sneezing ? MathF.Sin(time * 42f) * 4.5f * s : 0f;
        var bob = (MathF.Sin((time * 2.8f) + 0.8f) * 4f * s) + (sneezing ? -6f * s : 0f);
        var c = perchPos + new Vector2(sneezeShake, bob);

        var black = Theme.Hex(0x232936);
        var wingCol = Theme.Hex(0x363F52);

        // Soft ground shadow
        VectorArt.SoftShadow(perchPos + new Vector2(0f, 46f * s), 34f * s, 9f * s);

        // Cute orange feet
        VectorArt.Capsule(c + new Vector2(-10f * s, 32f * s), c + new Vector2(-12f * s, 44f * s), 4f * s, Theme.Orange);
        VectorArt.Capsule(c + new Vector2(10f * s, 32f * s), c + new Vector2(12f * s, 44f * s), 4f * s, Theme.Orange);

        // Tail feathers
        VectorArt.Petal(c + new Vector2(-dir * 24f * s, 24f * s), 42f * s, 16f * s, flipX ? 52f : 128f, black);

        // Plump body & fluttering wing
        VectorArt.RotatedEllipse(c + new Vector2(0f, 8f * s), 28f * s, 34f * s, -dir * 8f, black);
        var wingFlap = MathF.Sin(time * 4.5f) * 10f;
        VectorArt.Petal(c + new Vector2(-dir * 16f * s, 4f * s), 38f * s, 20f * s, (flipX ? 80f : 100f) + (dir * wingFlap), wingCol);

        // Bright golden-cream throat bib
        VectorArt.RotatedEllipse(c + new Vector2(dir * 8f * s, 4f * s), 16f * s, 24f * s, 0f, Theme.Yellow.Lighten(0.35f));

        // Round head
        Raylib.DrawCircleV(c + new Vector2(dir * 4f * s, -24f * s), 22f * s, black);

        // Vibrant iconic toucan beak!
        Span<Vector2> beak =
        [
            c + new Vector2(dir * 14f * s, -36f * s),
            c + new Vector2(dir * 48f * s, -32f * s),
            c + new Vector2(dir * 66f * s, -16f * s),
            c + new Vector2(dir * 62f * s, -4f * s),
            c + new Vector2(dir * 14f * s, -10f * s),
        ];
        VectorArt.Poly(beak, Theme.Orange);
        VectorArt.Tri(
            c + new Vector2(dir * 52f * s, -26f * s),
            c + new Vector2(dir * 66f * s, -16f * s),
            c + new Vector2(dir * 62f * s, -4f * s),
            black);
        Raylib.DrawLineEx(c + new Vector2(dir * 16f * s, -18f * s), c + new Vector2(dir * 58f * s, -13f * s), 2f * s, Theme.Hex(0xA3490E));

        // Sky-blue eye ring + periodic blink
        var eyeCenter = c + new Vector2(dir * 8f * s, -26f * s);
        Raylib.DrawCircleV(eyeCenter, 10f * s, Theme.Sky);
        var blink = (time % 4.1f) > 3.92f;
        if (blink)
            Raylib.DrawLineEx(eyeCenter + new Vector2(-5f * s, 0f), eyeCenter + new Vector2(5f * s, 0f), 2.5f * s, black);
        else
            VectorArt.CuteEye(eyeCenter, 6.8f * s, dir * 0.25f, 0f);
    }

    /// <summary>Draws Caju, a cheerful smiling tree frog doing occasional elastic beach hops.</summary>
    public static void DrawCajuSapo(Vector2 groundPos, float scale, float time)
    {
        var s = scale;
        var phase = time % 3.6f;
        var hopT = phase < 0.55f ? phase / 0.55f : 0f;
        var jumpY = -MathF.Sin(hopT * MathF.PI) * 34f * s;
        var stretchX = hopT > 0f ? 0.92f : 1f + (0.03f * MathF.Sin(time * 3.5f));
        var stretchY = hopT > 0f ? 1.12f : 1f - (0.03f * MathF.Sin(time * 3.5f));
        var c = groundPos + new Vector2(0f, jumpY);

        var green = Theme.Hex(0x36BD64);
        var greenDark = Theme.Hex(0x228C47);
        var belly = Theme.Hex(0xC6F29E);

        // Dynamic shadow shrinks as frog jumps higher
        var shadowScale = 1f - (MathF.Abs(jumpY) / (85f * s));
        VectorArt.SoftShadow(groundPos + new Vector2(0f, 22f * s), 34f * s * shadowScale, 8f * s * shadowScale);

        // Little frog hind feet
        Raylib.DrawEllipseV(c + new Vector2(-24f * s, 16f * s), 13f * s, 8f * s, greenDark);
        Raylib.DrawEllipseV(c + new Vector2(24f * s, 16f * s), 13f * s, 8f * s, greenDark);

        // Plump body + light green belly
        Raylib.DrawEllipseV(c, 32f * s * stretchX, 24f * s * stretchY, green);
        Raylib.DrawEllipseV(c + new Vector2(0f, 5f * s), 20f * s * stretchX, 13f * s * stretchY, belly);

        // Big expressive frog eyes perched on top
        var leftEye = c + new Vector2(-14f * s, -18f * s * stretchY);
        var rightEye = c + new Vector2(14f * s, -18f * s * stretchY);
        Raylib.DrawCircleV(leftEye, 12f * s, green);
        Raylib.DrawCircleV(rightEye, 12f * s, green);
        VectorArt.CuteEye(leftEye, 8.2f * s, 0.1f, -0.1f);
        VectorArt.CuteEye(rightEye, 8.2f * s, 0.1f, -0.1f);

        // Rosy cheeks + happy wide smile
        VectorArt.Cheek(c + new Vector2(-18f * s, 1f * s), 6.2f * s, 4.2f * s);
        VectorArt.Cheek(c + new Vector2(18f * s, 1f * s), 6.2f * s, 4.2f * s);
        VectorArt.Smile(c + new Vector2(0f, -2f * s), 15f * s, 8f * s, 2.8f * s, greenDark);
    }

    /// <summary>Draws an iridescent blue Amazon Morpho butterfly fluttering gracefully.</summary>
    public static void DrawMorphoButterfly(Vector2 center, float scale, float time, float phase)
    {
        var s = scale;
        var pos = center + new Vector2(
            MathF.Sin((time * 0.9f) + phase) * 34f * s,
            MathF.Cos((time * 1.6f) + phase) * 16f * s);
        var flap = 0.35f + (0.65f * MathF.Abs(MathF.Sin((time * 9.5f) + phase)));

        var wingCol = Theme.Hex(0x2EA6FF);
        var wingTrim = Theme.Hex(0x134B9E);

        // Left & right double wings
        Raylib.DrawEllipseV(pos + new Vector2(-11f * s * flap, -5f * s), 13f * s * flap, 9f * s, wingTrim);
        Raylib.DrawEllipseV(pos + new Vector2(-10f * s * flap, -5f * s), 10f * s * flap, 7f * s, wingCol);
        Raylib.DrawEllipseV(pos + new Vector2(11f * s * flap, -5f * s), 13f * s * flap, 9f * s, wingTrim);
        Raylib.DrawEllipseV(pos + new Vector2(10f * s * flap, -5f * s), 10f * s * flap, 7f * s, wingCol);

        Raylib.DrawEllipseV(pos + new Vector2(-8f * s * flap, 6f * s), 9f * s * flap, 7f * s, wingCol);
        Raylib.DrawEllipseV(pos + new Vector2(8f * s * flap, 6f * s), 9f * s * flap, 7f * s, wingCol);

        // Tiny body
        VectorArt.Capsule(pos + new Vector2(0f, -7f * s), pos + new Vector2(0f, 8f * s), 2.2f * s, Theme.Text);
    }

    /// <summary>Draws a soft floating wooden ABC letter block drifting in the background.</summary>
    public static void DrawFloatingLetterTile(Vector2 pos, string letter, Color color, float size, float time, float phase)
    {
        var bob = MathF.Sin((time * 1.9f) + phase) * 7f;
        var p = pos + new Vector2(0f, bob);
        var rect = new Rectangle(p.X - (size * 0.5f), p.Y - (size * 0.5f), size, size);

        Raylib.DrawRectangleRounded(new Rectangle(rect.X, rect.Y + 4f, rect.Width, rect.Height), 0.26f, 10, color.Darken(0.28f).WithAlpha(0.70f));
        Raylib.DrawRectangleRounded(rect, 0.26f, 10, color.WithAlpha(0.86f));
        Raylib.DrawRectangleRoundedLinesEx(rect, 0.26f, 10, 2.2f, Color.White.WithAlpha(0.75f));
        Text.DrawDisplayCentered(letter, p + new Vector2(0f, -1f), size * 0.62f, Color.White);
    }

    /// <summary>
    /// Draws <b>Lucas</b> (O Menino Explorador das Trilhas — Stage P-03 Character Sheet &amp; future visible male guide):
    /// sun-warm skin, grandpa's oversized explorer hat with island pins, canvas backpack straps, and expressive eyes.
    /// Supports <paramref name="silhouetteOnly"/> for black-silhouette readability testing!
    /// </summary>
    public static void DrawLucasExplorador(
        Vector2 pos,
        float scale,
        float time,
        bool silhouetteOnly = false,
        int expression = 0,
        float speechAmplitude = 0f,
        Vector2? lookTarget = null)
    {
        var s = scale;
        var breathe = MathF.Sin(time * 2.2f);
        var bob = breathe * 2.6f * s;
        var c = pos + new Vector2(0f, bob);
        var ink = silhouetteOnly ? Theme.Hex(0x161925) : Theme.Hex(0x2A2238);
        var skin = silhouetteOnly ? ink : Theme.Hex(0xC98856);
        var shirt = silhouetteOnly ? ink : Theme.Hex(0x2E8C57);
        var strap = silhouetteOnly ? ink : Theme.Hex(0x8C582B);
        var hat = silhouetteOnly ? ink : Theme.Hex(0xD9A45B);
        var hatBand = silhouetteOnly ? ink : Theme.Hex(0xD94336);
        var hair = silhouetteOnly ? ink : Theme.Hex(0x3B2418);

        if (!silhouetteOnly)
            VectorArt.SoftShadow(pos + new Vector2(0f, 56f * s), 34f * s, 9f * s);

        // Canvas explorer backpack peeking behind shoulders
        Raylib.DrawRectangleRounded(new Rectangle(c.X - 30f * s, c.Y + 4f * s, 60f * s, 38f * s), 0.32f, 8, strap);

        // Torso / shirt + backpack straps + emergency pacoca pocket
        var bScaleY = 1f + (breathe * 0.025f);
        Raylib.DrawEllipseV(c + new Vector2(0f, 26f * s), 26f * s / bScaleY, 26f * s * bScaleY, shirt);
        if (!silhouetteOnly)
        {
            VectorArt.Capsule(c + new Vector2(-14f * s, 8f * s), c + new Vector2(-12f * s, 44f * s), 3.4f * s, strap);
            VectorArt.Capsule(c + new Vector2(14f * s, 8f * s), c + new Vector2(12f * s, 44f * s), 3.4f * s, strap);
            // Yellow pacoca emblem pinned on strap
            Raylib.DrawCircleV(c + new Vector2(-13f * s, 26f * s), 4.5f * s, Theme.Yellow);
        }

        // Head + ears + curly hair tuft
        Raylib.DrawCircleV(c + new Vector2(-24f * s, -8f * s), 7f * s, skin);
        Raylib.DrawCircleV(c + new Vector2(24f * s, -8f * s), 7f * s, skin);
        Raylib.DrawCircleV(c + new Vector2(0f, -10f * s), 25f * s, skin);
        Raylib.DrawCircleV(c + new Vector2(-18f * s, -22f * s), 9f * s, hair);
        Raylib.DrawCircleV(c + new Vector2(18f * s, -22f * s), 9f * s, hair);

        // Grandpa's oversized explorer hat (jumps up joyfully on celebration!)
        var hatLift = expression == 1 ? (-8f - (MathF.Abs(MathF.Sin(time * 7f)) * 5f)) * s : 0f;
        Raylib.DrawEllipseV(c + new Vector2(0f, (-30f * s) + hatLift), 40f * s, 11f * s, hat);
        Raylib.DrawEllipseV(c + new Vector2(0f, (-40f * s) + hatLift), 24f * s, 15f * s, hat);
        if (!silhouetteOnly)
        {
            Raylib.DrawRectangleRounded(new Rectangle(c.X - 23f * s, c.Y - (37f * s) + hatLift, 46f * s, 7f * s), 0.4f, 6, hatBand);
            Raylib.DrawCircleV(c + new Vector2(-10f * s, (-33.5f * s) + hatLift), 3.6f * s, Theme.Yellow);
            Raylib.DrawCircleV(c + new Vector2(0f, (-33.5f * s) + hatLift), 3.6f * s, Theme.Sea);
            Raylib.DrawCircleV(c + new Vector2(10f * s, (-33.5f * s) + hatLift), 3.6f * s, Theme.Green);
        }

        if (silhouetteOnly) return;

        // Gaze tracking + stochastic blink + real audio-envelope lip-sync!
        var blinking = expression == 0 && (time % 4.1f) > 3.94f;
        var lx = 0.1f;
        var ly = -0.1f;
        if (lookTarget is { } lt && float.IsFinite(lt.X) && float.IsFinite(lt.Y))
        {
            var d = lt - (c + new Vector2(0f, -12f * s));
            var dist = d.Length();
            if (dist > 8f)
            {
                lx = Math.Clamp(d.X / MathF.Max(dist, 90f), -0.45f, 0.45f);
                ly = Math.Clamp(d.Y / MathF.Max(dist, 90f), -0.35f, 0.35f);
            }
        }

        VectorArt.CuteEye(c + new Vector2(-9f * s, -12f * s), 5.6f * s, lx, ly, blinking, expression == 1);
        VectorArt.CuteEye(c + new Vector2(9f * s, -12f * s), 5.6f * s, lx, ly, blinking, expression == 1);
        VectorArt.Cheek(c + new Vector2(-15f * s, -3f * s), 4.5f * s, 3f * s);
        VectorArt.Cheek(c + new Vector2(15f * s, -3f * s), 4.5f * s, 3f * s);

        var openAmt = expression == 4
            ? (speechAmplitude > 0.04f ? Math.Clamp(speechAmplitude * 1.55f, 0.2f, 1f) : 0.35f + (0.65f * MathF.Abs(MathF.Sin(time * 11f))))
            : 0f;
        if (openAmt > 0.12f)
            Raylib.DrawEllipseV(c + new Vector2(0f, 1.5f * s), (4.5f + (openAmt * 3.5f)) * s, (2.5f + (openAmt * 3.8f)) * s, Theme.Hex(0x8C2A32));
        else if (expression == 2)
            VectorArt.Capsule(c + new Vector2(-5f * s, 2f * s), c + new Vector2(5f * s, 0f), 2.2f * s, ink);
        else
            VectorArt.Smile(c + new Vector2(0f, -2f * s), expression == 1 ? 11f * s : 8.5f * s, 6f * s, 2.5f * s, ink);
    }

    /// <summary>
    /// Draws <b>Bia</b> (A Contadora de Histórias do Caderno-Semente — Stage P-03/P-04 visible 3rd voice guide):
    /// cheerful gap-tooth smile, fabric hair ribbons, pencil behind ear, and her glowing <i>Caderno-Semente</i> notebook.
    /// </summary>
    public static void DrawBiaContadora(
        Vector2 pos,
        float scale,
        float time,
        bool silhouetteOnly = false,
        int expression = 0,
        float speechAmplitude = 0f,
        Vector2? lookTarget = null)
    {
        var s = scale;
        var breathe = MathF.Sin((time * 2.3f) + 1.1f);
        var bob = breathe * 2.6f * s;
        var c = pos + new Vector2(0f, bob);
        var ink = silhouetteOnly ? Theme.Hex(0x161925) : Theme.Hex(0x2A2238);
        var skin = silhouetteOnly ? ink : Theme.Hex(0xB8734B);
        var hair = silhouetteOnly ? ink : Theme.Hex(0x2B1B18);
        var ribbon = silhouetteOnly ? ink : Theme.Hex(0xF28430);
        var dress = silhouetteOnly ? ink : Theme.Hex(0x7C4DDB);
        var book = silhouetteOnly ? ink : Theme.Hex(0xF7C927);

        if (!silhouetteOnly)
            VectorArt.SoftShadow(pos + new Vector2(0f, 56f * s), 34f * s, 9f * s);

        Raylib.DrawCircleV(c + new Vector2(-28f * s, -22f * s), 15f * s, hair);
        Raylib.DrawCircleV(c + new Vector2(28f * s, -22f * s), 15f * s, hair);
        Raylib.DrawCircleV(c + new Vector2(-19f * s, -26f * s), 5.5f * s, ribbon);
        Raylib.DrawCircleV(c + new Vector2(19f * s, -26f * s), 5.5f * s, ribbon);
        VectorArt.Capsule(c + new Vector2(16f * s, -26f * s), c + new Vector2(36f * s, -36f * s), 2.8f * s, silhouetteOnly ? ink : Theme.Yellow);

        var bScaleY = 1f + (breathe * 0.025f);
        Raylib.DrawEllipseV(c + new Vector2(0f, 26f * s), 25f * s / bScaleY, 26f * s * bScaleY, dress);
        Raylib.DrawRectangleRounded(new Rectangle(c.X + 12f * s, c.Y + 12f * s, 22f * s, 26f * s), 0.2f, 6, book);
        if (!silhouetteOnly)
        {
            var sproutGrow = expression == 1 ? 1.35f : 1.0f;
            VectorArt.Capsule(c + new Vector2(23f * s, 12f * s), c + new Vector2(25f * s, (12f - (11f * sproutGrow)) * s), 2.2f * s, Theme.Green);
            Raylib.DrawCircleV(c + new Vector2(28f * s, (11f - (11f * sproutGrow)) * s), 4.2f * s * sproutGrow, Theme.Green.Lighten(0.22f));
        }

        Raylib.DrawCircleV(c + new Vector2(0f, -12f * s), 25f * s, hair);
        Raylib.DrawCircleV(c + new Vector2(0f, -8f * s), 23.5f * s, skin);
        Raylib.DrawEllipseV(c + new Vector2(0f, -26f * s), 22f * s, 9f * s, hair);

        if (silhouetteOnly) return;

        var blinking = expression == 0 && ((time + 1.3f) % 4.4f) > 4.24f;
        var lx = 0.1f;
        var ly = -0.1f;
        if (lookTarget is { } lt && float.IsFinite(lt.X) && float.IsFinite(lt.Y))
        {
            var d = lt - (c + new Vector2(0f, -10f * s));
            var dist = d.Length();
            if (dist > 8f)
            {
                lx = Math.Clamp(d.X / MathF.Max(dist, 90f), -0.45f, 0.45f);
                ly = Math.Clamp(d.Y / MathF.Max(dist, 90f), -0.35f, 0.35f);
            }
        }

        VectorArt.CuteEye(c + new Vector2(-8.5f * s, -10f * s), 5.6f * s, lx, ly, blinking, expression == 1);
        VectorArt.CuteEye(c + new Vector2(8.5f * s, -10f * s), 5.6f * s, lx, ly, blinking, expression == 1);
        VectorArt.Cheek(c + new Vector2(-14f * s, -2f * s), 4.5f * s, 3f * s);
        VectorArt.Cheek(c + new Vector2(14f * s, -2f * s), 4.5f * s, 3f * s);

        var openAmt = expression == 4
            ? (speechAmplitude > 0.04f ? Math.Clamp(speechAmplitude * 1.55f, 0.2f, 1f) : 0.35f + (0.65f * MathF.Abs(MathF.Sin(time * 10.5f))))
            : 0f;
        if (openAmt > 0.12f)
            Raylib.DrawEllipseV(c + new Vector2(0f, 2f * s), (4.2f + (openAmt * 3.3f)) * s, (2.4f + (openAmt * 3.6f)) * s, Theme.Hex(0x8C2A32));
        else if (expression == 2)
            VectorArt.Capsule(c + new Vector2(-4f * s, 3f * s), c + new Vector2(5f * s, 1f * s), 2.2f * s, ink);
        else
        {
            VectorArt.Smile(c + new Vector2(0f, -1f * s), expression == 1 ? 11.5f * s : 9f * s, 6f * s, 2.6f * s, ink);
            Raylib.DrawRectangle((int)(c.X - 4f * s), (int)(c.Y + 2f * s), (int)(3f * s), (int)(3f * s), Color.White);
            Raylib.DrawRectangle((int)(c.X + 1.5f * s), (int)(c.Y + 2f * s), (int)(3f * s), (int)(3f * s), Color.White);
        }
    }
}
