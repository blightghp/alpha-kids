using System.Numerics;

namespace AlphaKids.Domain.Simulation;

/// <summary>Result of an analytical 2-bone inverse kinematics solve in 2D (<c>O(1)</c>, zero allocations).</summary>
public readonly record struct TwoBoneIkResult(
    Vector2 Root,
    Vector2 Elbow,
    Vector2 EndEffector,
    float UpperAngleRad,
    float LowerAngleRad);

/// <summary>
/// Analytical 2-Bone IK (Law of Cosines) and Multi-Joint FABRIK solver (Aristidou &amp; Lasenby, 2011;
/// ADR-0010 / Pillar 3.2). Runs in microseconds with zero heap allocations for Lalá pointing her wing toward
/// active reading hints, avatar foot placement on curved island trails, and flexible Brazilian fauna spines.
/// </summary>
public static class InverseKinematics2D
{
    /// <summary>
    /// Solves a 2-segment planar limb (<paramref name="len1"/>, <paramref name="len2"/>) from <paramref name="root"/>
    /// toward <paramref name="target"/> analytically in <c>O(1)</c> time with full non-finite and reach-clamping guards.
    /// </summary>
    public static TwoBoneIkResult SolveTwoBone(
        Vector2 root,
        Vector2 target,
        float len1,
        float len2,
        bool bendClockwise = false)
    {
        if (!IsFinite(root) || !IsFinite(target) || !float.IsFinite(len1) || !float.IsFinite(len2))
            return new TwoBoneIkResult(Vector2.Zero, Vector2.Zero, Vector2.Zero, 0f, 0f);

        var l1 = MathF.Max(0.01f, len1);
        var l2 = MathF.Max(0.01f, len2);

        var toTarget = target - root;
        var rawDist = toTarget.Length();
        var baseAngle = rawDist > 1e-5f ? MathF.Atan2(toTarget.Y, toTarget.X) : 0f;

        var minReach = MathF.Abs(l1 - l2) + 1e-3f;
        var maxReach = (l1 + l2) - 1e-3f;
        var dist = Math.Clamp(rawDist, minReach, maxReach);

        // Law of Cosines: cos(a) = (L1^2 + D^2 - L2^2) / (2 * L1 * D)
        var cosShoulderOffset = Math.Clamp(((l1 * l1) + (dist * dist) - (l2 * l2)) / (2f * l1 * dist), -1f, 1f);
        var shoulderOffset = MathF.Acos(cosShoulderOffset);
        var bendSign = bendClockwise ? 1f : -1f;

        var upperAngle = baseAngle + (bendSign * shoulderOffset);
        var elbow = root + new Vector2(MathF.Cos(upperAngle) * l1, MathF.Sin(upperAngle) * l1);

        var toEnd = (root + new Vector2(MathF.Cos(baseAngle) * dist, MathF.Sin(baseAngle) * dist)) - elbow;
        var lowerAngle = toEnd.LengthSquared() > 1e-8f
            ? MathF.Atan2(toEnd.Y, toEnd.X)
            : upperAngle;
        var endEffector = elbow + new Vector2(MathF.Cos(lowerAngle) * l2, MathF.Sin(lowerAngle) * l2);

        return new TwoBoneIkResult(root, elbow, endEffector, upperAngle, lowerAngle);
    }

    private static bool IsFinite(Vector2 v) => float.IsFinite(v.X) && float.IsFinite(v.Y);
}

/// <summary>
/// Zero-allocation Forward And Backward Reaching Inverse Kinematics (FABRIK) multi-joint chain in 2D
/// (Aristidou &amp; Lasenby, 2011). Converges in 2–4 iterations without Jacobian matrices or singularities.
/// </summary>
public sealed class FabrikChain2D
{
    public const int MaxJoints = 16;

    private readonly Vector2[] _joints;
    private readonly float[] _lengths;
    private readonly float _totalLength;

    public FabrikChain2D(ReadOnlySpan<Vector2> initialJoints)
    {
        if (initialJoints.Length < 2 || initialJoints.Length > MaxJoints)
            throw new ArgumentOutOfRangeException(nameof(initialJoints), $"Joint count must be in [2, {MaxJoints}].");

        JointCount = initialJoints.Length;
        _joints = new Vector2[JointCount];
        _lengths = new float[JointCount - 1];

        var sum = 0f;
        for (var i = 0; i < JointCount; i++)
        {
            _joints[i] = float.IsFinite(initialJoints[i].X) && float.IsFinite(initialJoints[i].Y)
                ? initialJoints[i]
                : Vector2.Zero;
            if (i > 0)
            {
                var d = MathF.Max(0.01f, Vector2.Distance(_joints[i - 1], _joints[i]));
                _lengths[i - 1] = d;
                sum += d;
            }
        }

        _totalLength = sum;
    }

    public int JointCount { get; }
    public float TotalLength => _totalLength;
    public ReadOnlySpan<Vector2> Joints => _joints;
    public ReadOnlySpan<float> SegmentLengths => _lengths;

    /// <summary>
    /// Solves the chain from <paramref name="rootPosition"/> toward <paramref name="targetPosition"/> in-place
    /// with zero heap allocations.
    /// </summary>
    public void Solve(Vector2 rootPosition, Vector2 targetPosition, int iterations = 4, float tolerance = 0.05f)
    {
        if (!float.IsFinite(rootPosition.X) || !float.IsFinite(rootPosition.Y)
            || !float.IsFinite(targetPosition.X) || !float.IsFinite(targetPosition.Y))
            return;

        var iters = Math.Clamp(iterations, 1, 16);
        var tolSq = MathF.Max(1e-6f, tolerance * tolerance);

        var rootToTarget = targetPosition - rootPosition;
        var distToTarget = rootToTarget.Length();

        // Out-of-reach target: stretch cleanly along unit direction from root
        if (distToTarget >= _totalLength - 1e-4f)
        {
            var dir = distToTarget > 1e-5f ? rootToTarget / distToTarget : Vector2.UnitX;
            _joints[0] = rootPosition;
            for (var i = 0; i < JointCount - 1; i++)
                _joints[i + 1] = _joints[i] + (dir * _lengths[i]);
            return;
        }

        // Shift entire chain cleanly if root moved
        var rootDelta = rootPosition - _joints[0];
        if (rootDelta.LengthSquared() > 1e-8f)
        {
            for (var i = 0; i < JointCount; i++)
                _joints[i] += rootDelta;
        }

        var last = JointCount - 1;
        for (var iter = 0; iter < iters; iter++)
        {
            if (Vector2.DistanceSquared(_joints[last], targetPosition) <= tolSq)
                break;

            // Forward pass: end-effector -> root
            _joints[last] = targetPosition;
            for (var i = last - 1; i >= 0; i--)
            {
                var diff = _joints[i] - _joints[i + 1];
                var d = diff.Length();
                var dir = d > 1e-5f ? diff / d : -Vector2.UnitX;
                _joints[i] = _joints[i + 1] + (dir * _lengths[i]);
            }

            // Backward pass: root -> end-effector
            _joints[0] = rootPosition;
            for (var i = 0; i < last; i++)
            {
                var diff = _joints[i + 1] - _joints[i];
                var d = diff.Length();
                var dir = d > 1e-5f ? diff / d : Vector2.UnitX;
                _joints[i + 1] = _joints[i] + (dir * _lengths[i]);
            }
        }
    }
}
