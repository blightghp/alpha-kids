using System.Numerics;
using AlphaKids.Domain.Exercises;
using AlphaKids.Game.Art;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.MiniGames.TremFrases;

/// <summary>
/// Minigame 15: Trem das Frases (<see cref="ExerciseType.SentenceBuild"/>).
/// A joyful Brazilian Maria-Fumaça steam locomotive pulls numbered wooden flatcars; children tap
/// shuffled tactile 3D SDF word tiles in order to assemble a living Brazilian sentence!
/// Extra distractors fade on error while real future words remain playable (zero frustrating dead-ends).
/// </summary>
[MiniGame(ExerciseType.SentenceBuild)]
public sealed partial class TremFrasesMiniGame : MiniGameBase
{
    protected override int StageArtNumber => 14;

    private readonly List<Rectangle> _slotRects = [];
    private readonly List<Rectangle> _tileRects = [];
    private readonly HashSet<string> _placedTileIds = [];
    private readonly List<string> _placedWords = [];
    private float _trainChugOffset;
    private float _whistlePulse;

    protected override bool AutoSpeakPrompt => false;

    protected override void OnStart()
    {
        _slotRects.Clear();
        _tileRects.Clear();
        _placedTileIds.Clear();
        _placedWords.Clear();
        _trainChugOffset = 0f;
        _whistlePulse = 0f;

        var slotCount = Math.Max(1, Exercise.TargetSequence.Count);
        var availW = 874f;
        var gap = 12f;
        var slotW = Math.Clamp((availW - ((slotCount - 1) * gap)) / slotCount, 112f, 184f);
        var totalSlotsW = (slotCount * slotW) + ((slotCount - 1) * gap);
        var startX = 278f + MathF.Max(0f, (availW - totalSlotsW) * 0.25f);
        const float slotY = 266f;

        for (var i = 0; i < slotCount; i++)
            _slotRects.Add(new Rectangle(startX + (i * (slotW + gap)), slotY, slotW, 76f));

        // Arrange word tiles cleanly across 1 or 2 centered rows (y = 410..582)
        var optCount = Exercise.Options.Count;
        var perRow = optCount <= 4 ? optCount : (int)MathF.Ceiling(optCount / 2f);
        var rows = optCount <= 4 ? 1 : 2;
        var tileW = perRow >= 4 ? 210f : 238f;
        var tileH = rows == 1 ? 94f : 76f;
        var tileGapX = 22f;
        var tileGapY = 18f;
        var rowStartY = rows == 1 ? 454f : 416f;

        for (var i = 0; i < optCount; i++)
        {
            var row = i / perRow;
            var col = i % perRow;
            var itemsInRow = row == rows - 1 ? optCount - (row * perRow) : perRow;
            var rowW = (itemsInRow * tileW) + ((itemsInRow - 1) * tileGapX);
            var rx = (VirtualScreen.Width - rowW) * 0.5f;
            _tileRects.Add(new Rectangle(rx + (col * (tileW + tileGapX)), rowStartY + (row * (tileH + tileGapY)), tileW, tileH));
        }

        ResetArtState(slotCount, optCount);
    }

    protected override Vector2? GetHintTargetPosition()
    {
        var nextIdx = _placedWords.Count;
        if (nextIdx >= Exercise.TargetSequence.Count) return null;
        var expected = Exercise.TargetSequence[nextIdx];

        for (var i = 0; i < Exercise.Options.Count && i < _tileRects.Count; i++)
        {
            var opt = Exercise.Options[i];
            if (_placedTileIds.Contains(opt.Id) || EliminatedOptionIds.Contains(opt.Id)) continue;
            if (opt.Text.Equals(expected, StringComparison.OrdinalIgnoreCase))
            {
                var r = _tileRects[i];
                return new Vector2(r.X + (r.Width * 0.5f), r.Y + (r.Height * 0.5f));
            }
        }

        return null;
    }

    protected override void OnRevealAnswer()
    {
        _placedWords.Clear();
        _placedWords.AddRange(Exercise.TargetSequence);
        _placedTileIds.Clear();
        foreach (var opt in Exercise.Options.Where(o => o.IsCorrect))
            _placedTileIds.Add(opt.Id);
    }

