using System.Numerics;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Simulation;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.Scenes;

/// <summary>
/// Educator-facing accessibility, natural 3-voice narration, audio, and graphics quality settings screen.
/// Configures dyslexia-friendly typography (bastão vs lowercase, always-on syllable colours),
/// narration ON/OFF toggle, 3 natural youthful pt-BR voice personas with live preview,
/// calibrated fluent speaking pace, session length, graphics LOD tier, and SFX/music volumes.
/// </summary>
public sealed class SettingsScene(GameServices services) : Scene(services)
{
    private static readonly int[] SessionLengthOptions = [6, 8, 10, 12];
    private static readonly string[] PreviewSyllables = ["BA", "NA", "NA"];

    private readonly VariationalSpring1D[] _voiceCardLift =
    [
        new(0f, frequencyHz: 6.5f, dampingRatio: 0.62f),
        new(0f, frequencyHz: 6.5f, dampingRatio: 0.62f),
        new(0f, frequencyHz: 6.5f, dampingRatio: 0.62f),
    ];

    private ChildProfile? _profile;
    private bool _savedFlash;
    private float _savedFlashTimer;

    public override void Enter()
    {
        _profile = Services.CurrentProfile;
        if (_profile is null)
        {
            Services.Scenes.Go(new ProfileSelectScene(Services));
            return;
        }

        _savedFlash = false;
        _savedFlashTimer = 0f;
        Services.ApplySettings(_profile.Settings);
    }

    protected override void OnUpdate(float dt)
    {
        if (_savedFlashTimer > 0f)
        {
            _savedFlashTimer -= dt;
            if (_savedFlashTimer <= 0f) _savedFlash = false;
        }

        for (var i = 0; i < _voiceCardLift.Length; i++)
            _voiceCardLift[i].Step(dt);

        if (Input.KeyPressed(KeyboardKey.Escape))
            SaveAndReturn();
    }

    protected override void OnDraw()
    {
        if (_profile is null) return;

        Raylib.DrawRectangle(0, 0, VirtualScreen.Width, VirtualScreen.Height, Theme.Background);

        DrawTopBar(_profile);

        // Two clean, balanced studio panels
        DrawReadingCard(_profile.Settings);
        DrawAudioVoiceCard(_profile.Settings);

        // Bottom Save & Return button (clean 16px margin above footer)
        if (Widgets.Button(new Rectangle(460, 612, 360, 60), "Salvar e Voltar", Theme.Green, Color.White, fontSize: 25f))
            SaveAndReturn();

        if (_savedFlash)
        {
            var toast = new Rectangle(844, 620, 224, 44);
            Shapes.DrawCard(toast, Theme.Green.WithAlpha(0.18f), Theme.Green, 0.45f, 2f, shadow: false);
            Text.DrawInRect("Salvo!", toast, 20f, Theme.GreenDark, bold: true);
        }

        BrandFooter.Draw(lightText: false, rightAligned: false, y: 704f);
    }

    private void DrawTopBar(ChildProfile profile)
    {
        Raylib.DrawRectangle(0, 0, VirtualScreen.Width, 84, Theme.Panel);
        Raylib.DrawLineEx(new Vector2(0, 84), new Vector2(VirtualScreen.Width, 84), 2f, Theme.Gray.WithAlpha(0.55f));

        if (Widgets.CircleButton(
            new Vector2(48, 42),
            28,
            Theme.Background,
            (p, sz) => Shapes.DrawBackArrow(p, sz, Theme.Text)))
        {
            SaveAndReturn();
            return;
        }

        Text.Draw($"Configurações — {profile.Name}", 92, 24, 30f, Theme.PrimaryDark, bold: true);

        var voiceLabel = !profile.Settings.NarrationEnabled
            ? "Narração desligada (modo silencioso)"
            : Services.Speech.IsAvailable
                ? $"{Services.Speech.VoiceName} • {Services.Speech.EngineName}"
                : "Voz do sistema indisponível (modo silencioso)";

        var pill = new Rectangle(640, 21, 612, 42);
        var pillBorder = profile.Settings.NarrationEnabled ? Theme.Primary.WithAlpha(0.35f) : Theme.Gray;
        Shapes.DrawCard(pill, Theme.Background, pillBorder, 0.45f, 1.5f, shadow: false);
        Text.DrawInRect(voiceLabel, pill, 14f, Theme.TextSoft, bold: true);
    }

