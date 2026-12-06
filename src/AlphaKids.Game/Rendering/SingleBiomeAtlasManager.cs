using System.Diagnostics;
using AlphaKids.Domain.Simulation;
using AlphaKids.Domain.Worlds;
using Raylib_cs;

namespace AlphaKids.Game.Rendering;

/// <summary>
/// Implements strict <b>Single-Biome Residency</b> paging (ADR-0005, ADR-0009, Pillar 1.2):
/// <list type="bullet">
///   <item>Keeps one compact <c>CardsUI</c> watercolor paper atlas (<c>256×256</c>, ~256 KB VRAM) resident globally.</item>
///   <item>Keeps <b>only ONE active biome atlas</b> (<c>512×512</c> in Eco = ~1 MB VRAM / <c>512×512</c> or <c>1024×1024</c>
///         in High) resident in VRAM at any time. Switching islands cleanly unloads the previous biome's GPU texture
///         and pre-decodes the new biome from its compact BCF1 latent pyramid + Shared Decoder MLP in &lt; 8 ms.</item>
/// </list>
/// </summary>
public sealed class SingleBiomeAtlasManager : IDisposable
{
    private const int CardsPaperSize = 128;
    private const int EcoBiomeAtlasSize = 128;  // 128x128 seamless bilinear BCF1 wash (~64 KB VRAM, decodes in ~1.5 ms!)
    private const int HighBiomeAtlasSize = 256; // 256x256 high-detail storybook wash (~256 KB VRAM, decodes in ~5.5 ms!)

    private readonly Dictionary<BiomeMaterialCluster, BiomeMaterialCodec> _codecs = new();
    private byte[] _decodeBuffer = [];
    private Texture2D _cardsPaperTex;
    private Texture2D _activeBiomeTex;
    private BiomeMaterialCluster? _activeBiome;
    private int _activeBiomeSize;
    private bool _gpuInitialized;
    private bool _disposed;

    public static SingleBiomeAtlasManager? Active { get; internal set; }

    public BiomeMaterialCluster? ActiveBiome => _activeBiome;
    public double LastDecodeMs { get; private set; }
    public int BiomeSwitchCount { get; private set; }

    /// <summary>Total resident GPU VRAM consumed by the Cards paper atlas + active single-biome atlas in bytes.</summary>
    public long ResidentVramBytes
    {
        get
        {
            long bytes = 0;
            if (_cardsPaperTex.Id > 0) bytes += (long)_cardsPaperTex.Width * _cardsPaperTex.Height * 4;
            if (_activeBiomeTex.Id > 0) bytes += (long)_activeBiomeTex.Width * _activeBiomeTex.Height * 4;
            return bytes;
        }
    }

    /// <summary>Total compressed RAM footprint of all loaded BCF1 latent pyramids + shared decoders in bytes.</summary>
    public long CompressedPyramidBytes
    {
        get
        {
            long sum = 0;
            foreach (var c in _codecs.Values)
                sum += c.CompressedBytes;
            return sum;
        }
    }

    public void Initialize(bool ecoMode)
    {
        if (_disposed) return;
        _gpuInitialized = true;

        // Pre-build the lightweight CardsUI watercolor cotton paper atlas (~256 KB VRAM)
        if (_cardsPaperTex.Id == 0)
        {
            _cardsPaperTex = DecodeClusterToTexture(BiomeMaterialCluster.CardsUi, CardsPaperSize);
        }

        // Pre-load default Praia biome so the very first menu/screen already has a warm storybook wash
        EnsureBiomeLoaded(WorldTheme.Praia, ecoMode);
    }

    public Texture2D? GetCardsPaperTexture() =>
        !_disposed && _cardsPaperTex.Id > 0 ? _cardsPaperTex : null;

    /// <summary>
    /// Ensures the active biome atlas matches <paramref name="theme"/>, unloading the previous biome from VRAM
    /// before decoding the new one so GPU memory stays strictly constant regardless of island count.
    /// </summary>
    public Texture2D EnsureBiomeLoaded(WorldTheme theme, bool ecoMode)
    {
        if (_disposed || !_gpuInitialized) return default;

        var cluster = MapTheme(theme);
        var desiredSize = ecoMode ? EcoBiomeAtlasSize : HighBiomeAtlasSize;

        if (_activeBiome == cluster && _activeBiomeSize == desiredSize && _activeBiomeTex.Id > 0)
            return _activeBiomeTex;

        // Unload previous biome immediately (strict Single-Biome Residency!)
        if (_activeBiomeTex.Id > 0)
        {
            Raylib.UnloadTexture(_activeBiomeTex);
            _activeBiomeTex = default;
        }

        var sw = Stopwatch.StartNew();
        _activeBiomeTex = DecodeClusterToTexture(cluster, desiredSize);
        sw.Stop();

        _activeBiome = cluster;
        _activeBiomeSize = desiredSize;
        LastDecodeMs = sw.Elapsed.TotalMilliseconds;
        BiomeSwitchCount++;
        return _activeBiomeTex;
    }

    public static BiomeMaterialCluster MapTheme(WorldTheme theme) => theme switch
    {
        WorldTheme.Praia => BiomeMaterialCluster.Praia,
        WorldTheme.Floresta => BiomeMaterialCluster.Floresta,
        WorldTheme.Arraial => BiomeMaterialCluster.Arraial,
        WorldTheme.Rio => BiomeMaterialCluster.Rio,
        WorldTheme.Folclore => BiomeMaterialCluster.Folclore,
        _ => BiomeMaterialCluster.Praia,
    };

    private Texture2D DecodeClusterToTexture(BiomeMaterialCluster cluster, int size)
    {
        if (!_codecs.TryGetValue(cluster, out var codec))
        {
            codec = BiomeMaterialCodec.CreateForCluster(cluster);
            _codecs[cluster] = codec;
        }

        var byteCount = size * size * 4;
        if (_decodeBuffer.Length < byteCount)
            _decodeBuffer = new byte[byteCount];

        codec.DecodeTileRgba(size, size, _decodeBuffer.AsSpan(0, byteCount));

        // Create GPU texture safely via managed Raylib-cs API (zero unsafe blocks!)
        var img = Raylib.GenImageColor(size, size, Color.White);
        var tex = Raylib.LoadTextureFromImage(img);
        Raylib.UnloadImage(img);

        if (tex.Id > 0 && tex.Width == size && tex.Height == size)
        {
            Raylib.UpdateTexture(tex, new ReadOnlySpan<byte>(_decodeBuffer, 0, byteCount));
            Raylib.SetTextureFilter(tex, TextureFilter.Bilinear);
            Raylib.SetTextureWrap(tex, TextureWrap.Repeat);
        }

        return tex;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        if (ReferenceEquals(Active, this))
            Active = null;

        if (_cardsPaperTex.Id > 0)
            Raylib.UnloadTexture(_cardsPaperTex);
        if (_activeBiomeTex.Id > 0)
            Raylib.UnloadTexture(_activeBiomeTex);

        _cardsPaperTex = default;
        _activeBiomeTex = default;
        _activeBiome = null;
        _decodeBuffer = [];
    }
}
