using System.Numerics;
using AlphaKids.Domain.Progress;
using AlphaKids.Game.Animation;
using AlphaKids.Game.Art;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.Scenes;

/// <summary>
/// Cozy illustrated 2-spread storybook album displaying all 24 Brazilian stickers (<see cref="StickerCatalog.All"/>).
/// Collected stickers glow in full colour and open an interactive fact card read aloud by Lalá.
/// </summary>
public sealed class StickerAlbumScene(GameServices services) : Scene(services)
{
    private const int StickersPerSpread = 12;

    private ChildProfile? _profile;
    private int _spreadIndex; // 0 = Fauna (0..11), 1 = Folclore & Cultura (12..23)
    private Sticker? _selectedSticker;
    private float _popupScale;
    private string? _whisper;
    private float _whisperTimer;

    // Calculados uma vez: a coleção não muda nesta tela, e montar os textos no desenho criava lixo a cada quadro
    private int _collected;
    private readonly CachedText<(int Collected, int Total)> _progressText = new(static k => $"{k.Collected} de {k.Total} figurinhas");
    private readonly CachedText<int> _islandText = new(static island => $"Ilha {island} • Pindorama Sonora");
    private static readonly Dictionary<string, string> CardIds =
        StickerCatalog.All.ToDictionary(s => s.Key, s => $"sticker_{s.Key}");
    private static readonly string[] SlotNumbers = [.. Enumerable.Range(1, StickerCatalog.All.Count).Select(n => $"#{n}")];

    public override SubtitleDockMode SubtitleDock => SubtitleDockMode.TopCenter;

    public override void Enter()
    {
        _profile = Services.CurrentProfile;
        if (_profile is null)
        {
            Services.Scenes.Go(new ProfileSelectScene(Services));
            return;
        }

        _spreadIndex = 0;
        _selectedSticker = null;
        _whisper = null;
        _whisperTimer = 0f;

        var count = _collected = CountCollected(_profile);
        Services.Speech.Speak(
            count == 0
                ? "Este é o seu Caderno da Expedição de Pindorama Sonora! Complete desafios nas ilhas para colecionar!"
                : $"Olhe o seu Caderno da Expedição! Você já tem {count} de {StickerCatalog.All.Count} figurinhas! Toque em uma figurinha para ler e ouvir!",
            interrupt: true);
    }

    public override void Exit()
    {
        Services.Speech.Stop();
    }

    protected override void OnUpdate(float dt)
    {
        if (_whisperTimer > 0f)
        {
            _whisperTimer -= dt;
            if (_whisperTimer <= 0f) _whisper = null;
        }

        if (_selectedSticker is { } sticker)
        {
            if (Input.KeyPressed(KeyboardKey.Escape))
            {
                CloseStickerPopup();
                return;
            }

            if (_popupScale >= 0.6f)
            {
                var card = GetPopupCardRect();
                var speakerCenter = new Vector2(card.X + 214f, card.Y + 390f);
                var closeRect = new Rectangle(card.X + 390f, card.Y + 356f, 240f, 68f);

                if (Input.ClickedInCircle(speakerCenter, 32f))
                {
                    Services.Sfx.Play(SfxId.Click);
                    if (!Services.Speech.Enabled) Services.ToggleNarration();
                    var fullText = string.IsNullOrWhiteSpace(sticker.FieldNote)
                        ? $"{sticker.Name}. {sticker.Fact}"
                        : $"{sticker.Name}. {sticker.Fact} {sticker.FieldNote}";
                    Services.Speech.Speak(fullText, interrupt: true);
                    return;
                }

                if (Input.ClickedIn(closeRect))
                {
                    CloseStickerPopup();
                    return;
                }

                if (Input.ConsumeClick() && !Input.IsHover(card))
                {
                    CloseStickerPopup();
                    return;
                }
            }

            Input.ConsumeClick();
        }
    }

    protected override void OnDraw()
    {
        if (_profile is null) return;

        // Warm cozy reading-table background
        Raylib.DrawRectangleGradientV(
            0,
            0,
            VirtualScreen.Width,
            VirtualScreen.Height,
            Theme.Hex(0xF6EAD2),
            Theme.Hex(0xE9D5B0));

        DrawHeaderBar(_profile);
        DrawOpenBookSpread(_profile);
        DrawPageNavigation();

        if (!string.IsNullOrEmpty(_whisper) && _selectedSticker is null)
        {
            var toast = new Rectangle(350, 650, 580, 50);
            Shapes.DrawCard(toast, Theme.Panel, Theme.Orange, 0.45f, 2.5f, shadow: true);
            Text.DrawInRect(_whisper, toast, 20f, Theme.Text, bold: true);
        }

        if (_selectedSticker is not null)
            DrawStickerDetailPopup(_selectedSticker);
    }

