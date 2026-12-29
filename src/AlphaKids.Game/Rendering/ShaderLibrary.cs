using System.Numerics;
using Raylib_cs;

namespace AlphaKids.Game.Rendering;

/// <summary>
/// Manages embedded GLSL 330 analytical SDF and storybook watercolor shaders for the Stage 2 Smooth 2D pipeline
/// (ADR-0005, ADR-0010, Pillar 2.1). All shaders run in 1 quad (2 triangles) with zero <c>exp()</c> instructions,
/// screen-space derivative <c>fwidth()</c> anti-aliasing (smoother than MSAA 4× at 720p 1.0×), and automatic safe
/// fallback if the graphics driver rejects compilation.
/// </summary>
public sealed class ShaderLibrary : IDisposable
{
    private const string SdfCardFragmentSource = """
        #version 330

        in vec2 fragTexCoord;
        in vec4 fragColor;

        uniform sampler2D texture0;
        uniform vec2 uRectSize;
        uniform float uPad;
        uniform float uRadius;
        uniform float uBorderWidth;
        uniform vec4 uFillColor;
        uniform vec4 uBorderColor;
        uniform vec4 uShadowColor;
        uniform vec2 uShadowOffset;
        uniform float uShadowBlur;
        uniform vec2 uTilt;
        uniform float uFoilStrength;
        uniform vec4 uFoilColor;
        uniform float uPaperStrength;
        uniform float uGlossStrength;
        uniform float uInnerAccent;

        out vec4 finalColor;

        float sdRoundedBox(vec2 p, vec2 b, float r)
        {
            vec2 q = abs(p) - b + vec2(r);
            return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - r;
        }

        void main()
        {
            vec2 totalSize = uRectSize + vec2(2.0 * uPad);
            vec2 p = (fragTexCoord - 0.5) * totalSize;
            vec2 b = max(uRectSize * 0.5, vec2(1.0));
            float r = clamp(uRadius, 1.0, min(b.x, b.y) - 0.5);

            float d = sdRoundedBox(p, b, r);
            float aa = max(0.75, fwidth(d));
            float fillMask = 1.0 - smoothstep(-0.5 * aa, 0.5 * aa, d);

            // Analytical warm multi-layer drop shadow (zero blur passes, zero exp())
            float ds = sdRoundedBox(p - uShadowOffset, b, r);
            float blur = max(2.0, uShadowBlur);
            float softShadow = 1.0 - smoothstep(-1.5, blur, ds);
            float tightShadow = 1.0 - smoothstep(-0.5, blur * 0.42, ds);
            float shadowMask = clamp((softShadow * 0.62 + tightShadow * 0.38) * uShadowColor.a, 0.0, 1.0);

            // Crisp analytical outer border ring
            float bw = max(0.0, uBorderWidth);
            float innerMask = bw > 0.05 ? (1.0 - smoothstep(-0.5 * aa, 0.5 * aa, d + bw)) : fillMask;
            float borderMask = clamp(fillMask - innerMask, 0.0, 1.0);

            // Pre-decoded BCF1 watercolor cotton paper grain (1 texture fetch)
            vec2 paperUv = fract((p + b) * (1.0 / 256.0));
            vec3 paperTex = texture(texture0, paperUv).rgb;
            float grain = ((paperTex.r + paperTex.g + paperTex.b) * 0.333333) - 0.955;

            vec2 normPos = p / b;
            vec3 fillRgb = uFillColor.rgb + vec3(grain * uPaperStrength);

            // Gentle sunlit top-to-bottom storybook gradient
            float vGrad = clamp(normPos.y * 0.5 + 0.5, 0.0, 1.0);
            fillRgb *= mix(1.022, 0.962, vGrad);

            // Soft glossy inner top rim highlight
            float topRim = smoothstep(-0.99, -0.82, normPos.y) * (1.0 - smoothstep(-0.82, -0.42, normPos.y));
            fillRgb = mix(fillRgb, vec3(1.0, 0.995, 0.975), topRim * 0.16 * uGlossStrength);

            // Subtle inner stitched/bevel storybook frame line (for collectible cards)
            if (uInnerAccent > 0.01)
            {
                float insetD = sdRoundedBox(p, max(b - vec2(7.0), vec2(2.0)), max(2.0, r - 5.0));
                float ringLine = 1.0 - smoothstep(0.0, 1.35 * aa, abs(insetD));
                fillRgb = mix(fillRgb, uBorderColor.rgb, ringLine * 0.24 * uInnerAccent);
            }

            // 3D Tilt Foil Sheen (rational specular falloff, zero exp())
            if (uFoilStrength > 0.005)
            {
                vec3 N = normalize(vec3(uTilt.x * 1.45, uTilt.y * 1.45, 1.0));
                vec3 H = normalize(vec3(-0.32 - normPos.x * 0.52, -0.44 - normPos.y * 0.52, 1.0));
                float ndh = max(dot(N, H), 0.0);
                float ndh2 = ndh * ndh;
                float ndh4 = ndh2 * ndh2;
                float spec = ndh4 * ndh4;

                float bandDist = (normPos.x * 0.78 + normPos.y * 0.56) - (uTilt.x * 1.55 - uTilt.y * 1.05);
                float band = 1.0 / (1.0 + bandDist * bandDist * 14.0);
                float sheen = clamp((spec * 0.38 + band * 0.42) * uFoilStrength, 0.0, 0.44);
                fillRgb = mix(fillRgb, uFoilColor.rgb, sheen);
            }

            // Subtle warm bevel highlight on upper border edge
            vec3 borderRgb = uBorderColor.rgb * mix(1.06, 0.90, vGrad);
            vec3 cardRgb = mix(fillRgb, borderRgb, borderMask);

            float cardAlpha = fillMask * uFillColor.a * fragColor.a;
            float outShadowAlpha = shadowMask * (1.0 - cardAlpha) * uFillColor.a * fragColor.a;
            float outAlpha = cardAlpha + outShadowAlpha;

            if (outAlpha < 0.001) discard;

            vec3 outRgb = (cardRgb * cardAlpha + uShadowColor.rgb * outShadowAlpha) / outAlpha;
            finalColor = vec4(outRgb, outAlpha);
        }
        """;

