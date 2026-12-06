using System.Numerics;
using AlphaKids.Domain.Simulation;
using Raylib_cs;

namespace AlphaKids.Game.Rendering;

/// <summary>
/// Stage P-03 GLSL 330 3D Shader Library (ADR-0006, ADR-0010, ADR-0012):
/// <list type="bullet">
///   <item><b>Gouache-Toon 3-Band PBR + L2 Spherical Harmonics + GPU Botanical Wind</b>: warm sunlit highlight,
///         vibrant midtone, biome-tinted colored shadow, Fresnel rim/rim-ink, analytical contact AO, and optional
///         <b>Borrão Cinzento → Onda de Cor</b> spatial restoration uniforms ready for P-04/P-05 and v4.0.</item>
///   <item><b>Variable-Width Cartoon Ink-Outline Pass (Inverted-Hull, GL_FRONT culling)</b>: distance-modulated
///         warm gouache ink contour (<c>#2A2238</c> / <c>#2E241C</c>) matched 1:1 with GPU botanical wind so
///         moving foliage outlines never detach.</item>
///   <item><b>Gerstner Trochoidal Ocean</b>: 0..4 octaves matched 1:1 with <see cref="GerstnerOceanMath.Waves"/>,
///         turquoise lagoons around islands, coastal surf foam, Fresnel sky reflections, and alpha horizon blend.</item>
/// </list>
/// All uniforms are NaN/Inf sanitized (SEC-25) and every shader falls back cleanly if unsupported.
/// </summary>
public sealed class Stylized3DShaderLibrary : IDisposable
{
    private const int RlCullFaceFront = 0;
    private const int RlCullFaceBack = 1;

    private const string StylizedVertexSource = """
        #version 330

        in vec3 vertexPosition;
        in vec2 vertexTexCoord;
        in vec3 vertexNormal;
        in vec4 vertexColor;

        uniform mat4 mvp;
        uniform mat4 matModel;
        uniform mat4 matNormal;
        uniform float uTime;
        uniform float uWindStrength;

        out vec3 fragWorldPos;
        out vec3 fragNormal;
        out vec4 fragColor;

        void main()
        {
            vec3 localPos = vertexPosition;

            // GPU Botanical Wind (0.00 ms CPU!) driven by CompactVertex16 UV = (windWeight, windPhase)
            float windW = vertexTexCoord.x;
            if (windW > 0.002 && uWindStrength > 0.001)
            {
                float phase = vertexTexCoord.y * 6.2831853;
                float gust = sin(uTime * 1.95 + phase + localPos.x * 1.15 + localPos.z * 0.75);
                float rustle = cos(uTime * 3.45 + phase * 1.7 + localPos.y * 1.8) * 0.35;
                float amp = windW * uWindStrength;
                localPos.x += (gust + rustle) * amp;
                localPos.z += (gust * 0.55 - rustle * 0.65) * amp;
                localPos.y += abs(gust) * amp * 0.18;
            }

            vec4 worldPos = matModel * vec4(localPos, 1.0);
            fragWorldPos = worldPos.xyz;
            fragNormal = normalize(mat3(matNormal) * vertexNormal);
            fragColor = vertexColor;

            gl_Position = mvp * vec4(localPos, 1.0);
        }
        """;

