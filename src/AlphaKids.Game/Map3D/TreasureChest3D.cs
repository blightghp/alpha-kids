using System.Numerics;
using AlphaKids.Game.Animation;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using Raylib_cs;

namespace AlphaKids.Game.Map3D;

/// <summary>
/// Animated 3D wooden treasure chest with gold trim, hinged lid, glittering treasure pile,
/// and bursting golden light rays. Rendered inside <see cref="VirtualScreen.Draw3D"/> for <c>ResultScene</c>.
/// </summary>
public sealed class TreasureChest3D
{
    private readonly float _cameraShiftX;
    private float _time;
    private float _openProgress;
    private float _bounceTimer;
    private bool _opening;
    private Camera3D _camera;

    public TreasureChest3D(float cameraShiftX = 1.65f)
    {
        _cameraShiftX = cameraShiftX;
        _camera = CreateCamera(cameraShiftX);
    }

    public bool OpenTriggered => _opening;

    public bool IsOpen => _openProgress >= 0.85f;

    /// <summary>Starts smoothly opening the treasure chest lid.</summary>
    public void Open()
    {
        if (_opening) return;
        _opening = true;
        _bounceTimer = 0.001f;
    }

    public void Update(float dt)
    {
        _time += dt;
        if (_opening && _openProgress < 1f)
            _openProgress = Math.Min(1f, _openProgress + (dt * 1.45f));

        if (_bounceTimer > 0f)
        {
            _bounceTimer += dt;
            if (_bounceTimer > 0.7f) _bounceTimer = 0f;
        }
    }

    /// <summary>Projects the chest's opening center into 1280×720 virtual 2D coordinates.</summary>
    public Vector2 GetChestScreenPos() =>
        VirtualScreen.WorldToVirtual(new Vector3(0f, 1.05f, 0f), _camera);

    public void Draw()
    {
        _camera = CreateCamera(_cameraShiftX);

        VirtualScreen.Draw3D(_camera, () =>
        {
            var yawDeg = MathF.Sin(_time * 0.85f) * 18f;
            var bounceY = _bounceTimer > 0f
                ? MathF.Sin((_bounceTimer / 0.7f) * MathF.PI) * 0.24f
                : MathF.Sin(_time * 2.1f) * 0.04f;
            var scalePop = _bounceTimer > 0f
                ? 1f + (0.07f * MathF.Sin((_bounceTimer / 0.7f) * MathF.PI))
                : 1f;

            // Golden-trimmed pedestal (stationary)
            Raylib.DrawCylinder(new Vector3(0f, -0.28f, 0f), 1.85f, 2.02f, 0.28f, 24, Theme.Hex(0xF5E7C8));
            Raylib.DrawCylinder(new Vector3(0f, -0.02f, 0f), 1.72f, 1.76f, 0.07f, 24, Theme.Yellow);
            Raylib.DrawCylinder(new Vector3(0f, 0.04f, 0f), 1.56f, 1.62f, 0.06f, 24, Theme.Hex(0xFFF6DE));

            Rlgl.PushMatrix();
            Rlgl.Translatef(0f, 0.10f + bounceY, 0f);
            Rlgl.Rotatef(yawDeg, 0f, 1f, 0f);
            Rlgl.Scalef(scalePop, scalePop, scalePop);

            DrawChestBody();
            DrawTreasurePile();
            DrawHingedLid();

            // Translucent golden rays bursting out once lid starts opening
            if (_openProgress > 0.08f)
                DrawGoldenRays();

            Rlgl.PopMatrix();
        });
    }

