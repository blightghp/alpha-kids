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

namespace AlphaKids.Game.MiniGames.Rimas;

/// <summary>
/// Minigame 4: Sapo da Lagoa (<see cref="ExerciseType.Rhyme"/>).
/// A friendly green tree frog sits on a lily pad in a tranquil Brazilian pond;
/// pre-readers can hear any candidate word via speaker badge or gentle hover, then tap a lily pad
/// to make the frog leap across the water!
/// </summary>
[MiniGame(ExerciseType.Rhyme)]
public sealed class RimasMiniGame : MiniGameBase
{
    private static readonly Vector2 StartPadPos = new(246f, 442f);

    private readonly List<LilyPadOption> _pads = [];
    private readonly List<WaterRipple> _ripples = [];

    private Vector2 _frogPos = StartPadPos;
    private Vector2 _frogStartPos = StartPadPos;
    private Vector2 _frogTargetPos = StartPadPos;
    private float _frogArcHeight;
    private float _frogLeapDuration = 0.52f;
    private float _frogLeapTimer;
    private bool _frogJumping;
    private bool _frogVictoryBounce;
    private bool _frogFacingRight = true;
    private LilyPadOption? _pendingLandingPad;

    private string? _hoveredPadId;
    private float _hoverTimer;
    private string? _lastHoverSpokenId;
    private string? _speakingOptionId;
    private float _speakingGlowTimer;
    private float _ambientRippleTimer;

    // Só para o desenho: onde o sapo pintado está sentado e as poses breves
    private LilyPadOption? _frogOnPad;
    private bool _returningFromWrong;
    private float _sadTimer;
    private float _splashTimer;
    private Vector2 _splashPos;
    private float _victoryTimer;
    private bool _showOptionPics;

    protected override int StageArtNumber => 4;

    protected override void OnStart()
    {
        _frogOnPad = null;
        _returningFromWrong = false;
        _sadTimer = 0f;
        _splashTimer = 0f;
        _victoryTimer = 0f;
        _pads.Clear();
        _ripples.Clear();

        _frogPos = StartPadPos;
        _frogStartPos = StartPadPos;
        _frogTargetPos = StartPadPos;
        _frogJumping = false;
        _frogVictoryBounce = false;
        _frogFacingRight = true;
        _pendingLandingPad = null;

        _hoveredPadId = null;
        _hoverTimer = 0f;
        _lastHoverSpokenId = null;
        _speakingOptionId = null;
        _speakingGlowTimer = 0f;
        _ambientRippleTimer = 0.6f;
        // Só mostra medalhões ilustrados nas opções quando TODAS as opções têm imagem (evita denunciar a resposta certa)
        _showOptionPics = Exercise.Options.Count > 0
            && Exercise.Options.All(o => !string.IsNullOrWhiteSpace(Services.LexiconIcons.ResolveWordKey(o.ImageKey, o.Text)));

        var count = Exercise.Options.Count;
        if (count == 0) return;

        var positions = ComputePadPositions(count);
        var radius = count >= 5 ? 78f : 84f;

        for (var i = 0; i < count; i++)
        {
            var opt = Exercise.Options[i];
            var pad = new LilyPadOption
            {
                Option = opt,
                BasePosition = positions[i],
                CurrentPosition = positions[i],
                Radius = radius,
                NotchAngleDeg = 25f + (i * 68f),
                Phase = (i * 1.35f) + 0.2f,
                EntryScale = 0f,
                HoverScale = 1f,
                Alpha = 1f,
            };
            _pads.Add(pad);

            var captured = pad;
            Timeline.Tween(
                duration: 0.45f,
                onStep: v => captured.EntryScale = v,
                ease: Easing.OutBack,
                delaySeconds: i * 0.06f);
        }
    }

    protected override void OnUpdate(float dt)
    {
        UpdateRipples(dt);

        _sadTimer = MathF.Max(0f, _sadTimer - dt);
        _splashTimer = MathF.Max(0f, _splashTimer - dt);
        if (_frogVictoryBounce)
            _victoryTimer += dt;

        if (_speakingGlowTimer > 0f)
        {
            _speakingGlowTimer = MathF.Max(0f, _speakingGlowTimer - dt);
            if (_speakingGlowTimer <= 0f)
                _speakingOptionId = null;
        }

        // Gentle ambient pond ripples (desativadas no Modo de Conforto Visual)
        if (Motion > 0f)
        {
            _ambientRippleTimer -= dt;
            if (_ambientRippleTimer <= 0f)
            {
                _ambientRippleTimer = 1.6f;
                var rx = 180f + ((float)Services.Random.NextDouble() * 920f);
                var ry = 250f + ((float)Services.Random.NextDouble() * 290f);
                SpawnRipple(new Vector2(rx, ry), 58f, 1.8f);
            }
        }

        UpdateFrog(dt);
        UpdatePads(dt);
    }

    private void UpdateRipples(float dt)
    {
        for (var i = _ripples.Count - 1; i >= 0; i--)
        {
            var r = _ripples[i];
            r.Elapsed += dt;
            if (r.Elapsed >= r.Duration)
                _ripples.RemoveAt(i);
            else
                _ripples[i] = r;
        }
    }

