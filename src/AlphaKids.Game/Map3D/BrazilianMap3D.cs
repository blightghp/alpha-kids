using System.Numerics;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Simulation;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Animation;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using Raylib_cs;

namespace AlphaKids.Game.Map3D;

/// <summary>
/// Stage 4 / P-05 / P-06 Interactive 3D Brazilian Archipelago map (ADR-0006, ADR-0009, ADR-0010, ADR-0011):
/// <list type="bullet">
///   <item><b>5 Sculpted Static Batched Island Meshes</b> (1 draw call / island) + Island 6 (*A Torre Cifra-Cinza*) northern silhouette.</item>
///   <item><b>Trochoidal Gerstner Ocean Shader</b>, <b>Dual Quaternion Skinning (DQS) + 5-joint FABRIK Leaping Pink Boto</b>, and CPU Frustum + 64×36 Software Hi-Z Culling.</item>
///   <item>Modularized in Stage P-06 across <c>BrazilianMap3D.cs</c>, <c>BrazilianMap3D.ArchipelagoDraw.cs</c>, and <c>BrazilianMap3D.MeshBuilders.cs</c>.</item>
/// </list>
/// </summary>
public sealed partial class BrazilianMap3D : IDisposable
{
    private static readonly Vector3[] IslandAnchors =
    [
        new(-6.75f, 0f, 1.75f),  // 1: Praia das Vogais
        new(-3.40f, 0f, -1.65f), // 2: Floresta Amazônica
        new(0.00f, 0f, 1.35f),   // 3: Arraial Junino
        new(3.45f, 0f, -1.60f),  // 4: Rio dos Botos
        new(6.80f, 0f, 1.45f),   // 5: Sítio do Folclore
    ];

    private static readonly WorldTheme[] IslandThemes =
    [
        WorldTheme.Praia,
        WorldTheme.Floresta,
        WorldTheme.Arraial,
        WorldTheme.Rio,
        WorldTheme.Folclore,
    ];

    private static readonly Vector3 SunDir = Vector3.Normalize(new Vector3(0.58f, 0.76f, 0.32f));
    private static readonly Vector3 SunColor = new(1.00f, 0.95f, 0.82f);
    private static readonly Vector3 SkyHorizonColor = new(0.73f, 0.92f, 0.99f);
    private static readonly Vector3 DeepSeaColor = new(0.08f, 0.50f, 0.67f);
    private static readonly Vector3 ShallowSeaColor = new(0.22f, 0.84f, 0.82f);
    private static readonly Vector4 FogColor = new(0.73f, 0.92f, 0.99f, 0.72f);
    private static readonly Vector2 FogRange = new(21f, 44f);

    private readonly SphericalHarmonicsL2[] _islandSh = new SphericalHarmonicsL2[5];
    private readonly SphericalHarmonicsL2 _neutralSh;
    private readonly BuiltSculptedMesh[] _islandMeshes = new BuiltSculptedMesh[5];
    private BuiltSculptedMesh _oceanMesh;
    private BuiltSculptedMesh _buoyUnlockedMesh;
    private BuiltSculptedMesh _buoyLockedMesh;
    private BuiltSculptedMesh _cloudMesh;
    private BuiltSculptedMesh _sailboatMesh;
    private BuiltSculptedMesh _beaconMesh;
    private BuiltSculptedMesh _flameMesh;
    private BuiltSculptedMesh _torreCifraCinzaMesh; // Stage P-05: Distant northern silhouette of Island 6 (A Torre Cifra-Cinza — v4.0!)

    // Stage 4: Dynamic DQS + 5-joint FABRIK Leaping Pink Boto (zero alloc per frame!)
    private BuiltSculptedMesh _botoMesh;
    private Vector3[] _botoRestPos = [];
    private Vector3[] _botoRestNorm = [];
    private byte[] _botoBoneA = [];
    private byte[] _botoBoneB = [];
    private float[] _botoWeightA = [];
    private Vector3[] _botoSkinnedPos = [];
    private Vector3[] _botoSkinnedNorm = [];
    private readonly FabrikChain2D _botoSpine;
    private readonly DualQuaternion[] _botoBoneDq = new DualQuaternion[5];
    private readonly Vector3[] _botoRestJoints =
    [
        new(-0.46f, 0f, 0f),
        new(-0.22f, 0f, 0f),
        new(0.02f, 0f, 0f),
        new(0.25f, 0f, 0f),
        new(0.47f, 0f, 0f),
    ];

