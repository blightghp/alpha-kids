using System.Numerics;
using AlphaKids.Domain.Exercises;
using AlphaKids.Game.Animation;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.MiniGames.Pomar;

/// <summary>
/// Minigame 2: Pomar do Cajueiro (<see cref="ExerciseType.SyllableHunt"/>).
/// A lush Brazilian cashew tree canopy holds ripe tropical fruits (caju, manga, goiaba) carrying syllables;
/// tapping the matching fruit drops it joyfully into the woven wicker harvest basket.
/// </summary>
[MiniGame(ExerciseType.SyllableHunt)]
public sealed class PomarMiniGame : MiniGameBase
{
    private static readonly Vector2 BasketCenter = new(968f, 572f);

    private readonly List<FruitItem> _fruits = [];
    private bool _harvesting;
    private float _basketBounce;
    private float _hintSparkleTimer;

    protected override void OnStart()
    {
        _fruits.Clear();
        _harvesting = false;
        _basketBounce = 0f;
        _hintSparkleTimer = 0f;

        var count = Exercise.Options.Count;
        if (count == 0) return;

        var positions = ComputeCanopyPositions(count);

        for (var i = 0; i < count; i++)
        {
            var opt = Exercise.Options[i];
            var fruit = new FruitItem
            {
                Option = opt,
                Kind = (FruitKind)(i % 3),
                AnchorPos = positions[i],
                CurrentPos = positions[i],
                Phase = (i * 1.28f) + 0.3f,
                Radius = 56f,
                EntryScale = 0f,
                HoverScale = 1f,
                Alpha = 1f,
            };
            _fruits.Add(fruit);

            var captured = fruit;
            Timeline.Tween(
                duration: 0.48f,
                onStep: v => captured.EntryScale = v,
                ease: Easing.OutBack,
                delaySeconds: i * 0.06f);
        }
    }

    protected override void OnUpdate(float dt)
    {
        if (_basketBounce > 0f)
            _basketBounce = MathF.Max(0f, _basketBounce - (dt * 2.8f));

        if (HintActive && !IsCompleting && !_harvesting)
        {
            _hintSparkleTimer += dt;
            if (_hintSparkleTimer >= 0.5f)
            {
                _hintSparkleTimer = 0f;
                foreach (var f in _fruits)
                {
                    if (f.Option.IsCorrect && f.State == FruitState.Hanging)
                        Particles.BurstSparkles(f.CurrentPos, Theme.Yellow, count: 6, spread: 85f);
                }
            }
        }

        for (var i = 0; i < _fruits.Count; i++)
        {
            var f = _fruits[i];

            switch (f.State)
            {
                case FruitState.Hanging:
                {
                    var swayAngle = MathF.Sin((Time * 1.85f) + f.Phase) * 0.08f;
                    var swayX = MathF.Sin(swayAngle) * 32f;
                    var swayY = MathF.Abs(MathF.Cos((Time * 1.85f) + f.Phase)) * 3f;
                    f.CurrentPos = f.AnchorPos + new Vector2(swayX, swayY);
                    f.RotationDeg = swayAngle * 65f;

                    var eliminated = EliminatedOptionIds.Contains(f.Option.Id);
                    var interactive = !IsCompleting && !_harvesting && !eliminated && f.EntryScale > 0.65f;
                    var hitRadius = f.Radius + 8f;
                    var hovered = interactive && Input.IsHoverCircle(f.CurrentPos, hitRadius);
                    var targetHover = hovered ? 1.11f : 1.0f;
                    f.HoverScale += (targetHover - f.HoverScale) * MathF.Min(1f, dt * 14f);
                    f.IsHovered = hovered;

                    if (interactive && Input.ClickedInCircle(f.CurrentPos, hitRadius))
                        HandleFruitClick(f);
                    break;
                }

                case FruitState.Harvesting:
                {
                    f.AnimTimer += dt;
                    var t = Math.Clamp(f.AnimTimer / 0.56f, 0f, 1f);
                    var start = f.AnimStartPos;
                    var target = BasketCenter + new Vector2(0, -34f);

                    // Joyful curved horizontal glide with OutBounce landing into basket
                    var x = Easing.Lerp(start.X, target.X, Easing.OutQuad(t));
                    var bounceY = Easing.Lerp(start.Y, target.Y, Easing.OutBounce(t));
                    var popArc = -MathF.Sin(Math.Clamp(t * 1.6f, 0f, 1f) * MathF.PI) * 44f * (1f - t);

                    f.CurrentPos = new Vector2(x, bounceY + popArc);
                    f.RotationDeg = Easing.Lerp(0f, 24f, t) * MathF.Sin(t * MathF.PI);
                    f.HoverScale = Easing.Lerp(1.1f, 0.86f, t);

                    f.TrailTimer += dt;
                    if (f.TrailTimer >= 0.08f)
                    {
                        f.TrailTimer = 0f;
                        Particles.BurstSparkles(f.CurrentPos, Theme.Yellow, count: 4, spread: 55f);
                    }

                    if (t >= 1f)
                    {
                        f.State = FruitState.InBasket;
                        f.CurrentPos = target;
                        f.RotationDeg = -8f;
                        _basketBounce = 1f;
                        Particles.BurstSparkles(BasketCenter + new Vector2(0, -24f), Theme.Yellow, count: 18, spread: 140f);
                        RecordCorrect(BasketCenter + new Vector2(0, -24f));
                    }
                    break;
                }

                case FruitState.ShakingWrong:
                {
                    f.AnimTimer += dt;
                    var shakeT = f.AnimTimer / 0.24f;
                    var wobble = MathF.Sin(f.AnimTimer * 44f) * 10f * (1f - Math.Clamp(shakeT, 0f, 1f));
                    f.CurrentPos = f.AnchorPos + new Vector2(wobble, 0f);
                    f.RotationDeg = MathF.Sin(f.AnimTimer * 44f) * 14f;

                    if (f.AnimTimer >= 0.24f)
                    {
                        f.State = FruitState.DroppingWrong;
                        f.AnimTimer = 0f;
                        f.FallVelocityY = 40f;
                    }
                    break;
                }

                case FruitState.DroppingWrong:
                {
                    f.FallVelocityY += 540f * dt;
                    f.CurrentPos += new Vector2(0, f.FallVelocityY * dt);
                    f.RotationDeg += 85f * dt;
                    f.Alpha = MathF.Max(0f, f.Alpha - (dt * 1.75f));
                    break;
                }

                case FruitState.InBasket:
                {
                    var bounceOffset = -MathF.Sin(_basketBounce * MathF.PI) * 14f;
                    f.CurrentPos = BasketCenter + new Vector2(0, -34f + bounceOffset);
                    break;
                }
            }
        }
    }

