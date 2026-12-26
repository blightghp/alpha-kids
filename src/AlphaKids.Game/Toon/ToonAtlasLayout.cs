using AlphaKids.Domain.Toon;

namespace AlphaKids.Game.Toon;

/// <summary>Região de um desenho numa variante de atlas carregada: retângulo-fonte em px reais e geometria lógica (1×).</summary>
/// <param name="Page">Índice da página dentro da variante.</param>
/// <param name="SrcX">X do retângulo interno (sem extrusão) na página, em px reais.</param>
/// <param name="SrcY">Y do retângulo interno na página, em px reais.</param>
/// <param name="SrcWidth">Largura do retângulo interno, em px reais.</param>
/// <param name="SrcHeight">Altura do retângulo interno, em px reais.</param>
/// <param name="LogicalWidth">Largura lógica (1×) do desenho.</param>
/// <param name="LogicalHeight">Altura lógica (1×) do desenho.</param>
/// <param name="PivotX">X do pivô em px lógicos a partir da borda esquerda.</param>
/// <param name="PivotY">Y do pivô em px lógicos a partir da borda superior.</param>
/// <param name="SocketStart">Índice do primeiro socket da região na tabela plana.</param>
/// <param name="SocketCount">Quantidade de sockets da região.</param>
internal readonly record struct ToonRegionData(
    int Page,
    float SrcX,
    float SrcY,
    float SrcWidth,
    float SrcHeight,
    float LogicalWidth,
    float LogicalHeight,
    float PivotX,
    float PivotY,
    int SocketStart,
    int SocketCount);

/// <summary>Socket de uma região: <see cref="Slot"/> é o índice do nome na tabela do atlas; posição e rotação em px/graus lógicos.</summary>
internal readonly record struct ToonSocketData(int Slot, float X, float Y, float Rotation);

/// <summary>Clipe resolvido, ainda sem o atlas dono: regiões na ordem dos quadros.</summary>
internal sealed record ToonClipSpec(string Id, int Fps, ToonLoopMode Loop, ToonClipCadence Cadence, int[] Regions);

/// <summary>Como montar as páginas de uma variante derivada: um plano por página e as páginas mestras em disco.</summary>
internal sealed record ToonDerivedSource(ToonDerivedPagePlan[] Pages, IReadOnlyList<ToonAtlasPage> MasterPages);

/// <summary>
/// Leitura pura (sem GPU, sem arquivos) de uma variante de escala de um <see cref="ToonAtlasDocument"/> em tabelas planas:
/// regiões, sockets, índice de nomes e clipes. Reverifica o essencial (página válida, retângulo dentro da página, quadros
/// existentes) mesmo que o documento não tenha passado pelo validador — o carregador nunca confia no JSON.
/// </summary>
internal sealed class ToonAtlasLayout
{
    private ToonAtlasLayout(
        string context,
        float scale,
        IReadOnlyList<ToonAtlasPage> pages,
        string[] regionIds,
        ToonRegionData[] regions,
        ToonSocketData[] sockets,
        Dictionary<string, int> regionByName,
        Dictionary<string, int> socketSlots,
        ToonClipSpec[] clips,
        ToonDerivedSource? derived)
    {
        Context = context;
        Scale = scale;
        Pages = pages;
        RegionIds = regionIds;
        Regions = regions;
        Sockets = sockets;
        RegionByName = regionByName;
        SocketSlots = socketSlots;
        Clips = clips;
        Derived = derived;
    }

    public string Context { get; }

    public float Scale { get; }

    public IReadOnlyList<ToonAtlasPage> Pages { get; }

    public string[] RegionIds { get; }

    public ToonRegionData[] Regions { get; }

    public ToonSocketData[] Sockets { get; }

    public Dictionary<string, int> RegionByName { get; }

    public Dictionary<string, int> SocketSlots { get; }

    public ToonClipSpec[] Clips { get; }

    /// <summary>Montagem das páginas quando a variante é derivada (<c>null</c>: as páginas estão em disco).</summary>
    public ToonDerivedSource? Derived { get; }

    /// <summary>Soma dos bytes (RGBA8, sem mipmaps) das páginas da variante.</summary>
    public long PageBytes()
    {
        var total = 0L;
        foreach (var page in Pages)
        {
            var bytes = ToonAtlasScalePolicy.PageBytes(page.Width, page.Height);
            total = bytes > long.MaxValue - total ? long.MaxValue : total + bytes;
        }

        return total;
    }

