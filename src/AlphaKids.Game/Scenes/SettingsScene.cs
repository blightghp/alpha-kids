using System.Numerics;
using AlphaKids.Domain.Progress;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.Scenes;

/// <summary>
/// Educator-facing accessibility and audio settings screen per child profile.
/// Configures dyslexia-friendly typography (bastão vs lowercase, always-on syllable colours),
/// pt-BR speech speed with voice preview, session length, and SFX/music volumes.
/// </summary>
public sealed class SettingsScene(GameServices services) : Scene(services)
{
    private static readonly int[] SessionLengthOptions = [6, 8, 10, 12];
    private static readonly string[] PreviewSyllables = ["BA", "NA", "NA"];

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

        if (Input.KeyPressed(KeyboardKey.Escape))
            SaveAndReturn();
    }

    protected override void OnDraw()
    {
        if (_profile is null) return;

        Raylib.DrawRectangle(0, 0, VirtualScreen.Width, VirtualScreen.Height, Theme.Background);

        DrawTopBar(_profile);

        // Two clean balanced panels
        DrawReadingCard(_profile.Settings);
        DrawAudioVoiceCard(_profile.Settings);

        // Bottom Save & Return button
        if (Widgets.Button(new Rectangle(460, 622, 360, 74), "Salvar e Voltar", Theme.Green, Color.White, fontSize: 28f))
            SaveAndReturn();

        if (_savedFlash)
        {
            var toast = new Rectangle(848, 636, 224, 46);
            Shapes.DrawCard(toast, Theme.Green.WithAlpha(0.18f), Theme.Green, 0.45f, 2f, shadow: false);
            Text.DrawInRect("Salvo!", toast, 20f, Theme.GreenDark, bold: true);
        }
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

        Text.Draw($"Configurações — {profile.Name}", 92, 24, 32f, Theme.PrimaryDark, bold: true);

        var voiceLabel = Services.Speech.IsAvailable
            ? $"Voz ativa: {Services.Speech.VoiceName}"
            : "Voz do sistema indisponível (modo silencioso)";
        var pill = new Rectangle(776, 22, 476, 42);
        Shapes.DrawCard(pill, Theme.Background, Theme.Primary.WithAlpha(0.35f), 0.45f, 1.5f, shadow: false);
        Text.DrawInRect(voiceLabel, pill, 16f, Theme.TextSoft, bold: true);
    }

    private void DrawReadingCard(ProfileSettings settings)
    {
        var card = new Rectangle(38, 108, 592, 492);
        Shapes.DrawCard(card, Theme.Panel, Theme.Primary.WithAlpha(0.4f), 0.08f, 2.5f, shadow: true);

        Text.Draw("Leitura e Acessibilidade", card.X + 28f, card.Y + 22f, 26f, Theme.PrimaryDark, bold: true);

        // 1. Letter Case selector
        Text.Draw("Tipo de letra nos exercícios:", card.X + 28f, card.Y + 72f, 20f, Theme.Text, bold: true);
        var upperActive = settings.LetterCase == LetterCase.Upper;
        if (Widgets.Button(
            new Rectangle(card.X + 28f, card.Y + 106f, 262f, 58f),
            "MAIÚSCULA (Bastão)",
            upperActive ? Theme.Primary : Theme.Background,
            upperActive ? Color.White : Theme.Text,
            fontSize: 19f))
        {
            settings.LetterCase = LetterCase.Upper;
            ApplyAndPersist(settings);
        }

        if (Widgets.Button(
            new Rectangle(card.X + 304f, card.Y + 106f, 260f, 58f),
            "minúscula",
            !upperActive ? Theme.Primary : Theme.Background,
            !upperActive ? Color.White : Theme.Text,
            fontSize: 21f))
        {
            settings.LetterCase = LetterCase.Lower;
            ApplyAndPersist(settings);
        }

        // 2. Always Show Syllable Colors toggle
        Text.Draw("Sempre colorir sílabas (azul / vermelho):", card.X + 28f, card.Y + 194f, 20f, Theme.Text, bold: true);
        Text.Draw("Ajuda na segmentação silábica para crianças com dislexia.", card.X + 28f, card.Y + 222f, 15f, Theme.TextSoft);
        if (Widgets.Toggle(new Rectangle(card.X + 478f, card.Y + 192f, 84f, 44f), settings.AlwaysShowSyllableColors))
        {
            settings.AlwaysShowSyllableColors = !settings.AlwaysShowSyllableColors;
            ApplyAndPersist(settings);
        }

        // Live Typography Preview box
        var previewBox = new Rectangle(card.X + 28f, card.Y + 258f, card.Width - 56f, 84f);
        Shapes.DrawCard(previewBox, Theme.Background, Theme.Primary.WithAlpha(0.3f), 0.25f, 2f, shadow: false);
        Text.Draw("Prévia:", previewBox.X + 18f, previewBox.Y + 30f, 17f, Theme.TextSoft, bold: true);
        Text.DrawSyllablesCentered(
            PreviewSyllables,
            new Vector2(previewBox.X + (previewBox.Width * 0.56f), previewBox.Y + 42f),
            44f,
            settings.AlwaysShowSyllableColors,
            Theme.Text,
            bold: true);

        // 3. Session Length selector (6, 8, 10, 12)
        Text.Draw("Desafios por sessão:", card.X + 28f, card.Y + 370f, 20f, Theme.Text, bold: true);
        Text.Draw("Recomendamos 8 desafios (cerca de 8–10 minutos).", card.X + 28f, card.Y + 398f, 15f, Theme.TextSoft);

        const float optW = 122f;
        const float optGap = 16f;
        for (var i = 0; i < SessionLengthOptions.Length; i++)
        {
            var len = SessionLengthOptions[i];
            var selected = settings.SessionLength == len;
            var rect = new Rectangle(card.X + 28f + (i * (optW + optGap)), card.Y + 426f, optW, 52f);
            if (Widgets.Button(
                rect,
                len.ToString(),
                selected ? Theme.Orange : Theme.Background,
                selected ? Color.White : Theme.Text,
                fontSize: 24f))
            {
                settings.SessionLength = len;
                ApplyAndPersist(settings);
            }
        }
    }

    private void DrawAudioVoiceCard(ProfileSettings settings)
    {
        var card = new Rectangle(650, 108, 592, 492);
        Shapes.DrawCard(card, Theme.Panel, Theme.Sea.WithAlpha(0.55f), 0.08f, 2.5f, shadow: true);

        Text.Draw("Voz e Áudio (pt-BR)", card.X + 28f, card.Y + 22f, 26f, Theme.PrimaryDark, bold: true);

        // 1. Speech Speed selector
        Text.Draw("Velocidade da voz da Lalá:", card.X + 28f, card.Y + 72f, 20f, Theme.Text, bold: true);
        (SpeechSpeed Speed, string Label)[] speeds =
        [
            (SpeechSpeed.Slow, "Devagar"),
            (SpeechSpeed.Normal, "Normal"),
            (SpeechSpeed.Fast, "Rápida"),
        ];

        const float spW = 168f;
        const float spGap = 16f;
        for (var i = 0; i < speeds.Length; i++)
        {
            var (speed, label) = speeds[i];
            var selected = settings.SpeechSpeed == speed;
            var rect = new Rectangle(card.X + 28f + (i * (spW + spGap)), card.Y + 106f, spW, 56f);
            if (Widgets.Button(
                rect,
                label,
                selected ? Theme.Primary : Theme.Background,
                selected ? Color.White : Theme.Text,
                fontSize: 21f))
            {
                settings.SpeechSpeed = speed;
                ApplyAndPersist(settings);
            }
        }

        // Test Voice button + Speaker button
        var testBtn = new Rectangle(card.X + 28f, card.Y + 180f, 340f, 58f);
        if (Widgets.Button(testBtn, "Testar Voz da Lalá", Theme.Sea, Color.White, fontSize: 22f))
        {
            Services.Sfx.Play(SfxId.Click);
            Services.ApplySettings(settings);
            Services.Speech.Speak("Olá! Assim está boa a minha voz?", interrupt: true);
        }

        if (Widgets.SpeakerButton(new Vector2(card.X + 412f, card.Y + 209f), 28f, Services.Speech.IsSpeaking, Time, Theme.Sea))
        {
            Services.Sfx.Play(SfxId.Click);
            Services.ApplySettings(settings);
            Services.Speech.Speak("Olá! Assim está boa a minha voz?", interrupt: true);
        }

        // 2. Effects Volume slider
        var fxPct = (int)Math.Round(settings.EffectsVolume * 100f);
        Text.Draw($"Volume dos efeitos sonoros: {fxPct}%", card.X + 28f, card.Y + 266f, 20f, Theme.Text, bold: true);
        var newFx = Widgets.Slider(new Rectangle(card.X + 36f, card.Y + 306f, card.Width - 72f, 32f), settings.EffectsVolume, Theme.Primary);
        if (MathF.Abs(newFx - settings.EffectsVolume) > 0.005f)
        {
            settings.EffectsVolume = newFx;
            Services.ApplySettings(settings);
        }

        // 3. Music Volume slider + Music Enabled toggle
        var musPct = (int)Math.Round(settings.MusicVolume * 100f);
        Text.Draw($"Volume da música de fundo: {musPct}%", card.X + 28f, card.Y + 364f, 20f, Theme.Text, bold: true);
        var newMus = Widgets.Slider(new Rectangle(card.X + 36f, card.Y + 404f, card.Width - 72f, 32f), settings.MusicVolume, Theme.Orange);
        if (MathF.Abs(newMus - settings.MusicVolume) > 0.005f)
        {
            settings.MusicVolume = newMus;
            Services.ApplySettings(settings);
        }

        Text.Draw("Música de fundo ligada:", card.X + 28f, card.Y + 450f, 18f, Theme.Text, bold: true);
        if (Widgets.Toggle(new Rectangle(card.X + 478f, card.Y + 442f, 84f, 38f), Services.Sfx.MusicEnabled))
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