    private void UpdateFrog(float dt)
    {
        if (!_frogJumping) return;

        _frogLeapTimer += dt;
        var t = Math.Clamp(_frogLeapTimer / _frogLeapDuration, 0f, 1f);
        var linear = Vector2.Lerp(_frogStartPos, _frogTargetPos, Easing.InOutQuad(t));
        var arc = MathF.Sin(t * MathF.PI) * _frogArcHeight;
        _frogPos = new Vector2(linear.X, linear.Y - arc);

        if (t < 1f) return;

        _frogJumping = false;
        _frogPos = _frogTargetPos;
        SpawnRipple(_frogTargetPos, 115f, 0.9f);
        Particles.BurstBubbles(_frogTargetPos, Theme.Sky.Lighten(0.25f), 10);
        _splashTimer = 0.55f;
        _splashPos = _frogTargetPos + new Vector2(0f, 24f);

        if (_pendingLandingPad is { } pad)
        {
            _pendingLandingPad = null;
            if (pad.Option.IsCorrect)
            {
                _frogVictoryBounce = true;
                Particles.BurstSparkles(pad.CurrentPosition, Theme.Yellow, count: 18, spread: 130f);
                RecordCorrect(pad.CurrentPosition);
            }
            else
            {
                pad.WobbleTimer = 0.55f;
                pad.IsSubmerging = true;
                var revealed = RecordWrong(pad.Option.Text, pad.Option.Id);
                if (!revealed)
                {
                    _returningFromWrong = true;
                    // Gently hop back to starting lily pad
                    Timeline.After(0.22f, () => StartFrogLeap(StartPadPos, arcHeight: 85f, duration: 0.38f, targetPad: null));
                }
            }
        }
        else
        {
            _frogFacingRight = true;
            if (_returningFromWrong)
            {
                _returningFromWrong = false;
                _sadTimer = 1.1f;
            }
        }
    }

    private void UpdatePads(float dt)
    {
        string? currentHoveredId = null;

        for (var i = 0; i < _pads.Count; i++)
        {
            var pad = _pads[i];
            var eliminated = EliminatedOptionIds.Contains(pad.Option.Id);

            var bobY = MathF.Sin((Time * 1.8f) + pad.Phase) * 4.5f * Motion;
            var bobX = MathF.Cos((Time * 1.1f) + pad.Phase) * 2.5f * Motion;
            var wobbleX = 0f;
            if (pad.WobbleTimer > 0f)
            {
                pad.WobbleTimer = MathF.Max(0f, pad.WobbleTimer - dt);
                wobbleX = MathF.Sin(pad.WobbleTimer * 16f) * 8f * (pad.WobbleTimer / 0.55f) * Motion;
            }

            if (pad.IsSubmerging)
            {
                pad.Alpha = MathF.Max(0.18f, pad.Alpha - (dt * 1.35f));
                pad.SubmergeScale = MathF.Max(0.76f, pad.SubmergeScale - (dt * 0.45f));
            }

            pad.CurrentPosition = pad.BasePosition + new Vector2(bobX + wobbleX, bobY);

            var interactive = !IsCompleting && !_frogJumping && !eliminated && !pad.IsSubmerging && pad.EntryScale > 0.65f;
            var speakerCenter = GetPadSpeakerPos(pad);
            var speakerHover = interactive && Input.IsHoverCircle(speakerCenter, 26f);

            // Check speaker badge click FIRST so child can listen to any candidate word before choosing!
            if (interactive && Input.ClickedInCircle(speakerCenter, 26f))
            {
                SpeakOption(pad);
                continue;
            }

            var padHover = interactive && !speakerHover && Input.IsHoverCircle(pad.CurrentPosition, pad.Radius);
            pad.IsHovered = padHover || speakerHover;

            var targetHover = padHover ? 1.07f : 1.0f;
            pad.HoverScale += (targetHover - pad.HoverScale) * MathF.Min(1f, dt * 13f);

            if (padHover)
                currentHoveredId = pad.Option.Id;

            if (interactive && Input.ClickedInCircle(pad.CurrentPosition, pad.Radius))
            {
                StartFrogLeap(pad.CurrentPosition, arcHeight: 132f, duration: 0.52f, targetPad: pad);
            }
        }

        // Pre-reader accessibility: hover > 0.45s speaks the option word gently without interrupting praise
        if (currentHoveredId is not null && !IsCompleting && !_frogJumping)
        {
            if (currentHoveredId == _hoveredPadId)
            {
                _hoverTimer += dt;
                if (_hoverTimer >= 0.45f && _lastHoverSpokenId != currentHoveredId && !Services.Speech.IsSpeaking)
                {
                    // Copiada para a lambda não capturar a variável do método, o que alocaria um objeto em todo quadro
                    var hoveredId = currentHoveredId;
                    var pad = _pads.Find(p => p.Option.Id == hoveredId);
                    if (pad is not null)
                    {
                        _lastHoverSpokenId = currentHoveredId;
                        SpeakOption(pad, playClick: false);
                    }
                }
            }
            else
            {
                _hoveredPadId = currentHoveredId;
                _hoverTimer = 0f;
            }
        }
        else
        {
            _hoveredPadId = null;
            _hoverTimer = 0f;
            _lastHoverSpokenId = null;
        }
    }

    private void SpeakOption(LilyPadOption pad, bool playClick = true)
    {
        if (playClick) Services.Sfx.Play(SfxId.Click);
        var speech = !string.IsNullOrWhiteSpace(pad.Option.Speech)
            ? pad.Option.Speech
            : pad.Option.Text.ToLowerInvariant();
        Services.Speech.Speak(speech, interrupt: true);
        _speakingOptionId = pad.Option.Id;
        _speakingGlowTimer = 1.1f;
        SpawnRipple(pad.CurrentPosition, pad.Radius + 24f, 0.7f);
    }

