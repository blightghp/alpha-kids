using System.Numerics;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Core;

namespace AlphaKids.Game.Toon;

/// <summary>Estado visual de um nó de etapa no mapa ilustrado.</summary>
public enum IslandNodeArt
{
    Locked = 0,
    Available = 1,
    Done = 2,
    Bonus = 3,
    Boss = 4,
}

/// <summary>
/// Arte do mapa ilustrado de uma ilha: o contexto <c>island_map_islNN</c> (fundo pintado e, quando houver, anfitrião,
/// bônus, chefe e medalhão da ilha) e as peças comuns de <c>island_map_ui</c>, dispostas por
/// <c>island_map_islNN.layout.json</c>. Só carrega se o arquivo der posição a todas as etapas e todas as peças
/// obrigatórias existirem; senão o mapa fica no 3D vetorial. Só um mapa de ilha fica residente:
/// <see cref="Release"/> descarrega ao sair.
/// </summary>
public sealed class IslandMapArt
{
    public const string UiContext = "island_map_ui";

    /// <summary>Insígnias das ilhas (opcional: sem o atlas o mapa pintado segue sem elas).</summary>
    public const string MedalContext = "typo_medals";

    /// <summary>Passo entre as marcas da trilha, em px da tela virtual.</summary>
    private const float DotSpacing = 24f;

    private const float DefaultNodeSize = 96f;

    private static readonly string[] RequiredUi =
    [
        "map_node_locked", "map_node_available", "map_node_done", "map_node_bonus", "map_node_boss",
        "map_lock", "map_star_full", "map_star_empty", "map_dot", "map_halo",
    ];

    private readonly ToonSceneLayout _layout;
    private readonly string _context;
    private readonly string _prefix;
    private readonly Vector2[] _nodePositions;
    private readonly Vector2[] _dotPositions;
    private readonly int[] _dotEdge;

    private ToonAtlas? _island;
    private ToonAtlas? _ui;
    private ToonAtlas? _medals;
    private ToonSprite[] _layers = [];
    private ToonSprite _nodeLocked;
    private ToonSprite _nodeAvailable;
    private ToonSprite _nodeDone;
    private ToonSprite _nodeBonus;
    private ToonSprite _nodeBoss;
    private GraphicsQualityLevel _boundLevel;
    private float _boundScale;
    private bool _bindFailed;
    private bool _released;

    private IslandMapArt(ToonSceneLayout layout, string prefix, Vector2[] nodePositions, Vector2[] dotPositions, int[] dotEdge)
    {
        _layout = layout;
        _context = layout.Context;
        _prefix = prefix;
        _nodePositions = nodePositions;
        _dotPositions = dotPositions;
        _dotEdge = dotEdge;
        NodeSize = layout.NodeSize > 0f ? layout.NodeSize : DefaultNodeSize;
    }

    /// <summary>Diâmetro desenhado dos nós.</summary>
    public float NodeSize { get; }

    public static string ContextFor(int worldId) => $"island_map_isl0{Math.Clamp(worldId, 1, 9)}";

    public ToonSprite Lock { get; private set; }

    public ToonSprite StarFull { get; private set; }

    public ToonSprite StarEmpty { get; private set; }

    public ToonSprite Dot { get; private set; }

    public ToonSprite Halo { get; private set; }

    /// <summary>Anfitrião pintado da ilha; vazio quando a ilha usa o anfitrião animado ou vetorial.</summary>
    public ToonSprite Host { get; private set; }

    /// <summary>Insígnia conquistada da ilha (letra de recompensa); vazia sem o atlas.</summary>
    public ToonSprite Medal { get; private set; }

    /// <summary>Insígnia ainda bloqueada (medalhão com cadeado); vazia sem o atlas.</summary>
    public ToonSprite MedalLocked { get; private set; }

    /// <summary>Posições das marcas da trilha, na tela virtual.</summary>
    public ReadOnlySpan<Vector2> Dots => _dotPositions;

    /// <summary>Aresta (índice em <see cref="IslandStageMap.Edges"/>) de cada marca da trilha.</summary>
    public ReadOnlySpan<int> DotEdges => _dotEdge;

    /// <summary>Centro da etapa de índice <paramref name="nodeIndex"/> em <see cref="IslandStageMap.Nodes"/>.</summary>
    public Vector2 NodePosition(int nodeIndex) => _nodePositions[nodeIndex];

    /// <summary>Carrega a arte da ilha conforme o perfil; nulo mantém o mapa 3D.</summary>
    public static IslandMapArt? TryLoad(GameServices services, IslandStageMap map, GraphicsQualityProfile profile)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(profile);

        var library = services.ToonAtlases;
        var context = ContextFor(map.WorldId);
        if (ToonSceneLayout.TryRead(library.AtlasDirectory, context) is not { } layout)
            return null;

