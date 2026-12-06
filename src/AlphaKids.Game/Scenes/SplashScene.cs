using System.Numerics;
using AlphaKids.Domain.Legal;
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
/// Living Brazilian tropical Title Menu (Duolingo-inspired visual polish):
/// Features the animated 3D sticker hero logo ALPHA KIDS, gliding sailboat, leaping pink dolphin,
/// fluttering Morpho butterflies, floating ABC tiles, and the interactive Brazilian cast
/// (Lalá the hyacinth macaw, Tico the toucan, and Caju the tree frog).
/// </summary>
public sealed class SplashScene(GameServices services) : Scene(services)
{
    private static readonly (float X, float Y, string Letter, Color Color, float Phase)[] FloatingTiles =
    [
        (146f, 168f, "A", Theme.Hex(0xFFBE0B), 0.0f),
        (1134f, 174f, "E", Theme.Hex(0x2EC96B), 1.2f),
        (196f, 304f, "I", Theme.Hex(0xFF7A29), 2.4f),
        (1086f, 310f, "O", Theme.Hex(0xFF5A98), 3.6f),
        (112f, 434f, "U", Theme.Hex(0x8E6CEF), 4.8f),
        (1168f, 424f, "B", Theme.Hex(0x1E7CF0), 5.6f),
    ];

    private float _logoAppear;
    private float _castAppear;
    private float _menuAppear;
    private float _lalaCheerTimer;
    private bool _showAboutModal;
    private string? _copiedPixNotice;
    private bool _navigated;

    public override void Enter()
    {
        _logoAppear = 0f;
        _castAppear = 0f;
        _menuAppear = 0f;
        _lalaCheerTimer = 0f;
        _showAboutModal = false;
        _copiedPixNotice = null;
        _navigated = false;

        Timeline.Tween(0.75f, t => _logoAppear = t, Easing.OutBack, delaySeconds: 0.04f);
        Timeline.Tween(0.70f, t => _castAppear = t, Easing.OutBack, delaySeconds: 0.16f);
        Timeline.Tween(0.60f, t => _menuAppear = t, Easing.OutBack, delaySeconds: 0.28f);

        Timeline.After(0.26f, () =>
        {
            Services.Sfx.Play(SfxId.Sparkle);
            Particles.BurstSparkles(new Vector2(440f, 178f), Theme.Yellow, 14, 150f);
            Particles.BurstSparkles(new Vector2(840f, 178f), Theme.Yellow, 14, 150f);
        });

        Services.Speech.Speak("Olá! Bem-vindo ao Alpha Kids! Aprender a ler brincando!", interrupt: true);
    }

    public override void Exit()
    {
        Services.Speech.Stop();
    }

    protected override void OnUpdate(float dt)
    {
        if (_lalaCheerTimer > 0f)
            _lalaCheerTimer = MathF.Max(0f, _lalaCheerTimer - dt);

        if (_showAboutModal)
        {
            if (Input.KeyPressed(KeyboardKey.Escape))
            {
                _showAboutModal = false;
                Services.Sfx.Play(SfxId.Click);
            }

            return;
        }

        if (!_navigated && (Input.KeyPressed(KeyboardKey.Enter) || Input.KeyPressed(KeyboardKey.Space)))
            StartGame();
    }

