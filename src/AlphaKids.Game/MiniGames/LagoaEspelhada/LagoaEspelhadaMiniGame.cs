using System.Numerics;
using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Progress;
using AlphaKids.Game.Animation;
using AlphaKids.Game.Art;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
using Raylib_cs;

namespace AlphaKids.Game.MiniGames.LagoaEspelhada;

/// <summary>
/// Minigame 6 — Lagoa Espelhada (<see cref="ExerciseType.MirrorLetters"/>).
/// Sunlit coastal lagoon with pearly seashells &amp; river stones specifically targeting dyslexia mirror-letter
/// discrimination (B/D/P/Q, N/U, M/W). Multi-select: finishes when every correct shell has been found.
/// With the illustrated art (<c>mg_06</c>) the letters sit on blank blocks over lily pads; every piece that is
/// missing falls back to the vector drawing.
/// </summary>
[MiniGame(ExerciseType.MirrorLetters)]
public sealed class LagoaEspelhadaMiniGame : MiniGameBase
{
    private static readonly Rectangle LagoonBounds = new(156, 178, 1068, 424);
    private static readonly Rectangle TargetCardRect = new(174, 200, 212, 294);
    private static readonly Rectangle GridArea = new(414, 190, 788, 400);

    // Arte ilustrada: nunca ampliada além de 1,2x o tamanho lógico (o realce de toque pode passar um pouco)
    private const float ArtMaxScale = 1.2f;
    private const float OopsSeconds = 1.6f;
    private const float RippleSeconds = 0.6f;
    private const float SparkleSeconds = 0.9f;
    private const float SplashSeconds = 0.7f;

    // Texto sobre o creme das artes (contraste de pelo menos 7:1)
    private static readonly Color DeepBlue = new(16, 65, 129, 255);
    private static readonly Color DeepGreen = new(20, 83, 45, 255);

    private static readonly Vector2 HostFeet = new(77f, 346f);

    private readonly List<ShellCell> _cells = [];
    private readonly HashSet<string> _foundIds = [];
    private readonly HashSet<string> _revealedIds = [];

    private string _targetLetter = "B";
    private int _totalCorrect;
    private float _targetPulse;
    private float _oopsTimer;

    private const string IllustratedInstruction = "Encontre todas as plaquinhas com a letra:";

    protected override int StageArtNumber => 6;

    private bool UsesPaintedPlaques => StageArt?.Prop("mg_06_tile_lilypad").IsAlive == true;

    protected override void SpeakInitial()
    {
        if (UsesPaintedPlaques)
        {
            var cue = !string.IsNullOrWhiteSpace(Exercise.PromptSpeech)
                ? $"{IllustratedInstruction} {Exercise.PromptSpeech}"
                : IllustratedInstruction;
            Services.Speech.Speak(cue, interrupt: true);
            return;
        }

        base.SpeakInitial();
    }

    // Placar remontado só quando muda (o desenho passa por aqui a cada quadro)
    private string _counter = "";
    private int _counterFound = -1;

    private string CounterText()
    {
        if (_counterFound != _foundIds.Count)
        {
            _counterFound = _foundIds.Count;
            _counter = $"Encontradas: {_foundIds.Count} / {_totalCorrect}";
        }

        return _counter;
    }

    protected override void OnStart()
    {
        _cells.Clear();
        _foundIds.Clear();
        _counterFound = -1;
        _revealedIds.Clear();
        _targetPulse = 0f;
        _oopsTimer = 0f;

        _targetLetter = !string.IsNullOrWhiteSpace(Exercise.PromptText)
            ? Exercise.PromptText.Trim()
            : Exercise.Focus;

        var count = Exercise.Options.Count;
        _totalCorrect = Exercise.Options.Count(o => o.IsCorrect);

        if (count == 0)
            return;

        var cols = count <= 6 ? Math.Min(count, 3) : 4;
        var rows = (int)Math.Ceiling(count / (float)cols);

        const float gapX = 16f;
        var gapY = rows >= 4 ? 10f : 16f;
        var cellW = MathF.Min(182f, (GridArea.Width - (gapX * (cols - 1))) / cols);
        var cellH = MathF.Min(164f, (GridArea.Height - (gapY * (rows - 1))) / rows);

        var totalW = (cols * cellW) + (gapX * (cols - 1));
        var totalH = (rows * cellH) + (gapY * (rows - 1));
        var startX = GridArea.X + ((GridArea.Width - totalW) / 2f);
        var startY = GridArea.Y + ((GridArea.Height - totalH) / 2f);

        for (var i = 0; i < count; i++)
        {
            var col = i % cols;
            var row = i / cols;
            var rect = new Rectangle(
                startX + (col * (cellW + gapX)),
                startY + (row * (cellH + gapY)),
                cellW,
                cellH);

            var cell = new ShellCell
            {
                Option = Exercise.Options[i],
                Rect = rect,
                BobPhase = (i * 0.85f) + (row * 0.5f),
                IsStone = (i + row) % 5 == 3,
                Scale = 0f,
                FadeAlpha = 1f,
                FoundProgress = 0f,
                ShakeTimer = 0f,
                HoverT = 0f,
            };

            _cells.Add(cell);

            var captured = cell;
            Timeline.Tween(
                duration: 0.38f,
                onStep: v => captured.Scale = v,
                ease: Easing.OutBack,
                delaySeconds: 0.04f * i);
        }
    }

