using AlphaKids.Domain.Toon;

namespace AlphaKids.Domain.Tests;

/// <summary>
/// Pacote TA-02 — política de escala e orçamento de textura (docs/toon2d/02 §7): a variante é a menor escala disponível ≥ escala
/// de render, limitada pelo tier, e o carregador recusa estourar o orçamento caindo para a variante menor seguinte.
/// </summary>
public sealed class StageTA02ToonAtlasScalePolicyTests
{
    private const long Mb = 1024L * 1024L;

    private static readonly float[] AllScales = [1f, 1.5f, 2f, 3f];

    private static ToonRenderProfile Tier(ToonRenderTier tier) => ToonRenderProfiles.ForTier(tier);

    private static float Wanted(IReadOnlyList<float> available, float renderScale, ToonRenderTier tier) =>
        ToonAtlasScalePolicy.WantedScale(available, renderScale, Tier(tier).AtlasScale);

    // ───────────────────────────── WantedScale ─────────────────────────────

    [Theory]
    [InlineData(ToonRenderTier.Essential, 1f, 1f)]
    [InlineData(ToonRenderTier.Essential, 1.25f, 1f)]
    [InlineData(ToonRenderTier.Essential, 1.5f, 1f)]
    [InlineData(ToonRenderTier.Essential, 2f, 1f)]
    [InlineData(ToonRenderTier.Essential, 3f, 1f)]
    [InlineData(ToonRenderTier.Standard, 1f, 1f)]
    [InlineData(ToonRenderTier.Standard, 1.25f, 1.5f)]
    [InlineData(ToonRenderTier.Standard, 1.5f, 1.5f)]
    [InlineData(ToonRenderTier.Standard, 2f, 1.5f)]
    [InlineData(ToonRenderTier.Standard, 3f, 1.5f)]
    [InlineData(ToonRenderTier.Rich, 1f, 1f)]
    [InlineData(ToonRenderTier.Rich, 1.25f, 1.5f)]
    [InlineData(ToonRenderTier.Rich, 1.5f, 1.5f)]
    [InlineData(ToonRenderTier.Rich, 2f, 2f)]
    [InlineData(ToonRenderTier.Rich, 3f, 2f)]
    [InlineData(ToonRenderTier.Showcase, 1f, 1f)]
    [InlineData(ToonRenderTier.Showcase, 1.25f, 1.5f)]
    [InlineData(ToonRenderTier.Showcase, 1.5f, 1.5f)]
    [InlineData(ToonRenderTier.Showcase, 2f, 2f)]
    [InlineData(ToonRenderTier.Showcase, 3f, 3f)]
    public void WantedScale_FullTierByRenderScaleTable(ToonRenderTier tier, float renderScale, float expected)
    {
        Assert.Equal(expected, Wanted(AllScales, renderScale, tier));
    }

    [Theory]
    [InlineData(ToonRenderTier.Essential, 1f, 1f)]
    [InlineData(ToonRenderTier.Essential, 3f, 1f)]
    [InlineData(ToonRenderTier.Standard, 1f, 1f)]
    [InlineData(ToonRenderTier.Standard, 1.25f, 1f)] // 2x excede o limite de 1,5x e não há 1,5x: desce para 1x
    [InlineData(ToonRenderTier.Standard, 3f, 1f)]
    [InlineData(ToonRenderTier.Rich, 1f, 1f)]
    [InlineData(ToonRenderTier.Rich, 1.25f, 2f)]
    [InlineData(ToonRenderTier.Rich, 1.5f, 2f)]
    [InlineData(ToonRenderTier.Rich, 2f, 2f)]
    [InlineData(ToonRenderTier.Rich, 3f, 2f)] // nenhuma ≥ 3: a maior disponível
    [InlineData(ToonRenderTier.Showcase, 1.25f, 2f)]
    [InlineData(ToonRenderTier.Showcase, 3f, 2f)]
    public void WantedScale_PartialSetOneAndTwo(ToonRenderTier tier, float renderScale, float expected)
    {
        Assert.Equal(expected, Wanted([1f, 2f], renderScale, tier));
    }

