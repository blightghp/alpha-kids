using System.Numerics;
using AlphaKids.Domain.Simulation;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Art;
using AlphaKids.Game.Core;
using AlphaKids.Game.Toon;
using Raylib_cs;

namespace AlphaKids.Game.Rendering;

/// <summary>Visual parameters for a tactile collectible option/sticker/selection card.</summary>
public readonly record struct TactileCardSpec(
    string CardId,
    Rectangle Rect,
    Color Fill,
    Color Border,
    WorldTheme? Biome = null,
    bool IsHovered = false,
    bool IsPressed = false,
    bool IsSelected = false,
    bool IsHinted = false,
    bool IsEliminated = false,
    bool IsCollectibleFoil = false,
    float Alpha = 1f,
    float CornerRadiusPx = 18f,
    float BorderWidth = 3f,
    float Time = 0f);

/// <summary>
/// Stage 2 Advanced Collectible Card System (<c>CardDeckRenderer</c>, ADR-0005 / Wave 1):
/// <list type="bullet">
///   <item>Per-card <see cref="VariationalSpring2D"/> driving smooth 3D pointer tilt (θx, θy) without overshoot.</item>
///   <item>Per-card <see cref="InertialSpring1D"/> for critically damped hover lift, press depth, and gentle feedback wobble.</item>
///   <item>1-quad (2 triangles) analytical SDF rendering via <see cref="ShaderLibrary.TryDrawSdfCard"/> with <c>fwidth</c>
///         anti-aliasing, soft multi-layer warm shadow, pre-decoded BCF1 watercolor paper grain, inner storybook frame,
///         and dynamic 3D tilt foil sheen.</item>
///   <item>Parallax-shifted illustrated medallions backed by <see cref="RetainedIllustrationCache"/> while keeping
///         Lexend reading typography 100% sharp and distortion-free for dyslexia accessibility.</item>
/// </list>
/// </summary>
public static class CardDeckRenderer
{
    private const int MaxTrackedCards = 96;

    private static readonly Dictionary<string, CardPhysicsState> States = new(StringComparer.Ordinal);
    private static long _lastSweepFrame = -1;

