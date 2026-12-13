using AlphaKids.Domain.Toon;

namespace AlphaKids.Domain.Tests;

/// <summary>
/// Pacote TA-02 — lógica pura do flipbook (docs/toon2d/02 §3, ADR-0024): cadência efetiva por tier, índice do desenho por tempo
/// (Once / Loop / PingPong), duração e fim de clipes, com limites exatos, tempos estranhos e zero alocação.
/// </summary>
public sealed class StageTA02ToonFlipbookTests
{
    private static ToonRenderProfile Tier(ToonRenderTier tier) => ToonRenderProfiles.ForTier(tier);

    /// <summary>Instante no meio do passo <paramref name="step"/> de uma cadência (longe das fronteiras: sem ruído de ponto flutuante).</summary>
    private static float Center(long step, int fps) => (step + 0.5f) / fps;

    private static int Frame(float time, int clipFps, int effectiveFps, int frameCount, ToonLoopMode loop) =>
        ToonFlipbook.FrameAt(time, clipFps, effectiveFps, frameCount, loop);

    // ───────────────────────────── EffectiveFps ─────────────────────────────

    [Fact]
    public void EffectiveFps_ClipByCadenceByTierTable()
    {
        // colunas: T0 Essencial, T1 Padrão, T2 Rico, T3 Vitrine (personagens 12/12/24/24; efeitos 12/24/24/24)
        (int Clip, ToonClipCadence Cadence, int[] Expected)[] table =
        [
            (0, ToonClipCadence.Character, new[] { 0, 0, 0, 0 }),
            (0, ToonClipCadence.Effect, new[] { 0, 0, 0, 0 }),
            (6, ToonClipCadence.Character, new[] { 6, 6, 6, 6 }),
            (6, ToonClipCadence.Effect, new[] { 6, 6, 6, 6 }),
            (8, ToonClipCadence.Character, new[] { 8, 8, 8, 8 }),
            (8, ToonClipCadence.Effect, new[] { 8, 8, 8, 8 }),
            (12, ToonClipCadence.Character, new[] { 12, 12, 12, 12 }),
            (12, ToonClipCadence.Effect, new[] { 12, 12, 12, 12 }),
            (24, ToonClipCadence.Character, new[] { 12, 12, 24, 24 }),
            (24, ToonClipCadence.Effect, new[] { 12, 24, 24, 24 }),
        ];

        foreach (var (clip, cadence, expected) in table)
        {
            for (var t = 0; t < 4; t++)
            {
                var actual = ToonFlipbook.EffectiveFps(clip, cadence, Tier((ToonRenderTier)t));
                if (expected[t] != actual)
                    Assert.Fail($"clip {clip} {cadence} tier {t}: esperado {expected[t]}, obtido {actual}");
            }
        }
    }

    [Fact]
    public void EffectiveFps_ProfileTableMatchesTheTierMatrix()
    {
        Assert.Equal(12, Tier(ToonRenderTier.Essential).EffectsFps);
        Assert.Equal(12, Tier(ToonRenderTier.Standard).CharacterFps);
        Assert.Equal(24, Tier(ToonRenderTier.Standard).EffectsFps);
        Assert.Equal(24, Tier(ToonRenderTier.Rich).CharacterFps);
        Assert.Equal(24, Tier(ToonRenderTier.Showcase).EffectsFps);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(-24)]
    [InlineData(int.MinValue)]
    public void EffectiveFps_NegativeClipFpsMeansIndexedSet(int clipFps)
    {
        Assert.Equal(0, ToonFlipbook.EffectiveFps(clipFps, ToonClipCadence.Effect, Tier(ToonRenderTier.Showcase)));
    }

