using System.Globalization;
using System.Numerics;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Simulation;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.Scenes;

/// <summary>
/// Educator-facing accessibility, natural 3-voice narration, audio, 5-tier local-GPU graphics leveling,
/// and preferred scenic biome settings screen (ADR-0011 / Stage 3.5).
/// Organized into two calm, high-contrast studio tabs:
/// <list type="number">
///   <item><b>Leitura &amp; Vozes:</b> bastão vs lowercase, syllable colors, session length, narration ON/OFF, 3 pt-BR voices, pace &amp; audio.</item>
///   <item><b>Gráficos, GPU &amp; Cenário:</b> live local GPU detection, 5 presets (<c>Automático / Baixo / Médio [8 GB iGPU] / Alto / Ultra</c>),
///         Performance-First 60 FPS auto-protection toggle, 6 per-feature graphic switches, and preferred Brazilian biome selector.</item>
/// </list>
/// </summary>
public sealed class SettingsScene(GameServices services, int initialTab = 0) : Scene(services)
{
    private static readonly int[] SessionLengthOptions = [6, 8, 10, 12];
    private static readonly string[] PreviewSyllables = ["BA", "NA", "NA"];
    private static readonly (WorldTheme Theme, string Label)[] BiomeOptions =
    [
        (WorldTheme.Praia, "Praia"),
        (WorldTheme.Floresta, "Floresta"),
        (WorldTheme.Arraial, "Arraial"),
        (WorldTheme.Rio, "Rio"),
        (WorldTheme.Folclore, "Folclore"),
    ];

    private readonly VariationalSpring1D[] _voiceCardLift =
    [
        new(0f, frequencyHz: 6.5f, dampingRatio: 0.62f),
        new(0f, frequencyHz: 6.5f, dampingRatio: 0.62f),
        new(0f, frequencyHz: 6.5f, dampingRatio: 0.62f),
    ];

    private ChildProfile? _profile;
    private int _activeTab = Math.Clamp(initialTab, 0, 1);
    private bool _savedFlash;
    private float _savedFlashTimer;

    public override SubtitleDockMode SubtitleDock => SubtitleDockMode.BottomLeft;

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
        DrawTabSelector();

        if (_activeTab == 0)
        {
            DrawReadingCard(_profile.Settings);
            DrawAudioVoiceCard(_profile.Settings);
        }
        else
        {
            DrawGraphicsLevelingCard(_profile.Settings);
            DrawFeatureTogglesAndThemeCard(_profile.Settings);
        }

        // Bottom Save & Return button (clean 16px margin above footer)
        if (Widgets.Button(new Rectangle(460, 622, 360, 56), "Salvar e Voltar", Theme.Green, Color.White, fontSize: 24f))
            SaveAndReturn();

        if (_savedFlash)
        {
            var toast = new Rectangle(844, 628, 224, 44);
            Shapes.DrawCard(toast, Theme.Green.WithAlpha(0.18f), Theme.Green, 0.45f, 2f, shadow: false);
            Text.DrawInRect("Salvo!", toast, 20f, Theme.GreenDark, bold: true);
        }