    private void StartFrogLeap(Vector2 target, float arcHeight, float duration, LilyPadOption? targetPad)
    {
        _frogStartPos = _frogPos;
        _frogTargetPos = target;
        _frogArcHeight = arcHeight;
        _frogLeapDuration = duration;
        _frogLeapTimer = 0f;
        _frogJumping = true;
        _frogFacingRight = target.X >= _frogStartPos.X;
        _pendingLandingPad = targetPad;
        _frogOnPad = targetPad;
        _sadTimer = 0f;

        Services.Sfx.Play(SfxId.Splash);
        SpawnRipple(_frogStartPos, 95f, 0.85f);
        Particles.BurstBubbles(_frogStartPos, Theme.Sky.Lighten(0.3f), 10);
    }

    protected override Vector2? GetHintTargetPosition()
    {
        foreach (var p in _pads)
        {
            if (p.Option.IsCorrect && !p.IsSubmerging && !EliminatedOptionIds.Contains(p.Option.Id))
                return p.CurrentPosition;
        }

        return null;
    }

    protected override void OnRevealAnswer()
    {
        foreach (var p in _pads)
        {
            if (p.Option.IsCorrect)
            {
                StartFrogLeap(p.CurrentPosition, arcHeight: 120f, duration: 0.45f, targetPad: null);
                _frogOnPad = p;
                _frogVictoryBounce = true;
                Particles.BurstSparkles(p.CurrentPosition, Theme.Yellow, count: 22, spread: 135f);
            }
            else
            {
                p.IsSubmerging = true;
            }
        }
    }

    protected override void OnDraw()
    {
        DrawPondScenery();
        DrawInstructionBar();
        DrawReferenceWordCard();
        DrawStartLilyPad();

        foreach (var pad in _pads)
            DrawOptionLilyPad(pad);

        DrawFrog();
        DrawPondEffects();
    }

    // Lagoa 100% pintada (mg_polish: bacia em aquarela/cáusticas + tronco + mourões + vitórias-régias e taboas)
    private void DrawPaintedPond(MiniGameStageArt art)
    {
        var basin = art.Prop("mg_04_pond_basin");
        if (basin.IsAlive)
        {
            MiniGameStageArt.DrawFit(basin, new Rectangle(32f, 178f, 1216f, 456f));
            MiniGameStageArt.DrawStanding(art.Prop("mg_04_scenery_log"), new Vector2(182f, 598f), 84f);
            MiniGameStageArt.DrawStanding(art.Prop("mg_04_scenery_rope_posts"), new Vector2(1078f, 294f), 96f);
        }
        else
        {
            var center = new Vector2(640f, 404f);
            var ink = ToonPalette.Ink;
            var grass = new Color((byte)96, (byte)142, (byte)62, (byte)255);
            var grassLight = new Color((byte)126, (byte)170, (byte)74, (byte)255);

            for (var i = 0; i < 64; i++)
                Raylib.DrawCircleV(BankPoint(center, i), BankTuft(i) + 4f, ink);
            DrawSmoothEllipse(center, 604f, 222f, ink);
            for (var i = 0; i < 64; i++)
                Raylib.DrawCircleV(BankPoint(center, i), BankTuft(i), grass);
            DrawSmoothEllipse(center, 600f, 218f, grass);
            for (var i = 1; i < 64; i += 4)
                Raylib.DrawCircleV(BankPoint(center, i), BankTuft(i) * 0.5f, grassLight);

            DrawSmoothEllipse(center, 582f, 204f, new Color((byte)196, (byte)158, (byte)104, (byte)255));
            DrawSmoothEllipse(center, 568f, 193f, new Color((byte)52, (byte)132, (byte)146, (byte)255));
            DrawSmoothEllipse(center + new Vector2(0f, -6f), 544f, 176f, new Color((byte)72, (byte)160, (byte)170, (byte)255));
            DrawSmoothEllipse(new Vector2(624f, 388f), 436f, 128f, new Color((byte)104, (byte)186, (byte)190, (byte)150));

            for (var i = 0; i < 6; i++)
            {
                var sx = 350f + (i * 135f) + (MathF.Sin((Time * 1.4f) + i) * 14f * Motion);
                var sy = 250f + ((i % 3) * 115f);
                Raylib.DrawEllipseV(new Vector2(sx, sy), 34f, 4f, Color.White.WithAlpha(0.28f));
            }
        }

        var ripple = art.Prop("mg_04_vfx_ripple");
        foreach (var r in _ripples)
        {
            var t = Math.Clamp(r.Elapsed / r.Duration, 0f, 1f);
            var width = MathF.Min(150f, 2f * Easing.Lerp(14f, r.MaxRadius, Easing.OutQuad(t)));
            var box = new Rectangle(r.Center.X - (width / 2f), r.Center.Y - (width * 0.22f), width, width * 0.44f);
            if (!MiniGameStageArt.DrawFit(ripple, box, (1f - t) * 0.85f))
                Raylib.DrawEllipseLinesV(r.Center, width / 2f, width * 0.31f, Color.White.WithAlpha((1f - t) * 0.55f));
        }

        MiniGameStageArt.DrawStanding(art.Prop("mg_04_scenery_water_lilies"), new Vector2(462f, 648f), 96f);
        MiniGameStageArt.DrawStanding(art.Prop("mg_04_scenery_cattails"), new Vector2(1194f, 640f), 156f);
    }

