using System.Numerics;

namespace AlphaKids.Domain.Simulation;

/// <summary>
/// Arc-length parameterized cubic Bézier path with a precomputed lookup table (LUT) for O(log M) inversion
/// of arc distance <c>s</c> to curve parameter <c>u</c> (MATH_AND_SYSTEMS_SPEC §2.4).
/// Enables constant-speed avatar walking and evenly spaced stepping stones on Super Mario World island stage maps (Stage 3)
/// as well as smooth organic illustration strokes (Stage 2).
/// </summary>
public sealed class CubicBezierPath2D
{
    public const int DefaultSamples = 64;

    private readonly float[] _arcLengths;

    public CubicBezierPath2D(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, int samples = DefaultSamples)
    {
        P0 = p0;
        P1 = p1;
        P2 = p2;
        P3 = p3;

        var count = Math.Clamp(samples, 8, 256);
        _arcLengths = new float[count + 1];
        _arcLengths[0] = 0f;

        var prev = P0;
        float accum = 0f;
        for (var i = 1; i <= count; i++)
        {
            var u = (float)i / count;
            var curr = Evaluate(u);
            accum += Vector2.Distance(prev, curr);
            _arcLengths[i] = accum;
            prev = curr;
        }

        TotalLength = accum;
    }

    public Vector2 P0 { get; }
    public Vector2 P1 { get; }
    public Vector2 P2 { get; }
    public Vector2 P3 { get; }
    public float TotalLength { get; }

    /// <summary>Evaluates position B(u) at curve parameter u in [0, 1].</summary>
    public Vector2 Evaluate(float u)
    {
        u = Math.Clamp(u, 0f, 1f);
        var inv = 1f - u;
        var inv2 = inv * inv;
        var u2 = u * u;
        return (inv2 * inv * P0)
            + (3f * inv2 * u * P1)
            + (3f * inv * u2 * P2)
            + (u2 * u * P3);
    }

    /// <summary>Evaluates the unit tangent vector B'(u) / ||B'(u)|| at parameter u in [0, 1].</summary>
    public Vector2 EvaluateTangent(float u)
    {
        u = Math.Clamp(u, 0f, 1f);
        var inv = 1f - u;
        var d = (3f * inv * inv * (P1 - P0))
            + (6f * inv * u * (P2 - P1))
            + (3f * u * u * (P3 - P2));

        var lenSq = d.LengthSquared();
        if (lenSq < 1e-8f)
        {
            var chord = P3 - P0;
            return chord.LengthSquared() > 1e-8f ? Vector2.Normalize(chord) : Vector2.UnitX;
        }

        return d / MathF.Sqrt(lenSq);
    }

    /// <summary>Inverts arc-length distance s in [0, TotalLength] to curve parameter u in [0, 1] in O(log M).</summary>
    public float DistanceToParameter(float distance)
    {
        if (TotalLength <= 1e-6f)
        {
            return 0f;
        }

        var target = Math.Clamp(distance, 0f, TotalLength);
        var lo = 0;
        var hi = _arcLengths.Length - 1;

        while (lo + 1 < hi)
        {
            var mid = (lo + hi) >> 1;
            if (_arcLengths[mid] <= target)
            {
                lo = mid;
            }
            else
            {
                hi = mid;
            }
        }

        var segLen = _arcLengths[hi] - _arcLengths[lo];
        var frac = segLen > 1e-6f ? (target - _arcLengths[lo]) / segLen : 0f;
        var maxIdx = (float)(_arcLengths.Length - 1);
        return Math.Clamp((lo + frac) / maxIdx, 0f, 1f);
    }

    /// <summary>Samples position and unit tangent at exact arc-length distance <paramref name="distance"/>.</summary>
    public void SampleByDistance(float distance, out Vector2 position, out Vector2 tangent)
    {
        var u = DistanceToParameter(distance);
        position = Evaluate(u);
        tangent = EvaluateTangent(u);
    }

    /// <summary>Samples position and unit tangent at normalized arc-length progress t in [0, 1] (constant linear speed).</summary>
    public void SampleUniform(float normalizedArcProgress, out Vector2 position, out Vector2 tangent)
    {
        SampleByDistance(Math.Clamp(normalizedArcProgress, 0f, 1f) * TotalLength, out position, out tangent);
    }

    /// <summary>Generates <paramref name="pointCount"/> points spaced at strictly equal arc-length intervals.</summary>
    public Vector2[] SampleUniformPoints(int pointCount)
    {
        var count = Math.Max(2, pointCount);
        var pts = new Vector2[count];
        for (var i = 0; i < count; i++)
        {
            var t = (float)i / (count - 1);
            SampleUniform(t, out pts[i], out _);
        }

        return pts;
    }
}
