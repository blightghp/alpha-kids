using System.Text.Json;
using System.Text.Json.Serialization;
using AlphaKids.Domain.Progress;
using AlphaKids.Infrastructure.Diagnostics;

namespace AlphaKids.Infrastructure.Persistence;

/// <summary>
/// Persists non-PII device-level settings (<c>%USERPROFILE%\.alphakids\device_settings.json</c>, Schema v6 / ADR-0013)
/// so audio, voice persona, narration volume, graphics tier, and preferred scenic biome configured on the
/// Splash screen (before choosing a child profile) survive restarts and are never silently overwritten!
/// Enforces atomic write-and-move, 64 KB size cap (CWE-400), and anti-symlink checks (CWE-59).
/// </summary>
public sealed class DevicePreferencesStore
{
    public const string FileName = "device_settings.json";
    private const long MaxFileBytes = 64 * 1024;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _dataRoot;

    public DevicePreferencesStore(string? dataRoot = null)
    {
        _dataRoot = string.IsNullOrWhiteSpace(dataRoot)
            ? UserDataPaths.GetDefaultHiddenDataRoot()
            : Path.GetFullPath(dataRoot);
    }

    public string FilePath => Path.Combine(_dataRoot, FileName);

    public ProfileSettings Load()
    {
        try
        {
            if (CrashFlightRecorder.ContainsReparsePoint(_dataRoot))
                return new ProfileSettings();

            var path = FilePath;
            if (!File.Exists(path))
                return new ProfileSettings();

            var fi = new FileInfo(path);
            if ((fi.Attributes & FileAttributes.ReparsePoint) != 0 || fi.Length <= 0 || fi.Length > MaxFileBytes)
                return new ProfileSettings();

            var json = File.ReadAllText(path);
            var loaded = JsonSerializer.Deserialize<ProfileSettings>(json, JsonOptions);
            return Sanitize(loaded);
        }
        catch
        {
            return new ProfileSettings();
        }
    }

    public void Save(ProfileSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        try
        {
            if (CrashFlightRecorder.ContainsReparsePoint(_dataRoot))
                return;

            Directory.CreateDirectory(_dataRoot);
            var clean = Sanitize(settings);
            var path = FilePath;
            var tmp = Path.Combine(_dataRoot, $".{FileName}.{Guid.NewGuid():N}.tmp");
            var json = JsonSerializer.Serialize(clean, JsonOptions);
            File.WriteAllText(tmp, json);
            File.Move(tmp, path, overwrite: true);
        }
        catch
        {
            // Non-fatal in restricted/read-only environments.
        }
    }

    private static ProfileSettings Sanitize(ProfileSettings? raw)
    {
        var s = raw ?? new ProfileSettings();
        s.GraphicsOverrides ??= new GraphicsFeatureOverrides();
        s.MasterVolume = float.IsFinite(s.MasterVolume) ? Math.Clamp(s.MasterVolume, 0f, 1f) : 0.90f;
        s.NarrationVolume = float.IsFinite(s.NarrationVolume) ? Math.Clamp(s.NarrationVolume, 0f, 1f) : 1.00f;
        s.EffectsVolume = float.IsFinite(s.EffectsVolume) ? Math.Clamp(s.EffectsVolume, 0f, 1f) : 0.80f;
        s.MusicVolume = float.IsFinite(s.MusicVolume) ? Math.Clamp(s.MusicVolume, 0f, 1f) : 0.35f;
        s.SessionLength = Math.Clamp(s.SessionLength, 6, 12);
        if (!Enum.IsDefined(s.VoicePersona)) s.VoicePersona = VoicePersona.LalaJovem;
        if (!Enum.IsDefined(s.SpeechSpeed)) s.SpeechSpeed = SpeechSpeed.Normal;
        if (!Enum.IsDefined(s.GraphicsQuality)) s.GraphicsQuality = GraphicsQualityTier.Auto;
        if (!Enum.IsDefined(s.LetterCase)) s.LetterCase = LetterCase.Upper;
        if (s.PreferredTheme is { } t && !Enum.IsDefined(t)) s.PreferredTheme = null;
        return s;
    }
}
