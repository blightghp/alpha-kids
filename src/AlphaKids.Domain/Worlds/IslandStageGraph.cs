using System.Numerics;
using AlphaKids.Domain.Adaptive;
using AlphaKids.Domain.Common;
using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Simulation;

namespace AlphaKids.Domain.Worlds;

/// <summary>Functional role of a station node inside an island's panoramic stage-progression graph (ADR-0007).</summary>
public enum StageNodeKind
{
    /// <summary>Core curriculum milestone advancing along the island's primary phonics trail.</summary>
    Regular = 0,
    /// <summary>Supportive detour bridge unlocked automatically when a dyslexia error pattern is flagged.</summary>
    Remediation = 1,
    /// <summary>Secret golden star detour unlocked by collecting stars across the island.</summary>
    Bonus = 2,
    /// <summary>Culminating capstone station celebrating mastery of the island and opening the next world.</summary>
    BossGate = 3,
}

/// <summary>Visual styling applied to curved Bézier trails linking stages inside a biome.</summary>
public enum StageTrailStyle
{
    SandFootprints = 0,
    AmazonBoardwalk = 1,
    FestiveCobblestone = 2,
    RiverSuspensionBridge = 3,
    FireflyLanternPath = 4,
}

/// <summary>One interactive station node on an island's graph map (<c>V_w</c>).</summary>
public sealed record StageNode(
    string Id,
    int WorldId,
    int Order,
    string Title,
    string Subtitle,
    StageNodeKind Kind,
    Vector2 NormalizedPos,
    IReadOnlyList<SkillId> Skills,
    ExerciseType? PreferredType = null,
    int RequiredStarsToUnlock = 0,
    string? RemediationPattern = null);

/// <summary>Directed curved trail connecting two stages (<c>E_w</c>) with normalized cubic Bézier control handles.</summary>
public sealed record StageEdge(
    string FromId,
    string ToId,
    Vector2 Control1,
    Vector2 Control2,
    bool IsSuspensionBridge = false);

/// <summary>
/// Directed acyclic graph <c>G_w = (V_w, E_w)</c> representing an island's interactive stage-progression map
/// (ADR-0007, MATH_AND_SYSTEMS_SPEC §4.1). Supports BFS shortest-path routing, arc-length Bézier curve generation,
/// and adaptive unlock rules for Regular, Remediation, Bonus, and BossGate stations.
/// </summary>
public sealed class IslandStageMap
{
    private readonly Dictionary<string, StageNode> _nodesById;

    public IslandStageMap(
        int worldId,
        WorldTheme theme,
        StageTrailStyle trailStyle,
        IReadOnlyList<StageNode> nodes,
        IReadOnlyList<StageEdge> edges)
    {
        WorldId = worldId;
        Theme = theme;
        TrailStyle = trailStyle;
        Nodes = nodes ?? throw new ArgumentNullException(nameof(nodes));
        Edges = edges ?? throw new ArgumentNullException(nameof(edges));
        _nodesById = nodes.ToDictionary(n => n.Id, StringComparer.OrdinalIgnoreCase);
    }

    public int WorldId { get; }
    public WorldTheme Theme { get; }
    public StageTrailStyle TrailStyle { get; }
    public IReadOnlyList<StageNode> Nodes { get; }
    public IReadOnlyList<StageEdge> Edges { get; }

    public StageNode StartNode => Nodes[0];

    public StageNode? TryGetNode(string? stageId) =>
        !string.IsNullOrWhiteSpace(stageId) && _nodesById.TryGetValue(stageId, out var node) ? node : null;

    /// <summary>Converts a node's normalized position (0..1) into virtual screen coordinates inside <paramref name="mapBounds"/>.</summary>
    public static Vector2 ToScreen(Vector2 normalizedPos, Vector2 boundsOrigin, Vector2 boundsSize) =>
        new(boundsOrigin.X + (normalizedPos.X * boundsSize.X), boundsOrigin.Y + (normalizedPos.Y * boundsSize.Y));

