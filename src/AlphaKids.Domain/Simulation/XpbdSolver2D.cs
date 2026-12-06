using System.Numerics;

namespace AlphaKids.Domain.Simulation;

/// <summary>
/// Extended Position Based Dynamics (XPBD) 2D solver with physical compliance <c>α̃ = α / h²</c> and
/// 4 sub-steps × 1 iteration per sub-step (Macklin, Müller &amp; Chentanez, MIG 2016; Müller et al., SCA 2020;
/// ADR-0010 / Pillar 3.3).
/// <para>
/// Uses contiguous pre-allocated Structure-of-Arrays (SoA) buffers for strictly <b>0 bytes/frame GC allocation</b>,
/// unconditionally stable under variable framerates. Powers festive Arraial bunting ropes, swaying suspension
/// bridges on island stage maps, and elastic balloon strings.
/// </para>
/// </summary>
public sealed class XpbdSolver2D
{
    public const int DefaultSubSteps = 4;

    private readonly float[] _posX;
    private readonly float[] _posY;
    private readonly float[] _prevX;
    private readonly float[] _prevY;
    private readonly float[] _velX;
    private readonly float[] _velY;
    private readonly float[] _invMass;

    private readonly int[] _cA;
    private readonly int[] _cB;
    private readonly float[] _cRestLen;
    private readonly float[] _cCompliance;
    private readonly float[] _cLambda;

    public XpbdSolver2D(int maxParticles = 256, int maxConstraints = 256)
    {
        MaxParticles = Math.Clamp(maxParticles, 4, 2048);
        MaxConstraints = Math.Clamp(maxConstraints, 4, 4096);

        _posX = new float[MaxParticles];
        _posY = new float[MaxParticles];
        _prevX = new float[MaxParticles];
        _prevY = new float[MaxParticles];
        _velX = new float[MaxParticles];
        _velY = new float[MaxParticles];
        _invMass = new float[MaxParticles];

        _cA = new int[MaxConstraints];
        _cB = new int[MaxConstraints];
        _cRestLen = new float[MaxConstraints];
        _cCompliance = new float[MaxConstraints];
        _cLambda = new float[MaxConstraints];
    }

    public int MaxParticles { get; }
    public int MaxConstraints { get; }
    public int ParticleCount { get; private set; }
    public int ConstraintCount { get; private set; }

    public ReadOnlySpan<float> PosX => _posX.AsSpan(0, ParticleCount);
    public ReadOnlySpan<float> PosY => _posY.AsSpan(0, ParticleCount);

    public void Clear()
    {
        ParticleCount = 0;
        ConstraintCount = 0;
    }

    /// <summary>Adds a particle to the fixed SoA pool (<c>invMass = 0</c> pins the particle). Returns index or -1 if full/invalid.</summary>
    public int AddParticle(float x, float y, float invMass = 1f)
    {
        if (ParticleCount >= MaxParticles || !float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(invMass) || invMass < 0f)
            return -1;

        var idx = ParticleCount++;
        _posX[idx] = x;
        _posY[idx] = y;
        _prevX[idx] = x;
        _prevY[idx] = y;
        _velX[idx] = 0f;
        _velY[idx] = 0f;
        _invMass[idx] = invMass;
        return idx;
    }

    /// <summary>Moves a pinned anchor particle (e.g., top of a floating balloon string).</summary>
    public void SetParticlePosition(int index, float x, float y)
    {
        if ((uint)index >= (uint)ParticleCount || !float.IsFinite(x) || !float.IsFinite(y))
            return;

        _posX[index] = x;
        _posY[index] = y;
        _prevX[index] = x;
        _prevY[index] = y;
        _velX[index] = 0f;
        _velY[index] = 0f;
    }

    public Vector2 GetPosition(int index)
    {
        if ((uint)index >= (uint)ParticleCount)
            throw new ArgumentOutOfRangeException(nameof(index), index, $"Particle index must be in [0, {ParticleCount}).");
        return new Vector2(_posX[index], _posY[index]);
    }

    /// <summary>Adds a compliant distance constraint between particles <paramref name="a"/> and <paramref name="b"/>.</summary>
    public int AddDistanceConstraint(int a, int b, float restLength, float compliance = 0.0002f)
    {
        if (ConstraintCount >= MaxConstraints
            || (uint)a >= (uint)ParticleCount
            || (uint)b >= (uint)ParticleCount
            || a == b
            || !float.IsFinite(restLength) || restLength <= 0f
            || !float.IsFinite(compliance) || compliance < 0f)
            return -1;

        var idx = ConstraintCount++;
        _cA[idx] = a;
        _cB[idx] = b;
        _cRestLen[idx] = restLength;
        _cCompliance[idx] = compliance;
        _cLambda[idx] = 0f;
        return idx;
    }

    /// <summary>Applies a gentle radial breeze or pointer/avatar push to nearby free particles.</summary>
    public void ApplyRadialPush(Vector2 center, float radius, Vector2 impulseVelocity)
    {
        if (!float.IsFinite(center.X) || !float.IsFinite(center.Y)
            || !float.IsFinite(radius) || radius <= 0.1f
            || !float.IsFinite(impulseVelocity.X) || !float.IsFinite(impulseVelocity.Y))
            return;

        var rSq = radius * radius;
        for (var i = 0; i < ParticleCount; i++)
        {
            if (_invMass[i] <= 0f) continue;
            var dx = _posX[i] - center.X;
            var dy = _posY[i] - center.Y;
            var dSq = (dx * dx) + (dy * dy);
            if (dSq >= rSq) continue;

            var falloff = 1f - (MathF.Sqrt(dSq) / radius);
            _velX[i] += impulseVelocity.X * falloff;
            _velY[i] += impulseVelocity.Y * falloff;
        }
    }

