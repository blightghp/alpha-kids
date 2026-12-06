using System.Globalization;
using System.Numerics;
using AlphaKids.Domain.Art;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Animation;
using AlphaKids.Game.Art;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.Scenes;

/// <summary>
/// Friendly child profile creation flow:
/// name input (physical keyboard + optional on-screen A–Z keys) and avatar picker (8 Brazilian animals).
/// </summary>
public sealed class CreateProfileScene(GameServices services) : Scene(services)
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private static readonly string[] KeyboardRow1 = ["A", "B", "C", "D", "E", "F", "G", "H", "I", "J", "K", "L", "M"];
    private static readonly string[] KeyboardRow2 = ["N", "O", "P", "Q", "R", "S", "T", "U", "V", "W", "X", "Y", "Z"];

    private string _name = "";
    private string _selectedAvatar = ArtKeys.Avatars[0];
    private float _avatarBounce = 1f;
    private bool _created;

    public override SubtitleDockMode SubtitleDock => SubtitleDockMode.TopCenter;

    public override void Enter()
    {
        _name = "";
        _selectedAvatar = ArtKeys.Avatars[0];
        _avatarBounce = 1f;
        _created = false;
        Services.Speech.Speak("Qual é o seu nome? Digite o nome e escolha um amigo brasileiro!", interrupt: true);
    }

    public override void Exit()
    {
        Services.Speech.Stop();
    }

    protected override void OnUpdate(float dt)
    {
        if (_created) return;

        if (Input.KeyPressed(KeyboardKey.Enter) && IsNameValid)
            CreateAndStart();
    }

    protected override void OnDraw()
    {
        WorldBackgrounds.Draw(Services.ActivePreferredTheme, Time);
        Raylib.DrawRectangle(0, 0, VirtualScreen.Width, VirtualScreen.Height, Theme.Background.WithAlpha(0.84f));

        // Top Bar
        if (Widgets.BackButton(new Vector2(58, 54)))
        {
            Services.Sfx.Play(SfxId.Click);
            Services.Scenes.Go(new ProfileSelectScene(Services));
            return;
        }

        Text.Draw("Nova Criança", 112, 34, 40f, Theme.PrimaryDark, bold: true);

        var muted = !Services.Speech.Enabled;
        if (Widgets.SpeakerButton(new Vector2(1216, 54), 32, Services.Speech.IsSpeaking, Time, muted: muted))
        {
            Services.Sfx.Play(SfxId.Click);
            if (muted) Services.ToggleNarration();
            Services.Speech.Speak("Digite o nome da criança e escolha um amigo para começar a aventura!", interrupt: true);
        }

        // Left Column: Lalá + Name input + compact clickable A–Z letter strip
        DrawNamePanel();

        // Right Column: 8 Brazilian animal avatars (4×2 grid)
        DrawAvatarPanel();

        // Bottom Primary CTA button
        var ctaRect = new Rectangle(425, 616, 430, 82);
        if (Widgets.Button(ctaRect, "Começar Aventura!", Theme.Green, Color.White, fontSize: 32f, enabled: IsNameValid))
            CreateAndStart();
    }

    private bool IsNameValid => !string.IsNullOrWhiteSpace(_name);

    private void DrawNamePanel()
    {
        var panel = new Rectangle(46, 114, 604, 480);
        Shapes.DrawCard(panel, Theme.Panel, Theme.Primary.WithAlpha(0.35f), 0.10f, 3f, shadow: true);

        // Lalá + warm speech prompt
        var mood = Services.Speech.IsSpeaking ? MascotMood.Talking : MascotMood.Happy;
        MascotRenderer.Draw(new Vector2(126, 200), 0.82f, mood, Time);

        var bubble = new Rectangle(200, 140, 424, 92);
        Shapes.DrawSpeechBubble(bubble, new Vector2(178, 194), Theme.Background, Theme.Primary);
        Text.DrawWrapped(
            "Como você se chama?\nDigite o nome da criança:",
            new Vector2(bubble.X + 20, bubble.Y + 14),
            bubble.Width - 40,
            22f,
            Theme.Text,
            bold: true,
            lineSpacing: 1.3f);

        // Main TextInput (supports physical keyboard + accents + backspace)
        var inputRect = new Rectangle(76, 254, 544, 72);
        _name = Widgets.TextInput(inputRect, _name, "Digite seu nome...", maxLength: 16, time: Time, active: true);

        Text.Draw("Digite no teclado ou toque nas letras:", 78, 342, 18f, Theme.TextSoft);

        // Clean compact on-screen A–Z keyboard strip for touch / mouse-only kids
        DrawKeyRow(KeyboardRow1, 74, 376, 39f, 44f, 4f);
        DrawKeyRow(KeyboardRow2, 74, 430, 39f, 44f, 4f);

        // Space + Backspace buttons
        if (Widgets.Button(new Rectangle(74, 486, 260, 50), "Espaço", Theme.Background, Theme.Text, fontSize: 20f))
            AppendKey(" ");

        if (Widgets.Button(new Rectangle(350, 486, 268, 50), "Apagar", Theme.Orange, Color.White, fontSize: 20f, enabled: _name.Length > 0))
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
            if (Widgets.Button(rect, keys[i], Theme.Background, Theme.PrimaryDark, fontSize: 20f))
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

        // Format nicely: capitalize first letter and letters after space
        var isWordStart = _name.Length == 0 || _name[^1] == ' ';
        _name += isWordStart ? key.ToUpper(PtBr) : key.ToLower(PtBr);
    }

    private void DrawAvatarPanel()
    {
        var panel = new Rectangle(674, 114, 560, 480);
        Shapes.DrawCard(panel, Theme.Panel, Theme.Orange.WithAlpha(0.45f), 0.10f, 3f, shadow: true);

        Text.Draw("Escolha seu amigo:", 704, 138, 28f, Theme.PrimaryDark, bold: true);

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
            var hover = Input.IsHover(rect);
            var scale = selected ? 0.92f + (0.12f * _avatarBounce) : hover ? 1.03f : 1f;
            var drawW = rect.Width * scale;
            var drawH = rect.Height * scale;
            var drawRect = new Rectangle(
                rect.X + ((rect.Width - drawW) * 0.5f),
                rect.Y + ((rect.Height - drawH) * 0.5f),
                drawW,
                drawH);

            var bg = selected ? Theme.Yellow.WithAlpha(0.24f) : Theme.Background;
            var border = selected ? Theme.Orange : hover ? Theme.Primary : Theme.Gray.WithAlpha(0.55f);
            Shapes.DrawCard(drawRect, bg, border, 0.18f, selected ? 4f : 2f, shadow: selected || hover);

            var iconCenter = new Vector2(drawRect.X + (drawRect.Width * 0.5f), drawRect.Y + 64f);
            IconLibrary.Draw(key, iconCenter, 84f, selected ? Time : 0f);

            Text.DrawCentered(
                AvatarLabel(key),
                drawRect.X + (drawRect.Width * 0.5f),
                drawRect.Y + drawRect.Height - 28f,
                17f,
                Theme.Text,
                bold: selected);

            if (selected)
            {
                var badgeCenter = new Vector2(drawRect.X + drawRect.Width - 18f, drawRect.Y + 18f);
                Raylib.DrawCircleV(badgeCenter, 14f, Theme.Green);
                Shapes.DrawCheck(badgeCenter, 16f, Color.White);
            }

            if (Input.ClickedIn(rect))
            {
                _selectedAvatar = key;
                _avatarBounce = 0f;
                Timeline.Tween(0.35f, t => _avatarBounce = t, Easing.OutBack);
                Services.Sfx.Play(SfxId.Pop);
                Particles.BurstSparkles(iconCenter, Theme.Yellow, 10, 80f);
                Services.Speech.Speak(AvatarLabel(key), interrupt: true);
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

    private static string AvatarLabel(string avatarKey) => avatarKey switch
    {
        "avatar_arara" => "Arara",
        "avatar_tucano" => "Tucano",
        "avatar_onca" => "Onça",
        "avatar_boto" => "Boto",
        "avatar_mico" => "Mico",
        "avatar_tatu" => "Tatu",
        "avatar_capivara" => "Capivara",
        "avatar_jabuti" => "Jabuti",
        _ => "Amigo",
    };
}