    /// <summary>Builds an arc-length-parameterized <see cref="CubicBezierPath2D"/> for an edge inside the viewport bounds.</summary>
    public CubicBezierPath2D BuildEdgeCurve(StageEdge edge, Vector2 boundsOrigin, Vector2 boundsSize)
    {
        ArgumentNullException.ThrowIfNull(edge);
        var from = _nodesById[edge.FromId];
        var to = _nodesById[edge.ToId];
        return new CubicBezierPath2D(
            ToScreen(from.NormalizedPos, boundsOrigin, boundsSize),
            ToScreen(edge.Control1, boundsOrigin, boundsSize),
            ToScreen(edge.Control2, boundsOrigin, boundsSize),
            ToScreen(to.NormalizedPos, boundsOrigin, boundsSize));
    }

    /// <summary>Computes the set of currently unlocked stage IDs for <paramref name="profile"/> in this island.</summary>
    public HashSet<string> GetUnlockedStageIds(ChildProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var unlocked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (Nodes.Count == 0) return unlocked;

        // First station of the island is always open
        unlocked.Add(StartNode.Id);

        // Already completed or attempted stages stay unlocked
        foreach (var node in Nodes)
        {
            if (profile.Stages.TryGetValue(node.Id, out var rec) && rec.BestStars > 0)
                unlocked.Add(node.Id);
        }

        // Compute total stars earned on this island & active dyslexia error patterns
        var islandStars = GetTotalStars(profile);
        var flaggedPatterns = new HashSet<string>(
            ErrorPatternAnalyzer.Analyze(profile).Select(p => p.Pattern),
            StringComparer.OrdinalIgnoreCase);

        // Evaluate outgoing edges iteratively until fixed point
        bool changed;
        do
        {
            changed = false;
            foreach (var edge in Edges)
            {
                if (!unlocked.Contains(edge.FromId) || unlocked.Contains(edge.ToId))
                    continue;

                if (!_nodesById.TryGetValue(edge.ToId, out var target))
                    continue;

                var parentCompleted = profile.Stages.TryGetValue(edge.FromId, out var pRec) && pRec.BestStars >= 1;
                var parentHighStars = pRec is not null && pRec.BestStars >= 2;
                var parentSkillsMastered = _nodesById.TryGetValue(edge.FromId, out var parentNode)
                    && parentNode.Skills.Count > 0
                    && parentNode.Skills.All(sk => profile.Skills.TryGetValue(sk.Value, out var st) && st.Mastered);

                var shouldUnlock = target.Kind switch
                {
                    StageNodeKind.Regular or StageNodeKind.BossGate => parentCompleted || parentSkillsMastered,
                    StageNodeKind.Bonus => (target.RequiredStarsToUnlock > 0 && islandStars >= target.RequiredStarsToUnlock)
                                           || parentHighStars,
                    StageNodeKind.Remediation => parentCompleted
                                                 || (!string.IsNullOrEmpty(target.RemediationPattern)
                                                     && flaggedPatterns.Contains(target.RemediationPattern)),
                    _ => parentCompleted,
                };

                if (shouldUnlock && unlocked.Add(target.Id))
                    changed = true;
            }
        }
        while (changed);

        return unlocked;
    }

    /// <summary>Returns the recommended frontier station for the child to play next on this island.</summary>
    public string GetRecommendedStageId(ChildProfile profile)
    {
        var unlocked = GetUnlockedStageIds(profile);

        // Prioritize unlocked remediation bridge if its error pattern is actively flagged and not yet completed with 2+ stars
        var flagged = new HashSet<string>(
            ErrorPatternAnalyzer.Analyze(profile).Select(p => p.Pattern),
            StringComparer.OrdinalIgnoreCase);

        foreach (var node in Nodes)
        {
            if (node.Kind == StageNodeKind.Remediation
                && unlocked.Contains(node.Id)
                && !string.IsNullOrEmpty(node.RemediationPattern)
                && flagged.Contains(node.RemediationPattern)
                && GetBestStars(profile, node.Id) < 2)
            {
                return node.Id;
            }
        }

        // Next, pick the earliest unlocked Regular/BossGate node with 0 stars
        foreach (var node in Nodes.OrderBy(n => n.Order))
        {
            if (unlocked.Contains(node.Id) && GetBestStars(profile, node.Id) == 0)
                return node.Id;
        }

        // Otherwise, pick the last visited unlocked station or the BossGate
        if (profile.LastStageByWorld.TryGetValue(WorldId, out var lastId) && unlocked.Contains(lastId))
            return lastId;

        return Nodes[^1].Id;
    }