    [Theory]
    [InlineData(ToonRenderTier.Essential, 1f, 1f)]
    [InlineData(ToonRenderTier.Standard, 1.25f, 1.5f)]
    [InlineData(ToonRenderTier.Rich, 2f, 1.5f)] // nenhuma ≥ 2: a maior disponível
    [InlineData(ToonRenderTier.Showcase, 3f, 1.5f)]
    [InlineData(ToonRenderTier.Showcase, 1f, 1f)]
    public void WantedScale_PartialSetOneAndOneHalf(ToonRenderTier tier, float renderScale, float expected)
    {
        Assert.Equal(expected, Wanted([1f, 1.5f], renderScale, tier));
    }

    [Theory]
    [InlineData(ToonRenderTier.Essential, 1f, 2f)] // todas excedem o limite: a menor (não dá para descer mais)
    [InlineData(ToonRenderTier.Essential, 3f, 2f)]
    [InlineData(ToonRenderTier.Standard, 1f, 2f)]
    [InlineData(ToonRenderTier.Rich, 1f, 2f)]
    [InlineData(ToonRenderTier.Rich, 3f, 2f)]
    [InlineData(ToonRenderTier.Showcase, 1f, 2f)]
    [InlineData(ToonRenderTier.Showcase, 2.5f, 3f)]
    [InlineData(ToonRenderTier.Showcase, 3f, 3f)]
    public void WantedScale_PartialSetTwoAndThree(ToonRenderTier tier, float renderScale, float expected)
    {
        Assert.Equal(expected, Wanted([2f, 3f], renderScale, tier));
    }

    [Fact]
    public void WantedScale_SingleAndEmptySets()
    {
        foreach (var tier in Enum.GetValues<ToonRenderTier>())
        {
            Assert.Equal(3f, Wanted([3f], 1f, tier));
            Assert.Equal(1f, Wanted([1f], 3f, tier));
            Assert.Equal(1f, Wanted([], 3f, tier));
            Assert.Equal(1f, Wanted([], float.NaN, tier));
        }
    }

    [Theory]
    [InlineData(float.NaN, 1f)]
    [InlineData(-1f, 1f)]
    [InlineData(0f, 1f)]
    [InlineData(0.5f, 1f)]
    [InlineData(float.NegativeInfinity, 1f)]
    [InlineData(float.PositiveInfinity, 3f)]
    [InlineData(float.MaxValue, 3f)]
    [InlineData(3.0001f, 3f)]
    public void WantedScale_StrangeRenderScalesDegradeWithoutThrowing(float renderScale, float expectedAtShowcase)
    {
        Assert.Equal(expectedAtShowcase, Wanted(AllScales, renderScale, ToonRenderTier.Showcase));
        Assert.Equal(Math.Min(expectedAtShowcase, 2f), Wanted(AllScales, renderScale, ToonRenderTier.Rich));
        Assert.Equal(Math.Min(expectedAtShowcase, 1f), Wanted(AllScales, renderScale, ToonRenderTier.Essential));
    }

    [Fact]
    public void WantedScale_NegativeZeroRenderScaleCountsAsOne()
    {
        // xUnit trata -0f e 0f como dados duplicados; o zero negativo é exercitado aqui.
        WantedScale_StrangeRenderScalesDegradeWithoutThrowing(-0f, 1f);
    }

    [Theory]
    [InlineData(float.NaN, 1f)] // limite inválido: cai na menor escala
    [InlineData(-1f, 1f)]
    [InlineData(0f, 1f)]
    [InlineData(0.5f, 1f)]
    [InlineData(1f, 1f)]
    [InlineData(1.2f, 1f)]
    [InlineData(1.5f, 1.5f)]
    [InlineData(2.99f, 2f)]
    [InlineData(3f, 3f)]
    [InlineData(float.PositiveInfinity, 3f)]
    [InlineData(float.MaxValue, 3f)]
    [InlineData(float.NegativeInfinity, 1f)]
    public void WantedScale_StrangeProfileCapsDegrade(float cap, float expected)
    {
        Assert.Equal(expected, ToonAtlasScalePolicy.WantedScale(AllScales, 3f, cap));
    }

