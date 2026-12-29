using System.Numerics;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Toon;
using AlphaKids.Game.Art;
using AlphaKids.Game.Core;
using AlphaKids.Game.Toon;
using Raylib_cs;

namespace AlphaKids.Game.Rendering;

/// <summary>
/// Caminho <b>ilustrado</b> das Ilhas 2–6: as camadas pintadas (quatro; uma só na Ilha 6) do atlas <c>splash_ilhaN</c>, dispostas por
/// <c>splash_ilhaN.layout.json</c> (posição, escala e fator de parallax de cada desenho), com as brisas e notas do
/// <c>splash_fx</c> por cima. Camadas <c>host_*</c> do arquivo são o anfitrião da ilha (salta na comemoração); sem elas
/// vale o anfitrião vetorial. Sem o atlas ou o arquivo completo, a ilha inteira volta ao desenho procedural.
/// Zero alocações por quadro.
/// </summary>
public sealed partial class SplashParallaxStage
{
    private const string HostLayerPrefix = "host_";
    private const int PaintedBandCount = 4;

    private static readonly string[] PaintedSplashContexts =
        [PraiaAtlasContext, "splash_ilha2", "splash_ilha3", "splash_ilha4", "splash_ilha5", "splash_ilha6"];

    // Lido uma vez por palco: a disposição não muda com o jogo aberto
    private readonly ToonSceneLayout?[] _islandLayouts = new ToonSceneLayout?[PaintedSplashContexts.Length];
    private readonly bool[] _islandLayoutRead = new bool[PaintedSplashContexts.Length];

    private ToonAtlas? _islandAtlas;
    private string? _islandContext;
    private SplashWallpaperId _paintedIsland;
    private ToonSprite[] _islandSprites = [];
    private ToonSceneLayer[] _islandLayers = [];
    private int[] _islandBands = [];
    private int _islandHostLayer = -1;

    // Anfitrião animado texturizado das Ilhas 2–5 (apenas o da ilha ativa fica residente em VRAM)
    private IslandHostActor? _islandSplashHost;
    private SplashWallpaperId _islandSplashHostWallpaper;
    private bool _islandSplashHostTried;

    /// <summary>Verdadeiro quando um anfitrião animado das Ilhas 2–5 está residente na tela inicial.</summary>
    public bool ShowsAnimatedIslandHost =>
        IsPaintedIsland && _islandSplashHost is { IsDrawable: true } && _islandSplashHostWallpaper == _spec.Id;

    internal IslandHostActor? AnimatedIslandHost => ShowsAnimatedIslandHost ? _islandSplashHost : null;

    /// <summary>Uma das ilhas 2–5 está desenhada com a arte pintada.</summary>
    private bool IsPaintedIsland =>
        _paintedIsland == _spec.Id && _islandSprites.Length > 0 && _islandAtlas is { IsDisposed: false };

    /// <summary>
    /// A cena informa que a guia texturizada (Lalá no poleiro) aparece: ela assume o lugar da arara vetorial da
    /// Ilha 2 e o toque de anfitrião vai para o poleiro (quando não houver Caju animado em cena).
    /// </summary>
    public bool TexturedGuideAvailable { get; set; }

    /// <summary>Na Ilha 2 pintada sem Caju animado, o anfitrião é a própria guia no poleiro.</summary>
    public bool GuideIsHost =>
        IsPaintedIsland && _islandHostLayer < 0 && !ShowsAnimatedIslandHost
        && _spec.Id == SplashWallpaperId.Ilha2Floresta && TexturedGuideAvailable;

    // ───────────────────────────── Logo pintado ─────────────────────────────

    public const string LogoAtlasContext = "typo_logo";
    private const string LogoDrawingId = "typo_logo_alpha_kids";

    private ToonSceneLayout? _logoLayout;
    private bool _logoLayoutRead;
    private ToonAtlas? _logoAtlas;
    private ToonSprite _logo;

    /// <summary>Logo de madeira e corda e o lugar dele na tela; falso sem a arte (vale o logo vetorial).</summary>
    public bool TryGetHeroLogo(out ToonSprite logo, out ToonSceneLayer place)
    {
        logo = _logo;
        place = default;
        if (_logoAtlas is not { IsDisposed: false } || _logo.IsEmpty || _logoLayout is null)
            return false;

        place = _logoLayout.Layers[0];
        return true;
    }

