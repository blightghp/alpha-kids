using AlphaKids.Domain.Toon;

namespace AlphaKids.Domain.Tests;

/// <summary>
/// Pacote TA-02 — geometria do empacotador de atlas (<see cref="ToonAtlasPacker"/>): invariantes de propriedade sobre milhares de
/// conjuntos gerados por um LCG fixo (dentro da página, vão entre pegadas e até a borda ≥ margem, limite de página, lados
/// potência de dois, páginas cheias exceto a última, índice de item preservado, determinismo), casos fixos (encaixe exato,
/// item grande demais, entrada vazia, várias páginas, sem potência de dois) e posições de referência que prendem a ordem
/// (altura desc, largura desc, índice asc) e a heurística <i>best short side fit</i>.
/// </summary>
public sealed class StageTA02ToonAtlasPackerTests
{
    private static ToonPackItem[] Items(params (int W, int H)[] sizes) => [.. sizes.Select(s => new ToonPackItem(s.W, s.H))];

    private static bool IsPowerOfTwo(int value) => value > 0 && (value & (value - 1)) == 0;

    private static int LargestPowerOfTwoAtMost(int value)
    {
        var p = 1;
        while ((long)p * 2 <= value)
            p *= 2;
        return p;
    }

    /// <summary>Confere todas as garantias documentadas do empacotador; falha com o contexto (semente) na primeira violação.</summary>
    private static void AssertInvariants(IReadOnlyList<ToonPackItem> items, ToonPackSettings settings, ToonPackResult result, string context)
    {
        var margin = settings.Margin;
        var maxSide = settings.PowerOfTwo ? LargestPowerOfTwoAtMost(settings.MaxPageSize) : settings.MaxPageSize;

        if (result.Placements.Count != items.Count)
            Assert.Fail($"{context}: {result.Placements.Count} posições para {items.Count} itens.");

        var perPage = new int[result.Pages.Count];
        for (var i = 0; i < items.Count; i++)
        {
            var p = result.Placements[i];
            if (p.Item != i)
                Assert.Fail($"{context}: Placements[{i}].Item == {p.Item}.");
            if (p.Page < 0 || p.Page >= result.Pages.Count)
                Assert.Fail($"{context}: item {i} na página {p.Page} inexistente ({result.Pages.Count} páginas).");

            perPage[p.Page]++;
            var page = result.Pages[p.Page];
            var item = items[i];
            if (p.X < margin || p.Y < margin)
                Assert.Fail($"{context}: item {i} em ({p.X}; {p.Y}) fura a margem {margin} da borda esquerda/superior.");
            if (p.X + item.Width + margin > page.Width || p.Y + item.Height + margin > page.Height)
                Assert.Fail($"{context}: item {i} ({p.X}; {p.Y}; {item.Width}x{item.Height}) fura a borda direita/inferior da página {page.Width}x{page.Height} (margem {margin}).");
        }

        for (var a = 0; a < items.Count; a++)
        {
            for (var b = a + 1; b < items.Count; b++)
            {
                var pa = result.Placements[a];
                var pb = result.Placements[b];
                if (pa.Page != pb.Page)
                    continue;

                var gapX = Math.Max(pb.X - (pa.X + items[a].Width), pa.X - (pb.X + items[b].Width));
                var gapY = Math.Max(pb.Y - (pa.Y + items[a].Height), pa.Y - (pb.Y + items[b].Height));
                if (Math.Max(gapX, gapY) < margin)
                    Assert.Fail($"{context}: itens {a} e {b} na página {pa.Page} com vão {Math.Max(gapX, gapY)} < margem {margin}.");
            }
        }

        for (var g = 0; g < result.Pages.Count; g++)
        {
            var page = result.Pages[g];
            if (perPage[g] == 0)
                Assert.Fail($"{context}: página {g} vazia.");
            if (page.Width < 1 || page.Height < 1 || page.Width > maxSide || page.Height > maxSide)
                Assert.Fail($"{context}: página {g} {page.Width}x{page.Height} fora de 1..{maxSide}.");
            if (settings.PowerOfTwo && !(IsPowerOfTwo(page.Width) && IsPowerOfTwo(page.Height)))
                Assert.Fail($"{context}: página {g} {page.Width}x{page.Height} não é potência de dois.");
            if (g < result.Pages.Count - 1 && (page.Width != maxSide || page.Height != maxSide))
                Assert.Fail($"{context}: a página {g} (não a última) deveria estar cheia ({maxSide}x{maxSide}), mas é {page.Width}x{page.Height}.");
        }

        // Sem potência de dois, a última página é a caixa envolvente exata (pegadas + margem à direita/embaixo).
        if (!settings.PowerOfTwo && result.Pages.Count > 0)
        {
            var last = result.Pages.Count - 1;
            var width = 0;
            var height = 0;
            for (var i = 0; i < items.Count; i++)
            {
                if (result.Placements[i].Page != last)
                    continue;
                width = Math.Max(width, result.Placements[i].X + items[i].Width + margin);
                height = Math.Max(height, result.Placements[i].Y + items[i].Height + margin);
            }

            Assert.True(
                result.Pages[last].Width == width && result.Pages[last].Height == height,
                $"{context}: última página {result.Pages[last].Width}x{result.Pages[last].Height} não é a caixa envolvente {width}x{height}.");
        }
    }

