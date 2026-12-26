using System.Collections.Concurrent;
using System.Diagnostics;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Toon;

namespace AlphaKids.Game.Toon;

/// <summary>
/// Coordenador de residência e pré-carregamento em RAM ciente dos 4 perfis de hardware
/// (T-GDD §3.2 / Micro-Fase A.3):
/// <list type="bullet">
///   <item><b>LOW (<see cref="MemoryPreloadStrategy.SingleContextStrict"/>):</b> residência única estrita —
///         descarrega o contexto anterior antes de alocar o próximo (+ dica não-bloqueante de GC), mantendo
///         VRAM residente estritamente ≤ 96 MB e 0 B de staging em RAM.</item>
///   <item><b>MÉDIO (<see cref="MemoryPreloadStrategy.CorePlusActiveContext"/>):</b> mantém <c>global_ui</c> +
///         <c>cast</c> e 1 contexto de cena ativo (≤ 192 MB VRAM).</item>
///   <item><b>ALTO (<see cref="MemoryPreloadStrategy.CoreMapAndActiveIsland"/>):</b> mantém <c>global_ui</c> +
///         <c>cast</c> + <c>world_map</c> + ilha ativa em VRAM (≤ 384 MB).</item>
///   <item><b>MUITO ALTO (<see cref="MemoryPreloadStrategy.SmartRamPreloadRing"/>):</b> mantém um
///         <i>Zero-Loading Preload Ring</i> em RAM assíncrono (≤ 128 MB de staging, dentro do teto de 1.536 MB)
///         com contextos adjacentes já decodificados/validados para trocas em &lt; 1 quadro (0 leitura de disco).</item>
/// </list>
/// </summary>
public sealed class ToonAtlasPreloadCoordinator : IDisposable
{
    public const string GlobalUiContext = "global_ui";
    public const string CastContext = "cast";
    public const string WorldMapContext = "world_map";

    /// <summary>Teto rígido de RAM para o anel de pré-carregamento no perfil MUITO ALTO (128 MB).</summary>
    public const long MaxStagingRamBytes = 128L * 1024L * 1024L;

    /// <summary>Máximo de contextos de cena simultâneos em VRAM no anel do perfil MUITO ALTO.</summary>
    public const int VeryHighSceneRingCapacity = 2;

    private readonly ToonAtlasLibrary _library;
    private readonly bool _ownsLibrary;
    private readonly bool _suggestGcOnLowEvict;
    private readonly ConcurrentDictionary<string, StagedContext> _staged = new(StringComparer.Ordinal);
    private readonly Queue<string> _veryHighSceneOrder = new();
    private readonly CancellationTokenSource _cts = new();
    private readonly object _stageLock = new();

    private long _stagingRamBytes;
    private bool _disposed;

    public ToonAtlasPreloadCoordinator(
        ToonAtlasLibrary library,
        bool ownsLibrary = false,
        bool suggestGcOnLowEvict = true)
    {
        _library = library ?? throw new ArgumentNullException(nameof(library));
        _ownsLibrary = ownsLibrary;
        _suggestGcOnLowEvict = suggestGcOnLowEvict;
    }

    /// <summary>Biblioteca subjacente de atlas gerenciada por este coordenador.</summary>
    public ToonAtlasLibrary Library => _library;

    /// <summary>Estratégia de pré-carregamento aplicada na última ativação.</summary>
    public MemoryPreloadStrategy ActiveStrategy { get; private set; } = MemoryPreloadStrategy.CorePlusActiveContext;

    /// <summary>Total de contextos atualmente pré-carregados no buffer de staging em RAM.</summary>
    public int StagedContextCount => _staged.Count;

    /// <summary>Memória total em bytes ocupada pelos buffers de staging em RAM (sempre 0 fora de MUITO ALTO).</summary>
    public long StagingRamBytes => Volatile.Read(ref _stagingRamBytes);

    /// <summary>Quantidade de trocas atendidas instantaneamente pelo anel de staging em RAM (ou já residentes).</summary>
    public long PreloadHits { get; private set; }

    /// <summary>Quantidade de trocas que precisaram ler do disco na hora.</summary>
    public long PreloadMisses { get; private set; }

    /// <summary>Quantidade acumulada de contextos descarregados por política de residência do perfil.</summary>
    public long EvictionCount { get; private set; }