    /// <summary>
    /// Computes the shortest undirected path between two stages in the island graph via BFS so the avatar can
    /// walk smoothly back and forth along existing curved trails (returns ordered list of stage IDs including endpoints).
    /// </summary>
    public IReadOnlyList<string> FindShortestPath(string fromStageId, string toStageId, IReadOnlySet<string>? allowedNodeIds = null)
    {
        if (string.IsNullOrWhiteSpace(fromStageId) || string.IsNullOrWhiteSpace(toStageId)
            || !_nodesById.ContainsKey(fromStageId) || !_nodesById.ContainsKey(toStageId))
            return [];

        if (string.Equals(fromStageId, toStageId, StringComparison.OrdinalIgnoreCase))
            return [fromStageId];

        // Build adjacency list treating unlocked trails as bidirectional walkways for the avatar
        var adj = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in Edges)
        {
            if (allowedNodeIds is not null && (!allowedNodeIds.Contains(e.FromId) || !allowedNodeIds.Contains(e.ToId)))
                continue;

            if (!adj.TryGetValue(e.FromId, out var fwd))
                adj[e.FromId] = fwd = [];
            fwd.Add(e.ToId);

            if (!adj.TryGetValue(e.ToId, out var rev))
                adj[e.ToId] = rev = [];
            rev.Add(e.FromId);
        }

        var prev = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<string>();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { fromStageId };
        queue.Enqueue(fromStageId);

        while (queue.Count > 0)
        {
            var cur = queue.Dequeue();
            if (!adj.TryGetValue(cur, out var neighbors)) continue;

            foreach (var next in neighbors)
            {
                if (!visited.Add(next)) continue;
                prev[next] = cur;
                if (string.Equals(next, toStageId, StringComparison.OrdinalIgnoreCase))
                {
                    var path = new List<string>();
                    var step = toStageId;
                    while (true)
                    {
                        path.Add(step);
                        if (string.Equals(step, fromStageId, StringComparison.OrdinalIgnoreCase))
                            break;
                        step = prev[step];
                    }

                    path.Reverse();
                    return path;
                }

                queue.Enqueue(next);
            }
        }

        return [];
    }

    /// <summary>Finds the edge connecting <paramref name="a"/> and <paramref name="b"/> (in either direction) and indicates whether traversal is reversed.</summary>
    public (StageEdge? Edge, bool Reversed) FindEdgeBetween(string a, string b)
    {
        foreach (var e in Edges)
        {
            if (string.Equals(e.FromId, a, StringComparison.OrdinalIgnoreCase)
                && string.Equals(e.ToId, b, StringComparison.OrdinalIgnoreCase))
                return (e, false);

            if (string.Equals(e.FromId, b, StringComparison.OrdinalIgnoreCase)
                && string.Equals(e.ToId, a, StringComparison.OrdinalIgnoreCase))
                return (e, true);
        }

        return (null, false);
    }

    public int GetBestStars(ChildProfile profile, string stageId) =>
        profile.Stages.TryGetValue(stageId, out var rec) ? Math.Clamp(rec.BestStars, 0, 3) : 0;

    public int GetTotalStars(ChildProfile profile)
    {
        var sum = 0;
        foreach (var node in Nodes)
            sum += GetBestStars(profile, node.Id);
        return sum;
    }

    public int MaxPossibleStars => Nodes.Count * 3;
}

/// <summary>Curated panoramic stage-progression graphs for all 5 Brazilian islands (35 total stages).</summary>
public static class IslandStageCatalog
{
    private static SkillId S(string v) => new(v);
    private static Vector2 V(float x, float y) => new(x, y);

    public static readonly IReadOnlyList<IslandStageMap> All =
    [
        BuildPraia(),
        BuildFloresta(),
        BuildArraial(),
        BuildRio(),
        BuildFolclore(),
    ];

