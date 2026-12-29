using System.Globalization;
using System.Numerics;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.Scenes;

/// <summary>
/// Mapa de ilha <b>ilustrado</b> (Ilhas 1–5): fundo pintado, trilha pontilhada, nós de etapa em sprite e a Lalá voando
/// em 2D, com os mesmos cliques, HUD e cartão do mapa 3D. Sem a arte local (ou com um arquivo de disposição
/// incompleto) a cena usa o terreno vetorial de sempre.
/// </summary>
public sealed partial class IslandMapScene
{
    // Unidades do controlador de voo por pixel: o voo 2D usa o mesmo batimento e a mesma inclinação do 3D
    private const float FlightUnit = 100f;
    private const float FlightLift = 42f;
    private const float PaintedHostHeight = 124f;
    private const float PaintedHostFeet = 32f;
    private const float PaintedLabelMaxWidth = 206f;
    private const float PaintedLabelHeight = 26f;
    private const float PaintedStarsWidth = 76f;
    private const float PaintedStarsHeight = 28f;
    private const int StageAreaCount = 3;
    private const float MedalWidth = 50f;
    private const float PaintedBossScale = 1.14f;

    private static readonly Func<float, float, float> FlatGround = static (_, _) => 0f;
    private static readonly Color LockedDotTint = new(150, 140, 132, 170);
    private static readonly Color BackdropTint = new(128, 118, 136, 255);
    private static readonly Color BackdropVeil = new(38, 30, 52, 128);

    private IslandMapArt? _painted;
    private Vector2 _paintedHostAnchor;
    private string[] _orderLabels = [];
    private string? _bossStageId;

    /// <summary>Verdadeiro quando o mapa é o pintado.</summary>
    internal bool IsPainted => _painted is not null;

    /// <summary>Varal vetorial do Arraial: só sobre o terreno 3D, porque o mapa pintado já tem bandeirinhas.</summary>
    internal bool DrawsVectorBunting => _painted is null && _map.Theme == WorldTheme.Arraial;

    /// <summary>Sobre a pintura ficam só vaga-lumes e brasas: borboletas e libélulas vetoriais parecem defeito.</summary>
    internal bool DrawsAmbientFauna => _painted is null || _map.Theme is WorldTheme.Folclore or WorldTheme.Arraial;

    /// <summary>Verdadeiro quando o terreno 3D (o caminho sem a arte pintada) existe.</summary>
    internal bool HasTerrain => _praiaTerrain3D is not null || _biomeTerrain3D is not null;

    /// <summary>Etapa escolhida no mapa.</summary>
    internal string SelectedStageId => _selectedStageId;

    /// <summary>Diâmetro dos nós pintados; zero no mapa 3D.</summary>
    internal float PaintedNodeSize => _painted?.NodeSize ?? 0f;

    /// <summary>Centro da etapa na tela (mapa pintado ou 3D).</summary>
    internal Vector2 StageScreenPosition(string stageId) => GetNodeScreenPos(_map.TryGetNode(stageId) ?? _map.StartNode);

    /// <summary>Insígnia a mostrar (vazia sem a arte) e se o chefe da ilha já caiu.</summary>
    internal (ToonSprite Sprite, bool Earned) IslandMedal(ChildProfile profile)
    {
        if (_painted is not { } art)
            return (default, false);

        var earned = _bossStageId is not null && _map.GetBestStars(profile, _bossStageId) > 0;
        return (earned ? art.Medal : art.MedalLocked, earned);
    }

    // Medalhão com cadeado até o chefe cair; depois, a letra de recompensa com um brilho atrás
    private bool DrawIslandMedal(ChildProfile profile, Vector2 center)
    {
        var (sprite, earned) = IslandMedal(profile);
        if (sprite.IsEmpty)
            return false;

        if (earned)
            DrawCentered(_painted!.Halo, center, MedalWidth * 1.35f, Theme.Yellow.WithAlpha(0.75f));
        DrawCentered(sprite, center, MedalWidth, Color.White);
        return true;
    }

    private static Vector3 FlightPoint(Vector2 screen) => new(screen.X / FlightUnit, 0f, screen.Y / FlightUnit);

    private static Vector2 ScreenPoint(Vector3 flight) => new(flight.X * FlightUnit, flight.Z * FlightUnit);

