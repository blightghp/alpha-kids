using System.Numerics;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Simulation;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using Raylib_cs;

namespace AlphaKids.Game.Map3D;

/// <summary>
/// Stage P-05 Unified 3D Toon Terrain Diorama Engine for <b>Islands 2, 3, 4 &amp; 5</b>
/// (<i>Floresta Amazônica</i>, <i>Arraial Junino</i>, <i>Rio dos Botos</i>, <i>Sítio do Folclore</i>):
/// <list type="bullet">
///   <item>Eliminates all floating translucent stage panels across the entire game — every island fills the viewport
///         edge-to-edge under <see cref="RenderPassGraph"/> (<c>FSR 1.0</c> on Low/Medium, <c>TAA 3D</c> on High/Ultra).</item>
///   <item>Strictly honors <b>Single-Biome Residency</b> (<c>~6–8 MB VRAM</c>, well under the 28 MB ceiling) and
///         deterministically disposes all GPU buffers on scene exit.</item>
///   <item>Uses conditioned CC0/MIT landmarks from <c>pindorama_meshes.akpak</c> paired with bespoke sculpted biome
///         centerpieces (Grande Samaúma, Grande Fogueira 3D + Balões, Encontro das Águas + Palafitas, Terreiro &amp; Moinho)
///         and reserves the 3 diegetic lore landmarks per island for future v4.0 extra stages.</item>
/// </list>
/// </summary>
public sealed class BiomeIslandTerrain3D : IDisposable
{
    private static readonly Dictionary<string, Vector3> AllStationAnchors = new(StringComparer.OrdinalIgnoreCase)
    {
        // Island 2: Floresta Amazônica (8 stages)
        ["f1_labiais"] = new(-5.40f, 0.58f, 2.05f),
        ["f2_liquidas"] = new(-3.35f, 0.62f, -0.25f),
        ["f3_oclusivas"] = new(-1.10f, 0.62f, 1.95f),
        ["f4_remed_espelho"] = new(-1.35f, 0.60f, -2.55f),
        ["f5_velares"] = new(1.25f, 0.64f, 0.05f),
        ["f6_familias"] = new(3.15f, 0.62f, 2.10f),
        ["f_bonus_araras"] = new(2.65f, 0.62f, -3.10f),
        ["f_boss_samauma"] = new(5.35f, 0.90f, -0.05f),

        // Island 3: Arraial Junino (7 stages)
        ["a1_cvcv"] = new(-5.35f, 0.58f, 1.95f),
        ["a2_cvcvcv"] = new(-3.20f, 0.62f, -0.15f),
        ["a3_remed_espelho"] = new(-1.15f, 0.60f, -2.65f),
        ["a4_remed_vozeamento"] = new(-0.80f, 0.60f, 2.20f),
        ["a5_leitura"] = new(1.55f, 0.62f, 0.15f),
        ["a_bonus_baloes"] = new(2.70f, 0.64f, -3.05f),
        ["a_boss_fogueira"] = new(5.25f, 0.86f, 0.35f),

        // Island 4: Rio dos Botos (7 stages)
        ["r1_ch_lh"] = new(-5.35f, 0.58f, 2.00f),
        ["r2_nh_rr"] = new(-3.30f, 0.62f, -0.30f),
        ["r3_ss_qu"] = new(-0.95f, 0.60f, 2.05f),
        ["r4_nasais"] = new(1.25f, 0.62f, -0.25f),
        ["r5_encontros"] = new(3.15f, 0.62f, 2.00f),
        ["r_bonus_botos"] = new(2.60f, 0.62f, -3.10f),
        ["r_boss_encontro"] = new(5.30f, 0.88f, -0.05f),

        // Island 5: Sítio do Folclore (6 stages)
        ["s1_frases_curtas"] = new(-5.25f, 0.58f, 1.95f),
        ["s2_frases_vivas"] = new(-2.85f, 0.64f, -0.20f),
        ["s3_remed_fluencia"] = new(-1.10f, 0.60f, 2.25f),
        ["s4_compreensao"] = new(1.25f, 0.64f, 0.20f),
        ["s_bonus_vagalumes"] = new(2.55f, 0.66f, -2.95f),
        ["s_boss_coroa"] = new(5.25f, 0.90f, 0.05f),
    };

    private static readonly Vector3[] LagoonAnchors =
    [
        new(-3.8f, 0f, 0.8f),
        new(0.2f, 0f, 0.6f),
        new(4.5f, 0f, 0.1f),
        new(2.6f, 0f, -3.05f),
        new(-1.3f, 0f, -2.55f),
    ];

    private static readonly Vector3[] LanternAnchors = [new(-4.2f, 3.1f, -2.8f), new(0.2f, 3.35f, -3.4f), new(4.1f, 3.05f, -2.5f)];

    private readonly int _worldId;
    private readonly WorldTheme _theme;
    private readonly SphericalHarmonicsL2 _biomeSh;

    private BuiltSculptedMesh _terrainMesh;
    private BuiltSculptedMesh _waterMesh;
    private BuiltSculptedMesh _trailPadOpenMesh;
    private BuiltSculptedMesh _trailPadLockedMesh;
    private BuiltSculptedMesh _buoyLockMesh;
    private BuiltSculptedMesh _landmarkMesh;
    private BuiltSculptedMesh _accentOrbMesh;

    private Camera3D _camera;
    private Vector2 _cameraPanOffset;
    private Vector2 _cameraTargetFocus;
    private float _time;
    private bool _built;
    private bool _disposed;

    public BiomeIslandTerrain3D(int worldId)
    {
        _worldId = Math.Clamp(worldId, 2, 5);
        _theme = WorldCatalog.Get(_worldId).Theme;
        _biomeSh = SphericalHarmonicsL2.ForBiome(_theme);
        _camera = CreateCamera(Vector2.Zero, 0f);
    }

    public int WorldId => _worldId;
    public WorldTheme ThemeKind => _theme;
    public Camera3D Camera => _camera;
    public Vector2 PanOffset => _cameraPanOffset;

    public long ResidentVramBytes =>
        _terrainMesh.GpuVramBytes + _waterMesh.GpuVramBytes
        + _trailPadOpenMesh.GpuVramBytes + _trailPadLockedMesh.GpuVramBytes
        + _buoyLockMesh.GpuVramBytes + _landmarkMesh.GpuVramBytes + _accentOrbMesh.GpuVramBytes;