    private static void AssertSameResult(ToonPackResult expected, ToonPackResult actual, string context)
    {
        Assert.True(expected.Placements.SequenceEqual(actual.Placements), $"{context}: posições diferentes entre duas execuções.");
        Assert.True(expected.Pages.SequenceEqual(actual.Pages), $"{context}: páginas diferentes entre duas execuções.");
    }

    // ───────────────────────────── Propriedades (LCG) ─────────────────────────────

    private static readonly int[] MaxPageSizes = [64, 100, 128, 256, 300, 512, 1000, 1024, 4096];

    [Fact]
    public void Packer_RandomSetsHonorEveryGeometricGuaranteeAndAreDeterministic()
    {
        var lcg = new Lcg(0xA7_1A_5E_ED);
        var multiPage = 0;
        var singlePage = 0;
        for (var set = 0; set < 1500; set++)
        {
            var settings = new ToonPackSettings(
                Margin: lcg.Next(0, 9),
                MaxPageSize: MaxPageSizes[lcg.Next(0, MaxPageSizes.Length)],
                PowerOfTwo: lcg.Next(0, 2) == 0);
            var maxSide = settings.PowerOfTwo ? LargestPowerOfTwoAtMost(settings.MaxPageSize) : settings.MaxPageSize;
            var cap = Math.Max(1, maxSide - (2 * settings.Margin));

            // Três regimes: muitos itens pequenos, poucos médios (várias páginas) e itens quase do tamanho da página.
            var regime = lcg.Next(0, 3);
            var count = regime == 0 ? lcg.Next(1, 60) : lcg.Next(1, 14);
            var sizeCap = regime switch
            {
                0 => Math.Max(1, Math.Min(cap, maxSide / 6)),
                1 => Math.Max(1, Math.Min(cap, maxSide / 2)),
                _ => cap,
            };

            var items = new ToonPackItem[count];
            for (var i = 0; i < count; i++)
                items[i] = new ToonPackItem(lcg.Next(1, sizeCap + 1), lcg.Next(1, sizeCap + 1));

            var context = $"conjunto {set} (margem {settings.Margin}, máx {settings.MaxPageSize}, POT {settings.PowerOfTwo}, {count} itens)";
            var result = ToonAtlasPacker.Pack(items, settings);
            AssertInvariants(items, settings, result, context);
            AssertSameResult(result, ToonAtlasPacker.Pack(items, settings), context);

            if (result.Pages.Count > 1)
                multiPage++;
            else
                singlePage++;
        }

        // O gerador precisa de fato exercitar os dois caminhos (uma página e várias páginas).
        Assert.True(multiPage >= 50, $"poucos conjuntos com várias páginas ({multiPage}).");
        Assert.True(singlePage >= 300, $"poucos conjuntos de página única ({singlePage}).");
    }

    [Fact]
    public void Packer_ManyTinyItemsStayValid()
    {
        var lcg = new Lcg(77);
        var items = new ToonPackItem[1500];
        for (var i = 0; i < items.Length; i++)
            items[i] = new ToonPackItem(lcg.Next(1, 40), lcg.Next(1, 40));

        var settings = new ToonPackSettings(Margin: 2);
        var result = ToonAtlasPacker.Pack(items, settings);

        AssertInvariants(items, settings, result, "1500 itens");
    }

