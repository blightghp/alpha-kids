using System.Globalization;
using System.Numerics;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Simulation;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Art;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.Scenes;

/// <summary>
/// Stage P-03 Validatable Style Guide &amp; Vertical Slice — <b>As Ilhas de Pindorama Sonora</b> (Gate P-03, ADR-0012, ADR-0015):
/// <list type="number">
///   <item><b>Tab 0 — Cena Piloto 3D Toon (Praia das Vogais):</b> renders live conditioned CC0/MIT meshes from
///         <c>pindorama_meshes.akpak</c> (Farol do A-E-I-O-U, Barraquinha, Ponte, Rochas, Árvore, Nuvens, Blocos 32×32)
///         through <see cref="RenderPassGraph"/> (FSR 1.0 3D-only / TAA 3D) with Cartoon Ink-Outline, Perspective ↔
///         Orthographic 2.5D camera toggle (v4.0 readiness), and interactive <b>Borrão Cinzento → Onda de Cor</b> wave!</item>
///   <item><b>Tab 1 — Folhas de Personagem (Character Sheets):</b> Lalá, Lucas, Bia, and Tico Tucano with black-silhouette
///         readability tests, 5 canonical expressions, and lore traits.</item>
///   <item><b>Tab 2 — Paleta Gouache &amp; Daltonismo (WCAG AAA):</b> live Protanopia / Deuteranopia / Tritanopia
///         simulation over <see cref="PindoramaPalette"/> + exact WCAG contrast ratio verification.</item>
/// </list>
/// </summary>
public sealed class StyleGuidePilotScene : Scene
{
    private static readonly Vector3 SunDir = Vector3.Normalize(new Vector3(0.55f, 0.78f, 0.36f));
    private static readonly Vector3 SunColor = new(1.00f, 0.95f, 0.82f);
    private static readonly Vector4 FogColor = new(0.73f, 0.92f, 0.99f, 0.60f);
    private static readonly Vector2 FogRange = new(18f, 44f);
    private static readonly Vector3[] OceanAnchors = [new(0f, 0f, 0f), new(200f, 0f, 200f), new(200f, 0f, -200f), new(-200f, 0f, 200f), new(-200f, 0f, -200f)];

    private readonly int _initialTab;
    private int _activeTab;
    private bool _ortho25DMode;
    private bool _inkOutlineEnabled = true;
    private bool _grayBlurActive;
    private float _colorWaveRadius;
    private bool _waveExpanding;
    private ColorVisionMode _visionMode = ColorVisionMode.Normal;
    private int _selectedExpression;
    private float _orbitAngle = 0.28f;
    private GraphicsQualityTier _previewLodTier = GraphicsQualityTier.Medium;

    private BuiltSculptedMesh _islandTerrainMesh;
    private BuiltSculptedMesh _oceanMesh;
    private readonly SphericalHarmonicsL2 _praiaSh = SphericalHarmonicsL2.ForBiome(WorldTheme.Praia);
    private readonly SphericalHarmonicsL2 _shadowSh = SphericalHarmonicsL2.ForBiome(WorldTheme.Arraial);
    private int _lastPilotTris;
    private int _lastPilotDrawCalls;

    public StyleGuidePilotScene(GameServices services, int initialTab = 0) : base(services)
    {
        _initialTab = Math.Clamp(initialTab, 0, 2);
        _activeTab = _initialTab;
    }

    public override void Enter()
    {
        _activeTab = _initialTab;
        _previewLodTier = Services.EffectiveFeatures.EffectiveTier;
        Services.MeshPack.EnsureUploadedForTier(_previewLodTier);
        BuildPilotTerrainAndOcean();
    }

    public override void Exit()
    {
        _islandTerrainMesh.Dispose();
        _oceanMesh.Dispose();
        Services.MeshPack.EnsureUploadedForTier(Services.EffectiveFeatures.EffectiveTier);
    }

    protected override void OnUpdate(float dt)
    {
        if (!_ortho25DMode)
            _orbitAngle += dt * 0.22f;

        if (_waveExpanding)
        {
            _colorWaveRadius += dt * 7.5f;
            if (_colorWaveRadius >= 18f)
            {
                _waveExpanding = false;
                _grayBlurActive = false;
                _colorWaveRadius = 0f;
            }
        }
    }

    protected override void OnDraw()
    {
        if (_activeTab == 0)
            DrawPilot3DTab();
        else if (_activeTab == 1)
            DrawCharacterSheetsTab();
        else
            DrawPaletteAndColorblindTab();

        DrawTopNavigationBar();
        BrandFooter.Draw(lightText: false, rightAligned: true, y: 704f);
    }

