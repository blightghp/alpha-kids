using System.Net;
using AlphaKids.Application.Services;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;
using AlphaKids.Infrastructure.Reports;

namespace AlphaKids.Infrastructure.Tests;

public sealed class HtmlReportExporterTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"AlphaKids_ReportTests_{Guid.NewGuid():N}");

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
            {
                Directory.Delete(_tempRoot, recursive: true);
            }
        }
        catch
        {
            // Best-effort cleanup of temp test directory.
        }
    }

    [Fact]
    public void Export_CreatesNestedOutputDirectoryAndWritesValidHtml5Document()
    {
        var nestedDir = Path.Combine(_tempRoot, "sub", "relatorios");
        var exporter = new HtmlReportExporter(nestedDir);
        var report = CreateSampleReport(childName: "Marina");

        var path = exporter.Export(report);

        Assert.True(Directory.Exists(nestedDir));
        Assert.True(File.Exists(path));
        Assert.StartsWith("Relatorio_Marina_20260415_143000", Path.GetFileName(path));
        Assert.EndsWith(".html", path);

        var html = File.ReadAllText(path);
        Assert.StartsWith("<!DOCTYPE html>", html);
        Assert.Contains("<html lang=\"pt-BR\">", html);
        Assert.Contains("<meta charset=\"utf-8\">", html);
        Assert.Contains("</html>", html);
    }

    [Fact]
    public void Export_IncludesChildNameReadingLevelPlacementComparisonAndMetrics()
    {
        var exporter = new HtmlReportExporter(_tempRoot);
        var report = CreateSampleReport(
            childName: "Mateus",
            level: ReadingLevel.Alfabetico,
            placementLevel: ReadingLevel.Silabico,
            sessionsCompleted: 12,
            recentAccuracy: 0.875,
            totalPlayTime: TimeSpan.FromMinutes(85));

        var path = exporter.Export(report);
        var html = WebUtility.HtmlDecode(File.ReadAllText(path));

        Assert.Contains("Mateus", html);
        Assert.Contains("15/04/2026 14:30", html);
        Assert.Contains(ReadingLevel.Alfabetico.DisplayName(), html);
        Assert.Contains(ReadingLevel.Silabico.DisplayName(), html);
        Assert.Contains("12", html);
        Assert.Contains("88%", html);
        Assert.Contains("1 h 25 min", html);
    }

    [Fact]
    public void Export_IncludesSkillsGroupedByWorldWithMasteryStatusAndProgressBars()
    {
        var exporter = new HtmlReportExporter(_tempRoot);
        var report = CreateSampleReport(
            skills:
            [
                new SkillReport("L.A", "Vogal A", 1, 0.98, true, 6, 1.0),
                new SkillReport("S.M", "Família MA-ME-MI-MO-MU", 2, 0.72, false, 5, 0.80),
                new SkillReport("W.CVCV", "Palavras simples CVCV", 3, 0.40, false, 0, 0.0),
            ]);

        var path = exporter.Export(report);
        var rawHtml = File.ReadAllText(path);
        var decoded = WebUtility.HtmlDecode(rawHtml);

        Assert.Contains("Mundo 1 — Praia das Vogais", decoded);
        Assert.Contains("Mundo 2 — Floresta Amazônica", decoded);
        Assert.Contains("Mundo 3 — Arraial Junino", decoded);
        Assert.Contains("Vogal A", decoded);
        Assert.Contains("Família MA-ME-MI-MO-MU", decoded);
        Assert.Contains("98%", decoded);
        Assert.Contains("72%", decoded);
        Assert.Contains("width: 98%", rawHtml);
        Assert.Contains("Dominada ✓", decoded);
        Assert.Contains("Em progresso", decoded);
    }

    [Fact]
    public void Export_IncludesFlaggedErrorPatternsExamplesAndRecommendations()
    {
        var exporter = new HtmlReportExporter(_tempRoot);
        var report = CreateSampleReport(
            errorPatterns:
            [
                new ErrorPatternReport(
                    "Espelhamento",
                    "Trocas frequentes entre letras espelhadas como B e D.",
                    4,
                    ["B → D", "P → Q"],
                    "Praticar traçado tátil na Areia Mágica destacando a direção da haste."),
            ],
            recommendations:
            [
                "Manter sessões de 8 minutos com apoio de cores silábicas.",
                "Reforçar discriminação visual entre B e D antes de avançar para dígrafos.",
            ]);

        var path = exporter.Export(report);
        var decoded = WebUtility.HtmlDecode(File.ReadAllText(path));

        Assert.Contains("Espelhamento", decoded);
        Assert.Contains("4 ocorrências", decoded);
        Assert.Contains("Trocas frequentes entre letras espelhadas", decoded);
        Assert.Contains("B → D", decoded);
        Assert.Contains("P → Q", decoded);
        Assert.Contains("Areia Mágica", decoded);
        Assert.Contains("Manter sessões de 8 minutos com apoio de cores silábicas.", decoded);
    }

    [Fact]
    public void Export_ShowsEncouragingCalloutWhenNoErrorPatternsDetected()
    {
        var exporter = new HtmlReportExporter(_tempRoot);
        var report = CreateSampleReport(errorPatterns: []);

        var path = exporter.Export(report);
        var decoded = WebUtility.HtmlDecode(File.ReadAllText(path));

        Assert.Contains("Nenhum padrão de erro preocupante foi detectado", decoded);
    }

    [Fact]
    public void Export_IncludesRecentSessionsAndLevelUpIndicator()
    {
        var exporter = new HtmlReportExporter(_tempRoot);
        var sessionStart = new DateTimeOffset(2026, 4, 14, 10, 15, 0, TimeSpan.FromHours(-3));
        var report = CreateSampleReport(
            recentSessions:
            [
                new SessionSummary
                {
                    StartedAt = sessionStart,
                    EndedAt = sessionStart.AddMinutes(9),
                    WorldId = 2,
                    Exercises = 8,
                    FirstTryCorrect = 7,
                    Stars = 10,
                    LevelBefore = ReadingLevel.Silabico,
                    LevelAfter = ReadingLevel.SilabicoAlfabetico,
                },
            ]);

        var path = exporter.Export(report);
        var decoded = WebUtility.HtmlDecode(File.ReadAllText(path));

        Assert.Contains("14/04/2026 10:15", decoded);
        Assert.Contains("Mundo 2 — Floresta Amazônica", decoded);
        Assert.Contains("88% (7/8)", decoded);
        Assert.Contains("★ 10", decoded);
        Assert.Contains(ReadingLevel.Silabico.DisplayName(), decoded);
        Assert.Contains(ReadingLevel.SilabicoAlfabetico.DisplayName(), decoded);
    }

    [Fact]
    public void Export_HtmlEscapesSpecialCharactersAndSanitizesFileName()
    {
        var exporter = new HtmlReportExporter(_tempRoot);
        var report = CreateSampleReport(
            childName: "<script>alert(\"xss\")</script> & João",
            errorPatterns:
            [
                new ErrorPatternReport(
                    "Espelhamento",
                    "Confusão <B & D>",
                    3,
                    ["<B> vs \"D\""],
                    "Usar pistas visuais & táteis."),
            ],
            recommendations: ["Atenção com <b>tags</b> & acentos: coração."]);

        var path = exporter.Export(report);
        var fileName = Path.GetFileName(path);
        var rawHtml = File.ReadAllText(path);
        var decoded = WebUtility.HtmlDecode(rawHtml);

        Assert.DoesNotContain("<", fileName);
        Assert.DoesNotContain(">", fileName);
        Assert.DoesNotContain("\"", fileName);
        Assert.DoesNotContain("<script>", rawHtml);
        Assert.Contains("&lt;script&gt;", rawHtml);
        Assert.Contains("&amp;", rawHtml);
        Assert.Contains(WebUtility.HtmlEncode("João"), rawHtml);
        Assert.Contains("João", decoded);
        Assert.Contains("coração", decoded);
        Assert.Contains("<B> vs \"D\"", decoded);
    }

    [Fact]
    public void Export_IsSelfContainedWithPrintAndDyslexiaFriendlyStyles()
    {
        var exporter = new HtmlReportExporter(_tempRoot);
        var report = CreateSampleReport();

        var path = exporter.Export(report);
        var html = File.ReadAllText(path);

        Assert.DoesNotContain("http://", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("https://", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("@media print", html);
        Assert.Contains("#FBF5E6", html);
        Assert.Contains("#1E6FD9", html);
        Assert.Contains("Lexend", html);
    }

    private static EducatorReport CreateSampleReport(
        string childName = "Ana",
        ReadingLevel level = ReadingLevel.Silabico,
        ReadingLevel? placementLevel = ReadingLevel.PreSilabico,
        int sessionsCompleted = 4,
        double recentAccuracy = 0.80,
        TimeSpan? totalPlayTime = null,
        IReadOnlyList<SkillReport>? skills = null,
        IReadOnlyList<ErrorPatternReport>? errorPatterns = null,
        IReadOnlyList<string>? recommendations = null,
        IReadOnlyList<SessionSummary>? recentSessions = null) =>
        new(
            ChildName: childName,
            GeneratedAt: new DateTimeOffset(2026, 4, 15, 14, 30, 0, TimeSpan.FromHours(-3)),
            Level: level,
            PlacementLevel: placementLevel,
            SessionsCompleted: sessionsCompleted,
            RecentAccuracy: recentAccuracy,
            TotalPlayTime: totalPlayTime ?? TimeSpan.FromMinutes(32),
            Skills: skills ?? new[] { new SkillReport("L.A", "Vogal A", 1, 0.96, true, 5, 1.0) },
            ErrorPatterns: errorPatterns ?? Array.Empty<ErrorPatternReport>(),
            Recommendations: recommendations ?? new[] { "Praticar diariamente por 10 minutos." },
            RecentSessions: recentSessions ?? Array.Empty<SessionSummary>());
}
