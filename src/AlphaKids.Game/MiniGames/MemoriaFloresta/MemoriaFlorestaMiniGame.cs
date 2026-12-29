using System.Numerics;
using AlphaKids.Domain.Curriculum;
using AlphaKids.Domain.Exercises;
using AlphaKids.Game.Art;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.MiniGames.MemoriaFloresta;

/// <summary>
/// Minigame 13: Memória da Floresta (<see cref="ExerciseType.MemoryMatch"/>).
/// Collectible 3D SDF forest cards arranged in a calm 3×2 or 4×2 grid pairing written words
/// (with optional dyslexia syllable colors) against rich illustrated Brazilian cards.
/// Zero punitive timer; generous 1.15 s lookback on mismatches and 2-Bone IK Lalá pair hints.
/// </summary>
[MiniGame(ExerciseType.MemoryMatch)]
public sealed partial class MemoriaFlorestaMiniGame : MiniGameBase
{
    protected override int StageArtNumber => 12;

    private readonly List<MemoryCard> _cards = [];
    private int _firstOpenIndex = -1;
    private int _secondOpenIndex = -1;
    private float _mismatchHoldTimer;
    private float _openingPeekTimer;
    private float _peekHintTimer;
    private int _hintIndexA = -1;
    private int _hintIndexB = -1;
    private int _matchedPairs;
    private int _totalPairs;

    protected override bool AutoSpeakPrompt => false;

    // Frase do topo remontada só quando um par novo é encontrado
    private string _instruction = "";
    private int _instructionPairs = -1;

    protected override void OnStart()
    {
        _cards.Clear();
        _firstOpenIndex = -1;
        _secondOpenIndex = -1;
        _mismatchHoldTimer = 0f;
        _instructionPairs = -1;
        _openingPeekTimer = 1.65f; // Warm brief opening glimpse reducing working-memory overload!
        _peekHintTimer = 0f;
        _hintIndexA = -1;
        _hintIndexB = -1;
        _matchedPairs = 0;
        _matchTimer = 0f;
        _matchA = -1;
        _matchB = -1;

        var count = Exercise.Options.Count;
        _totalPairs = Math.Max(1, count / 2);
        var cols = count <= 6 ? 3 : 4;
        var rows = (int)MathF.Ceiling(count / (float)cols);
        var cardW = cols <= 3 ? 214f : 196f;
        var cardH = 186f;
        var gapX = cols <= 3 ? 34f : 24f;
        var gapY = 22f;
        var totalW = (cols * cardW) + ((cols - 1) * gapX);
        var totalH = (rows * cardH) + ((rows - 1) * gapY);
        var startX = (VirtualScreen.Width - totalW) * 0.5f;
        var startY = 182f + MathF.Max(0f, (414f - totalH) * 0.5f);

        for (var i = 0; i < count; i++)
        {
            var opt = Exercise.Options[i];
            var col = i % cols;
            var row = i / cols;
            var lex = Lexicon.FindWord(opt.Text);
            _cards.Add(new MemoryCard
            {
                Option = opt,
                Rect = new Rectangle(startX + (col * (cardW + gapX)), startY + (row * (cardH + gapY)), cardW, cardH),
                Syllables = lex?.Syllables ?? [opt.Text],
                FlipProgress = 1f,
                TargetFlip = 0f,
            });
        }
    }

    protected override void ActivateHint()
    {
        base.ActivateHint();
        // Identify an unmatched pair (prioritizing the mate of any currently flipped card!)
        _hintIndexA = -1;
        _hintIndexB = -1;

        if (_firstOpenIndex >= 0 && _firstOpenIndex < _cards.Count && !_cards[_firstOpenIndex].Matched)
        {
            var open = _cards[_firstOpenIndex];
            for (var i = 0; i < _cards.Count; i++)
            {
                if (i != _firstOpenIndex && !_cards[i].Matched && IsMatchingPair(open, _cards[i]))
                {
                    _hintIndexA = _firstOpenIndex;
                    _hintIndexB = i;
                    break;
                }
            }
        }

        if (_hintIndexA < 0)
        {
            for (var i = 0; i < _cards.Count; i++)
            {
                if (_cards[i].Matched) continue;
                for (var j = i + 1; j < _cards.Count; j++)
                {
                    if (!_cards[j].Matched && IsMatchingPair(_cards[i], _cards[j]))
                    {
                        _hintIndexA = i;
                        _hintIndexB = j;
                        break;
                    }
                }

                if (_hintIndexA >= 0) break;
            }
        }

        _peekHintTimer = 2.0f;
    }

