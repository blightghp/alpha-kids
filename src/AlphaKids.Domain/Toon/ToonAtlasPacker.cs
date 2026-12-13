using System.Collections.ObjectModel;
using System.Numerics;

namespace AlphaKids.Domain.Toon;

/// <summary>Um item a empacotar: pegada em px <b>incluindo</b> a extrusão de 1 px (a margem é adicionada pelo empacotador).</summary>
/// <param name="Width">Largura da pegada, em px (≥ 1).</param>
/// <param name="Height">Altura da pegada, em px (≥ 1).</param>
public readonly record struct ToonPackItem(int Width, int Height);

/// <summary>Parâmetros do empacotamento.</summary>
/// <param name="Margin">Vão mínimo, em px, entre pegadas e entre pegada e borda da página (≥ 0; a ferramenta usa <c>ceil(2 × escala)</c>).</param>
/// <param name="MaxPageSize">Maior lado de uma página, em px (1…<see cref="ToonAtlasLimits.MaxPageSize"/>).</param>
/// <param name="PowerOfTwo">Quando verdadeiro, cada lado de página é potência de dois (a maior potência ≤ <paramref name="MaxPageSize"/> é o teto).</param>
public readonly record struct ToonPackSettings(int Margin, int MaxPageSize = ToonAtlasLimits.MaxPageSize, bool PowerOfTwo = true);

/// <summary>Posição de um item: canto superior esquerdo da sua pegada na página.</summary>
/// <param name="Item">Índice do item na lista de entrada.</param>
/// <param name="Page">Índice da página em <see cref="ToonPackResult.Pages"/>.</param>
/// <param name="X">X da pegada na página (≥ margem).</param>
/// <param name="Y">Y da pegada na página (≥ margem).</param>
public readonly record struct ToonPackPlacement(int Item, int Page, int X, int Y);

/// <summary>Tamanho final de uma página.</summary>
/// <param name="Width">Largura em px.</param>
/// <param name="Height">Altura em px.</param>
public readonly record struct ToonPackedPage(int Width, int Height);

/// <summary>Resultado do empacotamento.</summary>
/// <param name="Placements">Posições, na <b>mesma ordem dos itens de entrada</b> (índice == índice do item).</param>
/// <param name="Pages">Páginas geradas.</param>
public sealed record ToonPackResult(IReadOnlyList<ToonPackPlacement> Placements, IReadOnlyList<ToonPackedPage> Pages);

/// <summary>
/// Geometria do empacotador de atlas (TA-02): <b>MaxRects</b> determinístico com heurística <i>best short side fit</i>, sem
/// rotação. Garantias: todas as pegadas ficam dentro das páginas; vão entre quaisquer duas pegadas e entre pegada e borda
/// ≥ <see cref="ToonPackSettings.Margin"/>; páginas ≤ <see cref="ToonPackSettings.MaxPageSize"/>; lados potência de dois quando
/// pedido; a menor página (POT) que acomoda tudo — uma só se possível; senão páginas cheias e uma última página reduzida;
/// entrada igual gera saída igual (sem <see cref="Random"/>, sem ordem de dicionário, sem ponto flutuante). Os itens são
/// ordenados por (altura desc, largura desc, índice asc) internamente.
/// </summary>
public static class ToonAtlasPacker
{
    /// <summary>Empacota <paramref name="items"/> segundo <paramref name="settings"/>.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="items"/> é nulo.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Margem negativa ou <see cref="ToonPackSettings.MaxPageSize"/> fora de 1…<see cref="ToonAtlasLimits.MaxPageSize"/>.</exception>
    /// <exception cref="ArgumentException">Itens demais, item com lado &lt; 1, ou item que não cabe sozinho numa página máxima vazia (com as margens).</exception>
    public static ToonPackResult Pack(IReadOnlyList<ToonPackItem> items, ToonPackSettings settings)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (settings.Margin < 0)
            throw new ArgumentOutOfRangeException(nameof(settings), settings.Margin, "A margem do empacotador não pode ser negativa.");
        if (settings.MaxPageSize is < 1 or > ToonAtlasLimits.MaxPageSize)
        {
            throw new ArgumentOutOfRangeException(
                nameof(settings), settings.MaxPageSize, $"O tamanho máximo de página deve estar entre 1 e {ToonAtlasLimits.MaxPageSize}.");
        }

        if (items.Count > ToonAtlasLimits.MaxPackItems)
            throw new ArgumentException($"Itens demais para empacotar ({items.Count}; máximo {ToonAtlasLimits.MaxPackItems}).", nameof(items));
        if (items.Count == 0)
            return new ToonPackResult([], []);