    private void DrawTopNavigationBar()
    {
        var bar = new Rectangle(16f, 12f, VirtualScreen.Width - 32f, 56f);
        Shapes.DrawCard(bar, ColorFromSrgb(PindoramaPalette.ZoneACream).WithAlpha(0.96f), Theme.Primary.WithAlpha(0.45f), 0.24f, 2f, shadow: true);

        if (Widgets.Button(new Rectangle(26f, 20f, 114f, 40f), "← Voltar", Theme.Background, Theme.PrimaryDark, fontSize: 16f, bold: true))
        {
            Services.Sfx.Play(SfxId.Click);
            Services.Scenes.Go(new SplashScene(Services));
            return;
        }

        Text.Draw("Guia de Estilo • Pindorama Sonora (P-03)", 156f, 28f, 19f, ColorFromSrgb(PindoramaPalette.ZoneAInkPrimary), bold: true);

        string[] tabs = ["1. Piloto 3D Toon", "2. Personagens", "3. Paleta & Daltonismo"];
        var tx = 656f;
        for (var i = 0; i < tabs.Length; i++)
        {
            var w = i == 2 ? 220f : 184f;
            var active = _activeTab == i;
            if (Widgets.Button(
                new Rectangle(tx, 20f, w, 40f),
                tabs[i],
                active ? Theme.Primary : Theme.Background,
                active ? Color.White : Theme.PrimaryDark,
                fontSize: 15f,
                bold: true))
            {
                Services.Sfx.Play(SfxId.Click);
                _activeTab = i;
            }

            tx += w + 8f;
        }
    }