    protected override void OnUpdate(float dt)
    {
        if (_whistlePulse > 0f)
            _whistlePulse = MathF.Max(0f, _whistlePulse - (dt * 2.5f));
        if (_oopsTimer > 0f)
            _oopsTimer = MathF.Max(0f, _oopsTimer - dt);
        if (_cheerTimer > 0f)
            _cheerTimer = MathF.Max(0f, _cheerTimer - dt);
        GlideWagons(dt);

        if (IsCompleting)
        {
            _trainChugOffset = MathF.Min(72f, _trainChugOffset + (dt * 54f));
            return;
        }

        var nextIdx = _placedWords.Count;
        if (nextIdx >= Exercise.TargetSequence.Count) return;
        var expected = Exercise.TargetSequence[nextIdx];

        for (var i = 0; i < Exercise.Options.Count && i < _tileRects.Count; i++)
        {
            var opt = Exercise.Options[i];
            if (_placedTileIds.Contains(opt.Id) || EliminatedOptionIds.Contains(opt.Id)) continue;

            if (Input.ClickedIn(_tileRects[i]))
            {
                var cardId = CardId("sent", opt.Id);
                if (opt.Text.Equals(expected, StringComparison.OrdinalIgnoreCase))
                {
                    _placedTileIds.Add(opt.Id);
                    _placedWords.Add(opt.Text);
                    _whistlePulse = 1f;
                    _cheerTimer = CheerSeconds;
                    _oopsTimer = 0f;
                    Services.Sfx.Play(SfxId.Pop);
                    CardDeckRenderer.TriggerPopBounce(cardId);

                    var slot = _slotRects[nextIdx];
                    var slotCenter = new Vector2(slot.X + (slot.Width * 0.5f), slot.Y + (slot.Height * 0.5f));
                    Particles.BurstSparkles(slotCenter, Theme.Yellow, 14, 95f);

                    if (_placedWords.Count >= Exercise.TargetSequence.Count)
                    {
                        var fullSentence = string.Join(" ", _placedWords);
                        RecordCorrect(slotCenter, $"Piuii! {Text.FormatReading(fullSentence)}");
                    }
                    else
                    {
                        Services.Speech.Speak(opt.Speech ?? opt.Text.ToLowerInvariant(), interrupt: true);
                        var rem = Exercise.TargetSequence.Count - _placedWords.Count;
                        FeedbackBanner = rem == 1
                            ? "Muito bem! Falta só 1 vagão!"
                            : $"Muito bem! Faltam {rem} vagões!";
                        FeedbackColor = Theme.Green;
                        MascotMood = MascotMood.Celebrating;
                    }
                }
                else
                {
                    CardDeckRenderer.TriggerGentleWobble(cardId);
                    _oopsTimer = OopsSeconds;
                    _cheerTimer = 0f;
                    // Only fade true distractor words; keep real future sentence words playable!
                    RecordWrong(opt.Text, optionIdToFade: opt.IsCorrect ? null : opt.Id);
                }

                return;
            }
        }
    }

