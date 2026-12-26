using System.Globalization;
using System.Text;

namespace AlphaKids.Domain.Toon;

/// <summary>Em que ponto do pipeline o documento é validado.</summary>
public enum ToonAtlasStage
{
    /// <summary><i>Job</i> de entrada do empacotador: sem variantes e sem retângulos.</summary>
    Job = 0,

    /// <summary>Atlas empacotado: variantes, páginas e um retângulo por desenho e por variante.</summary>
    Packed = 1,
}

/// <summary>
/// Regras do arquivo de regiões do atlas (docs/toon2d/06_PIPELINE_DE_ASSETS.md §6), executadas pelo empacotador, pelo
/// carregador do jogo e por testes de repositório (gate G6). Devolve violações em pt-BR (lista vazia = válido), no máximo
/// <see cref="ToonAtlasLimits.MaxReportedViolations"/> mensagens; um defeito gera uma mensagem — verificações dependentes
/// de um valor já reprovado (ex.: pivô de um desenho com largura inválida) são puladas para não repetir o mesmo erro.
/// </summary>
public static class ToonAtlasDocumentValidator
{
    /// <summary>Cadências de clipe aceitas: 0 (conjunto indexado), 6, 8, 12 e 24 desenhos por segundo.</summary>
    public static readonly IReadOnlyList<int> AllowedClipFps = [0, 6, 8, 12, 24];

    /// <summary>Valida <paramref name="doc"/> para a <paramref name="stage"/> dada.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="doc"/> é nulo.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="stage"/> não é um valor definido.</exception>
    public static IReadOnlyList<string> Validate(ToonAtlasDocument doc, ToonAtlasStage stage)
    {
        ArgumentNullException.ThrowIfNull(doc);
        if (stage is not (ToonAtlasStage.Job or ToonAtlasStage.Packed))
            throw new ArgumentOutOfRangeException(nameof(stage), stage, "Etapa de validação desconhecida.");

        var sink = new ViolationSink();

        if (doc.SchemaVersion != ToonAtlasDocument.CurrentSchemaVersion)
            sink.Add(Inv($"schema_version {doc.SchemaVersion} não suportada (esperado {ToonAtlasDocument.CurrentSchemaVersion})."));

        if (!ToonAtlasNaming.IsValidId(doc.Context))
            sink.Add(Inv($"context {Q(doc.Context)} fora do padrão snake_case ASCII (a-z, 0-9 e '_', até {ToonAtlasLimits.MaxIdLength} caracteres)."));

        var drawings = doc.Drawings ?? [];
        var declaredIds = new HashSet<string>(StringComparer.Ordinal);
        ValidateDrawings(drawings, stage, declaredIds, sink);
        ValidateClips(doc.Clips ?? [], declaredIds, sink);

        if (stage == ToonAtlasStage.Job)
        {
            if (doc.Variants is { Count: > 0 })
                sink.Add("job: 'variants' deve estar vazio (as variantes só existem no atlas empacotado).");
        }
        else
        {
            ValidatePacked(doc, drawings, sink);
        }

        return sink.ToList();
    }

    // ───────────────────────────── Desenhos e sockets ─────────────────────────────