    protected override void OnDraw()
    {
        // 1. Animated tropical beach backdrop
        WorldBackgrounds.Draw(WorldTheme.Praia, Time);

        // 2. Living background scenery: sailboat gliding across sea, leaping boto, butterflies, ABC blocks
        var boatX = ((Time * 22f) + 220f) % 1460f - 90f;
        CastRenderer.DrawSailboat(new Vector2(boatX, 456f), 0.92f, Time);
        CastRenderer.DrawLeapingBoto(new Vector2(885f, 490f), 0.95f, Time);
        CastRenderer.DrawMorphoButterfly(new Vector2(335f, 134f), 0.95f, Time, 0.3f);
        CastRenderer.DrawMorphoButterfly(new Vector2(945f, 150f), 0.85f, Time, 2.7f);

        for (var i = 0; i < FloatingTiles.Length; i++)
        {
            var t = FloatingTiles[i];
            CastRenderer.DrawFloatingLetterTile(new Vector2(t.X, t.Y), t.Letter, t.Color, 44f, Time, t.Phase);
        }

        // 3. Top-right voice narration, voice persona & music quick controls
        if (!_showAboutModal)
        {
            var voiceDesc = Domain.Progress.VoicePersonaCatalog.Get(Services.Speech.Persona);
            var voiceBtnLabel = Services.Speech.Enabled ? $"Voz: {voiceDesc.ShortName}" : "Voz: OFF";
            var voiceBtnCol = Services.Speech.Enabled ? Theme.Hex(voiceDesc.AccentColorHex) : Theme.Gray;
            if (Widgets.Button(new Rectangle(856f, 24f, 154f, 48f), voiceBtnLabel, voiceBtnCol, Color.White, fontSize: 16f))
            {
                Services.Sfx.Play(SfxId.Click);
                if (!Services.Speech.Enabled)
                {
                    Services.ToggleNarration();
                    Services.Speech.SpeakPreview(Services.Speech.Persona, forceWhenMuted: false);
                }
                else
                {
                    var nextPersona = Services.CycleVoicePersona();
                    Services.Speech.SpeakPreview(nextPersona, forceWhenMuted: false);
                }
            }

            var musicLabel = Services.Sfx.MusicEnabled ? "Música: ON" : "Música: OFF";
            if (Widgets.Button(new Rectangle(1022f, 24f, 156f, 48f), musicLabel, Services.Sfx.MusicEnabled ? Theme.Sea : Theme.Gray, Color.White, fontSize: 16f))
            {
                Services.Sfx.Play(SfxId.Click);
                Services.Sfx.MusicEnabled = !Services.Sfx.MusicEnabled;
            }

            if (Widgets.SpeakerButton(new Vector2(1220f, 48f), 26f, Services.Speech.IsSpeaking, Time, muted: !Services.Speech.Enabled))
            {
                Services.Sfx.Play(SfxId.Click);
                var nowOn = Services.ToggleNarration();
                if (nowOn)
                    Services.Speech.Speak("Olá! Bem-vindo ao Alpha Kids! Toque no botão verde Jogar para começar!", interrupt: true);
            }
        }

        // 4. Playful Hero Logo ALPHA KIDS
        if (_logoAppear > 0.01f)
            BrandLogoRenderer.DrawHeroLogo(new Vector2(640f, 206f), 0.98f, Time, _logoAppear);

        // Subtitle ribbon directly below KIDS badge
        if (_logoAppear > 0.35f)
        {
            var subAlpha = Math.Clamp((_logoAppear - 0.35f) / 0.65f, 0f, 1f);
            var ribbon = new Rectangle(428f, 324f, 424f, 42f);
            Raylib.DrawRectangleRounded(ribbon, 0.5f, 12, Theme.Panel.WithAlpha(0.92f * subAlpha));
            Raylib.DrawRectangleRoundedLinesEx(ribbon, 0.5f, 12, 2.5f, Theme.Sea.WithAlpha(0.75f * subAlpha));
            Text.DrawDisplayCentered("Aprender a ler brincando", new Vector2(640f, 345f), 24f, Theme.PrimaryDark.WithAlpha(subAlpha), extraBold: false);
        }

        // 5. Living Brazilian Cast in foreground (click Lalá for a joyful cheer!)
        if (_castAppear > 0.01f)
        {
            var cs = Math.Clamp(_castAppear, 0.1f, 1.05f);
            var lalaPos = new Vector2(246f, Easing.Lerp(640f, 522f, Math.Min(1f, cs)));
            var lalaMood = _lalaCheerTimer > 0f
                ? MascotMood.Celebrating
                : Services.Speech.IsSpeaking
                    ? MascotMood.Talking
                    : MascotMood.Happy;
            MascotRenderer.Draw(lalaPos, 1.38f * Math.Min(1f, cs), lalaMood, Time);

            // Friendly click-Lalá easter egg
            if (!_showAboutModal && Input.ClickedInCircle(lalaPos, 86f))
            {
                _lalaCheerTimer = 2.0f;
                Services.Sfx.Play(SfxId.Sparkle);
                Particles.BurstCelebration(lalaPos + new Vector2(0f, -35f), 28);
                Services.Speech.Speak("Oi! Eu sou a Lalá, a arara-azul! Vamos aprender a ler juntos?", interrupt: true);
            }

            // Tico the Toucan on the right beach + Caju the hopping Frog
            var ticoPos = new Vector2(1078f, Easing.Lerp(650f, 526f, Math.Min(1f, cs)));
            CastRenderer.DrawTicoTucano(ticoPos, 1.24f * Math.Min(1f, cs), Time, flipX: true);

            var sapoPos = new Vector2(972f, Easing.Lerp(670f, 608f, Math.Min(1f, cs)));
            CastRenderer.DrawCajuSapo(sapoPos, 0.92f * Math.Min(1f, cs), Time);
        }

        // 6. Central Duolingo-style tactile Menu Controls
        if (_menuAppear > 0.15f)
            DrawMenuButtons();

        // 7. Discreet Léxikognos footer signature
        BrandFooter.Draw(lightText: false, rightAligned: false, y: 704f);

        // 8. Optional Sobre & Apoio (Pix CNPJ Lexikognos) modal
        if (_showAboutModal)
            DrawAboutAndSupportModal();
    }

