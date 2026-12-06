using System.Diagnostics;
using System.Numerics;
using AlphaKids.Application.Abstractions;
using AlphaKids.Domain.Legal;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Simulation;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Animation;
using AlphaKids.Game.Art;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.UI;
using AlphaKids.Infrastructure.Updates;
using Raylib_cs;

namespace AlphaKids.Game.Scenes;

/// <summary>
/// Flagship Illustrated Brazilian Panorama Title Menu (ADR-0011 / Stage 3.5):
/// <list type="bullet">
///   <item>Honors the user's preferred Brazilian biome (<see cref="GameServices.ActivePreferredTheme"/>) with a sleek
///         live biome-switcher pill so families and teachers can experience all 5 6-layer dioramas directly on the cover.</item>
///   <item>Combines <see cref="WorldBackgrounds"/> (Retained Backdrop Cache), sculpted foreground wooden mirante deck with
///         planks, railings, tropical foliage &amp; cast shadows, live XPBD physical garlands, <see cref="AmbientFaunaLayer"/>
///         steering cleanly around UI controls, and <see cref="RadianceCascades2D"/> lighting the enchanted book &amp; landmarks.</item>
///   <item>Anchors Lalá (interactive cheer + 2-Bone IK wing sparkle), Tico Tucano, Caju Sapinho, gliding reflected sailboat,
///         and leaping Pipoca the boto naturally into the scene with contact shadows.</item>
/// </list>
/// </summary>
public sealed class SplashScene(GameServices services) : Scene(services)
{
    private static readonly WorldTheme[] ThemeOrder =
    [
        WorldTheme.Praia,
        WorldTheme.Floresta,
        WorldTheme.Arraial,
        WorldTheme.Rio,
        WorldTheme.Folclore,
    ];

    private static readonly (float X, float Y, string Letter, Color Color, float Phase)[] FloatingTiles =
    [
        (132f, 204f, "A", Theme.Hex(0xFFBE0B), 0.0f),
        (1148f, 204f, "E", Theme.Hex(0x2EC96B), 1.2f),
        (182f, 320f, "I", Theme.Hex(0xFF7A29), 2.4f),
        (1028f, 308f, "O", Theme.Hex(0xFF5A98), 3.6f),
    ];

    private readonly XpbdSolver2D _xpbd = new(maxParticles: 64, maxConstraints: 64);
    private readonly AmbientFaunaLayer _fauna = new();

    private int _leftGarlandStart = -1;
    private int _rightGarlandStart = -1;
    private WorldTheme _configuredTheme;

    private float _logoAppear;
    private float _castAppear;
    private float _menuAppear;
    private float _lalaCheerTimer;
    private bool _showAboutModal;
    private string? _copiedPixNotice;
    private bool _navigated;

    public override void Enter()
    {
        _logoAppear = 0f;
        _castAppear = 0f;
        _menuAppear = 0f;
        _lalaCheerTimer = 0f;
        _showAboutModal = false;
        _copiedPixNotice = null;
        _navigated = false;

        _configuredTheme = Services.ActivePreferredTheme;
        Services.Sfx.SetMusicTheme(_configuredTheme);
        ConfigureLivingDiorama(_configuredTheme);

        Timeline.Tween(0.75f, t => _logoAppear = t, Easing.OutBack, delaySeconds: 0.04f);
        Timeline.Tween(0.70f, t => _castAppear = t, Easing.OutBack, delaySeconds: 0.16f);
        Timeline.Tween(0.60f, t => _menuAppear = t, Easing.OutBack, delaySeconds: 0.28f);

        Timeline.After(0.26f, () =>
        {
            Services.Sfx.Play(SfxId.Sparkle);
            Particles.BurstSparkles(new Vector2(440f, 178f), Theme.Yellow, 14, 150f);
            Particles.BurstSparkles(new Vector2(840f, 178f), Theme.Yellow, 14, 150f);
        });

        Services.Speech.Speak("Olá! Bem-vindo ao Alpha Kids! Aprender a ler brincando!", interrupt: true);
    }

    public override void Exit()
    {
        Services.Speech.Stop();
    }

    private void ConfigureLivingDiorama(WorldTheme theme)
    {
        // Build two delicate XPBD physical decorative garlands framing the upper corners cleanly below the top bar
        _xpbd.Clear();
        _leftGarlandStart = _xpbd.BuildPinnedChain(new Vector2(16f, 108f), new Vector2(344f, 78f), segments: 7, sagFactor: 1.035f, compliance: 0.00022f);
        _rightGarlandStart = _xpbd.BuildPinnedChain(new Vector2(936f, 78f), new Vector2(1264f, 108f), segments: 7, sagFactor: 1.035f, compliance: 0.00022f);
        for (var i = 0; i < 14; i++)
            _xpbd.Step(1f / 60f, new Vector2(0f, 310f), new Vector2(24f, 0f), damping: 2.0f);

        // Configure Flow Field fauna avoiding the Hero Logo, Subtitle Ribbon, and Menu Buttons!
        Span<Rectangle> exclusions =
        [
            new(340f, 108f, 600f, 265f), // Hero Logo + Subtitle
            new(310f, 385f, 660f, 200f), // Play + Secondary buttons
        ];
        _fauna.ConfigureForTheme(theme, exclusions, seed: 42 + ((int)theme * 19));
    }