    public static IslandStageMap Get(int worldId) =>
        All.FirstOrDefault(m => m.WorldId == worldId) ?? All[0];

    public static StageNode? FindStage(int worldId, string? stageId) =>
        Get(worldId).TryGetNode(stageId);

    private static IslandStageMap BuildPraia()
    {
        List<StageNode> nodes =
        [
            new("p1_rimas", 1, 1, "Rimas na Areia", "Ouça sons que combinam", StageNodeKind.Regular,
                V(0.11f, 0.72f), [S("PA.RIMA")], ExerciseType.Rhyme),
            new("p2_silabas", 1, 2, "Palmas das Ondas", "Conte os pedacinhos das palavras", StageNodeKind.Regular,
                V(0.27f, 0.44f), [S("PA.SILABAS")], ExerciseType.SyllableCount),
            new("p3_som_inicial", 1, 3, "Eco das Conchas", "Junte os sons na fábrica", StageNodeKind.Regular,
                V(0.45f, 0.66f), [S("PA.SOM_INICIAL")], ExerciseType.PhonemeBlend),
            new("p4_vogais_ae", 1, 4, "Ilhota do A e E", "Conhecendo as letras A e E", StageNodeKind.Regular,
                V(0.58f, 0.34f), [S("L.A"), S("L.E")], ExerciseType.LetterSound),
            new("p5_vogais_iou", 1, 5, "Enseada do I, O e U", "Completando todas as vogais", StageNodeKind.Regular,
                V(0.75f, 0.62f), [S("L.I"), S("L.O"), S("L.U")], ExerciseType.LetterTrace),
            new("p_bonus_estrelas", 1, 6, "Tesouro das Vogais", "Desafio bônus brilhante!", StageNodeKind.Bonus,
                V(0.71f, 0.16f), [S("L.A"), S("L.E"), S("L.I"), S("L.O"), S("L.U")], ExerciseType.LetterSound, RequiredStarsToUnlock: 5),
            new("p_boss_farol", 1, 7, "Farol das Vogais", "Grande desafio da praia!", StageNodeKind.BossGate,
                V(0.90f, 0.38f), [S("PA.RIMA"), S("PA.SILABAS"), S("L.A"), S("L.E"), S("L.I"), S("L.O"), S("L.U")]),
        ];

        List<StageEdge> edges =
        [
            new("p1_rimas", "p2_silabas", V(0.15f, 0.52f), V(0.21f, 0.46f)),
            new("p2_silabas", "p3_som_inicial", V(0.35f, 0.43f), V(0.38f, 0.64f)),
            new("p3_som_inicial", "p4_vogais_ae", V(0.51f, 0.62f), V(0.51f, 0.41f)),
            new("p4_vogais_ae", "p5_vogais_iou", V(0.66f, 0.37f), V(0.68f, 0.59f)),
            new("p4_vogais_ae", "p_bonus_estrelas", V(0.60f, 0.24f), V(0.63f, 0.19f)),
            new("p5_vogais_iou", "p_boss_farol", V(0.83f, 0.60f), V(0.87f, 0.48f), IsSuspensionBridge: true),
        ];

        return new IslandStageMap(1, WorldTheme.Praia, StageTrailStyle.SandFootprints, nodes, edges);
    }