    /// <summary>Lê a variante de escala <paramref name="scale"/> do documento; <c>false</c> com a razão (pt-BR) se algo não fecha.</summary>
    public static bool TryBuild(ToonAtlasDocument doc, float scale, out ToonAtlasLayout? layout, out string error)
    {
        ArgumentNullException.ThrowIfNull(doc);
        layout = null;
        error = string.Empty;

        if (!doc.TryGetVariant(scale, out var variant) || variant.Pages is not { Count: > 0 } pages)
        {
            error = $"o atlas '{doc.Context}' não tem a variante {scale.ToString(System.Globalization.CultureInfo.InvariantCulture)}x.";
            return false;
        }

        var drawings = doc.Drawings ?? [];
        var regionIds = new string[drawings.Count];
        var regions = new ToonRegionData[drawings.Count];
        var regionByName = new Dictionary<string, int>(drawings.Count, StringComparer.Ordinal);
        var socketSlots = new Dictionary<string, int>(StringComparer.Ordinal);
        var sockets = new List<ToonSocketData>();

        for (var i = 0; i < drawings.Count; i++)
        {
            var d = drawings[i];
            if (d is null || string.IsNullOrEmpty(d.Id))
            {
                error = $"desenho {i} sem ID.";
                return false;
            }

            if (!regionByName.TryAdd(d.Id, i))
            {
                error = $"desenho '{d.Id}' duplicado.";
                return false;
            }

            if (!d.TryGetRect(scale, out var rect))
            {
                error = $"desenho '{d.Id}' sem retângulo na variante {scale.ToString(System.Globalization.CultureInfo.InvariantCulture)}x.";
                return false;
            }

            if (rect.Page < 0 || rect.Page >= pages.Count || pages[rect.Page] is not { } page)
            {
                error = $"desenho '{d.Id}' aponta para a página {rect.Page}, que não existe.";
                return false;
            }

            if (rect.Width < 1 || rect.Height < 1 || rect.X < 0 || rect.Y < 0
                || (long)rect.X + rect.Width > page.Width || (long)rect.Y + rect.Height > page.Height)
            {
                error = $"desenho '{d.Id}' tem retângulo fora da página {rect.Page}.";
                return false;
            }

            if (d.Width < 1 || d.Height < 1 || !float.IsFinite(d.PivotX) || !float.IsFinite(d.PivotY))
            {
                error = $"desenho '{d.Id}' com tamanho ou pivô inválido.";
                return false;
            }

            var socketStart = sockets.Count;
            foreach (var s in d.Sockets ?? [])
            {
                if (s is null || string.IsNullOrEmpty(s.Name) || !float.IsFinite(s.X) || !float.IsFinite(s.Y) || !float.IsFinite(s.Rotation))
                {
                    error = $"desenho '{d.Id}' tem um socket inválido.";
                    return false;
                }

                if (!socketSlots.TryGetValue(s.Name, out var slot))
                {
                    slot = socketSlots.Count;
                    socketSlots.Add(s.Name, slot);
                }

                sockets.Add(new ToonSocketData(slot, s.X, s.Y, s.Rotation));
            }

            regionIds[i] = d.Id;
            regions[i] = new ToonRegionData(
                rect.Page, rect.X, rect.Y, rect.Width, rect.Height,
                d.Width, d.Height, d.PivotX, d.PivotY,
                socketStart, sockets.Count - socketStart);
        }

        ToonDerivedSource? derived = null;
        if (variant.IsDerived)
        {
            if (!ToonDerivedPages.TryPlan(doc, variant, out var plans, out var master, out error))
                return false;

            derived = new ToonDerivedSource(plans, master.Pages);
        }

        var sourceClips = doc.Clips ?? [];
        var clips = new ToonClipSpec[sourceClips.Count];
        var clipIds = new HashSet<string>(StringComparer.Ordinal);
        for (var c = 0; c < sourceClips.Count; c++)
        {
            var clip = sourceClips[c];
            if (clip is null || string.IsNullOrEmpty(clip.Id) || !clipIds.Add(clip.Id))
            {
                error = $"clipe {c} sem ID ou duplicado.";
                return false;
            }

            var frames = clip.Frames ?? [];
            if (frames.Count < 1 || frames.Count > ToonAtlasLimits.MaxFramesPerClip)
            {
                error = $"clipe '{clip.Id}' com {frames.Count} quadros (permitido 1..{ToonAtlasLimits.MaxFramesPerClip}).";
                return false;
            }

            var indices = new int[frames.Count];
            for (var f = 0; f < frames.Count; f++)
            {
                if (frames[f] is not { } frameId || !regionByName.TryGetValue(frameId, out indices[f]))
                {
                    error = $"clipe '{clip.Id}' referencia um desenho inexistente (quadro {f}).";
                    return false;
                }
            }

            clips[c] = new ToonClipSpec(clip.Id, clip.Fps, clip.Loop, clip.Cadence, indices);
        }

        layout = new ToonAtlasLayout(doc.Context, scale, pages, regionIds, regions, sockets.ToArray(), regionByName, socketSlots, clips, derived);
        return true;
    }
}
