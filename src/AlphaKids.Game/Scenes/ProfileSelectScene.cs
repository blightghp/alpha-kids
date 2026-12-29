using System.Globalization;
using System.Numerics;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Art;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.Scenes;

/// <summary>
/// Profile selection hub ("Quem vai brincar hoje?").
/// Displays saved child profiles with the 8 illustrated child avatars (PR-UI-04) and <c>ui_universal</c>
/// 9-slice shell, preserving full vector fallback in clean clones without private art and 0 B/frame GC.
/// </summary>
public sealed class ProfileSelectScene(GameServices services, bool illustratedArt = true) : Scene(services), IPaintedBackdropScene
{
    private readonly StageGuide _welcomeGuide = new();
    private readonly StageGuide _cornerGuide = new();

    private const int ProfilesPerPage = 4;
    private static readonly Color HeadingNavy = new(33, 56, 82, 255);
    private static readonly string[] CardFrames =
    [
        "ui_frame_card_rope_orange",
        "ui_frame_card_rope_green",
        "ui_frame_card_rope_blue",
        "ui_frame_card_rope_orange",
    ];

    private readonly IllustratedUiKit _kit = new(
        services.ToonAtlases,
        "ui_frame_topbar_parchment", "ui_btn_round_rope_back_idle", "ui_frame_panel_parchment_rope",
        "ui_frame_card_rope_blue", "ui_frame_card_rope_green", "ui_frame_card_rope_orange",
        "ui_frame_card_inset_cream", "ui_btn_wood_blue_idle", "ui_btn_flat_purple_idle",
        "ui_btn_rope_green_wide_idle", "ui_btn_option_wood_idle", "ui_btn_option_teal_active");
    private readonly AvatarAtlasKit _avatars = new(services.ToonAtlases);
    private readonly bool _illustratedArt = illustratedArt;

    private IReadOnlyList<ChildProfile> _profiles = [];

    // Textos de cada cartão e paginação, montados só quando mudam (0 B por quadro)
    private readonly Dictionary<ChildProfile, (string CardId, string Stars, string Stickers, string ChildTitle)> _cardTexts =
        new(ReferenceEqualityComparer.Instance);
    private readonly CachedText<(int Page, int Total)> _pageText =
        new(static k => string.Create(CultureInfo.InvariantCulture, $"Página {k.Page} de {k.Total}"));

    private int _page;
    private string? _notice;
    private float _noticeTimer;

    public override SubtitleDockMode SubtitleDock => SubtitleDockMode.BottomCenter;

    public override SubtitleSafeBand? SubtitleSafeArea => _profiles.Count == 0
        ? new(210f, 612f, 860f, 78f, GrowUpward: false, MaxLines: 2)
        : new(848f, 566f, 414f, 80f, GrowUpward: false, MaxLines: 2);

    /// <summary>Verdadeiro quando a tela está usando a casca ilustrada <c>ui_universal</c>.</summary>
    internal bool IsIllustrated => _illustratedArt && _kit.IsAvailable;

    /// <summary>Verdadeiro quando os 8 medalhões infantis ilustrados (<c>avatars_ui</c>) estão ativos.</summary>
    internal bool HasIllustratedAvatars => _illustratedArt && _avatars.IsAvailable;

    public override void Enter()
    {
        _profiles = Services.App.Profiles.ListProfiles();
        _cardTexts.Clear();
        _page = 0;
        _notice = null;
        _noticeTimer = 0f;
        Services.Sfx.SetMusicTheme(Services.ActivePreferredTheme);
        PrepareArt();

        if (_profiles.Count == 0)
            Services.Speech.Speak("Olá! Eu sou a Lalá! Vamos criar o primeiro perfil para começar a brincar?", interrupt: true);
        else
            Services.Speech.Speak("Quem vai brincar hoje? Toque no seu perfil!", interrupt: true);
    }

    public override void Exit()
    {
        Services.Speech.Stop();
        _avatars.Release();
    }

    private void PrepareArt()
    {
        if (!_illustratedArt)
            return;

        var profile = Services.QualityManager.ActiveProfile;
        _kit.Prepare(profile);
        _avatars.Prepare(profile);
    }

    protected override void OnUpdate(float dt)
    {
        PrepareArt();
        if (_noticeTimer > 0f)
        {
            _noticeTimer -= dt;
            if (_noticeTimer <= 0f) _notice = null;
        }

        // O portão dos pais é um overlay: enquanto ele está aberto esta cena não recebe Update
        if (Input.KeyPressed(KeyboardKey.Escape))
        {
            Services.Sfx.Play(SfxId.Click);
            Services.Scenes.Go(new SplashScene(Services));
        }
    }

