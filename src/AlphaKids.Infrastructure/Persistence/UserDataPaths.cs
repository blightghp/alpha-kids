namespace AlphaKids.Infrastructure.Persistence;

/// <summary>
/// Centralizes Alpha Kids user-profile hidden storage (<c>%USERPROFILE%\.alphakids</c>) and
/// Windows temporary runtime storage (<c>%TEMP%\AlphaKids</c>), with safe one-time transparent
/// migration from legacy <c>%LOCALAPPDATA%\AlphaKids</c> profiles so no child's progress is ever lost.
/// </summary>
public static class UserDataPaths
{
    public const string HiddenFolderName = ".alphakids";
    public const string LegacyFolderName = "AlphaKids";
    public const string TempFolderName = "AlphaKids";

    /// <summary>Returns the canonical hidden user data folder inside the current user's profile (<c>%USERPROFILE%\.alphakids</c>).</summary>
    public static string GetDefaultHiddenDataRoot()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(home))
            return Path.Combine(home, HiddenFolderName);

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(localAppData))
            return Path.Combine(localAppData, LegacyFolderName);

        return Path.Combine(AppContext.BaseDirectory, HiddenFolderName);
    }

    /// <summary>Returns the legacy v1.x data folder (<c>%LOCALAPPDATA%\AlphaKids</c>).</summary>
    public static string GetLegacyLocalAppDataRoot()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return string.IsNullOrWhiteSpace(localAppData) ? string.Empty : Path.Combine(localAppData, LegacyFolderName);
    }

    /// <summary>Returns the dedicated Alpha Kids Windows Temp directory (<c>%TEMP%\AlphaKids</c>).</summary>
    public static string GetTempDirectory() =>
        Path.Combine(Path.GetTempPath(), TempFolderName);

    /// <summary>Returns the models directory inside the hidden user data folder (<c>%USERPROFILE%\.alphakids\models</c>).</summary>
    public static string GetModelsDirectory(string? dataRoot = null) =>
        Path.Combine(string.IsNullOrWhiteSpace(dataRoot) ? GetDefaultHiddenDataRoot() : dataRoot, "models");

    /// <summary>Returns the zero-PII diagnostic crash-log directory (<c>%USERPROFILE%\.alphakids\logs</c>).</summary>
    public static string GetLogsDirectory(string? dataRoot = null) =>
        Path.Combine(string.IsNullOrWhiteSpace(dataRoot) ? GetDefaultHiddenDataRoot() : dataRoot, "logs");

    /// <summary>
    /// Ensures the hidden user data root exists, marks it with <see cref="FileAttributes.Hidden"/> on Windows,
    /// and performs a one-time non-destructive migration of legacy profiles/consent from <c>%LOCALAPPDATA%\AlphaKids</c>.
    /// </summary>
    public static string EnsureHiddenUserDataRoot(string? customRoot = null, string? legacySourceOverride = null)
    {
        var root = string.IsNullOrWhiteSpace(customRoot) ? GetDefaultHiddenDataRoot() : Path.GetFullPath(customRoot);
        Directory.CreateDirectory(root);

        if (OperatingSystem.IsWindows())
            TryMarkDirectoryHidden(root);

        var legacyRoot = legacySourceOverride ?? (string.IsNullOrWhiteSpace(customRoot) ? GetLegacyLocalAppDataRoot() : string.Empty);
        if (!string.IsNullOrWhiteSpace(legacyRoot)
            && !string.Equals(Path.GetFullPath(legacyRoot), root, StringComparison.OrdinalIgnoreCase)
            && Directory.Exists(legacyRoot))
        {
            MigrateLegacyDataSafely(legacyRoot, root);
        }

        return root;
    }

    /// <summary>Ensures the dedicated Windows temp folder (<c>%TEMP%\AlphaKids</c>) exists and returns its path.</summary>
    public static string EnsureTempDirectory()
    {
        var tempDir = GetTempDirectory();
        try
        {
            Directory.CreateDirectory(tempDir);
        }
        catch
        {
            // Non-fatal in restricted environments.
        }

        return tempDir;
    }

    /// <summary>Removes transient temp scratch files created by Alpha Kids inside <c>%TEMP%\AlphaKids</c>.</summary>
    public static void CleanupTransientTempFiles(string? tempDirectory = null)
    {
        var dir = string.IsNullOrWhiteSpace(tempDirectory) ? GetTempDirectory() : tempDirectory;
        if (!Directory.Exists(dir))
            return;

        try
        {
            var di = new DirectoryInfo(dir);
            if ((di.Attributes & FileAttributes.ReparsePoint) != 0)
                return;

            foreach (var file in Directory.EnumerateFiles(dir, "*.tmp", SearchOption.TopDirectoryOnly))
            {
                try
                {
                    var fi = new FileInfo(file);
                    if ((fi.Attributes & FileAttributes.ReparsePoint) == 0)
                        fi.Delete();
                }
                catch
                {
                    // Best-effort temp cleanup.
                }
            }
        }
        catch
        {
            // Best-effort temp cleanup.
        }
    }

    private static void TryMarkDirectoryHidden(string dirPath)
    {
        try
        {
            var leaf = Path.GetFileName(dirPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (!leaf.StartsWith('.'))
                return;

            var attrs = File.GetAttributes(dirPath);
            if ((attrs & FileAttributes.Hidden) == 0)
                File.SetAttributes(dirPath, attrs | FileAttributes.Hidden);
        }
        catch
        {
            // Non-fatal if filesystem does not support Hidden attribute.
        }
    }

    private static void MigrateLegacyDataSafely(string legacyRoot, string hiddenRoot)
    {
        try
        {
            var legacyDi = new DirectoryInfo(legacyRoot);
            if ((legacyDi.Attributes & FileAttributes.ReparsePoint) != 0)
                return; // CWE-59 anti-symlink protection

            var dstProfiles = Path.Combine(hiddenRoot, "profiles");
            var srcProfiles = Path.Combine(legacyRoot, "profiles");
            if (Directory.Exists(srcProfiles) && !Directory.Exists(dstProfiles))
            {
                Directory.CreateDirectory(dstProfiles);
                foreach (var srcFile in Directory.EnumerateFiles(srcProfiles, "*.json", SearchOption.TopDirectoryOnly))
                {
                    var fi = new FileInfo(srcFile);
                    if ((fi.Attributes & FileAttributes.ReparsePoint) != 0 || fi.Length > 2 * 1024 * 1024)
                        continue;

                    var dstFile = Path.Combine(dstProfiles, fi.Name);
                    if (!File.Exists(dstFile))
                        File.Copy(srcFile, dstFile, overwrite: false);
                }
            }

            var srcConsent = Path.Combine(legacyRoot, "legal_consent.json");
            var dstConsent = Path.Combine(hiddenRoot, "legal_consent.json");
            if (File.Exists(srcConsent) && !File.Exists(dstConsent))
            {
                var fi = new FileInfo(srcConsent);
                if ((fi.Attributes & FileAttributes.ReparsePoint) == 0 && fi.Length <= 256 * 1024)
                    File.Copy(srcConsent, dstConsent, overwrite: false);
            }
        }
        catch
        {
            // Migration is strictly best-effort; never blocks startup.
        }
    }
}