    private const string StylizedFragmentSource = """
        #version 330

        in vec3 fragWorldPos;
        in vec3 fragNormal;
        in vec4 fragColor;

        uniform vec3 uSh[9];
        uniform vec3 uSunDir;
        uniform vec3 uSunColor;
        uniform vec3 uCamPos;
        uniform vec4 uFogColor;
        uniform vec2 uFogRange;
        uniform float uGroundY;
        uniform float uMetallic;
        uniform float uEmissiveBoost;
        uniform float uDesaturate;
        uniform vec3 uShadowTint;
        uniform float uRimInkStrength;
        uniform vec3 uInkColor;
        uniform vec3 uColorWaveOrigin;
        uniform float uColorWaveRadius;
        uniform float uWaveSoftness;

        out vec4 finalColor;

        vec3 evalShL2(vec3 n)
        {
            vec3 e = uSh[0]
                + uSh[1] * n.y
                + uSh[2] * n.z
                + uSh[3] * n.x
                + uSh[4] * (n.x * n.y)
                + uSh[5] * (n.y * n.z)
                + uSh[6] * (3.0 * n.z * n.z - 1.0)
                + uSh[7] * (n.x * n.z)
                + uSh[8] * (n.x * n.x - n.y * n.y);
            return max(e, vec3(0.14));
        }

        void main()
        {
            vec3 N = normalize(fragNormal);
            vec3 V = normalize(uCamPos - fragWorldPos);
            vec3 L = normalize(uSunDir);

            vec3 albedo = fragColor.rgb;

            // Borrao Cinzento -> Onda de Cor (Stage P-03 / v4.0 readiness; zero cost when uDesaturate == 0)
            float effDesat = clamp(uDesaturate, 0.0, 0.85);
            float waveRibbon = 0.0;
            if (effDesat > 0.005)
            {
                if (uColorWaveRadius > 0.001)
                {
                    float soft = max(0.25, uWaveSoftness);
                    float dWave = length(fragWorldPos - uColorWaveOrigin);
                    float restored = 1.0 - smoothstep(uColorWaveRadius - soft, uColorWaveRadius, dWave);
                    effDesat *= (1.0 - restored);
                    float edge = abs(dWave - (uColorWaveRadius - soft * 0.5));
                    waveRibbon = (1.0 - smoothstep(0.0, soft * 0.72, edge)) * 0.34;
                }

                float lum = dot(albedo, vec3(0.299, 0.587, 0.114));
                vec3 mist = mix(vec3(lum), vec3(0.68, 0.73, 0.79), 0.38);
                albedo = mix(albedo, mist, effDesat);
            }

            // 1. Order-2 Spherical Harmonics Indirect Diffuse (~12 FMAs, 108 B/island)
            vec3 shIrr = evalShL2(N);

            // 2. Gouache-Toon 3-Band Shading (Warm Highlight / Vibrant Midtone / Biome Colored Shadow)
            float ndotl = dot(N, L);
            float shadowBand = smoothstep(-0.14, 0.14, ndotl);
            float highlightBand = smoothstep(0.48, 0.74, ndotl);
            vec3 directTerm = mix(uShadowTint * 0.42, uSunColor * 0.74, shadowBand);
            directTerm += uSunColor * (highlightBand * 0.20);

            // 3. Analytical Ground-Contact & Hemispheric Crevice AO
            float hAboveGround = fragWorldPos.y - uGroundY;
            float groundAo = mix(0.75, 1.0, smoothstep(-0.18, 0.72, hAboveGround));
            float hemiAo = mix(0.84, 1.04, clamp(N.y * 0.5 + 0.5, 0.0, 1.0));
            float ao = groundAo * hemiAo;

            // 4. Warm Sunlit Fresnel Rim Light + Optional 1-Pass Rim-Ink (used on Low tier)
            float ndotv = clamp(dot(N, V), 0.0, 1.0);
            float oneMinus = 1.0 - ndotv;
            float rim = oneMinus * oneMinus * oneMinus;
            float rimMask = rim * (0.35 + 0.65 * clamp(ndotl + 0.45, 0.0, 1.0));
            vec3 rimColor = mix(uSunColor, vec3(0.96, 0.98, 1.0), 0.35) * (rimMask * (0.24 + uMetallic * 0.32));

            // 5. Rational Blinn-Phong Specular (zero exp()/pow() traps!)
            vec3 H = normalize(L + V);
            float ndoth = max(dot(N, H), 0.0);
            float s2 = ndoth * ndoth;
            float s4 = s2 * s2;
            float s16 = s4 * s4 * s4 * s4;
            float specStrength = mix(0.06, 0.68, uMetallic);
            vec3 specTint = mix(vec3(1.0, 0.97, 0.90), albedo * 1.25 + vec3(0.18), uMetallic);
            vec3 specular = specTint * (s16 * specStrength);

            vec3 lit = albedo * (shIrr * 0.64 + directTerm) * ao + rimColor + specular;
            lit += albedo * uEmissiveBoost;
            lit += vec3(1.0, 0.89, 0.48) * waveRibbon;

            // Optional lightweight silhouette rim-ink for Low tier (0 extra draw calls)
            if (uRimInkStrength > 0.01)
            {
                float inkEdge = 1.0 - smoothstep(0.16, 0.34, ndotv);
                lit = mix(lit, uInkColor, inkEdge * clamp(uRimInkStrength, 0.0, 0.85));
            }

            // 6. Soft Filmic Highlight Compression
            lit = lit / (vec3(1.0) + max(lit - vec3(0.85), vec3(0.0)) * 0.45);

            // 7. Gentle Atmospheric Horizon Mist
            if (uFogColor.a > 0.01)
            {
                float dist = length(uCamPos - fragWorldPos);
                float fogF = smoothstep(uFogRange.x, uFogRange.y, dist) * uFogColor.a;
                lit = mix(lit, uFogColor.rgb, clamp(fogF, 0.0, 0.72));
            }

            finalColor = vec4(clamp(lit, 0.0, 1.0), fragColor.a);
        }
        """;

