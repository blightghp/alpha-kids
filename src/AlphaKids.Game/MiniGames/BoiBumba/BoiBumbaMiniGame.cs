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

namespace AlphaKids.Game.MiniGames.BoiBumba;

/// <summary>
/// Minigame 5: Tambor do Boi-Bumbá (<see cref="ExerciseType.SyllableCount"/>).
/// On a festive Amazonian Parintins stage, a colorful embroidered Boi-Bumbá dances as the child taps
/// a big Brazilian drum once per syllable (or picks the count directly), lighting up each syllable in celebration!
/// </summary>
[MiniGame(ExerciseType.SyllableCount)]
public sealed class BoiBumbaMiniGame : MiniGameBase
{
    private static readonly Vector2 DrumCenter = new(636f, 444f);
    private const float DrumRadius = 95f;
    private static readonly Vector2 BoiBasePos = new(316f, 466f);

    // Palco com a arte: onde o boi pintado pisa e onde ficam o couro e o centro do tambor grande
    private const float BoiFeetY = 566f;
    private const float BoiArtScale = 0.98f;
    private const float DrumArtScale = 1.2f;
    private static readonly Vector2 DrumHeadOffset = new(-3f, -55.8f);

    // Textos prontos: nada de formatar número a cada quadro (as batidas vão no máximo a 6)
    private static readonly string[] CountLabels = ["0", "1", "2", "3", "4", "5", "6", "7", "8", "9", "10"];

    private static readonly string[] ConfirmLabels =
    [
        "Confirmar", "Confirmar (1)", "Confirmar (2)", "Confirmar (3)", "Confirmar (4)", "Confirmar (5)",
        "Confirmar (6)", "Confirmar (7)", "Confirmar (8)", "Confirmar (9)", "Confirmar (10)",
    ];

    private readonly List<string> _syllables = [];
    private readonly List<NumberOptionItem> _numberOptions = [];
    private readonly List<SoundRing> _soundRings = [];
    private readonly List<float> _beatPopTimers = [];
    private readonly List<float> _syllableRevealScales = [];

    private int _correctCount = 1;
    private int _maxBeats = 5;
    private int _taps;
    private float _drumSquash;
    private float _drumHoverScale = 1f;
    private bool _drumHovered;
    private float _boiBounce;
    private int _boiDanceSide = 1;
    private bool _showSyllables;
    private bool _victoryDance;

    // Só para o desenho: reverência depois de um erro, estalo do tambor e notas musicais
    private readonly MusicNote[] _notes = new MusicNote[12];
    private int _nextNote;
    private float _bowTimer;
    private float _hitTimer;

    protected override int StageArtNumber => 5;

    protected override void OnStart()
    {
        Array.Clear(_notes);
        _nextNote = 0;
        _bowTimer = 0f;
        _hitTimer = 0f;
        _syllables.Clear();
        _numberOptions.Clear();
        _soundRings.Clear();
        _beatPopTimers.Clear();
        _syllableRevealScales.Clear();

        _taps = 0;
        _drumSquash = 0f;
        _drumHoverScale = 1f;
        _drumHovered = false;
        _boiBounce = 0f;
        _boiDanceSide = 1;
        _showSyllables = false;
        _victoryDance = false;

        // Collect syllables for post-answer illumination and hint rhythm
        if (Exercise.TargetSequence.Count > 0)
        {
            foreach (var s in Exercise.TargetSequence) _syllables.Add(s);
        }
        else if (Exercise.PromptSyllables.Count > 0)
        {
            foreach (var s in Exercise.PromptSyllables) _syllables.Add(s);
        }

        // Determine correct syllable count
        _correctCount = _syllables.Count;
        if (_correctCount <= 0)
        {
            var correctOpt = Exercise.CorrectOptions.FirstOrDefault();
            if (correctOpt is not null && int.TryParse(correctOpt.Text.Trim(), out var parsed))
                _correctCount = parsed;
            else
                _correctCount = 1;
        }

        // Build direct number circle options from Exercise.Options (fallback 1..4 if empty)
        var maxOptionValue = Math.Max(4, _correctCount);
        if (Exercise.Options.Count > 0)
        {
            var positions = ComputeNumberPositions(Exercise.Options.Count);
            var radius = Exercise.Options.Count >= 5 ? 44f : 48f;

            for (var i = 0; i < Exercise.Options.Count; i++)
            {
                var opt = Exercise.Options[i];
                var value = int.TryParse(opt.Text.Trim(), out var n) ? n : i + 1;
                if (value > maxOptionValue) maxOptionValue = value;

                _numberOptions.Add(new NumberOptionItem
                {
                    Option = opt,
                    Value = value,
                    Center = positions[i],
                    Radius = radius,
                    HoverScale = 1f,
                    Alpha = 1f,
                });
            }
        }
        else
        {
            var fallbackCount = Math.Clamp(_correctCount + 1, 4, 5);
            var positions = ComputeNumberPositions(fallbackCount);
            var radius = fallbackCount >= 5 ? 44f : 48f;
            for (var i = 0; i < fallbackCount; i++)
            {
                var val = i + 1;
                _numberOptions.Add(new NumberOptionItem
                {
                    Option = new ExerciseOption($"n{val}", val.ToString(), val == _correctCount),
                    Value = val,
                    Center = positions[i],
                    Radius = radius,
                    HoverScale = 1f,
                    Alpha = 1f,
                });
            }
        }

        _maxBeats = Math.Clamp(maxOptionValue, 4, 6);
        for (var i = 0; i < _maxBeats; i++)
            _beatPopTimers.Add(0f);
        for (var i = 0; i < _syllables.Count; i++)
            _syllableRevealScales.Add(0f);
    }