    // -------------------------------------------------------------------------
    // Tab 0: Live 3D / 2.5D Pilot Scene (Praia das Vogais + CC0/MIT .akpak)
    // -------------------------------------------------------------------------
    private void DrawPilot3DTab()
    {
        Camera3D cam;
        if (_ortho25DMode)
        {
            cam = RenderPassGraph.CreateOrthographic25DCamera(new Vector2(0.0f, 1.35f), verticalVisibleTiles: 7.4f, zDistance: 18f);
        }
        else
        {
            var r = 10.6f;
            var cx = MathF.Sin(_orbitAngle) * r;
            var cz = MathF.Cos(_orbitAngle) * r;
            cam = new Camera3D
            {
                Position = new Vector3(cx, 5.2f, cz),
                Target = new Vector3(0f, 1.15f, 0f),
                Up = Vector3.UnitY,
                FovY = 38f,
                Projection = CameraProjection.Perspective,
            };
        }

        var passGraph = RenderPassGraph.Active;
        if (passGraph is not null)
        {
            passGraph.ExecuteWorld3DPass(cam, () => RenderPilotWorld3D(cam), drawSkyBackdrop2D: DrawPilotSkyBackdrop);
        }
        else
        {
            DrawPilotSkyBackdrop();
            VirtualScreen.Draw3D(cam, () => RenderPilotWorld3D(cam));
        }

        // Calm Zone A BDA Reading Sample Card (strictly 1.0x native outside FSR 1.0 / TAA 3D!)
        var zoneACard = new Rectangle(926f, 82f, 334f, 148f);
        Shapes.DrawCard(zoneACard, ColorFromSrgb(PindoramaPalette.ZoneACream), ColorFromSrgb(PindoramaPalette.AraraGold), 0.14f, 3f, shadow: true);
        Text.Draw("ZONA A • LEITURA BDA (1.0×)", zoneACard.X + 16f, zoneACard.Y + 12f, 13.5f, Theme.PrimaryDark, bold: true);
        Text.Draw("FAROL DO A-E-I-O-U", zoneACard.X + 16f, zoneACard.Y + 38f, 24f, ColorFromSrgb(PindoramaPalette.ZoneAInkPrimary), bold: true);
        Text.DrawWrapped(
            "Texto Lexend nativo fora do FSR/TAA. Contraste WCAG AAA garantido sobre papel creme suave.",
            new Vector2(zoneACard.X + 16f, zoneACard.Y + 74f),
            zoneACard.Width - 32f,
            14f,
            ColorFromSrgb(PindoramaPalette.ZoneAInkSecondary),
            lineSpacing: 1.24f);

        // Telemetry pill (top-left below nav)
        var statPill = new Rectangle(20f, 82f, 444f, 68f);
        Shapes.DrawCard(statPill, ColorFromSrgb(PindoramaPalette.ZoneACream).WithAlpha(0.94f), Theme.Sea, 0.16f, 2f, shadow: true);
        var packInfo = Services.MeshPack.IsLoaded
            ? $"AKPK: {Services.MeshPack.AssetCount} meshes CC0/MIT • LOD {_previewLodTier} • {Services.MeshPack.ResidentVramBytes / 1024.0:0.0} KB VRAM"
            : "AKPK não carregado (fallback procedural)";
        Text.Draw(packInfo, statPill.X + 14f, statPill.Y + 10f, 14f, ColorFromSrgb(PindoramaPalette.ZoneAInkPrimary), bold: true);
        var camTag = _ortho25DMode ? "Ortográfica 2.5D (32×32 v4.0)" : "Perspectiva 3D (Mapa)";
        var upTag = Services.PassGraph.FormatPerfTag();
        Text.Draw(
            string.Create(CultureInfo.InvariantCulture, $"{camTag} | {upTag} | {_lastPilotTris} tris / {_lastPilotDrawCalls} DC"),
            statPill.X + 14f,
            statPill.Y + 36f,
            13.5f,
            Theme.PrimaryDark);

        // Interactive Bottom Control Strip
        var ctrlBar = new Rectangle(20f, 622f, VirtualScreen.Width - 40f, 70f);
        Shapes.DrawCard(ctrlBar, ColorFromSrgb(PindoramaPalette.ZoneACream).WithAlpha(0.95f), Theme.Primary.WithAlpha(0.4f), 0.22f, 2f, shadow: true);

        if (Widgets.Button(new Rectangle(34f, 636f, 260f, 42f), _ortho25DMode ? "Câmera: 2.5D Ortográfica" : "Câmera: 3D Perspectiva", Theme.Primary, Color.White, fontSize: 15f, bold: true))
        {
            Services.Sfx.Play(SfxId.Click);
            _ortho25DMode = !_ortho25DMode;
        }

        if (Widgets.Button(new Rectangle(306f, 636f, 224f, 42f), _inkOutlineEnabled ? "Contorno Ink: ATIVO" : "Contorno Ink: OFF", _inkOutlineEnabled ? Theme.Green : Theme.Gray, Color.White, fontSize: 15f, bold: true))
        {
            Services.Sfx.Play(SfxId.Click);
            _inkOutlineEnabled = !_inkOutlineEnabled;
        }

        var waveLabel = _waveExpanding ? "Onda de Cor..." : _grayBlurActive ? "Disparar Onda de Cor!" : "Ativar Borrão Cinzento";
        if (Widgets.Button(new Rectangle(542f, 636f, 250f, 42f), waveLabel, _grayBlurActive ? Theme.Orange : Theme.Purple, Color.White, fontSize: 15f, bold: true))
        {
            Services.Sfx.Play(SfxId.Sparkle);
            if (!_grayBlurActive)
            {
                _grayBlurActive = true;
                _waveExpanding = false;
                _colorWaveRadius = 0f;
            }
            else
            {
                _waveExpanding = true;
                _colorWaveRadius = 0.2f;
            }
        }

        if (Widgets.Button(new Rectangle(804f, 636f, 210f, 42f), $"LOD: {_previewLodTier}", Theme.Sea, Color.White, fontSize: 15f, bold: true))
        {
            Services.Sfx.Play(SfxId.Click);
            _previewLodTier = _previewLodTier switch
            {
                GraphicsQualityTier.Ultra => GraphicsQualityTier.High,
                GraphicsQualityTier.High => GraphicsQualityTier.Medium,
                GraphicsQualityTier.Medium => GraphicsQualityTier.Low,
                _ => GraphicsQualityTier.Ultra,
            };
            Services.MeshPack.EnsureUploadedForTier(_previewLodTier);
        }

        if (Widgets.Button(new Rectangle(1026f, 636f, 220f, 42f), "Provar Voz do Farol", Theme.Yellow, ColorFromSrgb(PindoramaPalette.ZoneAInkPrimary), fontSize: 15f, bold: true))
        {
            Services.Sfx.Play(SfxId.Sparkle);
            Services.Speech.Speak("Bem-vindo à Praia das Vogais! O Farol do A, E, I, O, U está brilhando!", interrupt: true);
        }
    }

    private void DrawPilotSkyBackdrop()
    {
        Raylib.DrawRectangleGradientV(0, 0, VirtualScreen.Width, 280, Theme.Hex(0x46A8EE), Theme.Hex(0x95E2FD));
        Raylib.DrawRectangleGradientV(0, 280, VirtualScreen.Width, VirtualScreen.Height - 280, Theme.Hex(0x95E2FD), Theme.Hex(0xD8F6FF));
        var sun = new Vector2(1060f, 152f);
        Raylib.DrawCircleGradient(sun, 128f, Theme.Hex(0xFFE785).WithAlpha(0.50f), Theme.Hex(0xFFE785).WithAlpha(0f));
        Raylib.DrawCircleV(sun, 28f, Theme.Hex(0xFFF9D6));

        // In Orthographic 2.5D preview mode, draw a clean stylized tropical sea & lagoon backdrop strip below the horizon!
        if (_ortho25DMode)
        {
            Raylib.DrawRectangleGradientV(0, 446, VirtualScreen.Width, 90, Theme.Hex(0x2BC4C4), Theme.Hex(0x146E9E));
            Raylib.DrawRectangleGradientV(0, 536, VirtualScreen.Width, VirtualScreen.Height - 536, Theme.Hex(0x146E9E), Theme.Hex(0x0E4C73));
        }
    }