    // Stage 4: Zero-allocation Culling & UMA Ring Buffer Planner
    private readonly SoftwareHiZBuffer _hiZ = new();
    private readonly TripleRingAllocator _umaRing = new();

    private readonly float[] _riseProgress = [1f, 1f, 1f, 1f, 1f];
    private readonly bool[] _rising = new bool[5];
    private float _time;
    private Vector3 _focusOffset;
    private Camera3D _camera;
    private GraphicsQualityTier _builtTier = (GraphicsQualityTier)(-1);
    private int _builtOceanOctaves = -1;
    private long _totalMeshVramBytes;
    private bool _disposed;

    public BrazilianMap3D()
    {
        for (var i = 0; i < 5; i++)
            _islandSh[i] = SphericalHarmonicsL2.ForBiome(IslandThemes[i]);

        _neutralSh = SphericalHarmonicsL2.ForBiome(WorldTheme.Praia);
        _botoSpine = new FabrikChain2D(
        [
            new Vector2(-0.46f, 0f),
            new Vector2(-0.22f, 0f),
            new Vector2(0.02f, 0f),
            new Vector2(0.25f, 0f),
            new Vector2(0.47f, 0f),
        ]);
        _camera = CreateCamera(0f, Vector3.Zero);
    }

    public Camera3D Camera => _camera;

    /// <summary>Starts the smooth "island rising from the sea" animation for a newly unlocked world (1..5).</summary>
    public void TriggerUnlockRise(int worldId)
    {
        var idx = worldId - 1;
        if (idx is < 0 or >= 5) return;
        _riseProgress[idx] = 0f;
        _rising[idx] = true;
    }

    public void Update(float dt, int? focusWorldId)
    {
        _time += dt;

        for (var i = 0; i < 5; i++)
        {
            if (!_rising[i]) continue;
            _riseProgress[i] = Math.Min(1f, _riseProgress[i] + (dt * 0.78f));
            if (_riseProgress[i] >= 1f) _rising[i] = false;
        }

        // Gentle camera focus shift toward hovered/selected island
        var desiredOffset = Vector3.Zero;
        if (focusWorldId is >= 1 and <= 5)
        {
            var anchor = IslandAnchors[focusWorldId.Value - 1];
            desiredOffset = new Vector3(anchor.X * 0.14f, 0f, anchor.Z * 0.12f);
        }

        var blend = 1f - MathF.Exp(-3.5f * dt);
        _focusOffset = Vector3.Lerp(_focusOffset, desiredOffset, blend);
        _camera = CreateCamera(_time, _focusOffset);
    }

    /// <summary>Projects a 3D world position above an island into 1280×720 virtual 2D screen coordinates.</summary>
    public Vector2 GetIslandScreenPos(int worldId, float yOffset = 2.48f)
    {
        var idx = Math.Clamp(worldId - 1, 0, 4);
        var pos = GetIslandPosition(idx) + new Vector3(0f, yOffset, 0f);
        return VirtualScreen.WorldToVirtual(pos, _camera);
    }

    /// <summary>Projects the center base of an island to 2D virtual coordinates (for direct island click).</summary>
    public Vector2 GetIslandBaseScreenPos(int worldId)
    {
        var idx = Math.Clamp(worldId - 1, 0, 4);
        var pos = GetIslandPosition(idx) + new Vector3(0f, 0.55f, 0f);
        return VirtualScreen.WorldToVirtual(pos, _camera);
    }

    /// <summary>Projects the northeastern horizon silhouette of Island 6 (A Torre Cifra-Cinza — right beyond Island 5!) onto 2D coords.</summary>
    public Vector2 GetIsland6ScreenPos() =>
        VirtualScreen.WorldToVirtual(new Vector3(8.5f, 2.35f, -7.4f), _camera);

    public void Draw(
        IReadOnlyCollection<int> unlockedWorlds,
        int recommendedWorldId,
        int? selectedWorldId,
        int? hoveredWorldId,
        IReadOnlyDictionary<int, float>? worldProgress = null)
    {
        if (_disposed) return;

        var features = GraphicsQualityRuntime.Features;
        EnsureMeshesBuilt(features);

        _umaRing.BeginFrame();
        UpdateLeapingBotoDqsMesh();

        // Execute entire 3D archipelago pass through RenderPassGraph (FSR 1.0 on Low/Medium, TAA 3D on High/Ultra; 2D Lexend stays 1.0x native!)
        var passGraph = RenderPassGraph.Active;
        if (passGraph is not null)
        {
            passGraph.ExecuteWorld3DPass(
                _camera,
                () => Draw3DArchipelago(unlockedWorlds, recommendedWorldId, selectedWorldId, hoveredWorldId, features, worldProgress),
                drawSkyBackdrop2D: DrawTropicalSkyBackdrop2D);
        }
        else
        {
            DrawTropicalSkyBackdrop2D();
            VirtualScreen.Draw3D(_camera, () => Draw3DArchipelago(unlockedWorlds, recommendedWorldId, selectedWorldId, hoveredWorldId, features, worldProgress));
        }
    }