    private const string InkOutlineVertexSource = """
        #version 330

        in vec3 vertexPosition;
        in vec2 vertexTexCoord;
        in vec3 vertexNormal;
        in vec4 vertexColor;

        uniform mat4 mvp;
        uniform mat4 matModel;
        uniform float uTime;
        uniform float uWindStrength;
        uniform vec3 uCamPos;
        uniform float uOutlineWidth;

        out vec3 fragWorldPos;

        void main()
        {
            vec3 localPos = vertexPosition;

            // Match GPU botanical wind 1:1 so outlines stay locked to animated foliage
            float windW = vertexTexCoord.x;
            if (windW > 0.002 && uWindStrength > 0.001)
            {
                float phase = vertexTexCoord.y * 6.2831853;
                float gust = sin(uTime * 1.95 + phase + localPos.x * 1.15 + localPos.z * 0.75);
                float rustle = cos(uTime * 3.45 + phase * 1.7 + localPos.y * 1.8) * 0.35;
                float amp = windW * uWindStrength;
                localPos.x += (gust + rustle) * amp;
                localPos.z += (gust * 0.55 - rustle * 0.65) * amp;
                localPos.y += abs(gust) * amp * 0.18;
            }

            vec4 worldPos = matModel * vec4(localPos, 1.0);
            float dist = length(uCamPos - worldPos.xyz);
            // Suppress inverted-hull extrusion on ultra-thin swaying leaf cards / bunting ribbons so backfaces never Z-fight
            float foliageFade = 1.0 - smoothstep(0.10, 0.24, windW);
            float thickness = clamp(dist * 0.0014, 0.006, 0.028) * max(0.0, uOutlineWidth) * foliageFade;
            if (thickness < 0.001)
            {
                fragWorldPos = worldPos.xyz;
                gl_Position = vec4(2.0, 2.0, 2.0, 1.0);
                return;
            }

            vec3 nrm = length(vertexNormal) > 0.0001 ? normalize(vertexNormal) : vec3(0.0, 1.0, 0.0);
            localPos += nrm * thickness;
            fragWorldPos = (matModel * vec4(localPos, 1.0)).xyz;
            gl_Position = mvp * vec4(localPos, 1.0);
        }
        """;

    private const string InkOutlineFragmentSource = """
        #version 330

        in vec3 fragWorldPos;

        uniform vec3 uCamPos;
        uniform vec3 uInkColor;
        uniform vec4 uFogColor;
        uniform vec2 uFogRange;

        out vec4 finalColor;

        void main()
        {
            vec3 col = uInkColor;
            if (uFogColor.a > 0.01)
            {
                float dist = length(uCamPos - fragWorldPos);
                float fogF = smoothstep(uFogRange.x, uFogRange.y, dist) * uFogColor.a;
                col = mix(col, uFogColor.rgb, clamp(fogF, 0.0, 0.72));
            }
            finalColor = vec4(clamp(col, 0.0, 1.0), 1.0);
        }
        """;

    private const string GerstnerOceanVertexSource = """
        #version 330

        in vec3 vertexPosition;
        in vec2 vertexTexCoord;
        in vec3 vertexNormal;
        in vec4 vertexColor;

        uniform mat4 mvp;
        uniform mat4 matModel;
        uniform float uTime;
        uniform int uOctaves;

        out vec3 fragWorldPos;
        out vec3 fragNormal;
        out vec2 fragGridUv;
        out float fragWaveCrest;

        void main()
        {
            vec3 basePos = vertexPosition;
            vec2 edgeDist = abs(vertexTexCoord - vec2(0.5)) * 2.0;
            float horizonDamp = 1.0 - smoothstep(0.68, 0.98, max(edgeDist.x, edgeDist.y));

            vec3 disp = basePos;
            vec3 n = vec3(0.0, 1.0, 0.0);
            float crest = 0.0;

            vec4 dirX = vec4( 0.86, -0.55,  0.28, -0.92);
            vec4 dirZ = vec4( 0.51,  0.83, -0.96, -0.39);
            vec4 amp  = vec4( 0.11,  0.075, 0.045, 0.028) * horizonDamp;
            vec4 wn   = vec4( 0.42,  0.68,  1.08,  1.55);
            vec4 spd  = vec4( 1.35,  1.75,  2.25,  2.80);
            vec4 stp  = vec4( 0.32,  0.28,  0.24,  0.20);

            if (uOctaves >= 1)
            {
                float ph = wn.x * (dirX.x * basePos.x + dirZ.x * basePos.z) + spd.x * uTime;
                float s = sin(ph); float c = cos(ph);
                float qa = stp.x * amp.x; float wa = wn.x * amp.x;
                disp.x += qa * dirX.x * c; disp.y += amp.x * s; disp.z += qa * dirZ.x * c;
                n.x -= dirX.x * wa * c; n.z -= dirZ.x * wa * c; n.y -= stp.x * wa * s;
                crest += s * 0.48;
            }
            if (uOctaves >= 2)
            {
                float ph = wn.y * (dirX.y * basePos.x + dirZ.y * basePos.z) + spd.y * uTime;
                float s = sin(ph); float c = cos(ph);
                float qa = stp.y * amp.y; float wa = wn.y * amp.y;
                disp.x += qa * dirX.y * c; disp.y += amp.y * s; disp.z += qa * dirZ.y * c;
                n.x -= dirX.y * wa * c; n.z -= dirZ.y * wa * c; n.y -= stp.y * wa * s;
                crest += s * 0.32;
            }
            if (uOctaves >= 3)
            {
                float ph = wn.z * (dirX.z * basePos.x + dirZ.z * basePos.z) + spd.z * uTime;
                float s = sin(ph); float c = cos(ph);
                float qa = stp.z * amp.z; float wa = wn.z * amp.z;
                disp.x += qa * dirX.z * c; disp.y += amp.z * s; disp.z += qa * dirZ.z * c;
                n.x -= dirX.z * wa * c; n.z -= dirZ.z * wa * c; n.y -= stp.z * wa * s;
                crest += s * 0.22;
            }
            if (uOctaves >= 4)
            {
                float ph = wn.w * (dirX.w * basePos.x + dirZ.w * basePos.z) + spd.w * uTime;
                float s = sin(ph); float c = cos(ph);
                float qa = stp.w * amp.w; float wa = wn.w * amp.w;
                disp.x += qa * dirX.w * c; disp.y += amp.w * s; disp.z += qa * dirZ.w * c;
                n.x -= dirX.w * wa * c; n.z -= dirZ.w * wa * c; n.y -= stp.w * wa * s;
                crest += s * 0.14;
            }

            vec4 worldPos = matModel * vec4(disp, 1.0);
            fragWorldPos = worldPos.xyz;
            fragNormal = normalize(vec3(n.x, max(0.20, n.y), n.z));
            fragGridUv = vertexTexCoord;
            fragWaveCrest = clamp(crest * 0.5 + 0.5, 0.0, 1.0);

            gl_Position = mvp * vec4(disp, 1.0);
        }
        """;