    private static IslandStageMap BuildFloresta()
    {
        List<StageNode> nodes =
        [
            new("f1_labiais", 2, 1, "Trilha F, V, M e N", "Primeiras consoantes e famílias", StageNodeKind.Regular,
                V(0.10f, 0.68f), [S("L.F"), S("S.F"), S("L.V"), S("S.V"), S("L.M"), S("S.M"), S("L.N"), S("S.N")], ExerciseType.LetterSound),
            new("f2_liquidas", 2, 2, "Cachoeira L, S, J e Z", "Sons que deslizam na floresta", StageNodeKind.Regular,
                V(0.26f, 0.38f), [S("L.L"), S("S.L"), S("L.S"), S("S.S"), S("L.J"), S("S.J"), S("L.Z"), S("S.Z")], ExerciseType.SyllableHunt),
            new("f3_oclusivas", 2, 3, "Clareira P, B, T e D", "Consoantes firmes e sílabas", StageNodeKind.Regular,
                V(0.45f, 0.62f), [S("L.P"), S("S.P"), S("L.B"), S("S.B"), S("L.T"), S("S.T"), S("L.D"), S("S.D")], ExerciseType.SyllableHunt),
            new("f4_remed_espelho", 2, 4, "Ponte do Espelho", "Treino calmo de B, D, P e Q", StageNodeKind.Remediation,
                V(0.46f, 0.22f), [S("D.ESPELHADAS"), S("L.B"), S("L.D"), S("L.P")], ExerciseType.MirrorLetters, RemediationPattern: ErrorPatternAnalyzer.PatternMirror),
            new("f5_velares", 2, 5, "Copa C, G, R, X e H", "Completando o alfabeto!", StageNodeKind.Regular,
                V(0.64f, 0.44f), [S("L.C"), S("S.C"), S("L.G"), S("S.G"), S("L.R"), S("S.R"), S("L.X"), S("S.X"), S("L.H"), S("S.H")], ExerciseType.LetterTrace),
            new("f6_familias", 2, 6, "Ponte das Sílabas", "Complete as sílabas da floresta", StageNodeKind.Regular,
                V(0.76f, 0.72f), [S("S.M"), S("S.P"), S("S.B"), S("S.L"), S("S.T"), S("S.C"), S("S.R")], ExerciseType.SyllableCloze),
            new("f_bonus_araras", 2, 7, "Memória das Araras", "Pares mágicos na copa!", StageNodeKind.Bonus,
                V(0.74f, 0.17f), [S("S.F"), S("S.V"), S("S.S"), S("S.J"), S("S.G")], ExerciseType.MemoryMatch, RequiredStarsToUnlock: 6),
            new("f_boss_samauma", 2, 8, "Grande Samaúma", "Portão mestre da floresta!", StageNodeKind.BossGate,
                V(0.91f, 0.42f), [S("S.M"), S("S.B"), S("S.P"), S("S.T"), S("S.D"), S("S.C"), S("S.L"), S("S.R")]),
        ];

        List<StageEdge> edges =
        [
            new("f1_labiais", "f2_liquidas", V(0.15f, 0.48f), V(0.20f, 0.40f)),
            new("f2_liquidas", "f3_oclusivas", V(0.35f, 0.40f), V(0.37f, 0.59f), IsSuspensionBridge: true),
            new("f2_liquidas", "f4_remed_espelho", V(0.34f, 0.25f), V(0.40f, 0.22f), IsSuspensionBridge: true),
            new("f3_oclusivas", "f5_velares", V(0.54f, 0.60f), V(0.57f, 0.48f)),
            new("f5_velares", "f6_familias", V(0.68f, 0.57f), V(0.71f, 0.68f)),
            new("f5_velares", "f_bonus_araras", V(0.68f, 0.29f), V(0.70f, 0.22f)),
            new("f6_familias", "f_boss_samauma", V(0.84f, 0.68f), V(0.88f, 0.52f), IsSuspensionBridge: true),
        ];

        return new IslandStageMap(2, WorldTheme.Floresta, StageTrailStyle.AmazonBoardwalk, nodes, edges);
    }