    protected override void OnUpdate(float dt)
    {
        if (_drumSquash > 0f)
            _drumSquash = MathF.Max(0f, _drumSquash - (dt * 4.5f));

        if (_boiBounce > 0f)
            _boiBounce = MathF.Max(0f, _boiBounce - (dt * 3.1f));

        _bowTimer = MathF.Max(0f, _bowTimer - dt);
        _hitTimer = MathF.Max(0f, _hitTimer - dt);
        for (var i = 0; i < _notes.Length; i++)
        {
            if (_notes[i].Life > 0f)
                _notes[i].Life = MathF.Max(0f, _notes[i].Life - dt);
        }

        for (var i = 0; i < _beatPopTimers.Count; i++)
        {
            if (_beatPopTimers[i] > 0f)
                _beatPopTimers[i] = MathF.Max(0f, _beatPopTimers[i] - (dt * 3.8f));
        }

        for (var i = _soundRings.Count - 1; i >= 0; i--)
        {
            var ring = _soundRings[i];
            ring.Elapsed += dt;
            if (ring.Elapsed >= ring.Duration)
                _soundRings.RemoveAt(i);
            else
                _soundRings[i] = ring;
        }

        // Interactive drum hit check
        var drumInteractive = !IsCompleting;
        _drumHovered = drumInteractive && Input.IsHoverCircle(DrumCenter, DrumRadius + 8f);
        var targetDrumScale = _drumHovered ? 1.05f : 1.0f;
        _drumHoverScale += (targetDrumScale - _drumHoverScale) * MathF.Min(1f, dt * 14f);

        if (drumInteractive && Input.ClickedInCircle(DrumCenter, DrumRadius + 8f))
            TapDrum();

        // Interactive direct number circles
        for (var i = 0; i < _numberOptions.Count; i++)
        {
            var item = _numberOptions[i];
            var eliminated = EliminatedOptionIds.Contains(item.Option.Id);

            if (eliminated)
                item.Alpha = MathF.Max(0.2f, item.Alpha - (dt * 2.2f));

            var interactive = !IsCompleting && !eliminated;
            var hovered = interactive && Input.IsHoverCircle(item.Center, item.Radius);
            item.IsHovered = hovered;
            var targetScale = hovered ? 1.10f : 1.0f;
            item.HoverScale += (targetScale - item.HoverScale) * MathF.Min(1f, dt * 14f);

            if (interactive && Input.ClickedInCircle(item.Center, item.Radius))
            {
                _taps = item.Value;
                TriggerDrumFeedback(spawnFullBeat: false);
                SubmitCount(item.Value, item.Option.Id);
            }
        }
    }

    private void TapDrum()
    {
        _taps = (_taps % _maxBeats) + 1;
        if (_taps - 1 < _beatPopTimers.Count)
            _beatPopTimers[_taps - 1] = 1f;

        TriggerDrumFeedback(spawnFullBeat: true);
    }

    private void TriggerDrumFeedback(bool spawnFullBeat)
    {
        _drumSquash = 1f;
        _boiBounce = 1f;
        _boiDanceSide = -_boiDanceSide;
        _hitTimer = 0.3f;
        SpawnNote(new Vector2(-92f, -34f), gold: _boiDanceSide > 0);
        SpawnNote(new Vector2(84f, -58f), gold: _boiDanceSide < 0);

        Services.Sfx.Play(SfxId.Drum);
        _soundRings.Add(new SoundRing
        {
            Center = DrumCenter,
            StartRadius = DrumRadius * 0.92f,
            EndRadius = DrumRadius + 78f,
            Duration = 0.55f,
            Color = _taps % 2 == 1 ? Theme.Yellow : Theme.Sea,
        });

        Particles.BurstSparkles(
            DrumCenter + new Vector2(0, -18f),
            _taps % 2 == 1 ? Theme.Yellow : Theme.Orange,
            count: spawnFullBeat ? 12 : 8,
            spread: 125f);
    }

    private void SubmitCount(int chosenCount, string? explicitOptionId = null)
    {
        if (IsCompleting) return;

        var isCorrect = chosenCount == _correctCount;
        if (!isCorrect && explicitOptionId is not null)
        {
            var opt = _numberOptions.Find(n => n.Option.Id == explicitOptionId);
            if (opt is not null && opt.Option.IsCorrect)
                isCorrect = true;
        }

        if (isCorrect)
        {
            _taps = _correctCount;
            _victoryDance = true;
            RevealSyllablesRhythmically();
            RecordCorrect(DrumCenter);
            return;
        }

        // Wrong count: reset taps gently and fade matching wrong number circle
        _taps = 0;
        var wrongId = explicitOptionId ?? _numberOptions.Find(n => n.Value == chosenCount && !n.Option.IsCorrect)?.Option.Id;
        if (!RecordWrong(chosenCount.ToString(), optionIdToFade: wrongId))
            _bowTimer = 1.3f;
    }

    private void SpawnNote(Vector2 offset, bool gold)
    {
        _notes[_nextNote] = new MusicNote { Origin = DrumCenter + offset, Life = 0.9f, Gold = gold };
        _nextNote = (_nextNote + 1) % _notes.Length;
    }

    private void RevealSyllablesRhythmically()
    {
        _showSyllables = true;
        for (var i = 0; i < _syllables.Count; i++)
        {
            var idx = i;
            _syllableRevealScales[idx] = 0f;
            Timeline.Tween(
                duration: 0.34f,
                onStep: v => _syllableRevealScales[idx] = v,
                ease: Easing.OutBack,
                delaySeconds: idx * 0.14f,
                onComplete: () =>
                {
                    if (idx < _syllables.Count)
                        Particles.BurstSparkles(GetSyllablePillCenter(idx), Theme.Yellow, count: 6, spread: 60f);
                });
        }
    }

    protected override Vector2? GetHintTargetPosition()
    {
        foreach (var item in _numberOptions)
        {
            if ((item.Option.IsCorrect || item.Value == _correctCount) && !EliminatedOptionIds.Contains(item.Option.Id))
                return item.Center;
        }

        return DrumCenter;
    }

    protected override void OnRevealAnswer()
    {
        _taps = _correctCount;
        _boiBounce = 1f;
        RevealSyllablesRhythmically();
    }

    protected override void OnDraw()
    {
        DrawParintinsStage();
        DrawInstructionBar();
        DrawTopMedallionAndBeats();
        DrawHost();
        DrawBoiBumba();
        DrawSoundRings();
        DrawDrum();
        DrawDrumEffects();
        DrawRightControls();
    }

