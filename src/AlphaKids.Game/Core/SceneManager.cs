namespace AlphaKids.Game.Core;

/// <summary>A screen of the game. Scenes draw in virtual coordinates (1280×720).</summary>
public interface IScene
{
    /// <summary>Called when the scene becomes active (after the transition starts).</summary>
    void Enter();

    /// <summary>Called when the scene is removed.</summary>
    void Exit();

    /// <summary>
    /// Optional deterministic fixed-step simulation hook (<c>fixedDt = 1/60 s</c>) prepared in Stage P-06
    /// for <c>v4.0.0</c> Semi-Implicit Euler physics and 2D skeletal/XPBD updates. Default no-op.
    /// </summary>
    void FixedUpdate(float fixedDt)
    {
    }

    void Update(float dt);

    /// <summary>Optional safe screen strip preventing subtitle collisions with headers, Zona A, or CTAs.</summary>
    Rendering.SubtitleSafeBand? SubtitleSafeArea => null;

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

    /// <summary>Optional explicit safe strip for collision-free WCAG AAA subtitle docking.</summary>
    public virtual Rendering.SubtitleSafeBand? SubtitleSafeArea => null;

    public virtual void Enter()
    {
    }

    public virtual void Exit()
    {
    }

    public void FixedUpdate(float fixedDt) => OnFixedUpdate(fixedDt);

    protected virtual void OnFixedUpdate(float fixedDt)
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
/// Stack-based scene manager with fade transitions, atomic deferred transition queue,
/// zero-allocation draw snapshots, and overlay input isolation (ADR-0013 / Stage P-01).
/// <see cref="Go"/> replaces the whole stack; <see cref="Push"/> opens an overlay (the scene below
/// is still drawn for visual context, but isolated from input and updates); <see cref="Pop"/> closes it.
/// Calling <see cref="Push"/>, <see cref="Pop"/>, or <see cref="Go"/> from inside <see cref="IScene.Draw"/>
/// (IMGUI button handlers) is deferred safely until after the active draw pass completes,
/// eliminating re-entrant <see cref="InvalidOperationException"/> crashes.
/// </summary>
public sealed class SceneManager
{
    private const float FadeSpeed = 1f / 0.3f;
    private const int MaxFlushIterations = 32;

    private readonly List<IScene> _stack = new(8);
    private readonly Queue<SceneCommand> _pendingCommands = new(8);
    private readonly Action<float> _drawFadeOverlay;
    private IScene?[] _drawSnapshot = new IScene?[8];

    private IScene? _pending;
    private bool _pendingReplace;
    private float _fade; // 0 = clear, 1 = black
    private int _fadeDir; // 1 fading out, -1 fading in
    private bool _isDrawing;

    public SceneManager(Action<float>? drawFadeOverlay = null)
    {
        _drawFadeOverlay = drawFadeOverlay ?? DefaultDrawFadeOverlay;
    }

    /// <summary>Optional zero-PII diagnostic hook invoked on scene transitions (<c>action</c>, <c>sceneTypeName</c>).</summary>
    public Action<string, string>? OnSceneTransition { get; set; }

    /// <summary>Chamado com a cena que vai entrar no lugar das outras, depois de elas saírem.</summary>
    public Action<IScene>? BeforeEnter { get; set; }

    public IScene? Current => _stack.Count > 0 ? _stack[^1] : null;

    public int StackDepth => _stack.Count;

    public bool IsTransitioning => _fadeDir != 0;

    /// <summary>Most recent sub-step interpolation factor <c>alpha ∈ [0, 1)</c> supplied to <see cref="Draw(float)"/>.</summary>
    public float LastDrawInterpolationAlpha { get; private set; }

    /// <summary>Replaces all scenes with <paramref name="next"/> using a fade.</summary>
    public void Go(IScene next)
    {
        ArgumentNullException.ThrowIfNull(next);
        if (_isDrawing)
        {
            Input.SuppressRemainingClicksThisFrame();
            _pendingCommands.Enqueue(new SceneCommand(SceneCommandKind.Go, next));
            return;
        }

        ApplyGo(next);
    }

    /// <summary>Opens an overlay scene on top (no fade).</summary>
    public void Push(IScene overlay)
    {
        ArgumentNullException.ThrowIfNull(overlay);
        if (_isDrawing)
        {
            Input.SuppressRemainingClicksThisFrame();
            _pendingCommands.Enqueue(new SceneCommand(SceneCommandKind.Push, overlay));
            return;
        }

        ApplyPush(overlay);
    }

    /// <summary>Closes the top overlay.</summary>
    public void Pop()
    {
        if (_isDrawing)
        {
            Input.SuppressRemainingClicksThisFrame();
            _pendingCommands.Enqueue(new SceneCommand(SceneCommandKind.Pop, null));
            return;
        }

        ApplyPop();
    }

    /// <summary>Applies any deferred <see cref="Push"/>, <see cref="Pop"/>, or <see cref="Go"/> commands atomically.</summary>
    public void FlushPendingCommands()
    {
        if (_isDrawing || _pendingCommands.Count == 0)
            return;

        var guard = 0;
        while (_pendingCommands.Count > 0 && guard < MaxFlushIterations)
        {
            guard++;
            var cmd = _pendingCommands.Dequeue();
            switch (cmd.Kind)
            {
                case SceneCommandKind.Push when cmd.Scene is not null:
                    ApplyPush(cmd.Scene);
                    break;
                case SceneCommandKind.Pop:
                    ApplyPop();
                    break;
                case SceneCommandKind.Go when cmd.Scene is not null:
                    ApplyGo(cmd.Scene);
                    break;
            }
        }
    }