    private const string SdfOrganicFragmentSource = """
        #version 330

        in vec2 fragTexCoord;
        in vec4 fragColor;

        uniform sampler2D texture0;
        uniform vec2 uSize;
        uniform float uSmoothK;
        uniform vec4 uColorA;
        uniform vec4 uColorB;
        uniform float uTime;

        out vec4 finalColor;

        // Polynomial Smooth Minimum (Quilez — Pillar 2.1) for C1 organic metaball-style silhouettes
        float smin(float a, float b, float k)
        {
            float h = max(k - abs(a - b), 0.0) / max(k, 0.0001);
            return min(a, b) - h * h * k * 0.25;
        }

        void main()
        {
            vec2 p = (fragTexCoord - 0.5) * uSize;
            float rBase = min(uSize.x, uSize.y) * 0.30;
            float drift = sin(uTime * 1.2) * (rBase * 0.07);

            float d1 = length(p - vec2(-rBase * 0.72, rBase * 0.14 + drift)) - (rBase * 0.72);
            float d2 = length(p - vec2(0.0, -rBase * 0.14 - drift * 0.5)) - (rBase * 0.92);
            float d3 = length(p - vec2(rBase * 0.76, rBase * 0.18 - drift * 0.7)) - (rBase * 0.68);
            float d = smin(smin(d1, d2, uSmoothK), d3, uSmoothK);

            float aa = max(0.75, fwidth(d));
            float mask = 1.0 - smoothstep(-0.5 * aa, 0.5 * aa, d);
            if (mask < 0.002) discard;

            float shade = clamp(fragTexCoord.y * 1.15 - 0.05, 0.0, 1.0);
            vec3 rgb = mix(uColorA.rgb, uColorB.rgb, shade);
            finalColor = vec4(rgb, mask * uColorA.a * fragColor.a);
        }
        """;