    [Fact]
    public void EffectiveFps_NeverExceedsTheClipAndIgnoresBrokenProfileLimits()
    {
        var rich = Tier(ToonRenderTier.Rich);

        Assert.Equal(8, ToonFlipbook.EffectiveFps(24, ToonClipCadence.Character, rich with { CharacterFps = 8 }));
        Assert.Equal(6, ToonFlipbook.EffectiveFps(6, ToonClipCadence.Character, rich with { CharacterFps = 8 }));
        Assert.Equal(24, ToonFlipbook.EffectiveFps(24, ToonClipCadence.Character, rich with { CharacterFps = 0 }));
        Assert.Equal(24, ToonFlipbook.EffectiveFps(24, ToonClipCadence.Effect, rich with { EffectsFps = -3 }));
        Assert.Equal(24, ToonFlipbook.EffectiveFps(24, ToonClipCadence.Effect, rich with { EffectsFps = int.MinValue }));
        Assert.Equal(12, ToonFlipbook.EffectiveFps(12, ToonClipCadence.Character, rich with { CharacterFps = int.MaxValue }));
    }

    [Fact]
    public void EffectiveFps_UndefinedCadenceFallsBackToTheEffectLimitAndNullProfileIsRejected()
    {
        Assert.Equal(24, ToonFlipbook.EffectiveFps(24, (ToonClipCadence)9, Tier(ToonRenderTier.Standard))); // efeitos: 24
        Assert.Equal(12, ToonFlipbook.EffectiveFps(24, (ToonClipCadence)9, Tier(ToonRenderTier.Essential)));
        Assert.Throws<ArgumentNullException>(() => ToonFlipbook.EffectiveFps(12, ToonClipCadence.Character, null!));
    }

    // ───────────────────────────── FrameAt: laço de 12 desenhos/s ─────────────────────────────

    [Fact]
    public void FrameAt_TwelveFpsEightFramesLoopAtFrameCenters()
    {
        for (var k = 0; k < 200; k++)
            Assert.Equal(k % 8, Frame(Center(k, 12), 12, 12, 8, ToonLoopMode.Loop));
    }

    [Fact]
    public void FrameAt_TwelveFpsEightFramesLoopAtExactBoundaries()
    {
        // t = k/12 exato em float cai em k (e não em k-1) graças à tolerância de CartoonMotion.DrawingStep
        for (var k = 0; k <= 600; k++)
            Assert.Equal(k % 8, Frame(k / 12f, 12, 12, 8, ToonLoopMode.Loop));
    }

    [Fact]
    public void FrameAt_HoldsEachDrawingForExactlyOneStep()
    {
        // entre dois centros consecutivos o desenho só muda uma vez, na fronteira
        var previous = -1;
        var changes = 0;
        for (var i = 0; i < 12 * 100; i++) // 100 amostras por segundo durante 12 s ≈ 8,3 amostras por desenho
        {
            var frame = Frame(i / 100f, 12, 12, 8, ToonLoopMode.Loop);
            if (frame != previous)
                changes++;
            previous = frame;
        }

        Assert.Equal(12 * 12, changes); // 12 desenhos/s × 12 s
    }

    [Fact]
    public void FrameAt_LoopRepeatsWithThePeriodOfTheClip()
    {
        foreach (var (fps, n) in new[] { (6, 5), (8, 6), (12, 8), (24, 24), (12, 1), (24, 13) })
        {
            for (var k = 0; k < n * 3; k++)
                Assert.Equal(Frame(Center(k, fps), fps, fps, n, ToonLoopMode.Loop), Frame(Center(k + n, fps), fps, fps, n, ToonLoopMode.Loop));
        }
    }

    // ───────────────────────────── FrameAt: Once e IsFinished ─────────────────────────────

    [Fact]
    public void FrameAt_OnceClampsOnTheLastDrawingAndIsFinishedFlipsExactlyAtTheEnd()
    {
        for (var k = 0; k < 40; k++)
        {
            var t = Center(k, 12);
            Assert.Equal(Math.Min(k, 7), Frame(t, 12, 12, 8, ToonLoopMode.Once));
            Assert.Equal(k >= 8, ToonFlipbook.IsFinished(t, 12, 8, ToonLoopMode.Once));
        }

        // a fronteira exata do fim (8/12 s): acabou; um passo antes: ainda não
        Assert.True(ToonFlipbook.IsFinished(8 / 12f, 12, 8, ToonLoopMode.Once));
        Assert.False(ToonFlipbook.IsFinished(7 / 12f, 12, 8, ToonLoopMode.Once));
        Assert.False(ToonFlipbook.IsFinished(0.66f, 12, 8, ToonLoopMode.Once)); // 7,92 passos
        Assert.Equal(7, Frame(8 / 12f, 12, 12, 8, ToonLoopMode.Once));
    }

