using System.Numerics;
using AlphaKids.Domain.Simulation;
using AlphaKids.Game.Animation;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using Raylib_cs;

namespace AlphaKids.Game.Map3D;

/// <summary>
/// Stage 4 Celebratory 3D Treasure Chest for <c>ResultScene</c> (ADR-0006, ADR-0010, ADR-0011):
/// <list type="bullet">
///   <item><b>Sculpted Oak &amp; Embossed Gold Meshes</b> packed via <see cref="CompactVertex16"/> and shaded with
///         <see cref="Stylized3DShaderLibrary"/> + a dedicated warm golden-sunburst <see cref="SphericalHarmonicsL2"/>
///         probe + metallic Fresnel highlights on the gold straps and faceted gemstones.</item>
///   <item><b>Dojo Variational Spring Lid Hinge</b> (<see cref="VariationalSpring1D"/>) giving smooth harmonic overshoot
///         and weighty settle without explicit-Euler instability.</item>
///   <item><b>3D XPBD Rigid Coins &amp; Jewels Fountain</b> (<see cref="XpbdRigidCoins3D"/>) launching 18 golden coins &amp;
///         ruby/sapphire/emerald/amethyst gems that collide, bounce, and settle across the golden pedestal with 0 B/frame GC.</item>
///   <item><b>3D-Only TAA</b> via <see cref="Taa3DPass"/> on High/Ultra (2D Lexend reward cards stay 100 % crisp).</item>
/// </list>
/// </summary>
public sealed class TreasureChest3D : IDisposable
{
    private static readonly Vector3 SunDir = Vector3.Normalize(new Vector3(0.45f, 0.78f, 0.44f));
    private static readonly Vector3 SunColor = new(1.00f, 0.94f, 0.76f);
    private static readonly Vector4 NoFog = new(0f, 0f, 0f, 0f);

    private readonly float _cameraShiftX;
    private readonly SphericalHarmonicsL2 _chestSh;
    private readonly XpbdRigidCoins3D _coins = new();

    private VariationalSpring1D _lidAngleDeg = new(0f, frequencyHz: 2.35f, dampingRatio: 0.44f);
    private VariationalSpring1D _bounceY = new(0f, frequencyHz: 4.20f, dampingRatio: 0.48f);

    private BuiltSculptedMesh _pedestalMesh;
    private BuiltSculptedMesh _bodyWoodMesh;
    private BuiltSculptedMesh _bodyGoldMesh;
    private BuiltSculptedMesh _lidWoodMesh;
    private BuiltSculptedMesh _lidGoldMesh;
    private BuiltSculptedMesh _treasureMoundMesh;
    private BuiltSculptedMesh _coinMesh;
    private readonly BuiltSculptedMesh[] _gemMeshes = new BuiltSculptedMesh[4];

    private float _time;
    private float _openProgress;
    private bool _opening;
    private bool _meshesBuilt;
    private long _totalVramBytes;
    private int _burstCount;
    private Camera3D _camera;
    private bool _disposed;

    public TreasureChest3D(float cameraShiftX = 1.65f)
    {
        _cameraShiftX = cameraShiftX;
        _camera = CreateCamera(cameraShiftX);
        _chestSh = SphericalHarmonicsL2.FromEnvironment(
            skyColor: new Vector3(0.74f, 0.88f, 1.00f),
            groundBounceColor: new Vector3(0.92f, 0.76f, 0.44f), // warm golden pedestal bounce
            sunDirection: SunDir,
            sunColor: SunColor,
            accentDir: new Vector3(-0.35f, 0.25f, 0.90f),
            accentColor: new Vector3(1.00f, 0.84f, 0.40f));
    }

    /// <summary>Modo de Conforto Visual: o baú abre, mas não gira, não flutua e os raios não pulsam.</summary>
    public bool Calm { get; set; }

