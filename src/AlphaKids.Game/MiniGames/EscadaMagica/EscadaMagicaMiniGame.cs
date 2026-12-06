using System.Numerics;
using AlphaKids.Domain.Exercises;
using AlphaKids.Game.Animation;
using AlphaKids.Game.Art;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.MiniGames.EscadaMagica;

/// <summary>
/// Minigame 16: Escada Mágica (<see cref="ExerciseType.WordLadder"/>).
/// An enchanted golden wooden ladder transforms a starting word (e.g. PATO) into a target word (GATO)
/// by swapping exactly ONE glowing orthographic letter slot. Sharpens minimal-pair &amp; visual decoding!
/// </summary>
[MiniGame(ExerciseType.WordLadder)]
public sealed class EscadaMagicaMiniGame : MiniGameBase
{
    private static readonly Rectangle TargetMedallionRect = new(946f, 188f, 156f, 146f);
    private readonly List<Rectangle> _optionRects = [];
    private string _startWord = "";
    private string _targetWord = "";
    private int _diffIndex;
    private string _targetLetter = "";
    private bool _transformed;
    private float _ascendProgress;

    protected override void OnStart()
    {
        _optionRects.Clear();
        _transformed = false;
        _ascendProgress = 0f;

        _startWord = (Exercise.TargetSequence.Count > 0 ? Exercise.TargetSequence[0] : Exercise.PromptText ?? "PATO").ToUpperInvariant();
        _targetWord = (Exercise.TargetSequence.Count > 1 ? Exercise.TargetSequence[1] : Exercise.Question ?? Exercise.Focus).ToUpperInvariant();
        _diffIndex = Exercise.TargetSequence.Count > 2 && int.TryParse(Exercise.TargetSequence[2], out var idx)
            ? Math.Clamp(idx, 0, Math.Max(0, _targetWord.Length - 1))
            : 0;
        _targetLetter = Exercise.TargetSequence.Count > 3
            ? Exercise.TargetSequence[3].ToUpperInvariant()
            : (_diffIndex < _targetWord.Length ? _targetWord[_diffIndex].ToString() : "A");

        var optCount = Math.Max(1, Exercise.Options.Count);
        var tileW = optCount >= 5 ? 128f : 148f;
        var tileH = 112f;
        var gap = 24f;
        var totalW = (optCount * tileW) + ((optCount - 1) * gap);
        var startX = (VirtualScreen.Width - totalW) * 0.5f;

        for (var i = 0; i < optCount; i++)
            _optionRects.Add(new Rectangle(startX + (i * (tileW + gap)), 466f, tileW, tileH));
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

    protected override void SpeakInitial()
    {
        // Avoid repeating Instruction + PromptSpeech redundantly
        Services.Speech.Speak(Exercise.Instruction, interrupt: true);
    }

    protected override void OnRevealAnswer()
    {
        _transformed = true;
        _ascendProgress = 1f;
    }

    protected override void OnUpdate(float dt)
    {
        if (_transformed)
        {
            _ascendProgress = MathF.Min(1f, _ascendProgress + (dt * 2.8f));
            return;
        }

        if (IsCompleting) return;

        if (!string.IsNullOrWhiteSpace(Exercise.ImageKey) && Input.ClickedIn(TargetMedallionRect))
        {
            Services.Sfx.Play(SfxId.Click);
            MascotMood = MascotMood.Talking;
            Services.Speech.Speak(_targetWord.ToLowerInvariant(), interrupt: true);
            return;
        }

        for (var i = 0; i < Exercise.Options.Count && i < _optionRects.Count; i++)
        {
            var opt = Exercise.Options[i];
            if (EliminatedOptionIds.Contains(opt.Id)) continue;

            if (Input.ClickedIn(_optionRects[i]))
            {
                var cardId = $"ladder_{Exercise.Id}_{opt.Id}";
                if (opt.IsCorrect)
                {
                    _transformed = true;
                    CardDeckRenderer.TriggerPopBounce(cardId);
                    var sparkPos = new Vector2(640f, 226f);
                    Particles.BurstSparkles(sparkPos, Theme.Yellow, 26, 155f);
                    RecordCorrect(sparkPos, $"Mágica! {Text.FormatReading(_startWord)} virou {Text.FormatReading(_targetWord)}!");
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

        // Enchanted Ladder Frame centered cleanly (y = 174..444)
        var railLeftX = 368f;
        var railRightX = 912f;
        var wood = Theme.Hex(0x9C632B);
        var woodLight = Theme.Hex(0xC98D49);

        // Vertical golden-wood ladder rails
        VectorArt.Capsule(new Vector2(railLeftX, 184f), new Vector2(railLeftX, 434f), 9f, wood);
        VectorArt.Capsule(new Vector2(railLeftX - 2f, 184f), new Vector2(railLeftX - 2f, 434f), 3f, woodLight);
        VectorArt.Capsule(new Vector2(railRightX, 184f), new Vector2(railRightX, 434f), 9f, wood);
        VectorArt.Capsule(new Vector2(railRightX - 2f, 184f), new Vector2(railRightX - 2f, 434f), 3f, woodLight);

        // Decorative middle glowing transition rung + upward transformation arrow
        VectorArt.Capsule(new Vector2(railLeftX, 308f), new Vector2(railRightX, 308f), 6f, woodLight);
        var arrowPulse = MathF.Sin(Time * 4f) * 4f;
        VectorArt.Tri(
            new Vector2(640f, 286f + arrowPulse),
            new Vector2(624f, 312f + arrowPulse),
            new Vector2(656f, 312f + arrowPulse),
            _transformed ? Theme.Green : Theme.Yellow);

        // Target Illustrated Medallion mounted gracefully to the right of the top rung (clickable to hear word!)
        if (!string.IsNullOrWhiteSpace(Exercise.ImageKey))
        {
            var medHover = !IsCompleting && Input.IsHover(TargetMedallionRect);
            Shapes.DrawCard(TargetMedallionRect, medHover ? Theme.Hex(0xFFFBE6) : Theme.Panel.WithAlpha(0.96f), medHover ? Theme.Orange : Theme.Yellow, 0.25f, medHover ? 3.8f : 3f);
            CardDeckRenderer.DrawIllustratedMedallion(Exercise.ImageKey, new Vector2(1024f, 250f), 96f, Theme.Orange, Vector2.Zero, Time);
            Text.DrawCentered(
                _transformed ? Text.FormatReading(_targetWord) : "NOVA PALAVRA",
                1024f,
                316f,
                16f,
                _transformed ? Theme.Green.Darken(0.2f) : Theme.TextSoft,
                bold: true);
        }

        var rc = RadianceCascades2D.Active;
        rc?.BeginFrame();

        // Top Rung (Target Word with glowing missing letter at _diffIndex!)
        DrawWordRung(
            word: _targetWord,
            centerY: 230f,
            diffIndex: _diffIndex,
            isTopTarget: true,
            rc: rc);

        // Bottom Rung (Starting Word highlighting the letter being swapped!)
        DrawWordRung(
            word: _startWord,
            centerY: 382f,
            diffIndex: _diffIndex,
            isTopTarget: false,
            rc: rc);

        // Tactile 3D SDF Letter Options below the ladder (y = 466..578)
        for (var i = 0; i < Exercise.Options.Count && i < _optionRects.Count; i++)
        {
            var opt = Exercise.Options[i];
            var rect = _optionRects[i];
            var eliminated = EliminatedOptionIds.Contains(opt.Id);
            var hinted = HintActive && opt.IsCorrect;
            var hovered = !eliminated && !IsCompleting && Input.IsHover(rect);
            var accent = hinted ? Theme.Orange : Theme.Playful[i % Theme.Playful.Length];

            var (vis, _, _) = CardDeckRenderer.DrawCardSurface(new TactileCardSpec(
                CardId: $"ladder_{Exercise.Id}_{opt.Id}",
                Rect: rect,
                Fill: hinted ? Theme.Hex(0xFFF9D4) : Theme.Panel,
                Border: eliminated ? Theme.TextSoft : accent,
                Biome: Context.WorldTheme,
                IsHovered: hovered,
                IsPressed: hovered && Input.Down,
                IsSelected: _transformed && opt.IsCorrect,
                IsHinted: hinted,
                IsEliminated: eliminated,
                IsCollectibleFoil: hinted || (_transformed && opt.IsCorrect),
                Alpha: eliminated ? 0.28f : 1f,
                CornerRadiusPx: 18f,
                BorderWidth: hinted ? 4.4f : 3.2f,
                Time: Time));

            if (hinted)
                rc?.AddEmitter(new Vector2(vis.X + (vis.Width * 0.5f), vis.Y + (vis.Height * 0.5f)), 120f, Theme.Yellow, 0.85f);

            var letterColor = eliminated ? Theme.TextSoft.WithAlpha(0.42f) : accent.Darken(0.32f);
            Text.DrawInRect(Text.FormatReading(opt.Text), vis, 46f, letterColor, bold: true);
        }

        rc?.RenderAndComposite(Services.EffectiveFeatures.RadianceCascadesEnabled, ambientBoost: 0f, compositeAlpha: 0.38f);
    }

    private void DrawWordRung(string word, float centerY, int diffIndex, bool isTopTarget, RadianceCascades2D? rc)
    {
        var len = Math.Max(1, word.Length);
        var cellW = len >= 6 ? 68f : 82f;
        var cellH = 82f;
        var gap = 12f;
        var totalW = (len * cellW) + ((len - 1) * gap);
        var startX = 640f - (totalW * 0.5f);

        for (var i = 0; i < len; i++)
        {
            var rect = new Rectangle(startX + (i * (cellW + gap)), centerY - (cellH * 0.5f), cellW, cellH);
            var isChanged = i == diffIndex;

            if (isTopTarget && isChanged && !_transformed)
            {
                var pulse = 0.5f + (0.5f * MathF.Sin(Time * 5f));
                Raylib.DrawRectangleRounded(rect, 0.26f, 10, Theme.Yellow.WithAlpha(0.28f + (0.22f * pulse)));
                Raylib.DrawRectangleRoundedLinesEx(rect, 0.26f, 10, 4.2f, Theme.Yellow);
                Text.DrawCentered("?", rect.X + (rect.Width * 0.5f), rect.Y + (rect.Height * 0.5f), 44f, Theme.Orange.Darken(0.15f), bold: true);
                rc?.AddEmitter(new Vector2(rect.X + (rect.Width * 0.5f), rect.Y + (rect.Height * 0.5f)), 130f, Theme.Yellow, 0.95f);
            }
            else
            {
                var liftY = (isTopTarget && isChanged && _transformed) ? (1f - Easing.OutBack(_ascendProgress)) * 34f : 0f;
                var drawRect = new Rectangle(rect.X, rect.Y + liftY, rect.Width, rect.Height);
                var fill = isChanged
                    ? (isTopTarget ? Theme.Hex(0xE8FBE8) : Theme.Hex(0xFFEBD6))
                    : Theme.Panel;
                var border = isChanged
                    ? (isTopTarget ? Theme.Green : Theme.Orange)
                    : Theme.Primary.WithAlpha(0.55f);

                Shapes.DrawCard(drawRect, fill, border, 0.26f, isChanged ? 4f : 2.8f);
                var letter = word[i].ToString();
                var col = isChanged ? border.Darken(0.28f) : Theme.Text;
                Text.DrawInRect(Text.FormatReading(letter), drawRect, 42f, col, bold: true);

                if (isTopTarget && isChanged && _transformed)
                    rc?.AddEmitter(new Vector2(drawRect.X + (drawRect.Width * 0.5f), drawRect.Y + (drawRect.Height * 0.5f)), 140f, Theme.Green, 0.85f);
            }
        }
    }
}