    // Palco de Parintins com a arte: tablado de madeira, mastros e o arco enfeitado atrás do boi
    private void DrawPaintedStage(MiniGameStageArt art)
    {
        var ink = ToonPalette.Ink;
        Raylib.DrawCircleV(new Vector2(485f, 445f), 240f, Theme.Yellow.WithAlpha(0.08f));
        DrawSmoothEllipse(new Vector2(488f, 578f), 288f, 43f, ink);
        DrawSmoothEllipse(new Vector2(488f, 578f), 282f, 38f, Theme.Wood.Darken(0.34f));
        DrawSmoothEllipse(new Vector2(488f, 566f), 282f, 44f, ink);
        DrawSmoothEllipse(new Vector2(488f, 566f), 277f, 40f, Theme.Wood);
        DrawSmoothEllipse(new Vector2(474f, 558f), 214f, 23f, Theme.Wood.Lighten(0.14f).WithAlpha(0.55f));
        for (var i = -2; i <= 2; i++)
        {
            var dy = i * 14f;
            var half = 277f * MathF.Sqrt(1f - (dy * dy / (40f * 40f)));
            Raylib.DrawLineEx(new Vector2(488f - half + 4f, 566f + dy), new Vector2(488f + half - 4f, 566f + dy), 2.5f, Theme.Wood.Darken(0.24f));
        }

        MiniGameStageArt.DrawStanding(art.Prop("mg_05_scenery_banner_poles"), new Vector2(92f, 520f), 182f);
        MiniGameStageArt.DrawStanding(art.Prop("mg_05_scenery_arch_festive"), new Vector2(316f, 540f), 206f);
    }

    // Elipse grande sem facetas (o DrawEllipse do Raylib usa só 36 lados)
    private static void DrawSmoothEllipse(Vector2 center, float rx, float ry, Color color)
    {
        Rlgl.PushMatrix();
        Rlgl.Translatef(center.X, center.Y, 0f);
        Rlgl.Scalef(1f, ry / rx, 1f);
        Raylib.DrawCircleSector(Vector2.Zero, rx, 0f, 360f, 96, color);
        Rlgl.PopMatrix();
    }

    // Lalá de cena com maracás: balança a cada batida e comemora no acerto
    private void DrawHost()
    {
        if (SuppressStaticLalaHost || StageArt is not { } art) return;

        var feet = new Vector2(1180f, 326f);
        if (_victoryDance
            && MiniGameStageArt.DrawStanding(art.Prop("mg_05_pose_lala_celebrate"), feet - new Vector2(0f, MathF.Abs(MathF.Sin(Time * 6f)) * 8f * Motion), 148f))
        {
            return;
        }

        var shake = ((MathF.Sin(_boiBounce * MathF.PI * 3f) * 8f) + (MathF.Sin(Time * 2.2f) * 2f)) * Motion;
        art.Prop("mg_05_pose_lala_maracas").Draw(feet, 0.88f, shake, Color.White);
    }

    private void DrawDrumEffects()
    {
        if (StageArt is not { } art) return;

        var head = DrumCenter + DrumHeadOffset;
        if (_hitTimer > 0f)
        {
            var alpha = _hitTimer / 0.3f;
            art.Prop("mg_05_vfx_drum_hit").Draw(head + new Vector2(-62f, -16f), new Vector2(-0.95f, 0.95f), 0f, Color.White.WithAlpha(alpha));
        }

        var gold = art.Prop("mg_05_vfx_note_gold");
        var purple = art.Prop("mg_05_vfx_note_purple");
        for (var i = 0; i < _notes.Length; i++)
        {
            var note = _notes[i];
            if (note.Life <= 0f) continue;

            var age = 0.9f - note.Life;
            var side = note.Gold ? 1f : -1f;
            var at = note.Origin + new Vector2(MathF.Sin(age * 7f) * 9f * side * Motion, -80f * age);
            (note.Gold ? gold : purple).Draw(at, 1f, 8f * side, Color.White.WithAlpha(MathF.Min(1f, note.Life * 2.5f)));
        }
    }

    // Anéis de som em volta do alto-falante enquanto a palavra é falada
    private void DrawSpeakingRing(Vector2 speakerPos)
    {
        if (StageArt is not { } art || !Services.Speech.IsSpeaking) return;

        art.Prop("mg_05_vfx_sound_ring").Draw(speakerPos, 1.05f + (MathF.Sin(Time * 8f) * 0.07f * Motion), 0f, Color.White);
    }

    private void DrawParintinsStage()
    {
        if (StageArt is { HasProps: true } art && art.Prop("mg_05_scenery_arch_festive").IsAlive)
        {
            DrawPaintedStage(art);
            return;
        }

        // Subtle warm festival spotlight glow behind Boi-Bumbá and drum
        Raylib.DrawCircleV(new Vector2(485f, 445f), 260f, Theme.Yellow.WithAlpha(0.11f));

        // Wooden Parintins festival stage floor
        Raylib.DrawEllipseV(new Vector2(540f, 590f), 460f, 72f, Theme.Wood.Darken(0.16f).WithAlpha(0.45f));
        Raylib.DrawEllipseV(new Vector2(540f, 586f), 425f, 58f, Theme.Sand.Darken(0.12f).WithAlpha(0.55f));

        // Festive colorful Parintins bunting flags gracefully framing top edges below instruction bar
        DrawBuntingStrand(new Vector2(20f, 166f), new Vector2(390f, 174f), 8);
        DrawBuntingStrand(new Vector2(890f, 174f), new Vector2(1260f, 166f), 8);
    }

    private void DrawBuntingStrand(Vector2 start, Vector2 end, int flags)
    {
        var ropeCol = Theme.Wood.Darken(0.2f).WithAlpha(0.75f);
        var prev = start;
        for (var i = 1; i <= flags; i++)
        {
            var t = (float)i / flags;
            var p = Vector2.Lerp(start, end, t);
            p.Y += MathF.Sin(t * MathF.PI) * 14f;
            Raylib.DrawLineEx(prev, p, 2.5f, ropeCol);

            var mid = (prev + p) * 0.5f;
            var sway = MathF.Sin((Time * 3.2f) + (i * 0.7f)) * 2.5f;
            var tip = mid + new Vector2(sway, 20f);
            var col = Theme.Playful[i % Theme.Playful.Length];
            DrawTriangleCcw(prev + new Vector2(2f, 1f), tip, p + new Vector2(-2f, 1f), col);
            prev = p;
        }
    }

