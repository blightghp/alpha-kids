using System.Numerics;
using AlphaKids.Game.Core;
using Raylib_cs;

namespace AlphaKids.Game.Rendering;

/// <summary>
/// Stage P-03 <b>3D-Only AMD FSR 1.0 (EASU + RCAS)</b> spatial upscaler in GLSL 330 (ADR-0015, Doc 02 §2.1):
/// <list type="bullet">
///   <item>Active exclusively on <c>Low</c> (<c>0.67× = 854×480</c>) and <c>Medium</c> (<c>0.75× = 960×540</c>)
///         to cut 3D fragment fill-rate by up to 44% on 8 GB / Intel UHD integrated GPUs.</item>
///   <item><b>Strictly 3D-Only:</b> Zone A dyslexia-friendly Lexend typography, reading cards, and subtitles draw
///         AFTER upscaling at native <c>1280×720</c> (<c>1.0×</c>, 0% blur).</item>
///   <item>On <c>High</c> / <c>Ultra</c>, targets are unloaded (<c>0 B VRAM</c>) so <see cref="Taa3DPass"/> owns the 3D pass.</item>
/// </list>
/// </summary>
public sealed class Fsr1Upscaler3DPass : IDisposable
{
    public const int OutputWidth = VirtualScreen.Width;
    public const int OutputHeight = VirtualScreen.Height;

    // Pass 1: Edge-Adaptive Spatial Upsampling (12-tap directional Lanczos-2 reconstruction with anti-ringing clamp)
    private const string EasuFragmentSource = """
        #version 330

        in vec2 fragTexCoord;
        in vec4 fragColor;

        uniform sampler2D texture0;
        uniform vec2 uInputSize;
        uniform vec2 uInvInputSize;

        out vec4 finalColor;

        float luma(vec3 c) { return dot(c, vec3(0.299, 0.587, 0.114)); }

        // Fast rational approximation of Lanczos-2 lobe (AMD FSR 1.0 EASU curve)
        float lanczos2(float d2, float lob)
        {
            float x = min(d2, 4.0);
            float wB = 0.4 * x - 1.0;
            float wA = lob * x - 1.0;
            wB *= wB;
            wA *= wA;
            wB = 1.5625 * wB - 0.5625;
            return wB * wA;
        }

        void main()
        {
            vec2 pp = fragTexCoord * uInputSize - 0.5;
            vec2 fp = floor(pp);
            vec2 f = pp - fp;
            vec2 baseUv = (fp + 0.5) * uInvInputSize;

            // 12-tap cross-plus footprint (b,c / e,f,g,h / i,j,k,l / n,o)
            vec3 b = texture(texture0, baseUv + vec2( 0.0, -1.0) * uInvInputSize).rgb;
            vec3 c = texture(texture0, baseUv + vec2( 1.0, -1.0) * uInvInputSize).rgb;
            vec3 e = texture(texture0, baseUv + vec2(-1.0,  0.0) * uInvInputSize).rgb;
            vec3 cf = texture(texture0, baseUv).rgb;
            vec3 g = texture(texture0, baseUv + vec2( 1.0,  0.0) * uInvInputSize).rgb;
            vec3 h = texture(texture0, baseUv + vec2( 2.0,  0.0) * uInvInputSize).rgb;
            vec3 ci = texture(texture0, baseUv + vec2(-1.0,  1.0) * uInvInputSize).rgb;
            vec3 j = texture(texture0, baseUv + vec2( 0.0,  1.0) * uInvInputSize).rgb;
            vec3 k = texture(texture0, baseUv + vec2( 1.0,  1.0) * uInvInputSize).rgb;
            vec3 l = texture(texture0, baseUv + vec2( 2.0,  1.0) * uInvInputSize).rgb;
            vec3 n = texture(texture0, baseUv + vec2( 0.0,  2.0) * uInvInputSize).rgb;
            vec3 o = texture(texture0, baseUv + vec2( 1.0,  2.0) * uInvInputSize).rgb;

            // Local gradient direction & edge anisotropy from central 2x2 quad
            float lf = luma(cf), lg = luma(g), lj = luma(j), lk = luma(k);
            float gx = (lg - lf) + (lk - lj);
            float gy = (lj - lf) + (lk - lg);
            float gLen = length(vec2(gx, gy));
            vec2 dir = gLen > 0.002 ? vec2(gx, gy) / gLen : vec2(1.0, 0.0);
            float edgeStr = clamp(gLen * 2.2, 0.0, 1.0);

            // Anisotropic stretch along edge tangent (perpendicular to gradient)
            vec2 tangent = vec2(-dir.y, dir.x);
            float stretch = mix(1.0, 1.45, edgeStr);
            float lob = mix(0.25, 0.42, edgeStr);

            vec3 accum = vec3(0.0);
            float wSum = 0.0;

            vec2 offs[12] = vec2[12](
                vec2(0.0,-1.0), vec2(1.0,-1.0),
                vec2(-1.0,0.0), vec2(0.0,0.0), vec2(1.0,0.0), vec2(2.0,0.0),
                vec2(-1.0,1.0), vec2(0.0,1.0), vec2(1.0,1.0), vec2(2.0,1.0),
                vec2(0.0, 2.0), vec2(1.0, 2.0));
            vec3 cols[12] = vec3[12](b, c, e, cf, g, h, ci, j, k, l, n, o);

            for (int idx = 0; idx < 12; idx++)
            {
                vec2 d = offs[idx] - f;
                float dn = dot(d, dir) * stretch;
                float dt = dot(d, tangent);
                float w = lanczos2(dn * dn + dt * dt, lob);
                accum += cols[idx] * w;
                wSum += w;
            }

            vec3 res = wSum > 1e-4 ? accum / wSum : cf;

            // Anti-ringing clamp strictly inside central 2x2 neighborhood min/max
            vec3 min4 = min(min(cf, g), min(j, k));
            vec3 max4 = max(max(cf, g), max(j, k));
            res = clamp(res, min4, max4);

            finalColor = vec4(clamp(res, 0.0, 1.0), 1.0);
        }
        """;

