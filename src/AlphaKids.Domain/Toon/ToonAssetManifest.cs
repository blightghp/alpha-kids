using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace AlphaKids.Domain.Toon;

/// <summary>Tipo de asset do pipeline Toon 2D; define o prefixo obrigatório do ID (docs/toon2d/06_PIPELINE_DE_ASSETS.md §3).</summary>
public enum ToonAssetKind
{
    /// <summary>Personagem (prefixo <c>chr_</c>).</summary>
    Character = 0,

    /// <summary>Objeto de cena (prefixo <c>prop_</c>).</summary>
    Prop = 1,

    /// <summary>Componente de interface (prefixo <c>ui_</c>).</summary>
    Ui = 2,

    /// <summary>Efeito visual (prefixo <c>vfx_</c>).</summary>
    Vfx = 3,

    /// <summary>Camada de cenário/parallax (prefixo <c>bg_</c>).</summary>
    Backdrop = 4,

    /// <summary>Conjunto de tiles 32×32 (prefixo <c>tile_</c>).</summary>
    Tileset = 5,
}

/// <summary>Estado de produção de um asset (quadro Kanban da arte).</summary>
public enum ToonAssetStatus
{
    Planned = 0,
    Placeholder = 1,
    InProgress = 2,
    Review = 3,
    Final = 4,
}

/// <summary>Entrada do manifesto de assets Toon 2D.</summary>
public sealed record ToonAssetEntry
{
    public required string Id { get; init; }

    public required ToonAssetKind Kind { get; init; }

    /// <summary>Prancha de referência (<see cref="ToonBoardRegistry"/>) que o asset deve respeitar no gate G-ART.</summary>
    public required string BoardRef { get; init; }

    public ToonAssetStatus Status { get; init; }

    /// <summary>Número de desenhos (1 = estático).</summary>
    public int Frames { get; init; } = 1;

    /// <summary>
    /// Cadência de desenho do flipbook: 6, 8, 12 ou 24 para animados; 0 para estáticos e para conjuntos indexados
    /// (vários desenhos escolhidos por estado, não por tempo — ex.: 6 expressões, visemas da boca, ícones).
    /// </summary>
    public int Fps { get; init; }

    /// <summary>Variantes de atlas exportadas (subconjunto de 1; 1,5; 2; 3 — sempre contendo 1).</summary>
    public IReadOnlyList<float> Variants { get; init; } = [1f];

    /// <summary>Pontos de encaixe por desenho (ex.: <c>hand_r</c>, <c>mouth</c>, <c>hat</c>).</summary>
    public IReadOnlyList<string> Sockets { get; init; } = [];

    /// <summary>Pacote de trabalho do roadmap que entrega o asset (ex.: <c>TA-13</c>), para rastreabilidade.</summary>
    public string? WorkPackage { get; init; }

    public string? Notes { get; init; }
}

/// <summary>Manifesto versionado de assets Toon 2D (<c>art/manifest/toon_assets.json</c>), validado no CI.</summary>
public sealed record ToonAssetManifest
{
    public const int CurrentSchemaVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower, allowIntegerValues: false) },
    };

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    public IReadOnlyList<ToonAssetEntry> Assets { get; init; } = [];

    /// <summary>Lê o manifesto JSON (snake_case). Lança <see cref="FormatException"/> para JSON inválido.</summary>
    public static ToonAssetManifest Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            return JsonSerializer.Deserialize<ToonAssetManifest>(json, JsonOptions)
                ?? throw new FormatException("Manifesto Toon vazio.");
        }
        catch (JsonException ex)
        {
            throw new FormatException($"Manifesto Toon inválido: {ex.Message}", ex);
        }
    }

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);
}

/// <summary>Regras de validação do manifesto (executadas por teste no CI — gate G-QA).</summary>
public static partial class ToonAssetManifestValidator
{
    /// <summary>Cadências de flipbook permitidas (desenhos por segundo).</summary>
    public static readonly IReadOnlyList<int> AllowedFps = [6, 8, 12, 24];