    private const string GerstnerOceanFragmentSource = """
        #version 330

        in vec3 fragWorldPos;
        in vec3 fragNormal;
        in vec2 fragGridUv;
        in float fragWaveCrest;

        uniform float uTime;
        uniform vec3 uSunDir;
        uniform vec3 uCamPos;
        uniform vec4 uIslandAnchors[5];
        uniform float uWaterReflections;
        uniform vec3 uSkyHorizonColor;
        uniform vec3 uDeepColor;
        uniform vec3 uShallowColor;

        out vec4 finalColor;

        void main()
        {
            vec3 N = normalize(fragNormal);
            vec3 V = normalize(uCamPos - fragWorldPos);
            vec3 L = normalize(uSunDir);

            float r1 = sin(fragWorldPos.x * 2.4 + fragWorldPos.z * 1.7 + uTime * 2.1);
            float r2 = cos(fragWorldPos.x * 1.9 - fragWorldPos.z * 2.8 - uTime * 1.85);
            N = normalize(N + vec3(r1 * 0.045, 0.0, r2 * 0.045));

            float minIslandDist = 99.0;
            for (int i = 0; i < 5; i++)
            {
                vec2 d = fragWorldPos.xz - uIslandAnchors[i].xz;
                float dist = length(d) - uIslandAnchors[i].w;
                minIslandDist = min(minIslandDist, dist);
            }

            float shallowMask = 1.0 - smoothstep(-0.25, 2.35, minIslandDist);
            vec3 waterCol = mix(uDeepColor, uShallowColor, shallowMask);
            waterCol = mix(waterCol, vec3(0.32, 0.89, 0.89), fragWaveCrest * 0.24);

            float foamZone = 1.0 - smoothstep(-0.08, 0.92, minIslandDist);
            float foamWave = sin(minIslandDist * 10.5 - uTime * 3.1 + r1 * 1.2) * 0.5 + 0.5;
            float innerFoam = 1.0 - smoothstep(-0.05, 0.26, minIslandDist);
            float foam = clamp(innerFoam * 0.88 + foamZone * smoothstep(0.55, 0.86, foamWave) * 0.55, 0.0, 0.92);

            float ndotv = clamp(dot(N, V), 0.0, 1.0);
            float f1 = 1.0 - ndotv;
            float fresnel = f1 * f1 * f1;
            float reflBoost = mix(0.28, 0.58, uWaterReflections);
            waterCol = mix(waterCol, uSkyHorizonColor, fresnel * reflBoost);

            vec3 H = normalize(L + V);
            float ndoth = max(dot(N, H), 0.0);
            float s2 = ndoth * ndoth;
            float s8 = s2 * s2 * s2 * s2;
            float s32 = s8 * s8 * s8 * s8;
            float sparkle = s32 * (0.65 + 0.45 * uWaterReflections) + smoothstep(0.84, 0.98, fragWaveCrest * (0.5 + 0.5 * r1)) * 0.14;
            waterCol += vec3(1.0, 0.97, 0.82) * sparkle;

            waterCol = mix(waterCol, vec3(0.95, 0.99, 1.0), foam);

            float horizonDist = clamp((-fragWorldPos.z - 6.0) / 28.0, 0.0, 1.0);
            float sideDist = clamp((abs(fragWorldPos.x) - 18.0) / 24.0, 0.0, 1.0);
            float farBlend = clamp(max(horizonDist, sideDist * 0.65), 0.0, 1.0);
            waterCol = mix(waterCol, uSkyHorizonColor, smoothstep(0.0, 0.82, farBlend));

            float farAlpha = smoothstep(0.0, 0.16, fragGridUv.y);
            finalColor = vec4(clamp(waterCol, 0.0, 1.0), farAlpha);
        }
        """;

