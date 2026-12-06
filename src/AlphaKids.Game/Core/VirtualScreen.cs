using System.Numerics;
using Raylib_cs;

namespace AlphaKids.Game.Core;

/// <summary>
/// All game code draws in a fixed virtual resolution of 1280×720. The frame is rendered into an internal
/// render texture scaled by <see cref="RenderScale"/> (1.0× on 8 GB / integrated GPUs for rock-solid 60 FPS;
/// 1.25×–1.5× on mid/high hardware) and letterboxed cleanly into the window.
/// </summary>
public static class VirtualScreen
{
    public const int Width = 1280;
    public const int Height = 720;

    /// <summary>Active internal render scale (1.0f Eco/iGPU .. 1.5f High/dGPU).</summary>
    public static float RenderScale { get; private set; } = 1.0f;

    internal static void SetRenderScale(float scale) =>
        RenderScale = Math.Clamp(scale, 1.0f, 1.5f);

    public static Vector2 Size => new(Width, Height);
    public static Vector2 Center => new(Width / 2f, Height / 2f);
    public static Rectangle Bounds => new(0, 0, Width, Height);

    internal static Camera2D Camera2D => new() { Zoom = RenderScale, Offset = Vector2.Zero, Target = Vector2.Zero, Rotation = 0 };

    /// <summary>
    /// Draws 3D content inside a 2D scene. Usage: <c>VirtualScreen.Draw3D(camera, () =&gt; { Raylib.DrawCube(...); });</c>
    /// Never call BeginMode3D/EndMode3D directly — it would reset the virtual 2D camera.
    /// </summary>
    public static void Draw3D(Camera3D camera, Action draw)
    {
        ArgumentNullException.ThrowIfNull(draw);
        Raylib.EndMode2D();
        Raylib.BeginMode3D(camera);
        draw();
        Raylib.EndMode3D();
        Raylib.BeginMode2D(Camera2D);
    }

    /// <summary>Projects a 3D world position to virtual 2D coordinates (for labels over 3D objects).</summary>
    public static Vector2 WorldToVirtual(Vector3 position, Camera3D camera)
    {
        var p = Raylib.GetWorldToScreenEx(position, camera, (int)(Width * RenderScale), (int)(Height * RenderScale));
        return p / RenderScale;
    }

    /// <summary>Clips drawing to a virtual rectangle. Pair with <see cref="EndClip"/>.</summary>
    public static void BeginClip(Rectangle virtualRect)
    {
        Raylib.BeginScissorMode(
            (int)(virtualRect.X * RenderScale), (int)(virtualRect.Y * RenderScale),
            (int)(virtualRect.Width * RenderScale), (int)(virtualRect.Height * RenderScale));
    }

    public static void EndClip() => Raylib.EndScissorMode();
}
