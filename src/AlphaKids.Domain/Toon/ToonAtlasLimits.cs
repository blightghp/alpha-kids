namespace AlphaKids.Domain.Toon;

/// <summary>
/// Limites rígidos do formato de atlas Toon 2D (docs/toon2d/06_PIPELINE_DE_ASSETS.md §6). Toda leitura, validação e
/// empacotamento limita seus tamanhos por estas constantes (CWE-20 / CWE-400): um arquivo corrompido ou malicioso nunca
/// consegue pedir memória ou tempo ilimitados.
/// </summary>
public static class ToonAtlasLimits
{
    /// <summary>Maior lado, em px lógicos (1×), de um desenho do atlas.</summary>
    public const int MaxLogicalDrawingSize = 2048;

    /// <summary>Maior lado, em px, de uma página de atlas (4096 × 4096 RGBA8 = 64 MiB).</summary>
    public const int MaxPageSize = 4096;

    /// <summary>Bytes por pixel de uma página residente (RGBA8, sem mipmaps).</summary>
    public const int BytesPerPixel = 4;

    /// <summary>Máximo de desenhos por contexto de atlas.</summary>
    public const int MaxDrawings = 8192;

    /// <summary>Máximo de clipes por contexto de atlas.</summary>
    public const int MaxClips = 4096;

    /// <summary>Máximo de desenhos por clipe (flipbook ou conjunto indexado).</summary>
    public const int MaxFramesPerClip = 256;

    /// <summary>Máximo de sockets por desenho.</summary>
    public const int MaxSocketsPerDrawing = 32;

    /// <summary>Máximo de páginas por variante de escala.</summary>
    public const int MaxPagesPerVariant = 32;

    /// <summary>Máximo de caracteres de um identificador (contexto, desenho, clipe, socket).</summary>
    public const int MaxIdLength = 96;

    /// <summary>Máximo de caracteres do nome de arquivo de uma página.</summary>
    public const int MaxFileNameLength = 128;

    /// <summary>Máximo de caracteres aceitos por <see cref="ToonAtlasDocument.Parse(string)"/> (16 Mi).</summary>
    public const int MaxJsonCharacters = 16 * 1024 * 1024;

    /// <summary>Rotação máxima (em módulo, graus) de um socket.</summary>
    public const float MaxSocketRotationDegrees = 360f;

    /// <summary>Máximo de violações listadas por <see cref="ToonAtlasDocumentValidator"/>; o excedente vira uma linha-resumo.</summary>
    public const int MaxReportedViolations = 200;

    /// <summary>Máximo de itens aceitos por <see cref="ToonAtlasPacker.Pack"/>.</summary>
    public const int MaxPackItems = 16_384;
}