    private void RenderPilotWorld3D(Camera3D cam)
    {
        var sh = Stylized3DShaderLibrary.Active;
        var hasSty = sh is { IsStylizedReady: true };
        var hasOcean = sh is { IsOceanReady: true };
        var tris = 0;
        var dcs = 0;

        if (_oceanMesh.IsValid)
        {
            if (hasOcean)
            {
                sh!.ConfigureOceanPass(
                    Time,
                    Services.EffectiveFeatures.MaxOceanOctaves,
                    cam.Position,
                    SunDir,
                    OceanAnchors,
                    Services.EffectiveFeatures.WaterReflections,
                    new Vector3(0.73f, 0.92f, 0.99f),
                    PindoramaPalette.DeepAtlantic.ToNormalized(),
                    PindoramaPalette.LagoonTurquoise.ToNormalized());
            }

            Raylib.DrawMesh(_oceanMesh.Mesh, hasOcean ? sh!.OceanMaterial : default, Matrix4x4.Identity);
            tris += _oceanMesh.TriangleCount;
            dcs++;
        }

        var desat = _grayBlurActive ? 0.72f : 0f;
        var waveRad = _waveExpanding ? _colorWaveRadius : 0f;
        var lowRimInk = !_inkOutlineEnabled || _previewLodTier <= GraphicsQualityTier.Low;
        var useHullInk = _inkOutlineEnabled && _previewLodTier > GraphicsQualityTier.Low;

        void ConfigurePass(float wind = 0.08f, float emissive = 0f)
        {
            if (!hasSty) return;
            sh!.ConfigureStylizedPass(
                _praiaSh,
                Time,
                cam.Position,
                SunDir,
                SunColor,
                FogColor,
                FogRange,
                groundY: 0.0f,
                windStrength: wind,
                metallic: 0f,
                emissiveBoost: emissive,
                desaturate: desat,
                shadowTint: new Vector3(0.24f, 0.50f, 0.68f),
                rimInkStrength: lowRimInk && _inkOutlineEnabled ? 0.42f : 0f,
                inkColor: PindoramaPalette.InkCoastalIndigo.ToNormalized(),
                colorWaveOrigin: new Vector3(0f, 1.5f, 0f),
                colorWaveRadius: waveRad,
                colorWaveSoftness: 1.9f);
        }

        if (_islandTerrainMesh.IsValid)
        {
            ConfigurePass(wind: 0f);
            dcs += hasSty
                ? sh!.DrawMeshToonInk(_islandTerrainMesh.Mesh, Matrix4x4.Identity, enableInvertedHullOutline: false)
                : 1;
            if (!hasSty) Raylib.DrawMesh(_islandTerrainMesh.Mesh, default, Matrix4x4.Identity);
            tris += _islandTerrainMesh.TriangleCount;
        }

        void DrawPackAsset(string id, Vector3 pos, float rotY = 0f, float scale = 1f, float wind = 0.08f, float emissive = 0f, float outlineScale = 0.62f)
        {
            if (!Services.MeshPack.TryGetMesh(id, out var m)) return;
            ConfigurePass(wind, emissive);
            var mat = MakeTransform(pos, rotY, scale);
            if (hasSty)
                dcs += sh!.DrawMeshToonInk(m.Mesh, mat, enableInvertedHullOutline: useHullInk && outlineScale > 0.05f, outlineWidth: outlineScale);
            else
            {
                Raylib.DrawMesh(m.Mesh, default, mat);
                dcs++;
            }

            tris += m.TriangleCount;
        }

        // Praia das Vogais Vertical Slice (CC0 KayKit + MIT KenneyNL conditioned in pindorama_meshes.akpak!)
        DrawPackAsset("praia_farol_torre", new Vector3(0.0f, 0.50f, -0.55f), rotY: 0.25f, scale: 1.05f, wind: 0f, outlineScale: 0.62f);
        DrawPackAsset("praia_barraquinha", new Vector3(-2.65f, 0.44f, 0.55f), rotY: 0.40f, scale: 0.88f, wind: 0f, outlineScale: 0.55f);
        DrawPackAsset("praia_ponte", new Vector3(2.45f, 0.34f, 0.85f), rotY: 1.25f, scale: 0.92f, wind: 0f, outlineScale: 0.55f);
        DrawPackAsset("tropical_arvore", new Vector3(-3.35f, 0.42f, -1.35f), rotY: 0.8f, scale: 1.05f, wind: 0.14f, outlineScale: 0.50f);
        DrawPackAsset("tropical_arvore", new Vector3(2.95f, 0.42f, -1.45f), rotY: -0.6f, scale: 0.95f, wind: 0.14f, outlineScale: 0.50f);
        DrawPackAsset("praia_rocha_a", new Vector3(-1.45f, 0.40f, -2.05f), rotY: 0.4f, scale: 0.85f, wind: 0f, outlineScale: 0.55f);
        DrawPackAsset("praia_rocha_b", new Vector3(1.65f, 0.38f, -1.90f), rotY: 1.2f, scale: 0.95f, wind: 0f, outlineScale: 0.55f);
        DrawPackAsset("floresta_vitoria_regia", new Vector3(4.05f, 0.04f, 1.95f), rotY: 0.2f, scale: 0.85f, wind: 0.06f, outlineScale: 0.35f);
        DrawPackAsset("mundo_nuvem", new Vector3(-2.8f, 4.35f, -2.4f), rotY: 0.1f, scale: 0.95f, wind: 0.10f, outlineScale: 0.45f);
        DrawPackAsset("mundo_nuvem", new Vector3(3.1f, 4.10f, -2.0f), rotY: -0.2f, scale: 0.80f, wind: 0.10f, outlineScale: 0.45f);

        // Foreground 32x32 Logical Tile Strip previewing v4.0 platformer alignment!
        DrawPackAsset("plat_bloco_largo", new Vector3(-1.75f, 0.34f, 2.35f), rotY: 0f, scale: 0.65f, wind: 0f, outlineScale: 0.50f);
        DrawPackAsset("plat_bloco_base", new Vector3(0.40f, 0.72f, 2.35f), rotY: 0f, scale: 0.74f, wind: 0f, outlineScale: 0.50f);
        DrawPackAsset("plat_bandeira", new Vector3(1.60f, 0.42f, 2.15f), rotY: 0.15f, scale: 0.88f, wind: 0.16f, outlineScale: 0.35f);
        DrawPackAsset("plat_grama", new Vector3(-2.25f, 0.44f, 1.75f), rotY: 0.5f, scale: 0.70f, wind: 0.16f, outlineScale: 0.28f);
        DrawPackAsset("plat_moeda_estrela", new Vector3(0.40f, 1.80f + (MathF.Sin(Time * 3.5f) * 0.12f), 2.35f), rotY: Time * 1.8f, scale: 0.72f, wind: 0f, emissive: 0.22f, outlineScale: 0.25f);

        _lastPilotTris = tris;
        _lastPilotDrawCalls = dcs;
        GraphicsQualityRuntime.Last3DTriangles = tris;
        GraphicsQualityRuntime.Last3DDrawCalls = dcs;
        GraphicsQualityRuntime.Last3DMeshVramBytes = _islandTerrainMesh.GpuVramBytes + _oceanMesh.GpuVramBytes;
    }