    [Fact]
    public void IsFinished_IsTrueOnlyForOnceAfterTheLastDrawingAndNeverForLoopsOrIndexedSets()
    {
        Assert.False(ToonFlipbook.IsFinished(1000f, 12, 8, ToonLoopMode.Loop));
        Assert.False(ToonFlipbook.IsFinished(1000f, 12, 8, ToonLoopMode.PingPong));
        Assert.False(ToonFlipbook.IsFinished(1000f, 0, 8, ToonLoopMode.Once)); // conjunto indexado
        Assert.False(ToonFlipbook.IsFinished(1000f, -12, 8, ToonLoopMode.Once));
        Assert.False(ToonFlipbook.IsFinished(1000f, 12, 0, ToonLoopMode.Once)); // sem desenhos
        Assert.False(ToonFlipbook.IsFinished(1000f, 12, -3, ToonLoopMode.Once));
        Assert.False(ToonFlipbook.IsFinished(1000f, 12, 8, (ToonLoopMode)9));
        Assert.True(ToonFlipbook.IsFinished(1000f, 12, 8, ToonLoopMode.Once));
        Assert.True(ToonFlipbook.IsFinished(float.MaxValue, 12, 8, ToonLoopMode.Once));
    }

    [Fact]
    public void IsFinished_StrangeTimesAreNeverFinished()
    {
        foreach (var t in new[] { float.NaN, -1f, -0f, 0f, float.NegativeInfinity, float.PositiveInfinity, float.Epsilon })
            Assert.False(ToonFlipbook.IsFinished(t, 12, 8, ToonLoopMode.Once));
    }

    [Fact]
    public void IsFinished_AgreesWithDurationForEveryAuthoredCadence()
    {
        foreach (var fps in new[] { 6, 8, 12, 24 })
        {
            for (var n = 1; n <= 40; n++)
            {
                var duration = ToonFlipbook.Duration(fps, n, ToonLoopMode.Once);
                Assert.True(ToonFlipbook.IsFinished(duration, fps, n, ToonLoopMode.Once), $"fps {fps}, n {n}: deveria terminar em {duration}");
                Assert.False(ToonFlipbook.IsFinished(duration - (0.5f / fps), fps, n, ToonLoopMode.Once), $"fps {fps}, n {n}: não deveria terminar meio desenho antes");
            }
        }
    }

    [Fact]
    public void IsFinished_IsMeasuredOnTheAuthoredTimelineWhateverTheTier()
    {
        // um clipe de 24 qps e 8 desenhos dura 1/3 s no T0 (12/s efetivos) e no T2 (24/s): o fim não depende do tier
        const float end = 8 / 24f;
        Assert.True(ToonFlipbook.IsFinished(end, 24, 8, ToonLoopMode.Once));
        Assert.False(ToonFlipbook.IsFinished(end - 0.02f, 24, 8, ToonLoopMode.Once));

        // ... e o último desenho (7, ímpar) já está na tela no fim, mesmo a 12/s: raw = 2 × passo = 8 → min(8, 7)
        Assert.Equal(7, Frame(end, 24, 12, 8, ToonLoopMode.Once));
        Assert.Equal(7, Frame(end, 24, 24, 8, ToonLoopMode.Once));
    }

    // ───────────────────────────── FrameAt: PingPong ─────────────────────────────

    [Fact]
    public void FrameAt_PingPongEightFramesGoesThereAndBackWithoutRepeatingTheEnds()
    {
        int[] expected =
        [
            0, 1, 2, 3, 4, 5, 6, 7, 6, 5, 4, 3, 2, 1,
            0, 1, 2, 3, 4, 5, 6, 7, 6, 5, 4, 3, 2, 1,
            0,
        ];

        for (var k = 0; k < expected.Length; k++)
            Assert.Equal(expected[k], Frame(Center(k, 12), 12, 12, 8, ToonLoopMode.PingPong));
    }