    [Fact]
    public void WantedScale_OrderAndDuplicatesDoNotChangeTheAnswer()
    {
        float[] reference = [1f, 1.5f, 2f, 3f];
        float[][] variations = [[3f, 1f, 2f, 1.5f], [1.5f, 1.5f, 3f, 1f, 2f, 2f], [2f, 3f, 1.5f, 1f, 1f]];
        foreach (var variation in variations)
        {
            for (var rs = 0; rs <= 16; rs++)
            {
                foreach (var cap in new[] { 1f, 1.5f, 2f, 3f })
                {
                    var renderScale = 0.5f + (rs * 0.25f);
                    Assert.Equal(
                        ToonAtlasScalePolicy.WantedScale(reference, renderScale, cap),
                        ToonAtlasScalePolicy.WantedScale(variation, renderScale, cap));
                }
            }
        }
    }

    [Fact]
    public void WantedScale_IgnoresNonFiniteAndNonPositiveEntries()
    {
        float[] garbage = [float.NaN, -1f, 0f, float.PositiveInfinity, float.NegativeInfinity, 2f, -0f];

        Assert.Equal(2f, ToonAtlasScalePolicy.WantedScale(garbage, 1f, 3f));
        Assert.Equal(2f, ToonAtlasScalePolicy.WantedScale(garbage, 3f, 3f));
        Assert.Equal(2f, ToonAtlasScalePolicy.WantedScale(garbage, 1f, 1f)); // única válida: não dá para descer
        Assert.Equal(1f, ToonAtlasScalePolicy.WantedScale([float.NaN, -1f, 0f, float.PositiveInfinity], 2f, 3f)); // nenhuma válida
    }

    [Fact]
    public void WantedScale_RejectsNullList()
    {
        Assert.Throws<ArgumentNullException>(() => ToonAtlasScalePolicy.WantedScale(null!, 1f, 1f));
    }

    [Fact]
    public void WantedScale_MatchesAnIndependentOracleOnRandomInputsAndIsMonotonic()
    {
        float[] pool = [1f, 1.5f, 2f, 3f, 1.25f, 0.75f, 4f, 2.5f, float.NaN, -1f, float.PositiveInfinity];
        float[] renderScales = [float.NaN, -1f, 0f, 0.5f, 1f, 1.1f, 1.25f, 1.5f, 1.75f, 2f, 2.5f, 3f, 3.5f, 4f, 9f, float.PositiveInfinity];
        float[] caps = [float.NaN, 0f, 0.9f, 1f, 1.5f, 2f, 3f, 4f, float.PositiveInfinity];

        var rng = new Lcg(99);
        for (var round = 0; round < 3000; round++)
        {
            var count = rng.Next(0, 7);
            var available = new float[count];
            for (var i = 0; i < count; i++)
                available[i] = pool[rng.Next(0, pool.Length)];

            var cap = caps[rng.Next(0, caps.Length)];
            var previous = float.NegativeInfinity;
            foreach (var rs in renderScales.Where(r => !float.IsNaN(r)).OrderBy(r => r))
            {
                var got = ToonAtlasScalePolicy.WantedScale(available, rs, cap);
                Assert.Equal(Oracle(available, rs, cap), got);
                Assert.True(got >= previous, $"não monotônico: {string.Join(",", available)} cap {cap} rs {rs}");
                previous = got;
            }

            Assert.Equal(Oracle(available, float.NaN, cap), ToonAtlasScalePolicy.WantedScale(available, float.NaN, cap));
        }
    }

    private static float Oracle(float[] available, float renderScale, float cap)
    {
        var valid = available.Where(s => float.IsFinite(s) && s > 0f).ToArray();
        if (valid.Length == 0)
            return 1f;

        var floor = renderScale > 1f ? renderScale : 1f;
        var atLeast = valid.Where(s => s >= floor).ToArray();
        var candidate = atLeast.Length > 0 ? atLeast.Min() : valid.Max();
        if (candidate <= cap)
            return candidate;

        var within = valid.Where(s => s <= cap).ToArray();
        return within.Length > 0 ? within.Max() : valid.Min();
    }

    // ───────────────────────────── TryChoose ─────────────────────────────

    private static ToonAtlasVariantInfo V(float scale, long megabytes) => new(scale, megabytes * Mb);

