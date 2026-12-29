using System.Numerics;
using AlphaKids.Domain.Exercises;
using AlphaKids.Game.Animation;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
using Raylib_cs;

namespace AlphaKids.Game.MiniGames.Pescaria;

/// <summary>
/// Minigame 7 — Pescaria Junina (<see cref="ExerciseType.WordListen"/>).
/// Classic Brazilian Festa Junina fishing booth where colourful fish carry written words
/// (including voiceless/voiced minimal pairs) in separate non-overlapping swim lanes.
/// With the illustrated art (<c>mg_07</c>) the fish, bunting, bobber, hook and a fishing Lalá replace the vector
/// drawings; every piece that is missing falls back to the vector drawing.
/// </summary>
[MiniGame(ExerciseType.WordListen)]
public sealed class PescariaMiniGame : MiniGameBase
{
    private static readonly Rectangle PondRect = new(176, 214, 1036, 380);
    private static readonly Vector2 PoleBase = new(694, 174);

    private static readonly Color[] FishPalette =
    [
        Theme.Hex(0xFF6B8B), // coral pink
        Theme.Hex(0xFF9642), // festive tangerine
        Theme.Hex(0x28B5A8), // lagoon teal
        Theme.Hex(0x8C6CEF), // bright lilac
        Theme.Hex(0x4AC06A), // tropical emerald
    ];

    private static readonly Color[] PennantPalette =
    [
        Theme.Red,
        Theme.Yellow,
        Theme.Primary,
        Theme.Green,
        Theme.Pink,
        Theme.Orange,
    ];

    // Peixes ilustrados na mesma ordem das cores de FishPalette
    private static readonly string[] FishArtIds =
    [
        "mg_07_fish_coral",
        "mg_07_fish_tangerine",
        "mg_07_fish_teal",
        "mg_07_fish_lilac",
        "mg_07_fish_emerald",
    ];

    // Arte nunca ampliada além de ~1,2x o tamanho lógico (o peixe ainda cresce um pouco sob o dedo)
    private const float FishArtMaxScale = 1.02f;
    private const float ArtMaxScale = 1.2f;
    private const float OopsSeconds = 1.6f;
    private const float DipSplashSeconds = 0.55f;
    private const float CatchSplashSeconds = 0.9f;

    // Verde escuro para a palavra pescada: pelo menos 7:1 sobre a placa creme
    private static readonly Color DeepGreen = new(20, 83, 45, 255);

    // A Lalá pescadora fica na beira direita do lago, inteira dentro da tela e onde os peixes nunca nadam
    private static readonly Vector2 HostFeet = new(1186f, 566f);

    private readonly List<SwimFish> _fishes = [];

    private Vector2 _rodTip = new(690, 198);
    private Vector2 _hookPos = new(690, 290);
    private Vector2 _dipTarget;
    private float _dipTimer;
    private int _hookedIndex = -1;
    private float _hintBubbleCooldown;
    private Vector2 _dipSplashPos;
    private float _dipSplashTimer;
    private Vector2 _catchSplashPos;
    private float _catchSplashTimer;
    private float _oopsTimer;

    protected override int StageArtNumber => 7;

    protected override void OnStart()
    {
        _fishes.Clear();
        _hookedIndex = -1;
        _dipTimer = 0f;
        _hintBubbleCooldown = 0f;
        _dipSplashTimer = 0f;
        _catchSplashTimer = 0f;
        _oopsTimer = 0f;
        _rodTip = new Vector2(690, 198);
        _hookPos = new Vector2(690, 290);

        var count = Exercise.Options.Count;
        if (count == 0)
            return;

        // Assign each fish its own vertical lane so fish NEVER overlap each other
        var fishH = count >= 5 ? 74f : 94f;
        var fishW = count >= 5 ? 214f : 224f;
        var padTop = fishH * 0.48f;
        var padBottom = fishH * 0.48f;
        var usableH = MathF.Max(10f, PondRect.Height - padTop - padBottom);

        for (var i = 0; i < count; i++)
        {
            var laneY = count == 1
                ? PondRect.Y + (PondRect.Height * 0.5f)
                : PondRect.Y + padTop + (usableH * (i / (float)(count - 1)));

            var dir = i % 2 == 0 ? 1f : -1f;
            var minX = PondRect.X + (fishW * 0.62f) + 20f;
            var maxX = PondRect.X + PondRect.Width - (fishW * 0.62f) - 20f;
            var tStart = (i + 0.35f) / MathF.Max(1f, count);
            var startX = Easing.Lerp(minX + 32f, maxX - 32f, (i % 2 == 0) ? (tStart * 0.85f) : (1f - (tStart * 0.65f)));
            var speed = 40f + ((i * 7) % 22);

            var artId = FishArtIds[i % FishArtIds.Length];
            var art = StageArt?.Prop(artId) ?? default;
            var artScale = art.LogicalSize.Y > 0f ? MathF.Min(FishArtMaxScale, fishH * 1.04f / art.LogicalSize.Y) : 0f;

            var fish = new SwimFish
            {
                Option = Exercise.Options[i],
                Position = new Vector2(startX, laneY),
                BaseLaneY = laneY,
                Width = fishW,
                Height = fishH,
                Direction = dir,
                Speed = speed,
                Phase = i * 1.45f,
                BodyColor = FishPalette[i % FishPalette.Length],
                ArtId = artId,
                ArtScale = artScale,
                NoseOffset = artScale > 0f ? (art.LogicalSize.X * artScale * 0.5f) - 8f : 0f,
                Alpha = 1f,
                Scale = 0f,
                HoverT = 0f,
                WiggleTimer = 0f,
                LiftProgress = 0f,
            };

            _fishes.Add(fish);

            var captured = fish;
            Timeline.Tween(0.42f, v => captured.Scale = v, Easing.OutBack, delaySeconds: 0.06f * i);
        }
    }

