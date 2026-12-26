using System.Numerics;
using System.Runtime.Intrinsics;

namespace AlphaKids.Domain.Imaging;

public static partial class ImageOps
{
    // Teto de memória do cache de linhas já filtradas na horizontal (16 Mi de floats = 64 MiB).
    private const int MaxResizeCacheFloats = 1 << 24;

    // Acima deste tamanho de saída a redução é dividida em faixas paralelas.
    private const long ParallelResizePixels = 200_000;

    // c · a / 255 para todo par (alfa, canal), igual ao cálculo direto.
    private static readonly float[] Premultiplied = BuildPremultipliedTable();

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
        var result = PngImage.CreateTransparent(width, height);

        // Cada linha de saída só depende das linhas de origem: imagens grandes são divididas em faixas processadas em paralelo,
        // com o mesmo resultado bit a bit.
        var bands = (long)width * height >= ParallelResizePixels ? Math.Clamp(Environment.ProcessorCount, 1, height / 16 + 1) : 1;
        if (bands == 1)
        {
            ResizeRows(source, result, xWeights, yWeights, 0, height);
        }
        else
        {
            Parallel.For(0, bands, band =>
                ResizeRows(source, result, xWeights, yWeights, (int)((long)height * band / bands), (int)((long)height * (band + 1) / bands)));
        }

        return result;
    }

    private static void ResizeRows(PngImage source, PngImage result, AxisWeights xWeights, AxisWeights yWeights, int fromRow, int toRow)
    {
        var rowFloats = result.Width * PngImage.BytesPerPixel;

        // Cache de mapeamento direto (linha de origem % capacidade): cada linha de origem é filtrada na horizontal uma única vez
        // enquanto estiver na janela vertical; com pouca memória disponível apenas refaz o trabalho (o resultado não muda).
        var capacity = Math.Max(1, Math.Min(yWeights.MaxCount + 2, MaxResizeCacheFloats / Math.Max(1, rowFloats)));
        var cache = new float[capacity * rowFloats];
        var cachedRow = new int[capacity];
        Array.Fill(cachedRow, -1);

        var premultipliedRow = new float[source.Width * PngImage.BytesPerPixel];
        var accumulator = new double[rowFloats];

        for (var y = fromRow; y < toRow; y++)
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

                AddWeighted(accumulator, line, yWeights.Weights[offset + t]);
            }

            WriteStraightAlpha(accumulator, result.GetRow(y));
        }
    }

    /// <summary><c>accumulator[k] += weight * line[k]</c> (em dupla precisão), vetorizado quando há SIMD.</summary>
    private static void AddWeighted(double[] accumulator, ReadOnlySpan<float> line, double weight)
    {
        var k = 0;
        if (Vector.IsHardwareAccelerated)
        {
            var w = new Vector<double>(weight);
            for (; k <= line.Length - Vector<float>.Count; k += Vector<float>.Count)
            {
                Vector.Widen(new Vector<float>(line[k..]), out var low, out var high);
                (new Vector<double>(accumulator, k) + (w * low)).CopyTo(accumulator, k);
                (new Vector<double>(accumulator, k + Vector<double>.Count) + (w * high)).CopyTo(accumulator, k + Vector<double>.Count);
            }
        }

        for (; k < line.Length; k++)
            accumulator[k] += weight * line[k];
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
        var table = Premultiplied;
        for (var o = 0; o < line.Length; o += PngImage.BytesPerPixel)
        {
            var a = line[o + 3];
            var row256 = a << 8;
            premultiplied[o] = table[row256 | line[o]];
            premultiplied[o + 1] = table[row256 | line[o + 1]];
            premultiplied[o + 2] = table[row256 | line[o + 2]];
            premultiplied[o + 3] = a;
        }

        var weights = xWeights.Weights;
        for (var dx = 0; dx < xWeights.First.Length; dx++)
        {
            var first = xWeights.First[dx];
            var count = xWeights.Count[dx];
            var offset = xWeights.Offset[dx];

            var redGreen = Vector128<double>.Zero;
            var blueAlpha = Vector128<double>.Zero;
            for (var t = 0; t < count; t++)
            {
                var w = Vector128.Create(weights[offset + t]);
                var pixel = Vector128.Create<float>(premultiplied.AsSpan((first + t) * PngImage.BytesPerPixel, PngImage.BytesPerPixel));
                redGreen += w * Vector128.WidenLower(pixel);
                blueAlpha += w * Vector128.WidenUpper(pixel);
            }

            var d = dx * PngImage.BytesPerPixel;
            destination[d] = (float)redGreen.GetElement(0);
            destination[d + 1] = (float)redGreen.GetElement(1);
            destination[d + 2] = (float)blueAlpha.GetElement(0);
            destination[d + 3] = (float)blueAlpha.GetElement(1);
        }
    }

    private static float[] BuildPremultipliedTable()
    {
        var table = new float[256 * 256];
        for (var a = 0; a < 256; a++)
        {
            for (var c = 0; c < 256; c++)
                table[(a << 8) | c] = c * a / 255f;
        }

        return table;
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