    protected override void OnDraw()
    {
        // Sem janela (testes) os desenhos são no-op, mas os controles continuam registrados e clicáveis
        if (Raylib.IsWindowReady())
        {
            var comfort = Services.QualityManager.ActiveProfile.VisualComfortModeActive;
            Services.Backdrop.Draw(Services.ActivePreferredTheme, Services.QualityManager.ActiveProfile, comfort ? 0f : Time);

            // Soft cream veil so cards stay super readable (dyslexia-friendly contrast)
            Raylib.DrawRectangle(
                0,
                0,
                VirtualScreen.Width,
                VirtualScreen.Height,
                Theme.Background.WithAlpha(IsIllustrated ? 0.36f : 0.76f));
        }

        DrawHeaderBar();

        if (_profiles.Count == 0)
            DrawEmptyWelcome();
        else
            DrawProfileGrid();

        if (!string.IsNullOrEmpty(_notice))
        {
            var toast = new Rectangle(370, 646, 540, 52);
            if (IsIllustrated)
            {
                _kit.Panel("ui_frame_card_inset_cream", toast, Color.White);
                IllustratedUiKit.Centered(_notice, toast, 20f, ToonPalette.ReadText, bold: true);
            }
            else if (Raylib.IsWindowReady())
            {
                Shapes.DrawCard(toast, Theme.Panel, Theme.Orange, 0.4f, 3f, shadow: true);
                Text.DrawInRect(_notice, toast, 20f, Theme.Text, bold: true);
            }
        }
    }

    private void DrawHeaderBar()
    {
        if (IsIllustrated)
            _kit.Panel("ui_frame_topbar_parchment", new Rectangle(0f, 0f, VirtualScreen.Width, 92f), Color.White);

        // Back to Title Menu button
        var backCenter = new Vector2(48, 48);
        var back = IsIllustrated
            ? _kit.RoundButton(backCenter, 31f, "ui_btn_round_rope_back_idle")
            : Widgets.BackButton(backCenter);

        if (back)
        {
            Services.Sfx.Play(SfxId.Click);
            Services.Scenes.Go(new SplashScene(Services));
            return;
        }

        // Speaker button
        var muted = !Services.Speech.Enabled;
        if (Widgets.SpeakerButton(new Vector2(126, 48), 28, Services.Speech.IsSpeaking, Services.QualityManager.ActiveProfile.VisualComfortModeActive ? 0f : Time, muted: muted))
        {
            Services.Sfx.Play(SfxId.Click);
            if (muted) Services.ToggleNarration();
            var msg = _profiles.Count == 0
                ? "Olá! Eu sou a Lalá! Toque em Nova Criança para começar!"
                : "Quem vai brincar hoje? Escolha seu perfil ou crie uma nova criança!";
            Services.Speech.Speak(msg, interrupt: true);
        }

        if (Raylib.IsWindowReady())
        {
            Text.DrawDisplayCentered("Quem vai brincar hoje?", new Vector2(404, 48), 40f, IsIllustrated ? HeadingNavy : Theme.PrimaryDark);
            BrandLogoRenderer.DrawCompactLogo(new Vector2(746, 48), 0.88f, Services.QualityManager.ActiveProfile.VisualComfortModeActive ? 0f : Time);
        }

        // Audio / Music toggle button
        var musicLabel = Services.Sfx.MusicEnabled ? "Música: ON" : "Música: OFF";
        var musicRect = new Rectangle(872, 20, 178, 54);
        var musicClicked = IsIllustrated
            ? _kit.Button(musicRect, Services.Sfx.MusicEnabled ? "ui_btn_wood_blue_idle" : "ui_btn_option_wood_idle", musicLabel, 19f, Services.Sfx.MusicEnabled ? Color.White : ToonPalette.ReadText, shadow: Services.Sfx.MusicEnabled)
            : Widgets.Button(musicRect, musicLabel, Services.Sfx.MusicEnabled ? Theme.Sea : Theme.Gray, Color.White, fontSize: 20f);
        if (musicClicked)
        {
            Services.ToggleMusic();
            Services.Sfx.Play(SfxId.Click);
        }

        // Educator button (protected by Parental Gate)
        var edRect = new Rectangle(1066, 20, 184, 54);
        var edClicked = IsIllustrated
            ? _kit.Button(edRect, "ui_btn_flat_purple_idle", "Educador", 21f, Color.White, shadow: true)
            : Widgets.Button(edRect, "Educador", Theme.Purple, Color.White, fontSize: 22f);
        if (edClicked)
        {
            Services.Sfx.Play(SfxId.Click);
            if (_profiles.Count == 0)
            {
                _notice = "Crie um perfil primeiro para abrir o Painel do Educador.";
                _noticeTimer = 3.2f;
            }
            else
            {
                OpenEducatorGate();
            }
        }
    }