    private const string StorybookSurfaceFragmentSource = """
        #version 330

        in vec2 fragTexCoord;
        in vec4 fragColor;

        uniform sampler2D texture0;
        uniform vec2 uTiling;
        uniform float uStrength;
        uniform float uVignette;
        uniform vec4 uWarmTint;

        out vec4 finalColor;

        void main()
        {
            vec2 uv = fract(fragTexCoord * uTiling);
            vec4 matSample = texture(texture0, uv);

            // Extract subtle watercolor fiber variation + warm gouache atmosphere
            vec2 centered = (fragTexCoord - 0.5) * 2.0;
            float rad2 = dot(centered, centered);
            float vig = clamp(rad2 * 0.42 * uVignette, 0.0, 0.36);

            vec3 washRgb = mix(matSample.rgb, uWarmTint.rgb, 0.38);
            float alpha = clamp((uStrength * (0.55 + 0.45 * matSample.a)) + vig, 0.0, 0.42);
            finalColor = vec4(washRgb, alpha * fragColor.a);
        }
        """;

    private const string StickerFoilFragmentSource = """
        #version 330

        in vec2 fragTexCoord;
        in vec4 fragColor;

        uniform sampler2D texture0;
        uniform vec4 uRegion;
        uniform vec2 uTilt;
        uniform float uSweep;
        uniform float uStrength;

        out vec4 finalColor;

        void main()
        {
            vec4 tex = texture(texture0, fragTexCoord);
            if (tex.a < 0.01) discard;

            // Posição dentro da figurinha (0..1), independente de onde ela está no atlas.
            vec2 local = (fragTexCoord - uRegion.xy) / uRegion.zw;
            float diag = local.x * 0.80 + local.y * 0.60;
            vec3 color = tex.rgb;

            // Faixa furta-cor que acompanha a inclinação, como uma figurinha brilhante virando na mão.
            float center = 0.70 + uTilt.x * 0.55 - uTilt.y * 0.35;
            float d = diag - center;
            float band = 1.0 / (1.0 + d * d * 52.0);
            float hue = fract(diag * 0.85 + uTilt.x * 0.35 + uTilt.y * 0.25);
            vec3 rainbow = clamp(abs(fract(vec3(hue) + vec3(0.0, 0.667, 0.333)) * 6.0 - 3.0) - 1.0, 0.0, 1.0);
            color = mix(color, mix(vec3(1.0), rainbow, 0.60), band * uStrength);
            float glint = diag - (center + 0.20);
            color += vec3(1.0, 0.97, 0.90) * (uStrength * 0.55 / (1.0 + glint * glint * 700.0));

            // Lampejo único ao ampliar (uSweep < 0 = sem lampejo).
            if (uSweep >= 0.0)
            {
                float s = diag - (uSweep * 2.0 - 0.3);
                float fade = smoothstep(0.0, 0.15, uSweep) * (1.0 - smoothstep(0.85, 1.0, uSweep));
                float flare = fade * 0.45 / (1.0 + s * s * 170.0);
                color += (vec3(1.0, 0.98, 0.92) - color) * flare; // clareia sem apagar o desenho
            }

            finalColor = vec4(min(color, vec3(1.0)), tex.a) * fragColor;
        }
        """;

    // Cached uniform locations (0 heap allocations per draw!)
    private Shader _sdfCardShader;
    private int _cardRectSizeLoc = -1;
    private int _cardPadLoc = -1;
    private int _cardRadiusLoc = -1;
    private int _cardBorderWidthLoc = -1;
    private int _cardFillColorLoc = -1;
    private int _cardBorderColorLoc = -1;
    private int _cardShadowColorLoc = -1;
    private int _cardShadowOffsetLoc = -1;
    private int _cardShadowBlurLoc = -1;
    private int _cardTiltLoc = -1;
    private int _cardFoilStrengthLoc = -1;
    private int _cardFoilColorLoc = -1;
    private int _cardPaperStrengthLoc = -1;
    private int _cardGlossStrengthLoc = -1;
    private int _cardInnerAccentLoc = -1;