    private static Vector2 BankPoint(Vector2 center, int i)
    {
        var a = i * MathF.Tau / 64f;
        return center + new Vector2(MathF.Cos(a) * 598f, MathF.Sin(a) * 216f);
    }

    private static float BankTuft(int i) => 11f + ((i * 7) % 3 * 4f);

    // Elipse grande sem facetas (o DrawEllipse do Raylib usa só 36 lados)
    private static void DrawSmoothEllipse(Vector2 center, float rx, float ry, Color color)
    {
        Rlgl.PushMatrix();
        Rlgl.Translatef(center.X, center.Y, 0f);
        Rlgl.Scalef(1f, ry / rx, 1f);
        Raylib.DrawCircleSector(Vector2.Zero, rx, 0f, 360f, 120, color);
        Rlgl.PopMatrix();
    }

    // Respingo do pouso, brilhos da comemoração e a libélula
    private void DrawPondEffects()
    {
        if (StageArt is not { } art) return;

        if (_frogVictoryBounce && !_frogJumping && _frogOnPad is { } pad && _victoryTimer < 2f)
            art.Prop("mg_04_vfx_sparkles").Draw(pad.CurrentPosition + new Vector2(76f, -92f), 1f, Time * 30f * Motion, Color.White.WithAlpha(1f - (_victoryTimer / 2f)));

        var flight = Time * Motion;
        var at = new Vector2(1186f + (MathF.Sin(flight * 0.9f) * 22f), 226f + (MathF.Sin(flight * 2.3f) * 9f));
        art.Prop("mg_04_prop_dragonfly").Draw(at, 0.95f, MathF.Sin(flight * 1.7f) * 8f, Color.White);
    }

    // Coroa de água do pouso; fica atrás do sapo e nunca por cima das palavras
    private void DrawSplash()
    {
        if (_splashTimer <= 0f || StageArt is not { } art) return;

        var k = 1f - (_splashTimer / 0.55f);
        art.Prop("mg_04_vfx_splash_crown").Draw(_splashPos + new Vector2(0f, 8f), Easing.Lerp(0.7f, 1.1f, Easing.OutCubic(k)), 0f, Color.White.WithAlpha(1f - (k * k)));
    }

    private void DrawPondScenery()
    {
        if (StageArt is { HasProps: true } art && art.Prop("mg_04_scenery_water_lilies").IsAlive)
        {
            DrawPaintedPond(art);
            return;
        }

        // Lush grassy pond bank rim
        Raylib.DrawEllipseV(new Vector2(640f, 396f), 618f, 224f, Theme.Forest.WithAlpha(0.55f));
        // Deep calm pond water
        Raylib.DrawEllipseV(new Vector2(640f, 396f), 594f, 206f, Theme.Sea.Darken(0.16f));
        Raylib.DrawEllipseV(new Vector2(640f, 390f), 564f, 188f, Theme.Sea);
        Raylib.DrawEllipseV(new Vector2(620f, 376f), 450f, 138f, Theme.Sea.Lighten(0.14f).WithAlpha(0.55f));

        // Gentle sunlit water shimmer streaks
        for (var i = 0; i < 6; i++)
        {
            var sx = 350f + (i * 135f) + (MathF.Sin((Time * 1.4f) + i) * 14f);
            var sy = 250f + ((i % 3) * 115f);
            Raylib.DrawEllipseV(new Vector2(sx, sy), 34f, 5f, Color.White.WithAlpha(0.20f));
        }

        // Expanding water ripples
        foreach (var r in _ripples)
        {
            var t = Math.Clamp(r.Elapsed / r.Duration, 0f, 1f);
            var radius = Easing.Lerp(14f, r.MaxRadius, Easing.OutQuad(t));
            var alpha = (1f - t) * 0.55f;
            Raylib.DrawEllipseLinesV(r.Center, radius, radius * 0.62f, Color.White.WithAlpha(alpha));
        }

        // Decorative floating pink lotus blossoms along pond edges
        DrawLotusBlossom(new Vector2(118f, 360f), 0.9f, Theme.Pink);
        DrawLotusBlossom(new Vector2(442f, 535f), 0.85f, Theme.Pink.Lighten(0.12f));
        DrawLotusBlossom(new Vector2(1152f, 392f), 0.92f, Theme.Pink);
        DrawLotusBlossom(new Vector2(460f, 232f), 0.78f, Theme.Yellow.Lighten(0.25f));
    }