    protected override void OnUpdate(float dt)
    {
        if (_lalaCheerTimer > 0f)
            _lalaCheerTimer = MathF.Max(0f, _lalaCheerTimer - dt);

        var activeTheme = Services.ActivePreferredTheme;
        if (activeTheme != _configuredTheme)
        {
            _configuredTheme = activeTheme;
            ConfigureLivingDiorama(activeTheme);
        }

        // Step XPBD decorative garlands scaled by active tier
        var feat = Services.EffectiveFeatures;
        if (feat.XpbdPhysicsEnabled && feat.XpbdSubSteps > 0)
        {
            var breezeX = 36f + (MathF.Sin(Time * 1.7f) * 26f);
            var breezeY = MathF.Sin(Time * 2.4f) * 8f;
            _xpbd.ApplyRadialPush(Input.Mouse, 68f, new Vector2(MathF.Sin(Time * 5f) * 26f, -14f));
            _xpbd.Step(dt, new Vector2(0f, 310f), new Vector2(breezeX, breezeY), damping: 1.7f, subSteps: feat.XpbdSubSteps);
        }

        _fauna.Update(dt, Time);

        if (_showAboutModal)
        {
            if (Input.KeyPressed(KeyboardKey.Escape))
            {
                _showAboutModal = false;
                Services.Sfx.Play(SfxId.Click);
            }

            return;
        }

        if (!_navigated && (Input.KeyPressed(KeyboardKey.Enter) || Input.KeyPressed(KeyboardKey.Space)))
            StartGame();
    }

    protected override void OnDraw()
    {
        var theme = Services.ActivePreferredTheme;
        var feat = Services.EffectiveFeatures;

        // 1. Rich 6-layer Retained Diorama Backdrop matching user's preferred Brazilian biome
        WorldBackgrounds.Draw(theme, Time);

        // 2. Biome-coherent living midground life (gliding reflected sailboat & leaping Pipoca on water worlds!)
        if (theme is WorldTheme.Praia or WorldTheme.Rio)
        {
            var boatX = ((Time * 20f) + 210f) % 1480f - 100f;
            var boatY = theme == WorldTheme.Rio ? 496f : 464f;
            CastRenderer.DrawSailboat(new Vector2(boatX, boatY), 0.90f, Time);
            CastRenderer.DrawLeapingBoto(new Vector2(886f, boatY + 26f), 0.94f, Time);
        }

        // 3. Delicate swaying XPBD physical corner garlands (pennants / tropical leaves / lanterns)
        if (feat.BackdropLayers >= 4)
            DrawXpbdCornerGarlands(theme, feat.CastShadows);

        // 4. Floating storybook ABC wooden letter blocks flanking the upper edges
        for (var i = 0; i < FloatingTiles.Length; i++)
        {
            var t = FloatingTiles[i];
            CastRenderer.DrawFloatingLetterTile(new Vector2(t.X, t.Y), t.Letter, t.Color, 42f, Time, t.Phase);
        }

        // 5. Sculpted Foreground Mirante / Brazilian Timber Deck anchoring our cast with cast shadows!
        DrawForegroundMiranteDeck(theme, feat);

        // 6. Dyslexia-safe Flow Field living fauna (butterflies, fireflies, embers, dragonflies)
        _fauna.Draw(Time);

        // 7. Economical 2D Global Illumination (Radiance Cascades 2D: enchanted book, lighthouse/lanterns, fireflies)
        RenderSplashRadiance2D(theme, feat);

        // 8. Top Bar controls: Live Biome Switcher (left) + Voice / Music / Tier / Speaker (right)
        if (!_showAboutModal)
            DrawTopControls(theme, feat);

        // 9. Playful Hero Logo ALPHA KIDS + Subtitle Ribbon
        if (_logoAppear > 0.01f)
            BrandLogoRenderer.DrawHeroLogo(new Vector2(640f, 198f), 0.98f, Time, _logoAppear);

        if (_logoAppear > 0.35f)
        {
            var subAlpha = Math.Clamp((_logoAppear - 0.35f) / 0.65f, 0f, 1f);
            var ribbon = new Rectangle(304f, 316f, 672f, 42f);
            Shapes.DrawCard(ribbon, Theme.Panel.WithAlpha(0.94f * subAlpha), Theme.Sea.WithAlpha(0.82f * subAlpha), 0.5f, 2.5f, shadow: feat.CastShadows);
            Text.DrawDisplayCentered("As Ilhas de Pindorama Sonora • Aprender a ler brincando", new Vector2(640f, 337f), 19f, Theme.PrimaryDark.WithAlpha(subAlpha), extraBold: false);
        }

        // 10. Living Brazilian Cast grounded on the Mirante Deck (interactive Lalá + Tico + Caju!)
        if (_castAppear > 0.01f)
            DrawGroundedCast(feat);

        // 11. Central 3D tactile Menu Controls
        if (_menuAppear > 0.15f)
            DrawMenuButtons();

        // 12. Discreet Léxikognos footer signature (high-contrast tint matching deck/night)
        BrandFooter.Draw(lightText: true, rightAligned: false, y: 704f);

        // 13. Optional Sobre & Apoio (Pix CNPJ Lexikognos) modal
        if (_showAboutModal)
            DrawAboutAndSupportModal();
    }