    [Theory]
    [InlineData(2, "0,1,0,1,0,1,0")]
    [InlineData(3, "0,1,2,1,0,1,2,1,0")]
    [InlineData(4, "0,1,2,3,2,1,0,1,2,3,2,1,0")]
    [InlineData(5, "0,1,2,3,4,3,2,1,0,1,2,3,4,3,2,1,0")]
    [InlineData(1, "0,0,0,0,0")]
    public void FrameAt_PingPongSmallClips(int frameCount, string expectedCsv)
    {
        var expected = expectedCsv.Split(',').Select(int.Parse).ToArray();
        for (var k = 0; k < expected.Length; k++)
            Assert.Equal(expected[k], Frame(Center(k, 12), 12, 12, frameCount, ToonLoopMode.PingPong));
    }

    [Fact]
    public void FrameAt_PingPongPeriodIsTwiceTheLengthMinusTwoAndIsSymmetric()
    {
        foreach (var n in new[] { 2, 3, 5, 8, 13 })
        {
            var period = (2 * n) - 2;
            for (var k = 0; k < period * 3; k++)
            {
                var frame = Frame(Center(k, 12), 12, 12, n, ToonLoopMode.PingPong);
                Assert.Equal(frame, Frame(Center(k + period, 12), 12, 12, n, ToonLoopMode.PingPong));
                Assert.Equal(frame, Frame(Center(period - (k % period), 12), 12, 12, n, ToonLoopMode.PingPong)); // simetria: f(k) = f(P-k)
                Assert.InRange(frame, 0, n - 1);
            }
        }
    }

    // ───────────────────────────── FrameAt: clipes de 24 qps em tiers de 12 e de 24 ─────────────────────────────

    [Fact]
    public void FrameAt_TwentyFourFpsClipOnTwelveFpsTierShowsOnlyTheEvenDrawingsAndKeepsTheDuration()
    {
        const int n = 8;
        var essential = Tier(ToonRenderTier.Essential);
        var rich = Tier(ToonRenderTier.Rich);
        var onTwelve = ToonFlipbook.EffectiveFps(24, ToonClipCadence.Character, essential);
        var onTwentyFour = ToonFlipbook.EffectiveFps(24, ToonClipCadence.Character, rich);
        Assert.Equal(12, onTwelve);
        Assert.Equal(24, onTwentyFour);

        var shownOnTwelve = new SortedSet<int>();
        var shownOnTwentyFour = new SortedSet<int>();
        for (var s = 0; s < 48; s++) // dois ciclos de 8 desenhos a 24/s
        {
            var t = Center(s, 24);
            var a = Frame(t, 24, onTwelve, n, ToonLoopMode.Loop);
            var b = Frame(t, 24, onTwentyFour, n, ToonLoopMode.Loop);

            Assert.Equal((s - (s % 2)) % n, a); // 0,0,2,2,4,4,6,6,0,0,...
            Assert.Equal(s % n, b); // 0,1,2,3,...
            shownOnTwelve.Add(a);
            shownOnTwentyFour.Add(b);
        }

        Assert.Equal(new[] { 0, 2, 4, 6 }, shownOnTwelve.ToArray());
        Assert.Equal(new[] { 0, 1, 2, 3, 4, 5, 6, 7 }, shownOnTwentyFour.ToArray());

        // a duração (e o fim, ver IsFinished) são os da cadência autorada: a API nem recebe o tier
        Assert.Equal(8 / 24f, ToonFlipbook.Duration(24, n, ToonLoopMode.Loop));
    }

