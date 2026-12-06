using System.Numerics;
using AlphaKids.Domain.Exercises;
using AlphaKids.Game.Animation;
using AlphaKids.Game.Art;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.MiniGames.TremSilabas;

/// <summary>
/// Minigame 3: Trem das Sílabas (<see cref="ExerciseType.WordBuild"/>).
/// A joyful Brazilian Maria-fumaça steam train waits on the tracks with empty wooden wagons;
/// the child clicks or drags syllable crates into the wagons in order, then watches the train depart!
/// </summary>
[MiniGame(ExerciseType.WordBuild)]
public sealed class TremSilabasMiniGame : MiniGameBase
{
    private const float TrackY = 408f;

    private readonly List<string> _targetSequence = [];
    private readonly List<string?> _filledSlots = [];
    private readonly List<Rectangle> _wagonSlots = [];
    private readonly List<CrateItem> _crates = [];

    private float _wagonWidth = 132f;
    private float _wagonGap = 18f;
    private float _trainBaseStartX = 240f;
    private float _trainOffsetX;
    private float _trainSpeed;
    private float _wheelAngle;
    private float _steamTimer;
    private float _bellSwing;
    private int _nextSlot;
    private bool _departing;
    private bool _showAssembledWord;

    private CrateItem? _draggedCrate;
    private Vector2 _dragStartMouse;
    private Vector2 _dragOffset;
    private float _dragDistance;

    protected override void OnStart()
    {
        _targetSequence.Clear();
        _filledSlots.Clear();
        _wagonSlots.Clear();
        _crates.Clear();

        _trainOffsetX = 0f;
        _trainSpeed = 0f;
        _wheelAngle = 0f;
        _steamTimer = 0f;
        _bellSwing = 0f;
        _nextSlot = 0;
        _departing = false;
        _showAssembledWord = false;
        _draggedCrate = null;

        // Determine target syllable sequence with safe fallbacks
        if (Exercise.TargetSequence.Count > 0)
        {
            foreach (var s in Exercise.TargetSequence) _targetSequence.Add(s);
        }
        else if (Exercise.PromptSyllables.Count > 0)
        {
            foreach (var s in Exercise.PromptSyllables) _targetSequence.Add(s);
        }
        else
        {
            foreach (var opt in Exercise.CorrectOptions) _targetSequence.Add(opt.Text);
        }

        if (_targetSequence.Count == 0)
            _targetSequence.Add(Exercise.Focus);

        for (var i = 0; i < _targetSequence.Count; i++)
            _filledSlots.Add(null);

        // Compute wagon layout (left-to-right reading order, locomotive pulling on the right)
        var wagonCount = _targetSequence.Count;
        _wagonWidth = wagonCount >= 5 ? 114f : wagonCount == 4 ? 126f : 134f;
        _wagonGap = wagonCount >= 5 ? 14f : 18f;
        var locoWidth = 178f;
        var totalTrainWidth = (wagonCount * _wagonWidth) + (Math.Max(0, wagonCount - 1) * _wagonGap) + 22f + locoWidth;
        _trainBaseStartX = MathF.Max(140f, (VirtualScreen.Width - totalTrainWidth) / 2f);

        for (var i = 0; i < wagonCount; i++)
        {
            var x = _trainBaseStartX + (i * (_wagonWidth + _wagonGap));
            _wagonSlots.Add(new Rectangle(x, TrackY - 108f, _wagonWidth, 84f));
        }

        // Compute syllable crate tray layout below tracks (y ≈ 488..582, safely right of Lalá)
        var optionCount = Exercise.Options.Count;
        if (optionCount > 0)
        {
            var crateW = optionCount >= 6 ? 116f : 128f;
            var crateH = 92f;
            var gap = optionCount >= 6 ? 18f : 22f;
            var totalTrayW = (optionCount * crateW) + ((optionCount - 1) * gap);
            var startX = MathF.Max(186f, (VirtualScreen.Width - totalTrayW) / 2f);
            var trayY = 488f;

            for (var i = 0; i < optionCount; i++)
            {
                var opt = Exercise.Options[i];
                var home = new Vector2(startX + (i * (crateW + gap)) + (crateW / 2f), trayY + (crateH / 2f));
                var crate = new CrateItem
                {
                    Option = opt,
                    ColorIndex = i,
                    HomePosition = home,
                    Position = home + new Vector2(0, 60f),
                    Size = new Vector2(crateW, crateH),
                    Alpha = 1f,
                    Scale = 1f,
                    EntryProgress = 0f,
                };
                _crates.Add(crate);

                var captured = crate;
                Timeline.Tween(
                    duration: 0.45f,
                    onStep: v =>
                    {
                        captured.EntryProgress = v;
                        if (!captured.Placed && _draggedCrate != captured && !captured.Snapping)
                            captured.Position = new Vector2(captured.HomePosition.X, captured.HomePosition.Y + ((1f - v) * 60f));
                    },
                    ease: Easing.OutBack,
                    delaySeconds: i * 0.05f);
            }
        }
    }