    protected override void OnUpdate(float dt)
    {
        if (_dipTimer > 0f)
            _dipTimer = MathF.Max(0f, _dipTimer - dt);
        _dipSplashTimer = MathF.Max(0f, _dipSplashTimer - dt);
        _catchSplashTimer = MathF.Max(0f, _catchSplashTimer - dt);
        _oopsTimer = MathF.Max(0f, _oopsTimer - dt);

        var minX = PondRect.X + 150f;
        var maxX = PondRect.X + PondRect.Width - 150f;

        // Update all fish swimming, hover slowdown, wiggle, and fade
        for (var i = 0; i < _fishes.Count; i++)
        {
            var fish = _fishes[i];
            var eliminated = EliminatedOptionIds.Contains(fish.Option.Id);

            if (fish.WiggleTimer > 0f)
                fish.WiggleTimer = MathF.Max(0f, fish.WiggleTimer - dt);

            var targetAlpha = eliminated ? 0.22f : 1f;
            fish.Alpha = Easing.Lerp(fish.Alpha, targetAlpha, Math.Clamp(dt * 6f, 0f, 1f));

            if (i == _hookedIndex)
            {
                // Joyfully lifted up out of the pond on the fishing hook!
                fish.LiftProgress = MathF.Min(1f, fish.LiftProgress + (dt * 1.65f));
                var liftEase = Easing.OutBack(fish.LiftProgress);
                var targetLiftPos = new Vector2(
                    Math.Clamp(fish.Position.X, PondRect.X + 200f, PondRect.X + PondRect.Width - 200f),
                    PondRect.Y + 42f);
                fish.Position = Vector2.Lerp(fish.Position, targetLiftPos, Math.Clamp(dt * 5.5f, 0f, 1f));
                fish.Position = new Vector2(
                    fish.Position.X,
                    fish.Position.Y + (MathF.Sin(Time * 9f * Motion) * 1.5f * liftEase));
                continue;
            }

            var canInteract = !IsCompleting && !eliminated;
            var hitRect = GetFishHitRect(fish);
            var isHovered = canInteract && Input.IsHover(hitRect);
            fish.HoverT = Easing.Lerp(fish.HoverT, isHovered ? 1f : 0f, Math.Clamp(dt * 12f, 0f, 1f));

            // Slow fish gently while hovered so children can click effortlessly
            var speedFactor = eliminated ? 0.45f : isHovered ? 0.22f : 1f;
            var nextX = fish.Position.X + (fish.Direction * fish.Speed * speedFactor * dt);
            if (nextX < minX)
            {
                nextX = minX;
                fish.Direction = 1f;
            }
            else if (nextX > maxX)
            {
                nextX = maxX;
                fish.Direction = -1f;
            }

            var bobY = MathF.Sin((Time * 2.4f * Motion) + fish.Phase) * 4.5f;
            var diveOffset = eliminated ? 8f : 0f;
            fish.Position = new Vector2(nextX, fish.BaseLaneY + bobY + diveOffset);
        }

        // Emit gentle golden hint bubbles from the correct fish when HintActive
        if (HintActive && !IsCompleting)
        {
            _hintBubbleCooldown -= dt;
            if (_hintBubbleCooldown <= 0f)
            {
                _hintBubbleCooldown = 0.32f;
                foreach (var fish in _fishes)
                {
                    if (!fish.Option.IsCorrect) continue;
                    var nose = GetFishNoseRing(fish);
                    Particles.Emit(
                        nose + new Vector2(0, -10f),
                        new Vector2(((float)Services.Random.NextDouble() - 0.5f) * 28f, -65f),
                        Theme.Yellow,
                        6f + ((float)Services.Random.NextDouble() * 5f),
                        0.75f,
                        ParticleShape.Bubble,
                        gravity: -35f);
                }
            }
        }

        // Smoothly update fishing pole tip & hook tracking
        UpdateFishingLine(dt);

        if (IsCompleting)
            return;

        // Check click on swimming fish
        for (var i = 0; i < _fishes.Count; i++)
        {
            var fish = _fishes[i];
            var opt = fish.Option;
            if (EliminatedOptionIds.Contains(opt.Id))
                continue;

            if (!Input.ClickedIn(GetFishHitRect(fish)))
                continue;

            var nosePos = GetFishNoseRing(fish);
            _dipTarget = nosePos;
            _dipTimer = 0.26f;
            _dipSplashPos = nosePos;
            _dipSplashTimer = DipSplashSeconds;

            Services.Sfx.Play(SfxId.Splash);
            Particles.BurstBubbles(nosePos, Theme.Sky.Lighten(0.35f), 14);

            if (opt.IsCorrect)
            {
                _hookedIndex = i;
                _catchSplashPos = fish.Position;
                _catchSplashTimer = CatchSplashSeconds;
                Particles.BurstSparkles(fish.Position, Theme.Yellow, 22, 145f);
                var spoken = opt.Speech ?? opt.Text.ToLowerInvariant();
                RecordCorrect(fish.Position, $"Pescou! É {spoken}!");
            }
            else
            {
                fish.WiggleTimer = 0.55f;
                fish.Direction = -fish.Direction;
                _oopsTimer = OopsSeconds;
                RecordWrong(opt.Text, opt.Id);
            }

            break;
        }
    }