    protected override void OnUpdate(float dt)
    {
        if (_targetPulse > 0f)
            _targetPulse = MathF.Max(0f, _targetPulse - (dt * 2.5f));
        if (_oopsTimer > 0f)
            _oopsTimer = MathF.Max(0f, _oopsTimer - dt);

        for (var i = 0; i < _cells.Count; i++)
        {
            var cell = _cells[i];
            var eliminated = EliminatedOptionIds.Contains(cell.Option.Id);
            var found = _foundIds.Contains(cell.Option.Id) || _revealedIds.Contains(cell.Option.Id);

            if (cell.ShakeTimer > 0f)
                cell.ShakeTimer = MathF.Max(0f, cell.ShakeTimer - dt);
            cell.RippleTimer = MathF.Max(0f, cell.RippleTimer - dt);
            cell.SparkleTimer = MathF.Max(0f, cell.SparkleTimer - dt);
            cell.SplashTimer = MathF.Max(0f, cell.SplashTimer - dt);

            var targetAlpha = eliminated ? 0.24f : 1f;
            cell.FadeAlpha = Easing.Lerp(cell.FadeAlpha, targetAlpha, Math.Clamp(dt * 7f, 0f, 1f));

            var canHover = !IsCompleting && !eliminated && !found;
            var isHovered = canHover && Input.IsHover(cell.Rect);
            cell.HoverT = Easing.Lerp(cell.HoverT, isHovered ? 1f : 0f, Math.Clamp(dt * 12f, 0f, 1f));
        }

        if (IsCompleting)
            return;

        // Clicking the reference shell card replays the target letter audio warmly
        if (Input.ClickedIn(TargetCardRect))
        {
            _targetPulse = 1f;
            ReplayAudio();
            return;
        }

        if (_totalCorrect == 0)
            return;

        for (var i = 0; i < _cells.Count; i++)
        {
            var cell = _cells[i];
            var opt = cell.Option;
            if (EliminatedOptionIds.Contains(opt.Id) || _foundIds.Contains(opt.Id))
                continue;

            if (!Input.ClickedIn(cell.Rect))
                continue;

            var center = GetCellCenter(cell);
            cell.RippleTimer = RippleSeconds;
            if (opt.IsCorrect)
            {
                HandleFoundShell(cell, center);
            }
            else
            {
                cell.ShakeTimer = 0.45f;
                cell.SplashTimer = SplashSeconds;
                _oopsTimer = OopsSeconds;
                RecordWrong(opt.Text, opt.Id);
            }

            break;
        }
    }

    protected override void OnDraw()
    {
        DrawInstructionBar(UsesPaintedPlaques ? IllustratedInstruction : null);
        DrawLagoonBasin();
        DrawLagoonScenery();
        DrawTargetReferenceCard();
        DrawShellGrid();
        DrawHost();
    }

    protected override Vector2? GetHintTargetPosition()
    {
        foreach (var cell in _cells)
        {
            if (cell.Option.IsCorrect && !_foundIds.Contains(cell.Option.Id) && !EliminatedOptionIds.Contains(cell.Option.Id))
                return GetCellCenter(cell);
        }

        return null;
    }

    protected override void OnRevealAnswer()
    {
        foreach (var cell in _cells)
        {
            if (!cell.Option.IsCorrect || _foundIds.Contains(cell.Option.Id))
                continue;

            _revealedIds.Add(cell.Option.Id);
            var captured = cell;
            Timeline.Tween(0.45f, v => captured.FoundProgress = v, Easing.OutBack);
            cell.SparkleTimer = SparkleSeconds;
            Particles.BurstSparkles(GetCellCenter(cell), Theme.Yellow, 14, 100f);
        }
    }

