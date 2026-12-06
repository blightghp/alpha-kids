using System.Numerics;
using AlphaKids.Game.Core;
using Raylib_cs;

namespace AlphaKids.Game.Rendering;

/// <summary>
/// Economical 3-Cascade 2D Global Illumination renderer inspired by Radiance Cascades (Sannikov, 2023–2024;
/// ADR-0010 / Pillar 2.2) engineered strictly for 8 GB unified RAM &amp; integrated GPUs:
/// <list type="bullet">
///   <item>Renders into a single 1/4-resolution (<c>320×180</c>, ~230 KB VRAM) lightmap texture, merging 3
///         hierarchical range/angle cascades outside-in (<c>L_c = L_local + T_c · L_{c+1}</c>) with smooth
///         analytical SDF occluders and zero stochastic noise.</item>
///   <item>Strictly zero heap allocations per frame (fixed emitter/occluder uniform arrays of capacity 12).</item>
///   <item>Automatically degrades to lightweight analytical radial glow when <see cref="Domain.Simulation.AdaptiveFramePacer.AllowRadianceCascades"/>
///         is false (Level 2+) or shaders are unavailable.</item>
/// </list>
/// </summary>
public sealed class RadianceCascades2D : IDisposable
{
    public const int DefaultLightmapWidth = 320;  // Medium: 1/4 of 1280
    public const int DefaultLightmapHeight = 180; // Medium: 1/4 of 720
    public const int MaxLightmapWidth = 640;      // Ultra cap: 1/2 of 1280 (~0.92 MB VRAM)
    public const int MaxLightmapHeight = 360;     // Ultra cap: 1/2 of 720
    public const int MaxEmitters = 12;
    public const int MaxOccluders = 12;

    private const string RadianceCascadeFragmentSource = """
        #version 330

        in vec2 fragTexCoord;
        in vec4 fragColor;

        uniform sampler2D texture0;
        uniform int uEmitterCount;
        uniform vec4 uEmittersPosRad[12]; // xy = virtual px, z = radius, w = intensity
        uniform vec4 uEmittersCol[12];    // rgb = linear tint, a = falloff softness
        uniform int uOccluderCount;
        uniform vec4 uOccluders[12];      // xy = center px, z = radius, w = opacity
        uniform float uAmbientBoost;
        uniform int uCascadeCount;

        out vec4 finalColor;

        // Evaluates smooth transmittance along segment [p0 -> p1] against soft circular occluders
        float traceTransmittance(vec2 p0, vec2 p1)
        {
            if (uOccluderCount <= 0) return 1.0;
            vec2 seg = p1 - p0;
            float segLen2 = max(dot(seg, seg), 1.0);
            float tVis = 1.0;

            for (int j = 0; j < 12; j++)
            {
                if (j >= uOccluderCount) break;
                vec4 occ = uOccluders[j];
                vec2 toOcc = occ.xy - p0;
                float proj = clamp(dot(toOcc, seg) / segLen2, 0.05, 0.95);
                vec2 closest = p0 + seg * proj;
                float d = length(closest - occ.xy) - occ.z;
                // Soft penumbra occlusion (no harsh binary aliasing!)
                float penumbra = smoothstep(-occ.z * 0.25, occ.z * 0.65, d);
                tVis *= mix(1.0 - occ.w, 1.0, penumbra);
                if (tVis < 0.04) break;
            }
            return tVis;
        }

        // Accumulates local interval radiance for one cascade band [rMin, rMax]
        vec3 evalCascadeBand(vec2 p, float rMin, float rMax, float angularWeight)
        {
            vec3 acc = vec3(0.0);
            for (int i = 0; i < 12; i++)
            {
                if (i >= uEmitterCount) break;
                vec4 em = uEmittersPosRad[i];
                vec4 col = uEmittersCol[i];
                float dist = length(em.xy - p);
                if (dist > rMax + em.z) continue;

                // Soft cascade window weight ensuring seamless handoff between C0 -> C1 -> C2
                float bandIn = smoothstep(rMin - 18.0, rMin + 18.0, dist + em.z * 0.5);
                float bandOut = 1.0 - smoothstep(rMax - 24.0, rMax + em.z, dist);
                float wBand = (rMin <= 0.1) ? bandOut : (bandIn * bandOut);
                if (wBand <= 0.002) continue;

                float normD = dist / max(em.z, 1.0);
                float atten = em.w / (1.0 + normD * normD * col.a);
                float vis = (dist > 28.0) ? traceTransmittance(p, em.xy) : 1.0;
                acc += col.rgb * (atten * wBand * vis * angularWeight);
            }
            return acc;
        }

        void main()
        {
            // Raylib DrawTexturePro into FBO + negative lmSrc.Height composite preserves top-down UV: y=0 top, y=1 bottom
            vec2 p = vec2(fragTexCoord.x * 1280.0, fragTexCoord.y * 720.0);

            // 3 or 4 Hierarchical Cascades merged outside-in: C3 (Ultra subtle bounce) -> C2 (far) -> C1 (mid) -> C0 (near)
            vec3 c3 = (uCascadeCount >= 4) ? evalCascadeBand(p, 380.0, 760.0, 0.22) : vec3(0.0);
            vec3 c2 = evalCascadeBand(p, 200.0, 560.0, 0.68);
            vec3 c1 = evalCascadeBand(p, 64.0, 230.0, 0.88);
            vec3 c0 = evalCascadeBand(p, 0.0, 84.0, 1.00);

            // Cascade interval transmittance merge
            float farTrans = 0.78;
            float midTrans = 0.86;
            float nearTrans = 0.92;
            vec3 totalRad = c0 + nearTrans * (c1 + midTrans * (c2 + farTrans * c3));
            totalRad *= (1.0 + uAmbientBoost);

            // Gentle filmic shoulder keeping magical highlights silky and non-blinding for dyslexic reading
            vec3 mapped = totalRad / (vec3(1.0) + totalRad * 0.65);
            float lum = max(mapped.r, max(mapped.g, mapped.b));
            finalColor = vec4(mapped, clamp(lum * 0.82, 0.0, 0.78));
        }
        """;

