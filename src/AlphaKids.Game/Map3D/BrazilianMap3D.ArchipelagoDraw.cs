using System.Numerics;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Simulation;
using AlphaKids.Game.Animation;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using Raylib_cs;

namespace AlphaKids.Game.Map3D;

public sealed partial class BrazilianMap3D
{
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

        // 7a. Stage P-05: Mysterious northeastern silhouette of Island 6 (A Torre Cifra-Cinza — beyond Island 5, clear of subtitle bar!)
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

        // 7b. Sculpted 3D Fluffy Drifting Clouds high in the sky backdrop (Frustum Culled)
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

        // 3. Build shared sculpted Buoys, Fluffy 3D Cloud, Wave-Riding Sailboat, Beacon, Campfire Flame & Island 6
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
}