    protected override void OnDraw()
    {
        DrawInstructionBar();
        DrawJuninaBoothAndPond();
        DrawScenery();
        // A Lalá vai antes dos peixes: peixe e palavra nunca ficam escondidos atrás dela
        DrawHost();
        // Corpos, depois a linha e só então as placas: nem peixe, nem linha, nem anzol cobrem uma palavra
        DrawFishBodies();
        DrawFishingPoleAndHook();
        DrawFishPlaques();
    }

    protected override Vector2? GetHintTargetPosition()
    {
        foreach (var fish in _fishes)
        {
            if (fish.Option.IsCorrect && !EliminatedOptionIds.Contains(fish.Option.Id))
                return fish.Position;
        }

        return null;
    }

    protected override void OnRevealAnswer()
    {
        for (var i = 0; i < _fishes.Count; i++)
        {
            if (!_fishes[i].Option.IsCorrect)
                continue;

            _hookedIndex = i;
            var pos = _fishes[i].Position;
            _catchSplashPos = pos;
            _catchSplashTimer = CatchSplashSeconds;
            Particles.BurstBubbles(pos, Theme.Sky.Lighten(0.35f), 14);
            Particles.BurstSparkles(pos, Theme.Yellow, 20, 120f);
            break;
        }
    }

    private void UpdateFishingLine(float dt)
    {
        Vector2 desiredHook;
        if (_hookedIndex >= 0 && _hookedIndex < _fishes.Count)
        {
            desiredHook = GetFishNoseRing(_fishes[_hookedIndex]);
        }
        else if (_dipTimer > 0f)
        {
            desiredHook = _dipTarget;
        }
        else if (Input.IsHover(PondRect))
        {
            desiredHook = new Vector2(
                Math.Clamp(Input.Mouse.X, PondRect.X + 40f, PondRect.X + PondRect.Width - 40f),
                Math.Clamp(Input.Mouse.Y, PondRect.Y + 24f, PondRect.Y + PondRect.Height - 28f));
        }
        else
        {
            desiredHook = new Vector2(
                PondRect.X + (PondRect.Width * 0.5f) + (MathF.Sin(Time * 1.1f * Motion) * 90f),
                PondRect.Y + 72f + (MathF.Sin(Time * 2.2f * Motion) * 10f));
        }

        var desiredTip = new Vector2(
            Math.Clamp(Easing.Lerp(PoleBase.X, desiredHook.X, 0.72f), PondRect.X + 90f, PondRect.X + PondRect.Width - 90f),
            196f + (MathF.Sin(Time * 2.4f * Motion) * 3f));

        var follow = Math.Clamp(dt * 14f, 0f, 1f);
        _rodTip = Vector2.Lerp(_rodTip, desiredTip, follow);
        _hookPos = Vector2.Lerp(_hookPos, desiredHook, follow);
    }

