using System.Diagnostics;
using System.Numerics;
using AlphaKids.Application.Abstractions;
using AlphaKids.Domain.Common;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Legal;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Toon;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Animation;
using AlphaKids.Game.Art;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
using AlphaKids.Game.UI;
using AlphaKids.Infrastructure.Updates;
using Raylib_cs;

namespace AlphaKids.Game.Scenes;

/// <summary>
/// Tela Inicial Toon 2D em <b>4 camadas Parallax</b> (<c>PR-PAISAGEM-1…6</c>, Micro-Fase B.1 / T-GDD §2.1):
/// <list type="bullet">
///   <item>Palco de mundo ordenado no <see cref="ToonStage"/> (<c>Z 10..760</c>): céu crepuscular (<c>0.08×</c>),
///         Farol das Vogais + veleiros (<c>0.25×</c>), ondas em loop + píer + bote + caranguejo (<c>0.55×</c>),
///         coqueiros ao vento + Tico Tucano na placa + notas/vogais guiadas por <see cref="Domain.Simulation.FlowField2D"/>
///         (<c>1.00×</c>) e feixe pulsante escalável nos 4 perfis (<c>LOW..MUITO ALTO</c>).</item>
///   <item>Barreira arquitetural em <c>Z 800</c> gerida por <see cref="RenderPassGraph.ExecuteToonStagePass"/>:
///         Hero Logo, Cartão Subtítulo <b>Zona A</b> (<c>#FBF5E6</c> / <c>#2B2B2B</c> Lexend 1.0×), botão cartum
///         <c>JOGAR!</c> (≥ 96 px, <see cref="ToonButtonStyle.ActionGreen"/>) e HUD rodam estritamente em escala nativa 1.0×.</item>
///   <item>Preserva integralmente os fluxos pedagógicos e de acessibilidade existentes (<c>StartGame</c>,
///         <c>Triagem / Novo</c>, <c>Área Educador</c>, <c>Sobre e Apoiar</c>, <c>ParentalGateOverlay</c> e TTS).</item>
///   <item>Na Ilha 1, com a arte ligada, a Lalá pousa na placa e os controles usam 9-slices ilustrados
///         (<c>SplashScene.Illustrated.cs</c>), sobre os mesmos retângulos de clique.</item>
/// </list>
/// </summary>
public sealed partial class SplashScene : Scene, IDisposable
{
    private static readonly string VersionHeadline = "Versão " + AppVersionInfo.DisplayLabel;

    // Comemoração da Lalá antes do fade: com a transição (0,3 s) dá os 0,9 s do clipe
    private const float CheerBeforeFadeSeconds = 0.6f;

    private readonly ToonStage _stage = new();
    private readonly SplashParallaxStage _parallaxStage = new();
    private readonly Action _drawZoneAAndHeroUi;
    private readonly Action _drawTopAndBottomHud;
    private readonly Action _drawAboutModal;

    private SplashWallpaperId _activeWallpaperId = SplashWallpaperId.Ilha1Praia;
    private WorldTheme _lastSyncedPreferredTheme = WorldTheme.Praia;
    private bool _island6Unlocked;
    private float _logoAppear;
    private float _menuAppear;
    private bool _showAboutModal;
    private string? _copiedPixNotice;
    private bool _navigated;
    private bool _disposed;

