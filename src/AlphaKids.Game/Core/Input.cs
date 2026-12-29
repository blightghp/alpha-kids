using System.Numerics;
using Raylib_cs;

namespace AlphaKids.Game.Core;

/// <summary>
/// Zero-allocation continuous movement &amp; action snapshot supporting Keyboard + Gamepad
/// (prepared in Stage P-04 for smooth island camera navigation and future v4.0 2D platformer controls).
/// </summary>
public readonly record struct ContinuousInputState(
    float MoveX,
    float MoveY,
    bool JumpPressed,
    bool JumpHeld,
    bool ActionPressed,
    bool GamepadConnected);

/// <summary>
/// Pointer/keyboard input mapped to virtual coordinates. Mouse and touch are treated the same.
/// Use <see cref="ClickedIn(Rectangle)"/> / <see cref="ConsumeClick"/> so one click is handled by only one widget.
/// </summary>
public static class Input
{
    private static bool _consumed;
    private static Vector2 _lastMouse;
    private static readonly Queue<SimulatedClick> Simulated = new();
    private static SimulatedClick? _activeSim;
    private static int _simReleaseFrame = -1;
    private static bool _headlessOverride;
    private static KeyboardKey _headlessPressedKey = KeyboardKey.Null;
    private static bool _headlessShiftDown;
    private static string _headlessTyped = "";
    private static int _headlessTypedIndex;

    public static Vector2 Mouse { get; private set; }
    public static Vector2 MouseDelta { get; private set; }

    /// <summary>Left button / touch went down this frame.</summary>
    public static bool Pressed { get; private set; }

    /// <summary>Left button / touch is held.</summary>
    public static bool Down { get; private set; }

    /// <summary>Left button / touch went up this frame.</summary>
    public static bool Released { get; private set; }

    public static float Wheel { get; private set; }

    /// <summary>Current frame's continuous keyboard/gamepad input snapshot (zero allocations; v4.0 readiness hook).</summary>
    public static ContinuousInputState Continuous { get; private set; }

    /// <summary>Frame counter since start (used by simulated input &amp; screenshots).</summary>
    public static int Frame { get; private set; }

    /// <summary>
    /// Isolates interactive hover/click/key queries to the topmost scene in <see cref="SceneManager"/>
    /// so scenes drawn underneath an overlay (e.g. <c>ParentalGateOverlay</c>) cannot intercept input.
    /// </summary>
    internal static bool InteractionEnabled { get; set; } = true;

    /// <summary>
    /// <c>--bench-json</c>: mouse, teclado e controle da máquina não chegam ao jogo (um movimento do mouse mudaria o
    /// que se mede). O ponteiro fica parado no centro da tela virtual.
    /// </summary>
    internal static bool DevicesIgnored { get; set; }

    public static bool IsHover(Rectangle r) =>
        InteractionEnabled
        && Mouse.X >= r.X
        && Mouse.X <= r.X + r.Width
        && Mouse.Y >= r.Y
        && Mouse.Y <= r.Y + r.Height;

    public static bool IsHoverCircle(Vector2 center, float radius) =>
        InteractionEnabled && Vector2.Distance(Mouse, center) <= radius;

    /// <summary>True (and consumes the click) when pressed inside <paramref name="r"/> this frame.</summary>
    public static bool ClickedIn(Rectangle r)
    {
        if (!InteractionEnabled || !Pressed || _consumed || !IsHover(r)) return false;
        _consumed = true;
        return true;
    }

    public static bool ClickedInCircle(Vector2 center, float radius)
    {
        if (!InteractionEnabled || !Pressed || _consumed || !IsHoverCircle(center, radius)) return false;
        _consumed = true;
        return true;
    }

    /// <summary>True (and consumes) when a click happened anywhere not yet consumed.</summary>
    public static bool ConsumeClick()
    {
        if (!InteractionEnabled || !Pressed || _consumed) return false;
        _consumed = true;
        return true;
    }