        var positions = new Vector2[map.Nodes.Count];
        for (var i = 0; i < map.Nodes.Count; i++)
        {
            if (!layout.TryGetNode(map.Nodes[i].Id, out positions[i]))
                return null;
        }

        BuildTrail(map, positions, layout.NodeSize > 0f ? layout.NodeSize : DefaultNodeSize, out var dots, out var edges);
        var art = new IslandMapArt(layout, $"map_isl0{Math.Clamp(map.WorldId, 1, 9)}", positions, dots, edges);

        // Cena nova: o contexto da ilha entra pela política do perfil; as peças comuns vão junto sem despejar
        if (!services.AtlasPreload.ActivateContext(context, profile, profile.WorldRenderScale).IsLoaded)
            return null;

        library.Load(UiContext, profile.ToToonRenderProfile(), profile.WorldRenderScale);
        LoadMedals(library, profile);
        if (!art.Bind(library, profile))
        {
            art.Release(library);
            return null;
        }

        return art;
    }

    /// <summary>
    /// Confere os atlas a cada quadro sem alocar; se saíram da memória (troca de perfil ou despejo), carrega de novo.
    /// Falso quando a arte deixou de estar disponível.
    /// </summary>
    public bool EnsureResident(GameServices services, GraphicsQualityProfile profile)
    {
        if (_released)
            return false;

        var library = services.ToonAtlases;
        if (profile.Level == _boundLevel && MathF.Abs(profile.ToonAtlasScale - _boundScale) < 0.01f)
        {
            // Falha travada: sem E/S a cada quadro até o perfil mudar
            if (_bindFailed)
                return false;

            if (IsCurrent(library, _context, _island) && IsCurrent(library, UiContext, _ui)
                && (_medals is null || IsCurrent(library, MedalContext, _medals)))
            {
                return true;
            }
        }

        services.AtlasPreload.ActivateContext(_context, profile, profile.WorldRenderScale);
        library.Load(UiContext, profile.ToToonRenderProfile(), profile.WorldRenderScale);
        LoadMedals(library, profile);
        _bindFailed = !Bind(library, profile);
        return !_bindFailed;
    }

    /// <summary>Descarrega o mapa desta ilha e as peças comuns (chamado ao sair da cena; repetir não faz nada).</summary>
    public void Release(ToonAtlasLibrary library)
    {
        ArgumentNullException.ThrowIfNull(library);
        if (_released)
            return;

        _released = true;
        library.Unload(_context);
        library.Unload(UiContext);
        library.Unload(MedalContext);
        _island = null;
        _ui = null;
        _medals = null;
        _layers = [];
    }

    /// <summary>Peça do nó no estado pedido (chefe e bônus usam a versão da ilha quando existe).</summary>
    public ToonSprite NodeSprite(IslandNodeArt state) => state switch
    {
        IslandNodeArt.Locked => _nodeLocked,
        IslandNodeArt.Available => _nodeAvailable,
        IslandNodeArt.Done => _nodeDone,
        IslandNodeArt.Bonus => _nodeBonus,
        _ => _nodeBoss,
    };

    /// <summary>Camadas pintadas do fundo, na ordem do arquivo de disposição.</summary>
    public void DrawLayers(Raylib_cs.Color tint)
    {
        var layers = _layout.Layers;
        for (var i = 0; i < _layers.Length; i++)
            _layers[i].Draw(layers[i].Position, layers[i].Scale, 0f, tint);
    }

    /// <summary>A primeira camada esticada para cobrir a tela inteira (moldura escurecida atrás do mapa).</summary>
    public void DrawBackdrop(Vector2 screen, Raylib_cs.Color tint)
    {
        if (_layers.Length == 0)
            return;

        var sprite = _layers[0];
        var size = sprite.LogicalSize;
        if (size.X <= 0f || size.Y <= 0f)
            return;

        var scale = MathF.Max(screen.X / size.X, screen.Y / size.Y);
        var topLeft = (screen - (size * scale)) * 0.5f;
        sprite.Draw(topLeft + (sprite.Pivot * scale), scale, 0f, tint);
    }

    private static bool IsCurrent(ToonAtlasLibrary library, string context, ToonAtlas? bound) =>
        bound is not null && library.TryGetAtlas(context, out var atlas) && ReferenceEquals(atlas, bound);

    private bool Bind(ToonAtlasLibrary library, GraphicsQualityProfile profile)
    {
        _boundLevel = profile.Level;
        _boundScale = profile.ToonAtlasScale;
        _island = null;
        _ui = null;
        _layers = [];
        if (!library.TryGetAtlas(_context, out var island) || !library.TryGetAtlas(UiContext, out var ui))
            return false;

        var layers = _layout.Layers;
        var sprites = new ToonSprite[layers.Length];
        for (var i = 0; i < layers.Length; i++)
        {
            if (!island.TryGetRegion(layers[i].Id, out var region))
                return false;

            sprites[i] = island.Sprite(region);
        }

        foreach (var id in RequiredUi)
        {
            if (!ui.TryGetRegion(id, out _))
                return false;
        }

        _island = island;
        _ui = ui;
        _layers = sprites;
        _nodeLocked = Find(ui, "map_node_locked");
        _nodeAvailable = Find(ui, "map_node_available");
        _nodeDone = Find(ui, "map_node_done");
        _nodeBonus = FindOr(island, $"{_prefix}_node_bonus", ui, "map_node_bonus");
        _nodeBoss = FindOr(island, $"{_prefix}_node_boss", ui, "map_node_boss");
        Lock = Find(ui, "map_lock");
        StarFull = Find(ui, "map_star_full");
        StarEmpty = Find(ui, "map_star_empty");
        Dot = Find(ui, "map_dot");
        Halo = Find(ui, "map_halo");
        Host = Find(island, $"{_prefix}_host");
        _medals = library.TryGetAtlas(MedalContext, out var medals) ? medals : null;
        Medal = _medals is null ? default : Find(_medals, $"{_prefix}_medal");
        MedalLocked = _medals is null ? default : Find(_medals, $"{_prefix}_medal_locked");
        return true;
    }

    private static void LoadMedals(ToonAtlasLibrary library, GraphicsQualityProfile profile)
    {
        if (File.Exists(Path.Combine(library.AtlasDirectory, MedalContext + ".atlas.json")))
            library.Load(MedalContext, profile.ToToonRenderProfile(), profile.WorldRenderScale);
    }

    private static ToonSprite Find(ToonAtlas atlas, string id) =>
        atlas.TryGetRegion(id, out var region) ? atlas.Sprite(region) : default;

    private static ToonSprite FindOr(ToonAtlas first, string firstId, ToonAtlas second, string secondId)
    {
        var sprite = Find(first, firstId);
        return sprite.IsEmpty ? Find(second, secondId) : sprite;
    }

    // Marcas igualmente espaçadas sobre a curva de cada aresta, sem entrar nos nós; a curvatura vem do grafo da ilha
    private static void BuildTrail(IslandStageMap map, Vector2[] positions, float nodeSize, out Vector2[] dots, out int[] edges)
    {
        const int Samples = 96;
        var mapSize = new Vector2(1152f, 444f);
        var dotList = new List<Vector2>(128);
        var edgeList = new List<int>(128);
        var clear = (nodeSize * 0.5f) + 6f;

        for (var e = 0; e < map.Edges.Count; e++)
        {
            var edge = map.Edges[e];
            var fromIndex = IndexOf(map, edge.FromId);
            var toIndex = IndexOf(map, edge.ToId);
            if (fromIndex < 0 || toIndex < 0)
                continue;

            var from = positions[fromIndex];
            var to = positions[toIndex];
            var normFrom = map.Nodes[fromIndex].NormalizedPos;
            var normTo = map.Nodes[toIndex].NormalizedPos;
            var bend1 = (edge.Control1 - Vector2.Lerp(normFrom, normTo, 1f / 3f)) * mapSize;
            var bend2 = (edge.Control2 - Vector2.Lerp(normFrom, normTo, 2f / 3f)) * mapSize;
            var c1 = Vector2.Lerp(from, to, 1f / 3f) + bend1;
            var c2 = Vector2.Lerp(from, to, 2f / 3f) + bend2;

            var previous = from;
            var travelled = DotSpacing * 0.5f;
            for (var i = 1; i <= Samples; i++)
            {
                var point = Cubic(from, c1, c2, to, i / (float)Samples);
                travelled += Vector2.Distance(previous, point);
                previous = point;
                if (travelled < DotSpacing)
                    continue;

                travelled -= DotSpacing;
                if (Vector2.Distance(point, from) > clear && Vector2.Distance(point, to) > clear)
                {
                    dotList.Add(point);
                    edgeList.Add(e);
                }
            }
        }

        dots = [.. dotList];
        edges = [.. edgeList];
    }

    private static int IndexOf(IslandStageMap map, string id)
    {
        for (var i = 0; i < map.Nodes.Count; i++)
        {
            if (string.Equals(map.Nodes[i].Id, id, StringComparison.OrdinalIgnoreCase))
                return i;
        }

        return -1;
    }

    private static Vector2 Cubic(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float t)
    {
        var u = 1f - t;
        return (u * u * u * a) + (3f * u * u * t * b) + (3f * u * t * t * c) + (t * t * t * d);
    }
}