    /// <summary>
    /// Advances the XPBD solver over <paramref name="dt"/> using <paramref name="subSteps"/> small sub-steps
    /// (default 4 sub-steps × 1 iteration — Müller et al. 2020). Strictly 0 bytes allocated.
    /// </summary>
    public void Step(
        float dt,
        Vector2 gravity,
        Vector2 windAcceleration,
        float damping = 1.6f,
        int subSteps = DefaultSubSteps)
    {
        if (ParticleCount == 0 || !float.IsFinite(dt) || dt <= 0f)
            return;

        var clampedDt = Math.Clamp(dt, 1f / 240f, 1f / 20f);
        var steps = Math.Clamp(subSteps, 1, 8);
        var h = clampedDt / steps;
        var invH = 1f / h;
        var invH2 = invH * invH;
        var dampFactor = MathF.Max(0f, 1f - (Math.Clamp(damping, 0f, 12f) * h));

        var gx = float.IsFinite(gravity.X) ? gravity.X : 0f;
        var gy = float.IsFinite(gravity.Y) ? gravity.Y : 0f;
        var wx = float.IsFinite(windAcceleration.X) ? windAcceleration.X : 0f;
        var wy = float.IsFinite(windAcceleration.Y) ? windAcceleration.Y : 0f;

        for (var s = 0; s < steps; s++)
        {
            // 1. Predict positions under external forces
            for (var i = 0; i < ParticleCount; i++)
            {
                var w = _invMass[i];
                if (w <= 0f) continue;

                _prevX[i] = _posX[i];
                _prevY[i] = _posY[i];

                _velX[i] = (_velX[i] + ((gx + wx) * h)) * dampFactor;
                _velY[i] = (_velY[i] + ((gy + wy) * h)) * dampFactor;

                _posX[i] += _velX[i] * h;
                _posY[i] += _velY[i] * h;
            }

            // 2. Reset Lagrange multipliers & project distance constraints with compliance α̃ = α / h²
            for (var c = 0; c < ConstraintCount; c++)
            {
                _cLambda[c] = 0f;
                var ia = _cA[c];
                var ib = _cB[c];
                var wa = _invMass[ia];
                var wb = _invMass[ib];
                var wSum = wa + wb;
                if (wSum <= 0f) continue;

                var dx = _posX[ib] - _posX[ia];
                var dy = _posY[ib] - _posY[ia];
                var dist = MathF.Sqrt((dx * dx) + (dy * dy));
                if (dist < 1e-6f) continue;

                var err = dist - _cRestLen[c]; // C(x) = |x_b - x_a| - L_0
                var alphaTilde = _cCompliance[c] * invH2;
                var dLambda = (-err - (alphaTilde * _cLambda[c])) / (wSum + alphaTilde);
                _cLambda[c] += dLambda;

                var invDist = 1f / dist;
                var nx = dx * invDist;
                var ny = dy * invDist;

                if (wa > 0f)
                {
                    _posX[ia] -= wa * dLambda * nx;
                    _posY[ia] -= wa * dLambda * ny;
                }

                if (wb > 0f)
                {
                    _posX[ib] += wb * dLambda * nx;
                    _posY[ib] += wb * dLambda * ny;
                }
            }

            // 3. Derive velocities from projected positions (XPBD velocity update)
            for (var i = 0; i < ParticleCount; i++)
            {
                if (_invMass[i] <= 0f) continue;
                _velX[i] = (_posX[i] - _prevX[i]) * invH;
                _velY[i] = (_posY[i] - _prevY[i]) * invH;
            }
        }
    }

    /// <summary>Helper that creates a rope/bunting/bridge chain pinned at both endpoints.</summary>
    public int BuildPinnedChain(Vector2 start, Vector2 end, int segments, float sagFactor = 1.04f, float compliance = 0.00015f)
    {
        if (!float.IsFinite(start.X) || !float.IsFinite(start.Y)
            || !float.IsFinite(end.X) || !float.IsFinite(end.Y)
            || !float.IsFinite(sagFactor)
            || !float.IsFinite(compliance) || compliance < 0f)
            return -1;

        var segs = Math.Clamp(segments, 2, 32);
        // Atomic pool-capacity check so we never leave half-constructed orphan chains (SEC-21)
        if (ParticleCount + segs + 1 > MaxParticles || ConstraintCount + segs > MaxConstraints)
            return -1;

        var firstIdx = ParticleCount;
        var dist = Vector2.Distance(start, end);
        if (dist < 1e-3f)
            return -1;

        var restStep = (dist / segs) * Math.Clamp(sagFactor, 1.0f, 1.35f);

        for (var i = 0; i <= segs; i++)
        {
            var t = (float)i / segs;
            var p = Vector2.Lerp(start, end, t);
            // Gentle initial catenary dip so the chain starts relaxed
            p.Y += MathF.Sin(t * MathF.PI) * restStep * 0.45f;
            var invM = (i == 0 || i == segs) ? 0f : 1f;
            var idx = AddParticle(p.X, p.Y, invM);
            if (idx < 0) return -1;

            if (i > 0)
                AddDistanceConstraint(idx - 1, idx, restStep, compliance);
        }

        return firstIdx;
    }
}