    // Pass 2: Robust Contrast-Adaptive Sharpening (RCAS — crisp toon outlines without bright halos)
    private const string RcasFragmentSource = """
        #version 330

        in vec2 fragTexCoord;
        in vec4 fragColor;

        uniform sampler2D texture0;
        uniform vec2 uInvOutputSize;
        uniform float uSharpness;

        out vec4 finalColor;

        float luma(vec3 c) { return dot(c, vec3(0.299, 0.587, 0.114)); }

        void main()
        {
            vec3 c = texture(texture0, fragTexCoord).rgb;
            vec3 n = texture(texture0, fragTexCoord + vec2( 0.0,  uInvOutputSize.y)).rgb;
            vec3 s = texture(texture0, fragTexCoord + vec2( 0.0, -uInvOutputSize.y)).rgb;
            vec3 e = texture(texture0, fragTexCoord + vec2( uInvOutputSize.x, 0.0)).rgb;
            vec3 w = texture(texture0, fragTexCoord + vec2(-uInvOutputSize.x, 0.0)).rgb;

            float lc = luma(c);
            float mnL = min(min(luma(n), luma(s)), min(luma(e), luma(w)));
            float mxL = max(max(luma(n), luma(s)), max(luma(e), luma(w)));

            // Limit sharpening weight where contrast is already extreme (prevents halo ringing on ink outlines!)
            float hitMin = min(mnL, lc) / max(4.0 * mxL, 0.001);
            float hitMax = (1.0 - max(mxL, lc)) / max(4.0 * mnL - 4.0, -0.001);
            float lobe = max(-hitMin, hitMax);
            float sharp = clamp(lobe, -0.18, 0.0) * clamp(uSharpness, 0.0, 1.0);

            vec3 outCol = (c + (n + s + e + w) * sharp) / (1.0 + 4.0 * sharp);
            finalColor = vec4(clamp(outCol, 0.0, 1.0), 1.0);
        }
        """;

    private Shader _easuShader;
    private int _easuInputSizeLoc = -1;
    private int _easuInvInputSizeLoc = -1;

    private Shader _rcasShader;
    private int _rcasInvOutputSizeLoc = -1;
    private int _rcasSharpnessLoc = -1;

