using System.Numerics;

namespace AlphaKids.Domain.Simulation;

/// <summary>Global environment physics parameters (OrbiSim static world config x̄_w).</summary>
public sealed class WorldPhysicsConfig
{
    public Vector3 Gravity { get; set; } = new(0f, -9.81f, 0f);
    public Vector3 BaseWind { get; set; } = new(0.8f, 0f, 0.2f);
    public float WindGustAmplitude { get; set; } = 0.45f;
    public float WindGustFrequencyHz { get; set; } = 0.35f;

    public Vector3 EvaluateWind(float timeSeconds, Vector3 position)
    {
        var phase = (timeSeconds * WindGustFrequencyHz * MathF.PI * 2f) + (position.X * 0.15f) + (position.Z * 0.1f);
        var gust = 1f + (WindGustAmplitude * MathF.Sin(phase));
        return BaseWind * gust;
    }
}

/// <summary>
/// Object-centric decoupled entity token inspired by OrbiSim (arXiv:2605.16395v2, §3.1):
/// encapsulates physical state + static asset descriptors completely decoupled from rendering.
/// </summary>
public sealed class EntityDynamicsToken
{
    public EntityDynamicsToken(
        string id,
        VariationalBody3D body,
        float windSensitivity = 0f,
        float? floorY = null,
        float restitution = 0.25f)
    {
        Id = id;
        Body = body;
        WindSensitivity = MathF.Max(0f, windSensitivity);
        FloorY = floorY;
        Restitution = Math.Clamp(restitution, 0f, 0.95f);
    }

    public string Id { get; }
    public VariationalBody3D Body { get; }
    public float WindSensitivity { get; set; }
    public float? FloorY { get; set; }
    public float Restitution { get; set; }
    public bool GravityEnabled { get; set; } = true;
    public Vector3 PendingForce { get; set; }
    public Vector3 PendingTorque { get; set; }
}

/// <summary>
/// Lightweight decoupled simulation core (OrbiSim-Dynamics + Dojo Variational Integrator).
/// Evolves scene entity tokens deterministically without any graphics-engine dependency.
/// </summary>
public sealed class DecoupledDynamicsWorld
{
    private readonly List<EntityDynamicsToken> _entities = [];
    private readonly Dictionary<string, EntityDynamicsToken> _byId = new(StringComparer.Ordinal);

    public WorldPhysicsConfig Config { get; } = new();
    public float SimulationTime { get; private set; }
    public IReadOnlyList<EntityDynamicsToken> Entities => _entities;

    public EntityDynamicsToken Register(EntityDynamicsToken token)
    {
        ArgumentNullException.ThrowIfNull(token);
        if (_byId.TryGetValue(token.Id, out var existing))
        {
            _entities.Remove(existing);
        }

        _entities.Add(token);
        _byId[token.Id] = token;
        return token;
    }

    public EntityDynamicsToken? TryGet(string id) => _byId.GetValueOrDefault(id);

    public bool Remove(string id)
    {
        if (!_byId.Remove(id, out var token))
        {
            return false;
        }

        _entities.Remove(token);
        return true;
    }

    public void Clear()
    {
        _entities.Clear();
        _byId.Clear();
        SimulationTime = 0f;
    }

    /// <summary>Advances every registered entity token by <paramref name="dt"/> seconds using stable variational stepping.</summary>
    public void Step(float dt)
    {
        var clampedDt = Math.Clamp(dt, 0f, 0.1f);
        if (clampedDt <= 1e-6f)
        {
            return;
        }

        SimulationTime += clampedDt;

        foreach (var entity in _entities)
        {
            var gravity = entity.GravityEnabled ? Config.Gravity : Vector3.Zero;
            var force = entity.PendingForce;

            if (entity.WindSensitivity > 0f)
            {
                force += Config.EvaluateWind(SimulationTime, entity.Body.Position) * entity.WindSensitivity;
            }

            entity.Body.Step(
                clampedDt,
                gravity,
                externalForce: force,
                externalTorque: entity.PendingTorque,
                floorY: entity.FloorY,
                restitution: entity.Restitution);

            entity.PendingForce = Vector3.Zero;
            entity.PendingTorque = Vector3.Zero;
        }
    }
}
