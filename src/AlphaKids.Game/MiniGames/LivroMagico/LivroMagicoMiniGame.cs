using System.Globalization;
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

namespace AlphaKids.Game.MiniGames.LivroMagico;

/// <summary>
/// Minigame 8 — Livro Mágico (<see cref="ExerciseType.WordRead"/> and <see cref="ExerciseType.SentenceRead"/>).
/// Enchanted open storybook where the child reads the left page first (never auto-spoken until hint!)
/// and picks the matching illustrated card on the right page.
/// With the illustrated art (<c>mg_08</c>) the word cards are painted picture cards and a reading Lalá, a lantern,
/// fireflies and books decorate the room; every piece that is missing falls back to the vector drawing.
/// </summary>
[MiniGame(ExerciseType.WordRead)]
[MiniGame(ExerciseType.SentenceRead)]
public sealed class LivroMagicoMiniGame : MiniGameBase
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private static readonly Rectangle BookOuter = new(152, 182, 976, 412);
    private static readonly Rectangle LeftPage = new(174, 196, 456, 380);
    private static readonly Rectangle RightPage = new(650, 196, 456, 380);

    private const string BlankCardId = "mg_08_card_blank";

    // Arte nunca ampliada além de ~1,2x o tamanho lógico (o cartão ainda cresce um pouco sob o dedo e no acerto)
    private const float ArtMaxScale = 1.2f;
    private const float CardArtScale = 1.15f;
    private const float OopsSeconds = 1.6f;
    private const float PageTurnSeconds = 1.1f;
    private const float BurstSeconds = 0.9f;
    private const float PopSeconds = 0.45f;

    // Cores de leitura sobre o pergaminho: pelo menos 7:1
    private static readonly Color DeepBlue = new(16, 65, 129, 255);
    private static readonly Color DeepGreen = new(20, 83, 45, 255);
    private static readonly Color CaptionInk = new(74, 74, 74, 255);
    private static readonly Color HintInk = new(122, 62, 0, 255);

    private static readonly Vector2 HostFeet = new(1206f, 552f);

    private readonly List<BookCard> _cards = [];
    private readonly List<MagicMote> _motes = [];

    private float _openProgress;
    private string? _chosenCorrectId;
    private string? _revealedId;
    private bool _allFigureCards;
    private float _oopsTimer;
    private float _burstTimer;
    private Vector2 _burstAnchor;

    protected override int StageArtNumber => 8;

    protected override string StageBackdrop => MiniGameStageArt.LibraryContext;

    protected override void OnStart()
    {
        _cards.Clear();
        _motes.Clear();
        _openProgress = 0f;
        _chosenCorrectId = null;
        _revealedId = null;
        _oopsTimer = 0f;
        _burstTimer = 0f;

        Services.Sfx.Play(SfxId.PageTurn);
        Timeline.Tween(0.46f, v => _openProgress = v, Easing.OutBack);

        BuildOptionCards();
        BuildMagicMotes();
    }

    protected override void OnUpdate(float dt)
    {
        _oopsTimer = MathF.Max(0f, _oopsTimer - dt);
        _burstTimer = MathF.Max(0f, _burstTimer - dt);

        // Drift gentle golden sparkles around the enchanted book
        for (var i = 0; i < _motes.Count; i++)
        {
            var m = _motes[i];
            m.Y -= m.Speed * dt * Motion; // Conforto: brilhos parados
            if (m.Y < BookOuter.Y - 26f)
                m.Y = BookOuter.Y + BookOuter.Height + 12f;
            _motes[i] = m;
        }

        // Update option card hover, shake, fade, and celebration animations
        for (var i = 0; i < _cards.Count; i++)
        {
            var card = _cards[i];
            var eliminated = EliminatedOptionIds.Contains(card.Option.Id);

            if (card.ShakeTimer > 0f)
                card.ShakeTimer = MathF.Max(0f, card.ShakeTimer - dt);

            card.PopTimer = MathF.Max(0f, card.PopTimer - dt);

            var targetAlpha = eliminated ? 0.28f : 1f;
            card.Alpha = Easing.Lerp(card.Alpha, targetAlpha, Math.Clamp(dt * 7f, 0f, 1f));

            var canInteract = !IsCompleting && !eliminated && _openProgress > 0.75f;
            var hovered = canInteract && Input.IsHover(card.Rect);
            card.HoverT = Easing.Lerp(card.HoverT, hovered ? 1f : 0f, Math.Clamp(dt * 12f, 0f, 1f));
        }

        if (IsCompleting || _openProgress < 0.75f)
            return;

        for (var i = 0; i < _cards.Count; i++)
        {
            var card = _cards[i];
            var opt = card.Option;
            if (EliminatedOptionIds.Contains(opt.Id))
                continue;

            if (!Input.ClickedIn(card.Rect))
                continue;

            var center = GetCardCenter(card.Rect);
            if (opt.IsCorrect)
            {
                _chosenCorrectId = opt.Id;
                card.PopTimer = PopSeconds;
                _burstAnchor = BurstAnchor(card.Rect);
                _burstTimer = BurstSeconds;
                Particles.BurstSparkles(center, Theme.Yellow, 26, 165f);
                var spoken = FormatSpokenWord(opt);
                var praise = Exercise.Type == ExerciseType.WordRead
                    ? $"Que leitura linda! {spoken}!"
                    : $"Muito bem! {spoken}!";
                CardDeckRenderer.TriggerPopBounce(CardId("livro", opt.Id));
                RecordCorrect(center, praise);
            }
            else
            {
                card.ShakeTimer = 0.45f;
                _oopsTimer = OopsSeconds;
                CardDeckRenderer.TriggerGentleWobble(CardId("livro", opt.Id), 9f);
                RecordWrong(opt.Text, opt.Id);
            }

            break;
        }
    }

    protected override Vector2? GetHintTargetPosition()
    {
        foreach (var card in _cards)
        {
            if (card.Option.IsCorrect && !EliminatedOptionIds.Contains(card.Option.Id))
                return GetCardCenter(card.Rect);
        }

        return null;
    }

    protected override void OnDraw()
    {
        DrawInstructionBar();
        DrawRoomScenery();
        DrawDeskAndAmbientGlow();
        DrawOpenBook();
        DrawPageTurn();
        DrawHost();
        DrawSparkleBurst();
        DrawMagicMotes();
        RenderBookRadiance2D();
    }

    private void RenderBookRadiance2D()
    {
        var rc = Services.Radiance2D;
        rc.BeginFrame();

        // Subtle enchanted warm glow radiating from the open storybook spine & hinted card
        var pulse = 0.75f + (0.25f * MathF.Sin(Time * 2.4f));
        rc.AddEmitter(new Vector2(640f, 340f), 260f, Theme.Hex(0xFFE58A), intensity: 0.42f * pulse, softness: 3.4f);

        if (HintActive && GetHintTargetPosition() is { } hintPos)
            rc.AddEmitter(hintPos, 175f, Theme.Yellow, intensity: 0.75f, softness: 2.5f);

        rc.RenderAndComposite(Services.EffectiveFeatures.RadianceCascadesEnabled, ambientBoost: 0f, compositeAlpha: 0.34f);
    }

    protected override void OnRevealAnswer()
    {
        foreach (var card in _cards)
        {
            if (!card.Option.IsCorrect)
                continue;

            _revealedId = card.Option.Id;
            _burstAnchor = BurstAnchor(card.Rect);
            _burstTimer = BurstSeconds;
            Particles.BurstSparkles(GetCardCenter(card.Rect), Theme.Yellow, 22, 130f);
            break;
        }
    }

    private void BuildOptionCards()
    {
        var count = Exercise.Options.Count;
        if (count == 0)
            return;

        // Quando o atlas unificado lexicon_icons está residente, todas as cartas usam o papel em branco + aquarela nova
        // (evita misturar cartas pré-pintadas legadas de mg_08 com as novas aquarelas de palavras)
        var stage = StageArt;
        _allFigureCards = stage is not null && IconLibrary.ActiveLexicon is not { IsAvailable: true };
        for (var i = 0; i < count && _allFigureCards; i++)
        {
            var id = FigureCardId(Exercise.Options[i].ImageKey);
            _allFigureCards = id is not null && stage!.Prop(id).LogicalSize.X > 0f;
        }

        var rects = ComputeRightPageCardRects(count);
        for (var i = 0; i < count; i++)
        {
            var card = new BookCard
            {
                Option = Exercise.Options[i],
                ArtId = _allFigureCards ? FigureCardId(Exercise.Options[i].ImageKey) ?? BlankCardId : BlankCardId,
                Rect = rects[i],
                Alpha = 1f,
                Scale = 0f,
                HoverT = 0f,
                ShakeTimer = 0f,
            };
            _cards.Add(card);

            var captured = card;
            Timeline.Tween(0.38f, v => captured.Scale = v, Easing.OutBack, delaySeconds: 0.14f + (0.06f * i));
        }
    }

    private static string? FigureCardId(string? imageKey) => imageKey switch
    {
        "sapo" => "mg_08_card_sapo",
        "gato" => "mg_08_card_gato",
        "bola" => "mg_08_card_bola",
        "casa" => "mg_08_card_casa",
        _ => null,
    };

    private static List<Rectangle> ComputeRightPageCardRects(int count)
    {
        var rects = new List<Rectangle>(count);
        const float padX = 24f;
        const float padY = 20f;
        var innerW = RightPage.Width - (padX * 2f);
        var innerH = RightPage.Height - (padY * 2f);

        if (count == 1)
        {
            rects.Add(new Rectangle(RightPage.X + 88f, RightPage.Y + 96f, 280f, 188f));
            return rects;
        }

        if (count == 2)
        {
            const float gap = 20f;
            var h = (innerH - gap) / 2f;
            rects.Add(new Rectangle(RightPage.X + padX, RightPage.Y + padY, innerW, h));
            rects.Add(new Rectangle(RightPage.X + padX, RightPage.Y + padY + h + gap, innerW, h));
            return rects;
        }

        // 3 or 4 options: spacious 2x2 grid (every card is ~196x162 px, >= 180x150 px)
        const float gapX = 16f;
        const float gapY = 16f;
        var cardW = (innerW - gapX) / 2f;
        var cardH = (innerH - gapY) / 2f;

        if (count == 3)
        {
            rects.Add(new Rectangle(RightPage.X + padX, RightPage.Y + padY, cardW, cardH));
            rects.Add(new Rectangle(RightPage.X + padX + cardW + gapX, RightPage.Y + padY, cardW, cardH));
            var centerX = RightPage.X + ((RightPage.Width - cardW) / 2f);
            rects.Add(new Rectangle(centerX, RightPage.Y + padY + cardH + gapY, cardW, cardH));
            return rects;
        }

        var cols = 2;
        var rows = (int)Math.Ceiling(count / 2f);
        var gridCardH = (innerH - (gapY * (rows - 1))) / rows;
        for (var i = 0; i < count; i++)
        {
            var col = i % cols;
            var row = i / cols;
            rects.Add(new Rectangle(
                RightPage.X + padX + (col * (cardW + gapX)),
                RightPage.Y + padY + (row * (gridCardH + gapY)),
                cardW,
                gridCardH));
        }

        return rects;
    }

    private void BuildMagicMotes()
    {
        for (var i = 0; i < 16; i++)
        {
            var x = (i % 2 == 0)
                ? BookOuter.X - 30f + ((float)Services.Random.NextDouble() * 60f)
                : BookOuter.X + BookOuter.Width - 30f + ((float)Services.Random.NextDouble() * 60f);
            if (i >= 10)
                x = BookOuter.X + 80f + ((float)Services.Random.NextDouble() * (BookOuter.Width - 160f));

            _motes.Add(new MagicMote
            {
                X = x,
                Y = BookOuter.Y + ((float)Services.Random.NextDouble() * BookOuter.Height),
                Speed = 12f + ((float)Services.Random.NextDouble() * 18f),
                Phase = (float)(Services.Random.NextDouble() * Math.PI * 2.0),
                Size = 4f + ((float)Services.Random.NextDouble() * 5f),
            });
        }
    }

    // Lampião, pote de vagalumes e livros nas margens, fora do livro, do poleiro e da barra de instrução
    private void DrawRoomScenery()
    {
        if (StageArt is not { } art)
            return;

        MiniGameStageArt.DrawStanding(art.Prop("mg_08_prop_lantern"), new Vector2(72f, 518f), 150f);
        var drift = new Vector2(MathF.Sin(Time * 0.9f) * 6f, MathF.Sin(Time * 1.4f) * 5f) * Motion;
        DrawPiece(art.Prop("mg_08_vfx_fireflies_glow"), new Vector2(70f, 300f) + drift, 0.8f);
        DrawPiece(art.Prop("mg_08_prop_jar_fireflies"), new Vector2(1204f, 280f + (MathF.Sin(Time * 1.2f) * 4f * Motion)), 0.66f);
        MiniGameStageArt.DrawStanding(art.Prop("mg_08_prop_books_stack"), new Vector2(1192f, 636f), 74f);
    }

    // Lalá leitora na margem direita: vira a página no começo, festeja no acerto e pensa junto num engano
    private void DrawHost()
    {
        if (SuppressStaticLalaHost || StageArt is not { } art)
            return;

        if (IsCompleting && !RevealedAnswer)
        {
            var hop = MathF.Abs(MathF.Sin(Time * 5f)) * 6f * Motion;
            if (MiniGameStageArt.DrawStanding(art.Prop("mg_08_pose_lala_cheer"), HostFeet - new Vector2(0f, hop), 124f))
                return;
        }
        else if (_oopsTimer > 0f && !IsCompleting)
        {
            if (MiniGameStageArt.DrawStanding(art.Prop("mg_08_pose_lala_thinking"), HostFeet, 120f))
                return;
        }
        else if (RealTime < PageTurnSeconds && MiniGameStageArt.DrawStanding(art.Prop("mg_08_pose_lala_turn_page"), HostFeet, 112f))
        {
            return;
        }

        MiniGameStageArt.DrawStanding(art.Prop("mg_08_host_lala_reading"), HostFeet, 122f);
    }

    // Folhas virando no alto do livro enquanto ele se abre
    private void DrawPageTurn()
    {
        if (RealTime >= PageTurnSeconds || StageArt is not { } art)
            return;

        var t = RealTime / PageTurnSeconds;
        var piece = art.Prop(t < 0.5f ? "mg_08_vfx_page_turn_a" : "mg_08_vfx_page_turn_b");
        DrawPiece(piece, new Vector2(652f, 214f - (t * 10f * Motion)), 0.9f, MathF.Min(1f, (1f - t) * 2.5f));
    }

    // Nas frases o cartão traz a palavra no meio: o brilho pintado fica na borda de cima, sem cobrir a leitura
    private Vector2 BurstAnchor(Rectangle card) =>
        Exercise.Type == ExerciseType.SentenceRead ? new Vector2(card.X + (card.Width * 0.5f), card.Y) : GetCardCenter(card);

    private void DrawSparkleBurst()
    {
        if (_burstTimer <= 0f)
            return;

        var t = 1f - (_burstTimer / BurstSeconds);
        DrawPiece(
            StageArt?.Prop("mg_08_vfx_sparkle_burst") ?? default,
            _burstAnchor,
            0.6f + (0.6f * MathF.Min(1f, t * 2f)),
            MathF.Min(1f, _burstTimer * 2f));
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

    private void DrawDeskAndAmbientGlow()
    {
        // Cozy wooden desk surface beneath the storybook (stays clear of bottom-left Lalá)
        var desk = new Rectangle(152, 548, 976, 58);
        Raylib.DrawRectangleRounded(new Rectangle(desk.X, desk.Y + 6, desk.Width, desk.Height), 0.35f, 10, Theme.Shadow);
        Raylib.DrawRectangleRounded(desk, 0.35f, 10, Theme.Wood.Darken(0.10f));
        Raylib.DrawRectangleRounded(
            new Rectangle(desk.X + 10, desk.Y + 4, desk.Width - 20, 14),
            0.5f,
            8,
            Theme.Wood.Lighten(0.18f).WithAlpha(0.55f));

        // Soft enchanted golden aura pulsing gently behind the open book
        var auraPulse = Easing.SmoothPulse(Time, 2.2f);
        var auraRect = new Rectangle(BookOuter.X - 14, BookOuter.Y - 10, BookOuter.Width + 28, BookOuter.Height + 20);
        Raylib.DrawRectangleRounded(auraRect, 0.08f, 14, Theme.Yellow.WithAlpha(0.12f + (0.10f * auraPulse)));
    }

    private void DrawOpenBook()
    {
        var openScaleX = Math.Clamp(0.35f + (0.65f * _openProgress), 0.35f, 1.04f);
        var cx = BookOuter.X + (BookOuter.Width / 2f);
        var scaledW = BookOuter.Width * openScaleX;
        var scaledBook = new Rectangle(cx - (scaledW / 2f), BookOuter.Y, scaledW, BookOuter.Height);

        // Book drop shadow
        Raylib.DrawRectangleRounded(
            new Rectangle(scaledBook.X + 4, scaledBook.Y + 10, scaledBook.Width, scaledBook.Height),
            0.06f,
            12,
            new Color(32, 20, 12, 85));

        // Rich warm leather hardcover
        var leather = Theme.Hex(0x8C4A2B);
        var leatherDark = Theme.Hex(0x633018);
        Raylib.DrawRectangleRounded(scaledBook, 0.05f, 12, leather);
        Raylib.DrawRectangleRoundedLinesEx(scaledBook, 0.05f, 12, 4f, leatherDark);

        // Gold-leaf corner accents on leather cover
        var gold = Theme.Yellow.Darken(0.08f);
        Raylib.DrawCircleV(new Vector2(scaledBook.X + 14, scaledBook.Y + 14), 5f, gold);
        Raylib.DrawCircleV(new Vector2(scaledBook.X + scaledBook.Width - 14, scaledBook.Y + 14), 5f, gold);
        Raylib.DrawCircleV(new Vector2(scaledBook.X + 14, scaledBook.Y + scaledBook.Height - 14), 5f, gold);
        Raylib.DrawCircleV(new Vector2(scaledBook.X + scaledBook.Width - 14, scaledBook.Y + scaledBook.Height - 14), 5f, gold);

        // Wait until book has unfolded enough before drawing full pages
        if (_openProgress < 0.45f)
            return;

        // Stacked page thickness edges
        var pageStack = new Rectangle(BookOuter.X + 14, BookOuter.Y + 12, BookOuter.Width - 28, BookOuter.Height - 20);
        Raylib.DrawRectangleRounded(pageStack, 0.03f, 8, Theme.Hex(0xE8DEC6));
        Raylib.DrawRectangleRounded(
            new Rectangle(pageStack.X + 4, pageStack.Y - 2, pageStack.Width - 8, pageStack.Height - 4),
            0.03f,
            8,
            Theme.Hex(0xF3EAD4));

        // Left & right cream parchment pages (dyslexia-friendly warm cream!)
        var parchment = Theme.Hex(0xFFFBF0);
        var pageEdge = Theme.Hex(0xD8C9AA);
        Raylib.DrawRectangleRounded(LeftPage, 0.03f, 8, parchment);
        Raylib.DrawRectangleRoundedLinesEx(LeftPage, 0.03f, 8, 2f, pageEdge);
        Raylib.DrawRectangleRounded(RightPage, 0.03f, 8, parchment);
        Raylib.DrawRectangleRoundedLinesEx(RightPage, 0.03f, 8, 2f, pageEdge);

        // Center spine crease shadow
        var spineX = (int)(LeftPage.X + LeftPage.Width);
        Raylib.DrawRectangleGradientH(spineX - 24, (int)LeftPage.Y, 24, (int)LeftPage.Height, new Color(110, 82, 48, 0), new Color(110, 82, 48, 52));
        Raylib.DrawRectangleGradientH(spineX, (int)LeftPage.Y, 18, (int)LeftPage.Height, new Color(110, 82, 48, 60), new Color(110, 82, 48, 0));
        Raylib.DrawLineEx(
            new Vector2(spineX + 9f, LeftPage.Y),
            new Vector2(spineX + 9f, LeftPage.Y + LeftPage.Height),
            2.5f,
            Theme.Hex(0xB89F78));

        // Charming red velvet bookmark ribbon peeking at the top of the spine
        var ribX = spineX + 2f;
        var ribY = BookOuter.Y - 6f;
        Raylib.DrawRectangle((int)ribX, (int)ribY, 14, 34, Theme.Red);
        Raylib.DrawRectangle((int)ribX + 3, (int)ribY, 3, 30, Theme.Red.Lighten(0.25f));

        // Draw left page reading content & right page illustrated cards
        DrawLeftPage();
        DrawRightPageCards();
    }

    private void DrawLeftPage()
    {
        var pageCenterX = LeftPage.X + (LeftPage.Width / 2f);

        // Decorative magic star header ornament
        Shapes.DrawSparkle(new Vector2(pageCenterX, LeftPage.Y + 24f), 9f, Theme.Yellow.Darken(0.06f), Time * 18f);
        Raylib.DrawLineEx(new Vector2(pageCenterX - 90f, LeftPage.Y + 24f), new Vector2(pageCenterX - 18f, LeftPage.Y + 24f), 2f, Theme.Hex(0xE2D2B4));
        Raylib.DrawLineEx(new Vector2(pageCenterX + 18f, LeftPage.Y + 24f), new Vector2(pageCenterX + 90f, LeftPage.Y + 24f), 2f, Theme.Hex(0xE2D2B4));

        if (Exercise.Type == ExerciseType.SentenceRead)
            DrawSentenceLeftPage(pageCenterX);
        else
            DrawWordLeftPage(pageCenterX);
    }

    private void DrawWordLeftPage(float pageCenterX)
    {
        var wordCenter = new Vector2(pageCenterX, LeftPage.Y + 190f);

        // Subtle dyslexia reading-ruler highlight strip behind the word
        var ruler = new Rectangle(LeftPage.X + 28f, wordCenter.Y - 62f, LeftPage.Width - 56f, 124f);
        var rulerFill = HintActive
            ? Theme.Yellow.WithAlpha(0.24f + (0.08f * Easing.SmoothPulse(Time, 4.5f)))
            : Theme.Yellow.WithAlpha(0.14f);
        var rulerBorder = HintActive ? Theme.Orange.WithAlpha(0.75f) : Theme.Hex(0xE5D3A8);

        Raylib.DrawRectangleRounded(ruler, 0.22f, 12, rulerFill);
        Raylib.DrawRectangleRoundedLinesEx(ruler, 0.22f, 12, 2.5f, rulerBorder);

        // Subtle warm guide bar along the left edge of the reading ruler
        Raylib.DrawRectangleRounded(
            new Rectangle(ruler.X + 6f, ruler.Y + 18f, 6f, ruler.Height - 36f),
            0.5f,
            6,
            ShowSyllableColors ? Theme.Primary : Theme.Orange.WithAlpha(0.65f));

        // Fit font size cleanly inside the reading ruler (target 62f), accounting for syllable spacing
        var rawWord = !string.IsNullOrWhiteSpace(Exercise.PromptText) ? Exercise.PromptText : Exercise.Focus;
        var formatted = Text.FormatReading(rawWord);
        var syllableGapCount = ShowSyllableColors && Exercise.PromptSyllables.Count > 1
            ? Exercise.PromptSyllables.Count - 1
            : 0;
        var fontSize = ChooseWordFontSize(formatted, ruler.Width - 44f, 62f, 36f, syllableGapCount);

        if (Exercise.PromptSyllables.Count > 0)
        {
            Text.DrawSyllablesCentered(Exercise.PromptSyllables, wordCenter, fontSize, ShowSyllableColors, Theme.Text, bold: true);
        }
        else
        {
            Text.DrawCentered(formatted, wordCenter, fontSize, Theme.Text, bold: true);
        }

        // Gentle supportive reading note at bottom of left page
        var caption = HintActive
            ? "Ouça e acompanhe as sílabas!"
            : "Leia a palavra com calma!";
        var captionCol = HintActive ? HintInk : CaptionInk;
        Text.DrawCentered(caption, pageCenterX, LeftPage.Y + LeftPage.Height - 38f, 20f, captionCol, bold: HintActive);
    }

    private void DrawSentenceLeftPage(float pageCenterX)
    {
        var sentence = Text.FormatReading(Exercise.PromptText ?? "");
        var sentenceBox = new Rectangle(LeftPage.X + 24f, LeftPage.Y + 46f, LeftPage.Width - 48f, 168f);

        // Dyslexia-friendly calm reading-ruler parchment box (left-aligned, never justified)
        var boxFill = HintActive
            ? Theme.Yellow.WithAlpha(0.22f + (0.08f * Easing.SmoothPulse(Time, 4.5f)))
            : Theme.Yellow.WithAlpha(0.11f);
        var boxBorder = HintActive ? Theme.Orange : Theme.Hex(0xE2D3B2);
        Raylib.DrawRectangleRounded(sentenceBox, 0.14f, 10, boxFill);
        Raylib.DrawRectangleRoundedLinesEx(sentenceBox, 0.14f, 10, 2.5f, boxBorder);

        var maxW = sentenceBox.Width - 36f;
        var sentSize = 34f;
        if (Text.WrapLines(sentence, maxW, sentSize, bold: false).Count > 3)
            sentSize = 29f;
        if (Text.WrapLines(sentence, maxW, sentSize, bold: false).Count > 4)
            sentSize = 25f;

        var lines = Text.WrapLines(sentence, maxW, sentSize, bold: false);
        var blockH = lines.Count * sentSize * 1.32f;
        var startY = sentenceBox.Y + MathF.Max(14f, (sentenceBox.Height - blockH) / 2f);
        Text.DrawWrapped(sentence, new Vector2(sentenceBox.X + 18f, startY), maxW, sentSize, Theme.Text, bold: false);

        // Calm horizontal separator between sentence and comprehension question
        var sepY = LeftPage.Y + 230f;
        Raylib.DrawLineEx(new Vector2(LeftPage.X + 42f, sepY), new Vector2(LeftPage.X + LeftPage.Width - 42f, sepY), 2f, Theme.Hex(0xDFCDAE));
        Shapes.DrawStar(new Vector2(pageCenterX, sepY), 7f, Theme.Yellow.Darken(0.05f));

        // Comprehension question below separator + dedicated speaker button (never spoils sentence!)
        var question = !string.IsNullOrWhiteSpace(Exercise.Question) ? Exercise.Question : "O que você leu?";
        var qBox = new Rectangle(LeftPage.X + 24f, LeftPage.Y + 246f, LeftPage.Width - 48f, 114f);
        Raylib.DrawRectangleRounded(qBox, 0.16f, 10, Theme.Primary.WithAlpha(0.08f));

        var speakerPos = new Vector2(qBox.X + 34f, qBox.Y + (qBox.Height / 2f));
        var muted = !Services.Speech.Enabled;
        if (Widgets.SpeakerButton(speakerPos, 24f, Services.Speech.IsSpeaking, Time, Theme.Primary, muted: muted))
        {
            if (muted) Services.ToggleNarration();
            Services.Sfx.Play(SfxId.Click);
            MascotMood = MascotMood.Talking;
            Services.Speech.Speak(question, interrupt: true);
        }

        var qTextX = qBox.X + 70f;
        var qMaxW = qBox.Width - 84f;
        var qSize = 27f;
        if (Text.WrapLines(question, qMaxW, qSize, bold: true).Count > 3)
            qSize = 23f;

        var qLines = Text.WrapLines(question, qMaxW, qSize, bold: true);
        var qHeight = qLines.Count * qSize * 1.28f;
        var qStartY = qBox.Y + MathF.Max(10f, (qBox.Height - qHeight) / 2f);
        Text.DrawWrapped(question, new Vector2(qTextX, qStartY), qMaxW, qSize, DeepBlue, bold: true, lineSpacing: 1.28f);
    }

    private void DrawRightPageCards()
    {
        for (var i = 0; i < _cards.Count; i++)
        {
            var card = _cards[i];
            if (card.Scale <= 0.01f)
                continue;

            var opt = card.Option;
            var eliminated = EliminatedOptionIds.Contains(opt.Id);
            var isCorrectShown = opt.Id == _chosenCorrectId || opt.Id == _revealedId;
            var isHinted = HintActive && opt.IsCorrect && !isCorrectShown;
            var isHovered = !IsCompleting && !eliminated && Input.IsHover(card.Rect);
            var isPressed = isHovered && Input.Down;

            var scale = card.Scale * (isCorrectShown ? 1.04f : 1f);
            var baseCenter = GetCardCenter(card.Rect);
            var w = card.Rect.Width * scale;
            var h = card.Rect.Height * scale;
            var baseRect = new Rectangle(baseCenter.X - (w / 2f), baseCenter.Y - (h / 2f), w, h);
            var alpha = card.Alpha;
            var biomeAccent = CardDeckRenderer.GetBiomeAccent(Context.WorldTheme);

            // WordRead com arte: o cartão é a própria figura pintada (mesmo retângulo de toque)
            var picture = Exercise.Type == ExerciseType.WordRead ? StageArt?.Prop(card.ArtId) ?? default : default;
            if (picture.LogicalSize.X > 0f)
            {
                var visual = DrawPictureCard(card, picture, biomeAccent, isCorrectShown, isHinted);
                DrawCardMarks(visual, isHinted, isCorrectShown);
                continue;
            }

            // Card fill and biome-harmonized border
            var fill = isCorrectShown
                ? Theme.Green.Lighten(0.78f)
                : isHinted
                    ? Theme.Hex(0xFFFBE6)
                    : isHovered
                        ? Color.White
                        : Theme.Panel;
            var border = isCorrectShown
                ? Theme.Green
                : isHinted
                    ? Theme.Orange
                    : isHovered
                        ? biomeAccent
                        : Theme.Hex(0xD8C6A2);

            var (rect, _, parallax) = CardDeckRenderer.DrawCardSurface(new TactileCardSpec(
                CardId: CardId("livro", opt.Id),
                Rect: baseRect,
                Fill: fill,
                Border: border,
                Biome: Context.WorldTheme,
                IsHovered: isHovered,
                IsPressed: isPressed,
                IsSelected: isCorrectShown,
                IsHinted: isHinted,
                IsEliminated: eliminated,
                IsCollectibleFoil: isCorrectShown || isHinted,
                Alpha: alpha,
                CornerRadiusPx: 18f,
                BorderWidth: (isCorrectShown || isHinted) ? 4f : 3f,
                Time: Time));

            var center = new Vector2(rect.X + (rect.Width * 0.5f), rect.Y + (rect.Height * 0.5f));

            // Card content — STRICT WordRead vs SentenceRead pedagogical rule
            if (Exercise.Type == ExerciseType.WordRead)
            {
                // WordRead: ONLY picture inside a storybook medallion (NO written word label!)
                var medallionDiam = MathF.Min(rect.Width, rect.Height) * 0.80f;
                CardDeckRenderer.DrawIllustratedMedallion(
                    opt.ImageKey,
                    center,
                    medallionDiam,
                    isCorrectShown ? Theme.Green : biomeAccent,
                    parallax,
                    Time,
                    alpha);
            }
            else
            {
                // SentenceRead: cached medallion picture (if available) + crisp native Lexend option text
                DrawSentenceOptionContent(opt, rect, center, parallax, biomeAccent, isCorrectShown, eliminated, alpha);
            }

            // Soft parchment wash over eliminated cards so vector icons also dim cleanly
            if (eliminated)
            {
                var veilAlpha = Math.Clamp((1f - alpha) * 0.92f, 0f, 0.72f);
                Raylib.DrawRectangleRounded(rect, 0.18f, 12, Theme.Hex(0xFFFBF0).WithAlpha(veilAlpha));
            }

            DrawCardMarks(rect, isHinted, isCorrectShown);
        }
    }

    private void DrawCardMarks(Rectangle rect, bool isHinted, bool isCorrectShown)
    {
        // Orbiting hint stars around the hinted card corners
        if (isHinted)
        {
            var orbit = MathF.Sin(Time * 4f) * 4f;
            Shapes.DrawStar(new Vector2(rect.X + 14f, rect.Y + 14f + orbit), 10f, Theme.Yellow, Time * 40f);
            Shapes.DrawStar(new Vector2(rect.X + rect.Width - 14f, rect.Y + 14f - orbit), 10f, Theme.Yellow, -Time * 40f);
        }

        // Celebratory checkmark badge on selected/revealed correct card
        if (isCorrectShown)
        {
            var checkPos = new Vector2(rect.X + rect.Width - 16f, rect.Y + 16f);
            Raylib.DrawCircleV(checkPos, 17f, Theme.Green);
            Shapes.DrawCheck(checkPos, 18f, Color.White);
        }
    }

    // Cartão-figura do livro: sobe ao passar o dedo, balança num engano e salta no acerto (só o desenho se mexe)
    private Rectangle DrawPictureCard(
        BookCard card,
        ToonSprite art,
        Color biomeAccent,
        bool isCorrectShown,
        bool isHinted)
    {
        var natural = art.LogicalSize;
        var fit = MathF.Min(CardArtScale, MathF.Min(card.Rect.Width / natural.X, card.Rect.Height / natural.Y));
        var scale = fit * card.Scale * (1f + (0.05f * card.HoverT)) * (isCorrectShown ? 1.06f : 1f);
        var size = natural * scale;
        var wobble = card.ShakeTimer > 0f ? MathF.Sin(card.ShakeTimer * 16f) * 9f * (card.ShakeTimer / 0.45f) * Motion : 0f;
        var hop = card.PopTimer > 0f ? MathF.Sin(card.PopTimer / PopSeconds * MathF.PI) * 12f : 0f;
        var center = GetCardCenter(card.Rect) + new Vector2(wobble, (-5f * card.HoverT) - hop);
        var rect = new Rectangle(center.X - (size.X / 2f), center.Y - (size.Y / 2f), size.X, size.Y);
        var alpha = card.Alpha;

        Raylib.DrawRectangleRounded(
            new Rectangle(rect.X + 3f, rect.Y + 7f, rect.Width, rect.Height),
            0.14f,
            10,
            new Color(32, 20, 12, (int)(48 * alpha)));

        if (isHinted || isCorrectShown)
        {
            var pulse = isHinted ? Easing.SmoothPulse(Time, 5f) : 0.6f;
            var glow = new Rectangle(rect.X - 8f, rect.Y - 8f, rect.Width + 16f, rect.Height + 16f);
            var tint = isCorrectShown ? Theme.Green : Theme.Yellow;
            Raylib.DrawRectangleRounded(glow, 0.18f, 10, tint.WithAlpha(0.3f + (0.35f * pulse)));
            Raylib.DrawRectangleRoundedLinesEx(glow, 0.18f, 10, 3.5f, isCorrectShown ? Theme.Green : Theme.Orange);
        }

        MiniGameStageArt.DrawFit(art, rect, alpha);

        // Papel em branco com aquarela unificada (ou medalhão vetorial em clones sem arte privada)
        if (card.ArtId == BlankCardId)
        {
            var hasLexicon = IconLibrary.HasPaintedWord(card.Option.ImageKey);
            CardDeckRenderer.DrawIllustratedMedallion(
                card.Option.ImageKey,
                center - new Vector2(0f, size.Y * (hasLexicon ? 0.04f : 0.08f)),
                size.X * (hasLexicon ? 0.90f : 0.84f),
                isCorrectShown ? Theme.Green : biomeAccent,
                Vector2.Zero,
                Time * Motion,
                alpha,
                drawBackingRing: !hasLexicon);
        }

        return rect;
    }

    private void DrawSentenceOptionContent(
        ExerciseOption opt,
        Rectangle rect,
        Vector2 center,
        Vector2 parallax,
        Color biomeAccent,
        bool isCorrectShown,
        bool eliminated,
        float alpha)
    {
        var label = Text.FormatReading(opt.Text);
        var textColor = isCorrectShown
            ? DeepGreen
            : eliminated
                ? Theme.TextSoft.WithAlpha(alpha)
                : Theme.Text.WithAlpha(alpha);
        var hasIcon = !string.IsNullOrWhiteSpace(opt.ImageKey);

        if (!hasIcon)
        {
            var size = ChooseWordFontSize(label, rect.Width - 28f, 32f, 20f);
            Text.DrawInRect(label, rect, size, textColor, bold: true);
            return;
        }

        // Wide horizontal card (2-option layout): illustrated medallion left, crisp Lexend text right
        if (rect.Width > rect.Height * 1.6f)
        {
            var iconPos = new Vector2(rect.X + 76f, center.Y);
            DrawOptionPicture(opt, iconPos, 102f, biomeAccent, parallax, alpha);
            var textRect = new Rectangle(rect.X + 138f, rect.Y + 12f, rect.Width - 154f, rect.Height - 24f);
            var size = ChooseWordFontSize(label, textRect.Width - 10f, 32f, 20f);
            Text.DrawInRect(label, textRect, size, textColor, bold: true);
            return;
        }

        // Grid card (3 or 4 options): medallion upper half, crisp Lexend text lower strip
        var iconCenter = new Vector2(center.X, rect.Y + (rect.Height * 0.39f));
        var medallionDiam = MathF.Min(rect.Width * 0.52f, rect.Height * 0.54f);
        DrawOptionPicture(opt, iconCenter, medallionDiam, biomeAccent, parallax, alpha);

        var labelRect = new Rectangle(rect.X + 10f, rect.Y + (rect.Height * 0.67f), rect.Width - 20f, rect.Height * 0.30f);
        var labelSize = ChooseWordFontSize(label, labelRect.Width - 8f, 25f, 17f);
        Text.DrawInRect(label, labelRect, labelSize, textColor, bold: true);
    }

    // Figura de uma opção de frase: o cartão pintado quando todas têm um, senão o medalhão vetorial
    private void DrawOptionPicture(ExerciseOption opt, Vector2 center, float diameter, Color accent, Vector2 parallax, float alpha)
    {
        if (_allFigureCards && FigureCardId(opt.ImageKey) is { } id)
        {
            var art = StageArt?.Prop(id) ?? default;
            var height = diameter * 1.12f;
            var width = art.LogicalSize.Y > 0f ? height * art.LogicalSize.X / art.LogicalSize.Y : 0f;
            if (MiniGameStageArt.DrawFit(art, new Rectangle(center.X - (width / 2f), center.Y - (height / 2f), width, height), alpha))
                return;
        }

        CardDeckRenderer.DrawIllustratedMedallion(opt.ImageKey, center, diameter, accent, parallax, Time, alpha);
    }

    private void DrawMagicMotes()
    {
        foreach (var m in _motes)
        {
            var twinkle = 0.35f + (0.65f * MathF.Abs(MathF.Sin((Time * 2.4f) + m.Phase)));
            var pos = new Vector2(m.X + (MathF.Sin((Time * 1.5f) + m.Phase) * 8f), m.Y);
            // Nas páginas há texto de leitura: os brilhos aparecem só em volta delas
            if (Raylib.CheckCollisionPointRec(pos, LeftPage) || Raylib.CheckCollisionPointRec(pos, RightPage))
                continue;

            Shapes.DrawSparkle(pos, m.Size * twinkle, Theme.Yellow.WithAlpha(twinkle * 0.72f), Time * 30f);
        }
    }

    private static float ChooseWordFontSize(string text, float maxWidth, float maxSize, float minSize, int syllableGapCount = 0)
    {
        var size = maxSize;
        while (size > minSize && (Text.Measure(text, size, bold: true).X + (syllableGapCount * size * 0.14f)) > maxWidth)
            size -= 3f;
        return size;
    }

    private static string FormatSpokenWord(ExerciseOption opt)
    {
        var raw = !string.IsNullOrWhiteSpace(opt.Speech) ? opt.Speech.Trim() : opt.Text.ToLower(PtBr).Trim();
        if (string.IsNullOrEmpty(raw))
            return "";
        return char.ToUpper(raw[0], PtBr) + raw[1..];
    }

    private static Vector2 GetCardCenter(Rectangle r) => new(r.X + (r.Width / 2f), r.Y + (r.Height / 2f));

    private sealed class BookCard
    {
        public required ExerciseOption Option { get; init; }
        public required string ArtId { get; init; }
        public Rectangle Rect { get; init; }
        public float PopTimer { get; set; }
        public float Alpha { get; set; }
        public float Scale { get; set; }
        public float HoverT { get; set; }
        public float ShakeTimer { get; set; }
    }

    private struct MagicMote
    {
        public float X;
        public float Y;
        public float Speed;
        public float Phase;
        public float Size;
    }
}