    /// <summary>1x 12 MB, 1,5x 27 MB, 2x 48 MB, 3x 108 MB (≈ proporcional à área).</summary>
    private static readonly ToonAtlasVariantInfo[] Typical = [V(1f, 12), V(1.5f, 27), V(2f, 48), V(3f, 108)];

    [Fact]
    public void BudgetBytes_FollowsTheTierTable()
    {
        Assert.Equal(96 * Mb, ToonAtlasScalePolicy.BudgetBytes(Tier(ToonRenderTier.Essential)));
        Assert.Equal(192 * Mb, ToonAtlasScalePolicy.BudgetBytes(Tier(ToonRenderTier.Standard)));
        Assert.Equal(384 * Mb, ToonAtlasScalePolicy.BudgetBytes(Tier(ToonRenderTier.Rich)));
        Assert.Equal(768 * Mb, ToonAtlasScalePolicy.BudgetBytes(Tier(ToonRenderTier.Showcase)));
        Assert.Equal(805_306_368L, ToonAtlasScalePolicy.BudgetBytes(Tier(ToonRenderTier.Showcase)));
    }

    [Fact]
    public void BudgetBytes_NeverOverflowsOrGoesNegative()
    {
        var huge = Tier(ToonRenderTier.Showcase) with { TextureBudgetMb = int.MaxValue };
        Assert.Equal(int.MaxValue * Mb, ToonAtlasScalePolicy.BudgetBytes(huge));
        Assert.Equal(0L, ToonAtlasScalePolicy.BudgetBytes(huge with { TextureBudgetMb = -5 }));
        Assert.Equal(0L, ToonAtlasScalePolicy.BudgetBytes(huge with { TextureBudgetMb = int.MinValue }));
        Assert.Throws<ArgumentNullException>(() => ToonAtlasScalePolicy.BudgetBytes(null!));
    }

    [Theory]
    [InlineData(256, 128, 131_072L)]
    [InlineData(1, 1, 4L)]
    [InlineData(4096, 4096, 67_108_864L)]
    [InlineData(0, 100, 0L)]
    [InlineData(100, 0, 0L)]
    [InlineData(-1, 100, 0L)]
    [InlineData(100, -1, 0L)]
    [InlineData(int.MinValue, int.MinValue, 0L)]
    [InlineData(65_536, 65_536, 17_179_869_184L)] // 2^34 bytes: acima de 32 bits
    [InlineData(int.MaxValue, int.MaxValue, long.MaxValue)] // saturado
    public void PageBytes_IsRgba8WithoutMipmapsAndSaturates(int width, int height, long expected)
    {
        Assert.Equal(expected, ToonAtlasScalePolicy.PageBytes(width, height));
    }

    [Theory]
    [InlineData(ToonRenderTier.Showcase, 3f, 0L, 3f)]
    [InlineData(ToonRenderTier.Showcase, 3f, 660L, 3f)] // folga 108 MB: cabe exatamente
    [InlineData(ToonRenderTier.Showcase, 3f, 661L, 2f)] // folga 107 MB: 3x não cabe, 2x (48) sim
    [InlineData(ToonRenderTier.Showcase, 3f, 720L, 2f)] // folga 48 MB: 2x cabe exatamente
    [InlineData(ToonRenderTier.Showcase, 3f, 721L, 1.5f)] // folga 47 MB: 2x não cabe, 1,5x (27) sim
    [InlineData(ToonRenderTier.Showcase, 3f, 741L, 1.5f)] // folga 27 MB: exato
    [InlineData(ToonRenderTier.Showcase, 3f, 742L, 1f)]
    [InlineData(ToonRenderTier.Showcase, 3f, 756L, 1f)] // folga 12 MB: exato
    [InlineData(ToonRenderTier.Rich, 3f, 0L, 2f)] // limitado pelo tier
    [InlineData(ToonRenderTier.Rich, 1.25f, 0L, 1.5f)]
    [InlineData(ToonRenderTier.Standard, 3f, 0L, 1.5f)]
    [InlineData(ToonRenderTier.Essential, 3f, 0L, 1f)]
    public void TryChoose_BudgetFallbackAndExactFitBoundary(ToonRenderTier tier, float renderScale, long residentMb, float expectedScale)
    {
        Assert.True(ToonAtlasScalePolicy.TryChoose(Typical, renderScale, Tier(tier), residentMb * Mb, out var chosen));
        Assert.Equal(expectedScale, chosen.Scale);
        Assert.Equal(Typical.Single(v => v.Scale == expectedScale).Bytes, chosen.Bytes);
    }

