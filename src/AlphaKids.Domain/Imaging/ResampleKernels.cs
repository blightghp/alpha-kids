namespace AlphaKids.Domain.Imaging;

/// <summary>Filtro de reamostragem de <see cref="ImageOps.Resize"/>.</summary>
public enum ResizeFilter
{
    /// <summary>
    /// Média ponderada pela área exata coberta (aritmética inteira nas bordas dos pesos): para reduções é o filtro "caixa"
    /// correto mesmo com razões fracionárias (3→2, 3→1,5...). Barato e sem halos; levemente suave.
    /// </summary>
    Box = 0,

    /// <summary>Lanczos de 3 lóbulos, com o suporte alargado pela razão nas reduções (mais nítido que o Box; pode "tocar" nas bordas duras).</summary>
    Lanczos3 = 1,
}

/// <summary>Funções do núcleo de reamostragem, usando só +, −, × e ÷ (IEEE-754) para resultados idênticos em qualquer plataforma.</summary>
internal static class ResampleMath
{
    private const int SinTerms = 12;

    // Coeficientes de Taylor de sin(t) = t · Σ c[k] · t^(2k), com c[k] = (−1)^k / (2k+1)!.
    private static readonly double[] SinCoefficients = BuildSinCoefficients();

    /// <summary>
    /// <c>sin(π·x)</c> determinístico: redução exata de <paramref name="x"/> a <c>[0, 0,5]</c> por periodicidade e simetria
    /// (zeros exatos nos inteiros) e polinômio de Taylor de grau 23 (erro de arredondamento da ordem de 1e-16).
    /// </summary>
    public static double SinPi(double x)
    {
        if (!double.IsFinite(x))
            return double.NaN;

        var r = x - (2.0 * Math.Floor(x * 0.5)); // [0, 2)
        var sign = 1.0;
        if (r >= 1.0)
        {
            r -= 1.0;
            sign = -1.0;
        }

        if (r > 0.5)
            r = 1.0 - r;

        if (r == 0.0)
            return 0.0;

        var t = Math.PI * r;
        var t2 = t * t;
        var p = SinCoefficients[SinTerms - 1];
        for (var k = SinTerms - 2; k >= 0; k--)
            p = (p * t2) + SinCoefficients[k];

        return sign * t * p;
    }

    /// <summary>Núcleo de Lanczos de 3 lóbulos: <c>sinc(x)·sinc(x/3)</c> para <c>|x| &lt; 3</c>, senão 0.</summary>
    public static double Lanczos3(double x)
    {
        var ax = Math.Abs(x);
        if (ax >= 3.0)
            return 0.0;

        if (ax < 1e-12)
            return 1.0;

        var px = Math.PI * ax;
        return 3.0 * SinPi(ax) * SinPi(ax / 3.0) / (px * px);
    }

    private static double[] BuildSinCoefficients()
    {
        var c = new double[SinTerms];
        var factorial = 1.0; // (2k+1)!
        for (var k = 0; k < SinTerms; k++)
        {
            if (k > 0)
                factorial *= 2.0 * k * ((2.0 * k) + 1.0);

            c[k] = ((k & 1) == 0 ? 1.0 : -1.0) / factorial;
        }

        return c;
    }
}

/// <summary>
/// Pesos de reamostragem de um eixo: para cada índice de destino, a faixa contígua de pixels de origem que contribui
/// (<see cref="First"/>, <see cref="Count"/>) e seus pesos (<see cref="Weights"/> a partir de <see cref="Offset"/>), normalizados para somar 1.
/// </summary>
internal sealed class AxisWeights
{
    private AxisWeights(int[] first, int[] count, int[] offset, double[] weights)
    {
        First = first;
        Count = count;
        Offset = offset;
        Weights = weights;
        MaxCount = count.Max();
    }

    public int[] First { get; }

    public int[] Count { get; }

    public int[] Offset { get; }

