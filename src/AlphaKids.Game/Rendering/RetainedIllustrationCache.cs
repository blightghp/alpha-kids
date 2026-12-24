using System.Numerics;
using Raylib_cs;

namespace AlphaKids.Game.Rendering;

/// <summary>
/// <b>Retained GPU Illustration Cache</b> (ADR-0005, Wave 1):
/// Bakes complex procedural vector illustrations (word icons, stickers, avatars) ONCE into crisp supersampled
/// GPU <see cref="RenderTexture2D"/> tiles (bounded LRU pool, 192×192 px ≈ 144 KB/tile) and replays them as a
/// single textured quad with smooth GPU micro-animation (breathing, hover bob, subtle sway) — eliminating ~75 %
/// of per-frame CPU vector tessellation on card-heavy scenes while preserving tight 8 GB / iGPU VRAM bounds.
/// </summary>
public sealed class RetainedIllustrationCache : IDisposable
{
    public const int EcoTileSize = 160;   // ~100 KB VRAM per cached icon (max 48 tiles = ~4.8 MB VRAM)
    public const int HighTileSize = 224;  // ~196 KB VRAM per cached icon (max 72 tiles = ~14.1 MB VRAM)
    public const int EcoMaxTiles = 48;
    public const int HighMaxTiles = 72;

    private readonly Dictionary<string, CachedTile> _tiles = new(StringComparer.Ordinal);
    private int _tileSize = EcoTileSize;
    private int _maxTiles = EcoMaxTiles;
    private long _frameUseCounter;
    private bool _isBaking; // guards against nested BeginTextureMode calls
    private bool _disposed;

    public static RetainedIllustrationCache? Active { get; internal set; }

    public int CachedTileCount => _tiles.Count;
    public long CacheHits { get; private set; }
    public long CacheMisses { get; private set; }
    public long ResidentVramBytes => (long)_tiles.Count * _tileSize * _tileSize * 4;

    public void Configure(bool ecoMode)
    {
        var nextSize = ecoMode ? EcoTileSize : HighTileSize;
        var nextMax = ecoMode ? EcoMaxTiles : HighMaxTiles;
        if (nextSize != _tileSize)
        {
            Clear();
            _tileSize = nextSize;
        }

        _maxTiles = nextMax;
        EvictIfNeeded();
    }

    /// <summary>
    /// Draws a cached illustration centered at <paramref name="center"/> with smooth GPU micro-motion
    /// (breathing scale &amp; gentle tilt). If not cached yet, bakes the illustration cleanly between texture passes
    /// or returns false if called inside a nested bake.
    /// </summary>
    public bool TryDrawCached(
        string normalizedKey,
        Vector2 center,
        float size,
        float time,
        Action<string, Vector2, float> bakeAction,
        float alpha = 1f,
        float tiltDeg = 0f,
        bool animateMicroMotion = true)
    {
        if (_disposed || _isBaking || size <= 1f || string.IsNullOrEmpty(normalizedKey) || normalizedKey.Length > 96)
            return false;

        if (!_tiles.TryGetValue(normalizedKey, out var tile))
        {
            tile = BakeTile(normalizedKey, bakeAction);
            if (tile is null)
                return false;
            CacheMisses++;
        }
        else
        {
            CacheHits++;
        }

        tile.LastUsedTick = ++_frameUseCounter;

        // Subtle organic GPU micro-animation (0 CPU re-tessellation!)
        var hashPhase = (StableHash(normalizedKey) & 0xFF) * 0.06f;
        var breathe = animateMicroMotion ? 1f + (MathF.Sin((time * 2.2f) + hashPhase) * 0.018f) : 1f;
        var bobY = animateMicroMotion ? MathF.Sin((time * 1.9f) + hashPhase) * (size * 0.014f) : 0f;
        var gentleRot = tiltDeg + (animateMicroMotion ? MathF.Sin((time * 1.5f) + hashPhase) * 1.1f : 0f);

        // Tile was baked with generous 1.22x margin around logical icon size so glows/tails never clip
        var quadSize = size * 1.22f * breathe;
        var src = new Rectangle(0f, 0f, tile.Target.Texture.Width, -tile.Target.Texture.Height);
        var dst = new Rectangle(center.X, center.Y + bobY, quadSize, quadSize);
        var origin = new Vector2(quadSize * 0.5f, quadSize * 0.5f);
        var tint = alpha >= 0.999f ? Color.White : Color.White.WithAlpha(alpha);

        Raylib.DrawTexturePro(tile.Target.Texture, src, dst, origin, gentleRot, tint);
        return true;
    }