    private void DrawTopMedallionAndBeats()
    {
        var picKey = Services.LexiconIcons.ResolveWordKey(Exercise.ImageKey, Exercise.Focus);
        var hasPicture = !string.IsNullOrWhiteSpace(picKey);
        var card = new Rectangle(430f, 172f, 420f, 88f);
        LessonHudKit.DrawToonReadingCard(card, highlighted: HintActive);

        if (hasPicture)
        {
            var picPos = new Vector2(492f, 216f);
            Raylib.DrawCircleV(picPos, 36f, Theme.Background);
            Raylib.DrawCircleLinesV(picPos, 36f, Theme.Orange.WithAlpha(0.65f));
            IconLibrary.Draw(picKey, picPos, 68f, Time);

            var muted = !Services.Speech.Enabled;
            DrawSpeakingRing(new Vector2(598f, 216f));
            if (Widgets.SpeakerButton(new Vector2(598f, 216f), 30f, Services.Speech.IsSpeaking, Time, Theme.Primary, muted: muted))
            {
                if (muted) Services.ToggleNarration();
                ReplayAudio();
            }

            Text.DrawCentered("Ouvir palavra", 726f, 216f, 23f, Theme.PrimaryDark.Darken(0.2f), bold: true);
        }
        else
        {
            var muted = !Services.Speech.Enabled;
            DrawSpeakingRing(new Vector2(548f, 216f));
            if (Widgets.SpeakerButton(new Vector2(548f, 216f), 30f, Services.Speech.IsSpeaking, Time, Theme.Primary, muted: muted))
            {
                if (muted) Services.ToggleNarration();
                ReplayAudio();
            }

            Text.DrawCentered("Ouvir palavra", 686f, 216f, 24f, Theme.PrimaryDark.Darken(0.2f), bold: true);
        }

        // Below medallion (y ≈ 298):
        // - If solved or revealed: illuminated numbered syllable pills (BA NA NA) in alternating colors!
        // - Else if HintActive: pulsing rhythmic syllables one-by-one so child can count along!
        // - Else (normal listening mode): ONLY glowing beat dots (● ● ● ○) — NEVER show written syllables early!
        if (_showSyllables && _syllables.Count > 0)
        {
            DrawIlluminatedSyllables(isHintRhythmMode: false);
        }
        else if (HintActive && _syllables.Count > 0)
        {
            DrawIlluminatedSyllables(isHintRhythmMode: true);
        }
        else
        {
            DrawBeatDots();
        }
    }

    private void DrawBeatDots()
    {
        var gap = 52f;
        var totalW = (_maxBeats - 1) * gap;
        var startX = 640f - (totalW / 2f);
        var y = 296f;

        // Soft translucent pill backdrop behind beat orbs
        var pill = new Rectangle(startX - 36f, y - 22f, totalW + 72f, 44f);
        Raylib.DrawRectangleRounded(pill, 0.8f, 10, Theme.Panel.WithAlpha(0.82f));
        Raylib.DrawRectangleRoundedLinesEx(pill, 0.8f, 10, 2f, Theme.Wood.WithAlpha(0.25f));

        var smallDrum = StageArt?.Prop("mg_05_drum_syllable") ?? default;
        for (var i = 0; i < _maxBeats; i++)
        {
            var center = new Vector2(startX + (i * gap), y);
            var lit = i < _taps;
            var pop = i < _beatPopTimers.Count ? MathF.Sin(_beatPopTimers[i] * MathF.PI) * 6f : 0f;

            if (smallDrum.IsAlive)
            {
                DrawBeatDrum(smallDrum, center, i, lit, pop);
                continue;
            }

            if (lit)
            {
                var col = i % 2 == 0 ? Theme.Orange : Theme.Primary;
                Raylib.DrawCircleV(center, 17f + pop, col.WithAlpha(0.28f));
                Raylib.DrawCircleV(center, 13f + (pop * 0.5f), col);
                Raylib.DrawCircleLinesV(center, 13f + (pop * 0.5f), col.Darken(0.25f));
                Text.DrawCentered((i + 1).ToString(), center, 16f, Color.White, bold: true);
            }
            else
            {
                Raylib.DrawCircleV(center, 11f, Theme.Gray.Lighten(0.28f));
                Raylib.DrawCircleLinesV(center, 11f, Theme.Gray);
            }
        }
    }

    // Batida como tamborzinho pintado: aceso com o número, apagado esperando
    private void DrawBeatDrum(ToonSprite drum, Vector2 center, int index, bool lit, float pop)
    {
        if (!lit)
        {
            drum.Draw(center, 34f / 79f, 0f, new Color((byte)185, (byte)185, (byte)185, (byte)190));
            return;
        }

        var col = index % 2 == 0 ? Theme.Orange : Theme.Primary;
        var size = 38f + pop;
        Raylib.DrawCircleV(center, (size * 0.62f) + pop, col.WithAlpha(0.4f));
        drum.Draw(center, size / 79f, 0f, Color.White);
        Text.DrawCentered(CountLabels[Math.Min(index + 1, CountLabels.Length - 1)], center + new Vector2(-0.5f, -2f), 16f, Theme.Text, bold: true);
    }

