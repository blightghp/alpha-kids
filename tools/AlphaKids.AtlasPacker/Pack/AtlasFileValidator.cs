using AlphaKids.Domain.Toon;

namespace AlphaKids.AtlasPacker;

/// <summary>Resultado de <see cref="AtlasFileValidator.Validate"/>: o atlas lido (se o JSON pôde ser lido) e os problemas, em pt-BR.</summary>
/// <param name="Atlas">Documento lido, ou <c>null</c> quando o arquivo não existe ou o JSON é inválido.</param>
/// <param name="Problems">Problemas encontrados (vazio = válido), no máximo <see cref="ToonAtlasLimits.MaxReportedViolations"/>.</param>
internal sealed record AtlasValidationResult(ToonAtlasDocument? Atlas, IReadOnlyList<string> Problems)
{
    /// <summary>Verdadeiro quando não há nenhum problema.</summary>
    public bool IsValid => Problems.Count == 0;
}

/// <summary>
/// Núcleo do verbo <c>validate</c>: lê <c>&lt;contexto&gt;.atlas.json</c>, aplica <see cref="ToonAtlasDocumentValidator"/> (etapa
/// <see cref="ToonAtlasStage.Packed"/>), confere que cada página gravada existe ao lado do arquivo e que o IHDR do PNG tem o tamanho
/// declarado, e que nenhuma página de variante derivada sobrou em disco. Com <c>deep</c>, as variantes derivadas são montadas como
/// no jogo (<see cref="ToonDerivedPages"/>) e conferidas com as mesmas regras.
/// Com <c>deep</c>, decodifica as páginas e confere, para cada retângulo, que a extrusão de 1 px repete os pixels de borda, que a
/// margem (<c>ceil(2 × escala)</c> px) é totalmente transparente e que a região não é vazia. Nunca lança por defeito do arquivo
/// avaliado: tudo vira problema na lista.
/// </summary>
internal static class AtlasFileValidator
{
    /// <summary>Valida o atlas em <paramref name="atlasPath"/>; as páginas são procuradas na mesma pasta.</summary>
    public static AtlasValidationResult Validate(string atlasPath, bool deep)
    {
        ArgumentException.ThrowIfNullOrEmpty(atlasPath);

        var problems = new ProblemList();
        var fullPath = Path.GetFullPath(atlasPath);
        if (!File.Exists(fullPath))
        {
            problems.Add($"arquivo do atlas não encontrado: '{fullPath}'.");
            return new AtlasValidationResult(null, problems.ToList());
        }

        ToonAtlasDocument atlas;
        try
        {
            atlas = ToonAtlasDocument.Parse(PackFiles.ReadUtf8Text(fullPath, PackFiles.MaxJsonBytes, "Atlas"));
        }
        catch (Exception ex) when (ex is FormatException or InvalidDataException)
        {
            problems.Add(ex.Message);
            return new AtlasValidationResult(null, problems.ToList());
        }

        foreach (var violation in ToonAtlasDocumentValidator.Validate(atlas, ToonAtlasStage.Packed))
            problems.Add(violation);

        var schemaIsValid = problems.Count == 0;
        var directory = Path.GetDirectoryName(fullPath) ?? ".";
        foreach (var variant in atlas.Variants)
        {
            var scaleText = ToonRenderProfiles.SupportedPackScales.Contains(variant.Scale) ? ToonAtlasNaming.ScaleText(variant.Scale) : "?";
            var rectsByPage = deep && schemaIsValid ? GroupRectsByPage(atlas, variant) : null;
            if (variant.IsDerived)
            {
                CheckDerivedVariant(atlas, directory, variant, scaleText, rectsByPage, problems);
                continue;
            }

            for (var p = 0; p < variant.Pages.Count && !problems.IsFull; p++)
            {
                var page = variant.Pages[p];
                var label = $"variante {scaleText}x, página {p}";
                if (!ToonAtlasNaming.IsPlainPngFileName(page.File))
                    continue; // já reprovado pelo validador (nome inseguro): nunca tocar no disco

                if (page.Bc7File is not null && ToonAtlasNaming.IsPlainBc7FileName(page.Bc7File))
                    CheckBc7SidecarFile(directory, page, label, problems);

                if (CheckPageFile(directory, page, label, problems) is not { } path || rectsByPage is null)
                    continue;

                if (DecodePage(path, page, label, problems) is { } image)
                    DeepCheckPage(image, label, variant.Scale, rectsByPage[p], problems);
            }
        }

        return new AtlasValidationResult(atlas, problems.ToList());
    }