    private static IslandStageMap BuildArraial()
    {
        List<StageNode> nodes =
        [
            new("a1_cvcv", 3, 1, "Barraquinha das Palavras", "Lendo palavras de 2 sílabas", StageNodeKind.Regular,
                V(0.11f, 0.66f), [S("W.CVCV")], ExerciseType.WordBuild),
            new("a2_cvcvcv", 3, 2, "Quadrilha das Palavras", "Palavras de 3 sílabas!", StageNodeKind.Regular,
                V(0.29f, 0.42f), [S("W.CVCVCV")], ExerciseType.WordRead),
            new("a3_remed_espelho", 3, 3, "Espelho da Fogueira", "Atenção ao B, D, P e Q", StageNodeKind.Remediation,
                V(0.43f, 0.20f), [S("D.ESPELHADAS")], ExerciseType.MirrorLetters, RemediationPattern: ErrorPatternAnalyzer.PatternMirror),
            new("a4_remed_vozeamento", 3, 4, "Pescaria P/B e F/V", "Ouvindo sons parecidos", StageNodeKind.Remediation,
                V(0.49f, 0.72f), [S("D.SURDAS_SONORAS")], ExerciseType.WordListen, RemediationPattern: ErrorPatternAnalyzer.PatternVoicing),
            new("a5_leitura", 3, 5, "Livro do Arraial", "Lendo palavras com autonomia", StageNodeKind.Regular,
                V(0.67f, 0.46f), [S("W.CVCV"), S("W.CVCVCV")], ExerciseType.WordRead),
            new("a_bonus_baloes", 3, 6, "Escada Mágica", "Troque uma letra e suba!", StageNodeKind.Bonus,
                V(0.74f, 0.18f), [S("W.CVCV"), S("D.SURDAS_SONORAS")], ExerciseType.WordLadder, RequiredStarsToUnlock: 5),
            new("a_boss_fogueira", 3, 7, "Grande Fogueira", "Grande celebração junina!", StageNodeKind.BossGate,
                V(0.90f, 0.54f), [S("W.CVCV"), S("W.CVCVCV"), S("D.ESPELHADAS"), S("D.SURDAS_SONORAS")]),
        ];

        List<StageEdge> edges =
        [
            new("a1_cvcv", "a2_cvcvcv", V(0.17f, 0.50f), V(0.23f, 0.44f)),
            new("a2_cvcvcv", "a3_remed_espelho", V(0.35f, 0.29f), V(0.38f, 0.22f)),
            new("a2_cvcvcv", "a4_remed_vozeamento", V(0.38f, 0.56f), V(0.42f, 0.68f)),
            new("a2_cvcvcv", "a5_leitura", V(0.48f, 0.42f), V(0.57f, 0.45f)),
            new("a5_leitura", "a_bonus_baloes", V(0.70f, 0.30f), V(0.72f, 0.23f)),
            new("a5_leitura", "a_boss_fogueira", V(0.78f, 0.48f), V(0.84f, 0.52f)),
        ];

        return new IslandStageMap(3, WorldTheme.Arraial, StageTrailStyle.FestiveCobblestone, nodes, edges);
    }

    private static IslandStageMap BuildRio()
    {
        List<StageNode> nodes =
        [
            new("r1_ch_lh", 4, 1, "Margem do CH e LH", "Primeiros dígrafos mágicos", StageNodeKind.Regular,
                V(0.11f, 0.66f), [S("G.CH"), S("G.LH")], ExerciseType.WordBuild),
            new("r2_nh_rr", 4, 2, "Correnteza NH e RR", "Sons fortes e suaves", StageNodeKind.Regular,
                V(0.28f, 0.38f), [S("G.NH"), S("G.RR")], ExerciseType.WordRead),
            new("r3_ss_qu", 4, 3, "Curva do SS e QU/GU", "Desvendando SS, QU e GU", StageNodeKind.Regular,
                V(0.48f, 0.66f), [S("G.SS"), S("G.QU_GU")], ExerciseType.WordListen),
            new("r4_nasais", 4, 4, "Lagoa dos Sons Nasais", "Ã, ÃO, AN, EN, IN, ON, UN", StageNodeKind.Regular,
                V(0.62f, 0.34f), [S("C.NASAL")], ExerciseType.WordBuild),
            new("r5_encontros", 4, 5, "Cachoeira dos Encontros", "Encontros consonantais", StageNodeKind.Regular,
                V(0.76f, 0.64f), [S("C.CVC"), S("C.CCV")], ExerciseType.WordRead),
            new("r_bonus_botos", 4, 6, "Memória dos Botos", "Pares de ouro no rio!", StageNodeKind.Bonus,
                V(0.72f, 0.16f), [S("G.CH"), S("G.LH"), S("G.NH"), S("C.NASAL")], ExerciseType.MemoryMatch, RequiredStarsToUnlock: 6),
            new("r_boss_encontro", 4, 7, "Encontro das Águas", "Mestre dos dígrafos!", StageNodeKind.BossGate,
                V(0.91f, 0.40f), [S("G.CH"), S("G.LH"), S("G.NH"), S("G.RR"), S("G.SS"), S("G.QU_GU"), S("C.NASAL"), S("C.CVC"), S("C.CCV")]),
        ];

        List<StageEdge> edges =
        [
            new("r1_ch_lh", "r2_nh_rr", V(0.17f, 0.48f), V(0.22f, 0.41f), IsSuspensionBridge: true),
            new("r2_nh_rr", "r3_ss_qu", V(0.37f, 0.44f), V(0.41f, 0.60f), IsSuspensionBridge: true),
            new("r3_ss_qu", "r4_nasais", V(0.54f, 0.56f), V(0.57f, 0.42f)),
            new("r4_nasais", "r5_encontros", V(0.69f, 0.40f), V(0.71f, 0.56f), IsSuspensionBridge: true),
            new("r4_nasais", "r_bonus_botos", V(0.66f, 0.23f), V(0.69f, 0.18f)),
            new("r5_encontros", "r_boss_encontro", V(0.84f, 0.60f), V(0.88f, 0.49f), IsSuspensionBridge: true),
        ];

        return new IslandStageMap(4, WorldTheme.Rio, StageTrailStyle.RiverSuspensionBridge, nodes, edges);
    }

