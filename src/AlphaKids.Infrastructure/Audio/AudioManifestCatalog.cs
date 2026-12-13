using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AlphaKids.Domain.Progress;
using AlphaKids.Infrastructure.Diagnostics;

namespace AlphaKids.Infrastructure.Audio;

/// <summary>
/// Sanitizador seguro de legendas e chaves de busca de áudio pré-gravado (zero SSML, zero TTS sintetizado — REQ-ARC-002 / CWE-91).
/// </summary>
public static class SubtitleTextSanitizer
{
    public const int MaxSubtitleLength = 600;

    /// <summary>Remove caracteres de controle invisíveis e colapsa espaços repetidos para exibição na legenda WCAG AAA.</summary>
    public static string SanitizeDisplaySubtitle(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        var trimmed = raw.Trim();
        var sb = new StringBuilder(Math.Min(trimmed.Length, MaxSubtitleLength));
        var prevSpace = false;

        foreach (var ch in trimmed)
        {
            if (sb.Length >= MaxSubtitleLength)
                break;

            if (char.IsControl(ch))
            {
                if (ch is '\r' or '\n' or '\t')
                {
                    if (!prevSpace && sb.Length > 0)
                    {
                        sb.Append(' ');
                        prevSpace = true;
                    }
                }

                continue;
            }

            if (char.IsWhiteSpace(ch))
            {
                if (!prevSpace && sb.Length > 0)
                {
                    sb.Append(' ');
                    prevSpace = true;
                }

                continue;
            }

            sb.Append(ch);
            prevSpace = false;
        }

        return sb.ToString().Trim();
    }

    /// <summary>Normaliza texto falado para resolução determinística O(1) contra <c>transcriptPtBr</c> do manifesto.</summary>
    public static string NormalizeLookupKey(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        var ptBr = CultureInfo.GetCultureInfo("pt-BR");
        var sb = new StringBuilder(raw.Length);
        var prevSpace = false;

        foreach (var ch in raw.Trim())
        {
            if (char.IsWhiteSpace(ch))
            {
                if (!prevSpace && sb.Length > 0)
                {
                    sb.Append(' ');
                    prevSpace = true;
                }

                continue;
            }

            if (char.IsLetterOrDigit(ch) || ch == '-')
            {
                sb.Append(char.ToLower(ch, ptBr));
                prevSpace = false;
            }
        }

        return sb.ToString().Trim();
    }
}

/// <summary>Estratégia de residência de memória de um ativo sonoro (ISO 25010 / REQ-PERF-006).</summary>
public enum AudioLoadStrategy : byte
{
    /// <summary>Carregado descomprimido em RAM (WAV PCM16 &lt; 1,5 s) para latência &lt; 5 ms (fonemas e SFX).</summary>
    ResidentRam = 0,

    /// <summary>Reproduzido por streaming OGG Vorbis em buffer circular de 64 KB (falas longas, músicas e ambiências).</summary>
    StreamDisk = 1,
}

/// <summary>Política de concorrência/interrupção no barramento de áudio (REQ-AUD-004).</summary>
public enum AudioInterruptPolicy : byte
{
    CancelPreviousFade15Ms = 0,
    EnqueueIfBusy = 1,
    DropIfBusy = 2,
    OverlapPolyphonic = 3,
}

/// <summary>Entrada imutável validada de um clipe pré-gravado em <c>audio_manifest.json</c>.</summary>
public sealed class AudioClipSpec
{
    public required string Id { get; init; }
    public required string Category { get; init; }
    public required string Subcategory { get; init; }
    public required string Bus { get; init; }
    public required string CharacterCode { get; init; }
    public required string RelativePath { get; init; }
    public required string ProductionStatus { get; init; }
    public required string Format { get; init; }
    public required AudioLoadStrategy LoadStrategy { get; init; }
    public required int SampleRateHz { get; init; }
    public required int Channels { get; init; }
    public required int DurationMs { get; init; }
    public required float IntegratedLufs { get; init; }
    public required float TruePeakDbtp { get; init; }
    public required string TranscriptPtBr { get; init; }
    public required string? PhoneticIpa { get; init; }
    public required bool IsIsolatedPhoneme { get; init; }
    public required string TriggerEvent { get; init; }
    public required string? VariationGroup { get; init; }
    public required int Priority { get; init; }
    public required AudioInterruptPolicy InterruptPolicy { get; init; }
    public required int DebounceMs { get; init; }
    public required byte[] LipSyncEnvelope60Hz { get; init; }

