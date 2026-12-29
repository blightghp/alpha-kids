using System.Numerics;
using AlphaKids.Domain.Art;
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
/// Intuitive first-access / new-profile screen:
/// Step 1 asks who is accessing (Professor, Responsável, or Criança).
/// Step 2 collects child info — and if Criança was chosen, requires the child's birth date (calculating age)
/// plus a legal guardian's birth date (18+) and typed relationship (grau de parentesco) under LGPD Art. 14.
/// Uses the <c>ui_universal</c> 9-slice shell and 8 child avatars (<c>avatars_ui</c>) with full vector fallback.
/// </summary>
public sealed class WelcomeOnboardingScene(
    GameServices services,
    AccessRole? preselectedRole = null,
    bool illustratedArt = true) : Scene(services), IPaintedBackdropScene
{
    private readonly StageGuide _headerGuide = new();
    private readonly StageGuide _formGuide = new();

    private enum FieldId
    {
        ChildName,
        ChildDob,
        GuardianDob,
        Relationship,
    }

    private static readonly string[] RelationshipChips = ["Mãe", "Pai", "Avó", "Avô", "Tio(a)", "Tutor"];
    private static readonly Color HeadingNavy = new(33, 56, 82, 255);

    private readonly IllustratedUiKit _kit = new(
        services.ToonAtlases,
        "ui_frame_topbar_parchment", "ui_btn_round_rope_back_idle", "ui_frame_panel_parchment_rope",
        "ui_frame_card_rope_orange", "ui_frame_card_rope_green", "ui_frame_card_rope_blue",
        "ui_frame_card_inset_cream", "ui_btn_wood_blue_idle", "ui_btn_option_wood_idle",
        "ui_btn_option_teal_active", "ui_btn_rope_green_wide_idle");
    private readonly AvatarAtlasKit _avatars = new(services.ToonAtlases);
    private readonly bool _illustratedArt = illustratedArt;

    private AccessRole? _selectedRole = preselectedRole;
    private FieldId _activeField = FieldId.ChildName;

    private string _childName = "";
    private string _childDobDigits = "";
    private string _guardianDobDigits = "";
    private string _relationship = "";
    private bool _guardianConsent;
    private bool _leavingFields;
    private int _avatarIndex;
    private string? _errorMessage;
    private bool _hasExistingProfiles;

    public override SubtitleDockMode SubtitleDock => SubtitleDockMode.BottomCenter;

    public override SubtitleSafeBand? SubtitleSafeArea => _selectedRole is null
        ? new(240f, 622f, 800f, 74f, GrowUpward: false, MaxLines: 2)
        : new(46f, 616f, 784f, 76f, GrowUpward: false, MaxLines: 2);

    internal bool IsIllustrated => _illustratedArt && _kit.IsAvailable;
    internal bool HasIllustratedAvatars => _illustratedArt && _avatars.IsAvailable;
    internal AccessRole? SelectedRoleForTest => _selectedRole;
    internal string ChildNameForTest => _childName;
    internal string ChildDobForTest => _childDobDigits;
    internal int AvatarIndexForTest => _avatarIndex;

    public override void Enter()
    {
        _errorMessage = null;
        _hasExistingProfiles = Services.App.Profiles.ListProfiles().Count > 0;
        PrepareArt();
        if (_selectedRole is null)
        {
            Services.Speech.Speak(
                "Olá! Bem-vindo ao Alpha Kids! Conte para mim: quem está acessando agora? Criança, responsável ou professor?",
                interrupt: true);
        }
        else
        {
            SpeakRolePrompt(_selectedRole.Value);
        }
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
        if (_selectedRole is not null)
        {
            // O formulário trata o Tab entre campos e o Enter de envio. No modo teclado (cartões, botões ou um campo
            // focalizado) quem trata é o foco.
            var keyboard = KeyboardFocusNav.IsKeyboardMode;
            if (!keyboard && Input.KeyPressed(KeyboardKey.Tab))
            {
                var back = Input.IsShiftDown();
                // Shift+Tab no primeiro campo segue para o foco comum, que vai ao último controle
                if (!back || _activeField != FieldId.ChildName)
                {
                    // Aqui o Tab troca de campo; ligar o modo teclado faria o campo seguinte parar de receber digitação
                    KeyboardFocusNav.ResetOnSceneChange();
                    KeyboardFocusNav.ConsumeTabThisFrame();
                    var last = _selectedRole == AccessRole.Crianca ? FieldId.Relationship : FieldId.ChildDob;
                    if (!back && _activeField == last)
                        _leavingFields = true; // do último campo o Tab segue para os cartões
                    else
                        CycleActiveField(back);
                }
            }
            else if (Input.KeyPressed(KeyboardKey.Escape))
            {
                KeyboardFocusNav.ResetOnSceneChange();
                _selectedRole = null;
                _errorMessage = null;
                Services.Sfx.Play(SfxId.Click);
            }
            else if (!keyboard && Input.KeyPressed(KeyboardKey.Enter))
            {
                SubmitProfile(_selectedRole == AccessRole.Crianca);
            }
        }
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
                Theme.Background.WithAlpha(IsIllustrated ? 0.36f : 0.76f));
        }

        if (_selectedRole is null)
            DrawRoleSelectionStep();
        else if (_selectedRole == AccessRole.Crianca)
            DrawChildWithGuardianStep();
        else
            DrawAdultSetupStep(_selectedRole.Value);

        if (Raylib.IsWindowReady())
        {
            if (IsIllustrated)
                Raylib.DrawRectangleRounded(new Rectangle(498f, 695f, 284f, 23f), 0.9f, 8, ToonPalette.ReadBackground.WithAlpha(0.9f));
            BrandFooter.Draw(lightText: false, rightAligned: false, y: 706f);
        }
    }

    private void DrawRoleSelectionStep()
    {
        // Top speaker + optional shortcut to existing profiles (cached in Enter to avoid 60 FPS disk I/O)
        if (Widgets.SpeakerButton(new Vector2(60, 56), 30, Services.Speech.IsSpeaking, Services.QualityManager.ActiveProfile.VisualComfortModeActive ? 0f : Time, muted: !Services.Speech.Enabled))
        {
            Services.Sfx.Play(SfxId.Click);
            if (!Services.Speech.Enabled)
                Services.ToggleNarration();
            Services.Speech.Speak("Quem está acessando o Alpha Kids agora? Toque em Sou Criança, Sou Responsável ou Sou Professor.", interrupt: true);
        }

        if (_hasExistingProfiles)
        {
            var existingRect = new Rectangle(972, 24, 274, 52);
            var existingClicked = IsIllustrated
                ? _kit.Button(existingRect, "ui_btn_wood_blue_idle", "Já tenho perfil >", 18.5f, Color.White, shadow: true)
                : Widgets.Button(existingRect, "Já tenho perfil >", Theme.Primary, Color.White, fontSize: 19f);
            if (existingClicked)
            {
                Services.Sfx.Play(SfxId.Click);
                Services.Scenes.Go(new ProfileSelectScene(Services));
                return;
            }
        }

        // Warm header with Lalá + Fredoka Display heading
        if (Raylib.IsWindowReady())
        {
            var t = Services.QualityManager.ActiveProfile.VisualComfortModeActive ? 0f : Time;
            var headerMood = Services.Speech.IsSpeaking ? MascotMood.Talking : MascotMood.Happy;
            // A arte pousa em cima da faixa do título (pés em y≈207)
            if (!_headerGuide.TryShow(Services, new Vector2(640, 154), 0.92f, headerMood, Time))
                MascotRenderer.Draw(new Vector2(640, 134), 0.92f, headerMood, t);
            if (IsIllustrated)
            {
                var headingPill = new Rectangle(300f, 206f, 680f, 92f);
                _kit.Panel("ui_frame_card_inset_cream", headingPill, Color.White);
            }

            Text.DrawDisplayCentered("Quem está acessando agora?", new Vector2(640f, 232f), 42f, IsIllustrated ? HeadingNavy : Theme.PrimaryDark);
            Text.DrawCentered(
                "Vamos adaptar a tela, as orientações e os jogos especialmente para você.",
                640f,
                274f,
                19.5f,
                IsIllustrated ? ToonPalette.ReadText : Theme.TextSoft);
        }

        // 3 large intuitive role cards (y = 304..606, deixando y = 622..696 livre para legenda e rodapé)
        DrawRoleCard(
            new Rectangle(90, 304, 344, 302),
            AccessRole.Crianca,
            "Sou Criança",
            "Quero brincar com a Lalá e aprender a ler! (Um adulto vai confirmar sua entrada.)",
            "avatar_arara",
            Theme.Orange);

        DrawRoleCard(
            new Rectangle(468, 304, 344, 302),
            AccessRole.Responsavel,
            "Sou Responsável",
            "Mãe, pai ou familiar preparando a trilha personalizada para a criança em casa.",
            "casa",
            Theme.Green);

        DrawRoleCard(
            new Rectangle(846, 304, 344, 302),
            AccessRole.Professor,
            "Sou Professor(a)",
            "Escola, sala de aula, AEE ou psicopedagogia acompanhando um(a) estudante.",
            "estrela",
            Theme.Purple);
    }

    private void DrawRoleCard(Rectangle rect, AccessRole role, string title, string desc, string iconKey, Color accent)
    {
        var keyActivated = KeyboardFocusNav.RegisterRect(rect, enabled: true, out var keyFocused);
        var hover = Input.IsHover(rect) || keyFocused;
        var comfort = Services.QualityManager.ActiveProfile.VisualComfortModeActive;
        var drawRect = hover && !comfort
            ? new Rectangle(rect.X - 4f, rect.Y - 6f, rect.Width + 8f, rect.Height + 10f)
            : rect;

        if (IsIllustrated)
        {
            var frameId = role switch
            {
                AccessRole.Crianca => "ui_frame_card_rope_orange",
                AccessRole.Responsavel => "ui_frame_card_rope_green",
                _ => "ui_frame_card_rope_blue",
            };
            _kit.Panel(frameId, drawRect, Color.White);
            IllustratedUiKit.ReadingSurface(drawRect, 20f, 18f, 22f);
        }
        else if (Raylib.IsWindowReady())
        {
            Shapes.DrawCard(drawRect, Theme.Panel, hover ? accent : accent.Lighten(0.35f), 0.12f, hover ? 4.5f : 3f, shadow: true);
        }

        if (Raylib.IsWindowReady())
        {
            var iconCenter = new Vector2(drawRect.X + (drawRect.Width * 0.5f), drawRect.Y + 74f);
            if (role == AccessRole.Crianca && _avatars.DrawAvatar("avatar_arara", iconCenter, 96f, selected: hover))
            {
                // Medalhão infantil ilustrado
            }
            else
            {
                Raylib.DrawCircleV(iconCenter, 50f, accent.Lighten(0.82f));
                IconLibrary.Draw(iconKey, iconCenter, 78f, comfort ? 0f : Time);
            }

            Text.DrawCentered(title, new Vector2(drawRect.X + (drawRect.Width * 0.5f), drawRect.Y + 148f), 26f, accent.Darken(0.22f), bold: true);
            Text.DrawWrapped(desc, new Vector2(drawRect.X + 26f, drawRect.Y + 174f), drawRect.Width - 52f, 15.5f, ToonPalette.ReadText, lineSpacing: 1.24f, centerLines: true);

            var cta = new Rectangle(drawRect.X + 34f, drawRect.Y + drawRect.Height - 64f, drawRect.Width - 68f, 46f);
            if (IsIllustrated)
            {
                _kit.Panel(hover ? "ui_btn_option_teal_active" : "ui_btn_wood_blue_idle", cta, Color.White, cta.Height / 42f);
                IllustratedUiKit.Centered("Escolher", cta, 19.5f, Color.White, bold: true);
            }
            else
            {
                Raylib.DrawRectangleRounded(cta, 0.45f, 10, accent);
                Text.DrawInRect("Escolher", cta, 20f, Color.White, bold: true);
            }
        }

        if (keyActivated || Input.ClickedIn(rect))
        {
            // Sai do modo teclado: o formulário abre já recebendo a digitação no primeiro campo
            KeyboardFocusNav.ResetOnSceneChange();
            _leavingFields = false;
            _selectedRole = role;
            _activeField = FieldId.ChildName;
            _errorMessage = null;
            Services.Sfx.Play(SfxId.Pop);
            SpeakRolePrompt(role);
        }
    }

    private void DrawChildWithGuardianStep()
    {
        DrawStepHeader("Olá, pequeno(a) leitor(a)!", "Informe seus dados e peça a um responsável adulto para autorizar.");

        // LEFT CARD — Dados da Criança
        var leftCard = new Rectangle(46, 118, 578, 494);
        DrawFormPanel(leftCard, Theme.Orange);
        Text.Draw("1. Sobre você (Criança)", new Vector2(leftCard.X + 24, leftCard.Y + 18), 22f, Theme.Orange.Darken(0.15f), bold: true);

        var caretTime = Services.QualityManager.ActiveProfile.VisualComfortModeActive ? 0f : Time;
        Text.Draw("Seu primeiro nome:", new Vector2(leftCard.X + 24, leftCard.Y + 58), 17f, Theme.Text, bold: true);
        var nameRect = new Rectangle(leftCard.X + 24, leftCard.Y + 84, leftCard.Width - 48, 52);
        if (Input.ClickedIn(nameRect)) _activeField = FieldId.ChildName;
        _childName = Widgets.TextInput(nameRect, _childName, "Ex.: Sofia, Lucas...", 18, caretTime, active: _activeField == FieldId.ChildName, fontSize: 26f);
        FollowFocus(FieldId.ChildName);

        Text.Draw("Sua data de nascimento (DD/MM/AAAA):", new Vector2(leftCard.X + 24, leftCard.Y + 150), 17f, Theme.Text, bold: true);
        var dobRect = new Rectangle(leftCard.X + 24, leftCard.Y + 176, 300, 52);
        if (Input.ClickedIn(dobRect)) _activeField = FieldId.ChildDob;
        _childDobDigits = Widgets.TextInput(dobRect, _childDobDigits, "DDMMAAAA", 8, caretTime, active: _activeField == FieldId.ChildDob, digitsOnly: true, fontSize: 24f);
        FollowFocus(FieldId.ChildDob);
        DrawFormattedDateAndAge(new Vector2(dobRect.X + dobRect.Width + 16, dobRect.Y + 14), _childDobDigits, isGuardian: false);

        Text.Draw(HasIllustratedAvatars ? "Escolha seu avatar explorador:" : "Escolha seu bichinho companheiro:", new Vector2(leftCard.X + 24, leftCard.Y + 244), 17f, Theme.Text, bold: true);
        DrawAvatarPicker(leftCard.X + 24, leftCard.Y + 276, cols: 4, cellW: 132, cellH: 102);

        // RIGHT CARD — Autorização do Responsável (LGPD Art. 14)
        var rightCard = new Rectangle(652, 118, 582, 494);
        DrawFormPanel(rightCard, Theme.Primary);
        Text.Draw("2. Autorização do Responsável (Adulto)", new Vector2(rightCard.X + 24, rightCard.Y + 18), 22f, Theme.PrimaryDark, bold: true);

        var infoBanner = new Rectangle(rightCard.X + 24, rightCard.Y + 54, rightCard.Width - 48, 52);
        if (Raylib.IsWindowReady())
            Raylib.DrawRectangleRounded(infoBanner, 0.25f, 8, Theme.Primary.Lighten(0.88f));
        Text.DrawWrapped(
            "Conforme a LGPD (Art. 14), um adulto maior de 18 anos precisa confirmar o acesso da criança.",
            new Vector2(infoBanner.X + 12, infoBanner.Y + 8),
            infoBanner.Width - 24,
            15f,
            Theme.PrimaryDark,
            bold: true,
            lineSpacing: 1.2f);

        Text.Draw("Data de nascimento do responsável (DD/MM/AAAA):", new Vector2(rightCard.X + 24, rightCard.Y + 120), 17f, Theme.Text, bold: true);
        var gDobRect = new Rectangle(rightCard.X + 24, rightCard.Y + 146, 290, 52);
        if (Input.ClickedIn(gDobRect)) _activeField = FieldId.GuardianDob;
        _guardianDobDigits = Widgets.TextInput(gDobRect, _guardianDobDigits, "DDMMAAAA", 8, caretTime, active: _activeField == FieldId.GuardianDob, digitsOnly: true, fontSize: 24f);
        FollowFocus(FieldId.GuardianDob);
        DrawFormattedDateAndAge(new Vector2(gDobRect.X + gDobRect.Width + 14, gDobRect.Y + 14), _guardianDobDigits, isGuardian: true);

        Text.Draw("Grau de parentesco (digite ou escolha abaixo):", new Vector2(rightCard.X + 24, rightCard.Y + 214), 17f, Theme.Text, bold: true);
        var relRect = new Rectangle(rightCard.X + 24, rightCard.Y + 240, rightCard.Width - 48, 52);
        if (Input.ClickedIn(relRect)) _activeField = FieldId.Relationship;
        _relationship = Widgets.TextInput(relRect, _relationship, "Ex.: Mãe, Pai, Avó, Tio, Tutor...", 24, caretTime, active: _activeField == FieldId.Relationship, allowHyphen: true, fontSize: 24f);
        FollowFocus(FieldId.Relationship);
        FocusAfterLastField();

        // Quick relationship suggestion chips
        for (var i = 0; i < RelationshipChips.Length; i++)
        {
            var chipRect = new Rectangle(rightCard.X + 24 + (i * 89), rightCard.Y + 302, 82, 34);
            var selected = string.Equals(_relationship.Trim(), RelationshipChips[i], StringComparison.OrdinalIgnoreCase);
            if (Widgets.Button(chipRect, RelationshipChips[i], selected ? Theme.Primary : Theme.Background, selected ? Color.White : Theme.Text, fontSize: 14f))
            {
                _relationship = RelationshipChips[i];
                _activeField = FieldId.Relationship;
                Services.Sfx.Play(SfxId.Click);
            }
        }

        // Express parental consent checkbox
        var checkRect = new Rectangle(rightCard.X + 24, rightCard.Y + 356, rightCard.Width - 48, 86);
        if (Widgets.Checkbox(
            checkRect,
            _guardianConsent,
            "Declaro ser responsável legal maior de 18 anos e autorizo o uso educacional do Alpha Kids pela criança, com armazenamento apenas local.",
            fontSize: 16f))
        {
            _guardianConsent = !_guardianConsent;
            _errorMessage = null;
            Services.Sfx.Play(SfxId.Click);
        }

        // Helpful keyboard hint inside right card
        Text.Draw("Dica: clique em um campo ou pressione TAB para trocar de campo.", new Vector2(rightCard.X + 24, rightCard.Y + 454), 14f, Theme.TextSoft);

        DrawFooterActionBar(isChildFlow: true);
    }

    private void DrawAdultSetupStep(AccessRole role)
    {
        var isProf = role == AccessRole.Professor;
        var title = isProf ? "Cadastro de Estudante — Modo Professor(a) / AEE" : "Cadastro da Criança — Modo Responsável";
        var sub = isProf
            ? "Cadastre o(a) aluno(a) e responda à triagem para personalizar os jogos e relatórios."
            : "Cadastre sua criança e responda à triagem inicial para descobrir por onde começar.";
        DrawStepHeader(title, sub);

        var leftCard = new Rectangle(76, 126, 520, 476);
        DrawFormPanel(leftCard, isProf ? Theme.Purple : Theme.Green);

        var formGuideAt = new Vector2(leftCard.X + 78, leftCard.Y + 86);
        if (Raylib.IsWindowReady() && !_formGuide.TryShow(Services, formGuideAt, 0.78f, MascotMood.Happy, Time))
            MascotRenderer.Draw(formGuideAt, 0.78f, MascotMood.Happy, Services.QualityManager.ActiveProfile.VisualComfortModeActive ? 0f : Time);
        var welcomeMsg = isProf
            ? "Bem-vindo(a), educador(a)! Todas as métricas de dislexia ficarão no Painel do Educador."
            : "Bem-vindo(a)! Em 1 minuto vamos personalizar o jogo para o ritmo exato da criança.";
        Text.DrawWrapped(welcomeMsg, new Vector2(leftCard.X + 146, leftCard.Y + 38), leftCard.Width - 170, 17f, Theme.Text, bold: true, lineSpacing: 1.3f);

        var caretTime = Services.QualityManager.ActiveProfile.VisualComfortModeActive ? 0f : Time;
        Text.Draw("Primeiro nome da criança:", new Vector2(leftCard.X + 26, leftCard.Y + 174), 18f, Theme.Text, bold: true);
        var nameRect = new Rectangle(leftCard.X + 26, leftCard.Y + 204, leftCard.Width - 52, 56);
        if (Input.ClickedIn(nameRect)) _activeField = FieldId.ChildName;
        _childName = Widgets.TextInput(nameRect, _childName, "Ex.: Ana, Pedro...", 18, caretTime, active: _activeField == FieldId.ChildName, fontSize: 28f);
        FollowFocus(FieldId.ChildName);

        var dobLabel = isProf
            ? "Data de nascimento da criança (opcional — DD/MM/AAAA):"
            : "Data de nascimento da criança (DD/MM/AAAA):";
        Text.Draw(dobLabel, new Vector2(leftCard.X + 26, leftCard.Y + 286), 17f, Theme.Text, bold: true);
        var dobRect = new Rectangle(leftCard.X + 26, leftCard.Y + 316, 260, 54);
        if (Input.ClickedIn(dobRect)) _activeField = FieldId.ChildDob;
        _childDobDigits = Widgets.TextInput(dobRect, _childDobDigits, "DDMMAAAA", 8, caretTime, active: _activeField == FieldId.ChildDob, digitsOnly: true, fontSize: 24f);
        FollowFocus(FieldId.ChildDob);
        DrawFormattedDateAndAge(new Vector2(dobRect.X + dobRect.Width + 14, dobRect.Y + 15), _childDobDigits, isGuardian: false);

        FocusAfterLastField(); // nos perfis adultos a data da criança é o último campo

        Text.Draw("Os dados ficam gravados apenas neste computador (LGPD).", new Vector2(leftCard.X + 26, leftCard.Y + 416), 15f, Theme.TextSoft);

        // Right card: avatar picker
        var rightCard = new Rectangle(624, 126, 580, 476);
        DrawFormPanel(rightCard, Theme.Primary);
        Text.Draw(
            HasIllustratedAvatars ? "Escolha o avatar da criança:" : "Escolha o avatar brasileiro da criança:",
            new Vector2(rightCard.X + 26, rightCard.Y + 24),
            22f,
            IsIllustrated ? HeadingNavy : Theme.PrimaryDark,
            bold: true);
        DrawAvatarPicker(rightCard.X + 26, rightCard.Y + 74, cols: 4, cellW: 134, cellH: 182);

        DrawFooterActionBar(isChildFlow: false);
    }

    private void DrawFormPanel(Rectangle rect, Color vectorBorder)
    {
        if (IsIllustrated)
        {
            _kit.Panel("ui_frame_panel_parchment_rope", rect, Color.White);
            IllustratedUiKit.ReadingSurface(rect, 20f, 18f, 24f);
        }
        else if (Raylib.IsWindowReady())
        {
            Shapes.DrawCard(rect, Theme.Panel, vectorBorder, 0.06f, 3f);
        }
    }

    private void DrawStepHeader(string title, string subtitle)
    {
        if (IsIllustrated)
            _kit.Panel("ui_frame_topbar_parchment", new Rectangle(0f, 0f, VirtualScreen.Width, 98f), Color.White);

        var backCenter = new Vector2(56, 50);
        var back = IsIllustrated
            ? _kit.RoundButton(backCenter, 31f, "ui_btn_round_rope_back_idle")
            : Widgets.BackButton(backCenter);

        if (back)
        {
            Services.Sfx.Play(SfxId.Click);
            _selectedRole = null;
            _errorMessage = null;
            return;
        }

        IllustratedUiKit.Label(title, 106, 20, 29f, IsIllustrated ? HeadingNavy : Theme.PrimaryDark, bold: true);
        IllustratedUiKit.Label(subtitle, 106, 56, 17.5f, IsIllustrated ? ToonPalette.ReadText : Theme.TextSoft);

        var muted = !Services.Speech.Enabled;
        if (Widgets.SpeakerButton(new Vector2(1220, 50), 28, Services.Speech.IsSpeaking, Services.QualityManager.ActiveProfile.VisualComfortModeActive ? 0f : Time, muted: muted))
        {
            Services.Sfx.Play(SfxId.Click);
            if (muted) Services.ToggleNarration();
            if (_selectedRole is { } role) SpeakRolePrompt(role);
        }
    }

    private void DrawFormattedDateAndAge(Vector2 pos, string rawDigits, bool isGuardian)
    {
        if (string.IsNullOrEmpty(rawDigits))
        {
            Text.Draw(isGuardian ? "Ex.: 20081988" : "Ex.: 15042019", pos, 15f, Theme.TextSoft);
            return;
        }

        var formatted = AgeVerification.FormatBrazilianDateDigits(rawDigits);
        if (AgeVerification.TryParseBrazilianDate(rawDigits, out var dob))
        {
            var today = DateOnly.FromDateTime(DateTime.Today);
            var age = AgeVerification.CalculateAge(dob, today);
            var ok = isGuardian ? age >= AgeVerification.MinGuardianAge && age <= AgeVerification.MaxHumanAge
                                : age >= AgeVerification.MinChildAge && age <= AgeVerification.MaxChildAge;
            var col = ok ? Theme.GreenDark : Theme.Red;
            Text.Draw($"{formatted} ({age} anos)", pos, 16f, col, bold: true);
        }
        else
        {
            Text.Draw(formatted, pos, 16f, Theme.PrimaryDark, bold: true);
        }
    }

    private void DrawAvatarPicker(float startX, float startY, int cols, float cellW, float cellH)
    {
        var comfort = Services.QualityManager.ActiveProfile.VisualComfortModeActive;
        for (var i = 0; i < ArtKeys.Avatars.Count; i++)
        {
            var col = i % cols;
            var row = i / cols;
            var rect = new Rectangle(startX + (col * cellW), startY + (row * cellH), cellW - 10f, cellH - 10f);
            var selected = i == _avatarIndex;
            var keyActivated = KeyboardFocusNav.RegisterRect(rect, enabled: true, out var keyFocused);
            var clicked = keyActivated || Input.ClickedIn(rect);
            if (keyFocused && !comfort)
                rect.Y -= 3f; // o cartão focalizado sobe um pouco
            if (IsIllustrated)
            {
                _kit.Panel("ui_frame_card_inset_cream", rect, Color.White);
            }
            else if (Raylib.IsWindowReady())
            {
                Shapes.DrawCard(
                    rect,
                    selected ? Theme.Yellow.Lighten(0.72f) : Theme.Background,
                    selected ? Theme.Primary : Theme.Gray.Lighten(0.2f),
                    0.2f,
                    selected ? 3.5f : 2f,
                    shadow: selected);
            }

            var iconSz = MathF.Min(rect.Width, rect.Height) * 0.68f;
            var iconCenter = new Vector2(rect.X + (rect.Width * 0.5f), rect.Y + (rect.Height * 0.43f));
            if (!_avatars.DrawAvatar(ArtKeys.Avatars[i], iconCenter, iconSz, selected: selected))
            {
                if (Raylib.IsWindowReady())
                    IconLibrary.Draw(ArtKeys.Avatars[i], iconCenter, iconSz * 0.92f, comfort ? 0f : Time);
            }

            var label = AvatarAtlasKit.DisplayNameFor(ArtKeys.Avatars[i], HasIllustratedAvatars);
            if (Raylib.IsWindowReady())
                Text.DrawCentered(label, new Vector2(rect.X + (rect.Width * 0.5f), rect.Y + rect.Height - 15f), 14f, ToonPalette.ReadText, bold: selected);

            if (clicked)
            {
                _avatarIndex = i;
                Services.Sfx.Play(SfxId.Pop);
            }
        }
    }

    private void DrawFooterActionBar(bool isChildFlow)
    {
        if (!string.IsNullOrEmpty(_errorMessage) && Raylib.IsWindowReady())
        {
            var errBanner = new Rectangle(46, 622, 780, 56);
            Shapes.DrawCard(errBanner, Theme.Red.Lighten(0.86f), Theme.Red, 0.25f, 2.5f, shadow: false);
            Text.DrawInRect(_errorMessage, errBanner, 17f, Theme.Red.Darken(0.2f), bold: true);
        }

        var btnRect = new Rectangle(854, 620, 380, 62);
        var clicked = IsIllustrated
            ? _kit.Button(btnRect, "ui_btn_rope_green_wide_idle", "Ir para a Triagem Inteligente >", 20f, ToonPalette.ReadText)
            : Widgets.Button(btnRect, "Ir para a Triagem Inteligente >", Theme.Green, Color.White, fontSize: 22f);
        if (clicked)
            SubmitProfile(isChildFlow);
    }

    private void SubmitProfile(bool isChildFlow)
    {
        var name = _childName.Trim();
        if (name.Length < 2)
        {
            _errorMessage = "Digite o primeiro nome da criança (pelo menos 2 letras).";
            Services.Sfx.Play(SfxId.TryAgain);
            return;
        }

        DateOnly? childBirthDate = null;
        GuardianAuthorization? guardian = null;

        if (isChildFlow)
        {
            var validation = Services.App.Onboarding.ValidateGuardianAuthorization(
                _childDobDigits,
                _guardianDobDigits,
                _relationship,
                _guardianConsent);

            if (!validation.IsValid || validation.Authorization is null)
            {
                _errorMessage = validation.ErrorMessage ?? "Confira os dados da criança e do responsável.";
                Services.Sfx.Play(SfxId.TryAgain);
                Services.Speech.Speak(_errorMessage, interrupt: true);
                return;
            }

            guardian = validation.Authorization;
            childBirthDate = guardian.ChildBirthDate;
        }
        else if (!string.IsNullOrWhiteSpace(_childDobDigits))
        {
            if (!AgeVerification.TryParseBrazilianDate(_childDobDigits, out var parsedDob))
            {
                _errorMessage = "Data de nascimento inválida. Use DDMMAAAA (ex.: 15042019).";
                Services.Sfx.Play(SfxId.TryAgain);
                return;
            }

            childBirthDate = parsedDob;
        }

        var role = _selectedRole ?? AccessRole.Responsavel;
        Services.App.Onboarding.AcceptLegalTerms(role);

        var profile = Services.App.Profiles.Create(name, ArtKeys.Avatars[_avatarIndex]);
        profile.CreatedByRole = role;
        profile.BirthDate = childBirthDate;
        profile.Guardian = guardian;
        Services.App.Profiles.Save(profile);
        Services.SelectProfile(profile);

        Services.Sfx.Play(SfxId.Sparkle);
        Services.Scenes.Go(new IntakeTriageScene(Services, profile, role));
    }

    // O campo focalizado por teclado vira o ativo: um toque no mouse não devolve a digitação a outro campo
    private void FollowFocus(FieldId field)
    {
        if (KeyboardFocusNav.FocusedIndex == KeyboardFocusNav.CurrentFrameControlCount - 1)
            _activeField = field;
    }

    // O Tab saiu do último campo: o próximo controle desenhado (atalhos de vínculo ou avatares) recebe o foco
    private void FocusAfterLastField()
    {
        if (!_leavingFields)
            return;
        _leavingFields = false;
        KeyboardFocusNav.FocusNextRegistered();
    }

    private void CycleActiveField(bool backwards)
    {
        if (_selectedRole == AccessRole.Crianca)
        {
            const int fields = 4;
            _activeField = (FieldId)(((int)_activeField + (backwards ? fields - 1 : 1)) % fields);
        }
        else
        {
            _activeField = _activeField == FieldId.ChildName ? FieldId.ChildDob : FieldId.ChildName;
        }
    }

    private void SpeakRolePrompt(AccessRole role)
    {
        var text = role switch
        {
            AccessRole.Crianca => "Que legal! Coloque seu nome e data de nascimento, e peça para um responsável adulto autorizar colocando a data de nascimento dele e o grau de parentesco.",
            AccessRole.Professor => "Bem-vindo, educador! Cadastre o nome do estudante para começar a triagem inteligente.",
            _ => "Bem-vindo! Cadastre o nome e o avatar da criança para personalizarmos a trilha de leitura.",
        };
        Services.Speech.Speak(text, interrupt: true);
    }
}