    public static string PrefixFor(ToonAssetKind kind) => kind switch
    {
        ToonAssetKind.Character => "chr_",
        ToonAssetKind.Prop => "prop_",
        ToonAssetKind.Ui => "ui_",
        ToonAssetKind.Vfx => "vfx_",
        ToonAssetKind.Backdrop => "bg_",
        ToonAssetKind.Tileset => "tile_",
        _ => "?",
    };

    /// <summary>Retorna a lista de violações (vazia = manifesto válido).</summary>
    public static IReadOnlyList<string> Validate(ToonAssetManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        var errors = new List<string>();

        if (manifest.SchemaVersion != ToonAssetManifest.CurrentSchemaVersion)
            errors.Add($"schema_version {manifest.SchemaVersion} não suportada (esperado {ToonAssetManifest.CurrentSchemaVersion}).");

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var a in manifest.Assets)
        {
            var id = a.Id ?? string.Empty;
            if (!seen.Add(id))
                errors.Add($"{id}: ID duplicado.");

            if (!IdPattern().IsMatch(id))
                errors.Add($"{id}: ID fora do padrão snake_case ASCII.");
            else if (!id.StartsWith(PrefixFor(a.Kind), StringComparison.Ordinal))
                errors.Add($"{id}: assets do tipo {a.Kind} devem começar com '{PrefixFor(a.Kind)}'.");

            if (!ToonBoardRegistry.Contains(a.BoardRef ?? string.Empty))
                errors.Add($"{id}: prancha '{a.BoardRef}' não registrada em ToonBoardRegistry.");

            if (a.WorkPackage is { } wp && !WorkPackagePattern().IsMatch(wp))
                errors.Add($"{id}: work_package '{wp}' fora do padrão TA-nn / TB-nn.");

            ValidateFrames(a, id, errors);
            ValidateVariants(a, id, errors);
            ValidateSockets(a, id, errors);
        }

        return errors;
    }

    private static void ValidateFrames(ToonAssetEntry a, string id, List<string> errors)
    {
        if (a.Frames < 1)
            errors.Add($"{id}: frames deve ser >= 1.");
        else if (a.Frames == 1 && a.Fps != 0)
            errors.Add($"{id}: asset estático (1 desenho) deve ter fps = 0.");
        else if (a.Frames > 1 && a.Fps != 0 && !AllowedFps.Contains(a.Fps))
            errors.Add($"{id}: flipbook com fps {a.Fps} fora de {{6, 8, 12, 24}} (use 0 para conjunto indexado).");
    }

    private static void ValidateVariants(ToonAssetEntry a, string id, List<string> errors)
    {
        var variants = a.Variants ?? [];
        if (!variants.Contains(1f))
            errors.Add($"{id}: variante 1x (720p) é obrigatória (tier Essencial).");
        if (variants.Distinct().Count() != variants.Count)
            errors.Add($"{id}: variantes duplicadas.");
        foreach (var v in variants)
        {
            if (!ToonRenderProfiles.AtlasScales.Contains(v))
                errors.Add($"{id}: variante {v} inválida (use 1; 1,5; 2; 3).");
        }

        if (a.Status == ToonAssetStatus.Final && ToonRenderProfiles.AtlasScales.Any(s => !variants.Contains(s)))
            errors.Add($"{id}: asset Final precisa das 4 variantes de atlas (cobertura de todos os tiers).");
    }

    private static void ValidateSockets(ToonAssetEntry a, string id, List<string> errors)
    {
        var sockets = a.Sockets ?? [];
        if (sockets.Distinct(StringComparer.Ordinal).Count() != sockets.Count)
            errors.Add($"{id}: sockets duplicados.");
        foreach (var s in sockets)
        {
            if (!SocketPattern().IsMatch(s))
                errors.Add($"{id}: socket '{s}' fora do padrão snake_case.");
        }
    }

    [GeneratedRegex("^[a-z0-9]+(_[a-z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();

    [GeneratedRegex("^[a-z]+(_[a-z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex SocketPattern();

    [GeneratedRegex("^T[AB]-[0-9]{2}$", RegexOptions.CultureInvariant)]
    private static partial Regex WorkPackagePattern();
}
