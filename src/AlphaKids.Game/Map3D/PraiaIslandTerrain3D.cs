using System.Numerics;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Simulation;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using Raylib_cs;

namespace AlphaKids.Game.Map3D;

/// <summary>
/// Stage P-04 Pilot 3D Toon Terrain for <b>Island 1 — Praia das Vogais</b> (Doc 04 §6.2, Doc 09 §1):
/// <list type="bullet">
///   <item>Completely eliminates the floating translucent stage panel: the full sculpted coastal peninsula + offshore
///         treasure islet fills the screen edge-to-edge inside the animated Gerstner Trochoidal Ocean.</item>
///   <item>Populates the terrain with conditioned CC0/MIT meshes from <c>pindorama_meshes.akpak</c>
///         (Farol do A-E-I-O-U, Barraquinha do Coco, Ponte da Restinga, Rochas, Árvores, Nuvens, Ilhota do Tesouro)
///         under <see cref="RenderPassGraph"/> (FSR 1.0 on Low/Medium, TAA 3D on High/Ultra) and Cartoon Ink-Outline.</item>
///   <item>Ignites the 5 colored vowel lenses (<c>A, E, I, O, U</c>) atop the Farol as the child progresses.</item>
///   <item>Reserves the 3 lore expedition landmarks (<i>Orla das Jangadas</i>, <i>Dunas do Vento</i>, <i>Escadaria do Farol</i>)
///         cleanly in the terrain for future v4.0 extra stages with zero rework.</item>
/// </list>
/// </summary>
public sealed class PraiaIslandTerrain3D : IDisposable
{
    private static readonly Vector3 SunDir = Vector3.Normalize(new Vector3(0.56f, 0.78f, 0.34f));
    private static readonly Vector3 SunColor = new(1.00f, 0.95f, 0.82f);
    private static readonly Vector3 SkyHorizonColor = new(0.73f, 0.92f, 0.99f);
    private static readonly Vector3 DeepSeaColor = PindoramaPalette.DeepAtlantic.ToNormalized();
    private static readonly Vector3 ShallowSeaColor = PindoramaPalette.LagoonTurquoise.ToNormalized();
    private static readonly Vector4 FogColor = new(0.73f, 0.92f, 0.99f, 0.56f);
    private static readonly Vector2 FogRange = new(22f, 52f);

    private static readonly Vector3[] OceanLagoonAnchors =
    [
        new(-3.8f, 0f, 1.0f),   // West cove
        new(0.2f, 0f, 0.8f),    // Central beach
        new(4.5f, 0f, 0.2f),    // Farol promontory
        new(2.55f, 0f, -3.15f), // Offshore treasure islet
        new(-6.0f, 0f, 2.0f),   // Jangada cove
    ];