    public static bool KeyPressed(KeyboardKey key) =>
        InteractionEnabled && (_headlessOverride ? (_headlessPressedKey == key && key != KeyboardKey.Null) : (bool)Raylib.IsKeyPressed(key));

    /// <summary>Verdadeiro quando <c>Shift</c> está pressionado (usado por <c>Shift+Tab</c> na navegação por teclado).</summary>
    public static bool IsShiftDown() =>
        InteractionEnabled && (_headlessOverride
            ? _headlessShiftDown
            : Raylib.IsWindowReady() && (Raylib.IsKeyDown(KeyboardKey.LeftShift) || Raylib.IsKeyDown(KeyboardKey.RightShift)));

    /// <summary>Próximo caractere digitado neste quadro (<c>0</c> quando não há mais), usado pelos campos de texto.</summary>
    public static int CharPressed()
    {
        if (!InteractionEnabled)
            return 0;
        if (!_headlessOverride)
            return Raylib.IsWindowReady() ? Raylib.GetCharPressed() : 0;
        return _headlessTypedIndex < _headlessTyped.Length ? _headlessTyped[_headlessTypedIndex++] : 0;
    }

    /// <summary>
    /// Feeds a synthetic input frame for headless SwiftHand state-machine tests in <c>AlphaKids.Game.Tests</c>
    /// without invoking any native Raylib window or OpenGL API.
    /// </summary>
    internal static void SetHeadlessFrameForTest(
        Vector2 mouse,
        bool pressed = false,
        bool down = false,
        bool released = false,
        KeyboardKey pressedKey = KeyboardKey.Null,
        ContinuousInputState? continuous = null,
        bool shiftDown = false,
        string typedText = "")
    {
        _headlessOverride = true;
        Frame++;
        _consumed = false;
        MouseDelta = mouse - Mouse;
        Mouse = mouse;
        _lastMouse = mouse;
        Pressed = pressed;
        Down = down;
        Released = released;
        Wheel = 0f;
        _headlessPressedKey = pressedKey;
        _headlessShiftDown = shiftDown;
        _headlessTyped = typedText;
        _headlessTypedIndex = 0;
        Continuous = continuous ?? default;
    }

    /// <summary>Restores normal Raylib input polling after headless unit tests.</summary>
    internal static void ResetHeadlessForTest()
    {
        _headlessOverride = false;
        _headlessPressedKey = KeyboardKey.Null;
        _headlessShiftDown = false;
        _headlessTyped = "";
        _headlessTypedIndex = 0;
        _consumed = false;
        Pressed = false;
        Down = false;
        Released = false;
        Wheel = 0f;
        Mouse = Vector2.Zero;
        MouseDelta = Vector2.Zero;
        _lastMouse = Vector2.Zero;
        Continuous = default;
        InteractionEnabled = true;
        DevicesIgnored = false;
        UI.KeyboardFocusNav.ResetOnSceneChange();
    }

    /// <summary>Force-consumes any pending click for the remainder of the frame (used on deferred scene transitions).</summary>
    internal static void SuppressRemainingClicksThisFrame() => _consumed = true;

    /// <summary>Queues a simulated click at a virtual position on a given frame (QA automation, --click).</summary>
    public static void Simulate(Vector2 position, int frame) => Simulated.Enqueue(new SimulatedClick(position, frame));