    public bool IsMastered => string.Equals(ProductionStatus, "mastered", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Amostra a abertura normalizada de boca/bico [0..1] a 60 Hz com interpolação linear (0 B alocados, 0% DSP CPU — REQ-AUD-003).
    /// Quando o clipe ainda está em desenvolvimento sem envelope gravado, gera uma cadência suave determinística.
    /// </summary>
    public float SampleLipSyncAmplitude(float elapsedSeconds)
    {
        if (!float.IsFinite(elapsedSeconds) || elapsedSeconds < 0f)
            return 0f;

        if (LipSyncEnvelope60Hz.Length > 0)
        {
            var framePos = elapsedSeconds * 60f;
            var idx0 = (int)framePos;
            if (idx0 >= LipSyncEnvelope60Hz.Length)
                return 0f;

            var idx1 = Math.Min(idx0 + 1, LipSyncEnvelope60Hz.Length - 1);
            var frac = framePos - idx0;
            var a0 = LipSyncEnvelope60Hz[idx0] / 255f;
            var a1 = LipSyncEnvelope60Hz[idx1] / 255f;
            return Math.Clamp(a0 + ((a1 - a0) * frac), 0f, 1f);
        }

        // Fallback calmo de desenvolvimento (REQ-AUD-005)
        var totalSec = Math.Max(0.15f, DurationMs / 1000f);
        if (elapsedSeconds >= totalSec)
            return 0f;

        var fade = Math.Min(1f, Math.Min(elapsedSeconds / 0.06f, (totalSec - elapsedSeconds) / 0.08f));
        var syllableWave = 0.45f + (0.38f * MathF.Sin(elapsedSeconds * 21f)) + (0.17f * MathF.Sin(elapsedSeconds * 33f));
        return Math.Clamp(syllableWave * fade, 0f, 1f);
    }
}

/// <summary>
/// Catálogo em memória de <c>audio_manifest.json</c> (ISO Fase 0 / WBS 0.3 — REQ-ARC-002, REQ-AUD-001..005).
/// Garante resolução O(1) por ID, por texto normalizado (preservando separação estrita Letra vs. Fonema Isolado)
/// e sorteio sem repetição consecutiva para grupos de variação.
/// </summary>
public sealed class AudioManifestCatalog
{
    public const long MaxManifestBytes = 8L * 1024 * 1024;

    private readonly Dictionary<string, AudioClipSpec> _byId = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string Character, string NormalizedText), AudioClipSpec> _byCharacterAndText = [];
    private readonly Dictionary<string, AudioClipSpec> _byNormalizedTextFallback = new(StringComparer.Ordinal);
    private readonly Dictionary<string, AudioClipSpec> _letterNamesByLetter = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, AudioClipSpec> _isolatedPhonemesByIpa = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<AudioClipSpec>> _variationGroups = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _lastPickedVariationIndex = new(StringComparer.OrdinalIgnoreCase);
    private readonly Random _rng;

    public AudioManifestCatalog(string? audioRootDirectory, IEnumerable<AudioClipSpec> clips, string schemaVersion = "1.0.0", string baselineTag = "dev", int seed = 42)
    {
        AudioRootDirectory = audioRootDirectory;
        SchemaVersion = schemaVersion;
        BaselineTag = baselineTag;
        _rng = new Random(seed);

        var all = new List<AudioClipSpec>();
        foreach (var clip in clips)
        {
            if (string.IsNullOrWhiteSpace(clip.Id) || !IsSafeRelativePath(clip.RelativePath))
                continue;

            if (!_byId.TryAdd(clip.Id, clip))
                continue;

            all.Add(clip);

            if (!string.IsNullOrEmpty(clip.VariationGroup))
            {
                if (!_variationGroups.TryGetValue(clip.VariationGroup, out var list))
                    _variationGroups[clip.VariationGroup] = list = [];
                list.Add(clip);
            }

            if (clip.IsIsolatedPhoneme && !string.IsNullOrWhiteSpace(clip.PhoneticIpa))
            {
                _isolatedPhonemesByIpa.TryAdd(clip.PhoneticIpa.Trim(), clip);
                // REQ-AUD-001: fonemas isolados NUNCA entram no mapa textual comum para jamais colidir com nomes de letras!
                continue;
            }

            if (string.Equals(clip.Subcategory, "letter_name", StringComparison.OrdinalIgnoreCase)
                && clip.Id.StartsWith("VOX-LET-", StringComparison.OrdinalIgnoreCase))
            {
                var letter = clip.Id["VOX-LET-".Length..];
                _letterNamesByLetter.TryAdd(letter, clip);
            }

            if (!string.IsNullOrWhiteSpace(clip.TranscriptPtBr))
            {
                var norm = SubtitleTextSanitizer.NormalizeLookupKey(clip.TranscriptPtBr);
                if (norm.Length > 0)
                {
                    _byCharacterAndText.TryAdd((clip.CharacterCode.ToUpperInvariant(), norm), clip);
                    _byNormalizedTextFallback.TryAdd(norm, clip);
                }
            }
        }

        Clips = all;
    }

