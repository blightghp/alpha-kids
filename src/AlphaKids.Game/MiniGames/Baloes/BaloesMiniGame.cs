using System.Numerics;
using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Simulation;
using AlphaKids.Game.Animation;
using AlphaKids.Game.Art;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.MiniGames.Baloes;

/// <summary>
/// Minigame 1: Balões da Lalá (<see cref="ExerciseType.LetterSound"/>).
/// Colorful glossy balloons float gently over the beach sky; the child hears the phoneme/letter cue
/// and pops the matching balloon.
/// </summary>
[MiniGame(ExerciseType.LetterSound)]
public sealed class BaloesMiniGame : MiniGameBase
{
    private static readonly Color[] BalloonPalette =
    [
        Theme.Hex(0xFF5E8A), // vibrant coral-pink
        Theme.Hex(0x2B8AE2), // bright cobalt
        Theme.Hex(0x32B768), // emerald green
        Theme.Hex(0xFF9138), // sunny tangerine
        Theme.Hex(0x9067EE), // cheerful violet
        Theme.Hex(0xFFC93C), // golden yellow
    ];

    private readonly List<BalloonItem> _balloons = [];
    private readonly XpbdSolver2D _stringSolver = new(maxParticles: 64, maxConstraints: 64);
    private const int StringNodesPerBalloon = 6;
    private PoppedLetterEffect? _poppedLetter;
    private float _hintSparkleTimer;

    protected override void OnStart()
    {
        _balloons.Clear();
        _poppedLetter = null;
        _hintSparkleTimer = 0f;

        var count = Exercise.Options.Count;
        if (count == 0) return;

        var hasPicture = !string.IsNullOrWhiteSpace(Exercise.ImageKey);
        var centerY = hasPicture ? 426f : 406f;

        // Well-spaced horizontal arc keeping every balloon cleanly inside x: 200..1080, y: 360..460
        var maxSpan = MathF.Min(860f, (count - 1) * 195f);
        var startX = (VirtualScreen.Width - maxSpan) / 2f;
        var stepX = count > 1 ? maxSpan / (count - 1) : 0f;

        for (var i = 0; i < count; i++)
        {
            var opt = Exercise.Options[i];
            var norm = count > 1 ? (float)i / (count - 1) : 0.5f;
            // Gentle upward arch at center, keeping all balloons comfortably inside y ≈ 378..438
            var archOffset = -MathF.Sin(norm * MathF.PI) * 32f;
            var basePos = new Vector2(startX + (i * stepX), centerY + archOffset);

            var balloon = new BalloonItem
            {
                Option = opt,
                BasePosition = basePos,
                CurrentPosition = basePos + new Vector2(0, 140f),
                Color = BalloonPalette[i % BalloonPalette.Length],
                Phase = (i * 1.17f) + 0.4f,
                RadiusX = count >= 6 ? 56f : 62f,
                RadiusY = count >= 6 ? 66f : 72f,
                EntryProgress = 0f,
                Alpha = 1f,
                Scale = 1f,
                HoverScale = 1f,
            };

            _balloons.Add(balloon);

            var captured = balloon;
            Timeline.Tween(
                duration: 0.58f,
                onStep: v => captured.EntryProgress = v,
                ease: Easing.OutBack,
                delaySeconds: i * 0.065f);
        }

        // Build XPBD 4-substep physical strings hanging below each floating balloon starting at its initial entry position (Pillar 3.3)
        _stringSolver.Clear();
        for (var i = 0; i < _balloons.Count; i++)
        {
            var b = _balloons[i];
            var knot = new Vector2(b.BasePosition.X, b.BasePosition.Y + 150f + b.RadiusY + 6f);
            b.XpbdStartIdx = _stringSolver.ParticleCount;
            for (var s = 0; s < StringNodesPerBalloon; s++)
            {
                var invM = s == 0 ? 0f : 1f;
                var curlX = s == 0 ? 0f : MathF.Sin(b.Phase + (s * 0.65f)) * 2.5f;
                var idx = _stringSolver.AddParticle(knot.X + curlX, knot.Y + (s * 14f), invM);
                if (s > 0 && idx > 0)
                    _stringSolver.AddDistanceConstraint(idx - 1, idx, 14f, compliance: 0.00025f);
            }
        }
    }

