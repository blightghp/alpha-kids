using System.Numerics;
using AlphaKids.Domain.Simulation;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Animation;
using AlphaKids.Game.Core;
using Raylib_cs;

namespace AlphaKids.Game.Rendering;

/// <summary>
/// Dyslexia-safe living ambient fauna layer steered in <c>O(1)</c> by <see cref="FlowField2D"/>
/// (Treuille et al., SIGGRAPH 2006; ADR-0010 / Pillar 4.2).
/// <para>
/// Butterflies, glowing fireflies, petals, and river dragonflies roam vibrantly across each Brazilian biome
/// while smoothly deflecting <b>around</b> registered reading cards, station panels, and text zones — zero
/// allocations per frame and zero visual clutter over letters!
/// </para>
/// </summary>
public sealed class AmbientFaunaLayer
{
    public const int MaxAgents = 14;

    private readonly FlowField2D _flowField = new(VirtualScreen.Width, VirtualScreen.Height);
    private readonly Vector2[] _pos = new Vector2[MaxAgents];
    private readonly Vector2[] _vel = new Vector2[MaxAgents];
    private readonly float[] _phase = new float[MaxAgents];
    private readonly float[] _speed = new float[MaxAgents];
    private readonly float[] _scale = new float[MaxAgents];
    private readonly Color[] _color = new Color[MaxAgents];

    private WorldTheme _theme = WorldTheme.Praia;
    private int _agentCount;
    private bool _initialized;

    public FlowField2D FlowField => _flowField;

    public void ConfigureForTheme(WorldTheme theme, ReadOnlySpan<Rectangle> protectedReadingRects, int seed = 73)
    {
        _theme = theme;
        _flowField.ResetCostField();
        for (var i = 0; i < protectedReadingRects.Length; i++)
        {
            var r = protectedReadingRects[i];
            // Generous 24px quiet margin around reading cards so fauna never grazes text
            _flowField.AddExclusionRect(r.X - 24f, r.Y - 24f, r.Width + 48f, r.Height + 48f, cost: 255);
        }

        var breeze = theme switch
        {
            WorldTheme.Praia => new Vector2(0.55f, -0.08f),
            WorldTheme.Floresta => new Vector2(0.35f, 0.12f),
            WorldTheme.Arraial => new Vector2(0.18f, -0.45f),
            WorldTheme.Rio => new Vector2(0.60f, 0.04f),
            WorldTheme.Folclore => new Vector2(0.12f, -0.15f),
            _ => new Vector2(0.4f, 0f),
        };

        _flowField.Rebuild(new Vector2(1180f, 120f), breeze);

        var rng = new Random(seed + ((int)theme * 97));
        _agentCount = theme == WorldTheme.Folclore ? 14 : 10;

        for (var i = 0; i < _agentCount; i++)
        {
            // Spawn safely outside protected text zones
            var px = 40f + ((float)rng.NextDouble() * (VirtualScreen.Width - 80f));
            var py = 60f + ((float)rng.NextDouble() * (VirtualScreen.Height - 140f));
            for (var attempt = 0; attempt < 8 && _flowField.IsInsideExclusionZone(px, py); attempt++)
            {
                px = 40f + ((float)rng.NextDouble() * (VirtualScreen.Width - 80f));
                py = 60f + ((float)rng.NextDouble() * (VirtualScreen.Height - 140f));
            }

            _pos[i] = new Vector2(px, py);
            _vel[i] = _flowField.SampleDirection(px, py) * 32f;
            _phase[i] = (float)(rng.NextDouble() * Math.PI * 2.0);
            _speed[i] = 28f + ((float)rng.NextDouble() * 24f);
            _scale[i] = 0.78f + ((float)rng.NextDouble() * 0.42f);
            _color[i] = PickThemeCreatureColor(theme, i);
        }

        _initialized = true;
    }

    /// <summary>Updates all ambient creatures in <c>O(1)</c> per agent using the pre-built Flow Field. Zero allocations.</summary>
    public void Update(float dt, float time)
    {
        if (!_initialized || dt <= 0f) return;

        var active = GetBudgetScaledCount();
        for (var i = 0; i < active; i++)
        {
            var p = _pos[i];
            var flow = _flowField.SampleDirection(p.X, p.Y);
            var flutter = new Vector2(
                MathF.Cos((time * 1.9f) + _phase[i]) * 0.25f,
                MathF.Sin((time * 2.6f) + _phase[i]) * 0.35f);

            var desiredDir = flow + flutter;
            var len = desiredDir.Length();
            if (len > 1e-4f) desiredDir /= len;

            var targetVel = desiredDir * _speed[i];
            // Extra swift steering if somehow pushed into an exclusion zone
            var steerRate = _flowField.IsInsideExclusionZone(p.X, p.Y) ? 8.5f : 3.2f;
            _vel[i] = Vector2.Lerp(_vel[i], targetVel, MathF.Min(1f, dt * steerRate));
            p += _vel[i] * dt;

            // Seamless wrap around viewport perimeter
            if (p.X < -24f) p.X = VirtualScreen.Width + 20f;
            else if (p.X > VirtualScreen.Width + 24f) p.X = -20f;

            if (p.Y < 16f) p.Y = VirtualScreen.Height - 28f;
            else if (p.Y > VirtualScreen.Height - 16f) p.Y = 24f;

            _pos[i] = p;
        }
    }