    /// <summary>Returns the exact 3D ground coordinate of any Island 2–5 stage ID.</summary>
    public static Vector3 GetStationWorldPos(string stageId) =>
        AllStationAnchors.TryGetValue(stageId, out var pos) ? pos : new Vector3(-5.3f, 0.58f, 2.0f);

    /// <summary>Analytic terrain height sampler shared by Lalá's flight controller and stepping stones.</summary>
    public static float SampleTerrainHeight(float x, float z)
    {
        var bossDist = MathF.Sqrt(((x - 5.30f) * (x - 5.30f)) + ((z - 0.05f) * (z - 0.05f)));
        var bossBoost = MathF.Max(0f, 1f - (bossDist / 2.8f)) * 0.36f;

        var isletDist = MathF.Sqrt(((x - 2.60f) * (x - 2.60f)) + ((z + 3.05f) * (z + 3.05f)));
        if (isletDist < 1.65f)
            return 0.48f + (MathF.Max(0f, 1f - (isletDist / 1.65f)) * 0.16f);

        var wave = (MathF.Sin(x * 0.42f) * 0.05f) + (MathF.Cos(z * 0.52f) * 0.04f);
        return Math.Clamp(0.58f + wave + bossBoost, 0.36f, 0.98f);
    }

    public void ApplyDragPan(Vector2 virtualPixelDelta)
    {
        _cameraPanOffset.X = Math.Clamp(_cameraPanOffset.X - (virtualPixelDelta.X * 0.0085f), -2.4f, 2.4f);
        _cameraPanOffset.Y = Math.Clamp(_cameraPanOffset.Y - (virtualPixelDelta.Y * 0.0065f), -1.1f, 1.1f);
    }

    public void ResetPan() => _cameraPanOffset = Vector2.Zero;

    public void Update(float dt, Vector3 lalaWorldPos, bool calm = false)
    {
        _time = calm ? 0f : _time + dt; // Conforto: cenário parado; a câmera continua acompanhando
        var desired = new Vector2(
            Math.Clamp((lalaWorldPos.X * 0.22f) + _cameraPanOffset.X, -2.6f, 2.6f),
            Math.Clamp((lalaWorldPos.Z * 0.16f) + _cameraPanOffset.Y, -1.2f, 1.2f));
        var blend = 1f - MathF.Exp(-4.2f * dt);
        _cameraTargetFocus = Vector2.Lerp(_cameraTargetFocus, desired, blend);
        _camera = CreateCamera(_cameraTargetFocus, _time);
    }

    public Vector2 WorldToScreen(Vector3 worldPos) => VirtualScreen.WorldToVirtual(worldPos, _camera);

    public Vector2 GetStationScreenPos(string stageId, float yOffset = 0.08f) =>
        WorldToScreen(GetStationWorldPos(stageId) + new Vector3(0f, yOffset, 0f));

    /// <summary>Projects the western biome host perch onto 1280×720 virtual 2D screen coordinates (clear above Stage 1!).</summary>
    public Vector2 GetHostScreenPos() =>
        WorldToScreen(new Vector3(-6.45f, _theme == WorldTheme.Rio ? 0.56f : 0.72f, -1.35f));

    public void Draw(IslandStageMap map, IReadOnlySet<string> unlockedIds, int completedCount, GraphicsFeatureSet features)
    {
        if (_disposed) return;
        EnsureBuilt();

        // Os delegados são criados uma vez e leem os argumentos deste quadro: sem fecho novo a cada Draw
        _frame = (map, unlockedIds, completedCount, features);
        _drawScene ??= () => Draw3DScene(_frame.Map, _frame.Unlocked, _frame.Completed, _frame.Features);
        _drawSky ??= DrawSkyBackdrop;

        var passGraph = RenderPassGraph.Active;
        if (passGraph is not null)
        {
            passGraph.ExecuteWorld3DPass(_camera, _drawScene, drawSkyBackdrop2D: _drawSky);
        }
        else
        {
            DrawSkyBackdrop();
            VirtualScreen.Draw3D(_camera, _drawScene);
        }
    }

    private (IslandStageMap Map, IReadOnlySet<string> Unlocked, int Completed, GraphicsFeatureSet Features) _frame;
    private Action? _drawScene;
    private Action? _drawSky;

    private void DrawSkyBackdrop()
    {
        switch (_theme)
        {
            case WorldTheme.Floresta:
                Raylib.DrawRectangleGradientV(0, 0, VirtualScreen.Width, 240, Theme.Hex(0x2F8E78), Theme.Hex(0x7FD6A8));
                Raylib.DrawRectangleGradientV(0, 240, VirtualScreen.Width, VirtualScreen.Height - 240, Theme.Hex(0x7FD6A8), Theme.Hex(0xCFF5D8));
                Raylib.DrawCircleGradient(new Vector2(1110f, 118f), 116f, Theme.Hex(0xFFF3A8).WithAlpha(0.42f), Theme.Hex(0xFFF3A8).WithAlpha(0f));
                break;

            case WorldTheme.Arraial:
                Raylib.DrawRectangleGradientV(0, 0, VirtualScreen.Width, 230, Theme.Hex(0xC95932), Theme.Hex(0xF5A453));
                Raylib.DrawRectangleGradientV(0, 230, VirtualScreen.Width, VirtualScreen.Height - 230, Theme.Hex(0xF5A453), Theme.Hex(0xFFE4A3));
                Raylib.DrawCircleGradient(new Vector2(640f, 165f), 140f, Theme.Hex(0xFFF1B0).WithAlpha(0.45f), Theme.Hex(0xFFF1B0).WithAlpha(0f));
                break;

            case WorldTheme.Rio:
                Raylib.DrawRectangleGradientV(0, 0, VirtualScreen.Width, 230, Theme.Hex(0x2E7FC4), Theme.Hex(0x88D0F0));
                Raylib.DrawRectangleGradientV(0, 230, VirtualScreen.Width, VirtualScreen.Height - 230, Theme.Hex(0x88D0F0), Theme.Hex(0xFFD6B8));
                Raylib.DrawCircleGradient(new Vector2(1090f, 136f), 115f, Theme.Hex(0xFFCAA0).WithAlpha(0.48f), Theme.Hex(0xFFCAA0).WithAlpha(0f));
                break;

            default: // Folclore starlit Brazilian night!
                Raylib.DrawRectangleGradientV(0, 0, VirtualScreen.Width, 260, Theme.Hex(0x131838), Theme.Hex(0x273266));
                Raylib.DrawRectangleGradientV(0, 260, VirtualScreen.Width, VirtualScreen.Height - 260, Theme.Hex(0x273266), Theme.Hex(0x3E4984));
                var moon = new Vector2(1118f, 124f);
                Raylib.DrawCircleGradient(moon, 112f, Theme.Hex(0xFFF3B0).WithAlpha(0.32f), Theme.Hex(0xFFF3B0).WithAlpha(0f));
                Raylib.DrawCircleV(moon, 26f, Theme.Hex(0xFFF7CC));
                Raylib.DrawCircleV(moon + new Vector2(10f, -5f), 22f, Theme.Hex(0x192148));
                // Gentle twinkling constellations (strictly in upper sky margin)
                for (var s = 0; s < 14; s++)
                {
                    var sx = 95f + ((s * 83f) % 1080f);
                    var sy = 96f + ((s * 29f) % 86f);
                    var tw = 0.45f + (0.45f * MathF.Sin((_time * 2.4f) + s));
                    Raylib.DrawCircleV(new Vector2(sx, sy), 2.2f, Theme.Hex(0xFFF6C2).WithAlpha(tw));
                }

                break;
        }
    }