    protected override void OnUpdate(float dt)
    {
        // Steam puffs from locomotive smokestack
        _steamTimer += dt;
        var steamInterval = _departing ? 0.075f : 0.42f;
        if (_steamTimer >= steamInterval)
        {
            _steamTimer = 0f;
            var stackPos = GetLocomotiveSmokestackTop();
            if (stackPos.X < VirtualScreen.Width + 140f)
            {
                Particles.Emit(
                    stackPos,
                    new Vector2(-28f - (_trainSpeed * 0.25f), -58f - ((float)Services.Random.NextDouble() * 28f)),
                    Color.White.WithAlpha(0.85f),
                    size: _departing ? 18f : 13f,
                    life: _departing ? 0.95f : 0.8f,
                    shape: ParticleShape.Circle,
                    gravity: -22f);
            }
        }

        if (_bellSwing > 0f)
            _bellSwing = MathF.Max(0f, _bellSwing - (dt * 2.2f));

        if (_departing)
        {
            _trainSpeed = MathF.Min(460f, _trainSpeed + (420f * dt));
            _trainOffsetX += _trainSpeed * dt;
            _wheelAngle += (_trainSpeed / 22f) * dt;
        }

        UpdateCrates(dt);
    }

    private void UpdateCrates(float dt)
    {
        // Handle active drag or click-release
        if (_draggedCrate is { } dragged)
        {
            if (Input.Down && !IsCompleting)
            {
                _dragDistance = MathF.Max(_dragDistance, Vector2.Distance(Input.Mouse, _dragStartMouse));
                if (_dragDistance > 10f)
                {
                    var desired = Input.Mouse + _dragOffset;
                    dragged.Position = Vector2.Lerp(dragged.Position, desired, MathF.Min(1f, dt * 28f));
                }
            }
            else
            {
                var wasClick = _dragDistance <= 14f;
                var droppedOverTrain = !wasClick && IsOverTrainDropZone(dragged.Position);
                _draggedCrate = null;

                if (!IsCompleting && (wasClick || droppedOverTrain))
                    TryPlaceCrate(dragged);
                else
                    ReturnCrateHome(dragged, wobble: false);
            }
        }

        // Update crate states, hover, wobble, and grab detection
        for (var i = 0; i < _crates.Count; i++)
        {
            var c = _crates[i];
            if (c.Placed) continue;

            if (c.IsFading)
            {
                c.Alpha = MathF.Max(0f, c.Alpha - (dt * 2.2f));
                c.Scale = MathF.Max(0.3f, c.Scale - (dt * 1.4f));
                continue;
            }

            if (c.WobbleTimer > 0f)
                c.WobbleTimer = MathF.Max(0f, c.WobbleTimer - dt);

            var isDragged = _draggedCrate == c;
            var eliminated = EliminatedOptionIds.Contains(c.Option.Id);
            var interactive = !IsCompleting && !_departing && !eliminated && !c.Snapping && _draggedCrate is null && c.EntryProgress > 0.65f;

            var rect = c.GetRect();
            var hovered = interactive && Input.IsHover(rect);
            c.IsHovered = hovered;

            var targetScale = isDragged ? 1.12f : hovered ? 1.07f : 1.0f;
            c.Scale += (targetScale - c.Scale) * MathF.Min(1f, dt * 15f);

            if (interactive && Input.ClickedIn(rect))
            {
                _draggedCrate = c;
                _dragStartMouse = Input.Mouse;
                _dragOffset = c.Position - Input.Mouse;
                _dragDistance = 0f;
                Services.Sfx.Play(SfxId.Click);

                var syllableSpeech = !string.IsNullOrWhiteSpace(c.Option.Speech)
                    ? c.Option.Speech
                    : c.Option.Text.ToLowerInvariant();
                Services.Speech.Speak(syllableSpeech, interrupt: true);
            }
        }
    }

