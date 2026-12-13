using System.Text;
using AlphaKids.Domain.Toon;

namespace AlphaKids.AtlasPacker;

/// <summary>Parâmetros do verbo <c>pack</c>.</summary>
/// <param name="JobPath">Arquivo do <i>job</i> (<see cref="ToonAtlasDocument"/> sem variantes e sem retângulos).</param>
/// <param name="ExportsDirectory">Raiz das exportações: <c>&lt;raiz&gt;/&lt;escala&gt;x/&lt;id&gt;@&lt;escala&gt;x.png</c>.</param>
/// <param name="OutDirectory">Destino de <c>&lt;contexto&gt;@&lt;escala&gt;x_&lt;n&gt;.png</c> e <c>&lt;contexto&gt;.atlas.json</c>.</param>
/// <param name="Scales">Escalas pedidas (ordem crescente, com a 1); <c>null</c> detecta automaticamente as completas.</param>
/// <param name="MaxPageSize">Maior lado de página (1…4096).</param>
/// <param name="DeriveHalfScale">Quando verdadeiro, gera automaticamente a variante 0,5× (LOW) via downsample Lanczos-3 PMA a partir de 1× se <c>0.5x/</c> não existir.</param>
/// <param name="EmitBc7">Quando verdadeiro, grava também sidecars comprimidos <c>.bc7.dds</c> (BC7 Modo 6, 4:1 VRAM) ao lado dos PNGs sem perdas.</param>
internal sealed record PackRequest(
    string JobPath,
    string ExportsDirectory,
    string OutDirectory,
    IReadOnlyList<float>? Scales,
    int MaxPageSize = ToonAtlasLimits.MaxPageSize,
    bool DeriveHalfScale = false,
    bool EmitBc7 = false);

/// <summary>Resultado de um <c>pack</c> bem-sucedido.</summary>
/// <param name="Atlas">Atlas empacotado (o mesmo que foi gravado em <c>.atlas.json</c>).</param>
/// <param name="Scales">Escalas empacotadas, em ordem crescente.</param>
/// <param name="SkippedScales">Escalas ignoradas na detecção automática (exportação incompleta).</param>
/// <param name="Files">Nomes dos arquivos gravados em <c>--out</c> (páginas e, por último, o <c>.atlas.json</c>).</param>
internal sealed record PackOutcome(
    ToonAtlasDocument Atlas,
    IReadOnlyList<float> Scales,
    IReadOnlyList<float> SkippedScales,
    IReadOnlyList<string> Files);

/// <summary>
/// Núcleo do verbo <c>pack</c> (ADR-0028): lê o <i>job</i>, confere os PNGs exportados de cada escala (existência e tamanho =
/// <see cref="ToonAtlasScalePolicy.ScaledSize"/>), aplica <i>alpha bleed</i> (raio 2) e extrusão de 1 px, empacota com
/// <see cref="ToonAtlasPacker"/> (margem <c>ceil(2 × escala)</c>), compõe páginas com fundo transparente e <b>alfa direto</b> e
/// grava páginas + <c>.atlas.json</c>. Determinístico: mesmas entradas ⇒ saídas idênticas byte a byte. Nada é gravado em
/// <c>--out</c> se algum passo falhar antes da troca final; os nomes de arquivo vêm de <see cref="ToonAtlasNaming"/> e são conferidos
/// por <see cref="PackFiles.ResolveChild"/> (CWE-22).
/// </summary>
internal static class AtlasJobPacker
{
    /// <summary>Raio do <i>alpha bleed</i> Voronoi aplicado a cada desenho antes da extrusão (4 px — Micro-Fase A.2 / T-GDD §2.2).</summary>
    public const int BleedRadius = 4;

    /// <summary>Largura, em px, da extrusão de bordas de cada desenho.</summary>
    public const int ExtrusionPixels = 1;

    private const int MaxListedMissing = 8;

    /// <summary>Margem entre pegadas, em px: <c>max(2, ceil(2 × escala))</c> (0,5× → 2, 1× → 2, 1,5× → 3, 2× → 4, 3× → 6).</summary>
    public static int MarginFor(float scale) => Math.Max(2, (int)Math.Ceiling(2.0 * scale));