    private void DrawReferenceWordCard()
    {
        var card = new Rectangle(82f, 182f, 330f, 114f);
        LessonHudKit.DrawToonReadingCard(card, highlighted: HintActive);

        var refPicKey = Services.LexiconIcons.ResolveWordKey(Exercise.ImageKey, Exercise.PromptText ?? Exercise.Focus);
        var hasPicture = !string.IsNullOrWhiteSpace(refPicKey);
        var displayWord = Text.FormatReading(Exercise.PromptText ?? Exercise.Focus);

        if (hasPicture)
        {
            var picPos = new Vector2(138f, 239f);
            Raylib.DrawCircleV(picPos, 41f, Theme.Background);
            Raylib.DrawCircleLinesV(picPos, 41f, Theme.Sea.WithAlpha(0.6f));
            IconLibrary.Draw(refPicKey, picPos, 76f, Time);

            var wordCenter = new Vector2(262f, 239f);
            var fontSize = displayWord.Length >= 8 ? 24f : 32f;
            var measured = Text.Measure(displayWord, fontSize, bold: true).X;
            if (measured > 152f)
                fontSize *= 152f / measured;
            if (Exercise.PromptSyllables.Count > 0 && ShowSyllableColors)
                Text.DrawSyllablesCentered(Exercise.PromptSyllables, wordCenter, fontSize, true, Theme.Text, bold: true);
            else
                Text.DrawCentered(displayWord, wordCenter, fontSize, Theme.Text, bold: true);

            var muted = !Services.Speech.Enabled;
            if (Widgets.SpeakerButton(new Vector2(374f, 239f), 26f, Services.Speech.IsSpeaking, Time, Theme.Primary, muted: muted))
            {
                if (muted) Services.ToggleNarration();
                ReplayAudio();
            }
        }
        else
        {
            var wordCenter = new Vector2(215f, 239f);
            var fontSize = displayWord.Length >= 8 ? 30f : 38f;
            if (Exercise.PromptSyllables.Count > 0 && ShowSyllableColors)
                Text.DrawSyllablesCentered(Exercise.PromptSyllables, wordCenter, fontSize, true, Theme.Text, bold: true);
            else
                Text.DrawCentered(displayWord, wordCenter, fontSize, Theme.Text, bold: true);

            var muted = !Services.Speech.Enabled;
            if (Widgets.SpeakerButton(new Vector2(368f, 239f), 28f, Services.Speech.IsSpeaking, Time, Theme.Primary, muted: muted))
            {
                if (muted) Services.ToggleNarration();
                ReplayAudio();
            }
        }
    }

    private bool FrogIdleAtStart => !_frogJumping && _frogOnPad is null;

    private void DrawStartLilyPad()
    {
        var bobY = MathF.Sin(Time * 1.9f) * 3.5f * Motion;
        var blank = StageArt?.Prop("mg_04_lilypad_blank") ?? default;
        var host = StageArt?.Prop("mg_04_host_frog_lilypad") ?? default;
        if (blank.IsAlive && host.IsAlive)
        {
            // Com o sapo pintado parado, a folha dele já vem no desenho
            if (!FrogIdleAtStart || _sadTimer > 0f)
                blank.Draw(StartPadPos + new Vector2(0f, 40f + bobY), 1.2f, 0f, Color.White);
            if (FrogIdleAtStart)
                DrawSplash();
            return;
        }

        DrawLilyPadBase(StartPadPos + new Vector2(0, bobY), 88f, notchDeg: 150f, alpha: 1f, highlight: false);
    }