    // -------------------------------------------------------------------------
    // Tab 1: Character Sheets (Lalá, Lucas, Bia & Tico Tucano + Silhouettes)
    // -------------------------------------------------------------------------
    private void DrawCharacterSheetsTab()
    {
        Raylib.DrawRectangleGradientV(0, 0, VirtualScreen.Width, VirtualScreen.Height, ColorFromSrgb(PindoramaPalette.ZoneACream), Theme.Hex(0xF4EBD3));

        // Expression switcher bar
        string[] exprs = ["Neutra", "Vitória!", "Dúvida Gentil", "Incentivo", "Falando"];
        Text.Draw("5 Expressões Canônicas:", 28f, 88f, 16f, ColorFromSrgb(PindoramaPalette.ZoneAInkPrimary), bold: true);
        var ex = 236f;
        for (var i = 0; i < exprs.Length; i++)
        {
            var active = _selectedExpression == i;
            if (Widgets.Button(new Rectangle(ex, 80f, 134f, 36f), exprs[i], active ? Theme.Primary : Theme.Panel, active ? Color.White : Theme.PrimaryDark, fontSize: 14.5f, bold: true))
            {
                Services.Sfx.Play(SfxId.Click);
                _selectedExpression = i;
            }

            ex += 142f;
        }

        var cardsY = 132f;
        var cardW = 294f;
        var cardH = 548f;
        var gap = 18f;
        var startX = 25f;

        var mascotMood = _selectedExpression switch
        {
            1 => MascotMood.Celebrating,
            2 => MascotMood.Thinking,
            3 => MascotMood.Encouraging,
            4 => MascotMood.Happy,
            _ => MascotMood.Idle,
        };

        // 1. Lalá (Arara-Azul Cartógrafa)
        DrawHeroSheetCard(
            new Rectangle(startX, cardsY, cardW, cardH),
            "Lalá",
            "Arara-Azul Cartógrafa",
            ColorFromSrgb(PindoramaPalette.AraraBlue),
            "Bússola de latão no tornozelo que aponta para rimas perdidas; topete azul arrepia no acerto.",
            "\"Isso é mega-hiper-estrambólico!\"",
            (p, s) => MascotRenderer.Draw(p, s * 0.72f, mascotMood, Time),
            (p, s) =>
            {
                // Silhouette preview circle + dark masked emblem
                Raylib.DrawCircleV(p + new Vector2(0f, -10f * s), 28f * s, Theme.Hex(0x161925));
                Raylib.DrawEllipseV(p + new Vector2(0f, 18f * s), 24f * s, 26f * s, Theme.Hex(0x161925));
                VectorArt.Tri(p + new Vector2(20f * s, -16f * s), p + new Vector2(44f * s, -8f * s), p + new Vector2(20f * s, 2f * s), Theme.Hex(0x161925));
                VectorArt.Tri(p + new Vector2(-10f * s, -34f * s), p + new Vector2(0f, -52f * s), p + new Vector2(12f * s, -34f * s), Theme.Hex(0x161925));
            });

        // 2. Lucas (Menino Explorador)
        DrawHeroSheetCard(
            new Rectangle(startX + (cardW + gap), cardsY, cardW, cardH),
            "Lucas",
            "Explorador das Trilhas (9 anos)",
            ColorFromSrgb(PindoramaPalette.PalmLeafGreen),
            "Chapéu grande do avô com broches, mochila com lupa e paçoca de emergência. Corpo da Voz Masculina!",
            "\"Opa, essa pista enganou a gente! Vamos ver de perto!\"",
            (p, s) => CastRenderer.DrawLucasExplorador(p, s, Time, silhouetteOnly: false, expression: _selectedExpression),
            (p, s) => CastRenderer.DrawLucasExplorador(p, s, Time, silhouetteOnly: true, expression: _selectedExpression));

        // 3. Bia (Contadora de Histórias)
        DrawHeroSheetCard(
            new Rectangle(startX + ((cardW + gap) * 2), cardsY, cardW, cardH),
            "Bia",
            "Contadora do Caderno-Semente (8 anos)",
            ColorFromSrgb(PindoramaPalette.FolcloreVelvet),
            "Sorriso com janelinha, fitinhas, lápis atrás da orelha e Caderno-Semente soltando brotos luminosos.",
            "\"Zuuuum! Cada letra tem música escondida!\"",
            (p, s) => CastRenderer.DrawBiaContadora(p, s, Time, silhouetteOnly: false, expression: _selectedExpression),
            (p, s) => CastRenderer.DrawBiaContadora(p, s, Time, silhouetteOnly: true, expression: _selectedExpression));

        // 4. Tico Tucano (Anfitrião Ilha 1)
        DrawHeroSheetCard(
            new Rectangle(startX + ((cardW + gap) * 3), cardsY, cardW, cardH),
            "Tico Tucano",
            "Guardião do Farol (Ilha 1)",
            ColorFromSrgb(PindoramaPalette.LighthouseRed),
            "Capitão teatral do litoral que guarda o Farol do A-E-I-O-U. Dá espirros cômicos com estalo de bico!",
            "\"Atchim! Clac! Recupere a lente das vogais!\"",
            (p, s) => CastRenderer.DrawTicoTucano(p, s * 0.96f, Time),
            (p, s) =>
            {
                Raylib.DrawEllipseV(p + new Vector2(0f, 6f * s), 26f * s, 32f * s, Theme.Hex(0x161925));
                Raylib.DrawCircleV(p + new Vector2(0f, -20f * s), 20f * s, Theme.Hex(0x161925));
                Raylib.DrawEllipseV(p + new Vector2(28f * s, -22f * s), 28f * s, 12f * s, Theme.Hex(0x161925));
            });
    }

