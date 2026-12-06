using System.Numerics;
using AlphaKids.Domain.Exercises;
using AlphaKids.Game.Animation;
using AlphaKids.Game.Art;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.MiniGames.PonteSilabas;

/// <summary>
/// Minigame 12: Ponte das Sílabas (<see cref="ExerciseType.SyllableCloze"/>).
/// A wooden rope bridge spans a shimmering tropical stream with one glowing missing syllable plank.
/// Children inspect the illustrated word medallion, hear the word, and snap the matching carved syllable
/// plank into place so a cheerful little tropical frog hops safely across the bridge!
/// </summary>
[MiniGame(ExerciseType.SyllableCloze)]
public sealed class PonteSilabasMiniGame : MiniGameBase
{
    private static readonly Rectangle WordCrestRect = new(486f, 174f, 308f, 108f);
    private readonly List<Rectangle> _plankSlotRects = [];
    private readonly List<Rectangle> _optionRects = [];
    private int _missingIndex;
    private string _missingSyllable = "";
    private bool _bridgeCompleted;
    private float _snapProgress;
    private float _frogCrossProgress;

    protected override void OnStart()
    {
        _plankSlotRects.Clear();
        _optionRects.Clear();
        _bridgeCompleted = false;
        _snapProgress = 0f;
        _frogCrossProgress = 0f;

        _missingSyllable = Exercise.TargetSequence.Count > 0 ? Exercise.TargetSequence[0] : "";
        _missingIndex = Exercise.TargetSequence.Count > 1 && int.TryParse(Exercise.TargetSequence[1], out var idx)
            ? Math.Clamp(idx, 0, Math.Max(0, Exercise.PromptSyllables.Count - 1))
            : Math.Max(0, Exercise.PromptSyllables.Count - 1);

        var sylCount = Math.Max(1, Exercise.PromptSyllables.Count);
        var slotW = sylCount >= 4 ? 142f : 168f;
        var slotH = 74f;
        var slotGap = 16f;
        var totalSlotsW = (sylCount * slotW) + ((sylCount - 1) * slotGap);
        var slotStartX = (VirtualScreen.Width - totalSlotsW) * 0.5f;
        const float bridgeY = 304f;

        for (var i = 0; i < sylCount; i++)
            _plankSlotRects.Add(new Rectangle(slotStartX + (i * (slotW + slotGap)), bridgeY, slotW, slotH));

        var optCount = Math.Max(1, Exercise.Options.Count);
        var optW = optCount >= 4 ? 202f : 234f;
        var optH = 112f;
        var optGap = 28f;
        var totalOptW = (optCount * optW) + ((optCount - 1) * optGap);
        var optStartX = (VirtualScreen.Width - totalOptW) * 0.5f;

        for (var i = 0; i < optCount; i++)
            _optionRects.Add(new Rectangle(optStartX + (i * (optW + optGap)), 452f, optW, optH));
    }

    protected override Vector2? GetHintTargetPosition()
    {
        for (var i = 0; i < Exercise.Options.Count && i < _optionRects.Count; i++)
        {
            if (Exercise.Options[i].IsCorrect)
            {
                var r = _optionRects[i];
                return new Vector2(r.X + (r.Width * 0.5f), r.Y + (r.Height * 0.5f));
            }
        }

        return null;
    }

    protected override void OnRevealAnswer()
    {
        _bridgeCompleted = true;
        _snapProgress = 1f;
    }

    protected override void OnUpdate(float dt)
    {
        if (_bridgeCompleted)
        {
            _snapProgress = MathF.Min(1f, _snapProgress + (dt * 3.8f));
            _frogCrossProgress = MathF.Min(1f, _frogCrossProgress + (dt * 1.15f));
            return;
        }

        if (IsCompleting) return;

        if (Input.ClickedIn(WordCrestRect))
        {
            ReplayAudio();
            return;
        }

        for (var i = 0; i < Exercise.Options.Count && i < _optionRects.Count; i++)
        {
            var opt = Exercise.Options[i];
            if (EliminatedOptionIds.Contains(opt.Id)) continue;

            if (Input.ClickedIn(_optionRects[i]))
            {
                var cardId = $"bridge_{Exercise.Id}_{opt.Id}";
                var center = new Vector2(_optionRects[i].X + (_optionRects[i].Width * 0.5f), _optionRects[i].Y + (_optionRects[i].Height * 0.5f));
                if (opt.IsCorrect)
                {
                    _bridgeCompleted = true;
                    CardDeckRenderer.TriggerPopBounce(cardId);
                    var gapCenter = _missingIndex < _plankSlotRects.Count
                        ? new Vector2(_plankSlotRects[_missingIndex].X + (_plankSlotRects[_missingIndex].Width * 0.5f), _plankSlotRects[_missingIndex].Y + 36f)
                        : center;
                    Particles.BurstSparkles(gapCenter, Theme.Yellow, 22, 145f);
                    RecordCorrect(gapCenter, $"A ponte ficou pronta! {Text.FormatReading(Exercise.Focus)}!");
                }
                else
                {
                    CardDeckRenderer.TriggerGentleWobble(cardId);
                    RecordWrong(opt.Text, opt.Id);
                }

                return;
            }
        }
    }