    /// <summary>Confere existência, tamanho do arquivo e IHDR; devolve o caminho se tudo bate, senão <c>null</c>.</summary>
    private static string? CheckPageFile(string directory, ToonAtlasPage page, string label, ProblemList problems)
    {
        var path = PackFiles.ResolveChild(directory, page.File);
        if (!File.Exists(path))
        {
            problems.Add($"{label}: página '{page.File}' não encontrada.");
            return null;
        }

        if (new FileInfo(path).Length > PackFiles.MaxPngBytes)
        {
            problems.Add($"{label}: página '{page.File}' acima do limite de {PackFiles.MaxPngBytes} bytes.");
            return null;
        }

        try
        {
            var header = PackFiles.ReadPngHeader(path);
            if (header.Width != page.Width || header.Height != page.Height)
            {
                problems.Add($"{label}: página '{page.File}' tem {header.Width}x{header.Height} px; o atlas declara {page.Width}x{page.Height}.");
                return null;
            }
        }
        catch (FormatException ex)
        {
            problems.Add($"{label}: página '{page.File}' é um PNG corrompido: {ex.Message}");
            return null;
        }
        catch (IOException ex)
        {
            problems.Add($"{label}: página '{page.File}' ilegível: {ex.Message}");
            return null;
        }

        return path;
    }

    private static void CheckBc7SidecarFile(string directory, ToonAtlasPage page, string label, ProblemList problems)
    {
        var bc7Name = page.Bc7File!;
        var path = PackFiles.ResolveChild(directory, bc7Name);
        if (!File.Exists(path))
        {
            problems.Add($"{label}: sidecar BC7 '{bc7Name}' não encontrado.");
            return;
        }

        try
        {
            var fi = new FileInfo(path);
            var expectedBytes = Bc7Codec.ExpectedDdsByteLength(page.Width, page.Height);
            if (fi.Length != expectedBytes)
            {
                problems.Add($"{label}: sidecar BC7 '{bc7Name}' tem {fi.Length} bytes; esperado {expectedBytes} bytes.");
                return;
            }

            Span<byte> headerBytes = stackalloc byte[Bc7Codec.DdsHeaderBytes];
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                stream.ReadExactly(headerBytes);

            var header = Bc7Codec.ReadDdsHeader(headerBytes);
            if (header.Width != page.Width || header.Height != page.Height)
                problems.Add($"{label}: sidecar BC7 '{bc7Name}' declara {header.Width}x{header.Height} px; esperado {page.Width}x{page.Height}.");
        }
        catch (FormatException ex)
        {
            problems.Add($"{label}: sidecar BC7 '{bc7Name}' corrompido: {ex.Message}");
        }
        catch (IOException ex)
        {
            problems.Add($"{label}: sidecar BC7 '{bc7Name}' ilegível: {ex.Message}");
        }
    }

    private static List<(string Id, ToonAtlasRect Rect)>[] GroupRectsByPage(ToonAtlasDocument atlas, ToonAtlasVariant variant)
    {
        var byPage = new List<(string Id, ToonAtlasRect Rect)>[variant.Pages.Count];
        for (var p = 0; p < byPage.Length; p++)
            byPage[p] = [];

        foreach (var drawing in atlas.Drawings)
        {
            if (drawing.TryGetRect(variant.Scale, out var rect) && rect.Page >= 0 && rect.Page < byPage.Length)
                byPage[rect.Page].Add((drawing.Id, rect));
        }

        return byPage;
    }

    // ───────────────────────────── Verificação profunda ─────────────────────────────

