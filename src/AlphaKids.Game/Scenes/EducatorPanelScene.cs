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
public sealed class EducatorPanelScene(
    GameServices services,
    ChildProfile? explicitProfile = null,
    bool returnToProfiles = false,
    bool startOnSystemTab = false) : Scene(services)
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

    public override SubtitleDockMode SubtitleDock => SubtitleDockMode.BottomLeft;

    public override void Enter()
    {
        _profile = _explicitProfile ?? Services.CurrentProfile;
        if (_profile is null)
        {
            Services.Scenes.Go(new ProfileSelectScene(Services));
            return;
        }

        Services.Speech.Stop();
        _report = Services.App.Reports.Build(_profile);
        _activeTab = _startOnSystemTab ? Tab.SistemaIa : Tab.Resumo;
        _worldFilter = 0;
        _skillScrollY = 0f;
        _errorScrollY = 0f;
        _exportedPath = null;
        _exportStatusNote = null;
        _confirmRetakePlacement = false;
        _systemNotice = null;
        RefreshLocalPackageStatus();
    }

    public override void Exit()
    {
        Services.Speech.Stop();
    }

    protected override void OnUpdate(float dt)
    {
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

        Raylib.DrawRectangle(0, 0, VirtualScreen.Width, VirtualScreen.Height, Theme.Background);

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
        if (!_confirmRetakePlacement && Widgets.Button(new Rectangle(1096, 684, 160, 28), "Termos Legais", Theme.Panel, Theme.PrimaryDark, fontSize: 13f))
        {
            Services.Sfx.Play(SfxId.Click);
            Services.Scenes.Go(new LegalTermsScene(Services, readOnlyMode: true, returnSceneFactory: () => new EducatorPanelScene(Services, _profile, _returnToProfiles)));
        }

        BrandFooter.Draw(lightText: false, rightAligned: false, y: 702f);
    }

    private void DrawTopBar(EducatorReport report)
    {
        Raylib.DrawRectangle(0, 0, VirtualScreen.Width, 84, Theme.Panel);
        Raylib.DrawLineEx(new Vector2(0, 84), new Vector2(VirtualScreen.Width, 84), 2f, Theme.Gray.WithAlpha(0.55f));

        if (Widgets.CircleButton(
            new Vector2(48, 42),
            28,
            Theme.Background,
            (p, sz) => Shapes.DrawBackArrow(p, sz, Theme.Text),
            enabled: !_confirmRetakePlacement))
        {
            Services.Sfx.Play(SfxId.Click);
            if (_returnToProfiles)
                Services.Scenes.Go(new ProfileSelectScene(Services));
            else
                Services.Scenes.Go(new WorldMapScene(Services));
            return;
        }

        Text.Draw($"Painel do Educador — {report.ChildName}", 92, 16, 26f, Theme.PrimaryDark, bold: true);
        Text.Draw($"Relatório pedagógico • {report.GeneratedAt:dd/MM/yyyy HH:mm}", 92, 50, 15f, Theme.TextSoft);

        // Tabs: Resumo | Habilidades | Sistema & IA
        var resumoCol = _activeTab == Tab.Resumo ? Theme.Primary : Theme.Background;
        var resumoText = _activeTab == Tab.Resumo ? Color.White : Theme.Text;
        if (Widgets.Button(new Rectangle(466, 17, 114, 50), "Resumo", resumoCol, resumoText, fontSize: 17.5f, enabled: !_confirmRetakePlacement))
        {
            Services.Sfx.Play(SfxId.Click);
            _activeTab = Tab.Resumo;
        }

        var habCol = _activeTab == Tab.Habilidades ? Theme.Primary : Theme.Background;
        var habText = _activeTab == Tab.Habilidades ? Color.White : Theme.Text;
        if (Widgets.Button(new Rectangle(588, 17, 138, 50), "Habilidades", habCol, habText, fontSize: 17.5f, enabled: !_confirmRetakePlacement))
        {
            Services.Sfx.Play(SfxId.Click);
            _activeTab = Tab.Habilidades;
        }

        var sysCol = _activeTab == Tab.SistemaIa ? Theme.Primary : Theme.Background;
        var sysText = _activeTab == Tab.SistemaIa ? Color.White : Theme.Text;
        if (Widgets.Button(new Rectangle(734, 17, 146, 50), "Sistema & IA", sysCol, sysText, fontSize: 17.5f, enabled: !_confirmRetakePlacement))
        {
            Services.Sfx.Play(SfxId.Click);
            _activeTab = Tab.SistemaIa;
            RefreshLocalPackageStatus();
        }

        // Export HTML Report button
        if (Widgets.Button(new Rectangle(894, 17, 180, 50), "Exportar HTML", Theme.Green, Color.White, fontSize: 17f, enabled: !_confirmRetakePlacement))
        {
            Services.Sfx.Play(SfxId.Sparkle);
            try
            {
                _exportedPath = Services.App.Reports.Export(_profile!);
                _exportStatusNote = null;
            }
            catch (Exception ex)
            {
                _exportedPath = null;
                _exportStatusNote = $"Não foi possível exportar: {ex.Message}";
            }
        }

        // Retake initial placement button
        if (Widgets.Button(new Rectangle(1084, 17, 178, 50), "Refazer Avaliação", Theme.Orange, Color.White, fontSize: 16.5f, enabled: !_confirmRetakePlacement))
        {
            Services.Sfx.Play(SfxId.Click);
            _confirmRetakePlacement = true;
        }
    }

    private void DrawExportBanner()
    {
        var banner = new Rectangle(24, 92, VirtualScreen.Width - 48, 56);
        var hasPath = !string.IsNullOrEmpty(_exportedPath);
        var bannerCol = hasPath ? Theme.Green : Theme.Orange;
        Shapes.DrawCard(banner, bannerCol.WithAlpha(0.15f), bannerCol, 0.25f, 2f, shadow: false);

        var displayPath = _exportedPath ?? "";
        if (displayPath.Length > 62)
            displayPath = string.Concat("...", displayPath.AsSpan(displayPath.Length - 59));

        var label = string.IsNullOrEmpty(_exportStatusNote)
            ? $"Relatório salvo em: {displayPath}"
            : _exportStatusNote;
        Text.Draw(label, banner.X + 18, banner.Y + 18, 17f, Theme.Text, bold: true);

        if (hasPath && Widgets.Button(new Rectangle(banner.X + banner.Width - 284, banner.Y + 8, 214, 40), "Abrir no Navegador", Theme.Primary, Color.White, fontSize: 16f, enabled: !_confirmRetakePlacement))
            TryOpenInBrowser(_exportedPath!);

        if (Widgets.Button(new Rectangle(banner.X + banner.Width - 58, banner.Y + 8, 44, 40), "X", Theme.Panel, Theme.Text, fontSize: 18f, enabled: !_confirmRetakePlacement))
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
            Theme.Primary);

        DrawKpiCard(
            new Rectangle(marginX + (kpiW + gap), topY, kpiW, kpiH),
            "Avaliação Inicial",
            report.PlacementLevel?.DisplayName() ?? "Pendente",
            report.PlacementLevel.HasValue ? $"Iniciou no nível {(int)report.PlacementLevel.Value}" : "Ainda não concluída",
            Theme.Purple);

        var mins = Math.Max(1, (int)Math.Round(report.TotalPlayTime.TotalMinutes));
        var sessText = report.SessionsCompleted == 1 ? "1 sessão" : $"{report.SessionsCompleted} sessões";
        DrawKpiCard(
            new Rectangle(marginX + ((kpiW + gap) * 2f), topY, kpiW, kpiH),
            "Sessões e Tempo",
            sessText,
            $"Tempo total: {mins} min",
            Theme.Sea);

        var accPct = (int)Math.Round(report.RecentAccuracy * 100.0);
        DrawKpiCard(
            new Rectangle(marginX + ((kpiW + gap) * 3f), topY, kpiW, kpiH),
            "Precisão Recente",
            $"{accPct}%",
            "Meta pedagógica (ZDP): 70–85%",
            accPct >= 65 ? Theme.Green : Theme.Orange);

        // Split bottom area: Left = Error Patterns, Right = Recommendations + Recent Sessions
        var bodyY = topY + kpiH + 18f;
        var bodyH = VirtualScreen.Height - bodyY - 32f;

        DrawErrorPatternsColumn(report, new Rectangle(marginX, bodyY, 616f, bodyH));
        DrawRecommendationsColumn(report, new Rectangle(marginX + 636f, bodyY, VirtualScreen.Width - (marginX * 2f) - 636f, bodyH));
    }

    private static void DrawKpiCard(Rectangle rect, string caption, string value, string sub, Color accent)
    {
        Shapes.DrawCard(rect, Theme.Panel, accent.WithAlpha(0.55f), 0.16f, 2.5f, shadow: true);
        Raylib.DrawRectangleRounded(new Rectangle(rect.X, rect.Y + 12, 7f, rect.Height - 24), 0.5f, 4, accent);
        Text.Draw(caption, rect.X + 20f, rect.Y + 12f, 15f, Theme.TextSoft, bold: true);
        Text.Draw(value, rect.X + 20f, rect.Y + 38f, 24f, accent.Darken(0.18f), bold: true);
        Text.Draw(sub, rect.X + 20f, rect.Y + 72f, 14f, Theme.TextSoft);
    }

    private void DrawErrorPatternsColumn(EducatorReport report, Rectangle box)
    {
        Shapes.DrawCard(box, Theme.Panel, Theme.Orange.WithAlpha(0.45f), 0.08f, 2.5f, shadow: true);
        Text.Draw("Padrões de Erro Detectados (Indicadores de Dislexia)", box.X + 20f, box.Y + 16f, 20f, Theme.PrimaryDark, bold: true);

        var contentRect = new Rectangle(box.X + 16f, box.Y + 52f, box.Width - 32f, box.Height - 66f);

        if (report.ErrorPatterns.Count == 0)
        {
            var okCard = new Rectangle(contentRect.X + 4f, contentRect.Y + 12f, contentRect.Width - 8f, 136f);
            Shapes.DrawCard(okCard, Theme.Green.WithAlpha(0.14f), Theme.Green, 0.16f, 2.5f, shadow: false);

            var checkCenter = new Vector2(okCard.X + 44f, okCard.Y + 68f);
            Raylib.DrawCircleV(checkCenter, 24f, Theme.Green);
            Shapes.DrawCheck(checkCenter, 26f, Color.White);

            Text.Draw("Nenhum padrão crítico detectado", okCard.X + 86f, okCard.Y + 24f, 22f, Theme.GreenDark, bold: true);
            Text.DrawWrapped(
                "Não foram observadas trocas recorrentes de espelhamento (b/d/p/q), surdas/sonoras ou dígrafos nas últimas respostas.",
                new Vector2(okCard.X + 86f, okCard.Y + 58f),
                okCard.Width - 104f,
                17f,
                Theme.Text,
                lineSpacing: 1.3f);
            return;
        }

        // Scrollable list of flagged error pattern cards
        const float itemH = 148f;
        const float itemGap = 12f;
        var totalH = (report.ErrorPatterns.Count * (itemH + itemGap));
        var maxScroll = MathF.Max(0f, totalH - contentRect.Height);
        _errorScrollY = Math.Clamp(_errorScrollY, 0f, maxScroll);

        VirtualScreen.BeginClip(contentRect);
        for (var i = 0; i < report.ErrorPatterns.Count; i++)
        {
            var p = report.ErrorPatterns[i];
            var y = contentRect.Y + (i * (itemH + itemGap)) - _errorScrollY;
            var itemRect = new Rectangle(contentRect.X + 2f, y, contentRect.Width - 8f, itemH);

            Shapes.DrawCard(itemRect, Theme.Orange.WithAlpha(0.11f), Theme.Orange, 0.12f, 2f, shadow: false);
            Text.Draw(p.Pattern, itemRect.X + 16f, itemRect.Y + 12f, 21f, Theme.Red.Darken(0.1f), bold: true);

            var countBadge = new Rectangle(itemRect.X + itemRect.Width - 146f, itemRect.Y + 10f, 132f, 28f);
            Shapes.DrawCard(countBadge, Theme.Red.WithAlpha(0.16f), Theme.Red, 0.5f, 1.5f, shadow: false);
            var occLabel = p.Occurrences == 1 ? "1 ocorrência" : $"{p.Occurrences} ocorrências";
            Text.DrawInRect(occLabel, countBadge, 14f, Theme.Red.Darken(0.15f), bold: true);

            Text.DrawWrapped(p.Description, new Vector2(itemRect.X + 16f, itemRect.Y + 42f), itemRect.Width - 32f, 15f, Theme.Text, lineSpacing: 1.2f);
            if (p.Examples.Count > 0)
            {
                var exText = "Exemplos: " + string.Join(" • ", p.Examples.Take(4));
                Text.Draw(exText, itemRect.X + 16f, itemRect.Y + 84f, 14f, Theme.TextSoft, bold: true);
            }

            Text.DrawWrapped($"Sugestão: {p.Recommendation}", new Vector2(itemRect.X + 16f, itemRect.Y + 106f), itemRect.Width - 32f, 14f, Theme.PrimaryDark, lineSpacing: 1.2f);
        }

        VirtualScreen.EndClip();
    }

    private void DrawRecommendationsColumn(EducatorReport report, Rectangle box)
    {
        Shapes.DrawCard(box, Theme.Panel, Theme.Primary.WithAlpha(0.42f), 0.08f, 2.5f, shadow: true);
        Text.Draw("Recomendações Pedagógicas", box.X + 20f, box.Y + 16f, 20f, Theme.PrimaryDark, bold: true);

        // Stage 5: Intelligent Offline Synthesis Banner at top of Recommendations column
        var y = box.Y + 52f;
        if (!string.IsNullOrWhiteSpace(report.GenerativeNarrative))
        {
            var aiCard = new Rectangle(box.X + 18f, y, box.Width - 36f, 134f);
            Shapes.DrawCard(aiCard, Theme.Primary.WithAlpha(0.09f), Theme.Primary.WithAlpha(0.55f), 0.14f, 2f, shadow: false);

            var cogTag = string.IsNullOrWhiteSpace(report.CognitiveStateLabel) ? "Fluxo Ideal" : report.CognitiveStateLabel;
            var thetaTag = $"Elo/IRT {report.ChildTheta:+0.00;-0.00;0.00}";
            Text.Draw($"Síntese Inteligente (Offline)  •  {cogTag}  •  {thetaTag}", aiCard.X + 14f, aiCard.Y + 10f, 14.5f, Theme.PrimaryDark, bold: true);
            Text.DrawWrapped(report.GenerativeNarrative, new Vector2(aiCard.X + 14f, aiCard.Y + 34f), aiCard.Width - 72f, 13.8f, Theme.Text, lineSpacing: 1.22f);

            var mutedAi = !Services.Speech.Enabled;
            if (Widgets.SpeakerButton(new Vector2(aiCard.X + aiCard.Width - 28f, aiCard.Y + 62f), 20f, Services.Speech.IsSpeaking, Time, Theme.Primary, muted: mutedAi))
            {
                Services.Sfx.Play(SfxId.Click);
                if (mutedAi) Services.ToggleNarration();
                Services.Speech.Speak(report.GenerativeNarrative, interrupt: true);
            }

            var engineLine = !string.IsNullOrWhiteSpace(report.AiEngineSummary)
                ? report.AiEngineSummary
                : "Offline • Camada 1 Determinística ativa (INT8 + IAUS + HTN)";
            Text.Draw(engineLine, aiCard.X + 14f, aiCard.Y + aiCard.Height - 20f, 12.2f, Theme.TextSoft);
            y += 144f;
        }

        var recs = report.Recommendations.Count > 0
            ? report.Recommendations
            : ["Manter sessões curtas (8–12 minutos) com reforço positivo."];

        var maxRecs = !string.IsNullOrWhiteSpace(report.GenerativeNarrative) ? 2 : 4;
        foreach (var rec in recs.Take(maxRecs))
        {
            var row = new Rectangle(box.X + 18f, y, box.Width - 36f, 58f);
            Shapes.DrawCard(row, Theme.Background, Theme.Primary.WithAlpha(0.3f), 0.18f, 1.5f, shadow: false);
            Raylib.DrawCircleV(new Vector2(row.X + 18f, row.Y + 29f), 6f, Theme.Primary);
            Text.DrawWrapped(rec, new Vector2(row.X + 34f, row.Y + 10f), row.Width - 46f, 15f, Theme.Text, lineSpacing: 1.20f);
            y += 66f;
        }

        // Compact Recent Sessions footer section if space remains
        var remY = MathF.Max(y + 8f, box.Y + box.Height - 156f);
        if (remY < box.Y + box.Height - 54f)
        {
            Text.Draw("Sessões Recentes", box.X + 20f, remY, 18f, Theme.PrimaryDark, bold: true);
            var sy = remY + 28f;
            if (report.RecentSessions.Count == 0)
            {
                Text.Draw("Nenhuma sessão concluída ainda.", box.X + 20f, sy, 15f, Theme.TextSoft);
            }
            else
            {
                foreach (var s in report.RecentSessions.TakeLast(3).Reverse())
                {
                    if (sy > box.Y + box.Height - 30f) break;
                    var worldName = WorldCatalog.Get(Math.Clamp(s.WorldId, 1, 5)).Name;
                    var pct = (int)Math.Round(s.Accuracy * 100.0);
                    Text.Draw(
                        $"• {s.EndedAt:dd/MM} — {worldName}: {pct}% ({s.Stars} estr.)",
                        box.X + 20f,
                        sy,
                        15f,
                        Theme.Text);
                    sy += 24f;
                }
            }
        }
    }

    private void DrawSkillsTab(EducatorReport report, float topY)
    {
        // World filter pills
        string[] filterLabels = ["Todos", "1. Praia", "2. Floresta", "3. Arraial", "4. Rio", "5. Folclore"];
        const float fxStart = 24f;
        const float fw = 154f;
        const float fGap = 10f;
        for (var i = 0; i < filterLabels.Length; i++)
        {
            var active = _worldFilter == i;
            var rect = new Rectangle(fxStart + (i * (fw + fGap)), topY, fw, 42f);
            if (Widgets.Button(
                rect,
                filterLabels[i],
                active ? Theme.Primary : Theme.Panel,
                active ? Color.White : Theme.Text,
                fontSize: 16f,
                enabled: !_confirmRetakePlacement))
            {
                Services.Sfx.Play(SfxId.Click);
                _worldFilter = i;
                _skillScrollY = 0f;
            }
        }

        var filtered = _worldFilter == 0
            ? report.Skills
            : report.Skills.Where(s => s.WorldId == _worldFilter).ToList();

        var masteredCount = filtered.Count(s => s.Mastered);
        Text.Draw(
            $"Dominadas: {masteredCount} de {filtered.Count}",
            1026f,
            topY + 10f,
            18f,
            Theme.GreenDark,
            bold: true);

        // Main scrollable skill container
        var listBox = new Rectangle(24, topY + 54f, VirtualScreen.Width - 48f, VirtualScreen.Height - (topY + 76f));
        Shapes.DrawCard(listBox, Theme.Panel, Theme.Primary.WithAlpha(0.35f), 0.05f, 2f, shadow: true);

        // Column headers
        Text.Draw("Habilidade", listBox.X + 22f, listBox.Y + 14f, 16f, Theme.TextSoft, bold: true);
        Text.Draw("Domínio (BKT)", listBox.X + 496f, listBox.Y + 14f, 16f, Theme.TextSoft, bold: true);
        Text.Draw("Tentativas", listBox.X + 826f, listBox.Y + 14f, 16f, Theme.TextSoft, bold: true);
        Text.Draw("Precisão", listBox.X + 948f, listBox.Y + 14f, 16f, Theme.TextSoft, bold: true);
        Text.Draw("Status", listBox.X + 1072f, listBox.Y + 14f, 16f, Theme.TextSoft, bold: true);

        Raylib.DrawLineEx(
            new Vector2(listBox.X + 14f, listBox.Y + 42f),
            new Vector2(listBox.X + listBox.Width - 14f, listBox.Y + 42f),
            1.5f,
            Theme.Gray.WithAlpha(0.5f));

        var viewport = new Rectangle(listBox.X + 12f, listBox.Y + 48f, listBox.Width - 68f, listBox.Height - 58f);
        const float rowH = 54f;
        const float rowGap = 8f;
        var contentH = filtered.Count * (rowH + rowGap);
        var maxScroll = MathF.Max(0f, contentH - viewport.Height);
        _skillScrollY = Math.Clamp(_skillScrollY, 0f, maxScroll);

        VirtualScreen.BeginClip(viewport);
        if (filtered.Count == 0)
        {
            Text.DrawCentered("Nenhuma habilidade encontrada neste filtro.", 640f, viewport.Y + 80f, 20f, Theme.TextSoft);
        }
        else
        {
            for (var i = 0; i < filtered.Count; i++)
            {
                var skill = filtered[i];
                var y = viewport.Y + (i * (rowH + rowGap)) - _skillScrollY;
                if (y + rowH < viewport.Y - 10f || y > viewport.Y + viewport.Height + 10f)
                    continue;

                var row = new Rectangle(viewport.X + 4f, y, viewport.Width - 8f, rowH);
                var bg = i % 2 == 0 ? Theme.Background : Theme.Panel;
                Shapes.DrawCard(row, bg, Theme.Gray.WithAlpha(0.35f), 0.18f, 1f, shadow: false);

                // Skill Name & Id
                Text.Draw(skill.Name, row.X + 14f, row.Y + 8f, 18f, Theme.Text, bold: true);
                Text.Draw($"{skill.SkillId}  •  Mundo {skill.WorldId}", row.X + 14f, row.Y + 32f, 13f, Theme.TextSoft);

                // PKnown progress bar
                var pPct = (int)Math.Round(skill.PKnown * 100.0);
                var barCol = skill.Mastered ? Theme.Green : skill.Attempts > 0 ? Theme.Primary : Theme.Gray;
                Widgets.ProgressBar(
                    new Rectangle(listBox.X + 494f, row.Y + 13f, 296f, 28f),
                    (float)skill.PKnown,
                    barCol,
                    $"{pPct}%");

                // Attempts & Accuracy
                Text.Draw($"{skill.Attempts}", listBox.X + 852f, row.Y + 16f, 18f, Theme.Text, bold: true);
                var accLabel = skill.Attempts > 0 ? $"{(int)Math.Round(skill.Accuracy * 100.0)}%" : "—";
                Text.Draw(accLabel, listBox.X + 958f, row.Y + 16f, 18f, Theme.Text, bold: true);

                // Mastered badge
                var badgeRect = new Rectangle(listBox.X + 1054f, row.Y + 11f, 114f, 32f);
                if (skill.Mastered)
                {
                    Shapes.DrawCard(badgeRect, Theme.Green.WithAlpha(0.20f), Theme.Green, 0.5f, 1.5f, shadow: false);
                    Text.DrawInRect("Dominada", badgeRect, 15f, Theme.GreenDark, bold: true);
                }
                else if (skill.Attempts > 0)
                {
                    Shapes.DrawCard(badgeRect, Theme.Yellow.WithAlpha(0.24f), Theme.Orange, 0.5f, 1.5f, shadow: false);
                    Text.DrawInRect("Em prática", badgeRect, 14f, Theme.Text, bold: true);
                }
                else
                {
                    Shapes.DrawCard(badgeRect, Theme.Gray.WithAlpha(0.20f), Theme.Gray, 0.5f, 1f, shadow: false);
                    Text.DrawInRect("A iniciar", badgeRect, 14f, Theme.TextSoft, bold: false);
                }
            }
        }

        VirtualScreen.EndClip();

        // Scroll buttons on right edge (great for touch screens & accessibility)
        if (maxScroll > 1f)
        {
            var sbX = listBox.X + listBox.Width - 46f;
            if (Widgets.Button(new Rectangle(sbX, viewport.Y, 36f, 44f), "^", Theme.Background, Theme.Text, fontSize: 18f, enabled: _skillScrollY > 1f && !_confirmRetakePlacement))
                _skillScrollY = MathF.Max(0f, _skillScrollY - 180f);

            if (Widgets.Button(new Rectangle(sbX, viewport.Y + viewport.Height - 44f, 36f, 44f), "v", Theme.Background, Theme.Text, fontSize: 18f, enabled: _skillScrollY < maxScroll - 1f && !_confirmRetakePlacement))
                _skillScrollY = MathF.Min(maxScroll, _skillScrollY + 180f);

            // Visual scrollbar thumb
            var trackTop = viewport.Y + 52f;
            var trackH = MathF.Max(40f, viewport.Height - 104f);
            Raylib.DrawRectangleRounded(new Rectangle(sbX + 12f, trackTop, 12f, trackH), 0.5f, 6, Theme.Gray.WithAlpha(0.3f));
            var thumbH = MathF.Max(28f, trackH * (viewport.Height / MathF.Max(viewport.Height, contentH)));
            var thumbY = trackTop + ((trackH - thumbH) * (_skillScrollY / maxScroll));
            Raylib.DrawRectangleRounded(new Rectangle(sbX + 12f, thumbY, 12f, thumbH), 0.5f, 6, Theme.Primary);
        }
    }

    private void DrawSystemAndPackagesTab(float topY)
    {
        if (_profile is null) return;

        const float marginX = 24f;
        const float colGap = 20f;
        var colW = (VirtualScreen.Width - (marginX * 2f) - colGap) * 0.5f;
        var colH = VirtualScreen.Height - topY - 46f;

        // Left Column: Local Package Manager (SHA-256 Verified Offline Gemma 3 & ONNX Voice Packs)
        var leftBox = new Rectangle(marginX, topY, colW, colH);
        Shapes.DrawCard(leftBox, Theme.Panel, Theme.Primary.WithAlpha(0.45f), 0.06f, 2.5f, shadow: true);
        Text.Draw("Gerenciador de Pacotes Locais (SHA-256 • Offline)", leftBox.X + 20f, leftBox.Y + 16f, 19f, Theme.PrimaryDark, bold: true);
        Text.Draw("O Alpha Kids funciona 100% offline sem downloads obrigatórios.", leftBox.X + 20f, leftBox.Y + 42f, 14f, Theme.TextSoft);

        var aiEnabled = _profile.Settings.LocalGenerativeAiEnabled;
        var toggleRect = new Rectangle(leftBox.X + 20f, leftBox.Y + 72f, 290f, 44f);
        if (Widgets.Button(
            toggleRect,
            aiEnabled ? "Gemma 3 Local: ATIVADO" : "Gemma 3 Local: DESATIVADO",
            aiEnabled ? Theme.Green : Theme.Gray,
            Color.White,
            fontSize: 15.5f,
            enabled: !_confirmRetakePlacement))
        {
            Services.Sfx.Play(SfxId.Click);
            _profile.Settings.LocalGenerativeAiEnabled = !aiEnabled;
            Services.ApplySettings(_profile.Settings);
            Services.SaveProfile();
            RefreshLocalPackageStatus();
            _report = Services.App.Reports.Build(_profile);
        }

        if (Widgets.Button(new Rectangle(leftBox.X + 322f, leftBox.Y + 72f, 134f, 44f), "Reverificar", Theme.Primary, Color.White, fontSize: 15f, enabled: !_confirmRetakePlacement))
        {
            Services.Sfx.Play(SfxId.Sparkle);
            RefreshLocalPackageStatus();
            _systemNotice = "Verificação criptográfica SHA-256 concluída.";
        }

        if (Widgets.Button(new Rectangle(leftBox.X + 466f, leftBox.Y + 72f, 120f, 44f), "Abrir Pasta", Theme.Orange, Color.White, fontSize: 15f, enabled: !_confirmRetakePlacement))
        {
            TryOpenModelsFolder();
        }

        var hw = Services.ActiveHardwareProfile;
        var cardY = leftBox.Y + 132f;
        DrawPackageCard(
            new Rectangle(leftBox.X + 20f, cardY, leftBox.Width - 40f, 118f),
            "Google Gemma 3 270M-it (Q4_K_M • Padrão 8 GB RAM)",
            "Arquivo esperado: gemma-3-270m-it-q4_k_m.gguf (~175 MB • CPU)",
            _gemma270Status?.IsValid == true
                ? "Verificado SHA-256 • Pronto para síntese offline (auto-descarga 90 s)"
                : "Opcional ausente — Camada 1 Determinística (INT8 + IAUS + HTN) ativa!",
            _gemma270Status?.IsValid == true ? Theme.Green : Theme.Primary);

        cardY += 130f;
        DrawPackageCard(
            new Rectangle(leftBox.X + 20f, cardY, leftBox.Width - 40f, 118f),
            "Google Gemma 3 1B-it (Q4_K_M • Exige >= 12 GB RAM)",
            "Arquivo esperado: gemma-3-1b-it-q4_k_m.gguf (~780 MB)",
            !hw.AllowLocalLlm1B
                ? "Bloqueado automaticamente neste PC (< 12 GB RAM) para proteger 60 FPS"
                : (_gemma1BStatus?.IsValid == true
                    ? "Verificado SHA-256 • Liberado neste hardware"
                    : "Permitido neste hardware • Pacote opcional não instalado"),
            !hw.AllowLocalLlm1B ? Theme.Orange : (_gemma1BStatus?.IsValid == true ? Theme.Green : Theme.Purple));

        cardY += 130f;
        var voiceClean = Services.Speech.VoiceName.Trim('(', ')', ' ');
        var speechDiag = Services.Speech.GetDiagnostics();
        var voiceStatusLine = speechDiag.NeuralOnnxReady
            ? $"Piper ONNX ativo ({speechDiag.NeuralOnnxModelLabel}) • Banco .akvox: {speechDiag.ClosedBankClipCount} clipes"
            : speechDiag.ClosedBankClipCount > 0
                ? $"Banco fechado .akvox ativo ({speechDiag.ClosedBankClipCount} clipes) • {speechDiag.DistinctVoiceCount} voz(es) real(is)"
                : $"Slot pronto em models\\voices (Piper ONNX + .akvox) • {speechDiag.DistinctVoiceCount} voz(es) real(is) • -16 LUFS";
        DrawPackageCard(
            new Rectangle(leftBox.X + 20f, cardY, leftBox.Width - 40f, 112f),
            "Voz Neural Offline (Piper ONNX) & Banco Fônico (.akvox)",
            $"Motor ativo: {speechDiag.PrimaryEngine} • {voiceClean}",
            voiceStatusLine,
            speechDiag.NeuralOnnxReady || speechDiag.ClosedBankClipCount > 0 ? Theme.Green : Theme.Sea);

        // Right Column: Updates + Hidden User Data & Registry + Golden Frame Determinism Check
        var rightBox = new Rectangle(marginX + colW + colGap, topY, colW, colH);
        Shapes.DrawCard(rightBox, Theme.Panel, Theme.Sea.WithAlpha(0.50f), 0.06f, 2.5f, shadow: true);
        Text.Draw("Atualizações, Armazenamento & Auditoria Determinística", rightBox.X + 20f, rightBox.Y + 16f, 19f, Theme.PrimaryDark, bold: true);

        // Block 1: Privacy-Safe Online Update Check
        var updBox = new Rectangle(rightBox.X + 20f, rightBox.Y + 48f, rightBox.Width - 40f, 134f);
        var upd = Services.UpdateChecker.LatestResult;
        var updCol = upd.Status == UpdateCheckStatus.UpdateAvailable ? Theme.Green : Theme.Primary;
        Shapes.DrawCard(updBox, updCol.WithAlpha(0.08f), updCol.WithAlpha(0.45f), 0.14f, 2f, shadow: false);
        Text.Draw(InstalledVersionLine, updBox.X + 16f, updBox.Y + 10f, 17f, Theme.Text, bold: true);

        var updLine = _checkingUpdateNow
            ? "Consultando GitHub Releases (somente leitura, sem envio de dados)..."
            : upd.Status switch
            {
                UpdateCheckStatus.UpdateAvailable => $"Nova versão v{upd.LatestVersion} disponível para download do instalador!",
                UpdateCheckStatus.UpToDate => $"Você já está na versão mais recente (v{upd.LatestVersion ?? Services.AppVersion}).",
                UpdateCheckStatus.OfflineOrUnavailable => "Sem conexão à internet no momento — operando 100% offline.",
                _ => "Checagem sob demanda (envia zero dados pessoais; HTTPS fixado).",
            };
        Text.DrawWrapped(updLine, new Vector2(updBox.X + 16f, updBox.Y + 36f), updBox.Width - 32f, 14f, Theme.Text, lineSpacing: 1.2f);

        if (Widgets.Button(new Rectangle(updBox.X + 16f, updBox.Y + 86f, 196f, 38f), "Verificar Atualização", Theme.Primary, Color.White, fontSize: 15f, enabled: !_checkingUpdateNow && !_confirmRetakePlacement))
        {
            Services.Sfx.Play(SfxId.Click);
            TriggerManualUpdateCheck();
        }

        if (upd.Status == UpdateCheckStatus.UpdateAvailable
            && Widgets.Button(new Rectangle(updBox.X + 224f, updBox.Y + 86f, 210f, 38f), "Baixar Novo Instalador", Theme.Green, Color.White, fontSize: 15f, enabled: !_confirmRetakePlacement))
        {
            Services.Sfx.Play(SfxId.Sparkle);
            TryOpenVerifiedUrl(upd.DownloadPageUrl);
        }

        // Block 2: Hidden User Data Folder, Windows Registry & Zero-PII Crash Flight Logs
        var regSnap = Services.RegistryStore.ReadSnapshot();
        var logSummary = _crashLogSummary ?? CrashFlightRecorder.Instance.GetSummary(UserDataPaths.GetLogsDirectory(Services.UserDataRoot));
        var storeBox = new Rectangle(rightBox.X + 20f, rightBox.Y + 192f, rightBox.Width - 40f, 174f);
        Shapes.DrawCard(storeBox, Theme.Background, Theme.Gray.WithAlpha(0.55f), 0.14f, 1.8f, shadow: false);
        Text.Draw("Armazenamento Windows, Privacidade & Logs (LGPD)", storeBox.X + 16f, storeBox.Y + 10f, 16f, Theme.PrimaryDark, bold: true);
        Text.Draw($"Pasta oculta de perfis: {ShortenPath(regSnap.DataDirectory, 45)}", storeBox.X + 16f, storeBox.Y + 36f, 13.5f, Theme.Text);
        Text.Draw($"Temporários Windows: {ShortenPath(regSnap.TempDirectory, 47)}", storeBox.X + 16f, storeBox.Y + 58f, 13.5f, Theme.Text);
        var instText = string.IsNullOrWhiteSpace(regSnap.InstalledDirectory)
            ? "Registro (HKCU): sem PII • Instalação: Arquivos de Programas"
            : $"Registro (HKCU): sem PII • {ShortenPath(regSnap.InstalledDirectory, 34)}";
        Text.Draw(instText, storeBox.X + 16f, storeBox.Y + 80f, 13f, Theme.TextSoft);

        var logStatusText = logSummary.CrashCount == 0
            ? "Registro de falhas (sem PII): nenhuma falha registrada"
            : logSummary.CrashCount == 1
                ? $"Registro de falhas (sem PII): 1 falha ({logSummary.LatestFileName})"
                : $"Registro de falhas (sem PII): {logSummary.CrashCount} falhas (última: {logSummary.LatestFileName})";
        Text.Draw(logStatusText, storeBox.X + 16f, storeBox.Y + 104f, 13.5f, logSummary.CrashCount == 0 ? Theme.GreenDark : Theme.Orange.Darken(0.15f), bold: true);
        Text.Draw($"Logs locais: {ShortenPath(logSummary.LogsDirectory, 40)}", storeBox.X + 16f, storeBox.Y + 132f, 13f, Theme.TextSoft);

        if (Widgets.Button(new Rectangle(storeBox.X + storeBox.Width - 134f, storeBox.Y + 124f, 118f, 36f), "Abrir Logs", Theme.Sea, Color.White, fontSize: 14f, enabled: !_confirmRetakePlacement))
        {
            TryOpenLogsFolder();
        }

        // Block 3: Golden Frame Q16.16 Deterministic Replay Verification
        var goldenBox = new Rectangle(rightBox.X + 20f, rightBox.Y + 376f, rightBox.Width - 40f, 142f);
        Shapes.DrawCard(goldenBox, Theme.Purple.WithAlpha(0.08f), Theme.Purple.WithAlpha(0.45f), 0.14f, 2f, shadow: false);
        Text.Draw("Replay Determinístico 'Golden Frame' (Q16.16 + INT8)", goldenBox.X + 16f, goldenBox.Y + 10f, 16f, Theme.PrimaryDark, bold: true);

        if (_goldenReport is { } gr)
        {
            var badge = _goldenVerified ? "100% DETERMINÍSTICO (2x IDÊNTICO)" : "DIVERGÊNCIA DETECTADA";
            Text.Draw(badge, goldenBox.X + 16f, goldenBox.Y + 36f, 14f, _goldenVerified ? Theme.GreenDark : Theme.Red, bold: true);
            Text.Draw($"SHA-256: {gr.FinalChecksumHex[..28]}... ({gr.TotalFrames} quadros, {gr.ExercisesExecuted} jogos)", goldenBox.X + 16f, goldenBox.Y + 58f, 13f, Theme.Text);
        }
        else
        {
            Text.DrawWrapped(
                "Verifica reprodutibilidade exata bit a bit do motor Q16.16, SoA, INT8 e 16 tipos de exercícios.",
                new Vector2(goldenBox.X + 16f, goldenBox.Y + 36f),
                goldenBox.Width - 32f,
                13.5f,
                Theme.Text,
                lineSpacing: 1.18f);
        }

        if (Widgets.Button(new Rectangle(goldenBox.X + 16f, goldenBox.Y + 90f, 250f, 40f), "Executar Teste Golden Frame", Theme.Purple, Color.White, fontSize: 15f, enabled: !_confirmRetakePlacement))
        {
            Services.Sfx.Play(SfxId.Sparkle);
            var run1 = DeterministicReplayRunner.RunCanonical(seed: 42);
            var run2 = DeterministicReplayRunner.RunCanonical(seed: 42);
            _goldenReport = run1;
            _goldenVerified = string.Equals(run1.FinalChecksumHex, run2.FinalChecksumHex, StringComparison.Ordinal);
            _systemNotice = _goldenVerified ? "Golden Frame verificado com sucesso (SHA-256 idêntico)!" : "Falha na verificação Golden Frame.";
        }

        if (Widgets.Button(new Rectangle(goldenBox.X + 278f, goldenBox.Y + 90f, 266f, 40f), "Guia de Estilo (Piloto P-03)", Theme.Sea, Color.White, fontSize: 15f, enabled: !_confirmRetakePlacement))
        {
            Services.Sfx.Play(SfxId.Click);
            Services.Scenes.Go(new StyleGuidePilotScene(Services, initialTab: 0));
        }

        if (!string.IsNullOrWhiteSpace(_systemNotice))
            Text.Draw(_systemNotice, rightBox.X + 20f, rightBox.Y + rightBox.Height - 24f, 13.5f, Theme.GreenDark, bold: true);
    }

    private static void DrawPackageCard(Rectangle rect, string title, string sub, string status, Color accent)
    {
        Shapes.DrawCard(rect, Theme.Background, accent.WithAlpha(0.5f), 0.14f, 2f, shadow: false);
        Raylib.DrawRectangleRounded(new Rectangle(rect.X, rect.Y + 12f, 6f, rect.Height - 24f), 0.5f, 4, accent);
        Text.Draw(title, rect.X + 18f, rect.Y + 12f, 16f, Theme.Text, bold: true);
        Text.Draw(sub, rect.X + 18f, rect.Y + 38f, 13.5f, Theme.TextSoft);
        Text.DrawWrapped(status, new Vector2(rect.X + 18f, rect.Y + 64f), rect.Width - 30f, 14f, accent.Darken(0.22f), lineSpacing: 1.2f);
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
        Widgets.DimBackdrop(0.55f);

        var card = new Rectangle(340, 200, 600, 300);
        Shapes.DrawCard(card, Theme.Panel, Theme.Orange, 0.14f, 4f, shadow: true);

        Text.DrawCentered("Refazer Avaliação Inicial?", 640f, 256f, 32f, Theme.PrimaryDark, bold: true);
        Text.DrawWrapped(
            "A criança fará novamente a aventura diagnóstica de boas-vindas para recalibrar o nível de leitura. As figurinhas e estrelas já conquistadas serão mantidas!",
            new Vector2(card.X + 42f, 302f),
            card.Width - 84f,
            20f,
            Theme.Text,
            lineSpacing: 1.32f,
            centerLines: true);

        // Clicks handled in OnUpdate so underlying widgets cannot intercept input
        Widgets.Button(RetakeCancelRect, "Cancelar", Theme.Gray.Lighten(0.32f), Theme.Text, fontSize: 22f);
        Widgets.Button(RetakeConfirmRect, "Iniciar Avaliação", Theme.Orange, Color.White, fontSize: 22f);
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