    private void OpenEducatorGate()
    {
        var target = Services.CurrentProfile
            ?? _profiles.OrderByDescending(p => p.LastPlayedAt ?? p.CreatedAt).First();
        Services.Scenes.Push(new ParentalGateOverlay(Services, () =>
        {
            Services.SelectProfile(target);
            Services.Scenes.Go(new EducatorPanelScene(Services, target, returnToProfiles: true));
        }));
    }

    private void DrawEmptyWelcome()
    {
        var card = new Rectangle(190, 145, 900, 460);
        if (IsIllustrated)
        {
            _kit.Panel("ui_frame_panel_parchment_rope", card, Color.White);
            IllustratedUiKit.ReadingSurface(card, 26f, 22f, 28f);
        }
        else if (Raylib.IsWindowReady())
        {
            Shapes.DrawCard(card, Theme.Panel, Theme.Primary.WithAlpha(0.35f), 0.12f, 3.5f, shadow: true);
        }

        if (Raylib.IsWindowReady())
        {
            var mood = Services.Speech.IsSpeaking ? MascotMood.Talking : MascotMood.Happy;
            if (!_welcomeGuide.TryShow(Services, new Vector2(360, 365), 1.45f, mood, Time))
                MascotRenderer.Draw(new Vector2(360, 365), 1.45f, mood, Services.QualityManager.ActiveProfile.VisualComfortModeActive ? 0f : Time);

            var bubble = new Rectangle(495, 195, 535, 178);
            Shapes.DrawSpeechBubble(bubble, new Vector2(455, 315), ToonPalette.ReadBackground, Theme.Primary);
            Text.DrawWrapped(
                "Olá! Eu sou a Lalá, a arara-azul!\nVamos criar o primeiro perfil para começar nossa aventura pelo Brasil!",
                new Vector2(bubble.X + 26, bubble.Y + 26),
                bubble.Width - 52,
                25f,
                ToonPalette.ReadText,
                bold: true,
                lineSpacing: 1.38f);
        }

        var ctaRect = new Rectangle(520, 430, 440, 90);
        var clicked = IsIllustrated
            ? _kit.Button(ctaRect, "ui_btn_rope_green_wide_idle", "+ Nova Criança", 32f, ToonPalette.ReadText)
            : Widgets.Button(ctaRect, "+ Nova Criança", Theme.Green, Color.White, fontSize: 34f);
        if (clicked)
        {
            Services.Sfx.Play(SfxId.Click);
            Services.Scenes.Go(new WelcomeOnboardingScene(Services));
        }

        DrawFooter();
    }