    private void DrawTropicalSkyBackdrop2D()
    {
        // Rich layered sunlit Brazilian sky gradient behind the softly alpha-feathered Gerstner horizon
        Raylib.DrawRectangleGradientV(0, 0, VirtualScreen.Width, 230, Theme.Hex(0x3DA3EB), Theme.Hex(0x88DCFC));
        Raylib.DrawRectangleGradientV(0, 230, VirtualScreen.Width, VirtualScreen.Height - 230, Theme.Hex(0x88DCFC), Theme.Hex(0xC8F4FF));

        // Warm golden horizon haze glow right above the ocean skyline
        Raylib.DrawRectangleGradientV(0, 145, VirtualScreen.Width, 145, Theme.Hex(0xFFF3C4).WithAlpha(0f), Theme.Hex(0xFFE9A0).WithAlpha(0.38f));

        // Sunlit tropical sun orb in upper-right sky (clearly visible below top HUD bar!)
        var sunPos = new Vector2(1148f, 134f);
        Raylib.DrawCircleGradient(sunPos, 132f, Theme.Hex(0xFFE785).WithAlpha(0.55f), Theme.Hex(0xFFE785).WithAlpha(0f));
        Raylib.DrawCircleGradient(sunPos, 66f, Theme.Hex(0xFFF6C2).WithAlpha(0.78f), Theme.Hex(0xFFF6C2).WithAlpha(0f));
        Raylib.DrawCircleV(sunPos, 30f, Theme.Hex(0xFFF9D6));

        // Soft distant painterly 2D clouds high along horizon
        var cloudAlpha = 0.48f;
        for (var i = 0; i < 4; i++)
        {
            var cx = ((i * 330f) + (_time * (5.5f + (i * 1.4f)))) % (VirtualScreen.Width + 240f) - 120f;
            var cy = 122f + ((i % 2) * 28f);
            Raylib.DrawEllipse((int)cx, (int)cy, 92f, 20f, Color.White.WithAlpha(cloudAlpha));
            Raylib.DrawEllipse((int)(cx - 32f), (int)(cy + 5f), 54f, 15f, Color.White.WithAlpha(cloudAlpha * 0.85f));
            Raylib.DrawEllipse((int)(cx + 40f), (int)(cy + 4f), 60f, 16f, Color.White.WithAlpha(cloudAlpha * 0.85f));
        }
    }

