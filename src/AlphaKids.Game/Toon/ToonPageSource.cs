using AlphaKids.Domain.Toon;
using Raylib_cs;

namespace AlphaKids.Game.Toon;

/// <summary>
/// Alça de uma página de atlas carregada. <see cref="Token"/> identifica a página para quem a carregou (o id da textura GL no
/// <see cref="RaylibPageSource"/>; um contador nas fontes falsas dos testes). Sem janela (modo headless) <see cref="Texture"/> é
/// o valor padrão e <see cref="HasGpuTexture"/> é falso: os sprites viram no-op, mas a contabilidade de memória continua válida.
/// </summary>
/// <param name="Token">Identificador da página para a fonte que a carregou.</param>
/// <param name="Texture">Textura Raylib (padrão quando não há GPU).</param>
/// <param name="Width">Largura da página em px.</param>
/// <param name="Height">Altura da página em px.</param>
internal readonly record struct ToonPageHandle(int Token, Texture2D Texture, int Width, int Height)
{
    /// <summary>Verdadeiro quando a página tem uma textura de GPU utilizável.</summary>
    public bool HasGpuTexture => Texture.Id != 0;
}

/// <summary>
/// Origem das páginas de atlas: carrega e descarrega um PNG. Abstração mínima para que o ciclo de vida (cargas, descargas,
/// orçamento, retrocesso em falha parcial) seja testável sem GPU — os testes injetam uma fonte falsa que conta as chamadas.
/// </summary>
internal interface IToonPageSource
{
    /// <summary>
    /// Carrega a página de <paramref name="path"/>, que deve ter exatamente <paramref name="width"/> × <paramref name="height"/> px.
    /// Nunca lança por arquivo ausente/corrompido: devolve <c>false</c> e a razão (pt-BR) em <paramref name="error"/>.
    /// </summary>
    bool TryLoad(string path, int width, int height, out ToonPageHandle page, out string error);

    /// <summary>
    /// Verdadeiro quando a fonte precisa dos pixels de uma página derivada (há GPU para recebê-los). Falso (padrão, e sem janela):
    /// a biblioteca só confere a mestra e reserva a alça, sem decodificar nada.
    /// </summary>
    bool NeedsPixels => false;

    /// <summary>
    /// Cria a página a partir de <paramref name="rgba"/> (RGBA8, alfa direto, <paramref name="width"/> × <paramref name="height"/> × 4
    /// bytes) montado em memória; vazio quando <see cref="NeedsPixels"/> é falso. Usada pelas variantes derivadas de um atlas.
    /// </summary>
    bool TryLoadPixels(ReadOnlySpan<byte> rgba, int width, int height, out ToonPageHandle page, out string error)
    {
        page = new ToonPageHandle(0, default, width, height);
        error = string.Empty;
        return true;
    }

    /// <summary>Libera a página. Deve tolerar alças sem GPU e nunca lançar.</summary>
    void Unload(ToonPageHandle page);
}

/// <summary>
/// Extensão opcional de <see cref="IToonPageSource"/> capaz de carregar páginas diretamente de buffers
/// pré-carregados em RAM (zero leitura de disco no perfil MUITO ALTO — Micro-Fase A.3).
/// </summary>
internal interface IMemoryToonPageSource : IToonPageSource
{
    bool TryLoadFromMemory(string fileName, ReadOnlySpan<byte> bytes, int width, int height, out ToonPageHandle page, out string error);
}

/// <summary>
/// Fonte padrão: <c>LoadTexture</c> do Raylib (bilinear, <c>Clamp</c>, sem mipmaps — o atlas já traz extrusão de 1 px).
/// <b>Headless:</b> sem janela (<see cref="Raylib.IsWindowReady"/> falso) a página é validada pelo cabeçalho do PNG e aceita sem
/// textura, de modo que cenas e testes dirigidos por <c>OnUpdate</c> funcionam sem OpenGL.
/// </summary>
internal sealed class RaylibPageSource : IMemoryToonPageSource
{
    /// <summary>Maior arquivo de página aceito (o mesmo teto do empacotador; CWE-400).</summary>
    internal const long MaxPageFileBytes = 128L * 1024 * 1024;