    protected override Vector2? GetHintTargetPosition()
    {
        var idx = _hintIndexB >= 0 ? _hintIndexB : _hintIndexA;
        if (idx >= 0 && idx < _cards.Count && !_cards[idx].Matched)
        {
            var r = _cards[idx].Rect;
            return new Vector2(r.X + (r.Width * 0.5f), r.Y + (r.Height * 0.5f));
        }

        return null;
    }

    protected override void OnRevealAnswer()
    {
        // Flip all cards gently open on 3rd mismatch so child sees every word-picture connection warmly
        foreach (var card in _cards)
            card.TargetFlip = 1f;
    }

    protected override void OnUpdate(float dt)
    {
        if (_openingPeekTimer > 0f)
            _openingPeekTimer = MathF.Max(0f, _openingPeekTimer - dt);

        if (_peekHintTimer > 0f)
            _peekHintTimer = MathF.Max(0f, _peekHintTimer - dt);

        if (_matchTimer > 0f)
            _matchTimer = MathF.Max(0f, _matchTimer - dt);

        foreach (var card in _cards)
        {
            var desired = card.Matched || card.FaceUp || _openingPeekTimer > 0f || (_peekHintTimer > 0f && IsHintedCard(card)) ? 1f : card.TargetFlip;
            card.FlipProgress += (desired - card.FlipProgress) * MathF.Min(1f, dt * 11f);
        }

        if (_openingPeekTimer > 0f) return;

        if (_mismatchHoldTimer > 0f)
        {
            _mismatchHoldTimer -= dt;
            if (_mismatchHoldTimer <= 0f)
            {
                if (_firstOpenIndex >= 0 && _firstOpenIndex < _cards.Count)
                {
                    _cards[_firstOpenIndex].FaceUp = false;
                    _cards[_firstOpenIndex].TargetFlip = 0f;
                }

                if (_secondOpenIndex >= 0 && _secondOpenIndex < _cards.Count)
                {
                    _cards[_secondOpenIndex].FaceUp = false;
                    _cards[_secondOpenIndex].TargetFlip = 0f;
                }

                _firstOpenIndex = -1;
                _secondOpenIndex = -1;
            }

            return;
        }

        if (IsCompleting) return;

        for (var i = 0; i < _cards.Count; i++)
        {
            var card = _cards[i];
            if (card.Matched || card.FaceUp) continue;

            if (Input.ClickedIn(card.Rect))
            {
                card.FaceUp = true;
                card.TargetFlip = 1f;
                Services.Sfx.Play(SfxId.Click);
                Services.Speech.Speak(card.Option.Speech ?? card.Option.Text.ToLowerInvariant(), interrupt: true);

                if (_firstOpenIndex < 0)
                {
                    _firstOpenIndex = i;
                }
                else
                {
                    _secondOpenIndex = i;
                    var first = _cards[_firstOpenIndex];
                    if (IsMatchingPair(first, card))
                    {
                        first.Matched = true;
                        card.Matched = true;
                        _matchedPairs++;
                        _matchTimer = MatchCheerSeconds;
                        _matchA = _firstOpenIndex;
                        _matchB = i;
                        _firstOpenIndex = -1;
                        _secondOpenIndex = -1;
                        _hintIndexA = -1;
                        _hintIndexB = -1;

                        CardDeckRenderer.TriggerPopBounce(CardId("mem", first.Option.Id));
                        CardDeckRenderer.TriggerPopBounce(CardId("mem", card.Option.Id));

                        var c1 = new Vector2(first.Rect.X + (first.Rect.Width * 0.5f), first.Rect.Y + (first.Rect.Height * 0.5f));
                        var c2 = new Vector2(card.Rect.X + (card.Rect.Width * 0.5f), card.Rect.Y + (card.Rect.Height * 0.5f));
                        Particles.BurstSparkles(c1, Theme.Yellow, 14, 100f);
                        Particles.BurstSparkles(c2, Theme.Yellow, 14, 100f);
                        Services.Sfx.Play(SfxId.Sparkle);

                        if (_matchedPairs >= _totalPairs)
                        {
                            RecordCorrect(new Vector2(640f, 380f), "Você encontrou todos os pares da floresta!");
                        }
                        else
                        {
                            FeedbackBanner = $"Par encontrado: {Text.FormatReading(card.Option.Text)}! ({_matchedPairs}/{_totalPairs})";
                            FeedbackColor = Theme.Green;
                            MascotMood = MascotMood.Celebrating;
                        }
                    }
                    else
                    {
                        CardDeckRenderer.TriggerGentleWobble(CardId("mem", first.Option.Id));
                        CardDeckRenderer.TriggerGentleWobble(CardId("mem", card.Option.Id));
                        _mismatchHoldTimer = 1.15f;
                        // Record gentle mismatch without eliminating the card (it remains playable!)
                        RecordWrong($"{first.Option.Text} != {card.Option.Text}", optionIdToFade: null);
                    }
                }

                return;
            }
        }
    }

