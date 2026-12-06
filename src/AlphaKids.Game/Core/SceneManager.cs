namespace AlphaKids.Game.Core;

/// <summary>A screen of the game. Scenes draw in virtual coordinates (1280×720).</summary>
public interface IScene
{
    /// <summary>Called when the scene becomes active (after the transition starts).</summary>
    void Enter();

    /// <summary>Called when the scene is removed.</summary>
    void Exit();

    void Update(float dt);

    void Draw();
}

/// <summary>Convenience base class for scenes.</summary>
public abstract class Scene(GameServices services) : IScene
{
    protected GameServices Services { get; } = services;

    /// <summary>Seconds since <see cref="Enter"/>.</summary>
    protected float Time { get; private set; }

    protected Animation.Timeline Timeline { get; } = new();

    protected Animation.ParticleSystem Particles { get; } = new();

    /// <summary>Preferred non-overlapping dock zone for the global WCAG AAA subtitle overlay.</summary>
    public virtual Rendering.SubtitleDockMode SubtitleDock => Rendering.SubtitleDockMode.BottomCenter;

    public virtual void Enter()
    {
    }

    public virtual void Exit()
    {
    }

    public void Update(float dt)
    {
        Time += dt;
        Timeline.Update(dt);
        Particles.Update(dt);
        OnUpdate(dt);
    }

    public void Draw()
    {
        OnDraw();
        Particles.Draw();
    }

    protected abstract void OnUpdate(float dt);

    protected abstract void OnDraw();
}

/// <summary>
/// Stack-based scene manager with fade transitions. <see cref="Go"/> replaces the whole stack;
/// <see cref="Push"/> opens an overlay (the scene below is still drawn, but not updated); <see cref="Pop"/> closes it.
/// </summary>
public sealed class SceneManager
{
    private readonly List<IScene> _stack = [];
    private IScene? _pending;
    private bool _pendingReplace;
    private float _fade; // 0 = clear, 1 = black
    private int _fadeDir; // 1 fading out, -1 fading in
    private const float FadeSpeed = 1f / 0.3f;

    public IScene? Current => _stack.Count > 0 ? _stack[^1] : null;

    public bool IsTransitioning => _fadeDir != 0;

    /// <summary>Replaces all scenes with <paramref name="next"/> using a fade.</summary>
    public void Go(IScene next)
    {
        if (_stack.Count == 0)
        {
            _stack.Add(next);
            next.Enter();
            _fade = 1;
            _fadeDir = -1;
            return;
        }

        _pending = next;
        _pendingReplace = true;
        _fadeDir = 1;
    }

    /// <summary>Opens an overlay scene on top (no fade).</summary>
    public void Push(IScene overlay)
    {
        _stack.Add(overlay);
        overlay.Enter();
    }

    /// <summary>Closes the top overlay.</summary>
    public void Pop()
    {
        if (_stack.Count <= 1) return;
        var top = _stack[^1];
        _stack.RemoveAt(_stack.Count - 1);
        top.Exit();
    }

    public void Update(float dt)
    {
        if (_fadeDir == 1)
        {
            _fade += dt * FadeSpeed;
            if (_fade >= 1)
            {
                _fade = 1;
                if (_pending is not null && _pendingReplace)
                {
                    foreach (var s in _stack) s.Exit();
                    _stack.Clear();
                    _stack.Add(_pending);
                    _pending.Enter();
                    _pending = null;
                }

                _fadeDir = -1;
            }

            return;
        }

        if (_fadeDir == -1)
        {
            _fade -= dt * FadeSpeed;
            if (_fade <= 0)
            {
                _fade = 0;
                _fadeDir = 0;
            }
        }

        Current?.Update(dt);
    }

    public void Draw()
    {
        foreach (var scene in _stack) scene.Draw();
        if (_fade > 0)
        {
            Raylib_cs.Raylib.DrawRectangle(0, 0, VirtualScreen.Width, VirtualScreen.Height,
                new Raylib_cs.Color(30, 25, 50, (int)(255 * _fade)));
        }
    }

    public void Shutdown()
    {
        foreach (var s in _stack) s.Exit();
        _stack.Clear();
    }
}