    private RenderTexture2D _lowRes3D;
    private RenderTexture2D _upscaled3D;
    private int _inputWidth;
    private int _inputHeight;
    private bool _isEnabled;
    private bool _enableRcas = true;
    private bool _disposed;

    public static Fsr1Upscaler3DPass? Active { get; internal set; }

    public bool IsActive =>
        !_disposed
        && _isEnabled
        && Raylib.IsShaderValid(_easuShader)
        && _lowRes3D.Id > 0
        && (!_enableRcas || (_upscaled3D.Id > 0 && Raylib.IsShaderValid(_rcasShader)));

    public int InputWidth => _inputWidth;
    public int InputHeight => _inputHeight;
    public bool RcasEnabled => _enableRcas;

    public long ResidentVramBytes
    {
        get
        {
            long bytes = 0;
            if (_lowRes3D.Id > 0) bytes += (long)_inputWidth * _inputHeight * 4L;
            if (_upscaled3D.Id > 0) bytes += (long)OutputWidth * OutputHeight * 4L;
            return bytes;
        }
    }

    public void Initialize()
    {
        if (_disposed) return;

        try
        {
            _easuShader = Raylib.LoadShaderFromMemory(null, EasuFragmentSource);
            if (Raylib.IsShaderValid(_easuShader))
            {
                _easuInputSizeLoc = Raylib.GetShaderLocation(_easuShader, "uInputSize");
                _easuInvInputSizeLoc = Raylib.GetShaderLocation(_easuShader, "uInvInputSize");
            }
        }
        catch
        {
            _easuShader = default;
        }

        try
        {
            _rcasShader = Raylib.LoadShaderFromMemory(null, RcasFragmentSource);
            if (Raylib.IsShaderValid(_rcasShader))
            {
                _rcasInvOutputSizeLoc = Raylib.GetShaderLocation(_rcasShader, "uInvOutputSize");
                _rcasSharpnessLoc = Raylib.GetShaderLocation(_rcasShader, "uSharpness");
            }
        }
        catch
        {
            _rcasShader = default;
        }
    }

    /// <summary>
    /// Allocates or releases FSR 1.0 offscreen targets according to the active tier
    /// (<c>Low = 0.67× EASU</c>, <c>Medium = 0.75× EASU+RCAS</c>, <c>High/Ultra = 0 B VRAM</c>).
    /// </summary>
    public void Configure(bool enabled, float renderScale3D, bool enableRcas)
    {
        if (_disposed) return;
        _isEnabled = enabled;
        _enableRcas = enableRcas;

        if (!enabled || !Raylib.IsShaderValid(_easuShader))
        {
            ReleaseTargets();
            return;
        }

        var safeScale = Math.Clamp(float.IsFinite(renderScale3D) ? renderScale3D : 0.75f, 0.55f, 0.90f);
        var w = Math.Clamp((int)MathF.Round(OutputWidth * safeScale), 640, 1152);
        var h = Math.Clamp((int)MathF.Round(OutputHeight * safeScale), 360, 648);
        var needUpscaledRt = enableRcas && Raylib.IsShaderValid(_rcasShader);

        if (_lowRes3D.Id > 0 && _inputWidth == w && _inputHeight == h && ((_upscaled3D.Id > 0) == needUpscaledRt))
            return;

        ReleaseTargets();
        _lowRes3D = CreateTarget(w, h);
        if (needUpscaledRt)
            _upscaled3D = CreateTarget(OutputWidth, OutputHeight);

        if (_lowRes3D.Id > 0 && (!needUpscaledRt || _upscaled3D.Id > 0))
        {
            _inputWidth = w;
            _inputHeight = h;
        }
        else
        {
            ReleaseTargets();
        }
    }

    /// <summary>
    /// Executes ONLY the 3D scene pass at reduced internal resolution (<c>_inputWidth × _inputHeight</c>),
    /// reconstructs to <c>1280×720</c> via EASU (+ optional RCAS), and restores the host 2D target so Lexend UI draws at <c>1.0×</c>.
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

            // 1. Render optional opaque 2D sky + 3D pass at reduced internal resolution (0.67x or 0.75x)
            Raylib.BeginTextureMode(_lowRes3D);
            inOffscreen = true;
            Raylib.ClearBackground(drawSkyBackdrop2D is not null ? Theme.Background : new Color(0, 0, 0, 0));