    [Fact]
    public void FrameAt_TwentyFourFpsOnceClipOnTwelveFpsSkipsTheInBetweensButStillEndsOnTheLastDrawing()
    {
        // vfx_star_glint do job de exemplo: 3 desenhos, 24 qps, Once, efeito → T0 usa 12/s: 0, 2 (o 1 é intercalação)
        var job = ToonAtlasTestKit.ValidJob();
        Assert.True(job.TryGetClip("vfx_star_glint", out var clip));
        Assert.NotNull(clip);

        var onEssential = ToonFlipbook.EffectiveFps(clip.Fps, clip.Cadence, Tier(ToonRenderTier.Essential));
        var onStandard = ToonFlipbook.EffectiveFps(clip.Fps, clip.Cadence, Tier(ToonRenderTier.Standard));
        Assert.Equal(12, onEssential);
        Assert.Equal(24, onStandard);

        var seenOnEssential = new List<int>();
        var seenOnStandard = new List<int>();
        for (var s = 0; s < 8; s++)
        {
            seenOnEssential.Add(Frame(Center(s, 24), clip.Fps, onEssential, clip.Frames.Count, clip.Loop));
            seenOnStandard.Add(Frame(Center(s, 24), clip.Fps, onStandard, clip.Frames.Count, clip.Loop));
        }

        Assert.Equal(new[] { 0, 0, 2, 2, 2, 2, 2, 2 }, seenOnEssential);
        Assert.Equal(new[] { 0, 1, 2, 2, 2, 2, 2, 2 }, seenOnStandard);
    }

    [Fact]
    public void FrameAt_OddLengthTwentyFourFpsLoopOnTwelveFpsFollowsTheLiteralFormulaAndShowsTheOddsAfterTheFirstWrap()
    {
        // raw = passo × 24 / 12 = 2 × passo; com n = 7 o laço passa a 7 e os ímpares aparecem na volta seguinte.
        // (Fórmula literal do pacote TA-02; os autores devem fazer os clipes de 24 qps com número PAR de desenhos.)
        int[] expected = [0, 2, 4, 6, 1, 3, 5, 0, 2, 4, 6, 1, 3, 5];
        for (var step = 0; step < expected.Length; step++)
            Assert.Equal(expected[step], Frame(Center(step, 12), 24, 12, 7, ToonLoopMode.Loop));
    }

    [Theory]
    [InlineData(8, 6)]
    [InlineData(6, 4)]
    public void FrameAt_LowerAuthoredCadencesAreNotAffectedByTheTier(int clipFps, int frameCount)
    {
        foreach (var tier in Enum.GetValues<ToonRenderTier>())
        {
            var effective = ToonFlipbook.EffectiveFps(clipFps, ToonClipCadence.Character, Tier(tier));
            Assert.Equal(clipFps, effective);
            for (var k = 0; k < frameCount * 3; k++)
                Assert.Equal(k % frameCount, Frame(Center(k, clipFps), clipFps, effective, frameCount, ToonLoopMode.Loop));
        }
    }

    [Fact]
    public void FrameAt_EffectiveRateAboveTheClipRateRunsAtHalfSpeedFollowingTheFormula()
    {
        // combinação que EffectiveFps nunca produz, mas a função é total: raw = passo × 12 / 24
        int[] expected = [0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6, 7, 7, 0, 0];
        for (var s = 0; s < expected.Length; s++)
            Assert.Equal(expected[s], Frame(Center(s, 24), 12, 24, 8, ToonLoopMode.Loop));
    }

    [Fact]
    public void FrameAt_SwitchingTheTierMidPlaybackMovesAtMostOneNeighbourDrawing()
    {
        // mesmo relógio, perfis diferentes: a diferença circular de desenhos é sempre ≤ 1 (nunca "volta ao quadro 0")
        var essential = Tier(ToonRenderTier.Essential);
        var rich = Tier(ToonRenderTier.Rich);
        foreach (var n in new[] { 2, 3, 7, 8, 13 })
        {
            foreach (var loop in new[] { ToonLoopMode.Once, ToonLoopMode.Loop, ToonLoopMode.PingPong })
            {
                for (var i = 0; i <= 2400; i++)
                {
                    var t = i / 240f; // 10 s a 240 amostras/s: cobre fronteiras e interiores
                    var a = Frame(t, 24, ToonFlipbook.EffectiveFps(24, ToonClipCadence.Character, essential), n, loop);
                    var b = Frame(t, 24, ToonFlipbook.EffectiveFps(24, ToonClipCadence.Character, rich), n, loop);
                    var distance = Math.Abs(a - b);
                    if (loop == ToonLoopMode.Loop)
                        distance = Math.Min(distance, n - distance);

                    if (distance > 1)
                        Assert.Fail($"n={n} {loop} t={t}: {a} vs {b}");
                }
            }
        }
    }

