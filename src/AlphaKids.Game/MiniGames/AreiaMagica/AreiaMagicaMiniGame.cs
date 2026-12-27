using System.Globalization;
using System.Numerics;
using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Simulation;
using AlphaKids.Game.Animation;
using AlphaKids.Game.Art;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.MiniGames.AreiaMagica;

/// <summary>
/// Minigame 9 — Areia Mágica (<see cref="ExerciseType.LetterTrace"/>).
/// Multisensory Orton-Gillingham letter tracing in warm golden Bahia beach sand:
/// see the letter, hear its keyword sound, and trace numbered strokes with drag or tap checkpoints.
/// With the illustrated art (<c>mg_09</c>) Lalá, the shells, the number tokens, the stick and the sand splashes
/// replace or join the vector drawings; every piece that is missing falls back to the vector drawing.
/// </summary>
[MiniGame(ExerciseType.LetterTrace)]
public sealed class AreiaMagicaMiniGame : MiniGameBase
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private static readonly Rectangle KeywordCardRect = new(134, 198, 184, 308);
    private static readonly Rectangle SandTrayRect = new(342, 186, 596, 404);
    private static readonly Rectangle LetterBounds = new(470, 212, 340, 352);
    private static readonly Rectangle ProgressCardRect = new(964, 198, 196, 152);
    private static readonly Rectangle ClearButtonRect = new(964, 374, 196, 68);

    private const float DragCaptureRadius = 46f;
    private const float StationaryCaptureRadius = 32f;
    private const float ClickCaptureRadius = 54f;

    // Arte nunca ampliada além de ~1,2x o tamanho lógico
    private const float ArtMaxScale = 1.2f;
    private const float OopsSeconds = 1.4f;
    private const float StrokeCheerSeconds = 0.9f;
    private const float SplashSeconds = 0.7f;
    private const float CelebrationSplashSeconds = 1.1f;

    private static readonly Color DeepBlue = new(16, 65, 129, 255);

    // Fichas pintadas para a ordem dos traços (só quando a letra tem até 3 traços)
    private static readonly string[] NumberTokenIds =
    [
        "mg_09_token_number_1",
        "mg_09_token_number_2",
        "mg_09_token_number_3",
    ];

    private static readonly string[] StrokeNumbers = ["1", "2", "3", "4", "5", "6", "7", "8", "9"];

    private static string StrokeLabel(int zeroBasedIndex) =>
        (uint)zeroBasedIndex < (uint)StrokeNumbers.Length ? StrokeNumbers[zeroBasedIndex] : "?";

    // Lalá na areia, abaixo dos controles e acima da faixa das legendas
    private static readonly Vector2 HostFeet = new(1212f, 628f);

    private readonly List<StrokeData> _strokes = [];
    private readonly List<Vector2> _activePointerTrail = [];
    private readonly List<SandGrain> _sandGrains = [];
    private readonly SpatialHashGrid2D _checkpointGrid = new(cellSize: 48f, maxItems: 128);

    private char _letter = 'A';
    private string _letterDisplay = "A";
    private string _keywordPhrase = "";
    // Trecho já percorrido, reaproveitado a cada quadro do traçado
    private readonly List<Vector2> _reached = [];
    private int _currentStrokeIndex;
    private int _nextCheckpoint;
    private float _guideT;
    private float _sparkleSoundCooldown;
    private float _hintPulseBoost;
    private float _celebrationShimmer;
    private bool _isDraggingStroke;
    private float _oopsTimer;
    private float _strokeCheerTimer;
    private float _splashTimer;
    private float _celebrationSplashTimer;
    private Vector2 _splashPos;

    protected override int StageArtNumber => 9;

    protected override void OnStart()
    {
        _strokes.Clear();
        _activePointerTrail.Clear();
        _sandGrains.Clear();

        _letter = LetterStrokes.NormalizeLetter(
            !string.IsNullOrWhiteSpace(Exercise.PromptText) ? Exercise.PromptText : Exercise.Focus);
        _letterDisplay = _letter.ToString();
        _keywordPhrase = BuildKeywordPhrase();
        _currentStrokeIndex = 0;
        _nextCheckpoint = 0;
        _guideT = 0f;
        _sparkleSoundCooldown = 0f;
        _hintPulseBoost = 0f;
        _celebrationShimmer = 0f;
        _isDraggingStroke = false;
        _oopsTimer = 0f;
        _strokeCheerTimer = 0f;
        _splashTimer = 0f;
        _celebrationSplashTimer = 0f;

        var rawStrokes = LetterStrokes.GetStrokes(_letter);
        for (var i = 0; i < rawStrokes.Count; i++)
        {
            var worldPoly = LetterStrokes.ToWorldPolyline(rawStrokes[i], LetterBounds);
            var checkpoints = LetterStrokes.SampleCheckpoints(rawStrokes[i], LetterBounds, stepPx: 40f);
            _strokes.Add(new StrokeData(worldPoly, checkpoints));
        }

        RebuildActiveStrokeSpatialHash();

        // Precompute gentle deterministic sand grain dots for tactile Bahia beach feel
        var grainRng = new Random(_letter * 97 + 13);
        for (var i = 0; i < 110; i++)
        {
            _sandGrains.Add(new SandGrain(
                new Vector2(
                    SandTrayRect.X + 18f + ((float)grainRng.NextDouble() * (SandTrayRect.Width - 36f)),
                    SandTrayRect.Y + 18f + ((float)grainRng.NextDouble() * (SandTrayRect.Height - 36f))),
                1.4f + ((float)grainRng.NextDouble() * 2.1f),
                grainRng.Next(2) == 0));
        }
    }

    protected override void OnUpdate(float dt)
    {
        if (_sparkleSoundCooldown > 0f)
            _sparkleSoundCooldown = MathF.Max(0f, _sparkleSoundCooldown - dt);

        if (_hintPulseBoost > 0f)
            _hintPulseBoost = MathF.Max(0f, _hintPulseBoost - (dt * 0.45f));

        _oopsTimer = MathF.Max(0f, _oopsTimer - dt);
        _strokeCheerTimer = MathF.Max(0f, _strokeCheerTimer - dt);
        _splashTimer = MathF.Max(0f, _splashTimer - dt);
        _celebrationSplashTimer = MathF.Max(0f, _celebrationSplashTimer - dt);

        // Advance the animated golden guide star smoothly along the active stroke
        var guideSpeed = (HintActive || _hintPulseBoost > 0f) ? 0.62f : 0.42f;
        _guideT = (_guideT + (dt * guideSpeed)) % 1.25f;

        if (IsCompleting)
        {
            _celebrationShimmer += dt;
            return;
        }

        if (_currentStrokeIndex >= _strokes.Count)
            return;

        var stroke = _strokes[_currentStrokeIndex];
        var checkpoints = stroke.Checkpoints;
        if (checkpoints.Count == 0)
            return;

        if (!Input.Down)
            _isDraggingStroke = false;

        // 1) Support click/tap checkpoint accessibility for children with fine-motor difficulty
        var nextCp = checkpoints[_nextCheckpoint];
        if (Input.ClickedInCircle(nextCp, ClickCaptureRadius))
        {
            _isDraggingStroke = true;
            AdvanceCheckpoint(stroke);
            return;
        }

        // 2) Support smooth drag tracing while pointer is held down inside the sand tray
        if (Input.Down && Input.IsHover(SandTrayRect))
        {
            var mouse = Input.Mouse;
            var isMoving = Input.MouseDelta.LengthSquared() > 0.25f;
            var activeRadius = isMoving ? DragCaptureRadius : StationaryCaptureRadius;

            if (_nextCheckpoint == 0 && Vector2.Distance(mouse, checkpoints[0]) <= DragCaptureRadius)
                _isDraggingStroke = true;

            if (_isDraggingStroke || (_nextCheckpoint > 0 && isMoving))
            {
                // O(1) pointer-free Spatial Hash lookup validating active checkpoint proximity (Pillar 4.2)
                Span<int> hits = stackalloc int[12];
                var hitCount = _checkpointGrid.QueryRadius(mouse.X, mouse.Y, activeRadius, hits);
                var hitNext = false;
                var hitNextPlusOne = false;
                for (var h = 0; h < hitCount; h++)
                {
                    if (hits[h] == _nextCheckpoint) hitNext = true;
                    else if (hits[h] == _nextCheckpoint + 1) hitNextPlusOne = true;
                }

                if (hitNext)
                {
                    _isDraggingStroke = true;
                    AdvanceCheckpoint(stroke);
                }
                else if (isMoving && hitNextPlusOne &&
                         _nextCheckpoint + 1 < checkpoints.Count &&
                         Vector2.Distance(mouse, checkpoints[_nextCheckpoint + 1]) <= DragCaptureRadius * 0.92f)
                {
                    _isDraggingStroke = true;
                    AdvanceCheckpoint(stroke);
                    if (!IsCompleting && _currentStrokeIndex < _strokes.Count && _nextCheckpoint < checkpoints.Count)
                        AdvanceCheckpoint(stroke);
                }

                // Append smooth carved pointer breadcrumb when tracing near active segment
                if (_isDraggingStroke && _nextCheckpoint > 0 && _currentStrokeIndex < _strokes.Count)
                {
                    var activeCps = _strokes[_currentStrokeIndex].Checkpoints;
                    var prevCp = activeCps[Math.Min(_nextCheckpoint - 1, activeCps.Count - 1)];
                    if (Vector2.Distance(mouse, prevCp) <= DragCaptureRadius * 1.45f)
                    {
                        if (_activePointerTrail.Count == 0 || Vector2.Distance(_activePointerTrail[^1], mouse) > 8f)
                            _activePointerTrail.Add(mouse);
                    }
                }
            }
        }
    }

    protected override void OnDraw()
    {
        DrawInstructionBar();
        DrawBeachProps();
        DrawKeywordCard();
        DrawBeachSandTray();
        DrawSandSplashes();
        DrawRightControls();
        DrawHost();
        DrawTracingStick();
    }

    protected override Vector2? GetHintTargetPosition()
    {
        if (_currentStrokeIndex < _strokes.Count)
        {
            var cps = _strokes[_currentStrokeIndex].Checkpoints;
            if (_nextCheckpoint < cps.Count)
                return cps[_nextCheckpoint];
        }

        return null;
    }

    private void RebuildActiveStrokeSpatialHash()
    {
        _checkpointGrid.Clear();
        if (_currentStrokeIndex >= _strokes.Count) return;
        var cps = _strokes[_currentStrokeIndex].Checkpoints;
        for (var i = 0; i < cps.Count; i++)
            _checkpointGrid.Insert(i, cps[i].X, cps[i].Y);
    }

    protected override void ActivateHint()
    {
        base.ActivateHint();
        _guideT = 0f;
        _hintPulseBoost = 1f;

        if (_currentStrokeIndex < _strokes.Count)
        {
            var cps = _strokes[_currentStrokeIndex].Checkpoints;
            if (_nextCheckpoint < cps.Count)
                Particles.BurstSparkles(cps[_nextCheckpoint], Theme.Yellow, 18, 95f);
        }
    }

    private void AdvanceCheckpoint(StrokeData stroke)
    {
        var cp = stroke.Checkpoints[_nextCheckpoint];
        _activePointerTrail.Add(cp);
        _nextCheckpoint++;

        Particles.BurstSparkles(cp, Theme.Yellow, 7, 75f);
        if (_sparkleSoundCooldown <= 0f)
        {
            Services.Sfx.Play(SfxId.Sparkle);
            _sparkleSoundCooldown = 0.13f;
        }

        if (_nextCheckpoint < stroke.Checkpoints.Count)
            return;

        // Completed current stroke!
        CompleteCurrentStroke(stroke);
    }

    private void CompleteCurrentStroke(StrokeData completed)
    {
        // Sparkle celebratory sweep along the finished stroke
        for (var i = 0; i < completed.Checkpoints.Count; i += 2)
            Particles.BurstSparkles(completed.Checkpoints[i], Theme.Yellow, 5, 65f);

        _splashPos = completed.Checkpoints[^1];
        _splashTimer = SplashSeconds;
        _strokeCheerTimer = StrokeCheerSeconds;

        _currentStrokeIndex++;
        _nextCheckpoint = 0;
        _activePointerTrail.Clear();
        _isDraggingStroke = false;
        _guideT = 0f;
        RebuildActiveStrokeSpatialHash();

        if (_currentStrokeIndex < _strokes.Count)
        {
            Services.Sfx.Play(SfxId.Sparkle);
            MascotMood = MascotMood.Happy;
            FeedbackBanner = $"Ótimo traço! Agora o traço {_currentStrokeIndex + 1}!";
            FeedbackColor = Theme.Green;
            Services.Speech.Speak(FeedbackBanner, interrupt: true);

            Timeline.After(1.0f, () =>
            {
                if (!IsCompleting && MascotMood == MascotMood.Happy)
                    MascotMood = MascotMood.Idle;
            });
            return;
        }

        // All strokes complete — golden beach celebration!
        _celebrationSplashTimer = CelebrationSplashSeconds;
        var sandCenter = new Vector2(SandTrayRect.X + (SandTrayRect.Width / 2f), SandTrayRect.Y + (SandTrayRect.Height / 2f));
        Particles.BurstSparkles(sandCenter, Theme.Yellow, 28, 195f);
        Particles.BurstBubbles(new Vector2(SandTrayRect.X + SandTrayRect.Width - 60f, SandTrayRect.Y + 40f), Theme.Sky.Lighten(0.35f), 16);

        var keyword = _keywordPhrase;
        var praise = $"{keyword}! Que letra linda!";
        RecordCorrect(sandCenter, praise);
    }

    private void RestartCurrentStroke()
    {
        if (IsCompleting || _currentStrokeIndex >= _strokes.Count)
            return;

        _nextCheckpoint = 0;
        _activePointerTrail.Clear();
        _isDraggingStroke = false;
        _guideT = 0f;
        _oopsTimer = OopsSeconds;
        Services.Sfx.Play(SfxId.Whoosh);
    }

    private void DrawKeywordCard()
    {
        LessonHudKit.DrawToonReadingCard(KeywordCardRect, highlighted: HintActive);

        var cx = KeywordCardRect.X + (KeywordCardRect.Width / 2f);

        // Big clear reading letter medallion at top of card
        var badgePos = new Vector2(cx, KeywordCardRect.Y + 42f);
        if (!DrawPiece(StageArt?.Prop("mg_09_tile_blank") ?? default, badgePos, 0.56f))
        {
            Raylib.DrawCircleV(badgePos, 30f, Theme.Primary.WithAlpha(0.14f));
            Raylib.DrawCircleLinesV(badgePos, 30f, Theme.Primary.WithAlpha(0.45f));
        }

        Text.DrawCentered(Text.FormatReading(_letterDisplay), badgePos, 40f, DeepBlue, bold: true);

        // Keyword illustration (e.g., abacaxi for A)
        var iconCenter = new Vector2(cx, KeywordCardRect.Y + 134f);
        if (!string.IsNullOrWhiteSpace(Exercise.ImageKey))
        {
            IconLibrary.Draw(Exercise.ImageKey, iconCenter, 108f, Time);
        }
        else
        {
            Raylib.DrawCircleV(iconCenter, 44f, Theme.Sand);
            Shapes.DrawStar(iconCenter, 28f, Theme.Yellow);
        }

        // Keyword text (e.g., "A de abacaxi")
        var phrase = _keywordPhrase;
        var labelY = KeywordCardRect.Y + 196f;
        Text.DrawWrapped(phrase, new Vector2(KeywordCardRect.X + 12f, labelY), KeywordCardRect.Width - 24f, 20f, Theme.Text, bold: true, lineSpacing: 1.2f, centerLines: true);

        // Generous speaker replay button at bottom of keyword card
        var speakerPos = new Vector2(cx, KeywordCardRect.Y + KeywordCardRect.Height - 36f);
        var muted = !Services.Speech.Enabled;
        if (Widgets.SpeakerButton(speakerPos, 26f, Services.Speech.IsSpeaking, Time, Theme.Primary, muted: muted))
        {
            if (muted) Services.ToggleNarration();
            ReplayAudio();
        }
    }

    private void DrawBeachSandTray()
    {
        // Wooden Bahia beach tray outer frame
        var frame = new Rectangle(SandTrayRect.X - 12f, SandTrayRect.Y - 10f, SandTrayRect.Width + 24f, SandTrayRect.Height + 20f);
        Raylib.DrawRectangleRounded(new Rectangle(frame.X, frame.Y + 7f, frame.Width, frame.Height), 0.12f, 14, Theme.Shadow);
        Raylib.DrawRectangleRounded(frame, 0.12f, 14, Theme.Wood.Lighten(0.14f));
        Raylib.DrawRectangleRoundedLinesEx(frame, 0.12f, 14, 3.5f, Theme.Wood.Darken(0.24f));

        // Warm golden sand bed
        var sandBase = Theme.Hex(0xF5D798);
        var sandWarm = Theme.Hex(0xFBE4B2);
        Raylib.DrawRectangleRounded(SandTrayRect, 0.10f, 14, sandBase);
        Raylib.DrawRectangleRounded(
            new Rectangle(SandTrayRect.X + 8f, SandTrayRect.Y + 8f, SandTrayRect.Width - 16f, SandTrayRect.Height - 16f),
            0.10f,
            14,
            sandWarm.WithAlpha(0.55f));

        // Subtle tactile sand grains
        foreach (var g in _sandGrains)
        {
            var col = g.IsLight ? Color.White.WithAlpha(0.32f) : Theme.Wood.WithAlpha(0.14f);
            Raylib.DrawCircleV(g.Position, g.Radius, col);
        }

        // Gentle lapping turquoise ocean foam along the top-right sand edge
        DrawOceanFoamCorner();

        // Decorative beach shells & starfish tucked cleanly in the outer tray corners
        var starfishPos = new Vector2(SandTrayRect.X + 46f, SandTrayRect.Y + 46f);
        var pinkShellPos = new Vector2(SandTrayRect.X + 48f, SandTrayRect.Y + SandTrayRect.Height - 44f);
        var creamShellPos = new Vector2(SandTrayRect.X + SandTrayRect.Width - 46f, SandTrayRect.Y + SandTrayRect.Height - 44f);
        var art = StageArt;
        if (!DrawPiece(art?.Prop("mg_09_prop_starfish") ?? default, starfishPos, 0.9f))
            DrawStarfish(starfishPos, 22f, Theme.Orange.Lighten(0.05f));
        if (!DrawPiece(art?.Prop("mg_09_prop_shell_pink") ?? default, pinkShellPos, 0.85f))
            DrawMiniShell(pinkShellPos, 19f, Theme.Pink.Lighten(0.25f));
        if (!DrawPiece(art?.Prop("mg_09_prop_shell_orange") ?? default, creamShellPos, 1.1f))
            DrawMiniShell(creamShellPos, 21f, Theme.Hex(0xFFF3DC));

        // Inner tray bevel
        Raylib.DrawRectangleRoundedLinesEx(SandTrayRect, 0.10f, 14, 3f, Theme.Sand.Darken(0.26f));

        // 1) Faint sunken guide groove for ALL strokes of the letter
        DrawFullLetterGuideGroove();

        // 2) Completed carved golden strokes
        for (var i = 0; i < Math.Min(_currentStrokeIndex, _strokes.Count); i++)
            DrawCarvedStroke(_strokes[i].Polyline, isCompletedLetter: IsCompleting);

        // 3) Active stroke guide, carved progress, numbered dots, checkpoint pearls, and moving guide star
        if (_currentStrokeIndex < _strokes.Count && !IsCompleting)
            DrawActiveStroke(_strokes[_currentStrokeIndex]);
    }

    private void DrawOceanFoamCorner()
    {
        VirtualScreen.BeginClip(SandTrayRect);
        var lap = MathF.Sin(Time * 2.1f) * 9f;
        var corner = new Vector2(SandTrayRect.X + SandTrayRect.Width + 14f, SandTrayRect.Y - 14f);

        // Frothy white foam rim
        Raylib.DrawCircleV(corner, 104f + lap, Color.White.WithAlpha(0.62f));
        // Turquoise shallow sea water
        Raylib.DrawCircleV(corner, 92f + lap, Theme.Sea.Lighten(0.18f).WithAlpha(0.75f));
        Raylib.DrawCircleV(corner, 68f + (lap * 0.7f), Theme.Sea.WithAlpha(0.85f));

        // Tiny foam bubbles along the wave edge
        for (var i = 0; i < 6; i++)
        {
            var angle = (95f + (i * 15f)) * (MathF.PI / 180f);
            var r = 97f + lap + (MathF.Sin((Time * 3.2f) + i) * 3f);
            var bp = corner + new Vector2(MathF.Cos(angle) * r, MathF.Sin(angle) * r);
            Raylib.DrawCircleV(bp, 5f + ((i % 2) * 2f), Color.White.WithAlpha(0.78f));
        }

        VirtualScreen.EndClip();
    }

    private void DrawFullLetterGuideGroove()
    {
        var grooveOuter = Theme.Hex(0xDFBA76);
        var grooveInner = Theme.Hex(0xCFA75E);

        foreach (var stroke in _strokes)
        {
            DrawSmoothPolyline(stroke.Polyline, 38f, grooveOuter);
            DrawSmoothPolyline(stroke.Polyline, 28f, grooveInner.WithAlpha(0.65f));
        }

        // Show muted numbered starting dots on upcoming strokes so child understands full stroke order
        for (var i = _currentStrokeIndex + 1; i < _strokes.Count; i++)
        {
            var start = GetUpcomingStrokeMarkerPos(i);
            if (DrawPiece(NumberToken(i), start, 0.44f, 0.92f))
                continue;

            Raylib.DrawCircleV(start, 15f, Theme.Panel.WithAlpha(0.72f));
            Raylib.DrawCircleLinesV(start, 15f, Theme.Wood.WithAlpha(0.55f));
            Text.DrawCentered(StrokeLabel(i), start, 17f, Theme.Wood.Darken(0.15f), bold: true);
        }
    }

    // Desloca levemente a medalha de um traço futuro quando ele parte exatamente do mesmo vértice do traço ativo (ex.: 'A')
    private Vector2 GetUpcomingStrokeMarkerPos(int strokeIndex)
    {
        var start = _strokes[strokeIndex].Checkpoints[0];
        if (_currentStrokeIndex >= 0 && _currentStrokeIndex < _strokes.Count)
        {
            var activeStart = _strokes[_currentStrokeIndex].Checkpoints[0];
            if (Vector2.DistanceSquared(start, activeStart) < 28f * 28f && _strokes[strokeIndex].Checkpoints.Count > 1)
            {
                var dir = Vector2.Normalize(_strokes[strokeIndex].Checkpoints[1] - start);
                if (float.IsFinite(dir.X) && float.IsFinite(dir.Y))
                    return start + (dir * 34f);
            }
        }

        return start;
    }

    private bool OverlapsUpcomingStrokeMarker(Vector2 pt)
    {
        for (var j = _currentStrokeIndex + 1; j < _strokes.Count; j++)
        {
            if (Vector2.DistanceSquared(pt, GetUpcomingStrokeMarkerPos(j)) < 24f * 24f)
                return true;
        }

        return false;
    }

    private void DrawCarvedStroke(IReadOnlyList<Vector2> polyline, bool isCompletedLetter)
    {
        var shimmer = isCompletedLetter ? 0.5f + (0.5f * MathF.Sin(_celebrationShimmer * 8f)) : 0f;
        var deepSand = Theme.Hex(0xC9892E);
        var goldenFill = Theme.Lerp(Theme.Hex(0xFFB830), Theme.Yellow, 0.45f + (0.45f * shimmer));
        var innerShine = Color.White.WithAlpha(0.55f + (0.35f * shimmer));

        DrawSmoothPolyline(polyline, 34f, deepSand);
        DrawSmoothPolyline(polyline, 24f, goldenFill);
        DrawSmoothPolyline(polyline, 9f, innerShine);
    }

    private void DrawActiveStroke(StrokeData stroke)
    {
        var cps = stroke.Checkpoints;

        // Dashed/glowing path hint along the active stroke
        for (var i = 1; i < stroke.Polyline.Count; i++)
        {
            Raylib.DrawLineEx(
                stroke.Polyline[i - 1],
                stroke.Polyline[i],
                6f,
                Theme.Yellow.WithAlpha(HintActive ? 0.65f : 0.35f));
        }

        // Carved golden trail up to the last reached checkpoint
        if (_nextCheckpoint > 1)
        {
            _reached.Clear();
            for (var i = 0; i < _nextCheckpoint; i++)
                _reached.Add(cps[i]);
            DrawCarvedStroke(_reached, isCompletedLetter: false);
        }
        else if (_nextCheckpoint == 1)
        {
            Raylib.DrawCircleV(cps[0], 17f, Theme.Hex(0xC9892E));
            Raylib.DrawCircleV(cps[0], 12f, Theme.Yellow);
        }

        // Live pointer trace bridge while actively dragging
        if (_isDraggingStroke && _activePointerTrail.Count > 1)
            DrawSmoothPolyline(_activePointerTrail, 14f, Theme.Yellow.WithAlpha(0.75f));

        // Checkpoint pearls along the active stroke
        var pulse = Easing.SmoothPulse(Time, (HintActive || _hintPulseBoost > 0f) ? 7.5f : 4.8f);
        for (var i = 0; i < cps.Count; i++)
        {
            var pt = cps[i];
            if (i < _nextCheckpoint)
            {
                // Already traced pearl
                Raylib.DrawCircleV(pt, 6f, Color.White.WithAlpha(0.72f));
            }
            else if (i == _nextCheckpoint)
            {
                // Next target checkpoint — extra forgiving, glowing & pulsing!
                var boosted = HintActive || _hintPulseBoost > 0f;
                var outerR = (boosted ? 27f : 22f) + (pulse * 6f);
                Raylib.DrawCircleV(pt, outerR + 5f, Theme.Yellow.WithAlpha(0.32f + (0.28f * pulse)));
                Raylib.DrawCircleV(pt, outerR, boosted ? Theme.Orange : Theme.Primary);
                Raylib.DrawCircleLinesV(pt, outerR, Color.White);

                if (i == 0)
                {
                    Text.DrawCentered(StrokeLabel(_currentStrokeIndex), pt, 24f, Color.White, bold: true);
                }
                else
                {
                    Shapes.DrawStar(pt, 10f + (pulse * 2.5f), Theme.Yellow, Time * 45f);
                }
            }
            else if (!OverlapsUpcomingStrokeMarker(pt))
            {
                // Upcoming pearl along path (omitida quando coincide com a medalha numérica de um traço futuro)
                Raylib.DrawCircleV(pt, 9f, Theme.Panel.WithAlpha(0.88f));
                Raylib.DrawCircleLinesV(pt, 9f, Theme.Orange.WithAlpha(0.70f));
            }
        }

        // Animated moving golden guide star showing exact stroke direction!
        var starT = Math.Clamp(_guideT, 0f, 1f);
        var starPos = LetterStrokes.SampleAt(stroke.Polyline, starT);
        var starVisible = _guideT <= 1.05f;
        if (starVisible)
        {
            var fade = _guideT > 0.92f ? Math.Clamp((1.05f - _guideT) / 0.13f, 0f, 1f) : 1f;
            var boostScale = (HintActive || _hintPulseBoost > 0f) ? 1.32f : 1f;
            var starRadius = 15f * boostScale;
            Raylib.DrawCircleV(starPos, (starRadius + 7f), Theme.Yellow.WithAlpha(0.34f * fade));
            Shapes.DrawStar(starPos, starRadius, Theme.Yellow.WithAlpha(fade), Time * 90f);
            Shapes.DrawSparkle(starPos, starRadius * 0.55f, Color.White.WithAlpha(0.9f * fade), -Time * 60f);
        }
    }

    private void DrawRightControls()
    {
        // Stroke progress badge card
        Shapes.DrawCard(ProgressCardRect, Theme.Panel, Theme.Primary.WithAlpha(0.38f), 0.18f, 3f, shadow: true);
        var cx = ProgressCardRect.X + (ProgressCardRect.Width / 2f);
        Text.DrawCentered("Traços", cx, ProgressCardRect.Y + 30f, 24f, Theme.PrimaryDark, bold: true);

        var count = Math.Max(1, _strokes.Count);
        var spacing = count == 1 ? 0f : MathF.Min(54f, 146f / (count - 1));
        var startX = cx - (((count - 1) * spacing) / 2f);
        var badgeY = ProgressCardRect.Y + 92f;

        for (var i = 0; i < count; i++)
        {
            var pos = new Vector2(startX + (i * spacing), badgeY);
            var done = i < _currentStrokeIndex || IsCompleting;
            var active = i == _currentStrokeIndex && !IsCompleting;

            if (done)
            {
                Raylib.DrawCircleV(pos, 22f, Theme.Green);
                Shapes.DrawCheck(pos, 22f, Color.White);
            }
            else if (active)
            {
                var p = Easing.SmoothPulse(Time, 5f);
                var token = NumberToken(i);
                if (token.LogicalSize.X > 0f)
                {
                    Raylib.DrawCircleV(pos, 27f + (p * 3f), Theme.Orange.WithAlpha(0.55f));
                    DrawPiece(token, pos, 0.6f);
                    continue;
                }

                Raylib.DrawCircleV(pos, 24f + (p * 3f), Theme.Orange.WithAlpha(0.35f));
                Raylib.DrawCircleV(pos, 22f, Theme.Orange);
                Text.DrawCentered(StrokeLabel(i), pos, 24f, Color.White, bold: true);
            }
            else if (DrawPiece(NumberToken(i), pos, 0.52f, 0.6f))
            {
                continue;
            }
            else
            {
                Raylib.DrawCircleV(pos, 20f, Theme.Gray.Lighten(0.35f));
                Raylib.DrawCircleLinesV(pos, 20f, Theme.Gray);
                Text.DrawCentered(StrokeLabel(i), pos, 22f, Theme.TextSoft, bold: true);
            }
        }

        // "Limpar" button to restart only the current stroke cleanly (PrimaryDark garante contraste >7:1 WCAG AAA)
        if (Widgets.Button(ClearButtonRect, "Limpar", Theme.PrimaryDark, fontSize: 24f, enabled: !IsCompleting))
            RestartCurrentStroke();

        // Friendly accessible tip for both dragging & tapping (on a calm cream pill for readability)
        var tipRect = new Rectangle(960f, 466f, 204f, 70f);
        Shapes.DrawCard(tipRect, Theme.Panel.WithAlpha(0.92f), Theme.Sky, 0.25f, 2f, shadow: false);
        Text.DrawWrapped(
            "Arraste ou toque nos pontinhos!",
            new Vector2(tipRect.X + 8f, tipRect.Y + 12f),
            tipRect.Width - 16f,
            18f,
            Theme.Text,
            bold: true,
            lineSpacing: 1.25f,
            centerLines: true);
    }

    // Ferramentas de praia na margem esquerda, acima do poleiro da Lalá guia
    private void DrawBeachProps()
    {
        if (StageArt is not { } art)
            return;

        MiniGameStageArt.DrawStanding(art.Prop("mg_09_prop_rake"), new Vector2(94f, 516f), 96f);
        MiniGameStageArt.DrawStanding(art.Prop("mg_09_prop_bucket_tools"), new Vector2(40f, 512f), 94f);
    }

    // Lalá desenha na areia; aponta na dica, pensa junto ao limpar o traço e festeja cada traço pronto
    private void DrawHost()
    {
        if (SuppressStaticLalaHost || StageArt is not { } art)
            return;

        if (IsCompleting && !RevealedAnswer)
        {
            var hop = MathF.Abs(MathF.Sin(Time * 5f)) * 6f * Motion;
            if (MiniGameStageArt.DrawStanding(art.Prop("mg_09_pose_lala_cheer"), HostFeet - new Vector2(0f, hop), 112f))
                return;
        }
        else if (_oopsTimer > 0f)
        {
            if (MiniGameStageArt.DrawStanding(art.Prop("mg_09_pose_lala_thinking"), HostFeet, 114f))
                return;
        }
        else if (_strokeCheerTimer > 0f)
        {
            if (MiniGameStageArt.DrawStanding(art.Prop("mg_09_pose_lala_cheer"), HostFeet, 114f))
                return;
        }
        else if (HintActive && MiniGameStageArt.DrawStanding(art.Prop("mg_09_pose_lala_point"), HostFeet, 114f, mirror: true))
        {
            return;
        }

        MiniGameStageArt.DrawStanding(art.Prop("mg_09_host_lala_drawing"), HostFeet, 118f, mirror: true);
    }

    // Graveto de desenhar: a ponta acompanha o dedo enquanto a criança arrasta
    private void DrawTracingStick()
    {
        if (!_isDraggingStroke || !Input.Down || IsCompleting || StageArt is not { } art)
            return;

        var stick = art.Prop("mg_09_prop_stick");
        var size = stick.LogicalSize * 0.6f;
        if (size.X > 0f)
            MiniGameStageArt.DrawFit(stick, new Rectangle(Input.Mouse.X - 2f, Input.Mouse.Y - size.Y + 2f, size.X, size.Y), 0.92f);
    }

    // Areia que espirra ao fechar um traço e brilhos quando a letra fica pronta (sem piscar)
    private void DrawSandSplashes()
    {
        var art = StageArt;
        if (art is null)
            return;

        if (_splashTimer > 0f)
        {
            var t = 1f - (_splashTimer / SplashSeconds);
            DrawPiece(art.Prop("mg_09_vfx_sand_splash_small"), _splashPos - new Vector2(0f, 14f), 0.6f + (0.4f * t), 1f - (t * t));
        }

        if (_celebrationSplashTimer > 0f)
        {
            var t = 1f - (_celebrationSplashTimer / CelebrationSplashSeconds);
            var alpha = MathF.Min(1f, _celebrationSplashTimer * 2f);
            DrawPiece(art.Prop("mg_09_vfx_sand_splash_big"), _splashPos - new Vector2(0f, 22f), 0.8f + (0.4f * t), 1f - t);
            DrawPiece(art.Prop("mg_09_vfx_sparkle_stars"), new Vector2(SandTrayRect.X + 110f, SandTrayRect.Y + 120f), 0.8f + (0.3f * t), alpha);
            DrawPiece(art.Prop("mg_09_vfx_sparkle_stars"), new Vector2(SandTrayRect.X + SandTrayRect.Width - 110f, SandTrayRect.Y + 230f), 0.7f + (0.3f * t), alpha);
        }
    }

    private ToonSprite NumberToken(int strokeIndex) =>
        _strokes.Count <= NumberTokenIds.Length ? StageArt?.Prop(NumberTokenIds[strokeIndex]) ?? default : default;

    // Peça centrada em "center" na escala dada (sem passar de 1,2x); falso quando a peça não existe
    private static bool DrawPiece(ToonSprite sprite, Vector2 center, float scale, float alpha = 1f)
    {
        var size = sprite.LogicalSize * MathF.Min(scale, ArtMaxScale);
        return MiniGameStageArt.DrawFit(
            sprite,
            new Rectangle(center.X - (size.X * 0.5f), center.Y - (size.Y * 0.5f), size.X, size.Y),
            alpha);
    }

    private string BuildKeywordPhrase()
    {
        if (!string.IsNullOrWhiteSpace(Exercise.PromptSpeech))
        {
            var s = Exercise.PromptSpeech.Trim();
            return char.ToUpper(s[0], PtBr) + s[1..];
        }

        return $"Letra {Text.FormatReading(_letterDisplay)}";
    }

    private static void DrawSmoothPolyline(IReadOnlyList<Vector2> pts, float thickness, Color color)
    {
        if (pts.Count == 0)
            return;

        var radius = thickness * 0.5f;
        Raylib.DrawCircleV(pts[0], radius, color);
        for (var i = 1; i < pts.Count; i++)
        {
            Raylib.DrawLineEx(pts[i - 1], pts[i], thickness, color);
            Raylib.DrawCircleV(pts[i], radius, color);
        }
    }

    private static void DrawStarfish(Vector2 center, float radius, Color color)
    {
        Shapes.DrawStar(center + new Vector2(0, 2f), radius, Theme.Shadow, 18f);
        Shapes.DrawStar(center, radius, color, 18f);
        Raylib.DrawCircleV(center, radius * 0.22f, color.Lighten(0.35f));
    }

    private static void DrawMiniShell(Vector2 center, float radius, Color color)
    {
        for (var k = -2; k <= 2; k++)
        {
            var a = (-MathF.PI / 2f) + (k * 0.42f);
            var p = center + new Vector2(MathF.Cos(a) * radius * 0.48f, MathF.Sin(a) * radius * 0.44f);
            Raylib.DrawCircleV(p, radius * 0.36f, color);
        }

        Raylib.DrawCircleV(center + new Vector2(0, radius * 0.28f), radius * 0.32f, color.Darken(0.12f));
    }

    private sealed record StrokeData(
        IReadOnlyList<Vector2> Polyline,
        IReadOnlyList<Vector2> Checkpoints);

    private readonly record struct SandGrain(Vector2 Position, float Radius, bool IsLight);
}