    private void HandleFoundShell(ShellCell cell, Vector2 center)
    {
        _foundIds.Add(cell.Option.Id);
        cell.FoundProgress = 0f;
        cell.SparkleTimer = SparkleSeconds;
        var captured = cell;
        Timeline.Tween(0.42f, v => captured.FoundProgress = v, Easing.OutBack);

        Particles.BurstSparkles(center, Theme.Yellow, 18, 125f);
        Particles.BurstBubbles(center, Theme.Sky.Lighten(0.35f), 10);

        if (_foundIds.Count >= _totalCorrect)
        {
            var gridCenter = new Vector2(GridArea.X + (GridArea.Width / 2f), GridArea.Y + (GridArea.Height / 2f));
            RecordCorrect(gridCenter, "Incrível! Você encontrou todas!");
            return;
        }

        Services.Sfx.Play(SfxId.Sparkle);
        MascotMood = MascotMood.Happy;
        var remaining = _totalCorrect - _foundIds.Count;
        var singular = UsesPaintedPlaques ? "plaquinha" : "concha";
        var plural = UsesPaintedPlaques ? "plaquinhas" : "conchas";
        FeedbackBanner = remaining == 1
            ? $"Boa! Falta só mais 1 {singular}!"
            : $"Muito bem! Faltam {remaining} {plural}!";
        FeedbackColor = Theme.Green;
        Services.Speech.Speak(FeedbackBanner, interrupt: true);

        Timeline.After(0.95f, () =>
        {
            if (!IsCompleting && MascotMood == MascotMood.Happy)
                MascotMood = MascotMood.Idle;
        });
    }

    private void DrawLagoonBasin()
    {
        // Warm sandy shore border around the lagoon
        var shore = new Rectangle(LagoonBounds.X - 8, LagoonBounds.Y - 6, LagoonBounds.Width + 16, LagoonBounds.Height + 12);
        Raylib.DrawRectangleRounded(new Rectangle(shore.X, shore.Y + 6, shore.Width, shore.Height), 0.14f, 16, Theme.Shadow);
        Raylib.DrawRectangleRounded(shore, 0.14f, 16, Theme.Sand.Lighten(0.12f));
        Raylib.DrawRectangleRoundedLinesEx(shore, 0.14f, 16, 3f, Theme.Sand.Darken(0.18f));

        // Sunlit coastal lagoon water fill
        var waterTop = Theme.Hex(0x6CE0E6);
        var waterDeep = Theme.Hex(0x2EAFC2);
        Raylib.DrawRectangleRounded(LagoonBounds, 0.12f, 16, waterDeep);
        Raylib.DrawRectangleRounded(
            new Rectangle(LagoonBounds.X + 4, LagoonBounds.Y + 4, LagoonBounds.Width - 8, LagoonBounds.Height * 0.62f),
            0.12f,
            16,
            waterTop.WithAlpha(0.55f));

        // Soft animated sunlit ripples across the lagoon surface
        for (var r = 0; r < 6; r++)
        {
            var rx = LagoonBounds.X + 120f + (r * 175f);
            var ry = LagoonBounds.Y + 70f + ((r % 3) * 125f);
            var phase = (Time * 0.45f + (r * 0.37f)) % 1f;
            var radiusX = 24f + (phase * 58f);
            var radiusY = 10f + (phase * 22f);
            var alpha = (1f - phase) * 0.30f;
            Raylib.DrawEllipseLinesV(new Vector2(rx, ry), radiusX, radiusY, Color.White.WithAlpha(alpha));
        }

        // Gentle sparkling water glints
        for (var s = 0; s < 10; s++)
        {
            var sx = LagoonBounds.X + 60f + ((s * 107) % (int)(LagoonBounds.Width - 120));
            var sy = LagoonBounds.Y + 34f + ((s * 73) % (int)(LagoonBounds.Height - 68));
            var twinkle = MathF.Max(0f, MathF.Sin((Time * 2.6f) + (s * 1.4f)));
            if (twinkle > 0.45f)
            {
                var sz = (twinkle - 0.45f) * 14f;
                Shapes.DrawSparkle(new Vector2(sx, sy), sz, Color.White.WithAlpha(twinkle * 0.75f), Time * 25f);
            }
        }

        // Subtle inner water rim highlight
        Raylib.DrawRectangleRoundedLinesEx(LagoonBounds, 0.12f, 16, 3f, Color.White.WithAlpha(0.45f));
    }

    // Enfeites nas margens e na água abaixo do cartão: nunca sobre as células, o poleiro ou o balão
    private void DrawLagoonScenery()
    {
        if (StageArt is not { } art)
            return;

        MiniGameStageArt.DrawStanding(art.Prop("mg_06_mirror_lilypad"), new Vector2(70f, 512f), 112f);
        MiniGameStageArt.DrawStanding(art.Prop("mg_06_mirror_standing"), new Vector2(1232f, 562f), 88f);
        MiniGameStageArt.DrawStanding(art.Prop("mg_06_scenery_reeds_lotus"), new Vector2(258f, 605f), 104f);

        var swim = MathF.Sin(Time * 0.7f) * 16f * Motion;
        DrawPiece(art.Prop("mg_06_prop_fish"), new Vector2(370f + swim, 562f), 0.82f,
            mirror: Motion == 0f || MathF.Cos(Time * 0.7f) > 0f);

        var flight = new Vector2(MathF.Sin(Time * 1.3f) * 5f, MathF.Sin(Time * 2.1f) * 4f) * Motion;
        DrawPiece(art.Prop("mg_06_prop_dragonfly"), new Vector2(1242f, 214f) + flight, 0.62f);
    }

