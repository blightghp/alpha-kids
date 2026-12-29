using System.Numerics;
using AlphaKids.Application.Abstractions;
using AlphaKids.Domain.Exercises;
using AlphaKids.Game.Art;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.MiniGames.AdivinhaSaci;

/// <summary>
/// Minigame 14: Adivinha do Saci (<see cref="ExerciseType.RiddleRead"/>).
/// An enchanted Brazilian folklore parchment scroll presents a joyful rhyming riddle with a procedural
/// Saci red-cap emblem, twinkling firefly Radiance Cascades glow, optional on-demand audio button
/// (never auto-spoiling reading!), and 3–4 tactile 3D SDF illustrated answer cards.
/// </summary>
[MiniGame(ExerciseType.RiddleRead)]
public sealed partial class AdivinhaSaciMiniGame : MiniGameBase
{
    protected override int StageArtNumber => 13;

    private static readonly Vector2[] FallbackFireflyBases =
    [
        new(82f, 232f),
        new(1198f, 240f),
        new(1210f, 368f),
    ];

    private readonly List<Rectangle> _cardRects = [];
    private Rectangle _scrollSpeakerRect;
    private float _saciCapSpin;

    protected override bool AutoSpeakPrompt => false;

    // Versos da adivinha separados uma vez no começo
    private string[] _riddleLines = [];

