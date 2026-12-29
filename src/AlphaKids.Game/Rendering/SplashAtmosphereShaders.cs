using System.Numerics;
using AlphaKids.Domain.Graphics;
using AlphaKids.Game.Core;
using Raylib_cs;

namespace AlphaKids.Game.Rendering;

/// <summary>
/// Shaders GLSL 330 escalonáveis para os 6 wallpapers animados da Tela Inicial (Micro-Fase B.1 / T-GDD §2.1 &amp; §3.2):
/// <list type="bullet">
///   <item><b>Feixe Pulsante do Farol:</b> sprite aditivo simples (<c>LOW</c>) → cone duplo suave (<c>MÉDIO</c>) →
///         pixel shader volumétrico com poeira luminosa (<c>ALTO</c>) → volumétrico + bloom refinado (<c>MUITO ALTO</c>).</item>
///   <item><b>Ondas Costeiras em Loop:</b> faixas suaves em CPU (<c>LOW</c>) → ondulação leve (<c>MÉDIO</c>) →
///         ondas multi-harmônicas com espuma em loop e reflexo solar dourado (<c>ALTO</c>/<c>MUITO ALTO</c>).</item>
///   <item><b>Brisa nos Coqueiros:</b> oscilação harmônica determinística modulada por <see cref="GraphicsQualityProfile.MotionAmplitude"/>.</item>
/// </list>
/// 100% seguro em modo headless (sem janela OpenGL) e com fallback automático em drivers legados. Zero blocos <c>unsafe</c>.
/// </summary>
public sealed class SplashAtmosphereShaders : IDisposable
{
    private const string LighthouseBeamFragmentSource = """
        #version 330

        in vec2 fragTexCoord;
        in vec4 fragColor;

        uniform float uTime;
        uniform float uMotionAmp;
        uniform float uBloomStrength;
        uniform vec4 uBeamColor;

        out vec4 finalColor;

        float hash21(vec2 p)
        {
            p = fract(p * vec2(123.34, 456.21));
            p += dot(p, p + 45.32);
            return fract(p.x * p.y);
        }

        void main()
        {
            // fragTexCoord.x = 0 na lâmpada do farol -> 1 na ponta do feixe
            // fragTexCoord.y = 0.5 no eixo central do cone
            float x = clamp(fragTexCoord.x, 0.0, 1.0);
            float halfWidth = mix(0.055, 0.50, x);
            float dy = abs(fragTexCoord.y - 0.5) / max(halfWidth, 0.001);

            if (dy >= 1.05) discard;

            float radial = 1.0 - smoothstep(0.14, 1.0, dy);
            float coreBeam = 1.0 - smoothstep(0.0, 0.42, dy);
            float along = pow(max(0.0, 1.0 - x), 0.72) * smoothstep(0.0, 0.035, x);

            // Pulso calmo do farol (suavizado no Modo Conforto via uMotionAmp)
            float pulse = 0.86 + (0.14 * sin(uTime * 2.2) * uMotionAmp);

            // Raios internos suaves e poeira dourada flutuando dentro do cone
            float shaft = 0.86 + 0.14 * sin(dy * 9.0 - uTime * 1.4 * uMotionAmp);
            vec2 dustCell = floor(vec2(x * 20.0 - uTime * 0.45 * uMotionAmp, (fragTexCoord.y - 0.5) * 14.0));
            float dustSeed = hash21(dustCell);
            float dustTwinkle = (dustSeed > 0.82 && uMotionAmp > 0.01) ? (0.5 + 0.5 * sin(uTime * 3.8 + dustSeed * 25.0)) * radial * along * uMotionAmp : 0.0;

            float intensity = (radial * 0.58 + coreBeam * 0.48) * along * pulse * shaft;
            intensity += dustTwinkle * 0.28;

            // Bloom refinado nas camadas MUITO ALTO (zero quando uBloomStrength == 0 ou Conforto)
            float bloomHalo = (1.0 - smoothstep(0.0, 1.05, dy)) * pow(max(0.0, 1.0 - x), 1.05) * uBloomStrength * 0.44;
            float alpha = clamp((intensity + bloomHalo) * uBeamColor.a * fragColor.a, 0.0, 0.94);
            if (alpha < 0.003) discard;

            vec3 rgb = mix(uBeamColor.rgb, vec3(1.0, 0.99, 0.92), coreBeam * 0.55 + dustTwinkle * 0.45);
            finalColor = vec4(rgb, alpha);
        }
        """;

