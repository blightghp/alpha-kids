using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AlphaKids.Domain.Progress;
using AlphaKids.Infrastructure.Diagnostics;
using AlphaKids.Infrastructure.Persistence;

namespace AlphaKids.Infrastructure.Speech;

/// <summary>Validation status for an optional local offline Piper ONNX pt-BR neural voice pack.</summary>
public sealed record PiperOnnxStatus(
    bool IsAvailable,
    string VoicesDirectory,
    int DistinctModelCount,
    string ActiveModelsSummary,
    string? DiagnosticReason);

/// <summary>
/// Layer 2 offline neural pt-BR voice backend powered by optional local Piper ONNX models
/// placed under <c>%USERPROFILE%\.alphakids\models\voices\</c> (Stage P-02 / ADR-0012).
/// Follows the exact same AppSec hardening policy as <c>LocalLlamaProcessBackend</c>:
/// anti-symlink verification (CWE-59), optional SHA-256 manifest verification (CWE-494),
/// <c>UseShellExecute = false</c> + <c>ArgumentList</c> (CWE-78), <c>BelowNormal</c> priority,
/// 3 s timeout, and strict 2 MB PCM output cap (CWE-400).
/// </summary>
public sealed class PiperOnnxVoiceBackend : IVoiceSynthesizerBackend
{
    public const long MaxModelBytes = 250L * 1024 * 1024;
    public const int MaxOutputWavBytes = 2 * 1024 * 1024;
    public const int TimeoutMs = 3_000;

    private readonly object _sync = new();
    private readonly string _voicesDir;
    private readonly string? _piperExePath;
    private readonly Dictionary<VoicePersona, PiperVoiceEntry> _personaModels = [];
    private readonly HashSet<VoicePersona> _distinctPersonas = [];
    private bool _disposed;

    public PiperOnnxVoiceBackend(string? dataRoot = null, string? voicesDirOverride = null)
    {
        _voicesDir = !string.IsNullOrWhiteSpace(voicesDirOverride)
            ? Path.GetFullPath(voicesDirOverride)
            : Path.Combine(UserDataPaths.GetModelsDirectory(dataRoot), "voices");

        Status = ProbeLocalInstallation(out _piperExePath);
        IsAvailable = Status.IsAvailable;
    }

    public bool IsAvailable { get; }

    public string BackendName => "Voz Neural Offline (Piper ONNX)";

    public PiperOnnxStatus Status { get; }

    public bool HasDistinctVoiceFor(VoicePersona persona) =>
        IsAvailable && _distinctPersonas.Contains(persona);

    public string GetVoiceDisplayName(VoicePersona persona)
    {
        var desc = VoicePersonaCatalog.Get(persona);
        return _personaModels.TryGetValue(persona, out var entry)
            ? $"{desc.DisplayName} (ONNX: {entry.DisplayLabel})"
            : desc.DisplayName;
    }