    private const int PngHeaderBytes = 24;
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Instância compartilhada (a fonte não tem estado).</summary>
    public static RaylibPageSource Instance { get; } = new();

    /// <summary>
    /// Resolve o arquivo de página preferido: seleciona o sidecar comprimido BC7 (<c>.bc7.dds</c>) quando permitido
    /// pelo perfil e suportado por <c>GL_ARB_texture_compression_bptc</c> (com arquivo presente no disco), fazendo
    /// fallback transparente para o PNG RGBA8 sem perdas em todos os demais casos (Micro-Fase A.2).
    /// </summary>
    internal static (string Path, bool IsBc7) ResolvePreferredPageFile(
        ToonAtlasPage page,
        string directory,
        bool preferBc7,
        bool bptcSupported)
    {
        ArgumentNullException.ThrowIfNull(page);

        var pngPath = Path.Combine(directory, page.File);
        if (preferBc7 && bptcSupported && !string.IsNullOrEmpty(page.Bc7File) && ToonAtlasNaming.IsPlainBc7FileName(page.Bc7File))
        {
            var bc7Path = Path.Combine(directory, page.Bc7File);
            if (File.Exists(bc7Path))
                return (bc7Path, true);
        }

        return (pngPath, false);
    }

    /// <inheritdoc />
    public bool TryLoad(string path, int width, int height, out ToonPageHandle page, out string error)
    {
        page = default;
        error = string.Empty;

        if (string.IsNullOrEmpty(path) || !File.Exists(path))
        {
            error = "arquivo de página não encontrado.";
            return false;
        }

        var info = new FileInfo(path);
        if (info.Attributes.HasFlag(FileAttributes.ReparsePoint) || info.Length > MaxPageFileBytes)
        {
            error = "arquivo de página acima do limite permitido ou link simbólico.";
            return false;
        }

        if (!TryReadPngSize(path, out var fileWidth, out var fileHeight))
        {
            error = "o arquivo não é um PNG válido.";
            return false;
        }

        if (fileWidth != width || fileHeight != height)
        {
            error = $"tamanho do PNG ({fileWidth}x{fileHeight}) difere do declarado no atlas ({width}x{height}).";
            return false;
        }

        if (!Raylib.IsWindowReady())
        {
            page = new ToonPageHandle(0, default, width, height);
            return true;
        }

        var texture = Raylib.LoadTexture(path);
        if (!Raylib.IsTextureValid(texture))
        {
            error = "o Raylib não conseguiu criar a textura.";
            return false;
        }

        if (texture.Width != width || texture.Height != height)
        {
            Raylib.UnloadTexture(texture);
            error = "o tamanho da textura carregada difere do declarado no atlas.";
            return false;
        }

        Raylib.SetTextureFilter(texture, TextureFilter.Bilinear);
        Raylib.SetTextureWrap(texture, TextureWrap.Clamp);
        page = new ToonPageHandle(unchecked((int)texture.Id), texture, width, height);
        return true;
    }

    /// <inheritdoc />
    public bool TryLoadFromMemory(string fileName, ReadOnlySpan<byte> bytes, int width, int height, out ToonPageHandle page, out string error)
    {
        page = default;
        error = string.Empty;

        if (bytes.Length < PngHeaderBytes)
        {
            error = "buffer em RAM curto demais para um PNG válido.";
            return false;
        }

        if (!TryParsePngHeader(bytes, out var fileWidth, out var fileHeight))
        {
            error = "os bytes em RAM não formam um PNG válido.";
            return false;
        }

        if (fileWidth != width || fileHeight != height)
        {
            error = $"tamanho do PNG em RAM ({fileWidth}x{fileHeight}) difere do declarado no atlas ({width}x{height}).";
            return false;
        }

        if (!Raylib.IsWindowReady())
        {
            page = new ToonPageHandle(0, default, width, height);
            return true;
        }

        var image = Raylib.LoadImageFromMemory(".png", bytes.ToArray());
        if (!Raylib.IsImageValid(image))
        {
            error = "o Raylib não conseguiu decodificar o PNG pré-carregado em RAM.";
            return false;
        }

        var texture = Raylib.LoadTextureFromImage(image);
        Raylib.UnloadImage(image);

        if (!Raylib.IsTextureValid(texture))
        {
            error = "o Raylib não conseguiu criar a textura a partir do buffer em RAM.";
            return false;
        }

        if (texture.Width != width || texture.Height != height)
        {
            Raylib.UnloadTexture(texture);
            error = "o tamanho da textura carregada da RAM difere do declarado no atlas.";
            return false;
        }

        Raylib.SetTextureFilter(texture, TextureFilter.Bilinear);
        Raylib.SetTextureWrap(texture, TextureWrap.Clamp);
        page = new ToonPageHandle(unchecked((int)texture.Id), texture, width, height);
        return true;
    }