    /// <summary>Variante derivada: nenhuma página gravada; com <c>rectsByPage</c>, monta cada página a partir da mestra e a confere.</summary>
    private static void CheckDerivedVariant(
        ToonAtlasDocument atlas,
        string directory,
        ToonAtlasVariant variant,
        string scaleText,
        List<(string Id, ToonAtlasRect Rect)>[]? rectsByPage,
        ProblemList problems)
    {
        for (var p = 0; p < variant.Pages.Count && !problems.IsFull; p++)
        {
            var page = variant.Pages[p];
            if (ToonAtlasNaming.IsPlainPngFileName(page.File) && File.Exists(PackFiles.ResolveChild(directory, page.File)))
                problems.Add($"variante {scaleText}x, página {p}: '{page.File}' existe em disco, mas a variante é derivada (página antiga que iria para o instalador).");
            var bc7 = ToonAtlasNaming.Bc7PageFileName(atlas.Context, variant.Scale, p);
            if (File.Exists(PackFiles.ResolveChild(directory, bc7)))
                problems.Add($"variante {scaleText}x, página {p}: '{bc7}' existe em disco, mas a variante é derivada (sidecar antigo).");
        }

        if (rectsByPage is null || problems.IsFull)
            return;

        if (!ToonDerivedPages.TryPlan(atlas, variant, out var plans, out var master, out var error))
        {
            problems.Add($"variante {scaleText}x: {error}");
            return;
        }

        var masters = new Dictionary<int, PngImage>();
        for (var p = 0; p < plans.Length && !problems.IsFull; p++)
        {
            var label = $"variante {scaleText}x, página {p}";
            var missing = false;
            foreach (var region in plans[p].Regions)
            {
                if (masters.ContainsKey(region.MasterPage))
                    continue;

                var masterPage = master.Pages[region.MasterPage];
                if (!ToonAtlasNaming.IsPlainPngFileName(masterPage.File)
                    || CheckPageFile(directory, masterPage, label, problems) is not { } path
                    || DecodePage(path, masterPage, label, problems) is not { } image)
                {
                    missing = true;
                    break;
                }

                masters.Add(region.MasterPage, image);
            }

            if (!missing)
                DeepCheckPage(ToonDerivedPages.Compose(plans[p], index => masters[index]), label, variant.Scale, rectsByPage[p], problems);
        }
    }

    private static PngImage? DecodePage(string path, ToonAtlasPage declared, string label, ProblemList problems)
    {
        PngImage image;
        try
        {
            image = PngCodec.Decode(PackFiles.ReadAllBounded(path, PackFiles.MaxPngBytes, "Página"));
        }
        catch (FormatException ex)
        {
            problems.Add($"{label}: página '{declared.File}' não decodifica: {ex.Message}");
            return null;
        }

        if (image.Width != declared.Width || image.Height != declared.Height)
        {
            problems.Add($"{label}: página '{declared.File}' decodificada com {image.Width}x{image.Height} px; o atlas declara {declared.Width}x{declared.Height}.");
            return null;
        }

        return image;
    }

    private static void DeepCheckPage(
        PngImage image,
        string label,
        float scale,
        List<(string Id, ToonAtlasRect Rect)> rects,
        ProblemList problems)
    {
        var margin = AtlasJobPacker.MarginFor(scale);
        foreach (var (id, rect) in rects)
        {
            if (problems.IsFull)
                return;

            CheckRect(image, id, rect, margin, label, problems);
        }
    }