    protected override Vector2? GetHintTargetPosition()
    {
        foreach (var b in _balloons)
        {
            if (b.Option.IsCorrect && !b.IsPopped && !EliminatedOptionIds.Contains(b.Option.Id))
                return b.CurrentPosition;
        }

        return null;
    }

    protected override void OnUpdate(float dt)
    {
        if (_poppedLetter is { } popped)
            popped.Elapsed += dt;

        // Ambient sparkles on the hinted/revealed balloon
        if (HintActive && !IsCompleting)
        {
            _hintSparkleTimer += dt;
            if (_hintSparkleTimer >= 0.55f)
            {
                _hintSparkleTimer = 0f;
                foreach (var b in _balloons)
                {
                    if (b.Option.IsCorrect && !b.IsPopped && !EliminatedOptionIds.Contains(b.Option.Id))
                        Particles.BurstSparkles(b.CurrentPosition, Theme.Yellow, count: 6, spread: 95f);
                }
            }
        }

        for (var i = 0; i < _balloons.Count; i++)
        {
            var b = _balloons[i];
            var eliminated = EliminatedOptionIds.Contains(b.Option.Id);

            // Smooth bob & breeze sway
            var bobY = MathF.Sin((Time * 2.1f) + b.Phase) * 11f;
            var swayX = MathF.Cos((Time * 1.35f) + b.Phase) * 6f;
            var entryOffsetY = (1f - b.EntryProgress) * 150f;

            // Extra friendly gentle bounce when hinted
            var hintBounceY = (HintActive || RevealedAnswer) && b.Option.IsCorrect && !b.IsPopped
                ? -MathF.Abs(MathF.Sin(Time * 4.2f)) * 12f
                : 0f;

            // Gentle wobble when wrong
            var wobbleX = 0f;
            if (b.WobbleTimer > 0f)
            {
                b.WobbleTimer = MathF.Max(0f, b.WobbleTimer - dt);
                wobbleX = MathF.Sin(b.WobbleTimer * 36f) * 11f * (b.WobbleTimer / 0.45f);
            }

            if (b.IsFading)
            {
                b.Alpha = MathF.Max(0f, b.Alpha - (dt * 2.1f));
                b.Scale = MathF.Max(0.25f, b.Scale - (dt * 1.5f));
                b.FallOffset += dt * 38f;
            }

            b.CurrentPosition = new Vector2(
                b.BasePosition.X + swayX + wobbleX,
                b.BasePosition.Y + bobY + entryOffsetY + hintBounceY + b.FallOffset);

            var interactive = !IsCompleting && !eliminated && !b.IsPopped && !b.IsFading && b.EntryProgress > 0.6f;
            var hitRadius = MathF.Max(b.RadiusX, b.RadiusY) + 6f;
            var hovered = interactive && Input.IsHoverCircle(b.CurrentPosition, hitRadius);
            var targetHover = hovered ? 1.10f : 1.0f;
            b.HoverScale += (targetHover - b.HoverScale) * MathF.Min(1f, dt * 14f);
            b.IsHovered = hovered;

            if (interactive && Input.ClickedInCircle(b.CurrentPosition, hitRadius))
                HandleBalloonClick(b);

            if (b.XpbdStartIdx >= 0 && !b.IsPopped)
            {
                var knot = b.CurrentPosition + new Vector2(0f, (b.RadiusY * b.Scale * b.HoverScale) + (6f * b.Scale));
                _stringSolver.SetParticlePosition(b.XpbdStartIdx, knot.X, knot.Y);
            }
        }

        var feat = Services.EffectiveFeatures;
        if (feat.XpbdPhysicsEnabled && feat.XpbdSubSteps > 0)
        {
            var breeze = new Vector2(28f + (MathF.Sin(Time * 2.1f) * 24f), 0f);
            _stringSolver.Step(dt, new Vector2(0f, 380f), breeze, damping: 1.9f, subSteps: feat.XpbdSubSteps);
        }
    }