    public SynthesizedWav? Synthesize(string text, VoicePersona persona, SpeechSpeed speed)
    {
        if (!IsAvailable || _disposed || string.IsNullOrWhiteSpace(_piperExePath) || string.IsNullOrWhiteSpace(text))
            return null;

        if (!_personaModels.TryGetValue(persona, out var model))
            return null;

        var clean = SsmlProsodyBuilder.PreprocessForSpeech(text);
        if (clean.Length == 0)
            return null;

        // Piper uses length_scale = 1 / speaking_rate (so 1.00x Normal => 1.00 length scale!)
        var rate = VoicePersonaCatalog.ComputeEffectiveRate(persona, speed);
        var lengthScale = Math.Clamp(1.0f / MathF.Max(0.5f, rate), 0.78f, 1.25f);

        lock (_sync)
        {
            if (_disposed)
                return null;

            Process? proc = null;
            try
            {
                if (CrashFlightRecorder.ContainsReparsePoint(_piperExePath) || CrashFlightRecorder.ContainsReparsePoint(model.OnnxPath))
                    return null;

                var psi = new ProcessStartInfo(_piperExePath)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
                };

                psi.ArgumentList.Add("--model");
                psi.ArgumentList.Add(model.OnnxPath);
                if (!string.IsNullOrWhiteSpace(model.ConfigPath))
                {
                    psi.ArgumentList.Add("--config");
                    psi.ArgumentList.Add(model.ConfigPath);
                }

                psi.ArgumentList.Add("--length_scale");
                psi.ArgumentList.Add(lengthScale.ToString("0.00", CultureInfo.InvariantCulture));
                psi.ArgumentList.Add("--output_raw");

                proc = Process.Start(psi);
                if (proc is null)
                    return null;

                try
                {
                    proc.PriorityClass = ProcessPriorityClass.BelowNormal;
                }
                catch
                {
                    // Non-fatal if OS restricts process priority changes.
                }

                proc.StandardInput.WriteLine(clean);
                proc.StandardInput.Flush();
                proc.StandardInput.Close();

                using var ms = new MemoryStream(32_768);
                var buf = new byte[8192];
                var readTask = Task.Run(() =>
                {
                    int n;
                    while ((n = proc.StandardOutput.BaseStream.Read(buf, 0, buf.Length)) > 0)
                    {
                        if (ms.Length + n > MaxOutputWavBytes)
                            break;
                        ms.Write(buf, 0, n);
                    }
                });

                if (!proc.WaitForExit(TimeoutMs))
                {
                    try { proc.Kill(entireProcessTree: true); } catch { }
                    return null;
                }

                readTask.Wait(500);
                if (proc.ExitCode != 0 || ms.Length < 64)
                    return null;

                var rawPcm = ms.ToArray();
                var sampleCount = rawPcm.Length / 2;
                if (sampleCount == 0)
                    return null;

                var samples = new short[sampleCount];
                Buffer.BlockCopy(rawPcm, 0, samples, 0, sampleCount * 2);
                var wav = VoiceProsodyDsp.EncodePcm16MonoWav(samples, model.SampleRate);
                return new SynthesizedWav(wav, GetVoiceDisplayName(persona));
            }
            catch
            {
                return null;
            }
            finally
            {
                try { proc?.Dispose(); } catch { }
            }
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            _disposed = true;
        }
    }

    private PiperOnnxStatus ProbeLocalInstallation(out string? exePath)
    {
        exePath = null;
        try
        {
            if (!Directory.Exists(_voicesDir) || CrashFlightRecorder.ContainsReparsePoint(_voicesDir))
                return new PiperOnnxStatus(false, _voicesDir, 0, "(nenhum pacote ONNX instalado)", "Pasta de vozes ausente.");

            var candidateExe = Path.Combine(_voicesDir, "piper.exe");
            if (!File.Exists(candidateExe))
                return new PiperOnnxStatus(false, _voicesDir, 0, "(motor piper.exe opcional ausente)", "piper.exe não encontrado.");

            var exeInfo = new FileInfo(candidateExe);
            if ((exeInfo.Attributes & FileAttributes.ReparsePoint) != 0)
                return new PiperOnnxStatus(false, _voicesDir, 0, "(bloqueado por política anti-symlink)", "Symlink rejeitado.");

            var discovered = DiscoverValidatedModels(_voicesDir);
            if (discovered.Count == 0)
                return new PiperOnnxStatus(false, _voicesDir, 0, "(nenhum modelo .onnx pt-BR validado)", "Nenhum .onnx válido encontrado.");

            // Assign genuinely distinct ONNX models to personas without duplicating the same model across personas
            var femaleModels = discovered.Where(m => !m.IsMale).ToList();
            var maleModels = discovered.Where(m => m.IsMale).ToList();

            var usedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var lala = femaleModels.FirstOrDefault() ?? discovered[0];
            _personaModels[VoicePersona.LalaJovem] = lala;
            _distinctPersonas.Add(VoicePersona.LalaJovem);
            usedPaths.Add(lala.OnnxPath);

            var lucas = maleModels.FirstOrDefault(m => !usedPaths.Contains(m.OnnxPath));
            if (lucas is not null)
            {
                _personaModels[VoicePersona.LucasJovem] = lucas;
                _distinctPersonas.Add(VoicePersona.LucasJovem);
                usedPaths.Add(lucas.OnnxPath);
            }

            var bia = femaleModels.FirstOrDefault(m => !usedPaths.Contains(m.OnnxPath));
            if (bia is not null)
            {
                _personaModels[VoicePersona.BiaSuave] = bia;
                _distinctPersonas.Add(VoicePersona.BiaSuave);
                usedPaths.Add(bia.OnnxPath);
            }

            exePath = candidateExe;
            var summary = string.Join(", ", _personaModels.Values.Select(v => v.DisplayLabel).Distinct());
            return new PiperOnnxStatus(true, _voicesDir, _distinctPersonas.Count, summary, null);
        }
        catch
        {
            return new PiperOnnxStatus(false, _voicesDir, 0, "(indisponível)", "Erro ao verificar pasta de vozes.");
        }
    }

    private static List<PiperVoiceEntry> DiscoverValidatedModels(string voicesDir)
    {
        var expectedHashes = TryReadExpectedSha256Manifest(Path.Combine(voicesDir, "voices_manifest.sha256"));
        var models = new List<PiperVoiceEntry>();

        foreach (var onnxPath in Directory.EnumerateFiles(voicesDir, "*.onnx", SearchOption.TopDirectoryOnly))
        {
            try
            {
                var fi = new FileInfo(onnxPath);
                if ((fi.Attributes & FileAttributes.ReparsePoint) != 0 || fi.Length < 1024 || fi.Length > MaxModelBytes)
                    continue;

                var fileName = fi.Name;
                if (expectedHashes.TryGetValue(fileName, out var expectedHex))
                {
                    var actualHex = ComputeSha256Hex(onnxPath);
                    if (!CryptographicOperations.FixedTimeEquals(
                            Encoding.ASCII.GetBytes(actualHex),
                            Encoding.ASCII.GetBytes(expectedHex)))
                    {
                        continue; // Reject tampered or corrupted ONNX model (CWE-494)
                    }
                }

                var cfgPath = onnxPath + ".json";
                var sampleRate = 22_050;
                if (File.Exists(cfgPath) && (File.GetAttributes(cfgPath) & FileAttributes.ReparsePoint) == 0)
                {
                    sampleRate = TryReadSampleRate(cfgPath);
                }
                else
                {
                    cfgPath = string.Empty;
                }

                var stem = Path.GetFileNameWithoutExtension(fileName);
                var isMale = stem.Contains("faber", StringComparison.OrdinalIgnoreCase)
                    || stem.Contains("edresson", StringComparison.OrdinalIgnoreCase)
                    || stem.Contains("lucas", StringComparison.OrdinalIgnoreCase)
                    || stem.Contains("male", StringComparison.OrdinalIgnoreCase)
                    || stem.Contains("masc", StringComparison.OrdinalIgnoreCase);

                models.Add(new PiperVoiceEntry(stem, onnxPath, cfgPath, sampleRate, isMale));
            }
            catch
            {
                // Ignore invalid model file.
            }
        }

        return models;
    }

    private static int TryReadSampleRate(string configJsonPath)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(configJsonPath));
            if (doc.RootElement.TryGetProperty("audio", out var audio)
                && audio.TryGetProperty("sample_rate", out var sr)
                && sr.TryGetInt32(out var val)
                && val is >= 8000 and <= 48000)
            {
                return val;
            }
        }
        catch
        {
            // Fall back to standard Piper 22,050 Hz.
        }

        return 22_050;
    }

    private static Dictionary<string, string> TryReadExpectedSha256Manifest(string manifestPath)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (!File.Exists(manifestPath) || (File.GetAttributes(manifestPath) & FileAttributes.ReparsePoint) != 0)
                return map;

            foreach (var rawLine in File.ReadLines(manifestPath))
            {
                var line = rawLine.Trim();
                if (line.Length < 66 || line.StartsWith('#')) continue;
                var parts = line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2 && parts[0].Length == 64)
                    map[Path.GetFileName(parts[1])] = parts[0].ToLowerInvariant();
            }
        }
        catch
        {
            // Optional manifest file.
        }

        return map;
    }

    private static string ComputeSha256Hex(string filePath)
    {
        using var fs = File.OpenRead(filePath);
        return Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
    }

    private sealed record PiperVoiceEntry(
        string DisplayLabel,
        string OnnxPath,
        string ConfigPath,
        int SampleRate,
        bool IsMale);
}
