using AlphaKids.ArtBake.Glint;
using AlphaKids.ArtBake.Mesh;
using AlphaKids.ArtBake.Raster;
using AlphaKids.ArtBake.Splash;
using AlphaKids.AtlasPacker;
using AlphaKids.Domain.Toon;

namespace AlphaKids.ArtBake;

/// <summary>Um verbo da linha de comando do baker.</summary>
internal interface IBakeVerb
{
    /// <summary>Nome na linha de comando (minúsculas).</summary>
    string Name { get; }

    /// <summary>Resumo de uma linha, em pt-BR.</summary>
    string Summary { get; }

    /// <summary>Texto de uso completo (sintaxe e opções), em pt-BR.</summary>
    string Usage { get; }

    /// <summary>Executa o verbo com os argumentos que vêm depois do nome; devolve o código de saída.</summary>
    int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error);
}

/// <summary>Parte comum dos verbos: opções compartilhadas e o fim do fluxo (mesclar o job, gravar PNGs e folhas, resumir).</summary>
internal static class BakeCommon
{
    /// <summary>Pasta de exportações (<c>&lt;pasta&gt;/&lt;escala&gt;x/...</c>).</summary>
    public static readonly BakeOption Exports = new("exports", "Pasta das exportações: <pasta>/<escala>x/<id>@<escala>x.png (escalas 1, 1.5, 2 e 3).", "pasta", Required: true);

    /// <summary>Arquivo de job versionado.</summary>
    public static readonly BakeOption Job = new("job", "Arquivo do job (<contexto>.job.json): criado se não existir, senão mesclado por ID.", "arquivo", Required: true);

    /// <summary>Contexto do atlas.</summary>
    public static readonly BakeOption Context = new("context", "Contexto do atlas (padrão: deduzido do nome <contexto>.job.json ou do próprio arquivo).", "contexto");

    /// <summary>Identificador do asset.</summary>
    public static readonly BakeOption Id = new("id", "ID do asset (snake_case): vira o ID do clipe e o prefixo <id>_NN dos desenhos.", "id", Required: true);

    /// <summary>Quantidade de quadros.</summary>
    public static BakeOption Frames(string description) => new("frames", description, "n");

    /// <summary>Lado lógico do desenho.</summary>
    public static BakeOption Size(string description) => new("size", description, "px");

    /// <summary>Sinalizador que desliga as folhas de contato.</summary>
    public static readonly BakeOption NoReview = new("no-review", "Não gera as folhas de contato em <exports>/_review/.");

    /// <summary>Valida o ID do asset (e dos seus quadros) como erro de uso.</summary>
    /// <exception cref="BakeUsageException">ID inválido.</exception>
    public static string RequireAssetId(BakeOptions options)
    {
        var id = options.GetRequiredValue("id");
        try
        {
            _ = AssetExporter.FrameId(id, 0);
        }
        catch (ArgumentException ex)
        {
            throw new BakeUsageException(ex.Message);
        }

        return id;
    }

    /// <summary>Mescla no job (validando antes de gravar qualquer coisa), grava PNGs e folhas e imprime o resumo.</summary>
    public static int Finish(BakedAsset asset, BakeOptions options, TextWriter output)
    {
        var jobPath = options.GetRequiredValue("job");
        var exports = options.GetRequiredValue("exports");

        // 1) Valida o job em memória: se estiver inválido nada é gravado.
        var merged = JobFile.PrepareMerge(jobPath, options.GetValue("context"), asset.Drawings, asset.Clip);

        // 2) PNGs e folhas de contato; 3) job.
        var files = AssetExporter.WriteFiles(asset, exports, writeReview: !options.Has("no-review"));
        JobFile.Write(jobPath, merged);

        var clip = asset.Clip;
        output.WriteLine($"Asset '{asset.AssetId}' gerado: {asset.Drawings.Count} desenho(s), clipe a {clip.Fps}/s ({LoopText(clip.Loop)}, cadência {CadenceText(clip.Cadence)}).");
        foreach (var scale in asset.Scales)
        {
            var first = scale.Frames[0];
            output.WriteLine($"  {ToonAtlasNaming.ScaleText(scale.Scale)}x: {scale.Frames.Count} PNG(s) de {first.Width}x{first.Height} px.");
        }

        output.WriteLine($"Exportações em '{Path.GetFullPath(exports)}' ({files.Count} arquivo(s)).");
        output.WriteLine($"Job '{Path.GetFullPath(jobPath)}' atualizado (contexto '{merged.Context}': {merged.Drawings.Count} desenho(s), {merged.Clips.Count} clipe(s)).");
        return ArtBakeCli.ExitOk;
    }

    private static string LoopText(ToonLoopMode loop) => loop switch
    {
        ToonLoopMode.Once => "uma vez",
        ToonLoopMode.Loop => "em laço",
        _ => "vai e volta",
    };

    private static string CadenceText(ToonClipCadence cadence) => cadence == ToonClipCadence.Effect ? "de efeito" : "de personagem";
}

