namespace AlphaKids.Game.Animation;

/// <summary>Lightweight tween and delayed-callback runner owned by each scene or minigame.</summary>
public sealed class Timeline
{
    private readonly List<Entry> _entries = [];

    /// <summary>Runs <paramref name="action"/> once after <paramref name="delaySeconds"/>.</summary>
    public void After(float delaySeconds, Action action)
    {
        _entries.Add(new Entry(delaySeconds, 0f, null, null, action));
    }

    /// <summary>Interpolates a value from 0 to 1 over <paramref name="duration"/> seconds.</summary>
    public void Tween(
        float duration,
        Action<float> onStep,
        Func<float, float>? ease = null,
        float delaySeconds = 0f,
        Action? onComplete = null)
    {
        _entries.Add(new Entry(delaySeconds, MathF.Max(0.0001f, duration), onStep, ease ?? Easing.OutCubic, onComplete));
    }

    public void Clear() => _entries.Clear();

    public void Update(float dt)
    {
        for (var i = 0; i < _entries.Count; i++)
        {
            var e = _entries[i];
            if (e.Done) continue;
            e.Elapsed += dt;
            if (e.Elapsed < e.Delay) continue;

            if (e.Duration <= 0f)
            {
                e.Done = true;
                e.OnComplete?.Invoke();
                continue;
            }

            var t = Math.Clamp((e.Elapsed - e.Delay) / e.Duration, 0f, 1f);
            var eased = e.Ease is not null ? e.Ease(t) : t;
            e.OnStep?.Invoke(eased);

            if (t >= 1f)
            {
                e.Done = true;
                e.OnComplete?.Invoke();
            }
        }

        _entries.RemoveAll(e => e.Done);
    }

    private sealed class Entry(
        float delay,
        float duration,
        Action<float>? onStep,
        Func<float, float>? ease,
        Action? onComplete)
    {
        public float Delay { get; } = delay;
        public float Duration { get; } = duration;
        public Action<float>? OnStep { get; } = onStep;
        public Func<float, float>? Ease { get; } = ease;
        public Action? OnComplete { get; } = onComplete;
        public float Elapsed { get; set; }
        public bool Done { get; set; }
    }
}
