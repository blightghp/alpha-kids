using System.Numerics;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Simulation;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Animation;
using AlphaKids.Game.Art;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Map3D;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.Scenes;

/// <summary>
/// Stage 3 (Wave 2 / ADR-0007): Panoramic Interactive Island Stage-Progression Graph Map (<c>G_w = (V_w, E_w)</c>).
/// <list type="bullet">
///   <item>Displays 6–8 curated stations connected by biome-styled <see cref="CubicBezierPath2D"/> arc-length trails.</item>
///   <item>Avatar walks at constant speed along BFS shortest routes with variational step hops, C1 inertialization,
///         and analytical 2-Bone IK foot placement.</item>
///   <item>Simulates festive bunting ropes and swaying suspension bridges via <see cref="XpbdSolver2D"/> (4 sub-steps).</item>
///   <item>Steers living biome fauna around text cards and station labels in <c>O(1)</c> via <see cref="FlowField2D"/>.</item>
///   <item>Illuminates bonfires, fireflies, and golden unlocked stages with economical 3-cascade <see cref="RadianceCascades2D"/>.</item>
/// </list>
/// </summary>
public sealed class IslandMapScene(
    GameServices services,
    int worldId,
    string? newlyCompletedStageId = null,
    IReadOnlyList<string>? newlyUnlockedStageIds = null) : Scene(services)
{
    private static readonly Vector2 MapOrigin = new(64f, 108f);
    private static readonly Vector2 MapSize = new(1152f, 444f);

    private readonly int _worldId = Math.Clamp(worldId, 1, 5);
    private readonly string? _newlyCompletedStageId = newlyCompletedStageId;
    private readonly HashSet<string> _newlyUnlockedSet = newlyUnlockedStageIds is { Count: > 0 }
        ? new HashSet<string>(newlyUnlockedStageIds, StringComparer.OrdinalIgnoreCase)
        : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    private readonly XpbdSolver2D _xpbd = new(maxParticles: 160, maxConstraints: 160);
    private readonly List<XpbdRopeVisual> _ropes = [];
    private readonly AmbientFaunaLayer _fauna = new();
    private readonly Dictionary<(string From, string To), CubicBezierPath2D> _edgeCurves = [];

    private ChildProfile? _profile;
    private World _world = WorldCatalog.Get(1);
    private IslandStageMap _map = IslandStageCatalog.Get(1);
    private HashSet<string> _unlockedIds = new(StringComparer.OrdinalIgnoreCase);
    private string _recommendedStageId = "";

    // Stage P-04 Pilot: Full 3D Toon terrain for Island 1 (Praia das Vogais — zero floating panel!) + Real Flying Lalá!
    private PraiaIslandTerrain3D? _praiaTerrain3D;
    private readonly LalaFlightController _lalaFlight = new();
    private LalaFlightPose _lastFlightPose;
    private bool _isDraggingCamera;
    private float _ticoSneezeTimer;
    private float _wingTrailTimer;

    // Avatar navigation state along islands (Lalá flies across all 5 islands via LalaFlightController!)
    private string _currentStageId = "";
    private string _selectedStageId = "";
    private Vector2 _avatarPos;
    private float _avatarFacingDir = 1f;
    private float _flagRaiseProgress = 1f;
    private float _unlockBridgeProgress = 1f;
    private string? _statusWhisper;
    private float _whisperTimer;

    public override SubtitleDockMode SubtitleDock => SubtitleDockMode.TopCenter;

    public override void Enter()
    {
        _profile = Services.CurrentProfile;
        if (_profile is null)
        {
            Services.Scenes.Go(new ProfileSelectScene(Services));
            return;
        }

        _world = WorldCatalog.Get(_worldId);
        _map = IslandStageCatalog.Get(_worldId);
        _unlockedIds = _map.GetUnlockedStageIds(_profile);
        _recommendedStageId = _map.GetRecommendedStageId(_profile);

        // Pre-ensure Single-Biome BCF1 atlas & matching Brazilian atmospheric music for this island
        Services.BiomeAtlas.EnsureBiomeLoaded(_map.Theme, Services.IsEcoMode && !Services.Options.IsScreenshotMode);
        Services.Sfx.SetMusicTheme(_map.Theme);

        // Build arc-length Bézier LUT curves for every edge
        _edgeCurves.Clear();
        foreach (var edge in _map.Edges)
            _edgeCurves[(edge.FromId, edge.ToId)] = _map.BuildEdgeCurve(edge, MapOrigin, MapSize);

        // Determine starting station for avatar
        if (!string.IsNullOrWhiteSpace(_newlyCompletedStageId) && _map.TryGetNode(_newlyCompletedStageId) is not null)
        {
            _currentStageId = _newlyCompletedStageId;
            _selectedStageId = _newlyUnlockedSet.FirstOrDefault() ?? _newlyCompletedStageId;
        }
        else if (_profile.LastStageByWorld.TryGetValue(_worldId, out var lastId) && _unlockedIds.Contains(lastId))
        {
            _currentStageId = lastId;
            _selectedStageId = _recommendedStageId;
        }
        else
        {
            _currentStageId = _recommendedStageId;
            _selectedStageId = _recommendedStageId;
        }

        var startNode = _map.TryGetNode(_currentStageId) ?? _map.StartNode;
        _avatarPos = GetNodeScreenPos(startNode);
        _ticoSneezeTimer = 0f;
        _isDraggingCamera = false;

        // Stage P-04 Pilot: Initialize full 3D Toon terrain for Island 1 (Praia das Vogais)!
        _praiaTerrain3D?.Dispose();
        _praiaTerrain3D = _worldId == 1 ? new PraiaIslandTerrain3D() : null;
        if (_praiaTerrain3D is not null)
        {
            var start3D = PraiaIslandTerrain3D.GetStationWorldPos(startNode.Id);
            _lalaFlight.SnapPerched(start3D, facingDir: 1f);
            _lastFlightPose = _lalaFlight.Update(0f, PraiaIslandTerrain3D.SampleTerrainHeight);
            _praiaTerrain3D.Update(1f, start3D);
        }
        else
        {
            var start2D = new Vector3(_avatarPos.X, 0f, _avatarPos.Y);
            _lalaFlight.SnapPerched(start2D, facingDir: 1f);
            _lastFlightPose = _lalaFlight.Update(0f);
        }

        BuildXpbdBiomeDecorations();
        ConfigureDyslexiaSafeFauna();

        // Trigger joyful flag-raising & animated bridge construction when returning from a completed stage!
        if (!string.IsNullOrWhiteSpace(_newlyCompletedStageId))
        {
            _flagRaiseProgress = 0f;
            _unlockBridgeProgress = _newlyUnlockedSet.Count > 0 ? 0f : 1f;
            Timeline.Tween(0.65f, t => _flagRaiseProgress = t, Easing.OutBack, delaySeconds: 0.15f);

            var doneNode = _map.TryGetNode(_newlyCompletedStageId);
            if (doneNode is not null)
            {
                var p = GetNodeScreenPos(doneNode);
                Timeline.After(0.25f, () =>
                {
                    Services.Sfx.Play(SfxId.Sparkle);
                    Particles.BurstCelebration(p, 34);
                });
            }

            if (_newlyUnlockedSet.Count > 0)
            {
                Timeline.Tween(1.1f, t => _unlockBridgeProgress = t, Easing.InOutQuad, delaySeconds: 0.45f);
                Timeline.After(0.6f, () => Services.Sfx.Play(SfxId.Unlock));
                var nextStage = _map.TryGetNode(_selectedStageId);
                if (nextStage is not null)
                {
                    Timeline.After(1.55f, () =>
                    {
                        Particles.BurstSparkles(GetNodeScreenPos(nextStage), Theme.Yellow, 22, 130f);
                        EnqueueAvatarWalkTo(nextStage.Id);
                    });
                }

                Services.Speech.Speak($"Que legal! Novo caminho aberto em {_world.Name}!", interrupt: true);
            }
            else
            {
                Services.Speech.Speak($"Muito bem! Você brilhou em {_world.Name}! Escolha sua próxima etapa!", interrupt: true);
            }
        }
        else
        {
            _flagRaiseProgress = 1f;
            _unlockBridgeProgress = 1f;
            var sel = _map.TryGetNode(_selectedStageId) ?? startNode;
            if (!string.Equals(_currentStageId, sel.Id, StringComparison.OrdinalIgnoreCase))
                EnqueueAvatarWalkTo(sel.Id);

            Services.Speech.Speak(
                _worldId == 1
                    ? "Bem-vindo à Praia das Vogais! O Tico Tucano está esperando você. Vamos acender o Farol do A, E, I, O, U!"
                    : $"Bem-vindo ao mapa de {_world.Name}! Toque em uma estação ou clique em Jogar Etapa para começar!",
                interrupt: true);
        }
    }

    public override void Exit()
    {
        Services.Speech.Stop();
        _praiaTerrain3D?.Dispose();
        _praiaTerrain3D = null;
    }

    protected override void OnUpdate(float dt)
    {
        if (_profile is null) return;

        if (_whisperTimer > 0f)
        {
            _whisperTimer -= dt;
            if (_whisperTimer <= 0f) _statusWhisper = null;
        }

        if (_ticoSneezeTimer > 0f)
            _ticoSneezeTimer = MathF.Max(0f, _ticoSneezeTimer - dt);

        if (Input.KeyPressed(KeyboardKey.Escape))
        {
            ReturnToArchipelago();
            return;
        }

        // Optional panoramic mouse-drag camera pan on Island 1 3D terrain (strictly outside HUD bars!)
        if (_praiaTerrain3D is not null)
        {
            var inMapBand = Input.Mouse.Y is > 82f and < 568f;
            if (Input.Pressed && inMapBand)
                _isDraggingCamera = true;
            if (!Input.Down)
                _isDraggingCamera = false;
            if (_isDraggingCamera && Input.MouseDelta.LengthSquared() > 2f)
                _praiaTerrain3D.ApplyDragPan(Input.MouseDelta);
        }

        // Keyboard navigation across unlocked stages (Left / Right / Enter)
        HandleKeyboardSelection();

        // Advance Lalá's real flight controller (10-pose wingbeats + Lie-group banking + dynamic shadow!)
        UpdateLalaFlight(dt);

        if (_praiaTerrain3D is not null)
            _praiaTerrain3D.Update(dt, _lastFlightPose.WorldPosition);

        // Step XPBD physical ropes scaled by active GraphicsFeatureSet (2..4 sub-steps, or paused if toggled off)
        var feat = Services.EffectiveFeatures;
        if (feat.XpbdPhysicsEnabled && feat.XpbdSubSteps > 0)
        {
            var windX = 52f + (MathF.Sin(Time * 1.8f) * 34f) + (MathF.Cos(Time * 3.1f) * 14f);
            var windY = MathF.Sin(Time * 2.3f) * 10f;
            _xpbd.ApplyRadialPush(Input.Mouse, 64f, new Vector2(MathF.Sin(Time * 6f) * 28f, -18f));
            if (_lalaFlight.IsInFlight)
                _xpbd.ApplyRadialPush(_avatarPos, 62f, new Vector2(_avatarFacingDir * 28f, 36f));
            _xpbd.Step(dt, new Vector2(0f, 340f), new Vector2(windX, windY), damping: 1.55f, subSteps: feat.XpbdSubSteps);
        }

        // Step O(1) Flow Field ambient fauna avoiding reading panels
        _fauna.Update(dt, Time);
    }

    protected override void OnDraw()
    {
        if (_profile is null) return;

        if (_praiaTerrain3D is not null)
        {
            // Stage P-04 Pilot: Full 3D Toon terrain filling the viewport edge-to-edge (ZERO floating panel!)
            var litLenses = CountLitPraiaVowelLenses(_profile);
            _praiaTerrain3D.Draw(_map, _unlockedIds, litLenses, Services.EffectiveFeatures);

            // Anfitrião Tico Tucano perched on the welcome rock greeting the child!
            DrawPraiaHostTico();

            // Interactive wooden diegetic stage plaques & stars projected cleanly in 2D Lexend 1.0x native!
            DrawStageNodes(_profile);

            // Expressive flying Lalá with 10-pose wingbeats, banking & dynamic ground shadow!
            DrawFlyingLalaOnMap();

            // Dyslexia-safe coastal butterflies avoiding HUD/reading areas
            _fauna.Draw(Time);
        }
        else
        {
            // Legacy Islands 2–5 (scheduled for 3D terrain rollout in Stage P-05), already upgraded with flying Lalá!
            WorldBackgrounds.Draw(_map.Theme, Time);
            DrawIslandPlateauScenery();
            DrawStageEdgesAndBridges();
            DrawXpbdFestiveRopes();
            DrawStageNodes(_profile);
            DrawFlyingLalaOnMap();
            _fauna.Draw(Time);
            RenderStageRadiance2D();
        }

        // Top HUD bar & bottom tactile SDF Selected-Stage info card (rendered ABOVE 3D/GI for razor-sharp Lexend!)
        DrawTopHud(_profile);
        DrawBottomStageCard(_profile);

        if (!string.IsNullOrEmpty(_statusWhisper))
        {
            var toast = new Rectangle(320f, 520f, 640f, 44f);
            Shapes.DrawCard(toast, Theme.Panel.WithAlpha(0.96f), Theme.Orange, 0.45f, 2.5f, shadow: true);
            Text.DrawInRect(_statusWhisper, toast, 18f, Theme.Text, bold: true);
        }
    }

    private void BuildXpbdBiomeDecorations()
    {
        _xpbd.Clear();
        _ropes.Clear();

        // Add XPBD suspension bridges for every edge marked IsSuspensionBridge
        foreach (var edge in _map.Edges)
        {
            if (!edge.IsSuspensionBridge) continue;
            var p0 = GetNodeScreenPos(_map.TryGetNode(edge.FromId)!);
            var p1 = GetNodeScreenPos(_map.TryGetNode(edge.ToId)!);
            var startIdx = _xpbd.BuildPinnedChain(p0, p1, segments: 9, sagFactor: 1.05f, compliance: 0.00018f);
            if (startIdx >= 0)
                _ropes.Add(new XpbdRopeVisual(startIdx, 10, XpbdRopeKind.SuspensionBridge, edge.FromId, edge.ToId));
        }

        // Arraial Junino: add two iconic swaying festive bunting ropes gracefully framing the upper plateau above all stages
        if (_map.Theme == WorldTheme.Arraial)
        {
            var r1 = _xpbd.BuildPinnedChain(new Vector2(46f, 95f), new Vector2(640f, 102f), segments: 12, sagFactor: 1.014f, compliance: 0.00010f);
            if (r1 >= 0) _ropes.Add(new XpbdRopeVisual(r1, 13, XpbdRopeKind.FestiveBunting, null, null));

            var r2 = _xpbd.BuildPinnedChain(new Vector2(640f, 102f), new Vector2(1234f, 95f), segments: 12, sagFactor: 1.014f, compliance: 0.00010f);
            if (r2 >= 0) _ropes.Add(new XpbdRopeVisual(r2, 13, XpbdRopeKind.FestiveBunting, null, null));
        }

        // Settle initial catenaries with 16 quick warm-up steps
        for (var i = 0; i < 16; i++)
            _xpbd.Step(1f / 60f, new Vector2(0f, 340f), new Vector2(30f, 0f), damping: 2.0f);
    }

    private void ConfigureDyslexiaSafeFauna()
    {
        Span<Rectangle> exclusions =
        [
            new(0f, 0f, VirtualScreen.Width, 92f),      // Top HUD bar
            new(80f, 562f, 1120f, 158f),                 // Bottom Selected-Stage reading card
        ];
        _fauna.ConfigureForTheme(_map.Theme, exclusions, seed: 100 + (_worldId * 37));
    }

    private void HandleKeyboardSelection()
    {
        var unlockedNodes = _map.Nodes.Where(n => _unlockedIds.Contains(n.Id)).OrderBy(n => n.Order).ToList();
        if (unlockedNodes.Count == 0) return;

        var curIdx = unlockedNodes.FindIndex(n => string.Equals(n.Id, _selectedStageId, StringComparison.OrdinalIgnoreCase));
        if (curIdx < 0) curIdx = 0;

        if (Input.KeyPressed(KeyboardKey.Right) || Input.KeyPressed(KeyboardKey.D))
        {
            var next = unlockedNodes[(curIdx + 1) % unlockedNodes.Count];
            SelectAndWalkTo(next);
        }
        else if (Input.KeyPressed(KeyboardKey.Left) || Input.KeyPressed(KeyboardKey.A))
        {
            var prev = unlockedNodes[(curIdx - 1 + unlockedNodes.Count) % unlockedNodes.Count];
            SelectAndWalkTo(prev);
        }
        else if (Input.KeyPressed(KeyboardKey.Enter) || Input.KeyPressed(KeyboardKey.Space))
        {
            LaunchSelectedStage();
        }
    }

    private void SelectAndWalkTo(StageNode node)
    {
        Services.Sfx.Play(SfxId.Click);
        _selectedStageId = node.Id;
        EnqueueAvatarWalkTo(node.Id);
        Services.Speech.Speak($"{node.Title}. {node.Subtitle}", interrupt: true);
    }

    private void EnqueueAvatarWalkTo(string targetStageId)
    {
        if (string.Equals(_currentStageId, targetStageId, StringComparison.OrdinalIgnoreCase) && !_lalaFlight.IsInFlight)
            return;

        var dest = _map.TryGetNode(targetStageId);
        if (dest is null) return;

        _currentStageId = dest.Id;
        Services.Sfx.Play(SfxId.Whoosh);

        if (_praiaTerrain3D is not null)
        {
            var dest3D = PraiaIslandTerrain3D.GetStationWorldPos(dest.Id);
            _lalaFlight.StartFlightTo(dest3D, cruiseSpeedUnitsPerSec: 5.2f, minAltitude: 1.35f, maxAltitude: 2.35f);
        }
        else
        {
            var dest2D = GetNodeScreenPos(dest);
            _lalaFlight.StartFlightTo(new Vector3(dest2D.X, 0f, dest2D.Y), cruiseSpeedUnitsPerSec: 360f, minAltitude: 52f, maxAltitude: 115f);
        }
    }

    private void UpdateLalaFlight(float dt)
    {
        if (_praiaTerrain3D is not null)
        {
            _lastFlightPose = _lalaFlight.Update(dt, PraiaIslandTerrain3D.SampleTerrainHeight);
            _avatarPos = _praiaTerrain3D.WorldToScreen(_lastFlightPose.WorldPosition);
        }
        else
        {
            _lastFlightPose = _lalaFlight.Update(dt);
            _avatarPos = new Vector2(_lastFlightPose.WorldPosition.X, _lastFlightPose.WorldPosition.Z - _lastFlightPose.Altitude);
        }

        _avatarFacingDir = _lastFlightPose.FacingDir;

        // Soft golden breeze sparkles trailing Lalá in mid-flight
        if (_lalaFlight.IsInFlight)
        {
            _wingTrailTimer += dt;
            if (_wingTrailTimer >= 0.09f)
            {
                _wingTrailTimer = 0f;
                Particles.Emit(_avatarPos + new Vector2(-12f * _avatarFacingDir, 6f), new Vector2(-24f * _avatarFacingDir, 10f), Theme.Yellow.WithAlpha(0.85f), 4.5f, 0.45f, ParticleShape.Sparkle, gravity: 8f);
            }
        }

        if (_lalaFlight.ArrivedThisTick)
        {
            Services.Sfx.Play(SfxId.Pop);
            Particles.BurstSparkles(_avatarPos, Theme.Yellow, 14, 85f);
        }
    }

    private int CountLitPraiaVowelLenses(ChildProfile profile)
    {
        var lit = 0;
        string[] vowelStages = ["p1_rimas", "p2_silabas", "p3_som_inicial", "p4_vogais_ae", "p5_vogais_iou"];
        foreach (var id in vowelStages)
        {
            if (_map.GetBestStars(profile, id) > 0)
                lit++;
        }

        return Math.Clamp(lit, 0, 5);
    }

    private void DrawPraiaHostTico()
    {
        if (_praiaTerrain3D is null) return;
        var ticoPos = _praiaTerrain3D.GetTicoWelcomeScreenPos() + new Vector2(0f, -26f);
        CastRenderer.DrawTicoTucano(ticoPos, 0.72f, Time, flipX: false, sneezing: _ticoSneezeTimer > 0f);

        var tagRect = new Rectangle(ticoPos.X - 54f, ticoPos.Y + 34f, 108f, 22f);
        Shapes.DrawCard(tagRect, Theme.Panel.WithAlpha(0.92f), Theme.Orange, 0.5f, 1.5f, shadow: false);
        Text.DrawInRect("Tico Tucano", tagRect, 12.5f, Theme.Orange.Darken(0.25f), bold: true);

        if (Input.ClickedInCircle(ticoPos, 46f) || Input.ClickedIn(tagRect))
        {
            _ticoSneezeTimer = 0.85f;
            Services.Sfx.Play(SfxId.Pop);
            Particles.BurstSparkles(ticoPos + new Vector2(22f, -10f), Theme.Yellow, 12, 80f);
            _statusWhisper = "Tico Tucano: \"Atchim! Clac! Acenda as 5 lentes do Farol do A-E-I-O-U!\"";
            _whisperTimer = 3.6f;
            Services.Speech.Speak("O Tico Tucano espirrou! Atchim! Clac! Acenda as cinco lentes coloridas do Farol do A, E, I, O, U!", interrupt: true);
        }
    }

    private void DrawFlyingLalaOnMap()
    {
        Vector2 shadowPos;
        Vector2 birdPos;
        float scale;

        if (_praiaTerrain3D is not null)
        {
            var groundWorld = new Vector3(_lastFlightPose.WorldPosition.X, _lastFlightPose.GroundY + 0.04f, _lastFlightPose.WorldPosition.Z);
            shadowPos = _praiaTerrain3D.WorldToScreen(groundWorld);
            birdPos = _praiaTerrain3D.WorldToScreen(_lastFlightPose.WorldPosition + new Vector3(0f, 0.55f, 0f));
            scale = 0.58f;
        }
        else
        {
            shadowPos = new Vector2(_lastFlightPose.WorldPosition.X, _lastFlightPose.WorldPosition.Z + 4f);
            birdPos = new Vector2(_lastFlightPose.WorldPosition.X, _lastFlightPose.WorldPosition.Z - 42f - _lastFlightPose.Altitude);
            scale = 0.56f;
        }

        MascotRenderer.DrawFlying(birdPos, shadowPos, scale, _lastFlightPose, Time, isSpeaking: Services.Speech.IsSpeaking);
    }

    private void DrawIslandPlateauScenery()
    {
        // Warm soft scenic island landform frame beneath the stage trails so every station has crystal contrast
        var plateau = new Rectangle(42f, 92f, 1196f, 466f);
        var (fill, rim) = _map.Theme switch
        {
            WorldTheme.Praia => (Theme.Hex(0xFBF0CE).WithAlpha(0.76f), Theme.Hex(0xE8C87A)),
            WorldTheme.Floresta => (Theme.Hex(0xE6F4DE).WithAlpha(0.78f), Theme.Hex(0x7CC47F)),
            WorldTheme.Arraial => (Theme.Hex(0xFBE9D4).WithAlpha(0.76f), Theme.Hex(0xE6954B)),
            WorldTheme.Rio => (Theme.Hex(0xE2F3F7).WithAlpha(0.78f), Theme.Hex(0x64B8CC)),
            WorldTheme.Folclore => (Theme.Hex(0x232B4D).WithAlpha(0.72f), Theme.Hex(0x7C73C9)),
            _ => (Theme.Panel.WithAlpha(0.78f), Theme.Primary),
        };

        Shapes.DrawCard(plateau, fill, rim.WithAlpha(0.75f), 0.08f, 3f, shadow: true);

        // Biome-specific scenic landmarks (keeping center clean and legible!)
        switch (_map.Theme)
        {
            case WorldTheme.Arraial:
                DrawScenicBonfire(new Vector2(566f, 326f));
                break;
            case WorldTheme.Rio:
                // Gentle turquoise river ribbon curving under the suspension bridges
                VectorArt.WaveBand(54f, 1226f, 270f, 385f, 18f, 0.008f, Time * 0.9f, Theme.Hex(0x6AD9DF).WithAlpha(0.35f), 32);
                break;
            case WorldTheme.Praia:
                // Soft lagoon shimmer along upper coast
                VectorArt.WaveBand(54f, 1226f, 98f, 178f, 10f, 0.011f, Time * 0.8f, Theme.Hex(0x62D2D8).WithAlpha(0.32f), 28);
                break;
            case WorldTheme.Folclore:
                // Subtle starlit night mist framing the firefly lantern clearing (moon is rendered cleanly by WorldBackgrounds)
                Raylib.DrawCircleV(new Vector2(1130f, 140f), 64f, Theme.Hex(0xFFF3B0).WithAlpha(0.08f));
                break;
            case WorldTheme.Floresta:
                // Soft rainforest canopy tufts along bottom corners
                Raylib.DrawCircleV(new Vector2(96f, 520f), 46f, Theme.Forest.WithAlpha(0.26f));
                Raylib.DrawCircleV(new Vector2(1184f, 520f), 48f, Theme.Forest.WithAlpha(0.26f));
                break;
        }
    }

    private void DrawScenicBonfire(Vector2 center)
    {
        // Crossed firewood logs
        VectorArt.Capsule(center + new Vector2(-24f, 14f), center + new Vector2(24f, 22f), 5.5f, Theme.Wood);
        VectorArt.Capsule(center + new Vector2(-22f, 22f), center + new Vector2(22f, 12f), 5.5f, Theme.Wood.Darken(0.18f));

        // Animated warm layered flames
        var flicker = MathF.Sin(Time * 10.5f) * 4f;
        VectorArt.Petal(center + new Vector2(0f, 12f), 46f + flicker, 22f, -90f + (flicker * 1.4f), Theme.Orange);
        VectorArt.Petal(center + new Vector2(-6f, 14f), 32f - (flicker * 0.6f), 14f, -108f, Theme.Red.Lighten(0.1f));
        VectorArt.Petal(center + new Vector2(5f, 14f), 30f + (flicker * 0.5f), 14f, -72f, Theme.Yellow);
        Raylib.DrawCircleV(center + new Vector2(0f, 4f), 11f, Theme.Hex(0xFFF5B8));
    }

    private void DrawStageEdgesAndBridges()
    {
        var darkWorld = _map.Theme == WorldTheme.Folclore;

        foreach (var edge in _map.Edges)
        {
            if (!_edgeCurves.TryGetValue((edge.FromId, edge.ToId), out var curve))
                continue;

            var fromOpen = _unlockedIds.Contains(edge.FromId);
            var toOpen = _unlockedIds.Contains(edge.ToId);
            var isAnimatingUnlock = toOpen && _newlyUnlockedSet.Contains(edge.ToId) && _unlockBridgeProgress < 0.999f;
            var openRatio = !fromOpen || !toOpen
                ? 0f
                : isAnimatingUnlock
                    ? _unlockBridgeProgress
                    : 1f;

            // Suspension bridges rendered via live XPBD chain (when unlocked)
            if (edge.IsSuspensionBridge && openRatio > 0.05f)
            {
                DrawXpbdBridgeEdge(edge.FromId, edge.ToId, openRatio);
                continue;
            }

            // Uniform arc-length stepping stones / trail markers along the Bézier curve
            const float stepSpacing = 22f;
            var count = Math.Max(3, (int)(curve.TotalLength / stepSpacing));

            for (var i = 1; i < count; i++)
            {
                var frac = (float)i / count;
                curve.SampleByDistance(frac * curve.TotalLength, out var pos, out _);
                var unlockedDot = frac <= openRatio;

                if (!unlockedDot)
                {
                    var lockedCol = darkWorld ? Theme.Hex(0x6D75A8).WithAlpha(0.45f) : Theme.Gray.WithAlpha(0.55f);
                    Raylib.DrawCircleV(pos, 4.5f, lockedCol);
                    continue;
                }

                // Biome-themed open trail visuals
                switch (_map.TrailStyle)
                {
                    case StageTrailStyle.SandFootprints:
                        Raylib.DrawCircleV(pos + new Vector2(0f, 2f), 7.5f, Theme.Sand.Darken(0.28f).WithAlpha(0.45f));
                        Raylib.DrawCircleV(pos, 6.8f, Theme.Hex(0xFFF6D6));
                        Raylib.DrawCircleLinesV(pos, 6.8f, Theme.Orange.WithAlpha(0.7f));
                        break;
                    case StageTrailStyle.AmazonBoardwalk:
                        Raylib.DrawRectangleRounded(new Rectangle(pos.X - 8f, pos.Y - 5f, 16f, 10f), 0.35f, 4, Theme.Wood.Lighten(0.1f));
                        Raylib.DrawRectangleRoundedLinesEx(new Rectangle(pos.X - 8f, pos.Y - 5f, 16f, 10f), 0.35f, 4, 1.5f, Theme.Wood.Darken(0.25f));
                        break;
                    case StageTrailStyle.FestiveCobblestone:
                        Raylib.DrawCircleV(pos + new Vector2(0f, 2f), 8f, Theme.Shadow);
                        Raylib.DrawCircleV(pos, 7.2f, i % 2 == 0 ? Theme.Hex(0xFFD58E) : Theme.Hex(0xF5B56B));
                        break;
                    case StageTrailStyle.FireflyLanternPath:
                        var glow = 0.65f + (0.35f * MathF.Sin((Time * 3.5f) + i));
                        Raylib.DrawCircleV(pos, 11f, Theme.Yellow.WithAlpha(0.18f * glow));
                        Raylib.DrawCircleV(pos, 6.2f, Theme.Hex(0xFFE77A));
                        break;
                    default:
                        Raylib.DrawCircleV(pos, 7f, Theme.Panel);
                        Raylib.DrawCircleLinesV(pos, 7f, Theme.Sea);
                        break;
                }
            }
        }
    }

    private void DrawXpbdBridgeEdge(string fromId, string toId, float revealRatio)
    {
        foreach (var rope in _ropes)
        {
            if (rope.Kind != XpbdRopeKind.SuspensionBridge) continue;
            if (!string.Equals(rope.FromId, fromId, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(rope.ToId, toId, StringComparison.OrdinalIgnoreCase))
                continue;

            var maxIdx = Math.Max(1, (int)MathF.Round((rope.Count - 1) * revealRatio));
            // Upper & lower suspension ropes + wooden bridge planks
            for (var i = 0; i < maxIdx; i++)
            {
                var p0 = _xpbd.GetPosition(rope.StartIndex + i);
                var p1 = _xpbd.GetPosition(rope.StartIndex + i + 1);
                Raylib.DrawLineEx(p0 + new Vector2(0f, -9f), p1 + new Vector2(0f, -9f), 2.5f, Theme.Wood.Darken(0.22f));
                Raylib.DrawLineEx(p0 + new Vector2(0f, 5f), p1 + new Vector2(0f, 5f), 2.5f, Theme.Wood.Darken(0.22f));

                var mid = (p0 + p1) * 0.5f;
                Raylib.DrawRectangleRounded(new Rectangle(mid.X - 8f, mid.Y - 4f, 16f, 11f), 0.3f, 4, Theme.Wood.Lighten(0.14f));
                Raylib.DrawRectangleRoundedLinesEx(new Rectangle(mid.X - 8f, mid.Y - 4f, 16f, 11f), 0.3f, 4, 1.5f, Theme.Wood.Darken(0.28f));
            }
        }
    }

    private void DrawXpbdFestiveRopes()
    {
        Color[] flagColors = [Theme.Red, Theme.Yellow, Theme.Primary, Theme.Green, Theme.Pink, Theme.Orange];

        foreach (var rope in _ropes)
        {
            if (rope.Kind != XpbdRopeKind.FestiveBunting) continue;

            for (var i = 0; i < rope.Count - 1; i++)
            {
                var p0 = _xpbd.GetPosition(rope.StartIndex + i);
                var p1 = _xpbd.GetPosition(rope.StartIndex + i + 1);
                Raylib.DrawLineEx(p0, p1, 2.5f, Theme.Wood.Darken(0.2f));

                // Hanging colorful triangular bandeirinha swinging along the XPBD rope!
                var mid = (p0 + p1) * 0.5f;
                var seg = p1 - p0;
                var len = MathF.Max(1f, seg.Length());
                var perp = new Vector2(-seg.Y / len, seg.X / len);
                if (perp.Y < 0f) perp = -perp;

                var tip = mid + (perp * 22f);
                var col = flagColors[(i + rope.StartIndex) % flagColors.Length];
                Raylib.DrawTriangle(p0 + (seg * 0.14f), tip, p0 + (seg * 0.86f), col);
                Raylib.DrawTriangle(p0 + (seg * 0.86f), tip, p0 + (seg * 0.14f), col);
            }
        }
    }

    private void DrawStageNodes(ChildProfile profile)
    {
        var darkWorld = _map.Theme == WorldTheme.Folclore;

        foreach (var node in _map.Nodes)
        {
            var pos = GetNodeScreenPos(node);
            var unlocked = _unlockedIds.Contains(node.Id);
            var stars = _map.GetBestStars(profile, node.Id);
            var isSelected = string.Equals(node.Id, _selectedStageId, StringComparison.OrdinalIgnoreCase);
            var isRecommended = string.Equals(node.Id, _recommendedStageId, StringComparison.OrdinalIgnoreCase);
            var radius = node.Kind == StageNodeKind.BossGate ? 35f : 28f;

            var hover = Input.IsHoverCircle(pos, radius + 12f);
            var rDraw = radius * (hover && unlocked ? 1.10f : isSelected ? 1.06f : 1f);

            // Soft ground shadow
            Raylib.DrawEllipseV(pos + new Vector2(0f, rDraw * 0.72f), rDraw * 1.05f, rDraw * 0.36f, new Color(25, 20, 38, 65));

            // Glowing beacon halo for selected / recommended / bonus station
            if (unlocked && (isSelected || isRecommended || node.Kind == StageNodeKind.Bonus))
            {
                var pulse = 0.65f + (0.35f * MathF.Sin(Time * 4.5f));
                var haloCol = isSelected ? Theme.Yellow : node.Kind == StageNodeKind.Bonus ? Theme.Orange : Theme.Green;
                Raylib.DrawCircleV(pos, rDraw + 9f + (3f * pulse), haloCol.WithAlpha(0.28f * pulse));
            }

            var fill = !unlocked
                ? Theme.Gray.Lighten(0.18f)
                : node.Kind switch
                {
                    StageNodeKind.BossGate => Theme.Orange,
                    StageNodeKind.Bonus => Theme.Yellow,
                    StageNodeKind.Remediation => Theme.Sea,
                    _ => stars > 0 ? Theme.Green : Theme.Primary,
                };
            var border = isSelected ? Theme.Yellow : fill.Darken(0.28f);

            // 3D stone pedestal lip + vibrant top medallion
            Raylib.DrawCircleV(pos + new Vector2(0f, 5f), rDraw, fill.Darken(0.32f));
            Raylib.DrawCircleV(pos, rDraw, fill);
            Raylib.DrawCircleLinesV(pos, rDraw, border);
            Raylib.DrawCircleV(pos, rDraw * 0.78f, fill.Lighten(0.14f));
            Raylib.DrawEllipseV(pos + new Vector2(-rDraw * 0.18f, -rDraw * 0.42f), rDraw * 0.38f, rDraw * 0.16f, Color.White.WithAlpha(0.32f));

            // Center emblem (number / star / crown / lock)
            if (!unlocked)
            {
                DrawMiniPadlock(pos, Theme.TextSoft);
            }
            else if (node.Kind == StageNodeKind.BossGate)
            {
                Shapes.DrawStar(pos, 18f, Color.White, MathF.Sin(Time * 2f) * 8f);
            }
            else if (node.Kind == StageNodeKind.Bonus)
            {
                Shapes.DrawSparkle(pos, 17f, Color.White, Time * 26f);
            }
            else if (node.Kind == StageNodeKind.Remediation)
            {
                Text.DrawCentered("+", pos, 28f, Color.White, bold: true);
            }
            else
            {
                Text.DrawCentered(node.Order.ToString(), pos, 24f, Color.White, bold: true);
            }

            // Completed stage waving pennant flag!
            if (stars > 0)
            {
                var justDone = string.Equals(node.Id, _newlyCompletedStageId, StringComparison.OrdinalIgnoreCase);
                var flagScale = justDone ? Math.Clamp(_flagRaiseProgress, 0.05f, 1.15f) : 1f;
                DrawStageFlag(pos + new Vector2(rDraw * 0.62f, -rDraw * 0.35f), fill, flagScale);
            }

            // 3 miniature star indicators hovering neatly above unlocked stages
            if (unlocked)
            {
                for (var s = 0; s < 3; s++)
                {
                    var sx = pos.X + ((s - 1) * 16f);
                    var sy = pos.Y - rDraw - 14f - (s == 1 ? 4f : 0f);
                    var lit = s < stars;
                    Shapes.DrawStar(new Vector2(sx, sy), lit ? 7.5f : 6.2f, lit ? Theme.Yellow : Theme.Gray.WithAlpha(0.65f), outlineOnly: !lit);
                }
            }

            // High-contrast crisp stage label pill beneath pedestal
            var labelW = Math.Clamp((node.Title.Length * 8.2f) + 22f, 112f, 206f);
            var labelRect = new Rectangle(pos.X - (labelW * 0.5f), pos.Y + rDraw + 8f, labelW, 26f);
            var pillFill = isSelected
                ? Theme.Yellow.Lighten(0.55f)
                : darkWorld
                    ? Theme.Panel.WithAlpha(0.92f)
                    : Theme.Panel.WithAlpha(0.90f);
            Raylib.DrawRectangleRounded(labelRect, 0.5f, 6, pillFill);
            Raylib.DrawRectangleRoundedLinesEx(labelRect, 0.5f, 6, isSelected ? 2f : 1.2f, isSelected ? Theme.Orange : border.WithAlpha(0.55f));
            Text.DrawInRect(node.Title, labelRect, 13.5f, unlocked ? Theme.Text : Theme.TextSoft, bold: isSelected || unlocked);

            // Click interaction
            if (Input.ClickedInCircle(pos, radius + 12f) || Input.ClickedIn(labelRect))
            {
                if (!unlocked)
                {
                    Services.Sfx.Play(SfxId.TryAgain);
                    _statusWhisper = node.Kind == StageNodeKind.Bonus
                        ? $"Conquiste {node.RequiredStarsToUnlock} estrelas nesta ilha para abrir o bônus!"
                        : "Complete a etapa anterior para abrir este caminho!";
                    _whisperTimer = 3.0f;
                    Services.Speech.Speak(_statusWhisper, interrupt: true);
                }
                else if (isSelected && !_lalaFlight.IsInFlight && string.Equals(_currentStageId, node.Id, StringComparison.OrdinalIgnoreCase))
                {
                    LaunchSelectedStage();
                    return;
                }
                else
                {
                    SelectAndWalkTo(node);
                }
            }
        }
    }

    private void DrawStageFlag(Vector2 poleBase, Color accent, float scale)
    {
        var h = 34f * scale;
        var top = poleBase + new Vector2(0f, -h);
        Raylib.DrawLineEx(poleBase, top, 3f, Theme.Wood.Darken(0.2f));
        var wave = MathF.Sin((Time * 5.2f) + poleBase.X) * 3.5f;
        var tip = top + new Vector2(22f * scale, (7f * scale) + wave);
        var low = top + new Vector2(0f, 15f * scale);
        Raylib.DrawTriangle(top, low, tip, Theme.Yellow);
        Raylib.DrawTriangle(top, tip, low, accent.Lighten(0.15f));
        Raylib.DrawCircleV(top, 3.2f, Theme.Yellow);
    }

    private void RenderStageRadiance2D()
    {
        var rc = Services.Radiance2D;
        rc.BeginFrame();

        // Contribute glowing biome creatures (fireflies on Folclore, embers on Arraial)
        _fauna.ContributeRadiance(rc, Time, maxLights: 5);

        // Scenic bonfire emitter on Arraial (aligned pixel-exact with DrawScenicBonfire at 566, 326)
        if (_map.Theme == WorldTheme.Arraial)
        {
            var flicker = 0.85f + (0.15f * MathF.Sin(Time * 9.5f));
            rc.AddEmitter(new Vector2(566f, 326f), 220f, Theme.Hex(0xFF9C3B), intensity: 1.05f * flicker, softness: 2.2f);
        }
        else if (_map.Theme == WorldTheme.Folclore)
        {
            rc.AddEmitter(new Vector2(1126f, 140f), 185f, Theme.Hex(0xDDE8FF), intensity: 0.42f, softness: 2.6f);
        }

        // Magical glow around avatar & selected/bonus/boss stations
        rc.AddEmitter(_avatarPos + new Vector2(0f, -26f), 110f, Theme.Yellow, intensity: 0.45f, softness: 3.0f);

        foreach (var node in _map.Nodes)
        {
            if (!_unlockedIds.Contains(node.Id)) continue;
            var pos = GetNodeScreenPos(node);
            if (string.Equals(node.Id, _selectedStageId, StringComparison.OrdinalIgnoreCase))
                rc.AddEmitter(pos, 130f, Theme.Yellow, intensity: 0.65f, softness: 2.8f);
            else if (node.Kind == StageNodeKind.Bonus)
                rc.AddEmitter(pos, 115f, Theme.Hex(0xFFE066), intensity: 0.55f, softness: 2.8f);
            else if (node.Kind == StageNodeKind.BossGate)
                rc.AddEmitter(pos, 145f, Theme.Orange, intensity: 0.62f, softness: 2.6f);
        }

        // Soft scenic occluders for gentle penumbra depth
        rc.AddOccluder(new Vector2(210f, 470f), 38f, 0.35f);
        rc.AddOccluder(new Vector2(1060f, 470f), 40f, 0.35f);

        var darkBoost = _map.Theme == WorldTheme.Folclore ? 0.35f : 0f;
        var alpha = _map.Theme is WorldTheme.Folclore or WorldTheme.Arraial ? 0.62f : 0.34f;
        rc.RenderAndComposite(Services.EffectiveFeatures.RadianceCascadesEnabled, darkBoost, alpha);
    }

    private void DrawTopHud(ChildProfile profile)
    {
        if (Widgets.Button(new Rectangle(20f, 16f, 186f, 56f), "< Arquipélago", Theme.Panel, Theme.Text, fontSize: 19f))
        {
            ReturnToArchipelago();
            return;
        }

        var accent = CardDeckRenderer.GetBiomeAccent(_map.Theme);
        var titlePill = new Rectangle(216f, 16f, 478f, 56f);
        Shapes.DrawCard(titlePill, Theme.Panel.WithAlpha(0.96f), accent, 0.45f, 2.8f, shadow: true);
        Text.DrawInRect($"{_world.Name} — Mapa de Fases", titlePill, 21f, accent.Darken(0.24f), bold: true);

        // Island star mastery counter
        var earned = _map.GetTotalStars(profile);
        var starPill = new Rectangle(704f, 16f, 154f, 56f);
        Shapes.DrawCard(starPill, Theme.Panel.WithAlpha(0.96f), Theme.Yellow, 0.45f, 2.5f, shadow: true);
        Shapes.DrawStar(new Vector2(starPill.X + 28f, starPill.Y + 28f), 14f, Theme.Yellow);
        Text.Draw($"{earned} / {_map.MaxPossibleStars}", starPill.X + 50f, starPill.Y + 15f, 22f, Theme.Text, bold: true);

        // Child-safe quick Narration ON/OFF button
        var vozOn = Services.Speech.Enabled;
        if (Widgets.Button(new Rectangle(868f, 16f, 126f, 56f), vozOn ? "Voz: ON" : "Voz: OFF", vozOn ? Theme.Primary : Theme.Gray, Color.White, fontSize: 17f))
        {
            Services.Sfx.Play(SfxId.Click);
            Services.ToggleNarration();
        }

        // Adult Settings shortcut protected by Parental Gate (Stage P-02)
        if (Widgets.GearPillButton(new Rectangle(1004f, 16f, 146f, 56f), "Ajustes", Theme.Purple, Color.White, fontSize: 18f))
        {
            Services.Sfx.Play(SfxId.Click);
            Services.Scenes.Push(new ParentalGateOverlay(Services, () =>
                Services.Scenes.Go(new SettingsScene(Services, initialTab: 0, returnTo: SettingsReturnTarget.IslandMap, returnWorldId: _worldId))));
            return;
        }

        // Replay voice guidance button
        if (Widgets.SpeakerButton(new Vector2(1214f, 44f), 27f, Services.Speech.IsSpeaking, Time, accent, muted: !vozOn))
        {
            Services.Sfx.Play(SfxId.Click);
            if (!vozOn) Services.ToggleNarration();
            var sel = _map.TryGetNode(_selectedStageId) ?? _map.StartNode;
            Services.Speech.Speak($"{sel.Title}. {sel.Subtitle}. Clique em Jogar Etapa para começar!", interrupt: true);
        }
    }

    private void DrawBottomStageCard(ChildProfile profile)
    {
        var node = _map.TryGetNode(_selectedStageId) ?? _map.StartNode;
        var accent = CardDeckRenderer.GetBiomeAccent(_map.Theme);
        var stars = _map.GetBestStars(profile, node.Id);

        var cardRect = new Rectangle(84f, 576f, 1112f, 126f);
        var (drawRect, _, _) = CardDeckRenderer.DrawCardSurface(new TactileCardSpec(
            CardId: $"island_bottom_{_worldId}",
            Rect: cardRect,
            Fill: Theme.Panel.WithAlpha(0.98f),
            Border: accent,
            Biome: _map.Theme,
            IsHovered: false,
            IsPressed: false,
            IsSelected: true,
            IsHinted: false,
            IsEliminated: false,
            IsCollectibleFoil: node.Kind is StageNodeKind.Bonus or StageNodeKind.BossGate,
            Alpha: 1f,
            CornerRadiusPx: 22f,
            BorderWidth: 3.5f,
            Time: Time));

        // Kind badge + Stage title + encouraging subtitle
        var (kindText, kindCol) = node.Kind switch
        {
            StageNodeKind.BossGate => ("PORTÃO MESTRE", Theme.Orange),
            StageNodeKind.Bonus => ("FASE BÔNUS", Theme.Yellow.Darken(0.18f)),
            StageNodeKind.Remediation => ("PONTE DE REFORÇO", Theme.Sea),
            _ => ($"ETAPA {node.Order}", accent),
        };

        var badgeRect = new Rectangle(drawRect.X + 26f, drawRect.Y + 18f, 196f, 30f);
        Raylib.DrawRectangleRounded(badgeRect, 0.5f, 6, kindCol.WithAlpha(0.18f));
        Raylib.DrawRectangleRoundedLinesEx(badgeRect, 0.5f, 6, 1.5f, kindCol.WithAlpha(0.65f));
        Text.DrawInRect(kindText, badgeRect, 14f, kindCol.Darken(0.22f), bold: true);

        // 3 large mastery stars next to kind badge
        for (var i = 0; i < 3; i++)
        {
            var lit = i < stars;
            Shapes.DrawStar(
                new Vector2(badgeRect.X + badgeRect.Width + 28f + (i * 32f), badgeRect.Y + 15f),
                13f,
                lit ? Theme.Yellow : Theme.Gray.Lighten(0.15f),
                outlineOnly: !lit);
        }

        Text.Draw(node.Title, drawRect.X + 26f, drawRect.Y + 54f, 28f, Theme.Text, bold: true);
        Text.Draw(node.Subtitle, drawRect.X + 26f, drawRect.Y + 88f, 18f, Theme.TextSoft);

        // Big inviting "Jogar Etapa!" CTA
        var playRect = new Rectangle(drawRect.X + drawRect.Width - 294f, drawRect.Y + 22f, 266f, 82f);
        var ctaLabel = _lalaFlight.IsInFlight ? "Voando..." : "Jogar Etapa!";
        if (Widgets.Button(playRect, ctaLabel, Theme.Green, Color.White, fontSize: 27f, enabled: !_lalaFlight.IsInFlight))
        {
            LaunchSelectedStage();
        }
    }

    private void LaunchSelectedStage()
    {
        var node = _map.TryGetNode(_selectedStageId) ?? _map.StartNode;
        if (!_unlockedIds.Contains(node.Id)) return;

        Services.Sfx.Play(SfxId.Sparkle);
        if (_profile is not null)
        {
            _profile.LastStageByWorld[_worldId] = node.Id;
            Services.SaveProfile();
        }

        LoadingTransitionScene.Go(
            Services,
            () => new SessionScene(Services, _worldId, node.Id),
            _map.Theme,
            $"Indo para {node.Title}...",
            $"stage_{node.Id}");
    }

    private void ReturnToArchipelago()
    {
        Services.Sfx.Play(SfxId.Click);
        Services.Speech.Stop();
        Services.Scenes.Go(new WorldMapScene(Services));
    }

    private Vector2 GetNodeScreenPos(StageNode node) =>
        _praiaTerrain3D is not null
            ? _praiaTerrain3D.GetStationScreenPos(node.Id)
            : IslandStageMap.ToScreen(node.NormalizedPos, MapOrigin, MapSize);

    private static void DrawMiniPadlock(Vector2 center, Color color)
    {
        Raylib.DrawRing(new Vector2(center.X, center.Y - 5f), 4.5f, 7f, 180f, 360f, 10, color);
        Raylib.DrawRectangleRounded(new Rectangle(center.X - 8.5f, center.Y - 4f, 17f, 14f), 0.25f, 4, color);
    }

    private enum XpbdRopeKind
    {
        SuspensionBridge,
        FestiveBunting,
    }

    private readonly record struct XpbdRopeVisual(int StartIndex, int Count, XpbdRopeKind Kind, string? FromId, string? ToId);
}