    private void DrawForegroundMiranteDeck(WorldTheme theme, GraphicsFeatureSet feat)
    {
        var (plankTop, plankBase, plankDark, railCol, trimCol) = theme switch
        {
            WorldTheme.Folclore => (Theme.Hex(0x4F3D5E), Theme.Hex(0x3D2E4B), Theme.Hex(0x281E34), Theme.Hex(0x5E4A70), Theme.Hex(0x8D74A6)),
            WorldTheme.Floresta => (Theme.Hex(0x9E693F), Theme.Hex(0x7D4F2D), Theme.Hex(0x5A361C), Theme.Hex(0x6E4426), Theme.Hex(0xB88252)),
            WorldTheme.Arraial => (Theme.Hex(0xB36D3E), Theme.Hex(0x91522C), Theme.Hex(0x68381B), Theme.Hex(0x7D4322), Theme.Hex(0xD48C56)),
            WorldTheme.Rio => (Theme.Hex(0xA66E45), Theme.Hex(0x855331), Theme.Hex(0x5C371E), Theme.Hex(0x734627), Theme.Hex(0xC78D5E)),
            _ => (Theme.Hex(0xC98E55), Theme.Hex(0xA86F3D), Theme.Hex(0x7A4C26), Theme.Hex(0x8F5B30), Theme.Hex(0xE0AB72)),
        };

        // Soft cast shadow dropped by the elevated wooden mirante onto the shore/meadow below
        if (feat.CastShadows)
        {
            Raylib.DrawRectangleGradientV(0, 610, VirtualScreen.Width, 26, new Color(24, 18, 14, 72), new Color(24, 18, 14, 0));
        }

        // Low rustic coastal wooden balustrade posts on left & right wings (clear of central buttons!)
        if (feat.BackdropLayers >= 4)
        {
            DrawBalustradeWing(26f, 306f, 574f, 636f, railCol, plankDark, feat.CastShadows);
            DrawBalustradeWing(974f, 1254f, 574f, 636f, railCol, plankDark, feat.CastShadows);
        }

        // Main sculpted foreground boardwalk platform (y: 626..720) with sunlit bevel edge
        Raylib.DrawRectangle(0, 626, VirtualScreen.Width, 94, plankBase);
        Raylib.DrawRectangle(0, 626, VirtualScreen.Width, 9, trimCol);
        Raylib.DrawRectangle(0, 635, VirtualScreen.Width, 3, plankDark.WithAlpha(0.45f));

        // Perspective boardwalk planks + subtle grain seams + tiny brass nail heads
        const float screenW = VirtualScreen.Width;
        const float screenH = VirtualScreen.Height;
        var plankCount = 12;
        for (var i = 0; i <= plankCount; i++)
        {
            var topX = i * (screenW / plankCount);
            var botX = 640f + ((topX - 640f) * 1.18f);
            Raylib.DrawLineEx(new Vector2(topX, 628f), new Vector2(botX, screenH), 2.2f, plankDark.WithAlpha(0.55f));
            if (feat.BackdropLayers >= 5 && i < plankCount)
            {
                var midTopX = topX + ((screenW / plankCount) * 0.5f);
                Raylib.DrawRectangle((int)topX + 4, 638, (int)(screenW / plankCount) - 8, 22, plankTop.WithAlpha(0.32f));
                Raylib.DrawCircleV(new Vector2(midTopX - 18f, 644f), 2.0f, plankDark.WithAlpha(0.5f));
                Raylib.DrawCircleV(new Vector2(midTopX + 18f, 644f), 2.0f, plankDark.WithAlpha(0.5f));
            }
        }

        // Horizontal plank shadow band toward bottom edge so "Desenvolvido por Léxikognos" reads crisply!
        Raylib.DrawRectangleGradientV(0, 678, VirtualScreen.Width, 42, plankDark.WithAlpha(0.18f), plankDark.WithAlpha(0.74f));

        // Charming wooden storybook treasure crate on the far-left deck beside Lalá + tropical flower pot on right
        if (feat.BackdropLayers >= 5)
        {
            DrawMiniStoryChest(new Vector2(102f, 616f), feat.CastShadows);
            DrawDeckTropicalPlanter(new Vector2(1204f, 616f), theme, feat.CastShadows);
        }
    }

    private static void DrawBalustradeWing(float x0, float x1, float topY, float botY, Color postCol, Color darkCol, bool castShadows)
    {
        // Draped rope between wooden deck posts
        var postSpan = (x1 - x0) / 3f;
        for (var i = 0; i < 3; i++)
        {
            var a = new Vector2(x0 + (i * postSpan), topY + 14f);
            var b = new Vector2(x0 + ((i + 1) * postSpan), topY + 14f);
            var mid = ((a + b) * 0.5f) + new Vector2(0f, 16f);
            VectorArt.BezierCurve(a, mid, b, 4.5f, Theme.Hex(0xE0C08B), 8);
        }

        for (var i = 0; i <= 3; i++)
        {
            var px = x0 + (i * postSpan);
            if (castShadows)
                Raylib.DrawEllipseV(new Vector2(px + 6f, botY + 2f), 14f, 4.5f, new Color(24, 16, 12, 68));

            Raylib.DrawRectangleRounded(new Rectangle(px - 7f, topY, 14f, botY - topY), 0.25f, 4, postCol);
            Raylib.DrawRectangleRounded(new Rectangle(px - 9f, topY - 4f, 18f, 8f), 0.4f, 4, postCol.Lighten(0.16f));
            Raylib.DrawRectangle((int)(px - 7f), (int)topY + 4, 4, (int)(botY - topY - 4), darkCol.WithAlpha(0.35f));
        }
    }

