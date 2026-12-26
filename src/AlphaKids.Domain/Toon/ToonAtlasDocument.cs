using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AlphaKids.Domain.Toon;

/// <summary>Modo de repetição de um clipe de flipbook (no JSON: <c>"once"</c>, <c>"loop"</c> ou <c>"ping_pong"</c>).</summary>
public enum ToonLoopMode
{
    /// <summary>Toca uma vez e segura o último desenho.</summary>
    Once = 0,

    /// <summary>Repete do primeiro ao último desenho.</summary>
    Loop = 1,

    /// <summary>Vai e volta (0…n-1…1…0) sem repetir os desenhos das pontas.</summary>
    PingPong = 2,
}

/// <summary>Cadência-limite que o perfil de render aplica ao clipe (no JSON: <c>"character"</c> ou <c>"effect"</c>).</summary>
public enum ToonClipCadence
{
    /// <summary>Personagem: limitada por <see cref="ToonRenderProfile.CharacterFps"/>.</summary>
    Character = 0,

    /// <summary>Efeito (brilho, poeira, explosão): limitada por <see cref="ToonRenderProfile.EffectsFps"/>.</summary>
    Effect = 1,
}

/// <summary>Página de atlas (um PNG sem perdas + sidecar opcional BC7 DDS) de uma variante de escala.</summary>
public sealed record ToonAtlasPage
{
    /// <summary>Nome do arquivo PNG (apenas o nome, sem diretório — <see cref="ToonAtlasNaming.IsPlainPngFileName"/>).</summary>
    public string File { get; init; } = string.Empty;

    /// <summary>Largura da página em px (1…<see cref="ToonAtlasLimits.MaxPageSize"/>).</summary>
    public int Width { get; init; }

    /// <summary>Altura da página em px (1…<see cref="ToonAtlasLimits.MaxPageSize"/>).</summary>
    public int Height { get; init; }

    /// <summary>
    /// Nome opcional do sidecar comprimido em BC7 (<c>.bc7.dds</c>, compressão 4:1 sem artefatos de bloco, Micro-Fase A.2).
    /// Quando <c>null</c>, omitido no JSON para manter compatibilidade total com o schema v1.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Bc7File { get; init; }
}

/// <summary>Variante de escala do atlas (1×, 1,5×, 2× ou 3×) e suas páginas.</summary>
public sealed record ToonAtlasVariant
{
    /// <summary>Escala da variante (valor de <see cref="ToonRenderProfiles.AtlasScales"/>).</summary>
    public float Scale { get; init; }

    /// <summary>Páginas da variante (a ordem define o índice <see cref="ToonAtlasRect.Page"/>).</summary>
    public IReadOnlyList<ToonAtlasPage> Pages { get; init; } = [];

    /// <summary>
    /// Escala da variante <b>mestra</b> de que esta é derivada (<c>derived_from</c>). Quando preenchida, as páginas desta variante
    /// <b>não existem em disco</b>: os nomes, tamanhos e retângulos declarados valem só para a textura montada na CPU a partir da
    /// mestra no momento da carga (<see cref="ToonDerivedPages"/>). A memória de textura residente é a mesma de uma variante gravada.
    /// <c>null</c> (omitido no JSON) = páginas gravadas em disco.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public float? DerivedFrom { get; init; }

    /// <summary>Verdadeiro quando as páginas são montadas na carga a partir de <see cref="DerivedFrom"/>.</summary>
    [JsonIgnore]
    public bool IsDerived => DerivedFrom is not null;

    /// <summary>Memória de textura residente da variante inteira (RGBA8, sem mipmaps), com soma saturada em <see cref="long.MaxValue"/>.</summary>
    public long TotalBytes() => TotalBytes(preferBc7: false);

    /// <summary>
    /// Memória de textura residente da variante inteira, usando 8 bpp (4:1 VRAM) nas páginas que possuem
    /// <see cref="ToonAtlasPage.Bc7File"/> quando <paramref name="preferBc7"/> está ativo.
    /// </summary>
    public long TotalBytes(bool preferBc7)
    {
        var total = 0L;
        foreach (var page in Pages ?? [])
        {
            if (page is null)
                continue;

            var useBc7 = preferBc7 && !string.IsNullOrEmpty(page.Bc7File);
            var bytes = ToonAtlasScalePolicy.PageBytes(page.Width, page.Height, compressedBc7: useBc7);
            if (bytes > long.MaxValue - total)
                return long.MaxValue;
            total += bytes;
        }

        return total;
    }
}

