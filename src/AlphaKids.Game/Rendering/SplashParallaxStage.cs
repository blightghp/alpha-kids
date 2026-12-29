using System.Numerics;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Simulation;
using AlphaKids.Domain.Toon;
using AlphaKids.Game.Art;
using AlphaKids.Game.Core;
using AlphaKids.Game.Toon;
using Raylib_cs;

namespace AlphaKids.Game.Rendering;

/// <summary>
/// Palco animado em <b>4 camadas Parallax</b> para a Tela Inicial (<c>PR-PAISAGEM-1…6</c>, Micro-Fase B.1 / T-GDD §2.1):
/// <list type="number">
///   <item><b>Camada 1 — Fundo (<c>0.08×</c>, Z 10):</b> Céu crepuscular/dourado, disco solar/lunar, nuvens e horizonte.</item>
///   <item><b>Camada 2 — Meio-Fundo (<c>0.25×</c>, Z 120):</b> Promontório + Farol das Vogais + veleiros (ou marcos das ilhas 2–6).</item>
///   <item><b>Camada 3 — Plano Médio (<c>0.55×</c>, Z 220):</b> Ondas em loop (shader/CPU), píer de madeira, bote e caranguejo (ou ilhas 2–6).</item>
///   <item><b>Camada 4 — Primeiro Plano &amp; FX (<c>1.00×</c>, Z 640):</b> Coqueiros ao vento, Tico na placa (ou anfitrião),
///         notas musicais/vogais do atlas <c>splash_fx</c> e partículas de brisa guiadas por <see cref="FlowField2D"/>.</item>
///   <item><b>Iluminação Focal (Z 710):</b> Feixe pulsante escalável do farol (<c>LOW..MUITO ALTO</c>) / luz do bioma.</item>
/// </list>
/// Na Ilha 1, com o atlas <c>splash_ilha1</c> ligado, as mesmas faixas desenham a arte pintada
/// (<c>SplashParallaxStage.PraiaIllustrated.cs</c>); nas Ilhas 2–5, com os atlas <c>splash_ilhaN</c> e a disposição
/// deles (<c>SplashParallaxStage.IslandsIllustrated.cs</c>). Sem a arte, e na Ilha 6, vale o desenho procedural.
/// Zero alocações no heap por quadro em <see cref="Update"/> e <see cref="EnqueueWorldLayers"/>; 100% seguro em modo headless.
/// </summary>
public sealed partial class SplashParallaxStage : IDisposable
{
    public const int MaxFloatingNotes = 10;
    public const int MaxBreezeParticles = 96;

    private readonly SplashAtmosphereShaders _shaders = new();
    private readonly FlowField2D _flowField = new(VirtualScreen.Width, VirtualScreen.Height);
    private readonly FlipbookPlayer _sparklePlayer = new();

    // Arrays SoA pré-alocados (0 B/quadro no Update e no Draw)
    private readonly float[] _noteX = new float[MaxFloatingNotes];
    private readonly float[] _noteY = new float[MaxFloatingNotes];
    private readonly float[] _noteVx = new float[MaxFloatingNotes];
    private readonly float[] _noteVy = new float[MaxFloatingNotes];
    private readonly float[] _notePhase = new float[MaxFloatingNotes];
    private readonly int[] _noteKind = new int[MaxFloatingNotes]; // 0 = eighth, 1 = beamed, 2 = glyph medallion
    private readonly int[] _noteGlyphIdx = new int[MaxFloatingNotes];

    private readonly float[] _breezeX = new float[MaxBreezeParticles];
    private readonly float[] _breezeY = new float[MaxBreezeParticles];
    private readonly float[] _breezeSpeed = new float[MaxBreezeParticles];
    private readonly float[] _breezeSize = new float[MaxBreezeParticles];
    private readonly float[] _breezePhase = new float[MaxBreezeParticles];

    private SplashWallpaperSpec _spec = SplashWallpaperCatalog.ForId(SplashWallpaperId.Ilha1Praia);
    private float _parallaxBaseX;
    private float _parallaxBaseY;
    private float _hostCheerTimer;

    // Tico texturizado na placa do cenário vetorial (na arte pintada ele já faz parte da camada 4)
    private const float TicoSignHeight = 130f;
    private static readonly Vector2 TicoSignFeet = new(1070f, 557f);
    private TicoHostActor? _tico;
    private bool _ticoTried;
    private int _activeBreezeCount = 32;
    private bool _atlasLoaded; // splash_fx ligado; lido também pelos biomas procedurais
    private bool _disposed;
    private GraphicsQualityLevel _lastSparkleLevel = (GraphicsQualityLevel)(-1);
    private bool _lastSparkleComfort;

    // Ligação de atlas: só recarrega quando mudam o wallpaper, o tier ou a escala de atlas, ou quando um atlas ligado é
    // descarregado/substituído. Falha de carga fica travada (referência nula) até a chave mudar.
    private bool _atlasBound;
    private SplashWallpaperId _boundWallpaper;
    private GraphicsQualityLevel _boundLevel;
    private float _boundAtlasScale;
    private ToonAtlas? _fxAtlas;
    private ToonAtlas? _praiaAtlas;
    private ToonAtlas? _rigAtlas;
    private ToonAtlas? _worldMapAtlas;

    // Zonas informadas em Configure (valem no desenho procedural) e semente usada para refazer os agentes
    private Rectangle[] _uiExclusions = [];
    private int _seed;
    private bool _paintedExclusions;
    private bool _guideExclusion;
    private bool _hostExclusion;