    /// <summary>Executes one deterministic fixed simulation step (<c>1/60 s</c>) on the active scene (v4.0 readiness).</summary>
    public void FixedUpdate(float fixedDt)
    {
        FlushPendingCommands();
        if (_fadeDir != 1)
            Current?.FixedUpdate(fixedDt);
    }

    public void Update(float dt)
    {
        FlushPendingCommands();

        if (_fadeDir == 1)
        {
            _fade += dt * FadeSpeed;
            if (_fade >= 1f)
            {
                _fade = 1f;
                if (_pending is not null && _pendingReplace)
                {
                    var next = _pending;
                    _pending = null;
                    _pendingReplace = false;
                    ExitAndClearStackLifo();
                    UI.KeyboardFocusNav.ResetOnSceneChange();
                    BeforeEnter?.Invoke(next);
                    _stack.Add(next);
                    NotifyTransition("Enter", next);
                    next.Enter();
                }

                _fadeDir = -1;
            }

            return;
        }

        if (_fadeDir == -1)
        {
            _fade -= dt * FadeSpeed;
            if (_fade <= 0f)
            {
                _fade = 0f;
                _fadeDir = 0;
            }
        }

        Current?.Update(dt);
        FlushPendingCommands();
    }

    public void Draw() => Draw(LastDrawInterpolationAlpha);

    public void Draw(float interpolationAlpha)
    {
        LastDrawInterpolationAlpha = float.IsFinite(interpolationAlpha)
            ? Math.Clamp(interpolationAlpha, 0f, MathF.BitDecrement(1f))
            : 0f;

        var count = _stack.Count;
        if (count > _drawSnapshot.Length)
            _drawSnapshot = new IScene?[Math.Max(count, _drawSnapshot.Length * 2)];

        for (var i = 0; i < count; i++)
            _drawSnapshot[i] = _stack[i];

        var previousInteraction = Input.InteractionEnabled;
        _isDrawing = true;
        try
        {
            for (var i = 0; i < count; i++)
            {
                var scene = _drawSnapshot[i];
                _drawSnapshot[i] = null;
                if (scene is null) continue;

                // Only the topmost scene is interactive (and never while fading out); underlying scenes render without input bleed.
                Input.InteractionEnabled = previousInteraction && (i == count - 1) && (_fadeDir != 1);
                scene.Draw();
            }

            UI.KeyboardFocusNav.DrawPendingFocusOverlayAndEndFrame();

            if (_fade > 0f)
                _drawFadeOverlay(_fade);
        }
        finally
        {
            for (var i = 0; i < count; i++)
                _drawSnapshot[i] = null;
            Input.InteractionEnabled = previousInteraction;
            _isDrawing = false;
        }

        FlushPendingCommands();
    }

    public void Shutdown()
    {
        _pendingCommands.Clear();
        _pending = null;
        _pendingReplace = false;
        _fade = 0f;
        _fadeDir = 0;
        UI.KeyboardFocusNav.ResetOnSceneChange();
        ExitAndClearStackLifo();
    }

    private void ApplyGo(IScene next)
    {
        NotifyTransition("Go", next);
        if (_stack.Count == 0)
        {
            UI.KeyboardFocusNav.ResetOnSceneChange();
            BeforeEnter?.Invoke(next);
            _stack.Add(next);
            NotifyTransition("Enter", next);
            next.Enter();
            _fade = 1f;
            _fadeDir = -1;
            return;
        }

        _pending = next;
        _pendingReplace = true;
        _fadeDir = 1;
    }

    private void ApplyPush(IScene overlay)
    {
        UI.KeyboardFocusNav.ResetOnSceneChange();
        _stack.Add(overlay);
        NotifyTransition("Push", overlay);
        overlay.Enter();
    }

    private void ApplyPop()
    {
        if (_stack.Count <= 1) return;
        UI.KeyboardFocusNav.ResetOnSceneChange();
        var top = _stack[^1];
        _stack.RemoveAt(_stack.Count - 1);
        NotifyTransition("Pop", top);
        top.Exit();
        if (top is IDisposable disposable)
            disposable.Dispose();
    }

    private void ExitAndClearStackLifo()
    {
        while (_stack.Count > 0)
        {
            var top = _stack[^1];
            _stack.RemoveAt(_stack.Count - 1);
            NotifyTransition("Exit", top);
            top.Exit();
            if (top is IDisposable disposable)
                disposable.Dispose();
        }
    }

    private void NotifyTransition(string action, IScene scene)
    {
        try
        {
            OnSceneTransition?.Invoke(action, scene.GetType().Name);
        }
        catch
        {
            // Diagnostic hooks must never interrupt scene lifecycle.
        }
    }

    private static void DefaultDrawFadeOverlay(float fade)
    {
        Raylib_cs.Raylib.DrawRectangle(
            0,
            0,
            VirtualScreen.Width,
            VirtualScreen.Height,
            new Raylib_cs.Color(30, 25, 50, (int)(255 * Math.Clamp(fade, 0f, 1f))));
    }

    private enum SceneCommandKind : byte
    {
        Push = 0,
        Pop = 1,
        Go = 2,
    }

    private readonly record struct SceneCommand(SceneCommandKind Kind, IScene? Scene);
}
