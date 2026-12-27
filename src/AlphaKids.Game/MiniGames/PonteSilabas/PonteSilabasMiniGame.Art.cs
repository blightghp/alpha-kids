using System.Numerics;
using AlphaKids.Game.Art;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
using Raylib_cs;

namespace AlphaKids.Game.MiniGames.PonteSilabas;

/// <summary>
/// Peças pintadas de <c>mg_11</c> no lugar do cenário vetorial: margens, postes, corda, tábuas (9-slice), o vão que
/// brilha e a Lalá da ponte. Cada uma cai no desenho vetorial quando falta.
/// </summary>
public sealed partial class PonteSilabasMiniGame
{
    private const float OopsSeconds = 1.2f;

    // Margens lógicas medidas nas peças: cantos das tábuas e a moldura de madeira do vão
    private static readonly NineSliceMargins PlankSlices = new(14, 10, 14, 10);
    private static readonly NineSliceMargins GapSlices = new(20, 40, 20, 28);

    private float _oopsTimer;

    private static void DrawBanks(MiniGameStageArt? art)
    {
        if (!MiniGameStageArt.DrawStanding(art?.Prop("mg_11_scenery_rocks_grass") ?? default, new Vector2(120f, 414f), 112f))
            Raylib.DrawEllipseV(new Vector2(148f, 370f), 116f, 44f, Theme.Hex(0x4FA84B));
        if (!MiniGameStageArt.DrawStanding(art?.Prop("mg_11_scenery_cattails_lilies") ?? default, new Vector2(1164f, 418f), 140f))
            Raylib.DrawEllipseV(new Vector2(1132f, 370f), 116f, 44f, Theme.Hex(0x4FA84B));
    }

    private static void DrawPosts(MiniGameStageArt? art)
    {
        if (!MiniGameStageArt.DrawStanding(art?.Prop("mg_11_post_left") ?? default, new Vector2(212f, 368f), 122f))
            DrawBridgePost(new Vector2(214f, 274f));
        if (!MiniGameStageArt.DrawStanding(art?.Prop("mg_11_post_right") ?? default, new Vector2(1066f, 368f), 122f))
            DrawBridgePost(new Vector2(1066f, 274f));
    }

    private static void DrawHandrail(MiniGameStageArt? art)
    {
        var rope = art?.Prop("mg_11_rope_straight") ?? default;
        // Com os postes pintados a corda sai das pontas de corda deles; sem eles, do topo dos postes vetoriais
        var painted = art is not null && art.Prop("mg_11_post_left").IsAlive && art.Prop("mg_11_post_right").IsAlive;
        var from = painted ? new Vector2(268f, 285f) : new Vector2(214f, 278f);
        var to = painted ? new Vector2(1009f, 285f) : new Vector2(1066f, 278f);

        if (DrawArtRope(rope, from, to, 14f))
            return;

        for (var s = 0; s < 16; s++)
        {
            var t0 = s / 16f;
            var t1 = (s + 1) / 16f;
            var p0 = new Vector2(float.Lerp(from.X, to.X, t0), from.Y + (MathF.Sin(t0 * MathF.PI) * 14f));
            var p1 = new Vector2(float.Lerp(from.X, to.X, t1), from.Y + (MathF.Sin(t1 * MathF.PI) * 14f));
            Raylib.DrawLineEx(p0, p1, 4.5f, Theme.Hex(0xC9985A));
        }
    }

    // O miolo trançado da peça (sem os laços das pontas) repetido ao longo da curva: a corda não estica nem distorce
    private static bool DrawArtRope(ToonSprite rope, Vector2 from, Vector2 to, float sag)
    {
        const int segments = 13;
        const float partX = 40f;
        const float partW = 51f;
        const float scale = 1.1f;
        var height = rope.LogicalSize.Y;
        if (!rope.IsAlive || height <= 0f)
            return false;

        var prev = from;
        for (var s = 1; s <= segments; s++)
        {
            var t = s / (float)segments;
            var next = new Vector2(float.Lerp(from.X, to.X, t), float.Lerp(from.Y, to.Y, t) + (MathF.Sin(t * MathF.PI) * sag));
            var delta = next - prev;
            var length = delta.Length() + 1f;
            if (!Mg11To15ArtKit.Crop(
                    rope,
                    new Rectangle(partX, 0f, partW + 1f, height),
                    new Rectangle(prev.X, prev.Y, length, height * scale),
                    new Vector2(0f, height * scale * 0.5f),
                    MathF.Atan2(delta.Y, delta.X) * (180f / MathF.PI)))
            {
                return false;
            }

            prev = next;
        }

        return true;
    }