    private void DrawOptionLilyPad(LilyPadOption pad)
    {
        var scale = pad.EntryScale * pad.HoverScale * pad.SubmergeScale;
        if (scale <= 0.05f) return;

        var pos = pad.CurrentPosition;
        var r = pad.Radius * scale;
        var alpha = pad.Alpha;
        var isHinted = (HintActive || RevealedAnswer) && pad.Option.IsCorrect;
        var isSpeaking = _speakingOptionId == pad.Option.Id && _speakingGlowTimer > 0f;

        var optPicKey = Services.LexiconIcons.ResolveWordKey(pad.Option.ImageKey, pad.Option.Text);
        var hasPic = _showOptionPics && !string.IsNullOrWhiteSpace(optPicKey);
        var padArt = StageArt?.Prop(hasPic ? "mg_04_lilypad_word" : "mg_04_lilypad_blank") ?? default;
        var painted = padArt.IsAlive;
        // A folha pintada é oval: o brilho acompanha
        var squash = painted ? 0.8f : 1f;
        var haloPos = pos + new Vector2(0f, painted && !hasPic ? 6f * scale : 0f);

        // Shimmering golden lotus halo on hint / reveal (estático no Modo de Conforto Visual)
        if (isHinted)
        {
            var animT = Time * Motion;
            var pulse = Motion > 0f ? Easing.SmoothPulse(Time, 5.2f) : 0.45f;
            Raylib.DrawEllipseV(haloPos, r + 18f + (pulse * 8f), (r + 18f + (pulse * 8f)) * squash, Theme.Yellow.WithAlpha(0.35f * alpha));
            Raylib.DrawEllipseV(haloPos, r + 8f + (pulse * 5f), (r + 8f + (pulse * 5f)) * squash, Theme.Yellow.WithAlpha(0.32f * alpha));

            var sparkle = StageArt?.Vfx.Sparkle ?? default;
            for (var s = 0; s < 6; s++)
            {
                var ang = (animT * 1.4f) + (s * MathF.PI / 3f);
                var sp = haloPos + new Vector2(MathF.Cos(ang) * (r + 16f), MathF.Sin(ang) * (r + 16f) * squash);
                var size = 9f + (pulse * 4f);
                if (!MiniGameStageArt.DrawFit(sparkle, new Rectangle(sp.X - size, sp.Y - size, size * 2f, size * 2f), alpha, animT * 60f))
                    Shapes.DrawSparkle(sp, size, Theme.Yellow.WithAlpha(alpha), animT * 60f);
            }
        }
        else if (pad.IsHovered)
        {
            Raylib.DrawEllipseV(haloPos, r + 9f, (r + 9f) * squash, Color.White.WithAlpha(0.45f * alpha));
        }

        if (painted)
        {
            // A folha sem medalhão é um pouco esticada na vertical para ter presença sob a palavra
            var padScale = (pad.Radius / 73f) * scale;
            padArt.Draw(haloPos, new Vector2(padScale, hasPic ? padScale : padScale * 1.18f), 0f, Color.White.WithAlpha(alpha));
        }
        else
            DrawLilyPadBase(pos, r, pad.NotchAngleDeg, alpha, highlight: isHinted);

        // Option picture & dyslexia-friendly word pill
        var word = Text.FormatReading(pad.Option.Text);

        if (hasPic)
        {
            var picPos = pos + new Vector2(0, -22f * scale);
            Raylib.DrawCircleV(picPos, 33f * scale, Theme.Panel.WithAlpha(0.92f * alpha));
            IconLibrary.Draw(optPicKey, picPos, 60f * scale, Time * Motion);
        }

        // O sapo pintado que pousou fica sobre a figura e atrás da palavra, que continua legível
        if (_frogOnPad == pad && !_frogJumping)
        {
            DrawSplash();
            DrawLandedFrog(pos, scale);
        }

        if (hasPic)
        {
            var fontSize = (word.Length >= 8 ? 20f : 24f) * scale;
            var pillW = MathF.Max(104f * scale, Text.Measure(word, fontSize, bold: true).X + (24f * scale));
            var pillH = 38f * scale;
            var pill = new Rectangle(pos.X - (pillW / 2f), pos.Y + (14f * scale), pillW, pillH);

            Raylib.DrawRectangleRounded(pill, 0.5f, 8, Theme.Panel.WithAlpha(0.96f * alpha));
            Raylib.DrawRectangleRoundedLinesEx(pill, 0.5f, 8, 2.5f, (isHinted ? Theme.Orange : Theme.Forest).WithAlpha(alpha));
            Text.DrawInRect(word, pill, fontSize, Theme.Text.WithAlpha(alpha), bold: true);
        }
        else
        {
            var fontSize = (word.Length >= 8 ? 24f : word.Length >= 6 ? 28f : 32f) * scale;
            var pillW = MathF.Max(118f * scale, Text.Measure(word, fontSize, bold: true).X + (28f * scale));
            var pillH = 48f * scale;
            var pill = new Rectangle(pos.X - (pillW / 2f), pos.Y - (pillH / 2f), pillW, pillH);

            Raylib.DrawRectangleRounded(pill, 0.5f, 8, Theme.Panel.WithAlpha(0.96f * alpha));
            Raylib.DrawRectangleRoundedLinesEx(pill, 0.5f, 8, 2.5f, (isHinted ? Theme.Orange : Theme.Forest).WithAlpha(alpha));
            Text.DrawInRect(word, pill, fontSize, Theme.Text.WithAlpha(alpha), bold: true);
        }

        // Small speaker badge on upper-right rim so pre-readers can hear each option
        if (!pad.IsSubmerging && !EliminatedOptionIds.Contains(pad.Option.Id))
        {
            var spPos = GetPadSpeakerPos(pad);
            var spHover = !IsCompleting && !_frogJumping && Input.IsHoverCircle(spPos, 24f);
            var spRadius = spHover ? 25f : 22f;
            var spColor = isSpeaking ? Theme.Orange : Theme.Primary;

            if (isSpeaking)
                Raylib.DrawCircleV(spPos, spRadius + 6f + (MathF.Sin(Time * 10f) * 3f * Motion), Theme.Yellow.WithAlpha(0.45f));

            Raylib.DrawCircleV(spPos + new Vector2(0, 3f), spRadius, Theme.Shadow);
            Raylib.DrawCircleV(spPos, spRadius, spColor.WithAlpha(alpha));
            Raylib.DrawCircleLinesV(spPos, spRadius, Color.White.WithAlpha(0.85f * alpha));
            Shapes.DrawSpeakerIcon(spPos, spRadius * 1.1f, Color.White.WithAlpha(alpha), isSpeaking, Time);
        }
    }

    private static void DrawLilyPadBase(Vector2 pos, float radius, float notchDeg, float alpha, bool highlight)
    {
        var padGreen = highlight ? Theme.Green.Lighten(0.08f) : Theme.Hex(0x36A853);
        var padRim = highlight ? Theme.Yellow : Theme.Forest.Darken(0.18f);

        // Soft shadow in water
        Raylib.DrawCircleV(pos + new Vector2(4f, 8f), radius, Theme.Sea.Darken(0.42f).WithAlpha(0.45f * alpha));

        // Vitória-régia pad with iconic V-notch sector cutout
        var startAngle = notchDeg + 16f;
        var endAngle = notchDeg + 344f;
        Raylib.DrawCircleSector(pos, radius, startAngle, endAngle, 28, padGreen.WithAlpha(alpha));
        Raylib.DrawRing(pos, radius - 4f, radius, startAngle, endAngle, 28, padRim.WithAlpha(alpha));

        // Subtle radial leaf veins
        var veinCol = Theme.Green.Lighten(0.24f).WithAlpha(0.45f * alpha);
        for (var v = 0; v < 6; v++)
        {
            var deg = startAngle + 28f + (v * 52f);
            if (deg >= endAngle - 16f) continue;
            var rad = deg * MathF.PI / 180f;
            var outer = pos + new Vector2(MathF.Cos(rad), MathF.Sin(rad)) * (radius * 0.82f);
            Raylib.DrawLineEx(pos, outer, 2f, veinCol);
        }
    }