    private bool IsOverTrainDropZone(Vector2 point)
    {
        if (_nextSlot >= _wagonSlots.Count) return false;

        // Generous zone covering the active wagon and the train row
        var active = GetShiftedWagonRect(_nextSlot);
        var activeExpanded = new Rectangle(active.X - 46f, active.Y - 46f, active.Width + 92f, active.Height + 92f);
        if (Raylib.CheckCollisionPointRec(point, activeExpanded))
            return true;

        var first = GetShiftedWagonRect(0);
        var last = GetShiftedWagonRect(_wagonSlots.Count - 1);
        var band = new Rectangle(first.X - 36f, first.Y - 36f, (last.X + last.Width) - first.X + 72f, first.Height + 76f);
        return Raylib.CheckCollisionPointRec(point, band);
    }

    private void TryPlaceCrate(CrateItem crate)
    {
        if (_nextSlot >= _targetSequence.Count) return;

        var expected = _targetSequence[_nextSlot];
        if (string.Equals(crate.Option.Text.Trim(), expected.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            var slotIndex = _nextSlot;
            var targetRect = GetShiftedWagonRect(slotIndex);
            var targetCenter = new Vector2(targetRect.X + (targetRect.Width / 2f), targetRect.Y + (targetRect.Height / 2f));
            var startPos = crate.Position;

            crate.Snapping = true;
            _nextSlot++;
            _bellSwing = 0.8f;
            Services.Sfx.Play(SfxId.Click);

            Timeline.Tween(
                duration: 0.22f,
                onStep: v =>
                {
                    crate.Position = Vector2.Lerp(startPos, targetCenter, v);
                    crate.Scale = Easing.Lerp(1.08f, 0.96f, v);
                },
                ease: Easing.OutBack,
                onComplete: () =>
                {
                    crate.Placed = true;
                    crate.Snapping = false;
                    _filledSlots[slotIndex] = crate.Option.Text;
                    Particles.BurstSparkles(targetCenter, Theme.Yellow, count: 14, spread: 95f);

                    if (_nextSlot >= _targetSequence.Count && !IsCompleting)
                        StartDeparture();
                });

            return;
        }

        // Wrong crate for current wagon: gentle bounce back + wobble.
        // IMPORTANT: never eliminate a crate that belongs to the word (IsCorrect == true)!
        var fadeId = crate.Option.IsCorrect ? null : crate.Option.Id;
        if (fadeId is not null)
            crate.IsFading = true;
        else
            ReturnCrateHome(crate, wobble: true);

        RecordWrong(crate.Option.Text, optionIdToFade: fadeId);
    }

    private void ReturnCrateHome(CrateItem crate, bool wobble)
    {
        var start = crate.Position;
        crate.Snapping = true;
        if (wobble) crate.WobbleTimer = 0.45f;

        Timeline.Tween(
            duration: 0.28f,
            onStep: v => crate.Position = Vector2.Lerp(start, crate.HomePosition, v),
            ease: Easing.OutBack,
            onComplete: () => crate.Snapping = false);
    }

    private void StartDeparture()
    {
        _departing = true;
        _showAssembledWord = true;
        _bellSwing = 1.6f;
        Services.Sfx.Play(SfxId.Whoosh);

        // Celebratory burst of steam from smokestack
        var stackTop = GetLocomotiveSmokestackTop();
        for (var i = 0; i < 10; i++)
        {
            Particles.Emit(
                stackTop + new Vector2((i - 5) * 4f, 0),
                new Vector2(-40f + (i * 12f), -110f - (i * 8f)),
                Color.White,
                size: 20f,
                life: 1.0f,
                shape: ParticleShape.Circle,
                gravity: -20f);
        }

        var trainCenter = new Vector2(VirtualScreen.Width * 0.5f, TrackY - 64f);
        RecordCorrect(trainCenter);
    }

    protected override Vector2? GetHintTargetPosition()
    {
        if (_nextSlot < _targetSequence.Count)
        {
            var crate = FindHintCrateForSyllable(_targetSequence[_nextSlot]);
            if (crate is not null)
                return crate.Position;
        }

        return null;
    }

    protected override void OnRevealAnswer()
    {
        _draggedCrate = null;
        _showAssembledWord = true;

        // Fill all remaining wagons in order with their matching syllables
        for (var k = 0; k < _targetSequence.Count; k++)
        {
            if (_filledSlots[k] is not null) continue;

            var syllable = _targetSequence[k];
            _filledSlots[k] = syllable;

            var match = FindHintCrateForSyllable(syllable);
            if (match is not null)
                match.Placed = true;

            var slotRect = GetShiftedWagonRect(k);
            Particles.BurstSparkles(
                new Vector2(slotRect.X + (slotRect.Width / 2f), slotRect.Y + (slotRect.Height / 2f)),
                Theme.Yellow,
                count: 14,
                spread: 100f);
        }

        _nextSlot = _targetSequence.Count;

        // Gently fade unused distractor crates
        foreach (var c in _crates)
        {
            if (!c.Placed)
                c.IsFading = true;
        }
    }

    protected override void OnDraw()
    {
        DrawRailwayScenery();
        DrawInstructionBar();
        DrawTopPromptOrAssembledWord();
        DrawTrain();

        // Hint arrow pointing from the next correct crate up to the active wagon
        if (HintActive && !IsCompleting && !_departing && _nextSlot < _targetSequence.Count)
            DrawHintArrow();

        // Draw non-dragged crates first, then dragged crate on top
        foreach (var c in _crates)
        {
            if (c.Placed || c.Alpha <= 0.02f || c == _draggedCrate) continue;
            DrawCrate(c, isDragged: false);
        }

        if (_draggedCrate is { } dragged && !dragged.Placed)
            DrawCrate(dragged, isDragged: true);
    }

    private void DrawRailwayScenery()
    {
        // Soft sunlit grassy embankment
        Raylib.DrawRectangle(0, (int)TrackY - 4, VirtualScreen.Width, 64, Theme.Green.Darken(0.18f).WithAlpha(0.32f));
        Raylib.DrawRectangle(0, (int)TrackY + 12, VirtualScreen.Width, 26, Theme.Sand.Darken(0.16f).WithAlpha(0.55f));

        // Wooden railway sleepers (dormentes)
        var sleeperCol = Theme.Wood.Darken(0.24f);
        for (var x = 10f; x < VirtualScreen.Width; x += 42f)
            Raylib.DrawRectangleRounded(new Rectangle(x, TrackY + 2f, 22f, 20f), 0.25f, 4, sleeperCol);

        // Twin shiny steel rails
        Raylib.DrawRectangle(0, (int)TrackY, VirtualScreen.Width, 6, Theme.Hex(0x636E72));
        Raylib.DrawRectangle(0, (int)TrackY, VirtualScreen.Width, 2, Theme.Hex(0xB2BEC3));
        Raylib.DrawRectangle(0, (int)TrackY + 13, VirtualScreen.Width, 6, Theme.Hex(0x636E72));
        Raylib.DrawRectangle(0, (int)TrackY + 13, VirtualScreen.Width, 2, Theme.Hex(0xB2BEC3));
    }

    private void DrawTopPromptOrAssembledWord()
    {
        var hasPicture = !string.IsNullOrWhiteSpace(Exercise.ImageKey);

        if (_showAssembledWord)
        {
            var banner = new Rectangle(350f, 174f, 580f, 94f);
            Shapes.DrawCard(banner, Theme.Panel, Theme.Yellow, 0.35f, 3.5f);
            if (hasPicture)
                IconLibrary.Draw(Exercise.ImageKey, new Vector2(414f, 221f), 74f, Time);

            var wordCenter = new Vector2(hasPicture ? 672f : 640f, 221f);
            Text.DrawSyllablesCentered(_targetSequence, wordCenter, 48f, ShowSyllableColors || RevealedAnswer, Theme.Text, bold: true);
            return;
        }

        if (hasPicture)
        {
            var card = new Rectangle(468f, 174f, 344f, 94f);
            Shapes.DrawCard(card, Theme.Panel.WithAlpha(0.96f), Theme.Primary.WithAlpha(0.5f), 0.35f, 2.5f);

            var picCenter = new Vector2(532f, 221f);
            Raylib.DrawCircleV(picCenter, 38f, Theme.Background);
            Raylib.DrawCircleLinesV(picCenter, 38f, Theme.Orange.WithAlpha(0.65f));
            IconLibrary.Draw(Exercise.ImageKey, picCenter, 72f, Time);

            var muted = !Services.Speech.Enabled;
            if (Widgets.SpeakerButton(new Vector2(636f, 221f), 31f, Services.Speech.IsSpeaking, Time, Theme.Primary, muted: muted))
            {
                if (muted) Services.ToggleNarration();
                ReplayAudio();
            }

            Text.DrawCentered("Ouvir palavra", 738f, 221f, 21f, Theme.PrimaryDark, bold: true);
        }
        else
        {
            var card = new Rectangle(510f, 178f, 260f, 78f);
            Shapes.DrawCard(card, Theme.Panel.WithAlpha(0.96f), Theme.Primary.WithAlpha(0.5f), 0.4f, 2.5f);

            var muted = !Services.Speech.Enabled;
            if (Widgets.SpeakerButton(new Vector2(558f, 217f), 28f, Services.Speech.IsSpeaking, Time, Theme.Primary, muted: muted))
            {
                if (muted) Services.ToggleNarration();
                ReplayAudio();
            }

            Text.DrawCentered("Ouvir palavra", 672f, 217f, 22f, Theme.PrimaryDark, bold: true);
        }
    }

    private void DrawTrain()
    {
        var wagonCount = _wagonSlots.Count;

        // Draw couplings connecting wagons and locomotive
        for (var i = 0; i < wagonCount; i++)
        {
            var wRect = GetShiftedWagonRect(i);
            var couplerY = TrackY - 26f;
            var rightEdge = wRect.X + wRect.Width;
            Raylib.DrawLineEx(new Vector2(rightEdge - 2f, couplerY), new Vector2(rightEdge + _wagonGap + 6f, couplerY), 7f, Theme.Hex(0x4A4E69));
        }

        // Draw flatcar wagons
        for (var i = 0; i < wagonCount; i++)
            DrawWagon(i);

        // Draw Maria-fumaça locomotive at the front (right side)
        DrawLocomotive();
    }

    private void DrawWagon(int index)
    {
        var slot = GetShiftedWagonRect(index);
        var isCurrentActive = !IsCompleting && !_departing && index == _nextSlot;
        var filledText = _filledSlots[index];

        // Open wooden flatcar bed under the cargo slot
        var bed = new Rectangle(slot.X - 6f, TrackY - 34f, slot.Width + 12f, 20f);
        Raylib.DrawRectangleRounded(bed, 0.3f, 8, Theme.Wood);
        Raylib.DrawRectangleRoundedLinesEx(bed, 0.3f, 8, 2.5f, Theme.Wood.Darken(0.3f));

        // Side wooden railing pegs
        Raylib.DrawRectangleRounded(new Rectangle(slot.X - 4f, TrackY - 58f, 8f, 28f), 0.3f, 4, Theme.Wood.Darken(0.15f));
        Raylib.DrawRectangleRounded(new Rectangle(slot.X + slot.Width - 4f, TrackY - 58f, 8f, 28f), 0.3f, 4, Theme.Wood.Darken(0.15f));

        // Twin spoked wheels riding on top of TrackY
        DrawSpokedWheel(new Vector2(slot.X + 26f, TrackY - 12f), 17f);
        DrawSpokedWheel(new Vector2(slot.X + slot.Width - 26f, TrackY - 12f), 17f);

        if (filledText is not null)
        {
            // Draw snapped syllable crate snugly inside the wagon
            var crateRect = new Rectangle(slot.X + 4f, slot.Y + 4f, slot.Width - 8f, slot.Height - 10f);
            DrawCrateVisual(crateRect, filledText, index, isHighlighted: false, isHovered: false, alpha: 1f, useSlotParityColor: true);
        }
        else
        {
            // Empty slot waiting for a syllable crate
            var pulse = Easing.SmoothPulse(Time, 4.8f);
            var fill = isCurrentActive
                ? Theme.Yellow.WithAlpha(0.18f + (pulse * 0.14f))
                : Theme.Panel.WithAlpha(0.55f);
            var border = isCurrentActive
                ? Theme.Orange
                : Theme.Wood.WithAlpha(0.55f);

            var slotBox = new Rectangle(slot.X + 4f, slot.Y + 6f, slot.Width - 8f, slot.Height - 12f);
            Raylib.DrawRectangleRounded(slotBox, 0.2f, 8, fill);
            Raylib.DrawRectangleRoundedLinesEx(slotBox, 0.2f, 8, isCurrentActive ? 3.5f : 2f, border);

            // Slot number badge (1, 2, 3...)
            var numCol = isCurrentActive ? Theme.Orange.Darken(0.15f) : Theme.TextSoft.WithAlpha(0.75f);
            Text.DrawCentered((index + 1).ToString(), new Vector2(slotBox.X + (slotBox.Width / 2f), slotBox.Y + (slotBox.Height / 2f)), 32f, numCol, bold: true);

            // Subtle bouncing chevron above the current active wagon
            if (isCurrentActive)
            {
                var arrowY = slotBox.Y - 16f + (MathF.Sin(Time * 6f) * 5f);
                var cx = slotBox.X + (slotBox.Width / 2f);
                DrawTriangleCcw(
                    new Vector2(cx - 12f, arrowY - 10f),
                    new Vector2(cx, arrowY + 4f),
                    new Vector2(cx + 12f, arrowY - 10f),
                    Theme.Orange);
            }
        }
    }

    private void DrawLocomotive()
    {
        var lastSlot = GetShiftedWagonRect(_wagonSlots.Count - 1);
        var x = lastSlot.X + lastSlot.Width + 22f;
        var baseY = TrackY - 22f;

        // Cab (left part of locomotive, cobalt blue with cozy golden window)
        var cab = new Rectangle(x, baseY - 106f, 68f, 92f);
        Raylib.DrawRectangleRounded(cab, 0.14f, 8, Theme.Primary);
        Raylib.DrawRectangleRoundedLinesEx(cab, 0.14f, 8, 3f, Theme.PrimaryDark);

        // Cab roof
        var roof = new Rectangle(x - 8f, baseY - 118f, 84f, 16f);
        Raylib.DrawRectangleRounded(roof, 0.4f, 8, Theme.Red);
        Raylib.DrawRectangleRoundedLinesEx(roof, 0.4f, 8, 2.5f, Theme.Red.Darken(0.25f));

        // Cab window
        var win = new Rectangle(x + 14f, baseY - 90f, 40f, 36f);
        Raylib.DrawRectangleRounded(win, 0.25f, 8, Theme.Yellow.Lighten(0.35f));
        Raylib.DrawRectangleRoundedLinesEx(win, 0.25f, 8, 2.5f, Theme.PrimaryDark);

        // Horizontal cylindrical boiler (vibrant festive red with golden bands)
        var boiler = new Rectangle(x + 62f, baseY - 72f, 94f, 58f);
        Raylib.DrawRectangleRounded(boiler, 0.28f, 10, Theme.Red);
        Raylib.DrawRectangleRounded(new Rectangle(x + 68f, baseY - 66f, 80f, 14f), 0.5f, 6, Color.White.WithAlpha(0.22f));
        Raylib.DrawRectangleRoundedLinesEx(boiler, 0.28f, 10, 3f, Theme.Red.Darken(0.28f));

        // Brass decorative boiler bands
        Raylib.DrawRectangle((int)(x + 88f), (int)(baseY - 71f), 6, 56, Theme.Yellow);
        Raylib.DrawRectangle((int)(x + 124f), (int)(baseY - 71f), 6, 56, Theme.Yellow);

        // Flared smokestack (chaminé)
        var stackBase = new Rectangle(x + 120f, baseY - 110f, 22f, 40f);
        Raylib.DrawRectangleRounded(stackBase, 0.15f, 6, Theme.Hex(0x3D405B));
        var stackRim = new Rectangle(x + 114f, baseY - 120f, 34f, 14f);
        Raylib.DrawRectangleRounded(stackRim, 0.4f, 6, Theme.Yellow);
        Raylib.DrawRectangleRoundedLinesEx(stackRim, 0.4f, 6, 2f, Theme.Orange.Darken(0.2f));

        // Bright brass bell on top of boiler
        var bellPivot = new Vector2(x + 92f, baseY - 84f);
        var swingX = MathF.Sin(Time * 22f) * 6f * Math.Clamp(_bellSwing, 0f, 1f);
        Raylib.DrawLineEx(new Vector2(x + 92f, baseY - 72f), bellPivot, 4f, Theme.Hex(0x4A4E69));
        Raylib.DrawCircleV(bellPivot + new Vector2(swingX, 2f), 11f, Theme.Yellow);
        Raylib.DrawCircleLinesV(bellPivot + new Vector2(swingX, 2f), 11f, Theme.Orange.Darken(0.2f));

        // Warm glowing headlight on nose
        var lampPos = new Vector2(x + 158f, baseY - 46f);
        Raylib.DrawCircleV(lampPos, 10f, Theme.Yellow);
        Raylib.DrawCircleLinesV(lampPos, 10f, Theme.Orange.Darken(0.2f));

        // Chassis frame
        var frame = new Rectangle(x - 4f, baseY - 16f, 166f, 16f);
        Raylib.DrawRectangleRounded(frame, 0.3f, 6, Theme.Hex(0x3D405B));

        // Front cowcatcher (limpa-trilhos)
        DrawTriangleCcw(
            new Vector2(x + 158f, baseY - 16f),
            new Vector2(x + 158f, TrackY + 2f),
            new Vector2(x + 184f, TrackY + 2f),
            Theme.Yellow.Darken(0.08f));

        // Locomotive wheels (large rear drive wheel + twin front wheels) + connecting piston rod
        var w1 = new Vector2(x + 34f, TrackY - 18f);
        var w2 = new Vector2(x + 92f, TrackY - 14f);
        var w3 = new Vector2(x + 138f, TrackY - 14f);
        DrawSpokedWheel(w1, 22f);
        DrawSpokedWheel(w2, 18f);
        DrawSpokedWheel(w3, 18f);

        var rodOffset = new Vector2(MathF.Cos(_wheelAngle) * 8f, MathF.Sin(_wheelAngle) * 8f);
        Raylib.DrawLineEx(w1 + rodOffset, w3 + rodOffset, 5f, Theme.Yellow);
    }

    private void DrawSpokedWheel(Vector2 center, float radius)
    {
        Raylib.DrawCircleV(center, radius, Theme.Hex(0x3D405B));
        Raylib.DrawCircleV(center, radius * 0.72f, Theme.Red.Darken(0.1f));

        for (var s = 0; s < 4; s++)
        {
            var a = _wheelAngle + (s * MathF.PI * 0.5f);
            var dir = new Vector2(MathF.Cos(a), MathF.Sin(a)) * (radius * 0.72f);
            Raylib.DrawLineEx(center - dir, center + dir, 2.5f, Theme.Yellow);
        }

        Raylib.DrawCircleV(center, radius * 0.25f, Theme.Yellow);
        Raylib.DrawCircleLinesV(center, radius, Theme.Hex(0x2B2D42));
    }

    private void DrawCrate(CrateItem c, bool isDragged)
    {
        var wobbleX = c.WobbleTimer > 0f
            ? MathF.Sin(c.WobbleTimer * 40f) * 10f * (c.WobbleTimer / 0.45f)
            : 0f;

        var pos = c.Position + new Vector2(wobbleX, 0f);
        var w = c.Size.X * c.Scale;
        var h = c.Size.Y * c.Scale;
        var rect = new Rectangle(pos.X - (w / 2f), pos.Y - (h / 2f), w, h);

        var isHinted = HintActive && !IsCompleting && !_departing && _nextSlot < _targetSequence.Count
            && FindHintCrateForSyllable(_targetSequence[_nextSlot]) == c;

        if (isDragged)
            Raylib.DrawRectangleRounded(new Rectangle(rect.X + 4f, rect.Y + 12f, rect.Width, rect.Height), 0.2f, 10, Theme.Shadow);

        DrawCrateVisual(rect, c.Option.Text, c.ColorIndex, isHighlighted: isHinted, isHovered: c.IsHovered || isDragged, alpha: c.Alpha, useSlotParityColor: false);
    }

    private void DrawCrateVisual(
        Rectangle rect,
        string rawSyllable,
        int colorIndex,
        bool isHighlighted,
        bool isHovered,
        float alpha,
        bool useSlotParityColor)
    {
        if (isHighlighted)
        {
            var pulse = Easing.SmoothPulse(Time, 5.2f);
            var halo = new Rectangle(rect.X - 8f - (pulse * 4f), rect.Y - 8f - (pulse * 4f), rect.Width + 16f + (pulse * 8f), rect.Height + 16f + (pulse * 8f));
            Raylib.DrawRectangleRounded(halo, 0.24f, 10, Theme.Yellow.WithAlpha(0.45f * alpha));
        }

        var woodBase = isHovered ? Theme.Wood.Lighten(0.12f) : Theme.Wood;
        var woodDark = Theme.Wood.Darken(0.28f);

        // Shadow & outer wooden crate frame
        Raylib.DrawRectangleRounded(new Rectangle(rect.X, rect.Y + 5f, rect.Width, rect.Height), 0.18f, 10, Theme.Shadow.WithAlpha(0.35f * alpha));
        Raylib.DrawRectangleRounded(rect, 0.18f, 10, woodBase.WithAlpha(alpha));
        Raylib.DrawRectangleRoundedLinesEx(rect, 0.18f, 10, isHighlighted ? 4f : 3f, (isHighlighted ? Theme.Yellow : woodDark).WithAlpha(alpha));

        // Inner cream plaque so dyslexia-friendly syllable text has maximum contrast
        var inner = new Rectangle(rect.X + 9f, rect.Y + 9f, rect.Width - 18f, rect.Height - 18f);
        Raylib.DrawRectangleRounded(inner, 0.16f, 8, Theme.Panel.WithAlpha(0.97f * alpha));
        Raylib.DrawRectangleRoundedLinesEx(inner, 0.16f, 8, 1.5f, woodDark.WithAlpha(0.35f * alpha));

        // Corner brass rivets
        var rivetCol = Theme.Yellow.Darken(0.15f).WithAlpha(alpha);
        Raylib.DrawCircleV(new Vector2(rect.X + 7f, rect.Y + 7f), 3f, rivetCol);
        Raylib.DrawCircleV(new Vector2(rect.X + rect.Width - 7f, rect.Y + 7f), 3f, rivetCol);
        Raylib.DrawCircleV(new Vector2(rect.X + 7f, rect.Y + rect.Height - 7f), 3f, rivetCol);
        Raylib.DrawCircleV(new Vector2(rect.X + rect.Width - 7f, rect.Y + rect.Height - 7f), 3f, rivetCol);

        var formatted = Text.FormatReading(rawSyllable);
        var fontSize = formatted.Length >= 4 ? 28f : formatted.Length == 3 ? 33f : 38f;

        Color textColor;
        if (ShowSyllableColors || (useSlotParityColor && RevealedAnswer))
            textColor = colorIndex % 2 == 0 ? Theme.SyllableA : Theme.SyllableB;
        else
            textColor = Theme.Text;

        Text.DrawInRect(formatted, inner, fontSize, textColor.WithAlpha(alpha), bold: true);
    }

    private void DrawHintArrow()
    {
        var crate = FindHintCrateForSyllable(_targetSequence[_nextSlot]);
        if (crate is null || crate == _draggedCrate) return;

        var start = crate.Position + new Vector2(0, -(crate.Size.Y * 0.5f) - 10f);
        var slot = GetShiftedWagonRect(_nextSlot);
        var end = new Vector2(slot.X + (slot.Width / 2f), slot.Y + slot.Height + 10f);

        var pulse = Easing.SmoothPulse(Time, 5.5f);
        var arrowCol = Theme.Lerp(Theme.Yellow, Theme.Orange, pulse);

        // Animated dotted guide arc from hinted crate to active wagon
        const int dots = 6;
        for (var i = 0; i < dots; i++)
        {
            var t = ((i + ((Time * 2.4f) % 1f)) / dots);
            var p = Vector2.Lerp(start, end, t);
            p.Y -= MathF.Sin(t * MathF.PI) * 18f;
            Raylib.DrawCircleV(p, 5.5f, arrowCol.WithAlpha(0.9f));
        }

        // Arrowhead pointing into the active wagon
        var dir = end - start;
        var len = dir.Length();
        if (len > 1f)
        {
            dir /= len;
            var perp = new Vector2(-dir.Y, dir.X);
            var tip = end;
            var left = end - (dir * 16f) + (perp * 11f);
            var right = end - (dir * 16f) - (perp * 11f);
            DrawTriangleCcw(tip, left, right, arrowCol);
        }
    }

    private CrateItem? FindHintCrateForSyllable(string syllable)
    {
        foreach (var c in _crates)
        {
            if (c.Placed || c.IsFading || EliminatedOptionIds.Contains(c.Option.Id)) continue;
            if (string.Equals(c.Option.Text.Trim(), syllable.Trim(), StringComparison.OrdinalIgnoreCase))
                return c;
        }

        return null;
    }

    private Rectangle GetShiftedWagonRect(int index)
    {
        var r = _wagonSlots[index];
        return new Rectangle(r.X + _trainOffsetX, r.Y, r.Width, r.Height);
    }

    private Vector2 GetLocomotiveSmokestackTop()
    {
        var lastSlot = GetShiftedWagonRect(_wagonSlots.Count - 1);
        var locoX = lastSlot.X + lastSlot.Width + 22f;
        return new Vector2(locoX + 131f, TrackY - 144f);
    }

    private static void DrawTriangleCcw(Vector2 a, Vector2 b, Vector2 c, Color color)
    {
        var cross = ((b.X - a.X) * (c.Y - a.Y)) - ((b.Y - a.Y) * (c.X - a.X));
        if (cross > 0f)
            Raylib.DrawTriangle(a, c, b, color);
        else
            Raylib.DrawTriangle(a, b, c, color);
    }

    private sealed class CrateItem
    {
        public required ExerciseOption Option { get; init; }
        public int ColorIndex { get; init; }
        public Vector2 HomePosition { get; init; }
        public Vector2 Position { get; set; }
        public Vector2 Size { get; init; }
        public float Alpha { get; set; }
        public float Scale { get; set; }
        public float EntryProgress { get; set; }
        public float WobbleTimer { get; set; }
        public bool IsHovered { get; set; }
        public bool Snapping { get; set; }
        public bool Placed { get; set; }
        public bool IsFading { get; set; }

        public Rectangle GetRect() =>
            new(Position.X - (Size.X / 2f), Position.Y - (Size.Y / 2f), Size.X, Size.Y);
    }
}
