namespace AlphaKids.Game.Animation;

/// <summary>Standard easing functions for 2D/3D game animations. Input <c>t</c> is clamped to [0, 1].</summary>
public static class Easing
{
    public static float Linear(float t) => Math.Clamp(t, 0f, 1f);

    public static float OutQuad(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return 1f - ((1f - t) * (1f - t));
    }

    public static float InOutQuad(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t < 0.5f ? 2f * t * t : 1f - (MathF.Pow((-2f * t) + 2f, 2f) / 2f);
    }

    public static float OutCubic(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return 1f - MathF.Pow(1f - t, 3f);
    }

    public static float InOutCubic(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t < 0.5f ? 4f * t * t * t : 1f - (MathF.Pow((-2f * t) + 2f, 3f) / 2f);
    }

    /// <summary>Playful overshoot ideal for buttons, popups and rewards.</summary>
    public static float OutBack(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        return 1f + (c3 * MathF.Pow(t - 1f, 3f)) + (c1 * MathF.Pow(t - 1f, 2f));
    }

    public static float OutElastic(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        if (t is <= 0f or >= 1f) return t;
        const float c4 = 2f * MathF.PI / 3f;
        return (MathF.Pow(2f, -10f * t) * MathF.Sin(((t * 10f) - 0.75f) * c4)) + 1f;
    }

    public static float OutBounce(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        const float n1 = 7.5625f;
        const float d1 = 2.75f;
        if (t < 1f / d1) return n1 * t * t;
        if (t < 2f / d1) return (n1 * (t -= 1.5f / d1) * t) + 0.75f;
        if (t < 2.5f / d1) return (n1 * (t -= 2.25f / d1) * t) + 0.9375f;
        return (n1 * (t -= 2.625f / d1) * t) + 0.984375f;
    }

    public static float SmoothPulse(float time, float speed = 3f) => 0.5f + (0.5f * MathF.Sin(time * speed));

    public static float Lerp(float a, float b, float t) => a + ((b - a) * t);
}