    private static void ValidateDrawings(
        IReadOnlyList<ToonAtlasDrawing> drawings,
        ToonAtlasStage stage,
        HashSet<string> declaredIds,
        ViolationSink sink)
    {
        if (drawings.Count > ToonAtlasLimits.MaxDrawings)
            sink.Add(Inv($"desenhos: {drawings.Count} excede o limite de {ToonAtlasLimits.MaxDrawings} por atlas."));

        var uniqueIds = new HashSet<string>(StringComparer.Ordinal);
        var duplicatesReported = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < drawings.Count && !sink.IsFull; i++)
        {
            var d = drawings[i];
            if (d is null)
            {
                sink.Add(Inv($"desenhos[{i}]: entrada nula."));
                continue;
            }

            var label = $"desenho {Q(d.Id)}";
            if (d.Id is { } id)
            {
                declaredIds.Add(id);
                if (!ToonAtlasNaming.IsValidId(id))
                    sink.Add(Inv($"{label}: ID fora do padrão snake_case ASCII (a-z, 0-9 e '_', até {ToonAtlasLimits.MaxIdLength} caracteres)."));
                else if (!uniqueIds.Add(id) && duplicatesReported.Add(id))
                    sink.Add($"{label}: ID duplicado.");
            }
            else
            {
                sink.Add($"{label}: ID ausente.");
            }

            var widthOk = d.Width is >= 1 and <= ToonAtlasLimits.MaxLogicalDrawingSize;
            var heightOk = d.Height is >= 1 and <= ToonAtlasLimits.MaxLogicalDrawingSize;
            if (!widthOk)
                sink.Add(Inv($"{label}: largura {d.Width} fora do intervalo 1..{ToonAtlasLimits.MaxLogicalDrawingSize}."));
            if (!heightOk)
                sink.Add(Inv($"{label}: altura {d.Height} fora do intervalo 1..{ToonAtlasLimits.MaxLogicalDrawingSize}."));

            var sizeOk = widthOk && heightOk;
            if (sizeOk && !(d.PivotX >= 0f && d.PivotX <= d.Width && d.PivotY >= 0f && d.PivotY <= d.Height))
                sink.Add(Inv($"{label}: pivô ({d.PivotX}; {d.PivotY}) fora do desenho (0..{d.Width} x 0..{d.Height})."));

            ValidateSockets(d, label, sizeOk, sink);

            if (stage == ToonAtlasStage.Job && d.Rects is { Count: > 0 })
                sink.Add($"{label}: job não pode conter 'rects' (preenchidos só pelo empacotador).");
        }
    }

    private static void ValidateSockets(ToonAtlasDrawing d, string label, bool sizeOk, ViolationSink sink)
    {
        var sockets = d.Sockets ?? [];
        if (sockets.Count == 0)
            return;

        if (sockets.Count > ToonAtlasLimits.MaxSocketsPerDrawing)
            sink.Add(Inv($"{label}: {sockets.Count} sockets excedem o limite de {ToonAtlasLimits.MaxSocketsPerDrawing}."));

        var names = new HashSet<string>(StringComparer.Ordinal);
        var duplicatesReported = new HashSet<string>(StringComparer.Ordinal);
        for (var j = 0; j < sockets.Count && !sink.IsFull; j++)
        {
            var s = sockets[j];
            if (s is null)
            {
                sink.Add(Inv($"{label}: socket #{j} nulo."));
                continue;
            }

            var socketLabel = $"{label}: socket {Q(s.Name)}";
            if (!ToonAtlasNaming.IsValidSocketName(s.Name))
                sink.Add($"{socketLabel} fora do padrão snake_case (começa por letra; a-z, 0-9 e '_').");
            else if (!names.Add(s.Name) && duplicatesReported.Add(s.Name))
                sink.Add($"{socketLabel} duplicado.");

            if (!float.IsFinite(s.X) || !float.IsFinite(s.Y))
            {
                sink.Add(Inv($"{socketLabel} com posição não finita ({s.X}; {s.Y})."));
            }
            else if (sizeOk && !(s.X >= -d.Width && s.X <= 2f * d.Width && s.Y >= -d.Height && s.Y <= 2f * d.Height))
            {
                sink.Add(Inv($"{socketLabel} em ({s.X}; {s.Y}) fora de -{d.Width}..{2 * d.Width} x -{d.Height}..{2 * d.Height}."));
            }

            if (!(s.Rotation >= -ToonAtlasLimits.MaxSocketRotationDegrees && s.Rotation <= ToonAtlasLimits.MaxSocketRotationDegrees))
                sink.Add(Inv($"{socketLabel} com rotação {s.Rotation} fora de -360..360 (ou não finita)."));
        }
    }

    // ───────────────────────────── Clipes ─────────────────────────────

    private static void ValidateClips(IReadOnlyList<ToonAtlasClip> clips, HashSet<string> declaredDrawingIds, ViolationSink sink)
    {
        if (clips.Count > ToonAtlasLimits.MaxClips)
            sink.Add(Inv($"clipes: {clips.Count} excede o limite de {ToonAtlasLimits.MaxClips} por atlas."));

        var uniqueIds = new HashSet<string>(StringComparer.Ordinal);
        var duplicatesReported = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < clips.Count && !sink.IsFull; i++)
        {
            var c = clips[i];
            if (c is null)
            {
                sink.Add(Inv($"clipes[{i}]: entrada nula."));
                continue;
            }

            var label = $"clipe {Q(c.Id)}";
            if (!ToonAtlasNaming.IsValidId(c.Id))
                sink.Add(Inv($"{label}: ID fora do padrão snake_case ASCII (a-z, 0-9 e '_', até {ToonAtlasLimits.MaxIdLength} caracteres)."));
            else if (!uniqueIds.Add(c.Id) && duplicatesReported.Add(c.Id))
                sink.Add($"{label}: ID duplicado.");

            if (!AllowedClipFps.Contains(c.Fps))
                sink.Add(Inv($"{label}: fps {c.Fps} fora de {{0, 6, 8, 12, 24}} (0 = conjunto indexado)."));

            // fps 0 = conjunto indexado: o modo de repetição não é usado, mas continua precisando ser um valor definido
            // (um valor indefinido passaria na validação e quebraria ToJson).
            if (!Enum.IsDefined(c.Loop))
                sink.Add(Inv($"{label}: loop {(int)c.Loop} inválido (use once, loop ou ping_pong)."));

            if (!Enum.IsDefined(c.Cadence))
                sink.Add(Inv($"{label}: cadence {(int)c.Cadence} inválida (use character ou effect)."));

            var frames = c.Frames ?? [];
            if (frames.Count is < 1 or > ToonAtlasLimits.MaxFramesPerClip)
                sink.Add(Inv($"{label}: deve ter de 1 a {ToonAtlasLimits.MaxFramesPerClip} desenhos (tem {frames.Count})."));

            var missingReported = new HashSet<string>(StringComparer.Ordinal);
            var checkedFrames = Math.Min(frames.Count, ToonAtlasLimits.MaxFramesPerClip);
            for (var k = 0; k < checkedFrames; k++)
            {
                var frame = frames[k];
                if ((frame is null || !declaredDrawingIds.Contains(frame)) && missingReported.Add(frame ?? string.Empty))
                    sink.Add(Inv($"{label}: desenho {Q(frame)} (posição {k}) não existe no atlas."));
            }
        }
    }

    // ───────────────────────────── Atlas empacotado ─────────────────────────────

    private static void ValidatePacked(ToonAtlasDocument doc, IReadOnlyList<ToonAtlasDrawing> drawings, ViolationSink sink)
    {
        var variants = doc.Variants ?? [];
        if (variants.Count == 0)
        {
            sink.Add("atlas empacotado: 'variants' vazio (a variante 1x é obrigatória).");
            return;
        }

        // Índices das variantes de escala válida (primeira ocorrência de cada escala; até SupportedPackScales).
        var usable = new List<int>(ToonRenderProfiles.SupportedPackScales.Count);
        var hasBaseScale = false;
        var previousScale = 0f;
        var orderReported = false;
        var pageFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var v = 0; v < variants.Count && !sink.IsFull; v++)
        {
            var variant = variants[v];
            if (variant is null)
            {
                sink.Add(Inv($"variants[{v}]: entrada nula."));
                continue;
            }

            var scaleLabel = Inv($"variante {variant.Scale}x");
            if (!ToonRenderProfiles.SupportedPackScales.Contains(variant.Scale))
            {
                sink.Add($"{scaleLabel}: escala fora de {{0,5; 1; 1,5; 2; 3}}.");
            }
            else
            {
                hasBaseScale |= variant.Scale == 1f;
                if (variant.Scale <= previousScale && !orderReported)
                {
                    sink.Add($"{scaleLabel}: as variantes devem vir em ordem estritamente crescente de escala, sem repetição.");
                    orderReported = true;
                }

                previousScale = variant.Scale;
                if (IndexOfScale(variants, usable, variant.Scale) < 0)
                    usable.Add(v);
            }

            ValidatePages(variant, scaleLabel, pageFiles, sink);
        }

        if (!hasBaseScale)
            sink.Add("atlas empacotado: a variante 1x (720p) é obrigatória.");

        ValidateDerivedVariants(variants, usable, sink);
        ValidateRects(variants, usable, drawings, sink);
    }

    private static void ValidatePages(ToonAtlasVariant variant, string scaleLabel, HashSet<string> pageFiles, ViolationSink sink)
    {
        var pages = variant.Pages ?? [];
        if (pages.Count > ToonAtlasLimits.MaxPagesPerVariant)
            sink.Add(Inv($"{scaleLabel}: {pages.Count} páginas excedem o limite de {ToonAtlasLimits.MaxPagesPerVariant}."));

        for (var p = 0; p < pages.Count && !sink.IsFull; p++)
        {
            var page = pages[p];
            if (page is null)
            {
                sink.Add(Inv($"{scaleLabel}, página {p}: entrada nula."));
                continue;
            }

            var pageLabel = Inv($"{scaleLabel}, página {p}");
            if (!ToonAtlasNaming.IsPlainPngFileName(page.File))
                sink.Add($"{pageLabel}: arquivo {Q(page.File)} inválido (use só o nome de um arquivo .png, sem diretório, '..', unidade nem caracteres de controle).");
            else if (!pageFiles.Add(page.File))
                sink.Add($"{pageLabel}: arquivo {Q(page.File)} repetido em outra página.");

            if (page.Bc7File is not null)
            {
                if (!ToonAtlasNaming.IsPlainBc7FileName(page.Bc7File))
                    sink.Add($"{pageLabel}: sidecar BC7 {Q(page.Bc7File)} inválido (use só o nome de um arquivo .bc7.dds, sem diretório, '..', unidade nem caracteres de controle).");
                else if (!pageFiles.Add(page.Bc7File))
                    sink.Add($"{pageLabel}: sidecar BC7 {Q(page.Bc7File)} repetido em outra página.");
            }

            if (page.Width is < 1 or > ToonAtlasLimits.MaxPageSize)
                sink.Add(Inv($"{pageLabel}: largura {page.Width} fora do intervalo 1..{ToonAtlasLimits.MaxPageSize}."));
            if (page.Height is < 1 or > ToonAtlasLimits.MaxPageSize)
                sink.Add(Inv($"{pageLabel}: altura {page.Height} fora do intervalo 1..{ToonAtlasLimits.MaxPageSize}."));
        }
    }

    /// <summary>
    /// Variante derivada (<c>derived_from</c>): a mestra precisa existir, ser gravada em disco (não derivada) e ter escala
    /// estritamente maior (só se reduz, nunca se amplia); páginas derivadas não têm sidecar BC7.
    /// </summary>
    private static void ValidateDerivedVariants(IReadOnlyList<ToonAtlasVariant> variants, List<int> usable, ViolationSink sink)
    {
        foreach (var v in usable)
        {
            var variant = variants[v];
            if (variant.DerivedFrom is not { } masterScale)
                continue;

            var label = Inv($"variante {variant.Scale}x");
            var master = IndexOfScale(variants, usable, masterScale);
            if (master < 0)
                sink.Add(Inv($"{label}: derived_from {masterScale} não corresponde a nenhuma variante do atlas."));
            else if (variants[master].IsDerived)
                sink.Add(Inv($"{label}: derived_from {masterScale} aponta para uma variante que também é derivada."));
            else if (!(masterScale > variant.Scale))
                sink.Add(Inv($"{label}: derived_from {masterScale} deve ser uma escala maior que a da própria variante."));

            var pages = variant.Pages ?? [];
            for (var p = 0; p < pages.Count; p++)
            {
                if (pages[p]?.Bc7File is not null)
                    sink.Add(Inv($"{label}, página {p}: variante derivada não pode ter sidecar BC7."));
            }
        }
    }

    private static void ValidateRects(
        IReadOnlyList<ToonAtlasVariant> variants,
        List<int> usable,
        IReadOnlyList<ToonAtlasDrawing> drawings,
        ViolationSink sink)
    {
        var placed = new List<PlacedRect>();
        for (var i = 0; i < drawings.Count && !sink.IsFull; i++)
        {
            var d = drawings[i];
            if (d is null
                || d.Width is < 1 or > ToonAtlasLimits.MaxLogicalDrawingSize
                || d.Height is < 1 or > ToonAtlasLimits.MaxLogicalDrawingSize)
            {
                continue; // já reprovado em ValidateDrawings; sem tamanho lógico não há tamanho esperado
            }

            var label = $"desenho {Q(d.Id)}";
            var rects = d.Rects ?? [];

            // exatamente um retângulo por variante
            foreach (var v in usable)
            {
                var scale = variants[v].Scale;
                var count = 0;
                foreach (var r in rects)
                    count += r is not null && r.Scale == scale ? 1 : 0;

                if (count != 1)
                    sink.Add(Inv($"{label}: esperado exatamente 1 rect na variante {scale}x, encontrado {count}."));
            }

            for (var k = 0; k < rects.Count && !sink.IsFull; k++)
            {
                var r = rects[k];
                if (r is null)
                {
                    sink.Add(Inv($"{label}: rect #{k} nulo."));
                    continue;
                }

                var variantIndex = IndexOfScale(variants, usable, r.Scale);
                if (variantIndex < 0)
                {
                    sink.Add(Inv($"{label}: rect de escala {r.Scale}x sem variante correspondente."));
                    continue;
                }

                var rectLabel = Inv($"{label}: rect {r.Scale}x");
                var pages = variants[variantIndex].Pages ?? [];
                var pageValid = r.Page >= 0 && r.Page < pages.Count && pages[r.Page] is not null;
                if (!pageValid)
                {
                    sink.Add(Inv($"{rectLabel} aponta para a página {r.Page}, que não existe (a variante tem {pages.Count})."));
                }
                else
                {
                    var page = pages[r.Page];
                    var pageSizeOk = page.Width is >= 1 and <= ToonAtlasLimits.MaxPageSize
                        && page.Height is >= 1 and <= ToonAtlasLimits.MaxPageSize;
                    if (pageSizeOk
                        && (r.X < 0 || r.Y < 0 || (long)r.X + r.Width > page.Width || (long)r.Y + r.Height > page.Height))
                    {
                        sink.Add(Inv($"{rectLabel} ({r.X}, {r.Y}, {r.Width}x{r.Height}) fora da página {r.Page} ({page.Width}x{page.Height})."));
                    }
                }

                var expectedWidth = ToonAtlasScalePolicy.ScaledSize(d.Width, r.Scale);
                var expectedHeight = ToonAtlasScalePolicy.ScaledSize(d.Height, r.Scale);
                if (r.Width != expectedWidth || r.Height != expectedHeight)
                {
                    sink.Add(Inv($"{rectLabel} com tamanho {r.Width}x{r.Height}; esperado {expectedWidth}x{expectedHeight} (tamanho lógico {d.Width}x{d.Height})."));
                }

                if (pageValid && r.Width >= 1 && r.Height >= 1)
                    placed.Add(new PlacedRect(((long)variantIndex << 32) | (uint)r.Page, r.X, r.Y, r.Width, r.Height, i));
            }
        }

        ReportOverlaps(placed, variants, drawings, sink);
    }

    private static int IndexOfScale(IReadOnlyList<ToonAtlasVariant> variants, List<int> usable, float scale)
    {
        foreach (var v in usable)
        {
            if (variants[v].Scale == scale)
                return v;
        }

        return -1;
    }

    /// <summary>Varredura por X (ordenada) em cada página de cada variante; cada par sobreposto é relatado uma vez.</summary>
    private static void ReportOverlaps(
        List<PlacedRect> placed,
        IReadOnlyList<ToonAtlasVariant> variants,
        IReadOnlyList<ToonAtlasDrawing> drawings,
        ViolationSink sink)
    {
        if (placed.Count < 2)
            return;

        placed.Sort(static (a, b) =>
        {
            var c = a.Group.CompareTo(b.Group);
            if (c != 0)
                return c;
            c = a.X.CompareTo(b.X);
            if (c != 0)
                return c;
            c = a.Y.CompareTo(b.Y);
            return c != 0 ? c : a.Drawing.CompareTo(b.Drawing);
        });

        var active = new List<int>();
        var group = long.MinValue;
        for (var i = 0; i < placed.Count && !sink.IsFull; i++)
        {
            var current = placed[i];
            if (current.Group != group)
            {
                group = current.Group;
                active.Clear();
            }

            for (var a = active.Count - 1; a >= 0; a--)
            {
                var other = placed[active[a]];
                if ((long)other.X + other.Width <= current.X)
                    active.RemoveAt(a); // termina antes de X: nunca mais encosta nos próximos (ordenados por X)
            }

            foreach (var index in active)
            {
                var other = placed[index];

                // Retângulos repetidos do mesmo desenho já são reprovados por "exatamente 1 rect por variante".
                if (other.Drawing != current.Drawing
                    && other.Y < (long)current.Y + current.Height && current.Y < (long)other.Y + other.Height)
                {
                    var scale = variants[(int)(current.Group >> 32)].Scale;
                    var page = (int)(current.Group & 0xFFFFFFFFL);
                    sink.Add(Inv($"desenhos {Q(drawings[other.Drawing].Id)} e {Q(drawings[current.Drawing].Id)} se sobrepõem na variante {scale}x, página {page}."));
                    if (sink.IsFull)
                        return;
                }
            }

            active.Add(i);
        }
    }

    // ───────────────────────────── Utilitários ─────────────────────────────

    private static string Inv(FormattableString text) => FormattableString.Invariant(text);

    /// <summary>
    /// Entre aspas simples, sem caracteres de controle/formatação (injeção em log — CWE-117) e limitado a 48 caracteres,
    /// para que uma mensagem nunca carregue lixo vindo do arquivo.
    /// </summary>
    private static string Q(string? value)
    {
        if (value is null)
            return "<nulo>";

        const int maxChars = 48;
        var builder = new StringBuilder(Math.Min(value.Length, maxChars) + 3);
        builder.Append('\'');
        for (var i = 0; i < value.Length && i < maxChars; i++)
        {
            var c = value[i];
            var category = char.GetUnicodeCategory(c);
            var unsafeChar = char.IsControl(c) || char.IsSurrogate(c)
                || category is UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator;
            builder.Append(unsafeChar ? '?' : c);
        }

        if (value.Length > maxChars)
            builder.Append("...");
        return builder.Append('\'').ToString();
    }

    private readonly record struct PlacedRect(long Group, int X, int Y, int Width, int Height, int Drawing);

    private sealed class ViolationSink
    {
        private readonly List<string> _items = [];
        private bool _overflowed;

        public bool IsFull => _overflowed;

        public void Add(string message)
        {
            if (_items.Count < ToonAtlasLimits.MaxReportedViolations)
                _items.Add(message);
            else
                _overflowed = true;
        }

        public IReadOnlyList<string> ToList()
        {
            if (_overflowed)
                _items.Add(Inv($"... há mais violações; apenas as primeiras {ToonAtlasLimits.MaxReportedViolations} foram listadas."));
            return _items;
        }
    }
}
