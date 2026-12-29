using System.Globalization;
using System.Numerics;
using AlphaKids.Domain.Exercises;

namespace AlphaKids.Game.Core;

/// <summary>
/// Command-line options (developer &amp; QA tooling).
/// <code>
/// AlphaKids.exe                                   normal game
/// --minigame WordBuild [--difficulty 3]          minigame harness with sample exercises (any ExerciseType)
/// --scene gallery                                art gallery (icons, mascot, backgrounds)
/// --screenshot out.png --frames 90[,180,...]     capture the frame(s) and exit (one file per frame: out_90.png)
/// --click 640,400@60                             simulated click at virtual (x,y) on frame 60 (repeatable)
/// --hidden                                       hidden window (for automated screenshots)
/// --dev-services                                 force in-memory demo services (no persistence)
/// --seed 42                                      deterministic randomness
/// --perf                                         show live Stage 2/6 performance &amp; memory telemetry HUD (F3 toggles)
/// --quality auto|low|medium|high|ultra|eco       override graphics tier for deterministic QA benchmarking
/// --theme praia|floresta|arraial|rio|folclore    override preferred scenic biome for splash/menu QA
/// --toon                                         no-op (visual Toon 2D é o caminho único padrão desde TA-23/TA-24)
/// --bench-json [out.json]                        measure real frame times of the main scenes per profile (hidden window)
/// --bench-headless                               with --bench-json: only the resource budgets, no window/GPU, no frame times
/// --bench-frames 600 / --bench-warmup 120        measured and discarded frames per scene
/// --bench-visible                                with --bench-json: show the measurement window
/// --classic                                      aposentado em v0.4.0-alpha.6 (ignorado silenciosamente por compatibilidade)
/// </code>
/// In screenshot mode the game runs with a fixed timestep of 1/60 s.
/// </summary>
public sealed class LaunchOptions
{
    public ExerciseType? MiniGame { get; private set; }

    /// <summary>Valor de <c>--minigame</c> que não é um minijogo; o <c>--bench-json</c> recusa em vez de ignorar.</summary>
    public string? UnknownMiniGame { get; private set; }

    public int Difficulty { get; private set; } = 1;
    public string? SceneName { get; private set; }
    public string? ScreenshotPath { get; private set; }
    public List<int> ScreenshotFrames { get; } = [];
    public List<(Vector2 Position, int Frame)> Clicks { get; } = [];
    public bool Hidden { get; private set; }
    public bool DevServices { get; private set; }
    public int? Seed { get; private set; }
    public bool ShowPerfHud { get; private set; }
    public bool GoldenReplay { get; private set; }
    public bool BenchJson { get; private set; }
    public string? BenchJsonOutputPath { get; private set; }
    public bool BenchHeadless { get; private set; }
    public bool BenchVisible { get; private set; }
    public int BenchFrames { get; private set; } = DefaultBenchFrames;
    public int BenchWarmupFrames { get; private set; } = DefaultBenchWarmupFrames;

    /// <summary>10 s de jogo por cena com o passo fixo de 1/60 s.</summary>
    public const int DefaultBenchFrames = 600;

    /// <summary>2 s para a transição e a carga de atlas antes de medir.</summary>
    public const int DefaultBenchWarmupFrames = 120;

    /// <summary><c>--bench-json</c> medindo quadros numa janela (tudo menos <c>--bench-headless</c>).</summary>
    public bool IsBenchmarkMeasurement => BenchJson && !BenchHeadless;
    public string? SimulatedUpdateVersion { get; private set; }
    public Domain.Progress.GraphicsQualityTier? QualityOverride { get; private set; }
    public Domain.Worlds.WorldTheme? ThemeOverride { get; private set; }

    /// <summary>
    /// Visual Toon 2D consolidado como caminho único padrão em <c>v0.4.0-alpha.6</c> (TA-23 → TA-24 / ADR-0027):
    /// transições de íris com corte calmo no Modo de Conforto Visual e pílula de legenda no estilo Zona A.
    /// A flag transitória <c>--classic</c> foi aposentada; o fallback vetorial automático permanece intacto sem arte privada.
    /// </summary>
    public bool ToonPreview => true;

    public bool IsScreenshotMode => !BenchJson && ScreenshotPath is not null && ScreenshotFrames.Count > 0;

