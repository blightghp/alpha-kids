using System.Globalization;
using AlphaKids.Application.Abstractions;
using AlphaKids.Domain.Progress;
using Microsoft.Win32;

namespace AlphaKids.Infrastructure.Persistence;

/// <summary>
/// Persists non-PII Alpha Kids user preferences, hidden data directory reference, temp folder,
/// and update-check timestamps in the Windows Registry (<c>HKCU\Software\Lexikognos\AlphaKids</c>),
/// and reads installer metadata from <c>HKLM\SOFTWARE\Lexikognos\AlphaKids</c>.
/// Strictly LGPD compliant: zero child names or personal identifiers are ever written to the Registry.
/// </summary>
public sealed class WindowsUserRegistryStore(string? hkcuSubKeyOverride = null) : IUserRegistryStore
{
    public const string DefaultHkcuSubKey = @"Software\Lexikognos\AlphaKids";
    public const string DefaultHklmSubKey = @"SOFTWARE\Lexikognos\AlphaKids";

    private readonly string _hkcuSubKey = string.IsNullOrWhiteSpace(hkcuSubKeyOverride)
        ? DefaultHkcuSubKey
        : hkcuSubKeyOverride;

    public void SyncPreferences(Guid? lastProfileId, ProfileSettings settings, string appVersion, string dataRoot)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (!OperatingSystem.IsWindows())
            return;

        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(_hkcuSubKey, writable: true);
            if (key is null)
                return;

            key.SetValue("AppVersion", appVersion ?? string.Empty, RegistryValueKind.String);
            key.SetValue("DataDirectory", dataRoot ?? UserDataPaths.GetDefaultHiddenDataRoot(), RegistryValueKind.String);
            key.SetValue("TempDirectory", UserDataPaths.GetTempDirectory(), RegistryValueKind.String);
            key.SetValue("LastProfileId", lastProfileId?.ToString("D") ?? string.Empty, RegistryValueKind.String);
            key.SetValue("GraphicsQuality", settings.GraphicsQuality.ToString(), RegistryValueKind.String);
            key.SetValue("VoicePersona", settings.VoicePersona.ToString(), RegistryValueKind.String);
            key.SetValue("NarrationEnabled", settings.NarrationEnabled ? 1 : 0, RegistryValueKind.DWord);
            key.SetValue("MasterVolumePct", (int)Math.Round(Math.Clamp(settings.MasterVolume, 0f, 1f) * 100f), RegistryValueKind.DWord);
            key.SetValue("NarrationVolumePct", (int)Math.Round(Math.Clamp(settings.NarrationVolume, 0f, 1f) * 100f), RegistryValueKind.DWord);
            key.SetValue("SubtitlesEnabled", settings.SubtitlesEnabled ? 1 : 0, RegistryValueKind.DWord);
            key.SetValue("MusicEnabled", settings.MusicEnabled ? 1 : 0, RegistryValueKind.DWord);
            key.SetValue("LocalGenerativeAiEnabled", settings.LocalGenerativeAiEnabled ? 1 : 0, RegistryValueKind.DWord);
            key.SetValue("PreferredTheme", settings.PreferredTheme?.ToString() ?? string.Empty, RegistryValueKind.String);
            key.SetValue("LastSyncUtc", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture), RegistryValueKind.String);
        }
        catch
        {
            // Never crash on restricted enterprise/school registry policies.
        }
    }

    public void RecordUpdateCheck(DateTimeOffset checkedAtUtc, string? latestVersion)
    {
        if (!OperatingSystem.IsWindows())
            return;

        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(_hkcuSubKey, writable: true);
            if (key is null)
                return;

            key.SetValue("LastUpdateCheckUtc", checkedAtUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture), RegistryValueKind.String);
            if (!string.IsNullOrWhiteSpace(latestVersion))
                key.SetValue("LastSeenRemoteVersion", latestVersion.Trim(), RegistryValueKind.String);
        }
        catch
        {
            // Non-fatal on restricted environments.
        }
    }

    public UserRegistrySnapshot ReadSnapshot()
    {
        var dataDir = UserDataPaths.GetDefaultHiddenDataRoot();
        var tempDir = UserDataPaths.GetTempDirectory();
        string? installDir = null;
        string? installVersion = null;
        Guid? lastProfileId = null;
        DateTimeOffset? lastCheckUtc = null;
        string? lastRemoteVer = null;

        if (!OperatingSystem.IsWindows())
        {
            return new UserRegistrySnapshot(dataDir, tempDir, installDir, installVersion, lastProfileId, lastCheckUtc, lastRemoteVer);
        }

        try
        {
            using var userKey = Registry.CurrentUser.OpenSubKey(_hkcuSubKey, writable: false);
            if (userKey is not null)
            {
                if (userKey.GetValue("DataDirectory") is string d && !string.IsNullOrWhiteSpace(d))
                    dataDir = d;
                if (userKey.GetValue("TempDirectory") is string t && !string.IsNullOrWhiteSpace(t))
                    tempDir = t;
                if (userKey.GetValue("LastProfileId") is string idStr && Guid.TryParse(idStr, out var parsedId))
                    lastProfileId = parsedId;
                if (userKey.GetValue("LastUpdateCheckUtc") is string dtStr
                    && DateTimeOffset.TryParse(dtStr, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsedDt))
                {
                    lastCheckUtc = parsedDt;
                }

                if (userKey.GetValue("LastSeenRemoteVersion") is string rv && !string.IsNullOrWhiteSpace(rv))
                    lastRemoteVer = rv;
            }
        }
        catch
        {
            // Fall back safely to defaults.
        }

        try
        {
            using var machineKey = Registry.LocalMachine.OpenSubKey(DefaultHklmSubKey, writable: false);
            if (machineKey is not null)
            {
                installDir = machineKey.GetValue("InstallDir") as string;
                installVersion = machineKey.GetValue("Version") as string;
            }
        }
        catch
        {
            // Non-fatal if app is running portable without HKLM entry.
        }

        return new UserRegistrySnapshot(dataDir, tempDir, installDir, installVersion, lastProfileId, lastCheckUtc, lastRemoteVer);
    }
}
