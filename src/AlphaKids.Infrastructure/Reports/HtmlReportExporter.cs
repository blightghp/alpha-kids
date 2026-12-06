using System.Globalization;
using System.Net;
using System.Text;
using AlphaKids.Application.Abstractions;
using AlphaKids.Application.Services;
using AlphaKids.Domain.Legal;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Worlds;

namespace AlphaKids.Infrastructure.Reports;

/// <summary>
/// Exports the educator report as a self-contained, dyslexia-friendly, printable HTML5 document (pt-BR)
/// into <c>%USERPROFILE%/Documents/AlphaKids/Relatorios</c> (or the given directory).
/// </summary>
public sealed class HtmlReportExporter(string? outputDirectory = null) : IReportExporter
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public string OutputDirectory { get; } = outputDirectory
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "AlphaKids", "Relatorios");

    private static readonly HashSet<string> WindowsReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    public string Export(EducatorReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        var rootFull = Path.GetFullPath(OutputDirectory);
        Directory.CreateDirectory(rootFull);

        var safeName = SanitizeFileName(report.ChildName);
        var stamp = report.GeneratedAt.ToString("yyyyMMdd_HHmmss", Invariant);
        var fileName = $"Relatorio_{safeName}_{stamp}.html";
        var fullPath = Path.GetFullPath(Path.Combine(rootFull, fileName));

        // Strict path containment check (CWE-22)
        var rootWithSep = rootFull.EndsWith(Path.DirectorySeparatorChar)
            ? rootFull
            : rootFull + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Resolved report path escaped the configured output directory.");
        }

        var html = BuildHtml(report);
        var tempPath = Path.Combine(rootFull, $".report_{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(tempPath, html, Utf8NoBom);
            File.Move(tempPath, fullPath, overwrite: true);
        }
        catch
        {
            try
            {
                if (File.Exists(tempPath)) File.Delete(tempPath);
            }
            catch
            {
                // Best-effort cleanup.
            }

            throw;
        }

        return fullPath;
    }

    private static string BuildHtml(EducatorReport report)
    {
        var sb = new StringBuilder(16_384);
        var childName = E(string.IsNullOrWhiteSpace(report.ChildName) ? "Estudante" : report.ChildName);
        var generatedDate = report.GeneratedAt.ToString("dd/MM/yyyy HH:mm", PtBr);
        var levelDisplay = E(report.Level.DisplayName());
        var levelChildTitle = E(report.Level.ChildTitle());
        var recentAccuracyPct = FormatPercent(report.RecentAccuracy);
        var playTimeText = FormatDuration(report.TotalPlayTime);

        sb.AppendLine("<!DOCTYPE html>");
        sb.AppendLine("<html lang=\"pt-BR\">");
        sb.AppendLine("<head>");
        sb.AppendLine("  <meta charset=\"utf-8\">");
        sb.AppendLine("  <meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">");
        sb.AppendLine("  <meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; style-src 'unsafe-inline'; img-src data:; base-uri 'none'; form-action 'none';\">");
        sb.AppendLine("  <meta name=\"referrer\" content=\"no-referrer\">");
        sb.Append("  <title>Alpha Kids — Relatório Pedagógico de ").Append(childName).AppendLine("</title>");
        AppendStyles(sb);
        sb.AppendLine("</head>");
        sb.AppendLine("<body>");
        sb.AppendLine("  <div class=\"page\">");

        // Header
        sb.AppendLine("    <header class=\"header\">");
        sb.AppendLine("      <div class=\"brand-row\">");
        sb.AppendLine("        <div class=\"brand\">");
        sb.AppendLine("          <div class=\"brand-mark\" aria-hidden=\"true\">");
        sb.AppendLine("            <svg viewBox=\"0 0 48 48\" width=\"40\" height=\"40\" fill=\"none\">");
        sb.AppendLine("              <rect width=\"48\" height=\"48\" rx=\"12\" fill=\"#1E6FD9\"/>");
        sb.AppendLine("              <path d=\"M12 16C12 14.3 13.3 13 15 13H22.5C23.3 13 24 13.7 24 14.5V34.5C24 33.7 23.3 33 22.5 33H15C13.3 33 12 31.7 12 30V16Z\" fill=\"#FFFDF7\"/>");
        sb.AppendLine("              <path d=\"M36 16C36 14.3 34.7 13 33 13H25.5C24.7 13 24 13.7 24 14.5V34.5C24 33.7 24.7 33 25.5 33H33C34.7 33 36 31.7 36 30V16Z\" fill=\"#FFC93C\"/>");
        sb.AppendLine("            </svg>");
        sb.AppendLine("          </div>");
        sb.AppendLine("          <div>");
        sb.AppendLine("            <div class=\"brand-name\">Alpha Kids</div>");
        sb.AppendLine("            <div class=\"brand-sub\">Relatório Pedagógico do Educador</div>");
        sb.AppendLine("          </div>");
        sb.AppendLine("        </div>");
        sb.Append("        <div class=\"meta-date\">Gerado em <strong>").Append(E(generatedDate)).AppendLine("</strong></div>");
        sb.AppendLine("      </div>");

        sb.AppendLine("      <div class=\"student-banner\">");
        sb.AppendLine("        <div>");
        sb.AppendLine("          <div class=\"student-label\">Criança acompanhada</div>");
        sb.Append("          <h1 class=\"student-name\">").Append(childName).AppendLine("</h1>");
        if (report.PlacementLevel is { } initial)
        {
            var initialName = E(initial.DisplayName());
            if (report.Level > initial)
            {
                sb.Append("          <div class=\"placement-note placement-up\">Evolução desde a avaliação inicial: ")
                    .Append(initialName).Append(" &rarr; <strong>").Append(levelDisplay).AppendLine("</strong></div>");
            }
            else
            {
                sb.Append("          <div class=\"placement-note\">Avaliação inicial registrada: <strong>")
                    .Append(initialName).AppendLine("</strong></div>");
            }
        }
        sb.AppendLine("        </div>");
        sb.AppendLine("        <div class=\"level-badge\">");
        sb.AppendLine("          <span class=\"level-badge-label\">Hipótese de leitura atual</span>");
        sb.Append("          <span class=\"level-badge-value\">").Append(levelDisplay).AppendLine("</span>");
        sb.Append("          <span class=\"level-badge-child\">Conquista: ").Append(levelChildTitle).AppendLine("</span>");
        sb.AppendLine("        </div>");
        sb.AppendLine("      </div>");
        sb.AppendLine("    </header>");

        // KPI Summary Cards
        sb.AppendLine("    <section class=\"kpi-grid\" aria-label=\"Resumo geral\">");
        AppendKpiCard(sb, "Nível de leitura", levelDisplay, $"Nível {(int)report.Level} de {ReadingLevelExtensions.Max}");
        AppendKpiCard(sb, "Sessões concluídas", report.SessionsCompleted.ToString(PtBr), "Sessões completas");
        AppendKpiCard(sb, "Precisão recente", recentAccuracyPct, "Acertos na 1ª tentativa");
        AppendKpiCard(sb, "Tempo total de prática", E(playTimeText), "Tempo acumulado");
        sb.AppendLine("    </section>");

        // Stage 5 Intelligent Pedagogical Synthesis Section (100% Offline, HTML-Encoded)
        if (!string.IsNullOrWhiteSpace(report.GenerativeNarrative) || !string.IsNullOrWhiteSpace(report.ActiveHtnArcSummary))
        {
            sb.AppendLine("    <section class=\"section\">");
            sb.AppendLine("      <h2>Síntese Pedagógica Inteligente (Offline)</h2>");
            if (!string.IsNullOrWhiteSpace(report.GenerativeNarrative))
            {
                sb.Append("      <p>").Append(E(report.GenerativeNarrative)).AppendLine("</p>");
            }

            sb.AppendLine("      <div class=\"examples-row\">");
            if (!string.IsNullOrWhiteSpace(report.CognitiveStateLabel))
                sb.Append("        <span class=\"pill pill-progress\">Perfil Cognitivo: ").Append(E(report.CognitiveStateLabel)).AppendLine("</span>");
            if (!string.IsNullOrWhiteSpace(report.ThetaBandLabel))
                sb.Append("        <span class=\"pill pill-mastered\">Calibração Elo/IRT: ").Append(E(report.ThetaBandLabel)).Append(" (&theta;=").Append(report.ChildTheta.ToString("0.00", Invariant)).AppendLine(")</span>");
            sb.AppendLine("      </div>");

            if (!string.IsNullOrWhiteSpace(report.ActiveHtnArcSummary))
            {
                sb.Append("      <p class=\"pattern-rec\"><strong>Micro-arco HTN sugerido:</strong> ").Append(E(report.ActiveHtnArcSummary)).AppendLine("</p>");
            }

            if (!string.IsNullOrWhiteSpace(report.AiEngineSummary))
            {
                sb.Append("      <p class=\"empty-state\">Motor pedagógico: ").Append(E(report.AiEngineSummary)).AppendLine("</p>");
            }

            sb.AppendLine("    </section>");
        }

        // Error Patterns Section
        AppendErrorPatternsSection(sb, report.ErrorPatterns);

        // Pedagogical Recommendations Section
        AppendRecommendationsSection(sb, report.Recommendations);

        // Skills Mastery Section
        AppendSkillsSection(sb, report.Skills);

        // Recent Sessions Section
        AppendRecentSessionsSection(sb, report.RecentSessions);

        // Footer
        sb.AppendLine("    <footer class=\"footer\">");
        sb.AppendLine("      <p>Gerado localmente pelo <strong>Alpha Kids</strong>. Nenhum dado pessoal é enviado à internet.</p>");
        sb.AppendLine("      <p>Este relatório oferece evidências de apoio pedagógico (método fônico estruturado) e não substitui avaliação clínica ou psicopedagógica especializada.</p>");
        sb.Append("      <p><strong>").Append(E(LegalDocuments.FooterCredit)).Append("</strong> &mdash; ")
            .Append(E(LegalDocuments.CompanyName)).Append(" (CNPJ ").Append(E(LegalDocuments.CompanyCnpj)).AppendLine(")</p>");
        sb.AppendLine("    </footer>");
        sb.AppendLine("  </div>");
        sb.AppendLine("</body>");
        sb.AppendLine("</html>");

        return sb.ToString();
    }

    private static void AppendStyles(StringBuilder sb)
    {
        sb.AppendLine("  <style>");
        sb.AppendLine("    :root {");
        sb.AppendLine("      --bg: #FBF5E6;");
        sb.AppendLine("      --panel: #FFFDF7;");
        sb.AppendLine("      --border: #E5DCC5;");
        sb.AppendLine("      --text: #2B2B2B;");
        sb.AppendLine("      --muted: #5C5850;");
        sb.AppendLine("      --primary: #1E6FD9;");
        sb.AppendLine("      --primary-dark: #1553A6;");
        sb.AppendLine("      --primary-soft: #EBF3FE;");
        sb.AppendLine("      --green: #2A9A52;");
        sb.AppendLine("      --green-soft: #E9F8EE;");
        sb.AppendLine("      --amber: #B96B00;");
        sb.AppendLine("      --amber-soft: #FFF4DC;");
        sb.AppendLine("    }");
        sb.AppendLine("    * { box-sizing: border-box; }");
        sb.AppendLine("    html, body {");
        sb.AppendLine("      margin: 0; padding: 0;");
        sb.AppendLine("      background-color: var(--bg);");
        sb.AppendLine("      color: var(--text);");
        sb.AppendLine("      font-family: 'Lexend', 'Segoe UI', Verdana, Arial, sans-serif;");
        sb.AppendLine("      font-size: 16px;");
        sb.AppendLine("      line-height: 1.65;");
        sb.AppendLine("      letter-spacing: 0.03em;");
        sb.AppendLine("      font-style: normal;");
        sb.AppendLine("      text-align: left;");
        sb.AppendLine("    }");
        sb.AppendLine("    .page { max-width: 980px; margin: 0 auto; padding: 28px 24px 40px; }");
        sb.AppendLine("    .header {");
        sb.AppendLine("      background: var(--panel);");
        sb.AppendLine("      border: 2px solid var(--border);");
        sb.AppendLine("      border-top: 6px solid var(--primary);");
        sb.AppendLine("      border-radius: 16px;");
        sb.AppendLine("      padding: 22px 26px;");
        sb.AppendLine("      margin-bottom: 22px;");
        sb.AppendLine("    }");
        sb.AppendLine("    .brand-row { display: flex; flex-wrap: wrap; justify-content: space-between; align-items: center; gap: 12px; padding-bottom: 16px; border-bottom: 1px solid var(--border); }");
        sb.AppendLine("    .brand { display: flex; align-items: center; gap: 12px; }");
        sb.AppendLine("    .brand-name { font-size: 1.25rem; font-weight: 700; color: var(--primary-dark); }");
        sb.AppendLine("    .brand-sub { font-size: 0.92rem; color: var(--muted); }");
        sb.AppendLine("    .meta-date { font-size: 0.92rem; color: var(--muted); }");
        sb.AppendLine("    .student-banner { display: flex; flex-wrap: wrap; justify-content: space-between; align-items: center; gap: 16px; padding-top: 16px; }");
        sb.AppendLine("    .student-label { font-size: 0.85rem; text-transform: uppercase; letter-spacing: 0.06em; color: var(--muted); }");
        sb.AppendLine("    .student-name { margin: 4px 0 6px; font-size: 1.9rem; line-height: 1.25; color: var(--text); }");
        sb.AppendLine("    .placement-note { font-size: 0.95rem; color: var(--muted); margin-top: 4px; }");
        sb.AppendLine("    .placement-up { color: var(--green); font-weight: 600; }");
        sb.AppendLine("    .level-badge {");
        sb.AppendLine("      background: var(--primary-soft);");
        sb.AppendLine("      border: 2px solid var(--primary);");
        sb.AppendLine("      border-radius: 14px;");
        sb.AppendLine("      padding: 12px 18px;");
        sb.AppendLine("      display: flex; flex-direction: column; gap: 2px;");
        sb.AppendLine("      min-width: 240px;");
        sb.AppendLine("    }");
        sb.AppendLine("    .level-badge-label { font-size: 0.78rem; text-transform: uppercase; letter-spacing: 0.05em; color: var(--primary-dark); }");
        sb.AppendLine("    .level-badge-value { font-size: 1.25rem; font-weight: 700; color: var(--primary-dark); }");
        sb.AppendLine("    .level-badge-child { font-size: 0.88rem; color: var(--muted); }");
        sb.AppendLine("    .kpi-grid { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 14px; margin-bottom: 24px; }");
        sb.AppendLine("    .kpi-card {");
        sb.AppendLine("      background: var(--panel);");
        sb.AppendLine("      border: 1.5px solid var(--border);");
        sb.AppendLine("      border-radius: 14px;");
        sb.AppendLine("      padding: 16px 18px;");
        sb.AppendLine("    }");
        sb.AppendLine("    .kpi-label { font-size: 0.85rem; color: var(--muted); margin-bottom: 6px; }");
        sb.AppendLine("    .kpi-value { font-size: 1.45rem; font-weight: 700; color: var(--primary-dark); line-height: 1.25; }");
        sb.AppendLine("    .kpi-sub { font-size: 0.82rem; color: var(--muted); margin-top: 4px; }");
        sb.AppendLine("    .section {");
        sb.AppendLine("      background: var(--panel);");
        sb.AppendLine("      border: 1.5px solid var(--border);");
        sb.AppendLine("      border-radius: 16px;");
        sb.AppendLine("      padding: 22px 24px;");
        sb.AppendLine("      margin-bottom: 22px;");
        sb.AppendLine("    }");
        sb.AppendLine("    .section h2 {");
        sb.AppendLine("      margin: 0 0 14px; font-size: 1.25rem; color: var(--primary-dark);");
        sb.AppendLine("      padding-bottom: 8px; border-bottom: 2px solid var(--primary-soft);");
        sb.AppendLine("    }");
        sb.AppendLine("    .callout-positive {");
        sb.AppendLine("      background: var(--green-soft);");
        sb.AppendLine("      border: 1.5px solid var(--green);");
        sb.AppendLine("      border-radius: 12px;");
        sb.AppendLine("      padding: 16px 18px;");
        sb.AppendLine("      color: #1F5B33;");
        sb.AppendLine("    }");
        sb.AppendLine("    .pattern-card {");
        sb.AppendLine("      background: var(--amber-soft);");
        sb.AppendLine("      border: 1.5px solid #E6B55C;");
        sb.AppendLine("      border-left: 6px solid var(--amber);");
        sb.AppendLine("      border-radius: 12px;");
        sb.AppendLine("      padding: 16px 18px;");
        sb.AppendLine("      margin-bottom: 14px;");
        sb.AppendLine("      break-inside: avoid;");
        sb.AppendLine("    }");
        sb.AppendLine("    .pattern-card:last-child { margin-bottom: 0; }");
        sb.AppendLine("    .pattern-head { display: flex; flex-wrap: wrap; justify-content: space-between; align-items: center; gap: 10px; margin-bottom: 8px; }");
        sb.AppendLine("    .pattern-title { font-size: 1.05rem; font-weight: 700; color: #7C4700; }");
        sb.AppendLine("    .pattern-code { font-size: 0.8rem; background: #FFFDF7; border: 1px solid #E0BC74; color: #7C4700; border-radius: 999px; padding: 2px 10px; margin-left: 8px; }");
        sb.AppendLine("    .pattern-count { font-size: 0.85rem; font-weight: 700; background: #FFFFFF; color: #7C4700; border-radius: 999px; padding: 3px 12px; border: 1px solid #E0BC74; }");
        sb.AppendLine("    .pattern-desc { margin: 6px 0 10px; }");
        sb.AppendLine("    .examples-row { display: flex; flex-wrap: wrap; align-items: center; gap: 8px; margin: 8px 0 10px; }");
        sb.AppendLine("    .example-chip { background: #FFFDF7; border: 1px solid #DEC89A; border-radius: 8px; padding: 3px 10px; font-weight: 600; font-size: 0.92rem; }");
        sb.AppendLine("    .pattern-rec { margin: 8px 0 0; padding-top: 8px; border-top: 1px dashed #DFC289; }");
        sb.AppendLine("    .rec-list { margin: 0; padding-left: 22px; }");
        sb.AppendLine("    .rec-list li { margin-bottom: 10px; }");
        sb.AppendLine("    .rec-list li:last-child { margin-bottom: 0; }");
        sb.AppendLine("    .world-group { margin-bottom: 20px; }");
        sb.AppendLine("    .world-group:last-child { margin-bottom: 0; }");
        sb.AppendLine("    .world-heading { font-size: 1.05rem; font-weight: 700; color: var(--primary-dark); background: var(--primary-soft); border-radius: 10px; padding: 8px 14px; margin: 0 0 10px; }");
        sb.AppendLine("    table { width: 100%; border-collapse: collapse; font-size: 0.95rem; }");
        sb.AppendLine("    th, td { padding: 10px 12px; border-bottom: 1px solid var(--border); text-align: left; vertical-align: middle; }");
        sb.AppendLine("    th { font-size: 0.85rem; text-transform: uppercase; letter-spacing: 0.04em; color: var(--muted); background: #F7F1E2; }");
        sb.AppendLine("    tr { break-inside: avoid; }");
        sb.AppendLine("    .skill-id { display: block; font-size: 0.78rem; color: var(--muted); }");
        sb.AppendLine("    .progress-wrap { display: flex; align-items: center; gap: 10px; min-width: 150px; }");
        sb.AppendLine("    .progress-bar { flex: 1; height: 12px; background: #EAE2CE; border-radius: 999px; overflow: hidden; }");
        sb.AppendLine("    .progress-fill { height: 100%; background: var(--primary); border-radius: 999px; }");
        sb.AppendLine("    .progress-fill.mastered { background: var(--green); }");
        sb.AppendLine("    .progress-pct { min-width: 44px; font-weight: 700; font-size: 0.9rem; }");
        sb.AppendLine("    .pill { display: inline-block; padding: 4px 12px; border-radius: 999px; font-size: 0.84rem; font-weight: 700; white-space: nowrap; }");
        sb.AppendLine("    .pill-mastered { background: var(--green-soft); color: #1F6B3A; border: 1px solid #9AD6AE; }");
        sb.AppendLine("    .pill-progress { background: var(--primary-soft); color: var(--primary-dark); border: 1px solid #B5D2FA; }");
        sb.AppendLine("    .pill-levelup { background: var(--green-soft); color: #1F6B3A; border: 1px solid #9AD6AE; }");
        sb.AppendLine("    .empty-state { color: var(--muted); margin: 6px 0 0; }");
        sb.AppendLine("    .footer { margin-top: 24px; padding-top: 14px; border-top: 1px solid var(--border); font-size: 0.86rem; color: var(--muted); }");
        sb.AppendLine("    .footer p { margin: 4px 0; }");
        sb.AppendLine("    @media (max-width: 760px) {");
        sb.AppendLine("      .kpi-grid { grid-template-columns: repeat(2, minmax(0, 1fr)); }");
        sb.AppendLine("    }");
        sb.AppendLine("    @media print {");
        sb.AppendLine("      @page { margin: 14mm; }");
        sb.AppendLine("      html, body { background: #FFFFFF; font-size: 13px; -webkit-print-color-adjust: exact; print-color-adjust: exact; }");
        sb.AppendLine("      .page { max-width: none; padding: 0; }");
        sb.AppendLine("      .header, .section, .kpi-card { break-inside: avoid; box-shadow: none; }");
        sb.AppendLine("    }");
        sb.AppendLine("  </style>");
    }

    private static void AppendKpiCard(StringBuilder sb, string label, string value, string subtitle)
    {
        sb.AppendLine("      <div class=\"kpi-card\">");
        sb.Append("        <div class=\"kpi-label\">").Append(E(label)).AppendLine("</div>");
        sb.Append("        <div class=\"kpi-value\">").Append(value).AppendLine("</div>");
        sb.Append("        <div class=\"kpi-sub\">").Append(E(subtitle)).AppendLine("</div>");
        sb.AppendLine("      </div>");
    }

    private static void AppendErrorPatternsSection(StringBuilder sb, IReadOnlyList<ErrorPatternReport> patterns)
    {
        sb.AppendLine("    <section class=\"section\">");
        sb.AppendLine("      <h2>Padrões de erro detectados (Atenção pedagógica)</h2>");

        if (patterns.Count == 0)
        {
            sb.AppendLine("      <div class=\"callout-positive\">");
            sb.AppendLine("        <strong>Excelente sinal!</strong> Nenhum padrão de erro preocupante foi detectado até o momento. Continue incentivando sessões curtas, regulares e acolhedoras para fortalecer a leitura.");
            sb.AppendLine("      </div>");
        }
        else
        {
            foreach (var p in patterns)
            {
                var friendlyTitle = FormatPatternTitle(p.Pattern);
                var occurrenceLabel = p.Occurrences == 1
                    ? "1 ocorrência"
                    : $"{p.Occurrences.ToString(PtBr)} ocorrências";

                sb.AppendLine("      <article class=\"pattern-card\">");
                sb.AppendLine("        <div class=\"pattern-head\">");
                sb.Append("          <div><span class=\"pattern-title\">").Append(E(friendlyTitle)).Append("</span>");
                if (!friendlyTitle.Equals(p.Pattern, StringComparison.Ordinal))
                {
                    sb.Append("<span class=\"pattern-code\">").Append(E(p.Pattern)).Append("</span>");
                }
                sb.AppendLine("</div>");
                sb.Append("          <span class=\"pattern-count\">").Append(E(occurrenceLabel)).AppendLine("</span>");
                sb.AppendLine("        </div>");

                if (!string.IsNullOrWhiteSpace(p.Description))
                {
                    sb.Append("        <p class=\"pattern-desc\">").Append(E(p.Description)).AppendLine("</p>");
                }

                if (p.Examples.Count > 0)
                {
                    sb.AppendLine("        <div class=\"examples-row\">");
                    sb.AppendLine("          <span><strong>Exemplos observados:</strong></span>");
                    foreach (var example in p.Examples)
                    {
                        sb.Append("          <span class=\"example-chip\">").Append(E(example)).AppendLine("</span>");
                    }
                    sb.AppendLine("        </div>");
                }

                if (!string.IsNullOrWhiteSpace(p.Recommendation))
                {
                    sb.Append("        <p class=\"pattern-rec\"><strong>Intervenção recomendada:</strong> ")
                        .Append(E(p.Recommendation)).AppendLine("</p>");
                }

                sb.AppendLine("      </article>");
            }
        }

        sb.AppendLine("    </section>");
    }

    private static void AppendRecommendationsSection(StringBuilder sb, IReadOnlyList<string> recommendations)
    {
        sb.AppendLine("    <section class=\"section\">");
        sb.AppendLine("      <h2>Recomendações pedagógicas</h2>");

        if (recommendations.Count == 0)
        {
            sb.AppendLine("      <p class=\"empty-state\">Mantenha sessões curtas (8 a 10 minutos), celebrando cada tentativa e reforçando a escuta dos sons das letras e sílabas.</p>");
        }
        else
        {
            sb.AppendLine("      <ul class=\"rec-list\">");
            foreach (var rec in recommendations)
            {
                sb.Append("        <li>").Append(E(rec)).AppendLine("</li>");
            }
            sb.AppendLine("      </ul>");
        }

        sb.AppendLine("    </section>");
    }

    private static void AppendSkillsSection(StringBuilder sb, IReadOnlyList<SkillReport> skills)
    {
        sb.AppendLine("    <section class=\"section\">");
        sb.AppendLine("      <h2>Domínio por habilidade</h2>");

        if (skills.Count == 0)
        {
            sb.AppendLine("      <p class=\"empty-state\">Nenhuma habilidade foi praticada ainda.</p>");
        }
        else
        {
            var groups = skills
                .GroupBy(s => s.WorldId)
                .OrderBy(g => g.Key);

            foreach (var group in groups)
            {
                var worldTitle = GetWorldTitle(group.Key);
                sb.AppendLine("      <div class=\"world-group\">");
                sb.Append("        <h3 class=\"world-heading\">").Append(E(worldTitle)).AppendLine("</h3>");
                sb.AppendLine("        <table>");
                sb.AppendLine("          <thead>");
                sb.AppendLine("            <tr>");
                sb.AppendLine("              <th>Habilidade</th>");
                sb.AppendLine("              <th>Domínio estimado</th>");
                sb.AppendLine("              <th>Tentativas</th>");
                sb.AppendLine("              <th>Precisão</th>");
                sb.AppendLine("              <th>Situação</th>");
                sb.AppendLine("            </tr>");
                sb.AppendLine("          </thead>");
                sb.AppendLine("          <tbody>");

                foreach (var skill in group)
                {
                    var pKnownPct = Math.Clamp(skill.PKnown, 0d, 1d) * 100d;
                    var pKnownWidth = pKnownPct.ToString("0.#", Invariant);
                    var pKnownLabel = FormatPercent(skill.PKnown);
                    var accuracyLabel = skill.Attempts <= 0 ? "—" : FormatPercent(skill.Accuracy);
                    var fillClass = skill.Mastered ? "progress-fill mastered" : "progress-fill";
                    var pillClass = skill.Mastered ? "pill pill-mastered" : "pill pill-progress";
                    var statusText = skill.Mastered ? "Dominada ✓" : "Em progresso";

                    sb.AppendLine("            <tr>");
                    sb.Append("              <td><strong>").Append(E(skill.Name)).Append("</strong>")
                        .Append("<span class=\"skill-id\">").Append(E(skill.SkillId)).AppendLine("</span></td>");
                    sb.AppendLine("              <td>");
                    sb.AppendLine("                <div class=\"progress-wrap\">");
                    sb.Append("                  <div class=\"progress-bar\"><div class=\"").Append(fillClass)
                        .Append("\" style=\"width: ").Append(pKnownWidth).AppendLine("%\"></div></div>");
                    sb.Append("                  <span class=\"progress-pct\">").Append(pKnownLabel).AppendLine("</span>");
                    sb.AppendLine("                </div>");
                    sb.AppendLine("              </td>");
                    sb.Append("              <td>").Append(skill.Attempts.ToString(PtBr)).AppendLine("</td>");
                    sb.Append("              <td>").Append(accuracyLabel).AppendLine("</td>");
                    sb.Append("              <td><span class=\"").Append(pillClass).Append("\">").Append(statusText).AppendLine("</span></td>");
                    sb.AppendLine("            </tr>");
                }

                sb.AppendLine("          </tbody>");
                sb.AppendLine("        </table>");
                sb.AppendLine("      </div>");
            }
        }

        sb.AppendLine("    </section>");
    }

    private static void AppendRecentSessionsSection(StringBuilder sb, IReadOnlyList<SessionSummary> sessions)
    {
        sb.AppendLine("    <section class=\"section\">");
        sb.AppendLine("      <h2>Histórico de sessões recentes</h2>");

        if (sessions.Count == 0)
        {
            sb.AppendLine("      <p class=\"empty-state\">Nenhuma sessão registrada até o momento.</p>");
        }
        else
        {
            sb.AppendLine("      <table>");
            sb.AppendLine("        <thead>");
            sb.AppendLine("          <tr>");
            sb.AppendLine("            <th>Data</th>");
            sb.AppendLine("            <th>Mundo</th>");
            sb.AppendLine("            <th>Precisão</th>");
            sb.AppendLine("            <th>Estrelas</th>");
            sb.AppendLine("            <th>Evolução de nível</th>");
            sb.AppendLine("          </tr>");
            sb.AppendLine("        </thead>");
            sb.AppendLine("        <tbody>");

            foreach (var session in sessions)
            {
                var dateText = session.StartedAt.ToString("dd/MM/yyyy HH:mm", PtBr);
                var worldTitle = GetWorldTitle(session.WorldId);
                var accuracyText = session.Exercises <= 0
                    ? "—"
                    : $"{FormatPercent(session.Accuracy)} ({session.FirstTryCorrect}/{session.Exercises})";

                sb.AppendLine("          <tr>");
                sb.Append("            <td>").Append(E(dateText)).AppendLine("</td>");
                sb.Append("            <td>").Append(E(worldTitle)).AppendLine("</td>");
                sb.Append("            <td>").Append(E(accuracyText)).AppendLine("</td>");
                sb.Append("            <td>★ ").Append(session.Stars.ToString(PtBr)).AppendLine("</td>");
                sb.Append("            <td>");
                if (session.LevelUp)
                {
                    sb.Append("<span class=\"pill pill-levelup\">")
                        .Append(E(session.LevelBefore.DisplayName()))
                        .Append(" &rarr; ")
                        .Append(E(session.LevelAfter.DisplayName()))
                        .Append("</span>");
                }
                else
                {
                    sb.Append(E(session.LevelAfter.DisplayName()));
                }
                sb.AppendLine("</td>");
                sb.AppendLine("          </tr>");
            }

            sb.AppendLine("        </tbody>");
            sb.AppendLine("      </table>");
        }

        sb.AppendLine("    </section>");
    }

    private static string GetWorldTitle(int worldId)
    {
        var world = WorldCatalog.All.FirstOrDefault(w => w.Id == worldId);
        return world is not null ? $"Mundo {world.Id} — {world.Name}" : $"Mundo {worldId}";
    }

    private static string FormatPatternTitle(string pattern) => pattern switch
    {
        "Espelhamento" => "Espelhamento de letras (B/D, P/Q)",
        "SurdaSonora" => "Troca entre consoantes surdas e sonoras (P/B, T/D, F/V)",
        "Vogais" => "Troca de vogais (E/I, O/U)",
        "OrdemSilabas" => "Inversão na ordem das sílabas",
        "Digrafos" => "Dificuldade com dígrafos (CH, LH, NH, RR, SS)",
        _ => pattern,
    };

    private static string FormatPercent(double ratio) =>
        Math.Round(Math.Clamp(ratio, 0d, 1d) * 100d).ToString("0", Invariant) + "%";

    private static string FormatDuration(TimeSpan duration)
    {
        if (duration <= TimeSpan.Zero)
        {
            return "0 min";
        }

        if (duration.TotalSeconds < 59.5d)
        {
            var seconds = Math.Max(1, (int)Math.Round(duration.TotalSeconds));
            return $"{seconds} s";
        }

        var totalMinutes = (int)Math.Round(duration.TotalMinutes);
        if (totalMinutes < 60)
        {
            return $"{totalMinutes} min";
        }

        var hours = totalMinutes / 60;
        var remMinutes = totalMinutes % 60;
        return remMinutes == 0 ? $"{hours} h" : $"{hours} h {remMinutes} min";
    }

    private static string SanitizeFileName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "Crianca";
        }

        var decomposed = name.Trim().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        var lastWasUnderscore = false;

        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if ((ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9'))
            {
                sb.Append(ch);
                lastWasUnderscore = false;
            }
            else if (char.IsWhiteSpace(ch) || ch is '_' or '-')
            {
                if (sb.Length > 0 && !lastWasUnderscore)
                {
                    sb.Append('_');
                    lastWasUnderscore = true;
                }
            }

            if (sb.Length >= 40)
            {
                break;
            }
        }

        var result = sb.ToString().Trim('_');
        if (result.Length == 0 || WindowsReservedNames.Contains(result))
        {
            return "Crianca";
        }

        return result;
    }

    private static string E(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);
}
