using System.Globalization;
using System.Numerics;
using AlphaKids.Domain.Progress;
using AlphaKids.Game.Animation;
using AlphaKids.Game.Art;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.Scenes;

/// <summary>
/// Álbum de Figurinhas 100% ilustrado (48 figurinhas em 4 páginas duplas navegáveis, Lote 7/8 Pré-v1.0):
/// mesa de madeira rústica, capa fechada em couro, livro aberto em papel creme com lombada vertical,
/// flipbook de virada de página em 6 quadros, washi-tape, slot bloqueado '?', selo 'NOVA!',
/// flipbooks de confete (12q) / poeira dourada (6q), máscara holográfica furta-cor e medalhões expressivos.
/// Mantém 100% de compatibilidade retroativa com perfis antigos (chaves 01–24), carrega apenas a página dupla
/// visível por vez (liberando ao sair), pausa animações decorativas no Modo de Conforto Visual e aloca 0 B/quadro.
/// </summary>
public sealed class StickerAlbumScene(
    GameServices services,
    bool illustratedArt = true,
    bool startWithCover = false,
    int initialSpread = 0) : Scene(services)
{
    private const int StickersPerSpread = StickerCatalog.StickersPerSpread;
    private const int SpreadCount = StickerCatalog.SpreadCount;

    private static readonly string[] SpreadCategoryTitles =
    [
        "Fauna do Brasil",
        "Folclore e Cultura",
        "Ilhas 1 a 3",
        "Ilhas 4 a 6",
    ];

    private static readonly string[] LeftPageTitles =
    [
        "Página 1 — Bichos do Brasil",
        "Página 3 — Lendas do Folclore",
        "Página 5 — Praia e Cerrado",
        "Página 7 — Caatinga e Mata",
    ];

    private static readonly string[] RightPageTitles =
    [
        "Página 2 — Amigos da Floresta",
        "Página 4 — Cultura Brasileira",
        "Página 6 — Mangue e Maré",
        "Página 8 — Pampas e Fronteira",
    ];

    private static readonly string[] LeftPageFooters = ["Pág. 01", "Pág. 03", "Pág. 05", "Pág. 07"];
    private static readonly string[] RightPageFooters = ["Pág. 02", "Pág. 04", "Pág. 06", "Pág. 08"];
    private static readonly string[] SpreadTabLabels = ["Pág. 1–2", "Pág. 3–4", "Pág. 5–6", "Pág. 7–8"];

    private static readonly (string Category, string SealId)[] CategorySeals =
    [
        ("Fauna", "seal_fauna"),
        ("Folclore", "seal_folclore"),
        ("Festas", "seal_festas"),
        ("Flora", "seal_flora"),
        ("Mitos", "seal_mitos"),
    ];

    private static readonly Color InkDarkBrown = new(56, 36, 20, 255);
    private static readonly Color InkWarmBrown = new(96, 62, 34, 255);
    private static readonly Color DeskBackdropFallback = Theme.Hex(0xE9D5B0);

    private static readonly Dictionary<string, string> CardIds =
        StickerCatalog.All.ToDictionary(s => s.Key, s => $"sticker_{s.Key}", StringComparer.Ordinal);
    private static readonly string[] SlotNumbers =
        [.. Enumerable.Range(1, StickerCatalog.All.Count).Select(n => string.Create(CultureInfo.InvariantCulture, $"#{n:00}"))];

    private readonly StickerAlbumArt _art = new(services.ToonAtlases);
    private readonly AvatarAtlasKit _seals = new(services.ToonAtlases);
    private readonly bool _illustratedArt = illustratedArt;
    private readonly bool _startWithCover = startWithCover;
    private readonly int _initialSpread = Math.Clamp(initialSpread, 0, SpreadCount - 1);

    private ChildProfile? _profile;
    private int _spreadIndex;
    private bool _showingCover;
    private Sticker? _selectedSticker;
    private float _popupScale;
    private string? _whisper;
    private float _whisperTimer;
    private Vector2 _whisperAnchor;

    // Cacheado em Enter() para garantir 0 B/quadro no loop estável
    private readonly HashSet<string> _collectedKeys = new(StringComparer.Ordinal);
    private readonly HashSet<string> _newStickerKeys = new(StringComparer.Ordinal);
    private readonly int[] _spreadCollectedCounts = new int[SpreadCount];
    private readonly bool[] _sealUnlocked = new bool[CategorySeals.Length + 1];
    private int _collected;
    private int _medallionExpression;
    private float _medallionReactTimer;

    private readonly CachedText<(int Collected, int Total)> _progressText =
        new(static k => string.Create(CultureInfo.InvariantCulture, $"{k.Collected} / {k.Total}"));
    private readonly CachedText<(int Collected, int Total)> _progressLongText =
        new(static k => string.Create(CultureInfo.InvariantCulture, $"{k.Collected} de {k.Total} figurinhas"));
    private readonly CachedText<int> _spreadCountText =
        new(static c => string.Create(CultureInfo.InvariantCulture, $"{c}/{StickersPerSpread}"));
    private readonly CachedText<int> _islandText =
        new(static island => string.Create(CultureInfo.InvariantCulture, $"Ilha {island} • Pindorama Sonora"));
    private readonly CachedText<int> _lockedHintText =
        new(static island => string.Create(CultureInfo.InvariantCulture, $"Explore a Ilha {island} e complete os desafios para ganhar esta figurinha!"));

    public override SubtitleDockMode SubtitleDock =>
        (_selectedSticker is not null || (_showingCover && IsIllustrated))
            ? SubtitleDockMode.BottomCenter
            : SubtitleDockMode.TopCenter;

    public override SubtitleSafeBand? SubtitleSafeArea =>
        _selectedSticker is not null
            ? new(220f, 616f, 840f, 78f, GrowUpward: false, MaxLines: 2)
            : _showingCover && IsIllustrated
                ? new(828f, 594f, 432f, 74f, GrowUpward: false, MaxLines: 2)
                : new(190f, 74f, 900f, 64f, GrowUpward: false, MaxLines: 2);

    /// <summary>Verdadeiro quando o álbum está renderizando a casca ilustrada do Lote 7/8.</summary>
    internal bool IsIllustrated => _illustratedArt && _art.IsAvailable;

    /// <summary>Página dupla atual (0..3).</summary>
    internal int SpreadIndex => _spreadIndex;

    /// <summary>Atlas paginado atualmente residente (0..3, ou -1 se descarregado/vetorial).</summary>
    internal int ResidentStickerSpread => _art.LoadedSpread;

    /// <summary>Verdadeiro quando a capa fechada em couro está visível.</summary>
    internal bool IsShowingCover => _showingCover;

    /// <summary>Figurinha aberta no modal de detalhes, ou <c>null</c>.</summary>
    internal Sticker? SelectedSticker => _selectedSticker;

    internal bool IsPageFlipPlaying => _art.IsPageFlipPlaying;
    internal bool IsConfettiPlaying => _art.IsConfettiPlaying;
    internal bool IsGoldDustPlaying => _art.IsGoldDustPlaying;

    public override void Enter()
    {
        _profile = Services.CurrentProfile;
        if (_profile is null)
        {
            Services.Scenes.Go(new ProfileSelectScene(Services));
            return;
        }

        _spreadIndex = _initialSpread;
        _showingCover = _startWithCover;
        _selectedSticker = null;
        _popupScale = 0f;
        _whisper = null;
        _whisperTimer = 0f;
        _medallionExpression = 0;
        _medallionReactTimer = 0f;

        RebuildCollectionCaches(_profile);
        PrepareArt();

        var total = StickerCatalog.All.Count;
        Services.Speech.Speak(
            _collected == 0
                ? "Este é o seu Álbum de Figurinhas de Pindorama Sonora! Complete desafios nas ilhas para colecionar todas as quarenta e oito figurinhas!"
                : $"Olhe o seu Álbum de Figurinhas! Você já tem {_collected} de {total} figurinhas! Toque em uma figurinha para ler e ouvir!",
            interrupt: true);
    }

    public override void Exit()
    {
        Services.Speech.Stop();
        _art.Release();
        _seals.Release();
    }

    private void RebuildCollectionCaches(ChildProfile profile)
    {
        _collectedKeys.Clear();
        for (var i = 0; i < profile.Stickers.Count; i++)
            _collectedKeys.Add(profile.Stickers[i]);

        _newStickerKeys.Clear();
        if (profile.History.Count > 0)
        {
            var latest = profile.History[^1].NewStickers;
            for (var i = 0; i < latest.Count; i++)
            {
                if (_collectedKeys.Contains(latest[i]))
                    _newStickerKeys.Add(latest[i]);
            }
        }

        Array.Clear(_spreadCollectedCounts);
        _collected = 0;
        for (var i = 0; i < StickerCatalog.All.Count; i++)
        {
            if (!_collectedKeys.Contains(StickerCatalog.All[i].Key))
                continue;
            _collected++;
            _spreadCollectedCounts[StickerCatalog.SpreadIndexForSticker(i)]++;
        }

        for (var c = 0; c < CategorySeals.Length; c++)
        {
            var cat = CategorySeals[c].Category;
            var totalInCat = 0;
            var ownedInCat = 0;
            for (var i = 0; i < StickerCatalog.All.Count; i++)
            {
                if (!string.Equals(StickerCatalog.All[i].Category, cat, StringComparison.Ordinal))
                    continue;
                totalInCat++;
                if (_collectedKeys.Contains(StickerCatalog.All[i].Key))
                    ownedInCat++;
            }

            _sealUnlocked[c] = totalInCat > 0 && ownedInCat == totalInCat;
        }

        _sealUnlocked[CategorySeals.Length] = _collected >= StickerCatalog.All.Count;
    }

    private void PrepareArt()
    {
        if (!_illustratedArt)
            return;

        var profile = Services.QualityManager.ActiveProfile;
        _art.Prepare(profile, _spreadIndex);
        _seals.Prepare(profile);
    }

    protected override void OnUpdate(float dt)
    {
        PrepareArt();
        var comfort = Services.QualityManager.ActiveProfile.VisualComfortModeActive;
        _art.UpdateAnimations(dt, comfort);

        if (_whisperTimer > 0f)
        {
            _whisperTimer -= dt;
            if (_whisperTimer <= 0f)
                _whisper = null;
        }

        if (_medallionReactTimer > 0f)
        {
            _medallionReactTimer -= dt;
            if (_medallionReactTimer <= 0f)
                _medallionExpression = 0;
        }

        if (_selectedSticker is { } sticker)
        {
            if (!IsIllustrated && _showingCover)
            _showingCover = false;

        if (Input.KeyPressed(KeyboardKey.Escape))
            {
                CloseStickerPopup();
                return;
            }

            if (_popupScale >= 0.6f)
            {
                var card = GetPopupCardRect();
                var speakerCenter = new Vector2(card.X + 412f, card.Y + 416f);
                var closeRect = new Rectangle(card.X + 476f, card.Y + 382f, 224f, 64f);
                var closeCircle = new Vector2(card.X + card.Width - 36f, card.Y + 36f);

                if (Input.ClickedInCircle(speakerCenter, 32f))
                {
                    Services.Sfx.Play(SfxId.Click);
                    if (!Services.Speech.Enabled) Services.ToggleNarration();
                    SpeakSticker(sticker);
                    return;
                }

                if (Input.ClickedIn(closeRect) || Input.ClickedInCircle(closeCircle, 28f))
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
            return;
        }

        if (!IsIllustrated && _showingCover)
            _showingCover = false;

        if (Input.KeyPressed(KeyboardKey.Escape))
        {
            if (_showingCover)
            {
                OpenBookFromCover();
                return;
            }

            LeaveToWorldMap();
            return;
        }

        if (!_showingCover)
        {
            if (Input.KeyPressed(KeyboardKey.Right) && _spreadIndex < SpreadCount - 1)
                TurnToSpread(_spreadIndex + 1);
            else if (Input.KeyPressed(KeyboardKey.Left) && _spreadIndex > 0)
                TurnToSpread(_spreadIndex - 1);
        }
    }

    protected override void OnDraw()
    {
        if (_profile is null || !Raylib.IsWindowReady())
            return;

        if (IsIllustrated)
            DrawIllustratedAlbum();
        else
            DrawVectorFallbackAlbum();

        if (_selectedSticker is not null)
            DrawStickerDetailPopup(_selectedSticker);
    }

    // ─────────────────────────── Caminho Ilustrado (Lote 7/8) ───────────────────────────

    private void DrawIllustratedAlbum()
    {
        // Mesa de madeira rústica (preenche a tela virtual 1280x720)
        _art.DrawUiImage("album_bg_desk", new Rectangle(0f, 0f, VirtualScreen.Width, VirtualScreen.Height), Color.White);

        DrawIllustratedHeader();

        if (_showingCover)
        {
            DrawClosedCoverView();
            return;
        }

        // Livro aberto em página dupla creme + lombada central (abaixo da faixa livre y=74..138 da legenda)
        var bookRect = new Rectangle(74f, 140f, 1132f, 502f);
        _art.DrawUiImage("album_book_open", bookRect, Color.White);
        _art.DrawUiImage("album_spine_leather", new Rectangle(614f, 144f, 52f, 494f), Color.White);

        if (_art.IsPageFlipPlaying)
        {
            _art.DrawPageFlipOverlay(new Rectangle(120f, 148f, 1040f, 490f));
        }
        else
        {
            DrawIllustratedSpreadContent();
        }

        DrawIllustratedNavigation();

        if (!string.IsNullOrEmpty(_whisper) && _selectedSticker is null)
            DrawIllustratedHintBalloon(_whisper);
    }

    private void DrawIllustratedHeader()
    {
        var modalOpen = _selectedSticker is not null;

        // Botão Voltar de madeira esculpida nos 4 estados (IDs literais: 0 B/quadro)
        var backRect = new Rectangle(18f, 14f, 166f, 54f);
        if (DrawAlbumBackButton(backRect, "Voltar", 20f, textOffsetX: 16f, enabled: !modalOpen))
        {
            LeaveToWorldMap();
            return;
        }

        // Placa de título entalhada 9-slice
        var titleRect = new Rectangle(194f, 10f, 344f, 64f);
        _art.DrawUiPanel("album_plaque_title", titleRect, Color.White, titleRect.Height / 80f);
        IllustratedUiKit.Centered(
            "Álbum de Figurinhas",
            new Rectangle(titleRect.X + 76f, titleRect.Y + 4f, titleRect.Width - 102f, titleRect.Height - 8f),
            20f,
            InkDarkBrown,
            bold: true);

        // Barra de progresso madeira/âmbar 9-slice
        var barRect = new Rectangle(548f, 24f, 250f, 34f);
        _art.DrawUiPanel("album_progress_track", barRect, Color.White, barRect.Height / 28f);
        var ratio = Math.Clamp((float)_collected / Math.Max(1, StickerCatalog.All.Count), 0f, 1f);
        if (ratio > 0.01f)
        {
            var fillW = MathF.Max(28f, (barRect.Width - 10f) * ratio);
            _art.DrawUiPanel("album_progress_fill", new Rectangle(barRect.X + 5f, barRect.Y + 4f, fillW, barRect.Height - 8f), Color.White, (barRect.Height - 8f) / 26f);
        }

        if (Raylib.IsWindowReady())
            Text.DrawInRect(_progressText.For((_collected, StickerCatalog.All.Count)), barRect, 17f, InkDarkBrown, bold: true);

        // Placa de categoria + contador da página dupla (9-slice)
        var catRect = new Rectangle(808f, 10f, 314f, 64f);
        _art.DrawUiPanel("album_plaque_category", catRect, Color.White, catRect.Height / 70f);
        IllustratedUiKit.Centered(
            SpreadCategoryTitles[_spreadIndex],
            new Rectangle(catRect.X + 60f, catRect.Y + 4f, 152f, catRect.Height - 8f),
            16f,
            InkDarkBrown,
            bold: true);
        IllustratedUiKit.Centered(
            _spreadCountText.For(_spreadCollectedCounts[_spreadIndex]),
            new Rectangle(catRect.X + 216f, catRect.Y + 4f, 78f, catRect.Height - 8f),
            16f,
            InkDarkBrown,
            bold: true);

        // Medalhão expressivo do protagonista ativo (Bia / Lucas / Lalá / Tico)
        var protagonistIdx = ResolveProtagonistIndex();
        var expr = Services.Speech.IsSpeaking ? 2 : _medallionExpression;
        _art.DrawProtagonistMedallion(protagonistIdx, expr, new Rectangle(1132f, 10f, 62f, 62f));

        // Botão circular de Áudio nos estados Idle / Hover / Pressed
        var audioRect = new Rectangle(1204f, 14f, 56f, 56f);
        var audioMuted = !Services.Speech.Enabled;
        var audioHover = !modalOpen && Input.IsHover(audioRect);
        var audioPressed = audioHover && Input.Down;
        var audioArt = audioPressed ? "album_btn_audio_pressed"
            : audioHover ? "album_btn_audio_hover"
            : audioMuted ? "album_btn_round_audio_mute_idle"
            : "album_btn_round_audio_on_idle";
        _art.DrawUiImage(audioArt, audioRect, Color.White);
        if (!modalOpen && Input.ClickedIn(audioRect))
        {
            Services.Sfx.Play(SfxId.Click);
            if (audioMuted) Services.ToggleNarration();
            Services.Speech.Speak("Toque em uma figurinha colorida para abrir com confete e ouvir uma curiosidade brasileira!", interrupt: true);
        }
    }

    private void DrawClosedCoverView()
    {
        var coverRect = new Rectangle(290f, 94f, 700f, 476f);
        var hover = Input.IsHover(coverRect);
        var drawRect = hover && !Services.QualityManager.ActiveProfile.VisualComfortModeActive
            ? new Rectangle(coverRect.X - 4f, coverRect.Y - 5f, coverRect.Width + 8f, coverRect.Height + 10f)
            : coverRect;

        _art.DrawUiImage("album_book_cover", drawRect, Color.White);

        var openBtn = new Rectangle(470f, 594f, 340f, 64f);
        if (DrawAlbumPageButton(openBtn, "Abrir Álbum de Figurinhas", active: true, enabled: true) || Input.ClickedIn(coverRect))
            OpenBookFromCover();
    }

    private void DrawIllustratedSpreadContent()
    {
        // Títulos de página e rodapés dinâmicos (Pág. 01..08) sobre o papel creme limpo
        if (Raylib.IsWindowReady())
        {
            Text.DrawCentered(LeftPageTitles[_spreadIndex], 376f, 168f, 18f, InkDarkBrown, bold: true);
            Text.DrawCentered(RightPageTitles[_spreadIndex], 904f, 168f, 18f, InkDarkBrown, bold: true);
            Text.Draw(LeftPageFooters[_spreadIndex], 150f, 598f, 14f, InkWarmBrown, bold: true);
            Text.Draw(RightPageFooters[_spreadIndex], 1072f, 598f, 14f, InkWarmBrown, bold: true);
        }

        // 12 figurinhas (6 na página esquerda 3x2 + 6 na página direita 3x2) sem sobreposição
        var offset = _spreadIndex * StickersPerSpread;
        const float slotW = 140f;
        const float slotH = 180f;
        const float gapX = 20f;
        const float gapY = 16f;

        for (var i = 0; i < StickersPerSpread; i++)
        {
            var globalIndex = offset + i;
            if (globalIndex >= StickerCatalog.All.Count)
                break;

            var sticker = StickerCatalog.All[globalIndex];
            var onRightPage = i >= 6;
            var localIdx = i % 6;
            var col = localIdx % 3;
            var row = localIdx / 3;

            var pageStartX = onRightPage ? 668f : 150f;
            var slotRect = new Rectangle(
                pageStartX + (col * (slotW + gapX)),
                188f + (row * (slotH + gapY)),
                slotW,
                slotH);

            DrawIllustratedStickerSlot(slotRect, sticker, globalIndex);
        }
    }

    private void DrawIllustratedStickerSlot(Rectangle rect, Sticker sticker, int index)
    {
        var modalOpen = _selectedSticker is not null;
        var comfort = Services.QualityManager.ActiveProfile.VisualComfortModeActive;
        var collected = _collectedKeys.Contains(sticker.Key);
        var hover = !modalOpen && Input.IsHover(rect);

        var lift = hover && collected && !comfort ? 3.5f : 0f;
        var drawRect = lift > 0f
            ? new Rectangle(rect.X - 2.5f, rect.Y - lift, rect.Width + 5f, rect.Height + 5f)
            : rect;

        if (collected)
        {
            var drawn = _art.DrawStickerCard(sticker.Key, drawRect, Color.White);
            if (!drawn && Raylib.IsWindowReady())
            {
                Shapes.DrawCard(drawRect, Theme.Background, Theme.Orange, 0.12f, 2.5f, shadow: false);
                IconLibrary.Draw(sticker.Key, new Vector2(drawRect.X + (drawRect.Width * 0.5f), drawRect.Y + (drawRect.Height * 0.45f)), 92f, 0f);
            }

            // Fita adesiva washi-tape com folhinhas fixando o topo da figurinha no papel creme
            _art.DrawUiImage("album_washi_tape", new Rectangle(drawRect.X + (drawRect.Width * 0.5f) - 34f, drawRect.Y - 10f, 68f, 22f), Color.White);

            var isNew = _newStickerKeys.Contains(sticker.Key);
            if (!comfort && (isNew || hover))
                _art.DrawHoloSheen(drawRect, alpha: isNew ? (byte)150 : (byte)110);

            if (isNew)
                _art.DrawUiImage("album_seal_nova", new Rectangle(drawRect.X + drawRect.Width - 44f, drawRect.Y - 12f, 52f, 52f), Color.White);
            else
                _art.DrawUiImage("album_star_gold", new Rectangle(drawRect.X + drawRect.Width - 26f, drawRect.Y + 4f, 24f, 24f), Color.White);

            if (!modalOpen && Input.ClickedIn(rect))
                OpenStickerPopup(sticker);
        }
        else
        {
            _art.DrawUiImage("album_slot_locked", drawRect, Color.White);
            if (Raylib.IsWindowReady())
                Text.DrawCentered(SlotNumbers[index], drawRect.X + (drawRect.Width * 0.5f), drawRect.Y + drawRect.Height - 22f, 15f, InkWarmBrown, bold: true);

            if (!modalOpen && Input.ClickedIn(rect))
            {
                Services.Sfx.Play(SfxId.Click);
                _whisper = _lockedHintText.For(sticker.IslandNumber);
                _whisperTimer = 3.6f;
                _whisperAnchor = new Vector2(rect.X + (rect.Width * 0.5f), rect.Y);
                _medallionExpression = 5; // piscada encorajadora
                _medallionReactTimer = 2.0f;
                Services.Speech.Speak(_whisper, interrupt: true);
            }
        }
    }

    private void DrawIllustratedNavigation()
    {
        var modalOpen = _selectedSticker is not null;

        // Selos de coleção discretos à esquerda da barra inferior
        if (_seals.IsAvailable)
        {
            for (var i = 0; i < CategorySeals.Length; i++)
            {
                var cx = 36f + (i * 34f);
                var tint = _sealUnlocked[i] ? Color.White : new Color((byte)140, (byte)132, (byte)124, (byte)120);
                _seals.DrawSeal(CategorySeals[i].SealId, new Vector2(cx, 676f), 32f, tint);
            }

            var masterTint = _sealUnlocked[CategorySeals.Length] ? Color.White : new Color((byte)140, (byte)132, (byte)124, (byte)110);
            _seals.DrawSeal("seal_colecao_completa", new Vector2(36f + (CategorySeals.Length * 34f), 676f), 34f, masterTint);
        }

        // Botões de navegação de página (4 spreads = 8 páginas) + botão Capa
        var prevRect = new Rectangle(252f, 650f, 146f, 52f);
        if (DrawAlbumPageButton(prevRect, "< Anterior", active: false, enabled: !modalOpen && _spreadIndex > 0))
            TurnToSpread(_spreadIndex - 1);

        for (var s = 0; s < SpreadCount; s++)
        {
            var tabRect = new Rectangle(408f + (s * 124f), 650f, 116f, 52f);
            if (DrawAlbumPageButton(tabRect, SpreadTabLabels[s], active: _spreadIndex == s, enabled: !modalOpen))
                TurnToSpread(s);
        }

        var nextRect = new Rectangle(908f, 650f, 146f, 52f);
        if (DrawAlbumPageButton(nextRect, "Próxima >", active: false, enabled: !modalOpen && _spreadIndex < SpreadCount - 1))
            TurnToSpread(_spreadIndex + 1);

        var coverBtn = new Rectangle(1070f, 650f, 184f, 52f);
        if (DrawAlbumPageButton(coverBtn, "Ver Capa", active: false, enabled: !modalOpen))
        {
            Services.Sfx.Play(SfxId.PageTurn);
            _showingCover = true;
        }
    }

    private void DrawIllustratedHintBalloon(string text)
    {
        var balloonW = 470f;
        var balloonH = 128f;
        var x = Math.Clamp(_whisperAnchor.X - (balloonW * 0.5f), 110f, VirtualScreen.Width - balloonW - 110f);
        var y = Math.Clamp(_whisperAnchor.Y - balloonH - 6f, 92f, 505f);
        var balloonRect = new Rectangle(x, y, balloonW, balloonH);
        _art.DrawUiPanel("album_hint_balloon", balloonRect, Color.White, 0.72f);

        if (Raylib.IsWindowReady())
        {
            Text.DrawWrapped(
                text,
                new Vector2(balloonRect.X + 68f, balloonRect.Y + 24f),
                balloonRect.Width - 96f,
                16.5f,
                InkDarkBrown,
                bold: true,
                lineSpacing: 1.24f);
        }
    }

    private bool DrawAlbumBackButton(Rectangle rect, string label, float fontSize, float textOffsetX, bool enabled)
    {
        var hover = enabled && Input.IsHover(rect);
        var pressed = hover && Input.Down;
        var artId = !enabled ? "album_btn_back_disabled"
            : pressed ? "album_btn_back_pressed"
            : hover ? "album_btn_back_hover"
            : "album_btn_back_idle";
        _art.DrawUiImage(artId, rect, Color.White);
        IllustratedUiKit.Centered(
            label,
            new Rectangle(rect.X + textOffsetX, rect.Y, rect.Width - textOffsetX - 10f, rect.Height),
            fontSize,
            enabled ? InkDarkBrown : Theme.TextSoft,
            bold: true);
        return enabled && Input.ClickedIn(rect);
    }

    private bool DrawAlbumPageButton(Rectangle rect, string label, bool active, bool enabled)
    {
        var hover = enabled && Input.IsHover(rect);
        var pressed = hover && Input.Down;
        var artId = !enabled ? "album_btn_page_disabled"
            : pressed ? "album_btn_page_pressed"
            : active || hover ? "album_btn_page_hover"
            : "album_btn_page_idle";
        _art.DrawUiPanel(artId, rect, Color.White, rect.Height / 56f);
        IllustratedUiKit.Centered(
            label,
            new Rectangle(rect.X + 26f, rect.Y, rect.Width - 36f, rect.Height),
            16f,
            enabled ? InkDarkBrown : Theme.TextSoft,
            bold: active || hover);
        return enabled && Input.ClickedIn(rect);
    }

    // ─────────────────────────── Fallback Procedural (Clones sem arte privada) ───────────────────────────

    private void DrawVectorFallbackAlbum()
    {
        if (Raylib.IsWindowReady())
        {
            Raylib.DrawRectangleGradientV(
                0,
                0,
                VirtualScreen.Width,
                VirtualScreen.Height,
                Theme.Hex(0xF6EAD2),
                DeskBackdropFallback);
        }

        DrawVectorHeaderBar();
        DrawVectorOpenBookSpread();
        DrawVectorPageNavigation();

        if (!string.IsNullOrEmpty(_whisper) && _selectedSticker is null && Raylib.IsWindowReady())
        {
            var toast = new Rectangle(320f, 646f, 640f, 50f);
            Shapes.DrawCard(toast, Theme.Panel, Theme.Orange, 0.45f, 2.5f, shadow: true);
            Text.DrawInRect(_whisper, toast, 19f, Theme.Text, bold: true);
        }
    }

    private void DrawVectorHeaderBar()
    {
        var modalOpen = _selectedSticker is not null;
        var backClicked = Raylib.IsWindowReady()
            ? Widgets.BackButton(new Vector2(54, 48))
            : Input.ClickedInCircle(new Vector2(54, 48), 28f);
        if (!modalOpen && backClicked)
        {
            LeaveToWorldMap();
            return;
        }

        if (Raylib.IsWindowReady())
        {
            Text.Draw("Álbum de Figurinhas", 104, 28, 32f, Theme.PrimaryDark, bold: true);
            var total = StickerCatalog.All.Count;
            var ratio = (float)_collected / Math.Max(1, total);
            Widgets.ProgressBar(new Rectangle(520, 28, 340, 38), ratio, Theme.Orange, _progressLongText.For((_collected, total)));

            var sectionPill = new Rectangle(884, 26, 284, 42);
            Shapes.DrawCard(sectionPill, Theme.Panel, Theme.Primary.WithAlpha(0.5f), 0.45f, 2f, shadow: false);
            Text.DrawInRect(SpreadCategoryTitles[_spreadIndex], sectionPill, 19f, Theme.PrimaryDark, bold: true);

            var muted = !Services.Speech.Enabled;
            var animTime = Services.QualityManager.ActiveProfile.VisualComfortModeActive ? 0f : Time;
            if (Widgets.SpeakerButton(new Vector2(1222, 48), 28, Services.Speech.IsSpeaking, animTime, muted: muted))
            {
                Services.Sfx.Play(SfxId.Click);
                if (muted) Services.ToggleNarration();
                Services.Speech.Speak("Toque em uma figurinha colorida para conhecer uma curiosidade brasileira!", interrupt: true);
            }
        }
    }

    private void DrawVectorOpenBookSpread()
    {
        // Mesmo corredor superior (y >= 142) do livro ilustrado, preservando y = 74..138 livre para legendas
        var leftPage = new Rectangle(76, 150, 560, 480);
        var rightPage = new Rectangle(644, 150, 560, 480);
        if (Raylib.IsWindowReady())
        {
            var cover = new Rectangle(58, 142, 1164, 496);
            Shapes.DrawCard(cover, Theme.Wood, Theme.Wood.Darken(0.28f), 0.05f, 4f, shadow: true);
            Shapes.DrawCard(leftPage, Theme.Panel, Theme.Sand.Darken(0.15f), 0.04f, 2f, shadow: false);
            Shapes.DrawCard(rightPage, Theme.Panel, Theme.Sand.Darken(0.15f), 0.04f, 2f, shadow: false);
            Raylib.DrawRectangleGradientH(622, 150, 18, 480, Theme.Shadow.WithAlpha(0f), Theme.Shadow.WithAlpha(0.22f));
            Raylib.DrawRectangleGradientH(640, 150, 18, 480, Theme.Shadow.WithAlpha(0.22f), Theme.Shadow.WithAlpha(0f));

            Text.DrawCentered(LeftPageTitles[_spreadIndex], leftPage.X + (leftPage.Width * 0.5f), leftPage.Y + 22f, 19f, Theme.Wood.Darken(0.1f), bold: true);
            Text.DrawCentered(RightPageTitles[_spreadIndex], rightPage.X + (rightPage.Width * 0.5f), rightPage.Y + 22f, 19f, Theme.Wood.Darken(0.1f), bold: true);
        }

        var offset = _spreadIndex * StickersPerSpread;
        for (var i = 0; i < StickersPerSpread; i++)
        {
            var globalIndex = offset + i;
            if (globalIndex >= StickerCatalog.All.Count)
                break;

            var sticker = StickerCatalog.All[globalIndex];
            var onRightPage = i >= 6;
            var localIdx = i % 6;
            var col = localIdx % 3;
            var row = localIdx / 3;

            var pageX = onRightPage ? rightPage.X : leftPage.X;
            const float slotW = 166f;
            const float slotH = 192f;
            const float gapX = 15f;
            const float gapY = 16f;
            var slotRect = new Rectangle(
                pageX + 16f + (col * (slotW + gapX)),
                leftPage.Y + 50f + (row * (slotH + gapY)),
                slotW,
                slotH);

            DrawVectorStickerSlot(slotRect, sticker, globalIndex, _collectedKeys.Contains(sticker.Key));
        }
    }

    private void DrawVectorStickerSlot(Rectangle rect, Sticker sticker, int index, bool collected)
    {
        var modalOpen = _selectedSticker is not null;
        var hover = !modalOpen && Input.IsHover(rect);

        if (collected)
        {
            if (Raylib.IsWindowReady())
            {
                var comfort = Services.QualityManager.ActiveProfile.VisualComfortModeActive;
                var animTime = comfort ? 0f : Time;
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
                    IsCollectibleFoil: !comfort,
                    Alpha: 1f,
                    CornerRadiusPx: 14f,
                    BorderWidth: hover ? 3.8f : 2.6f,
                    Time: animTime));

                Raylib.DrawRectangleRounded(
                    new Rectangle(cardRect.X + (cardRect.Width * 0.5f) - 22f, cardRect.Y - 6f, 44f, 12f),
                    0.4f,
                    6,
                    Theme.Yellow.WithAlpha(0.78f));

                var iconCenter = new Vector2(cardRect.X + (cardRect.Width * 0.5f), cardRect.Y + 80f);
                CardDeckRenderer.DrawIllustratedMedallion(sticker.Key, iconCenter, 108f, accent, parallax, hover && !comfort ? animTime : 0f);

                var nameRect = new Rectangle(cardRect.X + 8f, cardRect.Y + 144f, cardRect.Width - 16f, 52f);
                Text.DrawWrapped(sticker.Name, new Vector2(nameRect.X, nameRect.Y + 4f), nameRect.Width, 16f, Theme.Text, bold: true, lineSpacing: 1.15f, centerLines: true);
                Shapes.DrawStar(new Vector2(cardRect.X + cardRect.Width - 18f, cardRect.Y + 20f), 9f, Theme.Yellow);
            }

            if (!modalOpen && Input.ClickedIn(rect))
                OpenStickerPopup(sticker);
        }
        else
        {
            if (Raylib.IsWindowReady())
            {
                Shapes.DrawCard(rect, Theme.Background.Darken(0.04f), Theme.Gray.WithAlpha(0.65f), 0.14f, 2f, shadow: false);
                var mysteryCenter = new Vector2(rect.X + (rect.Width * 0.5f), rect.Y + 80f);
                Raylib.DrawCircleV(mysteryCenter, 48f, Theme.Gray.WithAlpha(0.28f));
                Raylib.DrawCircleLinesV(mysteryCenter, 48f, Theme.Gray.WithAlpha(0.55f));
                Text.DrawCentered("?", mysteryCenter, 46f, Theme.TextSoft.WithAlpha(0.7f), bold: true);
                Text.DrawCentered(SlotNumbers[index], rect.X + (rect.Width * 0.5f), rect.Y + 162f, 18f, Theme.TextSoft);
            }

            if (!modalOpen && Input.ClickedIn(rect))
            {
                Services.Sfx.Play(SfxId.Click);
                _whisper = _lockedHintText.For(sticker.IslandNumber);
                _whisperTimer = 3.2f;
                Services.Speech.Speak(_whisper, interrupt: true);
            }
        }
    }

    private void DrawVectorPageNavigation()
    {
        var modalOpen = _selectedSticker is not null;
        for (var s = 0; s < SpreadCount; s++)
        {
            var rect = new Rectangle(196f + (s * 224f), 642f, 208f, 54f);
            var active = _spreadIndex == s;
            var clicked = Raylib.IsWindowReady()
                ? Widgets.Button(rect, SpreadTabLabels[s], active ? Theme.Primary : Theme.Panel, active ? Color.White : Theme.Text, fontSize: 19f, enabled: !modalOpen)
                : !modalOpen && Input.ClickedIn(rect);
            if (clicked)
                TurnToSpread(s);
        }
    }

    // ─────────────────────────── Modal de Detalhes & VFX de Colagem/Revelação ───────────────────────────

    private Rectangle GetPopupCardRect()
    {
        var s = Math.Clamp(_popupScale, 0.25f, 1.04f);
        var cardW = 760f * s;
        var cardH = 492f * s;
        return new Rectangle((VirtualScreen.Width - cardW) * 0.5f, (VirtualScreen.Height - cardH) * 0.5f, cardW, cardH);
    }

    private void DrawStickerDetailPopup(Sticker sticker)
    {
        if (!Raylib.IsWindowReady())
            return;

        Widgets.DimBackdrop(0.58f);
        var comfort = Services.QualityManager.ActiveProfile.VisualComfortModeActive;
        var card = GetPopupCardRect();
        Shapes.DrawCard(card, Theme.Panel, Theme.Orange, 0.10f, 4.5f, shadow: true);

        if (_popupScale < 0.6f)
            return;

        var cardArtRect = new Rectangle(card.X + 34f, card.Y + 56f, 240f, 320f);
        var artCenter = new Vector2(cardArtRect.X + (cardArtRect.Width * 0.5f), cardArtRect.Y + (cardArtRect.Height * 0.5f));

        if (IsIllustrated)
        {
            // Raios dourados + estrela luminosa atrás da figurinha revelada
            var rayAngle = comfort ? 0f : Time * 18f;
            _art.DrawSunburst(artCenter, 340f, rayAngle, alpha: 185);
            _art.DrawStarFlare(artCenter + new Vector2(-100f, -124f), 64f, comfort ? 0f : Time * 32f, alpha: 215);
            _art.DrawStarFlare(artCenter + new Vector2(104f, -112f), 52f, comfort ? 0f : -Time * 28f, alpha: 205);

            if (!_art.DrawStickerCard(sticker.Key, cardArtRect, Color.White))
                IconLibrary.Draw(sticker.Key, artCenter, 160f, comfort ? 0f : Time);

            _art.DrawUiImage("album_washi_tape", new Rectangle(artCenter.X - 48f, cardArtRect.Y - 14f, 96f, 30f), Color.White);
            if (!comfort)
            {
                _art.DrawHoloSheen(cardArtRect, alpha: 140);
                _art.DrawRevealVfx(artCenter, 340f);
            }
        }
        else
        {
            Raylib.DrawCircleGradient(artCenter, 128f, Theme.Yellow.WithAlpha(0.45f), Theme.Yellow.WithAlpha(0f));
            Raylib.DrawCircleV(artCenter, 96f, Color.White);
            Raylib.DrawCircleLinesV(artCenter, 96f, Theme.Orange);
            IconLibrary.Draw(sticker.Key, artCenter, 154f, comfort ? 0f : Time);
        }

        // Nome + Selo da Ilha + Curiosidade e Nota de Campo em Zona A creme (Lexend AAA)
        Text.Draw(sticker.Name, card.X + 306f, card.Y + 32f, 33f, Theme.PrimaryDark, bold: true);
        var islTag = new Rectangle(card.X + 306f, card.Y + 74f, 224f, 28f);
        Shapes.DrawCard(islTag, Theme.Green.WithAlpha(0.16f), Theme.Green.WithAlpha(0.55f), 0.5f, 1.5f, shadow: false);
        Text.DrawInRect(_islandText.For(sticker.IslandNumber), islTag, 13.5f, Theme.GreenDark, bold: true);

        var factBox = new Rectangle(card.X + 304f, card.Y + 112f, card.Width - 336f, 246f);
        Shapes.DrawCard(factBox, ToonPalette.ReadBackground, Theme.Primary.WithAlpha(0.35f), 0.12f, 2f, shadow: false);
        Text.DrawWrapped(
            sticker.Fact,
            new Vector2(factBox.X + 18f, factBox.Y + 14f),
            factBox.Width - 36f,
            19.5f,
            ToonPalette.ReadText,
            bold: true,
            lineSpacing: 1.28f);

        if (!string.IsNullOrWhiteSpace(sticker.FieldNote))
        {
            Raylib.DrawLineEx(
                new Vector2(factBox.X + 18f, factBox.Y + 124f),
                new Vector2(factBox.X + factBox.Width - 18f, factBox.Y + 124f),
                1.5f,
                Theme.Green.WithAlpha(0.35f));
            Text.DrawWrapped(
                sticker.FieldNote,
                new Vector2(factBox.X + 18f, factBox.Y + 136f),
                factBox.Width - 36f,
                16f,
                Theme.GreenDark,
                bold: false,
                lineSpacing: 1.26f);
        }

        // Medalhão expressivo do guia + botão de áudio + botão Fechar (cliques tratados em OnUpdate)
        var closeCircle = new Vector2(card.X + card.Width - 36f, card.Y + 36f);
        var speakerCenter = new Vector2(card.X + 412f, card.Y + 416f);
        var closeRect = new Rectangle(card.X + 476f, card.Y + 382f, 224f, 64f);

        if (IsIllustrated)
        {
            _art.DrawProtagonistMedallion(ResolveProtagonistIndex(), Services.Speech.IsSpeaking ? 2 : 4, new Rectangle(card.X + 306f, card.Y + 380f, 68f, 68f));

            var closeHover = Input.IsHoverCircle(closeCircle, 28f);
            var closeArt = closeHover && Input.Down ? "album_btn_close_pressed"
                : closeHover ? "album_btn_close_hover"
                : "album_btn_round_close_idle";
            _art.DrawUiImage(closeArt, new Rectangle(closeCircle.X - 24f, closeCircle.Y - 24f, 48f, 48f), Color.White);

            var audioHover = Input.IsHoverCircle(speakerCenter, 32f);
            var audioArt = audioHover && Input.Down ? "album_btn_audio_pressed"
                : audioHover ? "album_btn_audio_hover"
                : Services.Speech.Enabled ? "album_btn_round_audio_on_idle" : "album_btn_round_audio_mute_idle";
            _art.DrawUiImage(audioArt, new Rectangle(speakerCenter.X - 30f, speakerCenter.Y - 30f, 60f, 60f), Color.White);

            var btnHover = Input.IsHover(closeRect);
            var btnArt = btnHover && Input.Down ? "album_btn_page_pressed"
                : btnHover ? "album_btn_page_hover"
                : "album_btn_page_idle";
            _art.DrawUiPanel(btnArt, closeRect, Color.White, closeRect.Height / 56f);
            IllustratedUiKit.Centered("Fechar", new Rectangle(closeRect.X + 20f, closeRect.Y, closeRect.Width - 32f, closeRect.Height), 24f, InkDarkBrown, bold: true);
        }
        else
        {
            var mood = Services.Speech.IsSpeaking ? MascotMood.Talking : MascotMood.Happy;
            CompanionRenderer.DrawActiveGuide(
                Services.Speech.Persona,
                new Vector2(card.X + 340f, card.Y + 416f),
                0.76f,
                mood,
                comfort ? 0f : Time,
                speechAmplitude: Services.Speech.CurrentSpeechAmplitude);
            Widgets.SpeakerButton(speakerCenter, 30f, Services.Speech.IsSpeaking, comfort ? 0f : Time, muted: !Services.Speech.Enabled);
            Widgets.Button(closeRect, "Fechar", Theme.Green, Color.White, fontSize: 26f);
        }
    }

    // ─────────────────────────── Ações e Navegação ───────────────────────────

    internal void TurnToSpread(int targetSpread)
    {
        var clamped = Math.Clamp(targetSpread, 0, SpreadCount - 1);
        if (clamped == _spreadIndex && !_showingCover)
            return;

        _spreadIndex = clamped;
        _showingCover = false;
        _whisper = null;
        _whisperTimer = 0f;
        var comfort = Services.QualityManager.ActiveProfile.VisualComfortModeActive;
        PrepareArt();
        _art.TriggerPageFlip(comfort);
        Services.Sfx.Play(SfxId.PageTurn);
    }

    private void OpenBookFromCover()
    {
        _showingCover = false;
        var comfort = Services.QualityManager.ActiveProfile.VisualComfortModeActive;
        PrepareArt();
        _art.TriggerPageFlip(comfort);
        Services.Sfx.Play(SfxId.PageTurn);
    }

    internal void OpenStickerPopup(Sticker sticker)
    {
        var comfort = Services.QualityManager.ActiveProfile.VisualComfortModeActive;
        _selectedSticker = sticker;
        _newStickerKeys.Remove(sticker.Key);
        _popupScale = comfort ? 1f : 0f;
        if (!comfort)
            Timeline.Tween(0.36f, t => _popupScale = t, Easing.OutBack);

        _medallionExpression = 4; // comemorando com estrelinhas
        _medallionReactTimer = 2.4f;
        _art.TriggerStickerRevealFx(comfort);
        Services.Sfx.Play(SfxId.Sparkle);
        if (!comfort)
            Particles.BurstSparkles(new Vector2(400f, 320f), Theme.Yellow, 16, 140f);
        SpeakSticker(sticker);
    }

    private void CloseStickerPopup()
    {
        Services.Sfx.Play(SfxId.Click);
        _selectedSticker = null;
    }

    private void LeaveToWorldMap()
    {
        Services.Sfx.Play(SfxId.Click);
        Services.Speech.Stop();
        Services.Scenes.Go(new WorldMapScene(Services));
    }

    private void SpeakSticker(Sticker sticker)
    {
        var fullText = string.IsNullOrWhiteSpace(sticker.FieldNote)
            ? $"{sticker.Name}. {sticker.Fact}"
            : $"{sticker.Name}. {sticker.Fact} {sticker.FieldNote}";
        Services.Speech.Speak(fullText, interrupt: true);
    }

    private int ResolveProtagonistIndex() => Services.Speech.Persona switch
    {
        VoicePersona.LucasJovem => 1,
        VoicePersona.BiaSuave => 2,
        _ => _spreadIndex == 2 ? 3 : 0, // Tico na aba da Ilha 1–3; Lalá nas demais
    };
}