    private void HandleFruitClick(FruitItem fruit)
    {
        Services.Sfx.Play(SfxId.Pop);

        if (fruit.Option.IsCorrect)
        {
            _harvesting = true;
            fruit.State = FruitState.Harvesting;
            fruit.AnimTimer = 0f;
            fruit.TrailTimer = 0f;
            fruit.AnimStartPos = fruit.CurrentPos;
            Particles.BurstSparkles(fruit.CurrentPos, Theme.Yellow, count: 12, spread: 90f);
            return;
        }

        // Wrong fruit shakes gently on the branch then drops softly & fades
        fruit.State = FruitState.ShakingWrong;
        fruit.AnimTimer = 0f;
        RecordWrong(fruit.Option.Text, fruit.Option.Id);
    }

    protected override Vector2? GetHintTargetPosition()
    {
        foreach (var f in _fruits)
        {
            if (f.Option.IsCorrect && f.State == FruitState.Hanging && !EliminatedOptionIds.Contains(f.Option.Id))
                return f.CurrentPos;
        }

        return null;
    }

    protected override void OnRevealAnswer()
    {
        foreach (var f in _fruits)
        {
            if (f.Option.IsCorrect)
            {
                Particles.BurstSparkles(f.CurrentPos, Theme.Yellow, count: 22, spread: 130f);
            }
            else if (f.State == FruitState.Hanging)
            {
                f.State = FruitState.DroppingWrong;
                f.FallVelocityY = 20f;
            }
        }
    }

    protected override void OnDraw()
    {
        DrawCajueiroTree();
        DrawInstructionBar();
        DrawWoodenSign();

        // Draw hanging and dropping fruits behind the basket rim
        foreach (var f in _fruits)
        {
            if (f.State == FruitState.InBasket || f.Alpha <= 0.02f) continue;
            DrawFruit(f);
        }

        DrawWickerBasket();
    }