    private void DrawIlluminatedSyllables(bool isHintRhythmMode)
    {
        var count = _syllables.Count;
        var activeRhythmIdx = isHintRhythmMode ? ((int)(RealTime / 0.65f)) % count : -1;

        for (var i = 0; i < count; i++)
        {
            var center = GetSyllablePillCenter(i);
            var scale = isHintRhythmMode
                ? (i == activeRhythmIdx ? 1.12f : 0.96f)
                : Math.Clamp(_syllableRevealScales[i], 0.01f, 1.3f);

            var pillW = 94f * scale;
            var pillH = 50f * scale;
            var rect = new Rectangle(center.X - (pillW / 2f), center.Y - (pillH / 2f), pillW, pillH);

            var sylColor = i % 2 == 0 ? Theme.SyllableA : Theme.SyllableB;
            var border = (isHintRhythmMode && i == activeRhythmIdx) ? Theme.Yellow : sylColor;

            if (isHintRhythmMode && i == activeRhythmIdx)
            {
                var glow = new Rectangle(rect.X - 6f, rect.Y - 6f, rect.Width + 12f, rect.Height + 12f);
                Raylib.DrawRectangleRounded(glow, 0.5f, 10, Theme.Yellow.WithAlpha(0.42f));
            }

            Raylib.DrawRectangleRounded(rect, 0.45f, 10, Theme.Panel);
            Raylib.DrawRectangleRoundedLinesEx(rect, 0.45f, 10, 3.5f, border);

            var label = Text.FormatReading(_syllables[i]);
            var fontSize = (label.Length >= 4 ? 22f : 27f) * scale;
            Text.DrawInRect(label, rect, fontSize, sylColor, bold: true);

            // Numbered badge (1, 2, 3...) at upper-right of each revealed syllable pill
            if (!isHintRhythmMode || RevealedAnswer)
            {
                var badgePos = new Vector2(rect.X + rect.Width - 6f, rect.Y + 4f);
                Raylib.DrawCircleV(badgePos, 13f * scale, Theme.Yellow);
                Raylib.DrawCircleLinesV(badgePos, 13f * scale, Theme.Orange.Darken(0.15f));
                var numText = i + 1 < CountLabels.Length ? CountLabels[i + 1] : "?";
                Text.DrawCentered(numText, badgePos, 15f * scale, Theme.Text, bold: true);
            }

            // Separator dot between syllables in rhythm hint mode
            if (isHintRhythmMode && i < count - 1)
            {
                var nextCenter = GetSyllablePillCenter(i + 1);
                Raylib.DrawCircleV((center + nextCenter) * 0.5f, 4.5f, Theme.Orange);
            }
        }
    }

    private Vector2 GetSyllablePillCenter(int index)
    {
        var count = Math.Max(1, _syllables.Count);
        var step = count >= 5 ? 104f : 114f;
        var totalW = (count - 1) * step;
        var startX = 640f - (totalW / 2f);
        return new Vector2(startX + (index * step), 298f);
    }

    private void DrawBoiBumba()
    {
        // Festive Amazonian Parintins Boi-Bumbá dancing to every drum beat!
        var danceHop = _victoryDance
            ? MathF.Abs(MathF.Sin(Time * 7.5f)) * 26f
            : MathF.Sin(_boiBounce * MathF.PI) * 32f;
        var danceSway = _victoryDance
            ? MathF.Sin(Time * 7.5f) * 14f
            : MathF.Sin(_boiBounce * MathF.PI) * 14f * _boiDanceSide;

        var stand = StageArt?.Prop("mg_05_host_boi_stand") ?? default;
        if (stand.IsAlive)
        {
            DrawPaintedBoi(stand, danceSway, danceHop);
            return;
        }

        var c = BoiBasePos + new Vector2(danceSway, -danceHop);

        // Ground shadow shrinks slightly when Boi leaps
        var shadowScale = Math.Clamp(1f - (danceHop / 120f), 0.7f, 1f);
        Raylib.DrawEllipseV(new Vector2(BoiBasePos.X + (danceSway * 0.5f), BoiBasePos.Y + 78f), 92f * shadowScale, 16f * shadowScale, Theme.Shadow);

        // Dancing feet peeking beneath the embroidered skirt (saia do boi)
        var legSwing = MathF.Sin((Time * 8f) + (_boiBounce * 4f)) * (_victoryDance || _boiBounce > 0.05f ? 10f : 2f);
        Raylib.DrawRectangleRounded(new Rectangle(c.X - 44f, c.Y + 46f + legSwing, 20f, 28f), 0.4f, 6, Theme.Hex(0x2B2D42));
        Raylib.DrawRectangleRounded(new Rectangle(c.X + 24f, c.Y + 46f - legSwing, 20f, 28f), 0.4f, 6, Theme.Hex(0x2B2D42));

        // Flowing colorful satin ribbons (fitas de Parintins) trailing on left side
        for (var r = 0; r < 5; r++)
        {
            var ribbonCol = Theme.Playful[r % Theme.Playful.Length];
            var start = c + new Vector2(-62f, -12f + (r * 13f));
            var wave = MathF.Sin((Time * 6.5f) + (r * 0.9f) + (_boiBounce * 5f)) * 12f;
            var end = start + new Vector2(-42f - (r * 4f), 18f + wave);
            Raylib.DrawLineEx(start, end, 6f, ribbonCol);
        }

        // Main plush black-indigo Boi-Bumbá body
        var velvet = Theme.Hex(0x23263A);
        Raylib.DrawEllipseV(c + new Vector2(-10f, 10f), 82f, 52f, velvet);

        // Ornate embroidered blanket (manto colorido) draped over the back
        var manto = new Rectangle(c.X - 78f, c.Y - 22f, 134f, 68f);
        Raylib.DrawRectangleRounded(manto, 0.25f, 10, Theme.Primary);
        Raylib.DrawRectangleRoundedLinesEx(manto, 0.25f, 10, 3.5f, Theme.Yellow);

        // Scalloped golden skirt fringe along bottom of blanket
        for (var i = 0; i < 6; i++)
        {
            var fx = manto.X + 12f + (i * 22f);
            var fringeCol = i % 2 == 0 ? Theme.Red : Theme.Yellow;
            Raylib.DrawCircleV(new Vector2(fx, manto.Y + manto.Height), 11f, fringeCol);
        }

        // Embroidered diamond & flower embroidery on the blanket
        for (var i = 0; i < 3; i++)
        {
            var cx = manto.X + 26f + (i * 40f);
            var cy = manto.Y + 30f;
            Raylib.DrawPoly(new Vector2(cx, cy), 4, 15f, 0f, i % 2 == 0 ? Theme.Red : Theme.Pink);
            Shapes.DrawStar(new Vector2(cx, cy), 7f, Theme.Yellow, Time * 25f);
        }

        // Joyful Boi-Bumbá head (positioned on the right side facing toward the drum!)
        var head = c + new Vector2(64f, -26f);

        // Curved cream horns with festive ribbons
        Raylib.DrawRing(head + new Vector2(-22f, -32f), 8f, 15f, 140f, 255f, 10, Theme.Panel);
        Raylib.DrawRing(head + new Vector2(22f, -32f), 8f, 15f, -75f, 40f, 10, Theme.Panel);

        // Horn ribbons & floral forehead garland
        Raylib.DrawCircleV(head + new Vector2(-18f, -24f), 7f, Theme.Red);
        Raylib.DrawCircleV(head + new Vector2(0f, -29f), 8f, Theme.Yellow);
        Raylib.DrawCircleV(head + new Vector2(18f, -24f), 7f, Theme.Pink);

        // Cute floppy ears
        Raylib.DrawEllipseV(head + new Vector2(-34f, -8f), 14f, 8f, velvet);
        Raylib.DrawEllipseV(head + new Vector2(34f, -8f), 14f, 8f, velvet);

        // Head base
        Raylib.DrawEllipseV(head, 34f, 32f, velvet);

        // Classic golden folklore star emblem on forehead (estrela na testa!)
        Shapes.DrawStar(head + new Vector2(0, -14f), 10f, Theme.Yellow, 0f);

        // Bright expressive eyes
        Raylib.DrawCircleV(head + new Vector2(-13f, -2f), 6.5f, Color.White);
        Raylib.DrawCircleV(head + new Vector2(13f, -2f), 6.5f, Color.White);
        Raylib.DrawCircleV(head + new Vector2(-11f, -2f), 3.4f, Theme.Text);
        Raylib.DrawCircleV(head + new Vector2(15f, -2f), 3.4f, Theme.Text);

        // Warm smiling cream snout
        var snout = head + new Vector2(0, 16f);
        Raylib.DrawEllipseV(snout, 27f, 17f, Theme.Sand.Lighten(0.18f));
        Raylib.DrawEllipseLinesV(snout, 27f, 17f, Theme.Wood.WithAlpha(0.55f));
        Raylib.DrawCircleV(snout + new Vector2(-9f, -2f), 3.5f, Theme.Wood.Darken(0.35f));
        Raylib.DrawCircleV(snout + new Vector2(9f, -2f), 3.5f, Theme.Wood.Darken(0.35f));
        Raylib.DrawRing(snout + new Vector2(0, 2f), 8f, 11f, 25f, 155f, 10, Theme.Red.Darken(0.1f));
    }

