namespace AlphaKids.Domain.Toon;

/// <summary>Uma variante de escala candidata e a memória de textura que ela ocupa (todas as páginas, RGBA8, sem mipmaps).</summary>
/// <param name="Scale">Escala da variante (1, 1,5, 2 ou 3).</param>
/// <param name="Bytes">Bytes de textura residente da variante inteira (valor negativo conta como 0).</param>
public readonly record struct ToonAtlasVariantInfo(float Scale, long Bytes);

/// <summary>
/// Política de escolha da variante de atlas (docs/toon2d/02_ARQUITETURA_TOON2D.md §7): a variante é a <b>menor escala disponível
/// ≥ <c>renderScale</c></b>, limitada por <see cref="ToonRenderProfile.AtlasScale"/>; o carregador <b>recusa exceder o orçamento
/// de textura do tier</b> e cai para a variante menor seguinte. Funções puras, sem alocação, que nunca lançam para valores
/// numéricos estranhos (NaN, ±∞, negativos): entradas inválidas degradam para a menor escala disponível.
/// </summary>
public static class ToonAtlasScalePolicy
{
    /// <summary>
    /// Memória de uma página RGBA8 sem mipmaps (<c>largura × altura × 4</c>) em aritmética de 64 bits, saturada em
    /// <see cref="long.MaxValue"/>. Dimensão ≤ 0 conta como 0 byte.
    /// </summary>
    public static long PageBytes(int width, int height) => PageBytes(width, height, compressedBc7: false);

    /// <summary>
    /// Memória de uma página em VRAM sem mipmaps: RGBA8 (<c>w × h × 4</c>) ou BC7 (<c>ceil(w/4) × ceil(h/4) × 16</c>, 8 bpp = 4:1).
    /// </summary>
    public static long PageBytes(int width, int height, bool compressedBc7)
    {
        if (width <= 0 || height <= 0)
            return 0L;

        if (compressedBc7)
        {
            var blocksX = ((long)width + 3L) / 4L;
            var blocksY = ((long)height + 3L) / 4L;
            var blocks = blocksX * blocksY;
            return blocks > long.MaxValue / 16L ? long.MaxValue : blocks * 16L;
        }

        var pixels = (long)width * height; // ≤ 2^62: não estoura
        return pixels > long.MaxValue / ToonAtlasLimits.BytesPerPixel
            ? long.MaxValue
            : pixels * ToonAtlasLimits.BytesPerPixel;
    }

    /// <summary>Orçamento de textura do tier em bytes: <c>TextureBudgetMb × 1024 × 1024</c> (negativo conta como 0).</summary>
    public static long BudgetBytes(ToonRenderProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return Math.Max(0, profile.TextureBudgetMb) * 1024L * 1024L;
    }

    /// <summary>
    /// Tamanho em px reais de uma dimensão lógica numa escala: <c>Math.Round(logical × scale, MidpointRounding.AwayFromZero)</c>,
    /// nunca menor que 1. Escala não finita ou ≤ 0 conta como 1×; o resultado é saturado em <see cref="int.MaxValue"/>.
    /// </summary>
    public static int ScaledSize(int logical, float scale)
    {
        if (logical < 1)
            return 1;

        var factor = float.IsFinite(scale) && scale > 0f ? scale : 1f;
        var scaled = Math.Round((double)logical * factor, MidpointRounding.AwayFromZero);
        return scaled >= int.MaxValue ? int.MaxValue : Math.Max(1, (int)scaled);
    }

    /// <summary>
    /// Escala desejada entre as disponíveis. <paramref name="renderScale"/> NaN ou ≤ 1 vale 1; o candidato é a menor escala
    /// disponível ≥ <paramref name="renderScale"/> (ou a maior, se nenhuma alcança); em seguida limita-se a
    /// <paramref name="profileAtlasScale"/>: vale a maior escala disponível ≤ limite e, se todas excedem o limite, a menor
    /// disponível (não dá para descer mais). Entradas de <paramref name="available"/> não finitas ou ≤ 0 são ignoradas; sem
    /// nenhuma entrada válida o resultado é 1. O resultado, quando há entradas válidas, é sempre um elemento de <paramref name="available"/>.
    /// </summary>
    public static float WantedScale(IReadOnlyList<float> available, float renderScale, float profileAtlasScale)
    {
        ArgumentNullException.ThrowIfNull(available);
        var source = new FloatScales(available);
        var index = WantedIndex(source, renderScale, profileAtlasScale);
        return index < 0 ? 1f : source.ScaleAt(index);
    }