    // Companheiro pequeno de qualquer wallpaper; sem a disposição o atlas nem é carregado
    private void BindLogo(GameServices services, GraphicsQualityProfile profile, float renderScale)
    {
        var library = services.ToonAtlases;
        if (!_logoLayoutRead)
        {
            _logoLayoutRead = true;
            _logoLayout = ToonSceneLayout.TryRead(library.AtlasDirectory, LogoAtlasContext);
        }

        _logoAtlas = null;
        _logo = default;
        if (_logoLayout is null)
            return;

        library.Load(LogoAtlasContext, profile.ToToonRenderProfile(), renderScale);
        if (library.TryGetAtlas(LogoAtlasContext, out var atlas) && atlas.TryGetRegion(LogoDrawingId, out var region))
        {
            _logoAtlas = atlas;
            _logo = atlas.Sprite(region);
        }
    }

    private static string? PaintedContextFor(SplashWallpaperId id) => id switch
    {
        SplashWallpaperId.Ilha2Floresta => "splash_ilha2",
        SplashWallpaperId.Ilha3Arraial => "splash_ilha3",
        SplashWallpaperId.Ilha4Rio => "splash_ilha4",
        SplashWallpaperId.Ilha5Folclore => "splash_ilha5",
        SplashWallpaperId.Ilha6Torre => "splash_ilha6",
        _ => null,
    };

    // Uma só ilha residente: ao ligar um cenário, os atlas pintados das outras ilhas saem (Unload de quem não está é nulo)
    private void UnloadOtherPaintedIslands(ToonAtlasLibrary library, string? keep)
    {
        for (var i = 0; i < PaintedSplashContexts.Length; i++)
        {
            var context = PaintedSplashContexts[i];
            if (!string.Equals(context, keep, StringComparison.Ordinal))
                library.Unload(context);
        }
    }

    /// <summary>
    /// Ao sair da tela inicial, descarrega o logo, o anfitrião animado das Ilhas 2–5 e a ilha pintada (2–5): o anel do
    /// perfil não os rastreia. A praia continua residente, como antes, e também serve de fundo para as lições.
    /// </summary>
    public void ReleaseScreenAtlases(ToonAtlasLibrary library)
    {
        ArgumentNullException.ThrowIfNull(library);
        ReleaseAnimatedIslandHost(library);
        UnloadOtherPaintedIslands(library, keep: PraiaAtlasContext);
        library.Unload(LogoAtlasContext);
    }

    private static string? SplashHostIdFor(SplashWallpaperId id) => id switch
    {
        SplashWallpaperId.Ilha2Floresta => IslandHostActor.CajuId,
        SplashWallpaperId.Ilha3Arraial => IslandHostActor.CapivaraId,
        SplashWallpaperId.Ilha4Rio => IslandHostActor.PipocaId,
        SplashWallpaperId.Ilha5Folclore => IslandHostActor.SaciId,
        _ => null,
    };

    private void ReleaseAnimatedIslandHost(ToonAtlasLibrary library)
    {
        _islandSplashHost?.Release();
        _islandSplashHost = null;
        _islandSplashHostTried = false;
        IslandHostActor.UnloadAllExcept(library);
    }

    private void EnsureAnimatedIslandHost(GameServices services, GraphicsQualityProfile profile)
    {
        var desiredId = IsPaintedIsland ? SplashHostIdFor(_spec.Id) : null;
        if (desiredId is null)
        {
            if (_islandSplashHost is not null || _islandSplashHostTried)
                ReleaseAnimatedIslandHost(services.ToonAtlases);
            return;
        }

        if (_islandSplashHostTried && _islandSplashHostWallpaper == _spec.Id)
            return;

        ReleaseAnimatedIslandHost(services.ToonAtlases);
        _islandSplashHostTried = true;
        _islandSplashHostWallpaper = _spec.Id;
        _islandSplashHost = IslandHostActor.TryCreate(services, desiredId);
        if (_islandSplashHost is not null)
            _islandSplashHost.Greet();

        UpdateAnimatedIslandHost(0f, profile);
    }