    private const string CoastalWavesFragmentSource = """
        #version 330

        in vec2 fragTexCoord;
        in vec4 fragColor;

        uniform float uTime;
        uniform float uMotionAmp;
        uniform float uHarmonicLevel;
        uniform float uSunX;
        uniform vec4 uDeepColor;
        uniform vec4 uShallowColor;
        uniform vec4 uFoamColor;
        uniform vec4 uSunColor;

        out vec4 finalColor;

        void main()
        {
            vec2 uv = fragTexCoord;
            float depthT = clamp(uv.y, 0.0, 1.0);
            float t = uMotionAmp <= 0.001 ? 0.0 : uTime * max(0.25, uMotionAmp);

            // Gradiente de profundidade: mar profundo no horizonte -> turquesa raso na praia
            vec3 water = mix(uDeepColor.rgb, uShallowColor.rgb, smoothstep(0.0, 0.88, depthT));

            // Ondulações horizontais em loop contínuo (1 harmônico no MÉDIO, 3 no ALTO/MUITO ALTO)
            float w1 = sin(uv.x * 26.0 + depthT * 14.0 - t * 2.4);
            float w2 = uHarmonicLevel >= 1.5 ? sin(uv.x * 52.0 - depthT * 22.0 + t * 3.1) * 0.45 : 0.0;
            float w3 = uHarmonicLevel >= 2.5 ? sin(uv.x * 84.0 + depthT * 36.0 - t * 4.2) * 0.22 : 0.0;
            float wave = (w1 + w2 + w3) * 0.5 + 0.5;

            water = mix(water, uShallowColor.rgb * 1.14, wave * 0.16 * (1.0 - depthT * 0.35));

            // Trilha de reflexo solar dourado alinhada ao disco do sol
            float sunDist = abs(uv.x - uSunX);
            float shimmerSpread = mix(0.06, 0.22, depthT);
            float sunBand = exp(-(sunDist * sunDist) / max(0.001, shimmerSpread * shimmerSpread));
            float sparkle = smoothstep(0.56, 0.96, wave);
            water = mix(water, uSunColor.rgb, sunBand * (0.28 + 0.44 * sparkle) * (1.0 - depthT * 0.38));

            // 3 linhas de espuma costeira quebrando em loop contínuo na direção da areia
            float surfPhase = fract(depthT * 2.6 - t * 0.22);
            float ridge = 1.0 - smoothstep(0.0, 0.09, abs(surfPhase - 0.14 - 0.03 * sin(uv.x * 16.0 + t * 1.8)));
            float shoreFoam = smoothstep(0.84, 0.98, depthT + 0.035 * sin(uv.x * 19.0 - t * 2.1));
            float foamMask = clamp(ridge * smoothstep(0.22, 0.95, depthT) * 0.72 + shoreFoam * 0.92, 0.0, 1.0);

            vec3 rgb = mix(water, uFoamColor.rgb, foamMask);
            float edgeFade = 1.0 - smoothstep(0.95, 1.0, depthT);
            finalColor = vec4(rgb, uDeepColor.a * fragColor.a * max(edgeFade, shoreFoam * 0.85));
        }
        """;

    private Shader _beamShader;
    private Shader _wavesShader;
    private Texture2D _whitePixel;
    private bool _loaded;
    private bool _disposed;

    private int _beamTimeLoc = -1;
    private int _beamMotionLoc = -1;
    private int _beamBloomLoc = -1;
    private int _beamColorLoc = -1;

    private int _wavesTimeLoc = -1;
    private int _wavesMotionLoc = -1;
    private int _wavesHarmonicLoc = -1;
    private int _wavesSunXLoc = -1;
    private int _wavesDeepLoc = -1;
    private int _wavesShallowLoc = -1;
    private int _wavesFoamLoc = -1;
    private int _wavesSunColorLoc = -1;

    public bool IsBeamShaderReady { get; private set; }
    public bool IsWavesShaderReady { get; private set; }