    public bool OpenTriggered => _opening;
    public bool IsOpen => _lidAngleDeg.Value >= 82f || _openProgress >= 0.85f;
    public float LidAngleDegrees => _lidAngleDeg.Value;
    public int ActiveCoinCount => _coins.Count;

    /// <summary>Opens the treasure chest lid via Dojo variational spring and bursts 18 XPBD golden coins &amp; jewels!</summary>
    public void Open()
    {
        if (_opening) return;
        _opening = true;
        _lidAngleDeg.Target = 104f;
        _lidAngleDeg.AddImpulse(165f);
        _bounceY.AddImpulse(2.65f);
        TriggerBonusCoinBurst();
    }

    /// <summary>Triggers a joyous fountain of 18 XPBD golden coins &amp; faceted gems from inside the open chest.</summary>
    public void TriggerBonusCoinBurst()
    {
        _burstCount++;
        var coinCount = GraphicsQualityRuntime.Features.EffectiveTier == Domain.Progress.GraphicsQualityTier.Low ? 12 : 18;
        _coins.TriggerBurst(coinCount, seed: 77 + (_burstCount * 31));
        _bounceY.AddImpulse(1.55f);
    }

    public void Update(float dt)
    {
        _time += dt;
        if (_opening && _openProgress < 1f)
            _openProgress = Math.Min(1f, _openProgress + (dt * 1.45f));

        _lidAngleDeg.Step(dt);
        _bounceY.Step(dt);
        _coins.Step(dt, floorY: 0.08f, pedestalRadius: 1.54f);
    }

    /// <summary>Projects the chest's opening center into 1280×720 virtual 2D coordinates.</summary>
    public Vector2 GetChestScreenPos() =>
        VirtualScreen.WorldToVirtual(new Vector3(0f, 1.05f, 0f), _camera);

    private Action? _draw3DScene;

    public void Draw(Action? drawSkyBackdrop2D = null)
    {
        if (_disposed) return;
        EnsureMeshesBuilt();
        _camera = CreateCamera(_cameraShiftX);

        var taa = Taa3DPass.Active;
        if (taa is not null)
        {
            // Delegate guardado: converter o método a cada quadro criaria um objeto novo
            taa.Execute3DPass(_camera, _draw3DScene ??= Draw3DChestScene, drawSkyBackdrop2D);
        }
        else
        {
            drawSkyBackdrop2D?.Invoke();
            VirtualScreen.Draw3D(_camera, _draw3DScene ??= Draw3DChestScene);
        }
    }

