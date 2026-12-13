using System.Globalization;

namespace AlphaKids.Domain.Toon;

/// <summary>
/// Regras de nomenclatura do atlas Toon 2D numa só fonte da verdade: padrões de ID e de socket, nome de arquivo "simples"
/// (CWE-22) e os nomes dos arquivos gerados pelo empacotador (<c>&lt;contexto&gt;.atlas.json</c>,
/// <c>&lt;contexto&gt;@&lt;escala&gt;x_&lt;n&gt;.png</c>, <c>&lt;id&gt;@&lt;escala&gt;x.png</c>). Funções puras, sem cultura e sem alocação nos testes de padrão.
/// </summary>
/// <remarks>
/// Os testes de padrão são escritos à mão (e não por <c>Regex</c>) porque, em .NET, <c>$</c> casa antes de uma quebra de linha
/// final — um ID como <c>"idle\n"</c> passaria num <c>^…$</c>. Aqui o fim da string é sempre o fim.
/// </remarks>
public static class ToonAtlasNaming
{
    /// <summary>Extensão obrigatória das páginas de atlas PNG sem perdas.</summary>
    public const string PageExtension = ".png";

    /// <summary>Extensão opcional da página sidecar comprimida em GPU BC7 (DDS DX10, 4:1 VRAM).</summary>
    public const string Bc7PageExtension = ".bc7.dds";

    /// <summary>Sufixo do arquivo de regiões de um atlas.</summary>
    public const string AtlasFileSuffix = ".atlas.json";

    /// <summary>
    /// ID snake_case ASCII: <c>^[a-z0-9]+(_[a-z0-9]+)*$</c>, com no máximo <see cref="ToonAtlasLimits.MaxIdLength"/> caracteres.
    /// Vale para contexto, desenho e clipe.
    /// </summary>
    public static bool IsValidId(string? value)
    {
        if (value is null || value.Length == 0 || value.Length > ToonAtlasLimits.MaxIdLength)
            return false;

        var previousWasUnderscore = true; // proíbe "_" inicial
        foreach (var c in value)
        {
            if (c == '_')
            {
                if (previousWasUnderscore)
                    return false; // "_" inicial ou "__"
                previousWasUnderscore = true;
            }
            else if (c is (>= 'a' and <= 'z') or (>= '0' and <= '9'))
            {
                previousWasUnderscore = false;
            }
            else
            {
                return false;
            }
        }

        return !previousWasUnderscore; // proíbe "_" final
    }

    /// <summary>
    /// Nome de socket: <c>^[a-z]+(_[a-z0-9]+)*$</c> (começa por letra; só os segmentos após o primeiro aceitam dígitos),
    /// com no máximo <see cref="ToonAtlasLimits.MaxIdLength"/> caracteres. Ex.: <c>mouth</c>, <c>hand_r</c>, <c>wing_l2</c>.
    /// </summary>
    public static bool IsValidSocketName(string? value)
    {
        if (value is null || value.Length == 0 || value.Length > ToonAtlasLimits.MaxIdLength)
            return false;

        var inFirstSegment = true;
        var previousWasUnderscore = true;
        foreach (var c in value)
        {
            if (c == '_')
            {
                if (previousWasUnderscore)
                    return false;
                previousWasUnderscore = true;
                inFirstSegment = false;
            }
            else if (c is >= 'a' and <= 'z')
            {
                previousWasUnderscore = false;
            }
            else if (c is >= '0' and <= '9' && !inFirstSegment)
            {
                previousWasUnderscore = false;
            }
            else
            {
                return false;
            }
        }

        return !previousWasUnderscore;
    }

    /// <summary>
    /// Nome de arquivo "simples" (regra 10 — CWE-22): sem <c>/</c>, <c>\</c>, <c>:</c> (unidade ou fluxo alternativo), sem <c>..</c>,
    /// sem caracteres de controle ou exóticos e sem nome de dispositivo do Windows. Só aceita ASCII <c>[A-Za-z0-9_@-]</c>
    /// separado por pontos únicos (ex.: <c>toon_lab@1.5x_0.png</c>), com até <see cref="ToonAtlasLimits.MaxFileNameLength"/> caracteres.
    /// </summary>
    public static bool IsPlainFileName(string? value)
    {
        if (value is null || value.Length == 0 || value.Length > ToonAtlasLimits.MaxFileNameLength)
            return false;

        var segmentLength = 0;
        var firstSegmentEnd = -1;
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (c == '.')
            {
                if (segmentLength == 0)
                    return false; // ponto inicial ou ".."

                if (firstSegmentEnd < 0)
                    firstSegmentEnd = i;
                segmentLength = 0;
            }
            else if (c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '_' or '@' or '-')
            {
                segmentLength++;
            }
            else
            {
                return false;
            }
        }

        if (segmentLength == 0)
            return false; // ponto final