    /// <summary>Telemetria do último quadro (para testes de escalabilidade nos 4 perfis).</summary>
    public LighthouseBeamMode LastBeamModeRendered { get; private set; }
    public ParallaxRenderMode LastWavesModeRendered { get; private set; }

    public void EnsureLoaded()
    {
        if (_loaded || _disposed || !Raylib.IsWindowReady())
            return;

        _loaded = true;

        var img = Raylib.GenImageColor(2, 2, Color.White);
        _whitePixel = Raylib.LoadTextureFromImage(img);
        Raylib.UnloadImage(img);

        try
        {
            _beamShader = Raylib.LoadShaderFromMemory(null, LighthouseBeamFragmentSource);
            if (_beamShader.Id != 0)
            {
                _beamTimeLoc = Raylib.GetShaderLocation(_beamShader, "uTime");
                _beamMotionLoc = Raylib.GetShaderLocation(_beamShader, "uMotionAmp");
                _beamBloomLoc = Raylib.GetShaderLocation(_beamShader, "uBloomStrength");
                _beamColorLoc = Raylib.GetShaderLocation(_beamShader, "uBeamColor");
                IsBeamShaderReady = _beamTimeLoc >= 0 && _beamColorLoc >= 0;
            }
        }
        catch
        {
            IsBeamShaderReady = false;
        }

        try
        {
            _wavesShader = Raylib.LoadShaderFromMemory(null, CoastalWavesFragmentSource);
            if (_wavesShader.Id != 0)
            {
                _wavesTimeLoc = Raylib.GetShaderLocation(_wavesShader, "uTime");
                _wavesMotionLoc = Raylib.GetShaderLocation(_wavesShader, "uMotionAmp");
                _wavesHarmonicLoc = Raylib.GetShaderLocation(_wavesShader, "uHarmonicLevel");
                _wavesSunXLoc = Raylib.GetShaderLocation(_wavesShader, "uSunX");
                _wavesDeepLoc = Raylib.GetShaderLocation(_wavesShader, "uDeepColor");
                _wavesShallowLoc = Raylib.GetShaderLocation(_wavesShader, "uShallowColor");
                _wavesFoamLoc = Raylib.GetShaderLocation(_wavesShader, "uFoamColor");
                _wavesSunColorLoc = Raylib.GetShaderLocation(_wavesShader, "uSunColor");
                IsWavesShaderReady = _wavesTimeLoc >= 0 && _wavesDeepLoc >= 0;
            }
        }
        catch
        {
            IsWavesShaderReady = false;
        }
    }

    /// <summary>Calcula o ângulo determinístico (radianos) de balanço das palmas/folhagem ao vento.</summary>
    public static float ComputePalmSwayRad(float time, float phase, float motionAmplitude)
    {
        var amp = Math.Clamp(motionAmplitude, 0f, 1f);
        var primary = MathF.Sin((time * 1.45f) + phase) * 0.055f;
        var gust = MathF.Sin((time * 2.85f) + (phase * 1.7f)) * 0.018f;
        return (primary + gust) * amp;
    }