    private static void DrawMiniStoryChest(Vector2 center, bool castShadows)
    {
        if (castShadows)
            Raylib.DrawEllipseV(center + new Vector2(4f, 24f), 44f, 9f, new Color(28, 16, 10, 82));

        var box = new Rectangle(center.X - 34f, center.Y - 12f, 68f, 34f);
        Raylib.DrawRectangleRounded(box, 0.22f, 6, Theme.Hex(0x8C4A22));
        Raylib.DrawRectangleRounded(new Rectangle(box.X - 2f, box.Y - 14f, box.Width + 4f, 18f), 0.45f, 6, Theme.Hex(0xA65B2B));
        Raylib.DrawRectangleRoundedLinesEx(box, 0.22f, 6, 2.2f, Theme.Hex(0x522810));
        // Golden straps & brass lock
        Raylib.DrawRectangle((int)box.X + 10, (int)box.Y - 14, 7, 48, Theme.Yellow.Darken(0.1f));
        Raylib.DrawRectangle((int)(box.X + box.Width - 17), (int)box.Y - 14, 7, 48, Theme.Yellow.Darken(0.1f));
        Raylib.DrawRectangleRounded(new Rectangle(center.X - 6f, center.Y - 4f, 12f, 14f), 0.35f, 4, Theme.Yellow);
    }

    private static void DrawDeckTropicalPlanter(Vector2 center, WorldTheme theme, bool castShadows)
    {
        if (castShadows)
            Raylib.DrawEllipseV(center + new Vector2(2f, 22f), 32f, 8f, new Color(28, 16, 10, 82));

        // Terracotta pot
        VectorArt.Quad(
            center + new Vector2(-22f, -4f),
            center + new Vector2(22f, -4f),
            center + new Vector2(16f, 22f),
            center + new Vector2(-16f, 22f),
            Theme.Hex(0xC9623B));
        Raylib.DrawRectangleRounded(new Rectangle(center.X - 25f, center.Y - 10f, 50f, 8f), 0.4f, 4, Theme.Hex(0xDF754B));

        // Lush tropical leaves & vibrant flower
        var flowerCol = theme == WorldTheme.Folclore ? Theme.Hex(0xE8FF72) : Theme.Pink;
        for (var i = -2; i <= 2; i++)
            VectorArt.Petal(center + new Vector2(0f, -10f), 32f, 10f, -90f + (i * 26f), i % 2 == 0 ? Theme.Green : Theme.Hex(0x288C4B), 5);
        Raylib.DrawCircleV(center + new Vector2(-8f, -26f), 6.5f, flowerCol);
        Raylib.DrawCircleV(center + new Vector2(9f, -22f), 5.5f, Theme.Yellow);
    }

    private void DrawXpbdCornerGarlands(WorldTheme theme, bool castShadows)
    {
        DrawGarlandChain(_leftGarlandStart, 8, theme, castShadows, colorOffset: 0);
        DrawGarlandChain(_rightGarlandStart, 8, theme, castShadows, colorOffset: 3);
    }

    private void DrawGarlandChain(int startIdx, int count, WorldTheme theme, bool castShadows, int colorOffset)
    {
        if (startIdx < 0 || startIdx + count > _xpbd.ParticleCount)
            return;

        ReadOnlySpan<Color> palette =
        [
            Theme.Red, Theme.Yellow, Theme.Primary, Theme.Green, Theme.Pink, Theme.Orange,
        ];

        for (var i = 0; i < count - 1; i++)
        {
            var a = _xpbd.GetPosition(startIdx + i);
            var b = _xpbd.GetPosition(startIdx + i + 1);
            Raylib.DrawLineEx(a, b, 2.2f, Theme.Hex(0x633E22).WithAlpha(0.78f));

            var mid = (a + b) * 0.5f;
            if (theme == WorldTheme.Folclore)
            {
                // Glowing tiny fairy lanterns along the garland
                var pulse = 0.7f + (0.3f * MathF.Sin((Time * 3.5f) + i));
                Raylib.DrawCircleV(mid + new Vector2(0f, 10f), 11f * pulse, Theme.Yellow.WithAlpha(0.22f * pulse));
                Raylib.DrawCircleV(mid + new Vector2(0f, 10f), 5f, Theme.Hex(0xFFF3A1));
            }
            else if (theme is WorldTheme.Floresta or WorldTheme.Rio)
            {
                // Hanging tropical leaves & tiny blossoms
                var leafCol = i % 2 == 0 ? Theme.Hex(0x2EA659) : Theme.Hex(0x47C26E);
                VectorArt.Petal(mid, 20f, 9f, 92f + (MathF.Sin((Time * 3f) + i) * 10f), leafCol, 5);
                if (i % 2 == 1)
                    Raylib.DrawCircleV(mid + new Vector2(0f, 14f), 4.2f, Theme.Pink.Lighten(0.1f));
            }
            else
            {
                var col = palette[(i + colorOffset) % palette.Length];
                var tip = mid + new Vector2(MathF.Sin((Time * 4.5f) + i) * 3f, 22f);
                if (castShadows)
                    VectorArt.Tri(a + new Vector2(3f, 3f), b + new Vector2(3f, 3f), tip + new Vector2(3f, 3f), new Color(30, 22, 36, 36));
                VectorArt.Tri(a + new Vector2(2f, 1f), b + new Vector2(-2f, 1f), tip, col);
            }
        }
    }