    private readonly Vector4[] _emittersPosRad = new Vector4[MaxEmitters];
    private readonly Vector4[] _emittersCol = new Vector4[MaxEmitters];
    private readonly Vector4[] _occluders = new Vector4[MaxOccluders];

    private Shader _shader;
    private RenderTexture2D _lightmap;
    private int _emitterCountLoc = -1;
    private int _emittersPosRadLoc = -1;
    private int _emittersColLoc = -1;
    private int _occluderCountLoc = -1;
    private int _occludersLoc = -1;
    private int _ambientBoostLoc = -1;
    private int _cascadeCountLoc = -1;

    private int _activeWidth = DefaultLightmapWidth;
    private int _activeHeight = DefaultLightmapHeight;
    private int _activeCascadeCount = 3;
    private int _emitterCount;
    private int _occluderCount;
    private bool _disposed;

    public static RadianceCascades2D? Active { get; internal set; }

    public bool IsShaderReady => !_disposed && Raylib.IsShaderValid(_shader) && _lightmap.Id > 0 && _emitterCountLoc >= 0;
    public long ResidentVramBytes => _lightmap.Id > 0 ? (long)_activeWidth * _activeHeight * 4 : 0;
    public int ActiveEmitterCount => _emitterCount;
    public int ActiveWidth => _activeWidth;
    public int ActiveHeight => _activeHeight;
    public int ActiveCascadeCount => _activeCascadeCount;

    public void Initialize(int width = DefaultLightmapWidth, int height = DefaultLightmapHeight, int cascadeCount = 3)
    {
        if (_disposed) return;

        try
        {
            _shader = Raylib.LoadShaderFromMemory(null, RadianceCascadeFragmentSource);
            if (Raylib.IsShaderValid(_shader))
            {
                _emitterCountLoc = Raylib.GetShaderLocation(_shader, "uEmitterCount");
                _emittersPosRadLoc = Raylib.GetShaderLocation(_shader, "uEmittersPosRad");
                _emittersColLoc = Raylib.GetShaderLocation(_shader, "uEmittersCol");
                _occluderCountLoc = Raylib.GetShaderLocation(_shader, "uOccluderCount");
                _occludersLoc = Raylib.GetShaderLocation(_shader, "uOccluders");
                _ambientBoostLoc = Raylib.GetShaderLocation(_shader, "uAmbientBoost");
                _cascadeCountLoc = Raylib.GetShaderLocation(_shader, "uCascadeCount");
            }

            ConfigureQuality(width, height, cascadeCount);
        }
        catch
        {
            _shader = default;
        }
    }

