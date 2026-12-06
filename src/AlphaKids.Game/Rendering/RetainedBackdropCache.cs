using System.Diagnostics;
using System.Numerics;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Core;
using Raylib_cs;

namespace AlphaKids.Game.Rendering;

/// <summary>
/// Strict <b>Single-Biome Residency</b> GPU backdrop cache (ADR-0011 §2.4):
/// pre-renders the rich static artistic diorama layers (atmospheric sky, distant layered hills/canopies,
/// cultural landmarks, shaded dunes/shores) <b>once per biome</b> into a single resident <see cref="RenderTexture2D"/>
/// (~3.68 MB at Medium 1280×720, ~2.07 MB at Low 960×540, ~5.76 MB at High 1600×900, ~8.29 MB at Ultra 1920×1080).
/// <para>
/// Every gameplay frame draws the entire detailed static landscape in <b>1 draw call (~0.1 ms, 0 B GC)</b>,
/// freeing the previous biome immediately upon transition and restoring host render targets/scissor safely in <c>finally</c>.
/// </para>
/// </summary>
public sealed class RetainedBackdropCache : IDisposable
{
    public const int MinWidth = 640;
    public const int MaxWidth = 1920;
    public const int MinHeight = 360;
    public const int MaxHeight = 1080;

    private RenderTexture2D _target;
    private WorldTheme? _cachedTheme;
    private int _cachedWidth;
    private int _cachedHeight;
    private int _cachedLayerKey;
    private bool _isBaking;
    private bool _disposed;

    public static RetainedBackdropCache? Active { get; internal set; }

    public long ResidentVramBytes => _target.Id > 0 ? (long)_cachedWidth * _cachedHeight * 4 : 0;
    public WorldTheme? ActiveTheme => _cachedTheme;
    public float LastBakeMs { get; private set; }
    public int CacheHits { get; private set; }
    public int BakeCount { get; private set; }

    /// <summary>
    /// Ensures the static diorama layers for (<paramref name="theme"/>, <paramref name="width"/>, <paramref name="height"/>,
    /// <paramref name="layerKey"/>) are baked into the single resident GPU texture and draws them in 1 draw call.
    /// Falls back cleanly to direct immediate rendering if offscreen targets are unavailable.
    /// </summary>
    public bool TryDrawCachedOrBake(
        WorldTheme theme,
        int width,
        int height,
        int layerKey,
        Action<WorldTheme> bakeStaticLayers)
    {
        ArgumentNullException.ThrowIfNull(bakeStaticLayers);
        if (_disposed || _isBaking) return false;

        var safeW = Math.Clamp(width, MinWidth, MaxWidth);
        var safeH = Math.Clamp(height, MinHeight, MaxHeight);
        var hostTarget = VirtualScreen.ActiveHostTarget;
        if (hostTarget is null)
            return false;

        var needsRebake = _target.Id == 0
            || _cachedTheme != theme
            || _cachedWidth != safeW
            || _cachedHeight != safeH
            || _cachedLayerKey != layerKey;

        if (needsRebake)
        {
            var sw = Stopwatch.GetTimestamp();
            if (_target.Id > 0 && (_cachedWidth != safeW || _cachedHeight != safeH))
            {
                Raylib.UnloadRenderTexture(_target);
                _target = default;
            }

            if (_target.Id == 0)
            {
                _target = Raylib.LoadRenderTexture(safeW, safeH);
                if (_target.Id == 0)
                    return false;

                Raylib.SetTextureFilter(_target.Texture, TextureFilter.Bilinear);
                Raylib.SetTextureWrap(_target.Texture, TextureWrap.Clamp);
            }

            var savedScissor = VirtualScreen.ActiveScissorRect;
            var enteredTarget = false;
            _isBaking = true;
            try
            {
                if (savedScissor.HasValue)
                    Raylib.EndScissorMode();
                Raylib.EndMode2D();
                Raylib.EndTextureMode();

                Raylib.BeginTextureMode(_target);
                enteredTarget = true;
                Raylib.ClearBackground(Theme.Background);

                var cam = new Camera2D
                {
                    Offset = Vector2.Zero,
                    Target = Vector2.Zero,
                    Rotation = 0f,
                    Zoom = (float)safeW / VirtualScreen.Width,
                };
                Raylib.BeginMode2D(cam);
                bakeStaticLayers(theme);
                Raylib.EndMode2D();
            }
            finally
            {
                _isBaking = false;
                if (enteredTarget)
                    Raylib.EndTextureMode();

                Raylib.BeginTextureMode(hostTarget.Value);
                Raylib.BeginMode2D(VirtualScreen.Camera2D);
                if (savedScissor is { } sc)
                    Raylib.BeginScissorMode((int)sc.X, (int)sc.Y, (int)sc.Width, (int)sc.Height);
            }

            _cachedTheme = theme;
            _cachedWidth = safeW;
            _cachedHeight = safeH;
            _cachedLayerKey = layerKey;
            BakeCount++;
            LastBakeMs = (float)((Stopwatch.GetTimestamp() - sw) * (1000.0 / Stopwatch.Frequency));
        }
        else
        {
            CacheHits++;
        }

        var src = new Rectangle(0f, 0f, _target.Texture.Width, -_target.Texture.Height);
        Raylib.DrawTexturePro(_target.Texture, src, VirtualScreen.Bounds, Vector2.Zero, 0f, Color.White);
        return true;
    }

    public void Invalidate()
    {
        _cachedTheme = null;
        _cachedLayerKey = -1;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (ReferenceEquals(Active, this))
            Active = null;

        if (_target.Id > 0)
            Raylib.UnloadRenderTexture(_target);

        _target = default;
        _cachedTheme = null;
        _cachedWidth = 0;
        _cachedHeight = 0;
    }
}