    private static void DrawChestBody()
    {
        var oak = Theme.Hex(0x9A6132);
        var oakDark = Theme.Hex(0x6E411F);
        var oakInner = Theme.Hex(0x4A2B14);
        var gold = Theme.Hex(0xFFC93C);
        var goldBright = Theme.Hex(0xFFE57F);

        const float w = 2.15f;
        const float h = 1.05f;
        const float d = 1.38f;

        // Main oak chest body
        Raylib.DrawCube(new Vector3(0f, h * 0.5f, 0f), w, h, d, oak);
        // Dark interior recess at top
        Raylib.DrawCube(new Vector3(0f, h - 0.04f, 0f), w - 0.22f, 0.12f, d - 0.22f, oakInner);

        // Horizontal plank shadow lines on front & back
        Raylib.DrawCube(new Vector3(0f, 0.34f, 0f), w + 0.03f, 0.045f, d + 0.03f, oakDark);
        Raylib.DrawCube(new Vector3(0f, 0.68f, 0f), w + 0.03f, 0.045f, d + 0.03f, oakDark);

        // Gold base & rim trim bands
        Raylib.DrawCube(new Vector3(0f, 0.07f, 0f), w + 0.08f, 0.14f, d + 0.08f, gold);
        Raylib.DrawCube(new Vector3(0f, h - 0.05f, 0f), w + 0.08f, 0.12f, d + 0.08f, gold);

        // 4 vertical gold corner brackets
        float[] xs = [-w * 0.5f, w * 0.5f];
        float[] zs = [-d * 0.5f, d * 0.5f];
        foreach (var cx in xs)
        {
            foreach (var cz in zs)
                Raylib.DrawCube(new Vector3(cx, h * 0.5f, cz), 0.16f, h + 0.04f, 0.16f, gold);
        }

        // Front central vertical bands
        Raylib.DrawCube(new Vector3(-0.56f, h * 0.5f, d * 0.5f + 0.02f), 0.13f, h, 0.06f, gold);
        Raylib.DrawCube(new Vector3(0.56f, h * 0.5f, d * 0.5f + 0.02f), 0.13f, h, 0.06f, gold);

        // Ornate front lock plate & keyhole
        Raylib.DrawCube(new Vector3(0f, h - 0.18f, d * 0.5f + 0.06f), 0.36f, 0.40f, 0.09f, goldBright);
        Raylib.DrawCube(new Vector3(0f, h - 0.22f, d * 0.5f + 0.11f), 0.08f, 0.15f, 0.03f, oakDark);
        Raylib.DrawSphere(new Vector3(0f, h - 0.13f, d * 0.5f + 0.11f), 0.055f, oakDark);
    }

    private void DrawTreasurePile()
    {
        var gold = Theme.Hex(0xFFD54F);
        var goldWarm = Theme.Hex(0xFFB300);

        // Mound of shimmering gold coins inside chest
        Raylib.DrawSphere(new Vector3(-0.42f, 0.92f, -0.05f), 0.42f, goldWarm);
        Raylib.DrawSphere(new Vector3(0.38f, 0.90f, 0.02f), 0.40f, goldWarm);
        Raylib.DrawSphere(new Vector3(0f, 0.98f, 0f), 0.48f, gold);

        // Individual gold coins & colorful sparkling gems
        for (var i = 0; i < 6; i++)
        {
            var angle = (i * MathF.PI / 3f) + (_time * 0.4f);
            var rx = MathF.Cos(angle) * 0.52f;
            var rz = MathF.Sin(angle) * 0.28f;
            Raylib.DrawCylinder(new Vector3(rx, 1.06f + ((i % 2) * 0.06f), rz), 0.13f, 0.13f, 0.045f, 10, gold);
        }

        // Jewels (ruby, sapphire, emerald, amethyst)
        Raylib.DrawSphere(new Vector3(-0.28f, 1.16f, 0.12f), 0.12f, Theme.Red);
        Raylib.DrawSphere(new Vector3(0.24f, 1.18f, -0.08f), 0.12f, Theme.Primary);
        Raylib.DrawSphere(new Vector3(0.02f, 1.24f, 0.08f), 0.13f, Theme.Green);
        Raylib.DrawSphere(new Vector3(-0.08f, 1.14f, -0.18f), 0.11f, Theme.Purple);
    }