    /// <summary>Total de trocas de contexto executadas.</summary>
    public long TotalSwaps { get; private set; }

    /// <summary>Duração em milissegundos da última troca de contexto (<see cref="ActivateContext"/>).</summary>
    public double LastContextSwapMs { get; private set; }

    /// <summary>Pico observado de VRAM residente na biblioteca de atlas durante toda a sessão.</summary>
    public long PeakResidentVramBytes { get; private set; }

    /// <summary>Retorna o nome canônico do contexto de atlas de uma ilha (1..6).</summary>
    public static string IslandContextName(int islandId) =>
        islandId is >= 1 and <= 6 ? $"ilha{islandId}" : "ilha1";

    /// <summary>
    /// Determina qual é a próxima ilha adjacente recomendada para pré-carregamento assíncrono em RAM
    /// no perfil <see cref="GraphicsQualityLevel.VeryHigh"/> (sem nunca retornar a ilha atual).
    /// </summary>
    public static string RecommendAdjacentIslandContext(int activeIslandId, IReadOnlyCollection<int>? unlockedWorlds = null)
    {
        var clamped = Math.Clamp(activeIslandId, 1, 6);
        var next = clamped < 6 ? clamped + 1 : 5;

        if (unlockedWorlds is { Count: > 0 } && !unlockedWorlds.Contains(next))
        {
            foreach (var world in unlockedWorlds)
            {
                if (world != clamped && world is >= 1 and <= 6)
                {
                    next = world;
                    break;
                }
            }
        }

        return IslandContextName(next);
    }

    /// <summary>
    /// Ativa um contexto de cena aplicando rigorosamente a política de residência do <paramref name="profile"/>:
    /// despeja contextos antigos antes de alocar novos e usa o buffer em RAM quando disponível no <c>MUITO ALTO</c>.
    /// </summary>
    public ToonAtlasLoadResult ActivateContext(string context, GraphicsQualityProfile profile, float renderScale = 0f)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (_disposed)
            return new ToonAtlasLoadResult(ToonAtlasLoadStatus.Invalid, context ?? string.Empty, 0f, 0f, 0L, "coordenador descartado.");

        var swStart = Stopwatch.GetTimestamp();
        ActiveStrategy = profile.PreloadStrategy;
        var effectiveRenderScale = renderScale > 0f ? renderScale : profile.WorldRenderScale;
        var toonProfile = profile.ToToonRenderProfile();
        var name = context ?? string.Empty;

        // 1) Aplica despejo ANTES de alocar o novo contexto (garantia rígida de orçamento VRAM).
        EnforceTierResidencyBeforeLoad(name, profile.PreloadStrategy);

        // 2) Se já está residente na escala certa, acerto imediato em 0 ms!
        ToonAtlasLoadResult result;
        if (_library.TryGetAtlas(name, out var existing) && existing.Scale == profile.ToonAtlasScale)
        {
            PreloadHits++;
            result = new ToonAtlasLoadResult(ToonAtlasLoadStatus.Loaded, name, existing.Scale, existing.Scale, existing.ResidentBytes, string.Empty);
        }
        else if (profile.PreloadStrategy == MemoryPreloadStrategy.SmartRamPreloadRing
                 && _staged.TryGetValue(name, out var staged))
        {
            // Zero-Loading Hit: ativa direto dos buffers já lidos/validados em RAM (0 leitura de disco!).
            PreloadHits++;
            result = _library.LoadFromStaged(name, staged.Document, staged.Pages, toonProfile, effectiveRenderScale);
        }
        else
        {
            PreloadMisses++;
            result = _library.Load(name, toonProfile, effectiveRenderScale);
        }

        if (result.IsLoaded && profile.PreloadStrategy == MemoryPreloadStrategy.SmartRamPreloadRing && !IsPinnedCoreOrMap(name))
            TrackVeryHighSceneSlot(name);

        var resident = _library.ResidentBytes;
        if (resident > PeakResidentVramBytes)
            PeakResidentVramBytes = resident;

