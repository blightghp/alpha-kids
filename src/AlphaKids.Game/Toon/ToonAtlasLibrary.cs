using System.Globalization;
using System.Numerics;
using AlphaKids.Domain.Imaging;
using AlphaKids.Domain.Toon;

namespace AlphaKids.Game.Toon;

/// <summary>Desfecho de <see cref="ToonAtlasLibrary.Load"/>.</summary>
public enum ToonAtlasLoadStatus
{
    /// <summary>Carregado na variante desejada para o tier e a escala de render (ou já estava carregado nela).</summary>
    Loaded = 0,

    /// <summary>Carregado, mas numa variante <b>menor</b> que a desejada porque a maior estouraria o orçamento de textura do tier.</summary>
    FellBackToSmallerVariant = 1,

    /// <summary>O arquivo de regiões do contexto não existe.</summary>
    NotFound = 2,

    /// <summary>
    /// Nem a menor variante cabe no orçamento de textura do tier (considerando o que já está residente). Nada deste contexto fica
    /// residente: se ele já estava carregado, a variante anterior é <b>descarregada</b> (sprites e clipes antigos viram no-op/substituição).
    /// </summary>
    OverBudget = 3,

    /// <summary>Contexto inválido, arquivo corrompido/inconsistente ou página que não carregou; nada ficou residente por esta chamada.</summary>
    Invalid = 4,
}

/// <summary>Resultado de <see cref="ToonAtlasLibrary.Load"/> (nunca é lançado: faltas viram resultado).</summary>
/// <param name="Status">Desfecho.</param>
/// <param name="Context">Contexto pedido.</param>
/// <param name="Scale">Escala da variante carregada (0 quando não carregou).</param>
/// <param name="WantedScale">Escala que a política desejava para o tier/escala de render (0 quando o arquivo não pôde ser lido).</param>
/// <param name="Bytes">Memória de textura da variante carregada (0 quando não carregou).</param>
/// <param name="Reason">Explicação em pt-BR (vazia em sucesso sem ressalvas).</param>
public readonly record struct ToonAtlasLoadResult(
    ToonAtlasLoadStatus Status,
    string Context,
    float Scale,
    float WantedScale,
    long Bytes,
    string Reason)
{
    /// <summary>Verdadeiro quando o contexto ficou carregado (<see cref="ToonAtlasLoadStatus.Loaded"/> ou <see cref="ToonAtlasLoadStatus.FellBackToSmallerVariant"/>).</summary>
    public bool IsLoaded => Status is ToonAtlasLoadStatus.Loaded or ToonAtlasLoadStatus.FellBackToSmallerVariant;
}

/// <summary>
/// Biblioteca de atlas Toon 2D (docs/toon2d/02 §7, 06 §6): carrega a <b>variante de escala</b> de cada contexto conforme o tier e a
/// escala de render (<see cref="ToonAtlasScalePolicy"/>), recusa exceder o orçamento de textura do tier, entrega
/// <see cref="ToonSprite"/> (com <see cref="ToonPlaceholder"/> para arte ausente) e descarrega sem vazar.
/// </summary>
/// <remarks>
/// <para><b>Arquivos:</b> <c>&lt;diretório&gt;/&lt;contexto&gt;.atlas.json</c> + as páginas nomeadas ali. O contexto e os nomes de arquivo
/// do JSON são tratados como não confiáveis (CWE-22): só nomes simples são aceitos.</para>
/// <para><b>Nunca lança</b> por arquivo ausente, corrompido ou página que falha: devolve um <see cref="ToonAtlasLoadResult"/> e
/// registra a ocorrência <b>uma vez</b> (<see cref="Log"/>). Falhas parciais desfazem as páginas já carregadas (sem vazamento).
/// O orçamento conta todos os contextos residentes.</para>
/// <para><b>Headless:</b> sem janela as páginas só são contabilizadas (<see cref="ToonAtlas.HasGpuTextures"/> falso).
/// Uso em thread única (laço principal). <see cref="Dispose"/> é idempotente.</para>
/// </remarks>
public sealed class ToonAtlasLibrary : IDisposable
{
    private const int MaxLoggedMissesPerContext = 256;
    private const int MaxLoggedContexts = 64;

    private readonly string _directory;
    private readonly IToonPageSource _pages;
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly HashSet<string> _loggedMessages = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HashSet<string>> _loggedMisses = new(StringComparer.Ordinal);
    private ToonRenderProfile _profile = ToonRenderProfiles.ForTier(ToonRenderTier.Standard);
    private bool _disposed;