    /// <summary>
    /// Updates the card's variational 3D tilt + lift physics and draws its tactile SDF body, returning the
    /// transformed visual rectangle and parallax offset for placing illustrations &amp; crisp text inside.
    /// </summary>
    public static (Rectangle VisualRect, Vector2 Tilt, Vector2 ParallaxOffset) DrawCardSurface(in TactileCardSpec spec)
    {
        if (!float.IsFinite(spec.Rect.X) || !float.IsFinite(spec.Rect.Y)
            || !float.IsFinite(spec.Rect.Width) || !float.IsFinite(spec.Rect.Height)
            || spec.Rect.Width <= 0f || spec.Rect.Height <= 0f)
        {
            return (spec.Rect, Vector2.Zero, Vector2.Zero);
        }

        var state = GetOrCreateState(spec.CardId);
        var dt = Math.Clamp(Raylib.GetFrameTime(), 1f / 240f, 1f / 20f);
        var frame = Input.Frame;

        // Sweep stale card entries once per 120 frames so memory stays tightly bounded (< 16 KB)
        if (frame - _lastSweepFrame >= 120)
        {
            _lastSweepFrame = frame;
            SweepStaleStates(frame - 180);
        }

        if (state.LastUpdatedFrame != frame)
        {
            state.LastUpdatedFrame = frame;

            // Compute normalized pointer tilt in [-1, 1]^2 when hovered (desligado no Modo Conforto Visual!)
            var comfortMode = GraphicsQualityRuntime.ActiveProfile.VisualComfortModeActive;
            var targetTilt = Vector2.Zero;
            if (!comfortMode && spec.IsHovered && !spec.IsEliminated && spec.Rect.Width > 1f && spec.Rect.Height > 1f)
            {
                var cx = spec.Rect.X + (spec.Rect.Width * 0.5f);
                var cy = spec.Rect.Y + (spec.Rect.Height * 0.5f);
                var nx = Math.Clamp((Input.Mouse.X - cx) / (spec.Rect.Width * 0.5f), -1f, 1f);
                var ny = Math.Clamp((Input.Mouse.Y - cy) / (spec.Rect.Height * 0.5f), -1f, 1f);
                targetTilt = new Vector2(nx, ny);
            }
            else if (!comfortMode && spec.IsHinted)
            {
                // Subtle breathing shimmer invite when hint is active
                targetTilt = new Vector2(MathF.Sin(spec.Time * 2.6f) * 0.45f, MathF.Cos(spec.Time * 2.1f) * 0.25f);
            }
            else if (!comfortMode && spec.IsCollectibleFoil && spec.IsSelected)
            {
                targetTilt = new Vector2(MathF.Sin(spec.Time * 1.8f) * 0.35f, MathF.Cos(spec.Time * 1.4f) * 0.20f);
            }

            state.TiltSpring.Target = targetTilt;
            state.TiltSpring.Step(dt);

            var targetLift = spec.IsEliminated
                ? 0f
                : spec.IsPressed
                    ? -2.5f
                    : spec.IsHovered
                        ? 5.5f
                        : spec.IsSelected || spec.IsHinted
                            ? 3.0f
                            : 0f;

            state.LiftSpring.Target = targetLift;
            state.LiftSpring.Step(dt);
            state.Wobble.Advance(dt);
        }

        var tiltVal = state.TiltSpring.Value;
        var tilt = new Vector2(
            Math.Clamp(tiltVal.X, -1.2f, 1.2f),
            Math.Clamp(tiltVal.Y, -1.2f, 1.2f));
        var lift = state.LiftSpring.Value;
        var wobbleX = state.Wobble.Offset;

        // Subtle perspective scale + vertical lift (preserves crisp text layout)
        var hoverScale = 1f + Math.Clamp(lift * 0.0065f, -0.015f, 0.042f);
        var w = spec.Rect.Width * hoverScale;
        var h = spec.Rect.Height * hoverScale;
        var cxNow = spec.Rect.X + (spec.Rect.Width * 0.5f) + wobbleX;
        var cyNow = spec.Rect.Y + (spec.Rect.Height * 0.5f) - lift;
        var visualRect = new Rectangle(cxNow - (w * 0.5f), cyNow - (h * 0.5f), w, h);

        // Soft warm hint aura behind hinted card
        if (spec.IsHinted && !spec.IsEliminated)
        {
            var pulse = 0.5f + (0.5f * MathF.Sin(spec.Time * 5f));
            var aura = new Rectangle(visualRect.X - 7f, visualRect.Y - 7f, visualRect.Width + 14f, visualRect.Height + 14f);
            DrawAuraGlow(aura, Theme.Yellow.WithAlpha((0.26f + (0.24f * pulse)) * spec.Alpha), spec.CornerRadiusPx + 5f);
        }

        var foilColor = GetBiomeFoilColor(spec.Biome, spec.IsCollectibleFoil, spec.IsHinted);
        var foilStrength = spec.IsEliminated
            ? 0f
            : spec.IsCollectibleFoil
                ? (spec.IsHovered ? 0.85f : 0.48f)
                : spec.IsHinted
                    ? 0.65f
                    : spec.IsSelected
                        ? 0.55f
                        : spec.IsHovered
                            ? 0.62f
                            : 0.14f;

        var drawnByShader = ShaderLibrary.Active is { IsSdfCardReady: true } shaders && shaders.TryDrawSdfCard(
            visualRect,
            spec.Fill.WithAlpha(spec.Alpha),
            spec.Border.WithAlpha(spec.Alpha),
            spec.CornerRadiusPx,
            spec.BorderWidth,
            shadow: !spec.IsEliminated,
            tilt: tilt,
            foilStrength: foilStrength,
            foilColor: foilColor,
            paperStrength: 0.68f,
            glossStrength: spec.IsEliminated ? 0.2f : 0.95f,
            innerAccent: spec.IsEliminated ? 0f : 0.90f,
            shadowOffsetY: 5.5f + MathF.Max(0f, lift * 0.75f),
            shadowBlur: 10f + MathF.Max(0f, lift * 1.1f),
            shadowAlpha: spec.IsHovered ? 0.27f : 0.20f);

        if (!drawnByShader)
        {
            var roundness = Math.Clamp((spec.CornerRadiusPx * 2f) / MathF.Max(1f, MathF.Min(visualRect.Width, visualRect.Height)), 0.08f, 0.45f);
            Shapes.DrawCardFallback(visualRect, spec.Fill.WithAlpha(spec.Alpha), spec.Border.WithAlpha(spec.Alpha), roundness, spec.BorderWidth, shadow: !spec.IsEliminated);
        }

        // Contorno externo quente Toon 2D (#2B1608) unificando todas as cartas dos minijogos à prancha PR-G3
        var inkRound = Math.Clamp((spec.CornerRadiusPx * 2f) / MathF.Max(1f, MathF.Min(visualRect.Width, visualRect.Height)), 0.08f, 0.45f);
        Raylib.DrawRectangleRoundedLinesEx(visualRect, inkRound, 14, 2.2f, ToonPalette.Ink.WithAlpha(0.86f * spec.Alpha));

        // Delicate biome corner ornaments (outside reading zone, zero clutter)
        if (!spec.IsEliminated && visualRect.Width >= 120f && visualRect.Height >= 110f)
        {
            DrawBiomeCornerAccents(visualRect, spec.Biome, spec.Border.WithAlpha(0.45f * spec.Alpha), spec.IsCollectibleFoil || spec.IsHinted);
        }

        var parallax = new Vector2(tilt.X * 5.0f, tilt.Y * 3.8f);
        return (visualRect, tilt, parallax);
    }

