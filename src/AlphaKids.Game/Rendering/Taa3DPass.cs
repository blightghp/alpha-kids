using System.Numerics;
using AlphaKids.Domain.Simulation;
using AlphaKids.Game.Core;
using Raylib_cs;

namespace AlphaKids.Game.Rendering;

/// <summary>
/// Stage 4 <b>3D-Only</b> Variance-Clipped Temporal Anti-Aliasing + 5-Tap Contrast Adaptive Sharpening (CAS)
/// pass (ADR-0010, ADR-0011, Pillar 2.3):
/// <list type="bullet">
///   <item>Strictly wraps ONLY the 3D scene pass (<c>BrazilianMap3D</c> / <c>TreasureChest3D</c>) so 2D Lexend
///         dyslexia-friendly typography, island badges, and UI cards remain <b>100 % outside TAA</b> (0 % blur!).</item>
///   <item>Applies deterministic <b>Halton(2, 3)</b> sub-pixel projection jitter inside <c>BeginMode3D</c>, resolves
///         against history in YCoCg space with 3×3 neighborhood variance clipping (<c>γ = 1.15</c>) and 5-tap CAS.</item>
///   <item>Strictly bypassed and GPU buffers unloaded (<b>0 B VRAM</b>) on <c>Low</c> and <c>Medium</c> (8 GB / Intel UHD)
///         or whenever the Performance-First Dynamic Governor shifts to Level 3+. Capped at <c>1280×720</c> (~11.0 MB max VRAM — SEC-27).</item>
/// </list>
/// </summary>
public sealed class Taa3DPass : IDisposable
{
    public const int MaxTargetWidth = 1280;
    public const int MaxTargetHeight = 720;

    private const string TaaResolveFragmentSource = """
        #version 330

        in vec2 fragTexCoord;
        in vec4 fragColor;

        uniform sampler2D texture0; // current jittered 3D render
        uniform sampler2D uHistory; // previous resolved 3D render
        uniform vec2 uTexelSize;
        uniform float uHistoryWeight;
        uniform float uSharpen;

        out vec4 finalColor;

        vec3 rgbToYCoCg(vec3 c)
        {
            float y  =  0.25 * c.r + 0.50 * c.g + 0.25 * c.b;
            float co =  0.50 * c.r              - 0.50 * c.b;
            float cg = -0.25 * c.r + 0.50 * c.g - 0.25 * c.b;
            return vec3(y, co, cg);
        }

        vec3 yCoCgToRgb(vec3 ycc)
        {
            float r = ycc.x + ycc.y - ycc.z;
            float g = ycc.x         + ycc.z;
            float b = ycc.x - ycc.y - ycc.z;
            return clamp(vec3(r, g, b), 0.0, 1.0);
        }

        void main()
        {
            vec2 uv = fragTexCoord;
            vec4 curr = texture(texture0, uv);
            vec4 hist = texture(uHistory, uv);

            // 3x3 neighborhood moments in YCoCg space for anti-ghosting variance clipping (Salvi 2016)
            vec3 m1 = vec3(0.0);
            vec3 m2 = vec3(0.0);
            vec3 nMin = vec3(1e9);
            vec3 nMax = vec3(-1e9);

            vec3 cN = texture(texture0, uv + vec2(0.0, uTexelSize.y)).rgb;
            vec3 cS = texture(texture0, uv - vec2(0.0, uTexelSize.y)).rgb;
            vec3 cE = texture(texture0, uv + vec2(uTexelSize.x, 0.0)).rgb;
            vec3 cW = texture(texture0, uv - vec2(uTexelSize.x, 0.0)).rgb;

            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    vec3 s = rgbToYCoCg(texture(texture0, uv + vec2(float(dx), float(dy)) * uTexelSize).rgb);
                    m1 += s;
                    m2 += s * s;
                    nMin = min(nMin, s);
                    nMax = max(nMax, s);
                }
            }

            vec3 mean = m1 * (1.0 / 9.0);
            vec3 sigma = sqrt(max(m2 * (1.0 / 9.0) - mean * mean, vec3(0.0)));
            const float gamma = 1.15;
            vec3 clipMin = max(nMin, mean - gamma * sigma);
            vec3 clipMax = min(nMax, mean + gamma * sigma);

            vec3 histClamped = yCoCgToRgb(clamp(rgbToYCoCg(hist.rgb), clipMin, clipMax));

            // Suppress history where alpha silhouette changes sharply (crisp edges over 2D sky!)
            float alphaDiff = abs(curr.a - hist.a);
            float w = uHistoryWeight * (1.0 - smoothstep(0.08, 0.35, alphaDiff));
            vec3 resolved = mix(curr.rgb, histClamped, w);
            float resolvedAlpha = mix(curr.a, hist.a, w * 0.5);

            // 5-tap Contrast Adaptive Sharpening (CAS) recovering crisp storybook 3D silhouettes
            if (uSharpen > 0.005 && resolvedAlpha > 0.05)
            {
                vec3 avgCross = (cN + cS + cE + cW) * 0.25;
                vec3 sharp = resolved + (resolved - avgCross) * uSharpen;
                resolved = clamp(sharp, 0.0, 1.0);
            }

            finalColor = vec4(resolved, resolvedAlpha);
        }
        """;