    /// <summary>Registers glowing creatures (like Folclore fireflies or Arraial embers) into <see cref="RadianceCascades2D"/>.</summary>
    public void ContributeRadiance(RadianceCascades2D cascades, float time, int maxLights = 6)
    {
        if (!_initialized || (_theme is not (WorldTheme.Folclore or WorldTheme.Arraial)))
            return;

        var count = Math.Min(GetBudgetScaledCount(), maxLights);
        for (var i = 0; i < count; i++)
        {
            var pulse = 0.55f + (0.45f * MathF.Sin((time * 3.1f) + _phase[i]));
            var col = _theme == WorldTheme.Folclore ? Theme.Hex(0xE8FF72) : Theme.Hex(0xFFB347);
            var radius = _theme == WorldTheme.Folclore ? 95f : 72f;
            cascades.AddEmitter(_pos[i], radius, col, intensity: 0.65f * pulse, softness: 3.2f);
        }
    }

    public void Draw(float time)
    {
        if (!_initialized) return;

        var active = GetBudgetScaledCount();
        for (var i = 0; i < active; i++)
        {
            var p = _pos[i];
            var s = _scale[i];
            var c = _color[i];
            var ph = _phase[i];

            switch (_theme)
            {
                case WorldTheme.Folclore:
                    DrawFirefly(p, s, c, time, ph);
                    break;
                case WorldTheme.Arraial:
                    DrawWarmEmber(p, s, c, time, ph);
                    break;
                case WorldTheme.Rio:
                    DrawDragonfly(p, _vel[i], s, c, time, ph);
                    break;
                default:
                    DrawButterfly(p, _vel[i], s, c, time, ph);
                    break;
            }
        }
    }

    private int GetBudgetScaledCount()
    {
        var feat = GraphicsQualityRuntime.Features;
        if (!feat.AmbientFaunaEnabled || feat.FaunaDensityMultiplier <= 0.01f)
            return 0;

        return Math.Clamp((int)MathF.Round(_agentCount * feat.FaunaDensityMultiplier), 2, _agentCount);
    }

    private static void DrawButterfly(Vector2 pos, Vector2 vel, float scale, Color col, float time, float phase)
    {
        var flap = 0.35f + (0.65f * MathF.Abs(MathF.Sin((time * 9.5f) + phase)));
        var dir = vel.X >= 0f ? 1f : -1f;
        var w = 10.5f * scale * flap;
        var h = 7.5f * scale;

        Raylib.DrawEllipseV(pos + new Vector2(-4f * dir * scale, -3f * scale), w, h, col.WithAlpha(0.86f));
        Raylib.DrawEllipseV(pos + new Vector2(-3f * dir * scale, 3f * scale), w * 0.72f, h * 0.72f, col.Lighten(0.28f).WithAlpha(0.82f));
        Raylib.DrawCircleV(pos, 2.2f * scale, Theme.Text.WithAlpha(0.65f));
    }

    private static void DrawFirefly(Vector2 pos, float scale, Color col, float time, float phase)
    {
        var pulse = 0.35f + (0.65f * (0.5f + (0.5f * MathF.Sin((time * 3.4f) + phase))));
        Raylib.DrawCircleV(pos, 14f * scale * pulse, col.WithAlpha(0.18f * pulse));
        Raylib.DrawCircleV(pos, 5.5f * scale, col.WithAlpha(0.55f * pulse));
        Raylib.DrawCircleV(pos, 2.6f * scale, Color.White.WithAlpha(0.95f * pulse));
    }

    private static void DrawWarmEmber(Vector2 pos, float scale, Color col, float time, float phase)
    {
        var twinkle = 0.45f + (0.55f * MathF.Sin((time * 4.2f) + phase));
        Raylib.DrawCircleV(pos, 9f * scale, col.WithAlpha(0.18f * twinkle));
        Shapes.DrawSparkle(pos, 5.5f * scale * twinkle, col.WithAlpha(0.85f), (time * 35f) + (phase * 40f));
    }

    private static void DrawDragonfly(Vector2 pos, Vector2 vel, float scale, Color col, float time, float phase)
    {
        var dir = vel.X >= 0f ? 1f : -1f;
        var buzz = MathF.Sin((time * 22f) + phase) * 2.5f * scale;
        Raylib.DrawLineEx(pos - new Vector2(8f * dir * scale, 0f), pos + new Vector2(6f * dir * scale, 0f), 2.4f * scale, col);
        Raylib.DrawEllipseV(pos + new Vector2(-1f * dir * scale, -4.5f * scale + (buzz * 0.4f)), 7.5f * scale, 2.6f * scale, Color.White.WithAlpha(0.68f));
        Raylib.DrawEllipseV(pos + new Vector2(-1f * dir * scale, 4.5f * scale - (buzz * 0.4f)), 7.5f * scale, 2.6f * scale, Color.White.WithAlpha(0.58f));
    }

    private static Color PickThemeCreatureColor(WorldTheme theme, int idx) => theme switch
    {
        WorldTheme.Praia => (idx % 3) switch { 0 => Theme.Hex(0x2EA8FF), 1 => Theme.Yellow, _ => Theme.Hex(0xFF915C) },
        WorldTheme.Floresta => (idx % 3) switch { 0 => Theme.Hex(0x28A6FF), 1 => Theme.Hex(0xFFD24C), _ => Theme.Hex(0xFF6BA9) },
        WorldTheme.Arraial => (idx % 2 == 0) ? Theme.Hex(0xFFBE4F) : Theme.Hex(0xFF834F),
        WorldTheme.Rio => (idx % 2 == 0) ? Theme.Hex(0x52D6DF) : Theme.Hex(0xFF89BA),
        WorldTheme.Folclore => Theme.Hex(0xE8FF72),
        _ => Theme.Yellow,
    };
}