    // ───────────────────────────── FrameAt: tempos e entradas estranhos ─────────────────────────────

    [Theory]
    [InlineData(ToonLoopMode.Once)]
    [InlineData(ToonLoopMode.Loop)]
    [InlineData(ToonLoopMode.PingPong)]
    public void FrameAt_NonFiniteAndNegativeTimesShowTheFirstDrawing(ToonLoopMode loop)
    {
        foreach (var t in new[] { float.NaN, -1f, -0f, 0f, -0.0001f, float.MinValue, float.NegativeInfinity, float.PositiveInfinity, -float.Epsilon, float.Epsilon, 1e-30f })
            Assert.Equal(0, Frame(t, 12, 12, 8, loop));
    }

    [Fact]
    public void FrameAt_HugeTimesSaturateWithoutOverflowAndStayInRange()
    {
        float[] huge = [float.MaxValue, 3e38f, 1e30f, 1e20f, 1e12f, 1e10f, 5e9f, 1e9f];
        foreach (var t in huge)
        {
            foreach (var (clip, effective) in new[] { (12, 12), (24, 24), (24, 12), (8, 8), (6, 6) })
            {
                foreach (var n in new[] { 1, 2, 3, 8, 255, 256, 1_000_000, int.MaxValue })
                {
                    foreach (var loop in new[] { ToonLoopMode.Once, ToonLoopMode.Loop, ToonLoopMode.PingPong, (ToonLoopMode)7 })
                        Assert.InRange(Frame(t, clip, effective, n, loop), 0, n - 1);
                }
            }
        }

        // tempos acima do limite de passos saturam em int.MaxValue passos: todos iguais, e com resultado conhecido
        Assert.Equal(7, Frame(float.MaxValue, 12, 12, 8, ToonLoopMode.Once));
        Assert.Equal(7, Frame(float.MaxValue, 12, 12, 8, ToonLoopMode.Loop)); // 2147483647 % 8
        Assert.Equal(1, Frame(float.MaxValue, 12, 12, 8, ToonLoopMode.PingPong)); // 2147483647 % 14 = 1
        Assert.Equal(6, Frame(float.MaxValue, 24, 12, 8, ToonLoopMode.Loop)); // 4294967294 % 8
        Assert.Equal(Frame(float.MaxValue, 12, 12, 8, ToonLoopMode.Loop), Frame(1e30f, 12, 12, 8, ToonLoopMode.Loop));
        Assert.Equal(Frame(float.MaxValue, 12, 12, 8, ToonLoopMode.Loop), Frame(1e12f, 12, 12, 8, ToonLoopMode.Loop));
    }

    [Fact]
    public void FrameAt_ExtremeFrameCountsAndRatesDoNotOverflow()
    {
        Assert.Equal(int.MaxValue - 1, Frame(float.MaxValue, 12, 12, int.MaxValue, ToonLoopMode.Once)); // min(2147483647, n-1)
        Assert.Equal(0, Frame(float.MaxValue, 12, 12, int.MaxValue, ToonLoopMode.Loop)); // 2147483647 % 2147483647
        Assert.InRange(Frame(float.MaxValue, int.MaxValue, 1, int.MaxValue, ToonLoopMode.Loop), 0, int.MaxValue - 1);
        Assert.InRange(Frame(float.MaxValue, int.MaxValue, 1, int.MaxValue, ToonLoopMode.PingPong), 0, int.MaxValue - 1);
        Assert.InRange(Frame(float.MaxValue, int.MaxValue, int.MaxValue, 2, ToonLoopMode.PingPong), 0, 1);
        Assert.Equal(0, Frame(5f, int.MaxValue, int.MaxValue, 1, ToonLoopMode.Loop));
    }