    private void DrawCajueiroTree()
    {
        // Soft sunlit orchard hillside behind trunk & basket
        Raylib.DrawEllipseV(new Vector2(740f, 648f), 640f, 118f, Theme.Green.Darken(0.14f).WithAlpha(0.75f));
        Raylib.DrawEllipseV(new Vector2(960f, 650f), 380f, 92f, Theme.Green.WithAlpha(0.65f));

        // Storybook curved cajueiro trunk
        var trunkDark = Theme.Wood.Darken(0.20f);
        var trunkLight = Theme.Wood.Lighten(0.12f);

        // Roots flare
        Raylib.DrawEllipseV(new Vector2(735f, 595f), 88f, 24f, trunkDark);
        // Main trunk body
        Raylib.DrawRectangleRounded(new Rectangle(685f, 365f, 98f, 232f), 0.25f, 10, Theme.Wood);
        Raylib.DrawRectangleRounded(new Rectangle(702f, 375f, 24f, 210f), 0.4f, 8, trunkLight.WithAlpha(0.45f));
        Raylib.DrawRectangleRounded(new Rectangle(756f, 375f, 20f, 210f), 0.4f, 8, trunkDark.WithAlpha(0.45f));

        // Spreading gnarled branches into the canopy
        Raylib.DrawLineEx(new Vector2(715f, 415f), new Vector2(495f, 345f), 26f, Theme.Wood);
        Raylib.DrawLineEx(new Vector2(755f, 410f), new Vector2(985f, 340f), 26f, Theme.Wood);
        Raylib.DrawLineEx(new Vector2(735f, 385f), new Vector2(740f, 270f), 22f, trunkDark);

        // Back foliage layer (deep tropical green)
        var canopyDark = Theme.Forest.Darken(0.22f);
        var sway = MathF.Sin(Time * 1.2f) * 3.5f;
        Raylib.DrawCircleV(new Vector2(445f + sway, 318f), 122f, canopyDark);
        Raylib.DrawCircleV(new Vector2(585f + sway, 268f), 132f, canopyDark);
        Raylib.DrawCircleV(new Vector2(755f + sway, 248f), 144f, canopyDark);
        Raylib.DrawCircleV(new Vector2(930f + sway, 266f), 136f, canopyDark);
        Raylib.DrawCircleV(new Vector2(1070f + sway, 326f), 124f, canopyDark);
        Raylib.DrawCircleV(new Vector2(560f + sway, 396f), 116f, canopyDark);
        Raylib.DrawCircleV(new Vector2(760f + sway, 396f), 124f, canopyDark);
        Raylib.DrawCircleV(new Vector2(960f + sway, 396f), 118f, canopyDark);

        // Middle foliage layer (rich Amazonian emerald)
        var canopyMid = Theme.Forest;
        Raylib.DrawCircleV(new Vector2(465f + sway, 314f), 108f, canopyMid);
        Raylib.DrawCircleV(new Vector2(615f + sway, 266f), 118f, canopyMid);
        Raylib.DrawCircleV(new Vector2(775f + sway, 252f), 126f, canopyMid);
        Raylib.DrawCircleV(new Vector2(945f + sway, 272f), 118f, canopyMid);
        Raylib.DrawCircleV(new Vector2(1055f + sway, 332f), 104f, canopyMid);
        Raylib.DrawCircleV(new Vector2(585f + sway, 384f), 102f, canopyMid);
        Raylib.DrawCircleV(new Vector2(775f + sway, 384f), 108f, canopyMid);
        Raylib.DrawCircleV(new Vector2(955f + sway, 384f), 104f, canopyMid);

        // Top sunlit leaf puffs
        var canopyLight = Theme.Green.Lighten(0.06f);
        Raylib.DrawCircleV(new Vector2(505f + sway, 286f), 64f, canopyLight.WithAlpha(0.75f));
        Raylib.DrawCircleV(new Vector2(685f + sway, 240f), 74f, canopyLight.WithAlpha(0.75f));
        Raylib.DrawCircleV(new Vector2(880f + sway, 246f), 70f, canopyLight.WithAlpha(0.75f));
        Raylib.DrawCircleV(new Vector2(1025f + sway, 298f), 58f, canopyLight.WithAlpha(0.7f));
        Raylib.DrawCircleV(new Vector2(665f + sway, 360f), 56f, canopyLight.WithAlpha(0.55f));
        Raylib.DrawCircleV(new Vector2(875f + sway, 362f), 58f, canopyLight.WithAlpha(0.55f));
    }