    // Lalá temática na margem esquerda: lupa enquanto procura, festa no acerto e dúvida gentil após um engano
    private void DrawHost()
    {
        if (SuppressStaticLalaHost || StageArt is not { } art)
            return;

        if (IsCompleting && !RevealedAnswer)
        {
            var hop = MathF.Abs(MathF.Sin(Time * 5f)) * 6f * Motion;
            MiniGameStageArt.DrawStanding(art.Prop("mg_06_pose_lala_cheer"), HostFeet - new Vector2(0f, hop), 122f);
        }
        else if (_oopsTimer > 0f && !IsCompleting)
        {
            MiniGameStageArt.DrawStanding(art.Prop("mg_06_pose_lala_confused"), HostFeet, 118f);
        }
        else
        {
            MiniGameStageArt.DrawStanding(art.Prop("mg_06_host_lala_magnifier"), HostFeet, 110f);
        }
    }

    // Peça centrada em "center" na escala dada (sem passar de 1,2x); falso quando a peça não existe
    private static bool DrawPiece(ToonSprite sprite, Vector2 center, float scale, float alpha = 1f, bool mirror = false)
    {
        var size = sprite.LogicalSize * MathF.Min(scale, ArtMaxScale);
        return MiniGameStageArt.DrawFit(
            sprite,
            new Rectangle(center.X - (size.X * 0.5f), center.Y - (size.Y * 0.5f), size.X, size.Y),
            alpha,
            mirror: mirror);
    }

    private void DrawTargetReferenceCard()
    {
        var hover = !IsCompleting && Input.IsHover(TargetCardRect);
        var lift = hover ? -3f : 0f;
        var pulseScale = 1f + (_targetPulse * 0.04f);
        var cardCenter = new Vector2(
            TargetCardRect.X + (TargetCardRect.Width / 2f),
            TargetCardRect.Y + (TargetCardRect.Height / 2f) + lift);
        var drawRect = new Rectangle(
            cardCenter.X - ((TargetCardRect.Width * pulseScale) / 2f),
            cardCenter.Y - ((TargetCardRect.Height * pulseScale) / 2f),
            TargetCardRect.Width * pulseScale,
            TargetCardRect.Height * pulseScale);

        LessonHudKit.DrawToonReadingCard(drawRect, highlighted: HintActive || hover);

        // Header caption
        Text.DrawCentered("Encontre:", drawRect.X + (drawRect.Width / 2f), drawRect.Y + 26f, 22f, DeepBlue, bold: true);

        // Giant pearly reference seashell (or illustrated leaf card) behind the target letter
        var shellCenter = new Vector2(drawRect.X + (drawRect.Width / 2f), drawRect.Y + 132f);
        var frame = StageArt?.Prop("mg_06_card_blank") ?? default;
        if (DrawPiece(frame, shellCenter, ArtMaxScale))
            DrawHintFrame(shellCenter, frame.LogicalSize * ArtMaxScale);
        else
            DrawReferenceShell(shellCenter, 82f);

        // Target letter — crisp 96 px bold!
        var formatted = Text.FormatReading(_targetLetter);
        Text.DrawShadowed(formatted, shellCenter + new Vector2(0, 2f), 96f, DeepBlue, bold: true, offset: 3f);

        // Dyslexia spatial orientation cue on the letter's distinguishing side
        DrawOrientationCue(shellCenter, formatted);

        // Found counter pill + pearl progress dots
        var counterRect = new Rectangle(drawRect.X + 14f, drawRect.Y + drawRect.Height - 72f, drawRect.Width - 28f, 34f);
        Raylib.DrawRectangleRounded(counterRect, 0.5f, 10, Theme.Sea.WithAlpha(0.16f));
        Text.DrawInRect(
            CounterText(),
            counterRect,
            17f,
            DeepBlue,
            bold: true);

        // Mini pearl counter row
        if (_totalCorrect > 0)
        {
            var dotsToShow = Math.Min(_totalCorrect, 6);
            var spacing = 22f;
            var startX = (drawRect.X + (drawRect.Width / 2f)) - (((dotsToShow - 1) * spacing) / 2f);
            var dotY = drawRect.Y + drawRect.Height - 20f;
            for (var i = 0; i < dotsToShow; i++)
            {
                var filled = i < _foundIds.Count;
                var pos = new Vector2(startX + (i * spacing), dotY);
                if (filled)
                {
                    Raylib.DrawCircleV(pos, 7.5f, Theme.Yellow);
                    Raylib.DrawCircleV(pos + new Vector2(-2f, -2f), 2.5f, Color.White.WithAlpha(0.85f));
                    Raylib.DrawCircleLinesV(pos, 7.5f, Theme.Orange);
                }
                else
                {
                    Raylib.DrawCircleV(pos, 6.5f, Theme.Gray.WithAlpha(0.30f));
                    Raylib.DrawCircleLinesV(pos, 6.5f, Theme.Gray.Darken(0.15f));
                }
            }
        }
    }