    public string? AudioRootDirectory { get; }
    public string SchemaVersion { get; }
    public string BaselineTag { get; }
    public IReadOnlyList<AudioClipSpec> Clips { get; }
    public int TotalClips => Clips.Count;
    public int MasteredClipCount => Clips.Count(static c => c.IsMastered);
    public int IsolatedPhonemeCount => _isolatedPhonemesByIpa.Count;
    public int LetterNameCount => _letterNamesByLetter.Count;

    public static AudioManifestCatalog Empty(int seed = 42) => new(null, [], "1.0.0", "empty", seed);

    /// <summary>Localiza e carrega o <c>audio_manifest.json</c> padrão empacotado ou da árvore de desenvolvimento.</summary>
    public static AudioManifestCatalog LoadDefault(int seed = 42)
    {
        foreach (var candidateManifest in EnumerateCandidateManifestPaths())
        {
            if (File.Exists(candidateManifest))
            {
                var loaded = TryLoadFromFile(candidateManifest, seed);
                if (loaded.TotalClips > 0)
                    return loaded;
            }
        }

        return Empty(seed);
    }

    public static AudioManifestCatalog TryLoadFromFile(string manifestFilePath, int seed = 42)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(manifestFilePath) || !File.Exists(manifestFilePath))
                return Empty(seed);

            var fullPath = Path.GetFullPath(manifestFilePath);
            var fi = new FileInfo(fullPath);
            if ((fi.Attributes & FileAttributes.ReparsePoint) != 0 || fi.Length <= 2 || fi.Length > MaxManifestBytes)
                return Empty(seed);

            var audioDir = Path.GetDirectoryName(fullPath);
            if (audioDir is not null && CrashFlightRecorder.ContainsReparsePoint(audioDir))
                return Empty(seed);

            var json = File.ReadAllText(fullPath, Encoding.UTF8);
            return ParseJson(json, audioDir, seed);
        }
        catch
        {
            return Empty(seed);
        }
    }

    public static AudioManifestCatalog ParseJson(string json, string? audioRootDirectory = null, int seed = 42)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > MaxManifestBytes)
            return Empty(seed);

        var dto = JsonSerializer.Deserialize<ManifestDocumentDto>(json, JsonOpts);
        if (dto?.Clips is null)
            return Empty(seed);

        var specs = new List<AudioClipSpec>(dto.Clips.Count);
        foreach (var c in dto.Clips)
        {
            if (string.IsNullOrWhiteSpace(c.Id) || string.IsNullOrWhiteSpace(c.RelativePath) || !IsSafeRelativePath(c.RelativePath))
                continue;

            var envBytes = Array.Empty<byte>();
            if (!string.IsNullOrWhiteSpace(c.LipSyncEnvelope60Hz))
            {
                try
                {
                    envBytes = Convert.FromBase64String(c.LipSyncEnvelope60Hz);
                }
                catch
                {
                    envBytes = Array.Empty<byte>();
                }
            }

            specs.Add(new AudioClipSpec
            {
                Id = c.Id.Trim(),
                Category = c.Category ?? "A_CharacterVoice",
                Subcategory = c.Subcategory ?? "ui_onboarding",
                Bus = c.Bus ?? "Voice",
                CharacterCode = c.Character ?? "LALA",
                RelativePath = c.RelativePath.Trim(),
                ProductionStatus = c.ProductionStatus ?? "pending_recording",
                Format = c.Format ?? "ogg_vorbis",
                LoadStrategy = string.Equals(c.LoadStrategy, "resident_ram", StringComparison.OrdinalIgnoreCase)
                    ? AudioLoadStrategy.ResidentRam
                    : AudioLoadStrategy.StreamDisk,
                SampleRateHz = c.SampleRateHz is 44100 or 48000 ? c.SampleRateHz : 44100,
                Channels = c.Channels is 1 or 2 ? c.Channels : 1,
                DurationMs = Math.Clamp(c.DurationMs, 15, 300_000),
                IntegratedLufs = c.IntegratedLufs ?? -16f,
                TruePeakDbtp = Math.Min(-1f, c.TruePeakDbtp ?? -1f),
                TranscriptPtBr = SubtitleTextSanitizer.SanitizeDisplaySubtitle(c.TranscriptPtBr),
                PhoneticIpa = c.PhoneticIpa,
                IsIsolatedPhoneme = c.IsIsolatedPhoneme,
                TriggerEvent = c.TriggerEvent ?? string.Empty,
                VariationGroup = c.VariationGroup,
                Priority = Math.Clamp(c.Priority, 0, 3),
                InterruptPolicy = ParseInterruptPolicy(c.InterruptPolicy),
                DebounceMs = Math.Clamp(c.DebounceMs ?? 180, 0, 2000),
                LipSyncEnvelope60Hz = envBytes,
            });
        }

        return new AudioManifestCatalog(
            audioRootDirectory,
            specs,
            dto.SchemaVersion ?? "1.0.0",
            dto.BaselineTag ?? "baseline-1.0.0",
            seed);
    }

    public bool TryGetById(string? clipId, out AudioClipSpec clip)
    {
        if (!string.IsNullOrWhiteSpace(clipId) && _byId.TryGetValue(clipId.Trim(), out var found))
        {
            clip = found;
            return true;
        }

        clip = null!;
        return false;
    }

    /// <summary>Busca estrita pelo NOME da letra (VOX-LET-A..Z) — nunca retorna fonema isolado (REQ-AUD-001).</summary>
    public bool TryGetLetterName(string letter, out AudioClipSpec clip)
    {
        if (!string.IsNullOrWhiteSpace(letter) && _letterNamesByLetter.TryGetValue(letter.Trim(), out var found))
        {
            clip = found;
            return true;
        }

        clip = null!;
        return false;
    }

    /// <summary>Busca estrita pelo FONEMA ISOLADO PURO via IPA (ex.: <c>"/f/"</c>, <c>"/v/"</c>, <c>"/ʒ/"</c>) — nunca retorna nome da letra (REQ-AUD-001).</summary>
    public bool TryGetIsolatedPhoneme(string phoneticIpa, out AudioClipSpec clip)
    {
        if (!string.IsNullOrWhiteSpace(phoneticIpa) && _isolatedPhonemesByIpa.TryGetValue(phoneticIpa.Trim(), out var found))
        {
            clip = found;
            return true;
        }

        clip = null!;
        return false;
    }

    /// <summary>Seleciona uma variação de <paramref name="variationGroup"/> garantindo 0% de repetição consecutiva (REQ-AUD-002).</summary>
    public bool TryPickVariation(string? variationGroup, out AudioClipSpec clip)
    {
        if (!string.IsNullOrWhiteSpace(variationGroup) && _variationGroups.TryGetValue(variationGroup.Trim(), out var group) && group.Count > 0)
        {
            if (group.Count == 1)
            {
                clip = group[0];
                return true;
            }

            var key = variationGroup.Trim();
            var prev = _lastPickedVariationIndex.TryGetValue(key, out var p) ? p : -1;
            var next = _rng.Next(0, group.Count - 1);
            if (prev >= 0 && next >= prev)
                next++;

            _lastPickedVariationIndex[key] = next;
            clip = group[next];
            return true;
        }

        clip = null!;
        return false;
    }

    /// <summary>Resolve uma fala por ID direto (ex.: <c>"VOX-UI-001"</c>) ou pela transcrição normalizada + persona.</summary>
    public bool TryResolveUtterance(string? idOrText, VoicePersona persona, out AudioClipSpec clip)
    {
        if (string.IsNullOrWhiteSpace(idOrText))
        {
            clip = null!;
            return false;
        }

        if (TryGetById(idOrText, out clip))
            return true;

        var charCode = MapPersonaToCharacterCode(persona);
        var norm = SubtitleTextSanitizer.NormalizeLookupKey(idOrText);
        if (norm.Length == 0)
        {
            clip = null!;
            return false;
        }

        if (_byCharacterAndText.TryGetValue((charCode, norm), out var exactChar))
        {
            clip = exactChar;
            return true;
        }

        if (_byNormalizedTextFallback.TryGetValue(norm, out var fallback))
        {
            clip = fallback;
            return true;
        }

        clip = null!;
        return false;
    }

    /// <summary>Retorna o caminho absoluto seguro do arquivo de áudio caso ele já exista no disco (CWE-22 / CWE-59).</summary>
    public bool TryResolveExistingAudioFile(AudioClipSpec clip, out string fullFilePath)
    {
        fullFilePath = string.Empty;
        if (clip is null || string.IsNullOrWhiteSpace(AudioRootDirectory) || !IsSafeRelativePath(clip.RelativePath))
            return false;

        try
        {
            var rootFull = Path.GetFullPath(AudioRootDirectory);
            var candidate = Path.GetFullPath(Path.Combine(rootFull, clip.RelativePath.Replace('/', Path.DirectorySeparatorChar)));
            if (!candidate.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase) || !File.Exists(candidate))
                return false;

            var fi = new FileInfo(candidate);
            if ((fi.Attributes & FileAttributes.ReparsePoint) != 0 || fi.Length < 44)
                return false;

            fullFilePath = candidate;
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static string MapPersonaToCharacterCode(VoicePersona persona) => persona switch
    {
        VoicePersona.LucasJovem => "LUCAS",
        VoicePersona.BiaSuave => "BIA",
        _ => "LALA",
    };

    public static bool IsSafeRelativePath(string? relPath)
    {
        if (string.IsNullOrWhiteSpace(relPath) || relPath.Length > 240)
            return false;

        if (relPath.Contains("..", StringComparison.Ordinal)
            || relPath.Contains('\\')
            || relPath.Contains(':')
            || relPath.StartsWith('/'))
        {
            return false;
        }

        return relPath.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase)
               || relPath.EndsWith(".wav", StringComparison.OrdinalIgnoreCase);
    }

    private static IEnumerable<string> EnumerateCandidateManifestPaths()
    {
        var baseDir = AppContext.BaseDirectory;
        yield return Path.Combine(baseDir, "Assets", "Audio", "audio_manifest.json");
        yield return Path.Combine(baseDir, "assets", "audio", "audio_manifest.json");

        var dir = new DirectoryInfo(baseDir);
        for (var depth = 0; depth < 6 && dir is not null; depth++, dir = dir.Parent)
        {
            yield return Path.Combine(dir.FullName, "assets", "audio", "audio_manifest.json");
        }
    }

    private static AudioInterruptPolicy ParseInterruptPolicy(string? raw) => raw switch
    {
        "enqueue_if_busy" => AudioInterruptPolicy.EnqueueIfBusy,
        "drop_if_busy" => AudioInterruptPolicy.DropIfBusy,
        "overlap_polyphonic" => AudioInterruptPolicy.OverlapPolyphonic,
        _ => AudioInterruptPolicy.CancelPreviousFade15Ms,
    };

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private sealed class ManifestDocumentDto
    {
        [JsonPropertyName("schemaVersion")]
        public string? SchemaVersion { get; set; }

        [JsonPropertyName("baselineTag")]
        public string? BaselineTag { get; set; }

        [JsonPropertyName("clips")]
        public List<ClipDto>? Clips { get; set; }
    }

    private sealed class ClipDto
    {
        [JsonPropertyName("id")]
        public string? Id { get; set; }

        [JsonPropertyName("category")]
        public string? Category { get; set; }

        [JsonPropertyName("subcategory")]
        public string? Subcategory { get; set; }

        [JsonPropertyName("bus")]
        public string? Bus { get; set; }

        [JsonPropertyName("character")]
        public string? Character { get; set; }

        [JsonPropertyName("relativePath")]
        public string? RelativePath { get; set; }

        [JsonPropertyName("productionStatus")]
        public string? ProductionStatus { get; set; }

        [JsonPropertyName("format")]
        public string? Format { get; set; }

        [JsonPropertyName("loadStrategy")]
        public string? LoadStrategy { get; set; }

        [JsonPropertyName("sampleRateHz")]
        public int SampleRateHz { get; set; }

        [JsonPropertyName("channels")]
        public int Channels { get; set; }

        [JsonPropertyName("durationMs")]
        public int DurationMs { get; set; }

        [JsonPropertyName("integratedLufs")]
        public float? IntegratedLufs { get; set; }

        [JsonPropertyName("truePeakDbtp")]
        public float? TruePeakDbtp { get; set; }

        [JsonPropertyName("transcriptPtBr")]
        public string? TranscriptPtBr { get; set; }

        [JsonPropertyName("phoneticIpa")]
        public string? PhoneticIpa { get; set; }

        [JsonPropertyName("isIsolatedPhoneme")]
        public bool IsIsolatedPhoneme { get; set; }

        [JsonPropertyName("triggerEvent")]
        public string? TriggerEvent { get; set; }

        [JsonPropertyName("variationGroup")]
        public string? VariationGroup { get; set; }

        [JsonPropertyName("priority")]
        public int Priority { get; set; }

        [JsonPropertyName("interruptPolicy")]
        public string? InterruptPolicy { get; set; }

        [JsonPropertyName("debounceMs")]
        public int? DebounceMs { get; set; }

        [JsonPropertyName("lipSyncEnvelope60Hz")]
        public string? LipSyncEnvelope60Hz { get; set; }
    }
}