    private Shader _stylizedShader;
    private Material _stylizedMaterial;
    private int _styTimeLoc = -1;
    private int _styWindLoc = -1;
    private int _styShLoc = -1;
    private int _stySunDirLoc = -1;
    private int _stySunColLoc = -1;
    private int _styCamPosLoc = -1;
    private int _styFogColLoc = -1;
    private int _styFogRangeLoc = -1;
    private int _styGroundYLoc = -1;
    private int _styMetallicLoc = -1;
    private int _styEmissiveLoc = -1;
    private int _styDesatLoc = -1;
    private int _styShadowTintLoc = -1;
    private int _styRimInkLoc = -1;
    private int _styInkColLoc = -1;
    private int _styWaveOriginLoc = -1;
    private int _styWaveRadiusLoc = -1;
    private int _styWaveSoftLoc = -1;

    private Shader _outlineShader;
    private Material _outlineMaterial;
    private int _outTimeLoc = -1;
    private int _outWindLoc = -1;
    private int _outCamPosLoc = -1;
    private int _outWidthLoc = -1;
    private int _outInkColLoc = -1;
    private int _outFogColLoc = -1;
    private int _outFogRangeLoc = -1;

    private Shader _oceanShader;
    private Material _oceanMaterial;
    private int _ocTimeLoc = -1;
    private int _ocOctavesLoc = -1;
    private int _ocSunDirLoc = -1;
    private int _ocCamPosLoc = -1;
    private int _ocAnchorsLoc = -1;
    private int _ocReflLoc = -1;
    private int _ocSkyLoc = -1;
    private int _ocDeepLoc = -1;
    private int _ocShallowLoc = -1;

    private readonly Vector3[] _shScratch = new Vector3[SphericalHarmonicsL2.CoefficientCount];
    private readonly Vector4[] _anchorScratch = new Vector4[5];
    private Vector3 _lastCamPos;
    private Vector4 _lastFogColor;
    private Vector2 _lastFogRange = new(14f, 45f);
    private float _lastTime;
    private float _lastWindStrength;
    private Vector3 _lastInkColor = PindoramaPalette.InkCoastalIndigo.ToNormalized();
    private bool _disposed;

    public static Stylized3DShaderLibrary? Active { get; internal set; }

    public bool IsStylizedReady => !_disposed && Raylib.IsShaderValid(_stylizedShader) && _styShLoc >= 0;
    public bool IsOutlineReady => !_disposed && Raylib.IsShaderValid(_outlineShader) && _outWidthLoc >= 0;
    public bool IsOceanReady => !_disposed && Raylib.IsShaderValid(_oceanShader) && _ocTimeLoc >= 0;
    public Material StylizedMaterial => _stylizedMaterial;
    public Material OutlineMaterial => _outlineMaterial;
    public Material OceanMaterial => _oceanMaterial;