    private void DrawJuninaBoothAndPond()
    {
        // Wooden booth outer frame
        var frame = new Rectangle(PondRect.X - 16, PondRect.Y - 12, PondRect.Width + 32, PondRect.Height + 24);
        Raylib.DrawRectangleRounded(new Rectangle(frame.X, frame.Y + 7, frame.Width, frame.Height), 0.08f, 12, Theme.Shadow);
        Raylib.DrawRectangleRounded(frame, 0.08f, 12, Theme.Wood);
        Raylib.DrawRectangleRoundedLinesEx(frame, 0.08f, 12, 3.5f, Theme.Wood.Darken(0.28f));

        // Decorative wooden plank corner posts
        var postLeft = new Rectangle(frame.X - 6, frame.Y - 16, 22, frame.Height + 22);
        var postRight = new Rectangle(frame.X + frame.Width - 16, frame.Y - 16, 22, frame.Height + 22);
        Raylib.DrawRectangleRounded(postLeft, 0.3f, 8, Theme.Wood.Darken(0.12f));
        Raylib.DrawRectangleRounded(postRight, 0.3f, 8, Theme.Wood.Darken(0.12f));

        // Pond water gradient (shallow sunlit turquoise to calm lagoon blue)
        var waterTop = Theme.Hex(0x69D7EC);
        var waterBottom = Theme.Hex(0x2899C2);
        Raylib.DrawRectangleGradientV(
            (int)PondRect.X,
            (int)PondRect.Y,
            (int)PondRect.Width,
            (int)PondRect.Height,
            waterTop,
            waterBottom);

        // Animated gentle horizontal water waves across the pond
        VirtualScreen.BeginClip(PondRect);
        for (var row = 0; row < 6; row++)
        {
            var baseY = PondRect.Y + 34f + (row * 62f);
            var waveColor = Color.White.WithAlpha(0.16f + ((row % 2) * 0.06f));
            var phase = (Time * (1.2f + (row * 0.12f))) + (row * 1.1f);
            const int segments = 24;
            var stepX = PondRect.Width / segments;
            for (var s = 0; s < segments; s++)
            {
                var x1 = PondRect.X + (s * stepX);
                var x2 = x1 + stepX;
                var y1 = baseY + (MathF.Sin((s * 0.7f) + phase) * 5.5f);
                var y2 = baseY + (MathF.Sin(((s + 1) * 0.7f) + phase) * 5.5f);
                Raylib.DrawLineEx(new Vector2(x1, y1), new Vector2(x2, y2), 3f, waveColor);
            }
        }
        VirtualScreen.EndClip();

        // Contorno quente Toon 2D (#2B1608) na borda da barraca de madeira
        Raylib.DrawRectangleLinesEx(PondRect, 3.2f, ToonPalette.Ink);
    }

    // Bandeirinhas nos cantos, juncos na ponta do lago e balde na margem (os peixes nadam por cima dos juncos)
    private void DrawScenery()
    {
        var art = StageArt;
        var bunting = art?.Prop("mg_07_scenery_bunting") ?? default;
        if (MiniGameStageArt.DrawFit(bunting, new Rectangle(84f, 160f, 130f, 102f)))
            MiniGameStageArt.DrawFit(bunting, new Rectangle(1156f, 160f, 122f, 96f), mirror: true);
        else
            DrawPennantFlags();

        if (art is null)
            return;

        MiniGameStageArt.DrawStanding(art.Prop("mg_07_scenery_pond_reeds"), new Vector2(258f, 600f), 82f);
        MiniGameStageArt.DrawStanding(art.Prop("mg_07_prop_bucket_fish"), new Vector2(1236f, 632f), 62f);
    }

    // Lalá pescando na beira do lago: comemora com o peixe no acerto e se surpreende, sem bronca, num engano
    private void DrawHost()
    {
        if (StageArt is not { } art)
            return;

        if (SuppressStaticLalaHost)
        {
            MiniGameStageArt.DrawStanding(art.Prop("mg_07_scenery_dock"), HostFeet, 80f);
            return;
        }

        var bob = new Vector2(0f, MathF.Sin(Time * 2f) * 1.5f * Motion);
        var pose = IsCompleting && !RevealedAnswer
            ? art.Prop("mg_07_pose_lala_cheer_fish")
            : _oopsTimer > 0f && !IsCompleting
                ? art.Prop("mg_07_pose_lala_surprised")
                : default;

        if (pose.LogicalSize.Y > 0f)
        {
            // As poses não trazem o píer do desenho principal: o píer do cenário vai por baixo
            MiniGameStageArt.DrawStanding(art.Prop("mg_07_scenery_dock"), HostFeet, 80f);
            MiniGameStageArt.DrawStanding(pose, HostFeet - new Vector2(0f, 32f) + bob, 112f);
            return;
        }

        MiniGameStageArt.DrawStanding(art.Prop("mg_07_host_lala_dock_fishing"), HostFeet + bob, 122f, mirror: true);
    }

