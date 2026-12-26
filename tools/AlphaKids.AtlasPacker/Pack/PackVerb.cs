using AlphaKids.Domain.Toon;

namespace AlphaKids.AtlasPacker;

/// <summary>
/// Verbo <c>pack --job &lt;job.json&gt; --exports &lt;dir&gt; --out &lt;dir&gt; [--scales 1,1.5,2,3] [--single-master-scale 2x]
/// [--max-page 4096]</c>: empacota as exportações de um contexto num atlas Toon 2D (ver <see cref="AtlasJobPacker"/>).
/// </summary>
internal sealed class PackVerb : IAtlasPackerVerb
{
    private static readonly CliOption[] Options =
    [
        new("job", "Arquivo do job (<contexto>.job.json): desenhos, pivôs, sockets e clipes, sem variantes nem rects.", "arquivo", required: true),
        new("exports", "Pasta das exportações: <pasta>/<escala>x/<id>@<escala>x.png (escala 1, 1.5, 2 ou 3).", "pasta", required: true),
        new("out", "Pasta de saída de <contexto>@<escala>x_<n>.png e <contexto>.atlas.json.", "pasta", required: true),
        new("scales", "Escalas a empacotar, ex.: 0.5,1,1.5,2,3 (precisa incluir 1). Padrão: todas as escalas com exportação completa.", "lista"),
        new("max-page", $"Maior lado de página em px, de 1 a {ToonAtlasLimits.MaxPageSize} (padrão {ToonAtlasLimits.MaxPageSize}); acima disso o atlas usa várias páginas.", "px"),
        new("derive-half", "Gera automaticamente a variante 0.5x (Perfil LOW) por reamostragem Lanczos-3 PMA a partir de 1x se 0.5x/ não existir.", valueName: null),
        new("bc7", "Grava também páginas sidecar comprimidas .bc7.dds (BC7 Modo 6, 4:1 VRAM) ao lado dos PNGs sem perdas.", valueName: null),
        new("single-master-scale", "Grava em disco só a escala mestra (ex.: 2x); as menores viram variantes derivadas, montadas na carga do jogo.", "escala"),
        new("palette", "Grava cada página como PNG indexado de até 256 cores quando a diferença fica dentro do limite de qualidade.", valueName: null),
    ];

    public string Name => "pack";

    public string Summary => "Empacota as exportações de um job em páginas de atlas (PNG) e no arquivo de regiões.";

    public string Usage => CliOptions.FormatUsage(Name, Summary, Options);

    public int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        var options = CliOptions.Parse(args, Options);
        var scales = options.GetValue("scales") is { } text ? PackScales.Parse(text) : null;
        var maxPage = options.GetInt32("max-page", ToonAtlasLimits.MaxPageSize, 1, ToonAtlasLimits.MaxPageSize);
        var deriveHalf = options.Has("derive-half");
        var emitBc7 = options.Has("bc7");
        float? singleMaster = options.GetValue("single-master-scale") is { } master ? PackScales.ParseSingle(master) : null;
        if (singleMaster is not null && deriveHalf)
            throw new CliUsageException("--derive-half não se aplica a --single-master-scale (a 0.5x já é derivada da mestra).");

        var outcome = AtlasJobPacker.Pack(
            new PackRequest(
                options.GetRequiredValue("job"),
                options.GetRequiredValue("exports"),
                options.GetRequiredValue("out"),
                scales,
                maxPage,
                deriveHalf,
                emitBc7,
                singleMaster,
                options.Has("palette")),
            error);

        var atlas = outcome.Atlas;
        output.WriteLine($"Atlas '{atlas.Context}' empacotado: {atlas.Drawings.Count} desenho(s), {atlas.Clips.Count} clipe(s).");
        foreach (var variant in atlas.Variants)
        {
            var pages = string.Join(", ", variant.Pages.Select(static p => $"{p.Width}x{p.Height}"));
            var origin = variant.DerivedFrom is { } from ? $", derivada da {ToonAtlasNaming.ScaleText(from)}x na carga" : string.Empty;
            output.WriteLine($"  {ToonAtlasNaming.ScaleText(variant.Scale)}x: {variant.Pages.Count} página(s) [{pages}], margem {AtlasJobPacker.MarginFor(variant.Scale)} px{origin}.");
        }

        output.WriteLine($"Gravados em '{Path.GetFullPath(options.GetRequiredValue("out"))}': {string.Join(", ", outcome.Files)}.");
        if (outcome.RemovedFiles.Count > 0)
            output.WriteLine($"Páginas antigas removidas: {string.Join(", ", outcome.RemovedFiles)}.");
        return AtlasPackerCli.ExitOk;
    }
}