    private void DrawHeaderBar(ChildProfile profile)
    {
        if (Widgets.BackButton(new Vector2(54, 48)))
        {
            Services.Sfx.Play(SfxId.Click);
            Services.Speech.Stop();
            Services.Scenes.Go(new WorldMapScene(Services));
            return;
        }

        Text.Draw("Caderno da Expedição", 104, 28, 34f, Theme.PrimaryDark, bold: true);

        // Collection progress bar pill
        var collected = _collected;
        var total = StickerCatalog.All.Count;
        var ratio = (float)collected / Math.Max(1, total);
        Widgets.ProgressBar(
            new Rectangle(548, 28, 340, 38),
            ratio,
            Theme.Orange,
            _progressText.For((collected, total)));

        // Spread category tag
        var sectionLabel = _spreadIndex == 0 ? "Fauna do Brasil" : "Folclore e Cultura";
        var sectionPill = new Rectangle(912, 26, 264, 42);
        Shapes.DrawCard(sectionPill, Theme.Panel, Theme.Primary.WithAlpha(0.5f), 0.45f, 2f, shadow: false);
        Text.DrawInRect(sectionLabel, sectionPill, 20f, Theme.PrimaryDark, bold: true);

        var muted = !Services.Speech.Enabled;
        if (Widgets.SpeakerButton(new Vector2(1222, 48), 28, Services.Speech.IsSpeaking, Time, muted: muted))
        {
            Services.Sfx.Play(SfxId.Click);
            if (muted) Services.ToggleNarration();
            Services.Speech.Speak("Toque em uma figurinha colorida para conhecer uma curiosidade brasileira!", interrupt: true);
        }
    }

    private void DrawOpenBookSpread(ChildProfile profile)
    {
        // Hardcover storybook outer frame
        var cover = new Rectangle(58, 92, 1164, 536);
        Shapes.DrawCard(cover, Theme.Wood, Theme.Wood.Darken(0.28f), 0.05f, 4f, shadow: true);

        // Left & right cream pages
        var leftPage = new Rectangle(76, 106, 560, 506);
        var rightPage = new Rectangle(644, 106, 560, 506);
        Shapes.DrawCard(leftPage, Theme.Panel, Theme.Sand.Darken(0.15f), 0.04f, 2f, shadow: false);
        Shapes.DrawCard(rightPage, Theme.Panel, Theme.Sand.Darken(0.15f), 0.04f, 2f, shadow: false);

        // Soft book spine crease
        Raylib.DrawRectangleGradientH(622, 106, 18, 506, Theme.Shadow.WithAlpha(0f), Theme.Shadow.WithAlpha(0.22f));
        Raylib.DrawRectangleGradientH(640, 106, 18, 506, Theme.Shadow.WithAlpha(0.22f), Theme.Shadow.WithAlpha(0f));

        // Page headers & numbers
        var leftTitle = _spreadIndex == 0 ? "Página 1 — Bichos do Brasil" : "Página 3 — Lendas do Folclore";
        var rightTitle = _spreadIndex == 0 ? "Página 2 — Amigos da Floresta" : "Página 4 — Cultura Brasileira";
        Text.DrawCentered(leftTitle, leftPage.X + (leftPage.Width * 0.5f), leftPage.Y + 26f, 20f, Theme.Wood.Darken(0.1f), bold: true);
        Text.DrawCentered(rightTitle, rightPage.X + (rightPage.Width * 0.5f), rightPage.Y + 26f, 20f, Theme.Wood.Darken(0.1f), bold: true);

        // 12 stickers across the spread: 6 on left page (3×2), 6 on right page (3×2)
        var offset = _spreadIndex * StickersPerSpread;
        for (var i = 0; i < StickersPerSpread; i++)
        {
            var globalIndex = offset + i;
            if (globalIndex >= StickerCatalog.All.Count) break;

            var sticker = StickerCatalog.All[globalIndex];
            var onRightPage = i >= 6;
            var localIdx = i % 6;
            var col = localIdx % 3;
            var row = localIdx / 3;

            var pageX = onRightPage ? rightPage.X : leftPage.X;
            const float slotW = 166f;
            const float slotH = 204f;
            const float gapX = 15f;
            const float gapY = 20f;
            var slotRect = new Rectangle(
                pageX + 16f + (col * (slotW + gapX)),
                leftPage.Y + 58f + (row * (slotH + gapY)),
                slotW,
                slotH);

            DrawStickerSlot(slotRect, sticker, globalIndex, profile.Stickers.Contains(sticker.Key));
        }
    }

