using AlphaKids.Domain.Toon;

namespace AlphaKids.AtlasPacker;

/// <summary>
/// Verbo <c>validate --atlas &lt;arquivo&gt; [--deep]</c>: confere um atlas empacotado (regras de <see cref="ToonAtlasDocumentValidator"/>,
/// páginas presentes, IHDR com o tamanho declarado) e, com <c>--deep</c>, os pixels (extrusão, margem, regiões não vazias).
/// Código de saída 0 se válido, 2 se houver problemas ou o arquivo não puder ser lido.
/// </summary>
internal sealed class ValidateVerb : IAtlasPackerVerb
{
    private static readonly CliOption[] Options =
    [
        new("atlas", "Arquivo <contexto>.atlas.json gerado pelo verbo pack (as páginas PNG ficam na mesma pasta).", "arquivo", required: true),
        new("deep", "Verificação profunda: decodifica as páginas e confere extrusão, margem transparente e regiões não vazias."),
    ];

    public string Name => "validate";

    public string Summary => "Valida um atlas empacotado (regras, páginas e, com --deep, pixels).";

    public string Usage => CliOptions.FormatUsage(Name, Summary, Options);

    public int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        var options = CliOptions.Parse(args, Options);
        var atlasPath = options.GetRequiredValue("atlas");
        var deep = options.Has("deep");

        var result = AtlasFileValidator.Validate(atlasPath, deep);
        if (!result.IsValid)
        {
            error.WriteLine($"O atlas '{Path.GetFileName(atlasPath)}' é inválido ({result.Problems.Count} problema(s)):");
            foreach (var problem in result.Problems)
                error.WriteLine($"  - {problem}");

            return AtlasPackerCli.ExitFailure;
        }

        var atlas = result.Atlas!;
        var variants = string.Join(", ", atlas.Variants.Select(static v => $"{ToonAtlasNaming.ScaleText(v.Scale)}x ({v.Pages.Count} pág.)"));
        output.WriteLine($"Atlas '{atlas.Context}' válido: {atlas.Drawings.Count} desenho(s), {atlas.Clips.Count} clipe(s); variantes {variants}.");
        output.WriteLine(deep
            ? "Verificação profunda concluída: extrusão, margens transparentes e regiões não vazias conferidas."
            : "Verificação rápida concluída (use --deep para conferir os pixels).");
        return AtlasPackerCli.ExitOk;
    }
}