    private void HandleBalloonClick(BalloonItem balloon)
    {
        Services.Sfx.Play(SfxId.Pop);

        if (balloon.Option.IsCorrect)
        {
            balloon.IsPopped = true;
            Particles.BurstCelebration(balloon.CurrentPosition, 38);
            Particles.BurstBubbles(balloon.CurrentPosition, balloon.Color, 14);

            var effect = new PoppedLetterEffect
            {
                Position = balloon.CurrentPosition,
                Letter = Text.FormatReading(balloon.Option.Text),
                Scale = 1f,
            };
            _poppedLetter = effect;

            Timeline.Tween(
                duration: 0.45f,
                onStep: v => effect.Scale = Easing.Lerp(0.95f, 1.55f, v),
                ease: Easing.OutBack);

            RecordCorrect(balloon.CurrentPosition);
            return;
        }

        // Wrong balloon: gentle wobble, shrink and fade out
        balloon.WobbleTimer = 0.45f;
        balloon.IsFading = true;
        Particles.BurstBubbles(balloon.CurrentPosition, balloon.Color.Lighten(0.25f), 8);
        RecordWrong(balloon.Option.Text, balloon.Option.Id);
    }

    protected override void OnRevealAnswer()
    {
        foreach (var b in _balloons)
        {
            if (b.Option.IsCorrect)
            {
                Particles.BurstSparkles(b.CurrentPosition, Theme.Yellow, count: 20, spread: 130f);
            }
            else if (!b.IsPopped)
            {
                b.IsFading = true;
            }
        }
    }

    protected override void OnDraw()
    {
        DrawSkyDecoration();
        DrawInstructionBar();
        DrawCueMedallion();

        foreach (var b in _balloons)
        {
            if (b.IsPopped || b.Alpha <= 0.02f) continue;
            DrawBalloon(b);
        }

        if (_poppedLetter is { } popped)
            DrawPoppedLetter(popped);
    }

    private void DrawSkyDecoration()
    {
        // Soft drifting beach clouds high in the sky
        var drift1 = ((Time * 14f) % 1460f) - 90f;
        var drift2 = (((Time * 9f) + 640f) % 1460f) - 90f;
        var drift3 = (((Time * 11f) + 1120f) % 1460f) - 90f;

        Shapes.DrawCloud(new Vector2(drift1, 212f), 1.05f, Color.White.WithAlpha(0.55f));
        Shapes.DrawCloud(new Vector2(drift2, 248f), 0.82f, Color.White.WithAlpha(0.45f));
        Shapes.DrawCloud(new Vector2(drift3, 198f), 0.92f, Color.White.WithAlpha(0.5f));
    }

    private void DrawCueMedallion()
    {
        var hasPicture = !string.IsNullOrWhiteSpace(Exercise.ImageKey);
        if (hasPicture)
        {
            // Floating picture + big speaker medallion at top-center (y ≈ 220)
            var card = new Rectangle(505f, 174f, 270f, 94f);
            Shapes.DrawCard(card, Theme.Panel.WithAlpha(0.96f), Theme.Yellow, 0.35f, 3f);

            var picCenter = new Vector2(568f, 221f);
            Raylib.DrawCircleV(picCenter, 39f, Theme.Background);
            Raylib.DrawCircleLinesV(picCenter, 39f, Theme.Yellow.Darken(0.12f));
            IconLibrary.Draw(Exercise.ImageKey, picCenter, 72f, Time);

            var speakerCenter = new Vector2(674f, 221f);
            var muted = !Services.Speech.Enabled;
            if (Widgets.SpeakerButton(speakerCenter, 32f, Services.Speech.IsSpeaking, Time, Theme.Primary, muted: muted))
            {
                if (muted) Services.ToggleNarration();
                ReplayAudio();
            }

            Text.DrawCentered("Ouvir", 738f, 221f, 20f, Theme.PrimaryDark, bold: true);
        }
        else
        {
            // Compact inviting audio button card when no picture clue (higher difficulties)
            var card = new Rectangle(535f, 178f, 210f, 76f);
            Shapes.DrawCard(card, Theme.Panel.WithAlpha(0.96f), Theme.Primary.WithAlpha(0.55f), 0.42f, 2.5f);

            var muted = !Services.Speech.Enabled;
            if (Widgets.SpeakerButton(new Vector2(584f, 216f), 28f, Services.Speech.IsSpeaking, Time, Theme.Primary, muted: muted))
            {
                if (muted) Services.ToggleNarration();
                ReplayAudio();
            }

            Text.DrawCentered("Ouvir som", 674f, 216f, 22f, Theme.PrimaryDark, bold: true);
        }
    }

