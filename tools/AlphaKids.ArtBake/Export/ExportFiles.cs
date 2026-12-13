using AlphaKids.AtlasPacker;
using AlphaKids.Domain.Toon;

namespace AlphaKids.ArtBake;

/// <summary>
/// E/S das exportações do baker, no layout que o verbo <c>pack</c> lê: <c>&lt;exports&gt;/&lt;escala&gt;x/&lt;id&gt;@&lt;escala&gt;x.png</c>
/// (escala <c>1</c>, <c>1.5</c>, <c>2</c>, <c>3</c>). Os nomes vêm de <see cref="ToonAtlasNaming"/>; a gravação é por arquivo
/// temporário + troca, então uma execução interrompida nunca deixa um PNG pela metade.
/// </summary>
internal static class ExportFiles
{
    /// <summary>Nome da subpasta das folhas de contato (não é lida pelo <c>pack</c>, que só olha as pastas <c>&lt;escala&gt;x</c>).</summary>
    public const string ReviewFolderName = "_review";

    /// <summary>Sufixo dos arquivos temporários de gravação.</summary>
    public const string TempSuffix = ".tmp";

    /// <summary>Escalas exportadas: todas as variantes do pipeline (1, 1,5, 2 e 3).</summary>
    public static IReadOnlyList<float> Scales => ToonRenderProfiles.AtlasScales;

    /// <summary>Pasta de uma escala: <c>&lt;exports&gt;/1x</c>, <c>1.5x</c>, <c>2x</c>, <c>3x</c>.</summary>
    public static string ScaleDirectory(string exportsDirectory, float scale)
    {
        ArgumentException.ThrowIfNullOrEmpty(exportsDirectory);
        return Path.Combine(exportsDirectory, ToonAtlasNaming.ScaleText(scale) + "x");
    }

    /// <summary>Caminho do PNG de um desenho numa escala.</summary>
    /// <exception cref="ArgumentException">ID fora do padrão (<see cref="ToonAtlasNaming.IsValidId"/>).</exception>
    public static string DrawingPath(string exportsDirectory, string drawingId, float scale) =>
        Path.Combine(ScaleDirectory(exportsDirectory, scale), ToonAtlasNaming.ExportFileName(drawingId, scale));

    /// <summary>Pasta das folhas de contato de revisão.</summary>
    public static string ReviewDirectory(string exportsDirectory)
    {
        ArgumentException.ThrowIfNullOrEmpty(exportsDirectory);
        return Path.Combine(exportsDirectory, ReviewFolderName);
    }

    /// <summary>Codifica e grava o PNG de um desenho; devolve o caminho completo gravado.</summary>
    public static string WriteDrawing(string exportsDirectory, string drawingId, float scale, PngImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        var path = Path.GetFullPath(DrawingPath(exportsDirectory, drawingId, scale));
        WriteAtomic(path, PngCodec.Encode(image));
        return path;
    }

    /// <summary>Grava <paramref name="bytes"/> em <paramref name="path"/> criando as pastas e trocando o arquivo de uma só vez.</summary>
    public static void WriteAtomic(string path, byte[] bytes)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(bytes);

        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        var temp = path + TempSuffix;
        if (File.Exists(temp))
            File.Delete(temp);

        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                stream.Write(bytes, 0, bytes.Length);

            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }
}