    private (Vector2 Feet, float Height, int Facing) AnimatedIslandHostPlacement()
    {
        if (_islandHostLayer >= 0)
        {
            var layer = _islandLayers[_islandHostLayer];
            var sprite = _islandSprites[_islandHostLayer];
            var size = sprite.LogicalSize * layer.Scale;
            var topLeft = layer.Position - (sprite.Pivot * layer.Scale);
            var feet = new Vector2(topLeft.X + (size.X * 0.5f), topLeft.Y + size.Y) + ParallaxOffset(layer.Parallax);
            var height = Math.Clamp(size.Y, 132f, 196f);
            var facing = feet.X > VirtualScreen.Width * 0.5f ? -1 : 1;
            return (feet, height, facing);
        }

        var shift = ParallaxOffset(SplashWallpaperCatalog.Layer4ForegroundFactor);
        return _spec.Id switch
        {
            SplashWallpaperId.Ilha2Floresta => (new Vector2(1078f, 650f) + shift, 156f, -1),
            SplashWallpaperId.Ilha3Arraial => (new Vector2(1062f, 646f) + shift, 158f, -1),
            SplashWallpaperId.Ilha4Rio => (new Vector2(1068f, 640f) + shift, 150f, -1),
            _ => (new Vector2(1074f, 648f) + shift, 156f, -1),
        };
    }

    private void UpdateAnimatedIslandHost(float dt, GraphicsQualityProfile profile)
    {
        if (_islandSplashHost is null || !IsPaintedIsland || _islandSplashHostWallpaper != _spec.Id)
            return;

        var (feet, height, facing) = AnimatedIslandHostPlacement();
        _islandSplashHost.Facing = facing;
        _islandSplashHost.Update(dt, feet, height, profile);
    }

    // Ativa o contexto da ilha e resolve as camadas; false = desenho procedural
    private bool TryBindPaintedIsland(GameServices services, GraphicsQualityProfile profile, float renderScale)
    {
        _islandContext = null;
        var context = PaintedContextFor(_spec.Id);
        if (context is null || ReadIslandLayout(services, context) is not { } layout)
            return false;

        if (!services.AtlasPreload.ActivateContext(context, profile, renderScale).IsLoaded
            || !services.ToonAtlases.TryGetAtlas(context, out var atlas))
        {
            return false;
        }

        _islandContext = context;
        if (!ReferenceEquals(atlas, _islandAtlas) || _paintedIsland != _spec.Id)
            ResolveIslandSprites(atlas, layout);

        _islandAtlas = atlas;
        _paintedIsland = _spec.Id;
        return _islandSprites.Length > 0;
    }

    private ToonSceneLayout? ReadIslandLayout(GameServices services, string context)
    {
        var index = Array.IndexOf(PaintedSplashContexts, context);
        if (!_islandLayoutRead[index])
        {
            _islandLayoutRead[index] = true;
            _islandLayouts[index] = ToonSceneLayout.TryRead(services.ToonAtlases.AtlasDirectory, context);
        }

        return _islandLayouts[index];
    }

    // Tudo ou nada: uma camada sem desenho no atlas deixa a ilha no procedural
    private void ResolveIslandSprites(ToonAtlas atlas, ToonSceneLayout layout)
    {
        var layers = layout.Layers;
        var sprites = new ToonSprite[layers.Length];
        var bands = new int[layers.Length];
        var host = -1;
        for (var i = 0; i < layers.Length; i++)
        {
            if (!atlas.TryGetRegion(layers[i].Id, out var region))
            {
                _islandSprites = [];
                _islandLayers = [];
                _islandBands = [];
                _islandHostLayer = -1;
                return;
            }

            sprites[i] = atlas.Sprite(region);
            if (layers[i].Id.StartsWith(HostLayerPrefix, StringComparison.Ordinal))
            {
                bands[i] = -1;
                host = i;
            }
            else
            {
                bands[i] = BandFor(layers[i].Parallax);
            }
        }

        _islandSprites = sprites;
        _islandLayers = layers.ToArray();
        _islandBands = bands;
        _islandHostLayer = host;
    }

    private static int BandFor(float parallax) =>
        parallax <= 0.15f ? 0 : parallax <= 0.40f ? 1 : parallax <= 0.75f ? 2 : PaintedBandCount - 1;

    private void DrawPaintedBand(int band)
    {
        for (var i = 0; i < _islandLayers.Length; i++)
        {
            if (_islandBands[i] != band)
                continue;

            var layer = _islandLayers[i];
            _islandSprites[i].Draw(layer.Position + ParallaxOffset(layer.Parallax), layer.Scale, 0f, Color.White);
        }
    }

