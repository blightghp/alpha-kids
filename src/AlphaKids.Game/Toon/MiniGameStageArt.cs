using System.Numerics;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Core;
using Raylib_cs;

namespace AlphaKids.Game.Toon;

/// <summary>Sprites do atlas <c>vfx_universal</c> usados pelas partículas; sem eles valem as formas vetoriais.</summary>
public readonly record struct VfxSpriteSet(
    ToonSprite Star, ToonSprite Sparkle, ToonSprite Bubble, ToonSprite Confetti1, ToonSprite Confetti2, ToonSprite Confetti3)
{
    public bool IsAlive => Star.IsAlive && Sparkle.IsAlive && Bubble.IsAlive
        && Confetti1.IsAlive && Confetti2.IsAlive && Confetti3.IsAlive;
}

/// <summary>
/// Arte de um minijogo: as peças do contexto <c>mg_NN</c>, um fundo de parallax parado da ilha (ou a biblioteca), o
/// atlas de efeitos e o bloco creme da Zona A. Tudo é opcional: o que faltar fica no desenho vetorial.
/// </summary>
/// <remarks>
/// Residência: o fundo é o contexto da cena (a política do perfil despeja o resto quando ele muda) e os demais entram
/// como acompanhantes; só um <c>mg_NN</c> fica carregado. <see cref="Release"/> descarrega tudo ao sair da lição.
/// </remarks>
public sealed class MiniGameStageArt
{
    public const string VfxContext = "vfx_universal";
    public const string ZonaAContext = "typo_zona_a";
    public const string ZonaARegion = "zona_a_bloco";
    public const string LibraryContext = "mg_biblioteca";
    public const string PolishContext = "mg_polish";
    public const int MinigameCount = 15;

    private const string BeachContext = "splash_ilha1";
    private const string HostLayerPrefix = "host_";
    private const float BeachScale = 740f / 730f;

    // A praia reaproveita a tela inicial (sem arquivo de disposição): céu, promontório e orla, sem os coqueiros
    private static readonly (string Id, Vector2 TopLeft)[] BeachLayers =
    [
        ("env_isl01_l1_sky_horizon", new Vector2(-73.64f, -10f)),
        ("env_isl01_l2_promontory_lighthouse", new Vector2(-73.64f, 67.04f)),
        ("env_isl01_l3_pier_shore", new Vector2(-73.64f, 373.18f)),
    ];

    private readonly string? _props;
    private readonly string _backdrop;
    private readonly ToonSceneLayout? _layout;

    private ToonAtlas? _propsAtlas;
    private ToonAtlas? _polishAtlas;
    private ToonAtlas? _backdropAtlas;
    private ToonAtlas? _vfxAtlas;
    private ToonAtlas? _zonaAtlas;
    private ToonSprite[] _layers = [];
    private ToonSprite _cloudA;
    private ToonSprite _cloudB;
    private ToonSprite _moon;
    private ToonSprite _godray;
    private ToonSprite _leafA;
    private ToonSprite _leafB;
    private ToonSprite _firefly;
    private ToonSprite _ripple;
    private ToonSprite _vignette;
    private ToonSprite _paperGrain;
    private ToonSprite _stageVignette;
    private Vector2[] _layerPositions = [];
    private float[] _layerScales = [];
    private NineSliceMargins? _zonaMargins;
    private GraphicsQualityLevel _level;
    private float _atlasScale;

    private MiniGameStageArt(string? props, string backdrop, ToonSceneLayout? layout)
    {
        _props = props;
        _backdrop = backdrop;
        _layout = layout;
    }

    /// <summary>Contexto <c>mg_NN</c> do minijogo de número <paramref name="number"/> (1 a 15).</summary>
    public static string ContextFor(int number) => $"mg_{number:00}";

    /// <summary>Fundo pintado de cada tema de ilha.</summary>
    public static string BackdropFor(WorldTheme theme) => theme switch
    {
        WorldTheme.Floresta => "splash_ilha2",
        WorldTheme.Arraial => "splash_ilha3",
        WorldTheme.Rio => "splash_ilha4",
        WorldTheme.Folclore => "splash_ilha5",
        _ => BeachContext,
    };

    public bool HasBackdrop => _layers.Length > 0 && _backdropAtlas is { IsDisposed: false };

    public bool HasProps => _propsAtlas is { IsDisposed: false };

    public VfxSpriteSet Vfx { get; private set; }

    /// <summary>Bloco creme da Zona A; inválido quando a arte não está disponível.</summary>
    public NineSliceSprite? ReadingCard { get; private set; }