    // Respingos curtos (sem piscar): um pequeno no anzol e um maior quando o peixe sai da água
    private void DrawSplashes()
    {
        var splash = StageArt?.Prop("mg_07_vfx_splash_crown") ?? default;
        if (_catchSplashTimer > 0f)
        {
            var t = 1f - (_catchSplashTimer / CatchSplashSeconds);
            DrawPiece(splash, _catchSplashPos + new Vector2(0f, 26f), 0.75f + (0.35f * MathF.Min(1f, t * 3f)), MathF.Min(1f, _catchSplashTimer * 2.2f));
        }

        if (_dipSplashTimer > 0f)
        {
            var t = 1f - (_dipSplashTimer / DipSplashSeconds);
            DrawPiece(splash, _dipSplashPos, 0.4f + (0.3f * t), MathF.Min(1f, _dipSplashTimer * 3f));
        }
    }

    // Peça centrada em "center" na escala dada (sem passar de 1,2x); falso quando a peça não existe
    private static bool DrawPiece(ToonSprite sprite, Vector2 center, float scale, float alpha = 1f, float rotation = 0f)
    {
        var size = sprite.LogicalSize * MathF.Min(scale, ArtMaxScale);
        return MiniGameStageArt.DrawFit(
            sprite,
            new Rectangle(center.X - (size.X * 0.5f), center.Y - (size.Y * 0.5f), size.X, size.Y),
            alpha,
            rotation);
    }

    private void DrawPennantFlags()
    {
        // Festive Festa Junina bandeirinhas draped gently across top corners & upper rim
        var leftAnchor = new Vector2(PondRect.X - 12, 184);
        var rightAnchor = new Vector2(PondRect.X + PondRect.Width + 12, 184);

        // Draw draped string on left wing and right wing (leaving center open for fishing pole)
        DrawPennantStrand(leftAnchor, new Vector2(PondRect.X + 350, 198), 8, 0);
        DrawPennantStrand(new Vector2(PondRect.X + PondRect.Width - 350, 198), rightAnchor, 8, 3);
    }

    private void DrawPennantStrand(Vector2 start, Vector2 end, int flagCount, int colorOffset)
    {
        var prev = start;
        for (var i = 1; i <= flagCount; i++)
        {
            var t = i / (float)flagCount;
            var sag = MathF.Sin(t * MathF.PI) * 14f;
            var curr = Vector2.Lerp(start, end, t) + new Vector2(0, sag);
            Raylib.DrawLineEx(prev, curr, 2.5f, Theme.Wood.Darken(0.3f));

            var mid = (prev + curr) * 0.5f;
            var sway = MathF.Sin((Time * 3.1f) + (i * 0.8f) + colorOffset) * 3.5f;
            var col = PennantPalette[(i + colorOffset) % PennantPalette.Length];
            var pLeft = prev + new Vector2(4f, 1f);
            var pRight = curr + new Vector2(-4f, 1f);
            var tipLeft = new Vector2(pLeft.X + sway, mid.Y + 26f);
            var tipRight = new Vector2(pRight.X + sway, mid.Y + 26f);
            var notch = new Vector2(mid.X + sway, mid.Y + 18f);

            // Classic notched Brazilian bandeirinha shape
            DrawTriangleSafe(pLeft, tipLeft, notch, col);
            DrawTriangleSafe(pLeft, notch, pRight, col);
            DrawTriangleSafe(pRight, notch, tipRight, col);

            prev = curr;
        }
    }

    private void DrawFishBodies()
    {
        // Peixes soltos primeiro; o fisgado vai por cima deles
        for (var i = 0; i < _fishes.Count; i++)
        {
            if (i != _hookedIndex)
                DrawFishBody(_fishes[i], isHooked: false);
        }

        DrawSplashes();

        if (_hookedIndex >= 0 && _hookedIndex < _fishes.Count)
            DrawFishBody(_fishes[_hookedIndex], isHooked: true);
    }

    private void DrawFishPlaques()
    {
        for (var i = 0; i < _fishes.Count; i++)
        {
            if (i != _hookedIndex)
                DrawFishPlaque(_fishes[i], isHooked: false);
        }

        if (_hookedIndex >= 0 && _hookedIndex < _fishes.Count)
            DrawFishPlaque(_fishes[_hookedIndex], isHooked: true);
    }

    private static float FishScale(SwimFish fish, bool isHooked) =>
        fish.Scale * (1f + (fish.HoverT * 0.06f) + (isHooked ? 0.07f : 0f));

    private Vector2 FishCenter(SwimFish fish)
    {
        var wiggleOffset = fish.WiggleTimer > 0f
            ? MathF.Sin(fish.WiggleTimer * 16f) * 9f * (fish.WiggleTimer / 0.55f) * Motion
            : 0f;

        return fish.Position + new Vector2(wiggleOffset, 0f);
    }

    private ToonSprite FishArt(SwimFish fish) =>
        fish.ArtScale > 0f ? StageArt?.Prop(fish.ArtId) ?? default : default;