    // Tirantes verticais de corda trançada pintada (xpbd_05 / mg_polish) ligando o corrimão às tábuas da ponte
    private void DrawRopeHangers(MiniGameStageArt? art)
    {
        var hanger = art?.Prop("mg_11_rope_hanger") ?? default;
        if (!hanger.IsAlive || _plankSlotRects.Count == 0)
            return;

        for (var i = 0; i < _plankSlotRects.Count; i++)
        {
            var slot = _plankSlotRects[i];
            var x = slot.X + (slot.Width * 0.5f);
            var t = Math.Clamp((x - 268f) / (1009f - 268f), 0f, 1f);
            var topY = 285f + (MathF.Sin(t * MathF.PI) * 14f);
            var bottomY = slot.Y + 8f;
            var h = MathF.Max(14f, bottomY - topY);
            MiniGameStageArt.DrawFit(hanger, new Rectangle(x - 10f, topY, 20f, h), alpha: 0.92f);
        }
    }

    // Sapinho pintado (mg_11_frog_idle / mg_11_frog_jump de mg_polish) no lugar do desenho vetorial
    private bool DrawPaintedBridgeFrog(MiniGameStageArt? art, Vector2 feetCenter)
    {
        if (art is null)
            return false;

        var isMidJump = _bridgeCompleted && _frogCrossProgress > 0.02f && _frogCrossProgress < 0.96f;
        var sprite = art.Prop(isMidJump ? "mg_11_frog_jump" : "mg_11_frog_idle");
        if (!sprite.IsAlive)
            return false;

        VectorArt.SoftShadow(new Vector2(feetCenter.X, 362f), isMidJump ? 20f : 28f, 7f, 0.24f);
        var height = isMidJump ? 80f : 72f;
        return MiniGameStageArt.DrawStanding(sprite, new Vector2(feetCenter.X, feetCenter.Y + 18f), height);
    }

    // Sobre o fundo pintado a água fica em camadas suaves (sem a faixa lisa do desenho vetorial)
    private static void DrawStream(MiniGameStageArt? art)
    {
        var stream = new Rectangle(84f, 336f, 1112f, 82f);
        if (art is not { HasBackdrop: true })
        {
            Raylib.DrawRectangleRounded(stream, 0.35f, 10, Theme.Hex(0x3DB7D6).WithAlpha(0.84f));
            return;
        }

        var water = Theme.Hex(0x3F9C9A);
        Raylib.DrawRectangleRounded(Mg11To15ArtKit.Inset(stream, -10f, 4f), 0.9f, 16, water.WithAlpha(0.22f));
        Raylib.DrawRectangleRounded(Mg11To15ArtKit.Inset(stream, 6f, 12f), 0.9f, 16, water.WithAlpha(0.34f));
        Raylib.DrawRectangleRounded(Mg11To15ArtKit.Inset(stream, 40f, 22f), 0.9f, 16, Theme.Hex(0x7CC3BC).WithAlpha(0.45f));
    }

    private void DrawStreamShimmer(MiniGameStageArt? art)
    {
        var animT = Time * Motion;
        var ripple = art?.Prop("mg_11_vfx_ripple") ?? default;
        if (ripple.IsAlive)
        {
            for (var w = 0; w < 5; w++)
            {
                var wx = 196f + (w * 222f) + (MathF.Sin((animT * 1.3f) + w) * 18f);
                var wy = 358f + ((w % 2) * 32f);
                MiniGameStageArt.DrawFit(ripple, new Rectangle(wx - 38f, wy - 18f, 76f, 36f), 0.75f);
            }

            return;
        }

        for (var w = 0; w < 9; w++)
        {
            var wx = 138f + (w * 116f) + (MathF.Sin((animT * 2.1f) + w) * 16f);
            var wy = 360f + ((w % 2) * 26f);
            VectorArt.Capsule(new Vector2(wx - 24f, wy), new Vector2(wx + 24f, wy), 2.5f, Color.White.WithAlpha(0.45f));
        }
    }

    // Vão que falta: moldura de madeira pintada em volta do espaço, com o "?" no centro
    private void DrawGapSlot(MiniGameStageArt? art, Rectangle slot)
    {
        var pulse = Motion > 0f ? 0.5f + (0.5f * MathF.Sin(Time * 4.5f)) : 0.5f;
        var frame = new Rectangle(slot.X - 4f, slot.Y - 22f, slot.Width + 8f, slot.Height + 44f);
        var painted = art?.Prop("mg_11_slot_gap_glow") ?? default;
        if (painted.IsAlive)
        {
            Raylib.DrawRectangleRounded(Mg11To15ArtKit.Inset(frame, -5f, 6f), 0.3f, 10, Theme.Yellow.WithAlpha(0.14f + (0.16f * pulse)));
        }

        if (!Mg11To15ArtKit.Slice(painted, GapSlices, frame))
        {
            Raylib.DrawRectangleRounded(slot, 0.24f, 10, Theme.Yellow.WithAlpha(0.28f + (0.20f * pulse)));
            Raylib.DrawRectangleRoundedLinesEx(slot, 0.24f, 10, 4f, Theme.Yellow);
        }

        Text.DrawCentered("?", slot.X + (slot.Width * 0.5f), slot.Y + (slot.Height * 0.5f), 42f, Theme.Orange.Darken(0.5f), bold: true);
    }

