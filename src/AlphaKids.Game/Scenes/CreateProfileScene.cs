using System.Globalization;
using System.Numerics;
using AlphaKids.Domain.Art;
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
/// Friendly child profile creation flow:
/// name input (physical keyboard + on-screen A–Z keys) and avatar picker using the 8 illustrated child
/// avatars (PR-UI-04: Caio, Bia, Lucas, Tainá, Pedro, Mariana, Yumi e Léo) over <c>ui_universal</c>,
/// preserving 100% compatibility with legacy avatar keys and vector fallback without private art.
/// </summary>
public sealed class CreateProfileScene(GameServices services, bool illustratedArt = true) : Scene(services), IPaintedBackdropScene
{
    private readonly StageGuide _guide = new();

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly Color HeadingNavy = new(33, 56, 82, 255);

    private static readonly string[] KeyboardRow1 = ["A", "B", "C", "D", "E", "F", "G", "H", "I", "J", "K", "L", "M"];
    private static readonly string[] KeyboardRow2 = ["N", "O", "P", "Q", "R", "S", "T", "U", "V", "W", "X", "Y", "Z"];

    private readonly IllustratedUiKit _kit = new(
        services.ToonAtlases,
        "ui_frame_topbar_parchment", "ui_btn_round_rope_back_idle", "ui_frame_panel_parchment_rope",
        "ui_frame_card_inset_cream", "ui_btn_option_wood_idle", "ui_btn_wood_orange_idle",
        "ui_btn_rope_green_wide_idle");
    private readonly AvatarAtlasKit _avatars = new(services.ToonAtlases);
    private readonly bool _illustratedArt = illustratedArt;

    private string _name = "";
    private string _selectedAvatar = ArtKeys.Avatars[0];
    private float _avatarBounce = 1f;
    private bool _created;

    public override SubtitleDockMode SubtitleDock => SubtitleDockMode.BottomCenter;

    public override SubtitleSafeBand? SubtitleSafeArea =>
        new(870f, 614f, 376f, 80f, GrowUpward: false, MaxLines: 2);

    internal bool IsIllustrated => _illustratedArt && _kit.IsAvailable;
    internal bool HasIllustratedAvatars => _illustratedArt && _avatars.IsAvailable;
    internal string NameForTest => _name;
    internal string SelectedAvatarForTest => _selectedAvatar;

    public override void Enter()
    {
        _name = "";
        _selectedAvatar = ArtKeys.Avatars[0];
        _avatarBounce = 1f;
        _created = false;
        PrepareArt();
        Services.Speech.Speak("Qual é o seu nome? Digite o nome e escolha seu avatar para começar!", interrupt: true);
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
        if (_created) return;

        if (Input.KeyPressed(KeyboardKey.Escape))
        {
            Services.Sfx.Play(SfxId.Click);
            Services.Scenes.Go(new ProfileSelectScene(Services));
            return;
        }

        if (!KeyboardFocusNav.IsKeyboardMode && Input.KeyPressed(KeyboardKey.Enter) && IsNameValid)
            CreateAndStart();
    }

    protected override void OnDraw()
    {
        // Sem janela (testes) os desenhos são no-op, mas os controles continuam registrados e clicáveis
        var comfort = Services.QualityManager.ActiveProfile.VisualComfortModeActive;
        if (Raylib.IsWindowReady())
        {
            Services.Backdrop.Draw(Services.ActivePreferredTheme, Services.QualityManager.ActiveProfile, comfort ? 0f : Time);
            Raylib.DrawRectangle(
                0,
                0,
                VirtualScreen.Width,
                VirtualScreen.Height,
                Theme.Background.WithAlpha(IsIllustrated ? 0.36f : 0.84f));
        }

        if (IsIllustrated)
            _kit.Panel("ui_frame_topbar_parchment", new Rectangle(0f, 0f, VirtualScreen.Width, 92f), Color.White);

        // Top Bar
        var backCenter = new Vector2(58, 48);
        var back = IsIllustrated
            ? _kit.RoundButton(backCenter, 31f, "ui_btn_round_rope_back_idle")
            : Widgets.BackButton(backCenter);

        if (back)
        {
            Services.Sfx.Play(SfxId.Click);
            Services.Scenes.Go(new ProfileSelectScene(Services));
            return;
        }

        IllustratedUiKit.Label("Nova Criança", 112, 28, 38f, IsIllustrated ? HeadingNavy : Theme.PrimaryDark, bold: true);

        var muted = !Services.Speech.Enabled;
        if (Widgets.SpeakerButton(new Vector2(1216, 48), 30, Services.Speech.IsSpeaking, comfort ? 0f : Time, muted: muted))
        {
            Services.Sfx.Play(SfxId.Click);
            if (muted) Services.ToggleNarration();
            Services.Speech.Speak("Digite o nome da criança e escolha seu avatar para começar a aventura!", interrupt: true);
        }

        DrawNamePanel(comfort);
        DrawAvatarPanel(comfort);

        // Bottom Primary CTA button
        var ctaRect = new Rectangle(425, 616, 430, 80);
        var ctaClicked = IsIllustrated
            ? IsNameValid && _kit.Button(ctaRect, "ui_btn_rope_green_wide_idle", "Começar Aventura!", 30f, ToonPalette.ReadText)
            : Widgets.Button(ctaRect, "Começar Aventura!", Theme.Green, Color.White, fontSize: 32f, enabled: IsNameValid);
        if (IsIllustrated && !IsNameValid)
        {
            KeyboardFocusNav.RegisterRect(ctaRect, enabled: false, out _); // guarda o lugar: os índices não andam
            _kit.Panel("ui_btn_option_wood_idle", ctaRect, new Color((byte)200, (byte)195, (byte)190, (byte)220), ctaRect.Height / 42f);
            IllustratedUiKit.Centered("Começar Aventura!", ctaRect, 28f, Theme.TextSoft, bold: true);
        }

        if (ctaClicked)
            CreateAndStart();
    }