    private void DrawWoodenSign()
    {
        // Wooden signpost on center-left (x: 68..278, y: 274..446), safely above Lalá (y >= 560)
        var post = new Rectangle(160f, 434f, 26f, 102f);
        Raylib.DrawRectangleRounded(post, 0.2f, 6, Theme.Wood.Darken(0.18f));
        Raylib.DrawRectangleRounded(new Rectangle(165f, 436f, 8f, 94f), 0.3f, 6, Theme.Wood.Lighten(0.08f).WithAlpha(0.45f));

        // Little grass tuft at post base
        Raylib.DrawEllipseV(new Vector2(173f, 536f), 34f, 10f, Theme.Forest);

        var signRect = new Rectangle(68f, 274f, 210f, 168f);
        var hover = Input.IsHover(signRect);
        var boardColor = hover ? Theme.Wood.Lighten(0.10f) : Theme.Wood;

        // Shadow & wooden board
        Raylib.DrawRectangleRounded(new Rectangle(signRect.X + 4f, signRect.Y + 7f, signRect.Width, signRect.Height), 0.16f, 10, Theme.Shadow);
        Raylib.DrawRectangleRounded(signRect, 0.16f, 10, boardColor);
        Raylib.DrawRectangleRoundedLinesEx(signRect, 0.16f, 10, 4f, Theme.Wood.Darken(0.32f));

        // Inner cream plaque
        var inner = new Rectangle(signRect.X + 12f, signRect.Y + 12f, signRect.Width - 24f, signRect.Height - 24f);
        Raylib.DrawRectangleRounded(inner, 0.14f, 8, Theme.Panel);

        // Decorative wood nail dots
        var nailCol = Theme.Wood.Darken(0.38f);
        Raylib.DrawCircleV(new Vector2(signRect.X + 20f, signRect.Y + 20f), 4f, nailCol);
        Raylib.DrawCircleV(new Vector2(signRect.X + signRect.Width - 20f, signRect.Y + 20f), 4f, nailCol);

        // Big inviting speaker button
        var speakerPos = new Vector2(signRect.X + (signRect.Width / 2f), signRect.Y + 68f);
        var muted = !Services.Speech.Enabled;
        var clickedSpeaker = Widgets.SpeakerButton(speakerPos, 35f, Services.Speech.IsSpeaking, Time, Theme.Orange, muted: muted);

        Text.DrawCentered("Ouvir sílaba", signRect.X + (signRect.Width / 2f), signRect.Y + 128f, 23f, Theme.Wood.Darken(0.35f), bold: true);

        if (clickedSpeaker || Input.ClickedIn(signRect))
        {
            if (muted) Services.ToggleNarration();
            ReplayAudio();
        }
    }

