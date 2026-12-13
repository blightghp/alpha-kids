using AlphaKids.Domain.Toon;

namespace AlphaKids.AtlasPacker;

/// <summary>Leitura da opção <c>--scales</c> (lista separada por vírgulas, sem cultura) do verbo <c>pack</c>.</summary>
internal static class PackScales
{
    /// <summary>
    /// Interpreta <c>0.5,1,1.5,2,3</c> (qualquer subconjunto que inclua <c>1</c>): só valores de
    /// <see cref="ToonRenderProfiles.SupportedPackScales"/>, sem repetição; devolve em ordem crescente.
    /// </summary>
    /// <exception cref="CliUsageException">Valor desconhecido, repetido ou lista sem a escala 1.</exception>
    public static IReadOnlyList<float> Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var scales = new List<float>();
        foreach (var part in text.Split(','))
        {
            if (!ToonAtlasNaming.TryParseScale(part.Trim(), out var scale))
            {
                throw new CliUsageException(
                    $"Escala inválida em --scales: '{PackFiles.Printable(part)}'. Use valores de {AllowedText()} separados por vírgula (ponto como separador decimal).");
            }

            if (scales.Contains(scale))
                throw new CliUsageException($"Escala repetida em --scales: {ToonAtlasNaming.ScaleText(scale)}.");

            scales.Add(scale);
        }

        if (!scales.Contains(1f))
            throw new CliUsageException("A lista de --scales deve incluir a escala 1 (variante 720p obrigatória).");

        scales.Sort();
        return scales;
    }

    /// <summary>Texto das escalas aceitas (<c>0.5, 1, 1.5, 2, 3</c>).</summary>
    public static string AllowedText() =>
        string.Join(", ", ToonRenderProfiles.SupportedPackScales.Select(static s => ToonAtlasNaming.ScaleText(s)));
}
