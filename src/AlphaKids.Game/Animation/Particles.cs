using System.Numerics;
using AlphaKids.Domain.Simulation;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
using Raylib_cs;

namespace AlphaKids.Game.Animation;

public enum ParticleShape : byte
{
    Circle = 0,
    Star = 1,
    Confetti = 2,
    Sparkle = 3,
    Bubble = 4,
}

/// <summary>
/// Cheerful 2D particle system backed by <see cref="SoAVisualWorld"/> (DOD Structure-of-Arrays, SIMD vectorized
/// integration, zero heap allocations per frame, fixed-timestep render interpolation, and automatic
/// <see cref="AdaptiveFramePacer"/> particle-budget scaling — ADR-0009, Pillar 1.1).
/// </summary>
public sealed class ParticleSystem
{
    private readonly SoAVisualWorld _world;
    private readonly Random _rng = CaptureSeed is { } seed ? new Random(seed) : new Random();
    private float _alpha = 1f;

    /// <summary>Semente fixada na captura de tela; no jogo (null), cada sistema sorteia a sua.</summary>
    internal static int? CaptureSeed { get; set; }

    /// <summary>Global particle budget multiplier driven by <see cref="AdaptiveFramePacer"/> (0.35..1.0).</summary>
    internal static float GlobalBudgetMultiplier { get; set; } = 1.0f;

    /// <summary>Current frame render interpolation alpha shared from <see cref="Core.GameApp"/>.</summary>
    internal static float GlobalInterpolationAlpha { get; set; } = 1.0f;

    /// <summary>Count of active SoA particles rendered on the most recent frame (for --perf HUD).</summary>
    internal static int ActiveGlobalParticles { get; set; }

    public ParticleSystem(int capacity = 512)
    {
        _world = new SoAVisualWorld(capacity);
    }

    public int Count => _world.Count;

    /// <summary>Arte das partículas (atlas <c>vfx_universal</c>); sem ela, ou com o atlas descarregado, valem as formas.</summary>
    public VfxSpriteSet Sprites { get; set; }

    public void Clear() => _world.Clear();

    /// <summary>Emits a celebratory burst of stars and confetti (scaled smoothly by frame-pacer budget).</summary>
    public void BurstCelebration(Vector2 origin, int count = 36)
    {
        var effective = ScaleCount(count);
        for (var i = 0; i < effective; i++)
        {
            var angle = (float)(_rng.NextDouble() * Math.PI * 2);
            var speed = 120f + ((float)_rng.NextDouble() * 340f);
            var shape = i % 3 == 0 ? ParticleShape.Star : ParticleShape.Confetti;
            var color = Theme.Playful[i % Theme.Playful.Length];
            var size = shape == ParticleShape.Star
                ? 10f + ((float)_rng.NextDouble() * 8f)
                : 7f + ((float)_rng.NextDouble() * 6f);
            var life = 0.8f + ((float)_rng.NextDouble() * 0.7f);

            _world.Spawn(
                origin.X,
                origin.Y,
                MathF.Cos(angle) * speed,
                (MathF.Sin(angle) * speed) - 160f,
                gravity: 360f,
                drag: 0.45f,
                size: size,
                rotation: (float)(_rng.NextDouble() * 360f),
                spin: ((float)_rng.NextDouble() - 0.5f) * 360f,
                life: life,
                colorRgba: Pack(color),
                kind: (byte)shape,
                phase: (float)(_rng.NextDouble() * Math.PI * 2));
        }
    }

    /// <summary>Emits sparkles around a target (hints, tracing, stickers).</summary>
    public void BurstSparkles(Vector2 origin, Color color, int count = 16, float spread = 140f)
    {
        var effective = ScaleCount(count);
        var packed = Pack(color);
        for (var i = 0; i < effective; i++)
        {
            var angle = (float)(_rng.NextDouble() * Math.PI * 2);
            var speed = 40f + ((float)_rng.NextDouble() * spread);
            var life = 0.45f + ((float)_rng.NextDouble() * 0.45f);
            _world.Spawn(
                origin.X,
                origin.Y,
                MathF.Cos(angle) * speed,
                MathF.Sin(angle) * speed,
                gravity: 30f,
                drag: 1.15f,
                size: 6f + ((float)_rng.NextDouble() * 8f),
                rotation: (float)(_rng.NextDouble() * 90f),
                spin: 120f,
                life: life,
                colorRgba: packed,
                kind: (byte)ParticleShape.Sparkle);
        }
    }

    /// <summary>Emits floating bubbles or water droplets.</summary>
    public void BurstBubbles(Vector2 origin, Color color, int count = 14)
    {
        var effective = ScaleCount(count);
        var packed = Pack(color);
        for (var i = 0; i < effective; i++)
        {
            var angle = (float)(_rng.NextDouble() * Math.PI * 2);
            var speed = 40f + ((float)_rng.NextDouble() * 140f);
            var life = 0.5f + ((float)_rng.NextDouble() * 0.6f);
            _world.Spawn(
                origin.X,
                origin.Y,
                MathF.Cos(angle) * speed,
                (MathF.Sin(angle) * speed) - 70f,
                gravity: -60f,
                drag: 0.7f,
                size: 5f + ((float)_rng.NextDouble() * 9f),
                rotation: 0f,
                spin: 0f,
                life: life,
                colorRgba: packed,
                kind: (byte)ParticleShape.Bubble);
        }
    }