    private void DrawFruit(FruitItem f)
    {
        var scale = f.EntryScale * f.HoverScale;
        if (scale <= 0.02f) return;

        var pos = f.CurrentPos;
        var alpha = f.Alpha;
        var isHinted = (HintActive || RevealedAnswer) && f.Option.IsCorrect && f.State == FruitState.Hanging;

        // Stem attaching hanging fruit to canopy
        if (f.State is FruitState.Hanging or FruitState.ShakingWrong)
        {
            var stemTop = f.AnchorPos + new Vector2(0, -64f);
            var stemBottom = pos + new Vector2(0, -44f * scale);
            Raylib.DrawLineEx(stemTop, stemBottom, 5f, Theme.Wood.Darken(0.22f).WithAlpha(alpha));
        }

        // Golden hint halo & orbiting sparkles
        if (isHinted)
        {
            var pulse = Easing.SmoothPulse(Time, 5.4f);
            Raylib.DrawCircleV(pos, (f.Radius + 20f + (pulse * 8f)) * scale, Theme.Yellow.WithAlpha(0.34f * alpha));
            Raylib.DrawCircleV(pos, (f.Radius + 10f + (pulse * 5f)) * scale, Theme.Yellow.WithAlpha(0.28f * alpha));

            for (var s = 0; s < 5; s++)
            {
                var ang = (Time * 2.1f) + (s * (MathF.PI * 2f / 5f));
                var orbitR = (f.Radius + 22f) * scale;
                var sp = pos + new Vector2(MathF.Cos(ang) * orbitR, MathF.Sin(ang) * orbitR);
                Shapes.DrawSparkle(sp, 10f + (pulse * 4f), Theme.Yellow.WithAlpha(alpha), Time * 90f);
            }
        }
        else if (f.IsHovered)
        {
            Raylib.DrawCircleV(pos, (f.Radius + 12f) * scale, Color.White.WithAlpha(0.5f * alpha));
        }

        // Drop shadow on foliage
        Raylib.DrawCircleV(pos + new Vector2(4f, 7f), f.Radius * 0.96f * scale, Theme.Shadow.WithAlpha(0.26f * alpha));

        switch (f.Kind)
        {
            case FruitKind.Caju:
                DrawCajuBody(pos, scale, alpha, f.RotationDeg);
                break;
            case FruitKind.Manga:
                DrawMangaBody(pos, scale, alpha, f.RotationDeg);
                break;
            case FruitKind.Goiaba:
                DrawGoiabaBody(pos, scale, alpha, f.RotationDeg);
                break;
        }

        // Crisp cream syllable pill for dyslexia-friendly high-contrast legibility
        var syllable = Text.FormatReading(f.Option.Text);
        var fontSize = syllable.Length >= 4 ? 30f : syllable.Length == 3 ? 34f : 38f;
        var pillW = MathF.Max(84f, (Text.Measure(syllable, fontSize, bold: true).X + 26f)) * scale;
        var pillH = 48f * scale;
        var pill = new Rectangle(pos.X - (pillW / 2f), pos.Y - (pillH / 2f) + (2f * scale), pillW, pillH);

        var borderCol = isHinted ? Theme.Orange : Theme.Wood.Darken(0.2f);
        Raylib.DrawRectangleRounded(pill, 0.55f, 10, Theme.Panel.WithAlpha(0.96f * alpha));
        Raylib.DrawRectangleRoundedLinesEx(pill, 0.55f, 10, isHinted ? 3.5f : 2.5f, borderCol.WithAlpha(alpha));

        var textCol = isHinted ? Theme.PrimaryDark : Theme.Text;
        Text.DrawCentered(syllable, new Vector2(pos.X, pos.Y + (2f * scale)), fontSize * scale, textCol.WithAlpha(alpha), bold: true);
    }

    private static void DrawCajuBody(Vector2 pos, float scale, float alpha, float rotationDeg)
    {
        // Iconic Brazilian caju (golden-orange & crimson cashew apple + curved brown cashew nut underneath!)
        var cajuTop = Theme.Hex(0xF54B42).WithAlpha(alpha);
        var cajuBody = Theme.Hex(0xFF9F1C).WithAlpha(alpha);
        var rad = rotationDeg * MathF.PI / 180f;

        // Leaf on top
        Raylib.DrawEllipseV(pos + RotateOffset(new Vector2(20f, -48f), rad, scale), 20f * scale, 9f * scale, Theme.Green.Lighten(0.1f).WithAlpha(alpha));

        // Curved grey-brown cashew nut (castanha) hanging below the fruit
        var nutPos = pos + RotateOffset(new Vector2(4f, 54f), rad, scale);
        Raylib.DrawEllipseV(nutPos, 17f * scale, 13f * scale, Theme.Hex(0x8A6D53).WithAlpha(alpha));
        Raylib.DrawEllipseV(nutPos + new Vector2(8f * scale, 4f * scale), 11f * scale, 9f * scale, Theme.Hex(0x6E543E).WithAlpha(alpha));
        Raylib.DrawEllipseLinesV(nutPos, 17f * scale, 13f * scale, Theme.Hex(0x5A4331).WithAlpha(alpha));

        // Plump pear-shaped cashew apple
        Raylib.DrawEllipseV(pos + RotateOffset(new Vector2(0, -14f), rad, scale), 42f * scale, 38f * scale, cajuTop);
        Raylib.DrawEllipseV(pos + RotateOffset(new Vector2(0, 8f), rad, scale), 54f * scale, 44f * scale, cajuBody);
        Raylib.DrawEllipseV(pos + RotateOffset(new Vector2(-18f, -14f), rad, scale), 14f * scale, 22f * scale, Color.White.WithAlpha(0.32f * alpha));
        Raylib.DrawEllipseLinesV(pos + RotateOffset(new Vector2(0, 6f), rad, scale), 54f * scale, 46f * scale, Theme.Orange.Darken(0.28f).WithAlpha(alpha));
    }

