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

namespace AlphaKids.Game.MiniGames.FabricaSons;

/// <summary>
/// Minigame 11: Fábrica de Sons da Capivara (<see cref="ExerciseType.PhonemeBlend"/>).
/// A friendly Brazilian capybara engineer blends glowing sound bubbles through a brass phonics funnel
/// into an illustrated target word. Children can tap any individual sound bubble or the golden blend bell
/// to hear slow chunked phonics before choosing the matching collectible 3D SDF word card.
/// With the illustrated art (<c>mg_10</c>) the capybara, the bubbles, the button and the machine parts are painted;
/// every piece that is missing falls back to the vector drawing.
/// </summary>
[MiniGame(ExerciseType.PhonemeBlend)]
public sealed class FabricaSonsMiniGame : MiniGameBase
{
    // Arte nunca ampliada além de ~1,2x o tamanho lógico
    private const float ArtMaxScale = 1.2f;
    private const float BubbleDiameter = 92f;
    private const float CapybaraHeight = 150f;
    private const float OopsSeconds = 1.6f;
    private const float SteamSeconds = 1.0f;
    private static readonly Vector2 CapybaraFeet = new(198f, 328f);

    private readonly List<Rectangle> _bubbleRects = [];
    private readonly List<float> _bubblePops = [];
    private readonly List<Rectangle> _cardRects = [];
    private Rectangle _bellRect;
    private int _highlightedBubble = -1;
    private float _highlightTimer;
    private float _capyBounce;
    private bool _blendSequencing;
    private int _sequenceIndex;
    private float _sequenceTimer;
    private float _oopsTimer;
    private float _steamTimer;

    protected override int StageArtNumber => 10;