    [Fact]
    public void Packer_IdenticalItemsGetIdenticalResultsRegardlessOfCallCount()
    {
        var items = Enumerable.Repeat(new ToonPackItem(33, 33), 40).ToArray();
        var settings = new ToonPackSettings(Margin: 3);
        var first = ToonAtlasPacker.Pack(items, settings);

        for (var run = 0; run < 3; run++)
            AssertSameResult(first, ToonAtlasPacker.Pack(items, settings), $"execução {run}");

        AssertInvariants(items, settings, first, "40 itens iguais");
    }

    // ───────────────────────────── Casos fixos: tamanho de página ─────────────────────────────

    [Fact]
    public void Packer_SingleOneByOneItemGetsTheSmallestPowerOfTwoPageThatHoldsItsMargins()
    {
        var result = ToonAtlasPacker.Pack(Items((1, 1)), new ToonPackSettings(Margin: 2));

        Assert.Equal([new ToonPackedPage(8, 8)], result.Pages);
        Assert.Equal([new ToonPackPlacement(0, 0, 2, 2)], result.Placements);
    }

    [Fact]
    public void Packer_FourItemsThatAlmostFillAPageNeedTheNextPowerOfTwoBecauseOfMargins()
    {
        // Pegadas acolchoadas de 32x32 (30 + margem 2): 64x64 e 128x64 não comportam as 4 (a página útil perde a margem
        // direita/inferior), então o menor POT é 128x128.
        var settings = new ToonPackSettings(Margin: 2);
        var items = Items((30, 30), (30, 30), (30, 30), (30, 30));
        var result = ToonAtlasPacker.Pack(items, settings);

        Assert.Equal([new ToonPackedPage(128, 128)], result.Pages);
        Assert.Equal(
            [
                new ToonPackPlacement(0, 0, 2, 2),
                new ToonPackPlacement(1, 0, 34, 2),
                new ToonPackPlacement(2, 0, 66, 2),
                new ToonPackPlacement(3, 0, 2, 34),
            ],
            result.Placements);
        AssertInvariants(items, settings, result, "quatro 30x30");
    }

    [Fact]
    public void Packer_ExactFitAtTheMaximumPageUsesSingleFullPage()
    {
        var settings = new ToonPackSettings(Margin: 2);
        var result = ToonAtlasPacker.Pack(Items((4092, 4092)), settings);

        Assert.Equal([new ToonPackedPage(4096, 4096)], result.Pages);
        Assert.Equal([new ToonPackPlacement(0, 0, 2, 2)], result.Placements);
    }

    [Fact]
    public void Packer_LongThinItemGetsANonSquarePowerOfTwoPage()
    {
        var settings = new ToonPackSettings(Margin: 2);
        var items = Items((4092, 10));
        var result = ToonAtlasPacker.Pack(items, settings);

        Assert.Equal([new ToonPackedPage(4096, 16)], result.Pages);
        AssertInvariants(items, settings, result, "tira 4092x10");
    }

