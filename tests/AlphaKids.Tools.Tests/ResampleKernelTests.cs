using AlphaKids.AtlasPacker;

namespace AlphaKids.Tools.Tests;

/// <summary>Núcleos de reamostragem: <c>sin(πx)</c> determinístico, Lanczos3 e os pesos de cada eixo.</summary>
public sealed class ResampleKernelTests
{
    // ───────────────────────────── SinPi ─────────────────────────────

    [Fact]
    public void SinPi_AgreesWithTheBclOnADenseGrid()
    {
        for (var i = -3000; i <= 3000; i++)
        {
            var x = i / 1000.0;
            Assert.InRange(Math.Abs(ResampleMath.SinPi(x) - Math.Sin(Math.PI * x)), 0.0, 1e-12);
        }

        var rng = new Lcg(5);
        for (var i = 0; i < 2000; i++)
        {
            var x = (rng.NextUInt32() / (double)uint.MaxValue * 40.0) - 20.0;
            Assert.InRange(Math.Abs(ResampleMath.SinPi(x) - Math.Sin(Math.PI * x)), 0.0, 1e-11);
        }
    }

    [Fact]
    public void SinPi_IsExactlyZeroAtIntegersAndExactlyPlusMinusOneAtHalves()
    {
        for (var k = -10; k <= 10; k++)
            Assert.Equal(0.0, ResampleMath.SinPi(k));

        for (var k = -4; k <= 4; k++)
        {
            var expectedSign = ((k % 2) + 2) % 2 == 0 ? 1.0 : -1.0; // sin(π(k + 0,5)) = (−1)^k
            Assert.InRange(Math.Abs(ResampleMath.SinPi(k + 0.5) - expectedSign), 0.0, 1e-15);
        }
    }

    [Fact]
    public void SinPi_IsOddAndPeriodic()
    {
        foreach (var x in new[] { 0.1, 0.25, 0.3, 0.49, 0.77, 1.3, 2.9 })
        {
            Assert.InRange(Math.Abs(ResampleMath.SinPi(-x) + ResampleMath.SinPi(x)), 0.0, 1e-15);
            Assert.InRange(Math.Abs(ResampleMath.SinPi(x + 2.0) - ResampleMath.SinPi(x)), 0.0, 1e-14);
        }
    }

    [Fact]
    public void SinPi_ReturnsNaNForNonFiniteInput()
    {
        Assert.True(double.IsNaN(ResampleMath.SinPi(double.NaN)));
        Assert.True(double.IsNaN(ResampleMath.SinPi(double.PositiveInfinity)));
        Assert.True(double.IsNaN(ResampleMath.SinPi(double.NegativeInfinity)));
    }

    // ───────────────────────────── Lanczos3 ─────────────────────────────

    [Fact]
    public void Lanczos3_HasUnitCenterZerosAtIntegersAndIsZeroOutsideTheSupport()
    {
        Assert.Equal(1.0, ResampleMath.Lanczos3(0.0));
        foreach (var x in new[] { 1.0, 2.0, 3.0, 3.5, 10.0, 1e9 })
        {
            Assert.Equal(0.0, ResampleMath.Lanczos3(x));
            Assert.Equal(0.0, ResampleMath.Lanczos3(-x));
        }
    }

    [Fact]
    public void Lanczos3_IsSymmetricAndMatchesTheClosedFormOnAGrid()
    {
        static double Sinc(double x) => Math.Sin(Math.PI * x) / (Math.PI * x);

        for (var i = 1; i < 3000; i++)
        {
            var x = i / 1000.0;
            Assert.Equal(ResampleMath.Lanczos3(x), ResampleMath.Lanczos3(-x));
            Assert.InRange(Math.Abs(ResampleMath.Lanczos3(x) - (Sinc(x) * Sinc(x / 3.0))), 0.0, 1e-12);
        }
    }

    [Fact]
    public void Lanczos3_HasTheExpectedLobeSigns()
    {
        Assert.True(ResampleMath.Lanczos3(0.5) > 0.6); // ≈ 0,6079
        Assert.True(ResampleMath.Lanczos3(1.5) < 0.0); // 1º lóbulo negativo
        Assert.True(ResampleMath.Lanczos3(2.5) > 0.0); // 2º lóbulo positivo
        Assert.InRange(ResampleMath.Lanczos3(0.5), 0.6079, 0.6080);
    }

    // ───────────────────────────── AxisWeights ─────────────────────────────

    [Fact]
    public void BoxWeights_ThreeToTwo_AreTheExactFractionalAreas()
    {
        var weights = AxisWeights.Build(3, 2, ResizeFilter.Box);

        Assert.Equal([0, 1], weights.First);
        Assert.Equal([2, 2], weights.Count);
        Assert.Equal(2, weights.MaxCount);
        Assert.Equal(4, weights.Weights.Length);
        Assert.InRange(Math.Abs(weights.Weights[0] - (2.0 / 3.0)), 0.0, 1e-15);
        Assert.InRange(Math.Abs(weights.Weights[1] - (1.0 / 3.0)), 0.0, 1e-15);
        Assert.InRange(Math.Abs(weights.Weights[2] - (1.0 / 3.0)), 0.0, 1e-15);
        Assert.InRange(Math.Abs(weights.Weights[3] - (2.0 / 3.0)), 0.0, 1e-15);
    }

