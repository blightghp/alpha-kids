using System.Numerics;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
using Raylib_cs;

namespace AlphaKids.Game.Scenes;

/// <summary>
/// Prova de Conceito Visual e Sonora do Lote 1 (ISO Fase 0 / WBS 0.4.3 — <c>REQ-ARC-001</c>, <c>REQ-ARC-002</c>,
/// <c>REQ-ARC-003</c>, <c>REQ-VIS-001..005</c>):
/// Mapa das Ilhas do Arquipélago de Pindorama Sonora 100% renderizado via atlas ilustrado multi-escala
/// (<c>world_map@0.5x / 1x / 1.5x / 2x</c>) e <see cref="NineSliceSprite"/> — <b>ZERO</b> formas geométricas
/// primitivas para cenários, ilhas, placas, molduras, botões ou personagens, e <b>0 B/frame</b> de alocação GC.
/// </summary>
public sealed class WorldMapScene(GameServices services, int? newlyUnlockedWorldId = null, int? initialSelectedWorldId = null)
    : Scene(services), IDisposable
{
    private const int WorldCount = 5;

    private static readonly Color InkDarkBrown = new(56, 34, 20, 255);
    private static readonly Color InkWarmBrown = new(82, 50, 28, 255);
    private static readonly Color InkLockedTitle = new(62, 46, 34, 255);
    private static readonly Color InkLockedSub = new(86, 68, 52, 255);
    private static readonly Color InkCoralHeading = new(184, 74, 52, 255);
    private static readonly Color InkBody = new(44, 27, 16, 255);
    private static readonly Color OutlineOrange = new(108, 48, 16, 255);
    private static readonly Color OutlinePurple = new(66, 28, 102, 255);
    private static readonly Color OutlineBlue = new(24, 68, 112, 255);
    private static readonly Color OutlineGreen = new(30, 82, 28, 255);
    private static readonly Color HoverTint = new(255, 252, 240, 255);
    private static readonly Color PressedTint = new(226, 218, 204, 255);
    private static readonly Color LockedIslandTint = new(196, 206, 214, 232);

    // Coordenadas exatas 1:1 da prancha 2720x1530 mapeadas para tela virtual 1280x720 (÷ 2.125)
    private static readonly IslandLayout[] Layouts =
    [
        new(1, new Vector2(190f, 404f), new Rectangle(46f, 200f, 218f, 78f), 118f, true,  "1. Praia das Vogais",    "Praia das Vogais"),
        new(2, new Vector2(444f, 326f), new Rectangle(328f, 146f, 224f, 78f), 96f,  false, "2. Floresta Amazônica", "Floresta Amazônica"),
        new(3, new Vector2(637f, 418f), new Rectangle(532f, 198f, 216f, 80f), 114f, true,  "3. Arraial Junino",      "Arraial Junino"),
        new(4, new Vector2(846f, 336f), new Rectangle(740f, 152f, 214f, 74f), 94f,  false, "4. Rio dos Botos",       "Rio dos Botos"),
        new(5, new Vector2(1092f, 412f), new Rectangle(1012f, 200f, 214f, 74f), 116f, true, "5. Sítio do Folclore",   "Sítio do Folclore"),
    ];

    // 3 trilhas marítimas em curva Bézier idênticas à prancha (1→3 passando sob o barco; 3→4 e 4→5 em Y sob a cachoeira)
    private static readonly TrailCurve[] SeaTrails =
    [
        new(new Vector2(314f, 496f), new Vector2(396f, 504f), new Vector2(450f, 444f), new Vector2(506f, 428f), 7, 1, 3),
        new(new Vector2(734f, 492f), new Vector2(806f, 514f), new Vector2(854f, 488f), new Vector2(868f, 434f), 7, 3, 4),
        new(new Vector2(874f, 442f), new Vector2(894f, 486f), new Vector2(936f, 496f), new Vector2(978f, 484f), 5, 4, 5),
    ];

    // Peixes ambientes nadando suavemente em águas livres (0 B GC)
    private static readonly FishTrack[] AmbientFish =
    [
        new(new Vector2(100f, 526f), 18f, 6f, 0.42f, 0.0f, 0.56f, 0),
        new(new Vector2(806f, 536f), 22f, 5f, 0.36f, 1.9f, 0.52f, 0),
        new(new Vector2(832f, 520f), 16f, 4f, 0.48f, 3.4f, 0.44f, 1),
        new(new Vector2(984f, 316f), 14f, 4f, 0.32f, 0.8f, 0.40f, 0),
    ];

    private static readonly Rectangle TopBarFrameRect = new(72f, 13f, 536f, 70f);
    private static readonly Vector2 TopAvatarCenter = new(56f, 48f);
    private static readonly Rectangle BtnAlbumRect = new(618f, 13f, 142f, 72f);
    private static readonly Rectangle BtnEducatorRect = new(766f, 13f, 158f, 72f);
    private static readonly Rectangle BtnSettingsRect = new(930f, 13f, 142f, 72f);
    private static readonly Rectangle BtnSwitchProfileRect = new(1078f, 13f, 188f, 72f);

    private static readonly Rectangle BottomParchmentRect = new(106f, 558f, 1068f, 148f);
    private static readonly Vector2 BottomLeavesLeftPos = new(76f, 636f);
    private static readonly Vector2 BottomLeavesRightPos = new(1202f, 636f);
    private static readonly Vector2 BottomLalaCenter = new(182f, 626f);
    private static readonly Vector2 BottomSpeakerCenter = new(264f, 634f);
    private static readonly Rectangle BottomVoicePillRect = new(584f, 580f, 114f, 34f);
    private static readonly Rectangle BottomMasteryPillRect = new(706f, 580f, 134f, 34f);
    private static readonly Rectangle BottomExploreCtaRect = new(850f, 586f, 294f, 96f);

    private readonly int? _newlyUnlockedWorldId = newlyUnlockedWorldId;
    private readonly int? _initialSelectedWorldId = initialSelectedWorldId;

    // Estado pré-alocado por ilha (zero GC em OnUpdate/OnDraw)
    private readonly bool[] _worldUnlocked = new bool[WorldCount];
    private readonly float[] _worldProgress = new float[WorldCount];
    private readonly float[] _islandHoverLerp = new float[WorldCount];
    private readonly string[] _lockedLevelLabels = new string[WorldCount];

    // Sprites e 9-slices resolvidos uma única vez no Enter() / mudança de perfil
    private readonly ToonSprite[] _islandSprites = new ToonSprite[WorldCount];
    private readonly ToonSprite[] _fishSprites = new ToonSprite[2];

    private ToonAtlas? _boundAtlas;
    private int _boundAtlasGeneration = -1;
    private float _boundAtlasScale;
    // Escala em que a carga falhou (atlas local ausente): não repetir a tentativa a cada quadro
    private float _missingAtlasScale = float.NaN;

    private ToonSprite _bgOcean;
    private ToonSprite _causticsTile;
    private ToonSprite _waterwheelSprite;
    private ToonSprite _sailboatSprite;
    private ToonSprite _trailDashSprite;
    private ToonSprite _fogBankSprite;
    private ToonSprite _lalaMistFlySprite;
    private ToonSprite _leavesLeftSprite;
    private ToonSprite _leavesRightSprite;
    private ToonSprite _lalaHudRingSprite;
    private ToonSprite _speakerOrangeSprite;
    private ToonSprite _portraitLucasSprite;
    private ToonSprite _portraitBiaSprite;
    private ToonSprite _portraitLalaSprite;
    private ToonSprite _portraitTicoSprite;
    private ToonSprite _starGoldSprite;
    private ToonSprite _starSilverSprite;
    private ToonSprite _stickerCardsSprite;
    private ToonSprite _padlockSprite;
    private ToonSprite _arrowGoldDownSprite;

    private NineSliceSprite _topBarFrame;
    private NineSliceSprite _parchmentRopeFrame;
    private NineSliceSprite _plaqueUnlocked;
    private NineSliceSprite _plaqueActive;
    private NineSliceSprite _plaqueLocked;
    private NineSliceSprite _btnOrange;
    private NineSliceSprite _btnPurple;
    private NineSliceSprite _btnBlue;
    private NineSliceSprite _btnCream;
    private NineSliceSprite _btnGreenCta;
    private NineSliceSprite _pillVoiceBlue;
    private NineSliceSprite _pillMasteryCream;
    private NineSliceSprite _progressTrack;
    private NineSliceSprite _progressFillOrange;
    private NineSliceSprite _progressFillGreen;

    private readonly FlipbookPlayer _bonfirePlayer = new();
    private readonly AvatarAtlasKit _avatarKit = new(services.ToonAtlases);
    private bool _hasBonfireClip;

    private ChildProfile? _profile;
    private int _recommendedWorldId = 1;
    private int _selectedWorldId = 1;
    private int? _hoveredWorldId;
    private string _mascotMessage = string.Empty;
    private bool _lockedMessageActive;
    private float _unlockRevealTimer;
    private int _unlockRevealingWorldId;

    // Strings em cache para 0 alocação por quadro no HUD
    private int _cachedStars = -1;
    private string _cachedStarsText = "0";
    private int _cachedStickers = -1;
    private string _cachedStickersText = $"0/{StickerCatalog.All.Count} fig.";
    private int _cachedMasteryPct = -1;
    private string _cachedMasteryText = "0% domínio";
    private string _cachedChildTitle = string.Empty;
    private ReadingLevel _cachedReadingLevel = (ReadingLevel)(-1);

    public override SubtitleDockMode SubtitleDock => SubtitleDockMode.TopCenter;

    public override SubtitleSafeBand? SubtitleSafeArea =>
        new(220f, 80f, 840f, 54f, GrowUpward: false, MaxLines: 2);

    /// <summary>Atlas ativo do contexto <c>world_map</c> (exposto internamente para auditoria de testes).</summary>
    internal ToonAtlas? ActiveWorldMapAtlas => _boundAtlas;

    /// <summary>Ilha atualmente selecionada (1..5).</summary>
    internal int SelectedWorldId => _selectedWorldId;

    public override void Enter()
    {
        _profile = Services.CurrentProfile;
        if (_profile is null)
        {
            Services.Scenes.Go(new ProfileSelectScene(Services));
            return;
        }

        for (var i = 0; i < WorldCount; i++)
        {
            var world = WorldCatalog.Get(i + 1);
            _lockedLevelLabels[i] = $"Abre no Nível {(int)world.MinLevel}";
            _islandHoverLerp[i] = 0f;
        }

        _missingAtlasScale = float.NaN;
        EnsureWorldMapAtlasBound();
        RefreshProfileMetrics(_profile);

        _recommendedWorldId = Services.App.Learning.RecommendedWorld(_profile);
        _selectedWorldId = _initialSelectedWorldId is >= 1 and <= WorldCount && _worldUnlocked[_initialSelectedWorldId.Value - 1]
            ? _initialSelectedWorldId.Value
            : _recommendedWorldId;
        _hoveredWorldId = null;
        _lockedMessageActive = false;
        _unlockRevealingWorldId = 0;
        _unlockRevealTimer = 0f;
        Services.Taa3D.ResetHistory();

        if (_newlyUnlockedWorldId is >= 1 and <= WorldCount)
        {
            var unlockedId = _newlyUnlockedWorldId.Value;
            _selectedWorldId = unlockedId;
            _unlockRevealingWorldId = unlockedId;
            _unlockRevealTimer = 2.6f;

            var unlockedWorld = WorldCatalog.Get(unlockedId);
            Services.Sfx.SetMusicTheme(unlockedWorld.Theme);
            _mascotMessage = $"Uau! Nova ilha desbloqueada: {unlockedWorld.Name}! {unlockedWorld.Welcome}";
            Services.Sfx.Play(SfxId.Unlock);
            Services.Speech.Speak(_mascotMessage, interrupt: true);

            var pos = Layouts[unlockedId - 1].IslandCenter;
            Timeline.After(0.45f, () =>
            {
                Particles.BurstCelebration(pos, 32);
                Particles.BurstSparkles(pos, Theme.Yellow, 18, 140f);
            });
        }
        else
        {
            var world = WorldCatalog.Get(_selectedWorldId);
            Services.Sfx.SetMusicTheme(world.Theme);
            _mascotMessage = world.Welcome;
            Services.Speech.Speak(_mascotMessage, interrupt: true);
        }

        UpdateCachedMastery(_profile, _selectedWorldId);
    }

    public override void Exit()
    {
        Services.Speech.Stop();
        _avatarKit.Release();
        Dispose();
    }

    public void Dispose()
    {
        // O ciclo de vida das páginas GPU pertence ao ToonAtlasPreloadCoordinator (Services.AtlasPreload)
        _boundAtlas = null;
        _boundAtlasGeneration = -1;
    }

    protected override void OnUpdate(float dt)
    {
        if (_profile is null)
            return;

        EnsureWorldMapAtlasBound();

        var quality = GraphicsQualityRuntime.ActiveProfile;
        var motion = quality.VisualComfortModeActive ? 0f : quality.MotionAmplitude; // Conforto: mapa parado

        if (_hasBonfireClip)
            _bonfirePlayer.Update(dt * (quality.VisualComfortModeActive ? 0f : MathF.Max(0.35f, motion)));

        if (_unlockRevealTimer > 0f)
        {
            _unlockRevealTimer = MathF.Max(0f, _unlockRevealTimer - dt);
            if (_unlockRevealTimer <= 0f)
                _unlockRevealingWorldId = 0;
        }

        for (var i = 0; i < WorldCount; i++)
        {
            var target = (_hoveredWorldId == i + 1 || _selectedWorldId == i + 1) ? 1f : 0f;
            _islandHoverLerp[i] += (target - _islandHoverLerp[i]) * MathF.Min(1f, dt * 11f);
        }

        HandleKeyboardNavigation();
    }

    protected override void OnDraw()
    {
        if (_profile is null)
            return;

        // Informa ao SubtitleOverlayRenderer que a legenda completa já está visível no pergaminho creme AAA
        Services.ActiveMinigameBannerText = _mascotMessage;

        var quality = GraphicsQualityRuntime.ActiveProfile;
        var motion = quality.VisualComfortModeActive ? 0f : quality.MotionAmplitude;

        // 1. Fundo Oceano + Céu (100% textura ilustrada real) + brilho solar sutil em MÉDIO+
        DrawOceanAndCaustics(quality, motion);

        // 2. Trilhas marítimas tracejadas e peixinhos ambientes pintados
        DrawSeaTrailsAndFish(quality, motion);

        // 3. As 5 Ilhas Diorama + fogueira animada + roda d'água + veleiro + névoa cinzenta
        DrawIslandsAndSeaProps(quality, motion);

        // 4. Barra HUD Superior (moldura pergaminho 9-slice, avatar, estrelas, figurinhas, 4 botões)
        if (DrawTopHud(_profile))
            return;

        // 5. Placas das 5 Ilhas (9-slice madeira / ativa com bandeirinhas / bloqueada com cadeado)
        if (DrawIslandPlaques(_profile, motion))
            return;

        // 6. Painel Inferior de Pergaminho com Cordas, Folhas, Lalá, Pílulas e CTA Verde
        DrawBottomParchmentPanel(_profile, motion);
    }

    // ───────────────────────────── Ligação do Atlas Multi-Escala ─────────────────────────────

    private void EnsureWorldMapAtlasBound()
    {
        var profile = GraphicsQualityRuntime.ActiveProfile;
        _avatarKit.Prepare(profile);
        if (_boundAtlas is { IsDisposed: false }
            && _boundAtlasGeneration == _boundAtlas.Generation
            && MathF.Abs(_boundAtlasScale - profile.ToonAtlasScale) < 0.01f)
        {
            return;
        }

        if (_missingAtlasScale == profile.ToonAtlasScale)
            return;

        var load = Services.AtlasPreload.ActivateContext(
            ToonAtlasPreloadCoordinator.WorldMapContext,
            profile,
            profile.WorldRenderScale);
        _missingAtlasScale = load.IsLoaded ? float.NaN : profile.ToonAtlasScale;

        if (!Services.ToonAtlases.TryGetAtlas(ToonAtlasPreloadCoordinator.WorldMapContext, out var atlas)
            || atlas.IsDisposed)
        {
            _boundAtlas = null;
            _boundAtlasGeneration = -1;
            return;
        }

        // Guardada mesmo quando o atlas residente não muda; sem isso, cada quadro reativa o contexto e aloca memória
        _boundAtlasScale = profile.ToonAtlasScale;
        if (ReferenceEquals(_boundAtlas, atlas) && _boundAtlasGeneration == atlas.Generation)
            return;

        _boundAtlas = atlas;
        _boundAtlasGeneration = atlas.Generation;

        _bgOcean = ResolveSprite(atlas, "map_ocean_water_body");
        _causticsTile = ResolveSprite(atlas, "map_ocean_caustics_tile");
        _islandSprites[0] = ResolveSprite(atlas, "map_island_01_praia");
        _islandSprites[1] = ResolveSprite(atlas, "map_island_02_floresta");
        _islandSprites[2] = ResolveSprite(atlas, "map_island_03_arraial");
        _islandSprites[3] = ResolveSprite(atlas, "map_island_04_rio");
        _islandSprites[4] = ResolveSprite(atlas, "map_island_05_folclore");
        _waterwheelSprite = ResolveSprite(atlas, "map_isl05_waterwheel");
        _sailboatSprite = ResolveSprite(atlas, "map_sailboat_wooden");
        _trailDashSprite = ResolveSprite(atlas, "map_trail_dash_segment");
        _fogBankSprite = ResolveSprite(atlas, "map_fog_bank_gray");
        _lalaMistFlySprite = ResolveSprite(atlas, "chr_lala_mist_fly");
        _fishSprites[0] = ResolveSprite(atlas, "map_fish_00");
        _fishSprites[1] = ResolveSprite(atlas, "map_fish_01");

        _leavesLeftSprite = ResolveSprite(atlas, "ui_deco_corner_leaves_l");
        _leavesRightSprite = ResolveSprite(atlas, "ui_deco_corner_leaves_r");
        _lalaHudRingSprite = ResolveSprite(atlas, "ui_portrait_lala_hud_ring");
        _speakerOrangeSprite = ResolveSprite(atlas, "ui_btn_round_speaker_orange_idle");
        _portraitLucasSprite = ResolveSprite(atlas, "ui_portrait_lucas_medallion");
        _portraitBiaSprite = ResolveSprite(atlas, "ui_portrait_bia_medallion");
        _portraitLalaSprite = ResolveSprite(atlas, "ui_portrait_lala_medallion");
        _portraitTicoSprite = ResolveSprite(atlas, "ui_portrait_tico_medallion");
        _starGoldSprite = ResolveSprite(atlas, "ui_icon_star_gold");
        _starSilverSprite = ResolveSprite(atlas, "ui_icon_star_silver");
        _stickerCardsSprite = ResolveSprite(atlas, "ui_icon_sticker_cards");
        _padlockSprite = ResolveSprite(atlas, "ui_icon_padlock_stone");
        _arrowGoldDownSprite = ResolveSprite(atlas, "ui_arrow_active_gold_down");

        // Margens 9-Slice lógicas (@1x) correspondentes aos sidecars *.9slice.json validados
        _topBarFrame = ResolveNineSlice(atlas, "ui_frame_wood_topbar_hud", new NineSliceMargins(22, 12, 22, 12));
        _parchmentRopeFrame = ResolveNineSlice(atlas, "ui_frame_parchment_rope", new NineSliceMargins(56, 21, 56, 21));
        _plaqueUnlocked = ResolveNineSlice(atlas, "ui_plaque_island_wood_unlocked", new NineSliceMargins(21, 12, 21, 12));
        _plaqueActive = ResolveNineSlice(atlas, "ui_plaque_island_wood_active", new NineSliceMargins(36, 17, 36, 18));
        _plaqueLocked = ResolveNineSlice(atlas, "ui_plaque_island_wood_locked", new NineSliceMargins(18, 11, 18, 11));
        _btnOrange = ResolveNineSlice(atlas, "ui_btn_orange_idle", new NineSliceMargins(18, 14, 18, 16));
        _btnPurple = ResolveNineSlice(atlas, "ui_btn_purple_idle", new NineSliceMargins(18, 14, 18, 16));
        _btnBlue = ResolveNineSlice(atlas, "ui_btn_blue_idle", new NineSliceMargins(18, 14, 18, 16));
        _btnCream = ResolveNineSlice(atlas, "ui_btn_cream_idle", new NineSliceMargins(18, 14, 18, 16));
        _btnGreenCta = ResolveNineSlice(atlas, "ui_btn_green_cta_idle", new NineSliceMargins(22, 17, 22, 18));
        _pillVoiceBlue = ResolveNineSlice(atlas, "ui_pill_voice_blue_idle", new NineSliceMargins(12, 7, 12, 8));
        _pillMasteryCream = ResolveNineSlice(atlas, "ui_pill_mastery_cream_idle", new NineSliceMargins(11, 6, 11, 6));
        _progressTrack = ResolveNineSlice(atlas, "ui_progress_bar_track", new NineSliceMargins(9, 3, 9, 3));
        _progressFillOrange = ResolveNineSlice(atlas, "ui_progress_fill_orange", new NineSliceMargins(6, 2, 6, 2));
        _progressFillGreen = ResolveNineSlice(atlas, "ui_progress_fill_green", new NineSliceMargins(6, 2, 6, 2));

        if (atlas.TryGetClip("map_isl03_bonfire", out var bonfireClip))
        {
            _bonfirePlayer.SetProfile(profile.ToToonRenderProfile());
            _bonfirePlayer.Play(bonfireClip);
            _hasBonfireClip = true;
        }
        else
        {
            _bonfirePlayer.Stop();
            _hasBonfireClip = false;
        }
    }

    private static ToonSprite ResolveSprite(ToonAtlas atlas, string id) =>
        atlas.TryGetRegion(id, out var idx) ? atlas.Sprite(idx) : default;

    private static NineSliceSprite ResolveNineSlice(ToonAtlas atlas, string id, NineSliceMargins margins) =>
        atlas.TryGetRegion(id, out var idx) ? new NineSliceSprite(atlas, idx, margins) : default;

    // ───────────────────────────── Camadas de Renderização ─────────────────────────────

    private void DrawOceanAndCaustics(GraphicsQualityProfile quality, float motion)
    {
        if (_bgOcean.IsAlive)
            _bgOcean.Draw(new Vector2(VirtualScreen.Width * 0.5f, VirtualScreen.Height * 0.5f), 1f, 0f, Color.White);

        // Reflexos suaves de luz solar na água (desligado em LOW para zero overdraw extra)
        if (!_causticsTile.IsAlive || quality.Level == GraphicsQualityLevel.Low || !Raylib.IsWindowReady())
            return;

        var drift = Time * 11f * motion;
        var passes = quality.Level >= GraphicsQualityLevel.High ? 2 : 1;
        Raylib.BeginBlendMode(BlendMode.Additive);
        for (var p = 0; p < passes; p++)
        {
            var alpha = (byte)(p == 0 ? 22 : 14);
            var tint = new Color((byte)255, (byte)255, (byte)255, alpha);
            var phaseX = ((drift * (p == 0 ? 1f : -0.65f)) % 256f + 256f) % 256f;
            var yBase = p == 0 ? 330f : 495f;
            var swayY = MathF.Sin(Time * (0.8f + p * 0.3f) * motion) * 6f;

            for (var x = -128f + phaseX; x < VirtualScreen.Width + 160f; x += 256f)
                _causticsTile.Draw(new Vector2(x, yBase + swayY), new Vector2(1.06f, 0.72f), 0f, tint);
        }

        Raylib.EndBlendMode();
    }

    private void DrawSeaTrailsAndFish(GraphicsQualityProfile quality, float motion)
    {
        // Trilhas tracejadas marítimas entre as ilhas usando o sprite real map_trail_dash_segment
        if (_trailDashSprite.IsAlive)
        {
            for (var t = 0; t < SeaTrails.Length; t++)
            {
                var trail = SeaTrails[t];
                var active = _worldUnlocked[trail.FromWorld - 1] && _worldUnlocked[trail.ToWorld - 1];
                var tint = active
                    ? new Color((byte)255, (byte)252, (byte)242, (byte)235)
                    : new Color((byte)228, (byte)240, (byte)246, (byte)160);

                for (var i = 0; i < trail.Steps; i++)
                {
                    var u = (i + 0.5f) / trail.Steps;
                    var pos = EvalCubicBezier(trail.P0, trail.P1, trail.P2, trail.P3, u);
                    var tan = EvalCubicBezierTangent(trail.P0, trail.P1, trail.P2, trail.P3, u);
                    var angleDeg = MathF.Atan2(tan.Y, tan.X) * (180f / MathF.PI);
                    var bob = MathF.Sin((Time * 1.9f + i * 0.7f + t) * motion) * 1.1f;
                    _trailDashSprite.Draw(new Vector2(pos.X, pos.Y + bob), new Vector2(0.82f, 1.05f), angleDeg, tint);
                }
            }
        }

        // Peixinhos pintados à mão nadando em águas rasas (reduzidos no perfil LOW)
        var maxFish = quality.Level == GraphicsQualityLevel.Low ? 2 : AmbientFish.Length;
        for (var i = 0; i < maxFish; i++)
        {
            var f = AmbientFish[i];
            var sprite = _fishSprites[f.Variant & 1];
            if (!sprite.IsAlive)
                continue;

            var phase = Time * f.Speed * (quality.VisualComfortModeActive ? 0f : MathF.Max(0.25f, motion)) + f.Phase;
            var x = f.Center.X + MathF.Cos(phase) * f.RadiusX;
            var y = f.Center.Y + MathF.Sin(phase * 1.5f) * f.RadiusY;
            var dx = -MathF.Sin(phase);
            // O peixe 0 (turquesa) olha p/ esquerda, o peixe 1 (laranja) olha p/ direita
            var mirror = (f.Variant == 0) ? (dx > 0f ? -1f : 1f) : (dx < 0f ? -1f : 1f);
            var tint = new Color((byte)255, (byte)255, (byte)255, (byte)215);
            sprite.Draw(new Vector2(x, y), new Vector2(mirror * f.Scale, f.Scale), MathF.Sin(phase * 2f) * 5f, tint);
        }
    }

    private void DrawIslandsAndSeaProps(GraphicsQualityProfile quality, float motion)
    {
        // Desenha de trás para frente (Ilhas 2 e 4 ao fundo; Ilhas 1, 3 e 5 à frente)
        DrawSingleIsland(1, quality, motion); // Ilha 2 — Floresta
        DrawSingleIsland(3, quality, motion); // Ilha 4 — Rio
        DrawSingleIsland(0, quality, motion); // Ilha 1 — Praia
        DrawSingleIsland(2, quality, motion); // Ilha 3 — Arraial
        DrawSingleIsland(4, quality, motion); // Ilha 5 — Folclore

        // Veleiro de madeira balançando nas ondas entre a Praia e o Arraial
        if (_sailboatSprite.IsAlive)
        {
            var sway = MathF.Sin(Time * 1.65f * motion);
            var boatPos = new Vector2(468f + sway * 3.5f, 496f + MathF.Cos(Time * 2.1f * motion) * 2.4f);
            _sailboatSprite.Draw(boatPos, 0.96f, sway * 3.2f, Color.White);
        }

        // Lalá voando com mapa enrolado dissipando o Borrão Cinzento durante desbloqueio de ilha
        if (_unlockRevealingWorldId is >= 1 and <= WorldCount && _lalaMistFlySprite.IsAlive)
        {
            var progress = 1f - (_unlockRevealTimer / 2.6f);
            var anchor = Layouts[_unlockRevealingWorldId - 1].IslandCenter;
            var flyX = anchor.X - 180f + (progress * 360f);
            var flyY = anchor.Y - 96f - (MathF.Sin(progress * MathF.PI) * 52f);
            var alpha = (byte)Math.Clamp((int)(MathF.Sin(progress * MathF.PI) * 255f), 0, 255);
            _lalaMistFlySprite.Draw(
                new Vector2(flyX, flyY),
                0.78f,
                quality.VisualComfortModeActive ? 0f : MathF.Sin(Time * 4f) * 4f,
                new Color((byte)255, (byte)255, (byte)255, alpha));
        }
    }

    private void DrawSingleIsland(int index, GraphicsQualityProfile quality, float motion)
    {
        var sprite = _islandSprites[index];
        if (!sprite.IsAlive)
            return;

        var layout = Layouts[index];
        var unlocked = _worldUnlocked[index];
        var hoverAmt = _islandHoverLerp[index];
        var bob = MathF.Sin((Time * 1.35f + index * 1.15f) * motion) * 1.8f;

        var scale = 1f + (unlocked ? hoverAmt * 0.032f : 0f);
        var yLift = unlocked ? -hoverAmt * 3.5f : 0f;

        // Animação elástica de emergência quando a ilha acabou de desbloquear
        var revealFogAlpha = 0f;
        if (_unlockRevealingWorldId == layout.WorldId && _unlockRevealTimer > 0f)
        {
            var p = 1f - (_unlockRevealTimer / 2.6f);
            var emerge = MathF.Min(1f, p * 1.6f);
            scale *= 0.88f + (0.12f * emerge) + (MathF.Sin(emerge * MathF.PI) * 0.05f);
            revealFogAlpha = MathF.Max(0f, 1f - p * 1.35f);
        }

        var pos = new Vector2(layout.IslandCenter.X, layout.IslandCenter.Y + bob + yLift);
        var tint = unlocked ? Color.White : LockedIslandTint;
        sprite.Draw(pos, scale, 0f, tint);

        // Sub-prop animado 1: Fogueira crepitante da Ilha 3 (Arraial Junino)
        if (layout.WorldId == 3 && _hasBonfireClip)
        {
            var flame = _bonfirePlayer.CurrentSprite;
            if (flame.IsAlive)
            {
                var bonfirePos = new Vector2(pos.X + 1.5f, pos.Y - 12.5f);
                flame.Draw(bonfirePos, 0.90f * scale, 0f, tint);
            }
        }

        // Nota: a roda d'água da Ilha 5 já está integrada na pintura limpa da ilha (map_island_05_folclore);
        // mantemos _waterwheelSprite carregado no atlas para fases/zooms sem sobrepor duas rodas no mapa.
        _ = _waterwheelSprite.IsAlive;

        // Borrão Cinzento suave sobre ilhas bloqueadas (ou se dissipando em nuvens no desbloqueio!)
        if (_fogBankSprite.IsAlive && (!unlocked || revealFogAlpha > 0.01f))
        {
            var baseAlpha = !unlocked ? (quality.Level == GraphicsQualityLevel.Low ? 112f : 138f) : (revealFogAlpha * 185f);
            var drift = MathF.Sin((Time * 0.7f + index * 2.1f) * motion) * 7f;
            var spread = !unlocked ? 0f : (1f - revealFogAlpha) * 95f;
            var fogTint = new Color((byte)236, (byte)242, (byte)248, (byte)Math.Clamp((int)baseAlpha, 0, 255));
            _fogBankSprite.Draw(new Vector2(pos.X - spread + drift, pos.Y + 6f), new Vector2(0.86f, 0.74f), 0f, fogTint);
            if (spread > 1f)
                _fogBankSprite.Draw(new Vector2(pos.X + spread - drift, pos.Y - 8f), new Vector2(-0.76f, 0.66f), 0f, fogTint);
        }
    }

    private bool DrawTopHud(ChildProfile profile)
    {
        // Moldura pergaminho superior 9-slice
        _topBarFrame.Draw(TopBarFrameRect, Color.White);

        // Medalhão circular do perfil sobreposto à borda esquerda do pergaminho (8 avatares PR-UI-04 ou reserva)
        if (!_avatarKit.DrawAvatar(profile.AvatarKey, TopAvatarCenter, 84f))
        {
            var avatarSprite = ResolveAvatarPortrait(profile.AvatarKey);
            if (avatarSprite.IsAlive)
                avatarSprite.Draw(TopAvatarCenter, 0.96f, 0f, Color.White);
        }

        // Nome da criança + título do nível pedagógico
        DrawDisplayLeft(profile.Name, new Vector2(110f, 19f), 24f, InkDarkBrown, extraBold: true);
        if (Raylib.IsWindowReady())
            Text.Draw(_cachedChildTitle, 110f, 49f, 15.5f, InkWarmBrown, bold: true);

        // Estrela dourada real + contador
        if (_starGoldSprite.IsAlive)
            _starGoldSprite.Draw(new Vector2(356f, 48f), 0.94f, 0f, Color.White);
        DrawDisplayLeft(_cachedStarsText, new Vector2(380f, 34f), 26f, InkDarkBrown, extraBold: true);

        // Ícone figurinhas real + contador
        if (_stickerCardsSprite.IsAlive)
            _stickerCardsSprite.Draw(new Vector2(462f, 48f), 0.92f, 0f, Color.White);
        DrawDisplayLeft(_cachedStickersText, new Vector2(490f, 36f), 22f, InkDarkBrown, extraBold: true);

        // 4 Botões superiores 9-slice com estado tátil (Álbum, Educador, Ajustes, Trocar Perfil)
        if (DrawNineSliceButton(BtnAlbumRect, _btnOrange, "Álbum", 22f, Color.White, OutlineOrange, withAlbumIcon: true))
        {
            Services.Sfx.Play(SfxId.PageTurn);
            Services.Scenes.Go(new StickerAlbumScene(Services));
            return true;
        }

        if (DrawNineSliceButton(BtnEducatorRect, _btnPurple, "Educador", 22f, Color.White, OutlinePurple))
        {
            Services.Sfx.Play(SfxId.Click);
            Services.Scenes.Push(new ParentalGateOverlay(Services, () =>
                Services.Scenes.Go(new EducatorPanelScene(Services))));
            return true;
        }

        if (DrawNineSliceButton(BtnSettingsRect, _btnBlue, "Ajustes", 22f, Color.White, OutlineBlue))
        {
            Services.Sfx.Play(SfxId.Click);
            Services.Scenes.Push(new ParentalGateOverlay(Services, () =>
                Services.Scenes.Go(new SettingsScene(Services))));
            return true;
        }

        if (DrawNineSliceButton(BtnSwitchProfileRect, _btnCream, "Trocar Perfil", 21f, InkDarkBrown, null))
        {
            Services.Sfx.Play(SfxId.Click);
            Services.Scenes.Go(new ProfileSelectScene(Services));
            return true;
        }

        return false;
    }

    private bool DrawIslandPlaques(ChildProfile profile, float motion)
    {
        int? nextHover = null;

        for (var i = 0; i < WorldCount; i++)
        {
            var layout = Layouts[i];
            var unlocked = _worldUnlocked[i];
            var progress = _worldProgress[i];
            var isSelected = unlocked && layout.WorldId == _selectedWorldId;

            var rect = layout.PlaqueRect;
            var hoverPlaque = Input.IsHover(rect);
            var hoverIsland = Input.IsHoverCircle(layout.IslandCenter, layout.HitRadius * 0.72f);
            var hovered = hoverPlaque || hoverIsland;
            if (hovered)
                nextHover = layout.WorldId;

            var lift = hovered && unlocked ? -3f : 0f;
            var drawRect = new Rectangle(rect.X, rect.Y + lift, rect.Width, rect.Height);
            var tint = hovered && unlocked ? HoverTint : Color.White;

            if (isSelected)
            {
                // Placa dourada festiva com bandeirinhas e flores (igual ao 3. Arraial Junino do mockup!)
                var activeRect = new Rectangle(drawRect.X - 4f, drawRect.Y - 4f, drawRect.Width + 8f, drawRect.Height + 6f);
                _plaqueActive.Draw(activeRect, tint);
                if (Raylib.IsWindowReady())
                {
                    Text.DrawDisplayCentered(
                        layout.NumberedTitle,
                        new Vector2(activeRect.X + activeRect.Width * 0.5f, activeRect.Y + activeRect.Height * 0.48f),
                        20f,
                        InkDarkBrown,
                        extraBold: true);
                }

                // Seta dourada saltitante apontando direto para a ilha ativa
                if (_arrowGoldDownSprite.IsAlive)
                {
                    var bounce = MathF.Sin(Time * 4.4f * motion) * 4.5f;
                    var arrowPos = new Vector2(activeRect.X + activeRect.Width * 0.5f, activeRect.Y + activeRect.Height + 13f + bounce);
                    _arrowGoldDownSprite.Draw(arrowPos, 0.94f, 0f, Color.White);
                }
            }
            else if (unlocked)
            {
                // Placa de madeira com cipós verdes + barra de progresso 9-slice real + estrela
                _plaqueUnlocked.Draw(drawRect, tint);
                if (Raylib.IsWindowReady())
                {
                    Text.DrawDisplayCentered(
                        layout.NumberedTitle,
                        new Vector2(drawRect.X + drawRect.Width * 0.5f, drawRect.Y + 26f),
                        18.5f,
                        InkDarkBrown,
                        extraBold: true);
                }

                var trackRect = new Rectangle(drawRect.X + 20f, drawRect.Y + 46f, drawRect.Width - 58f, 16f);
                DrawIllustratedProgressBar(trackRect, progress, layout.UseOrangeProgress);

                var starSprite = progress >= 0.55f ? _starGoldSprite : _starSilverSprite;
                if (starSprite.IsAlive)
                    starSprite.Draw(new Vector2(drawRect.X + drawRect.Width - 24f, drawRect.Y + 53f), 0.62f, 0f, Color.White);
            }
            else
            {
                // Placa de madeira desbotada + cadeado de pedra real + "Abre no Nível N"
                _plaqueLocked.Draw(drawRect, Color.White);
                if (_padlockSprite.IsAlive)
                    _padlockSprite.Draw(new Vector2(drawRect.X + 28f, drawRect.Y + drawRect.Height * 0.50f), 0.92f, 0f, Color.White);

                DrawDisplayLeft(layout.ShortTitle, new Vector2(drawRect.X + 48f, drawRect.Y + 14f), 19.5f, InkLockedTitle, extraBold: true);
                if (Raylib.IsWindowReady())
                    Text.Draw(_lockedLevelLabels[i], drawRect.X + 48f, drawRect.Y + 41f, 14.5f, InkLockedSub, bold: true);
            }

            if (Input.ClickedIn(rect) || Input.ClickedInCircle(layout.IslandCenter, layout.HitRadius * 0.72f))
            {
                if (!unlocked)
                {
                    var world = WorldCatalog.Get(layout.WorldId);
                    Services.Sfx.Play(SfxId.TryAgain);
                    _lockedMessageActive = true;
                    _mascotMessage = $"Continue brincando nas ilhas abertas para liberar {world.Name}!";
                    Services.Speech.Speak(_mascotMessage, interrupt: true);
                }
                else if (_selectedWorldId == layout.WorldId && !_lockedMessageActive)
                {
                    OpenIslandStageMap(layout.WorldId);
                    return true;
                }
                else
                {
                    SelectWorld(profile, layout.WorldId);
                }
            }
        }

        _hoveredWorldId = nextHover;
        return false;
    }

    private void DrawBottomParchmentPanel(ChildProfile profile, float motion)
    {
        var selectedTitle = Layouts[_selectedWorldId - 1].ShortTitle;

        // Folhas tropicais esquerda e direita saindo de trás do painel de corda
        var leafSway = MathF.Sin(Time * 1.4f * motion) * 2.2f;
        if (_leavesLeftSprite.IsAlive)
            _leavesLeftSprite.Draw(BottomLeavesLeftPos, 1f, -leafSway, Color.White);
        if (_leavesRightSprite.IsAlive)
            _leavesRightSprite.Draw(BottomLeavesRightPos, 1f, leafSway, Color.White);

        // Painel principal pergaminho com moldura de madeira e cordas (9-slice 100% real)
        _parchmentRopeFrame.Draw(BottomParchmentRect, Color.White);

        // Medalhão grande circular da Lalá (com leve pulso sincronizado ao envelope de fala 60 Hz!)
        var speechAmp = Services.Speech.IsSpeaking ? Services.Speech.CurrentSpeechAmplitude : 0f;
        var lalaScale = 1f + (speechAmp * 0.045f * MathF.Max(0.3f, motion));
        if (_lalaHudRingSprite.IsAlive)
            _lalaHudRingSprite.Draw(BottomLalaCenter, lalaScale, speechAmp * 1.8f, Color.White);

        // Botão redondo laranja de alto-falante (interativo!)
        var hoverSpeaker = Input.IsHoverCircle(BottomSpeakerCenter, 31f);
        var speakerPressed = hoverSpeaker && Input.Down;
        var speakerScale = speakerPressed ? 0.94f : (hoverSpeaker ? 1.06f : (1f + speechAmp * 0.06f));
        var speakerTint = !Services.Speech.Enabled
            ? new Color((byte)185, (byte)178, (byte)170, (byte)230)
            : (speakerPressed ? PressedTint : (hoverSpeaker ? HoverTint : Color.White));
        if (_speakerOrangeSprite.IsAlive)
            _speakerOrangeSprite.Draw(BottomSpeakerCenter, speakerScale, 0f, speakerTint);

        if (Input.ClickedInCircle(BottomSpeakerCenter, 31f))
        {
            Services.Sfx.Play(SfxId.Click);
            if (!Services.Speech.Enabled)
                Services.ToggleNarration();
            Services.Speech.Speak(_mascotMessage, interrupt: true);
        }

        // Título da ilha selecionada (coral-terracota igual ao mockup)
        DrawDisplayLeft(selectedTitle, new Vector2(312f, 578f), 27f, InkCoralHeading, extraBold: true);

        // Pílula interativa "Voz: ON" / "Voz: OFF" (9-slice azul real)
        var voiceLabel = Services.Speech.Enabled ? "Voz: ON" : "Voz: OFF";
        var voiceTint = Services.Speech.Enabled ? Color.White : new Color((byte)175, (byte)185, (byte)196, (byte)245);
        if (DrawNineSlicePill(BottomVoicePillRect, _pillVoiceBlue, voiceLabel, 15.5f, Color.White, OutlineBlue, voiceTint))
        {
            Services.Sfx.Play(SfxId.Click);
            Services.ToggleNarration();
        }

        // Pílula informativa "X% domínio" (9-slice creme real)
        _pillMasteryCream.Draw(BottomMasteryPillRect, Color.White);
        if (Raylib.IsWindowReady())
        {
            Text.DrawInRect(_cachedMasteryText, BottomMasteryPillRect, 15.5f, InkDarkBrown, bold: true);

            // Mensagem acolhedora da Lalá em tipografia Lexend de alto contraste (dislexia-friendly)
            Text.DrawWrapped(
                _mascotMessage,
                new Vector2(312f, 619f),
                524f,
                19.5f,
                InkBody,
                bold: false,
                lineSpacing: 1.24f);
        }

        // Botão gigante CTA verde chanfrado "Explorar Ilha!" (9-slice 100% real)
        if (DrawNineSliceButton(BottomExploreCtaRect, _btnGreenCta, "Explorar Ilha!", 29f, Color.White, OutlineGreen))
            OpenIslandStageMap(_selectedWorldId);
    }

    // ───────────────────────────── Widgets 9-Slice Puros (Zero Primitiva) ─────────────────────────────

    private bool DrawNineSliceButton(
        Rectangle rect,
        NineSliceSprite sprite,
        string label,
        float fontSize,
        Color textColor,
        Color? outlineColor,
        bool withAlbumIcon = false)
    {
        var hovered = Input.IsHover(rect);
        var pressed = hovered && Input.Down;
        var drawRect = pressed
            ? new Rectangle(rect.X, rect.Y + 2f, rect.Width, rect.Height)
            : hovered
                ? new Rectangle(rect.X - 2f, rect.Y - 2f, rect.Width + 4f, rect.Height + 4f)
                : rect;
        var tint = pressed ? PressedTint : (hovered ? HoverTint : Color.White);

        sprite.Draw(drawRect, tint);

        var centerY = drawRect.Y + (drawRect.Height * 0.49f);
        if (withAlbumIcon && _stickerCardsSprite.IsAlive)
        {
            _stickerCardsSprite.Draw(new Vector2(drawRect.X + 34f, centerY), 0.64f, 0f, Color.White);
            var textCenter = new Vector2(drawRect.X + (drawRect.Width * 0.59f), centerY);
            DrawDisplayCenteredWithOutline(label, textCenter, fontSize, textColor, outlineColor);
        }
        else
        {
            var textCenter = new Vector2(drawRect.X + (drawRect.Width * 0.5f), centerY);
            DrawDisplayCenteredWithOutline(label, textCenter, fontSize, textColor, outlineColor);
        }

        return Input.ClickedIn(rect);
    }

    private bool DrawNineSlicePill(
        Rectangle rect,
        NineSliceSprite sprite,
        string label,
        float fontSize,
        Color textColor,
        Color? outlineColor,
        Color baseTint)
    {
        var hovered = Input.IsHover(rect);
        var pressed = hovered && Input.Down;
        var drawRect = pressed ? new Rectangle(rect.X, rect.Y + 1f, rect.Width, rect.Height) : rect;
        var tint = pressed ? PressedTint : baseTint;

        sprite.Draw(drawRect, tint);
        var center = new Vector2(drawRect.X + (drawRect.Width * 0.5f), drawRect.Y + (drawRect.Height * 0.49f));
        DrawDisplayCenteredWithOutline(label, center, fontSize, textColor, outlineColor);
        return Input.ClickedIn(rect);
    }

    private void DrawIllustratedProgressBar(Rectangle trackRect, float progress, bool orange)
    {
        _progressTrack.Draw(trackRect, Color.White);
        var clamped = Math.Clamp(progress, 0f, 1f);
        if (clamped <= 0.01f)
            return;

        const float padX = 3f;
        const float padY = 2.5f;
        var maxFillW = MathF.Max(0f, trackRect.Width - (padX * 2f));
        var fillW = MathF.Max(14f, maxFillW * clamped);
        var fillRect = new Rectangle(trackRect.X + padX, trackRect.Y + padY, MathF.Min(maxFillW, fillW), trackRect.Height - (padY * 2f));
        var fillSprite = orange ? _progressFillOrange : _progressFillGreen;
        fillSprite.Draw(fillRect, Color.White);
    }

    // ───────────────────────────── Tipografia & Navegação ─────────────────────────────

    private static void DrawDisplayLeft(string text, Vector2 pos, float size, Color color, bool extraBold)
    {
        if (!Raylib.IsWindowReady() || string.IsNullOrEmpty(text))
            return;

        var font = extraBold ? Fonts.Display : Fonts.DisplaySemi;
        Raylib.DrawTextEx(font, text, pos, size, size * 0.03f, color);
    }

    private static void DrawDisplayCenteredWithOutline(string text, Vector2 center, float size, Color color, Color? outlineColor)
    {
        if (!Raylib.IsWindowReady() || string.IsNullOrEmpty(text))
            return;

        var font = Fonts.Display;
        var spacing = size * 0.035f;
        var m = Raylib.MeasureTextEx(font, text, size, spacing);
        var origin = new Vector2(center.X - (m.X * 0.5f), center.Y - (m.Y * 0.5f));

        if (outlineColor is { } oc)
        {
            var d = MathF.Max(1.2f, size * 0.06f);
            Raylib.DrawTextEx(font, text, new Vector2(origin.X - d, origin.Y), size, spacing, oc);
            Raylib.DrawTextEx(font, text, new Vector2(origin.X + d, origin.Y), size, spacing, oc);
            Raylib.DrawTextEx(font, text, new Vector2(origin.X, origin.Y - d), size, spacing, oc);
            Raylib.DrawTextEx(font, text, new Vector2(origin.X, origin.Y + d), size, spacing, oc);
            Raylib.DrawTextEx(font, text, new Vector2(origin.X, origin.Y + d * 1.4f), size, spacing, oc);
        }

        Raylib.DrawTextEx(font, text, origin, size, spacing, color);
    }

    private ToonSprite ResolveAvatarPortrait(string? avatarKey)
    {
        if (!string.IsNullOrEmpty(avatarKey))
        {
            if (avatarKey.Contains("bia", StringComparison.OrdinalIgnoreCase) && _portraitBiaSprite.IsAlive)
                return _portraitBiaSprite;
            if (avatarKey.Contains("tucano", StringComparison.OrdinalIgnoreCase) && _portraitTicoSprite.IsAlive)
                return _portraitTicoSprite;
            if (avatarKey.Contains("arara", StringComparison.OrdinalIgnoreCase) && _portraitLucasSprite.IsAlive)
                return _portraitLucasSprite;
        }

        return _portraitLucasSprite.IsAlive ? _portraitLucasSprite : _portraitLalaSprite;
    }

    private void HandleKeyboardNavigation()
    {
        if (_profile is null || UI.KeyboardFocusNav.IsKeyboardMode)
            return;

        if (Input.KeyPressed(KeyboardKey.Right) || Input.KeyPressed(KeyboardKey.D))
        {
            for (var step = 1; step <= WorldCount; step++)
            {
                var candidate = ((_selectedWorldId - 1 + step) % WorldCount) + 1;
                if (_worldUnlocked[candidate - 1])
                {
                    SelectWorld(_profile, candidate);
                    break;
                }
            }
        }
        else if (Input.KeyPressed(KeyboardKey.Left) || Input.KeyPressed(KeyboardKey.A))
        {
            for (var step = 1; step <= WorldCount; step++)
            {
                var candidate = ((_selectedWorldId - 1 - step + WorldCount) % WorldCount) + 1;
                if (_worldUnlocked[candidate - 1])
                {
                    SelectWorld(_profile, candidate);
                    break;
                }
            }
        }
        else if (Input.KeyPressed(KeyboardKey.Enter) || Input.KeyPressed(KeyboardKey.Space))
        {
            if (_worldUnlocked[_selectedWorldId - 1])
                OpenIslandStageMap(_selectedWorldId);
        }
    }

    private void SelectWorld(ChildProfile profile, int worldId)
    {
        var world = WorldCatalog.Get(worldId);
        Services.Sfx.Play(SfxId.Click);
        _selectedWorldId = worldId;
        _lockedMessageActive = false;
        _mascotMessage = world.Welcome;
        Services.Sfx.SetMusicTheme(world.Theme);
        UpdateCachedMastery(profile, worldId);
        Particles.BurstSparkles(Layouts[worldId - 1].IslandCenter, Theme.Yellow, 14, 110f);
        Services.Speech.Speak(world.Welcome, interrupt: true);
    }

    private void RefreshProfileMetrics(ChildProfile profile)
    {
        for (var i = 0; i < WorldCount; i++)
        {
            var wid = i + 1;
            _worldUnlocked[i] = Services.App.Learning.IsWorldUnlocked(profile, wid);
            _worldProgress[i] = (float)Math.Clamp(Services.App.Learning.WorldProgress(profile, wid), 0.0, 1.0);
        }

        if (_cachedStars != profile.Stars)
        {
            _cachedStars = profile.Stars;
            _cachedStarsText = profile.Stars.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        if (_cachedStickers != profile.Stickers.Count)
        {
            _cachedStickers = profile.Stickers.Count;
            _cachedStickersText = $"{profile.Stickers.Count}/{StickerCatalog.All.Count} fig.";
        }

        if (_cachedReadingLevel != profile.Level)
        {
            _cachedReadingLevel = profile.Level;
            _cachedChildTitle = profile.Level.ChildTitle();
        }
    }

    private void UpdateCachedMastery(ChildProfile profile, int worldId)
    {
        var pct = (int)Math.Round(Services.App.Learning.WorldProgress(profile, worldId) * 100.0);
        if (_cachedMasteryPct != pct)
        {
            _cachedMasteryPct = pct;
            _cachedMasteryText = $"{pct}% domínio";
        }
    }

    private void OpenIslandStageMap(int worldId)
    {
        Services.Sfx.Play(SfxId.Sparkle);
        var world = WorldCatalog.Get(worldId);
        LoadingTransitionScene.Go(
            Services,
            () => new IslandMapScene(Services, worldId),
            world.Theme,
            $"Chegando em {world.Name}...",
            $"world_{world.Id}");
    }

    private static Vector2 EvalCubicBezier(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
    {
        var u = 1f - t;
        var uu = u * u;
        var tt = t * t;
        return (uu * u * p0) + (3f * uu * t * p1) + (3f * u * tt * p2) + (tt * t * p3);
    }

    private static Vector2 EvalCubicBezierTangent(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
    {
        var u = 1f - t;
        return (3f * u * u * (p1 - p0)) + (6f * u * t * (p2 - p1)) + (3f * t * t * (p3 - p2));
    }

    private readonly record struct IslandLayout(
        int WorldId,
        Vector2 IslandCenter,
        Rectangle PlaqueRect,
        float HitRadius,
        bool UseOrangeProgress,
        string NumberedTitle,
        string ShortTitle);

    private readonly record struct TrailCurve(
        Vector2 P0,
        Vector2 P1,
        Vector2 P2,
        Vector2 P3,
        int Steps,
        int FromWorld,
        int ToWorld);

    private readonly record struct FishTrack(
        Vector2 Center,
        float RadiusX,
        float RadiusY,
        float Speed,
        float Phase,
        float Scale,
        int Variant);
}
