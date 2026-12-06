using System.Numerics;
using AlphaKids.Domain.Simulation;
using Xunit;

namespace AlphaKids.Domain.Tests;

public sealed class StageP04LalaFlightTests
{
    [Fact]
    public void FlightController_TraversesComplete7StateMotionGraphAndLandsAccurately()
    {
        var flight = new LalaFlightController();
        var start = new Vector3(-5.45f, 0.56f, 2.05f);
        var dest = new Vector3(5.45f, 0.92f, -0.25f);

        flight.SnapPerched(start, facingDir: 1f);
        Assert.Equal(LalaFlightState.IdlePerched, flight.State);
        Assert.False(flight.IsInFlight);

        flight.StartFlightTo(dest, cruiseSpeedUnitsPerSec: 5.2f, minAltitude: 1.35f, maxAltitude: 2.35f);
        Assert.Equal(LalaFlightState.AnticipationCrouch, flight.State);
        Assert.True(flight.IsInFlight);

        var visitedStates = new HashSet<LalaFlightState> { flight.State };
        var visitedWingPoses = new HashSet<int>();
        var maxAltitude = 0f;
        var minShadowAtPeak = 1f;
        var arrivalCount = 0;

        for (var step = 0; step < 360; step++)
        {
            var pose = flight.Update(1f / 60f, static (x, z) => 0.56f + MathF.Max(0f, x * 0.04f));
            visitedStates.Add(pose.State);
            visitedWingPoses.Add(pose.WingPoseIndex);

            // Invariant 1: Volume-preserving squash & stretch (det(S) == ScaleX * ScaleY == 1.0)
            var det = pose.ScaleX * pose.ScaleY;
            Assert.InRange(det, 0.985f, 1.015f);

            // Invariant 2: Lie-group roll banking strictly bounded within +/-32 deg
            Assert.InRange(pose.BankAngleDeg, -LalaFlightController.MaxBankDegrees, LalaFlightController.MaxBankDegrees);

            // Invariant 3: Wingbeat pose index always strictly within 0..9 (10 poses)
            Assert.InRange(pose.WingPoseIndex, 0, LalaFlightController.WingbeatPoseCount - 1);

            if (pose.Altitude > maxAltitude)
            {
                maxAltitude = pose.Altitude;
                minShadowAtPeak = pose.ShadowScale;
            }

            if (flight.ArrivedThisTick)
                arrivalCount++;
        }

        Assert.Equal(LalaFlightState.IdlePerched, flight.State);
        Assert.False(flight.IsInFlight);
        Assert.Equal(1, arrivalCount);
        var flatDist = MathF.Sqrt(
            ((flight.GroundPosition.X - dest.X) * (flight.GroundPosition.X - dest.X))
            + ((flight.GroundPosition.Z - dest.Z) * (flight.GroundPosition.Z - dest.Z)));
        Assert.True(flatDist < 0.02f);
        Assert.InRange(flight.GroundPosition.Y, 0.77f, 0.79f); // Conforms accurately to sampled terrain height

        // Must have visited all core phases of the 7-state flight graph
        Assert.Contains(LalaFlightState.AnticipationCrouch, visitedStates);
        Assert.Contains(LalaFlightState.TakeoffBurst, visitedStates);
        Assert.Contains(LalaFlightState.WingbeatCycle, visitedStates);
        Assert.Contains(LalaFlightState.GlideBank, visitedStates);
        Assert.Contains(LalaFlightState.LandingFlare, visitedStates);
        Assert.Contains(LalaFlightState.TouchdownSquash, visitedStates);
        Assert.Contains(LalaFlightState.IdlePerched, visitedStates);

        // High-altitude flight shrinks shadow monotonically relative to perched 1.0
        Assert.True(maxAltitude > 1.30f);
        Assert.True(minShadowAtPeak < 0.72f);

        // Wingbeat cycle samples multiple distinct poses across the 10-frame arc
        Assert.True(visitedWingPoses.Count >= 6);
    }

    [Fact]
    public void FlightController_ShortHopAlreadyAtDestination_SnapsCleanlyAndSignalsArrival()
    {
        var flight = new LalaFlightController();
        var pos = new Vector3(1.25f, 0.60f, -0.35f);
        flight.SnapPerched(pos, facingDir: -1f);

        flight.StartFlightTo(pos + new Vector3(0.01f, 0f, 0.01f));
        Assert.Equal(LalaFlightState.IdlePerched, flight.State);
        Assert.True(flight.ArrivedThisTick);
        Assert.Equal(-1f, flight.FacingDir);
    }

    [Fact]
    public void FlightController_HandlesReverseDirectionAndUpdatesFacingDir()
    {
        var flight = new LalaFlightController();
        flight.SnapPerched(new Vector3(5f, 0.6f, 0f), facingDir: 1f);
        flight.StartFlightTo(new Vector3(-4f, 0.6f, 1f));

        Assert.Equal(-1f, flight.FacingDir);
        var pose = flight.Update(0.25f);
        Assert.Equal(-1f, pose.FacingDir);
        Assert.True(float.IsFinite(pose.WorldPosition.X) && float.IsFinite(pose.WorldPosition.Y));
    }
}