    private bool TryEnterPainted(StageNode startNode)
    {
        _painted?.Release(Services.ToonAtlases);
        _painted = IslandMapArt.TryLoad(Services, _map, Services.QualityManager.ActiveProfile);
        if (_painted is null)
            return false;

        _orderLabels = new string[_map.Nodes.Count];
        for (var i = 0; i < _orderLabels.Length; i++)
            _orderLabels[i] = _map.Nodes[i].Order.ToString(CultureInfo.InvariantCulture);

        _bossStageId = null;
        foreach (var node in _map.Nodes)
        {
            if (node.Kind == StageNodeKind.BossGate)
                _bossStageId = node.Id;
        }

        _paintedHostAnchor = ChoosePaintedHostAnchor(_painted);
        _lalaFlight.SnapPerched(FlightPoint(PaintedNodePosition(startNode)), facingDir: 1f);
        _lastFlightPose = _lalaFlight.Update(0f, FlatGround);
        return true;
    }

    private Vector2 PaintedNodePosition(StageNode node)
    {
        for (var i = 0; i < _map.Nodes.Count; i++)
        {
            if (ReferenceEquals(_map.Nodes[i], node) || string.Equals(_map.Nodes[i].Id, node.Id, StringComparison.Ordinal))
                return _painted!.NodePosition(i);
        }

        return new Vector2(VirtualScreen.Width * 0.5f, VirtualScreen.Height * 0.5f);
    }

    // Área do anfitrião (o sprite desenhado, ou o mínimo de 96 px); os pés ficam abaixo do ponto do anfitrião
    private static Rectangle PaintedHostBounds(ToonSprite host, Vector2 anchor)
    {
        var size = host.LogicalSize;
        var width = size.Y > 0f ? size.X * (PaintedHostHeight / size.Y) : 0f;
        width = MathF.Max(width, ToonUiKit.MinChildTargetPx);
        return new Rectangle(anchor.X - (width * 0.5f), anchor.Y + PaintedHostFeet - PaintedHostHeight, width, PaintedHostHeight);
    }

    // O ponto do mapa em que o anfitrião e a placa do nome dele menos cobrem os nós, as estrelas e as placas das etapas;
    // no empate, o mais afastado delas
    private Vector2 ChoosePaintedHostAnchor(IslandMapArt art)
    {
        ReadOnlySpan<Vector2> candidates =
        [
            new(140f, 440f), new(1140f, 440f), new(140f, 250f), new(1140f, 250f), new(140f, 345f), new(1140f, 345f),
            new(140f, 486f), new(1140f, 486f), new(400f, 486f), new(880f, 486f), new(640f, 486f),
        ];

        var best = candidates[0];
        var bestCovered = float.MaxValue;
        var bestClearance = float.MinValue;
        Span<Rectangle> areas = stackalloc Rectangle[StageAreaCount];
        foreach (var candidate in candidates)
        {
            var body = PaintedHostBounds(art.Host, candidate);
            var tag = HostTagRect(candidate);
            var covered = 0f;
            var clearance = float.MaxValue;
            for (var i = 0; i < _map.Nodes.Count; i++)
            {
                FillStageAreas(art, i, areas);
                foreach (var area in areas)
                {
                    covered += Overlap(body, area) + Overlap(tag, area);
                    clearance = MathF.Min(clearance, MathF.Min(Gap(body, area), Gap(tag, area)));
                }
            }

            if (covered < bestCovered - 1f || (covered <= bestCovered + 1f && clearance > bestClearance))
            {
                bestCovered = covered;
                bestClearance = clearance;
                best = candidate;
            }
        }

        return best;
    }

    // Nó, estrelas e placa de nome de uma etapa
    private void FillStageAreas(IslandMapArt art, int index, Span<Rectangle> areas)
    {
        var node = art.NodePosition(index);
        var width = RestWidth(index);
        areas[0] = BodyRect(node, width);
        areas[1] = StarsRect(node, width);
        areas[2] = PaintedLabelRect(_map.Nodes[index], node, width);
    }

    private float RestWidth(int index) =>
        _painted!.NodeSize * (_map.Nodes[index].Kind == StageNodeKind.BossGate ? PaintedBossScale : 1f);

    private static Rectangle BodyRect(Vector2 node, float width) =>
        new(node.X - (width * 0.5f), node.Y - (width * 0.5f), width, width);

    private static Rectangle StarsRect(Vector2 node, float width) =>
        new(node.X - (PaintedStarsWidth * 0.5f), node.Y - (width * 0.5f) - PaintedStarsHeight, PaintedStarsWidth,
            PaintedStarsHeight);

    /// <summary>Anfitrião pintado e a placa do nome dele.</summary>
    internal (Rectangle Body, Rectangle Tag) PaintedHostAreas =>
        (PaintedHostBounds(_painted!.Host, _paintedHostAnchor), HostTagRect(_paintedHostAnchor));

    /// <summary>Nó, estrelas e placa da etapa de índice <paramref name="index"/> no mapa pintado.</summary>
    internal Rectangle[] PaintedStageAreasOf(int index)
    {
        var areas = new Rectangle[StageAreaCount];
        FillStageAreas(_painted!, index, areas);
        return areas;
    }