    private void DrawReadingCard(ProfileSettings settings)
    {
        var card = new Rectangle(32, 102, 594, 502);
        Shapes.DrawCard(card, Theme.Panel, Theme.Primary.WithAlpha(0.42f), 0.08f, 2.5f, shadow: true);

        Text.Draw("Leitura, Acessibilidade e Desempenho", card.X + 24f, card.Y + 18f, 23f, Theme.PrimaryDark, bold: true);

        // 1. Letter Case selector
        Text.Draw("Tipo de letra nos exercícios:", card.X + 24f, card.Y + 58f, 18f, Theme.Text, bold: true);
        var upperActive = settings.LetterCase == LetterCase.Upper;
        if (Widgets.Button(
            new Rectangle(card.X + 24f, card.Y + 86f, 266f, 50f),
            "MAIÚSCULA (Bastão)",
            upperActive ? Theme.Primary : Theme.Background,
            upperActive ? Color.White : Theme.Text,
            fontSize: 18f))
        {
            settings.LetterCase = LetterCase.Upper;
            ApplyAndPersist(settings);
        }

        if (Widgets.Button(
            new Rectangle(card.X + 304f, card.Y + 86f, 266f, 50f),
            "minúscula",
            !upperActive ? Theme.Primary : Theme.Background,
            !upperActive ? Color.White : Theme.Text,
            fontSize: 20f))
        {
            settings.LetterCase = LetterCase.Lower;
            ApplyAndPersist(settings);
        }

        // 2. Always Show Syllable Colors toggle
        Text.Draw("Sempre colorir sílabas (azul / vermelho):", card.X + 24f, card.Y + 152f, 18f, Theme.Text, bold: true);
        Text.Draw("Ajuda na segmentação silábica para crianças com dislexia.", card.X + 24f, card.Y + 178f, 14f, Theme.TextSoft);
        if (Widgets.Toggle(new Rectangle(card.X + 486f, card.Y + 152f, 84f, 40f), settings.AlwaysShowSyllableColors))
        {
            settings.AlwaysShowSyllableColors = !settings.AlwaysShowSyllableColors;
            ApplyAndPersist(settings);
        }

        // Live Typography Preview box
        var previewBox = new Rectangle(card.X + 24f, card.Y + 206f, card.Width - 48f, 76f);
        Shapes.DrawCard(previewBox, Theme.Background, Theme.Primary.WithAlpha(0.3f), 0.25f, 2f, shadow: false);
        Text.Draw("Prévia:", previewBox.X + 16f, previewBox.Y + 27f, 16f, Theme.TextSoft, bold: true);
        Text.DrawSyllablesCentered(
            PreviewSyllables,
            new Vector2(previewBox.X + (previewBox.Width * 0.56f), previewBox.Y + 38f),
            42f,
            settings.AlwaysShowSyllableColors,
            Theme.Text,
            bold: true);

        // 3. Session Length selector (6, 8, 10, 12)
        Text.Draw("Desafios por sessão:", card.X + 24f, card.Y + 298f, 18f, Theme.Text, bold: true);
        Text.Draw("Recomendamos 8 desafios (cerca de 8–10 minutos).", card.X + 24f, card.Y + 322f, 14f, Theme.TextSoft);

        const float optW = 126f;
        const float optGap = 14f;
        for (var i = 0; i < SessionLengthOptions.Length; i++)
        {
            var len = SessionLengthOptions[i];
            var selected = settings.SessionLength == len;
            var rect = new Rectangle(card.X + 24f + (i * (optW + optGap)), card.Y + 346f, optW, 46f);
            if (Widgets.Button(
                rect,
                len.ToString(),
                selected ? Theme.Orange : Theme.Background,
                selected ? Color.White : Theme.Text,
                fontSize: 22f))
            {
                settings.SessionLength = len;
                ApplyAndPersist(settings);
            }
        }

        // 4. Graphics Quality LOD tier (Foundation for v2.0 Shared-Decoder Eco/High pipeline)
        Text.Draw("Qualidade gráfica (economia de processamento):", card.X + 24f, card.Y + 410f, 18f, Theme.Text, bold: true);
        (GraphicsQualityTier Tier, string Label)[] tiers =
        [
            (GraphicsQualityTier.Auto, "Automático"),
            (GraphicsQualityTier.Eco, "Eco (Leve)"),
            (GraphicsQualityTier.High, "Alta"),
        ];

        const float tierW = 174f;
        const float tierGap = 12f;
        for (var i = 0; i < tiers.Length; i++)
        {
            var (tier, label) = tiers[i];
            var selected = settings.GraphicsQuality == tier;
            var rect = new Rectangle(card.X + 24f + (i * (tierW + tierGap)), card.Y + 438f, tierW, 44f);
            if (Widgets.Button(
                rect,
                label,
                selected ? Theme.Sea : Theme.Background,
                selected ? Color.White : Theme.Text,
                fontSize: 17f))
            {
                settings.GraphicsQuality = tier;
                ApplyAndPersist(settings);
            }
        }
    }

