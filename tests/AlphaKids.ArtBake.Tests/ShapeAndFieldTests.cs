using AlphaKids.ArtBake.Glint;
using AlphaKids.ArtBake.Raster;

namespace AlphaKids.ArtBake.Tests;

/// <summary>Transformada de distância exata, estrela do emblema e estrela de lados côncavos do brilho.</summary>
public class ShapeAndFieldTests
{
    private static bool[] Mask(int width, int height, ulong seed, int percent)
    {
        var mask = new bool[width * height];
        var state = seed;
        for (var i = 0; i < mask.Length; i++)
        {
            state = (state * 6364136223846793005UL) + 1442695040888963407UL;
            mask[i] = (int)((state >> 33) % 100) < percent;
        }

        return mask;
    }

    [Theory]
    [InlineData(13, 9, 1UL, 6)]
    [InlineData(16, 16, 2UL, 3)]
    [InlineData(7, 21, 3UL, 20)]
    public void SquaredDistanceToSet_MatchesBruteForce(int width, int height, ulong seed, int percent)
    {
        var mask = Mask(width, height, seed, percent);
        mask[0] = true; // garante ao menos uma origem

        var field = DistanceField.SquaredDistanceToSet(mask, width, height);

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var best = float.PositiveInfinity;
                for (var sy = 0; sy < height; sy++)
                {
                    for (var sx = 0; sx < width; sx++)
                    {
                        if (mask[(sy * width) + sx])
                            best = MathF.Min(best, ((x - sx) * (x - sx)) + ((y - sy) * (y - sy)));
                    }
                }

                Assert.Equal(best, field[(y * width) + x], 3);
            }
        }
    }

    [Fact]
    public void SquaredDistanceToSet_WithoutSources_IsHugeEverywhere()
    {
        var field = DistanceField.SquaredDistanceToSet(new bool[20], 5, 4);

        Assert.All(field, static d => Assert.True(d > 1e19f));
    }

    [Fact]
    public void SquaredDistanceToSet_RejectsMismatchedSizes()
    {
        Assert.Throws<ArgumentException>(static () => DistanceField.SquaredDistanceToSet(new bool[10], 3, 3));
        Assert.Throws<ArgumentOutOfRangeException>(static () => DistanceField.SquaredDistanceToSet([], 0, 3));
    }

    [Fact]
    public void StarShape_FivePointedWithTipUp_ContainsCenterAndTipsButNotTheValleys()
    {
        var star = new StarShape(outerReach: 1f, innerRatio: 0.46f, roundness: 0.1f);

        Assert.True(star.Contains(0f, 0f));
        Assert.True(star.Contains(0f, 0.95f)); // ponta de cima
        Assert.False(star.Contains(0f, 1.2f));
        Assert.False(star.Contains(0.9f, 0.9f));
        Assert.False(star.Contains(0f, -0.9f)); // embaixo, entre as duas pontas de baixo, há um vale e não uma ponta
        Assert.True(star.Contains(0f, -0.3f));
    }

    [Fact]
    public void StarShape_IsSymmetricAboutTheVerticalAxisAndHasFiveFoldSymmetry()
    {
        var star = new StarShape(1f, 0.46f, 0.1f);
        for (var i = 0; i < 200; i++)
        {
            var x = ((i * 37 % 41) / 20f) - 1f;
            var y = ((i * 53 % 43) / 21f) - 1f;
            Assert.Equal(star.Contains(x, y), star.Contains(-x, y));

            var angle = 2f * MathF.PI / 5f;
            var rx = (x * MathF.Cos(angle)) - (y * MathF.Sin(angle));
            var ry = (x * MathF.Sin(angle)) + (y * MathF.Cos(angle));
            Assert.Equal(star.SignedDistance(x, y), star.SignedDistance(rx, ry), 3);
        }
    }

    [Fact]
    public void StarShape_SignedDistance_IsNegativeInsideAndPositiveOutside()
    {
        var star = new StarShape(1f, 0.46f, 0.1f);

        Assert.True(star.SignedDistance(0f, 0f) < 0f);
        Assert.True(star.SignedDistance(2f, 2f) > 0f);
        Assert.Equal(0f, star.DistanceOutside(0f, 0f));
        Assert.True(star.DistanceOutside(2f, 0f) > 0.5f);
    }

    [Fact]
    public void StarShape_InvalidParameters_Throw()
    {
        Assert.Throws<ArgumentOutOfRangeException>(static () => new StarShape(0f, 0.5f, 0f));
        Assert.Throws<ArgumentOutOfRangeException>(static () => new StarShape(1f, 1f, 0f));
        Assert.Throws<ArgumentOutOfRangeException>(static () => new StarShape(1f, 0.5f, 1f));
        Assert.Throws<ArgumentOutOfRangeException>(static () => new StarShape(float.NaN, 0.5f, 0f));
    }

    [Fact]
    public void FourPointStar_HasConcaveSidesAndFourTips()
    {
        const float R = 10f;
        var concavity = FourPointStar.DefaultConcavity;

        Assert.True(FourPointStar.Contains(0f, 0f, R, concavity));
        Assert.True(FourPointStar.Contains(R * 0.97f, 0f, R, concavity));
        Assert.True(FourPointStar.Contains(0f, -R * 0.97f, R, concavity));
        Assert.False(FourPointStar.Contains(R * 1.05f, 0f, R, concavity));

        // Lados côncavos: a diagonal fica quase toda vazia (o ponto médio do segmento entre duas pontas está FORA da estrela).
        Assert.False(FourPointStar.Contains(R * 0.5f, R * 0.5f, R, concavity));
        Assert.True(FourPointStar.Contains(R * 0.2f, R * 0.2f, R, concavity));
    }

    [Fact]
    public void FourPointStar_IsSymmetricInBothAxes()
    {
        for (var i = 0; i < 100; i++)
        {
            var x = ((i * 31 % 23) - 11) / 1.1f;
            var y = ((i * 47 % 29) - 14) / 1.4f;
            var inside = FourPointStar.Contains(x, y, 10f, 1.1f);
            Assert.Equal(inside, FourPointStar.Contains(-x, y, 10f, 1.1f));
            Assert.Equal(inside, FourPointStar.Contains(x, -y, 10f, 1.1f));
            Assert.Equal(inside, FourPointStar.Contains(y, x, 10f, 1.1f));
        }
    }
}