    private void DrawLotusBlossom(Vector2 pos, float scale, Color petalColor)
    {
        var sway = MathF.Sin((Time * 1.6f) + (pos.X * 0.02f)) * 3f;
        var c = pos + new Vector2(sway, 0);

        Raylib.DrawCircleV(c + new Vector2(0, 4f), 20f * scale, Theme.Forest.WithAlpha(0.8f));
        for (var i = 0; i < 6; i++)
        {
            var a = (i * MathF.PI / 3f) + (MathF.Sin(Time) * 0.05f);
            var p = c + new Vector2(MathF.Cos(a) * 11f * scale, MathF.Sin(a) * 8f * scale);
            Raylib.DrawCircleV(p, 9f * scale, i % 2 == 0 ? petalColor : petalColor.Lighten(0.2f));
        }

        Raylib.DrawCircleV(c, 6f * scale, Theme.Yellow);
    }

    // Sapo sentado numa vitória-régia: comemora na certa, fica um instante tristinho na errada
    private void DrawLandedFrog(Vector2 pos, float scale)
    {
        if (StageArt is not { } art) return;
        var host = art.Prop("mg_04_host_frog_lilypad");
        if (!host.IsAlive) return; // sem o sapo pintado, vale o vetorial

        var correct = _frogOnPad is { Option.IsCorrect: true };
        var pose = art.Prop(correct ? "mg_04_pose_frog_land_splash" : "mg_04_pose_frog_sad");
        if (!pose.IsAlive) pose = host;
        var hop = _frogVictoryBounce ? -MathF.Abs(MathF.Sin(Time * 8.5f)) * 14f * Motion : 0f;
        MiniGameStageArt.DrawStanding(pose, pos + new Vector2(0f, (28f * scale) + hop), (correct ? 168f : 140f) * scale);
    }

    // Sapo pintado fora das folhas das opções (pulando ou parado na folha inicial)
    private bool DrawPaintedFrog()
    {
        var host = StageArt?.Prop("mg_04_host_frog_lilypad") ?? default;
        if (!host.IsAlive) return false;

        if (_frogJumping)
        {
            var ground = Vector2.Lerp(_frogStartPos, _frogTargetPos, Math.Clamp(_frogLeapTimer / _frogLeapDuration, 0f, 1f));
            Raylib.DrawEllipseV(ground + new Vector2(0, 26f), 34f, 10f, Theme.Shadow.WithAlpha(0.32f));
            var jump = StageArt!.Prop("mg_04_pose_frog_jump");
            if (!jump.IsAlive) jump = host;
            MiniGameStageArt.DrawStanding(jump, _frogPos + new Vector2(0f, 38f), 100f, mirror: !_frogFacingRight);
            return true;
        }

        if (_frogOnPad is not null) return true;

        var bobY = MathF.Sin(Time * 1.9f) * 3.5f * Motion;
        var feet = StartPadPos + new Vector2(0f, 58f + bobY);
        if (_sadTimer > 0f && MiniGameStageArt.DrawStanding(StageArt!.Prop("mg_04_pose_frog_sad"), feet, 146f))
            return true;

        var breathe = MathF.Sin(Time * 3.4f) * 2f * Motion;
        MiniGameStageArt.DrawStanding(host, feet, 154f + breathe);
        return true;
    }