    private static void CheckRect(PngImage page, string id, ToonAtlasRect rect, int margin, string label, ProblemList problems)
    {
        var who = $"{label}, desenho '{id}'";
        var pixels = page.Pixels;
        var right = rect.X + rect.Width; // coluna logo após a região
        var bottom = rect.Y + rect.Height;

        if (!HasVisiblePixel(page, rect))
            problems.Add($"{who}: região vazia (todos os pixels com alfa 0).");

        // Extrusão: o anel de 1 px ao redor da região repete o pixel de borda mais próximo (os cantos, o pixel do canto).
        if (rect.X < 1 || rect.Y < 1 || right + 1 > page.Width || bottom + 1 > page.Height)
        {
            problems.Add($"{who}: sem espaço na página para a extrusão de 1 px ao redor da região.");
        }
        else if (FindExtrusionMismatch(page, rect) is var (mx, my, sx, sy) && mx >= 0)
        {
            problems.Add($"{who}: a extrusão em ({mx}, {my}) difere do pixel de borda ({sx}, {sy}).");
        }

        // Margem: tudo a até `margin` px da pegada (região + extrusão) precisa ser totalmente transparente.
        var x0 = Math.Max(0, rect.X - 1 - margin);
        var y0 = Math.Max(0, rect.Y - 1 - margin);
        var x1 = Math.Min(page.Width - 1, right + margin);
        var y1 = Math.Min(page.Height - 1, bottom + margin);
        for (var y = y0; y <= y1; y++)
        {
            var insideRows = y >= rect.Y - 1 && y <= bottom;
            for (var x = x0; x <= x1; x++)
            {
                if (insideRows && x >= rect.X - 1 && x <= right)
                {
                    x = right; // pula a pegada (o laço soma 1 e sai da pegada)
                    continue;
                }

                var alpha = pixels[(((y * page.Width) + x) * PngImage.BytesPerPixel) + 3];
                if (alpha != 0)
                {
                    problems.Add($"{who}: a margem de {margin} px não é transparente em ({x}, {y}) (alfa {alpha}).");
                    return;
                }
            }
        }
    }

    /// <summary>Primeiro pixel do anel de extrusão que difere do pixel de borda que ele deve repetir; <c>X &lt; 0</c> se não há diferença.</summary>
    private static (int X, int Y, int SourceX, int SourceY) FindExtrusionMismatch(PngImage page, ToonAtlasRect rect)
    {
        var right = rect.X + rect.Width;
        var bottom = rect.Y + rect.Height;
        var pixels = page.Pixels;
        for (var y = rect.Y - 1; y <= bottom; y++)
        {
            var edgeRow = y == rect.Y - 1 || y == bottom;
            var step = edgeRow ? 1 : right - (rect.X - 1); // linhas do meio: só as duas colunas do anel
            for (var x = rect.X - 1; x <= right; x += step)
            {
                var sx = Math.Clamp(x, rect.X, right - 1);
                var sy = Math.Clamp(y, rect.Y, bottom - 1);
                var a = ((y * page.Width) + x) * PngImage.BytesPerPixel;
                var b = ((sy * page.Width) + sx) * PngImage.BytesPerPixel;
                if (!pixels.AsSpan(a, PngImage.BytesPerPixel).SequenceEqual(pixels.AsSpan(b, PngImage.BytesPerPixel)))
                    return (x, y, sx, sy);
            }
        }

        return (-1, -1, -1, -1);
    }

    private static bool HasVisiblePixel(PngImage page, ToonAtlasRect rect)
    {
        for (var y = rect.Y; y < rect.Y + rect.Height; y++)
        {
            var row = page.Pixels.AsSpan(((y * page.Width) + rect.X) * PngImage.BytesPerPixel, rect.Width * PngImage.BytesPerPixel);
            for (var i = 3; i < row.Length; i += PngImage.BytesPerPixel)
            {
                if (row[i] != 0)
                    return true;
            }
        }

        return false;
    }

    /// <summary>Lista de problemas com teto (<see cref="ToonAtlasLimits.MaxReportedViolations"/>); o excedente vira uma linha-resumo.</summary>
    private sealed class ProblemList
    {
        private readonly List<string> _items = [];
        private int _dropped;

        public bool IsFull => _items.Count >= ToonAtlasLimits.MaxReportedViolations;

        public int Count => _items.Count + _dropped;

        public void Add(string message)
        {
            if (IsFull)
                _dropped++;
            else
                _items.Add(message);
        }

        public IReadOnlyList<string> ToList()
        {
            if (_dropped == 0)
                return _items.ToArray();

            return [.. _items, $"… e mais {_dropped} problema(s) não listado(s)."];
        }
    }
}
