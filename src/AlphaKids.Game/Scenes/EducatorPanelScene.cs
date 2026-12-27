using System.Diagnostics;
using System.Numerics;
using AlphaKids.AI;
using AlphaKids.Application.Abstractions;
using AlphaKids.Application.Services;
using AlphaKids.Domain.Common;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Simulation;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
using AlphaKids.Game.UI;
using AlphaKids.Infrastructure.Diagnostics;
using AlphaKids.Infrastructure.Persistence;
using AlphaKids.Infrastructure.Updates;
using Raylib_cs;

namespace AlphaKids.Game.Scenes;

/// <summary>
/// Educator &amp; family pedagogical dashboard ("Painel do Educador").
/// Displays reading level (Ferreiro &amp; Teberosky), dyslexia error-pattern alerts,
/// pedagogical recommendations, per-world skill mastery (BKT), HTML report export,
/// and the option to re-run initial placement.
/// </summary>
public sealed partial class EducatorPanelScene(
    GameServices services,
    ChildProfile? explicitProfile = null,
    bool returnToProfiles = false,
    bool startOnSystemTab = false,
    bool illustratedArt = true,
    bool startOnSkillsTab = false,
    IEducatorReportService? reports = null) : Scene(services)
{
    private enum Tab
    {
        Resumo,
        Habilidades,
        SistemaIa,
    }

    private static readonly string InstalledVersionLine = "Versão instalada: Alpha Kids " + AppVersionInfo.DisplayLabel;

    private readonly ChildProfile? _explicitProfile = explicitProfile;
    private readonly bool _returnToProfiles = returnToProfiles;
    private readonly bool _startOnSystemTab = startOnSystemTab;
    private readonly bool _startOnSkillsTab = startOnSkillsTab;

    // Relatório de outra origem (telas de desenvolvimento e testes); sem ele vale o serviço do jogo
    private readonly IEducatorReportService? _reports = reports;
    private IEducatorReportService Reports => _reports ?? Services.App.Reports;

    // Casca ilustrada (atlas local ui_universal): sem ele, o mesmo conteúdo é desenhado em vetor
    private readonly bool _illustratedArt = illustratedArt;
    private readonly IllustratedUiKit _kit = new(services.ToonAtlases, RequiredArt);

    /// <summary>Verdadeiro quando a tela está com a casca ilustrada do atlas local.</summary>
    internal bool IsIllustrated => _illustratedArt && _kit.IsAvailable;

    internal int ActiveTabIndex => (int)_activeTab;
    internal int WorldFilter => _worldFilter;
    internal float SkillScroll => _skillScrollY;
    internal bool IsConfirmingRetake => _confirmRetakePlacement;
    internal bool HasExportBanner => _exportedPath is not null || _exportStatusNote is not null;
    internal string? SystemNotice => _systemNotice;

    private ChildProfile? _profile;
    private EducatorReport? _report;
    private Tab _activeTab = Tab.Resumo;
    private int _worldFilter; // 0 = Todos, 1..5 = WorldId
    private float _skillScrollY;
    private float _errorScrollY;
    private string? _exportedPath;
    private string? _exportStatusNote;
    private bool _confirmRetakePlacement;
    private ModelValidationResult? _gemma270Status;
    private ModelValidationResult? _gemma1BStatus;
    private GoldenFrameReport? _goldenReport;
    private bool _goldenVerified;
    private bool _checkingUpdateNow;
    private string? _systemNotice;
    private CrashLogSummary? _crashLogSummary;

    // Textos montados quando os dados mudam: refazê-los no desenho criava lixo e relia o Registro a cada quadro
    private static readonly string[] WorldFilterLabels = ["Todos", "1. Praia", "2. Floresta", "3. Arraial", "4. Rio", "5. Folclore"];
    private static readonly string[] DefaultRecommendations = ["Manter sessões curtas (8–12 minutos) com reforço positivo."];
    private ReportView? _view;
    private VoiceTexts? _voiceTexts;
    private StorageTexts? _storageTexts;
    private string? _goldenLine;
    private readonly CachedText<string> _exportedLabel = new(static path =>
        "Relatório salvo em: " + (path.Length > 62 ? string.Concat("...", path.AsSpan(path.Length - 59)) : path));
    private readonly CachedText<(UpdateCheckResult Result, string AppVersion)> _updateLine = new(static k => k.Result.Status switch
    {
        UpdateCheckStatus.UpdateAvailable => $"Nova versão v{k.Result.LatestVersion} disponível para download do instalador!",
        UpdateCheckStatus.UpToDate => $"Você já está na versão mais recente (v{k.Result.LatestVersion ?? k.AppVersion}).",
        UpdateCheckStatus.OfflineOrUnavailable => "Sem conexão à internet no momento — operando 100% offline.",
        _ => "Checagem sob demanda (envia zero dados pessoais; HTTPS fixado).",
    });

    private readonly record struct ErrorCardText(string Occurrences, string? Examples, string Suggestion);

    private readonly record struct SkillRow(SkillReport Skill, string IdLine, string PercentLabel, string Attempts, string Accuracy);

    private sealed record VoiceTexts(string Engine, string Status, bool Active);

    private sealed record StorageTexts(string DataLine, string TempLine, string InstallLine, string LogStatus, string LogsLine, int CrashCount);

    private sealed class ReportView
    {
        public ReportView(EducatorReport report, int worldFilter)
        {
            Source = report;
            WorldFilter = worldFilter;
            Title = $"Painel do Educador — {report.ChildName}";
            Subtitle = $"Relatório pedagógico • {report.GeneratedAt:dd/MM/yyyy HH:mm}";
            PlacementNote = report.PlacementLevel is { } placement ? $"Iniciou no nível {(int)placement}" : "Ainda não concluída";
            Sessions = report.SessionsCompleted == 1 ? "1 sessão" : $"{report.SessionsCompleted} sessões";
            PlayTime = $"Tempo total: {Math.Max(1, (int)Math.Round(report.TotalPlayTime.TotalMinutes))} min";
            AccuracyPercent = (int)Math.Round(report.RecentAccuracy * 100.0);
            Accuracy = $"{AccuracyPercent}%";
            var cognitive = string.IsNullOrWhiteSpace(report.CognitiveStateLabel) ? "Fluxo Ideal" : report.CognitiveStateLabel;
            AiHeading = $"Síntese Inteligente (Offline)  •  {cognitive}  •  Elo/IRT {report.ChildTheta:+0.00;-0.00;0.00}";
            ErrorCards =
            [
                .. report.ErrorPatterns.Select(p => new ErrorCardText(
                    p.Occurrences == 1 ? "1 ocorrência" : $"{p.Occurrences} ocorrências",
                    p.Examples.Count > 0 ? "Exemplos: " + string.Join(" • ", p.Examples.Take(4)) : null,
                    $"Sugestão: {p.Recommendation}")),
            ];
            SessionLines =
            [
                .. report.RecentSessions.TakeLast(3).Reverse().Select(s =>
                    $"• {s.EndedAt:dd/MM} — {WorldCatalog.Get(Math.Clamp(s.WorldId, 1, 5)).Name}: " +
                    $"{(int)Math.Round(s.Accuracy * 100.0)}% ({s.Stars} estr.)"),
            ];
            var filtered = report.Skills.Where(s => worldFilter == 0 || s.WorldId == worldFilter).ToList();
            MasteredLine = $"Dominadas: {filtered.Count(s => s.Mastered)} de {filtered.Count}";
            Skills =
            [
                .. filtered.Select(s => new SkillRow(
                    s,
                    $"{s.SkillId}  •  Mundo {s.WorldId}",
                    $"{(int)Math.Round(s.PKnown * 100.0)}%",
                    $"{s.Attempts}",
                    s.Attempts > 0 ? $"{(int)Math.Round(s.Accuracy * 100.0)}%" : "—")),
            ];
        }

        public EducatorReport Source { get; }
        public int WorldFilter { get; }
        public string Title { get; }
        public string Subtitle { get; }
        public string PlacementNote { get; }
        public string Sessions { get; }
        public string PlayTime { get; }
        public int AccuracyPercent { get; }
        public string Accuracy { get; }
        public string AiHeading { get; }
        public ErrorCardText[] ErrorCards { get; }
        public string[] SessionLines { get; }
        public string MasteredLine { get; }
        public SkillRow[] Skills { get; }
    }

    private ReportView View(EducatorReport report) =>
        _view is { } view && ReferenceEquals(view.Source, report) && view.WorldFilter == _worldFilter
            ? view
            : _view = new ReportView(report, _worldFilter);

    public override SubtitleDockMode SubtitleDock => SubtitleDockMode.BottomLeft;

    public override SubtitleSafeBand? SubtitleSafeArea =>
        new(24f, 678f, 476f, 38f, GrowUpward: false, MaxLines: 1);

    public override void Enter()
    {
        _profile = _explicitProfile ?? Services.CurrentProfile;
        if (_profile is null)
        {
            Services.Scenes.Go(new ProfileSelectScene(Services));
            return;
        }

        Services.Speech.Stop();
        _report = Reports.Build(_profile);
        _activeTab = _startOnSystemTab ? Tab.SistemaIa : _startOnSkillsTab ? Tab.Habilidades : Tab.Resumo;
        _worldFilter = 0;
        _skillScrollY = 0f;
        _errorScrollY = 0f;
        _exportedPath = null;
        _exportStatusNote = null;
        _confirmRetakePlacement = false;
        _systemNotice = null;
        _view = null;
        _goldenLine = null;
        RefreshLocalPackageStatus();
        PrepareArt();
    }

    public override void Exit()
    {
        Services.Speech.Stop();
    }

    protected override void OnUpdate(float dt)
    {
        PrepareArt();
        if (_confirmRetakePlacement)
        {
            if (Input.KeyPressed(KeyboardKey.Escape) || Input.ClickedIn(RetakeCancelRect))
            {
                Services.Sfx.Play(SfxId.Click);
                _confirmRetakePlacement = false;
                return;
            }

            if (Input.ClickedIn(RetakeConfirmRect) && _profile is not null)
            {
                Services.Sfx.Play(SfxId.Click);
                Services.SelectProfile(_profile);
                Services.Scenes.Go(new PlacementScene(Services));
                return;
            }

            Input.ConsumeClick();
            return;
        }

        if (MathF.Abs(Input.Wheel) > 0.01f)
        {
            if (_activeTab == Tab.Habilidades)
                _skillScrollY = MathF.Max(0f, _skillScrollY - (Input.Wheel * 52f));
            else if (Input.Mouse.X < 650f && Input.Mouse.Y > 230f)
                _errorScrollY = MathF.Max(0f, _errorScrollY - (Input.Wheel * 44f));
        }
    }

    protected override void OnDraw()
    {
        if (_profile is null || _report is null) return;

        DrawBackdrop();

        DrawTopBar(_report);

        var contentTop = 96f;
        if (!string.IsNullOrEmpty(_exportedPath) || !string.IsNullOrEmpty(_exportStatusNote))
        {
            DrawExportBanner();
            contentTop = 160f;
        }

        if (_activeTab == Tab.Resumo)
            DrawSummaryTab(_report, contentTop);
        else if (_activeTab == Tab.Habilidades)
            DrawSkillsTab(_report, contentTop);
        else
            DrawSystemAndPackagesTab(contentTop);

        if (_confirmRetakePlacement)
            DrawRetakeConfirmModal();

        // Subtle legal-terms viewer button + discreet Léxikognos footer
        if (!_confirmRetakePlacement
            && Command("Termos Legais", new Rectangle(1096, 684, 160, 28), Theme.Panel, Theme.PrimaryDark, 13f, new Rectangle(1092, 681, 168, 34), ParchmentButton))
        {
            Services.Sfx.Play(SfxId.Click);
            Services.Scenes.Go(new LegalTermsScene(
                Services,
                readOnlyMode: true,
                returnSceneFactory: () => new EducatorPanelScene(Services, _profile, _returnToProfiles, illustratedArt: _illustratedArt, reports: _reports)));
        }

        DrawFooter();
    }

    private void DrawTopBar(EducatorReport report)
    {
        var enabled = !_confirmRetakePlacement;
        if (IsIllustrated)
        {
            _kit.Panel("ui_frame_topbar_parchment", new Rectangle(0f, 0f, VirtualScreen.Width, 84f), Color.White);
            _kit.Panel("ui_frame_tabbar_wood", new Rectangle(456f, 14f, 430f, 55f), Color.White);
        }
        else if (Raylib.IsWindowReady())
        {
            Raylib.DrawRectangle(0, 0, VirtualScreen.Width, 84, Theme.Panel);
            Raylib.DrawLineEx(new Vector2(0, 84), new Vector2(VirtualScreen.Width, 84), 2f, Theme.Gray.WithAlpha(0.55f));
        }

        var backCenter = new Vector2(48, 42);
        bool back;
        if (IsIllustrated)
        {
            _kit.Image("ui_btn_round_rope_back_idle", new Rectangle(backCenter.X - 31f, backCenter.Y - 31f, 62f, 62f), enabled ? Color.White : ArtDisabled);
            back = enabled && Input.ClickedInCircle(backCenter, 31f);
        }
        else
        {
            back = Raylib.IsWindowReady()
                ? Widgets.CircleButton(backCenter, 28, Theme.Background, static (p, sz) => Shapes.DrawBackArrow(p, sz, Theme.Text), enabled: enabled)
                : enabled && Input.ClickedInCircle(backCenter, 28);
        }

        if (back)
        {
            Services.Sfx.Play(SfxId.Click);
            if (_returnToProfiles)
                Services.Scenes.Go(new ProfileSelectScene(Services));
            else
                Services.Scenes.Go(new WorldMapScene(Services));
            return;
        }

        var view = View(report);
        if (IsIllustrated)
        {
            SayFit(view.Title, 90f, 17f, 360f, 26f, HeadingNavy, bold: true);
            Say(view.Subtitle, 90f, 52f, 15f, ToonPalette.ReadText);
        }
        else
        {
            SayFit(view.Title, 92, 16, 364f, 26f, Theme.PrimaryDark, bold: true); // nome longo não passa sob as abas
            Say(view.Subtitle, 92, 50, 15f, Theme.TextSoft);
        }

        // Tabs: Resumo | Habilidades | Sistema & IA
        if (TabButton(new Rectangle(466, 17, 114, 50), "Resumo", Tab.Resumo))
        {
            Services.Sfx.Play(SfxId.Click);
            _activeTab = Tab.Resumo;
        }

        if (TabButton(new Rectangle(588, 17, 138, 50), "Habilidades", Tab.Habilidades))
        {
            Services.Sfx.Play(SfxId.Click);
            _activeTab = Tab.Habilidades;
        }

        if (TabButton(new Rectangle(734, 17, 146, 50), "Sistema & IA", Tab.SistemaIa))
        {
            Services.Sfx.Play(SfxId.Click);
            _activeTab = Tab.SistemaIa;
            RefreshLocalPackageStatus();
        }

        // Export HTML Report button
        if (Command("Exportar HTML", new Rectangle(894, 17, 180, 50), Theme.Green, Color.White, 17f, new Rectangle(892, 13, 184, 58), "ui_btn_rope_green_idle", "ui_icon_download", enabled))
        {
            Services.Sfx.Play(SfxId.Sparkle);
            try
            {
                _exportedPath = Reports.Export(_profile!);
                _exportStatusNote = null;
            }
            catch (Exception ex)
            {
                _exportedPath = null;
                _exportStatusNote = $"Não foi possível exportar: {ex.Message}";
            }
        }

        // Retake initial placement button
        if (Command("Refazer Avaliação", new Rectangle(1084, 17, 178, 50), Theme.Orange, Color.White, 16.5f, new Rectangle(1081, 13, 184, 58), "ui_btn_rope_orange_idle", enabled: enabled))
        {
            Services.Sfx.Play(SfxId.Click);
            _confirmRetakePlacement = true;
        }
    }

    private void DrawExportBanner()
    {
        var enabled = !_confirmRetakePlacement;
        var banner = new Rectangle(24, 92, VirtualScreen.Width - 48, 56);
        var hasPath = !string.IsNullOrEmpty(_exportedPath);
        var bannerCol = hasPath ? Theme.Green : Theme.Orange;
        Box(banner, hasPath ? "ui_frame_card_inset_green" : "ui_frame_card_inset_cream", bannerCol.WithAlpha(0.15f), bannerCol, 0.25f, 2f);

        var label = string.IsNullOrEmpty(_exportStatusNote)
            ? _exportedLabel.For(_exportedPath ?? "")
            : _exportStatusNote;
        SayFit(label, banner.X + 18, banner.Y + 18, banner.Width - 320f, 17f, IsIllustrated ? ToonPalette.ReadText : Theme.Text, bold: true);

        if (hasPath)
        {
            var open = new Rectangle(banner.X + banner.Width - 284, banner.Y + 8, 214, 40);
            if (Command("Abrir no Navegador", open, Theme.Primary, Color.White, 16f, open, "ui_btn_flat_blue_idle", enabled: enabled))
                TryOpenInBrowser(_exportedPath!);
        }

        var close = new Rectangle(banner.X + banner.Width - 58, banner.Y + 8, 44, 40);
        if (Command("X", close, Theme.Panel, Theme.Text, 18f, close, ParchmentButton, enabled: enabled))
        {
            Services.Sfx.Play(SfxId.Click);
            _exportedPath = null;
            _exportStatusNote = null;
        }
    }

    private void DrawSummaryTab(EducatorReport report, float topY)
    {
        // Row of 4 KPI cards
        const float kpiH = 104f;
        const float gap = 18f;
        const float marginX = 24f;
        var kpiW = (VirtualScreen.Width - (marginX * 2f) - (gap * 3f)) / 4f;

        DrawKpiCard(
            new Rectangle(marginX, topY, kpiW, kpiH),
            "Nível Atual",
            report.Level.DisplayName(),
            report.Level.ChildTitle(),
            Theme.Primary,
            "ui_frame_stat_card_blue",
            InkBlue,
            "ui_icon_blocks_stack");

        var view = View(report);
        DrawKpiCard(
            new Rectangle(marginX + (kpiW + gap), topY, kpiW, kpiH),
            "Avaliação Inicial",
            report.PlacementLevel?.DisplayName() ?? "Pendente",
            view.PlacementNote,
            Theme.Purple,
            "ui_frame_stat_card_purple",
            InkPurple,
            "ui_icon_scroll_quill");

        DrawKpiCard(
            new Rectangle(marginX + ((kpiW + gap) * 2f), topY, kpiW, kpiH),
            "Sessões e Tempo",
            view.Sessions,
            view.PlayTime,
            Theme.Sea,
            "ui_frame_stat_card_teal",
            InkTeal,
            "ui_icon_clock_hourglass");

        // Abaixo da meta o cartão muda para o laranja nas duas cascas
        var onTarget = view.AccuracyPercent >= 65;
        DrawKpiCard(
            new Rectangle(marginX + ((kpiW + gap) * 3f), topY, kpiW, kpiH),
            "Precisão Recente",
            view.Accuracy,
            "Meta pedagógica (ZDP): 70–85%",
            onTarget ? Theme.Green : Theme.Orange,
            onTarget ? "ui_frame_stat_card_green" : "ui_frame_card_rope_orange",
            onTarget ? InkGreen : HeadingRust,
            "ui_icon_target_star");

        // Split bottom area: Left = Error Patterns, Right = Recommendations + Recent Sessions
        var bodyY = topY + kpiH + 18f;
        // Os painéis param em y = 674 em ambas as cascas, mantendo o rodapé e a faixa segura de legenda livres
        var bodyH = 674f - bodyY;

        DrawErrorPatternsColumn(report, new Rectangle(marginX, bodyY, 616f, bodyH));
        DrawRecommendationsColumn(report, new Rectangle(marginX + 636f, bodyY, VirtualScreen.Width - (marginX * 2f) - 636f, bodyH));
    }

    private void DrawKpiCard(
        Rectangle rect, string caption, string value, string sub, Color accent, string artId, Color artInk, string iconId)
    {
        if (IsIllustrated)
        {
            _kit.Panel(artId, new Rectangle(rect.X - 4f, rect.Y - 3f, rect.Width + 8f, rect.Height + 8f), Color.White);
            var icon = _kit.Size(iconId);
            _kit.Image(iconId, new Rectangle(rect.X + rect.Width - icon.X - 16f, rect.Y + 13f, icon.X, icon.Y), Color.White);
            Say(caption, rect.X + 22f, rect.Y + 17f, 15f, ToonPalette.ReadText, bold: true);
            SayFit(value, rect.X + 22f, rect.Y + 42f, rect.Width - 68f, 24f, artInk, bold: true);
            SayFit(sub, rect.X + 22f, rect.Y + 74f, rect.Width - 40f, 14f, ToonPalette.ReadText);
            return;
        }

        Card(rect, Theme.Panel, accent.WithAlpha(0.55f), 0.16f, 2.5f, shadow: true);
        Rounded(new Rectangle(rect.X, rect.Y + 12, 7f, rect.Height - 24), 0.5f, 4, accent);
        Say(caption, rect.X + 20f, rect.Y + 12f, 15f, Theme.TextSoft, bold: true);
        Say(value, rect.X + 20f, rect.Y + 38f, 24f, accent.Darken(0.18f), bold: true);
        Say(sub, rect.X + 20f, rect.Y + 72f, 14f, Theme.TextSoft);
    }

    private void DrawErrorPatternsColumn(EducatorReport report, Rectangle box)
    {
        var art = IsIllustrated;
        var ink = art ? ToonPalette.ReadText : Theme.Text;
        MainPanel(box, Theme.Orange.WithAlpha(0.45f), 0.08f, 2.5f);
        if (art)
            SayFit("Padrões de Erro Detectados (Indicadores de Dislexia)", box.X + 26f, box.Y + 19f, box.Width - 52f, 20f, HeadingTeal, bold: true);
        else
            Say("Padrões de Erro Detectados (Indicadores de Dislexia)", box.X + 20f, box.Y + 16f, 20f, Theme.PrimaryDark, bold: true);

        var contentRect = new Rectangle(box.X + 16f, box.Y + 52f, box.Width - 32f, box.Height - 66f);

        if (report.ErrorPatterns.Count == 0)
        {
            if (art)
            {
                var done = new Rectangle(contentRect.X + 2f, contentRect.Y + 6f, contentRect.Width - 4f, 166f);
                _kit.Panel("ui_frame_card_success_leaves", done, Color.White);
                Icon("ui_icon_check_badge_green", done.X + 52f, done.Y + 83f, 59f);
                Say("Nenhum padrão crítico detectado", done.X + 92f, done.Y + 28f, 22f, InkGreen, bold: true);
                Paragraph(
                    "Não foram observadas trocas recorrentes de espelhamento (b/d/p/q), surdas/sonoras ou dígrafos nas últimas respostas.",
                    done.X + 92f, done.Y + 62f, done.Width - 122f, 17f, ToonPalette.ReadText, 1.3f);
                return;
            }

            var okCard = new Rectangle(contentRect.X + 4f, contentRect.Y + 12f, contentRect.Width - 8f, 136f);
            Card(okCard, Theme.Green.WithAlpha(0.14f), Theme.Green, 0.16f, 2.5f);

            var checkCenter = new Vector2(okCard.X + 44f, okCard.Y + 68f);
            Disc(checkCenter, 24f, Theme.Green);
            if (Raylib.IsWindowReady())
                Shapes.DrawCheck(checkCenter, 26f, Color.White);

            Say("Nenhum padrão crítico detectado", okCard.X + 86f, okCard.Y + 24f, 22f, Theme.GreenDark, bold: true);
            Paragraph(
                "Não foram observadas trocas recorrentes de espelhamento (b/d/p/q), surdas/sonoras ou dígrafos nas últimas respostas.",
                okCard.X + 86f, okCard.Y + 58f, okCard.Width - 104f, 17f, Theme.Text, 1.3f);
            return;
        }

        // Scrollable list of flagged error pattern cards
        var itemH = art ? 160f : 148f;
        const float itemGap = 12f;
        var totalH = (report.ErrorPatterns.Count * (itemH + itemGap));
        var maxScroll = MathF.Max(0f, totalH - contentRect.Height);
        _errorScrollY = Math.Clamp(_errorScrollY, 0f, maxScroll);

        // Ilustrado, o texto fica por dentro das cordas do cartão
        var inset = art ? 28f : 16f;
        var drop = art ? 4f : 0f;

        var cards = View(report).ErrorCards;
        BeginClip(contentRect);
        for (var i = 0; i < report.ErrorPatterns.Count; i++)
        {
            var p = report.ErrorPatterns[i];
            var card = cards[i];
            var y = contentRect.Y + (i * (itemH + itemGap)) - _errorScrollY;
            var itemRect = new Rectangle(contentRect.X + 2f, y, contentRect.Width - 8f, itemH);

            Box(itemRect, "ui_frame_card_rope_orange", Theme.Orange.WithAlpha(0.11f), Theme.Orange, 0.12f, 2f);
            Say(p.Pattern, itemRect.X + inset, itemRect.Y + 12f + drop, 21f, art ? HeadingRust : Theme.Red.Darken(0.1f), bold: true);

            var countBadge = new Rectangle(itemRect.X + itemRect.Width - 146f - (art ? 12f : 0f), itemRect.Y + 10f + drop, 132f, 28f);
            if (art)
            {
                _kit.Panel("ui_pill_reward_orange", countBadge, Color.White, countBadge.Height / 29f);
                SayIn(card.Occurrences, new Rectangle(countBadge.X, countBadge.Y + 1.5f, countBadge.Width, countBadge.Height), 14f, LabelShadow, bold: true);
                SayIn(card.Occurrences, countBadge, 14f, Color.White, bold: true);
            }
            else
            {
                Card(countBadge, Theme.Red.WithAlpha(0.16f), Theme.Red, 0.5f, 1.5f);
                SayIn(card.Occurrences, countBadge, 14f, Theme.Red.Darken(0.15f), bold: true);
            }

            Paragraph(p.Description, itemRect.X + inset, itemRect.Y + 42f + drop, itemRect.Width - (inset * 2f), 15f, ink, 1.2f);
            if (card.Examples is { } examples)
            {
                Say(examples, itemRect.X + inset, itemRect.Y + 84f + drop, 14f, art ? ToonPalette.ReadText : Theme.TextSoft, bold: true);
            }

            Paragraph(card.Suggestion, itemRect.X + inset, itemRect.Y + 106f + drop, itemRect.Width - (inset * 2f), 14f, art ? InkBlue : Theme.PrimaryDark, 1.2f);
        }

        EndClip();
    }

    private void DrawRecommendationsColumn(EducatorReport report, Rectangle box)
    {
        var art = IsIllustrated;
        var ink = art ? ToonPalette.ReadText : Theme.Text;
        var soft = art ? ToonPalette.ReadText : Theme.TextSoft;
        var headingX = box.X + (art ? 26f : 20f);
        MainPanel(box, Theme.Primary.WithAlpha(0.42f), 0.08f, 2.5f);
        Say("Recomendações Pedagógicas", headingX, box.Y + (art ? 19f : 16f), 20f, art ? HeadingRust : Theme.PrimaryDark, bold: true);

        // Stage 5: Intelligent Offline Synthesis Banner at top of Recommendations column
        var y = box.Y + 52f;
        if (!string.IsNullOrWhiteSpace(report.GenerativeNarrative))
        {
            var aiCard = new Rectangle(box.X + 18f, y, box.Width - 36f, 134f);
            Box(aiCard, "ui_frame_card_inset_blue", Theme.Primary.WithAlpha(0.09f), Theme.Primary.WithAlpha(0.55f), 0.14f, 2f);

            SayFit(View(report).AiHeading, aiCard.X + 14f, aiCard.Y + 10f, aiCard.Width - 28f, 14.5f, art ? InkBlue : Theme.PrimaryDark, bold: true);
            Paragraph(report.GenerativeNarrative, aiCard.X + 14f, aiCard.Y + 34f, aiCard.Width - 72f, 13.8f, ink, 1.22f);

            var mutedAi = !Services.Speech.Enabled;
            if (Speaker(new Vector2(aiCard.X + aiCard.Width - 28f, aiCard.Y + 62f), mutedAi))
            {
                Services.Sfx.Play(SfxId.Click);
                if (mutedAi) Services.ToggleNarration();
                Services.Speech.Speak(report.GenerativeNarrative, interrupt: true);
            }

            var engineLine = !string.IsNullOrWhiteSpace(report.AiEngineSummary)
                ? report.AiEngineSummary
                : "Offline • Camada 1 Determinística ativa (INT8 + IAUS + HTN)";
            SayFit(engineLine, aiCard.X + 14f, aiCard.Y + aiCard.Height - 22f, aiCard.Width - 28f, 12.2f, soft);
            y += 144f;
        }

        var recs = report.Recommendations.Count > 0
            ? report.Recommendations
            : DefaultRecommendations;

        var maxRecs = Math.Min(recs.Count, !string.IsNullOrWhiteSpace(report.GenerativeNarrative) ? 2 : 4);
        for (var r = 0; r < maxRecs; r++)
        {
            var rec = recs[r];
            var row = new Rectangle(box.X + 18f, y, box.Width - 36f, 58f);
            Box(row, "ui_frame_card_inset_cream", Theme.Background, Theme.Primary.WithAlpha(0.3f), 0.18f, 1.5f);
            Disc(new Vector2(row.X + 18f, row.Y + 29f), 6f, art ? InkBlue : Theme.Primary);
            // Texto longo (triagem, autorização) não pode vazar da linha
            BeginClip(row);
            Paragraph(rec, row.X + 34f, row.Y + 10f, row.Width - 46f, 15f, ink, 1.20f);
            EndClip();
            y += 66f;
        }

        // Compact Recent Sessions footer section if space remains
        var remY = MathF.Max(y + 8f, box.Y + box.Height - 156f);
        if (remY < box.Y + box.Height - 54f)
        {
            Say("Sessões Recentes", headingX, remY, 18f, art ? HeadingTeal : Theme.PrimaryDark, bold: true);
            var sy = remY + 28f;
            if (report.RecentSessions.Count == 0)
            {
                Say("Nenhuma sessão concluída ainda.", headingX, sy, 15f, soft);
            }
            else
            {
                var lines = View(report).SessionLines;
                for (var l = 0; l < lines.Length; l++)
                {
                    if (sy > box.Y + box.Height - 30f) break;
                    Say(lines[l], headingX, sy, 15f, ink);
                    sy += 24f;
                }
            }
        }
    }

    private void DrawSkillsTab(EducatorReport report, float topY)
    {
        var art = IsIllustrated;
        var ink = art ? ToonPalette.ReadText : Theme.Text;
        var soft = art ? ToonPalette.ReadText : Theme.TextSoft;
        var enabled = !_confirmRetakePlacement;

        // World filter pills
        const float fxStart = 24f;
        const float fw = 154f;
        const float fGap = 10f;
        for (var i = 0; i < WorldFilterLabels.Length; i++)
        {
            var active = _worldFilter == i;
            var rect = new Rectangle(fxStart + (i * (fw + fGap)), topY, fw, 42f);
            var clicked = art
                ? _kit.Button(
                    new Rectangle(rect.X, rect.Y - 3f, rect.Width, 49f),
                    active ? "ui_btn_chip_teal_active" : "ui_btn_chip_wood_idle",
                    WorldFilterLabels[i],
                    16f,
                    active ? Color.White : ToonPalette.ReadText,
                    shadow: active) && enabled
                : Command(WorldFilterLabels[i], rect, active ? Theme.Primary : Theme.Panel, active ? Color.White : Theme.Text, 16f, rect, ParchmentButton, enabled: enabled);
            if (clicked)
            {
                Services.Sfx.Play(SfxId.Click);
                _worldFilter = i;
                _skillScrollY = 0f;
            }
        }

        var view = View(report);
        var filtered = view.Skills;
        if (art)
        {
            var mastered = new Rectangle(1008f, topY - 2f, 248f, 46f);
            _kit.Panel("ui_frame_card_inset_green", mastered, Color.White);
            IllustratedUiKit.Centered(view.MasteredLine, mastered, 18f, InkGreen, bold: true);
        }
        else
        {
            Say(view.MasteredLine, 1026f, topY + 10f, 18f, Theme.GreenDark, bold: true);
        }

        // Main scrollable skill container (preserva o retângulo de toque da barra de rolagem em ambas as cascas)
        var listH = art ? 676f - (topY + 54f) : VirtualScreen.Height - (topY + 76f);
        var listBox = new Rectangle(24, topY + 54f, VirtualScreen.Width - 48f, listH);
        MainPanel(listBox, Theme.Primary.WithAlpha(0.35f), 0.05f, 2f);

        // Column headers
        var headY = listBox.Y + (art ? 17f : 14f);
        var headInk = art ? HeadingTeal : Theme.TextSoft;
        Say("Habilidade", listBox.X + 22f, headY, 16f, headInk, bold: true);
        Say("Domínio (BKT)", listBox.X + 496f, headY, 16f, headInk, bold: true);
        Say("Tentativas", listBox.X + 826f, headY, 16f, headInk, bold: true);
        Say("Precisão", listBox.X + 948f, headY, 16f, headInk, bold: true);
        Say("Status", listBox.X + 1072f, headY, 16f, headInk, bold: true);

        Line(
            new Vector2(listBox.X + 14f, listBox.Y + 42f),
            new Vector2(listBox.X + listBox.Width - 14f, listBox.Y + 42f),
            1.5f,
            Theme.Gray.WithAlpha(0.5f));

        var viewport = new Rectangle(listBox.X + 12f, listBox.Y + 48f, listBox.Width - 68f, listBox.Height - (art ? 62f : 58f));
        const float rowH = 54f;
        const float rowGap = 8f;
        var contentH = filtered.Length * (rowH + rowGap);
        var maxScroll = MathF.Max(0f, contentH - viewport.Height);
        _skillScrollY = Math.Clamp(_skillScrollY, 0f, maxScroll);

        BeginClip(viewport);
        if (filtered.Length == 0)
        {
            SayIn("Nenhuma habilidade encontrada neste filtro.", new Rectangle(440f, viewport.Y + 60f, 400f, 40f), 20f, soft);
        }
        else
        {
            for (var i = 0; i < filtered.Length; i++)
            {
                var texts = filtered[i];
                var skill = texts.Skill;
                var y = viewport.Y + (i * (rowH + rowGap)) - _skillScrollY;
                if (y + rowH < viewport.Y - 10f || y > viewport.Y + viewport.Height + 10f)
                    continue;

                var row = new Rectangle(viewport.X + 4f, y, viewport.Width - 8f, rowH);
                var bg = i % 2 == 0 ? Theme.Background : Theme.Panel;
                Box(row, "ui_frame_card_inset_cream", bg, Theme.Gray.WithAlpha(0.35f), 0.18f, 1f);

                // Skill Name & Id
                Say(skill.Name, row.X + 14f, row.Y + 8f, 18f, ink, bold: true);
                Say(texts.IdLine, row.X + 14f, row.Y + 32f, 13f, soft);

                // PKnown progress bar
                var barCol = skill.Mastered ? Theme.Green : skill.Attempts > 0 ? Theme.Primary : Theme.Gray;
                if (art)
                    barCol = barCol.Lighten(0.5f); // o percentual escuro precisa ler por cima do preenchimento
                if (Raylib.IsWindowReady())
                {
                    Widgets.ProgressBar(
                        new Rectangle(listBox.X + 494f, row.Y + 13f, 296f, 28f),
                        (float)skill.PKnown,
                        barCol,
                        texts.PercentLabel);
                }

                // Attempts & Accuracy
                Say(texts.Attempts, listBox.X + 852f, row.Y + 16f, 18f, ink, bold: true);
                Say(texts.Accuracy, listBox.X + 958f, row.Y + 16f, 18f, ink, bold: true);

                // Mastered badge
                var badgeRect = new Rectangle(listBox.X + 1054f, row.Y + 11f, 114f, 32f);
                if (art)
                {
                    DrawStatusBadge(badgeRect, skill);
                }
                else if (skill.Mastered)
                {
                    Card(badgeRect, Theme.Green.WithAlpha(0.20f), Theme.Green, 0.5f, 1.5f);
                    SayIn("Dominada", badgeRect, 15f, Theme.GreenDark, bold: true);
                }
                else if (skill.Attempts > 0)
                {
                    Card(badgeRect, Theme.Yellow.WithAlpha(0.24f), Theme.Orange, 0.5f, 1.5f);
                    SayIn("Em prática", badgeRect, 14f, Theme.Text, bold: true);
                }
                else
                {
                    Card(badgeRect, Theme.Gray.WithAlpha(0.20f), Theme.Gray, 0.5f, 1f);
                    SayIn("A iniciar", badgeRect, 14f, Theme.TextSoft);
                }
            }
        }

        EndClip();

        // Scroll buttons on right edge (great for touch screens & accessibility)
        if (maxScroll > 1f)
        {
            var sbX = listBox.X + listBox.Width - 46f;
            if (ScrollButton(new Rectangle(sbX, viewport.Y, 36f, 44f), up: true, _skillScrollY > 1f && enabled))
                _skillScrollY = MathF.Max(0f, _skillScrollY - 180f);

            if (ScrollButton(new Rectangle(sbX, viewport.Y + viewport.Height - 44f, 36f, 44f), up: false, _skillScrollY < maxScroll - 1f && enabled))
                _skillScrollY = MathF.Min(maxScroll, _skillScrollY + 180f);

            // Visual scrollbar thumb
            var trackTop = viewport.Y + 52f;
            var trackH = MathF.Max(40f, viewport.Height - 104f);
            Rounded(new Rectangle(sbX + 12f, trackTop, 12f, trackH), 0.5f, 6, Theme.Gray.WithAlpha(0.3f));
            var thumbH = MathF.Max(28f, trackH * (viewport.Height / MathF.Max(viewport.Height, contentH)));
            var thumbY = trackTop + ((trackH - thumbH) * (_skillScrollY / maxScroll));
            Rounded(new Rectangle(sbX + 12f, thumbY, 12f, thumbH), 0.5f, 6, art ? HeadingTeal : Theme.Primary);
        }
    }

    // Selo de situação sobre a arte: o rótulo diz o estado, a cor do cartão só reforça
    private void DrawStatusBadge(Rectangle rect, SkillReport skill)
    {
        var (artId, label, color) = skill.Mastered
            ? ("ui_frame_card_inset_green", "Dominada", InkGreen)
            : skill.Attempts > 0
                ? (ParchmentButton, "Em prática", ToonPalette.ReadText)
                : ("ui_frame_card_inset_cream", "A iniciar", ToonPalette.ReadText);
        _kit.Panel(artId, rect, Color.White, skill.Attempts > 0 && !skill.Mastered ? rect.Height / 34f : 0.7f);
        SayIn(label, rect, 14f, color, bold: skill.Mastered || skill.Attempts > 0);
    }

    private void DrawSystemAndPackagesTab(float topY)
    {
        if (_profile is null) return;

        var art = IsIllustrated;
        var ink = art ? ToonPalette.ReadText : Theme.Text;
        var soft = art ? ToonPalette.ReadText : Theme.TextSoft;
        var enabled = !_confirmRetakePlacement;

        const float marginX = 24f;
        const float colGap = 20f;
        var colW = (VirtualScreen.Width - (marginX * 2f) - colGap) * 0.5f;
        var colH = VirtualScreen.Height - topY - 46f;

        // Left Column: Local Package Manager (SHA-256 Verified Offline Gemma 3 & ONNX Voice Packs)
        var leftBox = new Rectangle(marginX, topY, colW, colH);
        var leftX = leftBox.X + (art ? 24f : 20f);
        MainPanel(leftBox, Theme.Primary.WithAlpha(0.45f), 0.06f, 2.5f);
        Say("Gerenciador de Pacotes Locais (SHA-256 • Offline)", leftX, leftBox.Y + (art ? 18f : 16f), 19f, art ? HeadingTeal : Theme.PrimaryDark, bold: true);
        Say("O Alpha Kids funciona 100% offline sem downloads obrigatórios.", leftX, leftBox.Y + 43f, 14f, soft);

        var aiEnabled = _profile.Settings.LocalGenerativeAiEnabled;
        if (Command(
            aiEnabled ? "Gemma 3 Local: ATIVADO" : "Gemma 3 Local: DESATIVADO",
            new Rectangle(leftBox.X + 20f, leftBox.Y + 72f, 290f, 44f),
            aiEnabled ? Theme.Green : Theme.Gray,
            Color.White,
            15.5f,
            new Rectangle(leftBox.X + 18f, leftBox.Y + 68f, 294f, 52f),
            aiEnabled ? "ui_btn_rope_green_idle" : ParchmentButton,
            aiEnabled ? "ui_icon_check_light" : null,
            enabled))
        {
            Services.Sfx.Play(SfxId.Click);
            _profile.Settings.LocalGenerativeAiEnabled = !aiEnabled;
            Services.ApplySettings(_profile.Settings);
            Services.SaveProfile();
            RefreshLocalPackageStatus();
            _report = Reports.Build(_profile);
        }

        if (Command("Reverificar", new Rectangle(leftBox.X + 322f, leftBox.Y + 72f, 134f, 44f), Theme.Primary, Color.White, 15f,
                new Rectangle(leftBox.X + 320f, leftBox.Y + 69f, 138f, 50f), "ui_btn_framed_blue_idle", "ui_icon_refresh", enabled))
        {
            Services.Sfx.Play(SfxId.Sparkle);
            RefreshLocalPackageStatus();
            _systemNotice = "Verificação criptográfica SHA-256 concluída.";
        }

        if (Command("Abrir Pasta", new Rectangle(leftBox.X + 466f, leftBox.Y + 72f, 120f, 44f), Theme.Orange, Color.White, 15f,
                new Rectangle(leftBox.X + 462f, leftBox.Y + 69f, 128f, 50f), "ui_btn_framed_orange_idle", "ui_icon_folder", enabled))
        {
            TryOpenModelsFolder();
        }

        var hw = Services.ActiveHardwareProfile;
        var cardY = leftBox.Y + 132f;
        var ok270 = _gemma270Status?.IsValid == true;
        DrawPackageCard(
            new Rectangle(leftBox.X + 20f, cardY, leftBox.Width - 40f, 118f),
            "Google Gemma 3 270M-it (Q4_K_M • Padrão 8 GB RAM)",
            "Arquivo esperado: gemma-3-270m-it-q4_k_m.gguf (~175 MB • CPU)",
            ok270
                ? "Verificado SHA-256 • Pronto para síntese offline (auto-descarga 90 s)"
                : "Opcional ausente — Camada 1 Determinística (INT8 + IAUS + HTN) ativa!",
            ok270 ? Theme.Green : Theme.Primary,
            ok270 ? "ui_frame_card_rope_green" : "ui_frame_card_rope_blue",
            ok270 ? InkGreen : InkBlue,
            "ui_icon_chip_blue");

        cardY += 130f;
        var ok1B = _gemma1BStatus?.IsValid == true;
        DrawPackageCard(
            new Rectangle(leftBox.X + 20f, cardY, leftBox.Width - 40f, 118f),
            "Google Gemma 3 1B-it (Q4_K_M • Exige >= 12 GB RAM)",
            "Arquivo esperado: gemma-3-1b-it-q4_k_m.gguf (~780 MB)",
            !hw.AllowLocalLlm1B
                ? "Bloqueado automaticamente neste PC (< 12 GB RAM) para proteger 60 FPS"
                : (ok1B
                    ? "Verificado SHA-256 • Liberado neste hardware"
                    : "Permitido neste hardware • Pacote opcional não instalado"),
            !hw.AllowLocalLlm1B ? Theme.Orange : (ok1B ? Theme.Green : Theme.Purple),
            !hw.AllowLocalLlm1B ? "ui_frame_card_rope_orange" : (ok1B ? "ui_frame_card_rope_green" : "ui_frame_stat_card_purple"),
            !hw.AllowLocalLlm1B ? HeadingRust : (ok1B ? InkGreen : InkPurple),
            !hw.AllowLocalLlm1B ? "ui_icon_warning" : "ui_icon_chip_blue");

        cardY += 130f;
        var voiceTexts = _voiceTexts ??= BuildVoiceTexts();
        DrawPackageCard(
            new Rectangle(leftBox.X + 20f, cardY, leftBox.Width - 40f, 112f),
            "Voz Neural Offline (Piper ONNX) & Banco Fônico (.akvox)",
            voiceTexts.Engine,
            voiceTexts.Status,
            voiceTexts.Active ? Theme.Green : Theme.Sea,
            voiceTexts.Active ? "ui_frame_card_rope_green" : "ui_frame_stat_card_teal",
            voiceTexts.Active ? InkGreen : InkTeal,
            "ui_icon_speaker_green");

        // Right Column: Updates + Hidden User Data & Registry + Golden Frame Determinism Check
        var rightBox = new Rectangle(marginX + colW + colGap, topY, colW, colH);
        var rightX = rightBox.X + (art ? 24f : 20f);
        MainPanel(rightBox, Theme.Sea.WithAlpha(0.50f), 0.06f, 2.5f);
        SayFit("Atualizações, Armazenamento & Auditoria Determinística", rightX, rightBox.Y + (art ? 18f : 16f), rightBox.Width - 40f, 19f, art ? HeadingRust : Theme.PrimaryDark, bold: true);

        // Block 1: Privacy-Safe Online Update Check
        var updBox = new Rectangle(rightBox.X + 20f, rightBox.Y + 48f, rightBox.Width - 40f, 134f);
        var upd = Services.UpdateChecker.LatestResult;
        var hasUpdate = upd.Status == UpdateCheckStatus.UpdateAvailable;
        var updCol = hasUpdate ? Theme.Green : Theme.Primary;
        Box(updBox, hasUpdate ? "ui_frame_card_inset_green" : "ui_frame_card_inset_cream", updCol.WithAlpha(0.08f), updCol.WithAlpha(0.45f), 0.14f, 2f);
        Say(InstalledVersionLine, updBox.X + 16f, updBox.Y + 10f, 17f, ink, bold: true);

        var updLine = _checkingUpdateNow
            ? "Consultando GitHub Releases (somente leitura, sem envio de dados)..."
            : _updateLine.For((upd, Services.AppVersion));
        Paragraph(updLine, updBox.X + 16f, updBox.Y + 36f, updBox.Width - 32f, 14f, ink, 1.2f);

        if (Command("Verificar Atualização", new Rectangle(updBox.X + 16f, updBox.Y + 86f, 196f, 38f), Theme.Primary, Color.White, 15f,
                new Rectangle(updBox.X + 14f, updBox.Y + 83f, 204f, 43f), "ui_btn_flat_blue_idle", "ui_icon_refresh", !_checkingUpdateNow && enabled))
        {
            Services.Sfx.Play(SfxId.Click);
            TriggerManualUpdateCheck();
        }

        if (hasUpdate
            && Command("Baixar Novo Instalador", new Rectangle(updBox.X + 224f, updBox.Y + 86f, 210f, 38f), Theme.Green, Color.White, 15f,
                new Rectangle(updBox.X + 222f, updBox.Y + 83f, 214f, 43f), "ui_btn_wood_green_idle", enabled: enabled))
        {
            Services.Sfx.Play(SfxId.Sparkle);
            TryOpenVerifiedUrl(upd.DownloadPageUrl);
        }

        // Block 2: Hidden User Data Folder, Windows Registry & Zero-PII Crash Flight Logs
        var storage = _storageTexts ??= BuildStorageTexts();
        var storeBox = new Rectangle(rightBox.X + 20f, rightBox.Y + 192f, rightBox.Width - 40f, 174f);
        Box(storeBox, "ui_frame_card_inset_cream", Theme.Background, Theme.Gray.WithAlpha(0.55f), 0.14f, 1.8f);
        var storeRoom = storeBox.Width - 32f;
        SayFit("Armazenamento Windows, Privacidade & Logs (LGPD)", storeBox.X + 16f, storeBox.Y + 10f, storeRoom, 16f, art ? HeadingTeal : Theme.PrimaryDark, bold: true);
        SayFit(storage.DataLine, storeBox.X + 16f, storeBox.Y + 36f, storeRoom, 13.5f, ink);
        SayFit(storage.TempLine, storeBox.X + 16f, storeBox.Y + 58f, storeRoom, 13.5f, ink);
        SayFit(storage.InstallLine, storeBox.X + 16f, storeBox.Y + 80f, storeRoom, 13f, soft);
        var logInk = art
            ? (storage.CrashCount == 0 ? InkGreen : HeadingRust)
            : (storage.CrashCount == 0 ? Theme.GreenDark : Theme.Orange.Darken(0.15f));
        SayFit(storage.LogStatus, storeBox.X + 16f, storeBox.Y + 104f, storeRoom, 13.5f, logInk, bold: true);
        SayFit(storage.LogsLine, storeBox.X + 16f, storeBox.Y + 132f, storeRoom - 130f, 13f, soft);

        if (Command("Abrir Logs", new Rectangle(storeBox.X + storeBox.Width - 134f, storeBox.Y + 124f, 118f, 36f), Theme.Sea, Color.White, 14f,
                new Rectangle(storeBox.X + storeBox.Width - 136f, storeBox.Y + 121f, 122f, 42f), "ui_btn_wood_blue_idle", enabled: enabled))
        {
            TryOpenLogsFolder();
        }

        // Block 3: Golden Frame Q16.16 Deterministic Replay Verification
        var goldenBox = new Rectangle(rightBox.X + 20f, rightBox.Y + 376f, rightBox.Width - 40f, 142f);
        Box(goldenBox, "ui_frame_card_inset_purple", Theme.Purple.WithAlpha(0.08f), Theme.Purple.WithAlpha(0.45f), 0.14f, 2f);
        SayFit("Replay Determinístico 'Golden Frame' (Q16.16 + INT8)", goldenBox.X + 16f, goldenBox.Y + 10f, goldenBox.Width - 32f, 16f, art ? InkPurple : Theme.PrimaryDark, bold: true);

        if (_goldenReport is { } gr)
        {
            var badge = _goldenVerified ? "100% DETERMINÍSTICO (2x IDÊNTICO)" : "DIVERGÊNCIA DETECTADA";
            var badgeInk = _goldenVerified ? (art ? InkGreen : Theme.GreenDark) : (art ? HeadingRust : Theme.Red);
            Say(badge, goldenBox.X + 16f, goldenBox.Y + 36f, 14f, badgeInk, bold: true);
            SayFit(_goldenLine ??= $"SHA-256: {gr.FinalChecksumHex[..28]}... ({gr.TotalFrames} quadros, {gr.ExercisesExecuted} jogos)", goldenBox.X + 16f, goldenBox.Y + 58f, goldenBox.Width - 32f, 13f, ink);
        }
        else
        {
            Paragraph(
                "Verifica reprodutibilidade exata bit a bit do motor Q16.16, SoA, INT8 e 16 tipos de exercícios.",
                goldenBox.X + 16f, goldenBox.Y + 36f, goldenBox.Width - 32f, 13.5f, ink, 1.18f);
        }

        if (Command("Executar Teste Golden Frame", new Rectangle(goldenBox.X + 16f, goldenBox.Y + 90f, 250f, 40f), Theme.Purple, Color.White, 15f,
                new Rectangle(goldenBox.X + 14f, goldenBox.Y + 88f, 254f, 44f), "ui_btn_flat_purple_idle", enabled: enabled))
        {
            Services.Sfx.Play(SfxId.Sparkle);
            var run1 = DeterministicReplayRunner.RunCanonical(seed: 42);
            var run2 = DeterministicReplayRunner.RunCanonical(seed: 42);
            _goldenReport = run1;
            _goldenLine = null;
            _goldenVerified = string.Equals(run1.FinalChecksumHex, run2.FinalChecksumHex, StringComparison.Ordinal);
            _systemNotice = _goldenVerified ? "Golden Frame verificado com sucesso (SHA-256 idêntico)!" : "Falha na verificação Golden Frame.";
        }

        if (Command("Guia de Estilo (Piloto P-03)", new Rectangle(goldenBox.X + 278f, goldenBox.Y + 90f, 266f, 40f), Theme.Sea, Color.White, 15f,
                new Rectangle(goldenBox.X + 276f, goldenBox.Y + 88f, 270f, 44f), "ui_btn_option_teal_active", enabled: enabled))
        {
            Services.Sfx.Play(SfxId.Click);
            Services.Scenes.Go(new StyleGuidePilotScene(Services, initialTab: 0));
        }

        if (!string.IsNullOrWhiteSpace(_systemNotice))
            Say(_systemNotice, rightX, rightBox.Y + rightBox.Height - (art ? 30f : 24f), 13.5f, art ? InkGreen : Theme.GreenDark, bold: true);
    }

    private void DrawPackageCard(
        Rectangle rect, string title, string sub, string status, Color accent, string artId, Color artInk, string iconId)
    {
        if (IsIllustrated)
        {
            _kit.Panel(artId, rect, Color.White);
            Icon(iconId, rect.X + rect.Width - 36f, rect.Y + 30f, 28f);
            SayFit(title, rect.X + 26f, rect.Y + 17f, rect.Width - 80f, 16f, ToonPalette.ReadText, bold: true);
            SayFit(sub, rect.X + 26f, rect.Y + 43f, rect.Width - 52f, 13.5f, ToonPalette.ReadText);
            Paragraph(status, rect.X + 26f, rect.Y + 68f, rect.Width - 46f, 13.5f, artInk, 1.2f);
            return;
        }

        Card(rect, Theme.Background, accent.WithAlpha(0.5f), 0.14f, 2f);
        Rounded(new Rectangle(rect.X, rect.Y + 12f, 6f, rect.Height - 24f), 0.5f, 4, accent);
        Say(title, rect.X + 18f, rect.Y + 12f, 16f, Theme.Text, bold: true);
        Say(sub, rect.X + 18f, rect.Y + 38f, 13.5f, Theme.TextSoft);
        Paragraph(status, rect.X + 18f, rect.Y + 64f, rect.Width - 30f, 14f, accent.Darken(0.22f), 1.2f);
    }

    private void RefreshLocalPackageStatus()
    {
        var modelsDir = UserDataPaths.GetModelsDirectory(Services.UserDataRoot);
        var hw = Services.ActiveHardwareProfile;
        _gemma270Status = GemmaModelManifest.ValidateModelFile(
            Path.Combine(modelsDir, GemmaModelManifest.Gemma3_270M.FileName),
            GemmaModelManifest.Gemma3_270M,
            hw);
        _gemma1BStatus = GemmaModelManifest.ValidateModelFile(
            Path.Combine(modelsDir, GemmaModelManifest.Gemma3_1B.FileName),
            GemmaModelManifest.Gemma3_1B,
            hw);
        _crashLogSummary = CrashFlightRecorder.Instance.GetSummary(UserDataPaths.GetLogsDirectory(Services.UserDataRoot));
        _voiceTexts = null;
        _storageTexts = null;
    }

    private VoiceTexts BuildVoiceTexts()
    {
        var voice = Services.Speech.VoiceName.Trim('(', ')', ' ');
        var diag = Services.Speech.GetDiagnostics();
        var status = diag.NeuralOnnxReady
            ? $"Piper ONNX ativo ({diag.NeuralOnnxModelLabel}) • Banco .akvox: {diag.ClosedBankClipCount} clipes"
            : diag.ClosedBankClipCount > 0
                ? $"Banco fechado .akvox ativo ({diag.ClosedBankClipCount} clipes) • {diag.DistinctVoiceCount} voz(es) real(is)"
                : $"Slot pronto em models\\voices (Piper ONNX + .akvox) • {diag.DistinctVoiceCount} voz(es) real(is) • -16 LUFS";
        return new VoiceTexts(
            $"Motor ativo: {diag.PrimaryEngine} • {voice}",
            status,
            diag.NeuralOnnxReady || diag.ClosedBankClipCount > 0);
    }

    private StorageTexts BuildStorageTexts()
    {
        var registry = Services.RegistryStore.ReadSnapshot();
        var logs = _crashLogSummary ?? CrashFlightRecorder.Instance.GetSummary(UserDataPaths.GetLogsDirectory(Services.UserDataRoot));
        var install = string.IsNullOrWhiteSpace(registry.InstalledDirectory)
            ? "Registro (HKCU): sem PII • Instalação: Arquivos de Programas"
            : $"Registro (HKCU): sem PII • {ShortenPath(registry.InstalledDirectory, 34)}";
        var status = logs.CrashCount == 0
            ? "Registro de falhas (sem PII): nenhuma falha registrada"
            : logs.CrashCount == 1
                ? $"Registro de falhas (sem PII): 1 falha ({logs.LatestFileName})"
                : $"Registro de falhas (sem PII): {logs.CrashCount} falhas (última: {logs.LatestFileName})";
        return new StorageTexts(
            $"Pasta oculta de perfis: {ShortenPath(registry.DataDirectory, 45)}",
            $"Temporários Windows: {ShortenPath(registry.TempDirectory, 47)}",
            install,
            status,
            $"Logs locais: {ShortenPath(logs.LogsDirectory, 40)}",
            logs.CrashCount);
    }

    private void TriggerManualUpdateCheck()
    {
        if (_checkingUpdateNow) return;
        _checkingUpdateNow = true;
        _systemNotice = null;
        _ = Task.Run(async () =>
        {
            try
            {
                await Services.UpdateChecker.CheckForUpdatesAsync(Services.AppVersion).ConfigureAwait(false);
            }
            finally
            {
                _checkingUpdateNow = false;
            }
        });
    }

    private void TryOpenModelsFolder()
    {
        Services.Sfx.Play(SfxId.Click);
        try
        {
            var modelsDir = UserDataPaths.GetModelsDirectory(Services.UserDataRoot);
            Directory.CreateDirectory(modelsDir);
            if (GemmaModelManifest.ContainsReparsePoint(modelsDir))
            {
                _systemNotice = "Pasta de modelos bloqueada por política anti-symlink.";
                return;
            }

            var psi = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
            psi.ArgumentList.Add(Path.GetFullPath(modelsDir));
            Process.Start(psi)?.Dispose();
        }
        catch
        {
            _systemNotice = "Não foi possível abrir o Explorer.";
        }
    }

    private void TryOpenLogsFolder()
    {
        Services.Sfx.Play(SfxId.Click);
        try
        {
            var logsDir = UserDataPaths.GetLogsDirectory(Services.UserDataRoot);
            if (CrashFlightRecorder.ContainsReparsePoint(logsDir))
            {
                _systemNotice = "Pasta de logs bloqueada por política anti-symlink.";
                return;
            }

            Directory.CreateDirectory(logsDir);
            _crashLogSummary = CrashFlightRecorder.Instance.GetSummary(logsDir);

            var psi = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
            psi.ArgumentList.Add(Path.GetFullPath(logsDir));
            Process.Start(psi)?.Dispose();
        }
        catch
        {
            _systemNotice = "Não foi possível abrir a pasta de logs.";
        }
    }

    private static void TryOpenVerifiedUrl(string? rawUrl)
    {
        try
        {
            var safeUrl = GitHubUpdateCheckService.ValidateSafeDownloadUrl(rawUrl);
            Process.Start(new ProcessStartInfo(safeUrl) { UseShellExecute = true })?.Dispose();
        }
        catch
        {
            // Ignore browser launch failures gracefully.
        }
    }

    private static string ShortenPath(string path, int maxLen) =>
        path.Length <= maxLen ? path : "..." + path[^(maxLen - 3)..];

    private static readonly Rectangle RetakeCancelRect = new(380, 412, 236, 64);
    private static readonly Rectangle RetakeConfirmRect = new(664, 412, 236, 64);

    private void DrawRetakeConfirmModal()
    {
        if (Raylib.IsWindowReady())
            Widgets.DimBackdrop(0.55f);

        var art = IsIllustrated;
        var card = new Rectangle(340, 200, 600, 300);
        if (art)
        {
            var frame = new Rectangle(card.X - 9f, card.Y - 5f, card.Width + 18f, card.Height + 10f);
            _kit.Panel("ui_frame_panel_parchment_rope", frame, Color.White);
            IllustratedUiKit.ReadingSurface(frame, 21f, 19f, 30f);
        }
        else
        {
            Card(card, Theme.Panel, Theme.Orange, 0.14f, 4f, shadow: true);
        }

        SayIn("Refazer Avaliação Inicial?", new Rectangle(card.X, 232f, card.Width, 48f), 32f, art ? HeadingNavy : Theme.PrimaryDark, bold: true);
        Paragraph(
            "A criança fará novamente a aventura diagnóstica de boas-vindas para recalibrar o nível de leitura. As figurinhas e estrelas já conquistadas serão mantidas!",
            card.X + 42f, 302f, card.Width - 84f, 20f, art ? ToonPalette.ReadText : Theme.Text, 1.32f, centerLines: true);

        // Clicks handled in OnUpdate so underlying widgets cannot intercept input
        Command("Cancelar", RetakeCancelRect, Theme.Gray.Lighten(0.32f), Theme.Text, 22f, RetakeCancelRect, ParchmentButton);
        Command("Iniciar Avaliação", RetakeConfirmRect, Theme.Orange, Color.White, 22f, RetakeConfirmRect, "ui_btn_rope_orange_idle");
    }

    private void TryOpenInBrowser(string path)
    {
        Services.Sfx.Play(SfxId.Click);
        try
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                _exportStatusNote = "Caminho de relatório inválido.";
                return;
            }

            // AppSec hardening (CWE-78 / CWE-22): only open verified local non-symlink .html files
            var fullPath = Path.GetFullPath(path);
            var info = new FileInfo(fullPath);
            if (!info.Exists
                || fullPath.StartsWith(@"\\", StringComparison.Ordinal)
                || (info.Attributes & FileAttributes.ReparsePoint) != 0
                || !fullPath.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
            {
                _exportStatusNote = "Por segurança, apenas relatórios HTML locais podem ser abertos.";
                return;
            }

            Process.Start(new ProcessStartInfo(fullPath) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex)
        {
            _exportStatusNote = $"Arquivo salvo, mas não foi possível abrir o navegador: {ex.Message}";
        }
    }
}