    /// <summary>Triggers a gentle critically damped horizontal wobble on a card (e.g., soft wrong-choice feedback).</summary>
    public static void TriggerGentleWobble(string cardId, float intensityPx = 9f)
    {
        var state = GetOrCreateState(cardId);
        state.Wobble.Impulse(intensityPx, -intensityPx * 18f, halfLifeSeconds: 0.16f);
    }

    /// <summary>Triggers a joyful upward pop bounce on a card (e.g., correct selection or sticker reveal).</summary>
    public static void TriggerPopBounce(string cardId)
    {
        var state = GetOrCreateState(cardId);
        state.LiftSpring.AddImpulse(180f);
    }

    /// <summary>
    /// Draws a high-craft storybook medallion containing a cached illustration (<see cref="RetainedIllustrationCache"/>)
    /// with warm painterly backdrop ring, soft highlight, and subtle 3D parallax displacement.
    /// </summary>
    public static void DrawIllustratedMedallion(
        string? imageKey,
        Vector2 center,
        float diameter,
        Color accentColor,
        Vector2 parallaxOffset,
        float time,
        float alpha = 1f,
        bool drawBackingRing = true)
    {
        if (diameter <= 4f) return;

        var radius = diameter * 0.5f;
        if (drawBackingRing)
        {
            // Soft layered painterly medallion dish behind the illustration
            Raylib.DrawCircleV(center + new Vector2(0f, 3f), radius, new Color((byte)40, (byte)32, (byte)54, (byte)(28 * alpha)));
            Raylib.DrawCircleV(center, radius, accentColor.Lighten(0.76f).WithAlpha(0.75f * alpha));
            Raylib.DrawCircleV(center, radius * 0.90f, Color.White.WithAlpha(0.94f * alpha));
            Raylib.DrawCircleLinesV(center, radius * 0.90f, accentColor.WithAlpha(0.32f * alpha));
        }

        var iconCenter = center + parallaxOffset;
        if (!string.IsNullOrWhiteSpace(imageKey))
        {
            IconLibrary.Draw(imageKey, iconCenter, diameter * 0.86f, time, alpha, tiltDeg: parallaxOffset.X * 0.9f);
        }
        else
        {
            Shapes.DrawStar(iconCenter, radius * 0.52f, Theme.Yellow.WithAlpha(alpha), MathF.Sin(time * 2f) * 8f);
        }
    }

    /// <summary>Returns the canonical warm accent color matching a Brazilian world biome.</summary>
    public static Color GetBiomeAccent(WorldTheme? biome) => biome switch
    {
        WorldTheme.Praia => Theme.Hex(0x28A9B0),
        WorldTheme.Floresta => Theme.Hex(0x2EA65A),
        WorldTheme.Arraial => Theme.Hex(0xE87A24),
        WorldTheme.Rio => Theme.Hex(0xD95C8E),
        WorldTheme.Folclore => Theme.Hex(0x6B5CE7),
        _ => Theme.Primary,
    };

    private static Color GetBiomeFoilColor(WorldTheme? biome, bool collectible, bool hinted)
    {
        if (hinted || collectible)
            return Theme.Hex(0xFFF3B8);

        return biome switch
        {
            WorldTheme.Praia => Theme.Hex(0xD6FAFF),
            WorldTheme.Floresta => Theme.Hex(0xDCFFE6),
            WorldTheme.Arraial => Theme.Hex(0xFFE8C4),
            WorldTheme.Rio => Theme.Hex(0xFFE0F2),
            WorldTheme.Folclore => Theme.Hex(0xE4DFFF),
            _ => Theme.Hex(0xFFFFFF),
        };
    }