    private void Draw3DScene(IslandStageMap map, IReadOnlySet<string> unlockedIds, int completedCount, GraphicsFeatureSet features)
    {
        var sh = Stylized3DShaderLibrary.Active;
        var hasSty = sh is { IsStylizedReady: true };
        var hasOcean = sh is { IsOceanReady: true };
        var pack = MeshPackLoader.Active;
        var useLowRim = features.EffectiveTier <= GraphicsQualityTier.Low;
        var useHullInk = !useLowRim;
        var tris = 0;
        var dcs = 0;

        var (sunDir, sunCol, skyCol, deepWater, shallowWater, fogCol, shadowTint) = GetLightingPalette(_theme);
        _toon = new ToonFrame(sh, hasSty, useLowRim, useHullInk, pack, sunDir, sunCol, fogCol, shadowTint);
        _assetTris = 0;
        _assetDcs = 0;

        // 1. Animated Biome Water / River / Nocturnal Lagoon
        if (_waterMesh.IsValid)
        {
            if (hasOcean)
            {
                sh!.ConfigureOceanPass(
                    _time,
                    features.MaxOceanOctaves,
                    _camera.Position,
                    sunDir,
                    LagoonAnchors,
                    features.WaterReflections,
                    skyCol,
                    deepWater,
                    shallowWater);
            }

            Raylib.DrawMesh(_waterMesh.Mesh, hasOcean ? sh!.OceanMaterial : default, Matrix4x4.Identity);
            tris += _waterMesh.TriangleCount;
            dcs++;
        }

        // 2. Sculpted Biome Island Landform (gradual Borrão Cinzento recession as stages are completed!)
        var terrainDesat = Math.Clamp(0.24f - (completedCount * 0.05f), 0f, 0.24f);
        if (_terrainMesh.IsValid)
        {
            ConfigureToon(wind: 0f, desat: terrainDesat);
            if (hasSty)
                dcs += sh!.DrawMeshToonInk(_terrainMesh.Mesh, Matrix4x4.Identity, enableInvertedHullOutline: false);
            else
            {
                Raylib.DrawMesh(_terrainMesh.Mesh, default, Matrix4x4.Identity);
                dcs++;
            }

            tris += _terrainMesh.TriangleCount;
        }

        // 3. Curved 3D Stepping-Stone Trails + Diegetic Buoy Locks on locked paths
        // Por índice: percorrer a interface criaria um enumerador a cada quadro
        for (var e = 0; e < map.Edges.Count; e++)
        {
            var edge = map.Edges[e];
            var p0 = GetStationWorldPos(edge.FromId);
            var p1 = GetStationWorldPos(edge.ToId);
            var open = unlockedIds.Contains(edge.FromId) && unlockedIds.Contains(edge.ToId);
            var padMesh = open ? _trailPadOpenMesh : _trailPadLockedMesh;
            if (!padMesh.IsValid) continue;

            var mid = ((p0 + p1) * 0.5f) + new Vector3(0f, 0f, (p1.X - p0.X) * 0.09f);
            const int steps = 5;
            var padEmissive = open && _theme == WorldTheme.Folclore ? 0.32f : 0f;
            ConfigureToon(wind: 0f, desat: open ? 0f : 0.45f, emissive: padEmissive);
            for (var s = 1; s < steps; s++)
            {
                var t = s / (float)steps;
                var omt = 1f - t;
                var pt = (omt * omt * p0) + (2f * omt * t * mid) + (t * t * p1);
                pt.Y = SampleTerrainHeight(pt.X, pt.Z) + 0.03f;
                Raylib.DrawMesh(padMesh.Mesh, hasSty ? sh!.StylizedMaterial : default, MakeTransform(pt, t * 1.3f, open ? 1f : 0.78f));
                tris += padMesh.TriangleCount;
                dcs++;
            }

            if (!open && _buoyLockMesh.IsValid)
            {
                var lockPt = (p0 * 0.45f) + (p1 * 0.55f);
                lockPt.Y = SampleTerrainHeight(lockPt.X, lockPt.Z) + 0.08f + (MathF.Sin((_time * 3f) + lockPt.X) * 0.03f);
                ConfigureToon(wind: 0f, desat: 0.25f);
                if (hasSty)
                    dcs += sh!.DrawMeshToonInk(_buoyLockMesh.Mesh, MakeTransform(lockPt, 0f, 1f), enableInvertedHullOutline: useHullInk, outlineWidth: 0.42f);
                else
                {
                    Raylib.DrawMesh(_buoyLockMesh.Mesh, default, MakeTransform(lockPt, 0f, 1f));
                    dcs++;
                }

                tris += _buoyLockMesh.TriangleCount;
            }
        }

        // 4. Biome-Specific Conditioned CC0/MIT Landmarks + Bespoke Sculpted Centerpieces + v4.0 Portal Markers!
        _configureToon ??= ConfigureToon;
        _drawAsset ??= DrawAsset;
        DrawBiomeLandmarks(unlockedIds, hasSty, useHullInk, _configureToon, _drawAsset, ref tris, ref dcs);
        tris += _assetTris;
        dcs += _assetDcs;

        GraphicsQualityRuntime.Last3DTriangles = tris;
        GraphicsQualityRuntime.Last3DDrawCalls = dcs;
        GraphicsQualityRuntime.Last3DMeshVramBytes = ResidentVramBytes;
    }