    [Theory]
    [InlineData(757L)] // folga 11 MB < 12 MB da menor variante
    [InlineData(768L)]
    [InlineData(10_000L)]
    public void TryChoose_FailsWhenEvenTheSmallestVariantDoesNotFit(long residentMb)
    {
        Assert.False(ToonAtlasScalePolicy.TryChoose(Typical, 3f, Tier(ToonRenderTier.Showcase), residentMb * Mb, out var chosen));
        Assert.Equal(default(ToonAtlasVariantInfo), chosen);
    }

    [Fact]
    public void TryChoose_ExactFitIsAcceptedAndOneByteOverIsNot()
    {
        var profile = Tier(ToonRenderTier.Essential); // 96 MB
        var exact = new[] { new ToonAtlasVariantInfo(1f, 96 * Mb) };
        var over = new[] { new ToonAtlasVariantInfo(1f, (96 * Mb) + 1) };

        Assert.True(ToonAtlasScalePolicy.TryChoose(exact, 1f, profile, 0L, out var chosen));
        Assert.Equal(96 * Mb, chosen.Bytes);
        Assert.False(ToonAtlasScalePolicy.TryChoose(over, 1f, profile, 0L, out _));

        // residente conta no total: 1 byte de residente a mais estoura o encaixe exato
        Assert.False(ToonAtlasScalePolicy.TryChoose(exact, 1f, profile, 1L, out _));
        Assert.True(ToonAtlasScalePolicy.TryChoose([new ToonAtlasVariantInfo(1f, (96 * Mb) - 10)], 1f, profile, 10L, out _));
    }

    [Fact]
    public void TryChoose_SteppingDownSkipsToTheNextSmallerAvailableVariantNotTheNextTier()
    {
        // só 1x e 3x disponíveis: sem a 2x/1,5x, a queda vai direto de 3x para 1x
        ToonAtlasVariantInfo[] sparse = [V(1f, 12), V(3f, 108)];

        Assert.True(ToonAtlasScalePolicy.TryChoose(sparse, 3f, Tier(ToonRenderTier.Showcase), 700 * Mb, out var chosen));
        Assert.Equal(1f, chosen.Scale);
    }

    [Fact]
    public void TryChoose_DoesNotUpscaleBeyondTheTierEvenWhenTheBudgetAllows()
    {
        Assert.True(ToonAtlasScalePolicy.TryChoose(Typical, 3f, Tier(ToonRenderTier.Standard), 0L, out var chosen));
        Assert.Equal(1.5f, chosen.Scale);
    }

    [Fact]
    public void TryChoose_WhenOnlyScalesAboveTheTierExistUsesTheSmallestAndStillHonorsTheBudget()
    {
        ToonAtlasVariantInfo[] big = [V(2f, 48), V(3f, 108)];
        var essential = Tier(ToonRenderTier.Essential); // teto 1x, orçamento 96 MB

        Assert.True(ToonAtlasScalePolicy.TryChoose(big, 1f, essential, 0L, out var chosen));
        Assert.Equal(2f, chosen.Scale);

        Assert.False(ToonAtlasScalePolicy.TryChoose(big, 1f, essential, 60 * Mb, out _)); // folga 36 MB < 48 MB e não há menor
    }

    [Fact]
    public void TryChoose_FirstOccurrenceOfARepeatedScaleWins()
    {
        ToonAtlasVariantInfo[] repeated = [V(1.5f, 500), V(1.5f, 10), V(1f, 5)];

        Assert.True(ToonAtlasScalePolicy.TryChoose(repeated, 1.5f, Tier(ToonRenderTier.Standard), 0L, out var chosen));
        Assert.Equal(1f, chosen.Scale); // a primeira 1,5x (500 MB) estoura; a repetida de 10 MB é ignorada
        Assert.Equal(5 * Mb, chosen.Bytes);
    }