    protected override void OnDraw()
    {
        DrawInstructionBar();

        // Storybook illustrated word medallion crest above the bridge (clickable to hear word!)
        var crestHover = !IsCompleting && Input.IsHover(WordCrestRect);
        Shapes.DrawCard(WordCrestRect, crestHover ? Theme.Hex(0xFFFBE6) : Theme.Panel.WithAlpha(0.96f), crestHover ? Theme.Orange : Theme.Hex(0x2E8B57), 0.32f, crestHover ? 3.8f : 3f);
        CardDeckRenderer.DrawIllustratedMedallion(
            Exercise.ImageKey,
            new Vector2(552f, 228f),
            84f,
            Theme.Green,
            Vector2.Zero,
            Time);
        Text.DrawInRect(
            _bridgeCompleted ? Text.FormatReading(Exercise.Focus) : Text.FormatReading(Exercise.PromptText ?? Exercise.Focus),
            new Rectangle(602f, 186f, 180f, 84f),
            26f,
            Theme.Text,
            bold: true);

        // Shimmering tropical stream band behind bridge (y = 330..418)
        var streamRect = new Rectangle(84f, 336f, 1112f, 82f);
        Raylib.DrawRectangleRounded(streamRect, 0.35f, 10, Theme.Hex(0x3DB7D6).WithAlpha(0.84f));
        for (var w = 0; w < 9; w++)
        {
            var wx = 138f + (w * 116f) + (MathF.Sin((Time * 2.1f) + w) * 16f);
            var wy = 360f + ((w % 2) * 26f);
            VectorArt.Capsule(new Vector2(wx - 24f, wy), new Vector2(wx + 24f, wy), 2.5f, Color.White.WithAlpha(0.45f));
        }

        // Left & right grassy riverbanks + wooden rope-bridge posts
        Raylib.DrawEllipseV(new Vector2(148f, 370f), 116f, 44f, Theme.Hex(0x4FA84B));
        Raylib.DrawEllipseV(new Vector2(1132f, 370f), 116f, 44f, Theme.Hex(0x4FA84B));
        DrawBridgePost(new Vector2(214f, 274f));
        DrawBridgePost(new Vector2(1066f, 274f));

        // Catenary handrails framing cleanly above the wooden planks
        for (var s = 0; s < 16; s++)
        {
            var t0 = s / 16f;
            var t1 = (s + 1) / 16f;
            var p0 = new Vector2(214f + (852f * t0), 278f + (MathF.Sin(t0 * MathF.PI) * 14f));
            var p1 = new Vector2(214f + (852f * t1), 278f + (MathF.Sin(t1 * MathF.PI) * 14f));
            Raylib.DrawLineEx(p0, p1, 4.5f, Theme.Hex(0xC9985A));
        }

        var rc = RadianceCascades2D.Active;
        rc?.BeginFrame();
        rc?.AddEmitter(new Vector2(214f, 270f), 90f, Theme.Yellow, 0.55f);
        rc?.AddEmitter(new Vector2(1066f, 270f), 90f, Theme.Yellow, 0.55f);

        // Bridge syllable planks
        for (var i = 0; i < _plankSlotRects.Count && i < Exercise.PromptSyllables.Count; i++)
        {
            var slot = _plankSlotRects[i];
            var isMissing = i == _missingIndex;
            var sylCol = ShowSyllableColors ? (i % 2 == 0 ? Theme.SyllableA : Theme.SyllableB) : Theme.Hex(0x8E5629);

            if (isMissing && !_bridgeCompleted)
            {
                var pulse = 0.5f + (0.5f * MathF.Sin(Time * 4.5f));
                var glowFill = Theme.Yellow.WithAlpha(0.28f + (0.20f * pulse));
                Raylib.DrawRectangleRounded(slot, 0.24f, 10, glowFill);
                Raylib.DrawRectangleRoundedLinesEx(slot, 0.24f, 10, 4f, Theme.Yellow);
                Text.DrawCentered("?", slot.X + (slot.Width * 0.5f), slot.Y + (slot.Height * 0.5f), 42f, Theme.Orange.Darken(0.15f), bold: true);
                rc?.AddEmitter(new Vector2(slot.X + (slot.Width * 0.5f), slot.Y + (slot.Height * 0.5f)), 135f, Theme.Yellow, 0.95f);
            }
            else
            {
                var liftY = isMissing ? (1f - Easing.OutBack(_snapProgress)) * 46f : 0f;
                var drawSlot = new Rectangle(slot.X, slot.Y + liftY, slot.Width, slot.Height);
                var plankFill = isMissing ? Theme.Hex(0xFFF3C4) : Theme.Hex(0xF6DEAE);
                Shapes.DrawCard(drawSlot, plankFill, sylCol, 0.24f, 3.5f);
                // Wood grain accent pegs
                Raylib.DrawCircleV(new Vector2(drawSlot.X + 12f, drawSlot.Y + 12f), 3.2f, Theme.Hex(0xA16E39));
                Raylib.DrawCircleV(new Vector2(drawSlot.X + drawSlot.Width - 12f, drawSlot.Y + 12f), 3.2f, Theme.Hex(0xA16E39));
                Text.DrawInRect(Text.FormatReading(Exercise.PromptSyllables[i]), drawSlot, 32f, sylCol.Darken(0.32f), bold: true);
            }
        }

        // Cheerful little frog waiting on left bank (or hopping across when bridge completes!)
        var frogX = 148f + (Easing.InOutQuad(_frogCrossProgress) * 984f);
        var frogHop = _bridgeCompleted
            ? MathF.Abs(MathF.Sin(_frogCrossProgress * MathF.PI * 5f)) * 42f
            : MathF.Abs(MathF.Sin(Time * 2.5f)) * 6f;
        DrawTinyBridgeFrog(new Vector2(frogX, 340f - frogHop), Time);

        // Tactile 3D SDF Syllable Plank Options below the river (y = 452..564)
        for (var i = 0; i < Exercise.Options.Count && i < _optionRects.Count; i++)
        {
            var opt = Exercise.Options[i];
            var rect = _optionRects[i];
            var eliminated = EliminatedOptionIds.Contains(opt.Id);
            var hinted = HintActive && opt.IsCorrect;
            var hovered = !eliminated && !IsCompleting && Input.IsHover(rect);
            var pressed = hovered && Input.Down;
            var accent = hinted ? Theme.Orange : (i % 2 == 0 ? Theme.SyllableA : Theme.SyllableB);

            var (vis, _, _) = CardDeckRenderer.DrawCardSurface(new TactileCardSpec(
                CardId: $"bridge_{Exercise.Id}_{opt.Id}",
                Rect: rect,
                Fill: hinted ? Theme.Hex(0xFFF8D6) : Theme.Hex(0xFFF6E3),
                Border: eliminated ? Theme.TextSoft : accent,
                Biome: Context.WorldTheme,
                IsHovered: hovered,
                IsPressed: pressed,
                IsSelected: _bridgeCompleted && opt.IsCorrect,
                IsHinted: hinted,
                IsEliminated: eliminated,
                IsCollectibleFoil: hinted || (_bridgeCompleted && opt.IsCorrect),
                Alpha: eliminated ? 0.30f : 1f,
                CornerRadiusPx: 18f,
                BorderWidth: hinted ? 4.5f : 3.4f,
                Time: Time));

            if (hinted)
                rc?.AddEmitter(new Vector2(vis.X + (vis.Width * 0.5f), vis.Y + (vis.Height * 0.5f)), 125f, Theme.Yellow, 0.85f);

            var textCol = eliminated ? Theme.TextSoft.WithAlpha(0.45f) : accent.Darken(0.32f);
            Text.DrawInRect(Text.FormatReading(opt.Text), vis, 38f, textCol, bold: true);
        }

        rc?.RenderAndComposite(Services.EffectiveFeatures.RadianceCascadesEnabled, ambientBoost: 0f, compositeAlpha: 0.36f);
    }