    /// <summary>Cria a biblioteca sobre <paramref name="atlasDirectory"/> (normalmente <see cref="DefaultDirectory"/>), com páginas do Raylib.</summary>
    public ToonAtlasLibrary(string atlasDirectory)
        : this(atlasDirectory, null)
    {
    }

    internal ToonAtlasLibrary(string atlasDirectory, IToonPageSource? pages)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(atlasDirectory);
        _directory = atlasDirectory;
        _pages = pages ?? RaylibPageSource.Instance;
    }

    /// <summary>Pasta dos atlas empacotados no jogo: <c>Assets/Toon/atlas</c> ao lado do executável.</summary>
    public static string DefaultDirectory => Path.Combine(AppContext.BaseDirectory, "Assets", "Toon", "atlas");

    /// <summary>Destino das ocorrências registradas (uma vez por causa). Sem destino, vai para <see cref="System.Diagnostics.Debug.WriteLine(string)"/>.</summary>
    public Action<string>? Log { get; set; }

    /// <summary>Se verdadeiro, a arte de substituição mostra o ID da arte ausente (ferramenta de desenvolvimento). Padrão: falso.</summary>
    public bool ShowPlaceholderLabels { get; set; }

    /// <summary>Quantas consultas de <see cref="Sprite"/> caíram na arte de substituição (ID ou contexto ausente).</summary>
    public long PlaceholderCount { get; private set; }

    /// <summary>Pasta de onde os atlas são lidos.</summary>
    public string AtlasDirectory => _directory;

    /// <summary>Perfil cujo orçamento vale para as próximas cargas (atualizado por <see cref="Load"/> e <see cref="SetProfile"/>).</summary>
    public ToonRenderProfile Profile => _profile;

    /// <summary>Orçamento de textura do perfil atual, em bytes.</summary>
    public long BudgetBytes => ToonAtlasScalePolicy.BudgetBytes(_profile);

    /// <summary>Memória de textura residente somando todos os contextos carregados (atlas descartados por fora contam 0).</summary>
    public long ResidentBytes
    {
        get
        {
            var total = 0L;
            foreach (var entry in _entries.Values)
                total += entry.Atlas.ResidentBytes;
            return total;
        }
    }

    /// <summary>Total de páginas residentes.</summary>
    public int LoadedPageCount
    {
        get
        {
            var total = 0;
            foreach (var entry in _entries.Values)
            {
                if (!entry.Atlas.IsDisposed)
                    total += entry.Atlas.PageCount;
            }

            return total;
        }
    }

    /// <summary>Quantidade de contextos carregados.</summary>
    public int LoadedContextCount
    {
        get
        {
            var total = 0;
            foreach (var entry in _entries.Values)
            {
                if (!entry.Atlas.IsDisposed)
                    total++;
            }

            return total;
        }
    }

    /// <summary>
    /// Pede a coleta de lixo de forma <b>não bloqueante</b> (otimizada, geração 2) depois de descarregar atlas — o mesmo gesto da
    /// <c>LoadingTransitionScene</c> (ADR-0015). Chame numa transição de cena, nunca em quadro de jogo.
    /// </summary>
    public static void SuggestGcAfterUnload() => GC.Collect(2, GCCollectionMode.Optimized, blocking: false, compacting: false);

    /// <summary>Define o perfil cujo orçamento vale daqui em diante (não recarrega nada).</summary>
    /// <exception cref="ArgumentNullException"><paramref name="profile"/> é nulo.</exception>
    public void SetProfile(ToonRenderProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _profile = profile;
    }

    /// <summary>
    /// Carrega (ou recarrega, se a variante ideal mudou) o contexto: lê e valida as regiões, escolhe a variante por
    /// <see cref="ToonAtlasScalePolicy.TryChoose"/> contra o orçamento do tier descontando os <b>outros</b> contextos residentes,
    /// carrega as páginas e desfaz tudo se alguma falhar. Pedir de novo a mesma variante não recarrega nada.
    /// </summary>
    /// <param name="context">Contexto (<c>global_ui</c>, <c>toon_lab</c>…).</param>
    /// <param name="profile">Perfil do tier (escala máxima de atlas e orçamento).</param>
    /// <param name="renderScale">Escala do alvo de render sobre a tela virtual 1280×720.</param>
    /// <exception cref="ArgumentNullException"><paramref name="profile"/> é nulo (erro de programação; arquivos nunca lançam).</exception>
    public ToonAtlasLoadResult Load(string context, ToonRenderProfile profile, float renderScale)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _profile = profile;
        var name = context ?? string.Empty;

        try
        {
            return LoadCore(name, profile, renderScale);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            // Defesa final: nenhuma falha de E/S ou de dados pode escapar de Load.
            return Fail(ToonAtlasLoadStatus.Invalid, name, 0f, "erro ao ler o atlas: " + ex.Message);
        }
    }

    /// <summary>Snapshot dos nomes de contextos atualmente residentes e não descartados.</summary>
    internal List<string> GetLoadedContextNames()
    {
        var names = new List<string>(_entries.Count);
        foreach (var kv in _entries)
        {
            if (!kv.Value.Atlas.IsDisposed)
                names.Add(kv.Key);
        }

        return names;
    }

    /// <summary>
    /// Carrega um contexto a partir de um documento e páginas já lidos em RAM pelo
    /// <see cref="ToonAtlasPreloadCoordinator"/> (zero leitura de disco no perfil MUITO ALTO — Micro-Fase A.3).
    /// </summary>
    internal ToonAtlasLoadResult LoadFromStaged(
        string context,
        ToonAtlasDocument preValidatedDoc,
        IReadOnlyDictionary<string, byte[]> stagedPages,
        ToonRenderProfile profile,
        float renderScale)
    {
        ArgumentNullException.ThrowIfNull(preValidatedDoc);
        ArgumentNullException.ThrowIfNull(stagedPages);
        ArgumentNullException.ThrowIfNull(profile);
        _profile = profile;
        var name = context ?? string.Empty;

        try
        {
            return LoadWithDocument(name, preValidatedDoc, stagedPages, profile, renderScale);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            return Fail(ToonAtlasLoadStatus.Invalid, name, 0f, "erro ao ativar atlas pré-carregado: " + ex.Message);
        }
    }

    /// <summary>Procura o atlas carregado do contexto.</summary>
    public bool TryGetAtlas(string context, out ToonAtlas atlas)
    {
        if (!_disposed && context is not null && _entries.TryGetValue(context, out var entry) && !entry.Atlas.IsDisposed)
        {
            atlas = entry.Atlas;
            return true;
        }

        atlas = null!;
        return false;
    }

    /// <summary>
    /// Sprite do desenho <paramref name="drawingId"/> do contexto: o real quando existe; senão a <b>arte de substituição</b>
    /// (<paramref name="fallbackSize"/> lógico, ou 64×64) — nunca lança. A primeira falta de cada par contexto/ID é registrada.
    /// Sem alocação depois da primeira ocorrência.
    /// </summary>
    public ToonSprite Sprite(string context, string drawingId, Vector2 fallbackSize = default)
    {
        if (TryGetAtlas(context, out var atlas) && atlas.TryGetRegion(drawingId, out var region))
            return atlas.Sprite(region);

        PlaceholderCount++;
        NoteMiss(context, drawingId);
        return ToonSprite.Placeholder(fallbackSize, ShowPlaceholderLabels ? drawingId : null);
    }

    /// <summary>Descarrega o contexto e devolve os bytes liberados (0 se não estava carregado). Sprites e clipes antigos viram no-op.</summary>
    public long Unload(string context)
    {
        if (context is null || !_entries.Remove(context, out var entry))
            return 0L;

        var bytes = entry.Atlas.ResidentBytes;
        entry.Atlas.Dispose();
        return bytes;
    }

    /// <summary>Descarrega tudo e devolve os bytes liberados.</summary>
    public long UnloadAll()
    {
        var freed = 0L;
        foreach (var entry in _entries.Values)
        {
            freed += entry.Atlas.ResidentBytes;
            entry.Atlas.Dispose();
        }

        _entries.Clear();
        return freed;
    }

    /// <summary>Descarrega tudo; chamadas seguintes não fazem nada. Depois de descartada a biblioteca recusa novas cargas (<see cref="ToonAtlasLoadStatus.Invalid"/>).</summary>
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        UnloadAll();
    }

    // ───────────────────────────── Carga ─────────────────────────────

    private ToonAtlasLoadResult LoadCore(string context, ToonRenderProfile profile, float renderScale)
    {
        if (_disposed)
            return Fail(ToonAtlasLoadStatus.Invalid, context, 0f, "a biblioteca de atlas já foi descartada.");

        if (!ToonAtlasNaming.IsValidId(context))
            return Fail(ToonAtlasLoadStatus.Invalid, context, 0f, "nome de contexto inválido (use snake_case ASCII).");

        // Contexto cujo atlas foi descartado por fora: esquece-o e carrega do zero.
        _entries.TryGetValue(context, out var current);
        if (current is not null && current.Atlas.IsDisposed)
        {
            _entries.Remove(context);
            current = null;
        }

        var path = Path.Combine(_directory, ToonAtlasNaming.AtlasFileName(context));
        if (!File.Exists(path))
            return Fail(ToonAtlasLoadStatus.NotFound, context, 0f, "arquivo de regiões não encontrado: " + ToonAtlasNaming.AtlasFileName(context));

        var info = new FileInfo(path);
        if (info.Attributes.HasFlag(FileAttributes.ReparsePoint) || info.Length > ToonAtlasLimits.MaxJsonCharacters)
            return Fail(ToonAtlasLoadStatus.Invalid, context, 0f, "arquivo de regiões acima do limite permitido ou link simbólico.");

        ToonAtlasDocument doc;
        try
        {
            if (!TryReadBoundedBytes(path, ToonAtlasLimits.MaxJsonCharacters, out var rawJson))
                return Fail(ToonAtlasLoadStatus.Invalid, context, 0f, "arquivo de regiões acima do limite permitido.");

            doc = ToonAtlasDocument.Parse(System.Text.Encoding.UTF8.GetString(rawJson));
        }
        catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException)
        {
            return Fail(ToonAtlasLoadStatus.Invalid, context, 0f, ex.Message);
        }

        var violations = ToonAtlasDocumentValidator.Validate(doc, ToonAtlasStage.Packed);
        if (violations.Count > 0)
        {
            var more = violations.Count > 1 ? string.Create(CultureInfo.InvariantCulture, $" (+{violations.Count - 1} problemas)") : string.Empty;
            return Fail(ToonAtlasLoadStatus.Invalid, context, 0f, "atlas inválido: " + violations[0] + more);
        }

        if (!string.Equals(doc.Context, context, StringComparison.Ordinal))
            return Fail(ToonAtlasLoadStatus.Invalid, context, 0f, $"o arquivo declara o contexto '{doc.Context}'.");

        return LoadWithDocument(context, doc, stagedPages: null, profile, renderScale);
    }

    private ToonAtlasLoadResult LoadWithDocument(
        string context,
        ToonAtlasDocument doc,
        IReadOnlyDictionary<string, byte[]>? stagedPages,
        ToonRenderProfile profile,
        float renderScale)
    {
        if (_disposed)
            return Fail(ToonAtlasLoadStatus.Invalid, context, 0f, "a biblioteca de atlas já foi descartada.");

        if (!ToonAtlasNaming.IsValidId(context))
            return Fail(ToonAtlasLoadStatus.Invalid, context, 0f, "nome de contexto inválido (use snake_case ASCII).");

        _entries.TryGetValue(context, out var current);
        if (current is not null && current.Atlas.IsDisposed)
        {
            _entries.Remove(context);
            current = null;
        }

        var infos = doc.GetVariantInfos();
        var available = new float[infos.Count];
        for (var i = 0; i < available.Length; i++)
            available[i] = infos[i].Scale;
        var wanted = ToonAtlasScalePolicy.WantedScale(available, renderScale, profile.AtlasScale);

        // O próprio contexto vai ser substituído: seus bytes não contam contra o orçamento.
        var others = ResidentBytes - (current?.Atlas.ResidentBytes ?? 0L);
        if (!ToonAtlasScalePolicy.TryChoose(infos, renderScale, profile, others, out var chosen))
        {
            var smallest = infos.Min(v => v.Bytes);
            var dropped = string.Empty;
            if (current is not null)
            {
                // Contrato: OverBudget significa "nada deste contexto fica residente". A variante antiga, que agora também
                // estouraria o orçamento, é descarregada (os sprites viram arte de substituição) — o orçamento nunca é excedido.
                _entries.Remove(context);
                current.Atlas.Dispose();
                dropped = " A variante anterior foi descarregada.";
            }

            return Fail(
                ToonAtlasLoadStatus.OverBudget,
                context,
                wanted,
                string.Create(CultureInfo.InvariantCulture, $"nem a menor variante ({Mb(smallest):0.0} MB) cabe no orçamento de {Mb(BudgetBytes):0.0} MB com {Mb(others):0.0} MB já residentes.") + dropped);
        }

        var fellBack = chosen.Scale < wanted;
        var status = fellBack ? ToonAtlasLoadStatus.FellBackToSmallerVariant : ToonAtlasLoadStatus.Loaded;
        var reason = fellBack
            ? string.Create(CultureInfo.InvariantCulture, $"variante {ToonAtlasNaming.ScaleText(wanted)}x acima do orçamento; usando {ToonAtlasNaming.ScaleText(chosen.Scale)}x.")
            : string.Empty;

        if (current is not null && current.Atlas.Scale == chosen.Scale)
            return new ToonAtlasLoadResult(status, context, chosen.Scale, wanted, current.Atlas.ResidentBytes, reason);

        if (!ToonAtlasLayout.TryBuild(doc, chosen.Scale, out var layout, out var layoutError) || layout is null)
            return Fail(ToonAtlasLoadStatus.Invalid, context, wanted, "atlas inconsistente: " + layoutError);

        // Substituição: só depois de o novo layout estar pronto descartamos o antigo.
        ToonAtlasLayout? previousLayout = null;
        if (current is not null)
        {
            previousLayout = current.Layout;
            _entries.Remove(context);
            current.Atlas.Dispose();
        }

        if (!TryLoadPages(layout, stagedPages, out var atlas, out var pageError) || atlas is null)
        {
            if (previousLayout is not null && TryLoadPages(previousLayout, null, out var restored, out _) && restored is not null)
                _entries[context] = new Entry(restored, previousLayout);

            return Fail(ToonAtlasLoadStatus.Invalid, context, wanted, pageError);
        }

        _entries[context] = new Entry(atlas, layout);
        return new ToonAtlasLoadResult(status, context, chosen.Scale, wanted, atlas.ResidentBytes, reason);
    }

    private bool TryLoadPages(
        ToonAtlasLayout layout,
        IReadOnlyDictionary<string, byte[]>? stagedPages,
        out ToonAtlas? atlas,
        out string error)
    {
        atlas = null;
        error = string.Empty;
        var handles = new List<ToonPageHandle>(layout.Pages.Count);
        var memorySource = _pages as IMemoryToonPageSource;
        var masters = layout.Derived is null ? null : new Dictionary<int, PngImage>();

        for (var p = 0; p < layout.Pages.Count; p++)
        {
            var page = layout.Pages[p];
            if (!ToonAtlasNaming.IsPlainPngFileName(page.File))
            {
                error = "nome de página inválido no atlas.";
                Rollback(handles);
                return false;
            }

            ToonPageHandle handle;
            string pageError;
            bool ok;
            try
            {
                if (layout.Derived is { } derived)
                {
                    ok = TryLoadDerivedPage(derived, p, stagedPages, masters!, out handle, out pageError);
                }
                else if (memorySource is not null
                    && stagedPages is not null
                    && stagedPages.TryGetValue(page.File, out var rawBytes))
                {
                    ok = memorySource.TryLoadFromMemory(page.File, rawBytes, page.Width, page.Height, out handle, out pageError);
                }
                else
                {
                    var path = Path.Combine(_directory, page.File);
                    ok = _pages.TryLoad(path, page.Width, page.Height, out handle, out pageError);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException
                or ArgumentException or FormatException or InvalidDataException or AggregateException)
            {
                ok = false;
                handle = default;
                pageError = ex.Message;
            }

            if (!ok)
            {
                error = $"falha ao carregar a página '{page.File}': {pageError}";
                Rollback(handles);
                return false;
            }

            handles.Add(handle);
        }

        atlas = new ToonAtlas(layout, [.. handles], _pages);
        return true;
    }

    /// <summary>
    /// Página derivada: confere o cabeçalho (e o tamanho do arquivo) de cada página mestra usada e, se a fonte precisa dos pixels,
    /// decodifica as mestras (uma vez por carga) e monta a página na CPU. A textura tem o tamanho declarado da variante.
    /// </summary>
    private bool TryLoadDerivedPage(
        ToonDerivedSource derived,
        int pageIndex,
        IReadOnlyDictionary<string, byte[]>? stagedPages,
        Dictionary<int, PngImage> masters,
        out ToonPageHandle handle,
        out string error)
    {
        handle = default;
        var plan = derived.Pages[pageIndex];
        foreach (var region in plan.Regions)
        {
            if (masters.ContainsKey(region.MasterPage))
                continue;

            var master = derived.MasterPages[region.MasterPage];
            if (!ToonAtlasNaming.IsPlainPngFileName(master.File))
            {
                error = "nome de página mestra inválido no atlas.";
                return false;
            }

            int width, height;
            if (stagedPages is not null && stagedPages.TryGetValue(master.File, out var staged))
            {
                if (!RaylibPageSource.TryParsePngHeader(staged, out width, out height))
                {
                    error = $"a página mestra '{master.File}' em RAM não é um PNG válido.";
                    return false;
                }
            }
            else
            {
                var path = Path.Combine(_directory, master.File);
                if (!File.Exists(path) || File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)
                    || new FileInfo(path).Length > RaylibPageSource.MaxPageFileBytes
                    || !RaylibPageSource.TryReadPngSize(path, out width, out height))
                {
                    error = $"página mestra '{master.File}' ausente, grande demais ou inválida.";
                    return false;
                }
            }

            if (width != master.Width || height != master.Height)
            {
                error = $"página mestra '{master.File}' tem {width}x{height}; o atlas declara {master.Width}x{master.Height}.";
                return false;
            }
        }

        if (!_pages.NeedsPixels)
            return _pages.TryLoadPixels([], plan.Width, plan.Height, out handle, out error);

        var image = ToonDerivedPages.Compose(plan, index =>
        {
            if (!masters.TryGetValue(index, out var decoded))
            {
                var file = derived.MasterPages[index].File;
                byte[] bytes;
                if (stagedPages is not null && stagedPages.TryGetValue(file, out var staged))
                {
                    bytes = staged;
                }
                else if (!TryReadBoundedBytes(Path.Combine(_directory, file), RaylibPageSource.MaxPageFileBytes, out bytes))
                {
                    throw new InvalidDataException($"página mestra '{file}' acima do limite ou recusada.");
                }

                masters.Add(index, decoded = PngCodec.Decode(bytes));
            }

            return decoded;
        });
        return _pages.TryLoadPixels(image.Pixels, image.Width, image.Height, out handle, out error);
    }

    private static bool TryReadBoundedBytes(string path, long maxBytes, out byte[] data)
    {
        data = [];
        if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            return false;

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > maxBytes || stream.Length > int.MaxValue)
            return false;

        var buffer = new byte[(int)stream.Length];
        var offset = 0;
        while (offset < buffer.Length)
        {
            var read = stream.Read(buffer, offset, buffer.Length - offset);
            if (read == 0)
                break;
            offset += read;
        }

        // Recusa arquivo que cresceu além do limite durante a leitura (anti-TOCTOU)
        if (offset >= maxBytes && stream.ReadByte() != -1)
            return false;

        data = offset == buffer.Length ? buffer : buffer[..offset];
        return true;
    }

    private void Rollback(List<ToonPageHandle> handles)
    {
        foreach (var handle in handles)
        {
            try
            {
                _pages.Unload(handle);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // A descarga de uma página nunca impede a das demais.
            }
        }

        handles.Clear();
    }

    private ToonAtlasLoadResult Fail(ToonAtlasLoadStatus status, string context, float wanted, string reason)
    {
        Report($"atlas '{context}': {reason}");
        return new ToonAtlasLoadResult(status, context, 0f, wanted, 0L, reason);
    }

    // ───────────────────────────── Registro (uma vez por causa) ─────────────────────────────

    private void NoteMiss(string? context, string? drawingId)
    {
        var contextKey = context ?? string.Empty;
        if (!_loggedMisses.TryGetValue(contextKey, out var ids))
        {
            if (_loggedMisses.Count >= MaxLoggedContexts)
                return;

            ids = new HashSet<string>(StringComparer.Ordinal);
            _loggedMisses.Add(contextKey, ids);
        }

        var idKey = drawingId ?? string.Empty;
        if (ids.Count >= MaxLoggedMissesPerContext || !ids.Add(idKey))
            return;

        Report(TryGetAtlas(contextKey, out _)
            ? $"arte '{idKey}' ausente no atlas '{contextKey}': usando arte de substituição."
            : $"atlas '{contextKey}' não carregado (arte '{idKey}'): usando arte de substituição.");
    }

    private void Report(string message)
    {
        if (_loggedMessages.Count >= MaxLoggedContexts * 4 || !_loggedMessages.Add(message))
            return;

        var sink = Log;
        if (sink is not null)
            sink(message);
        else
            System.Diagnostics.Debug.WriteLine("[ToonAtlas] " + message);
    }

    private static double Mb(long bytes) => bytes / (1024d * 1024d);

    private sealed class Entry(ToonAtlas atlas, ToonAtlasLayout layout)
    {
        public ToonAtlas Atlas { get; } = atlas;

        public ToonAtlasLayout Layout { get; } = layout;
    }
}