    private Shader _resolveShader;
    private int _historyLoc = -1;
    private int _texelSizeLoc = -1;
    private int _historyWeightLoc = -1;
    private int _sharpenLoc = -1;

    private RenderTexture2D _current3D;
    private RenderTexture2D _history3D;
    private RenderTexture2D _resolve3D;
    private int _width;
    private int _height;
    private int _frameIndex;
    private bool _hasValidHistory;
    private bool _isEnabled;
    private bool _disposed;

    public static Taa3DPass? Active { get; internal set; }

    public bool IsActive => !_disposed && _isEnabled && Raylib.IsShaderValid(_resolveShader) && _current3D.Id > 0 && _history3D.Id > 0 && _resolve3D.Id > 0;
    public long ResidentVramBytes => _current3D.Id > 0 ? (long)_width * _height * 4L * 3L : 0L;
    public int ActiveWidth => _width;
    public int ActiveHeight => _height;

    public void Initialize()
    {
        if (_disposed) return;

        try
        {
            _resolveShader = Raylib.LoadShaderFromMemory(null, TaaResolveFragmentSource);
            if (Raylib.IsShaderValid(_resolveShader))
            {
                _historyLoc = Raylib.GetShaderLocation(_resolveShader, "uHistory");
                _texelSizeLoc = Raylib.GetShaderLocation(_resolveShader, "uTexelSize");
                _historyWeightLoc = Raylib.GetShaderLocation(_resolveShader, "uHistoryWeight");
                _sharpenLoc = Raylib.GetShaderLocation(_resolveShader, "uSharpen");
            }
        }
        catch
        {
            _resolveShader = default;
        }
    }

    /// <summary>
    /// Allocates or releases the 3 offscreen 3D TAA targets according to <see cref="Domain.Progress.GraphicsFeatureSet.Enable3DTaa"/>
    /// (0 B VRAM when disabled on Low/Medium or governor L3+).
    /// </summary>
    public void Configure(bool enabled, float dynamicScale = 1.0f)
    {
        if (_disposed) return;
        _isEnabled = enabled;

        if (!enabled || !Raylib.IsShaderValid(_resolveShader))
        {
            ReleaseTargets();
            return;
        }

        var safeScale = Math.Clamp(float.IsFinite(dynamicScale) ? dynamicScale : 1.0f, 0.75f, 1.0f);
        var w = Math.Clamp((int)MathF.Round(MaxTargetWidth * safeScale), 640, MaxTargetWidth);
        var h = Math.Clamp((int)MathF.Round(MaxTargetHeight * safeScale), 360, MaxTargetHeight);

        if (_current3D.Id > 0 && _width == w && _height == h)
            return;

        ReleaseTargets();

        _current3D = CreateTarget(w, h);
        _history3D = CreateTarget(w, h);
        _resolve3D = CreateTarget(w, h);

        if (_current3D.Id > 0 && _history3D.Id > 0 && _resolve3D.Id > 0)
        {
            _width = w;
            _height = h;
            _hasValidHistory = false;
            _frameIndex = 0;
        }
        else
        {
            ReleaseTargets();
        }
    }

    /// <summary>Invalidates temporal history (called on scene transition or large camera cut so zero ghosting occurs).</summary>
    public void ResetHistory()
    {
        _hasValidHistory = false;
        _frameIndex = 0;
    }