    private void RenderSplashRadiance2D(WorldTheme theme, GraphicsFeatureSet feat)
    {
        var rc = Services.Radiance2D;
        rc.BeginFrame();

        // Warm golden aura around the enchanted open storybook atop the ALPHA KIDS hero logo
        var bookPulse = 0.80f + (0.20f * MathF.Sin(Time * 2.6f));
        var bookRad = theme == WorldTheme.Folclore ? 165f : 210f;
        var bookInt = theme == WorldTheme.Folclore ? 0.36f : 0.52f;
        rc.AddEmitter(new Vector2(640f, 148f), bookRad, Theme.Hex(0xFFE787), intensity: bookInt * bookPulse, softness: 3.1f);

        // Biome-specific landmark light emitters
        switch (theme)
        {
            case WorldTheme.Praia:
                rc.AddEmitter(new Vector2(1112f, 370f), 175f, Theme.Hex(0xFFF0A6), intensity: 0.65f, softness: 2.4f);
                break;
            case WorldTheme.Arraial:
                rc.AddEmitter(new Vector2(236f, 156f), 150f, Theme.Orange, intensity: 0.55f, softness: 2.6f);
                rc.AddEmitter(new Vector2(1038f, 144f), 150f, Theme.Pink, intensity: 0.55f, softness: 2.6f);
                break;
            case WorldTheme.Rio:
                rc.AddEmitter(new Vector2(1070f, 386f), 250f, Theme.Hex(0xFFC978), intensity: 0.62f, softness: 2.4f);
                break;
            case WorldTheme.Folclore:
                rc.AddEmitter(new Vector2(91f, 536f), 190f, Theme.Hex(0xFFE07A), intensity: 0.85f, softness: 2.3f);
                rc.AddEmitter(new Vector2(1108f, 114f), 210f, Theme.Hex(0xD8E6FF), intensity: 0.50f, softness: 2.8f);
                break;
            case WorldTheme.Floresta:
                rc.AddEmitter(new Vector2(640f, 80f), 260f, Theme.Hex(0xFFF4B8), intensity: 0.45f, softness: 3.0f);
                break;
        }

        // Contribute glowing fireflies / embers on Folclore & Arraial
        _fauna.ContributeRadiance(rc, Time, maxLights: 4);

        // Celebration burst halo when clicking Lalá!
        if (_lalaCheerTimer > 0f)
            rc.AddEmitter(new Vector2(246f, 520f), 190f, Theme.Yellow, intensity: 0.85f * MathF.Min(1f, _lalaCheerTimer), softness: 2.2f);

        var darkBoost = theme == WorldTheme.Folclore ? 0.14f : 0f;
        var alpha = theme is WorldTheme.Folclore or WorldTheme.Arraial ? 0.48f : 0.32f;
        rc.RenderAndComposite(feat.RadianceCascadesEnabled, darkBoost, alpha);
    }

    private void DrawTopControls(WorldTheme theme, GraphicsFeatureSet feat)
    {
        // Top-Left: Live Biome Scenario Switcher coherent with user preference (ADR-0011)
        var biomeName = GetThemeShortLabel(theme);
        var biomeAccent = CardDeckRenderer.GetBiomeAccent(theme);
        if (Widgets.Button(new Rectangle(20f, 20f, 206f, 46f), $"Cenário: {biomeName}", biomeAccent, Color.White, fontSize: 15.5f))
        {
            Services.Sfx.Play(SfxId.Click);
            var idx = Array.IndexOf(ThemeOrder, theme);
            var next = ThemeOrder[(idx + 1) % ThemeOrder.Length];
            Services.SetPreferredTheme(next);
            _configuredTheme = next;
            ConfigureLivingDiorama(next);
        }

        // Compact live Graphics Tier indicator badge next to Biome Switcher
        var tierShort = HardwareTierAdvisor.GetTierShortName(feat.EffectiveTier);
        var tierBadge = new Rectangle(236f, 24f, 156f, 38f);
        Shapes.DrawCard(tierBadge, Theme.Panel.WithAlpha(0.92f), Theme.Primary.WithAlpha(0.55f), 0.45f, 1.8f, shadow: false);
        Text.DrawInRect($"Gráficos: {tierShort}", tierBadge, 13.5f, Theme.PrimaryDark, bold: true);

        // Non-intrusive Update Available banner (strictly shown ONLY when online check confirms a newer stable version!)
        var update = Services.UpdateChecker.LatestResult;
        if (!string.IsNullOrWhiteSpace(Services.PersistenceWarning))
        {
            var warnRect = new Rectangle(300f, 74f, 680f, 36f);
            Shapes.DrawCard(warnRect, Theme.Hex(0xFFF3E0).WithAlpha(0.96f), Theme.Orange, 0.45f, 2f, shadow: true);
            Text.DrawInRect(Services.PersistenceWarning, warnRect, 14f, Theme.Orange.Darken(0.28f), bold: true);
        }

        if (update.Status == UpdateCheckStatus.UpdateAvailable && !string.IsNullOrWhiteSpace(update.LatestVersion))
        {
            var updRect = new Rectangle(402f, 21f, 388f, 44f);
            var pulse = 0.88f + (0.12f * MathF.Sin(Time * 3.8f));
            Shapes.DrawCard(updRect, Theme.Hex(0xE8FAF0).WithAlpha(0.98f), Theme.Green.WithAlpha(pulse), 0.45f, 2.5f, shadow: true);
            Text.Draw($"Nova versão v{update.LatestVersion}!", updRect.X + 14f, updRect.Y + 13f, 15f, Theme.Hex(0x14532D), bold: true);

            var dlRect = new Rectangle(updRect.X + updRect.Width - 150f, updRect.Y + 6f, 140f, 32f);
            if (Widgets.Button(dlRect, "Baixar instalador", Theme.Green, Color.White, fontSize: 13f))
            {
                Services.Sfx.Play(SfxId.Sparkle);
                TryOpenVerifiedReleaseUrl(update.DownloadPageUrl);
            }
        }

        // Top-Right (Stage P-02): Child-safe quick audio controls (Master Volume, Music ON/OFF, Narration ON/OFF)
        // cleanly separated from Adult Settings Gear (protected by ParentalGateOverlay — graphics, voices, letter case).
        var volPct = (int)Math.Round(Services.MasterVolume * 100f);
        if (Widgets.Button(new Rectangle(800f, 20f, 128f, 46f), $"Som: {volPct}%", Theme.Primary, Color.White, fontSize: 15.5f, enabled: !_showAboutModal))
        {
            Services.CycleMasterVolume();
            Services.Sfx.Play(SfxId.Click);
        }

        var musicLabel = Services.Sfx.MusicEnabled ? "Música: ON" : "Música: OFF";
        if (Widgets.Button(new Rectangle(938f, 20f, 132f, 46f), musicLabel, Services.Sfx.MusicEnabled ? Theme.Sea : Theme.Gray, Color.White, fontSize: 15.5f, enabled: !_showAboutModal))
        {
            Services.Sfx.Play(SfxId.Click);
            Services.ToggleMusic();
        }

        if (Widgets.SpeakerButton(new Vector2(1102f, 43f), 23f, Services.Speech.IsSpeaking, Time, muted: !Services.Speech.Enabled))
        {
            Services.Sfx.Play(SfxId.Click);
            var nowOn = Services.ToggleNarration();
            if (nowOn)
                Services.Speech.Speak("Olá! Bem-vindo ao Alpha Kids! Toque no botão verde Jogar para começar!", interrupt: true);
        }

        // Adult Settings Gear button on SplashScreen (protected by Parental Gate — works even before choosing a profile!)
        if (Widgets.GearPillButton(new Rectangle(1136f, 20f, 124f, 46f), "Ajustes", Theme.Purple, Color.White, fontSize: 15.5f, enabled: !_showAboutModal))
        {
            Services.Sfx.Play(SfxId.Click);
            Services.Scenes.Push(new ParentalGateOverlay(Services, () =>
                Services.Scenes.Go(new SettingsScene(Services, initialTab: 0, returnTo: SettingsReturnTarget.Splash))));
        }
    }