    /// <inheritdoc />
    public bool NeedsPixels => Raylib.IsWindowReady();

    /// <inheritdoc />
    public bool TryLoadPixels(ReadOnlySpan<byte> rgba, int width, int height, out ToonPageHandle page, out string error)
    {
        page = default;
        error = string.Empty;

        if (!Raylib.IsWindowReady())
        {
            page = new ToonPageHandle(0, default, width, height);
            return true;
        }

        if (rgba.Length != (long)width * height * 4)
        {
            error = "os pixels montados não têm o tamanho declarado da página.";
            return false;
        }

        // Textura RGBA8 vazia do tamanho declarado, preenchida em seguida (sem blocos unsafe).
        var blank = Raylib.GenImageColor(width, height, Color.Blank);
        var texture = Raylib.LoadTextureFromImage(blank);
        Raylib.UnloadImage(blank);
        if (!Raylib.IsTextureValid(texture))
        {
            error = "o Raylib não conseguiu criar a textura.";
            return false;
        }

        Raylib.UpdateTexture(texture, rgba);
        Raylib.SetTextureFilter(texture, TextureFilter.Bilinear);
        Raylib.SetTextureWrap(texture, TextureWrap.Clamp);
        page = new ToonPageHandle(unchecked((int)texture.Id), texture, width, height);
        return true;
    }

    /// <inheritdoc />
    public void Unload(ToonPageHandle page)
    {
        if (!page.HasGpuTexture)
            return;

        // Sem janela o contexto GL já não existe (as texturas morreram com ele): descarregar de novo seria inválido.
        if (Raylib.IsWindowReady())
            Raylib.UnloadTexture(page.Texture);
    }

    /// <summary>
    /// Lê largura e altura do cabeçalho IHDR (primeiros 24 bytes) sem decodificar o PNG. Falso para arquivo curto,
    /// assinatura errada, primeiro bloco que não seja IHDR ou dimensões fora de 1…<see cref="ToonAtlasLimits.MaxPageSize"/>.
    /// </summary>
    internal static bool TryReadPngSize(string path, out int width, out int height)
    {
        width = 0;
        height = 0;
        try
        {
            Span<byte> header = stackalloc byte[PngHeaderBytes];
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 1, FileOptions.None);
            var read = 0;
            while (read < PngHeaderBytes)
            {
                var n = stream.Read(header[read..]);
                if (n <= 0)
                    return false;
                read += n;
            }

            return TryParsePngHeader(header, out width, out height);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }

    internal static bool TryParsePngHeader(ReadOnlySpan<byte> header, out int width, out int height)
    {
        width = 0;
        height = 0;
        if (header.Length < PngHeaderBytes || !header[..8].SequenceEqual(PngSignature))
            return false;

        // Comprimento do IHDR = 13 e tipo "IHDR".
        if (header[8] != 0 || header[9] != 0 || header[10] != 0 || header[11] != 13
            || header[12] != (byte)'I' || header[13] != (byte)'H' || header[14] != (byte)'D' || header[15] != (byte)'R')
        {
            return false;
        }

        var w = ReadBigEndian(header[16..20]);
        var h = ReadBigEndian(header[20..24]);
        if (w is < 1 or > ToonAtlasLimits.MaxPageSize || h is < 1 or > ToonAtlasLimits.MaxPageSize)
            return false;

        width = w;
        height = h;
        return true;
    }

    private static int ReadBigEndian(ReadOnlySpan<byte> b)
    {
        var value = ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
        return value > int.MaxValue ? int.MaxValue : (int)value;
    }
}