    /// <summary>
    /// Carrega a arte do minijogo conforme o perfil. <paramref name="props"/> é o <c>mg_NN</c> (nulo nos jogos sem
    /// peças próprias) e <paramref name="backdrop"/> o fundo pintado. Nulo quando nada foi encontrado.
    /// </summary>
    public static MiniGameStageArt? TryLoad(GameServices services, string? props, string backdrop, GraphicsQualityProfile profile)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(backdrop);
        ArgumentNullException.ThrowIfNull(profile);

        var library = services.ToonAtlases;
        var layout = backdrop == BeachContext ? null : ToonSceneLayout.TryRead(library.AtlasDirectory, backdrop);
        var art = new MiniGameStageArt(props, backdrop, layout);
        art._zonaMargins = TryReadZonaMargins(library.AtlasDirectory);
        art.Load(services, profile);
        return art.HasBackdrop || art.HasProps || art._polishAtlas is { IsDisposed: false } || art.Vfx.IsAlive || art.ReadingCard is not null
            ? art
            : null;
    }

    /// <summary>Confere os atlas sem E/S no regime estável; recarrega depois de despejo ou troca de perfil.</summary>
    public void EnsureResident(GameServices services, GraphicsQualityProfile profile)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(profile);
        var library = services.ToonAtlases;
        var profileChanged = profile.Level != _level || MathF.Abs(profile.ToonAtlasScale - _atlasScale) >= 0.01f;
        if (!profileChanged && IsCurrent(library, _propsAtlas) && IsCurrent(library, _polishAtlas)
            && IsCurrent(library, _backdropAtlas) && IsCurrent(library, _vfxAtlas) && IsCurrent(library, _zonaAtlas))
        {
            return;
        }

        Load(services, profile, forceReload: profileChanged);
    }

    /// <summary>Peça do minijogo (<c>mg_NN</c> ou <c>mg_polish</c>); vazia quando o atlas ou o desenho faltam.</summary>
    public ToonSprite Prop(string id)
    {
        if (_propsAtlas is { IsDisposed: false } atlas && atlas.TryGetRegion(id, out var region))
            return atlas.Sprite(region);
        if (_polishAtlas is { IsDisposed: false } polish && polish.TryGetRegion(id, out var pRegion))
            return polish.Sprite(pRegion);
        return default;
    }

    /// <summary>Verdadeiro quando o grão sutil de papel pergaminho (TA-05) pode ser aplicado ao palco.</summary>
    public static bool ShouldDrawStagePaper(GraphicsQualityProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return profile.Level >= GraphicsQualityLevel.Medium
            && !profile.VisualComfortModeActive
            && profile.DynamicDegradeStep < 2;
    }

    /// <summary>Verdadeiro quando a vinheta quente de borda (TA-05) pode ser aplicada ao palco (apenas Alto/Muito Alto sem degradação).</summary>
    public static bool ShouldDrawStageVignette(GraphicsQualityProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return profile.PostProcessingEnabled
            && !profile.VisualComfortModeActive
            && profile.DynamicDegradeStep == 0;
    }

    /// <summary>Compatibilidade: verdadeiro quando pelo menos o acabamento de papel de palco está ativo.</summary>
    public static bool ShouldDrawStagePaperAndVignette(GraphicsQualityProfile profile) =>
        ShouldDrawStagePaper(profile);

    /// <summary>Camadas paradas do fundo, na ordem do arquivo de disposição.</summary>
    public void DrawBackdrop()
    {
        for (var i = 0; i < _layers.Length; i++)
            _layers[i].Draw(_layerPositions[i], _layerScales[i], 0f, Color.White);
    }

    /// <summary>
    /// Enfeites do palco conforme o tema (nuvens, raios de sol, folhas, lua, vagalumes), sempre atrás do jogo: as
    /// superfícies de leitura são desenhadas depois e são opacas. Sem movimento no modo conforto.
    /// </summary>
    public void DrawAmbient(WorldTheme theme, float time, float motion, GraphicsQualityProfile? profile = null)
    {
        var activeProfile = profile ?? GraphicsQualityRuntime.ActiveProfile;
        if (_vfxAtlas is { IsDisposed: false })
        {
            var drift = time * motion;
            switch (theme)
            {
                case WorldTheme.Floresta:
                    DrawCentered(_godray, new Vector2(170f, 190f), 240f, -8f, 0.22f);
                    DrawCentered(_godray, new Vector2(1100f, 190f), 210f, 10f, 0.18f);
                    for (var i = 0; i < 4; i++)
                    {
                        var x = i < 2 ? 40f + (i * 70f) : 1150f + ((i - 2) * 75f);
                        var y = 150f + (((i * 137f) + (drift * 24f)) % 420f);
                        DrawCentered(i % 2 == 0 ? _leafA : _leafB, new Vector2(x, y), 34f, (drift * 30f) + (i * 80f), 0.9f);
                    }

                    break;
                case WorldTheme.Arraial:
                case WorldTheme.Folclore:
                    // O fundo pintado do Sítio do Folclore já traz lua cheia própria: evita duas luas simultâneas
                    if (theme == WorldTheme.Folclore && !HasBackdrop)
                        DrawCentered(_moon, new Vector2(1196f, 214f), 84f, 0f, 0.95f);
                    for (var i = 0; i < 6; i++)
                    {
                        var side = i % 2 == 0 ? 46f + (i * 13f) : 1232f - (i * 13f);
                        var y = 210f + (i * 58f);
                        var sway = new Vector2(MathF.Sin((drift * 0.8f) + i) * 9f, MathF.Cos((drift * 0.6f) + (i * 2f)) * 7f);
                        var glow = 0.55f + (0.35f * MathF.Sin((drift * 1.7f) + (i * 1.3f)));
                        DrawCentered(_firefly, new Vector2(side, y) + sway, 30f, 0f, glow);
                    }

                    break;
                case WorldTheme.Rio:
                    DrawCentered(_cloudA, new Vector2(((180f + (drift * 7f)) % 1420f) - 70f, 196f), 180f, 0f, 0.8f);
                    for (var i = 0; i < 3; i++)
                    {
                        // Anéis que abrem e somem na água dos cantos de baixo
                        var phase = ((drift * 0.35f) + (i / 3f)) % 1f;
                        var x = i == 1 ? 1180f : 90f + (i * 75f);
                        DrawCentered(_ripple, new Vector2(x, 662f + (i * 14f)), 46f + (phase * 60f), 0f, 0.7f * (1f - phase));
                    }

                    break;
                default:
                    DrawCentered(_cloudA, new Vector2(((180f + (drift * 7f)) % 1420f) - 70f, 196f), 190f, 0f, 0.85f);
                    DrawCentered(_cloudB, new Vector2(((900f + (drift * 4f)) % 1420f) - 70f, 236f), 150f, 0f, 0.75f);
                    break;
            }
        }

        if (ShouldDrawStagePaper(activeProfile))
            DrawPaperGrain();
        if (ShouldDrawStageVignette(activeProfile))
            DrawVignette();
    }

    /// <summary>
    /// Peça inteira dentro de <paramref name="bounds"/>, centrada e sem distorcer. Falso quando a peça não existe: o
    /// jogo desenha então a versão vetorial.
    /// </summary>
    public static bool DrawFit(ToonSprite sprite, Rectangle bounds, float alpha = 1f, float rotation = 0f, bool mirror = false)
    {
        var size = sprite.LogicalSize;
        if (size.X <= 0f || size.Y <= 0f || bounds.Width <= 0f || bounds.Height <= 0f)
            return false;

        var scale = MathF.Min(bounds.Width / size.X, bounds.Height / size.Y);
        var center = new Vector2(bounds.X + (bounds.Width * 0.5f), bounds.Y + (bounds.Height * 0.5f));
        DrawAt(sprite, center, scale, rotation, alpha, mirror);
        return true;
    }

    /// <summary>Peça apoiada no chão: o meio da base fica em <paramref name="feet"/> e a altura é <paramref name="height"/>.</summary>
    public static bool DrawStanding(ToonSprite sprite, Vector2 feet, float height, float alpha = 1f, bool mirror = false)
    {
        var size = sprite.LogicalSize;
        if (size.X <= 0f || size.Y <= 0f || height <= 0f)
            return false;

        DrawAt(sprite, new Vector2(feet.X, feet.Y - (height * 0.5f)), height / size.Y, 0f, alpha, mirror);
        return true;
    }

    /// <summary>Onde fica o pivô para o desenho ter o centro em <paramref name="center"/> (o espelho reflete o pivô).</summary>
    internal static Vector2 PivotFor(ToonSprite sprite, Vector2 center, float scale, bool mirror)
    {
        var offset = (sprite.Pivot - (sprite.LogicalSize * 0.5f)) * scale;
        return center + (mirror ? new Vector2(-offset.X, offset.Y) : offset);
    }

    private static void DrawAt(ToonSprite sprite, Vector2 center, float scale, float rotation, float alpha, bool mirror)
    {
        sprite.Draw(PivotFor(sprite, center, scale, mirror), new Vector2(mirror ? -scale : scale, scale), rotation,
            new Color((byte)255, (byte)255, (byte)255, (byte)(Math.Clamp(alpha, 0f, 1f) * 255f)));
    }

    private static void DrawCentered(ToonSprite sprite, Vector2 center, float width, float rotation, float alpha)
    {
        var size = sprite.LogicalSize;
        if (size.X > 0f)
            DrawAt(sprite, center, width / size.X, rotation, alpha, mirror: false);
    }

    private void DrawPaperGrain()
    {
        var size = _paperGrain.LogicalSize;
        if (size.X <= 0f || size.Y <= 0f || !Raylib.IsWindowReady())
            return;

        // Textura sutil de papel pergaminho restrita ao palco (Pass 1/3.5), sempre atrás da Zona A (#FBF5E6)
        var tint = new Color((byte)255, (byte)255, (byte)255, (byte)115);
        for (var y = 0f; y < 720f; y += size.Y)
        {
            for (var x = 0f; x < 1280f; x += size.X)
                _paperGrain.Draw(new Vector2(x + _paperGrain.Pivot.X, y + _paperGrain.Pivot.Y), 1f, 0f, tint);
        }
    }

    private void DrawVignette()
    {
        var vig = _stageVignette.IsAlive ? _stageVignette : _vignette;
        var size = vig.LogicalSize;
        if (size.X <= 0f || size.Y <= 0f)
            return;

        var scale = new Vector2(1280f / size.X, 720f / size.Y);
        vig.Draw(new Vector2(640f, 360f) + ((vig.Pivot - (size * 0.5f)) * scale), scale, 0f,
            new Color((byte)255, (byte)255, (byte)255, (byte)135));
    }

    /// <summary>Descarrega toda a arte de lição e pictogramas do léxico (chamado ao sair da lição ou da sondagem).</summary>
    public static void Release(ToonAtlasLibrary library)
    {
        ArgumentNullException.ThrowIfNull(library);
        LessonHudKit.ReadingCardSkin = null;
        Art.IconLibrary.ActiveLexicon = null;
        UnloadOtherProps(library, keep: null);
        library.Unload(PolishContext);
        library.Unload(LexiconIconAtlas.ContextName);
        library.Unload(VfxContext);
        library.Unload(ZonaAContext);
        library.Unload(LibraryContext);
        for (var theme = 2; theme <= 5; theme++)
            library.Unload($"splash_ilha{theme}");
        library.Unload(BeachContext);
    }

    private static void UnloadOtherProps(ToonAtlasLibrary library, string? keep)
    {
        for (var number = 1; number <= MinigameCount; number++)
        {
            var context = ContextFor(number);
            if (!string.Equals(context, keep, StringComparison.Ordinal))
                library.Unload(context);
        }
    }

    private static bool IsCurrent(ToonAtlasLibrary library, ToonAtlas? bound) =>
        bound is null || (!bound.IsDisposed && library.TryGetAtlas(bound.Context, out var atlas) && ReferenceEquals(atlas, bound));

    private void Load(GameServices services, GraphicsQualityProfile profile, bool forceReload = false)
    {
        var library = services.ToonAtlases;
        var toon = profile.ToToonRenderProfile();
        _level = profile.Level;
        _atlasScale = profile.ToonAtlasScale;

        UnloadOtherProps(library, _props);

        // Só ativa o fundo como contexto de cena quando ele pode ser usado: a ativação despeja os outros atlas antes
        // de tentar carregar, e repetir isso a cada exercício sem a arte expulsaria o rig do tutor à toa
        var usable = CanUseBackdrop(library);
        if (usable && (forceReload || !library.TryGetAtlas(_backdrop, out _)))
            services.AtlasPreload.ActivateContext(_backdrop, profile, profile.WorldRenderScale);

        _backdropAtlas = usable ? Ensure(library, _backdrop, toon, profile.WorldRenderScale, forceReload) : null;
        _propsAtlas = _props is null ? null : Ensure(library, _props, toon, profile.WorldRenderScale, forceReload);
        _polishAtlas = Ensure(library, PolishContext, toon, profile.WorldRenderScale, forceReload);
        _vfxAtlas = Ensure(library, VfxContext, toon, profile.WorldRenderScale, forceReload);
        _zonaAtlas = Ensure(library, ZonaAContext, toon, profile.WorldRenderScale, forceReload);

        BindBackdrop();
        BindEffects();
    }

    // Os fundos das ilhas 2–5 e a biblioteca precisam do arquivo de disposição; a praia usa posições fixas
    private bool CanUseBackdrop(ToonAtlasLibrary library) =>
        (_backdrop == BeachContext || _layout is not null)
        && File.Exists(Path.Combine(library.AtlasDirectory, _backdrop + ".atlas.json"));

    // Só carrega o que não está residente ou quando o perfil/escala mudou: uma falha não vira E/S a cada quadro
    private static ToonAtlas? Ensure(ToonAtlasLibrary library, string context, Domain.Toon.ToonRenderProfile toon, float renderScale, bool forceReload)
    {
        if (!forceReload && library.TryGetAtlas(context, out var atlas))
            return atlas;

        return library.Load(context, toon, renderScale).IsLoaded && library.TryGetAtlas(context, out atlas) ? atlas : null;
    }

    private void BindBackdrop()
    {
        _layers = [];
        if (_backdropAtlas is { } atlas && TryBindLayers(atlas, _backdrop, _layout, out var layers, out var positions, out var scales))
        {
            _layers = layers;
            _layerPositions = positions;
            _layerScales = scales;
        }
    }

    /// <summary>Camadas paradas de um fundo pintado, com posição e escala; falso se faltar região ou disposição.</summary>
    internal static bool TryBindLayers(
        ToonAtlas atlas,
        string backdrop,
        ToonSceneLayout? layout,
        out ToonSprite[] sprites,
        out Vector2[] positions,
        out float[] scales)
    {
        sprites = [];
        positions = [];
        scales = [];

        if (backdrop == BeachContext)
        {
            var beach = new ToonSprite[BeachLayers.Length];
            for (var i = 0; i < BeachLayers.Length; i++)
            {
                if (!atlas.TryGetRegion(BeachLayers[i].Id, out var region))
                    return false;

                beach[i] = atlas.Sprite(region);
            }

            sprites = beach;
            positions = [.. BeachLayers.Select(l => l.TopLeft)];
            scales = [BeachScale, BeachScale, BeachScale];
            return true;
        }

        if (layout is null)
            return false;

        var layers = layout.Layers;
        var bound = new ToonSprite[layers.Length];
        var at = new Vector2[layers.Length];
        var size = new float[layers.Length];
        var count = 0;
        for (var i = 0; i < layers.Length; i++)
        {
            // O anfitrião da tela inicial não vem para o fundo: o tutor já está no poleiro
            if (layers[i].Id.StartsWith(HostLayerPrefix, StringComparison.Ordinal))
                continue;

            if (!atlas.TryGetRegion(layers[i].Id, out var region))
                return false;

            bound[count] = atlas.Sprite(region);
            at[count] = layers[i].Position;
            size[count] = layers[i].Scale;
            count++;
        }

        sprites = bound[..count];
        positions = at[..count];
        scales = size[..count];
        return true;
    }

    private void BindEffects()
    {
        Vfx = _vfxAtlas is { } vfx
            ? new VfxSpriteSet(Find(vfx, "vfx_star"), Find(vfx, "vfx_sparkle"), Find(vfx, "vfx_bubble"),
                Find(vfx, "vfx_confetti_1"), Find(vfx, "vfx_confetti_2"), Find(vfx, "vfx_confetti_3"))
            : default;

        _cloudA = Effect("vfx_cloud_1");
        _cloudB = Effect("vfx_cloud_2");
        _moon = Effect("vfx_moon");
        _godray = Effect("vfx_godray");
        _leafA = Effect("vfx_leaf_1");
        _leafB = Effect("vfx_leaf_2");
        _firefly = Effect("vfx_firefly");
        _ripple = Effect("vfx_ripple");
        _vignette = Effect("vfx_vignette");
        _paperGrain = _polishAtlas is { } polA ? Find(polA, "vfx_toon_paper_grain") : default;
        _stageVignette = _polishAtlas is { } polB ? Find(polB, "vfx_toon_vignette") : default;

        ReadingCard = _zonaAtlas is { } zona && _zonaMargins is { } margins && zona.TryGetRegion(ZonaARegion, out var region)
            && margins.IsValidFor(zona.GetLogicalSize(region))
            ? new NineSliceSprite(zona, region, margins)
            : null;
    }

    private ToonSprite Effect(string id) => _vfxAtlas is { } vfx ? Find(vfx, id) : default;

    private static ToonSprite Find(ToonAtlas atlas, string id) =>
        atlas.TryGetRegion(id, out var region) ? atlas.Sprite(region) : default;

    private static NineSliceMargins? TryReadZonaMargins(string directory) =>
        IllustratedUiKit.TryReadSlices(directory, ZonaAContext) is { } slices && slices.TryGetValue(ZonaARegion, out var margins)
            ? margins
            : null;
}
