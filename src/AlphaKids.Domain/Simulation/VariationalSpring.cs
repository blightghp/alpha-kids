using System.Numerics;

namespace AlphaKids.Domain.Simulation;

/// <summary>
/// Unconditionally stable 1D midpoint variational spring integrator inspired by Dojo (arXiv:2203.00806v5, §III-D).
/// Preserves smooth harmonic energy without explicit-Euler explosion across variable frame rates (20–144 Hz).
/// </summary>
public struct VariationalSpring1D
{
    private float _prev;
    private float _current;
    private float _lastDt;

    public VariationalSpring1D(float initialValue, float frequencyHz = 6f, float dampingRatio = 0.72f)
    {
        _prev = initialValue;
        _current = initialValue;
        _lastDt = 1f / 60f;
        Target = initialValue;
        FrequencyHz = MathF.Max(0.1f, frequencyHz);
        DampingRatio = Math.Clamp(dampingRatio, 0.05f, 2.5f);
    }

    public float Value => _current;
    public float Target { get; set; }
    public float FrequencyHz { get; set; }
    public float DampingRatio { get; set; }

    public float Velocity => _lastDt > 1e-6f ? (_current - _prev) / _lastDt : 0f;

    public bool IsSettled(float epsilon = 0.001f) =>
        MathF.Abs(_current - Target) <= epsilon && MathF.Abs(Velocity) <= epsilon * 10f;

    public void Snap(float value)
    {
        _prev = value;
        _current = value;
        Target = value;
    }

    public void AddImpulse(float deltaVelocity, float dt = 1f / 60f)
    {
        var h = Math.Clamp(dt, 1f / 240f, 1f / 15f);
        _prev = _current - ((Velocity + deltaVelocity) * h);
        _lastDt = h;
    }

    /// <summary>Advances the variational spring by <paramref name="dt"/> seconds using stable implicit midpoint damping.</summary>
    public float Step(float dt)
    {
        var h = Math.Clamp(dt, 1f / 240f, 1f / 15f);
        // Rescale previous state when dt changes so implicit velocity remains continuous
        var vel = _lastDt > 1e-6f ? (_current - _prev) / _lastDt : 0f;
        var prevAdjusted = _current - (vel * h);

        var omega = 2f * MathF.PI * MathF.Max(0.1f, FrequencyHz);
        var z = Math.Clamp(DampingRatio, 0.05f, 2.5f);

        // Implicit variational recurrence: (p+ - 2p + p-)/h^2 + 2*z*w*(p+ - p-)/(2h) + w^2*(p+ - target) = 0
        var h2w2 = (h * h) * (omega * omega);
        var zwh = z * omega * h;
        var denom = 1f + zwh + h2w2;
        var next = ((2f * _current) - ((1f - zwh) * prevAdjusted) + (h2w2 * Target)) / denom;

        _prev = _current;
        _current = next;
        _lastDt = h;
        return _current;
    }
}

/// <summary>
/// Unconditionally stable 2D variational spring for tactile UI cards, hover parallax tilt, and mascot motion.
/// </summary>
public struct VariationalSpring2D
{
    private VariationalSpring1D _x;
    private VariationalSpring1D _y;

    public VariationalSpring2D(Vector2 initialValue, float frequencyHz = 6f, float dampingRatio = 0.72f)
    {
        _x = new VariationalSpring1D(initialValue.X, frequencyHz, dampingRatio);
        _y = new VariationalSpring1D(initialValue.Y, frequencyHz, dampingRatio);
    }

    public Vector2 Value => new(_x.Value, _y.Value);
    public Vector2 Velocity => new(_x.Velocity, _y.Velocity);

    public Vector2 Target
    {
        get => new(_x.Target, _y.Target);
        set
        {
            _x.Target = value.X;
            _y.Target = value.Y;
        }
    }

    public void Snap(Vector2 value)
    {
        _x.Snap(value.X);
        _y.Snap(value.Y);
    }

    public void AddImpulse(Vector2 deltaVelocity, float dt = 1f / 60f)
    {
        _x.AddImpulse(deltaVelocity.X, dt);
        _y.AddImpulse(deltaVelocity.Y, dt);
    }

    public Vector2 Step(float dt) => new(_x.Step(dt), _y.Step(dt));
}