    // Delegates pré-alocados para o ToonStage (0 B/quadro!)
    private GraphicsQualityProfile _frameProfile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.Medium);
    private GameServices? _frameServices;
    private float _frameTime;
    private readonly Action _drawLayer1;
    private readonly Action _drawLayer2;
    private readonly Action _drawLayer3;
    private readonly Action _drawLayer4;
    private readonly Action _drawFocalLight;
    private readonly Action _drawPostFx;

    public SplashParallaxStage()
    {
        // Cada faixa escolhe, ao desenhar, entre a arte pintada da Ilha 1 e o desenho procedural
        _drawLayer1 = DrawSkyBand;
        _drawLayer2 = DrawMidBackgroundBand;
        _drawLayer3 = DrawMidgroundBand;
        _drawLayer4 = DrawForegroundBand;
        _drawFocalLight = DrawFocalLightBand;
        _drawPostFx = DrawPostFxBand;
        Configure(SplashWallpaperId.Ilha1Praia, DefaultSplashExclusions());
    }

    public SplashWallpaperSpec CurrentSpec => _spec;
    public FlowField2D FlowField => _flowField;
    public SplashAtmosphereShaders Shaders => _shaders;
    public int ActiveBreezeParticleCount => _activeBreezeCount;
    public bool IsSplashFxAtlasLoaded => _fxAtlas is { IsDisposed: false };

    /// <summary>Verdadeiro quando o wallpaper ativo (Ilhas 1–5) é desenhado com a arte pintada.</summary>
    public bool IsIllustratedActive => IsPaintedPraia || IsPaintedIsland;

    private bool IsPaintedPraia => _spec.Id == SplashWallpaperId.Ilha1Praia && _praiaAtlas is { IsDisposed: false };

    /// <summary>Desenho extra no fim da faixa de primeiro plano (Z 640), só no caminho ilustrado (ex.: a Lalá no poleiro).</summary>
    public Action? ForegroundOverlay { get; set; }

    /// <summary>Posição em coordenadas virtuais do anfitrião clicável em primeiro plano (ex.: Tico na placa).</summary>
    public Vector2 HostClickAnchor => TryPaintedHostAnchor(out var painted) ? painted : _spec.Id switch
    {
        // Na arte pintada o Tico faz parte da camada 4, um pouco à direita e acima do desenho procedural
        SplashWallpaperId.Ilha1Praia when IsIllustratedActive => new Vector2(1120f + (_parallaxBaseX * SplashWallpaperCatalog.Layer4ForegroundFactor), 470f),
        SplashWallpaperId.Ilha1Praia => new Vector2(1070f + (_parallaxBaseX * SplashWallpaperCatalog.Layer4ForegroundFactor), 515f),
        SplashWallpaperId.Ilha2Floresta => new Vector2(248f + (_parallaxBaseX * SplashWallpaperCatalog.Layer4ForegroundFactor), 558f),
        SplashWallpaperId.Ilha3Arraial => new Vector2(1030f + (_parallaxBaseX * SplashWallpaperCatalog.Layer4ForegroundFactor), 535f),
        SplashWallpaperId.Ilha4Rio => new Vector2(760f + (_parallaxBaseX * SplashWallpaperCatalog.Layer3MidgroundFactor), 510f),
        SplashWallpaperId.Ilha5Folclore => new Vector2(280f + (_parallaxBaseX * SplashWallpaperCatalog.Layer4ForegroundFactor), 520f),
        _ => new Vector2(365f + (_parallaxBaseX * SplashWallpaperCatalog.Layer4ForegroundFactor), 520f),
    };

    /// <summary>Zonas de exclusão padrão da Tela Inicial (Logo, Subtítulo, JOGAR!, Barra Secundária, Topo e Anfitrião).</summary>
    public static Rectangle[] DefaultSplashExclusions() =>
    [
        new(304f, 88f, 672f, 276f),   // Hero Logo + Cartão Subtítulo Zona A
        new(304f, 356f, 672f, 196f),  // Botão JOGAR! (>= 96 px) + linha secundária
        new(12f, 12f, 1256f, 64f),    // Barra superior de controles
        new(1000f, 448f, 155f, 175f), // Tico Tucano na placa de madeira (Ilha 1)
    ];

    /// <summary>
    /// Zonas de exclusão de cada wallpaper: a Ilha 1 reserva também o Tico pintado, a Lalá no poleiro e o farol. Essas
    /// zonas são da arte pintada: o palco só as aplica enquanto ela é desenhada (no procedural valem as de
    /// <see cref="Configure"/>).
    /// </summary>
    public static Rectangle[] ExclusionsFor(SplashWallpaperId id) =>
        id != SplashWallpaperId.Ilha1Praia
            ? DefaultSplashExclusions()
            :
            [
                new(304f, 88f, 672f, 276f),    // Hero Logo + Cartão Subtítulo Zona A
                new(304f, 356f, 672f, 196f),   // Botão JOGAR! + linha secundária
                new(12f, 12f, 1256f, 64f),     // Barra superior de controles
                new(1030f, 385f, 200f, 315f),  // Tico Tucano e a placa (camada 4)
                new(80f, 320f, 220f, 360f),    // Lalá no poleiro
                new(230f, 70f, 75f, 240f),     // Farol das Vogais
            ];

    /// <summary>Configura o wallpaper ativo (Ilha 1..6), reconstrói o <see cref="FlowField2D"/> e semeia os agentes SoA.</summary>
    public void Configure(SplashWallpaperId id, ReadOnlySpan<Rectangle> uiExclusions, int seed = 101)
    {
        _spec = SplashWallpaperCatalog.ForId(id);
        _uiExclusions = uiExclusions.ToArray();
        _seed = seed;
        _paintedExclusions = false; // reavaliado em EnsureSplashAtlasLoaded, quando se sabe se há arte pintada
        _guideExclusion = false;
        _hostExclusion = false;
        SeedFlowAgents(_uiExclusions);
    }

    // Troca as zonas só quando o desenho passa de pintado a procedural (ou o contrário); parado é uma comparação (0 B)
    private void SyncExclusionZones()
    {
        var painted = IsIllustratedActive;
        var guide = painted && TexturedGuideAvailable;
        var host = painted && ShowsAnimatedIslandHost;
        if (painted == _paintedExclusions && guide == _guideExclusion && host == _hostExclusion)
            return;

        _paintedExclusions = painted;
        _guideExclusion = guide;
        _hostExclusion = host;
        SeedFlowAgents(!painted ? _uiExclusions : IsPaintedIsland ? PaintedIslandExclusions() : ExclusionsFor(_spec.Id));
    }

    private void SeedFlowAgents(ReadOnlySpan<Rectangle> exclusions)
    {
        _flowField.ResetCostField();
        for (var i = 0; i < exclusions.Length; i++)
        {
            var r = exclusions[i];
            _flowField.AddExclusionRect(r.X, r.Y, r.Width, r.Height, cost: 255);
        }

        // Direciona o fluxo suave da brisa da esquerda para a direita desviando do centro legível
        _flowField.Rebuild(new Vector2(1240f, 280f), new Vector2(0.82f, -0.14f));

        var rng = new Random(_seed + ((int)_spec.Id * 37));
        for (var i = 0; i < MaxFloatingNotes; i++)
        {
            PlaceOutsideExclusions(rng, out var x, out var y, preferUpperSky: i < 5);
            _noteX[i] = x;
            _noteY[i] = y;
            _noteVx[i] = 20f + ((float)rng.NextDouble() * 14f);
            _noteVy[i] = ((float)rng.NextDouble() - 0.5f) * 8f;
            _notePhase[i] = (float)rng.NextDouble() * MathF.Tau;
            _noteKind[i] = i % 2 == 0 ? 2 : (i % 4 == 1 ? 0 : 1);
            _noteGlyphIdx[i] = i % Math.Max(1, _spec.FloatingGlyphs.Count);
        }

        for (var i = 0; i < MaxBreezeParticles; i++)
        {
            PlaceOutsideExclusions(rng, out var x, out var y, preferUpperSky: false);
            _breezeX[i] = x;
            _breezeY[i] = y;
            _breezeSpeed[i] = 24f + ((float)rng.NextDouble() * 34f);
            _breezeSize[i] = 2.0f + ((float)rng.NextDouble() * 3.2f);
            _breezePhase[i] = (float)rng.NextDouble() * MathF.Tau;
        }
    }

    public void TriggerHostCheer()
    {
        _hostCheerTimer = 2.1f;
        if (ShowsTexturedHost)
            _tico?.Talk();
        if (ShowsAnimatedIslandHost)
            _islandSplashHost?.React();
    }

    /// <summary>Verdadeiro quando o anfitrião da placa é o Tico texturizado (cenário vetorial da Ilha 1).</summary>
    public bool ShowsTexturedHost =>
        _spec.Id == SplashWallpaperId.Ilha1Praia && !IsPaintedPraia && _tico is { IsDrawable: true };

    internal TicoHostActor? TexturedHost => _tico;

    /// <summary>Toque no corpo do anfitrião texturizado (Tico ou anfitriões das Ilhas 2–5).</summary>
    public bool HitsTexturedHost(Vector2 point) =>
        (ShowsTexturedHost && _tico!.HitTest(point))
        || (ShowsAnimatedIslandHost && _islandSplashHost!.HitTest(point));

    /// <summary>
    /// Garante os atlas do wallpaper ativo via <see cref="ToonAtlasPreloadCoordinator"/>: <c>splash_fx</c> e, nas Ilhas 1–5
    /// com arte, o contexto de cena <c>splash_ilhaN</c> com <c>splash_fx</c>, <c>lala_rig</c> e <c>world_map</c>
    /// (9-slices da UI) como companheiros. Só uma ilha pintada fica residente. Pode ser chamado todo quadro (0 B): só
    /// carrega de novo quando a ligação deixa de valer.
    /// </summary>
    public void EnsureSplashAtlasLoaded(GameServices services, GraphicsQualityProfile profile)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(profile);
        if (_disposed)
            return;

        if (!IsAtlasBindingCurrent(services.ToonAtlases, profile))
            BindAtlases(services, profile);

        EnsureTexturedHost(services, profile);
        EnsureAnimatedIslandHost(services, profile);
        SyncExclusionZones();
    }

    // Criado uma vez, e só quando o cenário vetorial aparece; a primeira pose já carrega o atlas dele
    private void EnsureTexturedHost(GameServices services, GraphicsQualityProfile profile)
    {
        if (_ticoTried || _spec.Id != SplashWallpaperId.Ilha1Praia || IsPaintedPraia)
            return;

        _ticoTried = true;
        _tico = TicoHostActor.TryCreate(services);
        if (_tico is not null)
            _tico.Facing = -1; // de frente para o título, como o tucano vetorial

        UpdateTexturedHost(0f, profile);
    }

    private void UpdateTexturedHost(float dt, GraphicsQualityProfile profile)
    {
        if (_tico is null || _spec.Id != SplashWallpaperId.Ilha1Praia || IsPaintedPraia)
            return;

        var layer = SplashWallpaperCatalog.Layer4ForegroundFactor;
        var feet = new Vector2(
            TicoSignFeet.X + (_parallaxBaseX * layer),
            TicoSignFeet.Y + (_parallaxBaseY * layer));
        _tico.Update(dt, feet, TicoSignHeight, profile);
    }

    private bool IsAtlasBindingCurrent(ToonAtlasLibrary library, GraphicsQualityProfile profile) =>
        _atlasBound
        && _boundWallpaper == _spec.Id
        && _boundLevel == profile.Level
        && MathF.Abs(_boundAtlasScale - profile.ToonAtlasScale) < 0.01f
        && IsStillResident(library, SplashWallpaperCatalog.SplashFxAtlasContext, _fxAtlas)
        && IsStillResident(library, PraiaAtlasContext, _praiaAtlas)
        && IsStillResident(library, _islandContext ?? string.Empty, _islandAtlas)
        && IsStillResident(library, LogoAtlasContext, _logoAtlas)
        && IsStillResident(library, LalaRigAtlasContext, _rigAtlas)
        && IsStillResident(library, ToonAtlasPreloadCoordinator.WorldMapContext, _worldMapAtlas);

    // Referência nula é falha travada (ou contexto não usado); um atlas ligado precisa continuar o mesmo e residente
    private static bool IsStillResident(ToonAtlasLibrary library, string context, ToonAtlas? bound) =>
        bound is null || (library.TryGetAtlas(context, out var current) && ReferenceEquals(current, bound));

    private static ToonAtlas? ResidentAtlas(ToonAtlasLibrary library, string context) =>
        library.TryGetAtlas(context, out var atlas) ? atlas : null;

    private void BindAtlases(GameServices services, GraphicsQualityProfile profile)
    {
        var library = services.ToonAtlases;
        var renderScale = profile.WorldRenderScale;
        _atlasBound = true;
        _boundWallpaper = _spec.Id;
        _boundLevel = profile.Level;
        _boundAtlasScale = profile.ToonAtlasScale;

        // O contexto ativado é o da cena (despeja conforme o tier); os companheiros entram por Load, que não despeja
        UnloadOtherPaintedIslands(library, _spec.Id == SplashWallpaperId.Ilha1Praia ? PraiaAtlasContext : PaintedContextFor(_spec.Id));
        var praia = _spec.Id == SplashWallpaperId.Ilha1Praia
            && services.AtlasPreload.ActivateContext(PraiaAtlasContext, profile, renderScale).IsLoaded;
        var island = TryBindPaintedIsland(services, profile, renderScale);
        if (!island)
        {
            _islandAtlas = null;
            _islandSprites = [];
        }

        var painted = praia || island;
        if (painted)
        {
            var toon = profile.ToToonRenderProfile();
            library.Load(SplashWallpaperCatalog.SplashFxAtlasContext, toon, renderScale);
            library.Load(LalaRigAtlasContext, toon, renderScale);
            library.Load(ToonAtlasPreloadCoordinator.WorldMapContext, toon, renderScale);
        }
        else
        {
            services.AtlasPreload.ActivateContext(SplashWallpaperCatalog.SplashFxAtlasContext, profile, renderScale);
        }

        _fxAtlas = ResidentAtlas(library, SplashWallpaperCatalog.SplashFxAtlasContext);
        _atlasLoaded = _fxAtlas is not null;
        _praiaAtlas = praia ? ResidentAtlas(library, PraiaAtlasContext) : null;
        _rigAtlas = painted ? ResidentAtlas(library, LalaRigAtlasContext) : null;
        _worldMapAtlas = painted ? ResidentAtlas(library, ToonAtlasPreloadCoordinator.WorldMapContext) : null;
        BindPraiaSprites();
        BindLogo(services, profile, renderScale);

        if (_fxAtlas is not null && _fxAtlas.TryGetClip("vfx_breeze_sparkle", out var clip))
            _sparklePlayer.Play(clip);
        else
            _sparklePlayer.Stop();
    }

    /// <summary>Avança parallax, notas musicais/vogais guiadas pelo <see cref="FlowField2D"/> e partículas de brisa (0 B/quadro).</summary>
    public void Update(float dt, float elapsedTime, Vector2 pointerVirtual, GraphicsQualityProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var clampedDt = Math.Clamp(dt, 0f, 0.05f);
        var amp = Math.Clamp(profile.MotionAmplitude, 0f, 1f);

        if (_hostCheerTimer > 0f)
            _hostCheerTimer = MathF.Max(0f, _hostCheerTimer - clampedDt);

        if (_lastSparkleLevel != profile.Level || _lastSparkleComfort != profile.VisualComfortModeActive)
        {
            _lastSparkleLevel = profile.Level;
            _lastSparkleComfort = profile.VisualComfortModeActive;
            _sparklePlayer.SetProfile(profile.ToToonRenderProfile());
        }

        _sparklePlayer.Update(profile.VisualComfortModeActive ? 0f : clampedDt);

        // Parallax suave: resposta sutil ao ponteiro (atenuada no Modo Conforto) e respiração contínua (parada nele)
        var breath = profile.VisualComfortModeActive ? 0f : 1f;
        var pointerNormX = Math.Clamp((pointerVirtual.X - 640f) / 640f, -1f, 1f);
        var pointerNormY = Math.Clamp((pointerVirtual.Y - 360f) / 360f, -1f, 1f);
        var targetX = ((MathF.Sin(elapsedTime * 0.34f) * 14f * breath) - (pointerNormX * 18f)) * amp;
        var targetY = ((MathF.Cos(elapsedTime * 0.28f) * 4f * breath) - (pointerNormY * 6f)) * amp;
        var lerp = Math.Clamp(clampedDt * 3.5f, 0f, 1f);
        _parallaxBaseX += (targetX - _parallaxBaseX) * lerp;
        _parallaxBaseY += (targetY - _parallaxBaseY) * lerp;
        UpdateTexturedHost(clampedDt, profile);
        UpdateAnimatedIslandHost(clampedDt, profile);

        // Teto de partículas escalado pelos 4 perfis (respeitando estritamente profile.MaxParticles)
        var targetBreeze = profile.Level switch
        {
            GraphicsQualityLevel.Low => 14,
            GraphicsQualityLevel.Medium => 36,
            GraphicsQualityLevel.High => 64,
            _ => MaxBreezeParticles,
        };
        _activeBreezeCount = Math.Min(targetBreeze, Math.Min(MaxBreezeParticles, Math.Max(8, profile.MaxParticles / 2)));

        var speedScale = profile.VisualComfortModeActive ? 0f : Math.Max(0.28f, amp); // Conforto: notas paradas

        // Atualiza notas musicais e vogais flutuantes desviando dos botões via FlowField2D (O(1), 0 B GC!)
        for (var i = 0; i < MaxFloatingNotes; i++)
        {
            var flow = _flowField.SampleDirection(_noteX[i], _noteY[i]);
            var desiredVx = (flow.X * 30f) + 8f;
            var desiredVy = (flow.Y * 26f) + (MathF.Sin((elapsedTime * 1.9f) + _notePhase[i]) * 10f);

            // Repulsão imediata caso a nota encoste em uma zona protegida (botões / logo)
            if (_flowField.IsInsideExclusionZone(_noteX[i], _noteY[i]))
            {
                desiredVx = flow.X * 85f;
                desiredVy = flow.Y * 85f;
            }

            _noteVx[i] += (desiredVx - _noteVx[i]) * Math.Clamp(clampedDt * 3.2f, 0f, 1f);
            _noteVy[i] += (desiredVy - _noteVy[i]) * Math.Clamp(clampedDt * 3.2f, 0f, 1f);
            _noteX[i] += _noteVx[i] * clampedDt * speedScale;
            _noteY[i] += _noteVy[i] * clampedDt * speedScale;

            if (_noteX[i] > VirtualScreen.Width + 46f)
            {
                _noteX[i] = -36f;
                _noteY[i] = 110f + ((i * 53f) % 420f);
            }
            else if (_noteX[i] < -48f)
            {
                _noteX[i] = VirtualScreen.Width + 32f;
            }

            if (_noteY[i] < 78f)
            {
                _noteY[i] = 78f;
                _noteVy[i] = MathF.Abs(_noteVy[i]) * 0.5f;
            }
            else if (_noteY[i] > 615f)
            {
                _noteY[i] = 615f;
                _noteVy[i] = -MathF.Abs(_noteVy[i]) * 0.5f;
            }
        }

        // Atualiza partículas douradas de brisa e luz desviando da Zona A e dos botões
        for (var i = 0; i < _activeBreezeCount; i++)
        {
            var flow = _flowField.SampleDirection(_breezeX[i], _breezeY[i]);
            var mult = _flowField.IsInsideExclusionZone(_breezeX[i], _breezeY[i]) ? 2.4f : 1.0f;
            var spd = _breezeSpeed[i] * speedScale * mult;
            _breezeX[i] += ((flow.X * spd) + (10f * speedScale)) * clampedDt;
            _breezeY[i] += ((flow.Y * spd) + (MathF.Sin((elapsedTime * 2.4f) + _breezePhase[i]) * 8f * speedScale)) * clampedDt;

            if (_breezeX[i] > VirtualScreen.Width + 16f)
            {
                _breezeX[i] = -12f;
                _breezeY[i] = 86f + ((i * 37f) % 580f);
            }
            else if (_breezeX[i] < -18f)
            {
                _breezeX[i] = VirtualScreen.Width + 10f;
            }

            if (_breezeY[i] < 68f) _breezeY[i] = 640f;
            else if (_breezeY[i] > 685f) _breezeY[i] = 84f;
        }
    }

    /// <summary>
    /// Enfileira as 4 camadas parallax + iluminação focal + Pass 3.5 opcional nas faixas canônicas
    /// do <see cref="ToonStage"/> (<c>Z 0..799</c>), estritamente 0 B alocados por quadro.
    /// </summary>
    public void EnqueueWorldLayers(ToonStage stage, GameServices services, GraphicsQualityProfile profile, float elapsedTime)
    {
        ArgumentNullException.ThrowIfNull(stage);
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(profile);

        EnsureSplashAtlasLoaded(services, profile);
        _frameServices = services;
        _frameProfile = profile;
        _frameTime = profile.VisualComfortModeActive ? 0f : elapsedTime; // Conforto: cenário parado

        stage.Enqueue(ToonZIndex.SkyBackdrop, _drawLayer1);
        stage.Enqueue(ToonZIndex.LighthouseMidBg, _drawLayer2);
        stage.Enqueue(ToonZIndex.PierAndWavesMid, _drawLayer3);
        stage.Enqueue(ToonZIndex.ForegroundPalmsAndNotes, _drawLayer4);
        stage.Enqueue(ToonZIndex.LighthouseBeamAndFog, _drawFocalLight);
        stage.Enqueue(ToonZIndex.WorldPostFxSlot, _drawPostFx);
    }

    /// <summary>Snapshot somente-leitura das coordenadas atuais das notas flutuantes (para testes do FlowField2D).</summary>
    public Vector2 GetFloatingNotePosition(int index) =>
        new(_noteX[Math.Clamp(index, 0, MaxFloatingNotes - 1)], _noteY[Math.Clamp(index, 0, MaxFloatingNotes - 1)]);

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _shaders.Dispose();

        // As páginas de GPU pertencem ao ToonAtlasPreloadCoordinator: aqui só se soltam as referências
        _atlasLoaded = false;
        _fxAtlas = null;
        _praiaAtlas = null;
        _islandAtlas = null;
        _islandSprites = [];
        _logoAtlas = null;
        _logo = default;
        _rigAtlas = null;
        _worldMapAtlas = null;
    }

    // ───────────────────────────── Faixas: arte pintada ou procedural ─────────────────────────────

    private void DrawSkyBand()
    {
        if (IsPaintedPraia) DrawPraiaSky();
        else if (IsPaintedIsland) DrawPaintedBand(0);
        else DrawLayer1SkyAndHorizon();
    }

    private void DrawMidBackgroundBand()
    {
        if (IsPaintedPraia) DrawPraiaPromontory();
        else if (IsPaintedIsland) DrawPaintedBand(1);
        else DrawLayer2MidBackground();
    }

    private void DrawMidgroundBand()
    {
        if (IsPaintedPraia) DrawPraiaShore();
        else if (IsPaintedIsland) DrawPaintedMidground();
        else DrawLayer3Midground();
    }

    private void DrawForegroundBand()
    {
        if (IsPaintedPraia) DrawPraiaForeground();
        else if (IsPaintedIsland) DrawPaintedForeground();
        else DrawLayer4ForegroundAndFx();
    }

    // Nas Ilhas 2–5 pintadas a luz já faz parte das camadas: a faixa fica na fila sem desenhar
    private void DrawFocalLightBand()
    {
        if (IsPaintedPraia) DrawPraiaLightAndNotes();
        else if (!IsPaintedIsland) DrawFocalLighting();
    }

    // A arte pintada já traz o acabamento: a faixa Z 760 continua na fila (contagem do palco), sem desenhar nada
    private void DrawPostFxBand()
    {
        if (!IsIllustratedActive) DrawWorldPostFxPolish();
    }

    // ───────────────────────────── Camada 1 — Fundo (0.08×) ─────────────────────────────

    private void DrawLayer1SkyAndHorizon()
    {
        if (!Raylib.IsWindowReady())
            return;

        var pal = _spec.Palette;
        var dx = _parallaxBaseX * SplashWallpaperCatalog.Layer1SkyFactor;
        var dy = _parallaxBaseY * SplashWallpaperCatalog.Layer1SkyFactor;

        var skyTop = Theme.Hex(pal.SkyTop);
        var skyMid = Theme.Hex(pal.SkyMid);
        var skyHor = Theme.Hex(pal.SkyHorizon);
        var sunCol = Theme.Hex(pal.SunOrMoon);
        var cloudLight = Theme.Hex(pal.CloudLight);
        var cloudShadow = Theme.Hex(pal.CloudShadow);

        // Céu em dois gradientes quentes (topo -> meio -> horizonte luminoso)
        Raylib.DrawRectangleGradientV(0, 0, VirtualScreen.Width, 215, skyTop, skyMid);
        Raylib.DrawRectangleGradientV(0, 210, VirtualScreen.Width, 170, skyMid, skyHor);

        // Estrelas sutis nas ilhas crepusculares/noturnas (Arraial, Folclore, Torre)
        if (_spec.Id is SplashWallpaperId.Ilha3Arraial or SplashWallpaperId.Ilha5Folclore or SplashWallpaperId.Ilha6Torre)
        {
            for (var i = 0; i < 24; i++)
            {
                var sx = ((i * 173) % 1240) + 20f + (dx * 0.4f);
                var sy = ((i * 61) % 175) + 18f;
                var tw = 0.45f + (0.55f * MathF.Sin((_frameTime * 2.1f) + i));
                Raylib.DrawCircleV(new Vector2(sx, sy), (i % 3 == 0) ? 2.2f : 1.4f, sunCol.WithAlpha(0.70f * tw));
            }
        }

        // Disco solar / lua crescente com aura dourada quente
        var sunPos = new Vector2(_spec.SunOrMoonX + dx, _spec.SunOrMoonY + dy);
        Raylib.DrawCircleGradient(sunPos, 175f, sunCol.WithAlpha(0.45f), sunCol.WithAlpha(0f));

        if (_spec.Id is SplashWallpaperId.Ilha5Folclore or SplashWallpaperId.Ilha6Torre)
        {
            // Sol suave ou lua crescente fiel às pranchas 5 e 6
            if (_spec.Id == SplashWallpaperId.Ilha5Folclore)
            {
                Raylib.DrawCircleV(sunPos, 54f, sunCol);
                // Lua crescente discreta no canto superior direito (PR-PAISAGEM-5)
                var moon = new Vector2(968f + dx, 118f + dy);
                Raylib.DrawCircleV(moon, 20f, sunCol.WithAlpha(0.92f));
                Raylib.DrawCircleV(moon + new Vector2(-8f, -4f), 17f, skyTop);
            }
            else
            {
                Raylib.DrawCircleV(sunPos, 28f, sunCol);
                Raylib.DrawCircleV(sunPos + new Vector2(-10f, -4f), 24f, skyTop);
            }
        }
        else
        {
            var radius = _spec.Id == SplashWallpaperId.Ilha3Arraial ? 24f : 56f;
            Raylib.DrawCircleV(sunPos, radius, sunCol);
        }

        // Nuvens estilizadas com contorno quente sutil e volume superior/inferior
        var cloudDrift = (_frameTime * 4.5f * Math.Max(0.25f, _frameProfile.MotionAmplitude)) % 1460f;
        DrawPainterlyCloud(new Vector2(((220f + cloudDrift) % 1460f) - 90f + dx, 112f + dy), 1.05f, cloudLight, cloudShadow);
        DrawPainterlyCloud(new Vector2(((690f + (cloudDrift * 0.7f)) % 1460f) - 90f + dx, 96f + dy), 1.22f, cloudLight, cloudShadow);
        DrawPainterlyCloud(new Vector2(((1060f + (cloudDrift * 0.55f)) % 1460f) - 90f + dx, 146f + dy), 0.92f, cloudLight, cloudShadow);
        DrawPainterlyCloud(new Vector2(((420f + (cloudDrift * 0.45f)) % 1460f) - 90f + dx, 178f + dy), 0.85f, cloudLight, cloudShadow);

        // Gaivotas ou pássaros distantes planando
        for (var b = 0; b < 4; b++)
        {
            var bx = 280f + (b * 215f) + (MathF.Sin((_frameTime * 0.6f) + b) * 18f) + (dx * 1.4f);
            var by = 148f + ((b % 2) * 34f) + (MathF.Cos((_frameTime * 0.9f) + b) * 6f);
            var birdAmp = _frameProfile.VisualComfortModeActive ? 0f : Math.Max(0.3f, _frameProfile.MotionAmplitude);
            var flap = MathF.Sin((_frameTime * 4.8f) + (b * 1.5f)) * 4f * birdAmp;
            var ink = ToonPalette.Ink.WithAlpha(0.55f);
            Raylib.DrawLineEx(new Vector2(bx - 10f, by + flap), new Vector2(bx, by - 2f), 2f, ink);
            Raylib.DrawLineEx(new Vector2(bx, by - 2f), new Vector2(bx + 10f, by + flap), 2f, ink);
        }
    }

    // ───────────────────────────── Camada 4 — FX FlowField2D ─────────────────────────────

    private void DrawFlowFieldNotesAndBreeze(GameServices services, GraphicsQualityProfile profile, float time)
    {
        var hasAtlas = services.ToonAtlases.TryGetAtlas(SplashWallpaperCatalog.SplashFxAtlasContext, out _);
        var amp = Math.Clamp(profile.MotionAmplitude, 0f, 1f);
        var glowTint = Theme.Hex(_spec.Palette.BeamGlow);

        // 1) Partículas de brisa e luz dourada (respeitando teto do perfil)
        for (var i = 0; i < _activeBreezeCount; i++)
        {
            var x = _breezeX[i];
            var y = _breezeY[i];
            var twinkle = 0.45f + (0.55f * MathF.Sin((time * 3.2f) + _breezePhase[i]));
            var r = _breezeSize[i] * (0.8f + (0.25f * twinkle));

            if (hasAtlas && (i % 5 == 0) && _sparklePlayer.RegionIndex >= 0)
            {
                var sp = _sparklePlayer.CurrentSprite;
                var s = 0.45f + (0.25f * twinkle);
                sp.Draw(new Vector2(x, y), new Vector2(s, s), 0f, Color.White.WithAlpha(0.82f * twinkle));
            }
            else
            {
                Raylib.DrawCircleV(new Vector2(x, y), r * 2.1f, glowTint.WithAlpha(0.20f * twinkle));
                Raylib.DrawCircleV(new Vector2(x, y), r, Color.White.WithAlpha(0.75f * twinkle));
            }
        }

        // 2) Notas musicais e vogais/fonemas flutuantes guiados pelo FlowField2D (jamais cobrem o botão JOGAR!)
        for (var i = 0; i < MaxFloatingNotes; i++)
        {
            var pos = new Vector2(_noteX[i], _noteY[i]);
            var bob = MathF.Sin((time * 2.3f) + _notePhase[i]) * 4f * amp;
            var drawPos = pos + new Vector2(0f, bob);
            var tiltDeg = MathF.Sin((time * 1.7f) + _notePhase[i]) * 7f * amp;
            var kind = _noteKind[i];

            // Trilha luminosa delicada atrás da nota
            Raylib.DrawCircleGradient(drawPos, 22f, glowTint.WithAlpha(0.26f), glowTint.WithAlpha(0f));

            if (kind == 2 && _spec.FloatingGlyphs.Count > 0)
            {
                var glyph = _spec.FloatingGlyphs[_noteGlyphIdx[i] % _spec.FloatingGlyphs.Count];
                // Medalhão de vogal/sílaba luminoso no estilo PR-PAISAGEM-1 (sem invadir Zona A)
                Raylib.DrawCircleV(drawPos, 17f, ToonPalette.Ink.WithAlpha(0.32f));
                Raylib.DrawCircleV(drawPos, 15f, glowTint.WithAlpha(0.88f));
                Text.DrawCentered(glyph, drawPos, glyph.Length > 1 ? 15f : 20f, ToonPalette.Ink, bold: true);
            }
            else if (hasAtlas)
            {
                var id = kind == 0 ? "vfx_note_eighth_00" : "vfx_note_beamed_00";
                var sp = services.ToonAtlases.Sprite(SplashWallpaperCatalog.SplashFxAtlasContext, id);
                sp.Draw(drawPos, new Vector2(0.95f, 0.95f), tiltDeg, Color.White.WithAlpha(0.94f));
            }
            else
            {
                Raylib.DrawCircleV(drawPos, 7f, ToonPalette.Ink);
                Raylib.DrawCircleV(drawPos, 5f, glowTint);
            }
        }
    }

    // ───────────────────────────── Iluminação Focal & Pass 3.5 ─────────────────────────────

    private void DrawFocalLighting()
    {
        if (!Raylib.IsWindowReady())
            return;

        var pal = _spec.Palette;
        var beamColor = Theme.Hex(pal.BeamGlow);
        var dx2 = _parallaxBaseX * SplashWallpaperCatalog.Layer2MidBgFactor;
        var dy2 = _parallaxBaseY * SplashWallpaperCatalog.Layer2MidBgFactor;
        var origin = new Vector2(_spec.LightOriginX + dx2, _spec.LightOriginY + dy2);

        switch (_spec.FocalLight)
        {
            case SplashFocalLightKind.LighthouseBeam:
                _shaders.DrawLighthouseBeam(origin, length: 760f, halfSpreadPx: 118f, baseAngleRad: -0.06f, beamColor, _frameTime, _frameProfile);
                DrawLanternHalo(origin, 1.05f, beamColor);
                break;

            case SplashFocalLightKind.CanopySunShafts:
                _shaders.DrawLighthouseBeam(origin, length: 560f, halfSpreadPx: 115f, baseAngleRad: 0.42f, beamColor.WithAlpha(0.75f), _frameTime, _frameProfile);
                _shaders.DrawLighthouseBeam(origin + new Vector2(46f, 22f), length: 480f, halfSpreadPx: 90f, baseAngleRad: 0.62f, beamColor.WithAlpha(0.55f), _frameTime + 1.1f, _frameProfile);
                break;

            case SplashFocalLightKind.BonfireAndLanterns:
                DrawLanternHalo(origin, 2.2f, beamColor);
                DrawLanternHalo(new Vector2(780f + dx2, 260f + dy2), 1.4f, beamColor);
                break;

            case SplashFocalLightKind.RiverLanternGlow:
                var dx4 = _parallaxBaseX * SplashWallpaperCatalog.Layer4ForegroundFactor;
                DrawLanternHalo(new Vector2(_spec.LightOriginX + dx4, _spec.LightOriginY), 1.85f, beamColor);
                DrawLanternHalo(new Vector2(410f + dx2, 330f + dy2), 1.25f, beamColor);
                break;

            case SplashFocalLightKind.SunsetAndFireflies:
                _shaders.DrawLighthouseBeam(origin, length: 520f, halfSpreadPx: 145f, baseAngleRad: 0.14f, beamColor.WithAlpha(0.52f), _frameTime, _frameProfile);
                break;

            case SplashFocalLightKind.TowerSoundRings:
                DrawLanternHalo(origin, 1.55f, beamColor);
                var amp = Math.Clamp(_frameProfile.MotionAmplitude, 0f, 1f);
                for (var r = 0; r < 3; r++)
                {
                    var p = ((_frameTime * 0.45f * Math.Max(0.3f, amp)) + (r * 0.33f)) % 1f;
                    var rx = 42f + (p * 170f);
                    var ry = 18f + (p * 62f);
                    Raylib.DrawEllipseLines((int)origin.X, (int)origin.Y, rx, ry, beamColor.WithAlpha((1f - p) * 0.68f));
                }

                break;
        }
    }

    private void DrawLanternHalo(Vector2 center, float scale, Color tint)
    {
        var lanternAmp = _frameProfile.VisualComfortModeActive ? 0f : Math.Max(0.25f, _frameProfile.MotionAmplitude);
        var pulse = 0.88f + (0.12f * MathF.Sin((_frameTime * 2.8f) * lanternAmp));
        if (_frameServices is not null && _atlasLoaded)
        {
            var sp = _frameServices.ToonAtlases.Sprite(SplashWallpaperCatalog.SplashFxAtlasContext, "prop_lantern_glow_00");
            Raylib.BeginBlendMode(BlendMode.Additive);
            sp.Draw(center, new Vector2(scale * pulse, scale * pulse), 0f, tint.WithAlpha(0.75f));
            Raylib.EndBlendMode();
            return;
        }

        Raylib.BeginBlendMode(BlendMode.Additive);
        Raylib.DrawCircleGradient(center, 44f * scale * pulse, tint.WithAlpha(0.58f), tint.WithAlpha(0f));
        Raylib.EndBlendMode();
    }

    private void DrawWorldPostFxPolish()
    {
        // Pass 3.5 (Z 760): só executa em ALTO / MUITO ALTO fora do Modo Conforto (garantido pelo RenderPassGraph!)
        if (!Raylib.IsWindowReady())
            return;

        // Vinheta quente sutil nas bordas extremas do mundo (nunca encosta na Zona A em Z >= 800!)
        var warmEdge = ToonPalette.Ink.WithAlpha(0.16f);
        Raylib.DrawRectangleGradientV(0, 0, VirtualScreen.Width, 56, warmEdge, warmEdge.WithAlpha(0f));
        Raylib.DrawRectangleGradientV(0, VirtualScreen.Height - 74, VirtualScreen.Width, 74, warmEdge.WithAlpha(0f), warmEdge);
    }

    // ───────────────────────────── Auxiliares geométricos ─────────────────────────────

    private static void DrawPainterlyCloud(Vector2 center, float scale, Color light, Color shadow)
    {
        var ink = ToonPalette.Ink.WithAlpha(0.22f);
        Raylib.DrawEllipseV(center + new Vector2(0f, 10f * scale), 66f * scale, 18f * scale, shadow.WithAlpha(0.72f));
        Raylib.DrawCircleV(center + new Vector2(-34f * scale, 2f * scale), 24f * scale, light.WithAlpha(0.92f));
        Raylib.DrawCircleV(center + new Vector2(-4f * scale, -10f * scale), 32f * scale, light.WithAlpha(0.95f));
        Raylib.DrawCircleV(center + new Vector2(32f * scale, 0f), 25f * scale, light.WithAlpha(0.92f));
        Raylib.DrawCircleV(center + new Vector2(52f * scale, 8f * scale), 16f * scale, light.WithAlpha(0.88f));
        Raylib.DrawLineEx(center + new Vector2(-58f * scale, 18f * scale), center + new Vector2(62f * scale, 18f * scale), 1.6f, ink);
    }

    private void PlaceOutsideExclusions(Random rng, out float x, out float y, bool preferUpperSky)
    {
        for (var attempt = 0; attempt < 24; attempt++)
        {
            var cx = 30f + ((float)rng.NextDouble() * (VirtualScreen.Width - 60f));
            var cy = preferUpperSky
                ? 84f + ((float)rng.NextDouble() * 210f)
                : 84f + ((float)rng.NextDouble() * 520f);
            if (!_flowField.IsInsideExclusionZone(cx, cy))
            {
                x = cx;
                y = cy;
                return;
            }
        }

        // Fallback seguro nas laterais livres
        x = rng.Next(2) == 0 ? 110f : 1170f;
        y = 140f + ((float)rng.NextDouble() * 320f);
    }
}
