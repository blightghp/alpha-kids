using System.Numerics;

namespace AlphaKids.Domain.Simulation;

/// <summary>Finite state machine states for Lalá's expressive flight motion graph (Doc 04 §5.1).</summary>
public enum LalaFlightState
{
    IdlePerched = 0,
    AnticipationCrouch = 1,
    TakeoffBurst = 2,
    WingbeatCycle = 3,
    GlideBank = 4,
    LandingFlare = 5,
    TouchdownSquash = 6,
}

/// <summary>Zero-allocation per-frame evaluated pose for Lalá flying over 2D or 3D island maps.</summary>
public readonly record struct LalaFlightPose(
    LalaFlightState State,
    Vector3 WorldPosition,
    float GroundY,
    float Altitude,
    float FacingDir,
    float BankAngleDeg,
    int WingPoseIndex,
    float WingFlapNormalized,
    bool IsGliding,
    float ScaleX,
    float ScaleY,
    float ShadowScale,
    float ShadowAlpha,
    float TailLagDeg,
    float CrestRuffle);

/// <summary>
/// Pure deterministic flight motion graph for Lalá (Arara-Azul Cartógrafa — Stage P-04, Doc 04 §5.1):
/// <list type="bullet">
///   <item><b>7-State Motion Graph:</b> <c>IdlePerched → AnticipationCrouch (120 ms) → TakeoffBurst → WingbeatCycle (10 poses)
///         ↔ GlideBank → LandingFlare (&lt; 18% remaining) → TouchdownSquash (det(S)=1) → IdlePerched</c>.</item>
///   <item><b>Smooth Arc &amp; Lie-Group-Inspired Banking:</b> parabolic altitude <c>h(s) = h_max · sin(π s)</c> and
///         roll banking up to <c>±32°</c> proportional to lateral curvature.</item>
///   <item><b>Dynamic Ground Shadow &amp; Secondary Motion:</b> ground shadow shrinks/fades smoothly with altitude while
///         tail lag and crest ruffle respond organically to acceleration.</item>
/// </list>
/// </summary>
public sealed class LalaFlightController
{
    public const float AnticipationDuration = 0.12f;
    public const float TakeoffDuration = 0.16f;
    public const float TouchdownDuration = 0.20f;
    public const float MaxBankDegrees = 32f;
    public const int WingbeatPoseCount = 10;

    private Vector3 _origin;
    private Vector3 _control;
    private Vector3 _destination;
    private Vector3 _currentGroundPos;
    private float _altitude;
    private float _peakAltitude = 1.65f;
    private float _flightDuration = 1.0f;
    private float _stateTime;
    private float _flightProgress;
    private float _wingCycleTime;
    private float _facingDir = 1f;
    private float _bankAngleDeg;
    private float _tailLagDeg;
    private float _crestRuffle;
    private bool _arrivedThisTick;

    public LalaFlightState State { get; private set; } = LalaFlightState.IdlePerched;
    public bool IsInFlight => State != LalaFlightState.IdlePerched;
    public bool ArrivedThisTick => _arrivedThisTick;
    public Vector3 GroundPosition => _currentGroundPos;
    public float Altitude => _altitude;
    public float FacingDir => _facingDir;

    /// <summary>Places Lalá perched cleanly at <paramref name="worldGroundPos"/> without flight motion.</summary>
    public void SnapPerched(Vector3 worldGroundPos, float facingDir = 1f)
    {
        _origin = worldGroundPos;
        _control = worldGroundPos;
        _destination = worldGroundPos;
        _currentGroundPos = worldGroundPos;
        _altitude = 0f;
        _flightProgress = 0f;
        _stateTime = 0f;
        _bankAngleDeg = 0f;
        _tailLagDeg = 0f;
        _crestRuffle = 0f;
        _facingDir = facingDir < 0f ? -1f : 1f;
        _arrivedThisTick = false;
        State = LalaFlightState.IdlePerched;
    }

    /// <summary>Begins a smooth curved flight arc from the current position to <paramref name="destinationGroundPos"/>.</summary>
    public void StartFlightTo(Vector3 destinationGroundPos, float cruiseSpeedUnitsPerSec = 5.4f, float minAltitude = 1.25f, float maxAltitude = 2.35f)
    {
        _origin = _currentGroundPos;
        _destination = destinationGroundPos;

        var delta = _destination - _origin;
        var flatDist = MathF.Sqrt((delta.X * delta.X) + (delta.Z * delta.Z));
        if (flatDist < 0.05f)
        {
            SnapPerched(destinationGroundPos, _facingDir);
            _arrivedThisTick = true;
            return;
        }

        // Introduce subtle lateral curvature so banking angle feels alive like a real macaw sweeping over the coast
        var perpX = -delta.Z / flatDist;
        var perpZ = delta.X / flatDist;
        var bend = Math.Clamp(flatDist * 0.14f, 0.25f, 1.35f) * (delta.X >= 0f ? 1f : -1f);
        var mid = (_origin + _destination) * 0.5f;
        _control = new Vector3(mid.X + (perpX * bend), mid.Y, mid.Z + (perpZ * bend));

        _peakAltitude = Math.Clamp(minAltitude + (flatDist * 0.16f), minAltitude, maxAltitude);
        var safeSpeed = Math.Clamp(cruiseSpeedUnitsPerSec, 1.5f, 400f);
        _flightDuration = Math.Clamp(flatDist / safeSpeed, 0.55f, 2.20f);
        _flightProgress = 0f;
        _stateTime = 0f;
        _arrivedThisTick = false;

        if (MathF.Abs(delta.X) > 0.05f)
            _facingDir = delta.X >= 0f ? 1f : -1f;

        State = State == LalaFlightState.IdlePerched
            ? LalaFlightState.AnticipationCrouch
            : LalaFlightState.WingbeatCycle;
    }