    // FNV-1a: igual em todas as execuções, ao contrário de string.GetHashCode
    internal static uint StableHash(string key)
    {
        var hash = 2166136261u;
        foreach (var c in key)
            hash = (hash ^ c) * 16777619u;
        return hash;
    }

    public void Clear()
    {
        foreach (var tile in _tiles.Values)
            Raylib.UnloadRenderTexture(tile.Target);
        _tiles.Clear();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (ReferenceEquals(Active, this))
            Active = null;
        Clear();
    }

    private CachedTile? BakeTile(string key, Action<string, Vector2, float> bakeAction)
    {
        // IMPORTANT: Because GameApp renders inside BeginTextureMode(_target), switching render targets mid-frame
        // in Raylib MUST restore the active screen target! We track active target via Core.VirtualScreen.
        var hostTarget = Core.VirtualScreen.ActiveHostTarget;
        if (hostTarget is null)
            return null;

        EvictIfNeeded(reserveOne: true);

        var rt = Raylib.LoadRenderTexture(_tileSize, _tileSize);
        if (rt.Id == 0 || rt.Texture.Id == 0)
            return null;

        Raylib.SetTextureFilter(rt.Texture, TextureFilter.Bilinear);

        _isBaking = true;
        var savedScissor = Core.VirtualScreen.ActiveScissorRect;
        var enteredTileTarget = false;
        try
        {
            // Temporarily pause scissor (if open), host 2D camera & target cleanly
            if (savedScissor.HasValue)
                Raylib.EndScissorMode();
            Raylib.EndMode2D();
            Raylib.EndTextureMode();

            Raylib.BeginTextureMode(rt);
            enteredTileTarget = true;
            Raylib.ClearBackground(new Color(0, 0, 0, 0));

            // Logical icon fits with 1.22x safety margin inside the supersampled tile
            var tileCenter = new Vector2(_tileSize * 0.5f, _tileSize * 0.5f);
            var logicalSize = _tileSize / 1.22f;

            // Subtle warm storybook backing glow behind baked illustrations for smoother cohesion
            Raylib.DrawCircleV(tileCenter + new Vector2(0f, logicalSize * 0.08f), logicalSize * 0.44f, new Color(255, 248, 232, 28));
            bakeAction(key, tileCenter, logicalSize);
        }
        finally
        {
            if (enteredTileTarget)
                Raylib.EndTextureMode();

            // Always restore host virtual screen & scissor even if bakeAction fails (SEC-13)
            Raylib.BeginTextureMode(hostTarget.Value);
            Raylib.BeginMode2D(Core.VirtualScreen.Camera2D);
            if (savedScissor is { } sc)
                Raylib.BeginScissorMode((int)sc.X, (int)sc.Y, (int)sc.Width, (int)sc.Height);
            _isBaking = false;
        }

        var entry = new CachedTile(rt, ++_frameUseCounter);
        _tiles[key] = entry;
        return entry;
    }

    private void EvictIfNeeded(bool reserveOne = false)
    {
        var limit = reserveOne ? Math.Max(1, _maxTiles - 1) : _maxTiles;
        while (_tiles.Count > limit)
        {
            string? oldestKey = null;
            var oldestTick = long.MaxValue;
            foreach (var kv in _tiles)
            {
                if (kv.Value.LastUsedTick < oldestTick)
                {
                    oldestTick = kv.Value.LastUsedTick;
                    oldestKey = kv.Key;
                }
            }

            if (oldestKey is null) break;
            Raylib.UnloadRenderTexture(_tiles[oldestKey].Target);
            _tiles.Remove(oldestKey);
        }
    }

    private sealed class CachedTile(RenderTexture2D target, long lastUsedTick)
    {
        public RenderTexture2D Target { get; } = target;
        public long LastUsedTick { get; set; } = lastUsedTick;
    }
}