    private void DrawReferenceShell(Vector2 center, float radius)
    {
        var pearlFill = Theme.Hex(0xFFF7EB);
        var pearlEdge = Theme.Hex(0xE8C8A0);

        // Soft scalloped outer fan
        for (var i = -3; i <= 3; i++)
        {
            var angle = (-MathF.PI / 2f) + (i * 0.34f);
            var lobePos = center + new Vector2(MathF.Cos(angle) * (radius * 0.56f), MathF.Sin(angle) * (radius * 0.52f) - 4f);
            Raylib.DrawCircleV(lobePos, radius * 0.38f, pearlFill);
            Raylib.DrawCircleLinesV(lobePos, radius * 0.38f, pearlEdge.WithAlpha(0.55f));
        }

        // Hinge base at bottom
        Raylib.DrawEllipseV(center + new Vector2(0, radius * 0.52f), radius * 0.42f, radius * 0.24f, pearlEdge.Lighten(0.25f));
        // Inner pearly dish
        Raylib.DrawCircleV(center, radius * 0.78f, Color.White.WithAlpha(0.95f));
        Raylib.DrawCircleLinesV(center, radius * 0.78f, Theme.Sea.WithAlpha(0.35f));

        // Gentle hint halo on the reference shell
        DrawHintRing(center, radius * 0.80f);
    }

    private void DrawHintRing(Vector2 center, float innerRadius)
    {
        if (!HintActive)
            return;

        var pulse = Easing.SmoothPulse(Time, 5f);
        Raylib.DrawRing(center, innerRadius, innerRadius * 1.1f, 0, 360, 28, Theme.Yellow.WithAlpha(0.45f + (0.4f * pulse)));
    }

    // Moldura dourada em volta do cartão ilustrado da letra quando a dica está ligada
    private void DrawHintFrame(Vector2 center, Vector2 size)
    {
        if (!HintActive)
            return;

        var pulse = Easing.SmoothPulse(Time, 5f);
        var rect = new Rectangle(center.X - (size.X * 0.5f) - 4f, center.Y - (size.Y * 0.5f) - 4f, size.X + 8f, size.Y + 8f);
        Raylib.DrawRectangleRoundedLinesEx(rect, 0.16f, 10, 5f, Theme.Orange.WithAlpha(0.6f + (0.4f * pulse)));
    }

    private void DrawOrientationCue(Vector2 center, string formattedLetter)
    {
        if (string.IsNullOrEmpty(formattedLetter))
            return;

        var ch = formattedLetter[0];
        var isLower = Text.Case == LetterCase.Lower;
        var pulse = Easing.SmoothPulse(Time, 4.5f);
        var cueAlpha = HintActive ? 0.82f + (0.18f * pulse) : 0.62f;
        var dotColor = HintActive ? Theme.Orange : Theme.Pink;
        var dotRadius = HintActive ? 8.5f + (2f * pulse) : 6.5f;

        Vector2? cueOffset = (ch, isLower) switch
        {
            // Uppercase mirror pairs
            ('B', false) or ('b', false) => new Vector2(44f, 12f),     // belly right
            ('D', false) or ('d', false) => new Vector2(46f, 0f),      // big round belly right
            ('P', false) or ('p', false) => new Vector2(42f, -20f),    // upper belly right
            ('Q', false) or ('q', false) => new Vector2(36f, 34f),     // tail bottom-right
            ('N', false) or ('n', false) => new Vector2(-34f, -34f),   // top-left peak
            ('U', false) or ('u', false) => new Vector2(0f, 44f),      // bottom curve
            ('M', false) or ('m', false) => new Vector2(0f, -42f),     // peaks pointing up
            ('W', false) or ('w', false) => new Vector2(0f, 44f),      // valleys pointing down

            // Lowercase mirror pairs (classic b/d/p/q dyslexia confusion!)
            ('b', true) or ('B', true) => new Vector2(36f, 18f),       // belly bottom-right
            ('d', true) or ('D', true) => new Vector2(-36f, 18f),      // belly bottom-left
            ('p', true) or ('P', true) => new Vector2(36f, -12f),      // belly top-right
            ('q', true) or ('Q', true) => new Vector2(-36f, -12f),     // belly top-left
            ('n', true) or ('N', true) => new Vector2(0f, -34f),       // arch on top
            ('u', true) or ('U', true) => new Vector2(0f, 36f),        // cup on bottom
            ('m', true) or ('M', true) => new Vector2(0f, -34f),       // arches on top
            ('w', true) or ('W', true) => new Vector2(0f, 36f),        // valleys on bottom
            _ => null,
        };

        if (cueOffset is not { } off)
            return;

        var pos = center + off;
        Raylib.DrawCircleV(pos, dotRadius + 3f, Theme.Yellow.WithAlpha(cueAlpha * 0.45f));
        Raylib.DrawCircleV(pos, dotRadius, dotColor.WithAlpha(cueAlpha));
        Raylib.DrawCircleV(pos + new Vector2(-2f, -2f), dotRadius * 0.32f, Color.White.WithAlpha(cueAlpha * 0.85f));
    }

