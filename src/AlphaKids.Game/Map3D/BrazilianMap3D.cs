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
/// Stage 4 Interactive 3D Brazilian Archipelago map (ADR-0006, ADR-0009, ADR-0010, ADR-0011):
/// <list type="bullet">
///   <item><b>5 Sculpted Static Batched Island Meshes</b> (1 draw call / island) packed through <see cref="CompactVertex16"/>
///         with GPU Botanical Wind (0.00 ms CPU) and per-island 108 B Order-2 <see cref="SphericalHarmonicsL2"/> probes.</item>
///   <item><b>Trochoidal Gerstner Ocean Shader</b> scaled across <c>Low (0) / Medium (2) / High (3) / Ultra (4)</c>
///         octaves with island turquoise lagoons, shoreline surf foam, Fresnel sky reflections, and seamless horizon mist.</item>
///   <item><b>Dual Quaternion Skinning (DQS) + 5-joint FABRIK Leaping Pink Boto</b> on Island 4 updated cleanly via
///         <c>UpdateMeshBuffer</c> &amp; tracked in a 768 KB <see cref="TripleRingAllocator"/>, plus a wave-riding Brazilian sailboat.</item>
///   <item><b>CPU Frustum + 64×36 Software Hi-Z Visibility Culling</b> and <b>3D-Only Variance-Clipped TAA</b>
///         (<c>High</c>/<c>Ultra</c> only — 2D Lexend island badges stay 100 % outside TAA!).</item>
/// </list>
/// </summary>
public sealed class BrazilianMap3D : IDisposable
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

    private void Draw3DArchipelago(
        IReadOnlyCollection<int> unlockedWorlds,
        int recommendedWorldId,
        int? selectedWorldId,
        int? hoveredWorldId,
        GraphicsFeatureSet features,
        IReadOnlyDictionary<int, float>? worldProgress = null)
    {
        var shaders3D = Stylized3DShaderLibrary.Active;
        var hasStylized = shaders3D is { IsStylizedReady: true };
        var hasOcean = shaders3D is { IsOceanReady: true };
        var styMat = shaders3D is not null ? shaders3D.StylizedMaterial : default;
        var oceanMat = hasOcean ? shaders3D!.OceanMaterial : styMat;

        // 1. CPU Frustum + Software Hi-Z (64x36) Setup (0 B/frame GC!)
        var aspect = (float)VirtualScreen.Width / VirtualScreen.Height;
        var view = Matrix4x4.CreateLookAt(_camera.Position, _camera.Target, _camera.Up);
        var proj = Matrix4x4.CreatePerspectiveFieldOfView(_camera.FovY * (MathF.PI / 180f), aspect, 0.1f, 120f);
        var vp = view * proj;
        var frustum = FrustumPlanes.FromViewProjection(vp);

        _hiZ.Clear();
        // Rasterize foreground island cores into 64x36 Software Hi-Z buffer
        for (var i = 0; i < 5; i++)
        {
            var p = GetIslandPosition(i) + new Vector3(0f, 0.45f, 0f);
            if (TryProjectBoundsNdc(p, 1.35f, vp, out var minNdc, out var maxNdc, out var depth))
                _hiZ.RasterizeOccluderRect(minNdc, maxNdc, Math.Clamp(depth + 0.015f, 0f, 1f));
        }

        _hiZ.BuildMipPyramid();

        var tris = 0;
        var drawCalls = 0;
        var culled = 0;

        // 2. Trochoidal Gerstner Ocean Pass (1 draw call!)
        if (_oceanMesh.IsValid)
        {
            if (hasOcean)
            {
                shaders3D!.ConfigureOceanPass(
                    _time,
                    features.MaxOceanOctaves,
                    _camera.Position,
                    SunDir,
                    IslandAnchors,
                    features.WaterReflections,
                    SkyHorizonColor,
                    DeepSeaColor,
                    ShallowSeaColor);
            }

            Raylib.DrawMesh(_oceanMesh.Mesh, oceanMat, MakeRaylibTransform(Vector3.Zero));
            tris += _oceanMesh.TriangleCount;
            drawCalls++;
        }

        // 3. 5 Sculpted Static Batched Brazilian Islands (1 draw call each, SH L2 + GPU Botanical Wind!)
        for (var i = 0; i < 5; i++)
        {
            if (!_islandMeshes[i].IsValid) continue;

            var worldId = i + 1;
            var unlocked = unlockedWorlds.Contains(worldId);
            var pos = GetIslandPosition(i);

            if (!frustum.IntersectsSphere(pos + new Vector3(0f, 0.7f, 0f), 2.75f))
            {
                culled++;
                continue;
            }

            var useLowRimInk = features.EffectiveTier <= GraphicsQualityTier.Low;
            var prog = worldProgress is not null && worldProgress.TryGetValue(worldId, out var pVal) ? Math.Clamp(pVal, 0f, 1f) : 1f;
            var islandDesat = !unlocked ? 0.56f : Math.Clamp(0.24f * (1f - prog), 0f, 0.24f);
            if (hasStylized)
            {
                shaders3D!.ConfigureStylizedPass(
                    _islandSh[i],
                    _time,
                    _camera.Position,
                    SunDir,
                    SunColor,
                    FogColor,
                    FogRange,
                    groundY: GerstnerOceanMath.BaseSeaLevelY,
                    windStrength: unlocked ? 0.088f : 0.032f,
                    metallic: 0f,
                    emissiveBoost: 0f,
                    desaturate: islandDesat,
                    rimInkStrength: useLowRimInk ? 0.35f : 0f);
                drawCalls += shaders3D.DrawMeshToonInk(
                    _islandMeshes[i].Mesh,
                    MakeRaylibTransform(pos),
                    enableInvertedHullOutline: !useLowRimInk,
                    outlineWidth: 0.54f);
            }
            else
            {
                Raylib.DrawMesh(_islandMeshes[i].Mesh, styMat, MakeRaylibTransform(pos));
                drawCalls++;
            }

            tris += _islandMeshes[i].TriangleCount;

            // Animated Arraial Campfire Flame (Island 3)
            if (worldId == 3 && _flameMesh.IsValid)
            {
                var flicker = 0.88f + (0.18f * MathF.Sin(_time * 9.6f));
                if (hasStylized)
                {
                    shaders3D!.ConfigureStylizedPass(
                        _islandSh[2],
                        _time,
                        _camera.Position,
                        SunDir,
                        SunColor,
                        FogColor,
                        FogRange,
                        groundY: pos.Y + 0.48f,
                        windStrength: 0.06f,
                        metallic: 0f,
                        emissiveBoost: unlocked ? 0.65f : 0.15f,
                        desaturate: unlocked ? 0f : 0.56f);
                }

                var flameMat = MakeRaylibTransform(
                    pos + new Vector3(0f, 0.58f, 0.04f),
                    rotYRad: _time * 1.4f,
                    scaleVec: new Vector3(1f, flicker, 1f));
                Raylib.DrawMesh(_flameMesh.Mesh, styMat, flameMat);
                tris += _flameMesh.TriangleCount;
                drawCalls++;
            }

            // Selected / Recommended Golden Island Beacon
            var isHighlight = unlocked && (worldId == selectedWorldId || worldId == hoveredWorldId || worldId == recommendedWorldId);
            if (isHighlight && _beaconMesh.IsValid)
            {
                var isStrong = worldId == selectedWorldId || worldId == hoveredWorldId;
                var bob = MathF.Sin(_time * 4.5f) * 0.16f;
                var pulse = 1.0f + (0.06f * MathF.Sin(_time * 4.2f));
                if (hasStylized)
                {
                    shaders3D!.ConfigureStylizedPass(
                        _islandSh[i],
                        _time,
                        _camera.Position,
                        SunDir,
                        SunColor,
                        FogColor,
                        FogRange,
                        groundY: -1f,
                        windStrength: 0f,
                        metallic: 0.72f,
                        emissiveBoost: isStrong ? 0.35f : 0.20f,
                        desaturate: 0f);
                }

                var arrowMat = MakeRaylibTransform(
                    pos + new Vector3(0f, 2.38f + bob, 0f),
                    rotYRad: _time * 1.8f,
                    scaleVec: new Vector3(isStrong ? 1.12f : 0.92f));
                Raylib.DrawMesh(_beaconMesh.Mesh, styMat, arrowMat);
                tris += _beaconMesh.TriangleCount;
                drawCalls++;

                // Crisp golden lagoon ring around highlighted island
                var ringCol = isStrong ? Theme.Yellow : Theme.Hex(0xFFE073);
                Raylib.DrawCircle3D(pos + new Vector3(0f, -0.24f, 0f), 2.15f * pulse, Vector3.UnitX, 90f, ringCol);
                Raylib.DrawCircle3D(pos + new Vector3(0f, -0.22f, 0f), (2.15f * pulse) + 0.14f, Vector3.UnitX, 90f, ringCol.WithAlpha(0.55f));
            }
        }

        // 4. Sculpted Stepping-Stone Buoys floating on exact Gerstner Ocean wave heights (Frustum + Hi-Z culled!)
        if (_buoyUnlockedMesh.IsValid && _buoyLockedMesh.IsValid)
        {
            if (hasStylized)
            {
                shaders3D!.ConfigureStylizedPass(
                    _neutralSh,
                    _time,
                    _camera.Position,
                    SunDir,
                    SunColor,
                    FogColor,
                    FogRange,
                    groundY: GerstnerOceanMath.BaseSeaLevelY,
                    windStrength: 0f,
                    metallic: 0.25f);
            }

            for (var i = 0; i < 4; i++)
            {
                var a = IslandAnchors[i];
                var b = IslandAnchors[i + 1];
                var mid = ((a + b) * 0.5f) + new Vector3(0f, 0f, (i % 2 == 0) ? -0.68f : 0.68f);
                var destUnlocked = unlockedWorlds.Contains(i + 2);
                var mesh = destUnlocked ? _buoyUnlockedMesh : _buoyLockedMesh;

                var steps = features.EffectiveTier == GraphicsQualityTier.Low ? 3 : 4;
                for (var s = 1; s <= steps; s++)
                {
                    var t = (float)s / (steps + 1);
                    var inv = 1f - t;
                    var p = (inv * inv * a) + (2f * inv * t * mid) + (t * t * b);
                    var waveY = GerstnerOceanMath.EvaluateHeight(p.X, p.Z, _time, features.MaxOceanOctaves);
                    var buoyPos = new Vector3(p.X, waveY + 0.06f, p.Z);

                    if (!frustum.IntersectsSphere(buoyPos, 0.35f)
                        || (TryProjectBoundsNdc(buoyPos, 0.22f, vp, out var bMin, out var bMax, out var bDepth)
                            && _hiZ.IsRectOccluded(bMin, bMax, bDepth)))
                    {
                        culled++;
                        continue;
                    }

                    var tiltZ = MathF.Sin((_time * 2.3f) + (i * 1.4f) + s) * 0.14f;
                    Raylib.DrawMesh(mesh.Mesh, styMat, MakeRaylibTransform(buoyPos, rotZRad: tiltZ));
                    tris += mesh.TriangleCount;
                    drawCalls++;
                }
            }
        }

        // 5. Wave-Riding 3D Brazilian Sailboat (Jangada) cruising in open foreground lagoon well clear of all islands!
        if (_sailboatMesh.IsValid)
        {
            var boatPhase = (_time * 0.24f) + 0.85f;
            var bx = -4.25f + (MathF.Sin(boatPhase) * 2.15f);
            var bz = 3.95f + (MathF.Cos(boatPhase * 1.6f) * 0.48f);
            GerstnerOceanMath.Evaluate(bx, bz, _time, features.MaxOceanOctaves, out var wavePos, out var waveNorm);
            var vx = MathF.Cos(boatPhase) * 2.15f;
            var vz = -MathF.Sin(boatPhase * 1.6f) * 0.768f;
            var heading = MathF.Atan2(vz, vx);

            if (frustum.IntersectsSphere(wavePos, 1.1f))
            {
                if (hasStylized)
                {
                    shaders3D!.ConfigureStylizedPass(
                        _islandSh[0],
                        _time,
                        _camera.Position,
                        SunDir,
                        SunColor,
                        FogColor,
                        FogRange,
                        groundY: GerstnerOceanMath.BaseSeaLevelY,
                        windStrength: 0.085f,
                        metallic: 0.08f);
                }

                var pitchX = Math.Clamp(waveNorm.Z * 0.65f, -0.22f, 0.22f);
                var rollZ = Math.Clamp(-waveNorm.X * 0.65f, -0.22f, 0.22f);
                var boatMat = MakeRaylibTransform(
                    wavePos + new Vector3(0f, 0.12f, 0f),
                    rotYRad: -heading,
                    rotXRad: pitchX,
                    rotZRad: rollZ,
                    scaleVec: new Vector3(1.18f));
                Raylib.DrawMesh(_sailboatMesh.Mesh, styMat, boatMat);
                tris += _sailboatMesh.TriangleCount;
                drawCalls++;
            }
            else
            {
                culled++;
            }
        }

        // 6. Dual-Quaternion-Skinned + FABRIK Leaping Pink Boto on Island 4 (Rio dos Botos)!
        if (_botoMesh.IsValid)
        {
            var cycle = (_time * 0.44f) % 1f;
            if (cycle < 0.78f)
            {
                var p4 = GetIslandPosition(3);
                var unlocked4 = unlockedWorlds.Contains(4);
                var botoOrigin = p4 + new Vector3(0f, 0.52f, 0.68f);

                if (frustum.IntersectsSphere(botoOrigin + new Vector3(0f, 0.6f, 0f), 1.45f))
                {
                    if (hasStylized)
                    {
                        shaders3D!.ConfigureStylizedPass(
                            _islandSh[3],
                            _time,
                            _camera.Position,
                            SunDir,
                            SunColor,
                            FogColor,
                            FogRange,
                            groundY: p4.Y + 0.45f,
                            windStrength: 0f,
                            metallic: 0.28f, // glossy wet dolphin skin!
                            emissiveBoost: 0.05f,
                            desaturate: unlocked4 ? 0f : 0.44f);
                    }

                    Raylib.DrawMesh(_botoMesh.Mesh, styMat, MakeRaylibTransform(botoOrigin, scaleVec: new Vector3(1.18f)));
                    tris += _botoMesh.TriangleCount;
                    drawCalls++;
                }
                else
                {
                    culled++;
                }
            }
        }

        // 7b. Stage P-05: Mysterious northeastern silhouette of Island 6 (A Torre Cifra-Cinza — beyond Island 5, clear of subtitle bar!)
        if (_torreCifraCinzaMesh.IsValid)
        {
            var tPos = new Vector3(8.5f, -0.02f + (MathF.Sin(_time * 0.7f) * 0.03f), -7.4f);
            if (hasStylized)
            {
                shaders3D!.ConfigureStylizedPass(
                    _neutralSh,
                    _time,
                    _camera.Position,
                    SunDir,
                    SunColor,
                    FogColor,
                    new Vector2(18f, 44f),
                    groundY: GerstnerOceanMath.BaseSeaLevelY,
                    windStrength: 0f,
                    metallic: 0.18f,
                    emissiveBoost: 0f,
                    desaturate: 0.72f);
            }

            Raylib.DrawMesh(_torreCifraCinzaMesh.Mesh, styMat, MakeRaylibTransform(tPos));
            tris += _torreCifraCinzaMesh.TriangleCount;
            drawCalls++;
            var mist = Theme.Hex(0xDCEAF5).WithAlpha(0.36f);
            Raylib.DrawCircle3D(tPos + new Vector3(0f, 0.35f, 0f), 1.65f, Vector3.UnitX, 90f, mist);
            Raylib.DrawCircle3D(tPos + new Vector3(0f, 0.75f, 0f), 1.30f, Vector3.UnitX, 90f, mist.WithAlpha(0.24f));
        }

        // 7. Sculpted 3D Fluffy Drifting Clouds high in the sky backdrop (Frustum Culled)
        if (_cloudMesh.IsValid)
        {
            if (hasStylized)
            {
                shaders3D!.ConfigureStylizedPass(
                    _neutralSh,
                    _time,
                    _camera.Position,
                    SunDir,
                    SunColor,
                    FogColor,
                    new Vector2(28f, 56f),
                    groundY: -4f,
                    windStrength: 0f,
                    metallic: 0f,
                    emissiveBoost: 0.16f);
            }

            var cloudCount = features.EffectiveTier == GraphicsQualityTier.Low ? 2 : 4;
            for (var i = 0; i < cloudCount; i++)
            {
                var x = -13.5f + (((_time * (0.24f + (i * 0.035f))) + (i * 6.8f)) % 27f);
                var y = 2.75f + ((i % 2) * 0.58f);
                var z = -10.8f - ((i % 2) * 2.2f);
                var cPos = new Vector3(x, y, z);

                if (!frustum.IntersectsSphere(cPos, 1.55f))
                {
                    culled++;
                    continue;
                }

                var s = 0.78f + ((i % 3) * 0.12f);
                Raylib.DrawMesh(_cloudMesh.Mesh, styMat, MakeRaylibTransform(cPos, scaleVec: new Vector3(s)));
                tris += _cloudMesh.TriangleCount;
                drawCalls++;
            }
        }

        // 8. Translucent Accents Pass (orbiting golden fireflies on Folclore, delicate mist halos around locked islands, Boto ripples)
        DrawTranslucentAccents(unlockedWorlds, features);

        // Publish live Stage 4 telemetry to PerfOverlayRenderer (0 B/frame GC)
        GraphicsQualityRuntime.Last3DTriangles = tris;
        GraphicsQualityRuntime.Last3DDrawCalls = drawCalls;
        GraphicsQualityRuntime.Last3DCulledObjects = culled;
        GraphicsQualityRuntime.Last3DMeshVramBytes = _totalMeshVramBytes;
        GraphicsQualityRuntime.Last3DUmaRingUsedBytes = _umaRing.BytesUsedThisFrame;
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

    // ────────────────────────────────────────────────────────────────────────
    // Stage 4: Dynamic Dual-Quaternion Skinning (DQS) + 5-Joint FABRIK Boto
    // ────────────────────────────────────────────────────────────────────────

    private void UpdateLeapingBotoDqsMesh()
    {
        if (!_botoMesh.IsValid || _botoRestPos.Length == 0)
            return;

        var cycle = (_time * 0.44f) % 1f;
        var t = Math.Clamp(cycle / 0.78f, 0f, 1f);

        // Compute nose & tail targets along a joyful parabolic arc with organic spine swim undulation!
        var tailT = Math.Clamp(t - 0.16f, 0f, 1f);
        var noseT = Math.Clamp(t + 0.16f, 0f, 1f);
        var swimWave = MathF.Sin(_time * 7.5f) * 0.07f;

        var rootPos = new Vector2(
            Easing.Lerp(-0.56f, 0.56f, tailT),
            (MathF.Sin(tailT * MathF.PI) * 1.12f) - 0.12f + (swimWave * 0.5f));
        var targetPos = new Vector2(
            Easing.Lerp(-0.56f, 0.56f, noseT),
            (MathF.Sin(noseT * MathF.PI) * 1.12f) - 0.12f - swimWave);

        _botoSpine.Solve(rootPos, targetPos, iterations: 3, tolerance: 0.01f);
        var joints = _botoSpine.Joints;

        // Build 5 unit Dual Quaternions along the solved FABRIK spine
        for (var j = 0; j < 5; j++)
        {
            var prev = j > 0 ? joints[j - 1] : joints[j];
            var next = j < 4 ? joints[j + 1] : joints[j];
            var tangent = next - prev;
            var angle = tangent.LengthSquared() > 1e-6f ? MathF.Atan2(tangent.Y, tangent.X) : 0f;
            var rot = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, angle);

            // Rigid delta taking rest joint -> animated FABRIK spine joint
            var restPt = _botoRestJoints[j];
            var rotatedRest = Vector3.Transform(restPt, rot);
            var target3D = new Vector3(joints[j].X, joints[j].Y, 0f);
            _botoBoneDq[j] = DualQuaternion.FromRigidTransform(rot, target3D - rotatedRest);
        }

        // Skin every vertex rigidly via antipodal-safe DualQuaternion.Blend2 (ZERO candy-wrapper volume collapse!)
        for (var i = 0; i < _botoRestPos.Length; i++)
        {
            var wA = _botoWeightA[i];
            var dq = DualQuaternion.Blend2(in _botoBoneDq[_botoBoneA[i]], wA, in _botoBoneDq[_botoBoneB[i]], 1f - wA);
            _botoSkinnedPos[i] = dq.TransformPoint(_botoRestPos[i]);
            _botoSkinnedNorm[i] = dq.TransformNormal(_botoRestNorm[i]);
        }

        // Track UMA ring buffer slice (768 KB triple ring) and update GPU VBOs cleanly via safe managed spans
        var uploadBytes = _botoSkinnedPos.Length * 12 * 2;
        _ = _umaRing.TryAllocateAligned(uploadBytes, alignment: 64);

        Raylib.UpdateMeshBuffer<Vector3>(_botoMesh.Mesh, Mesh.VboIdIndexVertices, _botoSkinnedPos, 0);
        Raylib.UpdateMeshBuffer<Vector3>(_botoMesh.Mesh, Mesh.VboIdIndexNormals, _botoSkinnedNorm, 0);
    }

    // ────────────────────────────────────────────────────────────────────────
    // Sculpted Procedural Mesh Generation (Scaled cleanly across Low/Med/High/Ultra!)
    // ────────────────────────────────────────────────────────────────────────

    private void EnsureMeshesBuilt(GraphicsFeatureSet features)
    {
        var tier = features.EffectiveTier;
        var octaves = features.MaxOceanOctaves;
        if (_builtTier == tier && _builtOceanOctaves == octaves)
            return;

        DisposeMeshes();

        _builtTier = tier;
        _builtOceanOctaves = octaves;

        var detail = tier switch
        {
            GraphicsQualityTier.Low => 0,
            GraphicsQualityTier.Medium => 1,
            GraphicsQualityTier.High => 2,
            _ => 3,
        };

        var builder = new SculptedMeshBuilder(2048, 3072);

        // 1. Build 5 sculpted Brazilian islands (each baked into 1 static GPU Mesh = 1 draw call!)
        _islandMeshes[0] = BuildPraiaMesh(builder, detail);
        _islandMeshes[1] = BuildFlorestaMesh(builder, detail);
        _islandMeshes[2] = BuildArraialMesh(builder, detail);
        _islandMeshes[3] = BuildRioMesh(builder, detail);
        _islandMeshes[4] = BuildFolcloreMesh(builder, detail);

        // 2. Build Gerstner Ocean mesh scaled strictly within per-tier triangle budgets (<= 6k / 10k / 18k / 24k!)
        var (ocSegX, ocSegZ) = octaves switch
        {
            0 => (14, 9),
            <= 2 => (28, 18),
            3 => (52, 34),
            _ => (66, 42),
        };
        builder.Clear();
        // Far horizon ends smoothly around Z = -18.5 so the glowing 2D tropical sky & golden sun shine above!
        builder.AddOceanGrid(new Vector3(0f, GerstnerOceanMath.BaseSeaLevelY, -2.5f), 68f, 32f, ocSegX, ocSegZ);
        _oceanMesh = builder.BuildMesh(dynamic: false);

        // 3. Build shared sculpted Buoys, Fluffy 3D Cloud, Wave-Riding Sailboat, Beacon & Campfire Flame
        _buoyUnlockedMesh = BuildBuoyMesh(builder, unlocked: true, detail);
        _buoyLockedMesh = BuildBuoyMesh(builder, unlocked: false, detail);
        _cloudMesh = BuildCloudMesh(builder, detail);
        _sailboatMesh = BuildSailboatMesh(builder, detail);
        _beaconMesh = BuildBeaconMesh(builder);
        _flameMesh = BuildFlameMesh(builder);
        _torreCifraCinzaMesh = BuildTorreCifraCinzaMesh(builder);

        // 4. Build dynamic DQS + FABRIK leaping pink Boto mesh
        BuildBotoDynamicMesh();

        // Accumulate exact GPU VRAM footprint for PerfOverlayRenderer
        _totalMeshVramBytes = _oceanMesh.GpuVramBytes
            + _buoyUnlockedMesh.GpuVramBytes
            + _buoyLockedMesh.GpuVramBytes
            + _cloudMesh.GpuVramBytes
            + _sailboatMesh.GpuVramBytes
            + _beaconMesh.GpuVramBytes
            + _flameMesh.GpuVramBytes
            + _torreCifraCinzaMesh.GpuVramBytes
            + _botoMesh.GpuVramBytes;
        for (var i = 0; i < 5; i++)
            _totalMeshVramBytes += _islandMeshes[i].GpuVramBytes;
    }

    private static BuiltSculptedMesh BuildPraiaMesh(SculptedMeshBuilder b, int detail)
    {
        b.Clear();
        var radial = detail >= 3 ? 28 : detail == 2 ? 24 : detail == 1 ? 18 : 13;
        var sphSt = detail >= 2 ? 7 : detail == 1 ? 5 : 4;
        var sphSl = detail >= 2 ? 11 : detail == 1 ? 8 : 6;
        var frondSegs = detail >= 2 ? 5 : detail == 1 ? 4 : 3;

        // Warm golden-sand coastal island mound (richer sculptural contrast, zero blown-out white!)
        b.AddContouredIslandMound(
            Vector3.Zero, 1.98f, 1.76f, -0.42f, 0.46f, radial,
            Theme.Hex(0x46CFCB), Theme.Hex(0xE0B462), Theme.Hex(0xECCB80), noiseSeed: 1.1f);

        // Soft undulating golden sand dunes & grassy coastal knoll
        b.AddSmoothEllipsoid(new Vector3(-0.38f, 0.44f, -0.25f), new Vector3(0.86f, 0.38f, 0.72f), sphSt, sphSl, Theme.Hex(0xF5D993), Theme.Hex(0xD8A855));
        b.AddSmoothEllipsoid(new Vector3(0.52f, 0.38f, 0.28f), new Vector3(0.62f, 0.28f, 0.56f), sphSt, sphSl, Theme.Hex(0xEECA7E), Theme.Hex(0xCFA04E));
        b.AddSmoothEllipsoid(new Vector3(-0.88f, 0.46f, 0.36f), new Vector3(0.34f, 0.22f, 0.30f), 4, 7, Theme.Hex(0x52C96D), Theme.Hex(0x2B8F44), windWeight: 0.22f, windPhase: 0.2f);
        b.AddSmoothEllipsoid(new Vector3(0.86f, 0.42f, -0.58f), new Vector3(0.28f, 0.18f, 0.24f), 4, 7, Theme.Hex(0x9FA8AD), Theme.Hex(0x6E7880));

        // Two curved 3D coconut palm trees with GPU-wind-animated arched fronds!
        AddSculptedPalmTree(b, new Vector3(-0.52f, 0.62f, -0.34f), 1.72f, 0.44f, -0.22f, frondSegs, detail, phaseOffset: 0.15f);
        AddSculptedPalmTree(b, new Vector3(0.68f, 0.48f, -0.42f), 1.38f, -0.36f, -0.18f, frondSegs, detail, phaseOffset: 0.62f);

        // Cozy striped beach umbrella + towel + bright starfish
        var umb = new Vector3(0.42f, 0.56f, 0.48f);
        b.AddBox(umb + new Vector3(-0.24f, 0.03f, 0.24f), new Vector3(0.62f, 0.05f, 0.42f), Theme.Hex(0xFF77B4), Theme.Hex(0xE85796), Theme.Hex(0xCC447D));
        b.AddSmoothCylinder(umb, umb + new Vector3(0.04f, 0.96f, -0.02f), 0.04f, 0.035f, 7, Theme.Hex(0xEFE8DA), Theme.Hex(0xFFFDF8));
        b.AddSmoothCylinder(umb + new Vector3(0.04f, 0.84f, -0.02f), umb + new Vector3(0.04f, 1.12f, -0.02f), 0.64f, 0.04f, detail >= 2 ? 12 : 9, Theme.Hex(0xF25444), Theme.Hex(0xFFE066), capBottom: true, capTop: true, windBottom: 0.12f, windTop: 0.06f, windPhase: 0.4f);

        // Starfish & seashell accents on warm sand
        b.AddGemOctahedron(new Vector3(-0.26f, 0.52f, 0.88f), 0.13f, 0.06f, 0.13f, Theme.Orange, Theme.Red);
        b.AddSmoothEllipsoid(new Vector3(0.18f, 0.50f, 0.96f), new Vector3(0.09f, 0.06f, 0.08f), 4, 6, Theme.Hex(0xFFE8F2), Theme.Hex(0xE8B4CA));

        return b.BuildMesh(dynamic: false);
    }

    private static BuiltSculptedMesh BuildFlorestaMesh(SculptedMeshBuilder b, int detail)
    {
        b.Clear();
        var radial = detail >= 3 ? 28 : detail == 2 ? 24 : detail == 1 ? 18 : 13;
        var sphSt = detail >= 2 ? 7 : detail == 1 ? 5 : 4;
        var sphSl = detail >= 2 ? 11 : detail == 1 ? 8 : 6;

        // Lush emerald terraced Amazon island
        b.AddContouredIslandMound(
            Vector3.Zero, 2.02f, 1.82f, -0.42f, 0.50f, radial,
            Theme.Hex(0x3DBBB5), Theme.Hex(0xB88B54), Theme.Hex(0x41A658), noiseSeed: 2.4f);

        // Rolling moss hills
        b.AddSmoothEllipsoid(new Vector3(-0.62f, 0.50f, -0.25f), new Vector3(0.76f, 0.36f, 0.68f), sphSt, sphSl, Theme.Hex(0x47B560), Theme.Hex(0x2B7A3E));
        b.AddSmoothEllipsoid(new Vector3(0.60f, 0.46f, -0.18f), new Vector3(0.72f, 0.32f, 0.64f), sphSt, sphSl, Theme.Hex(0x3DA655), Theme.Hex(0x266B37));

        // Winding shimmering Amazon river ribbon
        var riverCol = Theme.Hex(0x2BC4EE);
        var riverDeep = Theme.Hex(0x1B9BC7);
        for (var s = 0; s < 8; s++)
        {
            var t = (s / 7f) - 0.5f;
            var rx = MathF.Sin(t * 4.4f) * 0.32f;
            var rz = t * 2.55f;
            b.AddSmoothCylinder(new Vector3(rx, 0.48f, rz), new Vector3(rx, 0.55f, rz), 0.28f, 0.26f, 10, riverDeep, riverCol);
        }

        // Layered sculpted rainforest trees swaying gently via GPU wind!
        AddSculptedRainforestTree(b, new Vector3(-0.82f, 0.62f, -0.46f), 1.42f, 0.56f, Theme.Hex(0x268A43), detail, 0.1f);
        AddSculptedRainforestTree(b, new Vector3(-0.28f, 0.68f, -0.82f), 1.72f, 0.64f, Theme.Hex(0x36AD55), detail, 0.32f);
        AddSculptedRainforestTree(b, new Vector3(0.72f, 0.62f, -0.58f), 1.56f, 0.58f, Theme.Hex(0x20753C), detail, 0.58f);
        AddSculptedRainforestTree(b, new Vector3(0.86f, 0.52f, 0.34f), 1.22f, 0.48f, Theme.Hex(0x44BF64), detail, 0.77f);
        AddSculptedRainforestTree(b, new Vector3(-0.74f, 0.52f, 0.56f), 1.12f, 0.44f, Theme.Hex(0x31A351), detail, 0.91f);

        // Bright tropical bromeliads & riverside orchids
        b.AddGemOctahedron(new Vector3(-0.38f, 0.58f, 0.72f), 0.11f, 0.10f, 0.11f, Theme.Yellow, Theme.Orange);
        b.AddGemOctahedron(new Vector3(0.44f, 0.58f, 0.64f), 0.11f, 0.10f, 0.11f, Theme.Pink, Theme.Red);
        b.AddGemOctahedron(new Vector3(0.28f, 0.62f, -0.52f), 0.10f, 0.09f, 0.10f, Theme.Hex(0xFFE066), Theme.Orange);

        return b.BuildMesh(dynamic: false);
    }

    private static BuiltSculptedMesh BuildArraialMesh(SculptedMeshBuilder b, int detail)
    {
        b.Clear();
        var radial = detail >= 3 ? 28 : detail == 2 ? 24 : detail == 1 ? 18 : 13;

        // Festive golden-earth & emerald Arraial island
        b.AddContouredIslandMound(
            Vector3.Zero, 2.02f, 1.80f, -0.42f, 0.48f, radial,
            Theme.Hex(0x4CCEC7), Theme.Hex(0xD9A462), Theme.Hex(0x6DC260), noiseSeed: 3.7f);

        // Warm central earthen festa plaza
        b.AddSmoothCylinder(new Vector3(0f, 0.46f, 0f), new Vector3(0f, 0.54f, 0f), 1.18f, 1.12f, 18, Theme.Hex(0xD8A76B), Theme.Hex(0xECC68B));

        // 4 rustic wooden poles with festive sagging bunting lines (GPU wind flutter!)
        Vector3[] stakes =
        [
            new(-0.98f, 0.50f, -0.78f),
            new(0.98f, 0.50f, -0.78f),
            new(0.94f, 0.50f, 0.76f),
            new(-0.94f, 0.50f, 0.76f),
        ];
        const float stakeH = 1.54f;
        foreach (var s in stakes)
            b.AddSmoothCylinder(s, s + new Vector3(0f, stakeH, 0f), 0.072f, 0.055f, 8, Theme.Hex(0x6E4422), Theme.Hex(0x966035));

        ReadOnlySpan<Color> flagPalette = [Theme.Pink, Theme.Yellow, Theme.Primary, Theme.Green, Theme.Orange];
        int[][] pairs = [[0, 1], [1, 2], [2, 3], [3, 0], [0, 2]];
        var flagsPerLine = detail >= 1 ? 6 : 4;
        for (var p = 0; p < pairs.Length; p++)
        {
            var a = stakes[pairs[p][0]] + new Vector3(0f, stakeH - 0.12f, 0f);
            var c = stakes[pairs[p][1]] + new Vector3(0f, stakeH - 0.12f, 0f);
            b.AddBuntingLine(a, c, 0.24f, flagsPerLine, flagPalette, Theme.Hex(0xFFF6DF), basePhase: p * 0.21f);
        }

        // Crossed oak campfire logs + river stone ring (animated flame renders dynamically on top!)
        var firePos = new Vector3(0f, 0.55f, 0.04f);
        b.AddSmoothCylinder(firePos + new Vector3(-0.36f, 0.02f, -0.22f), firePos + new Vector3(0.36f, 0.15f, 0.22f), 0.075f, 0.070f, 7, Theme.Hex(0x5A341A), Theme.Hex(0x7B4926));
        b.AddSmoothCylinder(firePos + new Vector3(-0.36f, 0.02f, 0.22f), firePos + new Vector3(0.36f, 0.15f, -0.22f), 0.075f, 0.070f, 7, Theme.Hex(0x5A341A), Theme.Hex(0x7B4926));
        b.AddSmoothCylinder(firePos + new Vector3(0f, 0.02f, -0.36f), firePos + new Vector3(0f, 0.16f, 0.36f), 0.075f, 0.070f, 7, Theme.Hex(0x643B1E), Theme.Hex(0x824E2A));

        for (var st = 0; st < 8; st++)
        {
            var ang = st * MathF.PI / 4f;
            b.AddSmoothEllipsoid(
                firePos + new Vector3(MathF.Cos(ang) * 0.44f, 0.04f, MathF.Sin(ang) * 0.44f),
                new Vector3(0.10f, 0.07f, 0.09f), 4, 6, Theme.Hex(0x9E9890), Theme.Hex(0x6D6862));
        }

        // Cozy wooden barraquinha kiosk on back edge
        var stall = new Vector3(-0.04f, 0.52f, -0.96f);
        b.AddBox(stall + new Vector3(0f, 0.24f, 0f), new Vector3(0.86f, 0.46f, 0.44f), Theme.Hex(0xC9884B), Theme.Hex(0xA66B36), Theme.Hex(0x7D4D23));
        b.AddBox(stall + new Vector3(0f, 0.88f, 0.02f), new Vector3(1.02f, 0.12f, 0.58f), Theme.Hex(0xF05248), Theme.Hex(0xFFD65A), Theme.Hex(0xD43F36));
        b.AddSmoothCylinder(stall + new Vector3(-0.38f, 0.44f, 0.18f), stall + new Vector3(-0.38f, 0.86f, 0.18f), 0.04f, 0.04f, 6, Theme.Hex(0x7D4D23), Theme.Hex(0x9A6132));
        b.AddSmoothCylinder(stall + new Vector3(0.38f, 0.44f, 0.18f), stall + new Vector3(0.38f, 0.86f, 0.18f), 0.04f, 0.04f, 6, Theme.Hex(0x7D4D23), Theme.Hex(0x9A6132));

        return b.BuildMesh(dynamic: false);
    }

    private static BuiltSculptedMesh BuildRioMesh(SculptedMeshBuilder b, int detail)
    {
        b.Clear();
        var radial = detail >= 3 ? 28 : detail == 2 ? 24 : detail == 1 ? 18 : 13;
        var sphSt = detail >= 2 ? 7 : detail == 1 ? 5 : 4;
        var sphSl = detail >= 2 ? 11 : detail == 1 ? 8 : 6;

        // Rose-gold sunset riverbank island
        b.AddContouredIslandMound(
            Vector3.Zero, 2.04f, 1.82f, -0.42f, 0.48f, radial,
            Theme.Hex(0xF2B198), Theme.Hex(0xEC9F7B), Theme.Hex(0x65B874), noiseSeed: 4.9f);

        // Wide sparkling turquoise-rose river channel running across the island
        b.AddBox(new Vector3(0f, 0.48f, 0f), new Vector3(1.16f, 0.08f, 2.86f), Theme.Hex(0x36BCE2), Theme.Hex(0x2198BF), Theme.Hex(0x1B7FA3));
        b.AddBox(new Vector3(0f, 0.525f, 0.08f), new Vector3(0.46f, 0.03f, 2.48f), Theme.Hex(0xFFA994), Theme.Hex(0xFF947D), Theme.Hex(0xF2846E));

        // Twin lush riverbanks + rose-pink ipê & emerald trees
        b.AddSmoothEllipsoid(new Vector3(-1.02f, 0.50f, -0.08f), new Vector3(0.64f, 0.34f, 0.72f), sphSt, sphSl, Theme.Hex(0x52B56E), Theme.Hex(0x2E804B));
        b.AddSmoothEllipsoid(new Vector3(1.02f, 0.48f, 0.14f), new Vector3(0.62f, 0.32f, 0.68f), sphSt, sphSl, Theme.Hex(0xEB9578), Theme.Hex(0xBD6E54));

        AddSculptedRainforestTree(b, new Vector3(-1.08f, 0.62f, -0.34f), 1.24f, 0.46f, Theme.Hex(0x38A35E), detail, 0.25f);
        AddSculptedRainforestTree(b, new Vector3(1.04f, 0.58f, -0.30f), 1.18f, 0.44f, Theme.Hex(0xF277B4), detail, 0.68f); // pink ipê tree!

        // Sculpted curved wooden arched bridge spanning the river
        const int segs = 8;
        var deckTop = Theme.Hex(0xB87A47);
        var deckDark = Theme.Hex(0x8A562D);
        var railCol = Theme.Hex(0xCE8E58);
        for (var s = 0; s < segs; s++)
        {
            var t0 = s / (float)segs;
            var t1 = (s + 1) / (float)segs;
            var p0 = new Vector3(Easing.Lerp(-0.94f, 0.94f, t0), 0.56f + (MathF.Sin(t0 * MathF.PI) * 0.52f), -0.46f);
            var p1 = new Vector3(Easing.Lerp(-0.94f, 0.94f, t1), 0.56f + (MathF.Sin(t1 * MathF.PI) * 0.52f), -0.46f);

            // Deck plank + twin arched handrails + vertical balusters
            b.AddSmoothCylinder(p0 + new Vector3(0f, 0f, -0.14f), p1 + new Vector3(0f, 0f, -0.14f), 0.08f, 0.08f, 6, deckDark, deckTop);
            b.AddSmoothCylinder(p0 + new Vector3(0f, 0f, 0.14f), p1 + new Vector3(0f, 0f, 0.14f), 0.08f, 0.08f, 6, deckDark, deckTop);
            b.AddSmoothCylinder(p0 + new Vector3(0f, 0.22f, -0.18f), p1 + new Vector3(0f, 0.22f, -0.18f), 0.032f, 0.032f, 5, railCol, railCol);
            b.AddSmoothCylinder(p0 + new Vector3(0f, 0.22f, 0.18f), p1 + new Vector3(0f, 0.22f, 0.18f), 0.032f, 0.032f, 5, railCol, railCol);
            if (s % 2 == 0)
            {
                b.AddSmoothCylinder(p0 + new Vector3(0f, 0f, -0.18f), p0 + new Vector3(0f, 0.22f, -0.18f), 0.025f, 0.025f, 5, deckDark, railCol);
                b.AddSmoothCylinder(p0 + new Vector3(0f, 0f, 0.18f), p0 + new Vector3(0f, 0.22f, 0.18f), 0.025f, 0.025f, 5, deckDark, railCol);
            }
        }

        return b.BuildMesh(dynamic: false);
    }

    private static BuiltSculptedMesh BuildFolcloreMesh(SculptedMeshBuilder b, int detail)
    {
        b.Clear();
        var radial = detail >= 3 ? 28 : detail == 2 ? 24 : detail == 1 ? 18 : 13;
        var sphSt = detail >= 2 ? 7 : detail == 1 ? 5 : 4;
        var sphSl = detail >= 2 ? 11 : detail == 1 ? 8 : 6;

        // Mystical moonlit teal-emerald Brazilian folklore island
        b.AddContouredIslandMound(
            Vector3.Zero, 2.02f, 1.80f, -0.42f, 0.48f, radial,
            Theme.Hex(0x4688A4), Theme.Hex(0x6B7D96), Theme.Hex(0x367C6D), noiseSeed: 6.3f);

        b.AddSmoothEllipsoid(new Vector3(-0.56f, 0.46f, -0.32f), new Vector3(0.72f, 0.34f, 0.62f), sphSt, sphSl, Theme.Hex(0x3A8A7B), Theme.Hex(0x255956));

        // Cozy handcrafted Brazilian folkloric cottage
        var hp = new Vector3(-0.34f, 0.50f, 0.14f);
        b.AddBox(hp + new Vector3(0f, 0.36f, 0f), new Vector3(0.96f, 0.72f, 0.84f), Theme.Hex(0xFFF6E0), Theme.Hex(0xF4E4C6), Theme.Hex(0xD8C5A5));
        // Overhanging terracotta pyramid roof + ridge crest
        b.AddSmoothCylinder(hp + new Vector3(0f, 0.70f, 0f), hp + new Vector3(0f, 1.32f, 0f), 0.82f, 0.06f, 4, Theme.Hex(0xB84630), Theme.Hex(0xDB6344));
        // Warm glowing golden window + carved oak door + stone porch step
        b.AddBox(hp + new Vector3(0.24f, 0.42f, 0.43f), new Vector3(0.24f, 0.24f, 0.05f), Theme.Yellow, Theme.Hex(0xFFE678), Theme.Orange);
        b.AddBox(hp + new Vector3(-0.18f, 0.24f, 0.43f), new Vector3(0.24f, 0.46f, 0.05f), Theme.Hex(0x8C562E), Theme.Hex(0x734222), Theme.Hex(0x5A3218));
        b.AddBox(hp + new Vector3(0.26f, 1.08f, -0.18f), new Vector3(0.16f, 0.38f, 0.16f), Theme.Hex(0x9E4232), Theme.Hex(0xB44E3A), Theme.Hex(0x7D3124));

        // Ancient mystical jacarandá / folklore tree (GPU wind-animated!)
        AddSculptedRainforestTree(b, new Vector3(0.76f, 0.54f, -0.26f), 1.68f, 0.62f, Theme.Hex(0x297585), detail, 0.44f);
        b.AddSmoothEllipsoid(new Vector3(0.76f, 1.62f, -0.26f), new Vector3(0.54f, 0.38f, 0.48f), sphSt, sphSl, Theme.Hex(0x6D5CC9), Theme.Hex(0x413E91), windWeight: 0.42f, windPhase: 0.44f);

        return b.BuildMesh(dynamic: false);
    }

    private static void AddSculptedPalmTree(
        SculptedMeshBuilder b,
        Vector3 root,
        float height,
        float bendX,
        float bendZ,
        int frondSegs,
        int detail,
        float phaseOffset)
    {
        var trunkDark = Theme.Hex(0x7E5229);
        var trunkLight = Theme.Hex(0xA67241);
        var sides = detail >= 2 ? 9 : 7;

        var p0 = root;
        var p1 = root + new Vector3(bendX * 0.30f, height * 0.34f, bendZ * 0.30f);
        var p2 = root + new Vector3(bendX * 0.68f, height * 0.69f, bendZ * 0.68f);
        var p3 = root + new Vector3(bendX, height, bendZ);

        // Curved segmented trunk with progressive GPU wind weight near crown
        b.AddSmoothCylinder(p0, p1, 0.135f, 0.108f, sides, trunkDark, trunkLight, false, false, 0f, 0.08f, phaseOffset);
        b.AddSmoothCylinder(p1, p2, 0.108f, 0.084f, sides, trunkLight, trunkDark, false, false, 0.08f, 0.18f, phaseOffset);
        b.AddSmoothCylinder(p2, p3, 0.084f, 0.062f, sides, trunkDark, trunkLight, false, true, 0.18f, 0.28f, phaseOffset);

        // Cluster of 3 coconuts tucked beneath crown
        var cocoTop = Theme.Hex(0x7A4E27);
        var cocoBot = Theme.Hex(0x523117);
        b.AddSmoothEllipsoid(p3 + new Vector3(0.08f, -0.07f, 0.06f), new Vector3(0.085f), 4, 6, cocoTop, cocoBot, 0.26f, phaseOffset);
        b.AddSmoothEllipsoid(p3 + new Vector3(-0.08f, -0.08f, -0.03f), new Vector3(0.085f), 4, 6, cocoTop, cocoBot, 0.26f, phaseOffset);
        b.AddSmoothEllipsoid(p3 + new Vector3(0.01f, -0.09f, -0.08f), new Vector3(0.080f), 4, 6, cocoTop, cocoBot, 0.26f, phaseOffset);

        // 7 graceful arched V-rib botanical palm fronds swaying in GPU vertex shader (0.00 ms CPU!)
        var fronds = detail >= 1 ? 7 : 5;
        for (var f = 0; f < fronds; f++)
        {
            var angle = (f / (float)fronds) * MathF.PI * 2f + (phaseOffset * 2.3f);
            var colBase = f % 2 == 0 ? Theme.Hex(0x2F9E4A) : Theme.Hex(0x3DB859);
            var colTip = f % 2 == 0 ? Theme.Hex(0x5BD46B) : Theme.Hex(0x72DF7A);
            b.AddPalmFrond(p3, angle, length: 0.94f, archHeight: 0.26f, droopY: 0.34f, halfWidth: 0.16f, colBase, colTip, phaseOffset + (f * 0.14f), frondSegs);
        }
    }

    private static void AddSculptedRainforestTree(
        SculptedMeshBuilder b,
        Vector3 root,
        float height,
        float crownRadius,
        Color canopyColor,
        int detail,
        float phase)
    {
        var st = detail >= 2 ? 6 : detail == 1 ? 4 : 4;
        var sl = detail >= 2 ? 10 : detail == 1 ? 7 : 5;
        var trunkTop = root + new Vector3(0f, height * 0.68f, 0f);

        b.AddSmoothCylinder(root, trunkTop, 0.145f, 0.088f, detail >= 2 ? 7 : 5, Theme.Hex(0x6B4223), Theme.Hex(0x8D5A34), false, false, 0f, 0.12f, phase);
        var center = root + new Vector3(0f, height * 0.74f, 0f);

        // Organic foliage puffs with sunlit top tint and GPU wind sway (2 puffs on Low, 3 on Medium+)
        b.AddSmoothEllipsoid(center, new Vector3(crownRadius, crownRadius * 0.84f, crownRadius), st, sl, canopyColor.Lighten(0.16f), canopyColor.Darken(0.14f), 0.38f, phase);
        b.AddSmoothEllipsoid(center + new Vector3(crownRadius * 0.46f, -0.10f, 0.18f), new Vector3(crownRadius * 0.68f, crownRadius * 0.58f, crownRadius * 0.66f), st, sl, canopyColor.Lighten(0.24f), canopyColor.Darken(0.08f), 0.48f, phase + 0.22f);
        if (detail >= 1)
            b.AddSmoothEllipsoid(center + new Vector3(-crownRadius * 0.44f, 0.12f, -0.16f), new Vector3(crownRadius * 0.62f, crownRadius * 0.54f, crownRadius * 0.60f), st, sl, canopyColor.Lighten(0.18f), canopyColor.Darken(0.12f), 0.44f, phase + 0.51f);
    }

    private static BuiltSculptedMesh BuildBuoyMesh(SculptedMeshBuilder b, bool unlocked, int detail)
    {
        b.Clear();
        var sides = detail >= 2 ? 10 : detail == 1 ? 7 : 6;
        var baseCol = unlocked ? Theme.Hex(0xFFD644) : Theme.Hex(0xA4B9C6);
        var capCol = unlocked ? Theme.Hex(0xFF7D2D) : Theme.Hex(0xCFDCE4);
        b.AddSmoothCylinder(new Vector3(0f, -0.06f, 0f), new Vector3(0f, 0.16f, 0f), 0.23f, 0.18f, sides, baseCol.Darken(0.10f), baseCol);
        b.AddSmoothEllipsoid(new Vector3(0f, 0.22f, 0f), new Vector3(0.12f, 0.11f, 0.12f), detail >= 2 ? 4 : 3, sides, capCol.Lighten(0.14f), capCol.Darken(0.08f));
        return b.BuildMesh(dynamic: false);
    }

    private static BuiltSculptedMesh BuildCloudMesh(SculptedMeshBuilder b, int detail)
    {
        b.Clear();
        var st = detail >= 2 ? 6 : 4;
        var sl = detail >= 2 ? 9 : 6;
        var top = Color.White;
        var bot = Theme.Hex(0xDFF2FF);
        b.AddSmoothEllipsoid(Vector3.Zero, new Vector3(0.92f, 0.52f, 0.62f), st, sl, top, bot);
        b.AddSmoothEllipsoid(new Vector3(-0.72f, -0.10f, 0.08f), new Vector3(0.60f, 0.40f, 0.48f), st, sl, top, bot);
        b.AddSmoothEllipsoid(new Vector3(0.72f, -0.08f, -0.06f), new Vector3(0.64f, 0.44f, 0.50f), st, sl, top, bot);
        return b.BuildMesh(dynamic: false);
    }

    private static BuiltSculptedMesh BuildSailboatMesh(SculptedMeshBuilder b, int detail)
    {
        b.Clear();
        var sides = detail >= 1 ? 8 : 6;
        // Carved Brazilian jangada / wooden sailboat hull with crisp red-and-cream stripe
        b.AddSmoothEllipsoid(new Vector3(0f, 0.04f, 0f), new Vector3(0.52f, 0.15f, 0.24f), 4, sides, Theme.Hex(0xC98245), Theme.Hex(0x8C5124));
        b.AddBox(new Vector3(0f, 0.12f, 0f), new Vector3(0.62f, 0.06f, 0.26f), Theme.Hex(0xF5D29A), Theme.Hex(0xD85A42), Theme.Hex(0x8A5024));
        // Wooden mast + lower boom spar
        b.AddSmoothCylinder(new Vector3(0.08f, 0.12f, 0f), new Vector3(0.08f, 1.06f, 0f), 0.028f, 0.022f, 6, Theme.Hex(0x7A4B24), Theme.Hex(0xA66C3C));
        b.AddSmoothCylinder(new Vector3(0.08f, 0.28f, 0f), new Vector3(-0.56f, 0.30f, 0.12f), 0.020f, 0.018f, 5, Theme.Hex(0x7A4B24), Theme.Hex(0xA66C3C));
        // Billowing warm white-and-gold lateen Brazilian sail (flutters gently on GPU wind!)
        var sTop = new Vector3(0.08f, 1.04f, 0f);
        var sBot = new Vector3(0.08f, 0.28f, 0f);
        var sTip = new Vector3(-0.56f, 0.30f, 0.16f);
        var sailCream = Theme.Hex(0xFFFDF2);
        var sailGold = Theme.Hex(0xFFE07A);
        b.AddFlatTriangle(sTop, sBot, sTip, sailCream, sailCream, sailGold, 0.15f, 0.15f, 0.95f, 0.3f);
        b.AddFlatTriangle(sBot, sTop, sTip, sailCream, sailCream, sailGold, 0.15f, 0.15f, 0.95f, 0.3f);
        // Bright orange-gold pennant at masthead
        b.AddFlatTriangle(sTop, sTop + new Vector3(0f, -0.10f, 0f), sTop + new Vector3(-0.22f, -0.05f, 0.05f), Theme.Orange, Theme.Orange, Theme.Yellow, 0.2f, 0.2f, 1.0f, 0.7f);
        b.AddFlatTriangle(sTop + new Vector3(0f, -0.10f, 0f), sTop, sTop + new Vector3(-0.22f, -0.05f, 0.05f), Theme.Orange, Theme.Orange, Theme.Yellow, 0.2f, 0.2f, 1.0f, 0.7f);
        return b.BuildMesh(dynamic: false);
    }

    private static BuiltSculptedMesh BuildBeaconMesh(SculptedMeshBuilder b)
    {
        b.Clear();
        // Faceted downward golden jewel pointer hovering over selected/recommended island
        b.AddSmoothCylinder(new Vector3(0f, 0.36f, 0f), new Vector3(0f, 0f, 0f), 0.24f, 0.02f, 8, Theme.Yellow, Theme.Orange);
        b.AddSmoothCylinder(new Vector3(0f, 0.36f, 0f), new Vector3(0f, 0.62f, 0f), 0.11f, 0.11f, 8, Theme.Orange, Theme.Hex(0xFFF29C));
        return b.BuildMesh(dynamic: false);
    }

    private static BuiltSculptedMesh BuildFlameMesh(SculptedMeshBuilder b)
    {
        b.Clear();
        b.AddSmoothCylinder(Vector3.Zero, new Vector3(0f, 0.62f, 0f), 0.28f, 0.02f, 9, Theme.Hex(0xF25426), Theme.Yellow, true, true, 0f, 0.9f, 0.2f);
        b.AddSmoothEllipsoid(new Vector3(0f, 0.20f, 0f), new Vector3(0.18f, 0.24f, 0.18f), 5, 8, Theme.Hex(0xFFF699), Theme.Orange, 0.45f, 0.6f);
        return b.BuildMesh(dynamic: false);
    }

    private void BuildBotoDynamicMesh()
    {
        // Sculpted sleek pink dolphin rest mesh along X ∈ [-0.52, +0.52], rigged smoothly across 5 spine bones!
        var b = new SculptedMeshBuilder(320, 480);
        const int rings = 11;
        const int radial = 10;

        // Tapered organic body loft from tail (-0.48) -> wide torso (0.04) -> forehead (0.30) -> slender snout (+0.52)
        ReadOnlySpan<float> xs = [-0.48f, -0.36f, -0.24f, -0.10f, 0.04f, 0.16f, 0.26f, 0.34f, 0.42f, 0.48f, 0.54f];
        ReadOnlySpan<float> rY = [0.025f, 0.055f, 0.105f, 0.155f, 0.175f, 0.165f, 0.135f, 0.085f, 0.045f, 0.032f, 0.015f];
        ReadOnlySpan<float> rZ = [0.160f, 0.060f, 0.095f, 0.145f, 0.165f, 0.155f, 0.125f, 0.070f, 0.040f, 0.030f, 0.014f];

        var pinkBack = Theme.Hex(0xFF72AE);
        var pinkBelly = Theme.Hex(0xFFC2DC);

        for (var r = 0; r < rings; r++)
        {
            for (var s = 0; s < radial; s++)
            {
                var ang = (s / (float)radial) * MathF.PI * 2f;
                var y = MathF.Sin(ang) * rY[r];
                var z = MathF.Cos(ang) * rZ[r];
                var col = y < -0.02f ? pinkBelly : pinkBack;
                var n = Vector3.Normalize(new Vector3(0f, MathF.Sin(ang) / MathF.Max(0.02f, rY[r]), MathF.Cos(ang) / MathF.Max(0.02f, rZ[r])));
                b.AddVertex(new Vector3(xs[r], y, z), n, col);
            }
        }

        for (var r = 0; r < rings - 1; r++)
        {
            var r0 = r * radial;
            var r1 = (r + 1) * radial;
            for (var s = 0; s < radial; s++)
            {
                var next = (s + 1) % radial;
                b.AddQuad(r0 + s, r1 + s, r1 + next, r0 + next);
            }
        }

        // Sleek dorsal fin + twin pectoral flippers + wide horizontal tail flukes
        b.AddFlatTriangle(new Vector3(0.08f, 0.15f, 0f), new Vector3(-0.14f, 0.13f, 0f), new Vector3(-0.12f, 0.30f, 0f), pinkBack, pinkBack, pinkBack.Lighten(0.12f));
        b.AddFlatTriangle(new Vector3(-0.14f, 0.13f, 0f), new Vector3(0.08f, 0.15f, 0f), new Vector3(-0.12f, 0.30f, 0f), pinkBack, pinkBack, pinkBack.Lighten(0.12f));

        b.AddFlatTriangle(new Vector3(0.10f, -0.04f, 0.14f), new Vector3(-0.04f, -0.08f, 0.13f), new Vector3(-0.06f, -0.14f, 0.30f), pinkBack, pinkBelly, pinkBack);
        b.AddFlatTriangle(new Vector3(-0.04f, -0.08f, 0.13f), new Vector3(0.10f, -0.04f, 0.14f), new Vector3(-0.06f, -0.14f, 0.30f), pinkBack, pinkBelly, pinkBack);

        b.AddFlatTriangle(new Vector3(0.10f, -0.04f, -0.14f), new Vector3(-0.04f, -0.08f, -0.13f), new Vector3(-0.06f, -0.14f, -0.30f), pinkBack, pinkBelly, pinkBack);
        b.AddFlatTriangle(new Vector3(-0.04f, -0.08f, -0.13f), new Vector3(0.10f, -0.04f, -0.14f), new Vector3(-0.06f, -0.14f, -0.30f), pinkBack, pinkBelly, pinkBack);

        _botoMesh = b.BuildMesh(dynamic: true);
        if (!_botoMesh.IsValid) return;

        var vCount = _botoMesh.VertexCount;
        _botoRestPos = new Vector3[vCount];
        _botoRestNorm = new Vector3[vCount];
        _botoSkinnedPos = new Vector3[vCount];
        _botoSkinnedNorm = new Vector3[vCount];
        _botoBoneA = new byte[vCount];
        _botoBoneB = new byte[vCount];
        _botoWeightA = new float[vCount];

        var verts = _botoMesh.Mesh.VerticesAs<Vector3>();
        var norms = _botoMesh.Mesh.NormalsAs<Vector3>();
        for (var i = 0; i < vCount; i++)
        {
            var p = verts[i];
            _botoRestPos[i] = p;
            _botoRestNorm[i] = norms[i];

            // Assign smooth 2-bone DQS weights along X ∈ [-0.46, 0.47]
            var u = Math.Clamp((p.X + 0.46f) / 0.93f, 0f, 1f) * 4f;
            var bA = Math.Clamp((int)MathF.Floor(u), 0, 3);
            var frac = Math.Clamp(u - bA, 0f, 1f);
            _botoBoneA[i] = (byte)bA;
            _botoBoneB[i] = (byte)(bA + 1);
            _botoWeightA[i] = 1f - frac;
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

    private void DisposeMeshes()
    {
        for (var i = 0; i < 5; i++)
            _islandMeshes[i].Dispose();

        _oceanMesh.Dispose();
        _buoyUnlockedMesh.Dispose();
        _buoyLockedMesh.Dispose();
        _cloudMesh.Dispose();
        _sailboatMesh.Dispose();
        _beaconMesh.Dispose();
        _flameMesh.Dispose();
        _torreCifraCinzaMesh.Dispose();
        _botoMesh.Dispose();
        _totalMeshVramBytes = 0;
    }

    private static BuiltSculptedMesh BuildTorreCifraCinzaMesh(SculptedMeshBuilder b)
    {
        b.Clear();
        var slateDark = Theme.Hex(0x454E63);
        var slateMid = Theme.Hex(0x636E85);
        var slateLight = Theme.Hex(0x8E99B0);
        var glass = Theme.Hex(0xA6B8CC);
        // Rocky northern islet base + stylized geometric Cifra-Cinza citadel spire
        b.AddContouredIslandMound(Vector3.Zero, 1.45f, 1.15f, -0.35f, 0.52f, 16, slateDark, slateMid, slateLight, 4.2f);
        b.AddContouredIslandMound(new Vector3(0f, 0.45f, 0f), 0.62f, 0.56f, 0f, 1.35f, 12, slateDark, slateMid, glass, 1.1f);
        b.AddContouredIslandMound(new Vector3(0f, 1.65f, 0f), 0.34f, 0.32f, 0f, 0.85f, 10, slateMid, glass, Theme.Hex(0xC9D8E6), 2.3f);
        return b.BuildMesh(dynamic: false);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        DisposeMeshes();
    }
}