    private void DrawFishBody(SwimFish fish, bool isHooked)
    {
        if (fish.Scale <= 0.01f)
            return;

        var isHinted = HintActive && fish.Option.IsCorrect && !isHooked;
        var alpha = fish.Alpha;
        var scale = FishScale(fish, isHooked);
        var center = FishCenter(fish);
        var dir = fish.Direction; // +1 swims right, -1 swims left

        var art = FishArt(fish);
        if (art.LogicalSize.X > 0f)
        {
            DrawArtFish(fish, art, center, scale, isHooked, isHinted);
            return;
        }

        var bodyRx = (fish.Width * 0.44f) * scale;
        var bodyRy = (fish.Height * 0.47f) * scale;
        var bodyCol = fish.BodyColor.WithAlpha(alpha);
        var finCol = fish.BodyColor.Darken(0.16f).WithAlpha(alpha);

        // Soft underwater shadow beneath fish
        if (!isHooked)
        {
            Raylib.DrawEllipseV(
                center + new Vector2(0, bodyRy + 7f),
                bodyRx * 0.78f,
                bodyRy * 0.22f,
                new Color(12, 54, 76, (int)(55 * alpha)));
        }

        // Golden shimmering hint outline
        if (isHinted || isHooked)
        {
            var pulse = Easing.SmoothPulse(Time, 5.5f);
            var glowCol = isHooked ? Theme.Green : Theme.Yellow;
            Raylib.DrawEllipseV(
                center,
                bodyRx + 10f + (pulse * 4f),
                bodyRy + 9f + (pulse * 4f),
                glowCol.WithAlpha(0.32f + (0.28f * pulse)));
            Raylib.DrawEllipseLinesV(
                center,
                bodyRx + 8f,
                bodyRy + 7f,
                glowCol.WithAlpha(0.85f));
        }

        // Wagging forked tail fin (on the back side: -dir)
        var tailWag = MathF.Sin((Time * (isHooked ? 15f : 7.5f)) + fish.Phase) * 9f * scale;
        var tailBase = center + new Vector2(-dir * (bodyRx * 0.88f), 0f);
        var tailTop = center + new Vector2(-dir * (bodyRx * 1.38f), (-bodyRy * 0.72f) + tailWag);
        var tailBot = center + new Vector2(-dir * (bodyRx * 1.38f), (bodyRy * 0.72f) + tailWag);
        var tailMid = center + new Vector2(-dir * (bodyRx * 1.18f), tailWag * 0.6f);
        DrawTriangleSafe(tailBase, tailTop, tailMid, finCol);
        DrawTriangleSafe(tailBase, tailMid, tailBot, finCol);

        // Dorsal top fin
        var d1 = center + new Vector2(-dir * (bodyRx * 0.32f), -bodyRy * 0.82f);
        var d2 = center + new Vector2(dir * (bodyRx * 0.22f), -bodyRy * 0.84f);
        var d3 = center + new Vector2(-dir * (bodyRx * 0.14f), -bodyRy * 1.24f);
        DrawTriangleSafe(d1, d2, d3, finCol);

        // Ventral bottom fin
        var v1 = center + new Vector2(-dir * (bodyRx * 0.22f), bodyRy * 0.80f);
        var v2 = center + new Vector2(dir * (bodyRx * 0.15f), bodyRy * 0.82f);
        var v3 = center + new Vector2(-dir * (bodyRx * 0.18f), bodyRy * 1.14f);
        DrawTriangleSafe(v1, v2, v3, finCol);

        // Main plump fish body
        Raylib.DrawEllipseV(center, bodyRx, bodyRy, bodyCol);
        Raylib.DrawEllipseLinesV(center, bodyRx, bodyRy, fish.BodyColor.Darken(0.28f).WithAlpha(alpha));

        // Subtle decorative scales & top sheen
        Raylib.DrawEllipseV(
            center + new Vector2(0, -bodyRy * 0.45f),
            bodyRx * 0.66f,
            bodyRy * 0.24f,
            Color.White.WithAlpha(0.24f * alpha));

        // Classic pescaria golden nose hook-ring at front of fish (+dir)
        var ringPos = GetFishNoseRing(fish);
        var ringCol = (isHinted || isHooked) ? Theme.Yellow : Theme.Hex(0xFFD15C);
        Raylib.DrawCircleLinesV(ringPos, 8.5f * scale, ringCol.WithAlpha(alpha));
        Raylib.DrawCircleLinesV(ringPos, 7f * scale, ringCol.Darken(0.18f).WithAlpha(alpha));

        // Expressive friendly eye near front of fish (+dir)
        var eyePos = center + new Vector2(dir * (bodyRx * 0.72f), -bodyRy * 0.22f);
        Raylib.DrawCircleV(eyePos, 8.5f * scale, Color.White.WithAlpha(alpha));
        Raylib.DrawCircleV(eyePos + new Vector2(dir * 2.2f * scale, 0f), 4.6f * scale, Theme.Text.WithAlpha(alpha));
        Raylib.DrawCircleV(eyePos + new Vector2(dir * 3.2f * scale, -2f * scale), 1.8f * scale, Color.White.WithAlpha(alpha));

        // Cute smile arc
        var smileCenter = center + new Vector2(dir * (bodyRx * 0.78f), bodyRy * 0.22f);
        Raylib.DrawCircleV(smileCenter, 2.5f * scale, fish.BodyColor.Darken(0.45f).WithAlpha(alpha));
    }