    /// <summary>Empacota o <i>job</i>; avisos (escalas ignoradas) vão para <paramref name="warnings"/>.</summary>
    /// <exception cref="InvalidDataException">Job inválido, PNG com tamanho errado, item grande demais ou páginas demais (<see cref="PackProblemsException"/> lista os problemas).</exception>
    /// <exception cref="FileNotFoundException">Job ou PNG de exportação ausente.</exception>
    /// <exception cref="FormatException">PNG corrompido ou JSON inválido.</exception>
    public static PackOutcome Pack(PackRequest request, TextWriter warnings)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(warnings);
        if (request.MaxPageSize is < 1 or > ToonAtlasLimits.MaxPageSize)
            throw new ArgumentOutOfRangeException(nameof(request), request.MaxPageSize, $"O tamanho máximo de página deve estar entre 1 e {ToonAtlasLimits.MaxPageSize}.");

        var job = ReadJob(request.JobPath);
        var drawings = job.Drawings;

        var exportsRoot = Path.GetFullPath(request.ExportsDirectory);
        if (!Directory.Exists(exportsRoot))
            throw new DirectoryNotFoundException($"Diretório de exportações não encontrado: '{exportsRoot}'.");

        var (scales, skipped, exportPaths, derivedFlags) = SelectScales(job, exportsRoot, request.Scales, request.DeriveHalfScale, warnings);
        CheckExportHeaders(drawings, scales, exportPaths, derivedFlags);

        var outRoot = Path.GetFullPath(request.OutDirectory);
        Directory.CreateDirectory(outRoot);

        var variants = new List<ToonAtlasVariant>(scales.Count);
        var rects = new List<ToonAtlasRect>?[drawings.Count];
        using var staged = new PackFiles.StagedWrites(outRoot);

        for (var s = 0; s < scales.Count; s++)
        {
            var scale = scales[s];
            var pages = PackVariant(job, scale, exportPaths[s], derivedFlags[s], request.MaxPageSize, request.EmitBc7, staged, rects);
            variants.Add(new ToonAtlasVariant { Scale = scale, Pages = pages });
        }

        var packedDrawings = new List<ToonAtlasDrawing>(drawings.Count);
        for (var i = 0; i < drawings.Count; i++)
            packedDrawings.Add(drawings[i] with { Rects = rects[i] ?? [] });

        var atlas = job with { Variants = variants, Drawings = packedDrawings };
        var problems = ToonAtlasDocumentValidator.Validate(atlas, ToonAtlasStage.Packed);
        if (problems.Count > 0)
            throw new PackProblemsException("Falha interna: o atlas gerado não passou na validação.", problems);

        string json;
        try
        {
            json = atlas.ToJson();
        }
        catch (InvalidOperationException ex)
        {
            throw new InvalidDataException($"Não foi possível serializar o atlas: {ex.Message}", ex);
        }