    private Shader _sdfOrganicShader;
    private int _orgSizeLoc = -1;
    private int _orgSmoothKLoc = -1;
    private int _orgColorALoc = -1;
    private int _orgColorBLoc = -1;
    private int _orgTimeLoc = -1;

    private Shader _storybookSurfaceShader;
    private int _surfTilingLoc = -1;
    private int _surfStrengthLoc = -1;
    private int _surfVignetteLoc = -1;
    private int _surfWarmTintLoc = -1;

    private Shader _stickerFoilShader;
    private int _foilRegionLoc = -1;
    private int _foilTiltLoc = -1;
    private int _foilSweepLoc = -1;
    private int _foilStrengthLoc = -1;

    private bool _disposed;

    public bool IsSdfCardReady => !_disposed && Raylib.IsShaderValid(_sdfCardShader) && _cardRectSizeLoc >= 0;
    public bool IsSdfOrganicReady => !_disposed && Raylib.IsShaderValid(_sdfOrganicShader) && _orgSizeLoc >= 0;
    public bool IsStickerFoilReady => !_disposed && Raylib.IsShaderValid(_stickerFoilShader) && _foilRegionLoc >= 0;
    public bool IsStorybookSurfaceReady => !_disposed && Raylib.IsShaderValid(_storybookSurfaceShader) && _surfTilingLoc >= 0;

    /// <summary>Global active instance initialized by <see cref="Core.GameApp"/> for zero-plumbing access from UI/Shapes/Art.</summary>
    public static ShaderLibrary? Active { get; internal set; }

    public void Load()
    {
        try
        {
            _sdfCardShader = Raylib.LoadShaderFromMemory(null, SdfCardFragmentSource);
            if (Raylib.IsShaderValid(_sdfCardShader))
            {
                _cardRectSizeLoc = Raylib.GetShaderLocation(_sdfCardShader, "uRectSize");
                _cardPadLoc = Raylib.GetShaderLocation(_sdfCardShader, "uPad");
                _cardRadiusLoc = Raylib.GetShaderLocation(_sdfCardShader, "uRadius");
                _cardBorderWidthLoc = Raylib.GetShaderLocation(_sdfCardShader, "uBorderWidth");
                _cardFillColorLoc = Raylib.GetShaderLocation(_sdfCardShader, "uFillColor");
                _cardBorderColorLoc = Raylib.GetShaderLocation(_sdfCardShader, "uBorderColor");
                _cardShadowColorLoc = Raylib.GetShaderLocation(_sdfCardShader, "uShadowColor");
                _cardShadowOffsetLoc = Raylib.GetShaderLocation(_sdfCardShader, "uShadowOffset");
                _cardShadowBlurLoc = Raylib.GetShaderLocation(_sdfCardShader, "uShadowBlur");
                _cardTiltLoc = Raylib.GetShaderLocation(_sdfCardShader, "uTilt");
                _cardFoilStrengthLoc = Raylib.GetShaderLocation(_sdfCardShader, "uFoilStrength");
                _cardFoilColorLoc = Raylib.GetShaderLocation(_sdfCardShader, "uFoilColor");
                _cardPaperStrengthLoc = Raylib.GetShaderLocation(_sdfCardShader, "uPaperStrength");
                _cardGlossStrengthLoc = Raylib.GetShaderLocation(_sdfCardShader, "uGlossStrength");
                _cardInnerAccentLoc = Raylib.GetShaderLocation(_sdfCardShader, "uInnerAccent");
            }
        }
        catch
        {
            _sdfCardShader = default;
        }

        try
        {
            _sdfOrganicShader = Raylib.LoadShaderFromMemory(null, SdfOrganicFragmentSource);
            if (Raylib.IsShaderValid(_sdfOrganicShader))
            {
                _orgSizeLoc = Raylib.GetShaderLocation(_sdfOrganicShader, "uSize");
                _orgSmoothKLoc = Raylib.GetShaderLocation(_sdfOrganicShader, "uSmoothK");
                _orgColorALoc = Raylib.GetShaderLocation(_sdfOrganicShader, "uColorA");
                _orgColorBLoc = Raylib.GetShaderLocation(_sdfOrganicShader, "uColorB");
                _orgTimeLoc = Raylib.GetShaderLocation(_sdfOrganicShader, "uTime");
            }
        }
        catch
        {
            _sdfOrganicShader = default;
        }

        try
        {
            _storybookSurfaceShader = Raylib.LoadShaderFromMemory(null, StorybookSurfaceFragmentSource);
            if (Raylib.IsShaderValid(_storybookSurfaceShader))
            {
                _surfTilingLoc = Raylib.GetShaderLocation(_storybookSurfaceShader, "uTiling");
                _surfStrengthLoc = Raylib.GetShaderLocation(_storybookSurfaceShader, "uStrength");
                _surfVignetteLoc = Raylib.GetShaderLocation(_storybookSurfaceShader, "uVignette");
                _surfWarmTintLoc = Raylib.GetShaderLocation(_storybookSurfaceShader, "uWarmTint");
            }
        }
        catch
        {
            _storybookSurfaceShader = default;
        }

        try
        {
            _stickerFoilShader = Raylib.LoadShaderFromMemory(null, StickerFoilFragmentSource);
            if (Raylib.IsShaderValid(_stickerFoilShader))
            {
                _foilRegionLoc = Raylib.GetShaderLocation(_stickerFoilShader, "uRegion");
                _foilTiltLoc = Raylib.GetShaderLocation(_stickerFoilShader, "uTilt");
                _foilSweepLoc = Raylib.GetShaderLocation(_stickerFoilShader, "uSweep");
                _foilStrengthLoc = Raylib.GetShaderLocation(_stickerFoilShader, "uStrength");
            }
        }
        catch
        {
            _stickerFoilShader = default;
        }
    }