    private void DrawHingedLid()
    {
        var oak = Theme.Hex(0xA66B38);
        var oakLight = Theme.Hex(0xBC7B43);
        var gold = Theme.Hex(0xFFC93C);

        const float w = 2.18f;
        const float d = 1.40f;
        const float hingeY = 1.05f;
        const float hingeZ = -d * 0.5f;

        var eased = Easing.OutBack(_openProgress);
        var openDeg = Math.Clamp(eased * 102f, 0f, 118f);

        Rlgl.PushMatrix();
        Rlgl.Translatef(0f, hingeY, hingeZ);
        Rlgl.Rotatef(-openDeg, 1f, 0f, 0f);
        Rlgl.Translatef(0f, 0f, d * 0.5f);

        // Lower lid base slab
        Raylib.DrawCube(new Vector3(0f, 0.13f, 0f), w, 0.26f, d, oak);
        // Rounded/stepped arched lid crown
        Raylib.DrawCube(new Vector3(0f, 0.34f, 0f), w - 0.06f, 0.24f, d * 0.78f, oakLight);
        Raylib.DrawCube(new Vector3(0f, 0.48f, 0f), w - 0.12f, 0.12f, d * 0.48f, oak);

        // Gold trim bands wrapping over the arched lid
        float[] bandXs = [-w * 0.46f, -0.56f, 0.56f, w * 0.46f];
        foreach (var bx in bandXs)
        {
            Raylib.DrawCube(new Vector3(bx, 0.14f, 0f), 0.14f, 0.29f, d + 0.06f, gold);
            Raylib.DrawCube(new Vector3(bx, 0.35f, 0f), 0.14f, 0.26f, (d * 0.78f) + 0.06f, gold);
            Raylib.DrawCube(new Vector3(bx, 0.49f, 0f), 0.14f, 0.14f, (d * 0.48f) + 0.06f, gold);
        }

        // Front latch clasp
        Raylib.DrawCube(new Vector3(0f, 0.04f, (d * 0.5f) + 0.04f), 0.22f, 0.20f, 0.08f, Theme.Hex(0xFFE57F));

        Rlgl.PopMatrix();
    }

    private void DrawGoldenRays()
    {
        var intensity = Math.Clamp((_openProgress - 0.08f) / 0.75f, 0f, 1f);
        var pulse = 0.85f + (0.15f * MathF.Sin(_time * 4.5f));
        var rayH = 2.6f * intensity * pulse;

        // Soft glowing core orb above treasure
        Raylib.DrawSphere(new Vector3(0f, 1.30f, 0f), 0.55f * intensity, Theme.Yellow.WithAlpha(0.32f * intensity));

        // Central upward golden light cone
        Raylib.DrawCylinder(
            new Vector3(0f, 1.05f, 0f),
            1.45f * intensity,
            0.48f,
            rayH,
            16,
            Theme.Hex(0xFFE97D).WithAlpha(0.24f * intensity));

        // Inner brighter golden beam
        Raylib.DrawCylinder(
            new Vector3(0f, 1.05f, 0f),
            0.85f * intensity,
            0.25f,
            rayH * 0.92f,
            12,
            Color.White.WithAlpha(0.20f * intensity));

        // Floating golden sparkle cubes rising in the light beam
        for (var i = 0; i < 8; i++)
        {
            var phase = ((_time * 0.65f) + (i * 0.125f)) % 1f;
            var angle = (_time * 1.4f) + (i * 0.9f);
            var r = 0.22f + (phase * 0.65f);
            var pos = new Vector3(MathF.Cos(angle) * r, 1.15f + (phase * 2.1f), MathF.Sin(angle) * r);
            var alpha = (1f - phase) * intensity * 0.9f;
            Raylib.DrawCube(pos, 0.10f, 0.10f, 0.10f, Theme.Yellow.WithAlpha(alpha));
        }
    }

    private static Camera3D CreateCamera(float shiftX) => new()
    {
        Position = new Vector3(shiftX, 3.05f, 7.15f),
        Target = new Vector3(shiftX, 0.92f, 0f),
        Up = Vector3.UnitY,
        FovY = 38f,
        Projection = CameraProjection.Perspective,
    };
}