    // Canonical 3D world-space anchor coordinates for the 7 Island 1 stages (well-spaced across full coastline)
    private static readonly Dictionary<string, Vector3> StationAnchors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["p1_rimas"] = new(-5.40f, 0.56f, 2.15f),         // 1. Orla das Jangadas / Concha
        ["p2_silabas"] = new(-3.30f, 0.62f, -0.05f),      // 2. Barraquinha do Coco
        ["p3_som_inicial"] = new(-1.10f, 0.64f, 2.05f),   // 3. Dunas do Vento Cantante
        ["p4_vogais_ae"] = new(0.95f, 0.60f, 0.30f),      // 4. Ponte da Restinga
        ["p5_vogais_iou"] = new(3.05f, 0.62f, 2.05f),     // 5. Enseada do I, O e U
        ["p_bonus_estrelas"] = new(2.55f, 0.64f, -3.15f), // B. Ilhota do Tesouro (offshore north)
        ["p_boss_farol"] = new(5.35f, 0.90f, 0.20f),      // 7. Farol do A-E-I-O-U
    };

    private static readonly Color[] VowelLensColors =
    [
        Theme.Hex(0xF24B4B), // A - Red
        Theme.Hex(0xFF9838), // E - Orange
        Theme.Hex(0xFFD644), // I - Yellow
        Theme.Hex(0x2BC4C4), // O - Turquoise
        Theme.Hex(0x9A6BFF), // U - Violet
    ];

    private readonly SphericalHarmonicsL2 _praiaSh = SphericalHarmonicsL2.ForBiome(WorldTheme.Praia);
    private BuiltSculptedMesh _terrainMesh;
    private BuiltSculptedMesh _oceanMesh;
    private BuiltSculptedMesh _trailPadOpenMesh;
    private BuiltSculptedMesh _trailPadLockedMesh;
    private BuiltSculptedMesh _buoyLockMesh;
    private readonly BuiltSculptedMesh[] _lensOrbMeshes = new BuiltSculptedMesh[5];
    private BuiltSculptedMesh _jangadaMesh;

    private Camera3D _camera;
    private Vector2 _cameraPanOffset;
    private Vector2 _cameraTargetFocus;
    private float _time;
    private bool _built;
    private bool _disposed;

    public PraiaIslandTerrain3D()
    {
        _camera = CreateCamera(Vector2.Zero, 0f);
    }

    public Camera3D Camera => _camera;
    public Vector2 PanOffset => _cameraPanOffset;

    public long ResidentVramBytes
    {
        get
        {
            long sum = _terrainMesh.GpuVramBytes + _oceanMesh.GpuVramBytes
                + _trailPadOpenMesh.GpuVramBytes + _trailPadLockedMesh.GpuVramBytes
                + _buoyLockMesh.GpuVramBytes + _jangadaMesh.GpuVramBytes;
            for (var i = 0; i < _lensOrbMeshes.Length; i++)
                sum += _lensOrbMeshes[i].GpuVramBytes;
            return sum;
        }
    }

    /// <summary>Returns the exact 3D ground coordinate of any Island 1 stage ID.</summary>
    public static Vector3 GetStationWorldPos(string stageId) =>
        StationAnchors.TryGetValue(stageId, out var pos) ? pos : StationAnchors["p1_rimas"];

    /// <summary>Analytic terrain height sampler used by Lalá's flight controller and stepping-stone trail.</summary>
    public static float SampleTerrainHeight(float x, float z)
    {
        // Farol eastern cliff promontory rises gently toward x = +5.35
        var cliffDist = MathF.Sqrt(((x - 5.35f) * (x - 5.35f)) + ((z - 0.20f) * (z - 0.20f)));
        var cliffBoost = MathF.Max(0f, 1f - (cliffDist / 2.8f)) * 0.40f;

        // Treasure islet offshore around (2.55, -3.15)
        var isletDist = MathF.Sqrt(((x - 2.55f) * (x - 2.55f)) + ((z + 3.15f) * (z + 3.15f)));
        if (isletDist < 1.65f)
            return 0.48f + (MathF.Max(0f, 1f - (isletDist / 1.65f)) * 0.18f);

        // Main gentle sandy dune contour
        var duneWave = (MathF.Sin(x * 0.45f) * 0.05f) + (MathF.Cos(z * 0.55f) * 0.04f);
        return Math.Clamp(0.56f + duneWave + cliffBoost, 0.36f, 1.02f);
    }

    /// <summary>Applies user mouse-drag pan delta (in virtual pixels) with gentle bounds clamping.</summary>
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

    /// <summary>Projects any 3D world position on the Praia terrain into 1280×720 virtual 2D screen coordinates.</summary>
    public Vector2 WorldToScreen(Vector3 worldPos) => VirtualScreen.WorldToVirtual(worldPos, _camera);

    /// <summary>Projects a stage station's anchor onto 1280×720 virtual 2D screen coordinates.</summary>
    public Vector2 GetStationScreenPos(string stageId, float yOffset = 0.08f) =>
        WorldToScreen(GetStationWorldPos(stageId) + new Vector3(0f, yOffset, 0f));

    /// <summary>Projects the beach welcome rock where Tico Tucano greets the child on Island 1.</summary>
    public Vector2 GetTicoWelcomeScreenPos() =>
        WorldToScreen(new Vector3(-6.35f, 0.68f, -0.65f));

    public void Draw(
        IslandStageMap map,
        IReadOnlySet<string> unlockedIds,
        int litVowelLenses,
        GraphicsFeatureSet features)
    {
        if (_disposed) return;
        EnsureBuilt();

        // Os delegados são criados uma vez e leem os argumentos deste quadro: sem fecho novo a cada Draw
        _frame = (map, unlockedIds, litVowelLenses, features);
        _drawScene ??= () => Draw3DScene(_frame.Map, _frame.Unlocked, _frame.Lenses, _frame.Features);
        _drawSky ??= DrawPraiaSkyBackdrop;

        var passGraph = RenderPassGraph.Active;
        if (passGraph is not null)
        {
            passGraph.ExecuteWorld3DPass(_camera, _drawScene, drawSkyBackdrop2D: _drawSky);
        }
        else
        {
            DrawPraiaSkyBackdrop();
            VirtualScreen.Draw3D(_camera, _drawScene);
        }
    }

    private (IslandStageMap Map, IReadOnlySet<string> Unlocked, int Lenses, GraphicsFeatureSet Features) _frame;
    private Action? _drawScene;
    private Action? _drawSky;

    private void DrawPraiaSkyBackdrop()
    {
        Raylib.DrawRectangleGradientV(0, 0, VirtualScreen.Width, 240, Theme.Hex(0x3CA0EC), Theme.Hex(0x88DCFC));
        Raylib.DrawRectangleGradientV(0, 240, VirtualScreen.Width, VirtualScreen.Height - 240, Theme.Hex(0x88DCFC), Theme.Hex(0xCEF4FF));
        Raylib.DrawRectangleGradientV(0, 140, VirtualScreen.Width, 120, Theme.Hex(0xFFF3C4).WithAlpha(0f), Theme.Hex(0xFFEBA8).WithAlpha(0.35f));

        var sunPos = new Vector2(1132f, 128f);
        Raylib.DrawCircleGradient(sunPos, 118f, Theme.Hex(0xFFE785).WithAlpha(0.48f), Theme.Hex(0xFFE785).WithAlpha(0f));
        Raylib.DrawCircleV(sunPos, 26f, Theme.Hex(0xFFF9D6));
    }

    private void Draw3DScene(
        IslandStageMap map,
        IReadOnlySet<string> unlockedIds,
        int litVowelLenses,
        GraphicsFeatureSet features)
    {
        var sh = Stylized3DShaderLibrary.Active;
        var hasSty = sh is { IsStylizedReady: true };
        var hasOcean = sh is { IsOceanReady: true };
        var pack = MeshPackLoader.Active;
        var useLowRim = features.EffectiveTier <= GraphicsQualityTier.Low;
        var useHullInk = !useLowRim;
        var tris = 0;
        var dcs = 0;

        // 1. Animated Gerstner Trochoidal Ocean filling full horizon
        if (_oceanMesh.IsValid)
        {
            if (hasOcean)
            {
                sh!.ConfigureOceanPass(
                    _time,
                    features.MaxOceanOctaves,
                    _camera.Position,
                    SunDir,
                    OceanLagoonAnchors,
                    features.WaterReflections,
                    SkyHorizonColor,
                    DeepSeaColor,
                    ShallowSeaColor);
            }

            Raylib.DrawMesh(_oceanMesh.Mesh, hasOcean ? sh!.OceanMaterial : default, Matrix4x4.Identity);
            tris += _oceanMesh.TriangleCount;
            dcs++;
        }

        void ConfigureToon(float wind = 0.08f, float desat = 0f, float emissive = 0f, float metallic = 0f)
        {
            if (!hasSty) return;
            sh!.ConfigureStylizedPass(
                _praiaSh,
                _time,
                _camera.Position,
                SunDir,
                SunColor,
                FogColor,
                FogRange,
                groundY: 0.0f,
                windStrength: wind,
                metallic: metallic,
                emissiveBoost: emissive,
                desaturate: desat,
                shadowTint: new Vector3(0.24f, 0.52f, 0.70f),
                rimInkStrength: useLowRim ? 0.36f : 0f,
                inkColor: PindoramaPalette.InkCoastalIndigo.ToNormalized());
        }

        void DrawAsset(string id, Vector3 pos, float rotY = 0f, float scale = 1f, float wind = 0.08f, float desat = 0f, float emissive = 0f, float outlineW = 0.56f)
        {
            if (pack is null || !pack.TryGetMesh(id, out var m)) return;
            ConfigureToon(wind, desat, emissive);
            var mat = MakeTransform(pos, rotY, scale);
            if (hasSty)
                dcs += sh!.DrawMeshToonInk(m.Mesh, mat, enableInvertedHullOutline: useHullInk && outlineW > 0.05f, outlineWidth: outlineW);
            else
            {
                Raylib.DrawMesh(m.Mesh, default, mat);
                dcs++;
            }

            tris += m.TriangleCount;
        }

        // 2. Sculpted Praia das Vogais Peninsula + Farol Promontory + Northern Treasure Islet
        if (_terrainMesh.IsValid)
        {
            ConfigureToon(wind: 0f);
            if (hasSty)
                dcs += sh!.DrawMeshToonInk(_terrainMesh.Mesh, Matrix4x4.Identity, enableInvertedHullOutline: false);
            else
            {
                Raylib.DrawMesh(_terrainMesh.Mesh, default, Matrix4x4.Identity);
                dcs++;
            }

            tris += _terrainMesh.TriangleCount;
        }

        // 3. Curved stepping-stone trails drawn directly ON the 3D sand terrain!
        // Por índice: percorrer a interface criaria um enumerador a cada quadro
        for (var e = 0; e < map.Edges.Count; e++)
        {
            var edge = map.Edges[e];
            var p0 = GetStationWorldPos(edge.FromId);
            var p1 = GetStationWorldPos(edge.ToId);
            var open = unlockedIds.Contains(edge.FromId) && unlockedIds.Contains(edge.ToId);
            var padMesh = open ? _trailPadOpenMesh : _trailPadLockedMesh;
            if (!padMesh.IsValid) continue;

            var mid = ((p0 + p1) * 0.5f) + new Vector3(0f, 0f, (p1.X - p0.X) * 0.10f);
            const int steps = 5;
            ConfigureToon(wind: 0f, desat: open ? 0f : 0.45f);
            for (var s = 1; s < steps; s++)
            {
                var t = s / (float)steps;
                var omt = 1f - t;
                var pt = (omt * omt * p0) + (2f * omt * t * mid) + (t * t * p1);
                pt.Y = SampleTerrainHeight(pt.X, pt.Z) + 0.03f;
                Raylib.DrawMesh(padMesh.Mesh, hasSty ? sh!.StylizedMaterial : default, MakeTransform(pt, t * 1.4f, open ? 1f : 0.78f));
                tris += padMesh.TriangleCount;
                dcs++;
            }

            // Diegetic closed buoy barrier on locked paths (comprehension without reading!)
            if (!open && _buoyLockMesh.IsValid)
            {
                var lockPt = (p0 * 0.45f) + (p1 * 0.55f);
                lockPt.Y = SampleTerrainHeight(lockPt.X, lockPt.Z) + 0.08f + (MathF.Sin((_time * 3f) + lockPt.X) * 0.03f);
                ConfigureToon(wind: 0f, desat: 0.25f);
                if (hasSty)
                    dcs += sh!.DrawMeshToonInk(_buoyLockMesh.Mesh, MakeTransform(lockPt, 0f, 1f), enableInvertedHullOutline: useHullInk, outlineWidth: 0.45f);
                else
                {
                    Raylib.DrawMesh(_buoyLockMesh.Mesh, default, MakeTransform(lockPt, 0f, 1f));
                    dcs++;
                }

                tris += _buoyLockMesh.TriangleCount;
            }
        }

        // 4. Conditioned CC0/MIT Landmarks anchoring every station + 3 v4.0 lore locations!
        var farolUnlocked = unlockedIds.Contains("p_boss_farol");
        var bonusUnlocked = unlockedIds.Contains("p_bonus_estrelas");
        var ponteUnlocked = unlockedIds.Contains("p4_vogais_ae");

        // Orla das Jangadas (West Cove) — Anchored Brazilian Jangada Sailboat gently bobbing cleanly inside viewport!
        if (_jangadaMesh.IsValid)
        {
            var bob = MathF.Sin(_time * 2.2f) * 0.06f;
            var jPos = new Vector3(-6.15f, 0.08f + bob, 3.25f);
            ConfigureToon(wind: 0.08f);
            if (hasSty)
                dcs += sh!.DrawMeshToonInk(_jangadaMesh.Mesh, MakeTransform(jPos, 0.28f + (MathF.Sin(_time * 1.4f) * 0.05f), 1.15f), enableInvertedHullOutline: useHullInk, outlineWidth: 0.45f);
            else
            {
                Raylib.DrawMesh(_jangadaMesh.Mesh, default, MakeTransform(jPos, 0.28f, 1.15f));
                dcs++;
            }

            tris += _jangadaMesh.TriangleCount;
        }

        // Station 2: Barraquinha do Coco (CC0 KayKit market stall)
        DrawAsset("praia_barraquinha", new Vector3(-3.35f, 0.58f, -1.25f), rotY: 0.35f, scale: 0.90f, wind: 0f, outlineW: 0.52f);

        // Station 4: Ponte da Restinga (CC0 KayKit bridge — softly desaturated until unlocked!)
        DrawAsset("praia_ponte", new Vector3(0.95f, 0.46f, -1.15f), rotY: 1.48f, scale: 0.90f, wind: 0f, desat: ponteUnlocked ? 0f : 0.52f, outlineW: 0.50f);

        // Station B: Ilhota do Tesouro (MIT Kenney round island + spinning golden coin star!)
        DrawAsset("plat_ilha_redonda", new Vector3(2.55f, 0.16f, -3.15f), rotY: 0.2f, scale: 0.85f, wind: 0f, desat: bonusUnlocked ? 0f : 0.48f, outlineW: 0.45f);
        DrawAsset("plat_moeda_estrela", new Vector3(2.55f, 1.42f + (MathF.Sin(_time * 3.4f) * 0.12f), -3.10f), rotY: _time * 1.9f, scale: 0.72f, wind: 0f, desat: bonusUnlocked ? 0f : 0.55f, emissive: bonusUnlocked ? 0.24f : 0f, outlineW: 0.25f);

        // Station 7 (Capstone): Farol do A-E-I-O-U (CC0 KayKit tower crowning the eastern promontory — framed below HUD!)
        var farolBase = new Vector3(5.65f, 0.82f, -0.85f);
        DrawAsset("praia_farol_torre", farolBase, rotY: -0.25f, scale: 0.96f, wind: 0f, desat: farolUnlocked ? 0f : 0.46f, outlineW: 0.56f);

        // 5 Glowing Colored Vowel Lenses (A-E-I-O-U) orbiting/crowning the Farol lantern!
        var clampedLit = Math.Clamp(litVowelLenses, 0, 5);
        for (var li = 0; li < _lensOrbMeshes.Length; li++)
        {
            var orbMesh = _lensOrbMeshes[li];
            if (!orbMesh.IsValid) continue;
            var angle = (_time * (clampedLit > 0 ? 0.9f : 0.18f)) + (li * MathF.Tau / 5f);
            var orbPos = farolBase + new Vector3(MathF.Cos(angle) * 0.95f, 2.38f + (MathF.Sin((_time * 2.5f) + li) * 0.08f), MathF.Sin(angle) * 0.95f);
            var isLit = li < clampedLit;
            ConfigureToon(wind: 0f, desat: isLit ? 0f : 0.72f, emissive: isLit ? 0.48f : 0f, metallic: isLit ? 0.35f : 0f);
            Raylib.DrawMesh(orbMesh.Mesh, hasSty ? sh!.StylizedMaterial : default, MakeTransform(orbPos, angle, isLit ? 1.18f : 0.75f));
            tris += orbMesh.TriangleCount;
            dcs++;
        }

        // Coastal tropical trees, boulders, grasses, flags & floating stylized clouds (ambient life!)
        DrawAsset("tropical_arvore", new Vector3(-5.15f, 0.50f, -1.65f), rotY: 0.6f, scale: 0.92f, wind: 0.14f, outlineW: 0.45f);
        DrawAsset("tropical_arvore", new Vector3(-1.35f, 0.54f, -1.75f), rotY: -0.5f, scale: 0.88f, wind: 0.14f, outlineW: 0.45f);
        DrawAsset("tropical_arvore", new Vector3(4.25f, 0.58f, 2.15f), rotY: 1.1f, scale: 0.88f, wind: 0.14f, outlineW: 0.45f);
        DrawAsset("praia_rocha_a", new Vector3(-6.35f, 0.46f, -0.65f), rotY: 0.4f, scale: 0.85f, wind: 0f, outlineW: 0.48f); // Tico's perch rock!
        DrawAsset("praia_rocha_b", new Vector3(0.45f, 0.54f, 2.95f), rotY: 1.3f, scale: 0.76f, wind: 0f, outlineW: 0.48f);
        DrawAsset("praia_rocha_a", new Vector3(4.65f, 0.64f, -2.35f), rotY: -0.8f, scale: 0.88f, wind: 0f, outlineW: 0.48f);
        DrawAsset("plat_grama", new Vector3(-4.15f, 0.56f, 1.15f), rotY: 0.2f, scale: 0.65f, wind: 0.16f, outlineW: 0.25f);
        DrawAsset("plat_grama", new Vector3(1.85f, 0.56f, 1.35f), rotY: 1.4f, scale: 0.65f, wind: 0.16f, outlineW: 0.25f);
        DrawAsset("plat_bandeira", new Vector3(-6.10f, 0.52f, 1.25f), rotY: 0.2f, scale: 0.65f, wind: 0.16f, outlineW: 0.30f); // v4.0 Orla marker
        DrawAsset("mundo_nuvem", new Vector3(-4.8f + (MathF.Sin(_time * 0.16f) * 0.6f), 4.65f, -4.6f), rotY: 0.1f, scale: 0.95f, wind: 0.08f, outlineW: 0.35f);
        DrawAsset("mundo_nuvem", new Vector3(3.6f + (MathF.Cos(_time * 0.14f) * 0.6f), 4.85f, -5.0f), rotY: -0.2f, scale: 0.85f, wind: 0.08f, outlineW: 0.35f);

        GraphicsQualityRuntime.Last3DTriangles = tris;
        GraphicsQualityRuntime.Last3DDrawCalls = dcs;
        GraphicsQualityRuntime.Last3DMeshVramBytes = ResidentVramBytes;
    }

    private void EnsureBuilt()
    {
        if (_built || _disposed) return;
        _built = true;

        // 1. Sculpted multi-lobe Brazilian coastal peninsula (rich golden gouache sand calibrated for 3-band toon sun!)
        var tb = new SculptedMeshBuilder(4096, 6144);
        var cliff = Theme.Hex(0xB87042);
        var sand = Theme.Hex(0xD9A95B);
        var sandLight = Theme.Hex(0xE8C078);
        var meadow = Theme.Hex(0x6AB85C);

        tb.AddContouredIslandMound(new Vector3(-3.8f, 0f, 0.8f), 4.1f, 3.2f, -0.45f, 0.58f, 28, cliff, sand, sandLight, 1.7f);
        tb.AddContouredIslandMound(new Vector3(0.4f, 0f, 0.6f), 4.2f, 3.1f, -0.45f, 0.60f, 28, cliff, sand, sandLight, 3.4f);
        tb.AddContouredIslandMound(new Vector3(4.3f, 0f, 0.2f), 3.6f, 2.9f, -0.45f, 0.68f, 28, cliff, sand, Theme.Lerp(sandLight, meadow, 0.28f), 5.2f);
        // Elevated Farol eastern promontory
        tb.AddContouredIslandMound(new Vector3(5.55f, 0.34f, -0.55f), 2.15f, 1.85f, -0.25f, 0.54f, 22, cliff, sand, meadow.Lighten(0.10f), 7.1f);
        // Offshore northern treasure islet sandbar
        tb.AddContouredIslandMound(new Vector3(2.55f, 0f, -3.15f), 1.65f, 1.35f, -0.42f, 0.50f, 20, cliff, sand, Theme.Hex(0xDFB664), 9.3f);
        _terrainMesh = tb.BuildMesh();

        // 2. Wide Gerstner Trochoidal Ocean plane (zero visible seams)
        var ob = new SculptedMeshBuilder(2600, 4800);
        ob.AddOceanGrid(new Vector3(0f, 0f, -2.5f), width: 78f, depth: 66f, segsX: 36, segsZ: 32);
        _oceanMesh = ob.BuildMesh();

        // 3. Sculpted 3D stepping pads (warm terracotta-gold vs muted stone so trails pop cleanly on golden sand!)
        var po = new SculptedMeshBuilder(128, 192);
        po.AddContouredIslandMound(Vector3.Zero, 0.28f, 0.24f, -0.02f, 0.09f, 12, Theme.Hex(0x9E4B20), Theme.Hex(0xD97836), Theme.Hex(0xF5B552), 0.5f);
        _trailPadOpenMesh = po.BuildMesh();

        var pl = new SculptedMeshBuilder(128, 192);
        pl.AddContouredIslandMound(Vector3.Zero, 0.20f, 0.18f, -0.02f, 0.06f, 10, Theme.Hex(0x6D7685), Theme.Hex(0x9BA3B0), Theme.Hex(0xB9C0CC), 1.2f);
        _trailPadLockedMesh = pl.BuildMesh();

        // 4. Diegetic floating buoy lock marker
        var bl = new SculptedMeshBuilder(160, 256);
        bl.AddContouredIslandMound(Vector3.Zero, 0.22f, 0.22f, 0f, 0.34f, 12, Theme.Red.Darken(0.2f), Theme.Red, Theme.Panel, 2.0f);
        _buoyLockMesh = bl.BuildMesh();

        // 5. Five color-coded glowing vowel lens orbs (A-Red, E-Orange, I-Yellow, O-Turquoise, U-Violet) for Farol do A-E-I-O-U
        for (var i = 0; i < _lensOrbMeshes.Length; i++)
        {
            var c = VowelLensColors[i];
            var lo = new SculptedMeshBuilder(128, 192);
            lo.AddContouredIslandMound(Vector3.Zero, 0.18f, 0.18f, -0.14f, 0.18f, 12, c.Darken(0.18f), c, c.Lighten(0.45f), 0.8f + (i * 0.5f));
            _lensOrbMeshes[i] = lo.BuildMesh();
        }

        // 6. Iconic Brazilian Jangada sailboat anchored in Orla das Jangadas
        var jb = new SculptedMeshBuilder(256, 384);
        jb.AddContouredIslandMound(Vector3.Zero, 0.72f, 0.34f, -0.04f, 0.16f, 14, Theme.Wood.Darken(0.25f), Theme.Wood, Theme.Hex(0xD99A5B), 0.3f);
        jb.AddFlatTriangle(new Vector3(-0.04f, 0.14f, 0f), new Vector3(-0.04f, 1.38f, 0f), new Vector3(0.74f, 0.24f, 0.08f), Theme.Panel, Theme.Yellow, Theme.Green, 0.1f, 0.85f, 0.75f, 0.2f);
        jb.AddFlatTriangle(new Vector3(-0.04f, 1.38f, 0f), new Vector3(-0.04f, 0.14f, 0f), new Vector3(0.74f, 0.24f, 0.08f), Theme.Yellow, Theme.Panel, Theme.Green, 0.85f, 0.1f, 0.75f, 0.2f);
        _jangadaMesh = jb.BuildMesh();
    }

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
        _oceanMesh.Dispose();
        _trailPadOpenMesh.Dispose();
        _trailPadLockedMesh.Dispose();
        _buoyLockMesh.Dispose();
        for (var i = 0; i < _lensOrbMeshes.Length; i++)
            _lensOrbMeshes[i].Dispose();
        _jangadaMesh.Dispose();
    }
}
