using System.Globalization;
using System.Numerics;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Simulation;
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
/// mesa de madeira rústica, capa fechada em couro, livro aberto em papel creme (sem distorção, com a mesa à mostra),
/// virada de página curva sobre o próprio livro, washi-tape, slot bloqueado '?', selo 'NOVA!',
/// figurinha que voa do lugar ao ampliar, com um lampejo único e brilho furta-cor lento ao incliná-la,
/// confete (12q) / poeira dourada (6q) e medalhões expressivos.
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

    // Livro aberto na proporção da arte (720x420), com margens para a mesa aparecer; capa fechada em 3:2.
    private static readonly Rectangle BookRect = new(170f, 117f, 940f, 548f);
    private static readonly Rectangle CoverRect = new(290f, 112f, 700f, 466f);
    private static readonly Rectangle CoverVisible = new(0.055f, 0.012f, 0.89f, 0.976f);
    private static readonly Rectangle BookVisible = new(0.006f, 0.056f, 0.988f, 0.887f);
    private static readonly Rectangle WholeArt = new(0f, 0f, 1f, 1f);

    // Folhas de papel dentro da arte do livro (frações da região) e onde elas caem na tela.
    private static readonly Rectangle LeftPaper = new(193.5f, 153.5f, 446.5f, 472f);
    private static readonly Rectangle RightPaper = new(640f, 153.5f, 446.5f, 472f);
    private static readonly Rectangle LeftPaperArt = new(36f / 1440f, 56f / 840f, 684f / 1440f, 724f / 840f);
    private static readonly Rectangle RightPaperArt = new(720f / 1440f, 56f / 840f, 684f / 1440f, 724f / 840f);

    private const float SpineX = 640f;
    private const float SlotWidth = 128f;
    private const float SlotHeight = 171f;
    private const float SlotGapX = 10f;
    private const float SlotGapY = 20f;
    private const float SlotTop = 208f;
    private const float LeftSlotsX = 212f;
    private const float RightSlotsX = 664f;
    private const float LeftPageCenterX = 414f;
    private const float RightPageCenterX = 866f;
    private const float TitleY = 186f;
    private const float FooterY = 588f;

    private const float FlipDuration = 0.62f;
    private const float CoverDuration = 0.6f;
    private const float PopupOpenDuration = 0.4f;
    private const float PopupCloseDuration = 0.24f;
    private const float SweepDuration = 0.9f;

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

    private readonly AlbumPageLeaf _leaf = new();
    private readonly float[] _slotLift = new float[StickersPerSpread];
    private float _flipTime = -1f;
    private int _flipFrom;
    private float _coverTime = -1f;
    private bool _coverClosing;

    private float _popupTime;
    private bool _popupClosing;
    private Rectangle _popupFrom;
    private float _sweepTime = -1f;
    private VariationalSpring2D _tilt = new(Vector2.Zero, 1.4f, 0.9f);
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

    internal bool IsPageFlipPlaying => _flipTime >= 0f;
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
        _popupTime = 0f;
        _popupClosing = false;
        _sweepTime = -1f;
        _flipTime = -1f;
        _coverTime = -1f;
        Array.Clear(_slotLift);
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

        UpdateTransitions(dt, comfort);
        UpdateSlotLift(dt, comfort);

        if (_selectedSticker is { } sticker)
        {
            if (!IsIllustrated && _showingCover)
                _showingCover = false;

            if (!UpdatePopup(dt, comfort))
            {
                Input.ConsumeClick();
                return;
            }

            if (Input.KeyPressed(KeyboardKey.Escape))
            {
                CloseStickerPopup();
                return;
            }

            if (_popupTime >= PopupOpenDuration * 0.9f)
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

        if (!_showingCover && !KeyboardFocusNav.IsKeyboardMode)
        {
            if (Input.KeyPressed(KeyboardKey.Right) && _spreadIndex < SpreadCount - 1)
                TurnToSpread(_spreadIndex + 1);
            else if (Input.KeyPressed(KeyboardKey.Left) && _spreadIndex > 0)
                TurnToSpread(_spreadIndex - 1);
        }
    }

    /// <summary>Virada de página e abertura/fechamento da capa.</summary>
    private void UpdateTransitions(float dt, bool comfort)
    {
        if (_flipTime >= 0f)
        {
            _flipTime += dt;
            if (comfort || _flipTime >= FlipDuration)
                FinishFlip();
        }

        if (_coverTime >= 0f)
        {
            _coverTime += dt;
            if (comfort || _coverTime >= CoverDuration)
            {
                _showingCover = _coverClosing;
                _coverTime = -1f;
            }
        }
    }

    private void FinishFlip()
    {
        _flipTime = -1f;
        _art.ReleaseHeld();
    }

    private void UpdateSlotLift(float dt, bool comfort)
    {
        var canHover = !comfort && _selectedSticker is null && !_showingCover && !IsPageFlipPlaying && _coverTime < 0f;
        var follow = 1f - MathF.Exp(-dt * 14f);
        var offset = _spreadIndex * StickersPerSpread;
        for (var i = 0; i < StickersPerSpread; i++)
        {
            var index = offset + i;
            var target = canHover && index < StickerCatalog.All.Count
                && _collectedKeys.Contains(StickerCatalog.All[index].Key)
                && Input.IsHover(SlotRect(i)) ? 1f : 0f;
            _slotLift[i] = comfort ? 0f : float.Lerp(_slotLift[i], target, follow);
        }
    }

    /// <summary>Anima o modal; devolve false enquanto ele está fechando (entradas ignoradas).</summary>
    private bool UpdatePopup(float dt, bool comfort)
    {
        if (_popupClosing)
        {
            _popupTime -= dt;
            if (comfort || _popupTime <= 0f)
            {
                _selectedSticker = null;
                _popupClosing = false;
            }

            return false;
        }

        if (comfort)
        {
            _popupTime = PopupOpenDuration;
            _sweepTime = -1f;
            _tilt.Snap(Vector2.Zero);
            return true;
        }

        if (_popupTime < PopupOpenDuration)
        {
            _popupTime = MathF.Min(PopupOpenDuration, _popupTime + dt);
            if (_popupTime >= PopupOpenDuration)
                _sweepTime = 0f;
        }
        else if (_sweepTime >= 0f)
        {
            _sweepTime += dt / SweepDuration;
            if (_sweepTime >= 1f)
                _sweepTime = -1f;
        }

        // Como uma figurinha na mão: segue o ponteiro sobre ela; sem ponteiro, balança devagar.
        var art = PopupArtRect();
        var center = new Vector2(art.X + (art.Width * 0.5f), art.Y + (art.Height * 0.5f));
        var target = Input.IsHover(art)
            ? Vector2.Clamp((Input.Mouse - center) / (art.Width * 0.6f), new Vector2(-1f), Vector2.One)
            : new Vector2(0.45f * MathF.Sin(Time * 0.9f), 0.25f * MathF.Cos(Time * 0.7f));
        _tilt.Target = target;
        _tilt.Step(dt);
        return true;
    }

    private static Rectangle SlotRect(int local)
    {
        var column = local % 6 % 3;
        var row = local % 6 / 3;
        var startX = local >= 6 ? RightSlotsX : LeftSlotsX;
        return new Rectangle(
            startX + (column * (SlotWidth + SlotGapX)),
            SlotTop + (row * (SlotHeight + SlotGapY)),
            SlotWidth,
            SlotHeight);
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

        if (_showingCover && _coverTime < 0f)
        {
            DrawClosedCoverView();
            return;
        }

        // Livro aberto (abaixo da faixa livre y=74..138 da legenda), sem distorcer a arte nem cobrir a mesa.
        if (_coverTime >= 0f)
        {
            DrawCoverTransition();
        }
        else
        {
            DrawBookShadow(BookRect, BookVisible, 1f);
            _art.DrawUiImage("album_book_open", BookRect, Color.White);
            if (IsPageFlipPlaying)
                DrawPageTurn();
            else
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
        var keyActivated = KeyboardFocusNav.RegisterCircle(new Vector2(audioRect.X + 28f, audioRect.Y + 28f), 28f, enabled: !modalOpen, out var audioFocused);
        var audioArt = audioPressed ? "album_btn_audio_pressed"
            : audioHover || audioFocused ? "album_btn_audio_hover"
            : audioMuted ? "album_btn_round_audio_mute_idle"
            : "album_btn_round_audio_on_idle";
        _art.DrawUiImage(audioArt, audioRect, Color.White);
        if (!modalOpen && (keyActivated || Input.ClickedIn(audioRect)))
        {
            Services.Sfx.Play(SfxId.Click);
            if (audioMuted) Services.ToggleNarration();
            Services.Speech.Speak("Toque em uma figurinha colorida para abrir com confete e ouvir uma curiosidade brasileira!", interrupt: true);
        }
    }

    private void DrawClosedCoverView()
    {
        var hover = Input.IsHover(CoverRect);
        var drawRect = hover && !Services.QualityManager.ActiveProfile.VisualComfortModeActive
            ? new Rectangle(CoverRect.X - 4f, CoverRect.Y - 6f, CoverRect.Width + 8f, CoverRect.Height + 10f)
            : CoverRect;

        DrawBookShadow(drawRect, CoverVisible, 1f);
        _art.DrawUiImage("album_book_cover", drawRect, Color.White);

        var openBtn = new Rectangle(470f, 594f, 340f, 64f);
        if (DrawAlbumPageButton(openBtn, "Abrir Álbum de Figurinhas", active: true, enabled: true) || Input.ClickedIn(CoverRect))
            OpenBookFromCover();
    }

    /// <summary>
    /// Abre (ou fecha) o caderno de verdade: a lombada desliza até o meio da mesa e a capa gira sobre ela, revelando a
    /// página da direita; passado o prumo, a página da esquerda se deita do outro lado.
    /// </summary>
    private void DrawCoverTransition()
    {
        var progress = Easing.InOutCubic(_coverTime / CoverDuration);
        var open = _coverClosing ? 1f - progress : progress;

        var spine = float.Lerp(CoverRect.X + (CoverRect.Width * CoverVisible.X), SpineX, open);
        var stretch = float.Lerp(CoverRect.Height / BookRect.Height, 1f, open);
        var middleY = float.Lerp(CoverRect.Y + (CoverRect.Height * 0.5f), BookRect.Y + (BookRect.Height * 0.5f), open);
        var turn = MathF.Cos(open * MathF.PI); // 1 = fechado, 0 = capa a prumo, -1 = aberto

        var halfWidth = BookRect.Width * 0.5f * BookVisible.Width;
        var height = BookRect.Height * BookVisible.Height * stretch;
        var leftEdge = spine - (halfWidth * MathF.Max(0f, -turn));
        DrawBookShadow(new Rectangle(leftEdge, middleY - (height * 0.5f), spine + halfWidth - leftEdge, height), WholeArt, 1f);
        DrawHalfBook(spine, middleY, stretch, rightPage: true, squeeze: 1f);

        if (turn < 0f)
        {
            DrawHalfBook(spine, middleY, stretch, rightPage: false, squeeze: -turn);
            return;
        }

        var width = CoverRect.Width * turn;
        if (width < 2f)
            return;

        var coverHeight = CoverRect.Height * (1f + (0.04f * (1f - turn)));
        var cover = new Rectangle(spine - (width * CoverVisible.X), middleY - (coverHeight * 0.5f), width, coverHeight);
        var shade = (byte)(255f * (1f - (0.3f * (1f - turn))));
        DrawBookShadow(cover, CoverVisible, turn);
        _art.DrawUiImage("album_book_cover", cover, new Color(shade, shade, shade, (byte)255));
    }

    /// <summary>Metade do livro aberto (com o que está colado nela), presa à lombada em qualquer posição.</summary>
    private void DrawHalfBook(float spine, float middleY, float stretch, bool rightPage, float squeeze)
    {
        if (squeeze < 0.02f || !_art.TryGetUiTexture("album_book_open", out var texture, out var book))
            return;

        Rlgl.PushMatrix();
        Rlgl.Translatef(spine, middleY, 0f);
        Rlgl.Scalef(squeeze, stretch, 1f);
        Rlgl.Translatef(-SpineX, -(BookRect.Y + (BookRect.Height * 0.5f)), 0f);
        var shade = (byte)(255f * (0.75f + (0.25f * squeeze)));
        var source = new Rectangle(book.X + (rightPage ? book.Width * 0.5f : 0f), book.Y, book.Width * 0.5f, book.Height);
        var destination = new Rectangle(rightPage ? SpineX : BookRect.X, BookRect.Y, BookRect.Width * 0.5f, BookRect.Height);
        Raylib.DrawTexturePro(texture, source, destination, Vector2.Zero, 0f, new Color(shade, shade, shade, (byte)255));
        DrawSpreadSide(_spreadIndex, rightPage, leaf: false);
        Rlgl.PopMatrix();
    }

    /// <summary>
    /// Sombra macia sob o caderno, ajustada à parte visível da arte (a arte vem sem a faixa clara do recorte antigo).
    /// </summary>
    private static void DrawBookShadow(Rectangle art, Rectangle visible, float strength)
    {
        if (!Raylib.IsWindowReady() || strength <= 0f)
            return;

        var book = new Rectangle(
            art.X + (art.Width * visible.X),
            art.Y + (art.Height * visible.Y),
            art.Width * visible.Width,
            art.Height * visible.Height);
        for (var layer = 3; layer >= 1; layer--)
        {
            var grow = layer * 3f;
            var shadow = new Rectangle(book.X + 8f - grow, book.Y + 12f - grow, book.Width - 6f + (grow * 2f), book.Height - 6f + (grow * 2f));
            Raylib.DrawRectangleRounded(shadow, 0.05f, 8, new Color((byte)48, (byte)28, (byte)12, (byte)(26f * strength)));
        }
    }

    private void DrawIllustratedSpreadContent()
    {
        DrawSpreadSide(_spreadIndex, rightPage: false, leaf: false);
        DrawSpreadSide(_spreadIndex, rightPage: true, leaf: false);
    }

    /// <summary>Folha virando: a página que sai e a que chega, com tudo o que está colado nelas.</summary>
    private void DrawPageTurn()
    {
        var direction = _spreadIndex > _flipFrom ? 1 : -1;
        var theta = MathF.PI * Easing.InOutCubic(_flipTime / FlipDuration);

        // Embaixo da folha: o lado de onde ela saiu já mostra a página nova; o outro ainda mostra a antiga.
        DrawSpreadSide(direction > 0 ? _flipFrom : _spreadIndex, rightPage: false, leaf: false);
        DrawSpreadSide(direction > 0 ? _spreadIndex : _flipFrom, rightPage: true, leaf: false);

        // Sombra da folha sobre a página de baixo.
        var overRight = (theta < MathF.PI * 0.5f) == (direction > 0);
        var reach = MathF.Abs(MathF.Cos(theta)) * RightPaper.Width + 36f;
        var strength = (byte)(70f * MathF.Sin(theta));
        if (Raylib.IsWindowReady() && strength > 0)
        {
            var near = new Color((byte)60, (byte)36, (byte)16, strength);
            var far = new Color((byte)60, (byte)36, (byte)16, (byte)0);
            if (overRight)
                Raylib.DrawRectangleGradientH((int)SpineX, (int)RightPaper.Y, (int)reach, (int)RightPaper.Height, near, far);
            else
                Raylib.DrawRectangleGradientH((int)(SpineX - reach), (int)LeftPaper.Y, (int)reach, (int)LeftPaper.Height, far, near);
        }

        _leaf.Build(SpineX, RightPaper.Width, RightPaper.Y + (RightPaper.Height * 0.5f), theta, direction);
        var movingFrom = direction > 0;
        DrawLeafPaper(movingFrom ? RightPaper : LeftPaper, movingFrom ? RightPaperArt : LeftPaperArt, movingFrom ? 1 : -1);
        DrawLeafPaper(movingFrom ? LeftPaper : RightPaper, movingFrom ? LeftPaperArt : RightPaperArt, movingFrom ? -1 : 1);
        DrawSpreadSide(_flipFrom, rightPage: movingFrom, leaf: true);
        DrawSpreadSide(_spreadIndex, rightPage: !movingFrom, leaf: true);
    }

    private void DrawLeafPaper(Rectangle flat, Rectangle art, int restingSide)
    {
        if (!_art.TryGetUiTexture("album_book_open", out var texture, out var book))
            return;

        var source = new Rectangle(book.X + (art.X * book.Width), book.Y + (art.Y * book.Height), art.Width * book.Width, art.Height * book.Height);
        _leaf.Draw(texture, source, flat, restingSide, Color.White, columns: 24);
    }

    /// <summary>Título, figurinhas e rodapé de uma página; na folha que vira, tudo acompanha a curva.</summary>
    private void DrawSpreadSide(int spread, bool rightPage, bool leaf)
    {
        var side = rightPage ? 1 : -1;
        var centerX = rightPage ? RightPageCenterX : LeftPageCenterX;
        var title = rightPage ? RightPageTitles[spread] : LeftPageTitles[spread];
        var footer = rightPage ? RightPageFooters[spread] : LeftPageFooters[spread];
        DrawPageText(title, centerX, TitleY, 18f, InkDarkBrown, side, leaf);
        DrawPageText(footer, centerX, FooterY, 14f, InkWarmBrown, side, leaf);

        var offset = (spread * StickersPerSpread) + (rightPage ? 6 : 0);
        for (var i = 0; i < 6; i++)
        {
            var globalIndex = offset + i;
            if (globalIndex >= StickerCatalog.All.Count)
                break;

            var local = (rightPage ? 6 : 0) + i;
            DrawIllustratedStickerSlot(SlotRect(local), StickerCatalog.All[globalIndex], globalIndex, local, side, leaf);
        }
    }

    private void DrawPageText(string text, float centerX, float centerY, float size, Color color, int side, bool leaf)
    {
        if (!Raylib.IsWindowReady())
            return;

        if (!leaf)
        {
            Text.DrawCentered(text, centerX, centerY, size, color, bold: true);
            return;
        }

        var u = (centerX - SpineX) * side / RightPaper.Width;
        var point = _leaf.PointAt(u, centerY, out var angle);
        var squeeze = MathF.Abs(MathF.Cos(angle));
        var front = angle <= MathF.PI * 0.5f;
        if (squeeze < 0.12f || front != IsRestingOnLeafSide(side))
            return;

        Rlgl.PushMatrix();
        Rlgl.Translatef(point.X, point.Y, 0f);
        Rlgl.Scalef(squeeze, 1f, 1f);
        Text.DrawCentered(text, 0f, 0f, size, color, bold: true);
        Rlgl.PopMatrix();
    }

    /// <summary>A peça está na frente da folha quando mora no lado de onde a folha partiu.</summary>
    private bool IsRestingOnLeafSide(int side) => side == (_spreadIndex > _flipFrom ? 1 : -1);

    private void DrawPageImage(Texture2D texture, Rectangle source, Rectangle destination, int side, bool leaf, float rotation = 0f)
    {
        if (leaf)
        {
            _leaf.Draw(texture, source, destination, side, Color.White, rotation);
            return;
        }

        var origin = new Vector2(destination.Width * 0.5f, destination.Height * 0.5f);
        var centered = new Rectangle(destination.X + origin.X, destination.Y + origin.Y, destination.Width, destination.Height);
        Raylib.DrawTexturePro(texture, source, centered, origin, rotation, Color.White);
    }

    private void DrawPageUi(string region, Rectangle destination, int side, bool leaf, float rotation = 0f)
    {
        if (_art.TryGetUiTexture(region, out var texture, out var source))
            DrawPageImage(texture, source, destination, side, leaf, rotation);
    }

    private void DrawIllustratedStickerSlot(Rectangle rect, Sticker sticker, int index, int local, int side, bool leaf)
    {
        var interactive = !leaf && _selectedSticker is null && _coverTime < 0f && !IsPageFlipPlaying;
        var collected = _collectedKeys.Contains(sticker.Key);
        // A folha que vira desenha as figurinhas de novo: só a página parada entra no foco (12 lugares fixos)
        var keyFocused = false;
        var keyActivated = !leaf && KeyboardFocusNav.RegisterRect(rect, enabled: interactive, out keyFocused);
        var lift = !interactive ? 0f
            : keyFocused && !Services.QualityManager.ActiveProfile.VisualComfortModeActive ? 1f
            : _slotLift[local];
        var drawRect = new Rectangle(rect.X - (3f * lift), rect.Y - (6f * lift), rect.Width + (6f * lift), rect.Height + (8f * lift));

        if (collected)
        {
            // A figurinha ampliada voa daqui: o lugar fica vazio até ela voltar.
            var away = !leaf && _selectedSticker == sticker;
            if (!away)
            {
                if (_art.TryGetStickerTexture(sticker.Key, out var texture, out var source))
                {
                    // Sombra no formato recortado da figurinha; cresce um pouco quando ela se levanta.
                    if (!leaf)
                    {
                        var shadow = new Rectangle(drawRect.X + 3f, drawRect.Y + 4f + (4f * lift), drawRect.Width, drawRect.Height);
                        Raylib.DrawTexturePro(texture, source, shadow, Vector2.Zero, 0f, StickerFoil.ShadowTint);
                    }

                    DrawPageImage(texture, source, drawRect, side, leaf);
                }
                else if (!leaf && Raylib.IsWindowReady())
                {
                    Shapes.DrawCard(drawRect, Theme.Background, Theme.Orange, 0.12f, 2.5f, shadow: false);
                    IconLibrary.Draw(sticker.Key, new Vector2(drawRect.X + (drawRect.Width * 0.5f), drawRect.Y + (drawRect.Height * 0.45f)), 84f, 0f);
                }

                // Fita washi colada no canto superior esquerdo, fora do título e do número impressos.
                DrawPageUi("album_washi_tape", new Rectangle(drawRect.X - 18f, drawRect.Y - 2f, 46f, 16f), side, leaf, -42f);

                if (_newStickerKeys.Contains(sticker.Key))
                    DrawPageUi("album_seal_nova", new Rectangle(drawRect.X + drawRect.Width - 34f, drawRect.Y + drawRect.Height - 40f, 46f, 46f), side, leaf);
            }

            if (interactive && (keyActivated || Input.ClickedIn(rect)))
                OpenStickerPopup(sticker, rect);
        }
        else
        {
            DrawPageUi("album_slot_locked", drawRect, side, leaf);
            DrawPageText(SlotNumbers[index], drawRect.X + (drawRect.Width * 0.5f), drawRect.Y + drawRect.Height - 18f, 14f, InkWarmBrown, side, leaf);

            if (interactive && (keyActivated || Input.ClickedIn(rect)))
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
            if (Raylib.IsWindowReady())
                Raylib.DrawRectangleRounded(new Rectangle(14f, 654f, 214f, 44f), 0.5f, 8, new Color((byte)251, (byte)243, (byte)226, (byte)205));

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
            CloseBookToCover();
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
        var keyActivated = KeyboardFocusNav.RegisterRect(rect, enabled, out var keyFocused);
        var visualHover = hover || keyFocused;
        var artId = !enabled ? "album_btn_back_disabled"
            : pressed ? "album_btn_back_pressed"
            : visualHover ? "album_btn_back_hover"
            : "album_btn_back_idle";
        _art.DrawUiImage(artId, rect, Color.White);
        IllustratedUiKit.Centered(
            label,
            new Rectangle(rect.X + textOffsetX, rect.Y, rect.Width - textOffsetX - 10f, rect.Height),
            fontSize,
            enabled ? InkDarkBrown : Theme.TextSoft,
            bold: true);
        return enabled && (keyActivated || Input.ClickedIn(rect));
    }

    private bool DrawAlbumPageButton(Rectangle rect, string label, bool active, bool enabled)
    {
        var hover = enabled && Input.IsHover(rect);
        var pressed = hover && Input.Down;
        var keyActivated = KeyboardFocusNav.RegisterRect(rect, enabled, out var keyFocused);
        var visualHover = hover || keyFocused;
        var artId = !enabled ? "album_btn_page_disabled"
            : pressed ? "album_btn_page_pressed"
            : active || visualHover ? "album_btn_page_hover"
            : "album_btn_page_idle";
        _art.DrawUiPanel(artId, rect, Color.White, rect.Height / 56f);
        IllustratedUiKit.Centered(
            label,
            new Rectangle(rect.X + 26f, rect.Y, rect.Width - 36f, rect.Height),
            16f,
            enabled ? InkDarkBrown : Theme.TextSoft,
            bold: active || visualHover);
        return enabled && (keyActivated || Input.ClickedIn(rect));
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
            if (Widgets.SpeakerButton(new Vector2(1222, 48), 28, Services.Speech.IsSpeaking, animTime, muted: muted, enabled: _selectedSticker is null))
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
        var keyActivated = KeyboardFocusNav.RegisterRect(rect, enabled: !modalOpen, out var keyFocused);
        var hover = !modalOpen && (Input.IsHover(rect) || keyFocused);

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

            if (!modalOpen && (keyActivated || Input.ClickedIn(rect)))
                OpenStickerPopup(sticker, rect);
        }
        else
        {
            if (Raylib.IsWindowReady())
            {
                var lift = keyFocused && !Services.QualityManager.ActiveProfile.VisualComfortModeActive ? 4f : 0f;
                var face = new Rectangle(rect.X, rect.Y - lift, rect.Width, rect.Height);
                Shapes.DrawCard(face, Theme.Background.Darken(0.04f), Theme.Gray.WithAlpha(0.65f), 0.14f, 2f, shadow: false);
                var mysteryCenter = new Vector2(face.X + (face.Width * 0.5f), face.Y + 80f);
                Raylib.DrawCircleV(mysteryCenter, 48f, Theme.Gray.WithAlpha(0.28f));
                Raylib.DrawCircleLinesV(mysteryCenter, 48f, Theme.Gray.WithAlpha(0.55f));
                Text.DrawCentered("?", mysteryCenter, 46f, Theme.TextSoft.WithAlpha(0.7f), bold: true);
                Text.DrawCentered(SlotNumbers[index], face.X + (face.Width * 0.5f), face.Y + 162f, 18f, Theme.TextSoft);
            }

            if (!modalOpen && (keyActivated || Input.ClickedIn(rect)))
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

    private static Rectangle GetPopupCardRect()
    {
        const float cardW = 760f;
        const float cardH = 492f;
        return new Rectangle((VirtualScreen.Width - cardW) * 0.5f, (VirtualScreen.Height - cardH) * 0.5f, cardW, cardH);
    }

    private static Rectangle PopupArtRect()
    {
        var card = GetPopupCardRect();
        return new Rectangle(card.X + 34f, card.Y + 56f, 240f, 321f);
    }

    private static Rectangle LerpRect(Rectangle a, Rectangle b, float t) =>
        new(float.Lerp(a.X, b.X, t), float.Lerp(a.Y, b.Y, t), float.Lerp(a.Width, b.Width, t), float.Lerp(a.Height, b.Height, t));

    private void DrawStickerDetailPopup(Sticker sticker)
    {
        if (!Raylib.IsWindowReady())
            return;

        var comfort = Services.QualityManager.ActiveProfile.VisualComfortModeActive;
        var opening = Math.Clamp(_popupTime / PopupOpenDuration, 0f, 1f);
        var closing = Math.Clamp(_popupTime / PopupCloseDuration, 0f, 1f);
        var fade = comfort ? 1f : _popupClosing ? closing : Math.Min(1f, opening * 1.6f);
        var pop = comfort ? 1f : _popupClosing ? Easing.InOutCubic(closing) : Easing.OutBack(opening);

        Widgets.DimBackdrop(0.58f * fade);
        var card = GetPopupCardRect();
        var cardArtRect = PopupArtRect();
        var artCenter = new Vector2(cardArtRect.X + (cardArtRect.Width * 0.5f), cardArtRect.Y + (cardArtRect.Height * 0.5f));

        // Cartão, textos e botões aparecem como uma peça só, na mesma escala.
        var visible = !_popupClosing || closing > 0.45f;
        if (visible)
        {
            var scale = 0.86f + (0.14f * pop);
            Rlgl.PushMatrix();
            Rlgl.Translatef(VirtualScreen.Width * 0.5f, VirtualScreen.Height * 0.5f, 0f);
            Rlgl.Scalef(scale, scale, 1f);
            Rlgl.Translatef(-VirtualScreen.Width * 0.5f, -VirtualScreen.Height * 0.5f, 0f);
            DrawPopupPanel(sticker, card, artCenter, comfort);
            Rlgl.PopMatrix();
        }

        DrawPopupSticker(sticker, cardArtRect, artCenter, pop, comfort);
    }

    /// <summary>A figurinha voa do lugar no álbum até a mão da criança, brilha uma vez e acompanha a inclinação.</summary>
    private void DrawPopupSticker(Sticker sticker, Rectangle cardArtRect, Vector2 artCenter, float pop, bool comfort)
    {
        var rect = LerpRect(_popupFrom, cardArtRect, pop);
        var settled = comfort || (!_popupClosing && _popupTime >= PopupOpenDuration);
        var tilt = comfort ? Vector2.Zero : _tilt.Value * (settled ? 1f : 0f);

        if (IsIllustrated && _art.TryGetStickerTexture(sticker.Key, out var texture, out var source))
        {
            if (!comfort && !_popupClosing)
                _art.DrawRevealVfx(artCenter, 340f);

            StickerFoil.Draw(Services.Shaders, texture, source, rect, tilt, comfort ? -1f : _sweepTime, settled && !comfort ? 0.2f : 0f);
            _art.DrawUiImage("album_washi_tape", new Rectangle(rect.X + (rect.Width * 0.5f) - (rect.Width * 0.2f), rect.Y - (rect.Height * 0.045f), rect.Width * 0.4f, rect.Height * 0.09f), Color.White);
            return;
        }

        var center = new Vector2(rect.X + (rect.Width * 0.5f), rect.Y + (rect.Height * 0.5f));
        Raylib.DrawCircleGradient(center, rect.Width * 0.53f, Theme.Yellow.WithAlpha(0.45f), Theme.Yellow.WithAlpha(0f));
        Raylib.DrawCircleV(center, rect.Width * 0.4f, Color.White);
        Raylib.DrawCircleLinesV(center, rect.Width * 0.4f, Theme.Orange);
        IconLibrary.Draw(sticker.Key, center, rect.Width * 0.64f, comfort ? 0f : Time);
    }

    private void DrawPopupPanel(Sticker sticker, Rectangle card, Vector2 artCenter, bool comfort)
    {
        Shapes.DrawCard(card, Theme.Panel, Theme.Orange, 0.10f, 4.5f, shadow: true);

        if (IsIllustrated)
        {
            // Raios dourados discretos atrás da figurinha (quase parados) e um único cintilar na chegada.
            _art.DrawSunburst(artCenter, 330f, comfort ? 0f : Time * 2.5f, alpha: 120);
            if (!comfort && _sweepTime >= 0f)
            {
                var twinkle = MathF.Sin(_sweepTime * MathF.PI);
                _art.DrawStarFlare(artCenter + new Vector2(-104f, -138f), 60f * twinkle, 0f, alpha: 215);
                _art.DrawStarFlare(artCenter + new Vector2(108f, -120f), 46f * twinkle, 0f, alpha: 205);
            }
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
            var closeKey = KeyboardFocusNav.RegisterCircle(closeCircle, 24f, enabled: true, out var closeFocused);
            var closeArt = closeHover && Input.Down ? "album_btn_close_pressed"
                : (closeHover || closeFocused) ? "album_btn_close_hover"
                : "album_btn_round_close_idle";
            _art.DrawUiImage(closeArt, new Rectangle(closeCircle.X - 24f, closeCircle.Y - 24f, 48f, 48f), Color.White);

            var audioHover = Input.IsHoverCircle(speakerCenter, 32f);
            var audioKey = KeyboardFocusNav.RegisterCircle(speakerCenter, 30f, enabled: true, out var audioFocused);
            var audioArt = audioHover && Input.Down ? "album_btn_audio_pressed"
                : (audioHover || audioFocused) ? "album_btn_audio_hover"
                : Services.Speech.Enabled ? "album_btn_round_audio_on_idle" : "album_btn_round_audio_mute_idle";
            _art.DrawUiImage(audioArt, new Rectangle(speakerCenter.X - 30f, speakerCenter.Y - 30f, 60f, 60f), Color.White);

            var btnHover = Input.IsHover(closeRect);
            var btnKey = KeyboardFocusNav.RegisterRect(closeRect, enabled: true, out var btnFocused);
            var btnArt = btnHover && Input.Down ? "album_btn_page_pressed"
                : (btnHover || btnFocused) ? "album_btn_page_hover"
                : "album_btn_page_idle";
            _art.DrawUiPanel(btnArt, closeRect, Color.White, closeRect.Height / 56f);
            IllustratedUiKit.Centered("Fechar", new Rectangle(closeRect.X + 20f, closeRect.Y, closeRect.Width - 32f, closeRect.Height), 24f, InkDarkBrown, bold: true);

            if (audioKey)
            {
                if (!Services.Speech.Enabled)
                    Services.ToggleNarration();
                Services.Speech.Speak($"{sticker.Name}! {sticker.Fact}", interrupt: true);
            }
            else if (closeKey || btnKey)
            {
                CloseStickerPopup();
            }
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
            if (Widgets.SpeakerButton(speakerCenter, 30f, Services.Speech.IsSpeaking, comfort ? 0f : Time, muted: !Services.Speech.Enabled))
            {
                if (!Services.Speech.Enabled)
                    Services.ToggleNarration();
                Services.Speech.Speak($"{sticker.Name}! {sticker.Fact}", interrupt: true);
            }

            if (Widgets.Button(closeRect, "Fechar", Theme.Green, Color.White, fontSize: 26f))
                CloseStickerPopup();
        }
    }

    // ─────────────────────────── Ações e Navegação ───────────────────────────

    internal void TurnToSpread(int targetSpread)
    {
        var clamped = Math.Clamp(targetSpread, 0, SpreadCount - 1);
        if (clamped == _spreadIndex && !_showingCover)
            return;

        var comfort = Services.QualityManager.ActiveProfile.VisualComfortModeActive;
        if (IsPageFlipPlaying)
            FinishFlip();

        // A folha que vira precisa mostrar as figurinhas antigas: a página anterior fica residente até o fim da virada.
        if (!comfort && !_showingCover && IsIllustrated && clamped != _spreadIndex)
        {
            _art.HoldLoadedSpread();
            _flipFrom = _spreadIndex;
            _flipTime = 0f;
        }

        _spreadIndex = clamped;
        _showingCover = false;
        _coverTime = -1f;
        _whisper = null;
        _whisperTimer = 0f;
        Array.Clear(_slotLift);
        PrepareArt();
        Services.Sfx.Play(SfxId.PageTurn);
    }

    private void OpenBookFromCover()
    {
        _showingCover = false;
        var comfort = Services.QualityManager.ActiveProfile.VisualComfortModeActive;
        _coverClosing = false;
        _coverTime = comfort || !IsIllustrated ? -1f : 0f;
        PrepareArt();
        Services.Sfx.Play(SfxId.PageTurn);
    }

    private void CloseBookToCover()
    {
        Services.Sfx.Play(SfxId.PageTurn);
        if (IsPageFlipPlaying)
            FinishFlip();

        _whisper = null;
        if (Services.QualityManager.ActiveProfile.VisualComfortModeActive)
        {
            _showingCover = true;
            return;
        }

        _coverClosing = true;
        _coverTime = 0f;
    }

    internal void OpenStickerPopup(Sticker sticker, Rectangle? from = null)
    {
        var comfort = Services.QualityManager.ActiveProfile.VisualComfortModeActive;
        _selectedSticker = sticker;
        _newStickerKeys.Remove(sticker.Key);
        _popupFrom = from ?? new Rectangle(576f, 275f, SlotWidth, SlotHeight);
        _popupClosing = false;
        _popupTime = comfort ? PopupOpenDuration : 0f;
        _sweepTime = -1f;
        _tilt.Snap(Vector2.Zero);

        _medallionExpression = 4; // comemorando com estrelinhas
        _medallionReactTimer = 2.4f;
        _art.TriggerStickerRevealFx(comfort);
        Services.Sfx.Play(SfxId.Sparkle);
        if (!comfort)
        {
            var art = PopupArtRect();
            Particles.BurstSparkles(new Vector2(art.X + (art.Width * 0.5f), art.Y + (art.Height * 0.5f)), Theme.Yellow, 16, 140f);
        }

        SpeakSticker(sticker);
    }

    private void CloseStickerPopup()
    {
        if (_selectedSticker is null || _popupClosing)
            return;

        Services.Sfx.Play(SfxId.Click);
        if (Services.QualityManager.ActiveProfile.VisualComfortModeActive)
        {
            _selectedSticker = null;
            return;
        }

        _popupClosing = true;
        _popupTime = PopupCloseDuration;
        _sweepTime = -1f;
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
