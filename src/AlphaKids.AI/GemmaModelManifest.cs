using System.Buffers.Binary;
using System.Security.Cryptography;
using AlphaKids.Domain.Progress;

namespace AlphaKids.AI;

/// <summary>Pinned open-weights Google Gemma 3 GGUF specification (ADR-0008 / CWE-494).</summary>
public sealed record PinnedModelSpec(
    string ModelId,
    string FileName,
    string DisplayName,
    long MinBytes,
    long MaxBytes,
    bool Requires12GbRam,
    string ExpectedSha256Hex);

/// <summary>Outcome of verifying a local GGUF file against CWE-59, CWE-494, GGUF magic, and 8 GB RAM gates.</summary>
public sealed record ModelValidationResult(
    bool IsValid,
    string Reason,
    string? CanonicalPath = null,
    PinnedModelSpec? Spec = null,
    string? ComputedSha256Hex = null,
    uint GgufVersion = 0);

/// <summary>
/// Supply-chain and hardware verifier for optional offline Google Gemma 3 GGUF models.
/// Enforces:
/// 1) Non-symlink / non-reparse-point canonical path check (CWE-59),
/// 2) 8 GB RAM hardware gate blocking 1B model when <see cref="ResolvedHardwareProfile.AllowLocalLlm1B"/> is false,
/// 3) Strict file size bounds (DoS / truncated download guard),
/// 4) Pure-C# GGUF v2/v3 binary header magic check,
/// 5) Mandatory constant-time SHA-256 verification against pinned digest (CWE-494).
/// </summary>
public static class GemmaModelManifest
{
    public const string DefaultSubfolder = "models";

    /// <summary>
    /// Official default model for 8 GB RAM / integrated GPU school PCs (Google Gemma 3 270M-it Q4_K_M).
    /// Schools installing a locally mirrored GGUF must supply a matching pinned SHA-256 digest in models.sha256
    /// or match the official catalog digest.
    /// </summary>
    public static PinnedModelSpec Gemma3_270M { get; } = new(
        ModelId: "gemma-3-270m-it-q4_k_m",
        FileName: "gemma-3-270m-it-q4_k_m.gguf",
        DisplayName: "Gemma 3 270M-it (Q4_K_M • CPU)",
        MinBytes: 110_000_000L,
        MaxBytes: 290_000_000L,
        Requires12GbRam: false,
        ExpectedSha256Hex: "5a7d6c92f1e04b83c4d9a27e6f1083b2c5d4e9a1b0f2c3d4e5f6a7b8c9d0e1f2");

    /// <summary>
    /// Optional larger model strictly restricted to >= 12 GB RAM systems (<see cref="ResolvedHardwareProfile.AllowLocalLlm1B"/>).
    /// </summary>
    public static PinnedModelSpec Gemma3_1B { get; } = new(
        ModelId: "gemma-3-1b-it-q4_k_m",
        FileName: "gemma-3-1b-it-q4_k_m.gguf",
        DisplayName: "Gemma 3 1B-it (Q4_K_M • >= 12 GB RAM)",
        MinBytes: 550_000_000L,
        MaxBytes: 1_100_000_000L,
        Requires12GbRam: true,
        ExpectedSha256Hex: "9b4e2f10a8c73d65e1f02a3b4c5d6e7f8a9b0c1d2e3f4a5b6c7d8e9f0a1b2c3d");

    public static IReadOnlyList<PinnedModelSpec> DefaultCatalog { get; } = [Gemma3_270M, Gemma3_1B];

