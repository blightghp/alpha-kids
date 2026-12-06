using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using AlphaKids.Application.Abstractions;
using AlphaKids.Domain.Legal;

namespace AlphaKids.Infrastructure.Persistence;

/// <summary>
/// Persists the global legal agreement acceptance in <c>%USERPROFILE%\.alphakids\legal_consent.json</c>
/// (with transparent legacy migration from <c>%LOCALAPPDATA%\AlphaKids</c>), atomic writes, and corrupted-file quarantine.
/// </summary>
public sealed class JsonLegalConsentRepository(string? rootDirectory = null) : ILegalConsentRepository
{
    private const long MaxConsentFileBytes = 256 * 1024; // 256 KB cap against JSON DoS (CWE-400)

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        MaxDepth = 12,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    public string RootDirectory { get; } = rootDirectory is not null
        ? rootDirectory
        : UserDataPaths.EnsureHiddenUserDataRoot();

    private string FilePath => Path.Combine(RootDirectory, "legal_consent.json");

    public LegalConsentRecord Load()
    {
        if (!File.Exists(FilePath))
            return new LegalConsentRecord { Accepted = false };

        try
        {
            var info = new FileInfo(FilePath);
            if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0)
                return new LegalConsentRecord { Accepted = false };

            if (info.Length > MaxConsentFileBytes)
            {
                QuarantineCorruptFile(FilePath);
                return new LegalConsentRecord { Accepted = false };
            }

            using var stream = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            var parsed = JsonSerializer.Deserialize<LegalConsentRecord>(stream, JsonOptions);
            if (parsed is not null)
                return parsed;
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            // Fall through to quarantine corrupt file safely.
        }
        catch (IOException)
        {
            return new LegalConsentRecord { Accepted = false };
        }

        QuarantineCorruptFile(FilePath);
        return new LegalConsentRecord { Accepted = false };
    }

    public void Save(LegalConsentRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        Directory.CreateDirectory(RootDirectory);

        var tempPath = Path.Combine(RootDirectory, $"legal_consent.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, record, JsonOptions);
                stream.Flush(flushToDisk: true);
            }

            File.Move(tempPath, FilePath, overwrite: true);
        }
        catch
        {
            TryDeleteFile(tempPath);
            throw;
        }
    }

    private static void QuarantineCorruptFile(string filePath)
    {
        try
        {
            if (!File.Exists(filePath)) return;
            var stamp = DateTimeOffset.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);
            var target = $"{filePath}.corrupt.{stamp}";
            File.Move(filePath, target, overwrite: true);
        }
        catch
        {
            // Best-effort quarantine.
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch
        {
            // Best-effort cleanup.
        }
    }
}