    private void DrawShellGrid()
    {
        var fontSize = _cells.Count > 12 ? 44f : 48f;
        var tile = StageArt?.Prop("mg_06_tile_lilypad") ?? default;

        for (var i = 0; i < _cells.Count; i++)
        {
            var cell = _cells[i];
            if (cell.Scale <= 0.01f)
                continue;

            var opt = cell.Option;
            var isEliminated = EliminatedOptionIds.Contains(opt.Id);
            var isFound = _foundIds.Contains(opt.Id);
            var isRevealed = _revealedIds.Contains(opt.Id);
            var isMarked = isFound || isRevealed;
            var isHinted = HintActive && opt.IsCorrect && !isMarked;

            var bob = isEliminated ? 0f : MathF.Sin((Time * 2.2f) + cell.BobPhase) * 3.5f;
            var shake = cell.ShakeTimer > 0f ? MathF.Sin(cell.ShakeTimer * 16f) * 8f * (cell.ShakeTimer / 0.45f) * Motion : 0f;
            var lift = (cell.HoverT * -5f) + (isMarked ? -3f : 0f);
            var scale = cell.Scale * (1f + (cell.HoverT * 0.05f) + (cell.FoundProgress * 0.04f));

            var center = new Vector2(
                cell.Rect.X + (cell.Rect.Width / 2f) + shake,
                cell.Rect.Y + (cell.Rect.Height / 2f) + bob + lift);
            var w = cell.Rect.Width * scale;
            var h = cell.Rect.Height * scale;
            var alpha = cell.FadeAlpha;

            if (tile.LogicalSize.X > 0f)
            {
                DrawArtTile(cell, tile, center, scale, fontSize, isMarked, isHinted, isEliminated);
                continue;
            }

            // Subtle water ripple ring underneath each shell
            if (!isEliminated)
            {
                var rip = 0.5f + (0.5f * MathF.Sin((Time * 1.9f) + cell.BobPhase));
                Raylib.DrawEllipseLinesV(
                    center + new Vector2(0, (h * 0.36f) + 4f),
                    (w * 0.44f) + (rip * 8f),
                    (h * 0.16f) + (rip * 3f),
                    Color.White.WithAlpha((0.32f - (rip * 0.16f)) * alpha));
            }

            // Soft water shadow
            Raylib.DrawEllipseV(
                center + new Vector2(0, (h * 0.36f) + 5f),
                w * 0.40f,
                h * 0.18f,
                new Color(14, 72, 88, (int)(55 * alpha)));

            // Golden pulsing hint halo for remaining unfound correct shells
            if (isHinted)
            {
                var pulse = Easing.SmoothPulse(Time, 5.2f);
                var glowRect = new Rectangle(center.X - (w * 0.53f), center.Y - (h * 0.53f), w * 1.06f, h * 1.06f);
                Raylib.DrawRectangleRounded(glowRect, 0.46f, 14, Theme.Yellow.WithAlpha(0.28f + (0.34f * pulse)));
                Raylib.DrawRectangleRoundedLinesEx(glowRect, 0.46f, 14, 4.5f, Theme.Yellow.WithAlpha(0.75f + (0.25f * pulse)));
            }

            // Draw pearly seashell or smooth river stone
            DrawShellBody(center, w, h, cell.IsStone, isMarked, isHinted, cell.HoverT, alpha);

            // Crisp dyslexia-friendly letter
            var letterColor = isMarked
                ? DeepGreen
                : isEliminated
                    ? Theme.TextSoft.WithAlpha(alpha)
                    : Theme.Text.WithAlpha(alpha);
            Text.DrawCentered(Text.FormatReading(opt.Text), center + new Vector2(0, 1f), fontSize * MathF.Min(1f, scale), letterColor, bold: true);

            // Glowing golden pearl & checkmark badge when found or revealed
            if (isMarked)
            {
                var badgeScale = MathF.Max(0.2f, cell.FoundProgress);
                DrawPearl(new Vector2(center.X + (w * 0.35f), center.Y - (h * 0.32f)), 17f * badgeScale);
                DrawFoundCheck(new Vector2(center.X + (w * 0.34f), center.Y + (h * 0.28f)), 14f * badgeScale);
            }
        }
    }