    // Iluminação e contadores do quadro em curso, lidos pelos dois auxiliares de desenho abaixo. São métodos, e não
    // funções locais, porque passá-los como delegados criaria um fecho a cada quadro
    private readonly record struct ToonFrame(
        Stylized3DShaderLibrary? Shaders,
        bool Stylized,
        bool LowRim,
        bool HullInk,
        MeshPackLoader? Pack,
        Vector3 SunDirection,
        Vector3 SunColor,
        Vector4 FogColor,
        Vector3 ShadowTint);

    private ToonFrame _toon;
    private int _assetTris;
    private int _assetDcs;
    private Action<float, float, float, float>? _configureToon;
    private Action<string, Vector3, float, float, float, float, float, float>? _drawAsset;

    private void ConfigureToon(float wind = 0.08f, float desat = 0f, float emissive = 0f, float metallic = 0f)
    {
        if (!_toon.Stylized) return;
        _toon.Shaders!.ConfigureStylizedPass(
            _biomeSh,
            _time,
            _camera.Position,
            _toon.SunDirection,
            _toon.SunColor,
            _toon.FogColor,
            new Vector2(22f, 52f),
            groundY: 0f,
            windStrength: wind,
            metallic: metallic,
            emissiveBoost: emissive,
            desaturate: desat,
            shadowTint: _toon.ShadowTint,
            rimInkStrength: _toon.LowRim ? 0.36f : 0f,
            inkColor: PindoramaPalette.InkCoastalIndigo.ToNormalized());
    }

    private void DrawAsset(string id, Vector3 pos, float rotY, float scale, float wind, float desat, float emissive, float outlineW)
    {
        if (_toon.Pack is null || !_toon.Pack.TryGetMesh(id, out var m)) return;
        ConfigureToon(wind, desat, emissive);
        var mat = MakeTransform(pos, rotY, scale);
        if (_toon.Stylized)
            _assetDcs += _toon.Shaders!.DrawMeshToonInk(m.Mesh, mat, enableInvertedHullOutline: _toon.HullInk && outlineW > 0.05f, outlineWidth: outlineW);
        else
        {
            Raylib.DrawMesh(m.Mesh, default, mat);
            _assetDcs++;
        }

        _assetTris += m.TriangleCount;
    }