    internal static void Update(Rectangle letterbox, float windowToVirtual)
    {
        Frame++;
        _consumed = false;
        if (DevicesIgnored)
        {
            Mouse = _lastMouse = new Vector2(VirtualScreen.Width * 0.5f, VirtualScreen.Height * 0.5f);
            MouseDelta = Vector2.Zero;
            Pressed = Down = Released = false;
            Wheel = 0f;
            Continuous = default;
            return;
        }

        var raw = Raylib.GetMousePosition();
        var mouse = new Vector2((raw.X - letterbox.X) * windowToVirtual, (raw.Y - letterbox.Y) * windowToVirtual);
        Pressed = Raylib.IsMouseButtonPressed(MouseButton.Left);
        Down = Raylib.IsMouseButtonDown(MouseButton.Left);
        Released = Raylib.IsMouseButtonReleased(MouseButton.Left);
        Wheel = Raylib.GetMouseWheelMove();

        // Simulated input overrides real input on its frames.
        if (_activeSim is { } active)
        {
            mouse = active.Position;
            if (Frame >= _simReleaseFrame)
            {
                Released = true;
                Down = false;
                _activeSim = null;
            }
            else
            {
                Down = true;
            }
        }
        else if (Simulated.Count > 0 && Simulated.Peek().Frame <= Frame)
        {
            var sim = Simulated.Dequeue();
            mouse = sim.Position;
            Pressed = true;
            Down = true;
            _activeSim = sim;
            _simReleaseFrame = Frame + 2;
        }

        Mouse = mouse;
        MouseDelta = Mouse - _lastMouse;
        _lastMouse = Mouse;

        // Continuous Keyboard + Gamepad snapshot (zero allocations; respects InteractionEnabled overlay isolation)
        var moveX = 0f;
        var moveY = 0f;
        var jumpPressed = false;
        var jumpHeld = false;
        var actionPressed = false;
        var padConnected = false;

        if (InteractionEnabled)
        {
            if (Raylib.IsKeyDown(KeyboardKey.Right) || Raylib.IsKeyDown(KeyboardKey.D)) moveX += 1f;
            if (Raylib.IsKeyDown(KeyboardKey.Left) || Raylib.IsKeyDown(KeyboardKey.A)) moveX -= 1f;
            if (Raylib.IsKeyDown(KeyboardKey.Down) || Raylib.IsKeyDown(KeyboardKey.S)) moveY += 1f;
            if (Raylib.IsKeyDown(KeyboardKey.Up) || Raylib.IsKeyDown(KeyboardKey.W)) moveY -= 1f;

            jumpPressed = Raylib.IsKeyPressed(KeyboardKey.Space) || Raylib.IsKeyPressed(KeyboardKey.Up) || Raylib.IsKeyPressed(KeyboardKey.W);
            jumpHeld = Raylib.IsKeyDown(KeyboardKey.Space) || Raylib.IsKeyDown(KeyboardKey.Up) || Raylib.IsKeyDown(KeyboardKey.W);
            actionPressed = Raylib.IsKeyPressed(KeyboardKey.E) || Raylib.IsKeyPressed(KeyboardKey.Enter);

            if (Raylib.IsGamepadAvailable(0))
            {
                padConnected = true;
                var ax = Raylib.GetGamepadAxisMovement(0, GamepadAxis.LeftX);
                var ay = Raylib.GetGamepadAxisMovement(0, GamepadAxis.LeftY);
                if (MathF.Abs(ax) > 0.18f) moveX = Math.Clamp(moveX + ax, -1f, 1f);
                if (MathF.Abs(ay) > 0.18f) moveY = Math.Clamp(moveY + ay, -1f, 1f);
                if (Raylib.IsGamepadButtonPressed(0, GamepadButton.RightFaceDown)) jumpPressed = true;
                if (Raylib.IsGamepadButtonDown(0, GamepadButton.RightFaceDown)) jumpHeld = true;
                if (Raylib.IsGamepadButtonPressed(0, GamepadButton.RightFaceRight)) actionPressed = true;
            }
        }

        Continuous = new ContinuousInputState(
            Math.Clamp(moveX, -1f, 1f),
            Math.Clamp(moveY, -1f, 1f),
            jumpPressed,
            jumpHeld,
            actionPressed,
            padConnected);
    }

    private readonly record struct SimulatedClick(Vector2 Position, int Frame);
}