    protected override void OnStart()
    {
        _cardRects.Clear();
        _riddleLines = (Exercise.PromptText ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        _saciCapSpin = 0f;
        _oopsTimer = 0f;
        _chosenIndex = -1;
        _scrollSpeakerRect = new Rectangle(970f, 224f, 174f, 54f);

        var count = Math.Max(1, Exercise.Options.Count);
        _labelWidths = new float[count];
        var cardW = count >= 4 ? 236f : 276f;
        var cardH = 204f;
        var gap = count >= 4 ? 24f : 36f;
        var totalW = (count * cardW) + ((count - 1) * gap);
        var startX = (VirtualScreen.Width - totalW) * 0.5f;

        for (var i = 0; i < count; i++)
            _cardRects.Add(new Rectangle(startX + (i * (cardW + gap)), 386f, cardW, cardH));
    }

    protected override Vector2? GetHintTargetPosition()
    {
        for (var i = 0; i < Exercise.Options.Count && i < _cardRects.Count; i++)
        {
            if (Exercise.Options[i].IsCorrect)
            {
                var r = _cardRects[i];
                return new Vector2(r.X + (r.Width * 0.5f), r.Y + (r.Height * 0.5f));
            }
        }

        return null;
    }

    protected override void ActivateHint()
    {
        if (IsCompleting) return;
        HintActive = true;
        HintUsed = true;
        Services.Sfx.Play(SfxId.Sparkle);
        MascotMood = MascotMood.Encouraging;
        var hint = Services.GenerativeAi.BuildRiddleHint(new RiddleHintRequest(
            Services.CurrentProfile?.Name ?? "amiguinho",
            Exercise.Focus,
            Exercise.PromptText ?? "",
            Exercise.Difficulty));
        FeedbackBanner = hint.Text;
        FeedbackColor = Theme.Orange;
        Services.Speech.Speak(hint.Text, interrupt: true);
    }

    protected override void OnUpdate(float dt)
    {
        if (_saciCapSpin > 0f)
            _saciCapSpin = MathF.Max(0f, _saciCapSpin - (dt * 2.4f));
        if (_oopsTimer > 0f)
            _oopsTimer = MathF.Max(0f, _oopsTimer - dt);

        if (IsCompleting) return;

        if (Input.ClickedIn(_scrollSpeakerRect))
        {
            if (!Services.Speech.Enabled)
                Services.ToggleNarration();
            _saciCapSpin = 1f;
            Services.Sfx.Play(SfxId.Click);
            MascotMood = MascotMood.Talking;
            var spoken = !string.IsNullOrWhiteSpace(Exercise.PromptSpeech)
                ? Exercise.PromptSpeech
                : $"{Exercise.PromptText} {Exercise.Question}";
            Services.Speech.Speak(spoken, interrupt: true);
            return;
        }

        for (var i = 0; i < Exercise.Options.Count && i < _cardRects.Count; i++)
        {
            var opt = Exercise.Options[i];
            if (EliminatedOptionIds.Contains(opt.Id)) continue;

            if (Input.ClickedIn(_cardRects[i]))
            {
                var cardId = CardId("riddle", opt.Id);
                var center = new Vector2(_cardRects[i].X + (_cardRects[i].Width * 0.5f), _cardRects[i].Y + (_cardRects[i].Height * 0.5f));
                if (opt.IsCorrect)
                {
                    _saciCapSpin = 1.4f;
                    _chosenIndex = i;
                    CardDeckRenderer.TriggerPopBounce(cardId);
                    Particles.BurstSparkles(center, Theme.Yellow, 22, 145f);
                    RecordCorrect(center, $"Acertou a adivinha! É {Text.FormatReading(opt.Text)}!");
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

        // Enchanted Folklore Parchment Scroll (y = 172..366)
        var art = StageArt;
        var scrollRect = new Rectangle(118f, 174f, 1044f, 190f);
        // Pergaminho de leitura em moldura Toon 2D Zona A (#FBF5E6 / #2B2B2B)
        LessonHudKit.DrawToonReadingCard(scrollRect, highlighted: HintActive);
        DrawScrollRollers(art);

        // Saci contando a adivinha à esquerda do pergaminho (sem a arte, o emblema da carapuça)
        if (!DrawSaci(art))
            DrawSaciCapEmblem(new Vector2(204f, 268f), 1.0f, Time + (_saciCapSpin * 2.2f));

        // Crisp rhyming riddle lines (all 4 verses visible!) & bold question
        var lineCount = Math.Min(_riddleLines.Length, 4);
        var fontSize = lineCount >= 4 ? 20.5f : 23f;
        var lineStep = lineCount >= 4 ? 30f : 38f;
        var lineY = lineCount >= 4 ? 184f : 200f;
        for (var i = 0; i < lineCount; i++)
        {
            Text.DrawInRect(
                Text.FormatReading(_riddleLines[i]),
                new Rectangle(274f, lineY, 678f, lineStep),
                fontSize,
                Theme.Text,
                bold: false);
            lineY += lineStep;
        }

        if (!string.IsNullOrWhiteSpace(Exercise.Question))
        {
            Text.DrawInRect(
                Text.FormatReading(Exercise.Question),
                new Rectangle(274f, 312f, 678f, 42f),
                24f,
                Theme.Hex(0x7A3214),
                bold: true);
        }

        // Dedicated on-demand "Ouvir" button on right side of the scroll
        var spHover = Input.IsHover(_scrollSpeakerRect);
        if (!DrawListenButton(art, spHover))
        {
            Shapes.DrawCard(_scrollSpeakerRect, spHover ? Theme.Yellow : Theme.Hex(0xFFE58F), Theme.Orange, 0.40f, 3f);
            Text.DrawCentered(
                "Ouvir adivinha",
                _scrollSpeakerRect.X + (_scrollSpeakerRect.Width * 0.5f),
                _scrollSpeakerRect.Y + (_scrollSpeakerRect.Height * 0.5f),
                19f,
                InkBrown,
                bold: true);
        }

        var rc = RadianceCascades2D.Active;
        rc?.BeginFrame();
        if (art?.Prop("mg_13_prop_lantern_fireflies").IsAlive == true)
        {
            DrawProps(art);
            rc?.AddEmitter(new Vector2(1214f, 500f), 150f, Theme.Yellow, 0.7f);
        }
        else
        {
            // Gentle golden fireflies drifting softly outside the scroll frame
            for (var f = 0; f < FallbackFireflyBases.Length; f++)
            {
                var fx = FallbackFireflyBases[f].X + (MathF.Sin((Time * 1.4f) + (f * 2.1f)) * 16f);
                var fy = FallbackFireflyBases[f].Y + (MathF.Cos((Time * 1.9f) + (f * 1.7f)) * 14f);
                Raylib.DrawCircleV(new Vector2(fx, fy), 5.5f, Theme.Yellow.WithAlpha(0.88f));
                rc?.AddEmitter(new Vector2(fx, fy), 125f, Theme.Yellow, 0.72f);
            }
        }

        // Collectible 3D SDF Illustrated Answer Cards (y = 386..590)
        for (var i = 0; i < Exercise.Options.Count && i < _cardRects.Count; i++)
        {
            var opt = Exercise.Options[i];
            var rect = _cardRects[i];
            var eliminated = EliminatedOptionIds.Contains(opt.Id);
            var hinted = HintActive && opt.IsCorrect;
            var hovered = !eliminated && !IsCompleting && Input.IsHover(rect);
            var pressed = hovered && Input.Down;
            var accent = hinted ? Theme.Orange : Theme.Playful[i % Theme.Playful.Length];
            var piece = art is null ? default : AnswerCardArt(art, opt.ImageKey);
            var painted = piece.IsAlive;

            var (vis, _, parallax) = CardDeckRenderer.DrawCardSurface(new TactileCardSpec(
                CardId: CardId("riddle", opt.Id),
                Rect: painted ? CardFootprint(piece, rect) : rect,
                Fill: painted ? Theme.Hex(0xE9CFA3) : hinted ? Theme.Hex(0xFFFDF0) : Theme.Panel,
                Border: eliminated ? Theme.TextSoft : painted && !hinted ? Theme.Hex(0x8A5A32) : accent,
                Biome: Context.WorldTheme,
                IsHovered: hovered,
                IsPressed: pressed,
                IsSelected: IsCompleting && opt.IsCorrect,
                IsHinted: hinted,
                IsEliminated: eliminated,
                IsCollectibleFoil: hinted || (IsCompleting && opt.IsCorrect),
                Alpha: eliminated ? 0.30f : 1f,
                CornerRadiusPx: painted ? 12f : 20f,
                BorderWidth: hinted ? 4.5f : 3.2f,
                Time: Time));

            if (hinted)
                rc?.AddEmitter(new Vector2(vis.X + (vis.Width * 0.5f), vis.Y + (vis.Height * 0.5f)), 138f, Theme.Yellow, 0.85f);

            var alpha = eliminated ? 0.30f : 1f;
            if (painted)
                MiniGameStageArt.DrawFit(piece, Mg11To15ArtKit.Inset(vis, -1f, -1f), alpha);

            // Palavra com aquarela residente: pergaminho em branco + aquarela; as demais mantêm a carta própria
            var hasLexicon = IconLibrary.HasPaintedWord(opt.ImageKey);
            var fruitArt = !hasLexicon && painted && opt.ImageKey is "abacaxi" or "banana" or "caju";
            if (!fruitArt)
            {
                CardDeckRenderer.DrawIllustratedMedallion(
                    opt.ImageKey,
                    new Vector2(vis.X + (vis.Width * 0.5f), vis.Y + (painted ? 88f : 78f)),
                    painted ? (hasLexicon ? 102f : 92f) : 108f,
                    accent,
                    parallax,
                    Time * Motion,
                    alpha: alpha,
                    drawBackingRing: !(painted && hasLexicon));
            }

            var label = Text.FormatReading(opt.Text);
            var labelRect = new Rectangle(vis.X + 12f, vis.Y + vis.Height - 54f, vis.Width - 24f, 42f);
            if (painted)
            {
                var plateW = LabelPlateWidth(i, label, vis.Width, rect.Width);
                labelRect = new Rectangle(vis.X + ((vis.Width - plateW) * 0.5f), labelRect.Y, plateW, labelRect.Height);
                Mg11To15ArtKit.Plate(labelRect, Mg11To15ArtKit.Cream, alpha, 0.5f);
                if (hinted)
                    Raylib.DrawRectangleRoundedLinesEx(labelRect, 0.5f, 8, 3.5f, Theme.Orange);
            }

            var labelColor = eliminated ? Theme.TextSoft.WithAlpha(0.45f) : Theme.Text;
            Text.DrawInRect(label, labelRect, 25f, labelColor, bold: true);
        }

        DrawAnswerSparkles(art);

        rc?.RenderAndComposite(Services.EffectiveFeatures.RadianceCascadesEnabled, ambientBoost: 0f, compositeAlpha: 0.38f);
    }

    private static void DrawSaciCapEmblem(Vector2 center, float scale, float time)
    {
        var s = scale;
        var red = Theme.Hex(0xD93829);
        var redDark = Theme.Hex(0xA62317);
        var gold = Theme.Hex(0xF6C644);
        var bob = MathF.Sin(time * 2.8f) * 3.5f * s;

        // Warm magic medallion behind cap
        Raylib.DrawCircleV(center, 54f * s, Theme.Hex(0xFFEBB7));
        Raylib.DrawCircleLinesV(center, 54f * s, gold);

        // Swirling wind rings
        var swirl = MathF.Sin(time * 4f) * 6f * s;
        Raylib.DrawEllipseLinesV(center + new Vector2(0f, 34f * s), 34f * s, 9f * s, Theme.Hex(0x88C999).WithAlpha(0.75f));
        Raylib.DrawEllipseLinesV(center + new Vector2(swirl * 0.4f, 22f * s), 24f * s, 7f * s, Theme.Hex(0x88C999).WithAlpha(0.55f));

        // Iconic curved red Saci folklore cap!
        var capBase = center + new Vector2(0f, 10f * s + bob);
        VectorArt.Tri(
            capBase + new Vector2(-30f * s, 4f * s),
            capBase + new Vector2(30f * s, 4f * s),
            capBase + new Vector2(-8f * s, -44f * s),
            red);
        VectorArt.Tri(
            capBase + new Vector2(-8f * s, -44f * s),
            capBase + new Vector2(12f * s, -30f * s),
            capBase + new Vector2(28f * s, -40f * s),
            redDark);
        Raylib.DrawEllipseV(capBase + new Vector2(0f, 4f * s), 31f * s, 8f * s, redDark);
        // Little golden star tassel on tip
        Shapes.DrawStar(capBase + new Vector2(28f * s, -40f * s), 9f * s, gold, time * 45f);
    }
}