        if (firstSegmentEnd < 0)
            firstSegmentEnd = value.Length;

        return !IsReservedDeviceName(value.AsSpan(0, firstSegmentEnd));
    }

    /// <summary>Nome de arquivo simples (<see cref="IsPlainFileName"/>) terminado em <c>.png</c> (sem diferenciar maiúsculas).</summary>
    public static bool IsPlainPngFileName(string? value) =>
        IsPlainFileName(value) && value!.EndsWith(PageExtension, StringComparison.OrdinalIgnoreCase);

    /// <summary>Nome de arquivo simples (<see cref="IsPlainFileName"/>) terminado em <c>.bc7.dds</c> (sem diferenciar maiúsculas).</summary>
    public static bool IsPlainBc7FileName(string? value) =>
        IsPlainFileName(value) && value!.EndsWith(Bc7PageExtension, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Texto canônico de uma escala nos nomes de arquivo, sem cultura: <c>1</c>, <c>1.5</c>, <c>2</c>, <c>3</c>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Escala não finita ou ≤ 0.</exception>
    public static string ScaleText(float scale)
    {
        if (!float.IsFinite(scale) || scale <= 0f)
            throw new ArgumentOutOfRangeException(nameof(scale), "A escala deve ser um número finito maior que zero.");
        return scale.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Lê o texto de uma escala do pipeline (<c>0.5</c>, <c>1</c>, <c>1.5</c>, <c>2</c>, <c>3</c>) sem cultura. Só aceita valores de
    /// <see cref="ToonRenderProfiles.SupportedPackScales"/>.
    /// </summary>
    public static bool TryParseScale(string? text, out float scale)
    {
        scale = 0f;
        if (string.IsNullOrWhiteSpace(text)
            || !float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
            || !ToonRenderProfiles.SupportedPackScales.Contains(parsed))
        {
            return false;
        }

        scale = parsed;
        return true;
    }

    /// <summary>Nome do arquivo de regiões: <c>&lt;contexto&gt;.atlas.json</c>.</summary>
    /// <exception cref="ArgumentException">Contexto fora do padrão (<see cref="IsValidId"/>).</exception>
    public static string AtlasFileName(string context)
    {
        RequireValidId(context, nameof(context));
        return context + AtlasFileSuffix;
    }

    /// <summary>Nome de uma página empacotada: <c>&lt;contexto&gt;@&lt;escala&gt;x_&lt;n&gt;.png</c>.</summary>
    /// <exception cref="ArgumentException">Contexto fora do padrão.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Escala inválida ou índice negativo.</exception>
    public static string PageFileName(string context, float scale, int pageIndex)
    {
        RequireValidId(context, nameof(context));
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        return string.Create(CultureInfo.InvariantCulture, $"{context}@{ScaleText(scale)}x_{pageIndex}{PageExtension}");
    }

    /// <summary>Nome do sidecar BC7 de uma página empacotada: <c>&lt;contexto&gt;@&lt;escala&gt;x_&lt;n&gt;.bc7.dds</c>.</summary>
    public static string Bc7PageFileName(string context, float scale, int pageIndex)
    {
        RequireValidId(context, nameof(context));
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        return string.Create(CultureInfo.InvariantCulture, $"{context}@{ScaleText(scale)}x_{pageIndex}{Bc7PageExtension}");
    }

    /// <summary>Nome do PNG exportado de um desenho numa escala: <c>&lt;id&gt;@&lt;escala&gt;x.png</c>.</summary>
    /// <exception cref="ArgumentException">ID fora do padrão.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Escala inválida.</exception>
    public static string ExportFileName(string drawingId, float scale)
    {
        RequireValidId(drawingId, nameof(drawingId));
        return string.Create(CultureInfo.InvariantCulture, $"{drawingId}@{ScaleText(scale)}x{PageExtension}");
    }

    private static void RequireValidId(string value, string parameterName)
    {
        if (!IsValidId(value))
            throw new ArgumentException("O identificador deve ser snake_case ASCII (a-z, 0-9 e '_').", parameterName);
    }

    private static bool IsReservedDeviceName(ReadOnlySpan<char> stem)
    {
        if (stem.Length == 3)
        {
            return stem.Equals("CON", StringComparison.OrdinalIgnoreCase)
                || stem.Equals("PRN", StringComparison.OrdinalIgnoreCase)
                || stem.Equals("AUX", StringComparison.OrdinalIgnoreCase)
                || stem.Equals("NUL", StringComparison.OrdinalIgnoreCase);
        }

        if (stem.Length == 4 && char.IsAsciiDigit(stem[3]))
        {
            var prefix = stem[..3];
            return prefix.Equals("COM", StringComparison.OrdinalIgnoreCase)
                || prefix.Equals("LPT", StringComparison.OrdinalIgnoreCase);
        }

        return false;
    }
}