    private static void DrawBiomeCornerAccents(Rectangle r, WorldTheme? biome, Color color, bool starCorners)
    {
        const float inset = 13f;
        var accent = biome.HasValue ? GetBiomeAccent(biome).WithAlpha(color.A / 255f) : color;
        if (starCorners)
        {
            Shapes.DrawSparkle(new Vector2(r.X + inset, r.Y + inset), 4.8f, Theme.Yellow.WithAlpha(0.85f));
            Shapes.DrawSparkle(new Vector2(r.X + r.Width - inset, r.Y + inset), 4.8f, Theme.Yellow.WithAlpha(0.85f));
            return;
        }

        Raylib.DrawCircleV(new Vector2(r.X + inset, r.Y + inset), 2.8f, accent);
        Raylib.DrawCircleV(new Vector2(r.X + r.Width - inset, r.Y + inset), 2.8f, accent);
        Raylib.DrawCircleV(new Vector2(r.X + inset, r.Y + r.Height - inset), 2.8f, accent);
        Raylib.DrawCircleV(new Vector2(r.X + r.Width - inset, r.Y + r.Height - inset), 2.8f, accent);
    }

    private static void DrawAuraGlow(Rectangle rect, Color color, float radiusPx)
    {
        var roundness = Math.Clamp((radiusPx * 2f) / MathF.Max(1f, MathF.Min(rect.Width, rect.Height)), 0.1f, 0.45f);
        Raylib.DrawRectangleRounded(rect, roundness, 14, color);
        Raylib.DrawRectangleRoundedLinesEx(rect, roundness, 14, 3.5f, Theme.Yellow.WithAlpha(0.85f));
    }

    /// <summary>Clears all cached tactile card physics states (called cleanly on shutdown — SEC-14).</summary>
    public static void Clear()
    {
        States.Clear();
        _lastSweepFrame = -1;
    }

    private static CardPhysicsState GetOrCreateState(string cardId)
    {
        var safeId = string.IsNullOrWhiteSpace(cardId)
            ? "__anon"
            : cardId.Length <= 96 ? cardId : cardId[..96];

        if (States.TryGetValue(safeId, out var existing))
            return existing;

        if (States.Count >= MaxTrackedCards)
            SweepStaleStates(Input.Frame - 10);

        // Hard O(1) memory cap (SEC-14 / CWE-400): if > MaxTrackedCards unique IDs exist in one frame,
        // return a transient stateless physics object instead of growing the static dictionary unboundedly.
        if (States.Count >= MaxTrackedCards)
        {
            return new CardPhysicsState
            {
                TiltSpring = new VariationalSpring2D(Vector2.Zero, frequencyHz: 3.4f, dampingRatio: 0.88f),
                LiftSpring = new VariationalSpring1D(0f, frequencyHz: 4.0f, dampingRatio: 0.78f),
                Wobble = new InertialSpring1D(halfLifeSeconds: 0.14f),
                LastUpdatedFrame = -1,
            };
        }

        var created = new CardPhysicsState
        {
            TiltSpring = new VariationalSpring2D(Vector2.Zero, frequencyHz: 3.4f, dampingRatio: 0.88f),
            LiftSpring = new VariationalSpring1D(0f, frequencyHz: 4.0f, dampingRatio: 0.78f),
            Wobble = new InertialSpring1D(halfLifeSeconds: 0.14f),
            LastUpdatedFrame = -1,
        };
        States[safeId] = created;
        return created;
    }

    private static void SweepStaleStates(long minKeepFrame)
    {
        if (States.Count == 0) return;

        // Small temporary stack of stale keys only once every 2 seconds (never per frame)
        List<string>? toRemove = null;
        foreach (var kv in States)
        {
            if (kv.Value.LastUpdatedFrame < minKeepFrame)
            {
                toRemove ??= [];
                toRemove.Add(kv.Key);
            }
        }

        if (toRemove is null) return;
        foreach (var k in toRemove)
            States.Remove(k);
    }

    private sealed class CardPhysicsState
    {
        public VariationalSpring2D TiltSpring;
        public VariationalSpring1D LiftSpring;
        public InertialSpring1D Wobble;
        public long LastUpdatedFrame;
    }
}