    protected override void OnStart()
    {
        _bubbleRects.Clear();
        _bubblePops.Clear();
        _cardRects.Clear();
        _highlightedBubble = -1;
        _highlightTimer = 0f;
        _capyBounce = 0f;
        _blendSequencing = false;
        _sequenceIndex = 0;
        _sequenceTimer = 0f;
        _oopsTimer = 0f;
        _steamTimer = 0f;

        var chunks = GetChunks();
        var bubbleCount = Math.Max(1, chunks.Count);
        var bubbleW = bubbleCount >= 4 ? 124f : 148f;
        var bubbleH = 82f;
        var gap = 24f;
        var totalBubblesW = (bubbleCount * bubbleW) + ((bubbleCount - 1) * gap);
        var startX = MathF.Max(296f, 640f - (totalBubblesW * 0.5f) - 44f);
        const float bubbleY = 194f;

        for (var i = 0; i < bubbleCount; i++)
        {
            _bubbleRects.Add(new Rectangle(startX + (i * (bubbleW + gap)), bubbleY, bubbleW, bubbleH));
            _bubblePops.Add(0f);
        }

        _bellRect = new Rectangle(
            MathF.Min(1040f, startX + totalBubblesW + 28f),
            bubbleY + 4f,
            132f,
            74f);

        // Option cards neatly arranged in the clean lower reading stage (y = 352..578)
        var optCount = Math.Max(1, Exercise.Options.Count);
        var cardW = optCount >= 4 ? 236f : 274f;
        var cardH = 216f;
        var cardGap = optCount >= 4 ? 24f : 36f;
        var totalCardsW = (optCount * cardW) + ((optCount - 1) * cardGap);
        var cardStartX = (VirtualScreen.Width - totalCardsW) * 0.5f;

        for (var i = 0; i < optCount; i++)
            _cardRects.Add(new Rectangle(cardStartX + (i * (cardW + cardGap)), 356f, cardW, cardH));

        // Gently cascade-pulse the sound bubbles once at start to visually guide blending left -> right
        StartBlendSequence(speak: false);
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

    protected override void OnUpdate(float dt)
    {
        for (var i = 0; i < _bubblePops.Count; i++)
            _bubblePops[i] = MathF.Max(0f, _bubblePops[i] - (dt * 2.8f));

        if (_highlightTimer > 0f)
        {
            _highlightTimer = MathF.Max(0f, _highlightTimer - dt);
            if (_highlightTimer <= 0f && !_blendSequencing)
                _highlightedBubble = -1;
        }

        if (_capyBounce > 0f)
            _capyBounce = MathF.Max(0f, _capyBounce - (dt * 3f));
        _oopsTimer = MathF.Max(0f, _oopsTimer - dt);
        _steamTimer = MathF.Max(0f, _steamTimer - dt);

        if (_blendSequencing)
        {
            _sequenceTimer -= dt;
            if (_sequenceTimer <= 0f)
            {
                var chunks = GetChunks();
                if (_sequenceIndex < chunks.Count)
                {
                    _highlightedBubble = _sequenceIndex;
                    _bubblePops[_sequenceIndex] = 1f;
                    _highlightTimer = 0.55f;
                    _capyBounce = 0.65f;
                    _sequenceIndex++;
                    _sequenceTimer = 0.42f;
                }
                else
                {
                    _blendSequencing = false;
                }
            }
        }

        if (IsCompleting) return;

        var chunksNow = GetChunks();
        for (var i = 0; i < _bubbleRects.Count && i < chunksNow.Count; i++)
        {
            if (Input.ClickedIn(_bubbleRects[i]))
            {
                _highlightedBubble = i;
                _bubblePops[i] = 1f;
                _highlightTimer = 0.75f;
                _capyBounce = 0.9f;
                Services.Sfx.Play(SfxId.Pop);
                var c = new Vector2(_bubbleRects[i].X + (_bubbleRects[i].Width * 0.5f), _bubbleRects[i].Y + (_bubbleRects[i].Height * 0.5f));
                Particles.BurstSparkles(c, Theme.Yellow, 10, 85f);
                var spokenChunk = chunksNow[i].Length == 1
                    ? Domain.Curriculum.Lexicon.LetterSpeech(chunksNow[i])
                    : chunksNow[i].ToLowerInvariant();
                Services.Speech.Speak(spokenChunk, interrupt: true);
                return;
            }
        }

        if (Input.ClickedIn(_bellRect))
        {
            Services.Sfx.Play(SfxId.Sparkle);
            StartBlendSequence(speak: true);
            return;
        }

        for (var i = 0; i < Exercise.Options.Count && i < _cardRects.Count; i++)
        {
            var opt = Exercise.Options[i];
            if (EliminatedOptionIds.Contains(opt.Id)) continue;

            if (Input.ClickedIn(_cardRects[i]))
            {
                var cardId = CardId("blend", opt.Id);
                var center = new Vector2(_cardRects[i].X + (_cardRects[i].Width * 0.5f), _cardRects[i].Y + (_cardRects[i].Height * 0.5f));
                if (opt.IsCorrect)
                {
                    CardDeckRenderer.TriggerPopBounce(cardId);
                    _capyBounce = 1.2f;
                    Particles.BurstSparkles(center, Theme.Yellow, 20, 140f);
                    RecordCorrect(center, $"Isso! {Text.FormatReading(opt.Text)}!");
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

        // Bancada da Oficina de Sons em moldura Toon 2D Zona A (madeira + creme #FBF5E6)
        var workshopRect = new Rectangle(112f, 170f, 1056f, 166f);
        LessonHudKit.DrawToonReadingCard(workshopRect, highlighted: HintActive);

        // Soft decorative copper rail connecting pipes behind the bubbles
        if (_bubbleRects.Count > 0)
        {
            var pipeY = _bubbleRects[0].Y + (_bubbleRects[0].Height * 0.5f);
            VectorArt.Capsule(
                new Vector2(262f, pipeY),
                new Vector2(_bellRect.X + 12f, pipeY),
                7f,
                Theme.Hex(0xD89B4E));
            VectorArt.Capsule(
                new Vector2(262f, pipeY - 2f),
                new Vector2(_bellRect.X + 12f, pipeY - 2f),
                2.5f,
                Theme.Hex(0xF5CE87));
        }

        // Peças da fábrica nas margens e a capivara engenheira à esquerda da bancada
        DrawFactoryScenery();
        DrawCapybara();

        // Glowing sound bubbles + plus badges
        var chunks = GetChunks();
        var rc = RadianceCascades2D.Active;
        rc?.BeginFrame();

        for (var i = 0; i < _bubbleRects.Count && i < chunks.Count; i++)
        {
            var rect = _bubbleRects[i];
            var hovered = Input.IsHover(rect);
            var active = i == _highlightedBubble;
            var pop = _bubblePops[i];
            var bounceY = (MathF.Sin((Time * 2.6f) + (i * 1.1f)) * 3.5f) - (pop * 8f);
            var drawRect = new Rectangle(rect.X, rect.Y + bounceY, rect.Width, rect.Height);
            var col = i % 2 == 0 ? Theme.SyllableA : Theme.SyllableB;
            var fill = active ? Theme.Yellow.Lighten(0.35f) : hovered ? col.Lighten(0.75f) : Color.White;
            var border = active ? Theme.Orange : col;

            if (!DrawArtBubble(drawRect, i, col, active, hovered, pop, chunks[i]))
            {
                Shapes.DrawCard(drawRect, fill, border, 0.36f, active ? 4.5f : 3f);
                Text.DrawInRect(Text.FormatReading(chunks[i]), drawRect, 34f, border.Darken(0.28f), bold: true);
            }

            if (active || hovered)
                rc?.AddEmitter(new Vector2(drawRect.X + (drawRect.Width * 0.5f), drawRect.Y + (drawRect.Height * 0.5f)), 95f, active ? Theme.Yellow : col, 0.9f);

            // Friendly "+" connector between adjacent sound bubbles
            if (i < _bubbleRects.Count - 1)
            {
                var plusCenter = new Vector2(rect.X + rect.Width + 12f, rect.Y + (rect.Height * 0.5f));
                Raylib.DrawCircleV(plusCenter, 13f, Theme.Hex(0xFFE5A3));
                Text.DrawCentered("+", plusCenter.X, plusCenter.Y, 22f, Theme.Hex(0x8C5214), bold: true);
            }
        }

        // Vapor por trás do botão enquanto os sons se misturam
        DrawSteam();

        // Golden Blend Bell ("Juntar!")
        var bellHover = Input.IsHover(_bellRect);
        var bellCenter = new Vector2(_bellRect.X + (_bellRect.Width * 0.5f), _bellRect.Y + (_bellRect.Height * 0.5f));
        if (!DrawArtButton(bellCenter, bellHover))
        {
            var bellFill = bellHover ? Theme.Yellow : Theme.Hex(0xFFD55A);
            Shapes.DrawCard(_bellRect, bellFill, Theme.Orange, 0.35f, 3.5f);
        }

        Text.DrawCentered("JUNTAR!", bellCenter.X, bellCenter.Y, 22f, Theme.Hex(0x5E3408), bold: true);
        rc?.AddEmitter(new Vector2(_bellRect.X + (_bellRect.Width * 0.5f), _bellRect.Y + (_bellRect.Height * 0.5f)), 110f, Theme.Yellow, 0.72f);

        // Subtle workshop label cleanly inside the bottom cream margin of the bench
        Text.DrawCentered(
            "Toque em cada som ou em JUNTAR para ouvir de novo!",
            640f,
            300f,
            17f,
            Theme.Hex(0x4A4A4A),
            bold: false);

        // Tactile 3D SDF Collectible Illustrated Answer Cards
        for (var i = 0; i < Exercise.Options.Count && i < _cardRects.Count; i++)
        {
            var opt = Exercise.Options[i];
            var rect = _cardRects[i];
            var eliminated = EliminatedOptionIds.Contains(opt.Id);
            var hinted = HintActive && opt.IsCorrect;
            var hovered = !eliminated && !IsCompleting && Input.IsHover(rect);
            var pressed = hovered && Input.Down;
            var accent = hinted ? Theme.Orange : Theme.Playful[i % Theme.Playful.Length];

            var (vis, _, parallax) = CardDeckRenderer.DrawCardSurface(new TactileCardSpec(
                CardId: CardId("blend", opt.Id),
                Rect: rect,
                Fill: hinted ? Theme.Hex(0xFFFDF0) : Theme.Panel,
                Border: eliminated ? Theme.TextSoft : accent,
                Biome: Context.WorldTheme,
                IsHovered: hovered,
                IsPressed: pressed,
                IsSelected: IsCompleting && opt.IsCorrect,
                IsHinted: hinted,
                IsEliminated: eliminated,
                IsCollectibleFoil: hinted || (IsCompleting && opt.IsCorrect),
                Alpha: eliminated ? 0.30f : 1f,
                CornerRadiusPx: 20f,
                BorderWidth: hinted ? 4.5f : 3.2f,
                Time: Time));

            if (hinted)
                rc?.AddEmitter(new Vector2(vis.X + (vis.Width * 0.5f), vis.Y + (vis.Height * 0.5f)), 140f, Theme.Yellow, 0.85f);

            var medallionCenter = new Vector2(vis.X + (vis.Width * 0.5f), vis.Y + 84f);
            CardDeckRenderer.DrawIllustratedMedallion(
                opt.ImageKey,
                medallionCenter,
                114f,
                accent,
                parallax,
                Time,
                alpha: eliminated ? 0.30f : 1f);

            var labelColor = eliminated ? Theme.TextSoft.WithAlpha(0.45f) : Theme.Text;
            var labelRect = new Rectangle(vis.X + 12f, vis.Y + vis.Height - 58f, vis.Width - 24f, 44f);
            Text.DrawInRect(Text.FormatReading(opt.Text), labelRect, 26f, labelColor, bold: true);
        }

        rc?.RenderAndComposite(Services.EffectiveFeatures.RadianceCascadesEnabled, ambientBoost: 0.0f, compositeAlpha: 0.36f);
    }

    // Bolha pintada com uma placa creme opaca para o som (o texto continua com a cor da sílaba)
    private bool DrawArtBubble(Rectangle drawRect, int index, Color syllable, bool active, bool hovered, float pop, string chunk)
    {
        var art = StageArt;
        var bubble = art?.Prop(active ? "mg_10_bubble_yellow" : index % 2 == 0 ? "mg_10_bubble_blue" : "mg_10_bubble_pink") ?? default;
        var center = new Vector2(drawRect.X + (drawRect.Width * 0.5f), drawRect.Y + (drawRect.Height * 0.5f));
        var diameter = BubbleDiameter * (hovered ? 1.05f : 1f) * (1f + (pop * 0.08f));
        if (!MiniGameStageArt.DrawFit(bubble, new Rectangle(center.X - (diameter / 2f), center.Y - (diameter / 2f), diameter, diameter)))
            return false;

        var text = Text.FormatReading(chunk);
        var width = MathF.Max(66f, Text.Measure(text, 34f, bold: true).X + 18f);
        var plate = new Rectangle(center.X - (width / 2f), center.Y - 24f, width, 48f);
        Raylib.DrawRectangleRounded(plate, 0.5f, 12, Theme.Panel);
        Raylib.DrawRectangleRoundedLinesEx(plate, 0.5f, 12, active ? 4f : 2.5f, active ? Theme.Orange : syllable);
        Text.DrawCentered(text, center, 34f, syllable.Darken(0.28f), bold: true);

        if (pop > 0f)
        {
            var ring = art!.Prop("mg_10_vfx_pop_ring");
            DrawPiece(ring, center, 1f + ((1f - pop) * 0.2f * Motion), pop);
        }

        return true;
    }

    // Botão de madeira com uma plaquinha creme por baixo da palavra (a madeira sozinha não dá contraste)
    private bool DrawArtButton(Vector2 center, bool hovered)
    {
        var button = StageArt?.Prop("mg_10_button_juntar") ?? default;
        var grow = hovered ? 1.05f : 1f;
        // A arte cabe na largura da área de toque: nenhuma ponta desenhada fica sem resposta
        var size = new Vector2(_bellRect.Width * grow, 62f * grow);
        if (!MiniGameStageArt.DrawFit(button, new Rectangle(center.X - (size.X / 2f), center.Y - (size.Y / 2f), size.X, size.Y)))
            return false;

        var plate = new Rectangle(center.X - 56f, center.Y - 18f, 112f, 36f);
        Raylib.DrawRectangleRounded(plate, 0.45f, 10, Theme.Panel);
        Raylib.DrawRectangleRoundedLinesEx(plate, 0.45f, 10, hovered ? 3.5f : 2f, Theme.Orange);
        return true;
    }

    // Canos, engrenagens, manômetro e o funil de onde saem as ondas de som, nas margens da tela
    private void DrawFactoryScenery()
    {
        if (StageArt is not { } art)
            return;

        DrawPiece(art.Prop("mg_10_prop_gauge"), new Vector2(56f, 250f), 0.86f);
        DrawPiece(art.Prop("mg_10_prop_valve"), new Vector2(56f, 340f), 0.8f);
        MiniGameStageArt.DrawStanding(art.Prop("mg_10_prop_horn_funnel"), new Vector2(58f, 514f), 128f);
        DrawPiece(art.Prop("mg_10_prop_gears"), new Vector2(1222f, 252f), 0.76f);
        MiniGameStageArt.DrawStanding(art.Prop("mg_10_scenery_pipes"), new Vector2(1214f, 636f), 78f);

        if (_highlightTimer > 0f)
            DrawPiece(art.Prop("mg_10_vfx_sound_waves"), new Vector2(118f, 398f), 0.46f, MathF.Min(1f, _highlightTimer * 3f));
    }

    // Capivara na bancada: alavanca ao juntar, orelha atenta num som, festa no acerto e dúvida gentil num engano
    private void DrawCapybara()
    {
        var bounce = MathF.Sin(_capyBounce * MathF.PI) * 10f;
        var art = StageArt;
        if (art is not null)
        {
            var pose = IsCompleting && !RevealedAnswer
                ? art.Prop("mg_10_pose_capivara_cheer")
                : _oopsTimer > 0f && !IsCompleting
                    ? art.Prop("mg_10_pose_capivara_thinking")
                    : _blendSequencing
                        ? art.Prop("mg_10_pose_capivara_lever")
                        : _highlightTimer > 0f
                            ? art.Prop("mg_10_pose_capivara_listen")
                            : default;
            var feet = CapybaraFeet - new Vector2(0f, bounce);
            if (MiniGameStageArt.DrawStanding(pose, feet, CapybaraHeight)
                || MiniGameStageArt.DrawStanding(art.Prop("mg_10_host_capivara_console"), feet, CapybaraHeight))
            {
                return;
            }
        }

        DrawCapybaraEngineer(new Vector2(198f, 250f - bounce), 0.96f, Time);
    }

    // Vaporzinho saindo de trás do botão JUNTAR (o cano fica escondido pelo botão)
    private void DrawSteam()
    {
        if (_steamTimer <= 0f)
            return;

        var t = 1f - (_steamTimer / SteamSeconds);
        DrawPiece(
            StageArt?.Prop("mg_10_vfx_steam_puff") ?? default,
            new Vector2(_bellRect.X + _bellRect.Width - 26f, _bellRect.Y + 10f - (t * 8f)),
            0.6f + (0.16f * t),
            MathF.Min(1f, _steamTimer * 1.6f));
    }

    // Peça centrada em "center" na escala dada (sem passar de 1,2x); falso quando a peça não existe
    private static bool DrawPiece(ToonSprite sprite, Vector2 center, float scale, float alpha = 1f)
    {
        var size = sprite.LogicalSize * MathF.Min(scale, ArtMaxScale);
        return MiniGameStageArt.DrawFit(
            sprite,
            new Rectangle(center.X - (size.X * 0.5f), center.Y - (size.Y * 0.5f), size.X, size.Y),
            alpha);
    }

    private IReadOnlyList<string> GetChunks()
    {
        if (Exercise.TargetSequence.Count > 0)
            return Exercise.TargetSequence;
        if (Exercise.PromptSyllables.Count > 0)
            return Exercise.PromptSyllables;
        return [Exercise.Focus];
    }

    private void StartBlendSequence(bool speak)
    {
        _blendSequencing = true;
        _sequenceIndex = 0;
        _sequenceTimer = 0.06f;
        if (speak)
            _steamTimer = SteamSeconds;
        if (speak && !string.IsNullOrWhiteSpace(Exercise.PromptSpeech))
        {
            var text = HintActive
                ? $"{Exercise.PromptSpeech}... {Exercise.Focus.ToLowerInvariant()}"
                : Exercise.PromptSpeech;
            Services.Speech.Speak(text, interrupt: true);
        }
    }

    private static void DrawCapybaraEngineer(Vector2 center, float scale, float time)
    {
        var s = scale;
        var fur = Theme.Hex(0x9C6B43);
        var furLight = Theme.Hex(0xBD8A5E);
        var snout = Theme.Hex(0x6C4427);
        var brass = Theme.Hex(0xE0A83E);
        var earTwitch = MathF.Sin(time * 3.1f) * 1.6f * s;

        VectorArt.SoftShadow(center + new Vector2(0f, 38f * s), 44f * s, 10f * s);
        // Plump capybara body + warm belly
        Raylib.DrawEllipseV(center + new Vector2(-4f * s, 16f * s), 42f * s, 26f * s, fur);
        Raylib.DrawEllipseV(center + new Vector2(2f * s, 20f * s), 26f * s, 16f * s, furLight);
        // Cute rounded ears
        Raylib.DrawCircleV(center + new Vector2(-18f * s, -22f * s + earTwitch), 9f * s, fur);
        Raylib.DrawCircleV(center + new Vector2(10f * s, -24f * s - earTwitch), 9f * s, fur);
        Raylib.DrawCircleV(center + new Vector2(-18f * s, -22f * s + earTwitch), 5f * s, snout);
        // Classic blocky-cute capybara head & muzzle
        Raylib.DrawEllipseV(center + new Vector2(2f * s, -6f * s), 34f * s, 24f * s, fur);
        Raylib.DrawEllipseV(center + new Vector2(22f * s, -2f * s), 19f * s, 15f * s, furLight);
        Raylib.DrawEllipseV(center + new Vector2(31f * s, -6f * s), 7f * s, 5f * s, snout);
        // Friendly eye & brass inventor goggles perched on forehead
        Raylib.DrawCircleV(center + new Vector2(10f * s, -10f * s), 4.2f * s, Theme.Hex(0x231812));
        Raylib.DrawCircleV(center + new Vector2(11.5f * s, -11.5f * s), 1.5f * s, Color.White);
        Raylib.DrawCircleV(center + new Vector2(-2f * s, -22f * s), 9f * s, brass);
        Raylib.DrawCircleV(center + new Vector2(-2f * s, -22f * s), 6f * s, Theme.Sky.Lighten(0.35f));
        Raylib.DrawCircleV(center + new Vector2(13f * s, -22f * s), 9f * s, brass);
        Raylib.DrawCircleV(center + new Vector2(13f * s, -22f * s), 6f * s, Theme.Sky.Lighten(0.35f));
        // Cheerful smile
        Raylib.DrawLineEx(center + new Vector2(22f * s, 5f * s), center + new Vector2(30f * s, 3f * s), 2.5f * s, snout);
    }
}