    public void Load()
    {
        if (_disposed) return;

        try
        {
            _stylizedMaterial = Raylib.LoadMaterialDefault();
            _stylizedShader = Raylib.LoadShaderFromMemory(StylizedVertexSource, StylizedFragmentSource);
            if (Raylib.IsShaderValid(_stylizedShader))
            {
                _styTimeLoc = Raylib.GetShaderLocation(_stylizedShader, "uTime");
                _styWindLoc = Raylib.GetShaderLocation(_stylizedShader, "uWindStrength");
                _styShLoc = Raylib.GetShaderLocation(_stylizedShader, "uSh");
                _stySunDirLoc = Raylib.GetShaderLocation(_stylizedShader, "uSunDir");
                _stySunColLoc = Raylib.GetShaderLocation(_stylizedShader, "uSunColor");
                _styCamPosLoc = Raylib.GetShaderLocation(_stylizedShader, "uCamPos");
                _styFogColLoc = Raylib.GetShaderLocation(_stylizedShader, "uFogColor");
                _styFogRangeLoc = Raylib.GetShaderLocation(_stylizedShader, "uFogRange");
                _styGroundYLoc = Raylib.GetShaderLocation(_stylizedShader, "uGroundY");
                _styMetallicLoc = Raylib.GetShaderLocation(_stylizedShader, "uMetallic");
                _styEmissiveLoc = Raylib.GetShaderLocation(_stylizedShader, "uEmissiveBoost");
                _styDesatLoc = Raylib.GetShaderLocation(_stylizedShader, "uDesaturate");
                _styShadowTintLoc = Raylib.GetShaderLocation(_stylizedShader, "uShadowTint");
                _styRimInkLoc = Raylib.GetShaderLocation(_stylizedShader, "uRimInkStrength");
                _styInkColLoc = Raylib.GetShaderLocation(_stylizedShader, "uInkColor");
                _styWaveOriginLoc = Raylib.GetShaderLocation(_stylizedShader, "uColorWaveOrigin");
                _styWaveRadiusLoc = Raylib.GetShaderLocation(_stylizedShader, "uColorWaveRadius");
                _styWaveSoftLoc = Raylib.GetShaderLocation(_stylizedShader, "uWaveSoftness");
                _stylizedMaterial.Shader = _stylizedShader;
            }
        }
        catch
        {
            _stylizedShader = default;
        }

        try
        {
            _outlineMaterial = Raylib.LoadMaterialDefault();
            _outlineShader = Raylib.LoadShaderFromMemory(InkOutlineVertexSource, InkOutlineFragmentSource);
            if (Raylib.IsShaderValid(_outlineShader))
            {
                _outTimeLoc = Raylib.GetShaderLocation(_outlineShader, "uTime");
                _outWindLoc = Raylib.GetShaderLocation(_outlineShader, "uWindStrength");
                _outCamPosLoc = Raylib.GetShaderLocation(_outlineShader, "uCamPos");
                _outWidthLoc = Raylib.GetShaderLocation(_outlineShader, "uOutlineWidth");
                _outInkColLoc = Raylib.GetShaderLocation(_outlineShader, "uInkColor");
                _outFogColLoc = Raylib.GetShaderLocation(_outlineShader, "uFogColor");
                _outFogRangeLoc = Raylib.GetShaderLocation(_outlineShader, "uFogRange");
                _outlineMaterial.Shader = _outlineShader;
            }
        }
        catch
        {
            _outlineShader = default;
        }

        try
        {
            _oceanMaterial = Raylib.LoadMaterialDefault();
            _oceanShader = Raylib.LoadShaderFromMemory(GerstnerOceanVertexSource, GerstnerOceanFragmentSource);
            if (Raylib.IsShaderValid(_oceanShader))
            {
                _ocTimeLoc = Raylib.GetShaderLocation(_oceanShader, "uTime");
                _ocOctavesLoc = Raylib.GetShaderLocation(_oceanShader, "uOctaves");
                _ocSunDirLoc = Raylib.GetShaderLocation(_oceanShader, "uSunDir");
                _ocCamPosLoc = Raylib.GetShaderLocation(_oceanShader, "uCamPos");
                _ocAnchorsLoc = Raylib.GetShaderLocation(_oceanShader, "uIslandAnchors");
                _ocReflLoc = Raylib.GetShaderLocation(_oceanShader, "uWaterReflections");
                _ocSkyLoc = Raylib.GetShaderLocation(_oceanShader, "uSkyHorizonColor");
                _ocDeepLoc = Raylib.GetShaderLocation(_oceanShader, "uDeepColor");
                _ocShallowLoc = Raylib.GetShaderLocation(_oceanShader, "uShallowColor");
                _oceanMaterial.Shader = _oceanShader;
            }
        }
        catch
        {
            _oceanShader = default;
        }
    }

