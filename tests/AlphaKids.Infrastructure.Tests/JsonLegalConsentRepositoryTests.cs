using AlphaKids.Application.Services;
using AlphaKids.Domain.Legal;
using AlphaKids.Domain.Literacy;
using AlphaKids.Infrastructure.Persistence;
using AlphaKids.Infrastructure.Reports;

namespace AlphaKids.Infrastructure.Tests;

public sealed class JsonLegalConsentRepositoryTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"alphakids_legal_{Guid.NewGuid():N}");

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, recursive: true);
        }
        catch
        {
            // Best-effort cleanup.
        }
    }

    [Fact]
    public void Load_ReturnsUnacceptedDefaultWhenFileDoesNotExist()
    {
        var repo = new JsonLegalConsentRepository(_tempDir);
        var record = repo.Load();

        Assert.False(record.Accepted);
        Assert.Equal(LegalDocuments.CompanyName, record.CompanyName);
        Assert.Equal(LegalDocuments.CompanyCnpj, record.CompanyCnpj);
    }

    [Fact]
    public void SaveAndLoad_RoundTripsAcceptanceAtomically()
    {
        var repo = new JsonLegalConsentRepository(_tempDir);
        var acceptedAt = new DateTimeOffset(2026, 12, 5, 15, 0, 0, TimeSpan.FromHours(-3));

        repo.Save(new LegalConsentRecord
        {
            Accepted = true,
            TermsVersion = LegalDocuments.CurrentVersion,
            AcceptedAt = acceptedAt,
            InitialAccessRole = AccessRole.Responsavel,
        });

        var loaded = repo.Load();
        Assert.True(loaded.Accepted);
        Assert.Equal(LegalDocuments.CurrentVersion, loaded.TermsVersion);
        Assert.Equal(acceptedAt, loaded.AcceptedAt);
        Assert.Equal(AccessRole.Responsavel, loaded.InitialAccessRole);
        Assert.Empty(Directory.GetFiles(_tempDir, "*.tmp"));
    }

    [Fact]
    public void Load_QuarantinesCorruptedConsentFileWithoutCrashing()
    {
        Directory.CreateDirectory(_tempDir);
        var file = Path.Combine(_tempDir, "legal_consent.json");
        File.WriteAllText(file, "{ corrupted json !!!");

        var repo = new JsonLegalConsentRepository(_tempDir);
        var loaded = repo.Load();

        Assert.False(loaded.Accepted);
        Assert.False(File.Exists(file));
        Assert.Single(Directory.GetFiles(_tempDir, "legal_consent.json.corrupt.*"));
    }

    [Fact]
    public void HtmlReportExporter_IncludesLexikognosFooterCreditAndCnpj()
    {
        var exporter = new HtmlReportExporter(_tempDir);
        var report = new EducatorReport(
            "Sofia",
            DateTimeOffset.Now,
            ReadingLevel.Silabico,
            ReadingLevel.PreSilabico,
            3,
            0.8,
            TimeSpan.FromMinutes(24),
            [],
            [],
            ["Continuar lendo todos os dias."],
            []);

        var path = exporter.Export(report);
        var html = System.Net.WebUtility.HtmlDecode(File.ReadAllText(path));

        Assert.Contains("Desenvolvido por Léxikognos", html);
        Assert.Contains("Lexikognos Apoio A Educacao LTDA", html);
        Assert.Contains("68.352.391/0001-47", html);
    }
}