    // Peixe pintado (olha para a esquerda): espelhado quando nada para a direita, com um leve balanço
    private void DrawArtFish(SwimFish fish, ToonSprite art, Vector2 center, float scale, bool isHooked, bool isHinted)
    {
        var alpha = fish.Alpha;
        var dir = fish.Direction;
        var size = art.LogicalSize * (fish.ArtScale * scale);
        var half = size * 0.5f;

        if (!isHooked)
        {
            Raylib.DrawEllipseV(
                center + new Vector2(0, half.Y + 3f),
                half.X * 0.72f,
                half.Y * 0.16f,
                new Color(12, 54, 76, (int)(55 * alpha)));
        }

        if (isHinted || isHooked)
        {
            var pulse = Easing.SmoothPulse(Time, 5.5f);
            var glowCol = isHooked ? Theme.Green : Theme.Yellow;
            Raylib.DrawEllipseV(center, half.X + 8f + (pulse * 4f), half.Y + 6f + (pulse * 4f), glowCol.WithAlpha(0.35f + (0.28f * pulse)));
            Raylib.DrawEllipseLinesV(center, half.X + 6f, half.Y + 4f, glowCol.WithAlpha(0.9f));
        }

        var sway = MathF.Sin((Time * (isHooked ? 15f : 7.5f)) + fish.Phase) * 3f * Motion;
        var lift = isHooked ? -dir * 12f * MathF.Min(1f, fish.LiftProgress) : 0f;
        MiniGameStageArt.DrawFit(
            art,
            new Rectangle(center.X - half.X, center.Y - half.Y, size.X, size.Y),
            alpha,
            sway + lift,
            mirror: dir > 0f);

        // Argolinha dourada na boca, onde o anzol prende (como na pescaria de festa junina)
        var ringPos = GetFishNoseRing(fish);
        var ringCol = (isHinted || isHooked) ? Theme.Yellow : Theme.Hex(0xFFD15C);
        Raylib.DrawRing(ringPos, 4.5f * scale, 8f * scale, 0f, 360f, 20, ringCol.WithAlpha(alpha));
        Raylib.DrawCircleLinesV(ringPos, 8f * scale, ToonPalette.Ink.WithAlpha(0.75f * alpha));
        Raylib.DrawCircleLinesV(ringPos, 4.5f * scale, ToonPalette.Ink.WithAlpha(0.75f * alpha));
    }

    private void DrawFishPlaque(SwimFish fish, bool isHooked)
    {
        if (fish.Scale <= 0.01f)
            return;

        var eliminated = EliminatedOptionIds.Contains(fish.Option.Id);
        var isHinted = HintActive && fish.Option.IsCorrect && !isHooked;
        var alpha = fish.Alpha;
        var scale = FishScale(fish, isHooked);
        var center = FishCenter(fish);
        var dir = fish.Direction;

        // Reading target word — crisp, bold, dyslexia-spaced
        var word = Text.FormatReading(fish.Option.Text);
        var fontSize = word.Length >= 9 ? 22f : word.Length >= 7 ? 26f : 30f;

        // High-contrast cream word banner (ALWAYS horizontal left-to-right, NEVER flipped!)
        Rectangle bannerRect;
        if (FishArt(fish).LogicalSize.X > 0f)
        {
            // Na barriga do peixe pintado, um pouco para o lado da cauda, para o olho continuar visível
            var width = MathF.Max(112f * scale, Text.Measure(word, fontSize * MathF.Min(1f, scale), bold: true).X + 22f);
            var height = 40f * scale;
            bannerRect = new Rectangle(
                center.X - (width / 2f) - (dir * 14f * scale),
                center.Y + (8f * scale) - (height / 2f),
                width,
                height);
        }
        else
        {
            var bodyRx = (fish.Width * 0.44f) * scale;
            var bodyRy = (fish.Height * 0.47f) * scale;
            var bannerW = bodyRx * 1.38f;
            var bannerH = MathF.Max(42f * scale, bodyRy * 0.96f);
            bannerRect = new Rectangle(
                center.X - (bannerW / 2f) - (dir * 6f * scale),
                center.Y - (bannerH / 2f),
                bannerW,
                bannerH);
        }

        var bannerBorder = isHooked
            ? Theme.Green
            : isHinted
                ? Theme.Orange
                : fish.HoverT > 0.2f
                    ? Theme.Primary
                    : fish.BodyColor.Darken(0.25f);

        Raylib.DrawRectangleRounded(bannerRect, 0.42f, 10, Theme.Panel.WithAlpha(alpha));
        Raylib.DrawRectangleRoundedLinesEx(bannerRect, 0.42f, 10, (isHooked || isHinted) ? 3.5f : 2.5f, bannerBorder.WithAlpha(alpha));

        var textColor = isHooked
            ? DeepGreen
            : eliminated
                ? Theme.TextSoft.WithAlpha(alpha)
                : Theme.Text.WithAlpha(alpha);
        Text.DrawInRect(word, bannerRect, fontSize * MathF.Min(1f, scale), textColor, bold: true);
    }