    /// <summary>
    /// Renders a 3D scene pass cleanly: if 3D-only TAA is active (<c>High</c>/<c>Ultra</c>), renders the optional
    /// opaque sky backdrop + jittered 3D geometry (Halton(2, 3)) into an offscreen FBO, applies YCoCg 3×3 variance-clipped
    /// temporal resolve + 5-tap CAS, and composites onto the active 2D host target BEFORE 2D Lexend HUD is drawn
    /// (0 % blur on text, zero premultiplied alpha halos!). Otherwise runs directly via <see cref="VirtualScreen.Draw3D"/>.
    /// </summary>
    public void Execute3DPass(Camera3D camera, Action draw3D, Action? drawSkyBackdrop2D = null)
    {
        ArgumentNullException.ThrowIfNull(draw3D);

        var hostTarget = VirtualScreen.ActiveHostTarget;
        if (!IsActive || hostTarget is null)
        {
            drawSkyBackdrop2D?.Invoke();
            VirtualScreen.Draw3D(camera, draw3D);
            return;
        }

        var savedScissor = VirtualScreen.ActiveScissorRect;
        var inOffscreen = false;
        var inMode2D = false;
        var inMode3D = false;

        try
        {
            if (savedScissor.HasValue)
                Raylib.EndScissorMode();
            Raylib.EndMode2D();
            Raylib.EndTextureMode();

            // 1. Render optional opaque 2D sky + jittered 3D pass into _current3D (opaque RGB -> zero alpha halos!)
            Raylib.BeginTextureMode(_current3D);
            inOffscreen = true;
            Raylib.ClearBackground(drawSkyBackdrop2D is not null ? Theme.Background : new Color(0, 0, 0, 0));

            if (drawSkyBackdrop2D is not null)
            {
                var scale2D = new Camera2D
                {
                    Zoom = _width / (float)VirtualScreen.Width,
                    Offset = Vector2.Zero,
                    Target = Vector2.Zero,
                    Rotation = 0f,
                };
                Raylib.BeginMode2D(scale2D);
                inMode2D = true;
                drawSkyBackdrop2D();
                Raylib.EndMode2D();
                inMode2D = false;
            }

            Raylib.BeginMode3D(camera);
            inMode3D = true;

            // Apply deterministic Halton(2, 3) sub-pixel projection jitter directly in clip space
            var jitter = GerstnerOceanMath.HaltonJitter23(_frameIndex++);
            var jx = (jitter.X * 1.4f) / _width;
            var jy = (jitter.Y * 1.4f) / _height;
            var proj = Rlgl.GetMatrixProjection();
            proj.M13 += jx;
            proj.M23 += jy;
            Rlgl.SetMatrixProjection(proj);

            draw3D();

            Raylib.EndMode3D();
            inMode3D = false;
            Raylib.EndTextureMode();
            inOffscreen = false;

            // 2. Resolve _current3D + _history3D -> _resolve3D using YCoCg 3x3 variance clipping + 5-tap CAS
            Raylib.BeginTextureMode(_resolve3D);
            inOffscreen = true;
            Raylib.ClearBackground(new Color(0, 0, 0, 0));

            var texelSize = new Vector2(1f / _width, 1f / _height);
            var historyWeight = _hasValidHistory ? 0.78f : 0.0f;
            var sharpen = 0.24f;

            Raylib.SetShaderValue(_resolveShader, _texelSizeLoc, texelSize, ShaderUniformDataType.Vec2);
            Raylib.SetShaderValue(_resolveShader, _historyWeightLoc, historyWeight, ShaderUniformDataType.Float);
            Raylib.SetShaderValue(_resolveShader, _sharpenLoc, sharpen, ShaderUniformDataType.Float);

            var src = new Rectangle(0f, 0f, _current3D.Texture.Width, -_current3D.Texture.Height);
            var dst = new Rectangle(0f, 0f, _width, _height);

            Raylib.BeginShaderMode(_resolveShader);
            Raylib.SetShaderValueTexture(_resolveShader, _historyLoc, _history3D.Texture);
            Raylib.DrawTexturePro(_current3D.Texture, src, dst, Vector2.Zero, 0f, Color.White);
            Raylib.EndShaderMode();

            Raylib.EndTextureMode();
            inOffscreen = false;

            // Swap ping-pong buffers so _history3D holds the freshly resolved frame for next tick
            (_history3D, _resolve3D) = (_resolve3D, _history3D);
            _hasValidHistory = true;
        }
        finally
        {
            if (inMode3D)
                Raylib.EndMode3D();
            if (inMode2D)
                Raylib.EndMode2D();
            if (inOffscreen)
                Raylib.EndTextureMode();

            Raylib.BeginTextureMode(hostTarget.Value);
            Raylib.BeginMode2D(VirtualScreen.Camera2D);
            if (savedScissor is { } sc)
                Raylib.BeginScissorMode((int)sc.X, (int)sc.Y, (int)sc.Width, (int)sc.Height);
        }

        // 3. Composite anti-aliased 3D buffer smoothly onto virtual 2D host target (2D Lexend HUD draws AFTER this!)
        var outSrc = new Rectangle(0f, 0f, _history3D.Texture.Width, -_history3D.Texture.Height);
        Raylib.DrawTexturePro(_history3D.Texture, outSrc, VirtualScreen.Bounds, Vector2.Zero, 0f, Color.White);
    }

    private static RenderTexture2D CreateTarget(int w, int h)
    {
        var rt = Raylib.LoadRenderTexture(w, h);
        if (rt.Id > 0)
        {
            Raylib.SetTextureFilter(rt.Texture, TextureFilter.Bilinear);
            Raylib.SetTextureWrap(rt.Texture, TextureWrap.Clamp);
        }

        return rt;
    }

    private void ReleaseTargets()
    {
        if (_current3D.Id > 0) Raylib.UnloadRenderTexture(_current3D);
        if (_history3D.Id > 0) Raylib.UnloadRenderTexture(_history3D);
        if (_resolve3D.Id > 0) Raylib.UnloadRenderTexture(_resolve3D);
        _current3D = default;
        _history3D = default;
        _resolve3D = default;
        _width = 0;
        _height = 0;
        _hasValidHistory = false;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (ReferenceEquals(Active, this))
            Active = null;

        ReleaseTargets();
        if (Raylib.IsShaderValid(_resolveShader))
            Raylib.UnloadShader(_resolveShader);
        _resolveShader = default;
    }
}
