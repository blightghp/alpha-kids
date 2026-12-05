using System.Numerics;
using AlphaKids.Game.Rendering;
using Raylib_cs;

namespace AlphaKids.Game.Animation;

public enum ParticleShape
{
    Circle,
    Star,
    Confetti,
    Sparkle,
    Bubble,
}

/// <summary>Cheerful 2D particle system for celebrations, balloon pops, sand sparkles and water splashes.</summary>
public sealed class ParticleSystem
{
    private readonly List<Particle> _particles = [];
    private readonly Random _rng = new();

    public int Count => _particles.Count;

    public void Clear() => _particles.Clear();

    /// <summary>Emits a celebratory burst of stars and confetti.</summary>
    public void BurstCelebration(Vector2 origin, int count = 36)
    {
        for (var i = 0; i < count; i++)
        {
            var angle = (float)(_rng.NextDouble() * Math.PI * 2);
            var speed = 120f + ((float)_rng.NextDouble() * 340f);
            var shape = i % 3 == 0 ? ParticleShape.Star : ParticleShape.Confetti;
            var color = Theme.Playful[i % Theme.Playful.Length];
            _particles.Add(new Particle
            {
                Position = origin,
                Velocity = new Vector2(MathF.Cos(angle) * speed, (MathF.Sin(angle) * speed) - 160f),
                Gravity = 360f,
                Size = shape == ParticleShape.Star ? 10f + ((float)_rng.NextDouble() * 8f) : 7f + ((float)_rng.NextDouble() * 6f),
                Rotation = (float)(_rng.NextDouble() * 360f),
                Spin = ((float)_rng.NextDouble() - 0.5f) * 360f,
                Life = 0.8f + ((float)_rng.NextDouble() * 0.7f),
                MaxLife = 1.5f,
                Color = color,
                Shape = shape,
            });
        }
    }

    /// <summary>Emits sparkles around a target (hints, tracing, stickers).</summary>
    public void BurstSparkles(Vector2 origin, Color color, int count = 16, float spread = 140f)
    {
        for (var i = 0; i < count; i++)
        {
            var angle = (float)(_rng.NextDouble() * Math.PI * 2);
            var speed = 40f + ((float)_rng.NextDouble() * spread);
            var life = 0.45f + ((float)_rng.NextDouble() * 0.45f);
            _particles.Add(new Particle
            {
                Position = origin,
                Velocity = new Vector2(MathF.Cos(angle) * speed, MathF.Sin(angle) * speed),
                Gravity = 30f,
                Size = 6f + ((float)_rng.NextDouble() * 8f),
                Rotation = (float)(_rng.NextDouble() * 90f),
                Spin = 120f,
                Life = life,
                MaxLife = life,
                Color = color,
                Shape = ParticleShape.Sparkle,
            });
        }
    }

    /// <summary>Emits floating bubbles or water droplets.</summary>
    public void BurstBubbles(Vector2 origin, Color color, int count = 14)
    {
        for (var i = 0; i < count; i++)
        {
            var angle = (float)(_rng.NextDouble() * Math.PI * 2);
            var speed = 40f + ((float)_rng.NextDouble() * 140f);
            var life = 0.5f + ((float)_rng.NextDouble() * 0.6f);
            _particles.Add(new Particle
            {
                Position = origin,
                Velocity = new Vector2(MathF.Cos(angle) * speed, (MathF.Sin(angle) * speed) - 70f),
                Gravity = -60f,
                Size = 5f + ((float)_rng.NextDouble() * 9f),
                Life = life,
                MaxLife = life,
                Color = color,
                Shape = ParticleShape.Bubble,
            });
        }
    }

    /// <summary>Emits confetti raining from the top of the screen.</summary>
    public void RainConfetti(int count = 50)
    {
        for (var i = 0; i < count; i++)
        {
            var life = 1.6f + ((float)_rng.NextDouble() * 1.4f);
            _particles.Add(new Particle
            {
                Position = new Vector2((float)(_rng.NextDouble() * 1280f), -20f - ((float)_rng.NextDouble() * 120f)),
                Velocity = new Vector2(((float)_rng.NextDouble() - 0.5f) * 90f, 120f + ((float)_rng.NextDouble() * 160f)),
                Gravity = 90f,
                Size = 8f + ((float)_rng.NextDouble() * 7f),
                Rotation = (float)(_rng.NextDouble() * 360f),
                Spin = ((float)_rng.NextDouble() - 0.5f) * 320f,
                Life = life,
                MaxLife = life,
                Color = Theme.Playful[i % Theme.Playful.Length],
                Shape = i % 4 == 0 ? ParticleShape.Star : ParticleShape.Confetti,
            });
        }
    }

    public void Emit(Vector2 position, Vector2 velocity, Color color, float size, float life, ParticleShape shape = ParticleShape.Circle, float gravity = 150f)
    {
        _particles.Add(new Particle
        {
            Position = position,
            Velocity = velocity,
            Gravity = gravity,
            Size = size,
            Life = life,
            MaxLife = life,
            Color = color,
            Shape = shape,
        });
    }

    public void Update(float dt)
    {
        for (var i = _particles.Count - 1; i >= 0; i--)
        {
            var p = _particles[i];
            p.Life -= dt;
            if (p.Life <= 0f)
            {
                _particles.RemoveAt(i);
                continue;
            }

            p.Velocity += new Vector2(0, p.Gravity * dt);
            p.Position += p.Velocity * dt;
            p.Rotation += p.Spin * dt;
            _particles[i] = p;
        }
    }

    public void Draw()
    {
        foreach (var p in _particles)
        {
            var alpha = Math.Clamp(p.Life / MathF.Max(0.01f, p.MaxLife), 0f, 1f);
            var col = p.Color.WithAlpha(alpha);
            switch (p.Shape)
            {
                case ParticleShape.Circle:
                    Raylib.DrawCircleV(p.Position, p.Size * alpha, col);
                    break;
                case ParticleShape.Star:
                    Shapes.DrawStar(p.Position, p.Size, col, p.Rotation);
                    break;
                case ParticleShape.Sparkle:
                    Shapes.DrawSparkle(p.Position, p.Size * (0.4f + (0.6f * alpha)), col, p.Rotation);
                    break;
                case ParticleShape.Bubble:
                    Raylib.DrawCircleLinesV(p.Position, p.Size, col);
                    Raylib.DrawCircleV(p.Position + new Vector2(-p.Size * 0.3f, -p.Size * 0.3f), p.Size * 0.25f, Color.White.WithAlpha(alpha * 0.8f));
                    break;
                case ParticleShape.Confetti:
                    Raylib.DrawRectanglePro(
                        new Rectangle(p.Position.X, p.Position.Y, p.Size * 1.4f, p.Size * 0.75f),
                        new Vector2(p.Size * 0.7f, p.Size * 0.375f),
                        p.Rotation,
                        col);
                    break;
            }
        }
    }

    private struct Particle
    {
        public Vector2 Position;
        public Vector2 Velocity;
        public float Gravity;
        public float Size;
        public float Rotation;
        public float Spin;
        public float Life;
        public float MaxLife;
        public Color Color;
        public ParticleShape Shape;
    }
}