/// <summary>
/// Ponto de encaixe de um desenho (ex.: <c>mouth</c>, <c>hand_r</c>, <c>glint</c>). Posição em px lógicos relativa ao canto
/// superior esquerdo do desenho (igual ao pivô); rotação em graus, sentido horário na tela.
/// </summary>
public sealed record ToonAtlasSocket
{
    /// <summary>Nome do socket (<see cref="ToonAtlasNaming.IsValidSocketName"/>), único por desenho.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>X em px lógicos, a partir da borda esquerda do desenho.</summary>
    public float X { get; init; }

    /// <summary>Y em px lógicos, a partir da borda superior do desenho.</summary>
    public float Y { get; init; }

    /// <summary>Rotação do socket em graus (horário na tela), de -360 a 360.</summary>
    public float Rotation { get; init; }
}

/// <summary>Retângulo, em px reais da variante, do desenho interno (sem extrusão nem margem) numa página.</summary>
public sealed record ToonAtlasRect
{
    /// <summary>Escala da variante a que o retângulo pertence.</summary>
    public float Scale { get; init; }

    /// <summary>Índice da página dentro da variante.</summary>
    public int Page { get; init; }

    /// <summary>X do canto superior esquerdo na página.</summary>
    public int X { get; init; }

    /// <summary>Y do canto superior esquerdo na página.</summary>
    public int Y { get; init; }

    /// <summary>Largura em px reais (<see cref="ToonAtlasScalePolicy.ScaledSize"/> da largura lógica).</summary>
    public int Width { get; init; }

    /// <summary>Altura em px reais (<see cref="ToonAtlasScalePolicy.ScaledSize"/> da altura lógica).</summary>
    public int Height { get; init; }
}

/// <summary>Um desenho do atlas: tamanho e pivô lógicos (1×), sockets e, no atlas empacotado, um retângulo por variante.</summary>
public sealed record ToonAtlasDrawing
{
    /// <summary>ID snake_case único no atlas (ex.: <c>prop_star_coin_00</c>).</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Largura lógica em px (1…<see cref="ToonAtlasLimits.MaxLogicalDrawingSize"/>).</summary>
    public int Width { get; init; }

    /// <summary>Altura lógica em px (1…<see cref="ToonAtlasLimits.MaxLogicalDrawingSize"/>).</summary>
    public int Height { get; init; }

    /// <summary>X do pivô em px lógicos, a partir da borda esquerda (0…Width).</summary>
    public float PivotX { get; init; }

    /// <summary>Y do pivô em px lógicos, a partir da borda superior (0…Height).</summary>
    public float PivotY { get; init; }

    /// <summary>Sockets do desenho.</summary>
    public IReadOnlyList<ToonAtlasSocket> Sockets { get; init; } = [];

    /// <summary>Retângulos empacotados, um por escala de variante (vazio no <i>job</i> de entrada do empacotador).</summary>
    public IReadOnlyList<ToonAtlasRect> Rects { get; init; } = [];

    /// <summary>Procura o retângulo da escala dada (comparação exata: as escalas do pipeline são representáveis em <see cref="float"/>).</summary>
    public bool TryGetRect(float scale, [MaybeNullWhen(false)] out ToonAtlasRect rect)
    {
        var rects = Rects;
        if (rects is not null)
        {
            for (var i = 0; i < rects.Count; i++)
            {
                if (rects[i] is { } candidate && candidate.Scale == scale)
                {
                    rect = candidate;
                    return true;
                }
            }
        }

        rect = null;
        return false;
    }

    /// <summary>Procura um socket pelo nome (comparação ordinal).</summary>
    public bool TryGetSocket(string name, [MaybeNullWhen(false)] out ToonAtlasSocket socket)
    {
        var sockets = Sockets;
        if (sockets is not null)
        {
            for (var i = 0; i < sockets.Count; i++)
            {
                if (sockets[i] is { } candidate && string.Equals(candidate.Name, name, StringComparison.Ordinal))
                {
                    socket = candidate;
                    return true;
                }
            }
        }

        socket = null;
        return false;
    }
}

/// <summary>
/// Clipe de flipbook: sequência de desenhos tocada por tempo (<c>fps</c> 6, 8, 12 ou 24) ou conjunto indexado escolhido por
/// estado (<c>fps = 0</c>, caso em que <see cref="Loop"/> é ignorado).
/// </summary>
public sealed record ToonAtlasClip
{
    /// <summary>ID snake_case único entre os clipes do atlas (ex.: <c>prop_star_coin</c>).</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Cadência autorada em desenhos por segundo: 0 (indexado), 6, 8, 12 ou 24.</summary>
    public int Fps { get; init; }

    /// <summary>Modo de repetição (ignorado quando <see cref="Fps"/> é 0).</summary>
    public ToonLoopMode Loop { get; init; }