    private void Draw3DChestScene()
    {
        var shaders3D = Stylized3DShaderLibrary.Active;
        var hasStylized = shaders3D is { IsStylizedReady: true };
        var mat = shaders3D is not null ? shaders3D.StylizedMaterial : default;

        var tris = 0;
        var drawCalls = 0;

        var yawRad = Calm ? 0f : MathF.Sin(_time * 0.85f) * (17f * (MathF.PI / 180f));
        var idleFloat = Calm ? 0f : MathF.Sin(_time * 2.1f) * 0.032f;
        var yLift = Math.Max(0f, _bounceY.Value) + idleFloat;
        var scalePop = 1f + Math.Clamp(_bounceY.Value * 0.22f, 0f, 0.09f);

        // 1. Sculpted Golden-Trimmed Trophy Pedestal (stationary)
        if (_pedestalMesh.IsValid)
        {
            ConfigureShader(shaders3D, hasStylized, metallic: 0.28f, emissive: 0f);
            Raylib.DrawMesh(_pedestalMesh.Mesh, mat, MakeRaylibTransform(Vector3.Zero));
            tris += _pedestalMesh.TriangleCount;
            drawCalls++;
        }

        // Chest root matrix (sys row-vector: S * Ry * T)
        var chestRootSys = Matrix4x4.CreateScale(scalePop)
            * Matrix4x4.CreateRotationY(yawRad)
            * Matrix4x4.CreateTranslation(0f, 0.10f + yLift, 0f);
        var chestRootRay = Matrix4x4.Transpose(chestRootSys);

        // 2. Sculpted Oak Chest Body + Embossed Gold Straps + Treasure Mound
        if (_bodyWoodMesh.IsValid)
        {
            ConfigureShader(shaders3D, hasStylized, metallic: 0.08f, emissive: 0f);
            Raylib.DrawMesh(_bodyWoodMesh.Mesh, mat, chestRootRay);
            tris += _bodyWoodMesh.TriangleCount;
            drawCalls++;
        }

        if (_bodyGoldMesh.IsValid)
        {
            ConfigureShader(shaders3D, hasStylized, metallic: 0.74f, emissive: 0f);
            Raylib.DrawMesh(_bodyGoldMesh.Mesh, mat, chestRootRay);
            tris += _bodyGoldMesh.TriangleCount;
            drawCalls++;
        }

        if (_treasureMoundMesh.IsValid)
        {
            ConfigureShader(shaders3D, hasStylized, metallic: 0.78f, emissive: 0.05f);
            Raylib.DrawMesh(_treasureMoundMesh.Mesh, mat, chestRootRay);
            tris += _treasureMoundMesh.TriangleCount;
            drawCalls++;
        }

        // 3. Dojo Variational Spring Barrel-Vault Hinged Lid
        const float hingeY = 1.05f;
        const float hingeZ = -0.70f;
        var lidOpenRad = -Math.Clamp(_lidAngleDeg.Value, 0f, 118f) * (MathF.PI / 180f);
        var lidLocalSys = Matrix4x4.CreateTranslation(0f, 0f, -hingeZ)
            * Matrix4x4.CreateRotationX(lidOpenRad)
            * Matrix4x4.CreateTranslation(0f, hingeY, hingeZ);
        var lidWorldRay = Matrix4x4.Transpose(lidLocalSys * chestRootSys);

        if (_lidWoodMesh.IsValid)
        {
            ConfigureShader(shaders3D, hasStylized, metallic: 0.08f, emissive: 0f);
            Raylib.DrawMesh(_lidWoodMesh.Mesh, mat, lidWorldRay);
            tris += _lidWoodMesh.TriangleCount;
            drawCalls++;
        }

        if (_lidGoldMesh.IsValid)
        {
            ConfigureShader(shaders3D, hasStylized, metallic: 0.76f, emissive: 0f);
            Raylib.DrawMesh(_lidGoldMesh.Mesh, mat, lidWorldRay);
            tris += _lidGoldMesh.TriangleCount;
            drawCalls++;
        }

        // 4. 3D XPBD Rigid Coins & Faceted Jewels bursting, colliding, and settling!
        if (_coins.IsActive && _coinMesh.IsValid)
        {
            ConfigureShader(shaders3D, hasStylized, metallic: 0.84f, emissive: 0.06f);
            for (var i = 0; i < _coins.Count; i++)
            {
                var p = _coins.GetPosition(i);
                var spin = _coins.GetSpin(i);
                var kind = _coins.GetKind(i);

                var coinSys = Matrix4x4.CreateRotationX(spin * 0.65f)
                    * Matrix4x4.CreateRotationY(spin)
                    * Matrix4x4.CreateTranslation(p)
                    * Matrix4x4.CreateRotationY(yawRad * 0.25f);
                var coinRay = Matrix4x4.Transpose(coinSys);

                if (kind == 0)
                {
                    Raylib.DrawMesh(_coinMesh.Mesh, mat, coinRay);
                    tris += _coinMesh.TriangleCount;
                    drawCalls++;
                }
                else
                {
                    var gemIdx = Math.Clamp(kind - 1, 0, 3);
                    if (_gemMeshes[gemIdx].IsValid)
                    {
                        Raylib.DrawMesh(_gemMeshes[gemIdx].Mesh, mat, coinRay);
                        tris += _gemMeshes[gemIdx].TriangleCount;
                        drawCalls++;
                    }
                }
            }
        }

        // 5. Translucent Golden Celebration Light Beams bursting upward when lid opens
        if (_openProgress > 0.08f)
        {
            Rlgl.PushMatrix();
            Rlgl.Translatef(0f, 0.10f + yLift, 0f);
            Rlgl.Rotatef(yawRad * (180f / MathF.PI), 0f, 1f, 0f);
            DrawGoldenRays();
            Rlgl.PopMatrix();
        }

        GraphicsQualityRuntime.Last3DTriangles = tris;
        GraphicsQualityRuntime.Last3DDrawCalls = drawCalls;
        GraphicsQualityRuntime.Last3DMeshVramBytes = _totalVramBytes;
    }