    /// <summary>
    /// Resizes or releases the lightmap target when the graphics preset or dynamic governor changes tier
    /// (Low = 0 / unloaded, Medium = 320×180 3c, High = 480×270 3c, Ultra = 640×360 4c). No-op when unchanged.
    /// </summary>
    public void ConfigureQuality(int width, int height, int cascadeCount)
    {
        if (_disposed) return;

        if (width <= 0 || height <= 0 || cascadeCount <= 0)
        {
            if (_lightmap.Id > 0)
            {
                Raylib.UnloadRenderTexture(_lightmap);
                _lightmap = default;
            }

            _activeWidth = 0;
            _activeHeight = 0;
            _activeCascadeCount = 0;
            return;
        }

        var safeW = Math.Clamp(width, 160, MaxLightmapWidth);
        var safeH = Math.Clamp(height, 90, MaxLightmapHeight);
        var safeC = Math.Clamp(cascadeCount, 2, 4);

        if (_lightmap.Id > 0 && _activeWidth == safeW && _activeHeight == safeH)
        {
            _activeCascadeCount = safeC;
            return;
        }

        if (_lightmap.Id > 0)
        {
            Raylib.UnloadRenderTexture(_lightmap);
            _lightmap = default;
        }

        _lightmap = Raylib.LoadRenderTexture(safeW, safeH);
        if (_lightmap.Id > 0)
        {
            Raylib.SetTextureFilter(_lightmap.Texture, TextureFilter.Bilinear);
            Raylib.SetTextureWrap(_lightmap.Texture, TextureWrap.Clamp);
            _activeWidth = safeW;
            _activeHeight = safeH;
            _activeCascadeCount = safeC;
        }
        else
        {
            _activeWidth = 0;
            _activeHeight = 0;
            _activeCascadeCount = 0;
        }
    }

    public void BeginFrame()
    {
        _emitterCount = 0;
        _occluderCount = 0;
    }

    /// <summary>Registers a magical 2D light emitter (e.g., bonfire, firefly, unlocked golden stage, enchanted page).</summary>
    public void AddEmitter(Vector2 virtualPos, float radiusPx, Color color, float intensity = 0.85f, float softness = 2.6f)
    {
        if (_emitterCount >= MaxEmitters
            || !float.IsFinite(virtualPos.X)
            || !float.IsFinite(virtualPos.Y)
            || !float.IsFinite(radiusPx)
            || !float.IsFinite(intensity)
            || !float.IsFinite(softness))
            return;

        var idx = _emitterCount++;
        _emittersPosRad[idx] = new Vector4(virtualPos.X, virtualPos.Y, Math.Clamp(radiusPx, 16f, 480f), Math.Clamp(intensity, 0.05f, 3.0f));
        _emittersCol[idx] = new Vector4(color.R / 255f, color.G / 255f, color.B / 255f, Math.Clamp(softness, 0.8f, 8.0f));
    }

    /// <summary>Registers a circular 2D occluder casting soft penumbra shadows (e.g., hill, tree trunk, stone).</summary>
    public void AddOccluder(Vector2 virtualCenter, float radiusPx, float opacity = 0.55f)
    {
        if (_occluderCount >= MaxOccluders
            || !float.IsFinite(virtualCenter.X)
            || !float.IsFinite(virtualCenter.Y)
            || !float.IsFinite(radiusPx)
            || !float.IsFinite(opacity))
            return;

        _occluders[_occluderCount++] = new Vector4(
            virtualCenter.X,
            virtualCenter.Y,
            Math.Clamp(radiusPx, 6f, 240f),
            Math.Clamp(opacity, 0.05f, 0.95f));
    }