    private void DrawBiomeLandmarks(
        IReadOnlySet<string> unlockedIds,
        bool hasSty,
        bool useHullInk,
        Action<float, float, float, float> configureToon,
        Action<string, Vector3, float, float, float, float, float, float> drawAsset,
        ref int tris,
        ref int dcs)
    {
        var sh = Stylized3DShaderLibrary.Active;

        switch (_theme)
        {
            case WorldTheme.Floresta:
                var bossFOpen = unlockedIds.Contains("f_boss_samauma");
                var bonusFOpen = unlockedIds.Contains("f_bonus_araras");
                // Amazon canopy trees, giant lily pads (Vitórias-Régias), wooden boardwalks & Caju's rock
                drawAsset("tropical_arvore", new Vector3(-5.05f, 0.52f, -1.65f), 0.5f, 1.05f, 0.14f, 0f, 0f, 0.45f);
                drawAsset("tropical_arvore", new Vector3(-2.65f, 0.56f, -1.55f), -0.4f, 0.96f, 0.14f, 0f, 0f, 0.45f);
                drawAsset("tropical_arvore", new Vector3(0.45f, 0.58f, -1.40f), 0.9f, 0.92f, 0.14f, 0f, 0f, 0.45f);
                drawAsset("tropical_arvore", new Vector3(4.25f, 0.60f, 2.15f), 1.3f, 0.96f, 0.14f, 0f, 0f, 0.45f);
                drawAsset("praia_ponte", new Vector3(-1.25f, 0.46f, -1.25f), 0.35f, 0.88f, 0f, 0f, 0f, 0.48f); // Passarela!
                drawAsset("praia_ponte", new Vector3(3.45f, 0.48f, 0.95f), 1.15f, 0.88f, 0f, bossFOpen ? 0f : 0.45f, 0f, 0.48f);
                drawAsset("floresta_vitoria_regia", new Vector3(-4.45f, 0.06f, 3.05f), 0.2f, 1.15f, 0.08f, 0f, 0f, 0.25f);
                drawAsset("floresta_vitoria_regia", new Vector3(1.15f, 0.06f, 3.15f), 1.1f, 1.05f, 0.08f, 0f, 0f, 0.25f);
                drawAsset("floresta_vitoria_regia", new Vector3(2.65f, 0.12f, -3.10f), 0.6f, 1.35f, 0.08f, bonusFOpen ? 0f : 0.42f, 0f, 0.30f);
                drawAsset("plat_moeda_estrela", new Vector3(2.65f, 1.38f + (MathF.Sin(_time * 3.2f) * 0.11f), -3.05f), _time * 1.8f, 0.70f, 0f, bonusFOpen ? 0f : 0.52f, bonusFOpen ? 0.24f : 0f, 0.25f);
                drawAsset("praia_rocha_a", new Vector3(-6.45f, 0.46f, -1.35f), 0.3f, 0.85f, 0f, 0f, 0f, 0.45f); // Caju's rock
                drawAsset("plat_grama", new Vector3(-3.85f, 0.58f, 1.35f), 0.2f, 0.75f, 0.16f, 0f, 0f, 0.25f);
                drawAsset("plat_grama", new Vector3(1.85f, 0.58f, 1.45f), 1.4f, 0.75f, 0.16f, 0f, 0f, 0.25f);
                drawAsset("plat_bandeira", new Vector3(-5.95f, 0.52f, 1.25f), 0.2f, 0.65f, 0.16f, 0f, 0f, 0.30f);

                // Sculpted Grande Samaúma centerpiece crowning BossGate!
                if (_landmarkMesh.IsValid)
                {
                    configureToon(0.06f, bossFOpen ? 0f : 0.38f, 0f, 0f);
                    var sMat = MakeTransform(new Vector3(5.65f, 0.80f, -0.95f), 0.15f, 1.0f);
                    if (hasSty)
                        dcs += sh!.DrawMeshToonInk(_landmarkMesh.Mesh, sMat, enableInvertedHullOutline: useHullInk, outlineWidth: 0.52f);
                    else
                    {
                        Raylib.DrawMesh(_landmarkMesh.Mesh, default, sMat);
                        dcs++;
                    }

                    tris += _landmarkMesh.TriangleCount;
                }

                break;

            case WorldTheme.Arraial:
                var bossAOpen = unlockedIds.Contains("a_boss_fogueira");
                var bonusAOpen = unlockedIds.Contains("a_bonus_baloes");
                // Colonial yellow houses, São João stall, golden balloons & crackling 3D Grande Fogueira!
                drawAsset("arraial_casinha", new Vector3(-3.45f, 0.58f, -1.35f), 0.28f, 0.92f, 0f, 0f, 0f, 0.52f);
                drawAsset("praia_barraquinha", new Vector3(1.45f, 0.58f, -1.25f), -0.35f, 0.90f, 0f, 0f, 0f, 0.50f);
                drawAsset("arraial_casinha", new Vector3(4.55f, 0.68f, -1.55f), -0.55f, 0.88f, 0f, 0f, 0f, 0.52f);
                drawAsset("plat_ilha_redonda", new Vector3(2.70f, 0.18f, -3.05f), 0.2f, 0.82f, 0f, bonusAOpen ? 0f : 0.45f, 0f, 0.45f);
                drawAsset("plat_moeda_estrela", new Vector3(2.70f, 1.42f + (MathF.Sin(_time * 3.2f) * 0.11f), -3.00f), _time * 1.8f, 0.70f, 0f, bonusAOpen ? 0f : 0.50f, bonusAOpen ? 0.25f : 0f, 0.25f);
                drawAsset("tropical_arvore", new Vector3(-5.15f, 0.52f, -1.55f), 0.6f, 0.86f, 0.12f, 0f, 0f, 0.45f);
                drawAsset("praia_rocha_a", new Vector3(-6.45f, 0.46f, -1.35f), 0.4f, 0.84f, 0f, 0f, 0f, 0.45f); // Dona Capivara terrace
                drawAsset("plat_bandeira", new Vector3(-5.85f, 0.54f, 1.15f), 0.2f, 0.68f, 0.16f, 0f, 0f, 0.30f);

                // Crackling animated 3D Grande Fogueira crowning BossGate!
                if (_landmarkMesh.IsValid)
                {
                    var flicker = 1f + (MathF.Sin(_time * 9.5f) * 0.08f);
                    configureToon(0.05f, bossAOpen ? 0f : 0.35f, bossAOpen ? 0.45f : 0.18f, 0f);
                    var fMat = MakeTransform(new Vector3(5.55f, 0.84f, -0.75f), _time * 0.6f, flicker);
                    if (hasSty)
                        dcs += sh!.DrawMeshToonInk(_landmarkMesh.Mesh, fMat, enableInvertedHullOutline: useHullInk, outlineWidth: 0.45f);
                    else
                    {
                        Raylib.DrawMesh(_landmarkMesh.Mesh, default, fMat);
                        dcs++;
                    }

                    tris += _landmarkMesh.TriangleCount;
                }

                // 3 Floating glowing São João paper lanterns drifting softly across the sunset sky!
                if (_accentOrbMesh.IsValid)
                {
                    for (var i = 0; i < LanternAnchors.Length; i++)
                    {
                        var lp = LanternAnchors[i] + new Vector3(MathF.Sin((_time * 0.7f) + i) * 0.25f, MathF.Cos((_time * 1.1f) + i) * 0.14f, 0f);
                        configureToon(0f, 0f, 0.42f, 0f);
                        Raylib.DrawMesh(_accentOrbMesh.Mesh, hasSty ? sh!.StylizedMaterial : default, MakeTransform(lp, (_time * 0.5f) + i, 1.0f));
                        tris += _accentOrbMesh.TriangleCount;
                        dcs++;
                    }
                }

                break;

            case WorldTheme.Rio:
                var bossROpen = unlockedIds.Contains("r_boss_encontro");
                var bonusROpen = unlockedIds.Contains("r_bonus_botos");
                // Stilt bridges (Palafitas), lily pads, river port stall & Encontro das Águas glowing arch!
                drawAsset("praia_ponte", new Vector3(-3.30f, 0.46f, -1.45f), 0.55f, 0.92f, 0f, 0f, 0f, 0.48f);
                drawAsset("praia_ponte", new Vector3(1.15f, 0.46f, -1.35f), 1.48f, 0.92f, 0f, 0f, 0f, 0.48f);
                drawAsset("praia_barraquinha", new Vector3(-1.05f, 0.56f, -1.45f), 0.25f, 0.88f, 0f, 0f, 0f, 0.50f); // Porto do Rio
                drawAsset("floresta_vitoria_regia", new Vector3(-5.95f, 0.08f, 0.65f), 0.4f, 1.15f, 0.08f, 0f, 0f, 0.25f);
                drawAsset("floresta_vitoria_regia", new Vector3(-2.15f, 0.08f, 3.05f), 1.2f, 1.15f, 0.08f, 0f, 0f, 0.25f);
                drawAsset("floresta_vitoria_regia", new Vector3(2.60f, 0.14f, -3.10f), 0.8f, 1.38f, 0.08f, bonusROpen ? 0f : 0.45f, 0f, 0.28f);
                drawAsset("plat_moeda_estrela", new Vector3(2.60f, 1.42f + (MathF.Sin(_time * 3.2f) * 0.11f), -3.05f), _time * 1.9f, 0.72f, 0f, bonusROpen ? 0f : 0.52f, bonusROpen ? 0.25f : 0f, 0.25f);
                drawAsset("tropical_arvore", new Vector3(-4.95f, 0.52f, -1.65f), 0.5f, 0.90f, 0.14f, 0f, 0f, 0.45f);
                drawAsset("tropical_arvore", new Vector3(4.35f, 0.58f, 2.05f), 1.0f, 0.90f, 0.14f, 0f, 0f, 0.45f);
                drawAsset("plat_bandeira", new Vector3(-5.85f, 0.52f, 1.25f), 0.2f, 0.65f, 0.16f, 0f, 0f, 0.30f);

                // Glowing Encontro das Águas water-crystal monument crowning BossGate!
                if (_landmarkMesh.IsValid)
                {
                    configureToon(0f, bossROpen ? 0f : 0.38f, bossROpen ? 0.35f : 0.10f, 0.25f);
                    var rMat = MakeTransform(new Vector3(5.60f, 0.82f, -1.00f), _time * 0.35f, 1.0f);
                    if (hasSty)
                        dcs += sh!.DrawMeshToonInk(_landmarkMesh.Mesh, rMat, enableInvertedHullOutline: useHullInk, outlineWidth: 0.48f);
                    else
                    {
                        Raylib.DrawMesh(_landmarkMesh.Mesh, default, rMat);
                        dcs++;
                    }

                    tris += _landmarkMesh.TriangleCount;
                }

                break;

            default: // WorldTheme.Folclore — Moinho do Folclore, Casarão, Fireflies & Boi Estrela crown!
                var bossSOpen = unlockedIds.Contains("s_boss_coroa");
                var bonusSOpen = unlockedIds.Contains("s_bonus_vagalumes");
                drawAsset("folclore_moinho", new Vector3(-3.05f, 0.60f, -1.45f), 0.35f, 0.96f, 0f, 0f, 0.12f, 0.54f);
                drawAsset("arraial_casinha", new Vector3(1.25f, 0.60f, -1.35f), -0.30f, 0.90f, 0f, 0f, 0.14f, 0.50f);
                drawAsset("plat_ilha_redonda", new Vector3(2.55f, 0.18f, -2.95f), 0.2f, 0.84f, 0f, bonusSOpen ? 0f : 0.42f, 0.08f, 0.45f);
                drawAsset("plat_moeda_estrela", new Vector3(2.55f, 1.42f + (MathF.Sin(_time * 3.4f) * 0.12f), -2.90f), _time * 1.9f, 0.72f, 0f, bonusSOpen ? 0f : 0.48f, 0.32f, 0.25f);
                drawAsset("tropical_arvore", new Vector3(-5.05f, 0.52f, -1.55f), 0.5f, 0.92f, 0.12f, 0f, 0.06f, 0.45f);
                drawAsset("tropical_arvore", new Vector3(4.35f, 0.58f, 2.05f), 1.1f, 0.90f, 0.12f, 0f, 0.06f, 0.45f);
                drawAsset("praia_rocha_a", new Vector3(-6.45f, 0.46f, -1.35f), 0.3f, 0.86f, 0f, 0f, 0.08f, 0.45f); // Saci & Boi clearing
                drawAsset("plat_bandeira", new Vector3(-5.75f, 0.54f, 1.20f), 0.2f, 0.65f, 0.15f, 0f, 0.12f, 0.30f);

                // Golden Reader's Crown / Terreiro Lantern Gazebo at BossGate
                if (_landmarkMesh.IsValid)
                {
                    configureToon(0f, bossSOpen ? 0f : 0.32f, bossSOpen ? 0.50f : 0.22f, 0.35f);
                    var cMat = MakeTransform(new Vector3(5.60f, 0.86f, -0.95f), _time * 0.55f, 1.0f);
                    if (hasSty)
                        dcs += sh!.DrawMeshToonInk(_landmarkMesh.Mesh, cMat, enableInvertedHullOutline: useHullInk, outlineWidth: 0.45f);
                    else
                    {
                        Raylib.DrawMesh(_landmarkMesh.Mesh, default, cMat);
                        dcs++;
                    }

                    tris += _landmarkMesh.TriangleCount;
                }

                // Glowing firefly orbs drifting gently over the nocturnal folkloric hills
                if (_accentOrbMesh.IsValid)
                {
                    for (var fi = 0; fi < 5; fi++)
                    {
                        var fx = -4.2f + (fi * 2.2f) + (MathF.Sin((_time * 1.1f) + fi) * 0.45f);
                        var fy = 1.65f + (MathF.Cos((_time * 1.6f) + (fi * 1.4f)) * 0.35f);
                        var fz = -1.6f + ((fi % 2) * 2.2f);
                        configureToon(0f, 0f, 0.62f, 0f);
                        Raylib.DrawMesh(_accentOrbMesh.Mesh, hasSty ? sh!.StylizedMaterial : default, MakeTransform(new Vector3(fx, fy, fz), _time + fi, 0.55f));
                        tris += _accentOrbMesh.TriangleCount;
                        dcs++;
                    }
                }

                break;
        }

        // Stylized drifting clouds across upper horizon (all biomes)
        drawAsset("mundo_nuvem", new Vector3(-4.8f + (MathF.Sin(_time * 0.16f) * 0.6f), 4.65f, -4.6f), 0.1f, 0.92f, 0.08f, _theme == WorldTheme.Folclore ? 0.35f : 0f, 0f, 0.32f);
        drawAsset("mundo_nuvem", new Vector3(3.6f + (MathF.Cos(_time * 0.14f) * 0.6f), 4.85f, -5.0f), -0.2f, 0.82f, 0.08f, _theme == WorldTheme.Folclore ? 0.35f : 0f, 0f, 0.32f);
    }