    /// <summary>
    /// Liga o brilho de figurinha para os próximos desenhos de <paramref name="texture"/> (região <paramref name="source"/> em
    /// pixels). O brilho segue a máscara da própria figurinha. <paramref name="sweep"/> &lt; 0 desliga o lampejo único.
    /// Devolve false (e não altera nada) sem o shader; quando devolve true, o chamador encerra com <c>Raylib.EndShaderMode()</c>.
    /// </summary>
    public bool TryBeginStickerFoil(Texture2D texture, Rectangle source, Vector2 tilt, float sweep, float strength)
    {
        if (!IsStickerFoilReady || texture.Width <= 0 || texture.Height <= 0)
            return false;

        var region = new Vector4(
            source.X / texture.Width,
            source.Y / texture.Height,
            source.Width / texture.Width,
            source.Height / texture.Height);
        Raylib.SetShaderValue(_stickerFoilShader, _foilRegionLoc, region, ShaderUniformDataType.Vec4);
        Raylib.SetShaderValue(_stickerFoilShader, _foilTiltLoc, tilt, ShaderUniformDataType.Vec2);
        Raylib.SetShaderValue(_stickerFoilShader, _foilSweepLoc, sweep, ShaderUniformDataType.Float);
        Raylib.SetShaderValue(_stickerFoilShader, _foilStrengthLoc, strength, ShaderUniformDataType.Float);
        Raylib.BeginShaderMode(_stickerFoilShader);
        return true;
    }