    // Bloco em branco sobre a vitória-régia: a letra vai no miolo creme do bloco (mesmo retângulo de toque)
    private void DrawArtTile(
        ShellCell cell,
        ToonSprite tile,
        Vector2 center,
        float scale,
        float fontSize,
        bool isMarked,
        bool isHinted,
        bool isEliminated)
    {
        var size = tile.LogicalSize;
        var fit = MathF.Min(MathF.Min(cell.Rect.Width / size.X, cell.Rect.Height / size.Y), ArtMaxScale);
        var tileScale = fit * scale;
        var alpha = cell.FadeAlpha;
        // O miolo do bloco fica acima do centro da peça (a folha ocupa a base)
        var face = center + (new Vector2(0.75f, -20f) * tileScale);

        DrawRippleVfx(cell, center + new Vector2(0f, 36f * tileScale), tileScale);

        if (isHinted || isMarked)
        {
            var pulse = isHinted ? Easing.SmoothPulse(Time, 5.2f) : 0.5f;
            var glow = new Rectangle(face.X - (38f * tileScale), face.Y - (42f * tileScale), 76f * tileScale, 84f * tileScale);
            var tint = isHinted ? Theme.Yellow : Theme.Green;
            Raylib.DrawRectangleRounded(glow, 0.3f, 10, tint.WithAlpha(0.35f + (0.35f * pulse)));
            Raylib.DrawRectangleRoundedLinesEx(glow, 0.3f, 10, 4f, (isHinted ? Theme.Orange : Theme.Green).WithAlpha(0.8f));
        }

        DrawPiece(tile, center, tileScale, alpha);

        var letterColor = isMarked
            ? DeepGreen
            : isEliminated
                ? Theme.TextSoft.WithAlpha(alpha)
                : Theme.Text.WithAlpha(alpha);
        Text.DrawCentered(Text.FormatReading(cell.Option.Text), face, fontSize * MathF.Min(1f, scale), letterColor, bold: true);

        if (isMarked)
        {
            var badgeScale = MathF.Max(0.2f, cell.FoundProgress) * MathF.Min(1f, fit);
            DrawPearl(face + (new Vector2(32f, -34f) * tileScale), 15f * badgeScale);
            DrawFoundCheck(face + (new Vector2(32f, 30f) * tileScale), 13f * badgeScale);
        }

        DrawSparkleVfx(cell, face + (new Vector2(-30f, -36f) * tileScale), tileScale);
        DrawSplashVfx(cell, center + new Vector2(0f, 42f * tileScale), tileScale);
    }

    private static void DrawPearl(Vector2 position, float radius)
    {
        Raylib.DrawCircleV(position, radius + 4f, Theme.Yellow.WithAlpha(0.45f));
        Raylib.DrawCircleV(position, radius, Theme.Yellow);
        Raylib.DrawCircleV(position + new Vector2(-4f, -4f), radius * 0.32f, Color.White.WithAlpha(0.85f));
        Raylib.DrawCircleLinesV(position, radius, Theme.Orange);
    }

    private static void DrawFoundCheck(Vector2 position, float radius)
    {
        Raylib.DrawCircleV(position, radius, Theme.Green);
        Shapes.DrawCheck(position, radius * 1.07f, Color.White);
    }

    // Efeitos curtos e suaves (sem piscar): ondinhas no toque, brilho no acerto e respingo no engano
    private void DrawRippleVfx(ShellCell cell, Vector2 center, float tileScale)
    {
        if (cell.RippleTimer <= 0f)
            return;

        var t = 1f - (cell.RippleTimer / RippleSeconds);
        DrawPiece(StageArt?.Prop("mg_06_vfx_ripple") ?? default, center, tileScale * (0.6f + (0.55f * t)), 1f - (t * t));
    }

    private void DrawSparkleVfx(ShellCell cell, Vector2 center, float tileScale)
    {
        if (cell.SparkleTimer <= 0f)
            return;

        var t = 1f - (cell.SparkleTimer / SparkleSeconds);
        var pop = MathF.Min(1f, t * 3f);
        DrawPiece(
            StageArt?.Prop("mg_06_vfx_sparkle_star") ?? default,
            center - new Vector2(0f, t * 14f),
            tileScale * (0.5f + (0.4f * pop)),
            MathF.Min(1f, cell.SparkleTimer * 2.5f));
    }