    // Área comum a dois retângulos
    private static float Overlap(Rectangle a, Rectangle b) =>
        MathF.Max(0f, MathF.Min(a.X + a.Width, b.X + b.Width) - MathF.Max(a.X, b.X))
        * MathF.Max(0f, MathF.Min(a.Y + a.Height, b.Y + b.Height) - MathF.Max(a.Y, b.Y));

    // Distância entre dois retângulos; zero quando se tocam
    private static float Gap(Rectangle a, Rectangle b)
    {
        var dx = MathF.Max(0f, MathF.Max(a.X - (b.X + b.Width), b.X - (a.X + a.Width)));
        var dy = MathF.Max(0f, MathF.Max(a.Y - (b.Y + b.Height), b.Y - (a.Y + a.Height)));
        return MathF.Sqrt((dx * dx) + (dy * dy));
    }

    private float PaintedNodeHitRadius => MathF.Max((_painted!.NodeSize * 0.5f) + 6f, 48f);

    private static Rectangle PaintedLabelRect(StageNode node, Vector2 pos, float width)
    {
        var labelW = Math.Clamp((node.Title.Length * 8.2f) + 22f, 112f, PaintedLabelMaxWidth);
        return new Rectangle(pos.X - (labelW * 0.5f), pos.Y + (width * 0.5f) + 2f, labelW, PaintedLabelHeight);
    }

    // Etapa (nó ou placa de nome) sob o ponteiro: o anfitrião nunca rouba esse toque
    private bool IsOnPaintedStage(Vector2 point)
    {
        var art = _painted!;
        for (var i = 0; i < _map.Nodes.Count; i++)
        {
            var pos = art.NodePosition(i);
            if (Vector2.Distance(point, pos) <= PaintedNodeHitRadius
                || Raylib.CheckCollisionPointRec(point, PaintedLabelRect(_map.Nodes[i], pos, RestWidth(i))))
            {
                return true;
            }
        }

        return false;
    }

    private void DrawPaintedBackdrop()
    {
        var art = _painted!;
        // A paisagem pintada da ilha, escurecida; esticar o próprio mapa duplicava a moldura e as bandeirolas
        if (Services.Backdrop.TryDraw(_map.Theme, Services.QualityManager.ActiveProfile))
            Raylib.DrawRectangle(0, 0, VirtualScreen.Width, VirtualScreen.Height, BackdropVeil);
        else
            art.DrawBackdrop(new Vector2(VirtualScreen.Width, VirtualScreen.Height), BackdropTint);

        art.DrawLayers(Color.White);
        if (!Raylib.IsWindowReady())
            return;

        var frame = new Rectangle(MapOrigin.X - 3f, MapOrigin.Y - 3f, MapSize.X + 6f, MapSize.Y + 6f);
        Raylib.DrawRectangleRoundedLinesEx(frame, 0.05f, 8, 5f, ToonPalette.Ink);
        Raylib.DrawRectangleRoundedLinesEx(frame, 0.05f, 8, 2f, ToonPalette.WoodRim);
    }

    private bool DrawPaintedHost(Vector2 anchor, bool reacting)
    {
        if (_painted is not { } art || art.Host.IsEmpty)
            return false;

        var size = art.Host.LogicalSize;
        if (size.Y <= 0f)
            return false;

        var hop = reacting && !Services.QualityManager.ActiveProfile.VisualComfortModeActive
            ? MathF.Abs(MathF.Sin(_hostReactionTimer * 8.5f)) * 10f
            : 0f;
        var scale = PaintedHostHeight / size.Y;
        var feet = anchor + new Vector2(0f, PaintedHostFeet - hop);
        art.Host.Draw(feet + ((art.Host.Pivot - new Vector2(size.X * 0.5f, size.Y)) * scale), scale, 0f, Color.White);
        return true;
    }

    private static void DrawCentered(ToonSprite sprite, Vector2 center, float width, Color tint)
    {
        var size = sprite.LogicalSize;
        if (size.X <= 0f)
            return;

        var scale = width / size.X;
        sprite.Draw(center + ((sprite.Pivot - (size * 0.5f)) * scale), scale, 0f, tint);
    }

    private static void DrawNodeMark(string text, Vector2 center, float size)
    {
        if (!Raylib.IsWindowReady())
            return;

        Text.DrawCentered(text, center + new Vector2(-2f, 0f), size, ToonPalette.Ink, bold: true);
        Text.DrawCentered(text, center + new Vector2(2f, 0f), size, ToonPalette.Ink, bold: true);
        Text.DrawCentered(text, center + new Vector2(0f, -2f), size, ToonPalette.Ink, bold: true);
        Text.DrawCentered(text, center + new Vector2(0f, 2.5f), size, ToonPalette.Ink, bold: true);
        Text.DrawCentered(text, center, size, Color.White, bold: true);
    }