    private void ConfigureShader(Stylized3DShaderLibrary? lib, bool ready, float metallic, float emissive)
    {
        if (!ready || lib is null) return;
        lib.ConfigureStylizedPass(
            _chestSh,
            _time,
            _camera.Position,
            SunDir,
            SunColor,
            NoFog,
            new Vector2(20f, 50f),
            groundY: 0.04f,
            windStrength: 0f,
            metallic: metallic,
            emissiveBoost: emissive,
            desaturate: 0f);
    }

    private void DrawGoldenRays()
    {
        var intensity = Math.Clamp((_openProgress - 0.08f) / 0.72f, 0f, 1f);
        var pulse = Calm ? 0.88f : 0.88f + (0.12f * MathF.Sin(_time * 4.5f));
        var rayH = 2.45f * intensity * pulse;

        // Additive glow with depth-write disabled -> luminous storybook sunshine with ZERO gray muddiness or occlusion!
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableDepthMask();
        Raylib.BeginBlendMode(BlendMode.Additive);
        try
        {
            Raylib.DrawSphere(new Vector3(0f, 1.24f, 0f), 0.52f * intensity, Theme.Hex(0xFFD24C).WithAlpha(0.26f * intensity));
            Raylib.DrawCylinder(
                new Vector3(0f, 1.05f, 0f),
                1.38f * intensity,
                0.42f,
                rayH,
                16,
                Theme.Hex(0xFFCC44).WithAlpha(0.16f * intensity));
            Raylib.DrawCylinder(
                new Vector3(0f, 1.05f, 0f),
                0.78f * intensity,
                0.22f,
                rayH * 0.92f,
                12,
                Theme.Hex(0xFFF3B0).WithAlpha(0.15f * intensity));
        }
        finally
        {
            Raylib.EndBlendMode();
            Rlgl.DrawRenderBatchActive();
            Rlgl.EnableDepthMask();
        }
    }