    /// <summary>Advances the flight motion graph by fixed/variable <paramref name="dt"/> and returns the evaluated pose.</summary>
    public LalaFlightPose Update(float dt, Func<float, float, float>? sampleGroundHeight = null)
    {
        _arrivedThisTick = false;
        var safeDt = float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.05f) : 0f;
        _stateTime += safeDt;

        float scaleX = 1f;
        float scaleY = 1f;
        float targetBank = 0f;
        float targetTailLag = 0f;
        float targetCrest = 0f;
        bool gliding = false;

        switch (State)
        {
            case LalaFlightState.IdlePerched:
                _altitude = 0f;
                if (sampleGroundHeight is not null)
                    _currentGroundPos = new Vector3(_currentGroundPos.X, sampleGroundHeight(_currentGroundPos.X, _currentGroundPos.Z), _currentGroundPos.Z);
                break;

            case LalaFlightState.AnticipationCrouch:
            {
                // Volume-preserving anticipation crouch (det = sx * sy = 1)
                var u = Math.Clamp(_stateTime / AnticipationDuration, 0f, 1f);
                var crouch = MathF.Sin(u * MathF.PI * 0.5f);
                scaleY = 1f - (0.18f * crouch);
                scaleX = 1f / scaleY;
                targetCrest = 0.55f * crouch;
                if (_stateTime >= AnticipationDuration)
                {
                    State = LalaFlightState.TakeoffBurst;
                    _stateTime = 0f;
                }

                break;
            }

            case LalaFlightState.TakeoffBurst:
            {
                AdvanceCurve(safeDt, sampleGroundHeight, out var curvature);
                var u = Math.Clamp(_stateTime / TakeoffDuration, 0f, 1f);
                scaleY = 1f + (0.16f * (1f - u));
                scaleX = 1f / scaleY;
                targetBank = Math.Clamp(curvature * 28f, -MaxBankDegrees, MaxBankDegrees);
                targetTailLag = -12f * (1f - u);
                targetCrest = 0.85f * (1f - (u * 0.4f));
                _wingCycleTime += safeDt * 1.45f;
                if (_stateTime >= TakeoffDuration)
                {
                    State = LalaFlightState.WingbeatCycle;
                    _stateTime = 0f;
                }

                break;
            }

            case LalaFlightState.WingbeatCycle:
            case LalaFlightState.GlideBank:
            {
                AdvanceCurve(safeDt, sampleGroundHeight, out var curvature);
                // Glide smoothly across the upper crest / descending gentle cruise (progress 0.46..0.76)
                var shouldGlide = _flightProgress is >= 0.46f and <= 0.76f;
                State = shouldGlide ? LalaFlightState.GlideBank : LalaFlightState.WingbeatCycle;
                gliding = shouldGlide;
                _wingCycleTime += safeDt * (gliding ? 0.25f : 1.15f);
                targetBank = Math.Clamp(curvature * 34f, -MaxBankDegrees, MaxBankDegrees);
                targetTailLag = gliding ? 6f : MathF.Sin(_wingCycleTime * 10f) * 8f;
                targetCrest = gliding ? 0.25f : 0.45f;

                if (_flightProgress >= 0.82f)
                {
                    State = LalaFlightState.LandingFlare;
                    _stateTime = 0f;
                }

                break;
            }

            case LalaFlightState.LandingFlare:
            {
                AdvanceCurve(safeDt, sampleGroundHeight, out _);
                _wingCycleTime += safeDt * 1.35f;
                targetBank = -10f * _facingDir; // Flare nose slightly up to brake smoothly
                targetTailLag = 14f;
                targetCrest = 0.60f;
                if (_flightProgress >= 1f)
                {
                    _currentGroundPos = _destination;
                    if (sampleGroundHeight is not null)
                        _currentGroundPos = new Vector3(_destination.X, sampleGroundHeight(_destination.X, _destination.Z), _destination.Z);
                    _altitude = 0f;
                    State = LalaFlightState.TouchdownSquash;
                    _stateTime = 0f;
                    _arrivedThisTick = true;
                }

                break;
            }

            case LalaFlightState.TouchdownSquash:
            {
                // Elastic volume-preserving landing cushion (det = sx * sy = 1)
                var u = Math.Clamp(_stateTime / TouchdownDuration, 0f, 1f);
                var damped = MathF.Sin(u * MathF.PI) * (1f - (u * 0.45f));
                scaleY = 1f - (0.17f * damped);
                scaleX = 1f / scaleY;
                targetCrest = 0.75f * (1f - u);
                if (_stateTime >= TouchdownDuration)
                {
                    State = LalaFlightState.IdlePerched;
                    _stateTime = 0f;
                }

                break;
            }
        }

