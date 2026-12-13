using System.Buffers.Binary;
using AlphaKids.Application.Services;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;
using AlphaKids.Infrastructure.Audio;
using AlphaKids.Infrastructure.Persistence;
using AlphaKids.Infrastructure.Reports;
using AlphaKids.Infrastructure.Speech;

namespace AlphaKids.Infrastructure.Tests;

public sealed class AppSecHardeningTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"AlphaKids_AppSec_{Guid.NewGuid():N}");

    [Fact]
    public void VoiceProsodyDsp_RejectsIntMaxChunkOverflowAndMalformedSampleRatesSafely()
    {
        // Craft a malicious WAV header with chunkSize == int.MaxValue (CWE-190 regression test)
        var malicious = new byte[64];
        malicious[0] = (byte)'R'; malicious[1] = (byte)'I'; malicious[2] = (byte)'F'; malicious[3] = (byte)'F';
        BinaryPrimitives.WriteInt32LittleEndian(malicious.AsSpan(4, 4), 56);
        malicious[8] = (byte)'W'; malicious[9] = (byte)'A'; malicious[10] = (byte)'V'; malicious[11] = (byte)'E';
        malicious[12] = (byte)'J'; malicious[13] = (byte)'U'; malicious[14] = (byte)'N'; malicious[15] = (byte)'K';
        BinaryPrimitives.WriteInt32LittleEndian(malicious.AsSpan(16, 4), int.MaxValue);

        Assert.False(VoiceProsodyDsp.TryParsePcm16Wav(malicious, out _));

        // ProcessWav must return safely without throwing or hanging
        var output = VoiceProsodyDsp.ProcessWav(malicious, VoicePersona.LalaJovem);
        Assert.Same(malicious, output);
    }

    [Fact]
    public void SubtitleAndManifestSecurity_StripsControlCharsClampsLengthAndBlocksPathTraversal()
    {
        var hostileInput = "Olá\0\x01\x07\x0B\x1F <script>alert(1)</script> " + new string('A', 2000);
        var clean = SubtitleTextSanitizer.SanitizeDisplaySubtitle(hostileInput);

        Assert.True(clean.Length <= SubtitleTextSanitizer.MaxSubtitleLength);
        Assert.DoesNotContain('\0', clean);
        Assert.DoesNotContain('\x01', clean);
        Assert.DoesNotContain('\x1F', clean);

        // CWE-22 path traversal rejection on AudioManifestCatalog
        Assert.False(AudioManifestCatalog.IsSafeRelativePath("../../Windows/System32/cmd.exe"));
        Assert.False(AudioManifestCatalog.IsSafeRelativePath("vozes\\..\\evil.wav"));
        Assert.False(AudioManifestCatalog.IsSafeRelativePath("C:/evil.ogg"));
        Assert.True(AudioManifestCatalog.IsSafeRelativePath("vozes/ui_onboarding/vox_ui_001.ogg"));
    }

    [Theory]
    [InlineData("CON")]
    [InlineData("NUL")]
    [InlineData("..\\..\\Windows\\System32\\evil")]
    [InlineData("<script>alert('xss')</script>")]
    public void HtmlReportExporter_EnforcesStrictCspContainmentAndReservedNameDefense(string hostileChildName)
    {
        var exporter = new HtmlReportExporter(_tempRoot);
        var report = new EducatorReport(
            ChildName: hostileChildName,
            Level: ReadingLevel.Silabico,
            PlacementLevel: ReadingLevel.PreSilabico,
            SessionsCompleted: 2,
            TotalPlayTime: TimeSpan.FromMinutes(15),
            RecentAccuracy: 0.82,
            Skills: [],
            ErrorPatterns: [],
            Recommendations: ["Pratique <img src=x onerror=alert(1)> sons iniciais."],
            RecentSessions: [],
            GeneratedAt: new DateTimeOffset(2026, 12, 5, 18, 0, 0, TimeSpan.FromHours(-3)));

        var path = exporter.Export(report);
        var rootFull = Path.GetFullPath(_tempRoot);
        Assert.StartsWith(rootFull, path, StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith(".html", path, StringComparison.OrdinalIgnoreCase);
        Assert.True(File.Exists(path));

        var fileName = Path.GetFileName(path);
        Assert.DoesNotContain("CON_", fileName, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("NUL_", fileName, StringComparison.OrdinalIgnoreCase);

        var html = File.ReadAllText(path);
        Assert.Contains("Content-Security-Policy", html, StringComparison.Ordinal);
        Assert.Contains("default-src 'none'", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<script>alert", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<img src=x", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void JsonProfileRepository_QuarantinesOversizedJsonFilesAboveLimit()
    {
        var repo = new JsonProfileRepository(_tempRoot);
        var profilesDir = Path.Combine(_tempRoot, "profiles");
        Directory.CreateDirectory(profilesDir);

        var id = Guid.NewGuid();
        var oversizedPath = Path.Combine(profilesDir, $"{id:N}.json");
        // Write > 2 MB JSON payload to verify CWE-400 protection
        File.WriteAllText(oversizedPath, "{\"name\":\"" + new string('X', (2 * 1024 * 1024) + 128) + "\"}");

        var loaded = repo.Load(id);
        Assert.Null(loaded);
        Assert.False(File.Exists(oversizedPath));
        Assert.NotEmpty(Directory.GetFiles(profilesDir, "*.corrupt.*"));
    }

    [Fact]
    public void JsonLegalConsentRepository_QuarantinesOversizedConsentFilesAboveLimit()
    {
        var repo = new JsonLegalConsentRepository(_tempRoot);
        Directory.CreateDirectory(_tempRoot);

        var consentPath = Path.Combine(_tempRoot, "legal_consent.json");
        File.WriteAllText(consentPath, "{\"accepted\":true,\"pad\":\"" + new string('Y', 300 * 1024) + "\"}");

        var loaded = repo.Load();
        Assert.False(loaded.Accepted);
        Assert.False(File.Exists(consentPath));
        Assert.NotEmpty(Directory.GetFiles(_tempRoot, "*.corrupt.*"));
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
                Directory.Delete(_tempRoot, recursive: true);
        }
        catch
        {
            // Ignore cleanup failure in temp dir.
        }
    }
}