    private void DrawProfileGrid()
    {
        var totalPages = Math.Max(1, (_profiles.Count + ProfilesPerPage - 1) / ProfilesPerPage);
        _page = Math.Clamp(_page, 0, totalPages - 1);

        var start = _page * ProfilesPerPage;
        var count = Math.Min(ProfilesPerPage, _profiles.Count - start);

        const float cardW = 266f;
        const float cardH = 382f;
        const float gap = 26f;
        var totalW = (count * cardW) + ((count - 1) * gap);
        var startX = (VirtualScreen.Width - totalW) * 0.5f;
        const float startY = 142f;

        for (var i = 0; i < count; i++)
        {
            var profile = _profiles[start + i];
            var rect = new Rectangle(startX + (i * (cardW + gap)), startY, cardW, cardH);
            if (DrawProfileCard(rect, profile, start + i))
            {
                OpenProfile(profile);
                return;
            }
        }

        // Page buttons when there are more than 4 profiles
        if (totalPages > 1)
        {
            // Lugares vazios da última página e setas ocultas guardam a posição: o foco não pula ao paginar
            for (var i = count; i < ProfilesPerPage; i++)
                KeyboardFocusNav.RegisterRect(default, enabled: false, out _);

            var prevRect = new Rectangle(46, 312, 56, 68);
            var prevClicked = IsIllustrated
                ? _page > 0 && _kit.Button(prevRect, "ui_btn_option_wood_idle", "<", 28f, ToonPalette.ReadText)
                : Widgets.Button(prevRect, "<", Theme.Panel, Theme.Text, fontSize: 28f, enabled: _page > 0);
            if (IsIllustrated && _page == 0)
                KeyboardFocusNav.RegisterRect(prevRect, enabled: false, out _);
            if (prevClicked)
            {
                Services.Sfx.Play(SfxId.Click);
                _page--;
            }

            var nextRect = new Rectangle(1178, 312, 56, 68);
            var nextClicked = IsIllustrated
                ? _page < totalPages - 1 && _kit.Button(nextRect, "ui_btn_option_wood_idle", ">", 28f, ToonPalette.ReadText)
                : Widgets.Button(nextRect, ">", Theme.Panel, Theme.Text, fontSize: 28f, enabled: _page < totalPages - 1);
            if (IsIllustrated && _page >= totalPages - 1)
                KeyboardFocusNav.RegisterRect(nextRect, enabled: false, out _);
            if (nextClicked)
            {
                Services.Sfx.Play(SfxId.Click);
                _page++;
            }

            if (Raylib.IsWindowReady())
                Text.DrawCentered(_pageText.For((_page + 1, totalPages)), 640f, 544f, 20f, IsIllustrated ? HeadingNavy : Theme.TextSoft, bold: true);
        }

        if (Raylib.IsWindowReady())
        {
            var mood = Services.Speech.IsSpeaking ? MascotMood.Talking : MascotMood.Idle;
            if (!_cornerGuide.TryShow(Services, new Vector2(106, 632), 0.78f, mood, Time))
                MascotRenderer.Draw(new Vector2(106, 632), 0.78f, mood, Services.QualityManager.ActiveProfile.VisualComfortModeActive ? 0f : Time);
        }

        var newBtn = new Rectangle(450, 564, 380, 78);
        var newClicked = IsIllustrated
            ? _kit.Button(newBtn, "ui_btn_rope_green_wide_idle", "+ Nova Criança", 29f, ToonPalette.ReadText)
            : Widgets.Button(newBtn, "+ Nova Criança", Theme.Green, Color.White, fontSize: 30f);
        if (newClicked)
        {
            Services.Sfx.Play(SfxId.Click);
            Services.Scenes.Go(new WelcomeOnboardingScene(Services));
        }

        DrawFooter();
    }