    private void EnsureMeshesBuilt()
    {
        if (_meshesBuilt) return;
        _meshesBuilt = true;

        var b = new SculptedMeshBuilder(1024, 1536);

        // 1. Stepped sandstone-cream & royal-bronze-gold pedestal (rich tonal contrast, zero blown-out white!)
        b.Clear();
        b.AddSmoothCylinder(new Vector3(0f, -0.32f, 0f), new Vector3(0f, -0.02f, 0f), 2.08f, 1.88f, 24, Theme.Hex(0xC6A97B), Theme.Hex(0xE6D3AE));
        b.AddSmoothCylinder(new Vector3(0f, -0.02f, 0f), new Vector3(0f, 0.05f, 0f), 1.80f, 1.74f, 24, Theme.Hex(0xBA7E12), Theme.Hex(0xEAB22B));
        b.AddSmoothCylinder(new Vector3(0f, 0.05f, 0f), new Vector3(0f, 0.11f, 0f), 1.66f, 1.60f, 24, Theme.Hex(0xDFC9A1), Theme.Hex(0xF0E0BE));
        _pedestalMesh = b.BuildMesh();

        const float w = 2.16f;
        const float h = 1.04f;
        const float d = 1.38f;

        // 2. Sculpted Oak Chest Body (deep storybook chestnut planks)
        b.Clear();
        var oakTop = Theme.Hex(0x9C5B2A);
        var oakSide = Theme.Hex(0x7F451C);
        var oakDark = Theme.Hex(0x522A0E);
        var oakInner = Theme.Hex(0x3B1D0A);
        b.AddBox(new Vector3(0f, h * 0.5f, 0f), new Vector3(w, h, d), oakTop, oakSide, oakDark);
        b.AddBox(new Vector3(0f, h - 0.03f, 0f), new Vector3(w - 0.24f, 0.10f, d - 0.24f), oakInner, oakInner, oakInner);
        b.AddBox(new Vector3(0f, 0.34f, 0f), new Vector3(w + 0.03f, 0.04f, d + 0.03f), oakDark, oakDark, oakDark);
        b.AddBox(new Vector3(0f, 0.68f, 0f), new Vector3(w + 0.03f, 0.04f, d + 0.03f), oakDark, oakDark, oakDark);
        _bodyWoodMesh = b.BuildMesh();

        // 3. Rich Antique Royal Gold Trim, Corner Brackets & Ornate Keyhole Plate
        b.Clear();
        var goldTop = Theme.Hex(0xEBB534);
        var goldSide = Theme.Hex(0xCC8A18);
        var goldBot = Theme.Hex(0x9A6008);
        b.AddBox(new Vector3(0f, 0.08f, 0f), new Vector3(w + 0.10f, 0.15f, d + 0.10f), goldTop, goldSide, goldBot);
        b.AddBox(new Vector3(0f, h - 0.05f, 0f), new Vector3(w + 0.10f, 0.13f, d + 0.10f), goldTop, goldSide, goldBot);

        float[] xs = [-w * 0.5f, w * 0.5f];
        float[] zs = [-d * 0.5f, d * 0.5f];
        foreach (var cx in xs)
        {
            foreach (var cz in zs)
                b.AddBox(new Vector3(cx, h * 0.5f, cz), new Vector3(0.17f, h + 0.05f, 0.17f), goldTop, goldSide, goldBot);
        }

        b.AddBox(new Vector3(-0.56f, h * 0.5f, (d * 0.5f) + 0.025f), new Vector3(0.14f, h, 0.06f), goldTop, goldSide, goldBot);
        b.AddBox(new Vector3(0.56f, h * 0.5f, (d * 0.5f) + 0.025f), new Vector3(0.14f, h, 0.06f), goldTop, goldSide, goldBot);
        b.AddBox(new Vector3(0f, h - 0.19f, (d * 0.5f) + 0.065f), new Vector3(0.38f, 0.42f, 0.09f), goldTop, goldSide, goldBot);
        b.AddBox(new Vector3(0f, h - 0.22f, (d * 0.5f) + 0.115f), new Vector3(0.08f, 0.16f, 0.03f), oakDark, oakDark, oakDark);
        b.AddSmoothEllipsoid(new Vector3(0f, h - 0.13f, (d * 0.5f) + 0.115f), new Vector3(0.055f), 4, 7, oakDark, oakDark);
        _bodyGoldMesh = b.BuildMesh();

        // 4. Sculpted Barrel-Vault Arched Wood Lid (centered at z=0, local bottom at y=0)
        b.Clear();
        b.AddBarrelArch(Vector3.Zero, w + 0.04f, d + 0.04f, 0.56f, arcSegments: 12, Theme.Hex(0xAA6732), Theme.Hex(0x82491E), oakInner);
        _lidWoodMesh = b.BuildMesh();

        // 5. Curved Embossed Gold Straps wrapping smoothly over the Barrel-Vault Lid + Front Clasp
        b.Clear();
        float[] bandXs = [-w * 0.46f, -0.56f, 0.56f, w * 0.46f];
        foreach (var bx in bandXs)
            b.AddBarrelArch(new Vector3(bx, -0.01f, 0f), 0.15f, d + 0.12f, 0.61f, arcSegments: 12, goldTop, goldSide, goldBot);
        b.AddBox(new Vector3(0f, 0.08f, (d * 0.5f) + 0.05f), new Vector3(0.24f, 0.22f, 0.09f), goldTop, goldSide, goldBot);
        _lidGoldMesh = b.BuildMesh();

        // 6. Shimmering Interior Gold Treasure Pile + Embedded Jewels
        b.Clear();
        b.AddSmoothEllipsoid(new Vector3(-0.42f, 0.90f, -0.04f), new Vector3(0.46f, 0.30f, 0.38f), 6, 10, goldTop, goldSide);
        b.AddSmoothEllipsoid(new Vector3(0.40f, 0.88f, 0.02f), new Vector3(0.44f, 0.28f, 0.36f), 6, 10, goldTop, goldSide);
        b.AddSmoothEllipsoid(new Vector3(0f, 0.96f, 0f), new Vector3(0.56f, 0.34f, 0.44f), 7, 12, Theme.Hex(0xF8CC4E), goldSide);
        b.AddGemOctahedron(new Vector3(-0.30f, 1.15f, 0.14f), 0.13f, 0.16f, 0.13f, Theme.Red, Theme.Hex(0x9E1E2B));
        b.AddGemOctahedron(new Vector3(0.26f, 1.18f, -0.08f), 0.13f, 0.16f, 0.13f, Theme.Primary, Theme.PrimaryDark);
        b.AddGemOctahedron(new Vector3(0.02f, 1.24f, 0.09f), 0.14f, 0.18f, 0.14f, Theme.Green, Theme.GreenDark);
        _treasureMoundMesh = b.BuildMesh();

        // 7. Individual XPBD Gold Coin & 4 Faceted Jewel Meshes
        b.Clear();
        b.AddSmoothCylinder(new Vector3(0f, -0.026f, 0f), new Vector3(0f, 0.026f, 0f), 0.125f, 0.125f, 12, goldSide, Theme.Hex(0xFFD24D));
        _coinMesh = b.BuildMesh();

        Color[] gemTop = [Theme.Hex(0xFF4F6D), Theme.Hex(0x38B6FF), Theme.Hex(0x3CD87A), Theme.Hex(0xBC6CFF)];
        Color[] gemBot = [Theme.Hex(0xA61938), Theme.Hex(0x165DA8), Theme.Hex(0x1A8044), Theme.Hex(0x69269E)];
        for (var g = 0; g < 4; g++)
        {
            b.Clear();
            b.AddGemOctahedron(Vector3.Zero, 0.12f, 0.15f, 0.12f, gemTop[g], gemBot[g]);
            _gemMeshes[g] = b.BuildMesh();
        }

        _totalVramBytes = _pedestalMesh.GpuVramBytes
            + _bodyWoodMesh.GpuVramBytes
            + _bodyGoldMesh.GpuVramBytes
            + _lidWoodMesh.GpuVramBytes
            + _lidGoldMesh.GpuVramBytes
            + _treasureMoundMesh.GpuVramBytes
            + _coinMesh.GpuVramBytes;
        for (var g = 0; g < 4; g++)
            _totalVramBytes += _gemMeshes[g].GpuVramBytes;
    }

    private static Camera3D CreateCamera(float shiftX) => new()
    {
        Position = new Vector3(shiftX, 3.45f, 8.15f),
        Target = new Vector3(shiftX, 1.18f, 0f),
        Up = Vector3.UnitY,
        FovY = 37f,
        Projection = CameraProjection.Perspective,
    };

    private static Matrix4x4 MakeRaylibTransform(Vector3 translation) =>
        Matrix4x4.Transpose(Matrix4x4.CreateTranslation(translation));

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _pedestalMesh.Dispose();
        _bodyWoodMesh.Dispose();
        _bodyGoldMesh.Dispose();
        _lidWoodMesh.Dispose();
        _lidGoldMesh.Dispose();
        _treasureMoundMesh.Dispose();
        _coinMesh.Dispose();
        for (var g = 0; g < 4; g++)
            _gemMeshes[g].Dispose();
        _totalVramBytes = 0;
    }
}
