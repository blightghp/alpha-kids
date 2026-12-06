namespace AlphaKids.Domain.Simulation;

/// <summary>
/// Predictive Frame Pacing Controller using Exponentially Weighted Moving Average (EWMA) + P95 percentile
/// with anti-oscillation hysteresis over a zero-allocation 60-sample ring buffer (ADR-0009 / Pillar 5.2).
/// Scales decorative load preventively BEFORE crossing 16.67 ms while NEVER degrading 2D Lexend typography,
/// input responsiveness, or voice audio continuity.
/// </summary>
public sealed class AdaptiveFramePacer
{
    public const int WindowSize = 60;
    public const float TargetBudgetMs = 16.67f;
    public const float EwmaAlpha = 0.15f;
    public const float DegradeThresholdMs = 13.8f;
    public const float P95DegradeThresholdMs = 16.2f;
    public const float RecoverThresholdMs = 10.2f;
    public const float P95RecoverThresholdMs = 12.5f;
    public const int DegradeHoldFrames = 16;
    public const int RecoverHoldFrames = 180;
    public const int MaxQualityLevel = 4;

    private readonly float[] _ring = new float[WindowSize];
    private readonly float[] _scratch = new float[WindowSize];
    private int _writeIndex;
    private int _sampleCount;
    private int _overBudgetStreak;
    private int _underBudgetStreak;

    /// <summary>Current preventive scaling level (0 = Nominal, 4 = Emergency Eco). Never affects 2D typography or audio.</summary>
    public int QualityLevel { get; private set; }

    /// <summary>Exponentially weighted moving average frame time in milliseconds.</summary>
    public float EwmaMs { get; private set; } = 8.0f;

    /// <summary>95th percentile frame time across the last 60 frames in milliseconds.</summary>
    public float P95Ms { get; private set; } = 8.0f;

    /// <summary>Most recent frame duration in milliseconds.</summary>
    public float LastFrameMs { get; private set; }

    /// <summary>Most recent CPU update+draw submission duration in milliseconds.</summary>
    public float LastCpuMs { get; private set; }

    /// <summary>Number of samples currently stored in the ring buffer (0..60).</summary>
    public int SampleCount => _sampleCount;

    /// <summary>Multiplier applied to decorative particle &amp; ambient fauna spawn counts.</summary>
    public float ParticleBudgetMultiplier => QualityLevel switch
    {
        0 => 1.00f,
        1 => 0.60f,
        2 => 0.50f,
        3 => 0.45f,
        _ => 0.35f,
    };

    /// <summary>True when 2D Radiance Cascades can run (Level 0–1); Level 2+ falls back to analytic glow.</summary>
    public bool AllowRadianceCascades => QualityLevel < 2;

    /// <summary>Maximum Gerstner ocean wave octaves allowed under current frame pressure.</summary>
    public int MaxOceanOctaves => QualityLevel >= 2 ? 2 : 4;

    /// <summary>Viewport scale multiplier applied ONLY to 3D passes (Level 3+ scales to 0.85×; 2D text stays 1.0×).</summary>
    public float Render3DViewportMultiplier => QualityLevel >= 3 ? 0.85f : 1.00f;

    /// <summary>Secondary ambient simulation tick rate (Level 4 drops secondary motion to 30 Hz interpolated; UI/input stay 60 Hz).</summary>
    public int SecondaryAnimationHz => QualityLevel >= 4 ? 30 : 60;

    /// <summary>
    /// Records one completed frame duration (ms) and updates EWMA, P95, and preventive quality tier.
    /// Strictly zero heap allocations.
    /// </summary>
    public void RecordFrame(float frameDurationMs, float cpuWorkMs = 0f)
    {
        if (!float.IsFinite(frameDurationMs) || frameDurationMs < 0f)
            return;

        // Clamp absurd pause spikes (e.g., OS sleep or window drag) so EWMA stays meaningful.
        var clamped = Math.Clamp(frameDurationMs, 0.1f, 100f);
        LastFrameMs = clamped;
        LastCpuMs = float.IsFinite(cpuWorkMs) ? Math.Clamp(cpuWorkMs, 0f, 100f) : 0f;

        _ring[_writeIndex] = clamped;
        _writeIndex = (_writeIndex + 1) % WindowSize;
        if (_sampleCount < WindowSize)
            _sampleCount++;

        EwmaMs = _sampleCount == 1
            ? clamped
            : (EwmaAlpha * clamped) + ((1f - EwmaAlpha) * EwmaMs);

        // Compute P95 via zero-allocation insertion sort on the fixed 60-float scratch array.
        P95Ms = ComputeP95ZeroAlloc();

        // Preventive Performance-First hysteresis state machine (ADR-0011 §4B.2)
        if (EwmaMs > DegradeThresholdMs || (_sampleCount >= 16 && P95Ms > P95DegradeThresholdMs))
        {
            _overBudgetStreak++;
            _underBudgetStreak = 0;
            if (_overBudgetStreak >= DegradeHoldFrames && QualityLevel < MaxQualityLevel)
            {
                QualityLevel++;
                _overBudgetStreak = 0;
            }
        }
        else if (EwmaMs < RecoverThresholdMs && P95Ms < P95RecoverThresholdMs)
        {
            _underBudgetStreak++;
            _overBudgetStreak = 0;
            if (_underBudgetStreak >= RecoverHoldFrames && QualityLevel > 0)
            {
                QualityLevel--;
                _underBudgetStreak = 0;
            }
        }
        else
        {
            // Neutral hysteresis band [10.2 ms, 13.8 ms] — reset streaks so we never oscillate.
            _overBudgetStreak = 0;
            _underBudgetStreak = 0;
        }
    }

    public void Reset()
    {
        Array.Clear(_ring);
        Array.Clear(_scratch);
        _writeIndex = 0;
        _sampleCount = 0;
        _overBudgetStreak = 0;
        _underBudgetStreak = 0;
        QualityLevel = 0;
        EwmaMs = 8.0f;
        P95Ms = 8.0f;
        LastFrameMs = 0f;
        LastCpuMs = 0f;
    }

    private float ComputeP95ZeroAlloc()
    {
        var n = _sampleCount;
        if (n <= 0) return 0f;

        Array.Copy(_ring, 0, _scratch, 0, n);

        // Insertion sort on <= 60 floats takes < 0.001 ms and performs zero allocations.
        for (var i = 1; i < n; i++)
        {
            var key = _scratch[i];
            var j = i - 1;
            while (j >= 0 && _scratch[j] > key)
            {
                _scratch[j + 1] = _scratch[j];
                j--;
            }

            _scratch[j + 1] = key;
        }

        var idx = Math.Clamp((int)MathF.Ceiling(0.95f * n) - 1, 0, n - 1);
        return _scratch[idx];
    }
}
