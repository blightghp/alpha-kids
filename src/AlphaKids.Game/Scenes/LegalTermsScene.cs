using System.Numerics;
using AlphaKids.Domain.Legal;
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
/// First-access legal agreement screen displaying reproduction rights authorization,
/// intellectual property protection, and LGPD/ECA child-privacy terms bound to
/// Lexikognos Apoio A Educacao LTDA (CNPJ 68.352.391/0001-47).
/// Uses the <c>ui_universal</c> 9-slice parchment shell while preserving 100% of legal text and vector fallback.
/// </summary>
public sealed class LegalTermsScene(
    GameServices services,
    bool readOnlyMode = false,
    Func<IScene>? returnSceneFactory = null,
    bool illustratedArt = true) : Scene(services), IPaintedBackdropScene
{
    private static readonly Color HeadingNavy = new(33, 56, 82, 255);
    private static readonly string SubtitleLine =
        $"{LegalDocuments.CompanyName}  •  CNPJ: {LegalDocuments.CompanyCnpj}  •  Versão {LegalDocuments.CurrentVersion}";
    private static readonly string CheckboxLabel =
        $"Li e concordo com o Termo de Autorização de Direitos de Reprodução, Uso Educacional e Privacidade da {LegalDocuments.CompanyName} (CNPJ {LegalDocuments.CompanyCnpj}).";

    private readonly IllustratedUiKit _kit = new(
        services.ToonAtlases,
        "ui_frame_panel_parchment_rope", "ui_frame_card_inset_cream", "ui_btn_round_rope_back_idle",
        "ui_btn_option_wood_idle", "ui_btn_wood_blue_idle", "ui_btn_rope_green_wide_idle");
    private readonly bool _illustratedArt = illustratedArt;

    private float _scrollY;
    private float _contentHeight;
    private bool _acceptedCheckbox;
    private string? _notice;
    private string _cachedReadOnlyStatus = "";

    public override SubtitleDockMode SubtitleDock => SubtitleDockMode.BottomCenter;

    public override SubtitleSafeBand? SubtitleSafeArea => readOnlyMode
        ? new(596f, 610f, 364f, 68f, GrowUpward: false, MaxLines: 2)
        : new(350f, 610f, 474f, 68f, GrowUpward: false, MaxLines: 2);

    internal bool IsIllustrated => _illustratedArt && _kit.IsAvailable;

    public override void Enter()
    {
        _scrollY = 0f;
        _acceptedCheckbox = readOnlyMode || Services.App.Onboarding.HasAcceptedCurrentTerms();
        _notice = null;
        if (readOnlyMode)
        {
            var consent = Services.App.Onboarding.GetLegalConsent();
            _cachedReadOnlyStatus = consent.Accepted && consent.AcceptedAt is { } at
                ? $"Termo aceito em {at:dd/MM/yyyy HH:mm} — Versão {consent.TermsVersion}."
                : "Termo pendente de aceite.";
        }

        PrepareArt();
        if (!readOnlyMode)
            Services.Speech.Speak(LegalDocuments.SpokenSummary, interrupt: true);
    }

    public override void Exit()
    {
        Services.Speech.Stop();
    }

    private void PrepareArt()
    {
        if (_illustratedArt)
            _kit.Prepare(Services.QualityManager.ActiveProfile);
    }

    protected override void OnUpdate(float dt)
    {
        PrepareArt();
        if (readOnlyMode && Input.KeyPressed(KeyboardKey.Escape))
        {
            ReturnFromReadOnly();
            return;
        }

        if (MathF.Abs(Input.Wheel) > 0.01f)
            _scrollY = Math.Clamp(_scrollY - (Input.Wheel * 52f), 0f, MaxScroll());
    }

    protected override void OnDraw()
    {
        if (!Raylib.IsWindowReady())
            return;

        var comfort = Services.QualityManager.ActiveProfile.VisualComfortModeActive;
        if (Raylib.IsWindowReady())
        {
            Services.Backdrop.Draw(Services.ActivePreferredTheme, Services.QualityManager.ActiveProfile, comfort ? 0f : Time);
            Raylib.DrawRectangle(
                0,
                0,
                VirtualScreen.Width,
                VirtualScreen.Height,
                Theme.Background.WithAlpha(IsIllustrated ? 0.36f : 0.86f));
        }

        // Main clean legal sheet
        var sheet = new Rectangle(84f, 22f, 1112f, 666f);
        if (IsIllustrated)
        {
            _kit.Panel("ui_frame_panel_parchment_rope", sheet, Color.White);
            IllustratedUiKit.ReadingSurface(sheet, 24f, 20f, 26f);
        }
        else if (Raylib.IsWindowReady())
        {
            Shapes.DrawCard(sheet, Theme.Panel, Theme.Primary, 0.05f, 3f, shadow: true);
            Raylib.DrawRectangleRounded(new Rectangle(sheet.X + 3f, sheet.Y + 3f, sheet.Width - 6f, 94f), 0.12f, 10, Theme.Primary.Lighten(0.88f));
        }

        if (readOnlyMode)
        {
            var backPos = new Vector2(sheet.X + 52f, sheet.Y + 52f);
            bool back;
            if (IsIllustrated)
            {
                back = _kit.RoundButton(backPos, 28f, "ui_btn_round_rope_back_idle");
            }
            else
            {
                back = Raylib.IsWindowReady() ? Widgets.BackButton(backPos) : Input.ClickedInCircle(backPos, 26f);
            }

            if (back)
                ReturnFromReadOnly();
        }

        var titleX = readOnlyMode ? sheet.X + 96f : sheet.X + 38f;
        IllustratedUiKit.Label(LegalDocuments.DocumentTitle, titleX, sheet.Y + 22f, 21.5f, IsIllustrated ? HeadingNavy : Theme.PrimaryDark, bold: true);
        IllustratedUiKit.Label(SubtitleLine, titleX, sheet.Y + 56f, 15.5f, IsIllustrated ? ToonPalette.ReadText : Theme.TextSoft, bold: true);

        // Speaker button for accessible spoken summary
        var muted = !Services.Speech.Enabled;
        if (Raylib.IsWindowReady() && Widgets.SpeakerButton(new Vector2(sheet.X + sheet.Width - 50f, sheet.Y + 52f), 26f, Services.Speech.IsSpeaking, comfort ? 0f : Time, muted: muted))
        {
            Services.Sfx.Play(SfxId.Click);
            if (muted) Services.ToggleNarration();
            Services.Speech.Speak(LegalDocuments.SpokenSummary, interrupt: true);
        }

        // Scrollable legal text area (Zona A cream #FBF5E6 for WCAG AAA legibility)
        var viewport = new Rectangle(sheet.X + 32f, sheet.Y + 108f, sheet.Width - 112f, readOnlyMode ? 462f : 386f);
        if (IsIllustrated)
            _kit.Panel("ui_frame_card_inset_cream", viewport, Color.White);
        else if (Raylib.IsWindowReady())
            Shapes.DrawCard(viewport, Theme.Background, Theme.Gray.Lighten(0.15f), 0.04f, 2f, shadow: false);

        if (Raylib.IsWindowReady())
        {
            VirtualScreen.BeginClip(viewport);
            var y = viewport.Y + 16f - _scrollY;
            var textW = viewport.Width - 36f;
            var startY = y;

            for (var i = 0; i < LegalDocuments.Sections.Count; i++)
            {
                var section = LegalDocuments.Sections[i];
                var titleH = Text.DrawWrapped(section.Title, new Vector2(viewport.X + 18f, y), textW, 19f, IsIllustrated ? HeadingNavy : Theme.PrimaryDark, bold: true, lineSpacing: 1.25f);
                y += titleH + 4f;

                var bodyH = Text.DrawWrapped(section.Body, new Vector2(viewport.X + 18f, y), textW, 16.5f, ToonPalette.ReadText, bold: false, lineSpacing: 1.38f);
                y += bodyH + 16f;
            }

            _contentHeight = MathF.Max(viewport.Height, (y - startY) + 20f);
            VirtualScreen.EndClip();
        }

        DrawScrollControls(viewport);

        if (readOnlyMode)
        {
            IllustratedUiKit.Label(_cachedReadOnlyStatus, sheet.X + 38f, sheet.Y + 600f, 17f, Theme.GreenDark, bold: true);

            var closeRect = new Rectangle(sheet.X + sheet.Width - 228f, sheet.Y + 588f, 194f, 54f);
            var closeClicked = IsIllustrated
                ? _kit.Button(closeRect, "ui_btn_wood_blue_idle", "Fechar", 20f, Color.White, shadow: true)
                : Raylib.IsWindowReady()
                    ? Widgets.Button(closeRect, "Fechar", Theme.Primary, Color.White, fontSize: 20f)
                    : Input.ClickedIn(closeRect);
            if (closeClicked)
                ReturnFromReadOnly();
        }
        else
        {
            // Mandatory acceptance checkbox
            var checkRect = new Rectangle(sheet.X + 34f, sheet.Y + 506f, sheet.Width - 68f, 62f);
            var toggled = Raylib.IsWindowReady()
                ? Widgets.Checkbox(checkRect, _acceptedCheckbox, CheckboxLabel, fontSize: 16.5f)
                : Input.ClickedIn(checkRect);
            if (toggled)
            {
                _acceptedCheckbox = !_acceptedCheckbox;
                _notice = null;
                Services.Sfx.Play(SfxId.Click);
            }

            if (!string.IsNullOrEmpty(_notice))
                IllustratedUiKit.Label(_notice, sheet.X + 36f, sheet.Y + 572f, 15f, Theme.Red, bold: true);

            // Decline / Exit button
            var declineRect = new Rectangle(sheet.X + 34f, sheet.Y + 594f, 224f, 52f);
            var declineClicked = IsIllustrated
                ? _kit.Button(declineRect, "ui_btn_option_wood_idle", "Recusar e Sair", 17.5f, ToonPalette.ReadText)
                : Raylib.IsWindowReady()
                    ? Widgets.Button(declineRect, "Recusar e Sair", Theme.Background, Theme.TextSoft, fontSize: 18f)
                    : Input.ClickedIn(declineRect);
            if (declineClicked)
            {
                Services.Sfx.Play(SfxId.Click);
                Services.ShouldExit = true;
            }

            // Accept & Continue button
            var acceptRect = new Rectangle(sheet.X + sheet.Width - 364f, sheet.Y + 588f, 330f, 58f);
            bool acceptClicked;
            if (IsIllustrated)
            {
                if (_acceptedCheckbox)
                {
                    acceptClicked = _kit.Button(acceptRect, "ui_btn_rope_green_wide_idle", "Aceitar e Continuar >", 21f, ToonPalette.ReadText);
                }
                else
                {
                    _kit.Panel("ui_btn_option_wood_idle", acceptRect, new Color((byte)200, (byte)195, (byte)190, (byte)215), acceptRect.Height / 42f);
                    IllustratedUiKit.Centered("Aceitar e Continuar >", acceptRect, 20f, Theme.TextSoft, bold: true);
                    acceptClicked = false;
                }
            }
            else
            {
                acceptClicked = Raylib.IsWindowReady()
                    ? Widgets.Button(acceptRect, "Aceitar e Continuar >", Theme.Green, Color.White, fontSize: 22f, enabled: _acceptedCheckbox)
                    : _acceptedCheckbox && Input.ClickedIn(acceptRect);
            }

            if (acceptClicked)
            {
                Services.App.Onboarding.AcceptLegalTerms();
                Services.Sfx.Play(SfxId.Correct);
                Services.Scenes.Go(new WelcomeOnboardingScene(Services));
            }
            else if (!_acceptedCheckbox && Input.ClickedIn(acceptRect))
            {
                _notice = "Marque a caixa de aceite acima para continuar.";
                Services.Sfx.Play(SfxId.TryAgain);
            }
        }

        if (Raylib.IsWindowReady())
        {
            if (IsIllustrated)
                Raylib.DrawRectangleRounded(new Rectangle(498f, 695f, 284f, 23f), 0.9f, 8, ToonPalette.ReadBackground.WithAlpha(0.9f));
            BrandFooter.Draw(lightText: false, rightAligned: false, y: 706f);
        }
    }

    private void DrawScrollControls(Rectangle viewport)
    {
        var maxScroll = MaxScroll();
        var sbX = viewport.X + viewport.Width + 14f;

        var upRect = new Rectangle(sbX, viewport.Y, 44f, 44f);
        var upClicked = IsIllustrated
            ? _scrollY > 1f && _kit.Button(upRect, "ui_btn_option_wood_idle", "^", 20f, ToonPalette.ReadText)
            : Raylib.IsWindowReady()
                ? Widgets.Button(upRect, "^", Theme.Background, Theme.Text, fontSize: 20f, enabled: _scrollY > 1f)
                : _scrollY > 1f && Input.ClickedIn(upRect);
        if (IsIllustrated && _scrollY <= 1f)
        {
            KeyboardFocusNav.RegisterRect(upRect, enabled: false, out _); // guarda o lugar da seta
            _kit.Panel("ui_btn_option_wood_idle", upRect, new Color((byte)205, (byte)200, (byte)194, (byte)190), upRect.Height / 42f);
            IllustratedUiKit.Centered("^", upRect, 20f, Theme.TextSoft, bold: true);
        }

        if (upClicked)
            _scrollY = MathF.Max(0f, _scrollY - 140f);

        var downRect = new Rectangle(sbX, viewport.Y + viewport.Height - 44f, 44f, 44f);
        var downClicked = IsIllustrated
            ? _scrollY < maxScroll - 1f && _kit.Button(downRect, "ui_btn_option_wood_idle", "v", 20f, ToonPalette.ReadText)
            : Raylib.IsWindowReady()
                ? Widgets.Button(downRect, "v", Theme.Background, Theme.Text, fontSize: 20f, enabled: _scrollY < maxScroll - 1f)
                : _scrollY < maxScroll - 1f && Input.ClickedIn(downRect);
        if (IsIllustrated && _scrollY >= maxScroll - 1f)
        {
            KeyboardFocusNav.RegisterRect(downRect, enabled: false, out _);
            _kit.Panel("ui_btn_option_wood_idle", downRect, new Color((byte)205, (byte)200, (byte)194, (byte)190), downRect.Height / 42f);
            IllustratedUiKit.Centered("v", downRect, 20f, Theme.TextSoft, bold: true);
        }

        if (downClicked)
            _scrollY = MathF.Min(maxScroll, _scrollY + 140f);

        if (!Raylib.IsWindowReady())
            return;

        var trackTop = viewport.Y + 54f;
        var trackH = MathF.Max(40f, viewport.Height - 108f);
        Raylib.DrawRectangleRounded(new Rectangle(sbX + 16f, trackTop, 12f, trackH), 0.5f, 6, Theme.Gray.WithAlpha(0.35f));

        if (maxScroll > 1f)
        {
            var thumbH = MathF.Max(32f, trackH * (viewport.Height / MathF.Max(viewport.Height, _contentHeight)));
            var thumbY = trackTop + ((trackH - thumbH) * (_scrollY / maxScroll));
            Raylib.DrawRectangleRounded(new Rectangle(sbX + 16f, thumbY, 12f, thumbH), 0.5f, 6, Theme.Primary);
        }
    }

    private float MaxScroll() => MathF.Max(0f, _contentHeight - (readOnlyMode ? 464f : 386f));

    private void ReturnFromReadOnly()
    {
        Services.Sfx.Play(SfxId.Click);
        Services.Scenes.Go(returnSceneFactory is not null ? returnSceneFactory() : new ProfileSelectScene(Services));
    }
}
