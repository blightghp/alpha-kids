using System.Numerics;
using AlphaKids.Domain.Exercises;
using AlphaKids.Game.Animation;
using AlphaKids.Game.Art;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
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

    // Peças pintadas: margens 9-slice das caixas e medidas da locomotiva (virada para a direita)
    private static readonly NineSliceMargins TileMargins = new(24, 24, 24, 24);
    private static readonly NineSliceMargins GlowMargins = new(34, 34, 34, 34);
    private static readonly NineSliceMargins CorrectMargins = new(24, 40, 44, 30);
    private const float WheelFeetY = TrackY + 4f;
    private const float LocoArtHeight = 130f;
    private const float LocoArtScale = LocoArtHeight / 181f;

    // Rodas da locomotiva pintada (x espelhado, y a partir do topo, raio), em unidades lógicas da peça
    private static readonly Vector3[] LocoWheels =
    [
        new(60.5f, 150f, 27f), new(120.5f, 150f, 27f), new(167f, 165.5f, 13f), new(211f, 165.5f, 13f),
    ];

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

    private readonly SteamPuff[] _puffs = new SteamPuff[32];
    private int _nextPuff;
    private float _confettiTimer;

    private CrateItem? _draggedCrate;
    private Vector2 _dragStartMouse;
    private Vector2 _dragOffset;
    private float _dragDistance;

    protected override int StageArtNumber => 3;

    protected override void OnStart()
    {
        Array.Clear(_puffs);
        _nextPuff = 0;
        _confettiTimer = 0f;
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
                // Mesmo consumo do sorteio com ou sem arte: só muda quem desenha a fumaça
                var velocity = new Vector2(-28f - (_trainSpeed * 0.25f), -58f - ((float)Services.Random.NextDouble() * 28f));
                var life = _departing ? 0.95f : 0.8f;
                // No Conforto não sai fumaça (o sorteio acontece do mesmo jeito)
                if (HasPaintedSmoke && Motion > 0f)
                    SpawnPuff(stackPos, velocity, _departing ? 50f : 32f, life, _departing);
                else if (Motion > 0f)
                    Particles.Emit(stackPos, velocity, Color.White.WithAlpha(0.85f), size: _departing ? 18f : 13f, life: life, shape: ParticleShape.Circle, gravity: -22f);
            }
        }

        UpdatePuffs(dt);
        _confettiTimer = MathF.Max(0f, _confettiTimer - dt);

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
            var from = stackTop + new Vector2((i - 5) * 4f, 0);
            var velocity = new Vector2(-40f + (i * 12f), -110f - (i * 8f));
            if (HasPaintedSmoke)
                SpawnPuff(from, velocity, 46f, 1.0f, big: true);
            else
                Particles.Emit(from, velocity, Color.White, size: 20f, life: 1.0f, shape: ParticleShape.Circle, gravity: -20f);
        }

        _confettiTimer = 1.6f;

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
        DrawStationDecor();
        DrawInstructionBar();
        DrawSmokePuffs();
        DrawCelebration();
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

    private bool HasPaintedSmoke => (StageArt?.Prop("mg_03_vfx_smoke_puff_small") ?? default).IsAlive;

    private void SpawnPuff(Vector2 position, Vector2 velocity, float size, float life, bool big)
    {
        _puffs[_nextPuff] = new SteamPuff { Position = position, Velocity = velocity, Size = size, Life = life, Big = big };
        _nextPuff = (_nextPuff + 1) % _puffs.Length;
    }

    private void UpdatePuffs(float dt)
    {
        for (var i = 0; i < _puffs.Length; i++)
        {
            ref var puff = ref _puffs[i];
            if (puff.Life <= 0f) continue;

            puff.Age += dt;
            if (puff.Age >= puff.Life)
            {
                puff.Life = 0f;
                continue;
            }

            puff.Velocity = (puff.Velocity + new Vector2(0f, -22f * dt)) * (1f - (0.35f * dt));
            puff.Position += puff.Velocity * dt;
        }
    }

    private void DrawSmokePuffs()
    {
        if (StageArt is not { } art) return;

        var small = art.Prop("mg_03_vfx_smoke_puff_small");
        var big = art.Prop("mg_03_vfx_smoke_puff_big");
        for (var i = 0; i < _puffs.Length; i++)
        {
            var puff = _puffs[i];
            if (puff.Life <= 0f) continue;

            var k = puff.Age / puff.Life;
            var side = puff.Size * (0.6f + (0.8f * k));
            var box = new Rectangle(puff.Position.X - (side / 2f), puff.Position.Y - (side / 2f), side, side);
            MiniGameStageArt.DrawFit(puff.Big ? big : small, box, 0.95f * (1f - (k * k)));
        }
    }

    // Festa atrás do cartão com a palavra montada
    private void DrawCelebration()
    {
        if (_confettiTimer <= 0f || StageArt is not { } art) return;

        var k = 1f - (_confettiTimer / 1.6f);
        var burst = art.Prop("mg_03_vfx_confetti_burst");
        var scale = Easing.Lerp(0.6f, 1.2f, Easing.OutCubic(MathF.Min(1f, k * 2.2f)));
        var tint = Color.White.WithAlpha(1f - (k * k));
        burst.Draw(new Vector2(352f, 208f), scale, -12f, tint);
        burst.Draw(new Vector2(928f, 208f), scale, 12f, tint);
    }

    // Sinaleiro e sino nas pontas do trilho (o fundo pintado já traz bandeirinhas, lanternas e fogueira)
    private void DrawStationDecor()
    {
        if (StageArt is not { } art) return;

        MiniGameStageArt.DrawStanding(art.Prop("mg_03_prop_signal_post"), new Vector2(58f, 420f), 112f);
        var ring = MathF.Sin(Time * 16f) * 3f * Math.Clamp(_bellSwing, 0f, 1f) * Motion;
        MiniGameStageArt.DrawStanding(art.Prop("mg_03_prop_bell_post"), new Vector2(1222f + ring, 420f), 114f);

        if (art.HasBackdrop) return;

        MiniGameStageArt.DrawStanding(art.Prop("mg_03_scenery_bunting"), new Vector2(180f, 236f), 58f);
        MiniGameStageArt.DrawStanding(art.Prop("mg_03_scenery_bunting"), new Vector2(1100f, 236f), 58f, mirror: true);
        MiniGameStageArt.DrawStanding(art.Prop("mg_03_scenery_lanterns"), new Vector2(1205f, 290f), 120f);
        MiniGameStageArt.DrawStanding(art.Prop("mg_03_scenery_campfire"), new Vector2(1225f, 712f), 120f);
    }

    private void DrawRailwayScenery()
    {
        var track = StageArt?.Prop("mg_03_scenery_track") ?? default;
        if (track.IsAlive)
        {
            DrawPaintedTrack(track);
            return;
        }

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

    // Trilho pintado achatado para dar profundidade: o trilho de perto fica sob as rodas
    private void DrawPaintedTrack(ToonSprite track)
    {
        const float ScaleX = 0.62f;
        const float ScaleY = 0.38f;
        var top = TrackY + 2f - (80f * ScaleY);
        var size = track.LogicalSize;
        var pivot = track.Pivot;
        var step = (size.X - 10f) * ScaleX;

        Raylib.DrawRectangle(0, (int)TrackY + 6, VirtualScreen.Width, 16, Theme.Shadow);
        for (var x = 0f; x < VirtualScreen.Width; x += step)
            track.Draw(new Vector2(x + (pivot.X * ScaleX), top + (pivot.Y * ScaleY)), new Vector2(ScaleX, ScaleY), 0f, Color.White);
    }

    private void DrawTopPromptOrAssembledWord()
    {
        var picKey = Services.LexiconIcons.ResolveWordKey(Exercise.ImageKey, Exercise.Focus);
        var hasPicture = !string.IsNullOrWhiteSpace(picKey);

        if (_showAssembledWord)
        {
            var banner = new Rectangle(350f, 174f, 580f, 94f);
            LessonHudKit.DrawToonReadingCard(banner, highlighted: true);
            if (hasPicture)
                IconLibrary.Draw(picKey, new Vector2(414f, 221f), 74f, Time);

            var wordCenter = new Vector2(hasPicture ? 672f : 640f, 221f);
            Text.DrawSyllablesCentered(_targetSequence, wordCenter, 48f, ShowSyllableColors || RevealedAnswer, Theme.Text, bold: true);
            return;
        }

        if (hasPicture)
        {
            var card = new Rectangle(460f, 174f, 360f, 94f);
            LessonHudKit.DrawToonReadingCard(card, highlighted: HintActive);

            var picCenter = new Vector2(532f, 221f);
            Raylib.DrawCircleV(picCenter, 38f, Theme.Background);
            Raylib.DrawCircleLinesV(picCenter, 38f, Theme.Orange.WithAlpha(0.65f));
            IconLibrary.Draw(picKey, picCenter, 72f, Time);

            var muted = !Services.Speech.Enabled;
            if (Widgets.SpeakerButton(new Vector2(636f, 221f), 31f, Services.Speech.IsSpeaking, Time, Theme.Primary, muted: muted))
            {
                if (muted) Services.ToggleNarration();
                ReplayAudio();
            }

            Text.DrawCentered("Ouvir palavra", 738f, 221f, 21f, Theme.PrimaryDark.Darken(0.2f), bold: true);
        }
        else
        {
            var card = new Rectangle(510f, 178f, 260f, 78f);
            LessonHudKit.DrawToonReadingCard(card, highlighted: HintActive);

            var muted = !Services.Speech.Enabled;
            if (Widgets.SpeakerButton(new Vector2(558f, 217f), 28f, Services.Speech.IsSpeaking, Time, Theme.Primary, muted: muted))
            {
                if (muted) Services.ToggleNarration();
                ReplayAudio();
            }

            Text.DrawCentered("Ouvir palavra", 672f, 217f, 22f, Theme.PrimaryDark.Darken(0.2f), bold: true);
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

        var wagon = StageArt?.Prop("mg_03_prop_wagon") ?? default;
        if (wagon.IsAlive)
        {
            DrawPaintedWagon(wagon, slot, index, isCurrentActive, filledText);
            return;
        }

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
            DrawCrateVisual(crateRect, filledText, index, isHighlighted: false, isHovered: false, isDragged: false, alpha: 1f, useSlotParityColor: true);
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

    private void DrawPaintedWagon(ToonSprite wagon, Rectangle slot, int index, bool isCurrentActive, string? filledText)
    {
        var scale = (slot.Width + 12f) / 152f;
        var center = slot.X + (slot.Width / 2f);

        if (isCurrentActive)
        {
            var pulse = Easing.SmoothPulse(Time, 4.8f);
            var glow = new Rectangle(slot.X - 18f, slot.Y - 12f, slot.Width + 36f, slot.Height + 8f);
            if (!DrawTile("mg_03_tile_highlight", GlowMargins, glow, 0.8f + (pulse * 0.2f)))
                Raylib.DrawRectangleRounded(glow, 0.2f, 8, Theme.Yellow.WithAlpha(0.45f));
        }

        MiniGameStageArt.DrawStanding(wagon, new Vector2(center, WheelFeetY), 116f * scale);
        if (_departing)
        {
            DrawSpinningSpokes(new Vector2(center - (41f * scale), WheelFeetY - (20f * scale)), 17f * scale);
            DrawSpinningSpokes(new Vector2(center + (40f * scale), WheelFeetY - (20f * scale)), 17f * scale);
        }

        if (filledText is not null)
        {
            var crateRect = new Rectangle(slot.X - 2f, slot.Y - 5f, slot.Width + 4f, slot.Height - 2f);
            DrawCrateVisual(crateRect, filledText, index, isHighlighted: false, isHovered: false, isDragged: false, alpha: 1f, useSlotParityColor: true);
            return;
        }

        // Número do vagão no painel creme pintado
        var panel = new Vector2(center, WheelFeetY - (78.25f * scale));
        var numberColor = isCurrentActive ? Theme.Text : Theme.Text.WithAlpha(0.8f);
        Text.DrawCentered(SlotNumber(index), panel, 32f, numberColor, bold: true);

        if (!isCurrentActive) return;

        var arrowY = slot.Y - 14f + (MathF.Sin(Time * 6f) * 5f);
        DrawTriangleCcw(new Vector2(center - 14f, arrowY - 14f), new Vector2(center, arrowY + 4f), new Vector2(center + 14f, arrowY - 14f), ToonPalette.Ink);
        DrawTriangleCcw(new Vector2(center - 10f, arrowY - 11f), new Vector2(center, arrowY), new Vector2(center + 10f, arrowY - 11f), Theme.Orange);
    }

    private static readonly string[] SlotNumbers = ["1", "2", "3", "4", "5", "6", "7", "8", "9", "10"];

    private static string SlotNumber(int index) => index < SlotNumbers.Length ? SlotNumbers[index] : "?";

    // Raios girando por cima das rodas pintadas enquanto o trem parte
    private void DrawSpinningSpokes(Vector2 center, float radius)
    {
        for (var s = 0; s < 2; s++)
        {
            var a = _wheelAngle + (s * MathF.PI * 0.5f);
            var dir = new Vector2(MathF.Cos(a), MathF.Sin(a)) * radius;
            Raylib.DrawLineEx(center - dir, center + dir, 2f, Theme.Panel.WithAlpha(0.6f));
        }
    }

    private void DrawPaintedLocomotive(ToonSprite loco)
    {
        var left = GetPaintedLocomotiveLeft();
        var bounce = 1f + (MathF.Sin(Time * 16f) * 0.025f * Math.Clamp(_bellSwing, 0f, 1f) * Motion);
        var height = LocoArtHeight * bounce;
        MiniGameStageArt.DrawStanding(loco, new Vector2(left + (135f * LocoArtScale), WheelFeetY), height, mirror: true);

        if (!_departing) return;

        foreach (var wheel in LocoWheels)
        {
            var at = new Vector2(left + (wheel.X * LocoArtScale), WheelFeetY - ((181f - wheel.Y) * LocoArtScale));
            DrawSpinningSpokes(at, wheel.Z * 0.75f * LocoArtScale);
        }
    }

    private float GetPaintedLocomotiveLeft()
    {
        var lastSlot = GetShiftedWagonRect(_wagonSlots.Count - 1);
        return lastSlot.X + lastSlot.Width + 16f;
    }

    private void DrawLocomotive()
    {
        var art = StageArt?.Prop("mg_03_prop_locomotive") ?? default;
        if (art.IsAlive)
        {
            DrawPaintedLocomotive(art);
            return;
        }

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
        var swingX = MathF.Sin(Time * 16f) * 6f * Math.Clamp(_bellSwing, 0f, 1f) * Motion;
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
            ? MathF.Sin(c.WobbleTimer * 16f) * 10f * (c.WobbleTimer / 0.45f) * Motion
            : 0f;

        var pos = c.Position + new Vector2(wobbleX, 0f);
        var w = c.Size.X * c.Scale;
        var h = c.Size.Y * c.Scale;
        var rect = new Rectangle(pos.X - (w / 2f), pos.Y - (h / 2f), w, h);

        var isHinted = HintActive && !IsCompleting && !_departing && _nextSlot < _targetSequence.Count
            && FindHintCrateForSyllable(_targetSequence[_nextSlot]) == c;

        if (isDragged)
            Raylib.DrawRectangleRounded(new Rectangle(rect.X + 4f, rect.Y + 12f, rect.Width, rect.Height), 0.2f, 10, Theme.Shadow);

        DrawCrateVisual(rect, c.Option.Text, c.ColorIndex, isHighlighted: isHinted, isHovered: c.IsHovered || isDragged, isDragged: isDragged, alpha: c.Alpha, useSlotParityColor: false);
    }

    private void DrawCrateVisual(
        Rectangle rect,
        string rawSyllable,
        int colorIndex,
        bool isHighlighted,
        bool isHovered,
        bool isDragged,
        float alpha,
        bool useSlotParityColor)
    {
        if ((StageArt?.Prop("mg_03_tile_wood") ?? default).IsAlive)
        {
            DrawPaintedCrate(rect, rawSyllable, colorIndex, isHighlighted, isHovered, isDragged, alpha, useSlotParityColor);
            return;
        }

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

        DrawCrateSyllable(inner, rawSyllable, colorIndex, alpha, useSlotParityColor);
    }

    // Caixa pintada: a sílaba continua sobre uma etiqueta creme opaca
    private void DrawPaintedCrate(
        Rectangle rect,
        string rawSyllable,
        int colorIndex,
        bool isHighlighted,
        bool isHovered,
        bool isDragged,
        float alpha,
        bool inWagon)
    {
        if (isHighlighted)
        {
            var pulse = Easing.SmoothPulse(Time, 5.2f);
            var grow = 12f + (pulse * 4f);
            DrawTile("mg_03_tile_highlight", GlowMargins, new Rectangle(rect.X - grow, rect.Y - grow, rect.Width + (grow * 2f), rect.Height + (grow * 2f)), alpha);
        }

        Raylib.DrawRectangleRounded(new Rectangle(rect.X + 2f, rect.Y + 6f, rect.Width - 4f, rect.Height), 0.22f, 10, Theme.Shadow.WithAlpha(0.35f * alpha));

        var correct = inWagon && !RevealedAnswer;
        var insetRight = 13f;
        if (correct && DrawTile("mg_03_tile_correct", CorrectMargins, rect, alpha))
            insetRight = 22f;
        else
            DrawTile(isDragged ? "mg_03_tile_selected" : "mg_03_tile_wood", TileMargins, rect, alpha);

        if (isHovered && !isDragged)
            Raylib.DrawRectangleRoundedLinesEx(rect, 0.22f, 10, 3.5f, Color.White.WithAlpha(0.9f * alpha));

        var inner = new Rectangle(rect.X + 13f, rect.Y + 12f, rect.Width - 13f - insetRight, rect.Height - 25f);
        Raylib.DrawRectangleRounded(inner, 0.25f, 8, Theme.Panel.WithAlpha(0.97f * alpha));
        Raylib.DrawRectangleRoundedLinesEx(inner, 0.25f, 8, 2f, Theme.Wood.Darken(0.35f).WithAlpha(0.7f * alpha));

        DrawCrateSyllable(inner, rawSyllable, colorIndex, alpha, inWagon);
    }

    private void DrawCrateSyllable(Rectangle inner, string rawSyllable, int colorIndex, float alpha, bool useSlotParityColor)
    {
        var formatted = Text.FormatReading(rawSyllable);
        var fontSize = formatted.Length >= 4 ? 28f : formatted.Length == 3 ? 33f : 38f;

        Color textColor;
        if (ShowSyllableColors || (useSlotParityColor && RevealedAnswer))
            textColor = colorIndex % 2 == 0 ? Theme.SyllableA : Theme.SyllableB;
        else
            textColor = Theme.Text;

        Text.DrawInRect(formatted, inner, fontSize, textColor.WithAlpha(alpha), bold: true);
    }

    // Peça esticável em 9-slice; falso quando a peça não existe
    private bool DrawTile(string id, NineSliceMargins margins, Rectangle rect, float alpha)
    {
        var sprite = StageArt?.Prop(id) ?? default;
        if (sprite.Atlas is not { } atlas) return false;

        new NineSliceSprite(atlas, sprite.RegionIndex, margins).Draw(rect, Color.White.WithAlpha(alpha));
        return true;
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
        if ((StageArt?.Prop("mg_03_prop_locomotive") ?? default).IsAlive)
            return new Vector2(GetPaintedLocomotiveLeft() + (193.5f * LocoArtScale), WheelFeetY - LocoArtHeight);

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

    private struct SteamPuff
    {
        public Vector2 Position;
        public Vector2 Velocity;
        public float Age;
        public float Life;
        public float Size;
        public bool Big;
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