    /// <summary>
    /// Desenha o feixe pulsante do Farol das Vogais respeitando exatamente o modo do perfil ativo:
    /// <c>LOW</c> = sprite aditivo simples, <c>MÉDIO</c> = duplo gradiente, <c>ALTO</c> = pixel shader volumétrico,
    /// <c>MUITO ALTO</c> = volumétrico + bloom refinado (respeitando Modo Conforto).
    /// </summary>
    public void DrawLighthouseBeam(
        Vector2 origin,
        float length,
        float halfSpreadPx,
        float baseAngleRad,
        Color beamColor,
        float time,
        GraphicsQualityProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        LastBeamModeRendered = profile.LighthouseBeam;
        if (!Raylib.IsWindowReady())
            return;

        EnsureLoaded();

        var amp = Math.Clamp(profile.MotionAmplitude, 0f, 1f);
        var sweepAngle = baseAngleRad + (MathF.Sin(time * 0.65f) * 0.09f * amp);
        var pulse = 0.85f + (0.15f * MathF.Sin(time * 2.2f) * amp);

        if (profile.LighthouseBeam is LighthouseBeamMode.VolumetricPixelShader or LighthouseBeamMode.VolumetricShaderWithBloom
            && IsBeamShaderReady
            && _whitePixel.Id != 0)
        {
            var bloom = profile.LighthouseBeam == LighthouseBeamMode.VolumetricShaderWithBloom && !profile.VisualComfortModeActive
                ? 1.0f
                : 0.0f;

            Raylib.SetShaderValue(_beamShader, _beamTimeLoc, time, ShaderUniformDataType.Float);
            Raylib.SetShaderValue(_beamShader, _beamMotionLoc, amp, ShaderUniformDataType.Float);
            Raylib.SetShaderValue(_beamShader, _beamBloomLoc, bloom, ShaderUniformDataType.Float);
            var colVec = ToVec4(beamColor, 0.72f);
            Raylib.SetShaderValue(_beamShader, _beamColorLoc, colVec, ShaderUniformDataType.Vec4);

            Raylib.BeginBlendMode(BlendMode.Additive);
            Raylib.BeginShaderMode(_beamShader);
            var src = new Rectangle(0f, 0f, _whitePixel.Width, _whitePixel.Height);
            var dst = new Rectangle(origin.X, origin.Y, length, halfSpreadPx * 2f);
            Raylib.DrawTexturePro(_whitePixel, src, dst, new Vector2(0f, halfSpreadPx), sweepAngle * (180f / MathF.PI), Color.White);
            Raylib.EndShaderMode();
            Raylib.EndBlendMode();
            return;
        }

        // Fallback escalável: LOW (sprite aditivo suave em camadas concêntricas) / MÉDIO (cone duplo suave)
        var dir = new Vector2(MathF.Cos(sweepAngle), MathF.Sin(sweepAngle));
        var perp = new Vector2(-dir.Y, dir.X);

        Raylib.BeginBlendMode(BlendMode.Additive);

        // Atenuação suave sem borda dura na ponta (3 cones curtos-para-longos)
        var farCenter = origin + (dir * (length * 0.92f));
        var midCenter = origin + (dir * (length * 0.65f));
        var nearCenter = origin + (dir * (length * 0.38f));

        Raylib.DrawTriangle(origin, farCenter + (perp * (halfSpreadPx * 0.90f)), farCenter - (perp * (halfSpreadPx * 0.90f)), beamColor.WithAlpha(0.11f * pulse));
        Raylib.DrawTriangle(origin, midCenter + (perp * (halfSpreadPx * 0.62f)), midCenter - (perp * (halfSpreadPx * 0.62f)), beamColor.WithAlpha(0.15f * pulse));

        if (profile.LighthouseBeam >= LighthouseBeamMode.DualAdditiveGradient)
        {
            Raylib.DrawTriangle(origin, nearCenter + (perp * (halfSpreadPx * 0.38f)), nearCenter - (perp * (halfSpreadPx * 0.38f)), Color.White.WithAlpha(0.24f * pulse));
            Raylib.DrawCircleGradient(origin, 48f, beamColor.WithAlpha(0.58f * pulse), beamColor.WithAlpha(0f));
        }
        else
        {
            Raylib.DrawCircleV(origin, 20f, beamColor.WithAlpha(0.45f * pulse));
        }

        Raylib.EndBlendMode();
    }

