using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using AlphaKids.Application.Abstractions;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Worlds;

namespace AlphaKids.Infrastructure.Persistence;

/// <summary>
/// Stores each profile as JSON in the hidden user folder <c>%USERPROFILE%\.alphakids\profiles\{id}.json</c>
/// (with automatic transparent migration from legacy <c>%LOCALAPPDATA%\AlphaKids</c>).
/// Writes atomically via a temporary file in the same directory and quarantines corrupted
/// files as <c>*.corrupt.{timestamp}</c> instead of crashing.
/// </summary>
public sealed class JsonProfileRepository(string? rootDirectory = null) : IProfileRepository
{
    private const long MaxProfileFileBytes = 2 * 1024 * 1024; // 2 MB cap against JSON DoS (CWE-400)
    private const int MaxProfilesToLoad = 100;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        MaxDepth = 16,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        IgnoreReadOnlyProperties = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new GraphicsQualityTierJsonConverter(), new JsonStringEnumConverter() },
    };

    public string RootDirectory { get; } = rootDirectory is not null
        ? rootDirectory
        : UserDataPaths.EnsureHiddenUserDataRoot();

    private string ProfilesDirectory => Path.Combine(RootDirectory, "profiles");

    public IReadOnlyList<ChildProfile> LoadAll()
    {
        if (!Directory.Exists(ProfilesDirectory))
        {
            return [];
        }

        var profiles = new List<ChildProfile>();
        foreach (var filePath in Directory.EnumerateFiles(ProfilesDirectory, "*.json", SearchOption.TopDirectoryOnly))
        {
            if (profiles.Count >= MaxProfilesToLoad)
            {
                break;
            }

            var profile = TryLoadFile(filePath);
            if (profile is not null)
            {
                profiles.Add(profile);
            }
        }

        return profiles
            .OrderByDescending(p => p.LastPlayedAt ?? p.CreatedAt)
            .ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public ChildProfile? Load(Guid id)
    {
        var path = GetProfilePath(id);
        return File.Exists(path) ? TryLoadFile(path) : null;
    }

    public void Save(ChildProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        if (profile.SchemaVersion < ChildProfile.CurrentSchemaVersion)
            profile.SchemaVersion = ChildProfile.CurrentSchemaVersion;
        NormalizeProfile(profile);

        Directory.CreateDirectory(ProfilesDirectory);

        var targetPath = GetProfilePath(profile.Id);
        var tempPath = Path.Combine(ProfilesDirectory, $".{profile.Id:N}.{Guid.NewGuid():N}.tmp");

        try
        {
            using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, profile, JsonOptions);
                stream.Flush(flushToDisk: true);
            }

            File.Move(tempPath, targetPath, overwrite: true);
        }
        catch
        {
            TryDeleteFile(tempPath);
            throw;
        }
    }

    public void Delete(Guid id)
    {
        var path = GetProfilePath(id);
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    private string GetProfilePath(Guid id) => Path.Combine(ProfilesDirectory, $"{id:N}.json");

    private static ChildProfile? TryLoadFile(string filePath)
    {
        ChildProfile? profile;
        try
        {
            var info = new FileInfo(filePath);
            if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                return null;
            }

            if (info.Length > MaxProfileFileBytes)
            {
                QuarantineCorruptFile(filePath);
                return null;
            }

            using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            profile = JsonSerializer.Deserialize<ChildProfile>(stream, JsonOptions);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            QuarantineCorruptFile(filePath);
            return null;
        }
        catch (IOException)
        {
            return null;
        }

        if (profile is null)
        {
            QuarantineCorruptFile(filePath);
            return null;
        }

        NormalizeProfile(profile);
        return profile;
    }

    private static void NormalizeProfile(ChildProfile profile)
    {
        if (profile.SchemaVersion <= 0 || profile.SchemaVersion < ChildProfile.CurrentSchemaVersion)
        {
            profile.SchemaVersion = ChildProfile.CurrentSchemaVersion;
        }

        profile.Name ??= "";
        profile.AvatarKey ??= "avatar_arara";
        profile.Skills ??= [];
        profile.ReviewCards ??= [];
        profile.RecentAnswers ??= [];
        profile.History ??= [];
        profile.Stickers ??= [];
        profile.UnlockedWorlds ??= [1];
        // Defensively sanitize StageProgressRecords: handle case-insensitive duplicates, nulls, NaNs, and cap entry count (SEC-20)
        var sanitizedStages = new Dictionary<string, StageProgressRecord>(StringComparer.OrdinalIgnoreCase);
        if (profile.Stages is not null)
        {
            const int maxStages = 256;
            foreach (var (rawKey, rec) in profile.Stages)
            {
                if (sanitizedStages.Count >= maxStages)
                    break;
                if (string.IsNullOrWhiteSpace(rawKey) || rawKey.Length > 64 || rec is null)
                    continue;

                var key = rawKey.Trim();
                var cleanStars = Math.Clamp(rec.BestStars, 0, 3);
                var cleanCompletions = Math.Max(0, rec.Completions);
                var cleanAccuracy = double.IsFinite(rec.BestAccuracy) ? Math.Clamp(rec.BestAccuracy, 0.0, 1.0) : 0.0;
                var cleanWorld = Math.Clamp(rec.WorldId, 1, 5);

                if (sanitizedStages.TryGetValue(key, out var existing))
                {
                    existing.BestStars = Math.Max(existing.BestStars, cleanStars);
                    existing.Completions = Math.Max(existing.Completions, cleanCompletions);
                    existing.BestAccuracy = Math.Max(existing.BestAccuracy, cleanAccuracy);
                    if (rec.CompletedAt is not null && (existing.CompletedAt is null || rec.CompletedAt > existing.CompletedAt))
                        existing.CompletedAt = rec.CompletedAt;
                }
                else
                {
                    sanitizedStages[key] = new StageProgressRecord
                    {
                        StageId = string.IsNullOrWhiteSpace(rec.StageId) ? key : rec.StageId.Trim(),
                        WorldId = cleanWorld,
                        BestStars = cleanStars,
                        Completions = cleanCompletions,
                        BestAccuracy = cleanAccuracy,
                        CompletedAt = rec.CompletedAt,
                    };
                }
            }
        }

        profile.Stages = sanitizedStages;

        var sanitizedLast = new Dictionary<int, string>();
        if (profile.LastStageByWorld is not null)
        {
            foreach (var (worldId, stageId) in profile.LastStageByWorld)
            {
                if (worldId is >= 1 and <= 5 && !string.IsNullOrWhiteSpace(stageId) && stageId.Length <= 64)
                    sanitizedLast[worldId] = stageId.Trim();
            }
        }

        profile.LastStageByWorld = sanitizedLast;
        profile.ChildTheta = double.IsFinite(profile.ChildTheta)
            ? Math.Clamp(profile.ChildTheta, Domain.Adaptive.EloIrtCalibrator.MinTheta, Domain.Adaptive.EloIrtCalibrator.MaxTheta)
            : 0.0;
        if (!Enum.IsDefined(profile.LastCognitiveState))
            profile.LastCognitiveState = Domain.Adaptive.CognitiveState.IdealFlow;

        foreach (var st in profile.Skills.Values)
        {
            if (st is null) continue;
            st.EloDifficulty = double.IsFinite(st.EloDifficulty)
                ? Math.Clamp(st.EloDifficulty, Domain.Adaptive.EloIrtCalibrator.MinTheta, Domain.Adaptive.EloIrtCalibrator.MaxTheta)
                : 0.0;
        }

        profile.Settings ??= new ProfileSettings();
        profile.Settings.GraphicsOverrides ??= new GraphicsFeatureOverrides();

        profile.Settings.MasterVolume = float.IsFinite(profile.Settings.MasterVolume)
            ? Math.Clamp(profile.Settings.MasterVolume, 0f, 1f)
            : 0.90f;
        profile.Settings.NarrationVolume = float.IsFinite(profile.Settings.NarrationVolume)
            ? Math.Clamp(profile.Settings.NarrationVolume, 0f, 1f)
            : 1.00f;
        profile.Settings.MusicVolume = float.IsFinite(profile.Settings.MusicVolume)
            ? Math.Clamp(profile.Settings.MusicVolume, 0f, 1f)
            : 0.35f;
        profile.Settings.EffectsVolume = float.IsFinite(profile.Settings.EffectsVolume)
            ? Math.Clamp(profile.Settings.EffectsVolume, 0f, 1f)
            : 0.80f;

        if (!Enum.IsDefined(profile.Settings.VoicePersona))
        {
            profile.Settings.VoicePersona = VoicePersona.LalaJovem;
        }

        if (!Enum.IsDefined(profile.Settings.GraphicsQuality))
        {
            profile.Settings.GraphicsQuality = GraphicsQualityTier.Auto;
        }

        if (profile.Settings.PreferredTheme is { } theme && !Enum.IsDefined(theme))
        {
            profile.Settings.PreferredTheme = null;
        }

        // Sync PreferredTheme from Triage if user already picked a favorite biome during onboarding
        if (profile.Settings.PreferredTheme is null && profile.Triage is not null && Enum.IsDefined(profile.Triage.FavoriteTheme))
        {
            profile.Settings.PreferredTheme = profile.Triage.FavoriteTheme;
        }

        // Bound forward-compatibility extension fields (Schema v6 -> v7 readiness, CWE-400)
        if (profile.FutureSchemaExtensionData is { Count: > 0 } ext)
        {
            const int maxFutureKeys = 32;
            var cleanExt = new Dictionary<string, JsonElement>(Math.Min(ext.Count, maxFutureKeys), StringComparer.Ordinal);
            foreach (var (key, val) in ext)
            {
                if (cleanExt.Count >= maxFutureKeys)
                    break;
                if (string.IsNullOrWhiteSpace(key) || key.Length > 64)
                    continue;
                cleanExt[key] = val;
            }

            profile.FutureSchemaExtensionData = cleanExt.Count > 0 ? cleanExt : null;
        }
    }

    /// <summary>
    /// Retrocompatible JSON converter for <see cref="GraphicsQualityTier"/> (Schema v1/v2/v3 → v4, ADR-0011):
    /// seamlessly maps legacy <c>"Eco"</c> profiles to the official 8 GB / iGPU baseline <see cref="GraphicsQualityTier.Medium"/>
    /// and accepts Portuguese or English labels without throwing on unknown tokens.
    /// </summary>
    private sealed class GraphicsQualityTierJsonConverter : JsonConverter<GraphicsQualityTier>
    {
        public override GraphicsQualityTier Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var num))
            {
                return num switch
                {
                    0 => GraphicsQualityTier.Auto,
                    1 => GraphicsQualityTier.Low,
                    2 => GraphicsQualityTier.Medium,
                    3 => GraphicsQualityTier.High,
                    4 => GraphicsQualityTier.Ultra,
                    _ => GraphicsQualityTier.Auto,
                };
            }

            if (reader.TokenType == JsonTokenType.String)
            {
                var token = (reader.GetString() ?? string.Empty).Trim();
                return token.ToLowerInvariant() switch
                {
                    "auto" or "automatico" or "automático" => GraphicsQualityTier.Auto,
                    "low" or "baixo" => GraphicsQualityTier.Low,
                    "eco" or "medium" or "medio" or "médio" => GraphicsQualityTier.Medium,
                    "high" or "alto" or "alta" => GraphicsQualityTier.High,
                    "ultra" => GraphicsQualityTier.Ultra,
                    _ => GraphicsQualityTier.Auto,
                };
            }

            return GraphicsQualityTier.Auto;
        }

        public override void Write(Utf8JsonWriter writer, GraphicsQualityTier value, JsonSerializerOptions options)
        {
            var safe = Enum.IsDefined(value) ? value : GraphicsQualityTier.Auto;
            writer.WriteStringValue(safe.ToString());
        }
    }

    private static void QuarantineCorruptFile(string filePath)
    {
        try
        {
            if (!File.Exists(filePath))
            {
                return;
            }

            var timestamp = DateTimeOffset.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);
            var corruptPath = $"{filePath}.corrupt.{timestamp}";
            var counter = 0;

            while (File.Exists(corruptPath))
            {
                counter++;
                corruptPath = $"{filePath}.corrupt.{timestamp}.{counter}";
            }

            File.Move(filePath, corruptPath);
        }
        catch
        {
            // Best-effort quarantine: corrupted file handling must never crash the application.
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Best-effort cleanup of temp file.
        }
    }
}