/// <summary>
/// Verbo <c>spin</c>: renderiza uma malha do pacote <c>.akpak</c> como turntable cartum (volta de 360° em torno do eixo vertical,
/// câmera ortográfica levemente inclinada) em todas as escalas, e mescla desenhos (com o socket <c>glint</c>) e clipe no job.
/// </summary>
internal sealed class SpinVerb : IBakeVerb
{
    private const int DefaultFrames = 8;
    private const int DefaultSize = 64;

    private static readonly BakeOption[] Options =
    [
        new("pack", "Pacote de malhas (.akpak) já presente no repositório (a malha vem do LOD 0).", "arquivo", Required: true),
        new("mesh", "ID da malha no pacote (ex.: plat_moeda_estrela).", "id", Required: true),
        BakeCommon.Id,
        BakeCommon.Frames($"Quadros da volta completa, de 2 a 64 (padrão {DefaultFrames})."),
        BakeCommon.Size($"Lado lógico do desenho em px, de 16 a 512 (padrão {DefaultSize})."),
        BakeCommon.Exports,
        BakeCommon.Job,
        BakeCommon.Context,
        BakeCommon.NoReview,
    ];

    public string Name => "spin";

    public string Summary => "Gera o turntable cartum de uma malha do pacote (PNGs 1x/1.5x/2x/3x + job).";

    public string Usage => BakeOptions.FormatUsage(Name, Summary, Options);

    public int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        var options = BakeOptions.Parse(args, Options);
        var assetId = BakeCommon.RequireAssetId(options);
        var frames = options.GetInt32("frames", DefaultFrames, 2, 64);
        var size = options.GetInt32("size", DefaultSize, 16, 512);

        var mesh = ToonMeshData.Load(options.GetRequiredValue("pack"), options.GetRequiredValue("mesh"));
        output.WriteLine($"Malha '{mesh.Id}': {mesh.TriangleCount} triângulo(s); {frames} quadro(s) de {size}x{size} px lógicos.");

        var asset = SpinBaker.Bake(mesh, assetId, new SpinSettings(size, frames));
        return BakeCommon.Finish(asset, options, output);
    }
}

/// <summary>
/// Verbo <c>glint</c>: gera o brilho procedural (estrela de 4 pontas côncava que cresce e some, mais cruzinhas) autorado a 24/s e
/// mescla desenhos e clipe no job.
/// </summary>
internal sealed class GlintVerb : IBakeVerb
{
    private const int DefaultFrames = 8;
    private const int DefaultSize = 48;

    private static readonly BakeOption[] Options =
    [
        BakeCommon.Id,
        BakeCommon.Frames($"Desenhos a 24/s, múltiplo de 4 de 4 a 64 (padrão {DefaultFrames}); os pares são a base a 12/s."),
        BakeCommon.Size($"Lado lógico do desenho em px, de 16 a 512 (padrão {DefaultSize})."),
        BakeCommon.Exports,
        BakeCommon.Job,
        BakeCommon.Context,
        BakeCommon.NoReview,
    ];

    public string Name => "glint";

    public string Summary => "Gera o brilho procedural de estrela de 4 pontas (PNGs 1x/1.5x/2x/3x + job).";

    public string Usage => BakeOptions.FormatUsage(Name, Summary, Options);

    public int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        var options = BakeOptions.Parse(args, Options);
        var assetId = BakeCommon.RequireAssetId(options);
        var frames = options.GetInt32("frames", DefaultFrames, 4, 64);
        if (frames % 4 != 0)
            throw new BakeUsageException($"O valor de --frames deve ser múltiplo de 4 (recebido '{frames}').");

        var size = options.GetInt32("size", DefaultSize, 16, 512);
        output.WriteLine($"Brilho procedural: {frames} desenho(s) a {GlintBaker.Fps}/s de {size}x{size} px lógicos.");

        var asset = GlintBaker.Bake(assetId, new GlintSettings(size, frames));
        return BakeCommon.Finish(asset, options, output);
    }
}

/// <summary>Verbo <c>splash</c>: gera os sprites cartum determinísticos do atlas <c>splash_fx</c> (Micro-Fase B.1).</summary>
internal sealed class SplashVerb : IBakeVerb
{
    private static readonly BakeOption[] Options =
    [
        BakeCommon.Exports,
        BakeCommon.Job,
        BakeCommon.Context,
        BakeCommon.NoReview,
    ];

    public string Name => "splash";

    public string Summary => "Gera os sprites de FX e props cartum do wallpaper animado da tela inicial (splash_fx).";

    public string Usage => BakeOptions.FormatUsage(Name, Summary, Options);

    public int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        var options = BakeOptions.Parse(args, Options);
        foreach (var asset in SplashFxBaker.BakeAll())
        {
            var code = BakeCommon.Finish(asset, options, output);
            if (code != ArtBakeCli.ExitOk)
                return code;
        }

        return ArtBakeCli.ExitOk;
    }
}