    public double[] Weights { get; }

    /// <summary>Maior quantidade de pixels de origem que contribuem para um único destino.</summary>
    public int MaxCount { get; }

    public static AxisWeights Build(int sourceSize, int destinationSize, ResizeFilter filter)
    {
        if (sourceSize < 1)
            throw new ArgumentOutOfRangeException(nameof(sourceSize), sourceSize, "O tamanho de origem deve ser positivo.");

        if (destinationSize < 1)
            throw new ArgumentOutOfRangeException(nameof(destinationSize), destinationSize, "O tamanho de destino deve ser positivo.");

        var first = new int[destinationSize];
        var count = new int[destinationSize];
        var offset = new int[destinationSize];
        var weights = new List<double>();

        if (filter == ResizeFilter.Box)
            BuildBox(sourceSize, destinationSize, first, count, offset, weights);
        else
            BuildLanczos(sourceSize, destinationSize, first, count, offset, weights);

        return new AxisWeights(first, count, offset, weights.ToArray());
    }

    /// <summary>
    /// Área exata: o destino <c>i</c> cobre <c>[i·S, (i+1)·S)</c> e o pixel de origem <c>j</c> cobre <c>[j·D, (j+1)·D)</c>
    /// (ambos em unidades de 1/D de pixel de origem), então a sobreposição é um inteiro e o peso é <c>sobreposição / S</c>.
    /// </summary>
    private static void BuildBox(int sourceSize, int destinationSize, int[] first, int[] count, int[] offset, List<double> weights)
    {
        long source = sourceSize;
        long destination = destinationSize;
        for (var i = 0; i < destinationSize; i++)
        {
            var lo = i * source;
            var hi = lo + source;
            var firstSource = (int)(lo / destination);
            var lastSource = (int)((hi - 1) / destination);

            first[i] = firstSource;
            count[i] = lastSource - firstSource + 1;
            offset[i] = weights.Count;
            for (var j = firstSource; j <= lastSource; j++)
            {
                var overlap = Math.Min(hi, (j + 1L) * destination) - Math.Max(lo, j * destination);
                weights.Add((double)overlap / source);
            }
        }
    }

    /// <summary>
    /// Lanczos3: centro do destino em <c>(i + 0,5)·razão</c>, suporte <c>3·max(1, razão)</c>; pesos fora da imagem são descartados
    /// e o restante é renormalizado (as bordas não escurecem).
    /// </summary>
    private static void BuildLanczos(int sourceSize, int destinationSize, int[] first, int[] count, int[] offset, List<double> weights)
    {
        var ratio = (double)sourceSize / destinationSize;
        var filterScale = Math.Max(1.0, ratio);
        var support = 3.0 * filterScale;

        for (var i = 0; i < destinationSize; i++)
        {
            var center = (i + 0.5) * ratio;
            var jMin = Math.Max(0, (int)Math.Floor(center - support - 0.5) + 1);
            var jMax = Math.Min(sourceSize - 1, (int)Math.Ceiling(center + support - 0.5) - 1);

            var start = weights.Count;
            offset[i] = start;

            var sum = 0.0;
            for (var j = jMin; j <= jMax; j++)
            {
                var w = ResampleMath.Lanczos3((j + 0.5 - center) / filterScale);
                weights.Add(w);
                sum += w;
            }

            if (jMax >= jMin && sum > 1e-9)
            {
                for (var k = start; k < weights.Count; k++)
                    weights[k] /= sum;

                first[i] = jMin;
                count[i] = jMax - jMin + 1;
            }
            else
            {
                // Não deveria ocorrer; por robustez usa o pixel de origem mais próximo.
                weights.RemoveRange(start, weights.Count - start);
                first[i] = Math.Clamp((int)Math.Floor(center), 0, sourceSize - 1);
                count[i] = 1;
                weights.Add(1.0);
            }
        }
    }
}