    [Fact]
    public void BoxWeights_IntegerRatiosAndUpscaling_HaveTheObviousShape()
    {
        var half = AxisWeights.Build(4, 2, ResizeFilter.Box);
        Assert.Equal([0, 2], half.First);
        Assert.Equal([2, 2], half.Count);
        Assert.All(half.Weights, w => Assert.Equal(0.5, w));

        var upscale = AxisWeights.Build(2, 4, ResizeFilter.Box);
        Assert.Equal([0, 0, 1, 1], upscale.First);
        Assert.Equal([1, 1, 1, 1], upscale.Count);
        Assert.All(upscale.Weights, w => Assert.Equal(1.0, w));
    }

    [Fact]
    public void BoxWeights_AreExactMultiplesOfTheSourceSizeFraction()
    {
        foreach (var (source, destination) in new[] { (7, 3), (10, 4), (100, 33), (3, 7), (8191, 4093), (5, 5) })
        {
            var weights = AxisWeights.Build(source, destination, ResizeFilter.Box);

            // Cada peso é (sobreposição inteira) / source — e as sobreposições de um destino somam exatamente source.
            for (var i = 0; i < destination; i++)
            {
                long overlapSum = 0;
                for (var t = 0; t < weights.Count[i]; t++)
                {
                    var scaled = weights.Weights[weights.Offset[i] + t] * source;
                    var rounded = Math.Round(scaled);
                    Assert.InRange(Math.Abs(scaled - rounded), 0.0, 1e-9);
                    overlapSum += (long)rounded;
                }

                Assert.Equal(source, overlapSum);
            }
        }
    }

    [Theory]
    [InlineData(ResizeFilter.Box)]
    [InlineData(ResizeFilter.Lanczos3)]
    public void Weights_AreNormalizedWellFormedAndInsideTheSourceForManyShapes(ResizeFilter filter)
    {
        foreach (var (source, destination) in new[]
        {
            (1, 1), (1, 7), (7, 1), (2, 1), (1, 2), (3, 2), (2, 3), (9, 4), (4, 9), (64, 48), (48, 64), (100, 33), (33, 100), (1000, 3), (3, 1000), (8192, 8192), (8192, 1),
        })
        {
            var weights = AxisWeights.Build(source, destination, filter);

            Assert.Equal(destination, weights.First.Length);
            Assert.Equal(destination, weights.Count.Length);
            Assert.Equal(destination, weights.Offset.Length);

            var expectedOffset = 0;
            for (var i = 0; i < destination; i++)
            {
                Assert.True(weights.Count[i] >= 1, $"{filter} {source}→{destination} destino {i}");
                Assert.True(weights.First[i] >= 0 && weights.First[i] + weights.Count[i] <= source, $"{filter} {source}→{destination} destino {i}");
                Assert.Equal(expectedOffset, weights.Offset[i]);
                expectedOffset += weights.Count[i];

                var sum = 0.0;
                for (var t = 0; t < weights.Count[i]; t++)
                    sum += weights.Weights[weights.Offset[i] + t];

                Assert.InRange(Math.Abs(sum - 1.0), 0.0, 1e-12);
            }

            Assert.Equal(expectedOffset, weights.Weights.Length);
            Assert.Equal(weights.Count.Max(), weights.MaxCount);
        }
    }

    [Theory]
    [InlineData(ResizeFilter.Box)]
    [InlineData(ResizeFilter.Lanczos3)]
    public void Weights_AreMirrorSymmetric(ResizeFilter filter)
    {
        foreach (var (source, destination) in new[] { (11, 4), (4, 11), (9, 3), (10, 7), (7, 10), (50, 13) })
        {
            var weights = AxisWeights.Build(source, destination, filter);

            for (var i = 0; i < destination; i++)
            {
                var direct = Dense(weights, i, source);
                var mirrored = Dense(weights, destination - 1 - i, source);
                for (var j = 0; j < source; j++)
                    Assert.InRange(Math.Abs(direct[j] - mirrored[source - 1 - j]), 0.0, 1e-12);
            }
        }
    }

    [Fact]
    public void LanczosWeights_WidenTheSupportWhenReducingAndKeepItWhenEnlarging()
    {
        var reduce = AxisWeights.Build(100, 10, ResizeFilter.Lanczos3);
        var enlarge = AxisWeights.Build(10, 100, ResizeFilter.Lanczos3);

        // Reduzindo 10×, o suporte (±3 pixels de destino) cobre ~60 pixels de origem; ampliando, só ~6.
        Assert.InRange(reduce.MaxCount, 55, 61);
        Assert.InRange(enlarge.MaxCount, 5, 7);
    }

    [Fact]
    public void Build_RejectsNonPositiveSizes()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => AxisWeights.Build(0, 4, ResizeFilter.Box));
        Assert.Throws<ArgumentOutOfRangeException>(() => AxisWeights.Build(4, 0, ResizeFilter.Lanczos3));
        Assert.Throws<ArgumentOutOfRangeException>(() => AxisWeights.Build(-1, 4, ResizeFilter.Box));
    }

    private static double[] Dense(AxisWeights weights, int destinationIndex, int sourceSize)
    {
        var dense = new double[sourceSize];
        for (var t = 0; t < weights.Count[destinationIndex]; t++)
            dense[weights.First[destinationIndex] + t] = weights.Weights[weights.Offset[destinationIndex] + t];

        return dense;
    }
}