    private void DrawPaintedTrail()
    {
        var art = _painted!;
        var dots = art.Dots;
        var edges = art.DotEdges;
        for (var i = 0; i < dots.Length; i++)
        {
            var lit = _unlockedIds.Contains(_map.Edges[edges[i]].ToId);
            DrawCentered(art.Dot, dots[i], lit ? 16f : 13f, lit ? Color.White : LockedDotTint);
        }
    }

    // Desenho e toque no mesmo passo (imediato); sem janela, só o toque acontece
    internal void DrawPaintedStageNodes(ChildProfile profile)
    {
        var art = _painted!;
        DrawPaintedTrail();

        var motion = Services.QualityManager.ActiveProfile.VisualComfortModeActive ? 0f : 1f;
        for (var index = 0; index < _map.Nodes.Count; index++)
        {
            var node = _map.Nodes[index];
            var pos = art.NodePosition(index);
            var unlocked = _unlockedIds.Contains(node.Id);
            var stars = _map.GetBestStars(profile, node.Id);
            var isSelected = string.Equals(node.Id, _selectedStageId, StringComparison.OrdinalIgnoreCase);
            var isRecommended = string.Equals(node.Id, _recommendedStageId, StringComparison.OrdinalIgnoreCase);
            var boss = node.Kind == StageNodeKind.BossGate;

            // Alvo de toque nunca menor que 96 px de diâmetro
            var hitRadius = PaintedNodeHitRadius;
            var hover = Input.IsHoverCircle(pos, hitRadius);
            var grow = hover && unlocked ? 1.08f : isSelected ? 1.05f : 1f;
            if (string.Equals(node.Id, _newlyCompletedStageId, StringComparison.OrdinalIgnoreCase))
                grow *= 0.6f + (0.4f * Math.Clamp(_flagRaiseProgress, 0f, 1.15f));

            var width = art.NodeSize * grow * (boss ? PaintedBossScale : 1f);

            if (unlocked && (isSelected || isRecommended || node.Kind == StageNodeKind.Bonus))
            {
                var pulse = 0.5f + (0.5f * MathF.Sin(Time * 4.5f) * motion);
                var halo = isSelected ? Theme.Yellow : node.Kind == StageNodeKind.Bonus ? Theme.Orange : Color.White;
                DrawCentered(art.Halo, pos, width * (1.42f + (0.08f * pulse)), halo.WithAlpha(0.55f + (0.35f * pulse)));
            }

            var state = !unlocked
                ? IslandNodeArt.Locked
                : boss
                    ? IslandNodeArt.Boss
                    : node.Kind == StageNodeKind.Bonus
                        ? IslandNodeArt.Bonus
                        : stars > 0 ? IslandNodeArt.Done : IslandNodeArt.Available;
            DrawCentered(art.NodeSprite(state), pos, width, Color.White);

            if (!unlocked)
                DrawCentered(art.Lock, pos + new Vector2(0f, width * 0.04f), width * 0.44f, Color.White);
            else if (node.Kind == StageNodeKind.Remediation)
                DrawNodeMark("+", pos, 34f);
            else if (node.Kind == StageNodeKind.Regular)
                DrawNodeMark(_orderLabels[index], pos, 30f);

            if (unlocked)
            {
                for (var s = 0; s < 3; s++)
                {
                    var star = new Vector2(pos.X + ((s - 1) * 24f), pos.Y - (width * 0.5f) - 8f - (s == 1 ? 6f : 0f));
                    DrawCentered(s < stars ? art.StarFull : art.StarEmpty, star, s == 1 ? 28f : 24f, Color.White);
                }
            }

            var labelRect = PaintedLabelRect(node, pos, width);
            if (Raylib.IsWindowReady())
            {
                Raylib.DrawRectangleRounded(labelRect, 0.5f, 6, isSelected ? Theme.Yellow.Lighten(0.55f) : Theme.Panel.WithAlpha(0.95f));
                Raylib.DrawRectangleRoundedLinesEx(labelRect, 0.5f, 6, isSelected ? 2.2f : 1.4f, isSelected ? Theme.Orange : ToonPalette.Ink.WithAlpha(0.7f));
                Text.DrawInRect(node.Title, labelRect, 13.5f, unlocked ? Theme.Text : Theme.TextSoft, bold: isSelected || unlocked);
            }

            if (HandleNodeClick(node, unlocked, isSelected, pos, hitRadius, labelRect))
                return;
        }
    }
}
