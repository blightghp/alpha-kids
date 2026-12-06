using System.Numerics;
using AlphaKids.Domain.Legal;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Art;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.Scenes;

/// <summary>
/// First-access legal agreement screen displaying reproduction rights authorization,
/// intellectual property protection, and LGPD/ECA child-privacy terms bound to
/// Lexikognos Apoio A Educacao LTDA (CNPJ 68.352.391/0001-47).
/// Can also be opened in read-only mode from the Educator Panel.
/// </summary>
public sealed class LegalTermsScene(
    GameServices services,
    bool readOnlyMode = false,
    Func<IScene>? returnSceneFactory = null) : Scene(services)
{
    private float _scrollY;
    private float _contentHeight;
    private bool _acceptedCheckbox;
    private string? _notice;

    public override SubtitleDockMode SubtitleDock => SubtitleDockMode.TopCenter;

    public override void Enter()
    {
        _scrollY = 0f;
        _acceptedCheckbox = readOnlyMode || Services.App.Onboarding.HasAcceptedCurrentTerms();
        _notice = null;

        if (!readOnlyMode)
            Services.Speech.Speak(LegalDocuments.SpokenSummary, interrupt: true);
    }

    public override void Exit()
    {
        Services.Speech.Stop();
    }

    protected override void OnUpdate(float dt)
    {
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
        WorldBackgrounds.Draw(Services.ActivePreferredTheme, Time);
        Raylib.DrawRectangle(0, 0, VirtualScreen.Width, VirtualScreen.Height, Theme.Background.WithAlpha(0.86f));

        // Main clean legal sheet
        var sheet = new Rectangle(84f, 24f, 1112f, 664f);
        Shapes.DrawCard(sheet, Theme.Panel, Theme.Primary, 0.05f, 3f, shadow: true);

        // Header strip
        Raylib.DrawRectangleRounded(new Rectangle(sheet.X + 3f, sheet.Y + 3f, sheet.Width - 6f, 94f), 0.12f, 10, Theme.Primary.Lighten(0.88f));

        if (readOnlyMode && Widgets.BackButton(new Vector2(sheet.X + 46f, sheet.Y + 50f)))
            ReturnFromReadOnly();

        var titleX = readOnlyMode ? sheet.X + 94f : sheet.X + 34f;
        Text.Draw(LegalDocuments.DocumentTitle, new Vector2(titleX, sheet.Y + 18f), 22f, Theme.PrimaryDark, bold: true);
        Text.Draw(
            $"{LegalDocuments.CompanyName}  •  CNPJ: {LegalDocuments.CompanyCnpj}  •  Versão {LegalDocuments.CurrentVersion}",
            new Vector2(titleX, sheet.Y + 54f),
            16f,
            Theme.TextSoft,
            bold: true);

        // Speaker button for accessible spoken summary
        var muted = !Services.Speech.Enabled;
        if (Widgets.SpeakerButton(new Vector2(sheet.X + sheet.Width - 46f, sheet.Y + 50f), 26f, Services.Speech.IsSpeaking, Time, muted: muted))
        {
            Services.Sfx.Play(SfxId.Click);
            if (muted) Services.ToggleNarration();
            Services.Speech.Speak(LegalDocuments.SpokenSummary, interrupt: true);
        }

        // Scrollable legal text area
        var viewport = new Rectangle(sheet.X + 28f, sheet.Y + 114f, sheet.Width - 102f, readOnlyMode ? 464f : 386f);
        Shapes.DrawCard(viewport, Theme.Background, Theme.Gray.Lighten(0.15f), 0.04f, 2f, shadow: false);

        VirtualScreen.BeginClip(viewport);
        var y = viewport.Y + 16f - _scrollY;
        var textW = viewport.Width - 34f;
        var startY = y;

        foreach (var section in LegalDocuments.Sections)
        {
            var titleH = Text.DrawWrapped(section.Title, new Vector2(viewport.X + 18f, y), textW, 19f, Theme.PrimaryDark, bold: true, lineSpacing: 1.25f);
            y += titleH + 4f;

            var bodyH = Text.DrawWrapped(section.Body, new Vector2(viewport.X + 18f, y), textW, 16.5f, Theme.Text, bold: false, lineSpacing: 1.38f);
            y += bodyH + 16f;
        }

        _contentHeight = MathF.Max(viewport.Height, (y - startY) + 20f);
        VirtualScreen.EndClip();

        DrawScrollControls(viewport);

        if (readOnlyMode)
        {
            var consent = Services.App.Onboarding.GetLegalConsent();
            var status = consent.Accepted && consent.AcceptedAt is { } at
                ? $"Termo aceito em {at:dd/MM/yyyy HH:mm} — Versão {consent.TermsVersion}."
                : "Termo pendente de aceite.";
            Text.Draw(status, new Vector2(sheet.X + 34f, sheet.Y + 602f), 17f, Theme.GreenDark, bold: true);

            if (Widgets.Button(new Rectangle(sheet.X + sheet.Width - 224f, sheet.Y + 592f, 194f, 54f), "Fechar", Theme.Primary, Color.White, fontSize: 20f))
                ReturnFromReadOnly();
        }
        else
        {
            // Mandatory acceptance checkbox
            var checkRect = new Rectangle(sheet.X + 32f, sheet.Y + 512f, sheet.Width - 64f, 62f);
            if (Widgets.Checkbox(
                checkRect,
                _acceptedCheckbox,
                $"Li e concordo com o Termo de Autorização de Direitos de Reprodução, Uso Educacional e Privacidade da {LegalDocuments.CompanyName} (CNPJ {LegalDocuments.CompanyCnpj}).",
                fontSize: 16.5f))
            {
                _acceptedCheckbox = !_acceptedCheckbox;
                _notice = null;
                Services.Sfx.Play(SfxId.Click);
            }

            if (!string.IsNullOrEmpty(_notice))
                Text.Draw(_notice, new Vector2(sheet.X + 34f, sheet.Y + 576f), 15f, Theme.Red, bold: true);

            // Decline / Exit button
            if (Widgets.Button(new Rectangle(sheet.X + 32f, sheet.Y + 598f, 224f, 52f), "Recusar e Sair", Theme.Background, Theme.TextSoft, fontSize: 18f))
            {
                Services.Sfx.Play(SfxId.Click);
                Services.ShouldExit = true;
            }

            // Accept & Continue button
            var acceptRect = new Rectangle(sheet.X + sheet.Width - 362f, sheet.Y + 592f, 330f, 58f);
            if (Widgets.Button(acceptRect, "Aceitar e Continuar >", Theme.Green, Color.White, fontSize: 22f, enabled: _acceptedCheckbox))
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

        BrandFooter.Draw(lightText: false, rightAligned: false, y: 706f);
    }

    private void DrawScrollControls(Rectangle viewport)
    {
        var maxScroll = MaxScroll();
        var sbX = viewport.X + viewport.Width + 14f;

        if (Widgets.Button(new Rectangle(sbX, viewport.Y, 44f, 44f), "^", Theme.Background, Theme.Text, fontSize: 20f, enabled: _scrollY > 1f))
            _scrollY = MathF.Max(0f, _scrollY - 140f);

        if (Widgets.Button(new Rectangle(sbX, viewport.Y + viewport.Height - 44f, 44f, 44f), "v", Theme.Background, Theme.Text, fontSize: 20f, enabled: _scrollY < maxScroll - 1f))
            _scrollY = MathF.Min(maxScroll, _scrollY + 140f);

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