    private void DrawFishingPoleAndHook()
    {
        // Wooden bamboo fishing rod curving gently from behind the instruction bar to the moving rod tip
        var rodAnchor = new Vector2(PoleBase.X + 44f, 152f);
        Raylib.DrawLineEx(rodAnchor, _rodTip, 7f, Theme.Wood.Darken(0.15f));
        Raylib.DrawLineEx(rodAnchor + new Vector2(0, -1.5f), _rodTip + new Vector2(0, -1.5f), 2.5f, Theme.Sand);
        Raylib.DrawCircleV(_rodTip, 5f, Theme.Yellow);

        // Fishing line from rod tip down to hook
        Raylib.DrawLineEx(_rodTip, _hookPos, 2.5f, Color.White.WithAlpha(0.88f));

        // Red-and-white cork bobber float partway along the line
        var bobberPos = Vector2.Lerp(_rodTip, _hookPos, 0.42f);
        var line = _hookPos - _rodTip;
        // A boia pintada tem a linha inclinada uns 19 graus: gira para acompanhar a linha de pesca
        var lineAngle = MathF.Atan2(line.X, MathF.Max(1f, line.Y)) * (180f / MathF.PI);
        if (!DrawPiece(StageArt?.Prop("mg_07_prop_bobber") ?? default, bobberPos, 0.36f, rotation: -19f - lineAngle))
        {
            Raylib.DrawCircleV(bobberPos, 9f, Color.White);
            Raylib.DrawCircleSector(bobberPos, 9f, 180f, 360f, 12, Theme.Red);
            Raylib.DrawCircleLinesV(bobberPos, 9f, Theme.Text.WithAlpha(0.45f));
        }

        // Cute golden J-hook at the bottom of the line
        if (!DrawPiece(StageArt?.Prop("mg_07_prop_hook") ?? default, _hookPos + new Vector2(-2f, 19f), 0.3f))
        {
            Raylib.DrawCircleV(_hookPos, 3.5f, Theme.Yellow);
            Raylib.DrawRing(_hookPos + new Vector2(0, 7f), 5.5f, 9f, 0f, 200f, 12, Theme.Yellow.Darken(0.12f));
        }
    }

    private Vector2 GetFishNoseRing(SwimFish fish)
    {
        if (fish.ArtScale > 0f && FishArt(fish).IsAlive)
            return fish.Position + new Vector2(fish.Direction * fish.NoseOffset * MathF.Max(0.2f, fish.Scale), 4f * fish.Scale);

        var bodyRx = fish.Width * 0.44f * MathF.Max(0.2f, fish.Scale);
        return fish.Position + new Vector2(fish.Direction * (bodyRx + 6f), 0f);
    }

    private static Rectangle GetFishHitRect(SwimFish fish) =>
        new(
            fish.Position.X - (fish.Width * 0.54f),
            fish.Position.Y - (fish.Height * 0.52f),
            fish.Width * 1.08f,
            fish.Height * 1.04f);

    private static void DrawTriangleSafe(Vector2 a, Vector2 b, Vector2 c, Color color)
    {
        // Raylib 2D triangles require negative cross-product (CCW visually in +Y-down screen space)
        var cross = ((b.X - a.X) * (c.Y - a.Y)) - ((b.Y - a.Y) * (c.X - a.X));
        if (cross > 0f)
            Raylib.DrawTriangle(a, c, b, color);
        else
            Raylib.DrawTriangle(a, b, c, color);
    }

    private sealed class SwimFish
    {
        public required ExerciseOption Option { get; init; }
        public Vector2 Position { get; set; }
        public float BaseLaneY { get; init; }
        public float Width { get; init; }
        public float Height { get; init; }
        public float Direction { get; set; }
        public float Speed { get; init; }
        public float Phase { get; init; }
        public Color BodyColor { get; init; }
        public required string ArtId { get; init; }
        public float ArtScale { get; init; }
        public float NoseOffset { get; init; }
        public float Alpha { get; set; }
        public float Scale { get; set; }
        public float HoverT { get; set; }
        public float WiggleTimer { get; set; }
        public float LiftProgress { get; set; }
    }
}