    private void DrawAudioVoiceCard(ProfileSettings settings)
    {
        var card = new Rectangle(654, 102, 594, 502);
        Shapes.DrawCard(card, Theme.Panel, Theme.Sea.WithAlpha(0.55f), 0.08f, 2.5f, shadow: true);

        Text.Draw("Vozes Naturais e Áudio (pt-BR)", card.X + 24f, card.Y + 18f, 23f, Theme.PrimaryDark, bold: true);

        // 1. Prominent Narration ON/OFF Switch
        var narrBox = new Rectangle(card.X + 24f, card.Y + 54f, card.Width - 48f, 54f);
        var narrBg = settings.NarrationEnabled ? Theme.Green.WithAlpha(0.12f) : Theme.Gray.WithAlpha(0.16f);
        var narrBorder = settings.NarrationEnabled ? Theme.Green.WithAlpha(0.55f) : Theme.Gray;
        Shapes.DrawCard(narrBox, narrBg, narrBorder, 0.28f, 2f, shadow: false);

        Text.Draw("Narração por voz (falas):", narrBox.X + 16f, narrBox.Y + 10f, 18f, Theme.Text, bold: true);
        Text.Draw(
            settings.NarrationEnabled ? "Ligada — todas as instruções são faladas" : "Desligada — jogo sem narração de voz",
            narrBox.X + 16f,
            narrBox.Y + 32f,
            13f,
            settings.NarrationEnabled ? Theme.GreenDark : Theme.TextSoft);

        if (Widgets.Toggle(new Rectangle(narrBox.X + narrBox.Width - 96f, narrBox.Y + 8f, 82f, 38f), settings.NarrationEnabled))
        {
            settings.NarrationEnabled = !settings.NarrationEnabled;
            ApplyAndPersist(settings);
            if (settings.NarrationEnabled)
                Services.Speech.SpeakPreview(settings.VoicePersona, forceWhenMuted: false);
        }

        // 2. Three Natural Youthful pt-BR Voice Persona Cards
        Text.Draw("Escolha o tipo de voz (3 vozes jovens e fluidas):", card.X + 24f, card.Y + 120f, 17f, Theme.Text, bold: true);

        const float vW = 174f;
        const float vH = 98f;
        const float vGap = 12f;
        var voices = VoicePersonaCatalog.All;

        for (var i = 0; i < voices.Count; i++)
        {
            var v = voices[i];
            var selected = settings.VoicePersona == v.Persona;
            var accent = Theme.Hex(v.AccentColorHex);
            var rect = new Rectangle(card.X + 24f + (i * (vW + vGap)), card.Y + 146f, vW, vH);
            var hover = Input.IsHover(rect);
            _voiceCardLift[i].Target = selected ? -4f : hover ? -3f : 0f;
            var liftY = _voiceCardLift[i].Value;

            var fill = selected
                ? accent.Lighten(0.84f)
                : hover
                    ? Theme.Panel
                    : Theme.Background;
            var border = selected ? accent : hover ? accent.WithAlpha(0.65f) : Theme.Gray.WithAlpha(0.6f);
            var (drawRect, _, _) = CardDeckRenderer.DrawCardSurface(new TactileCardSpec(
                CardId: $"voice_card_{v.Persona}",
                Rect: new Rectangle(rect.X, rect.Y + (liftY * 0.3f), rect.Width, rect.Height),
                Fill: fill,
                Border: border,
                Biome: null,
                IsHovered: hover,
                IsPressed: hover && Input.Down,
                IsSelected: selected,
                IsHinted: false,
                IsEliminated: false,
                IsCollectibleFoil: selected,
                Alpha: 1f,
                CornerRadiusPx: 14f,
                BorderWidth: selected ? 3.5f : 2.2f,
                Time: Time));

            // Top colored voice accent pill inset cleanly inside the storybook frame
            Raylib.DrawRectangleRounded(
                new Rectangle(drawRect.X + 14f, drawRect.Y + 10f, drawRect.Width - 28f, 5.5f),
                0.8f,
                6,
                settings.NarrationEnabled ? accent : Theme.Gray);

            // Avatar badge circle with initial
            var badgeCenter = new Vector2(drawRect.X + 30f, drawRect.Y + 38f);
            Raylib.DrawCircleV(badgeCenter, 16f, settings.NarrationEnabled ? accent : Theme.Gray);
            Text.DrawCentered(v.ShortName[..1], badgeCenter, 18f, Color.White, bold: true);

            // Name & selected checkmark
            Text.Draw(v.ShortName, drawRect.X + 54f, drawRect.Y + 26f, 20f, Theme.Text, bold: true);
            if (selected)
            {
                var ckCenter = new Vector2(drawRect.X + drawRect.Width - 20f, drawRect.Y + 34f);
                Raylib.DrawCircleV(ckCenter, 11f, accent);
                Shapes.DrawCheck(ckCenter, 12f, Color.White);
            }

            // Crisp tagline
            Text.DrawWrapped(
                v.Tagline,
                new Vector2(drawRect.X + 12f, drawRect.Y + 60f),
                drawRect.Width - 24f,
                13.5f,
                Theme.TextSoft,
                bold: selected,
                lineSpacing: 1.18f);

            if (Input.ClickedIn(rect))
            {
                settings.VoicePersona = v.Persona;
                _voiceCardLift[i].AddImpulse(-48f);
                ApplyAndPersist(settings);
                Services.Speech.SpeakPreview(v.Persona, forceWhenMuted: true);
            }
        }

        // 3. Fluent Speaking Speed + Live Preview button
        Text.Draw("Ritmo da fala:", card.X + 24f, card.Y + 258f, 17f, Theme.Text, bold: true);
        (SpeechSpeed Speed, string Label)[] speeds =
        [
            (SpeechSpeed.Slow, "Suave"),
            (SpeechSpeed.Normal, "Natural"),
            (SpeechSpeed.Fast, "Dinâmica"),
        ];

        const float spW = 114f;
        const float spGap = 10f;
        for (var i = 0; i < speeds.Length; i++)
        {
            var (speed, label) = speeds[i];
            var selected = settings.SpeechSpeed == speed;
            var rect = new Rectangle(card.X + 24f + (i * (spW + spGap)), card.Y + 284f, spW, 46f);
            if (Widgets.Button(
                rect,
                label,
                selected ? Theme.Primary : Theme.Background,
                selected ? Color.White : Theme.Text,
                fontSize: 17f))
            {
                settings.SpeechSpeed = speed;
                ApplyAndPersist(settings);
                Services.Speech.SpeakPreview(settings.VoicePersona, forceWhenMuted: true);
            }
        }

        var previewBtn = new Rectangle(card.X + 398f, card.Y + 284f, 172f, 46f);
        if (Widgets.Button(previewBtn, "Ouvir Prévia", Theme.Sea, Color.White, fontSize: 17f))
        {
            Services.Sfx.Play(SfxId.Click);
            Services.ApplySettings(settings);
            Services.Speech.SpeakPreview(settings.VoicePersona, forceWhenMuted: true);
        }

        // 4. Effects Volume slider
        var fxPct = (int)Math.Round(settings.EffectsVolume * 100f);
        Text.Draw($"Volume dos efeitos sonoros: {fxPct}%", card.X + 24f, card.Y + 346f, 17f, Theme.Text, bold: true);
        var newFx = Widgets.Slider(new Rectangle(card.X + 32f, card.Y + 374f, card.Width - 64f, 28f), settings.EffectsVolume, Theme.Primary);
        if (MathF.Abs(newFx - settings.EffectsVolume) > 0.005f)
        {
            settings.EffectsVolume = newFx;
            Services.ApplySettings(settings);
        }

        // 5. Music Volume slider + Music Enabled toggle
        var musPct = (int)Math.Round(settings.MusicVolume * 100f);
        Text.Draw($"Volume da música de fundo: {musPct}%", card.X + 24f, card.Y + 414f, 17f, Theme.Text, bold: true);
        var newMus = Widgets.Slider(new Rectangle(card.X + 32f, card.Y + 444f, 412f, 28f), settings.MusicVolume, Theme.Orange);
        if (MathF.Abs(newMus - settings.MusicVolume) > 0.005f)
        {
            settings.MusicVolume = newMus;
            Services.ApplySettings(settings);
        }

        Text.Draw("Música:", card.X + 486f, card.Y + 414f, 16f, Theme.Text, bold: true);
        if (Widgets.Toggle(new Rectangle(card.X + 486f, card.Y + 438f, 84f, 38f), Services.Sfx.MusicEnabled))
        {
            Services.Sfx.MusicEnabled = !Services.Sfx.MusicEnabled;
            Services.Sfx.Play(SfxId.Click);
        }
    }

    private void ApplyAndPersist(ProfileSettings settings)
    {
        Services.Sfx.Play(SfxId.Click);
        Services.ApplySettings(settings);
        Services.SaveProfile();
        _savedFlash = true;
        _savedFlashTimer = 1.6f;
    }

    private void SaveAndReturn()
    {
        Services.Sfx.Play(SfxId.Click);
        if (_profile is not null)
        {
            Services.ApplySettings(_profile.Settings);
            Services.SaveProfile();
        }

        Services.Speech.Stop();
        Services.Scenes.Go(new WorldMapScene(Services));
    }
}