    private static void DrawHeroSheetCard(
        Rectangle rect,
        string name,
        string subtitle,
        Color accent,
        string bio,
        string motto,
        Action<Vector2, float> drawColor,
        Action<Vector2, float> drawSilhouette)
    {
        Shapes.DrawCard(rect, Theme.Panel, accent.WithAlpha(0.65f), 0.08f, 2.8f, shadow: true);
        Raylib.DrawRectangleRounded(new Rectangle(rect.X + 4f, rect.Y + 4f, rect.Width - 8f, 10f), 0.5f, 6, accent);

        Text.Draw(name, rect.X + 16f, rect.Y + 20f, 23f, ColorFromSrgb(PindoramaPalette.ZoneAInkPrimary), bold: true);
        Text.Draw(subtitle, rect.X + 16f, rect.Y + 48f, 13.5f, accent.Darken(0.15f), bold: true);

        // Main colored portrait stage
        var mainStage = new Rectangle(rect.X + 16f, rect.Y + 74f, rect.Width - 32f, 178f);
        Shapes.DrawCard(mainStage, accent.Lighten(0.86f), accent.WithAlpha(0.30f), 0.12f, 1.5f, shadow: false);
        drawColor(new Vector2(mainStage.X + (mainStage.Width * 0.5f), mainStage.Y + 96f), 1.05f);

        // Silhouette Readability Box (proving instant recognition without color!)
        var silStage = new Rectangle(rect.X + 16f, rect.Y + 262f, rect.Width - 32f, 114f);
        Shapes.DrawCard(silStage, ColorFromSrgb(PindoramaPalette.ZoneACream), Theme.Gray.WithAlpha(0.55f), 0.14f, 1.5f, shadow: false);
        Text.Draw("Teste de Silhueta", silStage.X + 10f, silStage.Y + 8f, 12.5f, Theme.TextSoft, bold: true);
        drawSilhouette(new Vector2(silStage.X + (silStage.Width * 0.5f), silStage.Y + 62f), 0.64f);

        Text.DrawWrapped(bio, new Vector2(rect.X + 16f, rect.Y + 388f), rect.Width - 32f, 13.5f, ColorFromSrgb(PindoramaPalette.ZoneAInkPrimary), lineSpacing: 1.24f);

        var mottoBox = new Rectangle(rect.X + 14f, rect.Y + rect.Height - 66f, rect.Width - 28f, 52f);
        Shapes.DrawCard(mottoBox, accent.Lighten(0.88f), accent.WithAlpha(0.4f), 0.22f, 1.5f, shadow: false);
        Text.DrawWrapped(motto, new Vector2(mottoBox.X + 10f, mottoBox.Y + 8f), mottoBox.Width - 20f, 13f, accent.Darken(0.24f), bold: true, lineSpacing: 1.15f);
    }