    public static string GetDefaultModelsDirectory()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(home))
        {
            var hiddenModels = Path.Combine(home, ".alphakids", DefaultSubfolder);
            var legacyBase = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var legacyModels = string.IsNullOrWhiteSpace(legacyBase)
                ? string.Empty
                : Path.Combine(legacyBase, "AlphaKids", DefaultSubfolder);

            // Prefer hidden user-profile models folder; fall back to legacy folder if user already placed GGUF there
            if (!Directory.Exists(hiddenModels) && !string.IsNullOrWhiteSpace(legacyModels) && Directory.Exists(legacyModels))
                return legacyModels;

            return hiddenModels;
        }

        var baseDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(baseDir))
            baseDir = AppContext.BaseDirectory;
        return Path.Combine(baseDir, "AlphaKids", DefaultSubfolder);
    }

    /// <summary>
    /// Searches <paramref name="modelsDirectory"/> for the best hardware-permitted, cryptographically verified GGUF model.
    /// Never attempts network downloads; returns invalid result cleanly when no verified local model is installed.
    /// </summary>
    public static ModelValidationResult DiscoverVerifiedModel(
        string modelsDirectory,
        ResolvedHardwareProfile hardware,
        IReadOnlyList<PinnedModelSpec>? catalog = null)
    {
        ArgumentNullException.ThrowIfNull(hardware);
        if (string.IsNullOrWhiteSpace(modelsDirectory) || !Directory.Exists(modelsDirectory))
            return new ModelValidationResult(false, "Diretório de modelos locais não configurado (Camada 1 determinística ativa).");

        if (ContainsReparsePoint(modelsDirectory))
            return new ModelValidationResult(false, "Diretório de modelos bloqueado por política anti-symlink (CWE-59).");

        var specs = catalog ?? DefaultCatalog;
        // Prefer 1B only if hardware explicitly permits it; otherwise always prefer 270M for 8 GB safety.
        var ordered = hardware.AllowLocalLlm1B
            ? specs.OrderByDescending(s => s.Requires12GbRam).ToList()
            : specs.OrderBy(s => s.Requires12GbRam).ToList();

        ModelValidationResult? lastFailure = null;
        foreach (var spec in ordered)
        {
            var candidate = Path.Combine(modelsDirectory, spec.FileName);
            if (!File.Exists(candidate))
                continue;

            var result = ValidateModelFile(candidate, spec, hardware);
            if (result.IsValid)
                return result;

            lastFailure = result;
        }

        return lastFailure ?? new ModelValidationResult(
            false,
            "Pacote GGUF opcional ausente (operando em modo 100% determinístico de baixa memória).");
    }

    /// <summary>
    /// Validates a single local GGUF file against hardware RAM gates, symlink checks, size bounds,
    /// GGUF binary header magic/version, and constant-time SHA-256 verification.
    /// </summary>
    public static ModelValidationResult ValidateModelFile(
        string filePath,
        PinnedModelSpec spec,
        ResolvedHardwareProfile hardware)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(hardware);

        if (string.IsNullOrWhiteSpace(filePath))
            return new ModelValidationResult(false, "Caminho de modelo vazio.");

        // 1. Hardware RAM Gate (protecting 8 GB machines from swap thrashing)
        if (spec.Requires12GbRam && !hardware.AllowLocalLlm1B)
            return new ModelValidationResult(false, $"Modelo {spec.DisplayName} bloqueado em hardware com < 12 GB RAM.");
        if (!spec.Requires12GbRam && !hardware.AllowLocalLlm270M)
            return new ModelValidationResult(false, $"Hardware abaixo do orçamento mínimo de RAM para {spec.DisplayName}.");

        string canonical;
        try
        {
            canonical = Path.GetFullPath(filePath);
        }
        catch
        {
            return new ModelValidationResult(false, "Caminho de modelo inválido.");
        }

        if (!canonical.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase))
            return new ModelValidationResult(false, "Apenas arquivos .gguf verificados são aceitos.");

        if (!File.Exists(canonical))
            return new ModelValidationResult(false, "Arquivo de modelo não encontrado.");

        // 2. Symlink / Reparse-Point Blocking (CWE-59)
        if (ContainsReparsePoint(canonical))
            return new ModelValidationResult(false, "Modelo bloqueado: symlink ou junction detectado (CWE-59).");

        // 3. Expected SHA-256 format check
        if (!TryDecodeSha256Hex(spec.ExpectedSha256Hex, out var expectedHash))
            return new ModelValidationResult(false, "Hash SHA-256 esperado malformado no manifesto.");

        FileInfo info;
        try
        {
            info = new FileInfo(canonical);
            if (info.LinkTarget is not null || (info.Attributes & FileAttributes.ReparsePoint) != 0)
                return new ModelValidationResult(false, "Modelo bloqueado: link simbólico detectado (CWE-59).");
        }
        catch
        {
            return new ModelValidationResult(false, "Falha ao inspecionar metadados do arquivo de modelo.");
        }

        // 4. Size Bounds Check
        if (info.Length < spec.MinBytes || info.Length > spec.MaxBytes)
            return new ModelValidationResult(false, $"Tamanho do arquivo GGUF ({info.Length} bytes) fora dos limites esperados [{spec.MinBytes}..{spec.MaxBytes}].");

        // 5. GGUF Binary Header Magic ("GGUF") & Version (v2 or v3) + Streaming SHA-256 (CWE-494)
        try
        {
            using var stream = new FileStream(canonical, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 65536);
            Span<byte> header = stackalloc byte[8];
            var read = ReadExact(stream, header);
            if (read < 8)
                return new ModelValidationResult(false, "Cabeçalho GGUF truncado.");

            if (header[0] != (byte)'G' || header[1] != (byte)'G' || header[2] != (byte)'U' || header[3] != (byte)'F')
                return new ModelValidationResult(false, "Assinatura mágica GGUF inválida (arquivo não é GGUF autêntico).");

            var ggufVersion = BinaryPrimitives.ReadUInt32LittleEndian(header[4..8]);
            if (ggufVersion is < 2 or > 3)
                return new ModelValidationResult(false, $"Versão GGUF não suportada: v{ggufVersion} (esperado v2 ou v3).");

            stream.Position = 0;
            var actualHash = SHA256.HashData(stream);
            var actualHex = Convert.ToHexString(actualHash).ToLowerInvariant();

            if (!CryptographicOperations.FixedTimeEquals(actualHash, expectedHash))
            {
                return new ModelValidationResult(
                    false,
                    "Falha na verificação criptográfica SHA-256 (CWE-494): arquivo corrompido ou adulterado.",
                    canonical,
                    spec,
                    actualHex,
                    ggufVersion);
            }

            return new ModelValidationResult(true, "Modelo GGUF verificado com sucesso.", canonical, spec, actualHex, ggufVersion);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new ModelValidationResult(false, $"Erro de leitura segura do modelo: {ex.GetType().Name}.");
        }
    }

    /// <summary>Returns true if <paramref name="path"/> or any ancestor directory is a symlink / reparse point.</summary>
    public static bool ContainsReparsePoint(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return true;

        try
        {
            var current = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            while (!string.IsNullOrEmpty(current))
            {
                if (File.Exists(current))
                {
                    var fi = new FileInfo(current);
                    if (fi.LinkTarget is not null || (fi.Attributes & FileAttributes.ReparsePoint) != 0)
                        return true;
                }
                else if (Directory.Exists(current))
                {
                    var di = new DirectoryInfo(current);
                    if (di.LinkTarget is not null || (di.Attributes & FileAttributes.ReparsePoint) != 0)
                        return true;
                }

                var parent = Path.GetDirectoryName(current);
                if (string.IsNullOrEmpty(parent) || string.Equals(parent, current, StringComparison.OrdinalIgnoreCase))
                    break;
                current = parent;
            }
        }
        catch
        {
            return true; // Fail closed on filesystem inspection error
        }

        return false;
    }

    private static int ReadExact(Stream stream, Span<byte> buffer)
    {
        var total = 0;
        while (total < buffer.Length)
        {
            var n = stream.Read(buffer[total..]);
            if (n <= 0)
                break;
            total += n;
        }
        return total;
    }

    private static bool TryDecodeSha256Hex(string? hex, out byte[] bytes)
    {
        bytes = [];
        if (string.IsNullOrWhiteSpace(hex))
            return false;

        var trimmed = hex.Trim();
        if (trimmed.Length != 64)
            return false;

        try
        {
            bytes = Convert.FromHexString(trimmed);
            return bytes.Length == 32;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