    private void DrawPaintedMidground()
    {
        DrawPaintedBand(2);

        // O boto salta no rio pintado quando não há anfitrião desenhado na arte nem o rig do Pipoca residente
        if (_islandHostLayer < 0 && !ShowsAnimatedIslandHost && _spec.Id == SplashWallpaperId.Ilha4Rio && Raylib.IsWindowReady())
        {
            var shift = ParallaxOffset(SplashWallpaperCatalog.Layer3MidgroundFactor);
            CastRenderer.DrawLeapingBoto(new Vector2(760f, 515f) + shift, 1.12f, _frameTime);
        }
    }

    private void DrawPaintedForeground()
    {
        DrawPaintedBand(PaintedBandCount - 1);
        DrawPaintedHost();
        DrawPraiaFlowFx();
        ForegroundOverlay?.Invoke();
    }

    private void DrawPaintedHost()
    {
        // Anfitriões vivos das Ilhas 2–5 substituem o recorte estático quando o rig está residente
        if (ShowsAnimatedIslandHost)
        {
            _islandSplashHost!.Draw();
            return;
        }

        var hop = _hostCheerTimer > 0f ? MathF.Abs(MathF.Sin(_hostCheerTimer * 8.4f)) * 12f : 0f;
        if (_islandHostLayer >= 0)
        {
            var layer = _islandLayers[_islandHostLayer];
            var position = layer.Position + ParallaxOffset(layer.Parallax) - new Vector2(0f, hop);
            _islandSprites[_islandHostLayer].Draw(position, layer.Scale, 0f, Color.White);
            return;
        }

        if (!Raylib.IsWindowReady())
            return;

        var shift = ParallaxOffset(SplashWallpaperCatalog.Layer4ForegroundFactor);
        if (_spec.Id == SplashWallpaperId.Ilha2Floresta && !TexturedGuideAvailable)
        {
            var mood = _hostCheerTimer > 0f ? MascotMood.Celebrating : MascotMood.Happy;
            MascotRenderer.Draw(new Vector2(248f, 558f - hop) + shift, 1.15f, mood, _frameTime);
        }
        else if (_spec.Id == SplashWallpaperId.Ilha3Arraial)
        {
            CastRenderer.DrawCajuSapo(new Vector2(1030f, 558f - hop) + shift, 1.05f, _frameTime);
        }
    }

    // Toque de anfitrião sobre a arte: rig vivo das Ilhas 2–5, camada host_*, guia no poleiro (Ilha 2) ou ponto vetorial
    private bool TryPaintedHostAnchor(out Vector2 anchor)
    {
        anchor = default;
        if (!IsPaintedIsland)
            return false;

        if (ShowsAnimatedIslandHost)
        {
            var (feet, height, _) = AnimatedIslandHostPlacement();
            anchor = feet - new Vector2(0f, height * 0.5f);
            return true;
        }

        if (_islandHostLayer >= 0)
        {
            var layer = _islandLayers[_islandHostLayer];
            var sprite = _islandSprites[_islandHostLayer];
            var size = sprite.LogicalSize * layer.Scale;
            var topLeft = layer.Position - (sprite.Pivot * layer.Scale);
            anchor = topLeft + (size * 0.5f) + ParallaxOffset(layer.Parallax);
            return true;
        }

        if (_spec.Id == SplashWallpaperId.Ilha2Floresta && TexturedGuideAvailable)
        {
            anchor = LalaSplashActor.FeetAnchor - new Vector2(0f, 70f);
            return true;
        }

        return false;
    }

    // Zonas que a arte das Ilhas 2–5 reserva: além da barra e do título, a guia no poleiro e o anfitrião pintado
    private Rectangle[] PaintedIslandExclusions()
    {
        var zones = new List<Rectangle>(5)
        {
            new(304f, 88f, 672f, 276f),
            new(304f, 356f, 672f, 196f),
            new(12f, 12f, 1256f, 64f),
        };

        if (TexturedGuideAvailable)
            zones.Add(new Rectangle(80f, 320f, 220f, 360f)); // a guia no poleiro

        if ((_islandHostLayer >= 0 || ShowsAnimatedIslandHost) && TryPaintedHostAnchor(out var anchor))
            zones.Add(new Rectangle(anchor.X - 90f, anchor.Y - 100f, 180f, 200f));

        return [.. zones];
    }
}