    private void EnsureBuilt()
    {
        if (_built || _disposed) return;
        _built = true;

        var (cliff, mid, top, bossTop, padDark, padMid, padLight) = GetTerrainPalette(_theme);

        // 1. Sculpted multi-lobe Brazilian biome peninsula + eastern BossGate promontory + offshore bonus islet
        var tb = new SculptedMeshBuilder(4096, 6144);
        tb.AddContouredIslandMound(new Vector3(-3.8f, 0f, 0.8f), 4.1f, 3.2f, -0.45f, 0.58f, 28, cliff, mid, top, 2.1f + _worldId);
        tb.AddContouredIslandMound(new Vector3(0.4f, 0f, 0.6f), 4.2f, 3.1f, -0.45f, 0.60f, 28, cliff, mid, top, 4.3f + _worldId);
        tb.AddContouredIslandMound(new Vector3(4.3f, 0f, 0.2f), 3.6f, 2.9f, -0.45f, 0.66f, 28, cliff, mid, Theme.Lerp(top, bossTop, 0.45f), 6.2f + _worldId);
        tb.AddContouredIslandMound(new Vector3(5.45f, 0.32f, -0.45f), 2.15f, 1.85f, -0.25f, 0.54f, 22, cliff, mid, bossTop, 7.8f + _worldId);
        tb.AddContouredIslandMound(new Vector3(2.60f, 0f, -3.05f), 1.65f, 1.35f, -0.42f, 0.50f, 20, cliff, mid, bossTop, 9.4f + _worldId);
        // Optional northern remediation terrace on Floresta / Arraial
        if (_theme is WorldTheme.Floresta or WorldTheme.Arraial)
            tb.AddContouredIslandMound(new Vector3(-1.25f, 0f, -2.55f), 1.75f, 1.45f, -0.42f, 0.56f, 20, cliff, mid, top, 11.2f);
        _terrainMesh = tb.BuildMesh();

        // 2. Wide Gerstner Water / River / Nocturnal Lagoon plane
        var ob = new SculptedMeshBuilder(2600, 4800);
        ob.AddOceanGrid(new Vector3(0f, 0f, -2.5f), width: 78f, depth: 66f, segsX: 36, segsZ: 32);
        _waterMesh = ob.BuildMesh();

        // 3. Stepping-stone pads (biome-specific colors with strong contrast against ground!)
        var po = new SculptedMeshBuilder(128, 192);
        po.AddContouredIslandMound(Vector3.Zero, 0.28f, 0.24f, -0.02f, 0.09f, 12, padDark, padMid, padLight, 0.5f);
        _trailPadOpenMesh = po.BuildMesh();

        var pl = new SculptedMeshBuilder(128, 192);
        pl.AddContouredIslandMound(Vector3.Zero, 0.20f, 0.18f, -0.02f, 0.06f, 10, Theme.Hex(0x5F6878), Theme.Hex(0x8891A0), Theme.Hex(0xABB3C0), 1.2f);
        _trailPadLockedMesh = pl.BuildMesh();

        // 4. Diegetic buoy lock marker
        var bl = new SculptedMeshBuilder(160, 256);
        bl.AddContouredIslandMound(Vector3.Zero, 0.22f, 0.22f, 0f, 0.34f, 12, Theme.Red.Darken(0.2f), Theme.Red, Theme.Panel, 2.0f);
        _buoyLockMesh = bl.BuildMesh();

        // 5. Bespoke sculpted BossGate signature landmark per biome
        var lm = new SculptedMeshBuilder(512, 768);
        switch (_theme)
        {
            case WorldTheme.Floresta: // Giant Sacred Amazonian Grande Samaúma Tree
                lm.AddContouredIslandMound(new Vector3(0f, 0.10f, 0f), 0.55f, 0.55f, 0f, 1.35f, 14, Theme.Hex(0x5A361C), Theme.Hex(0x7B4E2D), Theme.Hex(0x94623C), 1.1f);
                lm.AddContouredIslandMound(new Vector3(0f, 1.32f, 0f), 1.48f, 1.35f, -0.25f, 0.92f, 18, Theme.Hex(0x1E6B3C), Theme.Hex(0x2EA659), Theme.Hex(0x63C971), 2.5f);
                lm.AddContouredIslandMound(new Vector3(0f, 2.08f, 0f), 0.92f, 0.88f, -0.15f, 0.55f, 14, Theme.Hex(0x2EA659), Theme.Hex(0x52C46B), Theme.Hex(0xE8C84A), 3.7f);
                break;

            case WorldTheme.Arraial: // Crisp stylized faceted 3D Grande Fogueira Junina (crossed logs + sharp tongues of flame!)
                lm.AddContouredIslandMound(new Vector3(0f, 0.04f, 0f), 0.88f, 0.88f, 0f, 0.30f, 10, Theme.Hex(0x4E2610), Theme.Hex(0x78401E), Theme.Hex(0x9C582B), 0.8f);
                for (var fi = 0; fi < 6; fi++)
                {
                    var ang = fi * (MathF.Tau / 6f);
                    var ang2 = ang + 0.55f;
                    var r = 0.58f;
                    var pA = new Vector3(MathF.Cos(ang) * r, 0.24f, MathF.Sin(ang) * r);
                    var pB = new Vector3(MathF.Cos(ang2) * r, 0.24f, MathF.Sin(ang2) * r);
                    var tip = new Vector3(MathF.Cos(ang + 0.27f) * 0.16f, 1.48f + ((fi % 2) * 0.35f), MathF.Sin(ang + 0.27f) * 0.16f);
                    lm.AddFlatTriangle(pA, pB, tip, Theme.Red, Theme.Orange, Theme.Yellow, 0.1f, 0.1f, 0.9f, 0.5f);
                    lm.AddFlatTriangle(pB, pA, tip, Theme.Orange, Theme.Red, Theme.Yellow, 0.1f, 0.1f, 0.9f, 0.5f);
                }

                lm.AddContouredIslandMound(new Vector3(0f, 0.30f, 0f), 0.42f, 0.42f, 0f, 0.72f, 10, Theme.Orange, Theme.Yellow, Theme.Hex(0xFFF6C2), 2.2f);
                break;

            case WorldTheme.Rio: // Encontro das Águas sculpted crystal prism + warm sandstone shrine
                lm.AddContouredIslandMound(new Vector3(0f, 0.05f, 0f), 0.92f, 0.92f, 0f, 0.42f, 12, Theme.Hex(0x9E5C2E), Theme.Hex(0xD48F44), Theme.Hex(0xE8B96B), 1.5f);
                for (var ci = 0; ci < 5; ci++)
                {
                    var a0 = ci * (MathF.Tau / 5f);
                    var a1 = (ci + 1) * (MathF.Tau / 5f);
                    var p0 = new Vector3(MathF.Cos(a0) * 0.46f, 0.40f, MathF.Sin(a0) * 0.46f);
                    var p1 = new Vector3(MathF.Cos(a1) * 0.46f, 0.40f, MathF.Sin(a1) * 0.46f);
                    var apex = new Vector3(0f, 1.98f, 0f);
                    var cBase = ci % 2 == 0 ? Theme.Hex(0x1E9EB3) : Theme.Hex(0xF07EB0);
                    lm.AddFlatTriangle(p0, p1, apex, cBase, cBase.Lighten(0.18f), Theme.Hex(0xE4FAFF), 0f, 0f, 0.2f, 0.5f);
                    lm.AddFlatTriangle(p1, p0, apex, cBase.Lighten(0.18f), cBase, Theme.Hex(0xE4FAFF), 0f, 0f, 0.2f, 0.5f);
                }

                break;

            default: // Folclore Golden Reader's Crown & Lantern Pedestal
                lm.AddContouredIslandMound(new Vector3(0f, 0.05f, 0f), 0.88f, 0.88f, 0f, 0.55f, 14, Theme.Hex(0x3B336B), Theme.Hex(0x5D52A8), Theme.Hex(0x8D7EE0), 1.4f);
                lm.AddContouredIslandMound(new Vector3(0f, 0.65f, 0f), 0.62f, 0.62f, 0f, 0.92f, 14, Theme.Orange, Theme.Yellow, Theme.Hex(0xFFF7C2), 3.3f);
                break;
        }

        _landmarkMesh = lm.BuildMesh();

        // 6. Floating glowing lantern / firefly orb mesh
        var ao = new SculptedMeshBuilder(128, 192);
        var orbCol = _theme == WorldTheme.Arraial ? Theme.Orange : Theme.Yellow;
        ao.AddContouredIslandMound(Vector3.Zero, 0.24f, 0.24f, -0.22f, 0.28f, 12, orbCol.Darken(0.15f), orbCol, Theme.Hex(0xFFF7C4), 1.0f);
        _accentOrbMesh = ao.BuildMesh();
    }