    // Boi pintado: mesmo pulo e gingado do vetorial; salta no acerto e faz uma reverência depois do erro
    private void DrawPaintedBoi(ToonSprite stand, float sway, float hop)
    {
        var shadowScale = Math.Clamp(1f - (hop / 120f), 0.7f, 1f);
        Raylib.DrawEllipseV(new Vector2(BoiBasePos.X + (sway * 0.5f), BoiFeetY - 4f), 94f * shadowScale, 14f * shadowScale, Theme.Shadow);

        var feet = new Vector2(BoiBasePos.X + sway, BoiFeetY - hop);
        if (_victoryDance && DrawBoiPose(StageArt!.Prop("mg_05_pose_boi_jump"), feet))
            return;

        if (_bowTimer > 0f && DrawBoiPose(StageArt!.Prop("mg_05_pose_boi_bow"), feet))
            return;

        DrawBoiPose(stand, feet);
    }

    // As três poses na mesma escala, para o boi não mudar de tamanho ao trocar de pose
    private static bool DrawBoiPose(ToonSprite pose, Vector2 feet) =>
        MiniGameStageArt.DrawStanding(pose, feet, pose.LogicalSize.Y * BoiArtScale);

    private void DrawSoundRings()
    {
        foreach (var ring in _soundRings)
        {
            var t = Math.Clamp(ring.Elapsed / ring.Duration, 0f, 1f);
            var r = Easing.Lerp(ring.StartRadius, ring.EndRadius, Easing.OutCubic(t));
            var alpha = (1f - t) * 0.72f;
            Raylib.DrawRing(ring.Center, r - 5f, r, 0f, 360f, 36, ring.Color.WithAlpha(alpha));
        }
    }

