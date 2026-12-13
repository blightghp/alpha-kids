namespace AlphaKids.AtlasPacker;

public static partial class ImageOps
{
    // Teto de memória do cache de linhas já filtradas na horizontal (16 Mi de floats = 64 MiB).
    private const int MaxResizeCacheFloats = 1 << 24;

    /// <summary>
    /// Reamostra a imagem (alfa direto na entrada e na saída) <b>em espaço pré-multiplicado</b> e em ponto flutuante: cada pixel é
    /// multiplicado pelo seu alfa, os pesos do filtro (<see cref="ResizeFilter"/>) são aplicados primeiro na horizontal e depois na
    /// vertical e só no fim a cor volta a alfa direto (<c>c = C·255/A</c>, arredondada). Assim a cor de pixels transparentes
    /// não contamina as bordas — a redução de uma borda meio transparente <b>não escurece</b> a cor (ADR-0028). Pensado para reduções
    /// (3× → 2×, 1,5×, 1×); ampliações funcionam, mas não são o caso de uso. Saída com alfa que arredonda a 0 vira (0, 0, 0, 0).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Dimensões de destino fora de <c>[1, <see cref="PngImage.MaxDimension"/>]</c> ou filtro desconhecido.</exception>
    public static PngImage Resize(PngImage source, int width, int height, ResizeFilter filter)
    {
        ArgumentNullException.ThrowIfNull(source);
        PngImage.ValidateDimensions(width, height);
        if (filter is not (ResizeFilter.Box or ResizeFilter.Lanczos3))
            throw new ArgumentOutOfRangeException(nameof(filter), filter, "Filtro de reamostragem desconhecido.");

        if (width == source.Width && height == source.Height)
            return source.Clone();

        var xWeights = AxisWeights.Build(source.Width, width, filter);
        var yWeights = AxisWeights.Build(source.Height, height, filter);

        // Cache de mapeamento direto (linha de origem % capacidade): cada linha de origem é filtrada na horizontal uma única vez
        // enquanto estiver na janela vertical; com pouca memória disponível apenas refaz o trabalho (o resultado não muda).
        var rowFloats = width * PngImage.BytesPerPixel;
        var capacity = Math.Clamp(MaxResizeCacheFloats / rowFloats, 1, yWeights.MaxCount);
        var cache = new float[capacity * rowFloats];
        var cachedRow = new int[capacity];
        Array.Fill(cachedRow, -1);

        var premultipliedRow = new float[source.Width * PngImage.BytesPerPixel];
        var accumulator = new double[rowFloats];
        var result = PngImage.CreateTransparent(width, height);

        for (var y = 0; y < height; y++)
        {
            Array.Clear(accumulator);
            var first = yWeights.First[y];
            var count = yWeights.Count[y];
            var offset = yWeights.Offset[y];

            for (var t = 0; t < count; t++)
            {
                var sourceRow = first + t;
                var slot = sourceRow % capacity;
                var line = cache.AsSpan(slot * rowFloats, rowFloats);
                if (cachedRow[slot] != sourceRow)
                {
                    ResampleRowHorizontally(source, sourceRow, xWeights, premultipliedRow, line);
                    cachedRow[slot] = sourceRow;
                }

                var weight = yWeights.Weights[offset + t];
                for (var k = 0; k < rowFloats; k++)
                    accumulator[k] += weight * line[k];
            }

            WriteStraightAlpha(accumulator, result.GetRow(y));
        }

        return result;
    }

    /// <summary>Pré-multiplica a linha de origem (cores em 0..255 × alfa/255; alfa em 0..255) e aplica os pesos horizontais.</summary>
    private static void ResampleRowHorizontally(
        PngImage source,
        int row,
        AxisWeights xWeights,
        float[] premultiplied,
        Span<float> destination)
    {
        var line = source.Pixels.AsSpan(row * source.Stride, source.Stride);
        for (var o = 0; o < line.Length; o += PngImage.BytesPerPixel)
        {
            int a = line[o + 3];
            premultiplied[o] = line[o] * a / 255f;
            premultiplied[o + 1] = line[o + 1] * a / 255f;
            premultiplied[o + 2] = line[o + 2] * a / 255f;
            premultiplied[o + 3] = a;
        }

        var weights = xWeights.Weights;
        for (var dx = 0; dx < xWeights.First.Length; dx++)
        {
            var first = xWeights.First[dx];
            var count = xWeights.Count[dx];
            var offset = xWeights.Offset[dx];

            double r = 0, g = 0, b = 0, alpha = 0;
            for (var t = 0; t < count; t++)
            {
                var w = weights[offset + t];
                var p = (first + t) * PngImage.BytesPerPixel;
                r += w * premultiplied[p];
                g += w * premultiplied[p + 1];
                b += w * premultiplied[p + 2];
                alpha += w * premultiplied[p + 3];
            }

            var d = dx * PngImage.BytesPerPixel;
            destination[d] = (float)r;
            destination[d + 1] = (float)g;
            destination[d + 2] = (float)b;
            destination[d + 3] = (float)alpha;
        }
    }

    /// <summary>
    /// Converte uma linha pré-multiplicada em ponto flutuante para RGBA8 de alfa direto. A cor é recuperada com o alfa <b>bruto</b>
    /// (<c>c = C·255/A</c>) — o Lanczos pode passar de 255 ou ficar negativo, mas a razão C/A continua correta, então só o
    /// resultado final é limitado a [0, 255] (limitar o alfa antes distorceria a cor). Alfa que arredonda a 0 zera o pixel.
    /// </summary>
    private static void WriteStraightAlpha(ReadOnlySpan<double> accumulator, Span<byte> destination)
    {
        for (var o = 0; o < destination.Length; o += PngImage.BytesPerPixel)
        {
            var a = accumulator[o + 3];
            if (!(a >= 0.5))
            {
                destination[o] = 0;
                destination[o + 1] = 0;
                destination[o + 2] = 0;
                destination[o + 3] = 0;
                continue;
            }

            var scale = 255.0 / a;
            destination[o] = ToByte(accumulator[o] * scale);
            destination[o + 1] = ToByte(accumulator[o + 1] * scale);
            destination[o + 2] = ToByte(accumulator[o + 2] * scale);
            destination[o + 3] = ToByte(a);
        }
    }

    /// <summary>Arredonda (metade para cima) e limita a [0, 255].</summary>
    private static byte ToByte(double value)
    {
        if (!(value > 0.0))
            return 0;

        return value >= 254.5 ? (byte)255 : (byte)(value + 0.5);
    }
}