    /// <summary>
    /// Updates all uniforms for the Gouache-Toon 3-Band + SH L2 + GPU Wind + optional Borrão Cinzento Color Wave shader
    /// (zero heap allocations).
    /// </summary>
    public void ConfigureStylizedPass(
        SphericalHarmonicsL2 shProbe,
        float time,
        Vector3 cameraPos,
        Vector3 sunDir,
        Vector3 sunColor,
        Vector4 fogColor,
        Vector2 fogRange,
        float groundY,
        float windStrength = 0.085f,
        float metallic = 0f,
        float emissiveBoost = 0f,
        float desaturate = 0f,
        Vector3? shadowTint = null,
        float rimInkStrength = 0f,
        Vector3? inkColor = null,
        Vector3? colorWaveOrigin = null,
        float colorWaveRadius = 0f,
        float colorWaveSoftness = 1.8f)
    {
        if (!IsStylizedReady) return;

        var coeffs = shProbe.Coefficients;
        for (var i = 0; i < SphericalHarmonicsL2.CoefficientCount; i++)
            _shScratch[i] = Sanitize(coeffs[i]);

        _lastTime = SafeFloat(time, 0f);
        _lastWindStrength = Math.Clamp(SafeFloat(windStrength, 0f), 0f, 0.35f);
        _lastCamPos = Sanitize(cameraPos);
        _lastFogColor = Sanitize(fogColor);
        _lastFogRange = new Vector2(SafeFloat(fogRange.X, 14f), MathF.Max(SafeFloat(fogRange.Y, 45f), SafeFloat(fogRange.X, 14f) + 1f));
        _lastInkColor = Sanitize(inkColor ?? PindoramaPalette.InkCoastalIndigo.ToNormalized());

        var sTint = Sanitize(shadowTint ?? new Vector3(0.32f, 0.48f, 0.66f));
        var waveOrigin = Sanitize(colorWaveOrigin ?? Vector3.Zero);

        Raylib.SetShaderValue(_stylizedShader, _styTimeLoc, _lastTime, ShaderUniformDataType.Float);
        Raylib.SetShaderValue(_stylizedShader, _styWindLoc, _lastWindStrength, ShaderUniformDataType.Float);
        Raylib.SetShaderValueV(_stylizedShader, _styShLoc, _shScratch.AsSpan(), ShaderUniformDataType.Vec3, SphericalHarmonicsL2.CoefficientCount);
        Raylib.SetShaderValue(_stylizedShader, _stySunDirLoc, SafeNormal(sunDir), ShaderUniformDataType.Vec3);
        Raylib.SetShaderValue(_stylizedShader, _stySunColLoc, Sanitize(sunColor), ShaderUniformDataType.Vec3);
        Raylib.SetShaderValue(_stylizedShader, _styCamPosLoc, _lastCamPos, ShaderUniformDataType.Vec3);
        Raylib.SetShaderValue(_stylizedShader, _styFogColLoc, _lastFogColor, ShaderUniformDataType.Vec4);
        Raylib.SetShaderValue(_stylizedShader, _styFogRangeLoc, _lastFogRange, ShaderUniformDataType.Vec2);
        Raylib.SetShaderValue(_stylizedShader, _styGroundYLoc, SafeFloat(groundY, -0.38f), ShaderUniformDataType.Float);
        Raylib.SetShaderValue(_stylizedShader, _styMetallicLoc, Math.Clamp(SafeFloat(metallic, 0f), 0f, 1f), ShaderUniformDataType.Float);
        Raylib.SetShaderValue(_stylizedShader, _styEmissiveLoc, Math.Clamp(SafeFloat(emissiveBoost, 0f), 0f, 1.5f), ShaderUniformDataType.Float);
        Raylib.SetShaderValue(_stylizedShader, _styDesatLoc, Math.Clamp(SafeFloat(desaturate, 0f), 0f, 0.9f), ShaderUniformDataType.Float);
        if (_styShadowTintLoc >= 0) Raylib.SetShaderValue(_stylizedShader, _styShadowTintLoc, sTint, ShaderUniformDataType.Vec3);
        if (_styRimInkLoc >= 0) Raylib.SetShaderValue(_stylizedShader, _styRimInkLoc, Math.Clamp(SafeFloat(rimInkStrength, 0f), 0f, 0.85f), ShaderUniformDataType.Float);
        if (_styInkColLoc >= 0) Raylib.SetShaderValue(_stylizedShader, _styInkColLoc, _lastInkColor, ShaderUniformDataType.Vec3);
        if (_styWaveOriginLoc >= 0) Raylib.SetShaderValue(_stylizedShader, _styWaveOriginLoc, waveOrigin, ShaderUniformDataType.Vec3);
        if (_styWaveRadiusLoc >= 0) Raylib.SetShaderValue(_stylizedShader, _styWaveRadiusLoc, MathF.Max(0f, SafeFloat(colorWaveRadius, 0f)), ShaderUniformDataType.Float);
        if (_styWaveSoftLoc >= 0) Raylib.SetShaderValue(_stylizedShader, _styWaveSoftLoc, Math.Clamp(SafeFloat(colorWaveSoftness, 1.8f), 0.25f, 12f), ShaderUniformDataType.Float);
    }

