using System.Numerics;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Art;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.Scenes;

/// <summary>
/// Profile selection hub ("Quem vai brincar hoje?").
/// Displays saved child profiles with avatar, reading level badge, stars and stickers,
/// plus buttons to create a new child, toggle music, or enter the Educator Panel via parental gate.
/// </summary>
public sealed class ProfileSelectScene(GameServices services) : Scene(services)
{
    private const int ProfilesPerPage = 4;

    private IReadOnlyList<ChildProfile> _profiles = [];

    // Textos de cada cartão, montados uma vez por visita à tela (0 B por quadro)
    private readonly Dictionary<ChildProfile, (string CardId, string Stars, string Stickers)> _cardTexts =
        new(ReferenceEqualityComparer.Instance);
    private int _page;
    private string? _notice;
    private float _noticeTimer;

    public override SubtitleDockMode SubtitleDock => SubtitleDockMode.TopCenter;

    public override void Enter()
    {
        _profiles = Services.App.Profiles.ListProfiles();
        _cardTexts.Clear();
        _page = 0;
        _notice = null;
        _noticeTimer = 0f;
        Services.Sfx.SetMusicTheme(Services.ActivePreferredTheme);

        if (_profiles.Count == 0)
            Services.Speech.Speak("Olá! Eu sou a Lalá! Vamos criar o primeiro perfil para começar a brincar?", interrupt: true);
        else
            Services.Speech.Speak("Quem vai brincar hoje? Toque no seu perfil!", interrupt: true);
    }

    public override void Exit()
    {
        Services.Speech.Stop();
    }

    protected override void OnUpdate(float dt)
    {
        if (_noticeTimer > 0f)
        {
            _noticeTimer -= dt;
            if (_noticeTimer <= 0f) _notice = null;
        }
    }

    protected override void OnDraw()
    {
        WorldBackgrounds.Draw(Services.ActivePreferredTheme, Time);

        // Soft cream veil so cards stay super readable (dyslexia-friendly contrast)
        Raylib.DrawRectangle(0, 0, VirtualScreen.Width, VirtualScreen.Height, Theme.Background.WithAlpha(0.76f));

        DrawHeaderBar();

        if (_profiles.Count == 0)
            DrawEmptyWelcome();
        else
            DrawProfileGrid();

        if (!string.IsNullOrEmpty(_notice))
        {
            var toast = new Rectangle(370, 646, 540, 52);
            Shapes.DrawCard(toast, Theme.Panel, Theme.Orange, 0.4f, 3f, shadow: true);
            Text.DrawInRect(_notice, toast, 20f, Theme.Text, bold: true);
        }
    }

    private void DrawHeaderBar()
    {
        // Back to Title Menu button
        if (Widgets.BackButton(new Vector2(48, 56)))
        {
            Services.Sfx.Play(SfxId.Click);
            Services.Scenes.Go(new SplashScene(Services));
            return;
        }

        // Speaker button
        var muted = !Services.Speech.Enabled;
        if (Widgets.SpeakerButton(new Vector2(126, 56), 28, Services.Speech.IsSpeaking, Time, muted: muted))
        {
            Services.Sfx.Play(SfxId.Click);
            if (muted) Services.ToggleNarration();
            var msg = _profiles.Count == 0
                ? "Olá! Eu sou a Lalá! Toque em Nova Criança para começar!"
                : "Quem vai brincar hoje? Escolha seu perfil ou crie uma nova criança!";
            Services.Speech.Speak(msg, interrupt: true);
        }

        Text.DrawDisplayCentered("Quem vai brincar hoje?", new Vector2(404, 56), 42f, Theme.PrimaryDark);

        // Compact brand pill in upper-right-center
        BrandLogoRenderer.DrawCompactLogo(new Vector2(746, 54), 0.90f, Time);

        // Audio / Music toggle button
        var musicLabel = Services.Sfx.MusicEnabled ? "Música: ON" : "Música: OFF";
        var musicCol = Services.Sfx.MusicEnabled ? Theme.Sea : Theme.Gray;
        if (Widgets.Button(new Rectangle(872, 26, 178, 56), musicLabel, musicCol, Color.White, fontSize: 20f))
        {
            Services.ToggleMusic();
            Services.Sfx.Play(SfxId.Click);
        }

        // Educator button (protected by Parental Gate)
        if (Widgets.Button(new Rectangle(1066, 26, 184, 56), "Educador", Theme.Purple, Color.White, fontSize: 22f))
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

    // Fora do desenho: a lambda capturando um local criava um objeto a cada quadro do cabeçalho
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
        Shapes.DrawCard(card, Theme.Panel, Theme.Primary.WithAlpha(0.35f), 0.12f, 3.5f, shadow: true);

        var mood = Services.Speech.IsSpeaking ? MascotMood.Talking : MascotMood.Happy;
        MascotRenderer.Draw(new Vector2(360, 365), 1.45f, mood, Time);

        var bubble = new Rectangle(495, 195, 535, 178);
        Shapes.DrawSpeechBubble(bubble, new Vector2(455, 315), Theme.Background, Theme.Primary);
        Text.DrawWrapped(
            "Olá! Eu sou a Lalá, a arara-azul!\nVamos criar o primeiro perfil para começar nossa aventura pelo Brasil!",
            new Vector2(bubble.X + 26, bubble.Y + 26),
            bubble.Width - 52,
            25f,
            Theme.Text,
            bold: true,
            lineSpacing: 1.38f);

        if (Widgets.Button(new Rectangle(520, 430, 440, 96), "+ Nova Criança", Theme.Green, Color.White, fontSize: 34f))
        {
            Services.Sfx.Play(SfxId.Click);
            Services.Scenes.Go(new WelcomeOnboardingScene(Services));
        }

        BrandFooter.Draw(lightText: false, rightAligned: false, y: 704f);
    }