    private bool IsNameValid => !string.IsNullOrWhiteSpace(_name);

    private void DrawNamePanel(bool comfort)
    {
        var panel = new Rectangle(46, 114, 604, 480);
        if (IsIllustrated)
        {
            _kit.Panel("ui_frame_panel_parchment_rope", panel, Color.White);
            IllustratedUiKit.ReadingSurface(panel, 22f, 20f, 26f);
        }
        else if (Raylib.IsWindowReady())
        {
            Shapes.DrawCard(panel, Theme.Panel, Theme.Primary.WithAlpha(0.35f), 0.10f, 3f, shadow: true);
        }

        if (Raylib.IsWindowReady())
        {
            var mood = Services.Speech.IsSpeaking ? MascotMood.Talking : MascotMood.Happy;
            if (!_guide.TryShow(Services, new Vector2(126, 200), 0.82f, mood, Time))
                MascotRenderer.Draw(new Vector2(126, 200), 0.82f, mood, comfort ? 0f : Time);

            var bubble = new Rectangle(200, 140, 424, 92);
            ToonZoneA.SpeechBalloon(
                bubble,
                new Vector2(172, 194),
                "Como você se chama?\nDigite o nome da criança:",
                fontSize: 21f);

        }

        var inputRect = new Rectangle(76, 254, 544, 72);
        _name = Widgets.TextInput(inputRect, _name, "Digite seu nome...", maxLength: 16, time: comfort ? 0f : Time, active: true);
        Text.Draw("Digite no teclado ou toque nas letras:", 78, 342, 18f, Theme.TextSoft);

        DrawKeyRow(KeyboardRow1, 74, 376, 39f, 44f, 4f);
        DrawKeyRow(KeyboardRow2, 74, 430, 39f, 44f, 4f);

        var spaceRect = new Rectangle(74, 486, 260, 50);
        var spaceClicked = IsIllustrated
            ? _kit.Button(spaceRect, "ui_btn_option_wood_idle", "Espaço", 19f, ToonPalette.ReadText)
            : Widgets.Button(spaceRect, "Espaço", Theme.Background, Theme.Text, fontSize: 20f);
        if (spaceClicked)
            AppendKey(" ");

        var delRect = new Rectangle(350, 486, 268, 50);
        var delClicked = IsIllustrated
            ? _name.Length > 0 && _kit.Button(delRect, "ui_btn_wood_orange_idle", "Apagar", 19f, Color.White, shadow: true)
            : Widgets.Button(delRect, "Apagar", Theme.Orange, Color.White, fontSize: 20f, enabled: _name.Length > 0);
        if (IsIllustrated && _name.Length == 0)
        {
            KeyboardFocusNav.RegisterRect(delRect, enabled: false, out _); // guarda o lugar: o foco não cai no avatar
            _kit.Panel("ui_btn_option_wood_idle", delRect, new Color((byte)200, (byte)195, (byte)190, (byte)210), delRect.Height / 42f);
            IllustratedUiKit.Centered("Apagar", delRect, 19f, Theme.TextSoft, bold: true);
        }

        if (delClicked)
        {
            Services.Sfx.Play(SfxId.Click);
            _name = _name[..^1];
        }
    }

    private void DrawKeyRow(string[] keys, float startX, float y, float keyW, float keyH, float gap)
    {
        for (var i = 0; i < keys.Length; i++)
        {
            var rect = new Rectangle(startX + (i * (keyW + gap)), y, keyW, keyH);
            var clicked = IsIllustrated
                ? _kit.Button(rect, "ui_frame_card_inset_cream", keys[i], 19f, ToonPalette.ReadText)
                : Widgets.Button(rect, keys[i], Theme.Background, Theme.PrimaryDark, fontSize: 20f);
            if (clicked)
                AppendKey(keys[i]);
        }
    }