    private static IslandStageMap BuildFolclore()
    {
        List<StageNode> nodes =
        [
            new("s1_frases_curtas", 5, 1, "Varanda do Saci", "Primeiras frases brasileiras", StageNodeKind.Regular,
                V(0.12f, 0.66f), [S("F.FRASE_SIMPLES")], ExerciseType.SentenceRead),
            new("s2_frases_vivas", 5, 2, "Trem das Frases", "Monte frases com fluência", StageNodeKind.Regular,
                V(0.33f, 0.42f), [S("F.FRASE_SIMPLES"), S("F.COMPREENSAO")], ExerciseType.SentenceBuild),
            new("s3_remed_fluencia", 5, 3, "Caminho Calmo", "Reforço suave de sílabas", StageNodeKind.Remediation,
                V(0.44f, 0.72f), [S("W.CVCVCV"), S("F.FRASE_SIMPLES")], ExerciseType.SyllableCloze, RemediationPattern: ErrorPatternAnalyzer.PatternSyllableOrder),
            new("s4_compreensao", 5, 4, "Histórias da Mata", "Compreendendo o sentido", StageNodeKind.Regular,
                V(0.60f, 0.48f), [S("F.COMPREENSAO")], ExerciseType.SentenceRead),
            new("s_bonus_vagalumes", 5, 5, "Adivinhas do Saci", "Charadas rimadas mágicas!", StageNodeKind.Bonus,
                V(0.72f, 0.19f), [S("F.COMPREENSAO")], ExerciseType.RiddleRead, RequiredStarsToUnlock: 4),
            new("s_boss_coroa", 5, 6, "Coroa do Leitor", "Grande final do folclore!", StageNodeKind.BossGate,
                V(0.89f, 0.46f), [S("F.FRASE_SIMPLES"), S("F.COMPREENSAO")], ExerciseType.SentenceRead),
        ];

        List<StageEdge> edges =
        [
            new("s1_frases_curtas", "s2_frases_vivas", V(0.20f, 0.50f), V(0.26f, 0.44f)),
            new("s2_frases_vivas", "s3_remed_fluencia", V(0.37f, 0.56f), V(0.40f, 0.67f)),
            new("s2_frases_vivas", "s4_compreensao", V(0.45f, 0.42f), V(0.52f, 0.46f)),
            new("s4_compreensao", "s_bonus_vagalumes", V(0.65f, 0.31f), V(0.68f, 0.24f)),
            new("s4_compreensao", "s_boss_coroa", V(0.73f, 0.47f), V(0.81f, 0.46f)),
        ];

        return new IslandStageMap(5, WorldTheme.Folclore, StageTrailStyle.FireflyLanternPath, nodes, edges);
    }
}