    private void DrawFrog()
    {
        if (DrawPaintedFrog()) return;

        // Shadow on water / lily pad below frog
        var groundPos = _frogJumping
            ? Vector2.Lerp(_frogStartPos, _frogTargetPos, Math.Clamp(_frogLeapTimer / _frogLeapDuration, 0f, 1f))
            : _frogPos;
        var heightAboveGround = MathF.Max(0f, groundPos.Y - _frogPos.Y);
        var shadowScale = Math.Clamp(1f - (heightAboveGround / 220f), 0.45f, 1f);
        Raylib.DrawEllipseV(groundPos + new Vector2(0, 18f), 34f * shadowScale, 12f * shadowScale, Theme.Shadow.WithAlpha(0.32f));

        // Joyful victory ribbit bounce or calm idle breathing
        var victoryHop = _frogVictoryBounce && Motion > 0f ? -MathF.Abs(MathF.Sin(Time * 8.5f)) * 22f : 0f;
        var breathe = _frogJumping ? 0f : MathF.Sin(Time * 3.4f) * 2.5f * Motion;
        var stretchY = _frogJumping ? 1.15f : 1f;
        var squashX = _frogJumping ? 0.88f : 1f + (breathe * 0.015f);
        var dir = _frogFacingRight ? 1f : -1f;

        var c = _frogPos + new Vector2(0, -10f + victoryHop + (breathe * 0.4f));
        var frogGreen = Theme.Hex(0x47C95B);
        var frogDark = Theme.Hex(0x2B943D);
        var bellyCream = Theme.Hex(0xE9F7C5);

        // Hind legs (stretched back mid-leap, tucked snugly when sitting)
        if (_frogJumping)
        {
            Raylib.DrawLineEx(c + new Vector2(-14f * dir, 14f), c + new Vector2(-34f * dir, 34f), 9f, frogDark);
            Raylib.DrawLineEx(c + new Vector2(8f * dir, 16f), c + new Vector2(-12f * dir, 38f), 9f, frogDark);
            Raylib.DrawCircleV(c + new Vector2(-36f * dir, 36f), 6f, frogGreen);
            Raylib.DrawCircleV(c + new Vector2(-14f * dir, 40f), 6f, frogGreen);
        }
        else
        {
            Raylib.DrawEllipseV(c + new Vector2(-26f, 16f), 16f, 12f, frogDark);
            Raylib.DrawEllipseV(c + new Vector2(26f, 16f), 16f, 12f, frogDark);
            Raylib.DrawEllipseV(c + new Vector2(-32f, 24f), 12f, 6f, frogGreen);
            Raylib.DrawEllipseV(c + new Vector2(32f, 24f), 12f, 6f, frogGreen);
        }

        // Plump frog body & cream belly
        Raylib.DrawEllipseV(c + new Vector2(0, 4f), 32f * squashX, 26f * stretchY, frogGreen);
        Raylib.DrawEllipseV(c + new Vector2(2f * dir, 10f), 21f * squashX, 16f * stretchY, bellyCream);
        Raylib.DrawEllipseLinesV(c + new Vector2(0, 4f), 32f * squashX, 26f * stretchY, frogDark);

        // Cute front paws
        Raylib.DrawCircleV(c + new Vector2(-14f, 24f), 6f, frogGreen);
        Raylib.DrawCircleV(c + new Vector2(14f, 24f), 6f, frogGreen);

        // Big expressive bulbous frog eyes (blink periodically!)
        var isBlinking = !_frogJumping && (RealTime % 3.8f) > 3.66f;
        var leftEye = c + new Vector2(-13f, -20f);
        var rightEye = c + new Vector2(13f, -20f);

        Raylib.DrawCircleV(leftEye, 13f, frogGreen);
        Raylib.DrawCircleV(rightEye, 13f, frogGreen);
        Raylib.DrawCircleV(leftEye, 9.5f, Color.White);
        Raylib.DrawCircleV(rightEye, 9.5f, Color.White);

        if (isBlinking)
        {
            Raylib.DrawLineEx(leftEye + new Vector2(-6f, 0), leftEye + new Vector2(6f, 0), 3f, Theme.Text);
            Raylib.DrawLineEx(rightEye + new Vector2(-6f, 0), rightEye + new Vector2(6f, 0), 3f, Theme.Text);
        }
        else
        {
            var pupilOffset = new Vector2(2.5f * dir, -1f);
            Raylib.DrawCircleV(leftEye + pupilOffset, 4.8f, Theme.Text);
            Raylib.DrawCircleV(rightEye + pupilOffset, 4.8f, Theme.Text);
            Raylib.DrawCircleV(leftEye + pupilOffset + new Vector2(-1.5f, -1.5f), 1.8f, Color.White);
            Raylib.DrawCircleV(rightEye + pupilOffset + new Vector2(-1.5f, -1.5f), 1.8f, Color.White);
        }

        // Rosy cheeks & cheerful wide smile
        Raylib.DrawCircleV(c + new Vector2(-20f, -1f), 6f, Theme.Pink.WithAlpha(0.55f));
        Raylib.DrawCircleV(c + new Vector2(20f, -1f), 6f, Theme.Pink.WithAlpha(0.55f));
        Raylib.DrawRing(c + new Vector2(0, -4f), 11f, 14f, 25f, 155f, 12, frogDark.Darken(0.25f));
    }

    private static Vector2 GetPadSpeakerPos(LilyPadOption pad) =>
        pad.CurrentPosition + new Vector2(pad.Radius * 0.72f, -pad.Radius * 0.64f);

    private void SpawnRipple(Vector2 center, float maxRadius, float duration)
    {
        _ripples.Add(new WaterRipple
        {
            Center = center,
            MaxRadius = maxRadius,
            Duration = duration,
            Elapsed = 0f,
        });
    }

    private static Vector2[] ComputePadPositions(int count) => count switch
    {
        1 => [new(825f, 395f)],
        2 => [new(665f, 326f), new(985f, 452f)],
        3 => [new(638f, 294f), new(1002f, 304f), new(825f, 488f)],
        4 => [new(626f, 290f), new(995f, 286f), new(655f, 486f), new(1024f, 482f)],
        5 => [new(580f, 282f), new(835f, 272f), new(1090f, 286f), new(700f, 482f), new(970f, 482f)],
        _ => BuildSixPadPositions(count),
    };

    private static Vector2[] BuildSixPadPositions(int count)
    {
        var result = new Vector2[count];
        var topCount = (count + 1) / 2;
        var bottomCount = count - topCount;
        for (var i = 0; i < topCount; i++)
        {
            var t = topCount > 1 ? (float)i / (topCount - 1) : 0.5f;
            result[i] = new Vector2(Easing.Lerp(575f, 1095f, t), 282f);
        }

        for (var i = 0; i < bottomCount; i++)
        {
            var t = bottomCount > 1 ? (float)i / (bottomCount - 1) : 0.5f;
            result[topCount + i] = new Vector2(Easing.Lerp(595f, 1105f, t), 484f);
        }

        return result;
    }

    private sealed class LilyPadOption
    {
        public required ExerciseOption Option { get; init; }
        public Vector2 BasePosition { get; init; }
        public Vector2 CurrentPosition { get; set; }
        public float Radius { get; init; }
        public float NotchAngleDeg { get; init; }
        public float Phase { get; init; }
        public float EntryScale { get; set; }
        public float HoverScale { get; set; }
        public float SubmergeScale { get; set; } = 1f;
        public float Alpha { get; set; }
        public float WobbleTimer { get; set; }
        public bool IsHovered { get; set; }
        public bool IsSubmerging { get; set; }
    }

    private struct WaterRipple
    {
        public Vector2 Center;
        public float MaxRadius;
        public float Duration;
        public float Elapsed;
    }
}
