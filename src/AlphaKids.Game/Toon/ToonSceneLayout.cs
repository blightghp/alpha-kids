using System.Numerics;
using System.Text.Json;
using AlphaKids.Domain.Toon;

namespace AlphaKids.Game.Toon;

/// <summary>Camada de um cenário ilustrado: desenho do atlas, posição do pivô na tela virtual, escala e fator de parallax.</summary>
public readonly record struct ToonSceneLayer(string Id, Vector2 Position, float Scale, float Parallax);

/// <summary>Nó de fase de um mapa ilustrado (centro na tela virtual).</summary>
public readonly record struct ToonSceneNode(string StageId, Vector2 Position);

/// <summary>
/// Disposição de uma cena ilustrada, lida de <c>Assets/Toon/atlas/&lt;contexto&gt;.layout.json</c> (arte local, fora do
/// Git): onde cada desenho do atlas entra na tela virtual 1280×720 e, nos mapas de ilha, onde fica cada etapa.
/// Arquivo ausente, grande demais ou fora do formato devolve nulo e a cena fica no desenho vetorial.
/// </summary>
public sealed class ToonSceneLayout
{
    public const int MaxFileBytes = 64 * 1024;
    public const int MaxLayers = 32;
    public const int MaxNodes = 32;

    private const float MaxCoordinate = 4096f;
    private const float MinScale = 0.01f;
    private const float MaxScale = 16f;
    private const float MaxParallax = 4f;
    private const int MaxStageIdLength = 64;

    private readonly ToonSceneLayer[] _layers;
    private readonly ToonSceneNode[] _nodes;

    private ToonSceneLayout(string context, ToonSceneLayer[] layers, ToonSceneNode[] nodes, float nodeSize)
    {
        Context = context;
        _layers = layers;
        _nodes = nodes;
        NodeSize = nodeSize;
    }

    public string Context { get; }

    /// <summary>Camadas em ordem de desenho (pelo menos uma).</summary>
    public ReadOnlySpan<ToonSceneLayer> Layers => _layers;

    /// <summary>Etapas do mapa; vazio nas cenas sem mapa.</summary>
    public ReadOnlySpan<ToonSceneNode> Nodes => _nodes;

    /// <summary>Diâmetro dos nós na tela virtual; zero quando o arquivo não declara.</summary>
    public float NodeSize { get; }

    public static string FileName(string context) => context + ".layout.json";

    /// <summary>Posição da etapa no mapa, se o arquivo a declarar.</summary>
    public bool TryGetNode(string stageId, out Vector2 position)
    {
        foreach (var node in _nodes)
        {
            if (string.Equals(node.StageId, stageId, StringComparison.Ordinal))
            {
                position = node.Position;
                return true;
            }
        }

        position = default;
        return false;
    }

    /// <summary>Lê a disposição do contexto na pasta de atlas; nulo quando não existe ou não passa na conferência.</summary>
    public static ToonSceneLayout? TryRead(string atlasDirectory, string context)
    {
        ArgumentNullException.ThrowIfNull(atlasDirectory);
        if (!ToonAtlasNaming.IsValidId(context))
            return null;

        try
        {
            // Nome montado só de um id validado, dentro da pasta do atlas; o tamanho é conferido antes de ler
            var path = Path.Combine(Path.GetFullPath(atlasDirectory), FileName(context));
            var info = new FileInfo(path);
            if (!info.Exists || info.Length <= 0 || info.Length > MaxFileBytes
                || (info.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                return null;
            }

            var buffer = new byte[MaxFileBytes + 1];
            int total;
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                total = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);

            if (total > MaxFileBytes)
                return null;

            var bytes = buffer.AsMemory(0, total);
            if (bytes.Span.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
                bytes = bytes[3..];

            return Parse(bytes, context);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    internal static ToonSceneLayout? Parse(ReadOnlyMemory<byte> utf8, string context)
    {
        try
        {
            using var document = JsonDocument.Parse(utf8, new JsonDocumentOptions { MaxDepth = 8 });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("schema_version", out var version) || version.ValueKind != JsonValueKind.Number
                || !version.TryGetInt32(out var schema) || schema != 1
                || !root.TryGetProperty("context", out var declared) || declared.ValueKind != JsonValueKind.String
                || !declared.ValueEquals(context)
                || !root.TryGetProperty("layers", out var layers) || layers.ValueKind != JsonValueKind.Array
                || layers.GetArrayLength() is < 1 or > MaxLayers)
            {
                return null;
            }

            var layerList = new ToonSceneLayer[layers.GetArrayLength()];
            var index = 0;
            foreach (var layer in layers.EnumerateArray())
            {
                if (layer.ValueKind != JsonValueKind.Object
                    || !TryId(layer, "id", out var id)
                    || !TryNumber(layer, "x", -MaxCoordinate, MaxCoordinate, out var x)
                    || !TryNumber(layer, "y", -MaxCoordinate, MaxCoordinate, out var y)
                    || !TryNumber(layer, "scale", MinScale, MaxScale, out var scale)
                    || !TryNumber(layer, "parallax", 0f, MaxParallax, out var parallax))
                {
                    return null;
                }

                layerList[index++] = new ToonSceneLayer(id, new Vector2(x, y), scale, parallax);
            }

            var nodeList = Array.Empty<ToonSceneNode>();
            if (root.TryGetProperty("nodes", out var nodes))
            {
                if (nodes.ValueKind != JsonValueKind.Array || nodes.GetArrayLength() > MaxNodes)
                    return null;

                nodeList = new ToonSceneNode[nodes.GetArrayLength()];
                var n = 0;
                foreach (var node in nodes.EnumerateArray())
                {
                    if (node.ValueKind != JsonValueKind.Object
                        || !node.TryGetProperty("stage", out var stage) || stage.ValueKind != JsonValueKind.String
                        || stage.GetString() is not { Length: > 0 and <= MaxStageIdLength } stageId
                        || !TryNumber(node, "x", 0f, MaxCoordinate, out var x)
                        || !TryNumber(node, "y", 0f, MaxCoordinate, out var y))
                    {
                        return null;
                    }

                    nodeList[n++] = new ToonSceneNode(stageId, new Vector2(x, y));
                }
            }

            var nodeSize = 0f;
            if (root.TryGetProperty("node_size", out _) && !TryNumber(root, "node_size", 16f, 512f, out nodeSize))
                return null;

            return new ToonSceneLayout(context, layerList, nodeList, nodeSize);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    private static bool TryId(JsonElement element, string name, out string id)
    {
        id = string.Empty;
        if (!element.TryGetProperty(name, out var property) || property.ValueKind != JsonValueKind.String
            || property.GetString() is not { } value || !ToonAtlasNaming.IsValidId(value))
        {
            return false;
        }

        id = value;
        return true;
    }

    private static bool TryNumber(JsonElement element, string name, float min, float max, out float value)
    {
        value = 0f;
        if (!element.TryGetProperty(name, out var property) || property.ValueKind != JsonValueKind.Number
            || !property.TryGetDouble(out var number) || !double.IsFinite(number) || number < min || number > max)
        {
            return false;
        }

        value = (float)number;
        return true;
    }
}