    protected override void OnDraw()
    {
        DrawInstructionBar();

        var art = StageArt;
        if (art is not null)
        {
            DrawStationDecor(art);
            DrawCelebrationBehind(art);
        }

        // Warm illustrated context badge centered above the tracks (y = 172..246)
        if (!string.IsNullOrWhiteSpace(Exercise.ImageKey))
        {
            var badge = new Rectangle(586f, 172f, 108f, 80f);
            LessonHudKit.DrawToonReadingCard(badge, highlighted: HintActive);
            CardDeckRenderer.DrawIllustratedMedallion(Exercise.ImageKey, new Vector2(640f, 212f), 72f, Theme.Orange, Vector2.Zero, Time);
        }

        // Railway sleepers & steel rails (y = 350..378)
        if (!DrawArtTrack(art))
        {
            for (var tx = 96f; tx < 1188f; tx += 36f)
                Raylib.DrawRectangleRounded(new Rectangle(tx, 356f, 18f, 16f), 0.25f, 4, Theme.Hex(0x7E4F27));
            Raylib.DrawRectangle(84, 353, 1112, 6, Theme.Hex(0x6B7482));
            Raylib.DrawRectangle(84, 368, 1112, 6, Theme.Hex(0x6B7482));
        }

        // Maria-Fumaça Locomotive (left of the carriages)
        var chugX = -_trainChugOffset;
        var loco = art?.Prop("mg_14_prop_locomotive") ?? default;
        var wagon = art?.Prop("mg_14_prop_wagon") ?? default;
        var artTrain = art is not null && loco.IsAlive && wagon.IsAlive;
        if (artTrain)
        {
            LayoutWagons();
            DrawArtTrain(art!, loco, chugX);
            DrawArtSteam(art!, chugX);
        }
        else
        {
            DrawMariaFumaca(new Vector2(182f + chugX, 314f), Time, _whistlePulse);
        }

        var rc = RadianceCascades2D.Active;
        rc?.BeginFrame();
        rc?.AddEmitter(new Vector2(126f + chugX, 312f), 115f, Theme.Yellow, 0.72f);

        // Flatcar Word Slots
        for (var i = 0; i < _slotRects.Count; i++)
        {
            var rawSlot = _slotRects[i];
            var slot = new Rectangle(rawSlot.X + chugX, rawSlot.Y, rawSlot.Width, rawSlot.Height);
            var isFilled = i < _placedWords.Count;
            var isNext = i == _placedWords.Count && !IsCompleting;

            if (artTrain)
            {
                DrawWagonSlot(wagon, i, chugX, isFilled, isNext, rc);
                continue;
            }

            // Coupling bar to previous car
            Raylib.DrawLineEx(
                new Vector2(slot.X - 14f, slot.Y + slot.Height - 10f),
                new Vector2(slot.X + 4f, slot.Y + slot.Height - 10f),
                5f,
                Theme.Hex(0x4E5663));

            // Train wheels
            DrawTrainWheel(new Vector2(slot.X + 24f, slot.Y + slot.Height + 10f), Time, IsCompleting);
            DrawTrainWheel(new Vector2(slot.X + slot.Width - 24f, slot.Y + slot.Height + 10f), Time, IsCompleting);

            var fill = isFilled
                ? Theme.Hex(0xFFF6D6)
                : isNext
                    ? Theme.Hex(0xFFF3C4)
                    : Theme.Panel.WithAlpha(0.92f);
            var border = isFilled
                ? Theme.Green
                : isNext
                    ? Theme.Orange
                    : Theme.Hex(0x9E7B56);

            Shapes.DrawCard(slot, fill, border, 0.24f, isNext ? 4f : 3f);

            if (isNext)
                rc?.AddEmitter(new Vector2(slot.X + (slot.Width * 0.5f), slot.Y + (slot.Height * 0.5f)), 110f, Theme.Yellow, 0.78f);

            if (isFilled)
            {
                Text.DrawInRect(Text.FormatReading(_placedWords[i]), slot, 26f, Theme.Text, bold: true);
            }
            else
            {
                var numLabel = i < SlotNumbers.Length ? SlotNumbers[i] : "?";
                Text.DrawCentered(numLabel, slot.X + (slot.Width * 0.5f), slot.Y + (slot.Height * 0.5f), 28f, border, bold: true);
            }
        }

        // Shuffled 3D SDF Word Tiles below the tracks
        var expectedWord = _placedWords.Count < Exercise.TargetSequence.Count ? Exercise.TargetSequence[_placedWords.Count] : null;
        var tile = art?.Prop("mg_14_tile_word_wide") ?? default;
        for (var i = 0; i < Exercise.Options.Count && i < _tileRects.Count; i++)
        {
            var opt = Exercise.Options[i];
            if (_placedTileIds.Contains(opt.Id)) continue;

            var rect = _tileRects[i];
            var eliminated = EliminatedOptionIds.Contains(opt.Id);
            var hinted = HintActive && expectedWord is not null && opt.Text.Equals(expectedWord, StringComparison.OrdinalIgnoreCase);
            var hovered = !eliminated && !IsCompleting && Input.IsHover(rect);
            var accent = hinted ? Theme.Orange : Theme.Playful[i % Theme.Playful.Length];
            var painted = tile.IsAlive;

            var (vis, _, _) = CardDeckRenderer.DrawCardSurface(new TactileCardSpec(
                CardId: CardId("sent", opt.Id),
                Rect: rect,
                Fill: painted ? Theme.Hex(0xE9CFA3) : hinted ? Theme.Hex(0xFFF9D9) : Theme.Panel,
                Border: eliminated ? Theme.TextSoft : painted && !hinted ? Theme.Hex(0x8A5A32) : accent,
                Biome: Context.WorldTheme,
                IsHovered: hovered,
                IsPressed: hovered && Input.Down,
                IsSelected: false,
                IsHinted: hinted,
                IsEliminated: eliminated,
                IsCollectibleFoil: hinted,
                Alpha: eliminated ? 0.28f : 1f,
                CornerRadiusPx: 16f,
                BorderWidth: hinted ? 4.2f : 3.2f,
                Time: Time));

            if (hinted)
                rc?.AddEmitter(new Vector2(vis.X + (vis.Width * 0.5f), vis.Y + (vis.Height * 0.5f)), 120f, Theme.Yellow, 0.85f);

            var word = Text.FormatReading(opt.Text);
            if (painted)
                DrawArtTile(tile, i, word, vis, eliminated ? 0.28f : 1f, hinted);

            var col = eliminated ? Theme.TextSoft.WithAlpha(0.4f) : Theme.Text;
            Text.DrawInRect(word, vis, 27f, col, bold: true);
        }

        if (art is not null)
            DrawConductor(art);

        rc?.RenderAndComposite(Services.EffectiveFeatures.RadianceCascadesEnabled, ambientBoost: 0f, compositeAlpha: 0.34f);
    }