    private void DrawDrum()
    {
        var squash = MathF.Sin(_drumSquash * MathF.PI);
        var sx = _drumHoverScale * (1f + (squash * 0.11f));
        var sy = _drumHoverScale * (1f - (squash * 0.09f));
        var c = DrumCenter + new Vector2(0, squash * 5f);

        // Inviting subtle pulse glow when child hasn't tapped yet
        if (!IsCompleting && _taps == 0)
        {
            var pulse = Easing.SmoothPulse(Time, 3.8f);
            Raylib.DrawCircleV(c, (DrumRadius + 10f + (pulse * 8f)) * _drumHoverScale, Theme.Yellow.WithAlpha(0.24f));
        }
        else if (_drumHovered)
        {
            Raylib.DrawCircleV(c, (DrumRadius + 10f) * _drumHoverScale, Color.White.WithAlpha(0.42f));
        }

        var drum = StageArt?.Prop("mg_05_drum_big") ?? default;
        if (drum.IsAlive)
        {
            DrawPaintedDrum(drum, c, sx, sy);
            DrawResetButton();
            return;
        }

        // Ground shadow
        Raylib.DrawEllipseV(new Vector2(c.X, c.Y + 86f), 92f * sx, 16f, Theme.Shadow);

        // Cylindrical wooden alfaia drum shell
        var shellW = 176f * sx;
        var shellH = 122f * sy;
        var shellRect = new Rectangle(c.X - (shellW / 2f), c.Y - (34f * sy), shellW, shellH);
        Raylib.DrawRectangleRounded(shellRect, 0.25f, 12, Theme.Wood);
        Raylib.DrawRectangleRounded(
            new Rectangle(shellRect.X + 12f, shellRect.Y + 10f, 24f * sx, shellRect.Height - 20f),
            0.4f, 8, Theme.Wood.Lighten(0.18f).WithAlpha(0.4f));
        Raylib.DrawRectangleRoundedLinesEx(shellRect, 0.25f, 12, 3.5f, Theme.Wood.Darken(0.32f));

        // Bottom festive red wooden hoop
        var bottomRim = new Rectangle(c.X - (94f * sx), c.Y + (66f * sy), 188f * sx, 22f * sy);
        Raylib.DrawRectangleRounded(bottomRim, 0.6f, 10, Theme.Red);
        Raylib.DrawRectangleRoundedLinesEx(bottomRim, 0.6f, 10, 2.5f, Theme.Red.Darken(0.28f));

        // Zigzag tension ropes (cordas de alfaia) along the drum shell
        var ropeTopY = c.Y - (12f * sy);
        var ropeBotY = c.Y + (68f * sy);
        const int zigCount = 6;
        for (var i = 0; i < zigCount; i++)
        {
            var x1 = (c.X - (78f * sx)) + (i * (156f * sx / zigCount));
            var xMid = x1 + (78f * sx / zigCount);
            var x2 = x1 + (156f * sx / zigCount);
            Raylib.DrawLineEx(new Vector2(x1, ropeTopY), new Vector2(xMid, ropeBotY), 4f, Theme.Yellow);
            Raylib.DrawLineEx(new Vector2(xMid, ropeBotY), new Vector2(x2, ropeTopY), 4f, Theme.Panel);
        }

        // Top festive red hoop & taut cream drumhead
        var topRimY = c.Y - (36f * sy);
        Raylib.DrawEllipseV(new Vector2(c.X, topRimY + 6f), 96f * sx, 46f * sy, Theme.Red.Darken(0.18f));
        Raylib.DrawEllipseV(new Vector2(c.X, topRimY), 96f * sx, 46f * sy, Theme.Red);
        Raylib.DrawEllipseV(new Vector2(c.X, topRimY), 84f * sx, 38f * sy, Theme.Panel);
        Raylib.DrawEllipseLinesV(new Vector2(c.X, topRimY), 84f * sx, 38f * sy, Theme.Sand.Darken(0.25f));

        // Center drumhead feedback: live beat count or friendly tap prompt!
        if (_taps > 0)
        {
            Text.DrawCentered(_taps.ToString(), new Vector2(c.X, topRimY), 48f * sx, Theme.Red.Darken(0.08f), bold: true);
        }
        else
        {
            Text.DrawCentered("BATA AQUI!", new Vector2(c.X, topRimY), 24f * sx, Theme.PrimaryDark, bold: true);
        }

        // Cute wooden drumstick bouncing slightly above right rim
        var stickKick = MathF.Sin(_drumSquash * MathF.PI) * 18f;
        var stickHandle = new Vector2(c.X + (108f * sx), topRimY - 46f - stickKick);
        var stickTip = new Vector2(c.X + (36f * sx), topRimY - 6f + (stickKick * 0.4f));
        Raylib.DrawLineEx(stickHandle, stickTip, 7f, Theme.Wood.Lighten(0.12f));
        Raylib.DrawCircleV(stickTip, 11f, Theme.Yellow);
        Raylib.DrawCircleLinesV(stickTip, 11f, Theme.Orange.Darken(0.2f));

        DrawResetButton();
    }

    // Tambor pintado com o texto sobre o couro claro; as baquetas batem a cada toque
    private void DrawPaintedDrum(ToonSprite drum, Vector2 c, float sx, float sy)
    {
        Raylib.DrawEllipseV(new Vector2(c.X, c.Y + 86f), 96f * sx, 15f, Theme.Shadow);

        var scale = new Vector2(DrumArtScale * sx, DrumArtScale * sy);
        drum.Draw(c, scale, 0f, Color.White);

        var kick = MathF.Sin(_drumSquash * MathF.PI);
        var sticks = StageArt!.Prop("mg_05_prop_drumsticks");
        sticks.Draw(new Vector2(c.X + 58f - (4f * kick), c.Y - 117f + (10f * kick)), 0.6f, 180f, Color.White);

        if (_taps > 0)
        {
            var head = c + new Vector2(DrumHeadOffset.X * sx, DrumHeadOffset.Y * sy);
            Text.DrawCentered(CountLabels[Math.Min(_taps, CountLabels.Length - 1)], head, 48f * sx, Theme.Hex(0x6E0F12), bold: true);
            return;
        }

        // A etiqueta fica na frente do tambor, para não esconder o couro
        var label = new Rectangle(c.X - (82f * sx), c.Y - (10f * sy), 164f * sx, 38f * sy);
        Raylib.DrawRectangleRounded(label, 0.9f, 10, Theme.Panel);
        Raylib.DrawRectangleRoundedLinesEx(label, 0.9f, 10, 2.5f, Theme.Wood.Darken(0.2f));
        Text.DrawCentered("BATA AQUI!", new Vector2(c.X, c.Y + (9f * sy)), 24f * sx, Theme.PrimaryDark, bold: true);
    }

    private void DrawResetButton()
    {
        // Small "Zerar" button below drum when taps > 0
        if (!IsCompleting && _taps > 0)
        {
            var resetRect = new Rectangle(DrumCenter.X - 58f, 554f, 116f, 42f);
            if (Widgets.Button(resetRect, "Zerar", Theme.Orange, fontSize: 20f))
            {
                Services.Sfx.Play(SfxId.Click);
                _taps = 0;
            }
        }
    }

    private void DrawRightControls()
    {
        // Big green "Confirmar (N)" button on right side
        var canConfirm = !IsCompleting && _taps >= 1;
        var confirmRect = new Rectangle(868f, 336f, 332f, 84f);

        if (canConfirm)
        {
            var pulse = Easing.SmoothPulse(Time, 4.6f);
            var halo = new Rectangle(confirmRect.X - 6f - (pulse * 4f), confirmRect.Y - 6f - (pulse * 4f), confirmRect.Width + 12f + (pulse * 8f), confirmRect.Height + 12f + (pulse * 8f));
            Raylib.DrawRectangleRounded(halo, 0.3f, 12, Theme.Green.WithAlpha(0.25f));
        }

        var confirmLabel = _taps > 0 && _taps < ConfirmLabels.Length ? ConfirmLabels[_taps] : ConfirmLabels[0];
        if (Widgets.Button(confirmRect, confirmLabel, Theme.Green, fontSize: 30f, enabled: canConfirm))
            SubmitCount(_taps);

        // Direct number circles underneath ("1".."4"/"5")
        // Placa creme: o texto não fica direto sobre o cenário pintado
        // Com duas fileiras de números a placa sobe, para não ficar por baixo dos tamborzinhos
        var hint = _numberOptions.Count >= 5 ? new Rectangle(912f, 421f, 244f, 26f) : new Rectangle(912f, 427f, 244f, 34f);
        Raylib.DrawRectangleRounded(hint, 0.8f, 10, Theme.Background);
        Raylib.DrawRectangleRoundedLinesEx(hint, 0.8f, 10, 2f, Theme.Wood);
        Text.DrawCentered("Ou toque no número:", 1034f, hint.Y + (hint.Height / 2f), 20f, Theme.Text, bold: true);

        foreach (var item in _numberOptions)
            DrawNumberCircle(item);
    }