    /// <summary>
    /// Draws a smooth analytical SDF rounded card in 1 quad (2 triangles) with <c>fwidth</c> anti-aliasing,
    /// warm soft shadow, pre-decoded BCF1 watercolor paper grain, and optional 3D tilt foil sheen.
    /// Returns false if the shader or paper texture is unavailable (caller falls back cleanly).
    /// </summary>
    public bool TryDrawSdfCard(
        Rectangle rect,
        Color fill,
        Color border,
        float radiusPx,
        float borderWidth,
        bool shadow,
        Vector2 tilt,
        float foilStrength,
        Color foilColor,
        float paperStrength = 0.65f,
        float glossStrength = 0.85f,
        float innerAccent = 0f,
        float shadowOffsetY = 6f,
        float shadowBlur = 11f,
        float shadowAlpha = 0.22f)
    {
        if (!IsSdfCardReady)
            return false;

        var paperTex = SingleBiomeAtlasManager.Active?.GetCardsPaperTexture();
        if (paperTex is not { Id: > 0 } tex)
            return false;

        var pad = shadow ? MathF.Max(14f, shadowBlur + MathF.Abs(shadowOffsetY) + 3f) : 4f;
        var dst = new Rectangle(rect.X - pad, rect.Y - pad, rect.Width + (2f * pad), rect.Height + (2f * pad));
        var src = new Rectangle(0f, 0f, tex.Width, tex.Height);

        var rectSize = new Vector2(rect.Width, rect.Height);
        var shadowOffset = new Vector2(tilt.X * -5f, shadowOffsetY + (tilt.Y * 3f));
        var fillVec = ToVec4(fill);
        var borderVec = ToVec4(border);
        var shadowVec = new Vector4(0.16f, 0.12f, 0.22f, shadow ? shadowAlpha : 0f);
        var foilVec = ToVec4(foilColor);

        Raylib.SetShaderValue(_sdfCardShader, _cardRectSizeLoc, rectSize, ShaderUniformDataType.Vec2);
        Raylib.SetShaderValue(_sdfCardShader, _cardPadLoc, pad, ShaderUniformDataType.Float);
        Raylib.SetShaderValue(_sdfCardShader, _cardRadiusLoc, radiusPx, ShaderUniformDataType.Float);
        Raylib.SetShaderValue(_sdfCardShader, _cardBorderWidthLoc, borderWidth, ShaderUniformDataType.Float);
        Raylib.SetShaderValue(_sdfCardShader, _cardFillColorLoc, fillVec, ShaderUniformDataType.Vec4);
        Raylib.SetShaderValue(_sdfCardShader, _cardBorderColorLoc, borderVec, ShaderUniformDataType.Vec4);
        Raylib.SetShaderValue(_sdfCardShader, _cardShadowColorLoc, shadowVec, ShaderUniformDataType.Vec4);
        Raylib.SetShaderValue(_sdfCardShader, _cardShadowOffsetLoc, shadowOffset, ShaderUniformDataType.Vec2);
        Raylib.SetShaderValue(_sdfCardShader, _cardShadowBlurLoc, shadowBlur, ShaderUniformDataType.Float);
        Raylib.SetShaderValue(_sdfCardShader, _cardTiltLoc, tilt, ShaderUniformDataType.Vec2);
        Raylib.SetShaderValue(_sdfCardShader, _cardFoilStrengthLoc, foilStrength, ShaderUniformDataType.Float);
        Raylib.SetShaderValue(_sdfCardShader, _cardFoilColorLoc, foilVec, ShaderUniformDataType.Vec4);
        Raylib.SetShaderValue(_sdfCardShader, _cardPaperStrengthLoc, paperStrength, ShaderUniformDataType.Float);
        Raylib.SetShaderValue(_sdfCardShader, _cardGlossStrengthLoc, glossStrength, ShaderUniformDataType.Float);
        Raylib.SetShaderValue(_sdfCardShader, _cardInnerAccentLoc, innerAccent, ShaderUniformDataType.Float);

        Raylib.BeginShaderMode(_sdfCardShader);
        Raylib.DrawTexturePro(tex, src, dst, Vector2.Zero, 0f, Color.White);
        Raylib.EndShaderMode();
        return true;
    }

