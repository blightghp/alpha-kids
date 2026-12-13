using System.Numerics;
using AlphaKids.Domain.Toon;
using Raylib_cs;

namespace AlphaKids.Game.Toon;

/// <summary>
/// Uma <b>variante de escala carregada</b> de um contexto de atlas (docs/toon2d/06 §6): páginas na GPU (ou apenas contabilizadas, sem
/// janela), regiões em tabelas planas, sockets e clipes resolvidos. Dona das páginas: <see cref="Dispose"/> as descarrega uma vez.
/// </summary>
/// <remarks>
/// <para><b>Vida útil:</b> sprites e clipes guardam uma referência a este objeto. Depois de <see cref="Dispose"/> (descarga ou
/// recarga pela biblioteca) <see cref="IsDisposed"/> vale <c>true</c> e todos eles degradam em silêncio — não desenham, não
/// resolvem sockets e nunca acessam uma textura liberada. Uma recarga cria um <b>novo</b> atlas (outra <see cref="Generation"/>);
/// quem guarda sprites antigos precisa pedi-los de novo.</para>
/// <para>Uso de thread única (laço principal). Todas as consultas de região/socket/clipe são sem alocação.</para>
/// </remarks>
public sealed class ToonAtlas : IDisposable
{
    private static int _generationCounter;

    private readonly ToonAtlasLayout _layout;
    private readonly IToonPageSource _source;
    private readonly ToonPageHandle[] _pages;
    private readonly Dictionary<string, FlipbookClip> _clips;
    private readonly long _residentBytes;
    private readonly bool _hasGpuTextures;
    private bool _disposed;

    internal ToonAtlas(ToonAtlasLayout layout, ToonPageHandle[] pages, IToonPageSource source)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(source);
        _layout = layout;
        _pages = pages;
        _source = source;
        _residentBytes = layout.PageBytes();
        Generation = Interlocked.Increment(ref _generationCounter);

        var gpu = pages.Length > 0;
        foreach (var page in pages)
            gpu &= page.HasGpuTexture;
        _hasGpuTextures = gpu;

