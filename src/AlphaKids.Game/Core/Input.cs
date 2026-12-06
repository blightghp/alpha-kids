using System.Numerics;
using Raylib_cs;

namespace AlphaKids.Game.Core;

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

    public static Vector2 Mouse { get; private set; }
    public static Vector2 MouseDelta { get; private set; }

    /// <summary>Left button / touch went down this frame.</summary>
    public static bool Pressed { get; private set; }

    /// <summary>Left button / touch is held.</summary>
    public static bool Down { get; private set; }

    /// <summary>Left button / touch went up this frame.</summary>
    public static bool Released { get; private set; }

    public static float Wheel { get; private set; }

    /// <summary>Frame counter since start (used by simulated input &amp; screenshots).</summary>
    public static int Frame { get; private set; }

    /// <summary>
    /// Isolates interactive hover/click/key queries to the topmost scene in <see cref="SceneManager"/>
    /// so scenes drawn underneath an overlay (e.g. <c>ParentalGateOverlay</c>) cannot intercept input.
    /// </summary>
    internal static bool InteractionEnabled { get; set; } = true;

    public static bool IsHover(Rectangle r) => InteractionEnabled && Raylib.CheckCollisionPointRec(Mouse, r);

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

    public static bool KeyPressed(KeyboardKey key) => InteractionEnabled && Raylib.IsKeyPressed(key);

    /// <summary>Force-consumes any pending click for the remainder of the frame (used on deferred scene transitions).</summary>
    internal static void SuppressRemainingClicksThisFrame() => _consumed = true;

    /// <summary>Queues a simulated click at a virtual position on a given frame (QA automation, --click).</summary>
    public static void Simulate(Vector2 position, int frame) => Simulated.Enqueue(new SimulatedClick(position, frame));

    internal static void Update(Rectangle letterbox, float windowToVirtual)
    {
        Frame++;
        _consumed = false;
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
    }

    private readonly record struct SimulatedClick(Vector2 Position, int Frame);
}