    /// <summary>
    /// Desenha o mar / rio com ondas costeiras em loop contínuo escalonado pelos 4 perfis:
    /// CPU leve no <c>LOW</c> → shader de brisa/ondas no <c>MÉDIO</c> → harmônico completo + espuma no <c>ALTO</c>/<c>MUITO ALTO</c>.
    /// </summary>
    public void DrawLoopingWater(
        Rectangle bounds,
        float sunNormalizedX,
        Color deepColor,
        Color shallowColor,
        Color foamColor,
        Color sunColor,
        float time,
        GraphicsQualityProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        LastWavesModeRendered = profile.ParallaxMode;
        if (!Raylib.IsWindowReady())
            return;

        EnsureLoaded();

        if (profile.ParallaxMode >= ParallaxRenderMode.FourLayerLightVertexShader
            && IsWavesShaderReady
            && _whitePixel.Id != 0)
        {
            var harmonic = profile.ParallaxMode switch
            {
                ParallaxRenderMode.FourLayerLightVertexShader => 1.0f,
                ParallaxRenderMode.FourLayerHarmonicWaves => 2.0f,
                _ => 3.0f,
            };

            Raylib.SetShaderValue(_wavesShader, _wavesTimeLoc, time, ShaderUniformDataType.Float);
            Raylib.SetShaderValue(_wavesShader, _wavesMotionLoc, Math.Clamp(profile.MotionAmplitude, 0f, 1f), ShaderUniformDataType.Float);
            Raylib.SetShaderValue(_wavesShader, _wavesHarmonicLoc, harmonic, ShaderUniformDataType.Float);
            Raylib.SetShaderValue(_wavesShader, _wavesSunXLoc, Math.Clamp(sunNormalizedX, 0.05f, 0.95f), ShaderUniformDataType.Float);
            Raylib.SetShaderValue(_wavesShader, _wavesDeepLoc, ToVec4(deepColor, 1f), ShaderUniformDataType.Vec4);
            Raylib.SetShaderValue(_wavesShader, _wavesShallowLoc, ToVec4(shallowColor, 1f), ShaderUniformDataType.Vec4);
            Raylib.SetShaderValue(_wavesShader, _wavesFoamLoc, ToVec4(foamColor, 1f), ShaderUniformDataType.Vec4);
            Raylib.SetShaderValue(_wavesShader, _wavesSunColorLoc, ToVec4(sunColor, 1f), ShaderUniformDataType.Vec4);

            Raylib.BeginShaderMode(_wavesShader);
            var src = new Rectangle(0f, 0f, _whitePixel.Width, _whitePixel.Height);
            Raylib.DrawTexturePro(_whitePixel, src, bounds, Vector2.Zero, 0f, Color.White);
            Raylib.EndShaderMode();
            return;
        }

        // Perfil LOW (0 shaders extras): gradiente de profundidade + reflexo solar + 3 faixas de espuma em loop CPU
        Raylib.DrawRectangleGradientV((int)bounds.X, (int)bounds.Y, (int)bounds.Width, (int)bounds.Height, deepColor, shallowColor);

        var sunX = bounds.X + (bounds.Width * Math.Clamp(sunNormalizedX, 0.05f, 0.95f));
        for (var i = 0; i < 6; i++)
        {
            var t = (i + 0.5f) / 6f;
            var y = bounds.Y + (bounds.Height * t * 0.72f);
            var w = (36f + (t * 95f)) * (0.85f + (0.15f * MathF.Sin((time * 2.1f) + i)));
            Raylib.DrawRectangleRounded(new Rectangle(sunX - (w * 0.5f), y, w, 5f), 0.5f, 4, sunColor.WithAlpha(0.32f * (1f - (t * 0.45f))));
        }

        var amp = Math.Clamp(profile.MotionAmplitude, 0f, 1f);
        for (var band = 0; band < 3; band++)
        {
            var phase = ((time * 0.20f * Math.Max(0.35f, amp)) + (band * 0.33f)) % 1f;
            var wy = bounds.Y + (bounds.Height * (0.40f + (phase * 0.56f)));
            var alpha = MathF.Sin(phase * MathF.PI) * 0.72f;
            var prev = new Vector2(bounds.X, wy);
            for (var x = bounds.X + 40f; x <= bounds.X + bounds.Width; x += 40f)
            {
                var cur = new Vector2(x, wy + (MathF.Sin((x * 0.025f) + (time * 2.2f) + band) * 4.5f * Math.Max(0.3f, amp)));
                Raylib.DrawLineEx(prev, cur, 3.2f, foamColor.WithAlpha(alpha));
                prev = cur;
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        if (!Raylib.IsWindowReady())
            return;

        if (_beamShader.Id != 0)
            Raylib.UnloadShader(_beamShader);
        if (_wavesShader.Id != 0)
            Raylib.UnloadShader(_wavesShader);
        if (_whitePixel.Id != 0)
            Raylib.UnloadTexture(_whitePixel);
    }

    private static Vector4 ToVec4(Color c, float alphaMult) =>
        new(c.R / 255f, c.G / 255f, c.B / 255f, (c.A / 255f) * alphaMult);
}