    private void DrawMenuButtons()
    {
        var sc = Math.Clamp(_menuAppear, 0.2f, 1.05f);
        var pulse = 1f + (0.022f * MathF.Sin(Time * 4.2f));
        var playW = 380f * sc * pulse;
        var playH = 84f * sc * pulse;
        var playRect = new Rectangle(640f - (playW * 0.5f), 446f - (playH * 0.5f), playW, playH);

        var enabled = !_showAboutModal;
        if (Widgets.Button(playRect, "JOGAR!", Theme.Green, Color.White, fontSize: 38f * Math.Min(1f, sc), enabled: enabled))
            StartGame();

        // Secondary action row (3 crisp 3D pills)
        var rowY = 516f;
        var btnW = 194f;
        var btnH = 54f;
        var gap = 16f;
        var totalW = (btnW * 3f) + (gap * 2f);
        var x0 = (VirtualScreen.Width - totalW) * 0.5f;

        if (Widgets.Button(new Rectangle(x0, rowY, btnW, btnH), "Triagem / Novo", Theme.Primary, Color.White, fontSize: 18f, enabled: enabled))
            OpenNewOnboarding();

        if (Widgets.Button(new Rectangle(x0 + btnW + gap, rowY, btnW, btnH), "Área Educador", Theme.Purple, Color.White, fontSize: 18f, enabled: enabled))
            OpenEducatorShortcut();

        if (Widgets.Button(new Rectangle(x0 + ((btnW + gap) * 2f), rowY, btnW, btnH), "Sobre e Apoiar", Theme.Orange, Color.White, fontSize: 18f, enabled: enabled))
        {
            Services.Sfx.Play(SfxId.Click);
            _copiedPixNotice = null;
            _showAboutModal = true;
        }
    }