    private void DrawStickerSlot(Rectangle rect, Sticker sticker, int index, bool collected)
    {
        var modalOpen = _selectedSticker is not null;
        var hover = !modalOpen && Input.IsHover(rect);
        var drawRect = hover && collected
            ? new Rectangle(rect.X - 3, rect.Y - 4, rect.Width + 6, rect.Height + 6)
            : rect;

        if (collected)
        {
            var accent = Theme.Playful[index % Theme.Playful.Length];
            var (cardRect, _, parallax) = CardDeckRenderer.DrawCardSurface(new TactileCardSpec(
                CardId: CardIds[sticker.Key],
                Rect: rect,
                Fill: Theme.Background,
                Border: hover ? Theme.Yellow : accent,
                Biome: null,
                IsHovered: hover,
                IsPressed: hover && Input.Down,
                IsSelected: false,
                IsHinted: false,
                IsEliminated: false,
                IsCollectibleFoil: true,
                Alpha: 1f,
                CornerRadiusPx: 14f,
                BorderWidth: hover ? 3.8f : 2.6f,
                Time: Time));

            // Cute top corner tape accent
            Raylib.DrawRectangleRounded(
                new Rectangle(cardRect.X + (cardRect.Width * 0.5f) - 22f, cardRect.Y - 6f, 44f, 12f),
                0.4f,
                6,
                Theme.Yellow.WithAlpha(0.78f));

            var iconCenter = new Vector2(cardRect.X + (cardRect.Width * 0.5f), cardRect.Y + 80f);
            CardDeckRenderer.DrawIllustratedMedallion(sticker.Key, iconCenter, 108f, accent, parallax, hover ? Time : 0f);

            // Sticker name wrapped cleanly at bottom
            var nameRect = new Rectangle(cardRect.X + 8f, cardRect.Y + 144f, cardRect.Width - 16f, 52f);
            Text.DrawWrapped(
                sticker.Name,
                new Vector2(nameRect.X, nameRect.Y + 4f),
                nameRect.Width,
                16f,
                Theme.Text,
                bold: true,
                lineSpacing: 1.15f,
                centerLines: true);

            // Small golden sparkle in corner
            Shapes.DrawStar(new Vector2(cardRect.X + cardRect.Width - 18f, cardRect.Y + 20f), 9f, Theme.Yellow);

            if (!modalOpen && Input.ClickedIn(rect))
                OpenStickerPopup(sticker);
        }
        else
        {
            // Soft mystery silhouette slot
            Shapes.DrawCard(drawRect, Theme.Background.Darken(0.04f), Theme.Gray.WithAlpha(0.65f), 0.14f, 2f, shadow: false);
            var mysteryCenter = new Vector2(drawRect.X + (drawRect.Width * 0.5f), drawRect.Y + 80f);
            Raylib.DrawCircleV(mysteryCenter, 48f, Theme.Gray.WithAlpha(0.28f));
            Raylib.DrawCircleLinesV(mysteryCenter, 48f, Theme.Gray.WithAlpha(0.55f));
            Text.DrawCentered("?", mysteryCenter, 46f, Theme.TextSoft.WithAlpha(0.7f), bold: true);
            Text.DrawCentered(SlotNumbers[index], drawRect.X + (drawRect.Width * 0.5f), drawRect.Y + 162f, 18f, Theme.TextSoft);

            if (!modalOpen && Input.ClickedIn(rect))
            {
                Services.Sfx.Play(SfxId.Click);
                _whisper = "Continue brincando nas ilhas para ganhar esta figurinha!";
                _whisperTimer = 2.8f;
                Services.Speech.Speak(_whisper, interrupt: true);
            }
        }
    }

    private void DrawPageNavigation()
    {
        var modalOpen = _selectedSticker is not null;

        if (Widgets.Button(
            new Rectangle(64, 642, 234, 58),
            "<  Páginas 1–2",
            _spreadIndex == 0 ? Theme.Primary : Theme.Panel,
            _spreadIndex == 0 ? Color.White : Theme.Text,
            fontSize: 21f,
            enabled: !modalOpen))
        {
            if (_spreadIndex != 0)
            {
                _spreadIndex = 0;
                Services.Sfx.Play(SfxId.PageTurn);
            }
        }

        if (Widgets.Button(
            new Rectangle(982, 642, 234, 58),
            "Páginas 3–4  >",
            _spreadIndex == 1 ? Theme.Primary : Theme.Panel,
            _spreadIndex == 1 ? Color.White : Theme.Text,
            fontSize: 21f,
            enabled: !modalOpen))
        {
            if (_spreadIndex != 1)
            {
                _spreadIndex = 1;
                Services.Sfx.Play(SfxId.PageTurn);
            }
        }
    }

    private Rectangle GetPopupCardRect()
    {
        var s = Math.Clamp(_popupScale, 0.25f, 1.04f);
        var cardW = 720f * s;
        var cardH = 472f * s;
        return new Rectangle((VirtualScreen.Width - cardW) * 0.5f, (VirtualScreen.Height - cardH) * 0.5f, cardW, cardH);
    }