    private static (Color Cliff, Color Mid, Color Top, Color BossTop, Color PadDark, Color PadMid, Color PadLight) GetTerrainPalette(WorldTheme theme) =>
        theme switch
        {
            WorldTheme.Floresta => (
                Theme.Hex(0x6E4C2E), Theme.Hex(0x4C9B55), Theme.Hex(0x6DB864), Theme.Hex(0x85C96A),
                Theme.Hex(0x734521), Theme.Hex(0xB5743C), Theme.Hex(0xDFA566)),
            WorldTheme.Arraial => (
                Theme.Hex(0x9C5530), Theme.Hex(0xC9864B), Theme.Hex(0xDFAA6C), Theme.Hex(0xE8BC7C),
                Theme.Hex(0x9E3626), Theme.Hex(0xD95D39), Theme.Hex(0xF5B552)),
            WorldTheme.Rio => (
                Theme.Hex(0x7D5432), Theme.Hex(0x4F9B58), Theme.Hex(0x6DB86B), Theme.Hex(0x84C97A),
                Theme.Hex(0x7C4A22), Theme.Hex(0xBC7E42), Theme.Hex(0xEBC07E)),
            _ => ( // Folclore moonlit velvet-moss hills + glowing amber lantern stones
                Theme.Hex(0x283259), Theme.Hex(0x3A5478), Theme.Hex(0x4C7388), Theme.Hex(0x648CA0),
                Theme.Hex(0xB5731D), Theme.Hex(0xF0B23A), Theme.Hex(0xFFF2A6)),
        };