    private void DrawGroundedCast(GraphicsFeatureSet feat)
    {
        var cs = Math.Clamp(_castAppear, 0.1f, 1.05f);
        var lalaPos = new Vector2(242f, Easing.Lerp(648f, 540f, Math.Min(1f, cs)));
        var lalaMood = _lalaCheerTimer > 0f
            ? MascotMood.Celebrating
            : Services.Speech.IsSpeaking
                ? MascotMood.Talking
                : MascotMood.Happy;

        // Ground contact shadow beneath Lalá on the wooden deck
        if (feat.CastShadows)
            Raylib.DrawEllipseV(new Vector2(lalaPos.X, 636f), 54f * Math.Min(1f, cs), 11f, new Color(26, 16, 10, 76));

        // When cheering, Lalá lifts her 2-Bone IK wing pointing joyfully toward the Play button!
        Vector2? ikTarget = _lalaCheerTimer > 0f ? new Vector2(465f, 446f) : null;
        MascotRenderer.Draw(lalaPos, 1.32f * Math.Min(1f, cs), lalaMood, Time, pointTarget: ikTarget);

        // Friendly click-Lalá easter egg
        if (!_showAboutModal && Input.ClickedInCircle(lalaPos, 86f))
        {
            _lalaCheerTimer = 2.2f;
            Services.Sfx.Play(SfxId.Sparkle);
            Particles.BurstCelebration(lalaPos + new Vector2(0f, -35f), 28);
            Services.Speech.Speak("Oi! Eu sou a Lalá, a arara-azul! Vamos explorar Pindorama Sonora juntos?", interrupt: true);
        }

        // Bia (Contadora do Caderno-Semente) on left wing beside Lalá
        var biaPos = new Vector2(114f, Easing.Lerp(664f, 578f, Math.Min(1f, cs)));
        if (feat.CastShadows)
            Raylib.DrawEllipseV(new Vector2(biaPos.X, 644f), 38f * Math.Min(1f, cs), 8.5f, new Color(26, 16, 10, 66));
        CastRenderer.DrawBiaContadora(biaPos, 0.94f * Math.Min(1f, cs), Time, expression: Services.Speech.IsSpeaking && Services.Speech.Persona == VoicePersona.BiaSuave ? 4 : 0, speechAmplitude: Services.Speech.CurrentSpeechAmplitude, lookTarget: Input.Mouse);
        if (!_showAboutModal && Input.ClickedInCircle(biaPos, 48f))
        {
            Services.Sfx.Play(SfxId.Sparkle);
            Particles.BurstSparkles(biaPos + new Vector2(12f, -20f), Theme.Green, 14, 75f);
            Services.Speech.Speak("Oi! Eu sou a Bia! Meu Caderno-Semente guarda histórias cheias de música!", interrupt: true);
        }

        // Lucas (Menino Explorador — visible body of male voice!) on right mirante wing beside Tico Tucano
        var lucasPos = new Vector2(1018f, Easing.Lerp(662f, 574f, Math.Min(1f, cs)));
        if (feat.CastShadows)
            Raylib.DrawEllipseV(new Vector2(lucasPos.X, 644f), 40f * Math.Min(1f, cs), 8.5f, new Color(26, 16, 10, 66));
        CastRenderer.DrawLucasExplorador(lucasPos, 0.98f * Math.Min(1f, cs), Time, expression: Services.Speech.IsSpeaking && Services.Speech.Persona == VoicePersona.LucasJovem ? 4 : 0, speechAmplitude: Services.Speech.CurrentSpeechAmplitude, lookTarget: Input.Mouse);
        if (!_showAboutModal && Input.ClickedInCircle(lucasPos, 50f))
        {
            Services.Sfx.Play(SfxId.Sparkle);
            Particles.BurstSparkles(lucasPos + new Vector2(0f, -28f), Theme.Yellow, 14, 75f);
            Services.Speech.Speak("E aí! Eu sou o Lucas! Cada letra é uma pista para nossa aventura!", interrupt: true);
        }

        // Tico Tucano (Anfitrião da Ilha 1) perched cleanly on far-right mirante deck + Caju Sapo
        var ticoPos = new Vector2(1136f, Easing.Lerp(652f, 564f, Math.Min(1f, cs)));
        CastRenderer.DrawTicoTucano(ticoPos, 1.08f * Math.Min(1f, cs), Time, flipX: true);

        var sapoPos = new Vector2(928f, Easing.Lerp(672f, 622f, Math.Min(1f, cs)));
        CastRenderer.DrawCajuSapo(sapoPos, 0.80f * Math.Min(1f, cs), Time);
    }