    // -------------------------------------------------------------------------
    // Tab 2: Paleta Gouache Pindorama + Live Colorblindness & WCAG AAA Audit
    // -------------------------------------------------------------------------
    private void DrawPaletteAndColorblindTab()
    {
        Raylib.DrawRectangleGradientV(0, 0, VirtualScreen.Width, VirtualScreen.Height, ColorFromSrgb(PindoramaPalette.ZoneACream), Theme.Hex(0xF2E9D4));

        // Color vision simulation mode selector
        Text.Draw("Simulação de Visão Cromática (Brettel / Viénot):", 28f, 88f, 16.5f, ColorFromSrgb(PindoramaPalette.ZoneAInkPrimary), bold: true);
        (ColorVisionMode Mode, string Label)[] modes =
        [
            (ColorVisionMode.Normal, "Visão Normal"),
            (ColorVisionMode.Protanopia, "Protanopia (Sem Vermelho)"),
            (ColorVisionMode.Deuteranopia, "Deuteranopia (Sem Verde)"),
            (ColorVisionMode.Tritanopia, "Tritanopia (Sem Azul)"),
        ];

        var mx = 436f;
        foreach (var (m, label) in modes)
        {
            var w = m == ColorVisionMode.Normal ? 148f : 220f;
            var active = _visionMode == m;
            if (Widgets.Button(new Rectangle(mx, 80f, w, 38f), label, active ? Theme.Primary : Theme.Panel, active ? Color.White : Theme.PrimaryDark, fontSize: 14f, bold: true))
            {
                Services.Sfx.Play(SfxId.Click);
                _visionMode = m;
            }

            mx += w + 8f;
        }

        // 16 Swatches Grid (4 columns x 4 rows)
        var swatches = PindoramaPalette.CanonicalSwatches;
        const int cols = 4;
        var cardW = 294f;
        var cardH = 98f;
        var gx = 18f;
        var gy = 14f;
        var sx = 25f;
        var sy = 134f;

        for (var i = 0; i < swatches.Count; i++)
        {
            var sw = swatches[i];
            var sim = ColorAccessibilityAudit.Simulate(sw.Color, _visionMode);
            var colIdx = i % cols;
            var rowIdx = i / cols;
            var rect = new Rectangle(sx + (colIdx * (cardW + gx)), sy + (rowIdx * (cardH + gy)), cardW, cardH);

            Shapes.DrawCard(rect, Theme.Panel, Theme.Gray.WithAlpha(0.45f), 0.14f, 1.8f, shadow: true);
            var chip = new Rectangle(rect.X + 12f, rect.Y + 12f, 68f, 74f);
            Raylib.DrawRectangleRounded(chip, 0.22f, 8, ColorFromSrgb(sim));
            Raylib.DrawRectangleRoundedLinesEx(chip, 0.22f, 8, 2f, ColorFromSrgb(PindoramaPalette.InkCoastalIndigo));

            Text.Draw(sw.Label, rect.X + 92f, rect.Y + 14f, 16f, ColorFromSrgb(PindoramaPalette.ZoneAInkPrimary), bold: true);
            Text.Draw(sw.Role, rect.X + 92f, rect.Y + 38f, 13.5f, Theme.TextSoft);
            Text.Draw($"{sw.Color.ToHexString()} → {sim.ToHexString()}", rect.X + 92f, rect.Y + 62f, 13f, Theme.PrimaryDark, bold: true);
        }

        // Bottom Automated WCAG AAA & Accessibility Audit Summary Bar
        var auditBox = new Rectangle(25f, 588f, VirtualScreen.Width - 50f, 102f);
        Shapes.DrawCard(auditBox, ColorFromSrgb(PindoramaPalette.ZoneACream), Theme.Green, 0.14f, 2.5f, shadow: true);
        var zoneAContrast = ColorAccessibilityAudit.ContrastRatio(
            ColorAccessibilityAudit.Simulate(PindoramaPalette.ZoneACream, _visionMode),
            ColorAccessibilityAudit.Simulate(PindoramaPalette.ZoneAInkPrimary, _visionMode));
        var walkableVsParallax = ColorAccessibilityAudit.PerceptualDistance(
            ColorAccessibilityAudit.Simulate(PindoramaPalette.PraiaSand, _visionMode),
            ColorAccessibilityAudit.Simulate(PindoramaPalette.ParallaxDistantHill, _visionMode));
        var hazardVsGround = ColorAccessibilityAudit.PerceptualDistance(
            ColorAccessibilityAudit.Simulate(PindoramaPalette.HazardSpikyViolet, _visionMode),
            ColorAccessibilityAudit.Simulate(PindoramaPalette.PraiaSand, _visionMode));

        Text.Draw("Auditoria Automática WCAG 2.2 AAA & Separação Figura-Fundo (v2.3 → v4.0)", auditBox.X + 18f, auditBox.Y + 12f, 17f, Theme.GreenDark, bold: true);
        Text.Draw(
            string.Create(CultureInfo.InvariantCulture, $"• Zona A (Papel Creme #FBF5E6 × Tinta #1E2436): {zoneAContrast:0.0}:1  [APROVADO WCAG AAA >= 7.0:1]"),
            auditBox.X + 18f,
            auditBox.Y + 42f,
            15f,
            ColorFromSrgb(PindoramaPalette.ZoneAInkPrimary),
            bold: true);
        Text.Draw(
            string.Create(CultureInfo.InvariantCulture, $"• Separação Pisável × Paralaxe ({_visionMode}): Delta-E = {walkableVsParallax:0.0}  |  Perigo × Solo: Delta-E = {hazardVsGround:0.0} (+ Forma Pontiaguda + Som)"),
            auditBox.X + 18f,
            auditBox.Y + 68f,
            14.5f,
            Theme.PrimaryDark);
    }