    private bool DrawProfileCard(Rectangle rect, ChildProfile profile, int index)
    {
        var keyActivated = KeyboardFocusNav.RegisterRect(rect, enabled: true, out var keyFocused);
        var hover = Input.IsHover(rect) || keyFocused;
        var comfort = Services.QualityManager.ActiveProfile.VisualComfortModeActive;
        var accent = Theme.Playful[index % Theme.Playful.Length];
        if (!_cardTexts.TryGetValue(profile, out var texts))
        {
            _cardTexts[profile] = texts = (
                $"profile_{profile.Id}",
                profile.Stars.ToString(CultureInfo.InvariantCulture),
                string.Create(CultureInfo.InvariantCulture, $"{profile.Stickers.Count}/{StickerCatalog.All.Count} fig."),
                profile.Level.ChildTitle());
        }

        var drawRect = rect;
        var parallax = Vector2.Zero;
        if (IsIllustrated)
        {
            var lift = hover && !comfort ? 4f : 0f;
            drawRect = new Rectangle(rect.X, rect.Y - lift, rect.Width, rect.Height);
            _kit.Panel(CardFrames[index % CardFrames.Length], drawRect, Color.White);
            IllustratedUiKit.ReadingSurface(drawRect, 18f, 18f, 22f);
        }
        else if (Raylib.IsWindowReady())
        {
            (drawRect, _, parallax) = CardDeckRenderer.DrawCardSurface(new TactileCardSpec(
                CardId: texts.CardId,
                Rect: rect,
                Fill: Theme.Panel,
                Border: hover ? accent : accent.WithAlpha(0.55f),
                Biome: null,
                IsHovered: hover,
                IsPressed: hover && Input.Down,
                IsSelected: false,
                IsHinted: false,
                IsEliminated: false,
                IsCollectibleFoil: hover && !comfort,
                Alpha: 1f,
                CornerRadiusPx: 20f,
                BorderWidth: hover ? 4.2f : 3f,
                Time: comfort ? 0f : Time));

            Raylib.DrawRectangleRounded(
                new Rectangle(drawRect.X + 8, drawRect.Y + 8, drawRect.Width - 16, 128),
                0.18f,
                10,
                accent.WithAlpha(0.15f));
        }

        var cx = drawRect.X + (drawRect.Width * 0.5f);
        var avatarCenter = new Vector2(cx, drawRect.Y + 88f);
        if (!_avatars.DrawAvatar(profile.AvatarKey, avatarCenter, 112f, selected: hover))
        {
            if (Raylib.IsWindowReady())
                CardDeckRenderer.DrawIllustratedMedallion(profile.AvatarKey, avatarCenter, 114f, accent, parallax, hover && !comfort ? Time : 0f);
        }

        if (Raylib.IsWindowReady())
        {
            Text.DrawCentered(profile.Name, cx, drawRect.Y + 174f, 29f, ToonPalette.ReadText, bold: true);

            var badge = new Rectangle(drawRect.X + 22, drawRect.Y + 204, drawRect.Width - 44, 38);
            if (IsIllustrated)
                _kit.Panel("ui_frame_card_inset_cream", badge, Color.White);
            else
                Shapes.DrawCard(badge, accent.WithAlpha(0.20f), accent.WithAlpha(0.5f), 0.45f, 1.5f, shadow: false);
            Text.DrawInRect(texts.ChildTitle, badge, 16.5f, ToonPalette.ReadText, bold: true);

            var statsY = drawRect.Y + 276f;
            Shapes.DrawStar(new Vector2(drawRect.X + 52, statsY), 15f, Theme.Yellow);
            Text.Draw(texts.Stars, drawRect.X + 74, statsY - 12, 22f, ToonPalette.ReadText, bold: true);

            var stickerPill = new Rectangle(drawRect.X + 126, statsY - 16, 118, 32);
            Shapes.DrawCard(stickerPill, ToonPalette.ReadBackground, Theme.Orange.WithAlpha(0.6f), 0.5f, 1.5f, shadow: false);
            Text.DrawInRect(texts.Stickers, stickerPill, 15.5f, ToonPalette.ReadText, bold: true);

            var ctaRect = new Rectangle(drawRect.X + 26, drawRect.Y + drawRect.Height - 62, drawRect.Width - 52, 44);
            var ctaText = profile.PlacementCompleted ? "Brincar!" : "Boas-vindas!";
            if (IsIllustrated)
            {
                _kit.Panel(hover ? "ui_btn_option_teal_active" : "ui_btn_wood_blue_idle", ctaRect, Color.White, ctaRect.Height / 42f);
                IllustratedUiKit.Centered(ctaText, ctaRect, 19.5f, Color.White, bold: true);
            }
            else
            {
                var ctaCol = hover ? Theme.Green : Theme.Primary;
                Shapes.DrawCard(ctaRect, ctaCol, ctaCol.Darken(0.18f), 0.4f, 2f, shadow: false);
                Text.DrawInRect(ctaText, ctaRect, 20f, Color.White, bold: true);
            }
        }

        return keyActivated || Input.ClickedIn(rect);
    }

    private void DrawFooter()
    {
        if (!Raylib.IsWindowReady())
            return;

        if (IsIllustrated)
            Raylib.DrawRectangleRounded(new Rectangle(498f, 693f, 284f, 23f), 0.9f, 8, ToonPalette.ReadBackground.WithAlpha(0.9f));
        BrandFooter.Draw(lightText: false, rightAligned: false, y: 704f);
    }

    private void OpenProfile(ChildProfile profile)
    {
        Services.Sfx.Play(SfxId.Click);
        Services.SelectProfile(profile);
        Services.Speech.Speak($"Oi, {profile.Name}! Que bom te ver!", interrupt: true);

        if (!profile.PlacementCompleted)
        {
            LoadingTransitionScene.Go(
                Services,
                () => new PlacementScene(Services),
                profile.Triage?.FavoriteTheme ?? WorldTheme.Praia,
                $"Preparando a aventura de {profile.Name}...",
                "placement");
        }
        else
        {
            LoadingTransitionScene.Go(
                Services,
                () => new WorldMapScene(Services),
                profile.Triage?.FavoriteTheme ?? WorldTheme.Praia,
                $"Viajando para o mapa do Brasil com {profile.Name}...",
                "general");
        }
    }
}
