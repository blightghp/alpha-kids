using System.Globalization;
using System.Text;
using AlphaKids.Domain.Imaging;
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
/// <param name="SingleMasterScale">
/// Quando preenchida, grava em disco só as páginas desta escala (a mestra, a maior do atlas); as demais variantes são declaradas com
/// <c>derived_from</c> e os mesmos retângulos de um empacotamento completo, e o jogo as monta na carga (mesma memória de textura).
/// </param>
internal sealed record PackRequest(
    string JobPath,
    string ExportsDirectory,
    string OutDirectory,
    IReadOnlyList<float>? Scales,
    int MaxPageSize = ToonAtlasLimits.MaxPageSize,
    bool DeriveHalfScale = false,
    bool EmitBc7 = false,
    float? SingleMasterScale = null,
    bool Palette = false);

/// <summary>Resultado de um <c>pack</c> bem-sucedido.</summary>
/// <param name="Atlas">Atlas empacotado (o mesmo que foi gravado em <c>.atlas.json</c>).</param>
/// <param name="Scales">Escalas empacotadas, em ordem crescente.</param>
/// <param name="SkippedScales">Escalas ignoradas na detecção automática (exportação incompleta).</param>
/// <param name="Files">Nomes dos arquivos gravados em <c>--out</c> (páginas e, por último, o <c>.atlas.json</c>).</param>
/// <param name="RemovedFiles">Páginas antigas deste contexto apagadas de <c>--out</c> (só no modo de escala mestra única).</param>
internal sealed record PackOutcome(
    ToonAtlasDocument Atlas,
    IReadOnlyList<float> Scales,
    IReadOnlyList<float> SkippedScales,
    IReadOnlyList<string> Files,
    IReadOnlyList<string> RemovedFiles);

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
    public const int BleedRadius = ToonDerivedPages.BleedRadius;

    /// <summary>Largura, em px, da extrusão de bordas de cada desenho.</summary>
    public const int ExtrusionPixels = ToonDerivedPages.ExtrusionPixels;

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

        var (scales, skipped, exportPaths, derivedFlags) = request.SingleMasterScale is { } masterScale
            ? SelectSingleMaster(job, exportsRoot, request.Scales, masterScale)
            : SelectScales(job, exportsRoot, request.Scales, request.DeriveHalfScale, warnings);
        CheckExportHeaders(drawings, scales, exportPaths, derivedFlags);

        var outRoot = Path.GetFullPath(request.OutDirectory);
        Directory.CreateDirectory(outRoot);

        var variants = new List<ToonAtlasVariant>(scales.Count);
        var rects = new List<ToonAtlasRect>?[drawings.Count];
        using var staged = new PackFiles.StagedWrites(outRoot);

        for (var s = 0; s < scales.Count; s++)
        {
            var scale = scales[s];
            var derivedFrom = request.SingleMasterScale is { } master && scale != master ? master : (float?)null;
            var pages = derivedFrom is null
                ? PackVariant(job, scale, exportPaths[s], derivedFlags[s], request.MaxPageSize, request.EmitBc7, request.Palette, staged, rects, warnings)
                : DeclareDerivedVariant(job, scale, request.MaxPageSize, rects);
            variants.Add(new ToonAtlasVariant { Scale = scale, DerivedFrom = derivedFrom, Pages = pages });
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
        var removed = request.SingleMasterScale is null ? [] : RemoveStalePages(outRoot, atlas, files);
        return new PackOutcome(atlas, scales, skipped, files, removed);
    }

    /// <summary>
    /// Escala mestra única: exige a exportação completa só da mestra; as demais escalas pedidas (padrão 0,5/1/1,5/2 até a mestra)
    /// entram sem exportação. A mestra tem de ser a maior e a 1× continua obrigatória.
    /// </summary>
    private static (List<float> Scales, List<float> Skipped, List<string[]> Paths, List<bool> DerivedFrom1x) SelectSingleMaster(
        ToonAtlasDocument job,
        string exportsRoot,
        IReadOnlyList<float>? requested,
        float master)
    {
        var scales = requested?.ToList()
            ?? ToonRenderProfiles.SupportedPackScales.Where(s => s <= master).ToList();
        ValidateRequestedScales(scales);
        if (!ToonRenderProfiles.SupportedPackScales.Contains(master) || scales[^1] != master)
            throw new ArgumentException("A escala mestra deve ser a maior das escalas empacotadas.", nameof(master));

        var directory = PackFiles.ResolveChild(exportsRoot, ToonAtlasNaming.ScaleText(master) + "x");
        var filePaths = new string[job.Drawings.Count];
        var missing = new List<string>();
        for (var i = 0; i < filePaths.Length; i++)
        {
            var name = ToonAtlasNaming.ExportFileName(job.Drawings[i].Id, master);
            filePaths[i] = PackFiles.ResolveChild(directory, name);
            if (!File.Exists(filePaths[i]))
                missing.Add(name);
        }

        if (missing.Count > 0)
            throw new PackProblemsException("Exportações ausentes:", [$"escala mestra {ToonAtlasNaming.ScaleText(master)}x: {DescribeMissing(missing, filePaths.Length, directory)}"]);

        // Só a mestra precisa de PNG: as derivadas apontam para a lista vazia e são apenas declaradas.
        var paths = scales.ConvertAll(s => s == master ? filePaths : []);
        return (scales, [], paths, scales.ConvertAll(static _ => false));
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
            if (exportPaths[s].Length == 0)
                continue; // variante derivada da mestra: não há exportação própria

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
        bool palette,
        PackFiles.StagedWrites staged,
        List<ToonAtlasRect>?[] rects,
        TextWriter warnings)
    {
        var drawings = job.Drawings;
        var (sizes, layout) = LayOutVariant(job, scale, maxPageSize);

        var perPage = new List<int>[layout.Pages.Count];
        for (var p = 0; p < perPage.Length; p++)
            perPage[p] = [];

        for (var i = 0; i < drawings.Count; i++)
            perPage[layout.Placements[i].Page].Add(i);

        var pages = new List<ToonAtlasPage>(perPage.Length);
        for (var p = 0; p < perPage.Length; p++)
        {
            var size = layout.Pages[p];
            var image = PngImage.CreateTransparent(size.Width, size.Height);
            var regions = new List<(int X, int Y, int Width, int Height)>(perPage[p].Count);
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
                var rect = RectFor(scale, placement, sizes[i]);
                regions.Add((rect.X, rect.Y, rect.Width, rect.Height));
                (rects[i] ??= []).Add(rect);
            }

            var fileName = ToonAtlasNaming.PageFileName(job.Context, scale, p);
            var bytes = PngCodec.Encode(image);
            if (palette)
                (image, bytes) = TryPalette(image, regions, bytes, fileName, warnings);
            staged.Stage(fileName, bytes);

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

    /// <summary>
    /// Página indexada quando a diferença fica dentro do limite e o arquivo encolhe; senão a página continua em cor
    /// verdadeira. Devolve a imagem que o jogo vai ver, para o BC7 sair coerente com o PNG.
    /// </summary>
    private static (PngImage Image, byte[] Bytes) TryPalette(
        PngImage image,
        List<(int X, int Y, int Width, int Height)> regions,
        byte[] truecolor,
        string fileName,
        TextWriter warnings)
    {
        var reduced = PaletteQuantizer.Quantize(image, regions);
        var quality = string.Create(CultureInfo.InvariantCulture, $"erro médio {reduced.MeanError:0.00}, p99 {reduced.HighError}");
        if (!PaletteQuantizer.IsAcceptable(reduced))
        {
            warnings.WriteLine($"Paleta recusada em '{fileName}' ({quality}): página mantida em cor verdadeira.");
            return (image, truecolor);
        }

        var indexed = PngEncoder.EncodeIndexed(image.Width, image.Height, reduced.Indices, reduced.Palette);
        if (indexed.Length >= truecolor.Length)
            return (image, truecolor);

        warnings.WriteLine($"Paleta aplicada em '{fileName}' ({quality}): {truecolor.Length:N0} -> {indexed.Length:N0} bytes.");
        return (reduced.Image, indexed);
    }

    /// <summary>Declara as páginas e os retângulos de uma variante derivada: o mesmo leiaute de uma variante gravada, sem pixels.</summary>
    private static List<ToonAtlasPage> DeclareDerivedVariant(ToonAtlasDocument job, float scale, int maxPageSize, List<ToonAtlasRect>?[] rects)
    {
        var (sizes, layout) = LayOutVariant(job, scale, maxPageSize);
        for (var i = 0; i < job.Drawings.Count; i++)
            (rects[i] ??= []).Add(RectFor(scale, layout.Placements[i], sizes[i]));

        var pages = new List<ToonAtlasPage>(layout.Pages.Count);
        for (var p = 0; p < layout.Pages.Count; p++)
        {
            var size = layout.Pages[p];
            pages.Add(new ToonAtlasPage { File = ToonAtlasNaming.PageFileName(job.Context, scale, p), Width = size.Width, Height = size.Height });
        }

        return pages;
    }

    private static ToonAtlasRect RectFor(float scale, ToonPackPlacement placement, (int Width, int Height) size) => new()
    {
        Scale = scale,
        Page = placement.Page,
        X = placement.X + ExtrusionPixels,
        Y = placement.Y + ExtrusionPixels,
        Width = size.Width,
        Height = size.Height,
    };

    private static ((int Width, int Height)[] Sizes, ToonPackResult Layout) LayOutVariant(ToonAtlasDocument job, float scale, int maxPageSize)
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

        return (sizes, layout);
    }

    /// <summary>
    /// Apaga de <paramref name="outRoot"/> as páginas antigas deste contexto que o atlas novo não grava (inclusive as das variantes
    /// que passaram a ser derivadas), para que não sobrem no instalador. Só nomes no padrão <c>&lt;contexto&gt;@&lt;escala&gt;x_&lt;n&gt;</c>.
    /// </summary>
    private static List<string> RemoveStalePages(string outRoot, ToonAtlasDocument atlas, IReadOnlyList<string> written)
    {
        var keep = new HashSet<string>(written, StringComparer.OrdinalIgnoreCase);
        var removed = new List<string>();
        foreach (var scale in ToonRenderProfiles.SupportedPackScales)
        {
            for (var p = 0; p < ToonAtlasLimits.MaxPagesPerVariant; p++)
            {
                foreach (var name in new[] { ToonAtlasNaming.PageFileName(atlas.Context, scale, p), ToonAtlasNaming.Bc7PageFileName(atlas.Context, scale, p) })
                {
                    if (keep.Contains(name))
                        continue;

                    var path = PackFiles.ResolveChild(outRoot, name);
                    if (!File.Exists(path) && new FileInfo(path).LinkTarget is null)
                        continue;

                    File.Delete(path); // apaga o próprio nome (inclusive um link quebrado), nunca o alvo do link
                    removed.Add(name);
                }
            }
        }

        return removed;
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
