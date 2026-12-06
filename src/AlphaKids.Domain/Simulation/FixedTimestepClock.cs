namespace AlphaKids.Domain.Simulation;

/// <summary>
/// Canonical Fixed-Timestep Accumulator with anti-spiral-of-death clamping and render interpolation factor
/// (Fiedler, 2004; ADR-0009 / Pillar 5.1). Ensures identical physics and animation trajectories across
/// 30 Hz, 60 Hz, and 144 Hz monitors while keeping sub-step counts bounded on low-spec CPUs.
/// </summary>
public sealed class FixedTimestepClock
{
    public const float DefaultFixedStep = 1f / 60f;
    public const float DefaultMaxFrameDt = DefaultFixedStep * DefaultMaxStepsPerFrame; // exact 3-step cap (0.05 s)
    public const int DefaultMaxStepsPerFrame = 3;

    private float _accumulator;

    public FixedTimestepClock(
        float fixedStep = DefaultFixedStep,
        float maxFrameDt = DefaultMaxFrameDt,
        int maxStepsPerFrame = DefaultMaxStepsPerFrame)
    {
        FixedStep = Math.Clamp(fixedStep, 1f / 240f, 1f / 15f);
        MaxFrameDt = Math.Clamp(maxFrameDt, FixedStep, 0.25f);
        MaxStepsPerFrame = Math.Clamp(maxStepsPerFrame, 1, 8);
    }

    /// <summary>Constant simulation step duration in seconds (default 1/60 s).</summary>
    public float FixedStep { get; }

    /// <summary>Upper bound applied to raw incoming frame delta to prevent spiral-of-death freezes.</summary>
    public float MaxFrameDt { get; }

    /// <summary>Maximum simulation sub-steps executed in a single display frame.</summary>
    public int MaxStepsPerFrame { get; }

    /// <summary>Normalized remainder <c>accum / FixedStep</c> strictly in <c>[0, 1)</c> used to interpolate visuals.</summary>
    public float Alpha => Math.Clamp(_accumulator / FixedStep, 0f, MathF.BitDecrement(1f));

    /// <summary>Total fixed simulation steps executed since initialization or last reset.</summary>
    public long TotalSteps { get; private set; }

    /// <summary>Total simulated time in seconds (<c>TotalSteps * FixedStep</c>).</summary>
    public double TotalSimulatedSeconds => TotalSteps * (double)FixedStep;

    /// <summary>
    /// Feeds a display frame delta <paramref name="frameDt"/> and returns the exact number of fixed steps
    /// to execute this frame. Zero allocations.
    /// </summary>
    public int Advance(float frameDt)
    {
        if (!float.IsFinite(frameDt) || frameDt <= 0f)
            return 0;

        var clampedDt = MathF.Min(frameDt, MaxFrameDt);
        _accumulator += clampedDt;

        var steps = 0;
        while (_accumulator >= FixedStep && steps < MaxStepsPerFrame)
        {
            _accumulator -= FixedStep;
            steps++;
        }

        // Discard excess remainder if we hit the safety cap so slow PCs never spiral.
        if (_accumulator >= FixedStep)
            _accumulator %= FixedStep;

        TotalSteps += steps;
        return steps;
    }

    public void Reset()
    {
        _accumulator = 0f;
        TotalSteps = 0;
    }
}