    private void DrawMenuButtons()
    {
        var sc = Math.Clamp(_menuAppear, 0.2f, 1.05f);
        var pulse = 1f + (0.022f * MathF.Sin(Time * 4.2f));
        var playW = 382f * sc * pulse;
        var playH = 84f * sc * pulse;
        var playRect = new Rectangle(640f - (playW * 0.5f), 438f - (playH * 0.5f), playW, playH);

        var enabled = !_showAboutModal;
        if (Widgets.Button(playRect, "JOGAR!", Theme.Green, Color.White, fontSize: 38f * Math.Min(1f, sc), enabled: enabled))
            StartGame();

        // Secondary action row (3 crisp 3D pills)
        var rowY = 508f;
        var btnW = 194f;
        var btnH = 54f;
        var gap = 16f;
        var totalW = (btnW * 3f) + (gap * 2f);
        var x0 = (VirtualScreen.Width - totalW) * 0.5f;

        if (Widgets.Button(new Rectangle(x0, rowY, btnW, btnH), "Triagem / Novo", Theme.Primary, Color.White, fontSize: 18f, enabled: enabled))
            OpenNewOnboarding();

        if (Widgets.Button(new Rectangle(x0 + btnW + gap, rowY, btnW, btnH), "Área Educador", Theme.Purple, Color.White, fontSize: 18f, enabled: enabled))
            OpenEducatorShortcut();

        if (Widgets.Button(new Rectangle(x0 + ((btnW + gap) * 2f), rowY, btnW, btnH), "Sobre e Apoiar", Theme.Orange, Color.White, fontSize: 18f, enabled: enabled))
        {
            Services.Sfx.Play(SfxId.Click);
            _copiedPixNotice = null;
            _showAboutModal = true;
        }
    }