    [Fact]
    public void FrameAt_IndexedSetsAndEmptyOrSingleFrameClipsAlwaysShowTheFirstDrawing()
    {
        foreach (var loop in new[] { ToonLoopMode.Once, ToonLoopMode.Loop, ToonLoopMode.PingPong })
        {
            foreach (var t in new[] { 0f, 0.4f, 1f, 5.5f, 1000f, float.MaxValue })
            {
                Assert.Equal(0, Frame(t, 0, 12, 8, loop)); // fps 0: conjunto indexado (quem escolhe é o estado)
                Assert.Equal(0, Frame(t, 12, 0, 8, loop)); // fps efetivo 0 (conjunto indexado já resolvido)
                Assert.Equal(0, Frame(t, -12, 12, 8, loop));
                Assert.Equal(0, Frame(t, 12, -12, 8, loop));
                Assert.Equal(0, Frame(t, 12, 12, 1, loop)); // 1 desenho
                Assert.Equal(0, Frame(t, 12, 12, 0, loop)); // sem desenhos
                Assert.Equal(0, Frame(t, 12, 12, -4, loop));
            }
        }
    }

    [Fact]
    public void FrameAt_UndefinedLoopModeBehavesAsLoop()
    {
        for (var k = 0; k < 40; k++)
            Assert.Equal(Frame(Center(k, 12), 12, 12, 8, ToonLoopMode.Loop), Frame(Center(k, 12), 12, 12, 8, (ToonLoopMode)7));
    }

    [Fact]
    public void FrameAt_AgreesWithCartoonMotionFrameIndexForTheSameCadence()
    {
        var rng = new Lcg(1234);
        for (var i = 0; i < 5000; i++)
        {
            var time = rng.NextFloat() * 50f;
            var fps = new[] { 6, 8, 12, 24 }[rng.Next(0, 4)];
            var n = rng.Next(1, 40);

            Assert.Equal(CartoonMotion.FrameIndex(time, fps, n, loop: true), Frame(time, fps, fps, n, ToonLoopMode.Loop));
            Assert.Equal(CartoonMotion.FrameIndex(time, fps, n, loop: false), Frame(time, fps, fps, n, ToonLoopMode.Once));
        }
    }

    [Fact]
    public void FrameAt_IsDeterministicAndStaysInRangeForRandomInputs()
    {
        var rng = new Lcg(777);
        for (var i = 0; i < 20_000; i++)
        {
            var time = (rng.NextFloat() * 200f) - 20f;
            var clip = new[] { 6, 8, 12, 24 }[rng.Next(0, 4)];
            var effective = new[] { 6, 8, 12, 24 }[rng.Next(0, 4)];
            var n = rng.Next(1, 300);
            var loop = (ToonLoopMode)rng.Next(0, 3);

            var first = Frame(time, clip, effective, n, loop);
            Assert.Equal(first, Frame(time, clip, effective, n, loop));
            Assert.InRange(first, 0, n - 1);
        }
    }

    [Fact]
    public void FrameAt_OnceNeverGoesBackwardsAsTimeAdvances()
    {
        foreach (var (clip, effective) in new[] { (12, 12), (24, 24), (24, 12), (8, 8) })
        {
            var previous = 0;
            for (var i = 0; i <= 3000; i++)
            {
                var frame = Frame(i / 300f, clip, effective, 11, ToonLoopMode.Once);
                Assert.True(frame >= previous, $"{clip}/{effective} t={i / 300f}");
                previous = frame;
            }

            Assert.Equal(10, previous);
        }
    }

    // ───────────────────────────── Duration ─────────────────────────────

    [Theory]
    [InlineData(12, 8, ToonLoopMode.Once, 8, 12)]
    [InlineData(12, 8, ToonLoopMode.Loop, 8, 12)]
    [InlineData(12, 8, ToonLoopMode.PingPong, 14, 12)]
    [InlineData(24, 8, ToonLoopMode.Loop, 8, 24)]
    [InlineData(24, 8, ToonLoopMode.PingPong, 14, 24)]
    [InlineData(8, 6, ToonLoopMode.Once, 6, 8)]
    [InlineData(6, 4, ToonLoopMode.PingPong, 6, 6)]
    [InlineData(12, 2, ToonLoopMode.PingPong, 2, 12)]
    [InlineData(12, 1, ToonLoopMode.PingPong, 1, 12)]
    [InlineData(12, 1, ToonLoopMode.Loop, 1, 12)]
    public void Duration_IsTheAuthoredPassInSeconds(int clipFps, int frameCount, ToonLoopMode loop, int expectedDrawings, int expectedFps)
    {
        Assert.Equal(expectedDrawings / (float)expectedFps, ToonFlipbook.Duration(clipFps, frameCount, loop));
    }