            if (drawSkyBackdrop2D is not null)
            {
                var scale2D = new Camera2D
                {
                    Zoom = _inputWidth / (float)VirtualScreen.Width,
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
            draw3D();
            Raylib.EndMode3D();
            inMode3D = false;
            Raylib.EndTextureMode();
            inOffscreen = false;

            // 2. If RCAS is enabled (Medium tier), run EASU into _upscaled3D first
            var inputSize = new Vector2(_inputWidth, _inputHeight);
            var invInputSize = new Vector2(1f / _inputWidth, 1f / _inputHeight);
            Raylib.SetShaderValue(_easuShader, _easuInputSizeLoc, inputSize, ShaderUniformDataType.Vec2);
            Raylib.SetShaderValue(_easuShader, _easuInvInputSizeLoc, invInputSize, ShaderUniformDataType.Vec2);

            if (_enableRcas && _upscaled3D.Id > 0)
            {
                Raylib.BeginTextureMode(_upscaled3D);
                inOffscreen = true;
                Raylib.ClearBackground(Theme.Background);
                var lowSrc = new Rectangle(0f, 0f, _lowRes3D.Texture.Width, -_lowRes3D.Texture.Height);
                var upDst = new Rectangle(0f, 0f, OutputWidth, OutputHeight);
                Raylib.BeginShaderMode(_easuShader);
                Raylib.DrawTexturePro(_lowRes3D.Texture, lowSrc, upDst, Vector2.Zero, 0f, Color.White);
                Raylib.EndShaderMode();
                Raylib.EndTextureMode();
                inOffscreen = false;
            }
        }
        finally
        {
            if (inMode3D) Raylib.EndMode3D();
            if (inMode2D) Raylib.EndMode2D();
            if (inOffscreen) Raylib.EndTextureMode();

            Raylib.BeginTextureMode(hostTarget.Value);
            Raylib.BeginMode2D(VirtualScreen.Camera2D);
            if (savedScissor is { } sc)
                Raylib.BeginScissorMode((int)sc.X, (int)sc.Y, (int)sc.Width, (int)sc.Height);
        }

        // 3. Composite onto active 2D host target (RCAS if enabled, otherwise EASU direct)
        if (_enableRcas && _upscaled3D.Id > 0 && Raylib.IsShaderValid(_rcasShader))
        {
            var invOut = new Vector2(1f / OutputWidth, 1f / OutputHeight);
            Raylib.SetShaderValue(_rcasShader, _rcasInvOutputSizeLoc, invOut, ShaderUniformDataType.Vec2);
            Raylib.SetShaderValue(_rcasShader, _rcasSharpnessLoc, 0.72f, ShaderUniformDataType.Float);

            var upSrc = new Rectangle(0f, 0f, _upscaled3D.Texture.Width, -_upscaled3D.Texture.Height);
            Raylib.BeginShaderMode(_rcasShader);
            Raylib.DrawTexturePro(_upscaled3D.Texture, upSrc, VirtualScreen.Bounds, Vector2.Zero, 0f, Color.White);
            Raylib.EndShaderMode();
        }
        else
        {
            var lowSrc = new Rectangle(0f, 0f, _lowRes3D.Texture.Width, -_lowRes3D.Texture.Height);
            Raylib.BeginShaderMode(_easuShader);
            Raylib.DrawTexturePro(_lowRes3D.Texture, lowSrc, VirtualScreen.Bounds, Vector2.Zero, 0f, Color.White);
            Raylib.EndShaderMode();
        }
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
        if (_lowRes3D.Id > 0) Raylib.UnloadRenderTexture(_lowRes3D);
        if (_upscaled3D.Id > 0) Raylib.UnloadRenderTexture(_upscaled3D);
        _lowRes3D = default;
        _upscaled3D = default;
        _inputWidth = 0;
        _inputHeight = 0;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (ReferenceEquals(Active, this))
            Active = null;

        ReleaseTargets();
        if (Raylib.IsShaderValid(_easuShader)) Raylib.UnloadShader(_easuShader);
        if (Raylib.IsShaderValid(_rcasShader)) Raylib.UnloadShader(_rcasShader);
        _easuShader = default;
        _rcasShader = default;
    }
}