    private static void DrawMangaBody(Vector2 pos, float scale, float alpha, float rotationDeg)
    {
        // Lush tropical Brazilian mango (warm crimson shoulder blending into sunny mango gold)
        var mangoGold = Theme.Hex(0xFFB703).WithAlpha(alpha);
        var mangoBlush = Theme.Hex(0xFB5607).WithAlpha(alpha);
        var rad = rotationDeg * MathF.PI / 180f;

        // Curved green leaf
        Raylib.DrawEllipseV(pos + RotateOffset(new Vector2(-20f, -50f), rad, scale), 22f * scale, 9f * scale, Theme.Green.Lighten(0.08f).WithAlpha(alpha));

        Raylib.DrawEllipseV(pos, 56f * scale, 50f * scale, mangoGold);
        Raylib.DrawEllipseV(pos + RotateOffset(new Vector2(-14f, -12f), rad, scale), 36f * scale, 32f * scale, mangoBlush.WithAlpha(0.75f * alpha));
        Raylib.DrawEllipseV(pos + RotateOffset(new Vector2(-22f, -20f), rad, scale), 12f * scale, 18f * scale, Color.White.WithAlpha(0.35f * alpha));
        Raylib.DrawEllipseLinesV(pos, 56f * scale, 50f * scale, Theme.Orange.Darken(0.3f).WithAlpha(alpha));
    }

    private static void DrawGoiabaBody(Vector2 pos, float scale, float alpha, float rotationDeg)
    {
        // Ripe Brazilian guava (fresh sunny lime-green exterior with warm rosy blush)
        var guavaGreen = Theme.Hex(0x8AC926).WithAlpha(alpha);
        var guavaBlush = Theme.Hex(0xFF758F).WithAlpha(alpha);
        var rad = rotationDeg * MathF.PI / 180f;

        // Twin leaves on top
        Raylib.DrawEllipseV(pos + RotateOffset(new Vector2(-16f, -50f), rad, scale), 18f * scale, 8f * scale, Theme.Forest.Lighten(0.15f).WithAlpha(alpha));
        Raylib.DrawEllipseV(pos + RotateOffset(new Vector2(16f, -50f), rad, scale), 18f * scale, 8f * scale, Theme.Green.WithAlpha(alpha));

        Raylib.DrawCircleV(pos, 54f * scale, guavaGreen);
        Raylib.DrawCircleV(pos + RotateOffset(new Vector2(14f, 10f), rad, scale), 28f * scale, guavaBlush.WithAlpha(0.38f * alpha));
        Raylib.DrawEllipseV(pos + RotateOffset(new Vector2(-18f, -18f), rad, scale), 12f * scale, 18f * scale, Color.White.WithAlpha(0.34f * alpha));
        Raylib.DrawCircleLinesV(pos, 54f * scale, Theme.Forest.Darken(0.15f).WithAlpha(alpha));
    }

    private static Vector2 RotateOffset(Vector2 offset, float radians, float scale)
    {
        var cos = MathF.Cos(radians);
        var sin = MathF.Sin(radians);
        return new Vector2((offset.X * cos) - (offset.Y * sin), (offset.X * sin) + (offset.Y * cos)) * scale;
    }