    /// <summary>
    /// Renders the 3-cascade lightmap at 320×180 and blends it smoothly over the active virtual screen,
    /// or degrades cleanly to lightweight analytical radial glow when <paramref name="allowCascades"/> is false.
    /// </summary>
    public void RenderAndComposite(bool allowCascades, float ambientBoost = 0f, float compositeAlpha = 0.72f)
    {
        if (_disposed || _emitterCount == 0)
            return;

        ambientBoost = float.IsFinite(ambientBoost) ? Math.Clamp(ambientBoost, -0.5f, 1.5f) : 0f;
        compositeAlpha = float.IsFinite(compositeAlpha) ? Math.Clamp(compositeAlpha, 0f, 1f) : 0.72f;

        var hostTarget = VirtualScreen.ActiveHostTarget;
        var paperTex = SingleBiomeAtlasManager.Active?.GetCardsPaperTexture();

        if (!allowCascades || !IsShaderReady || hostTarget is null || paperTex is not { Id: > 0 } dummyTex)
        {
            DrawAnalyticalFallback(compositeAlpha);
            return;
        }

        var savedScissor = VirtualScreen.ActiveScissorRect;
        var enteredLightmap = false;
        try
        {
            if (savedScissor.HasValue)
                Raylib.EndScissorMode();
            Raylib.EndMode2D();
            Raylib.EndTextureMode();

            Raylib.BeginTextureMode(_lightmap);
            enteredLightmap = true;
            Raylib.ClearBackground(new Color(0, 0, 0, 0));

            Raylib.SetShaderValue(_shader, _emitterCountLoc, _emitterCount, ShaderUniformDataType.Int);
            Raylib.SetShaderValueV(_shader, _emittersPosRadLoc, _emittersPosRad.AsSpan(0, _emitterCount), ShaderUniformDataType.Vec4, _emitterCount);
            Raylib.SetShaderValueV(_shader, _emittersColLoc, _emittersCol.AsSpan(0, _emitterCount), ShaderUniformDataType.Vec4, _emitterCount);
            Raylib.SetShaderValue(_shader, _occluderCountLoc, _occluderCount, ShaderUniformDataType.Int);
            if (_occluderCount > 0)
                Raylib.SetShaderValueV(_shader, _occludersLoc, _occluders.AsSpan(0, _occluderCount), ShaderUniformDataType.Vec4, _occluderCount);
            Raylib.SetShaderValue(_shader, _ambientBoostLoc, ambientBoost, ShaderUniformDataType.Float);
            if (_cascadeCountLoc >= 0)
                Raylib.SetShaderValue(_shader, _cascadeCountLoc, _activeCascadeCount, ShaderUniformDataType.Int);

            var src = new Rectangle(0f, 0f, dummyTex.Width, dummyTex.Height);
            var dst = new Rectangle(0f, 0f, _activeWidth, _activeHeight);

            Raylib.BeginShaderMode(_shader);
            Raylib.DrawTexturePro(dummyTex, src, dst, Vector2.Zero, 0f, Color.White);
            Raylib.EndShaderMode();
        }
        finally
        {
            if (enteredLightmap)
                Raylib.EndTextureMode();

            Raylib.BeginTextureMode(hostTarget.Value);
            Raylib.BeginMode2D(VirtualScreen.Camera2D);
            if (savedScissor is { } sc)
                Raylib.BeginScissorMode((int)sc.X, (int)sc.Y, (int)sc.Width, (int)sc.Height);
        }

        // Bilinearly composite 320×180 lightmap smoothly over 1280×720 with additive magic glow
        var lmSrc = new Rectangle(0f, 0f, _lightmap.Texture.Width, -_lightmap.Texture.Height);
        var lmDst = VirtualScreen.Bounds;
        var tint = new Color((byte)255, (byte)255, (byte)255, (byte)MathF.Round(Math.Clamp(compositeAlpha, 0f, 1f) * 255f));

        Raylib.BeginBlendMode(BlendMode.Additive);
        Raylib.DrawTexturePro(_lightmap.Texture, lmSrc, lmDst, Vector2.Zero, 0f, tint);
        Raylib.EndBlendMode();
    }

    private void DrawAnalyticalFallback(float alpha)
    {
        Raylib.BeginBlendMode(BlendMode.Additive);
        for (var i = 0; i < _emitterCount; i++)
        {
            var em = _emittersPosRad[i];
            var c = _emittersCol[i];
            var innerAlpha = (byte)MathF.Round(Math.Clamp(em.W * alpha * 0.36f, 0f, 0.55f) * 255f);
            var inner = new Color((byte)(c.X * 255f), (byte)(c.Y * 255f), (byte)(c.Z * 255f), innerAlpha);
            var outer = new Color((byte)(c.X * 255f), (byte)(c.Y * 255f), (byte)(c.Z * 255f), (byte)0);
            Raylib.DrawCircleGradient(new Vector2(em.X, em.Y), em.Z * 1.35f, inner, outer);
        }

        Raylib.EndBlendMode();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (ReferenceEquals(Active, this))
            Active = null;

        if (_lightmap.Id > 0)
            Raylib.UnloadRenderTexture(_lightmap);
        if (Raylib.IsShaderValid(_shader))
            Raylib.UnloadShader(_shader);

        _lightmap = default;
        _shader = default;
    }
}