    [Fact]
    public void TryChoose_InputOrderDoesNotMatter()
    {
        var shuffled = new[] { Typical[2], Typical[0], Typical[3], Typical[1] };

        foreach (var resident in new[] { 0L, 700L, 740L, 750L, 756L })
        {
            var a = ToonAtlasScalePolicy.TryChoose(Typical, 3f, Tier(ToonRenderTier.Showcase), resident * Mb, out var chosenA);
            var b = ToonAtlasScalePolicy.TryChoose(shuffled, 3f, Tier(ToonRenderTier.Showcase), resident * Mb, out var chosenB);
            Assert.Equal(a, b);
            Assert.Equal(chosenA, chosenB);
        }
    }

    [Fact]
    public void TryChoose_StrangeNumbersNeverThrowAndDegradeToTheSmallestFittingVariant()
    {
        var showcase = Tier(ToonRenderTier.Showcase);

        // renderScale NaN conta como 1
        Assert.True(ToonAtlasScalePolicy.TryChoose(Typical, float.NaN, showcase, 0L, out var nan));
        Assert.Equal(1f, nan.Scale);

        // residente negativo conta como 0; bytes negativos contam como 0
        Assert.True(ToonAtlasScalePolicy.TryChoose(Typical, 3f, showcase, -5 * Mb, out var negativeResident));
        Assert.Equal(3f, negativeResident.Scale);
        Assert.True(ToonAtlasScalePolicy.TryChoose([new ToonAtlasVariantInfo(1f, -100L)], 1f, showcase, 768 * Mb, out var negativeBytes));
        Assert.Equal(-100L, negativeBytes.Bytes);

        // residente gigantesco: nada cabe, sem estouro; residente absurdamente negativo conta como 0
        Assert.False(ToonAtlasScalePolicy.TryChoose(Typical, 3f, showcase, long.MaxValue, out _));
        Assert.True(ToonAtlasScalePolicy.TryChoose(Typical, 3f, showcase, long.MinValue, out var minResident));
        Assert.Equal(3f, minResident.Scale);

        // bytes gigantescos: não cabe, desce
        ToonAtlasVariantInfo[] huge = [new(3f, long.MaxValue), V(1f, 12)];
        Assert.True(ToonAtlasScalePolicy.TryChoose(huge, 3f, showcase, 0L, out var fallback));
        Assert.Equal(1f, fallback.Scale);

        // escalas inválidas dentro das variantes são ignoradas
        ToonAtlasVariantInfo[] garbage = [new(float.NaN, 1), new(-2f, 1), new(0f, 1), new(float.PositiveInfinity, 1), V(1f, 5)];
        Assert.True(ToonAtlasScalePolicy.TryChoose(garbage, 3f, showcase, 0L, out var onlyValid));
        Assert.Equal(1f, onlyValid.Scale);
        Assert.False(ToonAtlasScalePolicy.TryChoose([new ToonAtlasVariantInfo(float.NaN, 1)], 1f, showcase, 0L, out _));
    }

    [Fact]
    public void TryChoose_EmptyAndNullArguments()
    {
        Assert.False(ToonAtlasScalePolicy.TryChoose([], 1f, Tier(ToonRenderTier.Standard), 0L, out var chosen));
        Assert.Equal(default(ToonAtlasVariantInfo), chosen);
        Assert.Throws<ArgumentNullException>(() => ToonAtlasScalePolicy.TryChoose(null!, 1f, Tier(ToonRenderTier.Standard), 0L, out _));
        Assert.Throws<ArgumentNullException>(() => ToonAtlasScalePolicy.TryChoose(Typical, 1f, null!, 0L, out _));
    }