    [Theory]
    [InlineData(4093, 10)]
    [InlineData(10, 4093)]
    [InlineData(4093, 4093)]
    public void Packer_ItemThatCannotFitAnEmptyMaximumPageIsRejectedInPortuguese(int width, int height)
    {
        var ex = Assert.Throws<ArgumentException>(() => ToonAtlasPacker.Pack(Items((8, 8), (width, height)), new ToonPackSettings(Margin: 2)));

        Assert.Contains("não cabe", ex.Message, StringComparison.Ordinal);
        Assert.Contains("O item 1", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Packer_PowerOfTwoCeilingFollowsTheLargestPowerOfTwoAtMostTheMaxPageSize()
    {
        // MaxPageSize 100 → teto POT 64: um item de 70 não cabe com POT, mas cabe sem POT.
        var oversizeForPot = Items((70, 70));
        Assert.Throws<ArgumentException>(() => ToonAtlasPacker.Pack(oversizeForPot, new ToonPackSettings(0, 100, PowerOfTwo: true)));

        var result = ToonAtlasPacker.Pack(oversizeForPot, new ToonPackSettings(0, 100, PowerOfTwo: false));
        Assert.Equal([new ToonPackedPage(70, 70)], result.Pages);
    }

    [Fact]
    public void Packer_NullEmptyAndInvalidArgumentsAreHandledExplicitly()
    {
        Assert.Throws<ArgumentNullException>(() => ToonAtlasPacker.Pack(null!, new ToonPackSettings(2)));

        var empty = ToonAtlasPacker.Pack([], new ToonPackSettings(2));
        Assert.Empty(empty.Placements);
        Assert.Empty(empty.Pages);

        Assert.Throws<ArgumentOutOfRangeException>(() => ToonAtlasPacker.Pack(Items((4, 4)), new ToonPackSettings(Margin: -1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => ToonAtlasPacker.Pack(Items((4, 4)), new ToonPackSettings(2, MaxPageSize: 0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => ToonAtlasPacker.Pack(Items((4, 4)), new ToonPackSettings(2, MaxPageSize: ToonAtlasLimits.MaxPageSize + 1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => ToonAtlasPacker.Pack(Items((4, 4)), new ToonPackSettings(2, MaxPageSize: -64)));

        // Configuração inválida é recusada mesmo com a lista vazia (a validação vem antes do atalho da entrada vazia).
        Assert.Throws<ArgumentOutOfRangeException>(() => ToonAtlasPacker.Pack([], new ToonPackSettings(Margin: -1)));
    }

    [Theory]
    [InlineData(0, 5)]
    [InlineData(5, 0)]
    [InlineData(-3, 5)]
    [InlineData(5, -3)]
    public void Packer_ItemsWithNonPositiveSidesAreRejected(int width, int height)
    {
        var ex = Assert.Throws<ArgumentException>(() => ToonAtlasPacker.Pack(Items((8, 8), (width, height)), new ToonPackSettings(0)));

        Assert.Contains("O item 1", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Packer_MoreItemsThanTheLimitAreRejectedBeforeAnyWork()
    {
        var tooMany = new ToonPackItem[ToonAtlasLimits.MaxPackItems + 1];
        Array.Fill(tooMany, new ToonPackItem(1, 1));

        var ex = Assert.Throws<ArgumentException>(() => ToonAtlasPacker.Pack(tooMany, new ToonPackSettings(0)));

        Assert.Contains("Itens demais", ex.Message, StringComparison.Ordinal);
    }

    // ───────────────────────────── Casos fixos: várias páginas ─────────────────────────────

    [Fact]
    public void Packer_TwoMaximumSizeItemsUseTwoFullPages()
    {
        var settings = new ToonPackSettings(Margin: 2);
        var items = Items((4092, 4092), (4092, 4092));
        var result = ToonAtlasPacker.Pack(items, settings);

        Assert.Equal([new ToonPackedPage(4096, 4096), new ToonPackedPage(4096, 4096)], result.Pages);
        Assert.Equal([new ToonPackPlacement(0, 0, 2, 2), new ToonPackPlacement(1, 1, 2, 2)], result.Placements);
    }

    [Fact]
    public void Packer_FullPagesComeFirstAndOnlyTheLastPageIsShrunk()
    {
        var settings = new ToonPackSettings(Margin: 2);
        var items = Items((4092, 4092), (10, 10), (4092, 4092));
        var result = ToonAtlasPacker.Pack(items, settings);

        // Ordem interna (altura desc): 0, 2, depois 1. As duas grandes enchem as páginas 0 e 1; o pequeno vai para uma página 16x16.
        Assert.Equal([new ToonPackedPage(4096, 4096), new ToonPackedPage(4096, 4096), new ToonPackedPage(16, 16)], result.Pages);
        Assert.Equal(
            [new ToonPackPlacement(0, 0, 2, 2), new ToonPackPlacement(1, 2, 2, 2), new ToonPackPlacement(2, 1, 2, 2)],
            result.Placements);
        AssertInvariants(items, settings, result, "grandes e pequeno");
    }

    [Fact]
    public void Packer_SmallMaxPageSizeSplitsIntoFullPagesThenAShrunkLastPage()
    {
        // 5 itens de 32x32 sem margem; MaxPageSize 64 → 4 por página; o quinto vai para uma página 32x32.
        var settings = new ToonPackSettings(Margin: 0, MaxPageSize: 64);
        var items = Items((32, 32), (32, 32), (32, 32), (32, 32), (32, 32));
        var result = ToonAtlasPacker.Pack(items, settings);

        Assert.Equal([new ToonPackedPage(64, 64), new ToonPackedPage(32, 32)], result.Pages);
        Assert.Equal(new[] { 0, 0, 0, 0, 1 }, result.Placements.Select(p => p.Page).ToArray());
        Assert.Equal(new ToonPackPlacement(4, 1, 0, 0), result.Placements[4]);
        AssertInvariants(items, settings, result, "5 x 32x32");
    }

    // ───────────────────────────── Casos fixos: sem potência de dois ─────────────────────────────

    [Fact]
    public void Packer_WithoutPowerOfTwoAndANonPowerOfTwoMaxTheSinglePageIsTight()
    {
        // Três 50x50 sem margem: o menor quadrado é 100x100 (2x2) — e 100 (não POT) é o próprio MaxPageSize.
        var settings = new ToonPackSettings(Margin: 0, MaxPageSize: 100, PowerOfTwo: false);
        var items = Items((50, 50), (50, 50), (50, 50));
        var result = ToonAtlasPacker.Pack(items, settings);

        Assert.Equal([new ToonPackedPage(100, 100)], result.Pages);
        AssertInvariants(items, settings, result, "três 50x50 sem POT");

        // Com POT o teto é 64 e cada item ocupa uma página.
        var pot = ToonAtlasPacker.Pack(items, new ToonPackSettings(0, 100, PowerOfTwo: true));
        Assert.Equal(3, pot.Pages.Count);
        Assert.All(pot.Pages, page => Assert.Equal(new ToonPackedPage(64, 64), page));
    }

    [Fact]
    public void Packer_WithoutPowerOfTwoASingleItemPageIsItsExactBoundingBoxWithMargins()
    {
        var settings = new ToonPackSettings(Margin: 3, PowerOfTwo: false);
        var result = ToonAtlasPacker.Pack(Items((37, 21)), settings);

        Assert.Equal([new ToonPackedPage(43, 27)], result.Pages);
        Assert.Equal([new ToonPackPlacement(0, 0, 3, 3)], result.Placements);
    }

    [Fact]
    public void Packer_WithoutPowerOfTwoMaxPageSizeIsHonoredExactly()
    {
        // MaxPageSize 300 não é potência de dois: itens que cabem em 300 mas não em 256 formam uma página só.
        var settings = new ToonPackSettings(Margin: 0, MaxPageSize: 300, PowerOfTwo: false);
        var items = Items((290, 10), (10, 290));
        var result = ToonAtlasPacker.Pack(items, settings);

        Assert.Single(result.Pages);
        Assert.True(result.Pages[0].Width <= 300 && result.Pages[0].Height <= 300);
        AssertInvariants(items, settings, result, "290x10 + 10x290");
    }

    // ───────────────────────────── Ordem e heurística ─────────────────────────────

    [Fact]
    public void Packer_PlacesItemsByHeightThenWidthThenIndexAndPicksTheBestShortSideFit()
    {
        // Ordem interna: 2 (8x8), 3 (8x8), 1 (4x8), 0 (8x4). Página 16x16, sem margem.
        var settings = new ToonPackSettings(Margin: 0);
        var items = Items((8, 4), (4, 8), (8, 8), (8, 8));
        var result = ToonAtlasPacker.Pack(items, settings);

        Assert.Equal([new ToonPackedPage(16, 16)], result.Pages);
        Assert.Equal(
            [
                new ToonPackPlacement(0, 0, 4, 8),
                new ToonPackPlacement(1, 0, 0, 8),
                new ToonPackPlacement(2, 0, 0, 0),
                new ToonPackPlacement(3, 0, 8, 0),
            ],
            result.Placements);
        AssertInvariants(items, settings, result, "ordem de referência");
    }

    [Fact]
    public void Packer_EqualItemsAreOrderedByIndexAndInputOrderOfDifferentItemsDoesNotShiftTheirIndexes()
    {
        var settings = new ToonPackSettings(Margin: 1);
        var items = Items((10, 10), (20, 5), (10, 10), (5, 20), (10, 10));
        var result = ToonAtlasPacker.Pack(items, settings);

        Assert.Equal(Enumerable.Range(0, items.Length), result.Placements.Select(p => p.Item));

        // O item 3 (5x20) é o mais alto, logo o primeiro da ordem interna: fica no canto de partida (margem; margem).
        Assert.Equal(new ToonPackPlacement(3, 0, 1, 1), result.Placements[3]);
        AssertInvariants(items, settings, result, "ordem entre iguais");
    }

    [Fact]
    public void Packer_ResultCollectionsAreReadOnly()
    {
        var result = ToonAtlasPacker.Pack(Items((4, 4)), new ToonPackSettings(1));

        Assert.True(((ICollection<ToonPackPlacement>)result.Placements).IsReadOnly);
        Assert.True(((ICollection<ToonPackedPage>)result.Pages).IsReadOnly);
    }
}