    private void DrawBalloon(BalloonItem b)
    {
        var scale = b.Scale * b.HoverScale;
        var rx = b.RadiusX * scale;
        var ry = b.RadiusY * scale;
        var pos = b.CurrentPosition;
        var alpha = b.Alpha;
        var isHinted = (HintActive || RevealedAnswer) && b.Option.IsCorrect;

        // Swaying physical XPBD string below the balloon knot (4 sub-steps × 1 iter)
        DrawBalloonString(b, pos + new Vector2(0, ry + (6f * scale)), scale, alpha);

        // Pulsing golden halo for hint or reveal
        if (isHinted)
        {
            var pulse = Easing.SmoothPulse(Time, 5.2f);
            var haloScale = 1.15f + (pulse * 0.14f);
            Raylib.DrawEllipseV(pos, rx * haloScale, ry * haloScale, Theme.Yellow.WithAlpha(0.32f * alpha));
            Raylib.DrawEllipseV(pos, rx * (haloScale + 0.08f), ry * (haloScale + 0.08f), Theme.Yellow.WithAlpha(0.18f * alpha));

            for (var s = 0; s < 4; s++)
            {
                var ang = (Time * 1.9f) + (s * MathF.PI * 0.5f);
                var sp = pos + new Vector2(MathF.Cos(ang) * (rx + 18f), MathF.Sin(ang) * (ry + 14f));
                Shapes.DrawSparkle(sp, 11f + (pulse * 4f), Theme.Yellow.WithAlpha(alpha), Time * 70f);
            }
        }
        else if (b.IsHovered)
        {
            Raylib.DrawEllipseV(pos, rx * 1.09f, ry * 1.09f, Color.White.WithAlpha(0.55f * alpha));
        }

        // Balloon knot at bottom
        var knotTop = pos + new Vector2(0, ry - (2f * scale));
        var knotLeft = knotTop + new Vector2(-10f * scale, 12f * scale);
        var knotRight = knotTop + new Vector2(10f * scale, 12f * scale);
        DrawTriangleCcw(knotTop, knotLeft, knotRight, b.Color.Darken(0.18f).WithAlpha(alpha));

        // Soft drop shadow
        Raylib.DrawEllipseV(pos + new Vector2(4f, 8f), rx, ry, Theme.Shadow.WithAlpha(0.22f * alpha));

        // Main glossy balloon body
        Raylib.DrawEllipseV(pos, rx, ry, b.Color.WithAlpha(alpha));
        Raylib.DrawEllipseV(pos + new Vector2(-rx * 0.06f, -ry * 0.05f), rx * 0.88f, ry * 0.88f, b.Color.Lighten(0.10f).WithAlpha(0.55f * alpha));
        Raylib.DrawEllipseLinesV(pos, rx, ry, b.Color.Darken(0.22f).WithAlpha(alpha));

        // Glossy curved highlight on top-left
        Raylib.DrawEllipseV(
            pos + new Vector2(-rx * 0.34f, -ry * 0.34f),
            rx * 0.22f,
            ry * 0.30f,
            Color.White.WithAlpha(0.42f * alpha));
        Raylib.DrawCircleV(
            pos + new Vector2(-rx * 0.16f, -ry * 0.56f),
            rx * 0.08f,
            Color.White.WithAlpha(0.55f * alpha));

        // Crisp large reading letter (52 px bold, high contrast)
        var letter = Text.FormatReading(b.Option.Text);
        var fontSize = (letter.Length > 1 ? 42f : 54f) * scale;
        var isLightBalloon = ((0.299f * b.Color.R) + (0.587f * b.Color.G) + (0.114f * b.Color.B)) > 175f;
        var textColor = isLightBalloon ? Theme.Text.WithAlpha(alpha) : Color.White.WithAlpha(alpha);
        var textPos = pos + new Vector2(0, -3f * scale);

        if (!isLightBalloon)
            Text.DrawShadowed(letter, textPos, fontSize, textColor, bold: true, offset: 3f);
        else
            Text.DrawCentered(letter, textPos, fontSize, textColor, bold: true);
    }

