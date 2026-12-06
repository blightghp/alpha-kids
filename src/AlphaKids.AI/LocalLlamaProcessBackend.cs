using System.Diagnostics;
using System.Text;

namespace AlphaKids.AI;

/// <summary>Hard resource and timing limits for local offline GGUF execution (ADR-0008).</summary>
public sealed record LocalLlmInferenceOptions(
    int ContextSize = 512,
    int MaxPredictTokens = 96,
    int Threads = 2,
    int GpuLayerCount = 0,
    int TimeoutMs = 2500);

/// <summary>Abstraction over an optional local GGUF inference engine (enables deterministic security/timeout unit testing).</summary>
public interface ILocalLlmRuntime : IDisposable
{
    bool IsAvailable { get; }
    bool IsLoaded { get; }
    string RuntimeName { get; }

    Task<string?> CompleteAsync(
        string verifiedModelPath,
        string prompt,
        LocalLlmInferenceOptions options,
        CancellationToken ct = default);

    void Unload();
}

/// <summary>
/// Crash-isolated optional local GGUF runner invoking a verified local <c>llama-completion.exe</c> / <c>llama-cli.exe</c>
/// placed inside the user's <c>%LOCALAPPDATA%\AlphaKids\models</c> folder.
/// Zero native NuGet bloat inside <c>AlphaKids.exe</c>, zero shell execution (<c>UseShellExecute = false</c>,
/// <c>ArgumentList</c> only — CWE-78), <see cref="ProcessPriorityClass.BelowNormal"/> so 60 FPS audio/rendering never stutters,
/// hard 2.5 s timeout, and strict stdout cap (4 KB — CWE-400).
/// </summary>
public sealed class LocalLlamaProcessBackend : ILocalLlmRuntime
{
    private const int MaxStdoutChars = 4096;
    private static readonly string[] AllowedExecutableNames = ["llama-completion.exe", "llama-cli.exe", "llama-completion", "llama-cli"];

    private readonly string _modelsDirectory;
    private readonly object _gate = new();
    private Process? _activeProcess;
    private volatile bool _isLoaded;
    private bool _disposed;

    public LocalLlamaProcessBackend(string? modelsDirectory = null)
    {
        _modelsDirectory = string.IsNullOrWhiteSpace(modelsDirectory)
            ? GemmaModelManifest.GetDefaultModelsDirectory()
            : modelsDirectory;
    }

    public bool IsAvailable => TryFindVerifiedRunnerPath(out _);
    public bool IsLoaded => _isLoaded;
    public string RuntimeName => "llama.cpp local (isolado • CPU)";

    public async Task<string?> CompleteAsync(
        string verifiedModelPath,
        string prompt,
        LocalLlmInferenceOptions options,
        CancellationToken ct = default)
    {
        if (_disposed || string.IsNullOrWhiteSpace(verifiedModelPath) || string.IsNullOrWhiteSpace(prompt))
            return null;

        if (!TryFindVerifiedRunnerPath(out var runnerPath))
            return null;

        if (GemmaModelManifest.ContainsReparsePoint(verifiedModelPath))
            return null;

        var safeCtx = Math.Clamp(options.ContextSize, 128, 512);
        var safeTokens = Math.Clamp(options.MaxPredictTokens, 16, 96);
        var safeThreads = Math.Clamp(options.Threads, 1, 4);
        var safeGpuLayers = Math.Clamp(options.GpuLayerCount, 0, 0); // Strict CPU-only on iGPU (zero VRAM contention)
        var safeTimeoutMs = Math.Clamp(options.TimeoutMs, 250, 2500);

        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        linkedCts.CancelAfter(safeTimeoutMs);

        var psi = new ProcessStartInfo
        {
            FileName = runnerPath,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = _modelsDirectory,
        };

        // Strict ArgumentList only — never shell-concatenated (CWE-78)
        psi.ArgumentList.Add("-m");
        psi.ArgumentList.Add(verifiedModelPath);
        psi.ArgumentList.Add("-p");
        psi.ArgumentList.Add(prompt);
        psi.ArgumentList.Add("--ctx-size");
        psi.ArgumentList.Add(safeCtx.ToString(System.Globalization.CultureInfo.InvariantCulture));
        psi.ArgumentList.Add("-n");
        psi.ArgumentList.Add(safeTokens.ToString(System.Globalization.CultureInfo.InvariantCulture));
        psi.ArgumentList.Add("-t");
        psi.ArgumentList.Add(safeThreads.ToString(System.Globalization.CultureInfo.InvariantCulture));
        psi.ArgumentList.Add("--n-gpu-layers");
        psi.ArgumentList.Add(safeGpuLayers.ToString(System.Globalization.CultureInfo.InvariantCulture));
        psi.ArgumentList.Add("--temp");
        psi.ArgumentList.Add("0.35");
        psi.ArgumentList.Add("--no-display-prompt");

        Process? proc = null;
        try
        {
            proc = Process.Start(psi);
            if (proc is null)
                return null;

            lock (_gate)
            {
                _activeProcess = proc;
                _isLoaded = true;
            }

            try
            {
                proc.PriorityClass = ProcessPriorityClass.BelowNormal;
            }
            catch
            {
                // Ignore if process already exited or OS restricts priority adjustment.
            }

            var output = await ReadBoundedAsync(proc.StandardOutput, MaxStdoutChars, linkedCts.Token).ConfigureAwait(false);
            await proc.WaitForExitAsync(linkedCts.Token).ConfigureAwait(false);

            return proc.ExitCode == 0 ? output : null;
        }
        catch
        {
            TryKillProcess(proc);
            return null;
        }
        finally
        {
            lock (_gate)
            {
                if (ReferenceEquals(_activeProcess, proc))
                    _activeProcess = null;
            }

            proc?.Dispose();
        }
    }

    public void Unload()
    {
        Process? toKill;
        lock (_gate)
        {
            toKill = _activeProcess;
            _activeProcess = null;
            _isLoaded = false;
        }

        TryKillProcess(toKill);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        Unload();
    }

    private bool TryFindVerifiedRunnerPath(out string canonicalPath)
    {
        canonicalPath = string.Empty;
        if (string.IsNullOrWhiteSpace(_modelsDirectory) || !Directory.Exists(_modelsDirectory))
            return false;

        if (GemmaModelManifest.ContainsReparsePoint(_modelsDirectory))
            return false;

        foreach (var name in AllowedExecutableNames)
        {
            var full = Path.Combine(_modelsDirectory, name);
            if (!File.Exists(full))
                continue;

            if (GemmaModelManifest.ContainsReparsePoint(full))
                continue;

            canonicalPath = Path.GetFullPath(full);
            return true;
        }

        return false;
    }

    private static async Task<string> ReadBoundedAsync(StreamReader reader, int maxChars, CancellationToken ct)
    {
        var sb = new StringBuilder(256);
        var buf = new char[256];
        while (sb.Length < maxChars)
        {
            var remaining = Math.Min(buf.Length, maxChars - sb.Length);
            var read = await reader.ReadAsync(buf.AsMemory(0, remaining), ct).ConfigureAwait(false);
            if (read <= 0)
                break;

            sb.Append(buf, 0, read);
        }

        return sb.ToString();
    }

    private static void TryKillProcess(Process? proc)
    {
        if (proc is null)
            return;

        try
        {
            if (!proc.HasExited)
                proc.Kill(entireProcessTree: true);
        }
        catch
        {
            // Ignore race if process exited concurrently.
        }
    }
}
