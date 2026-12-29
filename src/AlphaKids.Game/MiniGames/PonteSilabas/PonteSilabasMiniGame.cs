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

namespace AlphaKids.Game.MiniGames.PonteSilabas;

/// <summary>
/// Minigame 12: Ponte das Sílabas (<see cref="ExerciseType.SyllableCloze"/>).
/// A wooden rope bridge spans a shimmering tropical stream with one glowing missing syllable plank.
/// Children inspect the illustrated word medallion, hear the word, and snap the matching carved syllable
/// plank into place so a cheerful little tropical frog hops safely across the bridge!
/// </summary>
[MiniGame(ExerciseType.SyllableCloze)]
public sealed partial class PonteSilabasMiniGame : MiniGameBase
{
    protected override int StageArtNumber => 11;

    private static readonly Rectangle WordCrestRect = new(440f, 172f, 400f, 110f);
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
        _oopsTimer = 0f;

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
        if (_oopsTimer > 0f)
            _oopsTimer = MathF.Max(0f, _oopsTimer - dt);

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
                var cardId = CardId("bridge", opt.Id);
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
                    _oopsTimer = OopsSeconds;
                    RecordWrong(opt.Text, opt.Id);
                }

                return;
            }
        }
    }

    protected override void OnDraw()
    {
        DrawInstructionBar();
        var art = StageArt;

        // Medalhão da palavra em moldura Toon 2D Zona A (clicável para ouvir!)
        var crestHover = !IsCompleting && Input.IsHover(WordCrestRect);
        LessonHudKit.DrawToonReadingCard(WordCrestRect, highlighted: crestHover || HintActive);
        var picKey = Services.LexiconIcons.ResolveWordKey(Exercise.ImageKey, Exercise.Focus);
        var hasPaintedWord = Services.LexiconIcons.HasWord(picKey);
        var medal = !hasPaintedWord && picKey == "banana" ? art?.Prop("mg_11_medal_banana") ?? default : default;
        if (!MiniGameStageArt.DrawFit(medal, new Rectangle(466f, 181f, 92f, 92f)))
        {
            CardDeckRenderer.DrawIllustratedMedallion(
                picKey,
                new Vector2(512f, 227f),
                hasPaintedWord ? 84f : 76f,
                Theme.Green,
                Vector2.Zero,
                Time * Motion,
                drawBackingRing: !hasPaintedWord);
        }

        Text.DrawInRect(
            _bridgeCompleted ? Text.FormatReading(Exercise.Focus) : Text.FormatReading(Exercise.PromptText ?? Exercise.Focus),
            new Rectangle(568f, 186f, 240f, 82f),
            26f,
            Theme.Text,
            bold: true);

        // Shimmering tropical stream band behind bridge (y = 330..418)
        DrawStream(art);
        DrawStreamShimmer(art);

        // Margens, postes, corrimão e tirantes verticais de corda pintada (XPBD)
        DrawBanks(art);
        DrawPosts(art);
        DrawHandrail(art);
        DrawRopeHangers(art);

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
                DrawGapSlot(art, slot);
                rc?.AddEmitter(new Vector2(slot.X + (slot.Width * 0.5f), slot.Y + (slot.Height * 0.5f)), 135f, Theme.Yellow, 0.95f);
            }
            else
            {
                var liftY = isMissing ? (1f - Easing.OutBack(_snapProgress)) * 46f : 0f;
                var drawSlot = new Rectangle(slot.X, slot.Y + liftY, slot.Width, slot.Height);
                DrawPlank(art, drawSlot, isMissing, sylCol);
                Text.DrawInRect(Text.FormatReading(Exercise.PromptSyllables[i]), drawSlot, 32f, sylCol.Darken(0.32f), bold: true);
            }
        }

        DrawSnapSplash(art);

        // Sapinho pintado (mg_polish) esperando na margem esquerda ou saltando sobre a ponte completa!
        var frogX = 148f + (Easing.InOutQuad(_frogCrossProgress) * 984f);
        var frogHop = _bridgeCompleted
            ? MathF.Abs(MathF.Sin(_frogCrossProgress * MathF.PI * 5f)) * 42f * Motion
            : MathF.Abs(MathF.Sin(Time * 2.5f)) * 6f * Motion;
        if (!DrawPaintedBridgeFrog(art, new Vector2(frogX, 344f - frogHop)))
            DrawTinyBridgeFrog(new Vector2(frogX, 340f - frogHop), Time * Motion);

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
                CardId: CardId("bridge", opt.Id),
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

            DrawOptionPlank(art, vis, eliminated ? 0.30f : 1f, hinted);

            // O laranja da dica escurece mais que o azul/vermelho para continuar AAA sobre o creme
            var textCol = eliminated ? Theme.TextSoft.WithAlpha(0.45f) : accent.Darken(hinted ? 0.55f : 0.32f);
            Text.DrawInRect(Text.FormatReading(opt.Text), vis, 38f, textCol, bold: true);
        }

        DrawHost(art);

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
        // Contorno escuro no traço das peças pintadas
        var ink = ToonPalette.Ink;
        Raylib.DrawEllipseV(pos, 24.5f, 18.5f, ink);
        Raylib.DrawCircleV(pos + new Vector2(-8f, -12f), 9.2f, ink);
        Raylib.DrawCircleV(pos + new Vector2(8f, -12f), 9.2f, ink);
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