    private void DrawWickerBasket()
    {
        var squash = MathF.Sin(_basketBounce * MathF.PI);
        var sx = 1f + (squash * 0.12f);
        var sy = 1f - (squash * 0.10f);
        var c = BasketCenter + new Vector2(0, squash * 5f);

        var wickerBase = Theme.Hex(0xC98A4B);
        var wickerDark = Theme.Hex(0x9A622D);
        var wickerLight = Theme.Hex(0xE3B073);

        // Ground shadow
        Raylib.DrawEllipseV(new Vector2(c.X, c.Y + 42f), 112f * sx, 18f, Theme.Shadow);

        // Back rim & interior cavity
        Raylib.DrawEllipseV(new Vector2(c.X, c.Y - 22f * sy), 104f * sx, 22f * sy, wickerDark);

        // Draw any harvested fruit nestled inside the basket (between back rim and front weave!)
        foreach (var f in _fruits)
        {
            if (f.State == FruitState.InBasket)
                DrawFruit(f);
        }

        // Front woven basket body (trapezoid built from rounded rect + bottom ellipse)
        var bodyW = 196f * sx;
        var bodyH = 74f * sy;
        var bodyRect = new Rectangle(c.X - (bodyW / 2f), c.Y - (18f * sy), bodyW, bodyH);
        Raylib.DrawRectangleRounded(bodyRect, 0.35f, 10, wickerBase);

        // Crisscross wicker weave pattern lines
        for (var row = 0; row < 3; row++)
        {
            var y = bodyRect.Y + 14f + (row * 20f * sy);
            Raylib.DrawLineEx(
                new Vector2(bodyRect.X + 12f, y),
                new Vector2(bodyRect.X + bodyRect.Width - 12f, y),
                3.5f,
                wickerDark.WithAlpha(0.7f));
        }

        for (var col = -3; col <= 3; col++)
        {
            var x = c.X + (col * 24f * sx);
            Raylib.DrawLineEx(
                new Vector2(x, bodyRect.Y + 6f),
                new Vector2(x, bodyRect.Y + bodyRect.Height - 10f),
                3f,
                wickerLight.WithAlpha(0.65f));
        }

        Raylib.DrawRectangleRoundedLinesEx(bodyRect, 0.35f, 10, 3.5f, wickerDark);

        // Thick braided top rim
        var rimRect = new Rectangle(c.X - (108f * sx), c.Y - (30f * sy), 216f * sx, 24f * sy);
        Raylib.DrawRectangleRounded(rimRect, 0.8f, 10, wickerLight);
        Raylib.DrawRectangleRoundedLinesEx(rimRect, 0.8f, 10, 3f, wickerDark);

        // Braided diagonal dashes along rim
        for (var i = -4; i <= 4; i++)
        {
            var rx = c.X + (i * 21f * sx);
            Raylib.DrawLineEx(
                new Vector2(rx - 6f, rimRect.Y + 4f),
                new Vector2(rx + 6f, rimRect.Y + rimRect.Height - 4f),
                3f,
                wickerDark.WithAlpha(0.75f));
        }

        // Cute side handles
        Raylib.DrawRing(new Vector2(c.X - (104f * sx), c.Y - (12f * sy)), 10f, 16f, 90f, 270f, 12, wickerDark);
        Raylib.DrawRing(new Vector2(c.X + (104f * sx), c.Y - (12f * sy)), 10f, 16f, -90f, 90f, 12, wickerDark);
    }

    private static Vector2[] ComputeCanopyPositions(int count) => count switch
    {
        1 => [new(745f, 325f)],
        2 => [new(585f, 320f), new(905f, 320f)],
        3 => [new(505f, 332f), new(750f, 286f), new(995f, 332f)],
        4 => [new(515f, 260f), new(895f, 258f), new(610f, 404f), new(995f, 402f)],
        5 => [new(475f, 260f), new(748f, 248f), new(1022f, 262f), new(598f, 404f), new(898f, 404f)],
        _ => BuildTwoRowGrid(count),
    };

    private static Vector2[] BuildTwoRowGrid(int count)
    {
        var result = new Vector2[count];
        var topCount = (count + 1) / 2;
        var bottomCount = count - topCount;

        for (var i = 0; i < topCount; i++)
        {
            var t = topCount > 1 ? (float)i / (topCount - 1) : 0.5f;
            result[i] = new Vector2(Easing.Lerp(470f, 1020f, t), 258f + (i % 2 == 1 ? -10f : 4f));
        }

        for (var i = 0; i < bottomCount; i++)
        {
            var t = bottomCount > 1 ? (float)i / (bottomCount - 1) : 0.5f;
            result[topCount + i] = new Vector2(Easing.Lerp(510f, 1055f, t), 406f + (i % 2 == 1 ? -6f : 4f));
        }

        return result;
    }

    private enum FruitKind
    {
        Caju,
        Manga,
        Goiaba,
    }

    private enum FruitState
    {
        Hanging,
        Harvesting,
        InBasket,
        ShakingWrong,
        DroppingWrong,
    }

    private sealed class FruitItem
    {
        public required ExerciseOption Option { get; init; }
        public FruitKind Kind { get; init; }
        public Vector2 AnchorPos { get; init; }
        public Vector2 CurrentPos { get; set; }
        public Vector2 AnimStartPos { get; set; }
        public float Phase { get; init; }
        public float Radius { get; init; }
        public float EntryScale { get; set; }
        public float HoverScale { get; set; }
        public float Alpha { get; set; }
        public float RotationDeg { get; set; }
        public float AnimTimer { get; set; }
        public float TrailTimer { get; set; }
        public float FallVelocityY { get; set; }
        public bool IsHovered { get; set; }
        public FruitState State { get; set; } = FruitState.Hanging;
    }
}
