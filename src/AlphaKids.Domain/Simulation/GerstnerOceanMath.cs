using System.Numerics;

namespace AlphaKids.Domain.Simulation;

/// <summary>One directional Gerstner trochoidal ocean wave component.</summary>
public readonly record struct GerstnerWaveComponent(
    float DirX,
    float DirZ,
    float Amplitude,
    float WaveNumber,
    float PhaseSpeed,
    float Steepness);

/// <summary>
/// Deterministic 4-octave Gerstner ocean wave math shared 1:1 between CPU (floating buoys, sailboat pitch, leaping boto)
/// and the Stage 4 GLSL 330 Gerstner ocean vertex shader (MATH_AND_SYSTEMS_SPEC §5.3).
/// Automatically scales active octave count across Low (0), Medium (2), High (3), and Ultra (4).
/// </summary>
public static class GerstnerOceanMath
{
    public const float BaseSeaLevelY = -0.38f;

    public static readonly GerstnerWaveComponent[] Waves =
    [
        new(0.86f, 0.51f, 0.11f, 0.42f, 1.35f, 0.32f),
        new(-0.55f, 0.83f, 0.075f, 0.68f, 1.75f, 0.28f),
        new(0.28f, -0.96f, 0.045f, 1.08f, 2.25f, 0.24f),
        new(-0.92f, -0.39f, 0.028f, 1.55f, 2.80f, 0.20f),
    ];

    /// <summary>Evaluates displaced surface position and unit normal at world <c>(x, z)</c> with zero allocations.</summary>
    public static void Evaluate(float x, float z, float time, int activeOctaves, out Vector3 displacedPos, out Vector3 normal)
    {
        if (!float.IsFinite(x) || !float.IsFinite(z) || !float.IsFinite(time))
        {
            displacedPos = new Vector3(0f, BaseSeaLevelY, 0f);
            normal = Vector3.UnitY;
            return;
        }

        var count = Math.Clamp(activeOctaves, 0, Waves.Length);
        var px = x;
        var py = BaseSeaLevelY;
        var pz = z;

        var nx = 0f;
        var ny = 1f;
        var nz = 0f;

        for (var i = 0; i < count; i++)
        {
            var w = Waves[i];
            var phase = (w.WaveNumber * ((w.DirX * x) + (w.DirZ * z))) + (w.PhaseSpeed * time);
            var s = MathF.Sin(phase);
            var c = MathF.Cos(phase);
            var qa = w.Steepness * w.Amplitude;

            px += qa * w.DirX * c;
            py += w.Amplitude * s;
            pz += qa * w.DirZ * c;

            var wa = w.WaveNumber * w.Amplitude;
            nx -= w.DirX * wa * c;
            nz -= w.DirZ * wa * c;
            ny -= w.Steepness * wa * s;
        }

        displacedPos = new Vector3(px, py, pz);
        var n = new Vector3(nx, MathF.Max(0.15f, ny), nz);
        normal = Vector3.Normalize(n);
    }

    public static float EvaluateHeight(float x, float z, float time, int activeOctaves)
    {
        Evaluate(x, z, time, activeOctaves, out var p, out _);
        return p.Y;
    }

    /// <summary>Generates deterministic 2D Halton(2, 3) sub-pixel camera jitter in <c>[-0.5, 0.5]</c> for 3D-only TAA.</summary>
    public static Vector2 HaltonJitter23(int frameIndex)
    {
        var idx = (frameIndex & 15) + 1; // 16-sample low-discrepancy cycle
        return new Vector2(Halton(idx, 2) - 0.5f, Halton(idx, 3) - 0.5f);
    }

    private static float Halton(int index, int radix)
    {
        var f = 1f;
        var r = 0f;
        var i = index;
        while (i > 0)
        {
            f /= radix;
            r += f * (i % radix);
            i /= radix;
        }

        return r;
    }
}