    /// <summary>
    /// Draws a 3D mesh with the unified Gouache-Toon shader and optional Inverted-Hull Cartoon Ink-Outline pass
    /// (<c>GL_FRONT</c> culling). Restores back-face culling cleanly in <c>finally</c>.
    /// </summary>
    public int DrawMeshToonInk(Mesh mesh, Matrix4x4 transform, bool enableInvertedHullOutline, float outlineWidth = 1.0f)
    {
        var drawCalls = 0;

        if (enableInvertedHullOutline && IsOutlineReady && outlineWidth > 0.01f)
        {
            Raylib.SetShaderValue(_outlineShader, _outTimeLoc, _lastTime, ShaderUniformDataType.Float);
            Raylib.SetShaderValue(_outlineShader, _outWindLoc, _lastWindStrength, ShaderUniformDataType.Float);
            Raylib.SetShaderValue(_outlineShader, _outCamPosLoc, _lastCamPos, ShaderUniformDataType.Vec3);
            Raylib.SetShaderValue(_outlineShader, _outWidthLoc, Math.Clamp(SafeFloat(outlineWidth, 1f), 0f, 3f), ShaderUniformDataType.Float);
            Raylib.SetShaderValue(_outlineShader, _outInkColLoc, _lastInkColor, ShaderUniformDataType.Vec3);
            Raylib.SetShaderValue(_outlineShader, _outFogColLoc, _lastFogColor, ShaderUniformDataType.Vec4);
            Raylib.SetShaderValue(_outlineShader, _outFogRangeLoc, _lastFogRange, ShaderUniformDataType.Vec2);

            Rlgl.EnableBackfaceCulling();
            Rlgl.SetCullFace(RlCullFaceFront);
            try
            {
                Raylib.DrawMesh(mesh, _outlineMaterial, transform);
                drawCalls++;
            }
            finally
            {
                Rlgl.SetCullFace(RlCullFaceBack);
            }
        }

        Raylib.DrawMesh(mesh, _stylizedMaterial, transform);
        drawCalls++;
        return drawCalls;
    }

    /// <summary>Updates all Gerstner Ocean shader uniforms matched 1:1 with <see cref="GerstnerOceanMath"/> (zero allocations).</summary>
    public void ConfigureOceanPass(
        float time,
        int activeOctaves,
        Vector3 cameraPos,
        Vector3 sunDir,
        ReadOnlySpan<Vector3> islandAnchors,
        bool waterReflections,
        Vector3 skyHorizonColor,
        Vector3 deepColor,
        Vector3 shallowColor)
    {
        if (!IsOceanReady) return;

        var count = Math.Min(5, islandAnchors.Length);
        for (var i = 0; i < 5; i++)
        {
            var a = i < count ? Sanitize(islandAnchors[i]) : new Vector3(100f, 0f, 100f);
            _anchorScratch[i] = new Vector4(a.X, a.Y, a.Z, 1.88f);
        }

        Raylib.SetShaderValue(_oceanShader, _ocTimeLoc, SafeFloat(time, 0f), ShaderUniformDataType.Float);
        Raylib.SetShaderValue(_oceanShader, _ocOctavesLoc, Math.Clamp(activeOctaves, 0, 4), ShaderUniformDataType.Int);
        Raylib.SetShaderValue(_oceanShader, _ocSunDirLoc, SafeNormal(sunDir), ShaderUniformDataType.Vec3);
        Raylib.SetShaderValue(_oceanShader, _ocCamPosLoc, Sanitize(cameraPos), ShaderUniformDataType.Vec3);
        Raylib.SetShaderValueV(_oceanShader, _ocAnchorsLoc, _anchorScratch.AsSpan(), ShaderUniformDataType.Vec4, 5);
        Raylib.SetShaderValue(_oceanShader, _ocReflLoc, waterReflections ? 1f : 0f, ShaderUniformDataType.Float);
        Raylib.SetShaderValue(_oceanShader, _ocSkyLoc, Sanitize(skyHorizonColor), ShaderUniformDataType.Vec3);
        Raylib.SetShaderValue(_oceanShader, _ocDeepLoc, Sanitize(deepColor), ShaderUniformDataType.Vec3);
        Raylib.SetShaderValue(_oceanShader, _ocShallowLoc, Sanitize(shallowColor), ShaderUniformDataType.Vec3);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (ReferenceEquals(Active, this))
            Active = null;

        if (Raylib.IsShaderValid(_stylizedShader))
            Raylib.UnloadShader(_stylizedShader);
        if (Raylib.IsShaderValid(_outlineShader))
            Raylib.UnloadShader(_outlineShader);
        if (Raylib.IsShaderValid(_oceanShader))
            Raylib.UnloadShader(_oceanShader);

        _stylizedShader = default;
        _outlineShader = default;
        _oceanShader = default;
    }

    private static float SafeFloat(float v, float fallback) => float.IsFinite(v) ? v : fallback;

    private static Vector3 Sanitize(Vector3 v) => new(
        float.IsFinite(v.X) ? v.X : 0f,
        float.IsFinite(v.Y) ? v.Y : 0f,
        float.IsFinite(v.Z) ? v.Z : 0f);

    private static Vector4 Sanitize(Vector4 v) => new(
        float.IsFinite(v.X) ? v.X : 0f,
        float.IsFinite(v.Y) ? v.Y : 0f,
        float.IsFinite(v.Z) ? v.Z : 0f,
        float.IsFinite(v.W) ? v.W : 0f);

    private static Vector3 SafeNormal(Vector3 v)
    {
        var s = Sanitize(v);
        var lenSq = s.LengthSquared();
        return lenSq > 1e-8f ? s / MathF.Sqrt(lenSq) : Vector3.UnitY;
    }
}