    private void DrawTranslucentAccents(IReadOnlyCollection<int> unlockedWorlds, GraphicsFeatureSet features)
    {
        for (var i = 0; i < 5; i++)
        {
            var worldId = i + 1;
            var pos = GetIslandPosition(i);

            // Rising celebration splash when unlocking an island
            if (_rising[i])
            {
                var splashR = 2.0f + (_riseProgress[i] * 1.5f);
                Raylib.DrawCircle3D(new Vector3(pos.X, -0.22f, pos.Z), splashR, Vector3.UnitX, 90f, Theme.Yellow.WithAlpha(1f - _riseProgress[i]));
            }

            // Clean subtle mist rings around locked islands (zero opaque/gray floating blobs!)
            if (!unlockedWorlds.Contains(worldId))
            {
                var drift = MathF.Sin((_time * 0.85f) + i) * 0.12f;
                var mistRing = Theme.Hex(0xE8F6FF).WithAlpha(0.36f);
                Raylib.DrawCircle3D(pos + new Vector3(drift, 0.28f, 0f), 2.02f, Vector3.UnitX, 90f, mistRing);
                Raylib.DrawCircle3D(pos + new Vector3(-drift, 0.44f, 0f), 1.82f, Vector3.UnitX, 90f, mistRing.WithAlpha(0.24f));
            }
            else if (worldId == 5)
            {
                // Orbiting warm golden fireflies on Sítio do Folclore
                var count = features.EffectiveTier == GraphicsQualityTier.Low ? 4 : 7;
                for (var f = 0; f < count; f++)
                {
                    var angle = (_time * (0.9f + (f * 0.14f))) + (f * 1.15f);
                    var radius = 0.92f + (0.42f * MathF.Sin((_time * 1.3f) + f));
                    var height = 0.92f + (0.52f * MathF.Sin((_time * 2.1f) + (f * 1.7f)));
                    var fPos = pos + new Vector3(MathF.Cos(angle) * radius, height, MathF.Sin(angle) * radius);
                    Raylib.DrawSphere(fPos, 0.06f, Theme.Hex(0xFFF07C));
                    Raylib.DrawSphere(fPos, 0.15f, Theme.Yellow.WithAlpha(0.24f));
                }
            }
            else if (worldId == 3 && unlockedWorlds.Contains(3))
            {
                // Rising glowing bonfire embers on Arraial Junino
                for (var e = 0; e < 3; e++)
                {
                    var et = ((_time * 0.72f) + (e * 0.33f)) % 1f;
                    var ex = MathF.Sin((_time * 3.1f) + (e * 2.1f)) * 0.18f;
                    var ey = 0.85f + (et * 0.95f);
                    Raylib.DrawSphere(pos + new Vector3(ex, ey, 0.04f), 0.045f, Theme.Yellow.WithAlpha(1f - et));
                }
            }
        }

        // Boto splash ripple on Island 4 river surface
        if (unlockedWorlds.Contains(4))
        {
            var p4 = GetIslandPosition(3);
            var splash = (_time * 0.88f) % 1f;
            Raylib.DrawCircle3D(p4 + new Vector3(-0.46f, 0.53f, 0.52f), 0.12f + (splash * 0.34f), Vector3.UnitX, 90f, Color.White.WithAlpha((1f - splash) * 0.65f));
            var splash2 = (splash + 0.5f) % 1f;
            Raylib.DrawCircle3D(p4 + new Vector3(0.46f, 0.53f, 0.52f), 0.12f + (splash2 * 0.34f), Vector3.UnitX, 90f, Color.White.WithAlpha((1f - splash2) * 0.65f));
        }
    }

    private Vector3 GetIslandPosition(int idx)
    {
        var anchor = IslandAnchors[idx];
        var rise = Easing.OutBack(_riseProgress[idx]);
        var y = Easing.Lerp(-3.1f, 0f, rise);
        var gentleBob = _rising[idx] ? 0f : MathF.Sin((_time * 1.35f) + (idx * 1.25f)) * 0.042f;
        return new Vector3(anchor.X, y + gentleBob, anchor.Z);
    }

    private static Camera3D CreateCamera(float time, Vector3 focusOffset)
    {
        var swayX = MathF.Sin(time * 0.32f) * 0.44f;
        var swayY = MathF.Cos(time * 0.25f) * 0.15f;
        return new Camera3D
        {
            Position = new Vector3(swayX + focusOffset.X, 8.25f + swayY, 15.85f + (focusOffset.Z * 0.42f)),
            Target = new Vector3(focusOffset.X * 0.72f, 0.76f, -0.30f + (focusOffset.Z * 0.58f)),
            Up = Vector3.UnitY,
            FovY = 37f,
            Projection = CameraProjection.Perspective,
        };
    }

    private static bool TryProjectBoundsNdc(Vector3 center, float radius, in Matrix4x4 vp, out Vector2 minNdc, out Vector2 maxNdc, out float depth)
    {
        var clip = Vector4.Transform(new Vector4(center, 1f), vp);
        if (clip.W <= 0.1f)
        {
            minNdc = maxNdc = Vector2.Zero;
            depth = 1f;
            return false;
        }

        var invW = 1f / clip.W;
        var cx = clip.X * invW;
        var cy = clip.Y * invW;
        var rNdc = Math.Clamp((radius * 1.55f) * invW, 0.01f, 0.45f);
        minNdc = new Vector2(cx - rNdc, cy - rNdc);
        maxNdc = new Vector2(cx + rNdc, cy + rNdc);
        depth = Math.Clamp(clip.Z * invW, 0f, 1f);
        return true;
    }

    private static Matrix4x4 MakeRaylibTransform(
        Vector3 translation,
        float rotYRad = 0f,
        float rotXRad = 0f,
        float rotZRad = 0f,
        Vector3? scaleVec = null)
    {
        var s = scaleVec ?? Vector3.One;
        var m = Matrix4x4.CreateScale(s)
            * Matrix4x4.CreateRotationZ(rotZRad)
            * Matrix4x4.CreateRotationX(rotXRad)
            * Matrix4x4.CreateRotationY(rotYRad)
            * Matrix4x4.CreateTranslation(translation);
        // Transpose System.Numerics row-vector matrix into Raylib C Matrix layout
        return Matrix4x4.Transpose(m);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        DisposeMeshes();
    }
}