        _clips = new Dictionary<string, FlipbookClip>(layout.Clips.Length, StringComparer.Ordinal);
        foreach (var spec in layout.Clips)
            _clips.Add(spec.Id, new FlipbookClip(this, spec));
    }

    /// <summary>Contexto do atlas (<c>global_ui</c>, <c>cast</c>, <c>toon_lab</c>…).</summary>
    public string Context => _layout.Context;

    /// <summary>Escala da variante carregada (1, 1,5, 2 ou 3).</summary>
    public float Scale => _layout.Scale;

    /// <summary>Número único (crescente no processo) desta carga; uma recarga do mesmo contexto tem outro número.</summary>
    public int Generation { get; }

    /// <summary>Verdadeiro depois de <see cref="Dispose"/>: sprites e clipes deste atlas viram no-op.</summary>
    public bool IsDisposed => _disposed;

    /// <summary>Quantidade de desenhos (regiões).</summary>
    public int RegionCount => _layout.Regions.Length;

    /// <summary>Quantidade de páginas (PNGs) da variante.</summary>
    public int PageCount => _pages.Length;

    /// <summary>Quantidade de clipes.</summary>
    public int ClipCount => _layout.Clips.Length;

    /// <summary>Memória de textura residente (RGBA8, sem mipmaps) enquanto o atlas está vivo; 0 depois de <see cref="Dispose"/>.</summary>
    public long ResidentBytes => _disposed ? 0L : _residentBytes;

    /// <summary>Verdadeiro quando todas as páginas têm textura de GPU (falso em testes sem janela e depois de <see cref="Dispose"/>).</summary>
    public bool HasGpuTextures => !_disposed && _hasGpuTextures;

    /// <summary>Procura um desenho pelo ID; <paramref name="regionIndex"/> é -1 quando não existe.</summary>
    public bool TryGetRegion(string drawingId, out int regionIndex)
    {
        regionIndex = -1;
        if (drawingId is null || !_layout.RegionByName.TryGetValue(drawingId, out var index))
            return false;

        regionIndex = index;
        return true;
    }

    /// <summary>ID do desenho da região (cadeia vazia para índice inválido).</summary>
    public string RegionId(int regionIndex) => IsValidRegion(regionIndex) ? _layout.RegionIds[regionIndex] : string.Empty;

    /// <summary>Sprite da região. Índice fora do intervalo devolve um sprite de substituição (nunca lança).</summary>
    public ToonSprite Sprite(int regionIndex) =>
        IsValidRegion(regionIndex) ? new ToonSprite(this, regionIndex) : ToonSprite.Placeholder(default);

    /// <summary>Procura um clipe (flipbook ou conjunto indexado) pelo ID.</summary>
    public bool TryGetClip(string clipId, out FlipbookClip clip)
    {
        if (clipId is not null && _clips.TryGetValue(clipId, out var found))
        {
            clip = found;
            return true;
        }

        clip = null!;
        return false;
    }

    /// <summary>Slot de um nome de socket neste atlas (use com <see cref="SocketRig"/>); -1 quando nenhum desenho tem esse socket.</summary>
    public int SocketSlot(string name) =>
        name is not null && _layout.SocketSlots.TryGetValue(name, out var slot) ? slot : -1;

    /// <summary>Tamanho lógico (1×) do desenho; zero para índice inválido.</summary>
    public Vector2 GetLogicalSize(int regionIndex) =>
        IsValidRegion(regionIndex)
            ? new Vector2(_layout.Regions[regionIndex].LogicalWidth, _layout.Regions[regionIndex].LogicalHeight)
            : Vector2.Zero;

    /// <summary>Pivô lógico do desenho (a partir do canto superior esquerdo); zero para índice inválido.</summary>
    public Vector2 GetPivot(int regionIndex) =>
        IsValidRegion(regionIndex)
            ? new Vector2(_layout.Regions[regionIndex].PivotX, _layout.Regions[regionIndex].PivotY)
            : Vector2.Zero;

    /// <summary>Retângulo-fonte (px reais da variante, sem extrusão) do desenho na sua página; vazio para índice inválido.</summary>
    public Rectangle GetSourceRect(int regionIndex)
    {
        if (!IsValidRegion(regionIndex))
            return default;

        var r = _layout.Regions[regionIndex];
        return new Rectangle(r.SrcX, r.SrcY, r.SrcWidth, r.SrcHeight);
    }

    /// <summary>Índice da página do desenho; -1 para índice inválido.</summary>
    public int GetPage(int regionIndex) => IsValidRegion(regionIndex) ? _layout.Regions[regionIndex].Page : -1;

    /// <summary>Textura de uma página. Falso sem GPU, para página inexistente e depois de <see cref="Dispose"/>.</summary>
    public bool TryGetPageTexture(int page, out Texture2D texture)
    {
        if (!_disposed && (uint)page < (uint)_pages.Length && _pages[page].HasGpuTexture)
        {
            texture = _pages[page].Texture;
            return true;
        }

        texture = default;
        return false;
    }

    /// <summary>Descarrega as páginas (uma única vez; chamadas seguintes não fazem nada). Falhas de descarga individuais não impedem as demais.</summary>
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        foreach (var page in _pages)
        {
            try
            {
                _source.Unload(page);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // Uma página que não descarrega não pode impedir a descarga das demais nem derrubar o jogo.
            }
        }
    }

    internal bool IsValidRegion(int regionIndex) => (uint)regionIndex < (uint)_layout.Regions.Length;

    internal ToonRegionData Region(int regionIndex) => _layout.Regions[regionIndex];

    internal ToonSocketData SocketAt(int index) => _layout.Sockets[index];
}