    [Theory]
    [InlineData(0, 8)]
    [InlineData(-12, 8)]
    [InlineData(12, 0)]
    [InlineData(12, -1)]
    [InlineData(0, 0)]
    public void Duration_IsZeroForIndexedSetsAndEmptyClips(int clipFps, int frameCount)
    {
        foreach (var loop in new[] { ToonLoopMode.Once, ToonLoopMode.Loop, ToonLoopMode.PingPong })
            Assert.Equal(0f, ToonFlipbook.Duration(clipFps, frameCount, loop));
    }

    [Fact]
    public void Duration_HandlesTheLargestClipsWithoutOverflow()
    {
        Assert.Equal(((2L * int.MaxValue) - 2L) / 24f, ToonFlipbook.Duration(24, int.MaxValue, ToonLoopMode.PingPong));
        Assert.Equal(int.MaxValue / 6f, ToonFlipbook.Duration(6, int.MaxValue, ToonLoopMode.Loop));
        Assert.True(float.IsFinite(ToonFlipbook.Duration(1, int.MaxValue, ToonLoopMode.PingPong)));
    }

    [Fact]
    public void Duration_MatchesTheWrapPointOfFrameAt()
    {
        foreach (var fps in new[] { 6, 8, 12, 24 })
        {
            foreach (var n in new[] { 2, 3, 5, 8, 13 })
            {
                var loopDuration = ToonFlipbook.Duration(fps, n, ToonLoopMode.Loop);
                var pingPongDuration = ToonFlipbook.Duration(fps, n, ToonLoopMode.PingPong);

                Assert.Equal(0, Frame(loopDuration, fps, fps, n, ToonLoopMode.Loop)); // exatamente uma passada: volta ao início
                Assert.Equal(0, Frame(pingPongDuration, fps, fps, n, ToonLoopMode.PingPong));
                Assert.Equal(n - 1, Frame(loopDuration - (0.5f / fps), fps, fps, n, ToonLoopMode.Loop)); // meio desenho antes: último
            }
        }
    }

    // ───────────────────────────── Sem alocação ─────────────────────────────

    [Fact]
    public void Flipbook_HotPathsAllocateZeroBytes()
    {
        var profile = Tier(ToonRenderTier.Standard);
        var sink = 0L;

        // aquecimento: JIT e inicializadores estáticos fora da janela medida
        sink += ToonFlipbook.EffectiveFps(24, ToonClipCadence.Effect, profile);
        sink += ToonFlipbook.FrameAt(1.2f, 24, 24, 8, ToonLoopMode.PingPong);
        sink += (long)ToonFlipbook.Duration(24, 8, ToonLoopMode.PingPong);
        sink += ToonFlipbook.IsFinished(1.2f, 24, 8, ToonLoopMode.Once) ? 1 : 0;

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100_000; i++)
        {
            var t = i / 60f;
            var effective = ToonFlipbook.EffectiveFps(24, ToonClipCadence.Effect, profile);
            sink += ToonFlipbook.FrameAt(t, 24, effective, 8, ToonLoopMode.Loop);
            sink += ToonFlipbook.FrameAt(t, 24, effective, 8, ToonLoopMode.PingPong);
            sink += ToonFlipbook.FrameAt(t, 12, 12, 8, ToonLoopMode.Once);
            sink += (long)ToonFlipbook.Duration(12, 8, ToonLoopMode.Loop);
            sink += ToonFlipbook.IsFinished(t, 12, 8, ToonLoopMode.Once) ? 1 : 0;
        }

        var after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, after - before);
        Assert.NotEqual(0L, sink); // o resultado é consumido: o laço não pode ser eliminado pelo compilador
    }
}