    public static LaunchOptions Parse(string[] args)
    {
        var o = new LaunchOptions();
        if (args is null) return o;

        for (var i = 0; i < args.Length; i++)
        {
            var a = args[i];
            string Next() => i + 1 < args.Length ? args[++i] : "";
            switch (a)
            {
                case "--minigame":
                    var miniGame = Next();
                    if (Enum.TryParse<ExerciseType>(miniGame, ignoreCase: true, out var parsedType) && Enum.IsDefined(parsedType))
                        o.MiniGame = parsedType;
                    else
                        o.UnknownMiniGame = miniGame;
                    break;
                case "--difficulty":
                    if (int.TryParse(Next(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var diff))
                        o.Difficulty = Math.Clamp(diff, 1, 5);
                    break;
                case "--scene":
                    var scene = Next().Trim();
                    if (scene.Length > 0 && scene.Length <= 48)
                        o.SceneName = scene;
                    break;
                case "--screenshot":
                    if (TryValidateSafeScreenshotPath(Next(), out var safeShot))
                        o.ScreenshotPath = safeShot;
                    break;
                case "--frames":
                    foreach (var token in Next().Split(',', StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out var frame)
                            && frame is >= 0 and <= 36_000)
                        {
                            o.ScreenshotFrames.Add(frame);
                        }
                    }

                    break;
                case "--click":
                {
                    // x,y@frame
                    var spec = Next();
                    var at = spec.Split('@');
                    if (at.Length == 2)
                    {
                        var xy = at[0].Split(',');
                        if (xy.Length == 2
                            && float.TryParse(xy[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var cx)
                            && float.TryParse(xy[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var cy)
                            && float.IsFinite(cx)
                            && float.IsFinite(cy)
                            && int.TryParse(at[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var frame)
                            && frame is >= 0 and <= 36_000)
                        {
                            o.Clicks.Add((new Vector2(cx, cy), frame));
                        }
                    }

                    break;
                }

                case "--hidden":
                    o.Hidden = true;
                    break;
                case "--toon":
                case "--classic":
                    // TA-23 → TA-24: Toon 2D é o único caminho padrão; flags legadas são ignoradas sem erro para não quebrar scripts.
                    break;
                case "--dev":
                case "--dev-services":
                    o.DevServices = true;
                    break;
                case "--seed":
                    if (int.TryParse(Next(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var seed))
                        o.Seed = seed;
                    break;
                case "--perf":
                    o.ShowPerfHud = true;
                    break;
                case "--golden-replay":
                    o.GoldenReplay = true;
                    break;
                case "--bench-json":
                    o.BenchJson = true;
                    if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    {
                        var candidate = Next();
                        if (TryValidateSafeOutputPath(candidate, ".json", out var safeJson))
                            o.BenchJsonOutputPath = safeJson;
                    }

                    break;
                case "--bench-headless":
                    o.BenchHeadless = true;
                    break;
                case "--bench-visible":
                    o.BenchVisible = true;
                    break;
                case "--bench-frames":
                    if (int.TryParse(Next(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var benchFrames))
                        o.BenchFrames = Math.Clamp(benchFrames, 60, 36_000);
                    break;
                case "--bench-warmup":
                    if (int.TryParse(Next(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var warmup))
                        o.BenchWarmupFrames = Math.Clamp(warmup, 0, 3_600);
                    break;
                case "--simulate-update":
                    var ver = Next().Trim();
                    if (ver.Length is >= 3 and <= 24)
                        o.SimulatedUpdateVersion = ver;
                    break;
                case "--quality":
                    if (TryParseQualityTier(Next(), out var q))
                        o.QualityOverride = q;
                    break;
                case "--theme":
                    if (Enum.TryParse<Domain.Worlds.WorldTheme>(Next(), ignoreCase: true, out var theme))
                        o.ThemeOverride = theme;
                    break;
            }
        }

        o.ScreenshotFrames.Sort();
        if (o.IsBenchmarkMeasurement)
        {
            // A medição nunca toca em perfis, registro ou rede do usuário e não abre janela por cima do trabalho dele
            o.DevServices = true;
            o.Hidden = !o.BenchVisible;
        }

        return o;
    }

    private static bool TryParseQualityTier(string raw, out Domain.Progress.GraphicsQualityTier tier)
    {
        switch ((raw ?? string.Empty).Trim().ToLowerInvariant())
        {
            case "auto" or "automatico" or "automático":
                tier = Domain.Progress.GraphicsQualityTier.Auto;
                return true;
            case "low" or "baixo":
                tier = Domain.Progress.GraphicsQualityTier.Low;
                return true;
            case "eco" or "medium" or "medio" or "médio":
                tier = Domain.Progress.GraphicsQualityTier.Medium;
                return true;
            case "high" or "alto" or "alta":
                tier = Domain.Progress.GraphicsQualityTier.High;
                return true;
            case "ultra" or "veryhigh" or "very_high" or "muitoalto" or "muito_alto":
                tier = Domain.Progress.GraphicsQualityTier.Ultra;
                return true;
            default:
                tier = Domain.Progress.GraphicsQualityTier.Auto;
                return false;
        }
    }

    private static readonly HashSet<string> ReservedWindowsNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    /// <summary>
    /// Validates CLI screenshot output path against UNC/NTLM leakage, Windows device prefixes,
    /// reserved device filenames, control chars, and symlinks (SEC-11 / CWE-22 / CWE-40 / CWE-59).
    /// </summary>
    internal static bool TryValidateSafeScreenshotPath(string raw, out string safePath) =>
        TryValidateSafeOutputPath(raw, ".png", out safePath);

    /// <summary>
    /// Validates CLI output path (<c>.png</c> / <c>.json</c>) against UNC/NTLM leakage, Windows device prefixes,
    /// reserved device filenames, control chars, and symlinks (SEC-11 / CWE-22 / CWE-40 / CWE-59).
    /// </summary>
    internal static bool TryValidateSafeOutputPath(string raw, string requiredExtension, out string safePath)
    {
        safePath = "";
        if (string.IsNullOrWhiteSpace(raw)) return false;

        var trimmed = raw.Trim();
        if (trimmed.Length > 240 || !trimmed.EndsWith(requiredExtension, StringComparison.OrdinalIgnoreCase))
            return false;

        // Block UNC network shares (\\server\share — prevents SMB/NTLM hash leak on Windows) and device paths (\\?\, \\.\)
        if (trimmed.StartsWith(@"\\", StringComparison.Ordinal) || trimmed.StartsWith("//", StringComparison.Ordinal))
            return false;

        foreach (var ch in trimmed)
        {
            if (char.IsControl(ch)) return false;
        }

        string full;
        try
        {
            full = Path.GetFullPath(trimmed);
        }
        catch
        {
            return false;
        }

        if (full.StartsWith(@"\\", StringComparison.Ordinal))
            return false;

        // Reject NTFS Alternate Data Streams (colon after drive letter, e.g. C:\foo\out.json:ads)
        if (full.IndexOf(':', 2) >= 0)
            return false;

        var fileName = Path.GetFileName(full);
        var firstSegment = fileName.Split('.')[0].TrimEnd();
        var baseName = Path.GetFileNameWithoutExtension(full).TrimEnd();
        if (string.IsNullOrWhiteSpace(baseName)
            || ReservedWindowsNames.Contains(baseName)
            || ReservedWindowsNames.Contains(firstSegment))
        {
            return false;
        }

        // Reject symlink / reparse point on target (including dangling links) or any existing ancestor directory (CWE-59)
        try
        {
            var fileInfo = new FileInfo(full);
            if (fileInfo.LinkTarget is not null
                || (fileInfo.Exists && (fileInfo.Attributes & FileAttributes.ReparsePoint) != 0))
            {
                return false;
            }

            var cursor = Path.GetDirectoryName(full);
            while (!string.IsNullOrEmpty(cursor))
            {
                var dirInfo = new DirectoryInfo(cursor);
                if (dirInfo.LinkTarget is not null
                    || (dirInfo.Exists && (dirInfo.Attributes & FileAttributes.ReparsePoint) != 0))
                {
                    return false;
                }

                var parent = Path.GetDirectoryName(cursor);
                if (string.Equals(parent, cursor, StringComparison.Ordinal))
                    break;
                cursor = parent;
            }
        }
        catch
        {
            return false;
        }

        safePath = full;
        return true;
    }
}
