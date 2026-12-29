using System.Globalization;
using System.Numerics;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Simulation;
using AlphaKids.Domain.Toon.Lala;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Art;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.Scenes;

/// <summary>Destination screen when closing <see cref="SettingsScene"/>.</summary>
public enum SettingsReturnTarget
{
    WorldMap = 0,
    Splash = 1,
    IslandMap = 2,
}

/// <summary>
/// Educator-facing accessibility, natural pt-BR narration, audio mix bus (with independent Narration Volume),
/// 5-tier local-GPU graphics leveling, and preferred scenic biome settings screen (ADR-0011 / Stage P-02).
/// Works both with an active child profile AND directly from the Splash screen (editing device defaults).
/// </summary>
public sealed class SettingsScene(
    GameServices services,
    int initialTab = 0,
    SettingsReturnTarget returnTo = SettingsReturnTarget.WorldMap,
    int returnWorldId = 1,
    bool illustratedArt = true) : Scene(services), IPaintedBackdropScene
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

    private static readonly string[] VoiceCardIds = [.. Enum.GetValues<VoicePersona>().Select(p => $"voice_card_{p}")];
    private static readonly (SpeechSpeed Speed, string Label)[] SpeedOptions =
    [
        (SpeechSpeed.Slow, "Suave"),
        (SpeechSpeed.Normal, "Normal"),
        (SpeechSpeed.Fast, "Rápida"),
    ];

    private static readonly (GraphicsQualityTier Tier, string Label, string Desc)[] PresetOptions =
    [
        (GraphicsQualityTier.Auto, "Automático", "Lê a GPU local e ajusta em tempo real priorizando 60 FPS"),
        (GraphicsQualityTier.Low, "Baixo", "Ultra-leve para PCs simples (< 8 GB / vídeo legado)"),
        (GraphicsQualityTier.Medium, "Médio", "Linha de base oficial 8 GB RAM + GPU integrada (720p, 5 camadas)"),
        (GraphicsQualityTier.High, "Alto", "900p • 6 camadas, raios de sol, reflexos na água e RC 2D 480p"),
        (GraphicsQualityTier.Ultra, "Ultra", "1080p • máxima riqueza, 4 cascatas RC 2D e micro-atmosfera"),
    ];

    private static readonly (string Label, string CustomLabel, string Hint)[] FeatureRows =
    [
        Row("Iluminação Global 2D (RC 2D)", "Luz mágica sem ruído (fogueira, farol, vaga-lumes)"),
        Row("Reflexos Animados na Água", "Brilho solar/lunar ondulado em Praia e Rio"),
        Row("Sombras Projetadas & Contato", "Sombras de palmeiras, casinhas, deck e personagens"),
        Row("Raios de Sol & Atmosfera", "Raios crepusculares suaves e névoa noturna"),
        Row("Física XPBD (Cordas/Pontes)", "Bandeirinhas, pontes pênseis e cordas de balões"),
        Row("Fauna Viva (Flow Fields)", "Borboletas e vaga-lumes desviando das letras"),
    ];

    private static (string Label, string CustomLabel, string Hint) Row(string label, string hint) =>
        (label, label + " *", hint);

    // Textos montados só quando o valor muda (0 B por quadro com a tela parada)
    private readonly CachedText<string> _heading = new(static name => $"Configurações — {name}");
    private readonly CachedText<(string Gpu, string Tier)> _gpuInfo = new(static k => $"GPU: {k.Gpu} • Perfil ativo: {k.Tier}");
    private readonly CachedText<(string Voice, string Engine)> _voiceInfo = new(static k => $"{k.Voice} • {k.Engine}");
    private readonly CachedText<int> _voiceHeading = new(static n => $"Escolha a voz ({n} vozes reais distintas neste PC):");
    private readonly CachedText<int> _narrationLabel = new(static pct => $"Volume da narração: {pct}%");
    private readonly CachedText<int> _masterLabel = new(static pct => $"Volume geral (criança): {pct}%");
    private readonly CachedText<int> _effectsLabel = new(static pct => $"Efeitos sonoros: {pct}%");
    private readonly CachedText<int> _musicLabel = new(static pct => $"Música: {pct}%");
    private readonly CachedText<string> _gpuDetected = new(static label => $"Placa detectada: {label}");
    private readonly CachedText<(double Ram, int Cores, string Class)> _hardwareLine = new(static k =>
        string.Create(CultureInfo.InvariantCulture, $"RAM: {k.Ram:0.0} GB • Núcleos: {k.Cores} • Classe: {k.Class}"));

    private readonly List<VoicePersonaDescriptor> _voices = [];
    private IReadOnlyList<VoicePersona>? _voicesSource;
    private string? _diagnosticsLine;

    private readonly VariationalSpring1D[] _voiceCardLift =
    [
        new(0f, frequencyHz: 6.5f, dampingRatio: 0.62f),
        new(0f, frequencyHz: 6.5f, dampingRatio: 0.62f),
        new(0f, frequencyHz: 6.5f, dampingRatio: 0.62f),
    ];

    // Casca ilustrada (atlas local ui_universal): sem ele, o mesmo layout é desenhado em vetor
    private static readonly string[] SessionLengthLabels = [.. SessionLengthOptions.Select(n => n.ToString(CultureInfo.InvariantCulture))];
    private static readonly Color HeadingNavy = new(33, 56, 82, 255);
    private static readonly Color HeadingTeal = new(31, 88, 102, 255);
    private static readonly Color HeadingRust = new(160, 66, 40, 255);

    private readonly IllustratedUiKit _kit = new(
        services.ToonAtlases,
        "ui_frame_topbar_parchment", "ui_btn_round_rope_back_idle", "ui_frame_plaque_rope_leaves",
        "ui_tab_teal_leaves_active", "ui_tab_wood_idle", "ui_banner_ribbon_green", "ui_frame_panel_parchment_rope",
        "ui_frame_row_option_active", "ui_frame_row_option_idle", "ui_btn_option_teal_active", "ui_btn_option_wood_idle",
        "ui_frame_card_inset_green", "ui_frame_card_inset_cream", "ui_toggle_switch_active", "ui_toggle_switch_idle",
        "ui_btn_chip_teal_active", "ui_btn_chip_wood_idle", "ui_btn_wood_blue_idle", "ui_btn_rope_green_wide_idle",
        "ui_pill_reward_green");

    private readonly bool _illustratedArt = illustratedArt;

    /// <summary>Verdadeiro quando a tela está com a casca ilustrada do atlas local.</summary>
    internal bool IsIllustrated => _illustratedArt && _kit.IsAvailable;

    private Color Ink => IsIllustrated ? ToonPalette.ReadText : Theme.Text;
    private Color Soft => IsIllustrated ? ToonPalette.ReadText : Theme.TextSoft;
    private Color Heading => IsIllustrated ? HeadingTeal : Theme.PrimaryDark;

    private readonly SettingsReturnTarget _returnTo = returnTo;
    private readonly int _returnWorldId = Math.Clamp(returnWorldId, 1, 5);

    private ChildProfile? _profile;
    private ProfileSettings _settings = new();

    // Retratos texturizados das vozes (um por persona); sem a arte local o selo usa o desenho vetorial
    private const float PortraitSide = 38f;
    private readonly CharacterRigActor?[] _portraits = new CharacterRigActor?[Enum.GetValues<VoicePersona>().Length];
    private readonly bool[] _portraitTried = new bool[Enum.GetValues<VoicePersona>().Length];
    private readonly Vector2[] _portraitCenters = new Vector2[Enum.GetValues<VoicePersona>().Length];
    private int _activeTab = Math.Clamp(initialTab, 0, 1);

    internal int ActiveTab => _activeTab;
    private bool _savedFlash;
    private float _savedFlashTimer;
    private bool _narrationVolumeDirty;

    public override SubtitleDockMode SubtitleDock => SubtitleDockMode.BottomLeft;

    public override void Enter()
    {
        _profile = Services.CurrentProfile;
        _settings = _profile?.Settings ?? Services.DeviceSettings;
        _savedFlash = false;
        _savedFlashTimer = 0f;
        _narrationVolumeDirty = false;
        _voicesSource = null;
        _diagnosticsLine = null;
        Services.ApplySettings(_settings);
        PrepareArt();
    }

    private void PrepareArt()
    {
        if (_illustratedArt)
            _kit.Prepare(Services.QualityManager.ActiveProfile);
    }

    protected override void OnUpdate(float dt)
    {
        PrepareArt();
        if (_savedFlashTimer > 0f)
        {
            _savedFlashTimer -= dt;
            if (_savedFlashTimer <= 0f) _savedFlash = false;
        }

        for (var i = 0; i < _voiceCardLift.Length; i++)
            _voiceCardLift[i].Step(dt);

        UpdateVoicePortraits(dt);

        // Play live voice sample right when the adult finishes dragging/clicking the Narration Volume slider!
        if (_narrationVolumeDirty && !Input.Down)
        {
            _narrationVolumeDirty = false;
            Services.NotifyDeviceSettingsEdited(voiceEdited: true);
            Services.SaveProfile();
            Services.Speech.SpeakPreview(_settings.VoicePersona, forceWhenMuted: true);
        }

        if (Input.KeyPressed(KeyboardKey.Escape))
            SaveAndReturn();
    }

    protected override void OnDraw()
    {
        DrawBackdrop();

        DrawTopBar();
        DrawTabSelector();

        if (_activeTab == 0)
        {
            DrawReadingCard(_settings);
            DrawAudioVoiceCard(_settings);
        }
        else
        {
            DrawGraphicsLevelingCard(_settings);
            DrawFeatureTogglesAndThemeCard(_settings);
        }

        // Bottom Save & Return button (clean 16px margin above footer)
        var save = new Rectangle(460, 622, 360, 56);
        if (IsIllustrated
                ? _kit.Button(new Rectangle(457, 616, 366, 68), "ui_btn_rope_green_wide_idle", "Salvar e Voltar", 24f, Color.White, shadow: true)
                : Button(save, "Salvar e Voltar", Theme.Green, Color.White, 24f))
        {
            SaveAndReturn();
        }

        if (_savedFlash)
        {
            var toast = new Rectangle(844, 628, 224, 44);
            if (IsIllustrated)
            {
                _kit.Panel("ui_pill_reward_green", toast, Color.White, toast.Height / 30f);
                IllustratedUiKit.Centered("Salvo!", toast, 20f, Color.White, bold: true);
            }
            else
            {
                Card(toast, Theme.Green.WithAlpha(0.18f), Theme.Green, 0.45f, 2f);
                IllustratedUiKit.Centered("Salvo!", toast, 20f, Theme.GreenDark, bold: true);
            }
        }

        if (!Raylib.IsWindowReady())
            return;

        if (IsIllustrated)
            Raylib.DrawRectangleRounded(new Rectangle(498f, 693f, 284f, 23f), 0.9f, 8, ToonPalette.ReadBackground.WithAlpha(0.9f));
        BrandFooter.Draw(lightText: false, rightAligned: false, y: 704f);
    }

    // -------------------------------------------------------------------------
    // Primitivas das duas cascas: o desenho é pulado sem janela e o toque continua valendo
    // -------------------------------------------------------------------------
    private void DrawBackdrop()
    {
        if (!Raylib.IsWindowReady())
            return;

        // Cenário favorito parado (sem movimento atrás das áreas de leitura)
        if (IsIllustrated)
            Services.Backdrop.Draw(Services.ActivePreferredTheme, Services.QualityManager.ActiveProfile, 0f);
        else
            Raylib.DrawRectangle(0, 0, VirtualScreen.Width, VirtualScreen.Height, Theme.Background);
    }

    private static bool Button(Rectangle rect, string label, Color fill, Color text, float fontSize) =>
        Raylib.IsWindowReady()
            ? Widgets.Button(rect, label, fill, text, fontSize: fontSize)
            : Input.ClickedIn(rect);

    // Escolha entre opções: a área de toque ilustrada contém sempre a área vetorial
    private bool Option(
        Rectangle rect,
        Rectangle artRect,
        string label,
        bool selected,
        Color vectorAccent,
        float fontSize,
        string activeArt,
        string idleArt)
    {
        return IsIllustrated
            ? _kit.Button(artRect, selected ? activeArt : idleArt, label, fontSize, selected ? Color.White : ToonPalette.ReadText, shadow: selected)
            : Button(rect, label, selected ? vectorAccent : Theme.Background, selected ? Color.White : Theme.Text, fontSize);
    }

    // Aba: o rótulo fica entre as folhas e notas pintadas nas pontas da arte escolhida
    private bool Tab(Rectangle rect, Rectangle artRect, string label, bool selected, Color vectorAccent)
    {
        if (!IsIllustrated)
            return Button(rect, label, selected ? vectorAccent : Theme.Panel, selected ? Color.White : Theme.Text, 17f);

        var clicked = _kit.Button(artRect, selected ? "ui_tab_teal_leaves_active" : "ui_tab_wood_idle", "", 17f, Color.White);
        var face = new Rectangle(artRect.X + 46f, artRect.Y, artRect.Width - 92f, artRect.Height);
        if (selected)
            IllustratedUiKit.Centered(label, new Rectangle(face.X, face.Y + 2f, face.Width, face.Height), 17f, new Color(30, 22, 12, 170), bold: true);
        IllustratedUiKit.Centered(label, face, 17f, selected ? Color.White : ToonPalette.ReadText, bold: true);
        return clicked;
    }

    private bool Switch(Rectangle rect, bool value) =>
        IsIllustrated ? _kit.Toggle(rect, value)
        : Raylib.IsWindowReady() ? Widgets.Toggle(rect, value)
        : Input.ClickedIn(rect);

    private static float Slider(Rectangle rect, float value, Color color) =>
        Raylib.IsWindowReady() ? Widgets.Slider(rect, value, color) : value;

    private static void Card(Rectangle rect, Color fill, Color border, float roundness, float thickness, bool shadow = false)
    {
        if (Raylib.IsWindowReady())
            Shapes.DrawCard(rect, fill, border, roundness, thickness, shadow);
    }

    private static void Say(string text, float x, float y, float size, Color color, bool bold = false) =>
        IllustratedUiKit.Label(text, x, y, size, color, bold);

    // Caixa interna: moldura do atlas ou o cartão vetorial de sempre
    private void Box(Rectangle rect, string art, Color fill, Color border, float roundness, float thickness)
    {
        if (IsIllustrated)
            _kit.Panel(art, rect, Color.White);
        else
            Card(rect, fill, border, roundness, thickness);
    }

    // Painel grande: pergaminho com cordas e miolo de leitura em creme liso (Zona A)
    private void MainPanel(Rectangle card, Color vectorBorder)
    {
        if (!IsIllustrated)
        {
            Card(card, Theme.Panel, vectorBorder, 0.08f, 2.5f, shadow: true);
            return;
        }

        var art = new Rectangle(card.X - 9f, card.Y - 5f, card.Width + 18f, card.Height + 10f);
        _kit.Panel("ui_frame_panel_parchment_rope", art, Color.White);
        IllustratedUiKit.ReadingSurface(art, 21f, 19f, 30f);
    }

    private void DrawTopBar()
    {
        if (IsIllustrated)
        {
            _kit.Panel("ui_frame_topbar_parchment", new Rectangle(0f, 0f, VirtualScreen.Width, 80f), Color.White);
        }
        else if (Raylib.IsWindowReady())
        {
            Raylib.DrawRectangle(0, 0, VirtualScreen.Width, 76, Theme.Panel);
            Raylib.DrawLineEx(new Vector2(0, 76), new Vector2(VirtualScreen.Width, 76), 2f, Theme.Gray.WithAlpha(0.55f));
        }

        var backCenter = new Vector2(46, 38);
        bool back;
        if (IsIllustrated)
        {
            back = _kit.RoundButton(backCenter, 31f, "ui_btn_round_rope_back_idle");
        }
        else
        {
            back = Raylib.IsWindowReady()
                ? Widgets.CircleButton(backCenter, 26, Theme.Background, static (p, sz) => Shapes.DrawBackArrow(p, sz, Theme.Text))
                : Input.ClickedInCircle(backCenter, 26);
        }

        if (back)
        {
            SaveAndReturn();
            return;
        }

        var heading = _profile is not null
            ? _heading.For(_profile.Name)
            : "Configurações Gerais";
        Say(heading, 88, 21, 28f, IsIllustrated ? HeadingNavy : Theme.PrimaryDark, bold: true);

        var tierShort = HardwareTierAdvisor.GetTierShortName(Services.EffectiveFeatures.EffectiveTier);
        var infoLabel = _activeTab == 1
            ? _gpuInfo.For((Services.ActiveHardwareProfile.DetectedGpuLabel, tierShort))
            : !_settings.NarrationEnabled
                ? "Narração desligada (modo silencioso)"
                : Services.Speech.IsAvailable
                    ? _voiceInfo.For((Services.Speech.VoiceName, Services.Speech.EngineName))
                    : "Voz do sistema indisponível (modo silencioso)";

        if (IsIllustrated)
        {
            _kit.Panel("ui_frame_plaque_rope_leaves", new Rectangle(592f, 8f, 668f, 60f), Color.White);
            IllustratedUiKit.Centered(infoLabel, new Rectangle(650f, 8f, 552f, 60f), 14.5f, ToonPalette.ReadText, bold: true);
            return;
        }

        var pill = new Rectangle(580, 18, 672, 40);
        Card(pill, Theme.Background, Theme.Primary.WithAlpha(0.35f), 0.45f, 1.5f);
        IllustratedUiKit.Centered(infoLabel, pill, 13.5f, Theme.TextSoft, bold: true);
    }

    private void DrawTabSelector()
    {
        var tab0 = new Rectangle(32f, 88f, 340f, 44f);
        var tab1 = new Rectangle(384f, 88f, 390f, 44f);

        // A aba escolhida usa a arte com folhas (mais alta); as duas áreas contêm a área vetorial
        var tab0Art = _activeTab == 0 ? new Rectangle(32f, 82f, 340f, 56f) : new Rectangle(32f, 86f, 340f, 48f);
        if (Tab(tab0, tab0Art, "Leitura, Acessibilidade & Vozes", _activeTab == 0, Theme.Primary))
        {
            Services.Sfx.Play(SfxId.Click);
            _activeTab = 0;
        }

        var tab1Art = _activeTab == 1 ? new Rectangle(384f, 82f, 390f, 56f) : new Rectangle(384f, 86f, 390f, 48f);
        if (Tab(tab1, tab1Art, "Gráficos, GPU & Cenário Favorito", _activeTab == 1, Theme.Sea))
        {
            Services.Sfx.Play(SfxId.Click);
            _activeTab = 1;
        }

        var statusBadge = new Rectangle(800f, 92f, 448f, 36f);
        var protectLabel = _settings.DynamicPerformanceProtection
            ? "Proteção 60 FPS: ATIVA (performance acima da beleza)"
            : "Proteção 60 FPS: Manual";
        if (IsIllustrated)
        {
            var ribbon = new Rectangle(800f, 90f, 448f, 40f);
            _kit.Panel("ui_banner_ribbon_green", ribbon, Color.White);
            IllustratedUiKit.Centered(protectLabel, new Rectangle(822f, 90f, 404f, 40f), 13.5f, ToonPalette.ReadText, bold: true);
            return;
        }

        Card(statusBadge, Theme.Green.WithAlpha(0.12f), Theme.Green.WithAlpha(0.45f), 0.45f, 1.5f);
        IllustratedUiKit.Centered(protectLabel, statusBadge, 13.5f, Theme.GreenDark, bold: true);
    }

    // -------------------------------------------------------------------------
    // TAB 0: READING, ACCESSIBILITY & NATURAL VOICES
    // -------------------------------------------------------------------------
    // Retratos das vozes: o cartão é desenhado primeiro e o centro do selo alimenta a pose no quadro seguinte
    private void UpdateVoicePortraits(float dt)
    {
        var profile = Services.QualityManager.ActiveProfile;
        for (var persona = 0; persona < _portraitCenters.Length; persona++)
        {
            var center = _portraitCenters[persona];
            if (center == default)
                continue;

            if (!_portraitTried[persona])
            {
                _portraitTried[persona] = true;
                _portraits[persona] = CharacterRigActor.TryCreate(Services, CharacterRigCatalog.CharacterIdFor((VoicePersona)persona));
            }

            if (_portraits[persona] is not { } portrait)
                continue;

            var (min, max) = portrait.Rig.HeadRestBounds;
            var scale = PortraitSide * 0.94f / MathF.Max(1f, MathF.Max(max.X - min.X, max.Y - min.Y));
            var talking = _settings.VoicePersona == (VoicePersona)persona && Services.Speech.IsSpeaking;
            portrait.Update(
                dt,
                center - ((min + max) * 0.5f * scale),
                portrait.Rig.RestHeight * scale,
                facing: 1,
                talking ? LalaExpression.Speaking : LalaExpression.Neutral,
                pointTarget: null,
                talking ? Services.Speech.CurrentSpeechAmplitude : 0f,
                protectedZone: null,
                profile);
        }
    }

    internal Rectangle VisualComfortToggleRect => new(32f + 486f, 144f + 286f, 84f, 38f);

    private void DrawReadingCard(ProfileSettings settings)
    {
        var card = new Rectangle(32, 144, 594, 464);
        MainPanel(card, Theme.Primary.WithAlpha(0.42f));

        Say("Leitura e Acessibilidade", card.X + 24f, card.Y + 14f, 21f, Heading, bold: true);

        // 1. Letter Case selector
        Say("Tipo de letra nos exercícios:", card.X + 24f, card.Y + 44f, 16.5f, Ink, bold: true);
        var upperActive = settings.LetterCase == LetterCase.Upper;
        var upperRect = new Rectangle(card.X + 24f, card.Y + 68f, 266f, 44f);
        if (Option(upperRect, upperRect, "MAIÚSCULA (Bastão)", upperActive, Theme.Primary, 17f, "ui_btn_option_teal_active", "ui_btn_option_wood_idle"))
        {
            settings.LetterCase = LetterCase.Upper;
            ApplyAndPersist(settings);
        }

        var lowerRect = new Rectangle(card.X + 304f, card.Y + 68f, 266f, 44f);
        if (Option(lowerRect, lowerRect, "minúscula", !upperActive, Theme.Primary, 18.5f, "ui_btn_option_teal_active", "ui_btn_option_wood_idle"))
        {
            settings.LetterCase = LetterCase.Lower;
            ApplyAndPersist(settings);
        }

        // 2. Always Show Syllable Colors toggle
        Say("Sempre colorir sílabas (azul / vermelho):", card.X + 24f, card.Y + 122f, 16.5f, Ink, bold: true);
        Say("Ajuda na segmentação silábica para crianças com dislexia.", card.X + 24f, card.Y + 144f, 13f, Soft);
        if (Switch(new Rectangle(card.X + 486f, card.Y + 122f, 84f, 38f), settings.AlwaysShowSyllableColors))
        {
            settings.AlwaysShowSyllableColors = !settings.AlwaysShowSyllableColors;
            ApplyAndPersist(settings);
        }

        // Live Typography Preview box
        var previewBox = new Rectangle(card.X + 24f, card.Y + 166f, card.Width - 48f, 54f);
        Box(previewBox, "ui_frame_card_inset_cream", Theme.Background, Theme.Primary.WithAlpha(0.3f), 0.25f, 2f);
        Say("Prévia:", previewBox.X + 16f, previewBox.Y + 18f, 15f, Soft, bold: true);
        if (Raylib.IsWindowReady())
        {
            Text.DrawSyllablesCentered(
                PreviewSyllables,
                new Vector2(previewBox.X + (previewBox.Width * 0.56f), previewBox.Y + 27f),
                36f,
                settings.AlwaysShowSyllableColors,
                Ink,
                bold: true);
        }

        // 3. Global Synchronized WCAG AAA Subtitles toggle
        Say("Legendas na tela (acessibilidade):", card.X + 24f, card.Y + 230f, 16.5f, Ink, bold: true);
        Say("Exibe todas as falas em legendas sincronizadas.", card.X + 24f, card.Y + 252f, 13f, Soft);
        if (Switch(new Rectangle(card.X + 486f, card.Y + 230f, 84f, 38f), settings.SubtitlesEnabled))
        {
            settings.SubtitlesEnabled = !settings.SubtitlesEnabled;
            ApplyAndPersist(settings);
        }

        // 4. Visual / Vestibular Comfort Mode toggle (ADR-0026 — zero PII persistence)
        Say("Modo de Conforto Visual (menos movimento):", card.X + 24f, card.Y + 286f, 16.5f, Ink, bold: true);
        Say("Pausa brilhos, partículas e animações decorativas.", card.X + 24f, card.Y + 308f, 13f, Soft);
        if (Switch(new Rectangle(card.X + 486f, card.Y + 286f, 84f, 38f), settings.VisualComfortMode))
        {
            settings.VisualComfortMode = !settings.VisualComfortMode;
            ApplyAndPersist(settings);
        }

        // 5. Session Length selector (6, 8, 10, 12)
        Say("Desafios por sessão:", card.X + 24f, card.Y + 344f, 16.5f, Ink, bold: true);
        Say("Recomendamos 8 desafios (cerca de 8–10 minutos diários).", card.X + 24f, card.Y + 366f, 13f, Soft);

        const float optW = 126f;
        const float optGap = 14f;
        for (var i = 0; i < SessionLengthOptions.Length; i++)
        {
            var len = SessionLengthOptions[i];
            var selected = settings.SessionLength == len;
            var rect = new Rectangle(card.X + 24f + (i * (optW + optGap)), card.Y + 392f, optW, 46f);
            if (Option(rect, rect, SessionLengthLabels[i], selected, Theme.Orange, 21f, "ui_btn_chip_teal_active", "ui_btn_chip_wood_idle"))
            {
                settings.SessionLength = len;
                ApplyAndPersist(settings);
            }
        }
    }

    private void DrawAudioVoiceCard(ProfileSettings settings)
    {
        var card = new Rectangle(654, 144, 594, 464);
        MainPanel(card, Theme.Sea.WithAlpha(0.55f));

        Say("Vozes Naturais e Áudio (pt-BR)", card.X + 24f, card.Y + 18f, 22f, Heading, bold: true);

        // 1. Prominent Narration ON/OFF Switch
        var narrBox = new Rectangle(card.X + 24f, card.Y + 46f, card.Width - 48f, 48f);
        var narrBg = settings.NarrationEnabled ? Theme.Green.WithAlpha(0.12f) : Theme.Gray.WithAlpha(0.16f);
        var narrBorder = settings.NarrationEnabled ? Theme.Green.WithAlpha(0.55f) : Theme.Gray;
        Box(narrBox, settings.NarrationEnabled ? "ui_frame_card_inset_green" : "ui_frame_card_inset_cream", narrBg, narrBorder, 0.28f, 2f);

        Say("Narração por voz (falas):", narrBox.X + 16f, narrBox.Y + 7f, 16.5f, Ink, bold: true);
        Say(
            settings.NarrationEnabled ? "Ligada — todas as instruções são faladas (-16 LUFS)" : "Desligada — jogo sem narração de voz",
            narrBox.X + 16f,
            narrBox.Y + 28f,
            12.5f,
            IsIllustrated ? ToonPalette.ReadText : settings.NarrationEnabled ? Theme.GreenDark : Theme.TextSoft);

        if (Switch(new Rectangle(narrBox.X + narrBox.Width - 94f, narrBox.Y + 6f, 80f, 36f), settings.NarrationEnabled))
        {
            settings.NarrationEnabled = !settings.NarrationEnabled;
            ApplyAndPersist(settings, voiceEdited: true);
            if (settings.NarrationEnabled)
                Services.Speech.SpeakPreview(settings.VoicePersona, forceWhenMuted: false);
        }

        // 2. Only Genuinely Distinct Voice Personas Available on this PC (Stage P-02: never duplicate Maria!)
        var voices = AvailableVoices();

        var voiceHeading = voices.Count == 1
            ? "Voz disponível neste computador (1 voz distinta):"
            : _voiceHeading.For(voices.Count);
        Say(voiceHeading, card.X + 24f, card.Y + 102f, 15.5f, Ink, bold: true);

        const float vH = 82f;
        const float vGap = 12f;
        var vW = (card.Width - 48f - (vGap * Math.Max(0, voices.Count - 1))) / Math.Max(1, voices.Count);

        for (var i = 0; i < voices.Count; i++)
        {
            var v = voices[i];
            var selected = settings.VoicePersona == v.Persona;
            var accent = Theme.Hex(v.AccentColorHex);
            var rect = new Rectangle(card.X + 24f + (i * (vW + vGap)), card.Y + 124f, vW, vH);
            var hover = Input.IsHover(rect);
            _voiceCardLift[i].Target = selected ? -4f : hover ? -3f : 0f;
            var liftY = _voiceCardLift[i].Value;

            var drawRect = new Rectangle(rect.X, rect.Y + (liftY * 0.3f), rect.Width, rect.Height);
            if (IsIllustrated)
            {
                _kit.Panel(selected ? "ui_frame_row_option_active" : "ui_frame_row_option_idle", drawRect, Color.White);
            }
            else if (Raylib.IsWindowReady())
            {
                var fill = selected ? accent.Lighten(0.84f) : hover ? Theme.Panel : Theme.Background;
                var border = selected ? accent : hover ? accent.WithAlpha(0.65f) : Theme.Gray.WithAlpha(0.6f);
                (drawRect, _, _) = CardDeckRenderer.DrawCardSurface(new TactileCardSpec(
                    CardId: VoiceCardIds[(int)v.Persona],
                    Rect: drawRect,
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
            }

            if (Raylib.IsWindowReady())
            {
                Raylib.DrawRectangleRounded(
                    new Rectangle(drawRect.X + 14f, drawRect.Y + 8f, drawRect.Width - 28f, 4f),
                    0.8f,
                    6,
                    settings.NarrationEnabled ? accent : Theme.Gray);
            }

            var badgeCenter = new Vector2(drawRect.X + 27f, drawRect.Y + 31f);
            var badgeColor = settings.NarrationEnabled ? accent : Theme.Gray;
            var persona = (int)v.Persona;
            _portraitCenters[persona] = badgeCenter;
            if (Raylib.IsWindowReady())
                DrawVoiceBadge(v, badgeCenter, badgeColor, selected);

            Say(v.ShortName, drawRect.X + 50f, drawRect.Y + 21f, 18.5f, Ink, bold: true);
            if (Raylib.IsWindowReady())
            {
                if (selected)
                {
                    var ckCenter = new Vector2(drawRect.X + drawRect.Width - 20f, drawRect.Y + 30f);
                    Raylib.DrawCircleV(ckCenter, 10f, accent);
                    Shapes.DrawCheck(ckCenter, 11f, Color.White);
                }

                Text.DrawWrapped(v.Tagline, new Vector2(drawRect.X + 12f, drawRect.Y + 52f), drawRect.Width - 24f, 12.5f, Soft, bold: selected, lineSpacing: 1.10f);
            }

            if (Input.ClickedIn(rect))
            {
                settings.VoicePersona = v.Persona;
                _voiceCardLift[i].AddImpulse(-48f);
                ApplyAndPersist(settings, voiceEdited: true);
                Services.Speech.SpeakPreview(v.Persona, forceWhenMuted: true);
            }
        }

        // 3. Fluent Speaking Speed (Slow 0.88x / Normal 1.00x / Fast 1.12x) + Live Preview button
        Say("Ritmo da fala (padrão 1,00x):", card.X + 24f, card.Y + 216f, 15.5f, Ink, bold: true);
        const float spW = 114f;
        const float spGap = 10f;
        for (var i = 0; i < SpeedOptions.Length; i++)
        {
            var (speed, label) = SpeedOptions[i];
            var selected = settings.SpeechSpeed == speed;
            var rect = new Rectangle(card.X + 24f + (i * (spW + spGap)), card.Y + 238f, spW, 40f);
            var artRect = new Rectangle(rect.X, rect.Y - 3f, rect.Width, 46f);
            if (Option(rect, artRect, label, selected, Theme.Primary, 16f, "ui_btn_chip_teal_active", "ui_btn_chip_wood_idle"))
            {
                settings.SpeechSpeed = speed;
                ApplyAndPersist(settings, voiceEdited: true);
                Services.Speech.SpeakPreview(settings.VoicePersona, forceWhenMuted: true);
            }
        }

        var previewRect = new Rectangle(card.X + 398f, card.Y + 238f, 172f, 40f);
        if (IsIllustrated
                ? _kit.Button(new Rectangle(previewRect.X, previewRect.Y - 3f, previewRect.Width, 46f), "ui_btn_wood_blue_idle", "Ouvir Prévia", 16f, Color.White, shadow: true)
                : Button(previewRect, "Ouvir Prévia", Theme.Sea, Color.White, 16f))
        {
            Services.Sfx.Play(SfxId.Click);
            Services.ApplySettings(settings);
            Services.Speech.SpeakPreview(settings.VoicePersona, forceWhenMuted: true);
        }

        // 4. Independent Narration Volume (with live sample!) + Master Volume + SFX + Music sliders
        const float colW = 264f;
        var col1X = card.X + 24f;
        var col2X = card.X + 306f;

        var narPct = (int)Math.Round(settings.NarrationVolume * 100f);
        Say(_narrationLabel.For(narPct), col1X, card.Y + 294f, 15f, IsIllustrated ? ToonPalette.ReadText : Theme.GreenDark, bold: true);
        var newNar = Slider(new Rectangle(col1X + 4f, card.Y + 320f, colW - 8f, 24f), settings.NarrationVolume, Theme.Green);
        if (MathF.Abs(newNar - settings.NarrationVolume) > 0.005f)
        {
            settings.NarrationVolume = newNar;
            Services.ApplySettings(settings);
            _narrationVolumeDirty = true;
        }

        var masterPct = (int)Math.Round(settings.MasterVolume * 100f);
        Say(_masterLabel.For(masterPct), col2X, card.Y + 294f, 15f, Ink, bold: true);
        var newMaster = Slider(new Rectangle(col2X + 4f, card.Y + 320f, colW - 8f, 24f), settings.MasterVolume, Theme.Sea);
        if (MathF.Abs(newMaster - settings.MasterVolume) > 0.005f)
        {
            settings.MasterVolume = newMaster;
            Services.ApplySettings(settings);
            Services.NotifyDeviceSettingsEdited();
        }

        var fxPct = (int)Math.Round(settings.EffectsVolume * 100f);
        Say(_effectsLabel.For(fxPct), col1X, card.Y + 368f, 15f, Ink, bold: true);
        var newFx = Slider(new Rectangle(col1X + 4f, card.Y + 394f, colW - 8f, 24f), settings.EffectsVolume, Theme.Primary);
        if (MathF.Abs(newFx - settings.EffectsVolume) > 0.005f)
        {
            settings.EffectsVolume = newFx;
            Services.ApplySettings(settings);
        }

        var musPct = (int)Math.Round(settings.MusicVolume * 100f);
        Say(_musicLabel.For(musPct), col2X, card.Y + 368f, 15f, Ink, bold: true);
        var newMus = Slider(new Rectangle(col2X + 4f, card.Y + 394f, 174f, 24f), settings.MusicVolume, Theme.Orange);
        if (MathF.Abs(newMus - settings.MusicVolume) > 0.005f)
        {
            settings.MusicVolume = newMus;
            Services.ApplySettings(settings);
        }

        if (Switch(new Rectangle(col2X + 188f, card.Y + 388f, 76f, 34f), settings.MusicEnabled))
        {
            settings.MusicEnabled = !settings.MusicEnabled;
            ApplyAndPersist(settings);
        }

        Say(DiagnosticsLine(), card.X + 24f, card.Y + 434f, 12.2f, Soft);
    }

    private void DrawVoiceBadge(VoicePersonaDescriptor voice, Vector2 center, Color color, bool selected)
    {
        if (_portraits[(int)voice.Persona] is { IsDrawable: true } portrait)
        {
            // Retrato texturizado: recorte quadrado em volta da cabeça do rig
            var box = new Rectangle(center.X - (PortraitSide / 2f), center.Y - (PortraitSide / 2f), PortraitSide, PortraitSide);
            Raylib.DrawRectangleRounded(box, 0.4f, 8, color.WithAlpha(0.18f));
            VirtualScreen.BeginClip(box);
            portrait.Draw();
            VirtualScreen.EndClip();
            Raylib.DrawRectangleRoundedLinesEx(box, 0.4f, 8, 1.5f, color);
            return;
        }

        Raylib.DrawCircleV(center, 16f, color.WithAlpha(0.18f));
        Raylib.DrawCircleLinesV(center, 16f, color);
        var mood = selected && Services.Speech.IsSpeaking ? MascotMood.Talking : selected ? MascotMood.Happy : MascotMood.Idle;
        CompanionRenderer.DrawActiveGuide(
            voice.Persona,
            center + new Vector2(0f, 2f),
            0.22f,
            mood,
            Services.QualityManager.ActiveProfile.VisualComfortModeActive ? 0f : Time,
            speechAmplitude: selected ? Services.Speech.CurrentSpeechAmplitude : 0f);
    }

    private List<VoicePersonaDescriptor> AvailableVoices()
    {
        var distinct = Services.Speech.AvailableDistinctPersonas;
        if (ReferenceEquals(distinct, _voicesSource))
            return _voices;

        _voicesSource = distinct;
        _voices.Clear();
        foreach (var voice in VoicePersonaCatalog.All)
        {
            if (distinct.Contains(voice.Persona))
                _voices.Add(voice);
        }

        if (_voices.Count == 0)
            _voices.Add(VoicePersonaCatalog.All[0]);
        return _voices;
    }

    // O diagnóstico cria um registro novo a cada consulta: é lido ao entrar e após cada ajuste
    private string DiagnosticsLine()
    {
        if (_diagnosticsLine is not null)
            return _diagnosticsLine;

        var diag = Services.Speech.GetDiagnostics();
        _diagnosticsLine = diag.ClosedBankClipCount > 0 || diag.NeuralOnnxReady
            ? $"Áudio ativo: {diag.ClosedBankClipCount} clipes .akvox • Neural ONNX: {(diag.NeuralOnnxReady ? "Ativo" : "Opcional")} • Ducking -10 dB"
            : $"Normalização -16 LUFS ativa • Ducking música -10 dB • {diag.DistinctVoiceCount} voz(es) real(is)";
        return _diagnosticsLine;
    }

    // -------------------------------------------------------------------------
    // TAB 1: 5-TIER GRAPHICS LEVELING, LOCAL GPU AUTO-DETECTION & PREFERRED BIOME
    // -------------------------------------------------------------------------
    private void DrawGraphicsLevelingCard(ProfileSettings settings)
    {
        var card = new Rectangle(32, 144, 594, 464);
        MainPanel(card, Theme.Sea.WithAlpha(0.55f));

        Say("Nivelamento Gráfico & GPU Local", card.X + 24f, card.Y + 18f, 22f, Heading, bold: true);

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
        Box(hwBox, "ui_frame_card_inset_cream", Theme.Background, Theme.Primary.WithAlpha(0.32f), 0.22f, 1.8f);
        Say(_gpuDetected.For(resolved.DetectedGpuLabel), hwBox.X + 16f, hwBox.Y + 9f, 16f, Heading, bold: true);
        Say(_hardwareLine.For((hw.TotalRamGb, hw.LogicalCpuCores, gpuClassText)), hwBox.X + 16f, hwBox.Y + 31f, 13.5f, Ink);
        Say(resolved.SummaryLabel, hwBox.X + 16f, hwBox.Y + 51f, 13f, IsIllustrated ? ToonPalette.ReadText : Theme.Sea.Darken(0.18f), bold: true);

        // 5 Preset Selector buttons (Auto / Baixo / Médio / Alto / Ultra)
        Say("Perfil gráfico (Médio = padrão 8 GB RAM / GPU integrada):", card.X + 24f, card.Y + 138f, 16f, Ink, bold: true);

        for (var i = 0; i < PresetOptions.Length; i++)
        {
            var (tier, label, desc) = PresetOptions[i];
            var accent = tier switch
            {
                GraphicsQualityTier.Low => Theme.Gray.Darken(0.15f),
                GraphicsQualityTier.Medium => Theme.Sea,
                GraphicsQualityTier.High => Theme.Orange,
                GraphicsQualityTier.Ultra => Theme.Purple,
                _ => Theme.Primary,
            };
            var selected = settings.GraphicsQuality == tier;
            var row = new Rectangle(card.X + 24f, card.Y + 164f + (i * 44f), card.Width - 48f, 38f);
            var tag = new Rectangle(row.X + 8f, row.Y + 6f, 118f, 26f);
            if (IsIllustrated)
            {
                _kit.Panel(selected ? "ui_frame_row_option_active" : "ui_frame_row_option_idle", row, Color.White);
                var face = new Rectangle(row.X + 1f, row.Y - 1f, 128f, 40f);
                _kit.Panel(selected ? "ui_btn_option_teal_active" : "ui_btn_option_wood_idle", face, Color.White, face.Height / 42f);
                IllustratedUiKit.Centered(label, face, 14.5f, selected ? Color.White : ToonPalette.ReadText, bold: true);
            }
            else
            {
                var fill = selected ? accent.Lighten(0.84f) : Theme.Background;
                var border = selected ? accent : Theme.Gray.WithAlpha(0.55f);
                Card(row, fill, border, 0.35f, selected ? 2.6f : 1.5f);
                if (Raylib.IsWindowReady())
                    Raylib.DrawRectangleRounded(tag, 0.45f, 6, selected ? accent : Theme.Panel);
                IllustratedUiKit.Centered(label, tag, 14.5f, selected ? Color.White : Theme.Text, bold: true);
            }

            Say(desc, row.X + 136f, row.Y + 11f, 13f, selected ? Ink : Soft, bold: selected);

            if (Input.ClickedIn(row))
            {
                settings.GraphicsQuality = tier;
                ApplyAndPersist(settings);
            }
        }

        // Performance-First Dynamic Protection switch
        var protBox = new Rectangle(card.X + 24f, card.Y + 392f, card.Width - 48f, 56f);
        var protOn = settings.DynamicPerformanceProtection;
        Box(protBox, protOn ? "ui_frame_card_inset_green" : "ui_frame_card_inset_cream", protOn ? Theme.Green.WithAlpha(0.12f) : Theme.Background, protOn ? Theme.Green : Theme.Gray, 0.28f, 2f);
        Say("Proteção automática de 60 FPS (Performance-First):", protBox.X + 14f, protBox.Y + 8f, 15.5f, Ink, bold: true);
        Say("Reduz efeitos pesados se o PC oscilar; Lexend intacta.", protBox.X + 14f, protBox.Y + 30f, 12.5f, Soft);
        if (Switch(new Rectangle(protBox.X + protBox.Width - 94f, protBox.Y + 10f, 80f, 36f), protOn))
        {
            settings.DynamicPerformanceProtection = !protOn;
            ApplyAndPersist(settings);
        }
    }

    private void DrawFeatureTogglesAndThemeCard(ProfileSettings settings)
    {
        var card = new Rectangle(654, 144, 594, 464);
        MainPanel(card, Theme.Orange.WithAlpha(0.55f));

        Say("Elementos Gráficos Chave (Ajuste Fino)", card.X + 24f, card.Y + 18f, 21f, IsIllustrated ? HeadingRust : Theme.PrimaryDark, bold: true);

        var ov = settings.GraphicsOverrides;
        var eff = Services.EffectiveFeatures;

        if (ov.HasAnyOverride)
        {
            var resetRect = new Rectangle(card.X + 412f, card.Y + 14f, 158f, 32f);
            if (IsIllustrated
                    ? _kit.Button(new Rectangle(resetRect.X, resetRect.Y - 2f, resetRect.Width, 36f), "ui_btn_option_wood_idle", "Usar Padrão", 13.5f, ToonPalette.ReadText)
                    : Button(resetRect, "Usar Padrão", Theme.Background, Theme.PrimaryDark, 13.5f))
            {
                ov.ResetAll();
                ApplyAndPersist(settings);
            }
        }

        // 6 Granular Graphic Feature Switches (toggle ON / OFF overriding preset cleanly)
        for (var i = 0; i < FeatureRows.Length; i++)
        {
            var (label, customLabel, hint) = FeatureRows[i];
            var (active, isCustom) = i switch
            {
                0 => (eff.RadianceCascadesEnabled, ov.RadianceCascades.HasValue),
                1 => (eff.WaterReflections, ov.WaterReflections.HasValue),
                2 => (eff.CastShadows, ov.CastShadows.HasValue),
                3 => (eff.AtmosphericEffects, ov.AtmosphericEffects.HasValue),
                4 => (eff.XpbdPhysicsEnabled, ov.XpbdPhysics.HasValue),
                _ => (eff.AmbientFaunaEnabled, ov.AmbientFauna.HasValue),
            };
            var ry = card.Y + 56f + (i * 46f);
            Say(isCustom ? customLabel : label, card.X + 24f, ry, 15.5f, Ink, bold: true);
            Say(hint, card.X + 24f, ry + 20f, 12.5f, Soft);
            if (Switch(new Rectangle(card.X + card.Width - 104f, ry + 3f, 78f, 34f), active))
            {
                switch (i)
                {
                    case 0: ov.RadianceCascades = !active; break;
                    case 1: ov.WaterReflections = !active; break;
                    case 2: ov.CastShadows = !active; break;
                    case 3: ov.AtmosphericEffects = !active; break;
                    case 4: ov.XpbdPhysics = !active; break;
                    default: ov.AmbientFauna = !active; break;
                }

                ApplyAndPersist(settings);
            }
        }

        // Preferred Brazilian Scenic Biome Selector (coherence across Menu, Profiles & Loading!)
        if (Raylib.IsWindowReady())
            Raylib.DrawLineEx(new Vector2(card.X + 24f, card.Y + 340f), new Vector2(card.X + card.Width - 24f, card.Y + 340f), 1.5f, Theme.Gray.WithAlpha(0.45f));
        Say("Cenário favorito (Tela Principal e Carregamento):", card.X + 24f, card.Y + 354f, 16f, Heading, bold: true);
        Say("Sincronizado automaticamente com a Triagem e alterável a qualquer momento.", card.X + 24f, card.Y + 378f, 12.5f, Soft);

        var currentTheme = Services.ActivePreferredTheme;
        const float bW = 102f;
        const float bGap = 9f;
        for (var i = 0; i < BiomeOptions.Length; i++)
        {
            var (bTheme, bLabel) = BiomeOptions[i];
            var sel = currentTheme == bTheme;
            var accent = CardDeckRenderer.GetBiomeAccent(bTheme);
            var rect = new Rectangle(card.X + 24f + (i * (bW + bGap)), card.Y + 404f, bW, 44f);
            var artRect = new Rectangle(rect.X, rect.Y - 3f, rect.Width, 49f);
            if (Option(rect, artRect, bLabel, sel, accent, 15f, "ui_btn_chip_teal_active", "ui_btn_chip_wood_idle"))
            {
                Services.SetPreferredTheme(bTheme);
                ApplyAndPersist(settings);
            }
        }
    }

    private void ApplyAndPersist(ProfileSettings settings, bool voiceEdited = false)
    {
        Services.Sfx.Play(SfxId.Click);
        Services.ApplySettings(settings);
        Services.NotifyDeviceSettingsEdited(voiceEdited);
        Services.SaveProfile();
        _diagnosticsLine = null;
        _savedFlash = true;
        _savedFlashTimer = 1.6f;
    }

    private void SaveAndReturn()
    {
        Services.Sfx.Play(SfxId.Click);
        Services.ApplySettings(_settings);
        Services.SaveProfile();
        Services.Speech.Stop();

        IScene target = _returnTo switch
        {
            SettingsReturnTarget.Splash => new SplashScene(Services),
            SettingsReturnTarget.IslandMap when Services.CurrentProfile is not null => new IslandMapScene(Services, _returnWorldId),
            _ => Services.CurrentProfile is not null ? new WorldMapScene(Services) : new SplashScene(Services),
        };
        Services.Scenes.Go(target);
    }
}