    private void DrawProfileGrid()
    {
        var totalPages = Math.Max(1, (_profiles.Count + ProfilesPerPage - 1) / ProfilesPerPage);
        _page = Math.Clamp(_page, 0, totalPages - 1);

        var start = _page * ProfilesPerPage;
        var count = Math.Min(ProfilesPerPage, _profiles.Count - start);

        const float cardW = 266f;
        const float cardH = 376f;
        const float gap = 26f;
        var totalW = (count * cardW) + ((count - 1) * gap);
        var startX = (VirtualScreen.Width - totalW) * 0.5f;
        const float startY = 148f;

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
            if (Widgets.Button(new Rectangle(46, 312, 56, 68), "<", Theme.Panel, Theme.Text, fontSize: 28f, enabled: _page > 0))
            {
                Services.Sfx.Play(SfxId.Click);
                _page--;
            }

            if (Widgets.Button(new Rectangle(1178, 312, 56, 68), ">", Theme.Panel, Theme.Text, fontSize: 28f, enabled: _page < totalPages - 1))
            {
                Services.Sfx.Play(SfxId.Click);
                _page++;
            }

            Text.DrawCentered($"Página {_page + 1} de {totalPages}", 640f, 546f, 20f, Theme.TextSoft, bold: true);
        }

        // Friendly Lalá in bottom-left + Big "+ Nova Criança" CTA centered at bottom
        var mood = Services.Speech.IsSpeaking ? MascotMood.Talking : MascotMood.Idle;
        MascotRenderer.Draw(new Vector2(106, 636), 0.78f, mood, Time);

        if (Widgets.Button(new Rectangle(450, 566, 380, 82), "+ Nova Criança", Theme.Green, Color.White, fontSize: 30f))
        {
            Services.Sfx.Play(SfxId.Click);
            Services.Scenes.Go(new WelcomeOnboardingScene(Services));
        }

        BrandFooter.Draw(lightText: false, rightAligned: false, y: 704f);
    }

    private bool DrawProfileCard(Rectangle rect, ChildProfile profile, int index)
    {
        var hover = Input.IsHover(rect);
        var accent = Theme.Playful[index % Theme.Playful.Length];
        if (!_cardTexts.TryGetValue(profile, out var texts))
            _cardTexts[profile] = texts = ($"profile_{profile.Id}", $"{profile.Stars}", $"{profile.Stickers.Count}/24 fig.");

        var (drawRect, _, parallax) = CardDeckRenderer.DrawCardSurface(new TactileCardSpec(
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
            IsCollectibleFoil: hover,
            Alpha: 1f,
            CornerRadiusPx: 20f,
            BorderWidth: hover ? 4.2f : 3f,
            Time: Time));

        // Decorative colored header band
        Raylib.DrawRectangleRounded(
            new Rectangle(drawRect.X + 8, drawRect.Y + 8, drawRect.Width - 16, 128),
            0.18f,
            10,
            accent.WithAlpha(0.15f));

        // Avatar medallion with 3D parallax & Retained GPU Illustration Cache
        var cx = drawRect.X + (drawRect.Width * 0.5f);
        var avatarCenter = new Vector2(cx, drawRect.Y + 86f);
        CardDeckRenderer.DrawIllustratedMedallion(profile.AvatarKey, avatarCenter, 114f, accent, parallax, hover ? Time : 0f);

        // Child Name
        Text.DrawCentered(profile.Name, cx, drawRect.Y + 174f, 30f, Theme.Text, bold: true);

        // Reading level badge
        var badge = new Rectangle(drawRect.X + 18, drawRect.Y + 204, drawRect.Width - 36, 40);
        Shapes.DrawCard(badge, accent.WithAlpha(0.20f), accent.WithAlpha(0.5f), 0.45f, 1.5f, shadow: false);
        Text.DrawInRect(profile.Level.ChildTitle(), badge, 17f, Theme.Text, bold: true);

        // Stats row: Stars + Stickers
        var statsY = drawRect.Y + 276f;
        Shapes.DrawStar(new Vector2(drawRect.X + 54, statsY), 16f, Theme.Yellow);
        Text.Draw(texts.Stars, drawRect.X + 78, statsY - 12, 22f, Theme.Text, bold: true);

        var stickerPill = new Rectangle(drawRect.X + 132, statsY - 16, 116, 32);
        Shapes.DrawCard(stickerPill, Theme.Background, Theme.Orange.WithAlpha(0.6f), 0.5f, 1.5f, shadow: false);
        Text.DrawInRect(texts.Stickers, stickerPill, 16f, Theme.Text, bold: true);

        // Action prompt pill at card bottom
        var ctaRect = new Rectangle(drawRect.X + 26, drawRect.Y + drawRect.Height - 58, drawRect.Width - 52, 42);
        var ctaText = profile.PlacementCompleted ? "Brincar!" : "Boas-vindas!";
        var ctaCol = hover ? Theme.Green : Theme.Primary;
        Shapes.DrawCard(ctaRect, ctaCol, ctaCol.Darken(0.18f), 0.4f, 2f, shadow: false);
        Text.DrawInRect(ctaText, ctaRect, 20f, Color.White, bold: true);

        return Input.ClickedIn(rect);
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