    private void DrawPlank(MiniGameStageArt? art, Rectangle slot, bool isMissing, Color syllableColor)
    {
        if (Mg11To15ArtKit.Slice(art?.Prop("mg_11_plank_horizontal") ?? default, PlankSlices, slot))
        {
            // O brilho do encaixe fica entre a madeira e o creme: nunca por cima da sílaba
            if (isMissing)
                DrawSnapBurst(art, slot);
            Mg11To15ArtKit.Plate(Mg11To15ArtKit.Inset(slot, 22f, 14f), Mg11To15ArtKit.PlankCream);
            return;
        }

        Shapes.DrawCard(slot, isMissing ? Theme.Hex(0xFFF3C4) : Theme.Hex(0xF6DEAE), syllableColor, 0.24f, 3.5f);
        // Wood grain accent pegs
        Raylib.DrawCircleV(new Vector2(slot.X + 12f, slot.Y + 12f), 3.2f, Theme.Hex(0xA16E39));
        Raylib.DrawCircleV(new Vector2(slot.X + slot.Width - 12f, slot.Y + 12f), 3.2f, Theme.Hex(0xA16E39));
    }

    // Tábua pintada por cima do corpo da carta (que segue dando sombra, salto, balanço e halo da dica)
    private static void DrawOptionPlank(MiniGameStageArt? art, Rectangle vis, float alpha, bool hinted)
    {
        var face = new Rectangle(vis.X - 3f, vis.Y - 3f, vis.Width + 6f, vis.Height + 6f);
        if (!Mg11To15ArtKit.Slice(art?.Prop("mg_11_plank_horizontal") ?? default, PlankSlices, face, alpha))
            return;

        var plate = Mg11To15ArtKit.Inset(vis, 30f, 22f);
        Mg11To15ArtKit.Plate(plate, Mg11To15ArtKit.PlankCream, alpha);
        if (hinted)
            Raylib.DrawRectangleRoundedLinesEx(plate, 0.45f, 8, 4f, Theme.Orange);
    }

    // Brilho em volta da tábua recém-encaixada, some em menos de um segundo
    private void DrawSnapBurst(MiniGameStageArt? art, Rectangle slot)
    {
        if (!_bridgeCompleted || _frogCrossProgress >= 1f)
            return;

        var center = slot.X + (slot.Width * 0.5f);
        MiniGameStageArt.DrawFit(art?.Prop("mg_11_vfx_sparkle_burst") ?? default, new Rectangle(center - 92f, 280f, 184f, 112f), 1f - _frogCrossProgress);
    }

    // Respingo na água abaixo do vão, some junto com o brilho
    private void DrawSnapSplash(MiniGameStageArt? art)
    {
        if (!_bridgeCompleted || _frogCrossProgress >= 1f || _missingIndex >= _plankSlotRects.Count)
            return;

        var slot = _plankSlotRects[_missingIndex];
        var center = slot.X + (slot.Width * 0.5f);
        MiniGameStageArt.DrawFit(art?.Prop("mg_11_vfx_water_splash") ?? default, new Rectangle(center - 66f, 374f, 132f, 74f), 1f - _frogCrossProgress);
    }

    // Lalá da ponte à direita: aponta na dica, comemora no acerto, balança sem susto no erro. As poses de reação ficam
    // acima da faixa de baixo à direita, onde a legenda encosta quando há balão de retorno
    private void DrawHost(MiniGameStageArt? art)
    {
        if (SuppressStaticLalaHost || art is null)
            return;

        if (IsCompleting && !RevealedAnswer)
        {
            var hop = MathF.Abs(MathF.Sin(Time * 7f)) * 8f * Motion;
            MiniGameStageArt.DrawStanding(art.Prop("mg_11_pose_lala_celebrate"), new Vector2(1180f, 620f - hop), 138f);
        }
        else if (_oopsTimer > 0f && !RevealedAnswer)
        {
            MiniGameStageArt.DrawStanding(art.Prop("mg_11_pose_lala_wobble"), new Vector2(1180f, 620f), 128f);
        }
        else if (HintActive)
        {
            // A peça aponta para a direita; espelhada aponta para a ponte
            MiniGameStageArt.DrawStanding(art.Prop("mg_11_pose_lala_point_bridge"), new Vector2(1180f, 622f), 116f, mirror: true);
        }
        else
        {
            MiniGameStageArt.DrawStanding(art.Prop("mg_11_host_lala_on_post"), new Vector2(1190f, 718f), 148f);
        }
    }
}
