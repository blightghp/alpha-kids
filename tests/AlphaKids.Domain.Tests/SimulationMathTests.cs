using System.Numerics;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Simulation;

namespace AlphaKids.Domain.Tests;

public sealed class SimulationMathTests
{
    [Theory]
    [InlineData(1f / 20f)]
    [InlineData(1f / 60f)]
    [InlineData(1f / 144f)]
    public void VariationalSpring1D_ConvergesStablyAcrossVariableFrameRates(float dt)
    {
        var spring = new VariationalSpring1D(0f, frequencyHz: 5f, dampingRatio: 0.72f)
        {
            Target = 10f,
        };

        var steps = (int)MathF.Ceiling(3.0f / dt);
        for (var i = 0; i < steps; i++)
        {
            var val = spring.Step(dt);
            Assert.False(float.IsNaN(val) || float.IsInfinity(val));
            Assert.InRange(val, -2f, 15f);
        }

        Assert.True(MathF.Abs(spring.Value - 10f) < 0.05f, $"Expected convergence near 10, got {spring.Value}");
    }

    [Fact]
    public void VariationalSpring2D_RespondsToImpulseAndReturnsToTarget()
    {
        var spring = new VariationalSpring2D(Vector2.Zero, frequencyHz: 6f, dampingRatio: 0.75f);
        spring.AddImpulse(new Vector2(20f, -15f));

        var peak = spring.Step(1f / 60f);
        Assert.True(peak.Length() > 0.1f);

        for (var i = 0; i < 180; i++)
            spring.Step(1f / 60f);

        Assert.True(spring.Value.Length() < 0.05f);
    }

    [Fact]
    public void VariationalBody3D_PreservesUnitQuaternionAndSmoothKappaContact()
    {
        var softForce = VariationalBody3D.EvaluateSmoothContactForce(signedDistance: 0.1f, softnessKappa: 0.2f);
        var hardForce = VariationalBody3D.EvaluateSmoothContactForce(signedDistance: 0.1f, softnessKappa: 0.0001f);
        Assert.True(softForce > hardForce, "Higher central-path kappa must produce smoother early contact cushion.");

        var body = new VariationalBody3D(
            initialPosition: new Vector3(0f, 3f, 0f),
            mass: 1.5f,
            linearDamping: 0.15f,
            angularDamping: 0.05f,
            softnessKappa: 0.001f)
        {
            AngularVelocity = new Vector3(2.4f, -1.8f, 3.1f),
        };

        var gravity = new Vector3(0f, -9.81f, 0f);
        for (var i = 0; i < 400; i++)
        {
            body.Step(1f / 60f, gravity, floorY: 0f, restitution: 0.3f);
            Assert.True(body.Position.Y >= -1e-4f, $"Body penetrated floor: y={body.Position.Y}");
            Assert.InRange(body.Orientation.Length(), 0.9995f, 1.0005f);
        }

        Assert.InRange(body.Position.Y, 0f, 0.2f);
    }

    [Fact]
    public void CubicBezierPath2D_SamplesUniformArcLengthAndExactEndpoints()
    {
        // Deliberately non-uniform control points (tight clustering near P0, stretched near P3)
        var path = new CubicBezierPath2D(
            new Vector2(0f, 0f),
            new Vector2(8f, 120f),
            new Vector2(260f, 180f),
            new Vector2(400f, 20f));

        Assert.True(path.TotalLength > 400f);

        var pts = path.SampleUniformPoints(21);
        Assert.True(Vector2.Distance(pts[0], path.P0) < 1e-3f);
        Assert.True(Vector2.Distance(pts[^1], path.P3) < 1e-3f);

        var expectedSeg = path.TotalLength / 20f;
        for (var i = 0; i < pts.Length - 1; i++)
        {
            var seg = Vector2.Distance(pts[i], pts[i + 1]);
            Assert.InRange(seg, expectedSeg * 0.92f, expectedSeg * 1.08f);
        }

        path.SampleUniform(0.5f, out _, out var midTangent);
        Assert.InRange(midTangent.Length(), 0.999f, 1.001f);
    }

    [Fact]
    public void DecoupledDynamicsWorld_StepsEntitiesWithWindAndGravity()
    {
        var world = new DecoupledDynamicsWorld();
        var body = new VariationalBody3D(new Vector3(0f, 2f, 0f));
        var token = world.Register(new EntityDynamicsToken("leaf_1", body, windSensitivity: 2.5f, floorY: 0f));

        for (var i = 0; i < 60; i++)
            world.Step(1f / 60f);

        Assert.True(world.SimulationTime >= 0.99f);
        Assert.True(token.Body.Position.X > 0.1f, "Wind should displace wind-sensitive entity along +X.");
        Assert.True(token.Body.Position.Y >= -1e-4f);
    }

    [Fact]
    public void VoicePersonaCatalog_HasThreeDistinctYouthfulPersonasAndFluentRates()
    {
        Assert.Equal(3, VoicePersonaCatalog.All.Count);
        Assert.Equal(3, VoicePersonaCatalog.All.Select(v => v.Persona).Distinct().Count());
        Assert.Equal(3, VoicePersonaCatalog.All.Select(v => v.ShortName).Distinct().Count());

        // Ensure at least one male and one female persona for vocal variety
        Assert.Contains(VoicePersonaCatalog.All, v => v.PreferMaleBaseVoice);
        Assert.Contains(VoicePersonaCatalog.All, v => !v.PreferMaleBaseVoice);

        foreach (var desc in VoicePersonaCatalog.All)
        {
            var slow = VoicePersonaCatalog.ComputeEffectiveRate(desc.Persona, SpeechSpeed.Slow);
            var normal = VoicePersonaCatalog.ComputeEffectiveRate(desc.Persona, SpeechSpeed.Normal);
            var fast = VoicePersonaCatalog.ComputeEffectiveRate(desc.Persona, SpeechSpeed.Fast);

            Assert.True(slow >= 0.85f, $"Slow rate for {desc.ShortName} should be calm yet clear ({slow})");
            Assert.True(normal >= 1.00f && normal <= 1.12f, $"Normal rate for {desc.ShortName} should be natural human pt-BR pace ({normal})");
            Assert.True(fast > normal && normal > slow);
            Assert.False(string.IsNullOrWhiteSpace(desc.PreviewPhrase));
        }

        // Cycle wraps around cleanly
        var p = VoicePersona.LalaJovem;
        p = VoicePersonaCatalog.Next(p);
        Assert.Equal(VoicePersona.LucasJovem, p);
        p = VoicePersonaCatalog.Next(p);
        Assert.Equal(VoicePersona.BiaSuave, p);
        p = VoicePersonaCatalog.Next(p);
        Assert.Equal(VoicePersona.LalaJovem, p);
    }
}