    // Strings de rótulos em cache para evitar alocações por quadro no OnDraw (0 B GC no caminho estável)
    private SplashWallpaperId _cachedBiomeLabelId;
    private string _cachedBiomeLabel = "Cenário: Praia";
    private GraphicsQualityLevel _cachedProfileLevel = (GraphicsQualityLevel)(-1);
    private bool _cachedComfortMode;
    private string _cachedProfileLabel = "Gráficos: Médio";
    private int _cachedVolPct = -1;
    private string _cachedVolLabel = "Som: 100%";
    private GraphicsQualityProfile _frameProfile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.Medium);

    public SplashScene(GameServices services) : base(services)
    {
        _drawZoneAAndHeroUi = DrawZoneAAndHeroUi;
        _drawTopAndBottomHud = DrawTopAndBottomHud;
        _drawAboutModal = DrawAboutAndSupportModal;
        _parallaxStage.ForegroundOverlay = DrawLalaOverlay;
    }

    /// <summary>Palco parallax de 4 camadas ativo (exposto para testes e auditoria da Micro-Fase B.1).</summary>
    public SplashParallaxStage ParallaxStage => _parallaxStage;

    /// <summary>Fila ordenada pelas 12 faixas canônicas de Z-Index (0..1100).</summary>
    public ToonStage Stage => _stage;

    /// <summary>Wallpaper ativo dentre as 6 pranchas (<c>PR-PAISAGEM-1…6</c>).</summary>
    public SplashWallpaperId ActiveWallpaperId => _activeWallpaperId;

    public override void Enter()
    {
        _logoAppear = 0f;
        _menuAppear = 0f;
        _showAboutModal = false;
        _copiedPixNotice = null;
        _navigated = false;

        _island6Unlocked = ComputeIsland6Unlocked();
        _lastSyncedPreferredTheme = Services.ActivePreferredTheme;
        var initialSpec = SplashWallpaperCatalog.ForTheme(_lastSyncedPreferredTheme);
        SelectWallpaper(initialSpec.Id, persistTheme: false);

        var activeProfile = Services.QualityManager.ActiveProfile;
        _parallaxStage.EnsureSplashAtlasLoaded(Services, activeProfile);
        LoadLala(activeProfile);

        var motionAmp = Math.Clamp(activeProfile.MotionAmplitude, 0f, 1f);
        if (motionAmp <= 0.05f)
        {
            _logoAppear = 1f;
            _menuAppear = 1f;
        }
        else
        {
            Timeline.Tween(0.70f, t => _logoAppear = t, Easing.OutBack, delaySeconds: 0.04f);
            Timeline.Tween(0.58f, t => _menuAppear = t, Easing.OutBack, delaySeconds: 0.20f);
        }

        Timeline.After(0.26f, () =>
        {
            Services.Sfx.Play(SfxId.Sparkle);
            if (!Services.QualityManager.ActiveProfile.VisualComfortModeActive)
            {
                Particles.BurstSparkles(new Vector2(440f, 168f), Theme.Yellow, 12, 130f);
                Particles.BurstSparkles(new Vector2(840f, 168f), Theme.Yellow, 12, 130f);
            }
        });

        Services.Speech.Speak("Olá! Bem-vindo ao Alpha Kids! Aprender a ler brincando!", interrupt: true);
    }

    public override void Exit()
    {
        Services.Speech.Stop();
        _parallaxStage.ReleaseScreenAtlases(Services.ToonAtlases);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _stage.Clear();
        _parallaxStage.Dispose();
        _uiAtlas = null;
    }

    /// <summary>Seleciona diretamente um dos 6 wallpapers (<c>PR-PAISAGEM-1…6</c>) e reconstrói o <c>FlowField2D</c>.</summary>
    public void SelectWallpaper(SplashWallpaperId id, bool persistTheme = false)
    {
        _activeWallpaperId = id;
        var spec = SplashWallpaperCatalog.ForId(id);
        // Na arte pintada da Ilha 1 o próprio palco troca estas zonas pelas de SplashParallaxStage.ExclusionsFor
        _parallaxStage.Configure(id, SplashParallaxStage.DefaultSplashExclusions(), seed: 42 + ((int)id * 19));

        if (spec.WorldTheme is { } theme)
        {
            _lastSyncedPreferredTheme = theme;
            if (persistTheme)
                Services.SetPreferredTheme(theme);
            else
                Services.Sfx.SetMusicTheme(theme);
        }
        else
        {
            // Ilha 6 (Torre Cifra-Cinza): trilha épica crepuscular sem sobrescrever preferência das Ilhas 1–5
            Services.Sfx.SetMusicTheme(WorldTheme.Folclore);
        }

        RefreshBiomeLabelIfNeeded();
    }

    protected override void OnUpdate(float dt)
    {
        // Sincroniza troca externa de tema preferido (ex.: retorno das Configurações) sem perder Ilha 6 manual
        var preferred = Services.ActivePreferredTheme;
        if (preferred != _lastSyncedPreferredTheme)
        {
            _lastSyncedPreferredTheme = preferred;
            if (_activeWallpaperId != SplashWallpaperId.Ilha6Torre)
                SelectWallpaper(SplashWallpaperCatalog.ForTheme(preferred).Id, persistTheme: false);
        }

        var profile = Services.QualityManager.ActiveProfile;
        var pointer = AnimationPointer();
        _parallaxStage.Update(dt, Time, pointer, profile);
        UpdateLala(dt, pointer, profile);

        if (_showAboutModal)
        {
            if (Input.KeyPressed(KeyboardKey.Escape))
            {
                _showAboutModal = false;
                Services.Sfx.Play(SfxId.Click);
            }

            return;
        }

        if (!_navigated && !KeyboardFocusNav.IsKeyboardMode && (Input.KeyPressed(KeyboardKey.Enter) || Input.KeyPressed(KeyboardKey.Space)))
            StartGame();
    }

    protected override void OnDraw()
    {
        // Depois de escolhido o destino a tela só espera (comemoração e fade): nenhum controle dela responde
        var interaction = Input.InteractionEnabled;
        Input.InteractionEnabled = interaction && !_navigated;

        _frameProfile = Services.QualityManager.ActiveProfile;
        _stage.Clear();

        // Pass 1..3.5 (Z 10..760): Palco de Mundo em 4 camadas Parallax + Feixe do Farol + FlowField2D
        _parallaxStage.TexturedGuideAvailable = _lala is { IsDrawable: true };
        _parallaxStage.EnqueueWorldLayers(_stage, Services, _frameProfile, Time);
        RefreshIllustratedChrome();

        // Pass 4 (Z >= 800 — ESTRITAMENTE FORA DO FBO / MSAA / PÓS-PROCESSO DE MUNDO):
        // Zona A (Hero Logo + Cartão de Subtítulo creme inviolável) + HUD infantil/topo nativo 1.0×
        _stage.Enqueue(ToonZIndex.ZoneACardSurface, _drawZoneAAndHeroUi);
        _stage.Enqueue(ToonZIndex.ChildHudLayer, _drawTopAndBottomHud);
        if (_showAboutModal)
            _stage.Enqueue(ToonZIndex.ChildHudLayer + 40, _drawAboutModal);

        // Executa todas as faixas respeitando a barreira intransponível de Z 800
        Services.PassGraph.ExecuteToonStagePass(_stage, _frameProfile);
        Input.InteractionEnabled = interaction;
    }

    // ─────────────────────────── Pass 4 — Zona A & UI Cartum (Z >= 800) ───────────────────────────

    private void DrawZoneAAndHeroUi()
    {
        if (!Raylib.IsWindowReady())
            return;

        var amp = _frameProfile.DecorativeMotionAmplitude;

        // 1. Hero Logo ALPHA KIDS (centralizado no céu aberto entre o Farol e os coqueiros direitos): o de madeira e
        // corda quando a arte local existe, senão o vetorial
        if (_logoAppear > 0.01f && !DrawPaintedLogo(amp))
            BrandLogoRenderer.DrawHeroLogo(new Vector2(640f, 178f), 0.94f, amp <= 0f || _frameProfile.VisualComfortModeActive ? 0f : Time * Math.Max(0.25f, amp), _logoAppear);

        // 2. Cartão de Subtítulo Zona A — creme de leitura #FBF5E6, texto #2B2B2B em Lexend 1.0×, aro de madeira PR-G3
        if (_logoAppear > 0.35f)
        {
            var subAlpha = Math.Clamp((_logoAppear - 0.35f) / 0.65f, 0f, 1f);
            if (_useIllustratedChrome)
            {
                // Pergaminho com corda: mais alto que o cartão procedural para o texto caber no miolo claro
                _uiRibbon.Draw(new Rectangle(314f, 286f, 652f, 62f), Color.White.WithAlpha(subAlpha));
            }
            else
            {
                var ribbon = new Rectangle(314f, 294f, 652f, 44f);
                var ink = ToonShapes.InkWidth(ribbon.Height);
                ToonShapes.DropShadow(new Vector2(640f, ribbon.Y + ribbon.Height + 3f), ribbon.Width * 0.45f, 6f, subAlpha);
                ToonShapes.InkRoundedRect(ribbon, 0.55f, ToonPalette.WoodRim.WithAlpha(subAlpha), ink, subAlpha);
                var inner = new Rectangle(ribbon.X + 5f, ribbon.Y + 5f, ribbon.Width - 10f, ribbon.Height - 10f);
                ToonShapes.InkRoundedRect(inner, 0.50f, ToonPalette.ReadBackground.WithAlpha(subAlpha), ink * 0.55f, subAlpha);
            }

            Text.DrawDisplayCentered(
                "As Ilhas de Pindorama Sonora • Aprender a ler brincando",
                new Vector2(640f, 316f),
                18.5f,
                ToonPalette.ReadText.WithAlpha(subAlpha),
                extraBold: false);
        }

        // 3. Botões centrais cartum (JOGAR! >= 96 px + linha secundária PR-G3)
        if (_menuAppear > 0.15f)
            DrawCartoonMenuButtons(amp);
    }

    private void DrawCartoonMenuButtons(float motionAmp)
    {
        var sc = Math.Clamp(_menuAppear, 0.25f, 1.04f);
        var pulse = 1f + (0.018f * motionAmp * MathF.Sin(Time * 3.8f));
        var playW = 366f * sc * pulse;
        var playH = 96f * sc * pulse; // Alvo infantil >= 96 px (Bíblia Toon 2D / T-GDD)
        var playRect = new Rectangle(640f - (playW * 0.5f), 412f - (playH * 0.5f), playW, playH);

        var enabled = !_showAboutModal;
        if (SplashButton(playRect, "JOGAR!", ToonButtonStyle.ActionGreen, 40f * Math.Min(1f, sc), motionAmp, enabled))
            StartGame();

        // Fileira secundária cartum (3 pílulas harmônicas acima do píer, bote, caranguejo e Tico)
        const float rowY = 478f;
        const float btnW = 198f;
        const float btnH = 54f;
        const float gap = 14f;
        const float totalW = (btnW * 3f) + (gap * 2f);
        const float x0 = (VirtualScreen.Width - totalW) * 0.5f;

        if (SplashButton(new Rectangle(x0, rowY, btnW, btnH), "Triagem / Novo", ToonButtonStyle.ActionTeal, 17.5f, motionAmp, enabled))
            OpenNewOnboarding();

        if (SplashButton(new Rectangle(x0 + btnW + gap, rowY, btnW, btnH), "Área Educador", ToonButtonStyle.Wood, 17.5f, motionAmp, enabled))
            OpenEducatorShortcut();

        if (SplashButton(new Rectangle(x0 + ((btnW + gap) * 2f), rowY, btnW, btnH), "Sobre e Apoiar", ToonButtonStyle.Wood, 17.5f, motionAmp, enabled))
        {
            Services.Sfx.Play(SfxId.Click);
            _copiedPixNotice = null;
            _showAboutModal = true;
        }
    }

    private void DrawTopAndBottomHud()
    {
        if (!Raylib.IsWindowReady())
            return;

        var motionAmp = _frameProfile.DecorativeMotionAmplitude;

        if (!_showAboutModal)
        {
            DrawTopControls(motionAmp);
            HandleHostEasterEggClick();
            HandleLalaTap();
        }

        // Assinatura discreta Léxikognos com contraste legível sobre areia clara (Ilhas 1/2/5) ou céu noturno (Ilhas 3/4/6)
        var darkBottom = _activeWallpaperId is SplashWallpaperId.Ilha3Arraial
            or SplashWallpaperId.Ilha4Rio
            or SplashWallpaperId.Ilha6Torre;
        // Nos fundos pintados o rodapé cai sobre areia clara, mata escura ou detalhes: a faixa mantém o crédito legível
        BrandFooter.Draw(lightText: darkBottom, rightAligned: false, y: 702f, showVersion: true,
            plate: _parallaxStage.IsIllustratedActive);
    }

    private void DrawTopControls(float motionAmp)
    {
        RefreshBiomeLabelIfNeeded();
        RefreshProfileLabelIfNeeded(_frameProfile);
        RefreshVolumeLabelIfNeeded();

        // Topo-Esquerda: Seletor de Paisagem/Wallpaper (Ilhas 1–5 + Ilha 6 quando desbloqueada)
        if (SplashButton(new Rectangle(20f, 18f, 198f, 46f), _cachedBiomeLabel, ToonButtonStyle.Wood, 15.5f, motionAmp))
        {
            Services.Sfx.Play(SfxId.Click);
            var nextId = SplashWallpaperCatalog.Next(_activeWallpaperId, _island6Unlocked);
            SelectWallpaper(nextId, persistTheme: true);
        }

        // Indicador ao vivo do perfil de hardware ativo no GraphicsQualityManager (Baixo / Médio / Alto / Muito Alto)
        var tierBadge = new Rectangle(226f, 22f, 174f, 38f);
        if (!TryDrawIllustratedPanel(tierBadge))
            ToonShapes.InkRoundedRect(tierBadge, 0.55f, ToonPalette.ReadBackground.WithAlpha(0.95f), 2.2f);

        Text.DrawInRect(_cachedProfileLabel, tierBadge, 13.5f, ToonPalette.ReadText, bold: true);

        // Aviso de persistência (se houver)
        if (!string.IsNullOrWhiteSpace(Services.PersistenceWarning))
        {
            var warnRect = new Rectangle(300f, 72f, 680f, 36f);
            var illustrated = TryDrawIllustratedPanel(warnRect, Theme.Orange);
            if (!illustrated)
                Shapes.DrawCard(warnRect, Theme.Hex(0xFFF3E0).WithAlpha(0.96f), Theme.Orange, 0.45f, 2f, shadow: true);

            // Sobre a pílula creme, mais escura que o cartão claro, o laranja precisa escurecer para ser lido
            Text.DrawInRect(Services.PersistenceWarning, warnRect, 14f, Theme.Orange.Darken(illustrated ? 0.5f : 0.28f), bold: true);
        }

        // Banner discreto de nova versão verificada (somente se disponível)
        var update = Services.UpdateChecker.LatestResult;
        if (update.Status == UpdateCheckStatus.UpdateAvailable && !string.IsNullOrWhiteSpace(update.LatestVersion))
        {
            var updRect = new Rectangle(408f, 20f, 382f, 44f);
            var rim = Theme.Green.WithAlpha(0.88f + (0.12f * motionAmp * MathF.Sin(Time * 3.8f)));
            if (!TryDrawIllustratedPanel(updRect, rim))
                Shapes.DrawCard(updRect, Theme.Hex(0xE8FAF0).WithAlpha(0.98f), rim, 0.45f, 2.5f, shadow: true);

            Text.Draw($"Nova versão v{update.LatestVersion}!", updRect.X + 14f, updRect.Y + 13f, 15f, Theme.Hex(0x14532D), bold: true);

            var dlRect = new Rectangle(updRect.X + updRect.Width - 148f, updRect.Y + 6f, 138f, 32f);
            if (SplashPill(dlRect, "Baixar", ToonButtonStyle.ActionGreen, 14f, motionAmp))
            {
                Services.Sfx.Play(SfxId.Sparkle);
                TryOpenVerifiedReleaseUrl(update.DownloadPageUrl);
            }
        }

        // Topo-Direita: Controles infantis seguros de áudio (Som, Música, Narração) + Ajustes Adultos (ParentalGate)
        if (SplashPill(new Rectangle(800f, 18f, 126f, 46f), _cachedVolLabel, ToonButtonStyle.Wood, 15f, motionAmp, off: Services.MasterVolume <= 0f))
        {
            Services.CycleMasterVolume();
            Services.Sfx.Play(SfxId.Click);
        }

        var musicLabel = Services.Sfx.MusicEnabled ? "Música: ON" : "Música: OFF";
        var musicStyle = Services.Sfx.MusicEnabled ? ToonButtonStyle.ActionTeal : ToonButtonStyle.Wood;
        if (SplashPill(new Rectangle(934f, 18f, 134f, 46f), musicLabel, musicStyle, 15f, motionAmp, off: !Services.Sfx.MusicEnabled))
        {
            Services.Sfx.Play(SfxId.Click);
            Services.ToggleMusic();
        }

        if (SplashSpeaker(motionAmp))
            ToggleNarrationFromSpeaker();

        if (SplashAdultSettingsButton())
        {
            Services.Sfx.Play(SfxId.Click);
            Services.Scenes.Push(new ParentalGateOverlay(Services, () =>
                Services.Scenes.Go(new SettingsScene(Services, initialTab: 0, returnTo: SettingsReturnTarget.Splash))));
        }
    }

    // Botão de alto-falante: liga/desliga a narração; ao ligar, repete o convite e a Lalá acompanha a fala com o bico
    internal void ToggleNarrationFromSpeaker()
    {
        Services.Sfx.Play(SfxId.Click);
        if (!Services.ToggleNarration())
            return;

        Services.Speech.Speak("Olá! Bem-vindo ao Alpha Kids! Toque no botão verde Jogar para começar!", interrupt: true);
        _lala?.Trigger("greet");
    }

    private void HandleHostEasterEggClick()
    {
        var anchor = _parallaxStage.HostClickAnchor;
        var onTico = Input.Pressed && _parallaxStage.HitsTexturedHost(Input.Mouse) && Input.ConsumeClick();
        if (!onTico && !Input.ClickedInCircle(anchor, 82f))
            return;

        _parallaxStage.TriggerHostCheer();
        if (_parallaxStage.GuideIsHost)
            _lala?.Trigger("cheer");
        Services.Sfx.Play(SfxId.Sparkle);
        if (!_frameProfile.VisualComfortModeActive)
            Particles.BurstSparkles(anchor + new Vector2(0f, -24f), Theme.Yellow, 16, 110f);
        Services.Speech.Speak(_parallaxStage.CurrentSpec.HostGreetingPtBr, interrupt: true);
    }

    private void DrawAboutAndSupportModal()
    {
        if (!Raylib.IsWindowReady())
            return;

        Widgets.DimBackdrop(0.55f);

        var modal = new Rectangle(210f, 96f, 860f, 526f);
        ToonUiKit.WoodPanel(modal, readingSurface: true);

        BrandLogoRenderer.DrawCompactLogo(new Vector2(modal.X + 154f, modal.Y + 52f), 0.98f, _frameProfile.VisualComfortModeActive ? 0f : Time);
        Text.Draw(VersionHeadline, new Vector2(modal.X + 282f, modal.Y + 30f), 18f, Theme.TextSoft, bold: true);
        Text.Draw("Apoio à Alfabetização e Dislexia", new Vector2(modal.X + 282f, modal.Y + 56f), 18f, Theme.TextSoft, bold: true);

        Text.DrawWrapped(
            "O Alpha Kids é uma ferramenta gamificada de apoio à alfabetização para crianças brasileiras com dislexia, construída com base na neurociência da leitura, no método fônico estruturado e na cultura do Brasil.",
            new Vector2(modal.X + 38f, modal.Y + 98f),
            modal.Width - 76f,
            18f,
            ToonPalette.ReadText,
            lineSpacing: 1.32f);

        // Caixa Institucional & Privacidade Infantil (LGPD Art. 14 / ECA)
        var companyBox = new Rectangle(modal.X + 38f, modal.Y + 188f, modal.Width - 76f, 92f);
        Shapes.DrawCard(companyBox, Theme.Panel, ToonPalette.WoodRim.WithAlpha(0.55f), 0.16f, 2f, shadow: false);
        Text.Draw($"Titular: {LegalDocuments.CompanyName}", new Vector2(companyBox.X + 20f, companyBox.Y + 14f), 18f, Theme.PrimaryDark, bold: true);
        Text.Draw($"CNPJ: {LegalDocuments.CompanyCnpj}  •  Marca: {LegalDocuments.BrandName}", new Vector2(companyBox.X + 20f, companyBox.Y + 42f), 16f, ToonPalette.ReadText);
        Text.Draw($"Privacidade infantil (LGPD Art. 14 / ECA): dados 100% locais • GPU: {Services.ActiveHardwareProfile.DetectedGpuLabel}", new Vector2(companyBox.X + 20f, companyBox.Y + 66f), 14.5f, Theme.TextSoft);

        // Caixa Apoio / Pix CNPJ Lexikognos
        var pixBox = new Rectangle(modal.X + 38f, modal.Y + 296f, modal.Width - 76f, 130f);
        Shapes.DrawCard(pixBox, Theme.Yellow.Lighten(0.76f), Theme.Orange, 0.16f, 2.5f, shadow: false);
        Text.Draw("Apoie a alfabetização inclusiva gratuita no Brasil!", new Vector2(pixBox.X + 20f, pixBox.Y + 14f), 19f, Theme.Orange.Darken(0.18f), bold: true);
        Text.DrawWrapped(
            $"Você pode apoiar o desenvolvimento contínuo do Alpha Kids fazendo uma doação via Pix para o CNPJ da {LegalDocuments.CompanyName}:",
            new Vector2(pixBox.X + 20f, pixBox.Y + 42f),
            pixBox.Width - 40f,
            16f,
            ToonPalette.ReadText,
            lineSpacing: 1.24f);

        var pixPill = new Rectangle(pixBox.X + 20f, pixBox.Y + 84f, 440f, 36f);
        Raylib.DrawRectangleRounded(pixPill, 0.45f, 8, Theme.Panel);
        Raylib.DrawRectangleRoundedLinesEx(pixPill, 0.45f, 8, 2f, Theme.Orange);
        Text.DrawInRect($"Chave Pix (CNPJ): {LegalDocuments.CompanyCnpj}", pixPill, 17f, Theme.PrimaryDark, bold: true);

        var motionAmp = _frameProfile.DecorativeMotionAmplitude;
        if (ToonUiKit.LabelButton(new Rectangle(pixBox.X + 476f, pixBox.Y + 80f, 214f, 42f), "Copiar Chave Pix", ToonButtonStyle.ActionGreen, Time, fontSize: 16f, motionAmplitude: motionAmp))
        {
            Raylib.SetClipboardText(LegalDocuments.CompanyCnpj);
            _copiedPixNotice = "Chave Pix copiada para a área de transferência!";
            Services.Sfx.Play(SfxId.Sparkle);
        }

        if (!string.IsNullOrEmpty(_copiedPixNotice))
            Text.Draw(_copiedPixNotice, new Vector2(modal.X + 42f, modal.Y + 432f), 15f, Theme.GreenDark, bold: true);

        if (ToonUiKit.LabelButton(new Rectangle(modal.X + 38f, modal.Y + 454f, 240f, 48f), "Ver Termos Legais", ToonButtonStyle.ActionTeal, Time, fontSize: 18f, motionAmplitude: motionAmp))
        {
            Services.Sfx.Play(SfxId.Click);
            _showAboutModal = false;
            Services.Scenes.Go(new LegalTermsScene(Services, readOnlyMode: true, returnSceneFactory: () => new SplashScene(Services)));
            return;
        }

        if (ToonUiKit.LabelButton(new Rectangle(modal.X + modal.Width - 218f, modal.Y + 454f, 180f, 48f), "Fechar", ToonButtonStyle.Wood, Time, fontSize: 19f, motionAmplitude: motionAmp))
        {
            Services.Sfx.Play(SfxId.Click);
            _showAboutModal = false;
        }

        Input.ConsumeClick();
    }

    internal bool IsIsland6Unlocked => ComputeIsland6Unlocked();

    private bool ComputeIsland6Unlocked()
    {
        if (Services.Options.DevServices)
            return true;

        if (Services.CurrentProfile is { UnlockedWorlds.Count: >= 5 })
            return true;

        var profiles = Services.App.Profiles.ListProfiles();
        for (var i = 0; i < profiles.Count; i++)
        {
            if (profiles[i].UnlockedWorlds.Count >= 5)
                return true;
        }

        return false;
    }

    private void RefreshBiomeLabelIfNeeded()
    {
        if (_cachedBiomeLabelId == _activeWallpaperId)
            return;

        _cachedBiomeLabelId = _activeWallpaperId;
        _cachedBiomeLabel = $"Cenário: {SplashWallpaperCatalog.ForId(_activeWallpaperId).ShortLabelPtBr}";
    }

    private void RefreshProfileLabelIfNeeded(GraphicsQualityProfile profile)
    {
        if (_cachedProfileLevel == profile.Level && _cachedComfortMode == profile.VisualComfortModeActive)
            return;

        _cachedProfileLevel = profile.Level;
        _cachedComfortMode = profile.VisualComfortModeActive;
        _cachedProfileLabel = profile.VisualComfortModeActive
            ? $"Gráficos: {profile.DisplayNamePtBr} • Conforto"
            : $"Gráficos: {profile.DisplayNamePtBr}";
    }

    private void RefreshVolumeLabelIfNeeded()
    {
        var pct = (int)Math.Round(Services.MasterVolume * 100f);
        if (pct == _cachedVolPct)
            return;

        _cachedVolPct = pct;
        _cachedVolLabel = $"Som: {pct}%";
    }

    private static void TryOpenVerifiedReleaseUrl(string? rawUrl)
    {
        try
        {
            // AppSec (SEC-32 / CWE-601): estritamente fixado na URL HTTPS oficial do GitHub Releases
            var safeUrl = GitHubUpdateCheckService.ValidateSafeDownloadUrl(rawUrl);
            Process.Start(new ProcessStartInfo(safeUrl) { UseShellExecute = true })?.Dispose();
        }
        catch
        {
            // Ignora falhas ao abrir o navegador externo de forma graciosa.
        }
    }

    private void StartGame()
    {
        if (_navigated) return;
        _navigated = true;
        Services.Sfx.Play(SfxId.Pop);
        _lala?.Trigger("cheer");

        // Com a Lalá em cena ela comemora antes de a tela sair; sem ela, em Conforto ou sem movimento, segue na hora
        var profile = Services.QualityManager.ActiveProfile;
        if (_lala is { IsDrawable: true } && _parallaxStage.IsIllustratedActive
            && !profile.VisualComfortModeActive && profile.MotionAmplitude > 0.05f)
        {
            Timeline.After(CheerBeforeFadeSeconds, GoToNextScreen);
        }
        else
        {
            GoToNextScreen();
        }
    }

    private void GoToNextScreen()
    {
        if (!Services.App.Onboarding.HasAcceptedCurrentTerms())
        {
            Services.Scenes.Go(new LegalTermsScene(Services));
            return;
        }

        if (Services.App.Profiles.ListProfiles().Count == 0)
        {
            Services.Scenes.Go(new WelcomeOnboardingScene(Services));
            return;
        }

        Services.Scenes.Go(new ProfileSelectScene(Services));
    }

    private void OpenNewOnboarding()
    {
        if (_navigated) return;
        _navigated = true;
        Services.Sfx.Play(SfxId.Click);

        if (!Services.App.Onboarding.HasAcceptedCurrentTerms())
            Services.Scenes.Go(new LegalTermsScene(Services));
        else
            Services.Scenes.Go(new WelcomeOnboardingScene(Services));
    }

    private void OpenEducatorShortcut()
    {
        Services.Sfx.Play(SfxId.Click);

        if (!Services.App.Onboarding.HasAcceptedCurrentTerms())
        {
            Services.Scenes.Go(new LegalTermsScene(Services));
            return;
        }

        var profiles = Services.App.Profiles.ListProfiles();
        if (profiles.Count == 0)
        {
            Services.Scenes.Go(new WelcomeOnboardingScene(Services, AccessRole.Professor));
            return;
        }

        var target = Services.CurrentProfile ?? profiles[0];
        Services.Scenes.Push(new ParentalGateOverlay(Services, () =>
        {
            Services.SelectProfile(target);
            Services.Scenes.Go(new EducatorPanelScene(Services, target, returnToProfiles: true));
        }));
    }
}
