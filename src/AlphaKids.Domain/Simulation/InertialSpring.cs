using System.Numerics;

namespace AlphaKids.Domain.Simulation;

/// <summary>
/// Closed-form Critically Damped Spring Inertializer (Bollo, GDC 2016/2018; Holden, 2020; ADR-0010 / Pillar 3.1).
/// Transitions instantaneously to a new target pose/animation while decaying the residual offset and velocity
/// analytically with exact <c>C1</c> continuity in O(1) time and zero heap allocations:
/// <code>Δx(t) = exp(-ω·t) · (Δx0 + (Δv0 + ω·Δx0)·t),  ω = 2 / τ_half</code>
/// </summary>
public struct InertialSpring1D
{
    private float _offset;
    private float _velocity;
    private float _omega;

    public InertialSpring1D(float halfLifeSeconds = 0.14f)
    {
        _offset = 0f;
        _velocity = 0f;
        _omega = ComputeOmega(halfLifeSeconds);
    }

    /// <summary>Current residual offset decaying smoothly toward 0.</summary>
    public readonly float Offset => _offset;

    /// <summary>Current residual velocity decaying smoothly toward 0.</summary>
    public readonly float Velocity => _velocity;

    /// <summary>True when residual offset and velocity are negligible.</summary>
    public readonly bool IsSettled => MathF.Abs(_offset) < 1e-4f && MathF.Abs(_velocity) < 1e-4f;

    /// <summary>
    /// Captures the discontinuity when switching from (<paramref name="oldValue"/>, <paramref name="oldVelocity"/>)
    /// to (<paramref name="newValue"/>, <paramref name="newVelocity"/>), ensuring exact <c>C1</c> continuity.
    /// </summary>
    public void TriggerTransition(
        float oldValue,
        float oldVelocity,
        float newValue,
        float newVelocity,
        float halfLifeSeconds = 0.14f)
    {
        if (!float.IsFinite(oldValue) || !float.IsFinite(oldVelocity)
            || !float.IsFinite(newValue) || !float.IsFinite(newVelocity)
            || !float.IsFinite(halfLifeSeconds))
        {
            Reset();
            return;
        }

        _offset = oldValue - newValue;
        _velocity = oldVelocity - newVelocity;
        _omega = ComputeOmega(halfLifeSeconds);
    }

    /// <summary>Adds an instantaneous offset/velocity impulse (e.g., gentle bounce or tap feedback).</summary>
    public void Impulse(float deltaOffset, float deltaVelocity, float halfLifeSeconds = 0.14f)
    {
        if (!float.IsFinite(deltaOffset) || !float.IsFinite(deltaVelocity) || !float.IsFinite(halfLifeSeconds))
            return;

        _offset += deltaOffset;
        _velocity += deltaVelocity;
        _omega = ComputeOmega(halfLifeSeconds);
    }

    /// <summary>Advances the closed-form critically damped decay over <paramref name="dt"/> seconds.</summary>
    public void Advance(float dt)
    {
        if (dt <= 0f || !float.IsFinite(dt) || IsSettled)
        {
            if (IsSettled)
            {
                _offset = 0f;
                _velocity = 0f;
            }

            return;
        }

        var w = _omega > 0f ? _omega : ComputeOmega(0.14f);
        var j1 = _velocity + (w * _offset);
        var exp = MathF.Exp(-w * dt);
        _offset = exp * (_offset + (j1 * dt));
        _velocity = exp * (_velocity - (j1 * w * dt));

        if (IsSettled)
        {
            _offset = 0f;
            _velocity = 0f;
        }
    }

    /// <summary>Evaluates the inertialized value for the active animation target.</summary>
    public readonly float Evaluate(float targetValue) => targetValue + _offset;

    public void Reset()
    {
        _offset = 0f;
        _velocity = 0f;
    }

    private static float ComputeOmega(float halfLifeSeconds)
    {
        // ln(2) / halfLife gives exact half-life decay; Holden's critically damped approximation uses ~2 / halfLife
        // for fast, snappy organic settling without overshoot.
        var tau = Math.Clamp(halfLifeSeconds, 0.02f, 2.0f);
        return 2.0f / tau;
    }
}

/// <summary>2D critically damped spring inertializer built from two independent <see cref="InertialSpring1D"/> axes.</summary>
public struct InertialSpring2D
{
    private InertialSpring1D _x;
    private InertialSpring1D _y;

    public InertialSpring2D(float halfLifeSeconds = 0.14f)
    {
        _x = new InertialSpring1D(halfLifeSeconds);
        _y = new InertialSpring1D(halfLifeSeconds);
    }

    public readonly Vector2 Offset => new(_x.Offset, _y.Offset);
    public readonly Vector2 Velocity => new(_x.Velocity, _y.Velocity);
    public readonly bool IsSettled => _x.IsSettled && _y.IsSettled;

    public void TriggerTransition(
        Vector2 oldValue,
        Vector2 oldVelocity,
        Vector2 newValue,
        Vector2 newVelocity,
        float halfLifeSeconds = 0.14f)
    {
        _x.TriggerTransition(oldValue.X, oldVelocity.X, newValue.X, newVelocity.X, halfLifeSeconds);
        _y.TriggerTransition(oldValue.Y, oldVelocity.Y, newValue.Y, newVelocity.Y, halfLifeSeconds);
    }

    public void Advance(float dt)
    {
        _x.Advance(dt);
        _y.Advance(dt);
    }

    public readonly Vector2 Evaluate(Vector2 targetValue) => new(_x.Evaluate(targetValue.X), _y.Evaluate(targetValue.Y));

    public void Reset()
    {
        _x.Reset();
        _y.Reset();
    }
}
