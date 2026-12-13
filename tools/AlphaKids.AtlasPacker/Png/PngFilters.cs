namespace AlphaKids.AtlasPacker;

/// <summary>Os cinco filtros de linha do PNG (método de filtro 0): direto e inverso.</summary>
internal static class PngFilters
{
    public const int None = 0;
    public const int Sub = 1;
    public const int Up = 2;
    public const int Average = 3;
    public const int Paeth = 4;

    /// <summary>Quantidade de tipos de filtro definidos pela especificação.</summary>
    public const int FilterCount = 5;

    /// <summary>
    /// Desfaz o filtro de uma linha, no lugar. <paramref name="previous"/> é a linha anterior <b>já desfiltrada</b> (zeros na
    /// primeira linha de cada passo) e <paramref name="bytesPerPixel"/> é a distância ao byte do "pixel à esquerda"
    /// (1 para profundidades menores que 8 bits).
    /// </summary>
    /// <exception cref="FormatException">Tipo de filtro desconhecido.</exception>
    public static void Unfilter(int filterType, Span<byte> row, ReadOnlySpan<byte> previous, int bytesPerPixel)
    {
        var n = row.Length;
        switch (filterType)
        {
            case None:
                break;

            case Sub:
                for (var i = bytesPerPixel; i < n; i++)
                    row[i] = (byte)(row[i] + row[i - bytesPerPixel]);
                break;

            case Up:
                for (var i = 0; i < n; i++)
                    row[i] = (byte)(row[i] + previous[i]);
                break;

            case Average:
                for (var i = 0; i < n && i < bytesPerPixel; i++)
                    row[i] = (byte)(row[i] + (previous[i] >> 1));
                for (var i = bytesPerPixel; i < n; i++)
                    row[i] = (byte)(row[i] + ((row[i - bytesPerPixel] + previous[i]) >> 1));
                break;

            case Paeth:
                // Sem pixel à esquerda (a = c = 0) o preditor Paeth vale exatamente o byte de cima.
                for (var i = 0; i < n && i < bytesPerPixel; i++)
                    row[i] = (byte)(row[i] + previous[i]);
                for (var i = bytesPerPixel; i < n; i++)
                    row[i] = (byte)(row[i] + PaethPredictor(row[i - bytesPerPixel], previous[i], previous[i - bytesPerPixel]));
                break;

            default:
                throw new FormatException($"PNG inválido: tipo de filtro de linha {filterType} desconhecido (esperado 0 a 4).");
        }
    }

    /// <summary>
    /// Aplica o filtro a uma linha <b>bruta</b> (sem filtro), gravando o resultado em <paramref name="destination"/>
    /// (mesmo comprimento que <paramref name="row"/>). Inverso exato de <see cref="Unfilter"/>.
    /// </summary>
    public static void Filter(int filterType, ReadOnlySpan<byte> row, ReadOnlySpan<byte> previous, Span<byte> destination, int bytesPerPixel)
    {
        var n = row.Length;
        switch (filterType)
        {
            case None:
                row.CopyTo(destination);
                break;

            case Sub:
                for (var i = 0; i < n; i++)
                    destination[i] = (byte)(row[i] - (i >= bytesPerPixel ? row[i - bytesPerPixel] : 0));
                break;

            case Up:
                for (var i = 0; i < n; i++)
                    destination[i] = (byte)(row[i] - previous[i]);
                break;

            case Average:
                for (var i = 0; i < n; i++)
                {
                    var left = i >= bytesPerPixel ? row[i - bytesPerPixel] : 0;
                    destination[i] = (byte)(row[i] - ((left + previous[i]) >> 1));
                }

                break;

            case Paeth:
                for (var i = 0; i < n; i++)
                {
                    var left = i >= bytesPerPixel ? row[i - bytesPerPixel] : 0;
                    var upLeft = i >= bytesPerPixel ? previous[i - bytesPerPixel] : 0;
                    destination[i] = (byte)(row[i] - PaethPredictor(left, previous[i], upLeft));
                }

                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(filterType), filterType, "Tipo de filtro de linha desconhecido (esperado 0 a 4).");
        }
    }

    /// <summary>Preditor Paeth da especificação PNG (a = esquerda, b = acima, c = acima à esquerda).</summary>
    public static int PaethPredictor(int a, int b, int c)
    {
        var p = a + b - c;
        var pa = Math.Abs(p - a);
        var pb = Math.Abs(p - b);
        var pc = Math.Abs(p - c);
        if (pa <= pb && pa <= pc)
            return a;

        return pb <= pc ? b : c;
    }
}