    private static void DrawMariaFumaca(Vector2 center, float time, float pulse)
    {
        var bob = MathF.Sin(time * 5.2f) * 1.5f;
        var c = center + new Vector2(0f, bob);

        // Joyful animated steam puffs rising from smokestack
        for (var p = 0; p < 3; p++)
        {
            var phase = ((time * 0.8f) + (p * 0.33f)) % 1f;
            var puffPos = c + new Vector2(-34f + (phase * 38f), -56f - (phase * 44f));
            var puffR = (9f + (phase * 14f)) * (1f + (pulse * 0.25f));
            Raylib.DrawCircleV(puffPos, puffR, Color.White.WithAlpha((1f - phase) * 0.72f));
        }

        // Smokestack + bright red boiler + sunny yellow cab
        Raylib.DrawRectangleRounded(new Rectangle(c.X - 44f, c.Y - 52f, 20f, 34f), 0.25f, 4, Theme.Hex(0x2F394A));
        Raylib.DrawRectangleRounded(new Rectangle(c.X - 54f, c.Y - 22f, 74f, 46f), 0.25f, 8, Theme.Hex(0xD94536));
        Raylib.DrawRectangleRounded(new Rectangle(c.X + 12f, c.Y - 46f, 56f, 70f), 0.18f, 6, Theme.Hex(0x2980B9));
        Raylib.DrawRectangleRounded(new Rectangle(c.X + 24f, c.Y - 34f, 32f, 26f), 0.2f, 6, Theme.Hex(0xFFF3B0));
        // Golden headlight + cowcatcher
        Raylib.DrawCircleV(new Vector2(c.X - 56f, c.Y - 2f), 9f, Theme.Yellow);
        VectorArt.Tri(c + new Vector2(-54f, 24f), c + new Vector2(-72f, 36f), c + new Vector2(-44f, 36f), Theme.Hex(0xF39C12));

        DrawTrainWheel(c + new Vector2(-34f, 34f), time, true);
        DrawTrainWheel(c + new Vector2(10f, 34f), time, true);
        DrawTrainWheel(c + new Vector2(48f, 34f), time, true);
    }

    private static void DrawTrainWheel(Vector2 pos, float time, bool spinning)
    {
        Raylib.DrawCircleV(pos, 15f, Theme.Hex(0x2E3542));
        Raylib.DrawCircleV(pos, 9f, Theme.Hex(0xE8B44C));
        var a = spinning ? time * 5.5f : 0.4f;
        Raylib.DrawLineEx(pos, pos + new Vector2(MathF.Cos(a) * 11f, MathF.Sin(a) * 11f), 2.5f, Theme.Hex(0x523919));
    }
}