    [Fact]
    public void TryChoose_MatchesAnIndependentOracleOnRandomInputs()
    {
        float[] pool = [1f, 1.5f, 2f, 3f, 1.25f, 0.75f, 4f, float.NaN, -1f, float.PositiveInfinity];
        float[] renderScales = [float.NaN, 0f, 1f, 1.25f, 1.5f, 2f, 2.5f, 3f, 4f, float.PositiveInfinity];
        long[] byteChoices = [-5L, 0L, 1L, 5 * Mb, 12 * Mb, 27 * Mb, 48 * Mb, 108 * Mb, 400 * Mb, long.MaxValue];
        long[] residents = [-1L, 0L, 10 * Mb, 90 * Mb, 300 * Mb, 700 * Mb, 800 * Mb, long.MaxValue];

        var rng = new Lcg(2024);
        for (var round = 0; round < 4000; round++)
        {
            var count = rng.Next(0, 7);
            var variants = new ToonAtlasVariantInfo[count];
            for (var i = 0; i < count; i++)
                variants[i] = new ToonAtlasVariantInfo(pool[rng.Next(0, pool.Length)], byteChoices[rng.Next(0, byteChoices.Length)]);

            var profile = ToonRenderProfiles.All[rng.Next(0, ToonRenderProfiles.All.Count)];
            var renderScale = renderScales[rng.Next(0, renderScales.Length)];
            var resident = residents[rng.Next(0, residents.Length)];

            var expectedOk = OracleChoose(variants, renderScale, profile, resident, out var expected);
            var ok = ToonAtlasScalePolicy.TryChoose(variants, renderScale, profile, resident, out var chosen);

            Assert.Equal(expectedOk, ok);
            Assert.Equal(expected, chosen);
            if (ok)
            {
                // invariante central: o escolhido cabe no orçamento junto com o que já está residente
                Assert.True(Math.Max(0L, chosen.Bytes) <= ToonAtlasScalePolicy.BudgetBytes(profile) - Math.Max(0L, resident));
            }
        }
    }

    private static bool OracleChoose(ToonAtlasVariantInfo[] variants, float renderScale, ToonRenderProfile profile, long resident, out ToonAtlasVariantInfo chosen)
    {
        chosen = default;
        var valid = variants
            .Where(v => float.IsFinite(v.Scale) && v.Scale > 0f)
            .GroupBy(v => v.Scale)
            .Select(g => g.First())
            .OrderByDescending(v => v.Scale)
            .ToArray();
        if (valid.Length == 0)
            return false;

        var wanted = Oracle(valid.Select(v => v.Scale).ToArray(), renderScale, profile.AtlasScale);
        var room = (Math.Max(0, profile.TextureBudgetMb) * 1024L * 1024L) - Math.Max(0L, resident);
        foreach (var v in valid.Where(v => v.Scale <= wanted))
        {
            if (Math.Max(0L, v.Bytes) <= room)
            {
                chosen = v;
                return true;
            }
        }

        return false;
    }

    [Fact]
    public void TryChoose_WorksWithTheVariantInfosOfARealPackedDocument()
    {
        var packed = ToonAtlasTestKit.PackWithRealPacker(ToonAtlasTestKit.ValidJob(), 1f, 1.5f, 2f, 3f);
        var infos = packed.GetVariantInfos();

        Assert.Equal(4, infos.Count);
        Assert.True(infos[3].Bytes > infos[2].Bytes && infos[2].Bytes > infos[1].Bytes && infos[1].Bytes > infos[0].Bytes);

        Assert.True(ToonAtlasScalePolicy.TryChoose(infos, 3f, Tier(ToonRenderTier.Showcase), 0L, out var top));
        Assert.Equal(3f, top.Scale);

        // com o orçamento quase todo ocupado só a menor cabe
        var resident = ToonAtlasScalePolicy.BudgetBytes(Tier(ToonRenderTier.Showcase)) - infos[0].Bytes;
        Assert.True(ToonAtlasScalePolicy.TryChoose(infos, 3f, Tier(ToonRenderTier.Showcase), resident, out var smallest));
        Assert.Equal(1f, smallest.Scale);
        Assert.False(ToonAtlasScalePolicy.TryChoose(infos, 3f, Tier(ToonRenderTier.Showcase), resident + 1, out _));
    }

    // ───────────────────────────── ScaledSize ─────────────────────────────