    /// <summary>Emits confetti raining from the top of the screen.</summary>
    public void RainConfetti(int count = 50)
    {
        var effective = ScaleCount(count);
        for (var i = 0; i < effective; i++)
        {
            var life = 1.6f + ((float)_rng.NextDouble() * 1.4f);
            var color = Theme.Playful[i % Theme.Playful.Length];
            var shape = i % 4 == 0 ? ParticleShape.Star : ParticleShape.Confetti;
            _world.Spawn(
                (float)(_rng.NextDouble() * 1280f),
                -20f - ((float)_rng.NextDouble() * 120f),
                ((float)_rng.NextDouble() - 0.5f) * 90f,
                120f + ((float)_rng.NextDouble() * 160f),
                gravity: 90f,
                drag: 0.25f,
                size: 8f + ((float)_rng.NextDouble() * 7f),
                rotation: (float)(_rng.NextDouble() * 360f),
                spin: ((float)_rng.NextDouble() - 0.5f) * 320f,
                life: life,
                colorRgba: Pack(color),
                kind: (byte)shape);
        }
    }

    public void Emit(Vector2 position, Vector2 velocity, Color color, float size, float life, ParticleShape shape = ParticleShape.Circle, float gravity = 150f)
    {
        _world.Spawn(
            position.X,
            position.Y,
            velocity.X,
            velocity.Y,
            gravity: gravity,
            drag: 0.35f,
            size: size,
            rotation: 0f,
            spin: shape is ParticleShape.Sparkle or ParticleShape.Star ? 95f : 0f,
            life: life,
            colorRgba: Pack(color),
            kind: (byte)shape);
    }

    public void Update(float dt)
    {
        _alpha = GlobalInterpolationAlpha;
        _world.StepFixed(dt);
    }

    public void Draw()
    {
        var count = _world.Count;
        if (count == 0 || !Raylib.IsWindowReady()) return;

        ActiveGlobalParticles += count;

        var sizes = _world.Size;
        var rots = _world.Rotation;
        var lives = _world.Life;
        var maxLives = _world.MaxLife;
        var colors = _world.ColorRgba;
        var kinds = _world.Kind;
        var art = Sprites;
        var painted = art.IsAlive;

        for (var i = 0; i < count; i++)
        {
            var pos = _world.GetInterpolatedPosition(i, _alpha);
            var alpha = Math.Clamp(lives[i] / MathF.Max(0.01f, maxLives[i]), 0f, 1f);
            SoAVisualWorld.UnpackRgba(colors[i], out var r, out var g, out var b, out var a);
            var col = new Color(r, g, b, (byte)MathF.Round(a * alpha));
            var sz = sizes[i];
            var rot = rots[i];

            if (painted && DrawSprite(art, (ParticleShape)kinds[i], pos, sz, rot, alpha, col))
                continue;

            switch ((ParticleShape)kinds[i])
            {
                case ParticleShape.Circle:
                    Raylib.DrawCircleV(pos, sz * (0.4f + (0.6f * alpha)), col);
                    break;
                case ParticleShape.Star:
                    Raylib.DrawCircleV(pos, sz * 1.15f, new Color(r, g, b, (byte)(a * alpha * 0.22f)));
                    Shapes.DrawStar(pos, sz, col, rot);
                    break;
                case ParticleShape.Sparkle:
                    var spSize = sz * (0.4f + (0.6f * alpha));
                    Raylib.DrawCircleV(pos, spSize * 0.9f, new Color(r, g, b, (byte)(a * alpha * 0.22f)));
                    Shapes.DrawSparkle(pos, spSize, col, rot);
                    break;
                case ParticleShape.Bubble:
                    Raylib.DrawCircleV(pos, sz, new Color(r, g, b, (byte)(a * alpha * 0.16f)));
                    Raylib.DrawCircleLinesV(pos, sz, col);
                    Raylib.DrawCircleV(pos + new Vector2(-sz * 0.3f, -sz * 0.3f), sz * 0.26f, Color.White.WithAlpha(alpha * 0.82f));
                    break;
                case ParticleShape.Confetti:
                    Raylib.DrawRectanglePro(
                        new Rectangle(pos.X, pos.Y, sz * 1.45f, sz * 0.72f),
                        new Vector2(sz * 0.725f, sz * 0.36f),
                        rot,
                        col);
                    break;
            }
        }
    }

    // As peças são claras e tingidas pela cor da partícula; o tamanho segue o das formas vetoriais. O tipo de
    // confete sai do tamanho (sorteado por partícula): a posição no vetor muda quando outra partícula expira
    private static bool DrawSprite(in VfxSpriteSet art, ParticleShape shape, Vector2 pos, float size, float rotation, float alpha, Color color)
    {
        var (sprite, width) = shape switch
        {
            ParticleShape.Star => (art.Star, size * 2.4f),
            ParticleShape.Sparkle => (art.Sparkle, size * 2.4f * (0.4f + (0.6f * alpha))),
            ParticleShape.Bubble => (art.Bubble, size * 2.2f),
            ParticleShape.Confetti => (((int)(size * 13f) % 3) switch { 0 => art.Confetti1, 1 => art.Confetti2, _ => art.Confetti3 }, size * 1.7f),
            _ => (default(ToonSprite), 0f),
        };

        var logical = sprite.LogicalSize.X;
        if (width <= 0f || logical <= 0f)
            return false;

        sprite.Draw(pos, width / logical, rotation, color);
        return true;
    }

    private static int ScaleCount(int requested) =>
        Math.Max(1, (int)MathF.Round(requested * Math.Clamp(GlobalBudgetMultiplier, 0.35f, 1.0f)));

    private static uint Pack(Color c) => SoAVisualWorld.PackRgba(c.R, c.G, c.B, c.A);
}