    private void DrawNumberCircle(NumberOptionItem item)
    {
        var eliminated = EliminatedOptionIds.Contains(item.Option.Id);
        var isHinted = (HintActive || RevealedAnswer) && (item.Option.IsCorrect || item.Value == _correctCount);
        var isSelected = _taps == item.Value && !eliminated;
        var r = item.Radius * item.HoverScale;
        var alpha = item.Alpha;

        var face = StageArt?.Prop("mg_05_drum_syllable") ?? default;
        if (face.IsAlive)
        {
            DrawPaintedNumber(face, item, r, alpha, eliminated, isHinted, isSelected);
            return;
        }

        if (isHinted && !eliminated)
        {
            var pulse = Easing.SmoothPulse(Time, 5.2f);
            Raylib.DrawCircleV(item.Center, r + 10f + (pulse * 6f), Theme.Yellow.WithAlpha(0.45f));
        }

        Raylib.DrawCircleV(item.Center + new Vector2(0, 5f), r, Theme.Shadow.WithAlpha(0.3f * alpha));

        Color fill;
        if (eliminated)
            fill = Theme.Gray;
        else if (isHinted)
            fill = Theme.Yellow;
        else if (isSelected)
            fill = Theme.Primary;
        else if (item.IsHovered)
            fill = Theme.Panel.Lighten(0.06f);
        else
            fill = Theme.Panel;

        var border = eliminated
            ? Theme.Gray.Darken(0.2f)
            : isHinted
                ? Theme.Orange
                : isSelected
                    ? Theme.PrimaryDark
                    : Theme.Primary.WithAlpha(0.65f);

        Raylib.DrawCircleV(item.Center, r, fill.WithAlpha(alpha));
        Raylib.DrawRing(item.Center, r - 3.5f, r, 0f, 360f, 28, border.WithAlpha(alpha));

        var textCol = isSelected && !isHinted ? Color.White : Theme.Text;
        Text.DrawCentered(Text.FormatReading(item.Option.Text), item.Center, 36f * item.HoverScale, textCol.WithAlpha(alpha), bold: true);
    }

    // Número num tamborzinho pintado: escolhido ganha aro azul, dica ganha miolo dourado
    private void DrawPaintedNumber(ToonSprite face, NumberOptionItem item, float r, float alpha, bool eliminated, bool isHinted, bool isSelected)
    {
        var center = item.Center;
        if (isHinted && !eliminated)
        {
            var pulse = Easing.SmoothPulse(Time, 5.2f);
            Raylib.DrawCircleV(center, r + 10f + (pulse * 6f), Theme.Yellow.WithAlpha(0.55f));
        }
        else if (item.IsHovered)
        {
            Raylib.DrawCircleV(center, r + 6f, Color.White.WithAlpha(0.7f));
        }

        var shade = eliminated ? (byte)170 : (byte)255;
        face.Draw(center, (2f * r) / 79f, 0f, new Color(shade, shade, shade, (byte)(255f * alpha)));

        // O miolo de couro fica um pouco acima do centro da peça
        var head = center + new Vector2(-1f, -r * 0.09f);
        if (isHinted && !eliminated)
            Raylib.DrawCircleV(head, r * 0.56f, Theme.Yellow.WithAlpha(0.9f));
        if (isSelected && !isHinted)
            Raylib.DrawRing(center, r - 1f, r + 6f, 0f, 360f, 40, Theme.PrimaryDark);

        Text.DrawCentered(Text.FormatReading(item.Option.Text), head, 36f * item.HoverScale, Theme.Text.WithAlpha(alpha), bold: true);
    }

    private static Vector2[] ComputeNumberPositions(int count)
    {
        if (count <= 4)
        {
            var result = new Vector2[count];
            var spacing = count == 4 ? 104f : 114f;
            var totalW = (count - 1) * spacing;
            var startX = 1034f - (totalW / 2f);
            for (var i = 0; i < count; i++)
                result[i] = new Vector2(startX + (i * spacing), 514f);
            return result;
        }

        // 5+ options: neat 3 + 2 staggered rows well clear of Lalá and feedback bubble
        var list = new Vector2[count];
        var topCount = (count + 1) / 2;
        var bottomCount = count - topCount;

        for (var i = 0; i < topCount; i++)
        {
            var t = topCount > 1 ? (float)i / (topCount - 1) : 0.5f;
            list[i] = new Vector2(Easing.Lerp(926f, 1142f, t), 494f);
        }

        for (var i = 0; i < bottomCount; i++)
        {
            var t = bottomCount > 1 ? (float)i / (bottomCount - 1) : 0.5f;
            list[topCount + i] = new Vector2(Easing.Lerp(978f, 1090f, t), 584f);
        }

        return list;
    }

    private static void DrawTriangleCcw(Vector2 a, Vector2 b, Vector2 c, Color color)
    {
        var cross = ((b.X - a.X) * (c.Y - a.Y)) - ((b.Y - a.Y) * (c.X - a.X));
        if (cross > 0f)
            Raylib.DrawTriangle(a, c, b, color);
        else
            Raylib.DrawTriangle(a, b, c, color);
    }

    private sealed class NumberOptionItem
    {
        public required ExerciseOption Option { get; init; }
        public int Value { get; init; }
        public Vector2 Center { get; init; }
        public float Radius { get; init; }
        public float HoverScale { get; set; }
        public float Alpha { get; set; }
        public bool IsHovered { get; set; }
    }

    private struct MusicNote
    {
        public Vector2 Origin;
        public float Life;
        public bool Gold;
    }

    private struct SoundRing
    {
        public Vector2 Center;
        public float StartRadius;
        public float EndRadius;
        public float Duration;
        public float Elapsed;
        public Color Color;
    }
}