    private void DrawBalloonString(BalloonItem b, Vector2 top, float scale, float alpha)
    {
        var stringCol = Theme.TextSoft.WithAlpha(0.75f * alpha);
        if (b.XpbdStartIdx >= 0 && b.XpbdStartIdx + StringNodesPerBalloon <= _stringSolver.ParticleCount)
        {
            var prev = top;
            for (var s = 1; s < StringNodesPerBalloon; s++)
            {
                var next = _stringSolver.GetPosition(b.XpbdStartIdx + s);
                Raylib.DrawLineEx(prev, next, 2.5f * scale, stringCol);
                prev = next;
            }

            return;
        }

        const int segments = 7;
        var segLen = 11.5f * scale;
        var pPrev = top;
        for (var i = 1; i <= segments; i++)
        {
            var wave = MathF.Sin((Time * 3.1f) + b.Phase + (i * 0.65f)) * (2.6f + (i * 1.1f)) * scale;
            var next = new Vector2(top.X + wave, top.Y + (i * segLen));
            Raylib.DrawLineEx(pPrev, next, 2.5f, stringCol);
            pPrev = next;
        }
    }

    private void DrawPoppedLetter(PoppedLetterEffect popped)
    {
        var glowRadius = 58f * popped.Scale;
        var pulse = Easing.SmoothPulse(popped.Elapsed, 9f);
        Shapes.DrawStar(popped.Position, glowRadius * (1f + (pulse * 0.1f)), Theme.Yellow.WithAlpha(0.85f), popped.Elapsed * 40f);
        Raylib.DrawCircleV(popped.Position, 44f * popped.Scale, Theme.Panel.WithAlpha(0.95f));
        Raylib.DrawCircleLinesV(popped.Position, 44f * popped.Scale, Theme.Yellow.Darken(0.15f));
        Text.DrawShadowed(popped.Letter, popped.Position, 58f * popped.Scale, Theme.Orange.Darken(0.1f), bold: true, offset: 3f);
    }

    private static void DrawTriangleCcw(Vector2 a, Vector2 b, Vector2 c, Color color)
    {
        var cross = ((b.X - a.X) * (c.Y - a.Y)) - ((b.Y - a.Y) * (c.X - a.X));
        if (cross > 0f)
            Raylib.DrawTriangle(a, c, b, color);
        else
            Raylib.DrawTriangle(a, b, c, color);
    }

    private sealed class BalloonItem
    {
        public required ExerciseOption Option { get; init; }
        public Vector2 BasePosition { get; init; }
        public Vector2 CurrentPosition { get; set; }
        public Color Color { get; init; }
        public float Phase { get; init; }
        public float RadiusX { get; init; }
        public float RadiusY { get; init; }
        public float EntryProgress { get; set; }
        public float Alpha { get; set; }
        public float Scale { get; set; }
        public float HoverScale { get; set; }
        public float WobbleTimer { get; set; }
        public float FallOffset { get; set; }
        public bool IsHovered { get; set; }
        public bool IsPopped { get; set; }
        public bool IsFading { get; set; }
        public int XpbdStartIdx { get; set; } = -1;
    }

    private sealed class PoppedLetterEffect
    {
        public Vector2 Position { get; init; }
        public required string Letter { get; init; }
        public float Scale { get; set; }
        public float Elapsed { get; set; }
    }
}