        // Exponentially smooth banking, tail lag, and crest secondary motion
        var blend = 1f - MathF.Exp(-10.5f * safeDt);
        _bankAngleDeg += (targetBank - _bankAngleDeg) * blend;
        _tailLagDeg += (targetTailLag - _tailLagDeg) * blend;
        _crestRuffle += (targetCrest - _crestRuffle) * blend;

        // 10-pose wingbeat cycle: 0..3 downstroke, 4..5 bottom pass, 6..9 upstroke
        const float wingbeatsPerSec = 2.6f;
        var phase01 = (_wingCycleTime * wingbeatsPerSec) - MathF.Floor(_wingCycleTime * wingbeatsPerSec);
        var poseIdx = gliding ? 2 : Math.Clamp((int)(phase01 * WingbeatPoseCount), 0, WingbeatPoseCount - 1);
        var wingFlapNorm = Evaluate10PoseWingAngle(poseIdx, gliding);

        // Dynamic ground shadow scales down and softens proportionally with altitude h(s)
        var altRatio = Math.Clamp(_altitude / MathF.Max(0.5f, _peakAltitude), 0f, 1f);
        var shadowScale = Math.Clamp(1f - (altRatio * 0.48f), 0.45f, 1.05f);
        var shadowAlpha = Math.Clamp(0.26f * (1f - (altRatio * 0.58f)), 0.08f, 0.28f);

        var worldPos = new Vector3(_currentGroundPos.X, _currentGroundPos.Y + _altitude, _currentGroundPos.Z);
        return new LalaFlightPose(
            State: State,
            WorldPosition: worldPos,
            GroundY: _currentGroundPos.Y,
            Altitude: _altitude,
            FacingDir: _facingDir,
            BankAngleDeg: _bankAngleDeg,
            WingPoseIndex: poseIdx,
            WingFlapNormalized: wingFlapNorm,
            IsGliding: gliding,
            ScaleX: scaleX,
            ScaleY: scaleY,
            ShadowScale: shadowScale,
            ShadowAlpha: shadowAlpha,
            TailLagDeg: _tailLagDeg,
            CrestRuffle: _crestRuffle);
    }

    private void AdvanceCurve(float dt, Func<float, float, float>? sampleGroundHeight, out float signedCurvature)
    {
        _flightProgress = Math.Clamp(_flightProgress + (dt / _flightDuration), 0f, 1f);
        // Smooth ease-in-out S-curve for graceful takeoff and landing deceleration
        var s = _flightProgress;
        var u = s * s * (3f - (2f * s));
        var omt = 1f - u;

        // Quadratic Bézier ground path
        var p = (omt * omt * _origin) + (2f * omt * u * _control) + (u * u * _destination);
        var d1 = (2f * omt * (_control - _origin)) + (2f * u * (_destination - _control));
        var d2 = 2f * (_destination - (2f * _control) + _origin);

        // 2D horizontal signed curvature for realistic Lie-group roll banking
        var speedSq = (d1.X * d1.X) + (d1.Z * d1.Z);
        var cross = (d1.X * d2.Z) - (d1.Z * d2.X);
        signedCurvature = speedSq > 1e-4f ? Math.Clamp(cross / MathF.Pow(speedSq, 1.25f), -1.2f, 1.2f) : 0f;

        if (MathF.Abs(d1.X) > 0.05f)
            _facingDir = d1.X >= 0f ? 1f : -1f;

        var groundY = sampleGroundHeight is not null ? sampleGroundHeight(p.X, p.Z) : p.Y;
        _currentGroundPos = new Vector3(p.X, groundY, p.Z);

        // Smooth parabolic elevation h(s) = h_max * sin(pi * s)
        _altitude = _peakAltitude * MathF.Sin(MathF.PI * s);
    }

    /// <summary>
    /// Maps the 10-pose wingbeat cycle (<c>0..3</c> powerful downstroke, <c>4..5</c> lower pass,
    /// <c>6..9</c> folded upstroke) into normalized wing elevation <c>[-1, +1]</c> (+1 = wings high, -1 = downstroke peak).
    /// </summary>
    public static float Evaluate10PoseWingAngle(int poseIndex, bool gliding)
    {
        if (gliding) return 0.18f;
        return Math.Clamp(poseIndex, 0, 9) switch
        {
            0 => 0.92f,  // Downstroke start (high)
            1 => 0.42f,  // Downstroke mid-high
            2 => -0.22f, // Downstroke power mid-low
            3 => -0.88f, // Downstroke peak (deep)
            4 => -0.96f, // Lower pass A
            5 => -0.58f, // Lower pass B (tucking)
            6 => -0.05f, // Upstroke start
            7 => 0.48f,  // Upstroke mid
            8 => 0.86f,  // Upstroke lift
            _ => 1.00f,  // Upstroke apex ready for next beat
        };
    }
}