    private void AppendKey(string key)
    {
        if (_name.Length >= 16) return;
        Services.Sfx.Play(SfxId.Click);
        if (key == " ")
        {
            if (_name.Length > 0 && _name[^1] != ' ') _name += " ";
            return;
        }

        var isWordStart = _name.Length == 0 || _name[^1] == ' ';
        _name += isWordStart ? key.ToUpper(PtBr) : key.ToLower(PtBr);
    }

    private void DrawAvatarPanel(bool comfort)
    {
        var panel = new Rectangle(674, 114, 560, 480);
        if (IsIllustrated)
        {
            _kit.Panel("ui_frame_panel_parchment_rope", panel, Color.White);
            IllustratedUiKit.ReadingSurface(panel, 22f, 20f, 26f);
        }
        else if (Raylib.IsWindowReady())
        {
            Shapes.DrawCard(panel, Theme.Panel, Theme.Orange.WithAlpha(0.45f), 0.10f, 3f, shadow: true);
        }

        IllustratedUiKit.Label(
            HasIllustratedAvatars ? "Escolha seu avatar:" : "Escolha seu amigo:",
            704,
            138,
            26f,
            IsIllustrated ? HeadingNavy : Theme.PrimaryDark,
            bold: true);

        const int cols = 4;
        const float cellW = 120f;
        const float cellH = 176f;
        const float gapX = 14f;
        const float gapY = 18f;
        const float startX = 696f;
        const float startY = 194f;

        for (var i = 0; i < ArtKeys.Avatars.Count; i++)
        {
            var key = ArtKeys.Avatars[i];
            var col = i % cols;
            var row = i / cols;
            var rect = new Rectangle(startX + (col * (cellW + gapX)), startY + (row * (cellH + gapY)), cellW, cellH);

            var selected = key == _selectedAvatar;
            var keyActivated = KeyboardFocusNav.RegisterRect(rect, enabled: true, out var keyFocused);
            var hover = Input.IsHover(rect) || keyFocused;
            var scale = comfort ? 1f : selected ? 0.94f + (0.08f * _avatarBounce) : hover ? 1.03f : 1f;
            var drawW = rect.Width * scale;
            var drawH = rect.Height * scale;
            var drawRect = new Rectangle(
                rect.X + ((rect.Width - drawW) * 0.5f),
                rect.Y + ((rect.Height - drawH) * 0.5f),
                drawW,
                drawH);

            if (IsIllustrated)
            {
                _kit.Panel("ui_frame_card_inset_cream", drawRect, Color.White);
            }
            else if (Raylib.IsWindowReady())
            {
                var bg = selected ? Theme.Yellow.WithAlpha(0.24f) : Theme.Background;
                var border = selected ? Theme.Orange : hover ? Theme.Primary : Theme.Gray.WithAlpha(0.55f);
                Shapes.DrawCard(drawRect, bg, border, 0.18f, selected ? 4f : 2f, shadow: selected || hover);
            }

            var iconCenter = new Vector2(drawRect.X + (drawRect.Width * 0.5f), drawRect.Y + 68f);
            if (!_avatars.DrawAvatar(key, iconCenter, 96f, selected: selected || hover))
            {
                if (Raylib.IsWindowReady())
                    IconLibrary.Draw(key, iconCenter, 84f, selected && !comfort ? Time : 0f);
            }

            var label = AvatarAtlasKit.DisplayNameFor(key, HasIllustratedAvatars);
            if (Raylib.IsWindowReady())
            {
                Text.DrawCentered(label, drawRect.X + (drawRect.Width * 0.5f), drawRect.Y + drawRect.Height - 26f, 17f, ToonPalette.ReadText, bold: selected);

                if (selected)
                {
                    var badgeCenter = new Vector2(drawRect.X + drawRect.Width - 18f, drawRect.Y + 18f);
                    Raylib.DrawCircleV(badgeCenter, 13f, Theme.Green);
                    Shapes.DrawCheck(badgeCenter, 15f, Color.White);
                }
            }

            if (keyActivated || Input.ClickedIn(rect))
            {
                _selectedAvatar = key;
                _avatarBounce = comfort ? 1f : 0f;
                if (!comfort)
                    Timeline.Tween(0.35f, t => _avatarBounce = t, Easing.OutBack);
                Services.Sfx.Play(SfxId.Pop);
                if (!comfort)
                    Particles.BurstSparkles(iconCenter, Theme.Yellow, 10, 80f);
                Services.Speech.Speak(label, interrupt: true);
            }
        }
    }

    private void CreateAndStart()
    {
        if (_created || !IsNameValid) return;
        _created = true;

        var trimmed = _name.Trim();
        var profile = Services.App.Profiles.Create(trimmed, _selectedAvatar);
        Services.SelectProfile(profile);
        Services.Sfx.Play(SfxId.Sparkle);
        Services.Scenes.Go(new PlacementScene(Services));
    }
}