    /// <summary>Qual limite de cadência do perfil de render se aplica.</summary>
    public ToonClipCadence Cadence { get; init; }

    /// <summary>IDs dos desenhos, em ordem (1…<see cref="ToonAtlasLimits.MaxFramesPerClip"/>). Em clipes de 24 qps, índices pares são a base "em dois" e ímpares, as intercalações opcionais.</summary>
    public IReadOnlyList<string> Frames { get; init; } = [];
}

/// <summary>
/// Arquivo de regiões de um atlas Toon 2D (schema v1; docs/toon2d/06_PIPELINE_DE_ASSETS.md §6): um JSON por contexto
/// (<c>global_ui</c>, <c>cast</c>, <c>ilhaN</c>, <c>lesson_&lt;minijogo&gt;</c>, <c>toon_lab</c>). O mesmo schema serve ao <i>job</i> de
/// entrada do empacotador (sem <see cref="Variants"/> e sem <see cref="ToonAtlasDrawing.Rects"/>) e ao resultado empacotado.
/// Coordenadas em px lógicos a 1× (tela virtual 1280×720), exceto os retângulos, que estão em px reais da variante.
/// </summary>
/// <remarks>
/// JSON em snake_case; comentários e vírgulas finais são tolerados na leitura; membros desconhecidos e valores nulos são
/// rejeitados (um erro de digitação num <i>job</i> nunca é descartado em silêncio); a escrita é indentada com <c>\n</c>
/// e independe de cultura, portanto saídas iguais são idênticas byte a byte em qualquer máquina.
/// </remarks>
public sealed record ToonAtlasDocument
{
    /// <summary>Versão do schema que este código lê e escreve.</summary>
    public const int CurrentSchemaVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        MaxDepth = 16,
        WriteIndented = true,
        NewLine = "\n",
        Converters = { new StrictSnakeCaseEnumConverterFactory() },
    };

    /// <summary>
    /// Enumerações como texto snake_case <b>exato</b>: sem números, sem diferença de maiúsculas e sem listas separadas por
    /// vírgula (que o conversor padrão aceita e que gerariam valores indefinidos como <c>loop, ping_pong</c>).
    /// </summary>
    private sealed class StrictSnakeCaseEnumConverterFactory : JsonConverterFactory
    {
        public override bool CanConvert(Type typeToConvert) => typeToConvert.IsEnum;

        public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
            (JsonConverter)Activator.CreateInstance(typeof(StrictSnakeCaseEnumConverter<>).MakeGenericType(typeToConvert))!;
    }

    private sealed class StrictSnakeCaseEnumConverter<T> : JsonConverter<T>
        where T : struct, Enum
    {
        private readonly Dictionary<string, T> _byName = new(StringComparer.Ordinal);
        private readonly Dictionary<T, string> _byValue = [];

        public StrictSnakeCaseEnumConverter()
        {
            foreach (var value in Enum.GetValues<T>())
            {
                var name = JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString());
                _byName[name] = value;
                _byValue[value] = name;
            }
        }

        public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String && reader.GetString() is { } text && _byName.TryGetValue(text, out var value))
                return value;

            throw new JsonException($"Valor inválido para {typeof(T).Name}: use exatamente um de {string.Join(", ", _byName.Keys)}.");
        }

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
        {
            if (!_byValue.TryGetValue(value, out var name))
                throw new JsonException($"Valor indefinido de {typeof(T).Name}.");

            writer.WriteStringValue(name);
        }
    }

    /// <summary>Versão do schema (deve ser <see cref="CurrentSchemaVersion"/>).</summary>
    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    /// <summary>Contexto do atlas (snake_case): <c>global_ui</c>, <c>cast</c>, <c>ilha1</c>, <c>lesson_balloons</c>, <c>toon_lab</c>…</summary>
    public string Context { get; init; } = string.Empty;

    /// <summary>Variantes de escala empacotadas (vazio no <i>job</i>).</summary>
    public IReadOnlyList<ToonAtlasVariant> Variants { get; init; } = [];

    /// <summary>Desenhos do atlas, na ordem do <i>job</i>.</summary>
    public IReadOnlyList<ToonAtlasDrawing> Drawings { get; init; } = [];

    /// <summary>Clipes (flipbooks e conjuntos indexados) que agrupam os desenhos.</summary>
    public IReadOnlyList<ToonAtlasClip> Clips { get; init; } = [];

    /// <summary>
    /// Lê o JSON de um atlas (ou <i>job</i>). Não valida as regras de negócio — use <see cref="ToonAtlasDocumentValidator"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> é nulo.</exception>
    /// <exception cref="FormatException">JSON inválido, vazio, com membro desconhecido, valor nulo/de tipo errado ou acima de
    /// <see cref="ToonAtlasLimits.MaxJsonCharacters"/> caracteres (mesmo tipo de <see cref="ToonAssetManifest.Parse(string)"/>).</exception>
    public static ToonAtlasDocument Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (json.Length > ToonAtlasLimits.MaxJsonCharacters)
            throw new FormatException($"Atlas Toon acima do limite de {ToonAtlasLimits.MaxJsonCharacters} caracteres.");

        try
        {
            return JsonSerializer.Deserialize<ToonAtlasDocument>(json, JsonOptions)
                ?? throw new FormatException("Atlas Toon vazio.");
        }
        catch (JsonException ex)
        {
            throw new FormatException($"Atlas Toon inválido: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Serializa o documento em JSON snake_case indentado (2 espaços, <c>\n</c>, sem quebra de linha final), na ordem
    /// declarada dos membros.
    /// </summary>
    /// <exception cref="InvalidOperationException">O documento tem número não finito ou enumeração indefinida (valide antes).</exception>
    public string ToJson()
    {
        try
        {
            return JsonSerializer.Serialize(this, JsonOptions);
        }
        catch (Exception ex) when (ex is ArgumentException or JsonException or NotSupportedException)
        {
            throw new InvalidOperationException(
                "O atlas Toon tem valores que não cabem em JSON (número não finito ou enumeração indefinida); valide o documento antes de serializar.",
                ex);
        }
    }

    /// <summary>Procura um desenho pelo ID (busca linear, O(n); quem consulta em massa deve indexar).</summary>
    public bool TryGetDrawing(string id, [MaybeNullWhen(false)] out ToonAtlasDrawing drawing)
    {
        var drawings = Drawings;
        if (drawings is not null)
        {
            for (var i = 0; i < drawings.Count; i++)
            {
                if (drawings[i] is { } candidate && string.Equals(candidate.Id, id, StringComparison.Ordinal))
                {
                    drawing = candidate;
                    return true;
                }
            }
        }

        drawing = null;
        return false;
    }

    /// <summary>Procura um clipe pelo ID (busca linear, O(n)).</summary>
    public bool TryGetClip(string id, [MaybeNullWhen(false)] out ToonAtlasClip clip)
    {
        var clips = Clips;
        if (clips is not null)
        {
            for (var i = 0; i < clips.Count; i++)
            {
                if (clips[i] is { } candidate && string.Equals(candidate.Id, id, StringComparison.Ordinal))
                {
                    clip = candidate;
                    return true;
                }
            }
        }

        clip = null;
        return false;
    }

    /// <summary>Procura a variante de uma escala (comparação exata).</summary>
    public bool TryGetVariant(float scale, [MaybeNullWhen(false)] out ToonAtlasVariant variant)
    {
        var variants = Variants;
        if (variants is not null)
        {
            for (var i = 0; i < variants.Count; i++)
            {
                if (variants[i] is { } candidate && candidate.Scale == scale)
                {
                    variant = candidate;
                    return true;
                }
            }
        }

        variant = null;
        return false;
    }

    /// <summary>Procura o retângulo de <paramref name="drawing"/> na escala dada (atalho de <see cref="ToonAtlasDrawing.TryGetRect"/>).</summary>
    public bool TryGetRect(ToonAtlasDrawing drawing, float scale, [MaybeNullWhen(false)] out ToonAtlasRect rect)
    {
        ArgumentNullException.ThrowIfNull(drawing);
        return drawing.TryGetRect(scale, out rect);
    }

    /// <summary>Procura o retângulo do desenho de ID <paramref name="drawingId"/> na escala dada.</summary>
    public bool TryGetRect(string drawingId, float scale, [MaybeNullWhen(false)] out ToonAtlasRect rect)
    {
        if (TryGetDrawing(drawingId, out var drawing))
            return drawing.TryGetRect(scale, out rect);

        rect = null;
        return false;
    }

    /// <summary>
    /// Memória residente de cada variante (<see cref="ToonAtlasVariantInfo"/>), na ordem do documento, pronta para
    /// <see cref="ToonAtlasScalePolicy.TryChoose"/>.
    /// </summary>
    public IReadOnlyList<ToonAtlasVariantInfo> GetVariantInfos()
    {
        var variants = Variants;
        if (variants is null || variants.Count == 0)
            return [];

        var infos = new List<ToonAtlasVariantInfo>(variants.Count);
        foreach (var variant in variants)
        {
            if (variant is not null)
                infos.Add(new ToonAtlasVariantInfo(variant.Scale, variant.TotalBytes()));
        }

        return infos;
    }
}