    /// <summary>
    /// Escolhe a variante a carregar: parte de <see cref="WantedScale"/> e, enquanto <c>Bytes + residentBytes</c> ultrapassar o
    /// orçamento do tier (<see cref="BudgetBytes"/>), desce para a próxima variante menor. Encaixe exato (soma == orçamento)
    /// cabe. Devolve <c>false</c> (e <paramref name="chosen"/> = <c>default</c>) se não há variante ou se nem a menor cabe.
    /// </summary>
    /// <param name="variants">Variantes disponíveis, em qualquer ordem (escalas repetidas: vale a primeira).</param>
    /// <param name="renderScale">Escala do alvo de render sobre a tela virtual 1280×720.</param>
    /// <param name="profile">Perfil do tier (escala máxima de atlas e orçamento de textura).</param>
    /// <param name="residentBytes">Textura já residente (outros contextos carregados); negativo conta como 0.</param>
    /// <param name="chosen">Variante escolhida.</param>
    public static bool TryChoose(
        IReadOnlyList<ToonAtlasVariantInfo> variants,
        float renderScale,
        ToonRenderProfile profile,
        long residentBytes,
        out ToonAtlasVariantInfo chosen)
    {
        ArgumentNullException.ThrowIfNull(variants);
        ArgumentNullException.ThrowIfNull(profile);

        chosen = default;
        var source = new VariantScales(variants);
        var index = WantedIndex(source, renderScale, profile.AtlasScale);
        if (index < 0)
            return false;

        // Folga restante; ambos os termos são ≥ 0, então a subtração não estoura e pode ficar negativa (nada cabe).
        var room = BudgetBytes(profile) - Math.Max(0L, residentBytes);
        while (index >= 0)
        {
            var candidate = variants[index];
            if (Math.Max(0L, candidate.Bytes) <= room)
            {
                chosen = candidate;
                return true;
            }

            index = NextSmallerIndex(source, candidate.Scale);
        }

        return false;
    }

    // ───────────────────────────── Núcleo único (sem alocação) ─────────────────────────────

    private interface IScaleSource
    {
        int Count { get; }

        float ScaleAt(int index);
    }

    private readonly struct FloatScales(IReadOnlyList<float> items) : IScaleSource
    {
        public int Count => items.Count;

        public float ScaleAt(int index) => items[index];
    }

    private readonly struct VariantScales(IReadOnlyList<ToonAtlasVariantInfo> items) : IScaleSource
    {
        public int Count => items.Count;

        public float ScaleAt(int index) => items[index].Scale;
    }

    /// <summary>Índice da escala desejada (primeira ocorrência em empate) ou -1 se não há escala válida.</summary>
    private static int WantedIndex<TSource>(TSource source, float renderScale, float cap)
        where TSource : struct, IScaleSource
    {
        var floor = renderScale > 1f ? renderScale : 1f; // NaN e ≤ 1 viram 1; +∞ fica +∞ (pega a maior)
        int smallest = -1, largest = -1, smallestAtLeastFloor = -1, largestWithinCap = -1;

        for (var i = 0; i < source.Count; i++)
        {
            var s = source.ScaleAt(i);
            if (!float.IsFinite(s) || s <= 0f)
                continue;

            if (smallest < 0 || s < source.ScaleAt(smallest))
                smallest = i;
            if (largest < 0 || s > source.ScaleAt(largest))
                largest = i;
            if (s >= floor && (smallestAtLeastFloor < 0 || s < source.ScaleAt(smallestAtLeastFloor)))
                smallestAtLeastFloor = i;

            // Comparação positiva: com limite NaN nenhuma escala "cabe" e o resultado cai na menor disponível.
            if (s <= cap && (largestWithinCap < 0 || s > source.ScaleAt(largestWithinCap)))
                largestWithinCap = i;
        }

        if (smallest < 0)
            return -1;

        var candidate = smallestAtLeastFloor >= 0 ? smallestAtLeastFloor : largest;
        if (source.ScaleAt(candidate) <= cap)
            return candidate;

        return largestWithinCap >= 0 ? largestWithinCap : smallest;
    }

    /// <summary>Índice da maior escala válida estritamente menor que <paramref name="below"/>, ou -1.</summary>
    private static int NextSmallerIndex<TSource>(TSource source, float below)
        where TSource : struct, IScaleSource
    {
        var best = -1;
        for (var i = 0; i < source.Count; i++)
        {
            var s = source.ScaleAt(i);
            if (!float.IsFinite(s) || s <= 0f || !(s < below))
                continue;

            if (best < 0 || s > source.ScaleAt(best))
                best = i;
        }

        return best;
    }
}