        TotalSwaps++;
        LastContextSwapMs = (Stopwatch.GetTimestamp() - swStart) * 1000.0 / Stopwatch.Frequency;
        return result;
    }

    /// <summary>
    /// Pré-carrega assincronamente em RAM (sem tocar na GPU nem travar o laço principal) os bytes de um contexto
    /// adjacente quando o perfil ativo é <see cref="GraphicsQualityLevel.VeryHigh"/>.
    /// Fora de <c>MUITO ALTO</c>, é no-op seguro (0 B de staging).
    /// </summary>
    public Task<bool> PreloadAdjacentAsync(
        string context,
        GraphicsQualityProfile profile,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (_disposed
            || profile.PreloadStrategy != MemoryPreloadStrategy.SmartRamPreloadRing
            || !ToonAtlasNaming.IsValidId(context)
            || _staged.ContainsKey(context))
        {
            return Task.FromResult(_staged.ContainsKey(context ?? string.Empty));
        }

        var linked = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token, cancellationToken);
        return Task.Run(() =>
        {
            using (linked)
            {
                return StageContextFromDiskCore(context, linked.Token);
            }
        }, linked.Token);
    }

    /// <summary>Limpa imediatamente todos os buffers de staging em RAM (ex.: ao rebaixar de MUITO ALTO para LOW/MÉDIO).</summary>
    public void ClearStagingBuffers()
    {
        lock (_stageLock)
        {
            _staged.Clear();
            Volatile.Write(ref _stagingRamBytes, 0L);
        }
    }

    /// <summary>Verifica se um contexto específico está atualmente pré-carregado no staging em RAM.</summary>
    public bool IsStagedInRam(string context) =>
        context is not null && _staged.ContainsKey(context);

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _cts.Cancel();
        ClearStagingBuffers();
        _veryHighSceneOrder.Clear();
        if (_ownsLibrary)
            _library.Dispose();
        _cts.Dispose();
    }

    // ───────────────────────────── Políticas de residência e staging ─────────────────────────────

    private void EnforceTierResidencyBeforeLoad(string incomingContext, MemoryPreloadStrategy strategy)
    {
        if (strategy != MemoryPreloadStrategy.SmartRamPreloadRing && !_staged.IsEmpty)
            ClearStagingBuffers();

        var loaded = _library.GetLoadedContextNames();
        var evictedAny = false;

        switch (strategy)
        {
            case MemoryPreloadStrategy.SingleContextStrict:
                // LOW: descarrega TUDO que não seja o próprio contexto que está entrando.
                foreach (var ctx in loaded)
                {
                    if (!string.Equals(ctx, incomingContext, StringComparison.Ordinal))
                    {
                        _library.Unload(ctx);
                        EvictionCount++;
                        evictedAny = true;
                    }
                }

                if (evictedAny && _suggestGcOnLowEvict)
                    ToonAtlasLibrary.SuggestGcAfterUnload();
                break;

            case MemoryPreloadStrategy.CorePlusActiveContext:
                // MÉDIO: mantém global_ui + cast + no máximo 1 contexto de cena ativo.
                foreach (var ctx in loaded)
                {
                    if (!string.Equals(ctx, incomingContext, StringComparison.Ordinal)
                        && !IsPinnedCore(ctx))
                    {
                        _library.Unload(ctx);
                        EvictionCount++;
                    }
                }

                break;

            case MemoryPreloadStrategy.CoreMapAndActiveIsland:
                // ALTO: mantém global_ui + cast + world_map + 1 ilha/cena ativa.
                foreach (var ctx in loaded)
                {
                    if (!string.Equals(ctx, incomingContext, StringComparison.Ordinal)
                        && !IsPinnedCoreOrMap(ctx))
                    {
                        _library.Unload(ctx);
                        EvictionCount++;
                    }
                }

                break;

            case MemoryPreloadStrategy.SmartRamPreloadRing:
                // MUITO ALTO: mantém core + mapa + anel de até 2 cenas recentes em VRAM.
                if (!IsPinnedCoreOrMap(incomingContext) && !_library.TryGetAtlas(incomingContext, out _))
                {
                    while (_veryHighSceneOrder.Count >= VeryHighSceneRingCapacity)
                    {
                        var oldest = _veryHighSceneOrder.Dequeue();
                        if (!string.Equals(oldest, incomingContext, StringComparison.Ordinal) && _library.Unload(oldest) > 0)
                            EvictionCount++;
                    }
                }

                break;
        }
    }

    private void TrackVeryHighSceneSlot(string sceneContext)
    {
        if (_veryHighSceneOrder.Contains(sceneContext))
            return;

        while (_veryHighSceneOrder.Count >= VeryHighSceneRingCapacity)
        {
            var oldest = _veryHighSceneOrder.Dequeue();
            if (!string.Equals(oldest, sceneContext, StringComparison.Ordinal) && _library.Unload(oldest) > 0)
                EvictionCount++;
        }

        _veryHighSceneOrder.Enqueue(sceneContext);
    }

    private bool StageContextFromDiskCore(string context, CancellationToken ct)
    {
        try
        {
            ct.ThrowIfCancellationRequested();
            var dir = _library.AtlasDirectory;
            var atlasPath = Path.Combine(dir, ToonAtlasNaming.AtlasFileName(context));
            if (!File.Exists(atlasPath))
                return false;

            var jsonInfo = new FileInfo(atlasPath);
            if (jsonInfo.Attributes.HasFlag(FileAttributes.ReparsePoint)
                || jsonInfo.Length <= 0
                || jsonInfo.Length > ToonAtlasLimits.MaxJsonCharacters)
                return false;

            var json = File.ReadAllText(atlasPath);
            var doc = ToonAtlasDocument.Parse(json);
            if (ToonAtlasDocumentValidator.Validate(doc, ToonAtlasStage.Packed).Count > 0)
                return false;
            if (!string.Equals(doc.Context, context, StringComparison.Ordinal))
                return false;

            var pages = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            long totalBytes = json.Length * 2L;

            foreach (var variant in doc.Variants)
            {
                ct.ThrowIfCancellationRequested();
                if (variant.IsDerived)
                    continue; // páginas derivadas não existem em disco: são montadas da mestra na ativação

                foreach (var page in variant.Pages)
                {
                    if (!ToonAtlasNaming.IsPlainPngFileName(page.File) || pages.ContainsKey(page.File))
                        continue;

                    var pagePath = Path.Combine(dir, page.File);
                    if (!File.Exists(pagePath))
                        return false;

                    var pageInfo = new FileInfo(pagePath);
                    var remaining = Math.Min(RaylibPageSource.MaxPageFileBytes, MaxStagingRamBytes - totalBytes);
                    if (pageInfo.Attributes.HasFlag(FileAttributes.ReparsePoint)
                        || pageInfo.Length <= 0
                        || pageInfo.Length > remaining)
                        return false;

                    using var stream = new FileStream(pagePath, FileMode.Open, FileAccess.Read, FileShare.Read);
                    if (stream.Length > remaining)
                        return false;

                    var raw = new byte[(int)stream.Length];
                    var offset = 0;
                    while (offset < raw.Length)
                    {
                        var read = stream.Read(raw, offset, raw.Length - offset);
                        if (read == 0)
                            break;
                        offset += read;
                    }

                    if (offset >= remaining && stream.ReadByte() != -1)
                        return false;

                    if (offset != raw.Length)
                        raw = raw[..offset];

                    totalBytes += raw.Length;
                    if (totalBytes > MaxStagingRamBytes)
                        return false;

                    pages[page.File] = raw;
                }
            }

            lock (_stageLock)
            {
                if (_disposed || ct.IsCancellationRequested)
                    return false;

                // Se estourar o teto de 128 MB de staging em RAM, limpa entradas antigas antes de inserir.
                if (_stagingRamBytes + totalBytes > MaxStagingRamBytes)
                {
                    _staged.Clear();
                    _stagingRamBytes = 0L;
                }

                if (_staged.TryAdd(context, new StagedContext(doc, pages, totalBytes)))
                    Volatile.Write(ref _stagingRamBytes, _stagingRamBytes + totalBytes);
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or OperationCanceledException)
        {
            return false;
        }
    }

    private static bool IsPinnedCore(string context) =>
        string.Equals(context, GlobalUiContext, StringComparison.Ordinal)
        || string.Equals(context, CastContext, StringComparison.Ordinal);

    private static bool IsPinnedCoreOrMap(string context) =>
        IsPinnedCore(context) || string.Equals(context, WorldMapContext, StringComparison.Ordinal);

    private sealed record StagedContext(
        ToonAtlasDocument Document,
        IReadOnlyDictionary<string, byte[]> Pages,
        long ByteSize);
}