    private static (Vector3 SunDir, Vector3 SunCol, Vector3 SkyCol, Vector3 DeepWater, Vector3 ShallowWater, Vector4 FogCol, Vector3 ShadowTint)
        GetLightingPalette(WorldTheme theme) =>
        theme switch
        {
            WorldTheme.Floresta => (
                Vector3.Normalize(new Vector3(0.48f, 0.82f, 0.32f)),
                new Vector3(0.95f, 0.96f, 0.84f),
                new Vector3(0.62f, 0.88f, 0.78f),
                new Vector3(0.06f, 0.34f, 0.34f),
                new Vector3(0.18f, 0.64f, 0.58f),
                new Vector4(0.62f, 0.88f, 0.78f, 0.54f),
                new Vector3(0.16f, 0.42f, 0.38f)),

            WorldTheme.Arraial => (
                Vector3.Normalize(new Vector3(-0.45f, 0.65f, 0.55f)),
                new Vector3(1.00f, 0.86f, 0.68f),
                new Vector3(0.94f, 0.72f, 0.52f),
                new Vector3(0.14f, 0.24f, 0.44f),
                new Vector3(0.46f, 0.44f, 0.56f),
                new Vector4(0.92f, 0.72f, 0.52f, 0.52f),
                new Vector3(0.42f, 0.26f, 0.44f)),

            WorldTheme.Rio => (
                Vector3.Normalize(new Vector3(0.52f, 0.76f, 0.38f)),
                new Vector3(1.00f, 0.92f, 0.82f),
                new Vector3(0.74f, 0.86f, 0.94f),
                new Vector3(0.10f, 0.44f, 0.56f),
                new Vector3(0.28f, 0.76f, 0.74f),
                new Vector4(0.76f, 0.88f, 0.94f, 0.50f),
                new Vector3(0.24f, 0.44f, 0.62f)),

            _ => ( // Folclore moonlit night
                Vector3.Normalize(new Vector3(0.45f, 0.80f, 0.35f)),
                new Vector3(0.84f, 0.88f, 1.00f),
                new Vector3(0.20f, 0.26f, 0.48f),
                new Vector3(0.06f, 0.10f, 0.24f),
                new Vector3(0.16f, 0.24f, 0.46f),
                new Vector4(0.18f, 0.22f, 0.42f, 0.58f),
                new Vector3(0.14f, 0.18f, 0.40f)),
        };

    private static Camera3D CreateCamera(Vector2 focus, float time)
    {
        var breathY = MathF.Sin(time * 0.55f) * 0.06f;
        return new Camera3D
        {
            Position = new Vector3(focus.X, 9.65f + breathY, 14.35f + focus.Y),
            Target = new Vector3(focus.X, 0.35f, -0.30f + focus.Y),
            Up = Vector3.UnitY,
            FovY = 36.2f,
            Projection = CameraProjection.Perspective,
        };
    }

    private static Matrix4x4 MakeTransform(Vector3 pos, float rotY, float scale)
    {
        var m = Matrix4x4.CreateScale(scale) * Matrix4x4.CreateRotationY(rotY) * Matrix4x4.CreateTranslation(pos);
        return Matrix4x4.Transpose(m);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _terrainMesh.Dispose();
        _waterMesh.Dispose();
        _trailPadOpenMesh.Dispose();
        _trailPadLockedMesh.Dispose();
        _buoyLockMesh.Dispose();
        _landmarkMesh.Dispose();
        _accentOrbMesh.Dispose();
    }
}