    private static void DrawBridgePost(Vector2 topCenter)
    {
        var post = new Rectangle(topCenter.X - 10f, topCenter.Y, 20f, 88f);
        Raylib.DrawRectangleRounded(post, 0.3f, 6, Theme.Hex(0x7B4B22));
        Raylib.DrawCircleV(new Vector2(topCenter.X, topCenter.Y - 4f), 11f, Theme.Yellow);
        Raylib.DrawCircleV(new Vector2(topCenter.X, topCenter.Y - 4f), 7f, Color.White.WithAlpha(0.75f));
    }

    private static void DrawTinyBridgeFrog(Vector2 pos, float time)
    {
        var green = Theme.Hex(0x38B04B);
        var belly = Theme.Hex(0xA4E48E);
        VectorArt.SoftShadow(pos + new Vector2(0f, 16f), 22f, 6f);
        Raylib.DrawEllipseV(pos, 22f, 16f, green);
        Raylib.DrawEllipseV(pos + new Vector2(0f, 4f), 14f, 9f, belly);
        Raylib.DrawCircleV(pos + new Vector2(-8f, -12f), 7f, green);
        Raylib.DrawCircleV(pos + new Vector2(8f, -12f), 7f, green);
        Raylib.DrawCircleV(pos + new Vector2(-8f, -12f), 4.5f, Color.White);
        Raylib.DrawCircleV(pos + new Vector2(8f, -12f), 4.5f, Color.White);
        var blink = MathF.Sin(time * 1.9f) > 0.96f;
        if (!blink)
        {
            Raylib.DrawCircleV(pos + new Vector2(-7f, -12f), 2.3f, Theme.Text);
            Raylib.DrawCircleV(pos + new Vector2(9f, -12f), 2.3f, Theme.Text);
        }
    }
}