    private void DrawSplashVfx(ShellCell cell, Vector2 center, float tileScale)
    {
        if (cell.SplashTimer <= 0f)
            return;

        var t = 1f - (cell.SplashTimer / SplashSeconds);
        DrawPiece(
            StageArt?.Prop("mg_06_vfx_splash_crown") ?? default,
            center,
            tileScale * (0.55f + (0.3f * MathF.Min(1f, t * 3f))),
            MathF.Min(1f, cell.SplashTimer * 2.5f));
    }

    private static void DrawShellBody(
        Vector2 center,
        float w,
        float h,
        bool isStone,
        bool isMarked,
        bool isHinted,
        float hoverT,
        float alpha)
    {
        var baseFill = isMarked
            ? Theme.Hex(0xFFF6D4)
            : isStone
                ? Theme.Hex(0xEEF4F5)
                : Theme.Hex(0xFFF9F0);
        if (hoverT > 0.01f && !isMarked)
            baseFill = baseFill.Lighten(0.06f * hoverT);

        var borderCol = isMarked
            ? Theme.Yellow.Darken(0.08f)
            : isHinted
                ? Theme.Orange
                : hoverT > 0.2f
                    ? Theme.Primary
                    : isStone
                        ? Theme.Hex(0x9FBCC4)
                        : Theme.Hex(0xE0BFA0);

        if (isStone)
        {
            // Smooth rounded coastal river stone
            var rx = w * 0.46f;
            var ry = h * 0.44f;
            Raylib.DrawEllipseV(center, rx, ry, baseFill.WithAlpha(alpha));
            Raylib.DrawEllipseV(center + new Vector2(-rx * 0.15f, -ry * 0.24f), rx * 0.56f, ry * 0.26f, Color.White.WithAlpha(0.45f * alpha));
            Raylib.DrawEllipseLinesV(center, rx, ry, borderCol.WithAlpha(alpha));
            if (isMarked || hoverT > 0.1f)
                Raylib.DrawEllipseLinesV(center, rx - 2f, ry - 2f, borderCol.WithAlpha(alpha));
            return;
        }

        // Scalloped pearly seashell
        var rxShell = w * 0.45f;
        var ryShell = h * 0.43f;
        var scallopColor = baseFill.Darken(0.05f).WithAlpha(alpha);
        for (var k = -2; k <= 2; k++)
        {
            var angle = (-MathF.PI / 2f) + (k * 0.36f);
            var sx = center.X + (MathF.Cos(angle) * rxShell * 0.62f);
            var sy = center.Y + (MathF.Sin(angle) * ryShell * 0.55f) - 2f;
            Raylib.DrawCircleV(new Vector2(sx, sy), MathF.Min(rxShell, ryShell) * 0.44f, scallopColor);
        }

        // Little hinge tabs at bottom
        Raylib.DrawEllipseV(center + new Vector2(0, ryShell * 0.72f), rxShell * 0.36f, ryShell * 0.22f, borderCol.Lighten(0.32f).WithAlpha(alpha));

        // Main smooth pearl shell interior
        var shellRect = new Rectangle(center.X - rxShell, center.Y - ryShell, rxShell * 2f, ryShell * 1.92f);
        Raylib.DrawRectangleRounded(shellRect, 0.52f, 14, baseFill.WithAlpha(alpha));
        Raylib.DrawRectangleRoundedLinesEx(shellRect, 0.52f, 14, isMarked ? 4f : 3f, borderCol.WithAlpha(alpha));

        // Subtle pearlescent top sheen
        Raylib.DrawEllipseV(
            center + new Vector2(0, -ryShell * 0.46f),
            rxShell * 0.58f,
            ryShell * 0.20f,
            Color.White.WithAlpha(0.55f * alpha));
    }

    private static Vector2 GetCellCenter(ShellCell cell) =>
        new(cell.Rect.X + (cell.Rect.Width / 2f), cell.Rect.Y + (cell.Rect.Height / 2f));

    private sealed class ShellCell
    {
        public required ExerciseOption Option { get; init; }
        public Rectangle Rect { get; init; }
        public float BobPhase { get; init; }
        public bool IsStone { get; init; }
        public float Scale { get; set; }
        public float FadeAlpha { get; set; }
        public float FoundProgress { get; set; }
        public float ShakeTimer { get; set; }
        public float HoverT { get; set; }
        public float RippleTimer { get; set; }
        public float SparkleTimer { get; set; }
        public float SplashTimer { get; set; }
    }
}
