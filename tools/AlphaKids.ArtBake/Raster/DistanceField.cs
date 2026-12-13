namespace AlphaKids.ArtBake.Raster;

/// <summary>
/// Transformada de distância euclidiana exata (Felzenszwalb–Huttenlocher, O(n)) sobre máscaras binárias. É a base da tinta do
/// contorno: o anel de tinta é o conjunto de pixels a no máximo <c>r</c> pixels da silhueta, com espessura uniforme em qualquer
/// escala. Só aritmética de ponto flutuante simples (determinística).
/// </summary>
internal static class DistanceField
{
    private const float Infinity = 1e20f;

    /// <summary>
    /// Para cada pixel, o <b>quadrado</b> da distância (em pixels) até o pixel de origem mais próximo (<paramref name="source"/> verdadeiro).
    /// Sem nenhuma origem, todos os valores ficam enormes (&gt; 1e19).
    /// </summary>
    public static float[] SquaredDistanceToSet(bool[] source, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        if (source.Length != checked(width * height))
            throw new ArgumentException("O tamanho da máscara não confere com a largura × altura.", nameof(source));

        var grid = new float[source.Length];
        for (var i = 0; i < grid.Length; i++)
            grid[i] = source[i] ? 0f : Infinity;

        var size = Math.Max(width, height);
        var line = new float[size];
        var result = new float[size];
        var parabolas = new int[size];
        var bounds = new float[size + 1];

        // Colunas.
        for (var x = 0; x < width; x++)
        {
            for (var y = 0; y < height; y++)
                line[y] = grid[(y * width) + x];

            Transform1D(line, result, height, parabolas, bounds);
            for (var y = 0; y < height; y++)
                grid[(y * width) + x] = result[y];
        }

        // Linhas.
        for (var y = 0; y < height; y++)
        {
            var row = y * width;
            for (var x = 0; x < width; x++)
                line[x] = grid[row + x];

            Transform1D(line, result, width, parabolas, bounds);
            for (var x = 0; x < width; x++)
                grid[row + x] = result[x];
        }

        return grid;
    }

    private static void Transform1D(float[] f, float[] d, int n, int[] v, float[] z)
    {
        var k = 0;
        v[0] = 0;
        z[0] = -Infinity;
        z[1] = Infinity;
        for (var q = 1; q < n; q++)
        {
            float s;
            while (true)
            {
                var p = v[k];
                s = ((f[q] + ((float)q * q)) - (f[p] + ((float)p * p))) / (2f * (q - p));
                if (s > z[k] || k == 0)
                    break;

                k--;
            }

            k++;
            v[k] = q;
            z[k] = s;
            z[k + 1] = Infinity;
        }

        k = 0;
        for (var q = 0; q < n; q++)
        {
            while (z[k + 1] < q)
                k++;

            var delta = q - v[k];
            d[q] = ((float)delta * delta) + f[v[k]];
        }
    }
}