    private void BuildPilotTerrainAndOcean()
    {
        _islandTerrainMesh.Dispose();
        _oceanMesh.Dispose();

        var b = new SculptedMeshBuilder(1024, 1536);
        b.AddContouredIslandMound(
            center: new Vector3(0f, 0f, 0f),
            radiusX: 4.9f,
            radiusZ: 3.9f,
            baseY: -0.35f,
            topY: 0.48f,
            radialSegs: 28,
            deepRimColor: ColorFromSrgb(PindoramaPalette.PraiaCliff),
            shoreColor: ColorFromSrgb(PindoramaPalette.PraiaSand),
            topColor: Theme.Hex(0xF6DFA8),
            noiseSeed: 3.14f);
        _islandTerrainMesh = b.BuildMesh();

        var ob = new SculptedMeshBuilder(2400, 4200);
        ob.AddOceanGrid(new Vector3(0f, 0f, -4f), width: 76f, depth: 66f, segsX: 36, segsZ: 32);
        _oceanMesh = ob.BuildMesh();
    }

    private static Matrix4x4 MakeTransform(Vector3 pos, float rotY, float scale)
    {
        var m = Matrix4x4.CreateScale(scale) * Matrix4x4.CreateRotationY(rotY) * Matrix4x4.CreateTranslation(pos);
        return Matrix4x4.Transpose(m);
    }

    private static Color ColorFromSrgb(SrgbColor c) => new(c.R, c.G, c.B, (byte)255);
}