    private void DrawAboutAndSupportModal()
    {
        Widgets.DimBackdrop(0.55f);

        var modal = new Rectangle(210f, 96f, 860f, 526f);
        Shapes.DrawCard(modal, Theme.Panel, Theme.Primary, 0.08f, 4f, shadow: true);

        BrandLogoRenderer.DrawCompactLogo(new Vector2(modal.X + 148f, modal.Y + 46f), 1.0f, Time);
        Text.Draw("Versão 1.3.0 — Apoio à Alfabetização e Dislexia", new Vector2(modal.X + 278f, modal.Y + 36f), 18f, Theme.TextSoft, bold: true);

        Text.DrawWrapped(
            "O Alpha Kids é uma ferramenta gamificada de apoio à alfabetização para crianças brasileiras com dislexia, construída com base na neurociência da leitura, no método fônico estruturado e na cultura do Brasil.",
            new Vector2(modal.X + 34f, modal.Y + 94f),
            modal.Width - 68f,
            18f,
            Theme.Text,
            lineSpacing: 1.32f);

        // Company & Legal Box
        var companyBox = new Rectangle(modal.X + 34f, modal.Y + 186f, modal.Width - 68f, 92f);
        Shapes.DrawCard(companyBox, Theme.Background, Theme.Primary.WithAlpha(0.45f), 0.16f, 2f, shadow: false);
        Text.Draw($"Titular: {LegalDocuments.CompanyName}", new Vector2(companyBox.X + 20f, companyBox.Y + 14f), 18f, Theme.PrimaryDark, bold: true);
        Text.Draw($"CNPJ: {LegalDocuments.CompanyCnpj}  •  Marca: {LegalDocuments.BrandName}", new Vector2(companyBox.X + 20f, companyBox.Y + 42f), 16f, Theme.Text);
        Text.Draw("Privacidade infantil (LGPD Art. 14 / ECA): dados 100% locais, sem anúncios.", new Vector2(companyBox.X + 20f, companyBox.Y + 66f), 15f, Theme.TextSoft);

        // Support / Pix Donation Box
        var pixBox = new Rectangle(modal.X + 34f, modal.Y + 294f, modal.Width - 68f, 134f);
        Shapes.DrawCard(pixBox, Theme.Yellow.Lighten(0.76f), Theme.Orange, 0.16f, 2.5f, shadow: false);
        Text.Draw("Apoie a alfabetização inclusiva gratuita no Brasil!", new Vector2(pixBox.X + 20f, pixBox.Y + 14f), 19f, Theme.Orange.Darken(0.18f), bold: true);
        Text.DrawWrapped(
            $"Você pode apoiar o desenvolvimento contínuo do Alpha Kids fazendo uma doação via Pix para o CNPJ da {LegalDocuments.CompanyName}:",
            new Vector2(pixBox.X + 20f, pixBox.Y + 42f),
            pixBox.Width - 40f,
            16f,
            Theme.Text,
            lineSpacing: 1.24f);

        var pixPill = new Rectangle(pixBox.X + 20f, pixBox.Y + 86f, 440f, 36f);
        Raylib.DrawRectangleRounded(pixPill, 0.45f, 8, Theme.Panel);
        Raylib.DrawRectangleRoundedLinesEx(pixPill, 0.45f, 8, 2f, Theme.Orange);
        Text.DrawInRect($"Chave Pix (CNPJ): {LegalDocuments.CompanyCnpj}", pixPill, 17f, Theme.PrimaryDark, bold: true);

        if (Widgets.Button(new Rectangle(pixBox.X + 476f, pixBox.Y + 84f, 210f, 40f), "Copiar Chave Pix", Theme.Green, Color.White, fontSize: 16f))
        {
            Raylib.SetClipboardText(LegalDocuments.CompanyCnpj);
            _copiedPixNotice = "Chave Pix copiada para a área de transferência!";
            Services.Sfx.Play(SfxId.Sparkle);
        }

        if (!string.IsNullOrEmpty(_copiedPixNotice))
            Text.Draw(_copiedPixNotice, new Vector2(modal.X + 38f, modal.Y + 436f), 15f, Theme.GreenDark, bold: true);

        // Bottom actions: Termos Legais | Fechar
        if (Widgets.Button(new Rectangle(modal.X + 34f, modal.Y + 458f, 240f, 50f), "Ver Termos Legais", Theme.Primary, Color.White, fontSize: 18f))
        {
            Services.Sfx.Play(SfxId.Click);
            _showAboutModal = false;
            Services.Scenes.Go(new LegalTermsScene(Services, readOnlyMode: true, returnSceneFactory: () => new SplashScene(Services)));
            return;
        }

        if (Widgets.Button(new Rectangle(modal.X + modal.Width - 214f, modal.Y + 458f, 180f, 50f), "Fechar", Theme.Background, Theme.Text, fontSize: 19f))
        {
            Services.Sfx.Play(SfxId.Click);
            _showAboutModal = false;
        }

        Input.ConsumeClick();
    }

    private void StartGame()
    {
        if (_navigated) return;
        _navigated = true;
        Services.Sfx.Play(SfxId.Pop);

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