    /// <summary>
    /// Draws a smooth organic 2D SDF cloud / storybook puff blended with polynomial <c>smin</c> in 1 quad.
    /// </summary>
    public bool TryDrawSdfOrganicCloud(Vector2 center, float width, float height, Color topColor, Color bottomColor, float time)
    {
        if (!IsSdfOrganicReady)
            return false;

        var paperTex = SingleBiomeAtlasManager.Active?.GetCardsPaperTexture();
        if (paperTex is not { Id: > 0 } tex)
            return false;

        var dst = new Rectangle(center.X - (width * 0.5f), center.Y - (height * 0.5f), width, height);
        var src = new Rectangle(0f, 0f, tex.Width, tex.Height);
        var size = new Vector2(width, height);
        var smoothK = MathF.Min(width, height) * 0.19f;

        Raylib.SetShaderValue(_sdfOrganicShader, _orgSizeLoc, size, ShaderUniformDataType.Vec2);
        Raylib.SetShaderValue(_sdfOrganicShader, _orgSmoothKLoc, smoothK, ShaderUniformDataType.Float);
        Raylib.SetShaderValue(_sdfOrganicShader, _orgColorALoc, ToVec4(topColor), ShaderUniformDataType.Vec4);
        Raylib.SetShaderValue(_sdfOrganicShader, _orgColorBLoc, ToVec4(bottomColor), ShaderUniformDataType.Vec4);
        Raylib.SetShaderValue(_sdfOrganicShader, _orgTimeLoc, time, ShaderUniformDataType.Float);

        Raylib.BeginShaderMode(_sdfOrganicShader);
        Raylib.DrawTexturePro(tex, src, dst, Vector2.Zero, 0f, Color.White);
        Raylib.EndShaderMode();
        return true;
    }

    /// <summary>
    /// Applies a subtle artistic watercolor paper &amp; biome texture wash using the pre-decoded BCF1 biome atlas
    /// (Single-Biome Residency) over a destination rectangle in 1 draw call.
    /// </summary>
    public bool TryDrawStorybookWash(
        Rectangle rect,
        Texture2D biomeTexture,
        Color warmTint,
        float strength = 0.14f,
        float vignette = 0.45f)
    {
        if (!IsStorybookSurfaceReady || biomeTexture.Id == 0)
            return false;

        var src = new Rectangle(0f, 0f, biomeTexture.Width, biomeTexture.Height);
        var tiling = new Vector2(MathF.Max(1f, rect.Width / 320f), MathF.Max(1f, rect.Height / 320f));

        Raylib.SetShaderValue(_storybookSurfaceShader, _surfTilingLoc, tiling, ShaderUniformDataType.Vec2);
        Raylib.SetShaderValue(_storybookSurfaceShader, _surfStrengthLoc, strength, ShaderUniformDataType.Float);
        Raylib.SetShaderValue(_storybookSurfaceShader, _surfVignetteLoc, vignette, ShaderUniformDataType.Float);
        Raylib.SetShaderValue(_storybookSurfaceShader, _surfWarmTintLoc, ToVec4(warmTint), ShaderUniformDataType.Vec4);

        Raylib.BeginShaderMode(_storybookSurfaceShader);
        Raylib.DrawTexturePro(biomeTexture, src, rect, Vector2.Zero, 0f, Color.White);
        Raylib.EndShaderMode();
        return true;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        if (ReferenceEquals(Active, this))
            Active = null;

        if (Raylib.IsShaderValid(_sdfCardShader))
            Raylib.UnloadShader(_sdfCardShader);
        if (Raylib.IsShaderValid(_sdfOrganicShader))
            Raylib.UnloadShader(_sdfOrganicShader);
        if (Raylib.IsShaderValid(_storybookSurfaceShader))
            Raylib.UnloadShader(_storybookSurfaceShader);
        if (Raylib.IsShaderValid(_stickerFoilShader))
            Raylib.UnloadShader(_stickerFoilShader);

        _sdfCardShader = default;
        _sdfOrganicShader = default;
        _storybookSurfaceShader = default;
        _stickerFoilShader = default;
    }

    private static Vector4 ToVec4(Color c) => new(c.R / 255f, c.G / 255f, c.B / 255f, c.A / 255f);
}