    [Theory]
    [InlineData(64, 1f, 64)]
    [InlineData(64, 1.5f, 96)]
    [InlineData(64, 2f, 128)]
    [InlineData(64, 3f, 192)]
    [InlineData(33, 1.5f, 50)] // 49,5 → 50 (afastando de zero)
    [InlineData(3, 1.5f, 5)] // 4,5 → 5 (arredondar-para-par daria 4)
    [InlineData(5, 1.5f, 8)] // 7,5 → 8
    [InlineData(1, 1.5f, 2)] // 1,5 → 2
    [InlineData(1, 1f, 1)]
    [InlineData(1, 3f, 3)]
    [InlineData(5, 0.5f, 3)] // 2,5 → 3
    [InlineData(1, 0.01f, 1)] // nunca menor que 1
    [InlineData(2048, 3f, 6144)]
    [InlineData(0, 2f, 1)]
    [InlineData(-5, 2f, 1)]
    [InlineData(int.MinValue, 3f, 1)]
    [InlineData(10, float.NaN, 10)] // escala inválida conta como 1x
    [InlineData(10, float.PositiveInfinity, 10)]
    [InlineData(10, float.NegativeInfinity, 10)]
    [InlineData(10, 0f, 10)]
    [InlineData(10, -2f, 10)]
    [InlineData(int.MaxValue, 3f, int.MaxValue)] // saturado
    [InlineData(int.MaxValue, 1f, int.MaxValue)]
    [InlineData(int.MaxValue, 1000f, int.MaxValue)]
    public void ScaledSize_RoundsHalfAwayFromZeroNeverBelowOneAndSaturates(int logical, float scale, int expected)
    {
        Assert.Equal(expected, ToonAtlasScalePolicy.ScaledSize(logical, scale));
    }

    [Fact]
    public void ScaledSize_MatchesIntegerOraclesForEveryLogicalSizeOfThePipeline()
    {
        for (var logical = 1; logical <= ToonAtlasLimits.MaxLogicalDrawingSize; logical++)
        {
            Assert.Equal(logical, ToonAtlasScalePolicy.ScaledSize(logical, 1f));
            Assert.Equal(logical * 2, ToonAtlasScalePolicy.ScaledSize(logical, 2f));
            Assert.Equal(logical * 3, ToonAtlasScalePolicy.ScaledSize(logical, 3f));
            Assert.Equal(((3 * logical) + 1) / 2, ToonAtlasScalePolicy.ScaledSize(logical, 1.5f)); // 1,5 × l arredondado para cima nas metades
        }
    }

    [Fact]
    public void ScaledSize_IsMonotonicInSizeAndInScale()
    {
        var previousByScale = new Dictionary<float, int>();
        for (var logical = 1; logical <= 600; logical++)
        {
            var previousScaled = 0;
            foreach (var scale in AllScales)
            {
                var size = ToonAtlasScalePolicy.ScaledSize(logical, scale);
                Assert.True(size >= previousScaled, $"{logical} @ {scale}");
                previousScaled = size;

                if (previousByScale.TryGetValue(scale, out var before))
                    Assert.True(size >= before);
                previousByScale[scale] = size;
            }
        }
    }

    // ───────────────────────────── Sem alocação ─────────────────────────────

    [Fact]
    public void Policy_HotPathsAllocateZeroBytes()
    {
        var profile = Tier(ToonRenderTier.Showcase);
        IReadOnlyList<float> scales = AllScales;
        IReadOnlyList<ToonAtlasVariantInfo> variants = Typical;
        var sink = 0f;

        // aquecimento: JIT e inicializadores estáticos fora da janela medida
        sink += ToonAtlasScalePolicy.WantedScale(scales, 2f, 3f);
        if (ToonAtlasScalePolicy.TryChoose(variants, 3f, profile, 700 * Mb, out var warm))
            sink += warm.Scale;
        sink += ToonAtlasScalePolicy.ScaledSize(33, 1.5f) + ToonAtlasScalePolicy.PageBytes(256, 128) + ToonAtlasScalePolicy.BudgetBytes(profile);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 20_000; i++)
        {
            sink += ToonAtlasScalePolicy.WantedScale(scales, 1f + ((i % 9) * 0.25f), 3f);
            if (ToonAtlasScalePolicy.TryChoose(variants, 3f, profile, (i % 800) * Mb, out var chosen))
                sink += chosen.Scale;
            sink += ToonAtlasScalePolicy.ScaledSize(i % 2048, 1.5f) + ToonAtlasScalePolicy.PageBytes(i % 4096, 256) + ToonAtlasScalePolicy.BudgetBytes(profile);
        }

        var after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, after - before);
        Assert.NotEqual(0f, sink); // o resultado é consumido: o laço não pode ser eliminado pelo compilador
    }
}
