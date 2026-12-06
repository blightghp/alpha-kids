using System.Numerics;

namespace AlphaKids.Domain.Simulation;

/// <summary>
/// Maximal-coordinate 3D rigid body implementing Dojo's variational integrator (arXiv:2203.00806v5, Eqs. 16–18)
/// with native unit-quaternion rotation and smooth contact complementarity parameterized by central-path <c>kappa</c>.
/// Designed for natural, jitter-free 20–144 Hz animation of 3D islands, hopping avatars, leaping boto, and treasure chests.
/// </summary>
public sealed class VariationalBody3D
{
    private Vector3 _prevPosition;
    private float _lastDt = 1f / 60f;

    public VariationalBody3D(
        Vector3 initialPosition,
        Quaternion? initialOrientation = null,
        float mass = 1f,
        float linearDamping = 0.08f,
        float angularDamping = 0.12f,
        float softnessKappa = 0.002f)
    {
        Position = initialPosition;
        _prevPosition = initialPosition;
        Orientation = Quaternion.Normalize(initialOrientation ?? Quaternion.Identity);
        Mass = MathF.Max(0.05f, mass);
        LinearDamping = Math.Clamp(linearDamping, 0f, 10f);
        AngularDamping = Math.Clamp(angularDamping, 0f, 10f);
        SoftnessKappa = MathF.Max(1e-6f, softnessKappa);
    }

    public Vector3 Position { get; private set; }
    public Quaternion Orientation { get; private set; }
    public Vector3 AngularVelocity { get; set; }

    public float Mass { get; set; }
    public float LinearDamping { get; set; }
    public float AngularDamping { get; set; }

    /// <summary>
    /// Dojo central-path contact smoothness parameter κ &gt; 0.
    /// High κ (0.05..0.25) = velvety bouncy storybook contact; low κ (1e-4..1e-3) = crisp hard ground landing.
    /// </summary>
    public float SoftnessKappa { get; set; }

    public Vector3 Velocity => _lastDt > 1e-6f ? (Position - _prevPosition) / _lastDt : Vector3.Zero;

    public float KineticEnergy => 0.5f * Mass * Velocity.LengthSquared();

    public void SetState(Vector3 position, Vector3 velocity, Quaternion? orientation = null, float dt = 1f / 60f)
    {
        var h = Math.Clamp(dt, 1f / 240f, 1f / 15f);
        Position = position;
        _prevPosition = position - (velocity * h);
        _lastDt = h;
        if (orientation is { } q)
        {
            Orientation = Quaternion.Normalize(q);
        }
    }

    public void ApplyImpulse(Vector3 impulse, float dt = 1f / 60f)
    {
        var h = Math.Clamp(dt, 1f / 240f, 1f / 15f);
        var nextVel = Velocity + (impulse / Mass);
        _prevPosition = Position - (nextVel * h);
        _lastDt = h;
    }

    /// <summary>
    /// Computes Dojo's smooth complementarity normal contact force γ(φ; κ) for signed distance φ = y - floorY.
    /// Strictly non-negative, C∞ smooth, and converges to exact unilateral hard contact as κ → 0.
    /// </summary>
    public static float EvaluateSmoothContactForce(float signedDistance, float softnessKappa, float contactStiffness = 180f)
    {
        var k = MathF.Max(1f, contactStiffness);
        var kappa = MathF.Max(1e-8f, softnessKappa);
        var scaled = k * signedDistance;
        // Exact positive branch of γ * φ = κ regularized with penalty slope k:
        // γ = 0.5 * (sqrt((k*φ)^2 + 4*k*κ) - k*φ)
        var disc = MathF.Sqrt((scaled * scaled) + (4f * k * kappa));
        return MathF.Max(0f, 0.5f * (disc - scaled));
    }

    /// <summary>
    /// Advances linear and quaternion rotational states by <paramref name="dt"/> seconds using midpoint variational integration.
    /// Optionally enforces smooth floor contact at <paramref name="floorY"/>.
    /// </summary>
    public void Step(
        float dt,
        Vector3 gravity,
        Vector3 externalForce = default,
        Vector3 externalTorque = default,
        float? floorY = null,
        float contactStiffness = 180f,
        float restitution = 0.25f)
    {
        var h = Math.Clamp(dt, 1f / 240f, 1f / 15f);
        var vel = Velocity;
        var prevAdjusted = Position - (vel * h);

        // Variational midpoint linear step: m*(p+ - 2p + p-)/h = h*(m*g + f_ext + f_contact) - h*c*v
        var totalForce = (Mass * gravity) + externalForce;

        if (floorY is { } fy)
        {
            var phi = Position.Y - fy;
            var normalForce = EvaluateSmoothContactForce(phi, SoftnessKappa, contactStiffness);
            totalForce.Y += normalForce;
        }

        var dampFactor = MathF.Exp(-LinearDamping * h);
        var accel = totalForce / Mass;
        var nextPos = Position + ((Position - prevAdjusted) * dampFactor) + (accel * (h * h));

        // Enforce non-penetration floor projection when κ is small (hard-contact regime)
        if (floorY is { } floor && nextPos.Y < floor)
        {
            var impactVy = (nextPos.Y - Position.Y) / h;
            nextPos.Y = floor;
            if (impactVy < -0.05f && restitution > 0f)
            {
                var bounceVy = -impactVy * Math.Clamp(restitution, 0f, 0.95f);
                Position = nextPos;
                _prevPosition = new Vector3(
                    nextPos.X - (vel.X * dampFactor * h),
                    nextPos.Y - (bounceVy * h),
                    nextPos.Z - (vel.Z * dampFactor * h));
                _lastDt = h;
                StepRotation(h, externalTorque);
                return;
            }
        }

        _prevPosition = Position;
        Position = nextPos;
        _lastDt = h;

        StepRotation(h, externalTorque);
    }

    /// <summary>
    /// Unit-quaternion rotational update via Dojo's 3-parameter Cayley/exponential map (Eq. 18):
    /// q+ = q ⊗ (sqrt(1 - ||ψ||^2), ψ), guaranteeing ||q+|| == 1 without gimbal lock.
    /// </summary>
    private void StepRotation(float h, Vector3 externalTorque)
    {
        var angDamp = MathF.Exp(-AngularDamping * h);
        AngularVelocity = (AngularVelocity * angDamp) + ((externalTorque / Mass) * h);

        // ψ = 0.5 * h * ω, clamped strictly inside unit ball ||ψ|| < 0.99
        var psi = 0.5f * h * AngularVelocity;
        var psiLenSq = psi.LengthSquared();
        if (psiLenSq > 0.95f)
        {
            psi *= MathF.Sqrt(0.95f / psiLenSq);
            psiLenSq = 0.95f;
        }

        if (psiLenSq > 1e-12f)
        {
            var w = MathF.Sqrt(MathF.Max(0f, 1f - psiLenSq));
            var dq = new Quaternion(psi.X, psi.Y, psi.Z, w);
            Orientation = Quaternion.Normalize(Quaternion.Multiply(Orientation, dq));
        }
    }
}
