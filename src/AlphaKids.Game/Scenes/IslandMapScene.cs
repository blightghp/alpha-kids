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
using AlphaKids.Game.Toon;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.Scenes;

/// <summary>
/// Stage 3 / P-04 / P-05 / P-06: Panoramic Interactive Island Stage-Progression Graph Map (<c>G_w = (V_w, E_w)</c>).
/// <list type="bullet">
///   <item>Displays 6–8 curated stations over full 3D Toon Brazilian island terrains (zero floating panels).</item>
///   <item>Flies Lalá along curved 3D Bézier arcs via <see cref="LalaFlightController"/> with Lie-group banking.</item>
///   <item>Simulates festive bunting ropes via <see cref="XpbdSolver2D"/> (4 sub-steps) and steers fauna via <see cref="FlowField2D"/>.</item>
///   <item>Modularized in Stage P-06: rendering &amp; HUD split cleanly into <c>IslandMapScene.Rendering.cs</c>.</item>
/// </list>
/// </summary>
public sealed partial class IslandMapScene(
    GameServices services,
    int worldId,
    string? newlyCompletedStageId = null,
    IReadOnlyList<string>? newlyUnlockedStageIds = null) : Scene(services), IDisposable, IPaintedBackdropScene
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

    private ChildProfile? _profile;
    private World _world = WorldCatalog.Get(1);
    private IslandStageMap _map = IslandStageCatalog.Get(1);
    private HashSet<string> _unlockedIds = new(StringComparer.OrdinalIgnoreCase);
    private string _recommendedStageId = "";

    // Stage P-04 & P-05: Full 3D Toon terrain across ALL 5 islands (ZERO floating panels!) + Real Flying Lalá!
    private PraiaIslandTerrain3D? _praiaTerrain3D;
    private BiomeIslandTerrain3D? _biomeTerrain3D;
    private readonly LalaFlightController _lalaFlight = new();
    private LalaFlightPose _lastFlightPose;
    private bool _isDraggingCamera;
    private float _hostReactionTimer;
    private float _wingTrailTimer;

    // Avatar navigation state along islands (Lalá flies across all 5 islands via LalaFlightController!)
    private string _currentStageId = "";
    private string _selectedStageId = "";
    private Vector2 _avatarPos;
    private float _avatarFacingDir = 1f;
    private float _flagRaiseProgress = 1f;
    private string? _statusWhisper;
    private float _whisperTimer;

    // Textos montados e o id do cartão ficam guardados: o mapa parado não aloca por quadro
    private readonly string _bottomCardId = $"island_bottom_{Math.Clamp(worldId, 1, 5)}";
    private readonly CachedText<string> _titleText = new(static name => $"{name} — Mapa de Fases");
    private readonly CachedText<(int Earned, int Max)> _starCountText = new(static k => $"{k.Earned} / {k.Max}");
    private readonly CachedText<int> _stageBadgeText = new(static order => $"ETAPA {order}");

    public override SubtitleDockMode SubtitleDock => SubtitleDockMode.BottomCenter;

    public override SubtitleSafeBand? SubtitleSafeArea =>
        new(504f, 582f, 386f, 102f, GrowUpward: false, MaxLines: 3);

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

        // Pre-ensure Single-Biome BCF1 atlas & matching 3-stem Brazilian atmospheric music scaled by island mastery!
        Services.BiomeAtlas.EnsureBiomeLoaded(_map.Theme, Services.IsEcoMode && !Services.Options.IsScreenshotMode);
        Services.Sfx.SetMusicTheme(_map.Theme);
        var islandStars = _map.GetTotalStars(_profile);
        var intensity = islandStars >= 6
            ? MusicIntensityTier.Stem3Full
            : islandStars >= 1
                ? MusicIntensityTier.Stem2Harmony
                : MusicIntensityTier.Stem1Base;
        Services.Sfx.SetMusicIntensity(intensity);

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
        _hostReactionTimer = 0f;
        _isDraggingCamera = false;

        // Mapa pintado quando a arte local existe; senão o terreno 3D (um bioma residente por vez)
        _praiaTerrain3D?.Dispose();
        _biomeTerrain3D?.Dispose();
        _praiaTerrain3D = null;
        _biomeTerrain3D = null;
        if (!TryEnterPainted(startNode))
            CreateTerrain(startNode);

        _avatarPos = GetNodeScreenPos(startNode);

        EnterTicoHost();
        EnterIslandHosts();
        BuildXpbdBiomeDecorations();
        ConfigureDyslexiaSafeFauna();

        // Trigger joyful flag-raising & celebration when returning from a completed stage!
        if (!string.IsNullOrWhiteSpace(_newlyCompletedStageId))
        {
            _flagRaiseProgress = 0f;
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
                Timeline.After(0.6f, () => Services.Sfx.Play(SfxId.Unlock));
                var nextStage = _map.TryGetNode(_selectedStageId);
                if (nextStage is not null)
                {
                    Timeline.After(1.25f, () =>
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
            var sel = _map.TryGetNode(_selectedStageId) ?? startNode;
            if (!string.Equals(_currentStageId, sel.Id, StringComparison.OrdinalIgnoreCase))
                EnqueueAvatarWalkTo(sel.Id);

            Services.Speech.Speak(GetIslandWelcomeSpeech(_worldId), interrupt: true);
        }
    }

    private void CreateTerrain(StageNode startNode)
    {
        if (_worldId == 1)
        {
            _praiaTerrain3D = new PraiaIslandTerrain3D();
            var start3D = PraiaIslandTerrain3D.GetStationWorldPos(startNode.Id);
            _lalaFlight.SnapPerched(start3D, facingDir: 1f);
            _lastFlightPose = _lalaFlight.Update(0f, PraiaIslandTerrain3D.SampleTerrainHeight);
            _praiaTerrain3D.Update(1f, start3D);
        }
        else
        {
            _biomeTerrain3D = new BiomeIslandTerrain3D(_worldId);
            var start3D = BiomeIslandTerrain3D.GetStationWorldPos(startNode.Id);
            _lalaFlight.SnapPerched(start3D, facingDir: 1f);
            _lastFlightPose = _lalaFlight.Update(0f, BiomeIslandTerrain3D.SampleTerrainHeight);
            _biomeTerrain3D.Update(1f, start3D);
        }
    }

    public override void Exit()
    {
        Services.Speech.Stop();
        Dispose();
    }

    public void Dispose()
    {
        ReleaseIslandHosts();
        _painted?.Release(Services.ToonAtlases);
        _painted = null;
        _praiaTerrain3D?.Dispose();
        _praiaTerrain3D = null;
        _biomeTerrain3D?.Dispose();
        _biomeTerrain3D = null;
    }

    protected override void OnUpdate(float dt)
    {
        if (_profile is null) return;

        if (_whisperTimer > 0f)
        {
            _whisperTimer -= dt;
            if (_whisperTimer <= 0f) _statusWhisper = null;
        }

        if (_hostReactionTimer > 0f)
            _hostReactionTimer = MathF.Max(0f, _hostReactionTimer - dt);

        if (Input.KeyPressed(KeyboardKey.Escape))
        {
            ReturnToArchipelago();
            return;
        }

        // Optional panoramic mouse-drag camera pan on all 5 3D island terrains (strictly outside HUD bars!)
        var inMapBand = Input.Mouse.Y is > 82f and < 568f;
        if (Input.Pressed && inMapBand)
            _isDraggingCamera = true;
        if (!Input.Down)
            _isDraggingCamera = false;
        if (_isDraggingCamera && Input.MouseDelta.LengthSquared() > 2f)
        {
            _praiaTerrain3D?.ApplyDragPan(Input.MouseDelta);
            _biomeTerrain3D?.ApplyDragPan(Input.MouseDelta);
        }

        // Troca de perfil ou despejo recarrega a arte; se ela deixar de existir, o terreno assume
        if (_painted is { } art && !art.EnsureResident(Services, Services.QualityManager.ActiveProfile))
        {
            art.Release(Services.ToonAtlases);
            _painted = null;
            CreateTerrain(_map.TryGetNode(_currentStageId) ?? _map.StartNode);
            if (_worldId == 1)
                _ticoHost ??= TicoHostActor.TryCreate(Services);
        }

        // Keyboard navigation across unlocked stages (Left / Right / Enter)
        HandleKeyboardSelection();

        // Advance Lalá's real flight controller (10-pose wingbeats + Lie-group banking + dynamic shadow!)
        UpdateLalaFlight(dt);

        var calm = Services.QualityManager.ActiveProfile.VisualComfortModeActive;
        _praiaTerrain3D?.Update(dt, _lastFlightPose.WorldPosition, calm);
        _biomeTerrain3D?.Update(dt, _lastFlightPose.WorldPosition, calm);

        // Anfitrião da ilha: depois da câmera, para o apoio acompanhar o terreno no mesmo quadro
        UpdateTicoHost(dt);
        UpdateIslandHosts(dt);
        HandleHostTap();

        // Step XPBD physical festive ropes scaled by active GraphicsFeatureSet
        var feat = Services.EffectiveFeatures;
        if (feat.XpbdPhysicsEnabled && feat.XpbdSubSteps > 0 && _ropes.Count > 0 && DrawsVectorBunting)
        {
            var windX = 52f + (MathF.Sin(AmbientTime * 1.8f) * 34f) + (MathF.Cos(AmbientTime * 3.1f) * 14f);
            var windY = MathF.Sin(AmbientTime * 2.3f) * 10f;
            _xpbd.ApplyRadialPush(Input.Mouse, 64f, new Vector2(MathF.Sin(AmbientTime * 6f) * 28f, -18f));
            if (_lalaFlight.IsInFlight)
                _xpbd.ApplyRadialPush(_avatarPos, 62f, new Vector2(_avatarFacingDir * 28f, 36f));
            _xpbd.Step(dt, new Vector2(0f, 340f), new Vector2(windX, windY), damping: 1.55f, subSteps: feat.XpbdSubSteps);
        }

        // Step O(1) Flow Field ambient fauna avoiding reading panels
        _fauna.Update(calm ? 0f : dt, AmbientTime);
    }

    protected override void OnDraw()
    {
        if (_profile is null) return;

        // 1. Mapa pintado, ou o terreno 3D de ponta a ponta (sem painéis translúcidos flutuantes)
        if (_painted is not null)
        {
            DrawPaintedBackdrop();
            // Atrás das etapas: no mapa pintado a fauna não passa por cima dos nomes
            if (DrawsAmbientFauna)
                _fauna.Draw(AmbientTime);
        }
        else if (_praiaTerrain3D is not null)
        {
            var litLenses = CountLitPraiaVowelLenses(_profile);
            _praiaTerrain3D.Draw(_map, _unlockedIds, litLenses, Services.EffectiveFeatures);
        }
        else if (_biomeTerrain3D is not null)
        {
            _biomeTerrain3D.Draw(_map, _unlockedIds, CountCompletedStages(_profile), Services.EffectiveFeatures);
        }

        // 2. Festive XPBD bunting ropes framing Arraial Junino above the 3D plaza
        if (DrawsVectorBunting)
            DrawXpbdFestiveRopes();

        // 3. Interactive Brazilian Biome Host greeting the child (Tico, Caju, Dona Capivara, Pipoca, Saci & Boi Estrela!)
        DrawBiomeHost();

        // 4. Interactive crisp diegetic stage medallions & Lexend 1.0x native plaques
        if (_painted is not null)
            DrawPaintedStageNodes(_profile);
        else
            DrawStageNodes(_profile);

        // 5. Expressive flying Lalá with 10-pose wingbeats, Lie-group banking & dynamic ground shadow!
        DrawFlyingLalaOnMap();

        // 6. Dyslexia-safe ambient biome fauna avoiding HUD & reading card
        if (_painted is null)
            _fauna.Draw(AmbientTime);

        // 7. Top HUD bar & bottom tactile SDF Selected-Stage info card (rendered ABOVE 3D for razor-sharp Lexend!)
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

        // Arraial Junino: two iconic swaying festive bunting ropes gracefully framing the upper 3D skyline
        if (_map.Theme == WorldTheme.Arraial)
        {
            var r1 = _xpbd.BuildPinnedChain(new Vector2(24f, 88f), new Vector2(640f, 96f), segments: 12, sagFactor: 1.014f, compliance: 0.00010f);
            if (r1 >= 0) _ropes.Add(new XpbdRopeVisual(r1, 13, XpbdRopeKind.FestiveBunting, null, null));

            var r2 = _xpbd.BuildPinnedChain(new Vector2(640f, 96f), new Vector2(1256f, 88f), segments: 12, sagFactor: 1.014f, compliance: 0.00010f);
            if (r2 >= 0) _ropes.Add(new XpbdRopeVisual(r2, 13, XpbdRopeKind.FestiveBunting, null, null));

            for (var i = 0; i < 16; i++)
                _xpbd.Step(1f / 60f, new Vector2(0f, 340f), new Vector2(30f, 0f), damping: 2.0f);
        }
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
        if (KeyboardFocusNav.IsKeyboardMode)
            return;

        var forward = Input.KeyPressed(KeyboardKey.Right) || Input.KeyPressed(KeyboardKey.D);
        var backward = !forward && (Input.KeyPressed(KeyboardKey.Left) || Input.KeyPressed(KeyboardKey.A));
        var launch = !forward && !backward && (Input.KeyPressed(KeyboardKey.Enter) || Input.KeyPressed(KeyboardKey.Space));
        if (!forward && !backward && !launch)
            return; // a lista abaixo só é montada quando há tecla: sem isso ela alocava a cada quadro

        var unlockedNodes = _map.Nodes.Where(n => _unlockedIds.Contains(n.Id)).OrderBy(n => n.Order).ToList();
        if (unlockedNodes.Count == 0) return;

        var curIdx = unlockedNodes.FindIndex(n => string.Equals(n.Id, _selectedStageId, StringComparison.OrdinalIgnoreCase));
        if (curIdx < 0) curIdx = 0;

        if (forward)
        {
            var next = unlockedNodes[(curIdx + 1) % unlockedNodes.Count];
            SelectAndWalkTo(next);
        }
        else if (backward)
        {
            var prev = unlockedNodes[(curIdx - 1 + unlockedNodes.Count) % unlockedNodes.Count];
            SelectAndWalkTo(prev);
        }
        else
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

        if (_painted is not null)
        {
            _lalaFlight.StartFlightTo(FlightPoint(PaintedNodePosition(dest)), cruiseSpeedUnitsPerSec: 5.2f, minAltitude: 1.35f, maxAltitude: 2.35f);
        }
        else if (_praiaTerrain3D is not null)
        {
            var dest3D = PraiaIslandTerrain3D.GetStationWorldPos(dest.Id);
            _lalaFlight.StartFlightTo(dest3D, cruiseSpeedUnitsPerSec: 5.2f, minAltitude: 1.35f, maxAltitude: 2.35f);
        }
        else if (_biomeTerrain3D is not null)
        {
            var dest3D = BiomeIslandTerrain3D.GetStationWorldPos(dest.Id);
            _lalaFlight.StartFlightTo(dest3D, cruiseSpeedUnitsPerSec: 5.2f, minAltitude: 1.35f, maxAltitude: 2.35f);
        }
    }

    private void UpdateLalaFlight(float dt)
    {
        if (_painted is not null)
        {
            _lastFlightPose = _lalaFlight.Update(dt, FlatGround);
            _avatarPos = ScreenPoint(_lastFlightPose.WorldPosition) - new Vector2(0f, _lastFlightPose.Altitude * FlightLift);
        }
        else if (_praiaTerrain3D is not null)
        {
            _lastFlightPose = _lalaFlight.Update(dt, PraiaIslandTerrain3D.SampleTerrainHeight);
            _avatarPos = _praiaTerrain3D.WorldToScreen(_lastFlightPose.WorldPosition);
        }
        else if (_biomeTerrain3D is not null)
        {
            _lastFlightPose = _lalaFlight.Update(dt, BiomeIslandTerrain3D.SampleTerrainHeight);
            _avatarPos = _biomeTerrain3D.WorldToScreen(_lastFlightPose.WorldPosition);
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

    private static readonly string[] VowelStages = ["p1_rimas", "p2_silabas", "p3_som_inicial", "p4_vogais_ae", "p5_vogais_iou"];

    private int CountCompletedStages(ChildProfile profile)
    {
        var completed = 0;
        // for, e não LINQ: o delegado e o enumerador seriam criados a cada quadro
        for (var i = 0; i < _map.Nodes.Count; i++)
        {
            if (_map.GetBestStars(profile, _map.Nodes[i].Id) > 0)
                completed++;
        }

        return completed;
    }

    private int CountLitPraiaVowelLenses(ChildProfile profile)
    {
        var lit = 0;
        foreach (var id in VowelStages)
        {
            if (_map.GetBestStars(profile, id) > 0)
                lit++;
        }

        return Math.Clamp(lit, 0, 5);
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
        _painted is not null
            ? PaintedNodePosition(node)
            : _praiaTerrain3D is not null
            ? _praiaTerrain3D.GetStationScreenPos(node.Id)
            : _biomeTerrain3D is not null
                ? _biomeTerrain3D.GetStationScreenPos(node.Id)
                : IslandStageMap.ToScreen(node.NormalizedPos, MapOrigin, MapSize);

    private enum XpbdRopeKind
    {
        SuspensionBridge,
        FestiveBunting,
    }

    private readonly record struct XpbdRopeVisual(int StartIndex, int Count, XpbdRopeKind Kind, string? FromId, string? ToId);
}