    protected override void OnDraw()
    {
        if (_instructionPairs != _matchedPairs)
        {
            _instructionPairs = _matchedPairs;
            _instruction = $"Encontre os pares ({_matchedPairs}/{_totalPairs}): junte palavra e figura!";
        }

        DrawInstructionBar(_instruction);

        var rc = RadianceCascades2D.Active;
        rc?.BeginFrame();
        var art = StageArt;
        var back = art?.Prop("mg_12_card_back") ?? default;
        var blank = art?.Prop("mg_12_card_word_blank") ?? default;
        DrawMatchBurst(art);

        for (var i = 0; i < _cards.Count; i++)
        {
            var card = _cards[i];
            var hovered = !card.Matched && !card.FaceUp && !IsCompleting && _mismatchHoldTimer <= 0f && Input.IsHover(card.Rect);
            var hinted = HintActive && IsHintedIndex(i) && !card.Matched;

            // Smooth horizontal 3D flip projection: 0..0.5 shows card back, 0.5..1 shows card front
            var angle = card.FlipProgress * MathF.PI;
            var widthScale = MathF.Max(0.08f, MathF.Abs(MathF.Cos(angle)));
            var showingFront = card.FlipProgress >= 0.5f;

            // Peça pintada da face à mostra; sem ela, a carta vetorial inteira
            var picture = art is null || card.Option.ImageKey is null ? default : PictureArt(art, card.Option.ImageKey);
            var piece = !showingFront ? back : picture.IsAlive ? picture : blank;
            var painted = piece.IsAlive;

            var cx = card.Rect.X + (card.Rect.Width * 0.5f);
            var faceWidth = !painted ? card.Rect.Width : showingFront ? FaceWidth(card) : ArtCardWidth;
            var scaledW = faceWidth * widthScale;
            var flipRect = new Rectangle(cx - (scaledW * 0.5f), card.Rect.Y, scaledW, card.Rect.Height);

            var border = card.Matched
                ? Theme.Green
                : hinted
                    ? Theme.Orange
                    : painted
                        ? Theme.Hex(0x8A5A32)
                        : showingFront
                            ? Theme.Primary
                            : Theme.Hex(0x2E8B57);
            var fill = painted
                ? Theme.Hex(0xE9CFA3)
                : card.Matched
                    ? Theme.Hex(0xF1FBF3)
                    : showingFront
                        ? Theme.Panel
                        : Theme.Hex(0x2E9664);

            var (vis, _, parallax) = CardDeckRenderer.DrawCardSurface(new TactileCardSpec(
                CardId: CardId("mem", card.Option.Id),
                Rect: flipRect,
                Fill: fill,
                Border: border,
                Biome: Context.WorldTheme,
                IsHovered: hovered,
                IsPressed: hovered && Input.Down,
                IsSelected: card.Matched,
                IsHinted: hinted,
                IsEliminated: false,
                IsCollectibleFoil: card.Matched || hinted,
                Alpha: 1f,
                CornerRadiusPx: painted ? 14f : 18f,
                BorderWidth: card.Matched || hinted ? 4f : 3f,
                Time: Time));

            if (card.Matched || hinted)
                rc?.AddEmitter(new Vector2(vis.X + (vis.Width * 0.5f), vis.Y + (vis.Height * 0.5f)), 115f, card.Matched ? Theme.Green : Theme.Yellow, 0.65f);

            if (painted)
            {
                DrawCardArt(piece, vis, settled: widthScale > 0.98f);
                if (card.Matched)
                    DrawMatchFrame(art, vis);
            }

            if (widthScale < 0.24f) continue;

            if (!showingFront)
            {
                if (painted) continue;

                // Botanical Brazilian forest leaf emblem on card back
                var center = new Vector2(vis.X + (vis.Width * 0.5f), vis.Y + (vis.Height * 0.5f));
                Raylib.DrawCircleV(center, MathF.Min(vis.Width, vis.Height) * 0.27f, Theme.Hex(0x237950));
                Shapes.DrawStar(center, MathF.Min(vis.Width, vis.Height) * 0.16f, Theme.Yellow.WithAlpha(0.9f), MathF.Sin(Time * 1.6f + i) * 10f);
                Text.DrawCentered("?", center.X, center.Y + 46f, 22f, Theme.Hex(0xD8F8E3), bold: true);
            }
            else if (!string.IsNullOrWhiteSpace(card.Option.ImageKey))
            {
                // Picture card
                if (!picture.IsAlive)
                {
                    var medCenter = new Vector2(vis.X + (vis.Width * 0.5f), vis.Y + (vis.Height * 0.48f));
                    CardDeckRenderer.DrawIllustratedMedallion(
                        card.Option.ImageKey,
                        medCenter,
                        MathF.Min(vis.Width - 28f, 118f),
                        card.Matched ? Theme.Green : Theme.Primary,
                        parallax,
                        Time * Motion,
                        drawBackingRing: !(painted && IconLibrary.HasPaintedWord(card.Option.ImageKey)));
                }

                if (card.Matched)
                {
                    if (painted)
                        Mg11To15ArtKit.Plate(new Rectangle(vis.X + 14f, vis.Y + vis.Height - 38f, vis.Width - 28f, 28f), Mg11To15ArtKit.Cream);
                    Text.DrawCentered(Text.FormatReading(card.Option.Text), vis.X + (vis.Width * 0.5f), vis.Y + vis.Height - 24f, 20f, Theme.Green.Darken(0.55f), bold: true);
                }
            }
            else
            {
                // Written word card (with dyslexia-friendly syllable coloring!)
                var center = new Vector2(vis.X + (vis.Width * 0.5f), vis.Y + (vis.Height * 0.50f));
                if (painted)
                {
                    // A plaquinha cobre a palavra inteira, mesmo a mais longa da carta mais estreita
                    var plateW = Math.Clamp(card.TextWidth + 16f, vis.Width - 16f, MathF.Max(vis.Width - 16f, vis.Width - 3f));
                    Mg11To15ArtKit.Plate(new Rectangle(vis.X + ((vis.Width - plateW) * 0.5f), center.Y - 24f, plateW, 48f), Theme.Panel, roundness: 0.35f);
                }

                // A largura da carta lógica manda (a peça pintada é mais estreita): igual ao desenho vetorial
                if (ShowSyllableColors && card.Syllables.Count >= 2 && card.Rect.Width * widthScale >= 140f)
                {
                    Text.DrawSyllablesCentered(card.Syllables, center, 32f, true, Theme.Text);
                }
                else
                {
                    var textRect = new Rectangle(vis.X + 12f, vis.Y + 26f, vis.Width - 24f, vis.Height - 52f);
                    Text.DrawInRect(Text.FormatReading(card.Option.Text), textRect, 30f, Theme.Text, bold: true);
                }

                // Sobre a carta pintada o rótulo ganha a própria plaquinha (o veio escuro da madeira passa atrás)
                if (painted)
                    Mg11To15ArtKit.Plate(new Rectangle(vis.X + (vis.Width * 0.5f) - 46f, vis.Y + vis.Height - 35f, 92f, 22f), Mg11To15ArtKit.Cream, roundness: 0.6f);
                Text.DrawCentered("PALAVRA", vis.X + (vis.Width * 0.5f), vis.Y + vis.Height - 24f, 14f, Theme.Hex(0x4A2F18), bold: true);
            }
        }

        DrawForestLife(art);

        rc?.RenderAndComposite(Services.EffectiveFeatures.RadianceCascadesEnabled, ambientBoost: 0f, compositeAlpha: 0.34f);
    }

    private bool IsHintedIndex(int index) => index == _hintIndexA || index == _hintIndexB;

    private bool IsHintedCard(MemoryCard card)
    {
        var idx = _cards.IndexOf(card);
        return IsHintedIndex(idx);
    }

    private static bool IsMatchingPair(MemoryCard a, MemoryCard b) =>
        a.Option.Text.Equals(b.Option.Text, StringComparison.OrdinalIgnoreCase)
        && ((a.Option.ImageKey is null) != (b.Option.ImageKey is null));

    private sealed class MemoryCard
    {
        public required ExerciseOption Option { get; init; }
        public required Rectangle Rect { get; init; }
        public required IReadOnlyList<string> Syllables { get; init; }
        public bool FaceUp { get; set; }
        public bool Matched { get; set; }
        public float FlipProgress { get; set; }
        public float TargetFlip { get; set; }

        /// <summary>Largura do desenho pintado da face (zero até ser medida).</summary>
        public float FaceWidth { get; set; }

        /// <summary>Largura da palavra escrita (só nas cartas de palavra, medida junto com a face).</summary>
        public float TextWidth { get; set; }
    }
}