    private void DrawAboutAndSupportModal()
    {
        Widgets.DimBackdrop(0.55f);

        var modal = new Rectangle(210f, 96f, 860f, 526f);
        Shapes.DrawCard(modal, Theme.Panel, Theme.Primary, 0.08f, 4f, shadow: true);

        var verLabel = Services.AppVersion;

        BrandLogoRenderer.DrawCompactLogo(new Vector2(modal.X + 148f, modal.Y + 46f), 1.0f, Time);
        Text.Draw($"Versão {verLabel} — Apoio à Alfabetização e Dislexia", new Vector2(modal.X + 278f, modal.Y + 36f), 18f, Theme.TextSoft, bold: true);

        Text.DrawWrapped(
            "O Alpha Kids é uma ferramenta gamificada de apoio à alfabetização para crianças brasileiras com dislexia, construída com base na neurociência da leitura, no método fônico estruturado e na cultura do Brasil.",
            new Vector2(modal.X + 34f, modal.Y + 94f),
            modal.Width - 68f,
            18f,
            Theme.Text,
            lineSpacing: 1.32f);

        // Company & Legal Box
        var companyBox = new Rectangle(modal.X + 34f, modal.Y + 186f, modal.Width - 68f, 92f);
        Shapes.DrawCard(companyBox, Theme.Background, Theme.Primary.WithAlpha(0.45f), 0.16f, 2f, shadow: false);
        Text.Draw($"Titular: {LegalDocuments.CompanyName}", new Vector2(companyBox.X + 20f, companyBox.Y + 14f), 18f, Theme.PrimaryDark, bold: true);
        Text.Draw($"CNPJ: {LegalDocuments.CompanyCnpj}  •  Marca: {LegalDocuments.BrandName}", new Vector2(companyBox.X + 20f, companyBox.Y + 42f), 16f, Theme.Text);
        Text.Draw($"Privacidade infantil (LGPD Art. 14 / ECA): dados 100% locais • GPU: {Services.ActiveHardwareProfile.DetectedGpuLabel}", new Vector2(companyBox.X + 20f, companyBox.Y + 66f), 14.5f, Theme.TextSoft);

        // Support / Pix Donation Box
        var pixBox = new Rectangle(modal.X + 34f, modal.Y + 294f, modal.Width - 68f, 134f);
        Shapes.DrawCard(pixBox, Theme.Yellow.Lighten(0.76f), Theme.Orange, 0.16f, 2.5f, shadow: false);
        Text.Draw("Apoie a alfabetização inclusiva gratuita no Brasil!", new Vector2(pixBox.X + 20f, pixBox.Y + 14f), 19f, Theme.Orange.Darken(0.18f), bold: true);
        Text.DrawWrapped(
            $"Você pode apoiar o desenvolvimento contínuo do Alpha Kids fazendo uma doação via Pix para o CNPJ da {LegalDocuments.CompanyName}:",
            new Vector2(pixBox.X + 20f, pixBox.Y + 42f),
            pixBox.Width - 40f,
            16f,
            Theme.Text,
            lineSpacing: 1.24f);

        var pixPill = new Rectangle(pixBox.X + 20f, pixBox.Y + 86f, 440f, 36f);
        Raylib.DrawRectangleRounded(pixPill, 0.45f, 8, Theme.Panel);
        Raylib.DrawRectangleRoundedLinesEx(pixPill, 0.45f, 8, 2f, Theme.Orange);
        Text.DrawInRect($"Chave Pix (CNPJ): {LegalDocuments.CompanyCnpj}", pixPill, 17f, Theme.PrimaryDark, bold: true);

        if (Widgets.Button(new Rectangle(pixBox.X + 476f, pixBox.Y + 84f, 210f, 40f), "Copiar Chave Pix", Theme.Green, Color.White, fontSize: 16f))
        {
            Raylib.SetClipboardText(LegalDocuments.CompanyCnpj);
            _copiedPixNotice = "Chave Pix copiada para a área de transferência!";
            Services.Sfx.Play(SfxId.Sparkle);
        }

        if (!string.IsNullOrEmpty(_copiedPixNotice))
            Text.Draw(_copiedPixNotice, new Vector2(modal.X + 38f, modal.Y + 436f), 15f, Theme.GreenDark, bold: true);

        if (Widgets.Button(new Rectangle(modal.X + 34f, modal.Y + 458f, 240f, 50f), "Ver Termos Legais", Theme.Primary, Color.White, fontSize: 18f))
        {
            Services.Sfx.Play(SfxId.Click);
            _showAboutModal = false;
            Services.Scenes.Go(new LegalTermsScene(Services, readOnlyMode: true, returnSceneFactory: () => new SplashScene(Services)));
            return;
        }

        if (Widgets.Button(new Rectangle(modal.X + modal.Width - 214f, modal.Y + 458f, 180f, 50f), "Fechar", Theme.Background, Theme.Text, fontSize: 19f))
        {
            Services.Sfx.Play(SfxId.Click);
            _showAboutModal = false;
        }

        Input.ConsumeClick();
    }

    private static void TryOpenVerifiedReleaseUrl(string? rawUrl)
    {
        try
        {
            // AppSec (SEC-32 / CWE-601): strictly pinned to official HTTPS GitHub Releases URL
            var safeUrl = GitHubUpdateCheckService.ValidateSafeDownloadUrl(rawUrl);
            Process.Start(new ProcessStartInfo(safeUrl) { UseShellExecute = true })?.Dispose();
        }
        catch
        {
            // Ignore browser launch errors gracefully.
        }
    }

    private static string GetThemeShortLabel(WorldTheme theme) => theme switch
    {
        WorldTheme.Praia => "Praia",
        WorldTheme.Floresta => "Floresta",
        WorldTheme.Arraial => "Arraial",
        WorldTheme.Rio => "Rio",
        WorldTheme.Folclore => "Folclore",
        _ => "Praia",
    };

    private void StartGame()
    {
        if (_navigated) return;
        _navigated = true;
        Services.Sfx.Play(SfxId.Pop);

        if (!Services.App.Onboarding.HasAcceptedCurrentTerms())
        {
            Services.Scenes.Go(new LegalTermsScene(Services));
            return;
        }

        if (Services.App.Profiles.ListProfiles().Count == 0)
        {
            Services.Scenes.Go(new WelcomeOnboardingScene(Services));
            return;
        }

        Services.Scenes.Go(new ProfileSelectScene(Services));
    }

    private void OpenNewOnboarding()
    {
        if (_navigated) return;
        _navigated = true;
        Services.Sfx.Play(SfxId.Click);

        if (!Services.App.Onboarding.HasAcceptedCurrentTerms())
            Services.Scenes.Go(new LegalTermsScene(Services));
        else
            Services.Scenes.Go(new WelcomeOnboardingScene(Services));
    }

    private void OpenEducatorShortcut()
    {
        Services.Sfx.Play(SfxId.Click);

        if (!Services.App.Onboarding.HasAcceptedCurrentTerms())
        {
            Services.Scenes.Go(new LegalTermsScene(Services));
            return;
        }

        var profiles = Services.App.Profiles.ListProfiles();
        if (profiles.Count == 0)
        {
            Services.Scenes.Go(new WelcomeOnboardingScene(Services, AccessRole.Professor));
            return;
        }

        var target = Services.CurrentProfile ?? profiles[0];
        Services.Scenes.Push(new ParentalGateOverlay(Services, () =>
        {
            Services.SelectProfile(target);
            Services.Scenes.Go(new EducatorPanelScene(Services, target, returnToProfiles: true));
        }));
    }
}