        BrandFooter.Draw(lightText: false, rightAligned: false, y: 704f);
    }

    private void DrawTopBar(ChildProfile profile)
    {
        Raylib.DrawRectangle(0, 0, VirtualScreen.Width, 76, Theme.Panel);
        Raylib.DrawLineEx(new Vector2(0, 76), new Vector2(VirtualScreen.Width, 76), 2f, Theme.Gray.WithAlpha(0.55f));

        if (Widgets.CircleButton(
            new Vector2(46, 38),
            26,
            Theme.Background,
            (p, sz) => Shapes.DrawBackArrow(p, sz, Theme.Text)))
        {
            SaveAndReturn();
            return;
        }

        Text.Draw($"Configurações — {profile.Name}", 88, 21, 28f, Theme.PrimaryDark, bold: true);

        var tierShort = HardwareTierAdvisor.GetTierShortName(Services.EffectiveFeatures.EffectiveTier);
        var infoLabel = _activeTab == 1
            ? $"GPU: {Services.ActiveHardwareProfile.DetectedGpuLabel} • Perfil ativo: {tierShort}"
            : !profile.Settings.NarrationEnabled
                ? "Narração desligada (modo silencioso)"
                : Services.Speech.IsAvailable
                    ? $"{Services.Speech.VoiceName} • {Services.Speech.EngineName}"
                    : "Voz do sistema indisponível (modo silencioso)";

        var pill = new Rectangle(640, 18, 612, 40);
        var pillBorder = Theme.Primary.WithAlpha(0.35f);
        Shapes.DrawCard(pill, Theme.Background, pillBorder, 0.45f, 1.5f, shadow: false);
        Text.DrawInRect(infoLabel, pill, 14f, Theme.TextSoft, bold: true);
    }

    private void DrawTabSelector()
    {
        var tab0 = new Rectangle(32f, 88f, 340f, 44f);
        var tab1 = new Rectangle(384f, 88f, 390f, 44f);

        if (Widgets.Button(tab0, "Leitura, Acessibilidade & Vozes", _activeTab == 0 ? Theme.Primary : Theme.Panel, _activeTab == 0 ? Color.White : Theme.Text, fontSize: 17f))
        {
            Services.Sfx.Play(SfxId.Click);
            _activeTab = 0;
        }

        if (Widgets.Button(tab1, "Gráficos, GPU & Cenário Favorito", _activeTab == 1 ? Theme.Sea : Theme.Panel, _activeTab == 1 ? Color.White : Theme.Text, fontSize: 17f))
        {
            Services.Sfx.Play(SfxId.Click);
            _activeTab = 1;
        }

        var statusBadge = new Rectangle(800f, 92f, 448f, 36f);
        var protectLabel = _profile?.Settings.DynamicPerformanceProtection == true
            ? "Proteção 60 FPS: ATIVA (performance acima da beleza)"
            : "Proteção 60 FPS: Manual";
        Shapes.DrawCard(statusBadge, Theme.Green.WithAlpha(0.12f), Theme.Green.WithAlpha(0.45f), 0.45f, 1.5f, shadow: false);
        Text.DrawInRect(protectLabel, statusBadge, 13.5f, Theme.GreenDark, bold: true);
    }

    // -------------------------------------------------------------------------
    // TAB 0: READING, ACCESSIBILITY & NATURAL VOICES
    // -------------------------------------------------------------------------
    private void DrawReadingCard(ProfileSettings settings)
    {
        var card = new Rectangle(32, 144, 594, 464);
        Shapes.DrawCard(card, Theme.Panel, Theme.Primary.WithAlpha(0.42f), 0.08f, 2.5f, shadow: true);

        Text.Draw("Leitura e Acessibilidade", card.X + 24f, card.Y + 16f, 22f, Theme.PrimaryDark, bold: true);

        // 1. Letter Case selector
        Text.Draw("Tipo de letra nos exercícios:", card.X + 24f, card.Y + 50f, 17f, Theme.Text, bold: true);
        var upperActive = settings.LetterCase == LetterCase.Upper;
        if (Widgets.Button(
            new Rectangle(card.X + 24f, card.Y + 76f, 266f, 46f),
            "MAIÚSCULA (Bastão)",
            upperActive ? Theme.Primary : Theme.Background,
            upperActive ? Color.White : Theme.Text,
            fontSize: 17.5f))
        {
            settings.LetterCase = LetterCase.Upper;
            ApplyAndPersist(settings);
        }

        if (Widgets.Button(
            new Rectangle(card.X + 304f, card.Y + 76f, 266f, 46f),
            "minúscula",
            !upperActive ? Theme.Primary : Theme.Background,
            !upperActive ? Color.White : Theme.Text,
            fontSize: 19f))
        {
            settings.LetterCase = LetterCase.Lower;
            ApplyAndPersist(settings);
        }

        // 2. Always Show Syllable Colors toggle
        Text.Draw("Sempre colorir sílabas (azul / vermelho):", card.X + 24f, card.Y + 136f, 17f, Theme.Text, bold: true);
        Text.Draw("Ajuda na segmentação silábica para crianças com dislexia.", card.X + 24f, card.Y + 160f, 13.5f, Theme.TextSoft);
        if (Widgets.Toggle(new Rectangle(card.X + 486f, card.Y + 138f, 84f, 38f), settings.AlwaysShowSyllableColors))
        {
            settings.AlwaysShowSyllableColors = !settings.AlwaysShowSyllableColors;
            ApplyAndPersist(settings);
        }

        // Live Typography Preview box
        var previewBox = new Rectangle(card.X + 24f, card.Y + 186f, card.Width - 48f, 68f);
        Shapes.DrawCard(previewBox, Theme.Background, Theme.Primary.WithAlpha(0.3f), 0.25f, 2f, shadow: false);
        Text.Draw("Prévia:", previewBox.X + 16f, previewBox.Y + 24f, 15.5f, Theme.TextSoft, bold: true);
        Text.DrawSyllablesCentered(
            PreviewSyllables,
            new Vector2(previewBox.X + (previewBox.Width * 0.56f), previewBox.Y + 34f),
            40f,
            settings.AlwaysShowSyllableColors,
            Theme.Text,
            bold: true);

        // 3. Global Synchronized WCAG AAA Subtitles toggle
        Text.Draw("Legendas na tela (acessibilidade):", card.X + 24f, card.Y + 268f, 17f, Theme.Text, bold: true);
        Text.Draw("Exibe todas as falas em legendas sincronizadas.", card.X + 24f, card.Y + 292f, 13.5f, Theme.TextSoft);
        if (Widgets.Toggle(new Rectangle(card.X + 486f, card.Y + 270f, 84f, 38f), settings.SubtitlesEnabled))
        {
            settings.SubtitlesEnabled = !settings.SubtitlesEnabled;
            ApplyAndPersist(settings);
        }

        // 4. Session Length selector (6, 8, 10, 12)
        Text.Draw("Desafios por sessão:", card.X + 24f, card.Y + 332f, 17f, Theme.Text, bold: true);
        Text.Draw("Recomendamos 8 desafios (cerca de 8–10 minutos diários).", card.X + 24f, card.Y + 356f, 13.5f, Theme.TextSoft);

        const float optW = 126f;
        const float optGap = 14f;
        for (var i = 0; i < SessionLengthOptions.Length; i++)
        {
            var len = SessionLengthOptions[i];
            var selected = settings.SessionLength == len;
            var rect = new Rectangle(card.X + 24f + (i * (optW + optGap)), card.Y + 386f, optW, 48f);
            if (Widgets.Button(
                rect,
                len.ToString(),
                selected ? Theme.Orange : Theme.Background,
                selected ? Color.White : Theme.Text,
                fontSize: 21f))
            {
                settings.SessionLength = len;
                ApplyAndPersist(settings);
            }
        }
    }

    private void DrawAudioVoiceCard(ProfileSettings settings)
    {
        var card = new Rectangle(654, 144, 594, 464);
        Shapes.DrawCard(card, Theme.Panel, Theme.Sea.WithAlpha(0.55f), 0.08f, 2.5f, shadow: true);

        Text.Draw("Vozes Naturais e Áudio (pt-BR)", card.X + 24f, card.Y + 18f, 22f, Theme.PrimaryDark, bold: true);

        // 1. Prominent Narration ON/OFF Switch
        var narrBox = new Rectangle(card.X + 24f, card.Y + 52f, card.Width - 48f, 52f);
        var narrBg = settings.NarrationEnabled ? Theme.Green.WithAlpha(0.12f) : Theme.Gray.WithAlpha(0.16f);
        var narrBorder = settings.NarrationEnabled ? Theme.Green.WithAlpha(0.55f) : Theme.Gray;
        Shapes.DrawCard(narrBox, narrBg, narrBorder, 0.28f, 2f, shadow: false);

        Text.Draw("Narração por voz (falas):", narrBox.X + 16f, narrBox.Y + 8f, 17f, Theme.Text, bold: true);
        Text.Draw(
            settings.NarrationEnabled ? "Ligada — todas as instruções são faladas" : "Desligada — jogo sem narração de voz",
            narrBox.X + 16f,
            narrBox.Y + 30f,
            13f,
            settings.NarrationEnabled ? Theme.GreenDark : Theme.TextSoft);

        if (Widgets.Toggle(new Rectangle(narrBox.X + narrBox.Width - 96f, narrBox.Y + 7f, 82f, 38f), settings.NarrationEnabled))
        {
            settings.NarrationEnabled = !settings.NarrationEnabled;
            ApplyAndPersist(settings);
            if (settings.NarrationEnabled)
                Services.Speech.SpeakPreview(settings.VoicePersona, forceWhenMuted: false);
        }

        // 2. Three Natural Youthful pt-BR Voice Persona Cards
        Text.Draw("Escolha o tipo de voz (3 vozes naturais e claras):", card.X + 24f, card.Y + 114f, 16.5f, Theme.Text, bold: true);

        const float vW = 174f;
        const float vH = 94f;
        const float vGap = 12f;
        var voices = VoicePersonaCatalog.All;

        for (var i = 0; i < voices.Count; i++)
        {
            var v = voices[i];
            var selected = settings.VoicePersona == v.Persona;
            var accent = Theme.Hex(v.AccentColorHex);
            var rect = new Rectangle(card.X + 24f + (i * (vW + vGap)), card.Y + 138f, vW, vH);
            var hover = Input.IsHover(rect);
            _voiceCardLift[i].Target = selected ? -4f : hover ? -3f : 0f;
            var liftY = _voiceCardLift[i].Value;

            var fill = selected ? accent.Lighten(0.84f) : hover ? Theme.Panel : Theme.Background;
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

            Raylib.DrawRectangleRounded(
                new Rectangle(drawRect.X + 14f, drawRect.Y + 9f, drawRect.Width - 28f, 5f),
                0.8f,
                6,
                settings.NarrationEnabled ? accent : Theme.Gray);

            var badgeCenter = new Vector2(drawRect.X + 30f, drawRect.Y + 36f);
            Raylib.DrawCircleV(badgeCenter, 15f, settings.NarrationEnabled ? accent : Theme.Gray);
            Text.DrawCentered(v.ShortName[..1], badgeCenter, 17f, Color.White, bold: true);
            Text.Draw(v.ShortName, drawRect.X + 52f, drawRect.Y + 24f, 19f, Theme.Text, bold: true);
            if (selected)
            {
                var ckCenter = new Vector2(drawRect.X + drawRect.Width - 20f, drawRect.Y + 32f);
                Raylib.DrawCircleV(ckCenter, 10f, accent);
                Shapes.DrawCheck(ckCenter, 11f, Color.White);
            }

            Text.DrawWrapped(v.Tagline, new Vector2(drawRect.X + 12f, drawRect.Y + 56f), drawRect.Width - 24f, 13f, Theme.TextSoft, bold: selected, lineSpacing: 1.15f);

            if (Input.ClickedIn(rect))
            {
                settings.VoicePersona = v.Persona;
                _voiceCardLift[i].AddImpulse(-48f);
                ApplyAndPersist(settings);
                Services.Speech.SpeakPreview(v.Persona, forceWhenMuted: true);
            }
        }

        // 3. Fluent Speaking Speed + Live Preview button
        Text.Draw("Ritmo da fala:", card.X + 24f, card.Y + 244f, 16.5f, Theme.Text, bold: true);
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
            var rect = new Rectangle(card.X + 24f + (i * (spW + spGap)), card.Y + 268f, spW, 44f);
            if (Widgets.Button(rect, label, selected ? Theme.Primary : Theme.Background, selected ? Color.White : Theme.Text, fontSize: 16.5f))
            {
                settings.SpeechSpeed = speed;
                ApplyAndPersist(settings);
                Services.Speech.SpeakPreview(settings.VoicePersona, forceWhenMuted: true);
            }
        }

        if (Widgets.Button(new Rectangle(card.X + 398f, card.Y + 268f, 172f, 44f), "Ouvir Prévia", Theme.Sea, Color.White, fontSize: 16.5f))
        {
            Services.Sfx.Play(SfxId.Click);
            Services.ApplySettings(settings);
            Services.Speech.SpeakPreview(settings.VoicePersona, forceWhenMuted: true);
        }

        // 4. Effects & Music Volume sliders
        var fxPct = (int)Math.Round(settings.EffectsVolume * 100f);
        Text.Draw($"Volume dos efeitos sonoros: {fxPct}%", card.X + 24f, card.Y + 326f, 16f, Theme.Text, bold: true);
        var newFx = Widgets.Slider(new Rectangle(card.X + 32f, card.Y + 352f, card.Width - 64f, 26f), settings.EffectsVolume, Theme.Primary);
        if (MathF.Abs(newFx - settings.EffectsVolume) > 0.005f)
        {
            settings.EffectsVolume = newFx;
            Services.ApplySettings(settings);
        }

        var musPct = (int)Math.Round(settings.MusicVolume * 100f);
        Text.Draw($"Volume da música de fundo: {musPct}%", card.X + 24f, card.Y + 392f, 16f, Theme.Text, bold: true);
        var newMus = Widgets.Slider(new Rectangle(card.X + 32f, card.Y + 420f, 412f, 26f), settings.MusicVolume, Theme.Orange);
        if (MathF.Abs(newMus - settings.MusicVolume) > 0.005f)
        {
            settings.MusicVolume = newMus;
            Services.ApplySettings(settings);
        }

        Text.Draw("Música:", card.X + 486f, card.Y + 392f, 15.5f, Theme.Text, bold: true);
        if (Widgets.Toggle(new Rectangle(card.X + 486f, card.Y + 414f, 84f, 36f), settings.MusicEnabled))
        {
            settings.MusicEnabled = !settings.MusicEnabled;
            ApplyAndPersist(settings);
        }
    }

    // -------------------------------------------------------------------------
    // TAB 1: 5-TIER GRAPHICS LEVELING, LOCAL GPU AUTO-DETECTION & PREFERRED BIOME
    // -------------------------------------------------------------------------
    private void DrawGraphicsLevelingCard(ProfileSettings settings)
    {
        var card = new Rectangle(32, 144, 594, 464);
        Shapes.DrawCard(card, Theme.Panel, Theme.Sea.WithAlpha(0.55f), 0.08f, 2.5f, shadow: true);

        Text.Draw("Nivelamento Gráfico & GPU Local", card.X + 24f, card.Y + 18f, 22f, Theme.PrimaryDark, bold: true);

        // Detected local hardware readout card (PII-free)
        var hw = Services.Hardware;
        var resolved = Services.ActiveHardwareProfile;
        var gpuClassText = resolved.DetectedGpuClass switch
        {
            GpuClass.LegacyOrSoftware => "GPU Legada / Software",
            GpuClass.BaselineIntegrated => "GPU Integrada (Linha de Base 8 GB)",
            GpuClass.ModernIntegratedOrEntryDiscrete => "GPU Integrada Moderna / Entrada",
            GpuClass.PerformanceDiscrete => "GPU Dedicada de Alto Desempenho",
            _ => "GPU Integrada",
        };

        var hwBox = new Rectangle(card.X + 24f, card.Y + 52f, card.Width - 48f, 74f);
        Shapes.DrawCard(hwBox, Theme.Background, Theme.Primary.WithAlpha(0.32f), 0.22f, 1.8f, shadow: false);
        Text.Draw($"Placa detectada: {resolved.DetectedGpuLabel}", hwBox.X + 16f, hwBox.Y + 10f, 16f, Theme.PrimaryDark, bold: true);
        Text.Draw(
            string.Create(CultureInfo.InvariantCulture, $"RAM: {hw.TotalRamGb:0.0} GB • Núcleos: {hw.LogicalCpuCores} • Classe: {gpuClassText}"),
            hwBox.X + 16f,
            hwBox.Y + 32f,
            13.5f,
            Theme.Text);
        Text.Draw(resolved.SummaryLabel, hwBox.X + 16f, hwBox.Y + 52f, 13f, Theme.Sea.Darken(0.18f), bold: true);

        // 5 Preset Selector buttons (Auto / Baixo / Médio / Alto / Ultra)
        Text.Draw("Perfil gráfico (Médio = padrão 8 GB RAM / GPU integrada):", card.X + 24f, card.Y + 138f, 16f, Theme.Text, bold: true);

        (GraphicsQualityTier Tier, string Label, string Desc, Color Accent)[] presets =
        [
            (GraphicsQualityTier.Auto, "Automático", "Lê a GPU local e ajusta em tempo real priorizando 60 FPS", Theme.Primary),
            (GraphicsQualityTier.Low, "Baixo", "Ultra-leve para PCs simples (< 8 GB / vídeo legado)", Theme.Gray.Darken(0.15f)),
            (GraphicsQualityTier.Medium, "Médio", "Linha de base oficial 8 GB RAM + GPU integrada (720p, 5 camadas)", Theme.Sea),
            (GraphicsQualityTier.High, "Alto", "900p • 6 camadas, raios de sol, reflexos na água e RC 2D 480p", Theme.Orange),
            (GraphicsQualityTier.Ultra, "Ultra", "1080p • máxima riqueza, 4 cascatas RC 2D e micro-atmosfera", Theme.Purple),
        ];

        for (var i = 0; i < presets.Length; i++)
        {
            var (tier, label, desc, accent) = presets[i];
            var selected = settings.GraphicsQuality == tier;
            var row = new Rectangle(card.X + 24f, card.Y + 164f + (i * 44f), card.Width - 48f, 38f);
            var fill = selected ? accent.Lighten(0.84f) : Theme.Background;
            var border = selected ? accent : Theme.Gray.WithAlpha(0.55f);
            Shapes.DrawCard(row, fill, border, 0.35f, selected ? 2.6f : 1.5f, shadow: false);

            var tag = new Rectangle(row.X + 8f, row.Y + 6f, 118f, 26f);
            Raylib.DrawRectangleRounded(tag, 0.45f, 6, selected ? accent : Theme.Panel);
            Text.DrawInRect(label, tag, 14.5f, selected ? Color.White : Theme.Text, bold: true);
            Text.Draw(desc, row.X + 136f, row.Y + 11f, 13f, selected ? Theme.Text : Theme.TextSoft, bold: selected);

            if (Input.ClickedIn(row))
            {
                settings.GraphicsQuality = tier;
                ApplyAndPersist(settings);
            }
        }

        // Performance-First Dynamic Protection switch
        var protBox = new Rectangle(card.X + 24f, card.Y + 392f, card.Width - 48f, 56f);
        var protOn = settings.DynamicPerformanceProtection;
        Shapes.DrawCard(protBox, protOn ? Theme.Green.WithAlpha(0.12f) : Theme.Background, protOn ? Theme.Green : Theme.Gray, 0.28f, 2f, shadow: false);
        Text.Draw("Proteção automática de 60 FPS (Performance-First):", protBox.X + 14f, protBox.Y + 8f, 15.5f, Theme.Text, bold: true);
        Text.Draw("Reduz efeitos pesados se o PC oscilar; Lexend intacta.", protBox.X + 14f, protBox.Y + 30f, 12.5f, Theme.TextSoft);
        if (Widgets.Toggle(new Rectangle(protBox.X + protBox.Width - 94f, protBox.Y + 10f, 80f, 36f), protOn))
        {
            settings.DynamicPerformanceProtection = !protOn;
            ApplyAndPersist(settings);
        }
    }

    private void DrawFeatureTogglesAndThemeCard(ProfileSettings settings)
    {
        var card = new Rectangle(654, 144, 594, 464);
        Shapes.DrawCard(card, Theme.Panel, Theme.Orange.WithAlpha(0.55f), 0.08f, 2.5f, shadow: true);

        Text.Draw("Elementos Gráficos Chave (Ajuste Fino)", card.X + 24f, card.Y + 18f, 21f, Theme.PrimaryDark, bold: true);

        var ov = settings.GraphicsOverrides;
        var eff = Services.EffectiveFeatures;

        if (ov.HasAnyOverride)
        {
            if (Widgets.Button(new Rectangle(card.X + 412f, card.Y + 14f, 158f, 32f), "Usar Padrão", Theme.Background, Theme.PrimaryDark, fontSize: 13.5f))
            {
                ov.ResetAll();
                ApplyAndPersist(settings);
            }
        }

        // 6 Granular Graphic Feature Switches (toggle ON / OFF overriding preset cleanly)
        (string Label, string Hint, bool Active, bool IsCustom, Action Toggle)[] toggles =
        [
            ("Iluminação Global 2D (RC 2D)", "Luz mágica sem ruído (fogueira, farol, vaga-lumes)", eff.RadianceCascadesEnabled, ov.RadianceCascades.HasValue, () => ov.RadianceCascades = !eff.RadianceCascadesEnabled),
            ("Reflexos Animados na Água", "Brilho solar/lunar ondulado em Praia e Rio", eff.WaterReflections, ov.WaterReflections.HasValue, () => ov.WaterReflections = !eff.WaterReflections),
            ("Sombras Projetadas & Contato", "Sombras de palmeiras, casinhas, deck e personagens", eff.CastShadows, ov.CastShadows.HasValue, () => ov.CastShadows = !eff.CastShadows),
            ("Raios de Sol & Atmosfera", "Raios crepusculares suaves e névoa noturna", eff.AtmosphericEffects, ov.AtmosphericEffects.HasValue, () => ov.AtmosphericEffects = !eff.AtmosphericEffects),
            ("Física XPBD (Cordas/Pontes)", "Bandeirinhas, pontes pênseis e cordas de balões", eff.XpbdPhysicsEnabled, ov.XpbdPhysics.HasValue, () => ov.XpbdPhysics = !eff.XpbdPhysicsEnabled),
            ("Fauna Viva (Flow Fields)", "Borboletas e vaga-lumes desviando das letras", eff.AmbientFaunaEnabled, ov.AmbientFauna.HasValue, () => ov.AmbientFauna = !eff.AmbientFaunaEnabled),
        ];

        for (var i = 0; i < toggles.Length; i++)
        {
            var (label, hint, active, isCustom, toggle) = toggles[i];
            var ry = card.Y + 56f + (i * 46f);
            Text.Draw(isCustom ? $"{label} *" : label, card.X + 24f, ry, 15.5f, Theme.Text, bold: true);
            Text.Draw(hint, card.X + 24f, ry + 20f, 12.5f, Theme.TextSoft);
            if (Widgets.Toggle(new Rectangle(card.X + card.Width - 104f, ry + 3f, 78f, 34f), active))
            {
                toggle();
                ApplyAndPersist(settings);
            }
        }

        // Preferred Brazilian Scenic Biome Selector (coherence across Menu, Profiles & Loading!)
        Raylib.DrawLineEx(new Vector2(card.X + 24f, card.Y + 340f), new Vector2(card.X + card.Width - 24f, card.Y + 340f), 1.5f, Theme.Gray.WithAlpha(0.45f));
        Text.Draw("Cenário favorito (Tela Principal e Carregamento):", card.X + 24f, card.Y + 354f, 16f, Theme.PrimaryDark, bold: true);
        Text.Draw("Sincronizado automaticamente com a Triagem e alterável a qualquer momento.", card.X + 24f, card.Y + 378f, 12.5f, Theme.TextSoft);

        var currentTheme = Services.ActivePreferredTheme;
        const float bW = 102f;
        const float bGap = 9f;
        for (var i = 0; i < BiomeOptions.Length; i++)
        {
            var (bTheme, bLabel) = BiomeOptions[i];
            var sel = currentTheme == bTheme;
            var accent = CardDeckRenderer.GetBiomeAccent(bTheme);
            var rect = new Rectangle(card.X + 24f + (i * (bW + bGap)), card.Y + 404f, bW, 44f);
            if (Widgets.Button(rect, bLabel, sel ? accent : Theme.Background, sel ? Color.White : Theme.Text, fontSize: 15f))
            {
                Services.SetPreferredTheme(bTheme);
                ApplyAndPersist(settings);
            }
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