        staged.Stage(ToonAtlasNaming.AtlasFileName(atlas.Context), new UTF8Encoding(false).GetBytes(json + "\n"));
        var files = staged.FileNames;
        staged.Commit();
        return new PackOutcome(atlas, scales, skipped, files);
    }

    // ───────────────────────────── Job e escalas ─────────────────────────────

    private static ToonAtlasDocument ReadJob(string jobPath)
    {
        var json = PackFiles.ReadUtf8Text(jobPath, PackFiles.MaxJsonBytes, "Job");
        var job = ToonAtlasDocument.Parse(json);
        var problems = ToonAtlasDocumentValidator.Validate(job, ToonAtlasStage.Job);
        if (problems.Count > 0)
            throw new PackProblemsException($"O job '{Path.GetFileName(jobPath)}' é inválido:", problems);

        if (job.Drawings.Count == 0)
            throw new InvalidDataException($"O job '{Path.GetFileName(jobPath)}' não tem desenhos para empacotar.");

        return job;
    }

    /// <summary>
    /// Decide as escalas e resolve, para cada uma, os caminhos dos PNGs na ordem dos desenhos do job. Escolhidas explicitamente: todas
    /// precisam estar completas. Automático: entram as completas; as demais geram aviso (a escala 1 é obrigatória).
    /// </summary>
    private static (List<float> Scales, List<float> Skipped, List<string[]> Paths, List<bool> DerivedFrom1x) SelectScales(
        ToonAtlasDocument job,
        string exportsRoot,
        IReadOnlyList<float>? requested,
        bool deriveHalfScale,
        TextWriter warnings)
    {
        var explicitScales = requested is not null;
        IReadOnlyList<float> candidates = requested ?? (deriveHalfScale ? ToonRenderProfiles.SupportedPackScales : ToonRenderProfiles.AtlasScales);
        if (explicitScales)
            ValidateRequestedScales(candidates);

        var used = new List<float>();
        var skipped = new List<float>();
        var paths = new List<string[]>();
        var derivedFlags = new List<bool>();
        var failures = new List<string>();
        string[]? oneXPaths = null;

        // Resolve 1x primeiro para saber se há base disponível caso --derive-half precise derivar 0.5x.
        var oneXDir = PackFiles.ResolveChild(exportsRoot, "1x");
        var candidateOneX = new string[job.Drawings.Count];
        var oneXComplete = true;
        for (var i = 0; i < candidateOneX.Length; i++)
        {
            var name = ToonAtlasNaming.ExportFileName(job.Drawings[i].Id, 1f);
            candidateOneX[i] = PackFiles.ResolveChild(oneXDir, name);
            if (!File.Exists(candidateOneX[i]))
                oneXComplete = false;
        }

        if (oneXComplete)
            oneXPaths = candidateOneX;

        foreach (var scale in candidates)
        {
            var scaleText = ToonAtlasNaming.ScaleText(scale);
            var directory = PackFiles.ResolveChild(exportsRoot, scaleText + "x");
            var filePaths = new string[job.Drawings.Count];
            var missing = new List<string>();
            for (var i = 0; i < filePaths.Length; i++)
            {
                var name = ToonAtlasNaming.ExportFileName(job.Drawings[i].Id, scale);
                filePaths[i] = PackFiles.ResolveChild(directory, name);
                if (!File.Exists(filePaths[i]))
                    missing.Add(name);
            }

            if (missing.Count == 0)
            {
                used.Add(scale);
                paths.Add(filePaths);
                derivedFlags.Add(false);
                continue;
            }

            if (scale == ToonRenderProfiles.LowHalfScale && deriveHalfScale && oneXPaths is not null)
            {
                used.Add(scale);
                paths.Add(oneXPaths);
                derivedFlags.Add(true);
                continue;
            }

            var must = explicitScales || scale == 1f;
            var detail = DescribeMissing(missing, filePaths.Length, directory);
            if (must)
                failures.Add($"escala {scaleText}x: {detail}");
            else
            {
                skipped.Add(scale);
                warnings.WriteLine($"Aviso: variante {scaleText}x ignorada — {detail}");
            }
        }

        if (failures.Count > 0)
            throw new PackProblemsException("Exportações ausentes:", failures);

        return (used, skipped, paths, derivedFlags);
    }

    private static void ValidateRequestedScales(IReadOnlyList<float> scales)
    {
        var previous = 0f;
        var hasBase = false;
        foreach (var scale in scales)
        {
            if (!ToonRenderProfiles.SupportedPackScales.Contains(scale) || scale <= previous)
                throw new ArgumentException("As escalas pedidas devem ser valores de {0,5; 1; 1,5; 2; 3} em ordem estritamente crescente.", nameof(scales));

            hasBase |= scale == 1f;
            previous = scale;
        }

        if (!hasBase)
            throw new ArgumentException("As escalas pedidas devem incluir a escala 1.", nameof(scales));
    }

    private static string DescribeMissing(List<string> missing, int total, string directory)
    {
        var shown = string.Join(", ", missing.Take(MaxListedMissing));
        var more = missing.Count > MaxListedMissing ? $" e mais {missing.Count - MaxListedMissing}" : string.Empty;
        return missing.Count == total
            ? $"nenhum dos {total} PNG foi encontrado em '{directory}' (ex.: {shown}{more})."
            : $"faltam {missing.Count} de {total} PNG em '{directory}': {shown}{more}.";
    }

    // ───────────────────────────── Conferência dos PNGs ─────────────────────────────

    /// <summary>Confere, só pelo IHDR, que cada PNG existe, é legível e tem exatamente o tamanho esperado; reúne todos os problemas.</summary>
    private static void CheckExportHeaders(IReadOnlyList<ToonAtlasDrawing> drawings, List<float> scales, List<string[]> exportPaths, List<bool> derivedFlags)
    {
        var problems = new List<string>();
        for (var s = 0; s < scales.Count; s++)
        {
            var sourceScale = derivedFlags[s] ? 1f : scales[s];
            for (var i = 0; i < drawings.Count; i++)
            {
                var path = exportPaths[s][i];
                var name = Path.GetFileName(path);
                var expectedWidth = ToonAtlasScalePolicy.ScaledSize(drawings[i].Width, sourceScale);
                var expectedHeight = ToonAtlasScalePolicy.ScaledSize(drawings[i].Height, sourceScale);
                try
                {
                    var header = PackFiles.ReadPngHeader(path);
                    if (header.Width != expectedWidth || header.Height != expectedHeight)
                    {
                        problems.Add($"'{name}' tem {header.Width}x{header.Height} px; esperado {expectedWidth}x{expectedHeight} " +
                                     $"(desenho lógico {drawings[i].Width}x{drawings[i].Height} na escala {ToonAtlasNaming.ScaleText(sourceScale)}x).");
                    }
                }
                catch (FormatException ex)
                {
                    problems.Add($"'{name}' não é um PNG válido: {ex.Message}");
                }
            }
        }

        if (problems.Count > 0)
            throw new PackProblemsException("PNGs exportados com problemas:", problems);
    }

    // ───────────────────────────── Empacotamento e composição ─────────────────────────────

    private static List<ToonAtlasPage> PackVariant(
        ToonAtlasDocument job,
        float scale,
        string[] exportPaths,
        bool derivedFrom1x,
        int maxPageSize,
        bool emitBc7,
        PackFiles.StagedWrites staged,
        List<ToonAtlasRect>?[] rects)
    {
        var drawings = job.Drawings;
        var margin = MarginFor(scale);
        var scaleText = ToonAtlasNaming.ScaleText(scale);

        var sizes = new (int Width, int Height)[drawings.Count];
        var items = new ToonPackItem[drawings.Count];
        var maxSide = 1 << System.Numerics.BitOperations.Log2((uint)maxPageSize);
        for (var i = 0; i < items.Length; i++)
        {
            sizes[i] = (ToonAtlasScalePolicy.ScaledSize(drawings[i].Width, scale), ToonAtlasScalePolicy.ScaledSize(drawings[i].Height, scale));
            items[i] = new ToonPackItem(sizes[i].Width + (2 * ExtrusionPixels), sizes[i].Height + (2 * ExtrusionPixels));
            if ((long)items[i].Width + (2L * margin) > maxSide || (long)items[i].Height + (2L * margin) > maxSide)
            {
                throw new InvalidDataException(
                    $"O desenho '{drawings[i].Id}' ({sizes[i].Width}x{sizes[i].Height} px na escala {scaleText}x, com extrusão e margem de {margin} px) " +
                    $"não cabe numa página de {maxSide}x{maxSide} px (--max-page {maxPageSize}).");
            }
        }

        ToonPackResult layout;
        try
        {
            layout = ToonAtlasPacker.Pack(items, new ToonPackSettings(margin, maxPageSize, PowerOfTwo: true));
        }
        catch (ArgumentException ex)
        {
            throw new InvalidDataException($"Não foi possível empacotar a escala {scaleText}x: {ex.Message}", ex);
        }

        if (layout.Pages.Count > ToonAtlasLimits.MaxPagesPerVariant)
        {
            throw new InvalidDataException(
                $"A escala {scaleText}x precisaria de {layout.Pages.Count} páginas (limite {ToonAtlasLimits.MaxPagesPerVariant}); aumente --max-page ou divida o contexto '{job.Context}'.");
        }

        var perPage = new List<int>[layout.Pages.Count];
        for (var p = 0; p < perPage.Length; p++)
            perPage[p] = [];

        for (var i = 0; i < items.Length; i++)
            perPage[layout.Placements[i].Page].Add(i);

        var pages = new List<ToonAtlasPage>(perPage.Length);
        for (var p = 0; p < perPage.Length; p++)
        {
            var size = layout.Pages[p];
            var image = PngImage.CreateTransparent(size.Width, size.Height);
            foreach (var i in perPage[p])
            {
                var placement = layout.Placements[i];
                var prepared = PrepareDrawing(
                    exportPaths[i],
                    derivedFrom1x ? drawings[i].Width : sizes[i].Width,
                    derivedFrom1x ? drawings[i].Height : sizes[i].Height,
                    sizes[i].Width,
                    sizes[i].Height,
                    derivedFrom1x);
                ImageOps.Blit(image, prepared, placement.X, placement.Y);
                (rects[i] ??= []).Add(new ToonAtlasRect
                {
                    Scale = scale,
                    Page = p,
                    X = placement.X + ExtrusionPixels,
                    Y = placement.Y + ExtrusionPixels,
                    Width = sizes[i].Width,
                    Height = sizes[i].Height,
                });
            }

            var fileName = ToonAtlasNaming.PageFileName(job.Context, scale, p);
            staged.Stage(fileName, PngCodec.Encode(image));

            string? bc7File = null;
            if (emitBc7)
            {
                bc7File = ToonAtlasNaming.Bc7PageFileName(job.Context, scale, p);
                staged.Stage(bc7File, Bc7Codec.EncodeDds(image, srgb: true));
            }

            pages.Add(new ToonAtlasPage { File = fileName, Width = size.Width, Height = size.Height, Bc7File = bc7File });
        }

        return pages;
    }

    private static bool IsFullyTransparent(PngImage image)
    {
        var pixels = image.Pixels;
        for (var i = 3; i < pixels.Length; i += PngImage.BytesPerPixel)
        {
            if (pixels[i] != 0)
                return false;
        }

        return true;
    }

    /// <summary>
    /// Decodifica o PNG, confere o tamanho, aplica downsample Lanczos-3 PMA quando derivado para 0,5× e
    /// executa <i>alpha bleed</i> Voronoi (4 px) + extrusão (1 px) em alfa direto (zero dark fringing).
    /// </summary>
    private static PngImage PrepareDrawing(
        string path,
        int expectedSourceWidth,
        int expectedSourceHeight,
        int targetWidth,
        int targetHeight,
        bool downsampleToTarget)
    {
        var name = Path.GetFileName(path);
        PngImage image;
        try
        {
            image = PngCodec.Decode(PackFiles.ReadAllBounded(path, PackFiles.MaxPngBytes, "PNG"));
        }
        catch (FormatException ex)
        {
            throw new InvalidDataException($"O PNG '{name}' é inválido: {ex.Message}", ex);
        }

        if (image.Width != expectedSourceWidth || image.Height != expectedSourceHeight)
        {
            throw new InvalidDataException($"O PNG '{name}' tem {image.Width}x{image.Height} px; esperado {expectedSourceWidth}x{expectedSourceHeight}.");
        }

        if (IsFullyTransparent(image))
        {
            throw new InvalidDataException(
                $"O PNG '{name}' está totalmente transparente (alfa 0 em todos os pixels): a exportação saiu em branco. Reexporte o desenho antes de empacotar.");
        }

        if (downsampleToTarget && (image.Width != targetWidth || image.Height != targetHeight))
            image = ImageOps.Resize(image, targetWidth, targetHeight, ResizeFilter.Lanczos3);

        return ImageOps.ExtrudeEdges(ImageOps.BleedTransparent(image, BleedRadius), ExtrusionPixels);
    }
}