    private void DrawStickerDetailPopup(Sticker sticker)
    {
        Widgets.DimBackdrop(0.56f);

        var card = GetPopupCardRect();
        Shapes.DrawCard(card, Theme.Panel, Theme.Orange, 0.12f, 5f, shadow: true);

        if (_popupScale < 0.6f) return;

        // Rotating sunburst aura behind large sticker
        var iconCenter = new Vector2(card.X + 178f, card.Y + 204f);
        Raylib.DrawCircleGradient(iconCenter, 128f, Theme.Yellow.WithAlpha(0.45f), Theme.Yellow.WithAlpha(0f));
        Shapes.DrawSparkle(iconCenter + new Vector2(-84f, -72f), 14f, Theme.Yellow, Time * 40f);
        Shapes.DrawSparkle(iconCenter + new Vector2(82f, -64f), 12f, Theme.Orange, -Time * 35f);
        Raylib.DrawCircleV(iconCenter, 92f, Color.White);
        Raylib.DrawCircleLinesV(iconCenter, 92f, Theme.Orange);
        IconLibrary.Draw(sticker.Key, iconCenter, 152f, Time);

        // Name + Island expedition badge + Fact + Bia's Caderno-Semente narrative note (voluntary reading!)
        Text.Draw(sticker.Name, card.X + 306f, card.Y + 34f, 34f, Theme.PrimaryDark, bold: true);
        var islTag = new Rectangle(card.X + 306f, card.Y + 76f, 210f, 26f);
        Shapes.DrawCard(islTag, Theme.Green.WithAlpha(0.16f), Theme.Green.WithAlpha(0.55f), 0.5f, 1.5f, shadow: false);
        Text.DrawInRect(_islandText.For(sticker.IslandNumber), islTag, 13f, Theme.GreenDark, bold: true);

        var factBox = new Rectangle(card.X + 302f, card.Y + 112f, card.Width - 336f, 224f);
        Shapes.DrawCard(factBox, Theme.Background, Theme.Primary.WithAlpha(0.35f), 0.14f, 2f, shadow: false);
        Text.DrawWrapped(
            sticker.Fact,
            new Vector2(factBox.X + 18f, factBox.Y + 14f),
            factBox.Width - 36f,
            20f,
            Theme.Text,
            bold: true,
            lineSpacing: 1.28f);

        if (!string.IsNullOrWhiteSpace(sticker.FieldNote))
        {
            Raylib.DrawLineEx(
                new Vector2(factBox.X + 18f, factBox.Y + 112f),
                new Vector2(factBox.X + factBox.Width - 18f, factBox.Y + 112f),
                1.5f,
                Theme.Green.WithAlpha(0.35f));
            Text.DrawWrapped(
                sticker.FieldNote,
                new Vector2(factBox.X + 18f, factBox.Y + 124f),
                factBox.Width - 36f,
                16.5f,
                Theme.GreenDark,
                bold: false,
                lineSpacing: 1.26f);
        }

        // Active companion guide (Lalá/Lucas/Bia) + Speaker replay button + Close button (clicks handled in OnUpdate)
        var mood = Services.Speech.IsSpeaking ? MascotMood.Talking : MascotMood.Happy;
        CompanionRenderer.DrawActiveGuide(
            Services.Speech.Persona,
            new Vector2(card.X + 108f, card.Y + 390f),
            0.82f,
            mood,
            Time,
            speechAmplitude: Services.Speech.CurrentSpeechAmplitude);
        Widgets.SpeakerButton(new Vector2(card.X + 214f, card.Y + 390f), 32f, Services.Speech.IsSpeaking, Time, muted: !Services.Speech.Enabled);
        Widgets.Button(new Rectangle(card.X + 390f, card.Y + 356f, 240f, 68f), "Fechar", Theme.Green, Color.White, fontSize: 28f);
    }

    private void OpenStickerPopup(Sticker sticker)
    {
        _selectedSticker = sticker;
        _popupScale = 0f;
        Timeline.Tween(0.38f, t => _popupScale = t, Easing.OutBack);
        Services.Sfx.Play(SfxId.Sparkle);
        Particles.BurstSparkles(new Vector2(640f, 320f), Theme.Yellow, 18, 150f);
        Services.Speech.Speak($"{sticker.Name}. {sticker.Fact}", interrupt: true);
    }

    private void CloseStickerPopup()
    {
        Services.Sfx.Play(SfxId.Click);
        _selectedSticker = null;
    }

    private static int CountCollected(ChildProfile profile) =>
        StickerCatalog.All.Count(s => profile.Stickers.Contains(s.Key));
}