        var margin = settings.Margin;
        var maxSide = settings.PowerOfTwo ? LargestPowerOfTwoAtMost(settings.MaxPageSize) : settings.MaxPageSize;
        ValidateItems(items, margin, maxSide);

        var placements = new ToonPackPlacement[items.Count];
        var pages = new List<ToonPackedPage>();
        var remaining = SortedOrder(items);
        while (remaining.Length > 0)
        {
            var spots = new Spot[remaining.Length];
            if (TryPackSinglePage(items, remaining, margin, maxSide, settings.PowerOfTwo, spots, out var width, out var height))
            {
                Commit(remaining, spots, pages.Count, margin, placements);
                pages.Add(new ToonPackedPage(width, height));
                break;
            }

            // Não cabe numa página só: preenche uma página cheia e leva o que sobrou para a próxima.
            var rejected = FillFullPage(items, remaining, margin, maxSide, spots);
            Commit(remaining, spots, pages.Count, margin, placements);
            pages.Add(new ToonPackedPage(maxSide, maxSide));
            remaining = rejected;
        }

        return new ToonPackResult(Array.AsReadOnly(placements), new ReadOnlyCollection<ToonPackedPage>(pages));
    }

    // ───────────────────────────── Validação e ordenação ─────────────────────────────

    private static void ValidateItems(IReadOnlyList<ToonPackItem> items, int margin, int maxSide)
    {
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item.Width < 1 || item.Height < 1)
                throw new ArgumentException($"O item {i} tem tamanho inválido ({item.Width}x{item.Height}); os lados devem ser ≥ 1.", nameof(items));

            if (item.Width + (2L * margin) > maxSide || item.Height + (2L * margin) > maxSide)
            {
                throw new ArgumentException(
                    $"O item {i} ({item.Width}x{item.Height}) não cabe numa página vazia de {maxSide}x{maxSide} px com margem de {margin} px.",
                    nameof(items));
            }
        }
    }

    /// <summary>Índices ordenados por (altura desc, largura desc, índice asc): ordem total, portanto determinística.</summary>
    private static int[] SortedOrder(IReadOnlyList<ToonPackItem> items)
    {
        var order = new int[items.Count];
        for (var i = 0; i < order.Length; i++)
            order[i] = i;

        Array.Sort(order, (a, b) =>
        {
            var c = items[b].Height.CompareTo(items[a].Height);
            if (c != 0)
                return c;
            c = items[b].Width.CompareTo(items[a].Width);
            return c != 0 ? c : a.CompareTo(b);
        });
        return order;
    }

    private static int LargestPowerOfTwoAtMost(int value) => 1 << BitOperations.Log2((uint)value);

    // ───────────────────────────── Escolha do tamanho de página ─────────────────────────────

    /// <summary>Tenta acomodar todos os itens numa única página (a menor possível); preenche <paramref name="spots"/> em coordenadas do "bin".</summary>
    private static bool TryPackSinglePage(
        IReadOnlyList<ToonPackItem> items,
        int[] order,
        int margin,
        int maxSide,
        bool powerOfTwo,
        Spot[] spots,
        out int pageWidth,
        out int pageHeight)
    {
        pageWidth = 0;
        pageHeight = 0;

        long paddedArea = 0;
        var minWidth = 0;
        var minHeight = 0;
        foreach (var index in order)
        {
            var item = items[index];
            paddedArea += (long)(item.Width + margin) * (item.Height + margin);
            minWidth = Math.Max(minWidth, item.Width + (2 * margin));
            minHeight = Math.Max(minHeight, item.Height + (2 * margin));
        }

        // Cota inferior: a área útil de uma página (descontada a margem direita/inferior) tem de comportar as pegadas acolchoadas.
        if (paddedArea > (long)(maxSide - margin) * (maxSide - margin))
            return false;

        if (powerOfTwo)
        {
            foreach (var (candidateWidth, candidateHeight) in PowerOfTwoCandidates(maxSide, minWidth, minHeight, margin, paddedArea))
            {
                if (StrictPack(items, order, margin, candidateWidth, candidateHeight, spots))
                {
                    pageWidth = candidateWidth;
                    pageHeight = candidateHeight;
                    return true;
                }
            }

            return false;
        }

        return TryPackTightSquare(items, order, margin, maxSide, minWidth, minHeight, paddedArea, spots, out pageWidth, out pageHeight);
    }

    /// <summary>Tamanhos (largura, altura) potência de dois que podem comportar o conteúdo, do menor ao maior (área, depois lado maior, depois mais largo).</summary>
    private static List<(int Width, int Height)> PowerOfTwoCandidates(int maxSide, int minWidth, int minHeight, int margin, long paddedArea)
    {
        var candidates = new List<(int Width, int Height)>();
        for (var width = 1; width <= maxSide; width <<= 1)
        {
            if (width < minWidth)
                continue;

            for (var height = 1; height <= maxSide; height <<= 1)
            {
                if (height >= minHeight && (long)(width - margin) * (height - margin) >= paddedArea)
                    candidates.Add((width, height));
            }
        }

        candidates.Sort(static (a, b) =>
        {
            var c = ((long)a.Width * a.Height).CompareTo((long)b.Width * b.Height);
            if (c != 0)
                return c;
            c = Math.Max(a.Width, a.Height).CompareTo(Math.Max(b.Width, b.Height));
            return c != 0 ? c : b.Width.CompareTo(a.Width);
        });
        return candidates;
    }

    /// <summary>
    /// Sem potência de dois: procura o menor quadrado que acomoda tudo (busca binária) e reduz a página à caixa envolvente
    /// do resultado (largura/altura exatas + margem).
    /// </summary>
    private static bool TryPackTightSquare(
        IReadOnlyList<ToonPackItem> items,
        int[] order,
        int margin,
        int maxSide,
        int minWidth,
        int minHeight,
        long paddedArea,
        Spot[] spots,
        out int pageWidth,
        out int pageHeight)
    {
        pageWidth = 0;
        pageHeight = 0;

        var low = Math.Max(Math.Max(minWidth, minHeight), margin + CeilSqrt(paddedArea));
        if (low > maxSide || !StrictPack(items, order, margin, maxSide, maxSide, spots))
            return false;

        var best = new Spot[spots.Length];
        Array.Copy(spots, best, spots.Length);
        var trial = new Spot[spots.Length];
        var high = maxSide;
        while (low < high)
        {
            var mid = low + ((high - low) / 2);
            if (StrictPack(items, order, margin, mid, mid, trial))
            {
                high = mid;
                (best, trial) = (trial, best);
            }
            else
            {
                low = mid + 1;
            }
        }

        Array.Copy(best, spots, spots.Length);
        for (var j = 0; j < order.Length; j++)
        {
            var item = items[order[j]];
            pageWidth = Math.Max(pageWidth, spots[j].X + item.Width + (2 * margin));
            pageHeight = Math.Max(pageHeight, spots[j].Y + item.Height + (2 * margin));
        }

        return true;
    }

    private static int CeilSqrt(long value)
    {
        var root = (long)Math.Sqrt(value);
        while (root * root < value)
            root++;
        while (root > 0 && (root - 1) * (root - 1) >= value)
            root--;
        return (int)root;
    }

    // ───────────────────────────── MaxRects ─────────────────────────────

    /// <summary>Insere todos os itens, na ordem, numa página <paramref name="pageWidth"/>×<paramref name="pageHeight"/>; falha no primeiro que não couber.</summary>
    private static bool StrictPack(
        IReadOnlyList<ToonPackItem> items,
        int[] order,
        int margin,
        int pageWidth,
        int pageHeight,
        Spot[] spots)
    {
        // Cada item ocupa (largura+margem) × (altura+margem) num "bin" reduzido de uma margem à direita e embaixo; a posição
        // real soma a margem à esquerda e em cima. Assim o vão entre pegadas e até a borda é ≥ margem por construção.
        var bin = new MaxRectsBin(pageWidth - margin, pageHeight - margin);
        for (var j = 0; j < order.Length; j++)
        {
            var item = items[order[j]];
            if (!bin.TryInsert(item.Width + margin, item.Height + margin, out var x, out var y))
                return false;
            spots[j] = new Spot(x, y);
        }

        return true;
    }

    /// <summary>Preenche uma página cheia com o que couber (os demais itens, em ordem, são devolvidos) e marca os rejeitados com X = -1.</summary>
    private static int[] FillFullPage(IReadOnlyList<ToonPackItem> items, int[] order, int margin, int side, Spot[] spots)
    {
        var bin = new MaxRectsBin(side - margin, side - margin);
        var rejected = new List<int>();
        for (var j = 0; j < order.Length; j++)
        {
            var item = items[order[j]];
            if (bin.TryInsert(item.Width + margin, item.Height + margin, out var x, out var y))
            {
                spots[j] = new Spot(x, y);
            }
            else
            {
                spots[j] = new Spot(-1, -1);
                rejected.Add(order[j]);
            }
        }

        return [.. rejected];
    }

    private static void Commit(int[] order, Spot[] spots, int page, int margin, ToonPackPlacement[] placements)
    {
        for (var j = 0; j < order.Length; j++)
        {
            if (spots[j].X >= 0)
                placements[order[j]] = new ToonPackPlacement(order[j], page, spots[j].X + margin, spots[j].Y + margin);
        }
    }

    private readonly record struct Spot(int X, int Y);

    private readonly record struct FreeRect(int X, int Y, int Width, int Height)
    {
        public int Right => X + Width;

        public int Bottom => Y + Height;

        public bool Contains(FreeRect other) =>
            X <= other.X && Y <= other.Y && Right >= other.Right && Bottom >= other.Bottom;
    }

    /// <summary>
    /// Lista de retângulos livres máximos (Jukka Jylänki). Escolha por <i>best short side fit</i> — menor folga no lado curto,
    /// depois no lado longo, depois menor Y e menor X, o que torna o resultado independente da ordem da lista.
    /// </summary>
    private sealed class MaxRectsBin
    {
        private readonly List<FreeRect> _free = new(32);
        private readonly List<FreeRect> _fresh = new(8);

        public MaxRectsBin(int width, int height) => _free.Add(new FreeRect(0, 0, width, height));

        public bool TryInsert(int width, int height, out int x, out int y)
        {
            var best = -1;
            var bestShort = int.MaxValue;
            var bestLong = int.MaxValue;
            for (var i = 0; i < _free.Count; i++)
            {
                var free = _free[i];
                if (free.Width < width || free.Height < height)
                    continue;

                var leftoverX = free.Width - width;
                var leftoverY = free.Height - height;
                var shortSide = Math.Min(leftoverX, leftoverY);
                var longSide = Math.Max(leftoverX, leftoverY);
                if (best < 0 || IsBetter(shortSide, longSide, free, bestShort, bestLong, _free[best]))
                {
                    best = i;
                    bestShort = shortSide;
                    bestLong = longSide;
                }
            }

            if (best < 0)
            {
                x = 0;
                y = 0;
                return false;
            }

            x = _free[best].X;
            y = _free[best].Y;
            Occupy(x, y, width, height);
            return true;
        }

        private static bool IsBetter(int shortSide, int longSide, FreeRect candidate, int bestShort, int bestLong, FreeRect best)
        {
            if (shortSide != bestShort)
                return shortSide < bestShort;
            if (longSide != bestLong)
                return longSide < bestLong;
            return candidate.Y != best.Y ? candidate.Y < best.Y : candidate.X < best.X;
        }

        /// <summary>Marca a área como ocupada: parte os livres que a cruzam e descarta os contidos em outros.</summary>
        private void Occupy(int x, int y, int width, int height)
        {
            var right = x + width;
            var bottom = y + height;
            _fresh.Clear();

            var kept = 0;
            for (var i = 0; i < _free.Count; i++)
            {
                var free = _free[i];
                if (x >= free.Right || right <= free.X || y >= free.Bottom || bottom <= free.Y)
                {
                    _free[kept++] = free; // não cruza a área ocupada
                    continue;
                }

                if (x > free.X)
                    _fresh.Add(new FreeRect(free.X, free.Y, x - free.X, free.Height));
                if (right < free.Right)
                    _fresh.Add(new FreeRect(right, free.Y, free.Right - right, free.Height));
                if (y > free.Y)
                    _fresh.Add(new FreeRect(free.X, free.Y, free.Width, y - free.Y));
                if (bottom < free.Bottom)
                    _fresh.Add(new FreeRect(free.X, bottom, free.Width, free.Bottom - bottom));
            }

            _free.RemoveRange(kept, _free.Count - kept);

            // Um livre antigo nunca cabe num novo (seria contido no livre que foi partido), então só os novos precisam ser conferidos.
            for (var i = 0; i < _fresh.Count; i++)
            {
                var candidate = _fresh[i];
                var redundant = false;
                for (var j = 0; j < kept && !redundant; j++)
                    redundant = _free[j].Contains(candidate);

                for (var j = 0; j < _fresh.Count && !redundant; j++)
                {
                    if (j != i && _fresh[j].Contains(candidate))
                        redundant = _fresh[j] != candidate || j < i; // iguais: mantém só o primeiro
                }

                if (!redundant)
                    _free.Add(candidate);
            }
        }
    }
}
