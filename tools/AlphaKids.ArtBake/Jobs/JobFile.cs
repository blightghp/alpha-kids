using System.Text;
using AlphaKids.Domain.Toon;

namespace AlphaKids.ArtBake;

/// <summary>
/// O arquivo de <i>job</i> versionado (<c>art/jobs/&lt;contexto&gt;.job.json</c>): lê, mescla um asset recém-gerado por ID e grava.
/// A mescla é determinística e idempotente: desenhos e clipes saem ordenados por ID (ordinal), então rodar <c>spin</c> e <c>glint</c>
/// em qualquer ordem — ou rodar de novo — produz exatamente os mesmos bytes. O resultado precisa passar em
/// <see cref="ToonAtlasDocumentValidator"/> na etapa <see cref="ToonAtlasStage.Job"/> <b>antes</b> de qualquer escrita.
/// </summary>
internal static class JobFile
{
    /// <summary>Sufixo do nome de um arquivo de job: <c>&lt;contexto&gt;.job.json</c>.</summary>
    public const string JobSuffix = ".job.json";

    /// <summary>Contexto implícito pelo nome do arquivo (<c>toon_lab.job.json</c> → <c>toon_lab</c>), ou <c>null</c> se o nome não segue o padrão.</summary>
    public static string? ContextFromFileName(string jobPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(jobPath);
        var name = Path.GetFileName(jobPath);
        if (!name.EndsWith(JobSuffix, StringComparison.Ordinal) || name.Length == JobSuffix.Length)
            return null;

        var context = name[..^JobSuffix.Length];
        return ToonAtlasNaming.IsValidId(context) ? context : null;
    }

    /// <summary>Lê e interpreta o job (sem validar regras de negócio), ou <c>null</c> se o arquivo não existe.</summary>
    /// <exception cref="FormatException">JSON inválido.</exception>
    /// <exception cref="InvalidDataException">Arquivo grande demais ou não é UTF-8.</exception>
    public static ToonAtlasDocument? ReadIfExists(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (!File.Exists(path))
            return null;

        var length = new FileInfo(path).Length;
        if (length > ToonAtlasLimits.MaxJsonCharacters)
            throw new InvalidDataException($"O job '{Path.GetFileName(path)}' tem {length} bytes, acima do limite de {ToonAtlasLimits.MaxJsonCharacters}.");

        try
        {
            return ToonAtlasDocument.Parse(File.ReadAllText(path, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true)));
        }
        catch (DecoderFallbackException ex)
        {
            throw new InvalidDataException($"O job '{Path.GetFileName(path)}' não é um texto UTF-8 válido.", ex);
        }
    }

    /// <summary>
    /// Descobre o contexto do job: o pedido explícito, senão o do arquivo existente (que não pode contradizer o nome
    /// <c>&lt;contexto&gt;.job.json</c>), senão o do nome do arquivo.
    /// </summary>
    /// <exception cref="BakeUsageException">Não há como saber o contexto.</exception>
    /// <exception cref="InvalidDataException">O contexto pedido difere do que já está gravado no arquivo.</exception>
    public static string ResolveContext(string jobPath, string? requested, ToonAtlasDocument? existing)
    {
        if (requested is not null)
        {
            if (!ToonAtlasNaming.IsValidId(requested))
                throw new BakeUsageException($"O contexto '{requested}' é inválido: use snake_case ASCII (a-z, 0-9 e '_').");

            if (existing is not null && !string.Equals(existing.Context, requested, StringComparison.Ordinal))
                throw new InvalidDataException($"O job '{Path.GetFileName(jobPath)}' já pertence ao contexto '{existing.Context}', não a '{requested}'.");

            return requested;
        }

        if (existing is not null)
        {
            // Nome no padrão <contexto>.job.json que contradiz o conteúdo: provável arquivo trocado ou copiado — melhor parar.
            var named = ContextFromFileName(jobPath);
            if (named is not null && !string.Equals(named, existing.Context, StringComparison.Ordinal))
                throw new InvalidDataException($"O job '{Path.GetFileName(jobPath)}' já pertence ao contexto '{existing.Context}', não a '{named}' como o nome do arquivo indica.");

            return existing.Context;
        }

        return ContextFromFileName(jobPath)
            ?? throw new BakeUsageException($"Não foi possível deduzir o contexto do nome '{Path.GetFileName(jobPath)}': nomeie o arquivo <contexto>{JobSuffix} ou informe --context.");
    }

    /// <summary>
    /// Mescla <paramref name="drawings"/> e <paramref name="clip"/> em <paramref name="existing"/> (ou num job novo). Os desenhos do
    /// clipe anterior de mesmo ID que ninguém mais usa são removidos — refazer um asset com menos quadros não deixa lixo.
    /// </summary>
    /// <exception cref="InvalidDataException">O resultado não passa na validação do job.</exception>
    public static ToonAtlasDocument Merge(
        ToonAtlasDocument? existing,
        string context,
        IReadOnlyList<ToonAtlasDrawing> drawings,
        ToonAtlasClip clip)
    {
        ArgumentException.ThrowIfNullOrEmpty(context);
        ArgumentNullException.ThrowIfNull(drawings);
        ArgumentNullException.ThrowIfNull(clip);

        var keptClips = new List<ToonAtlasClip>();
        var staleFrames = new HashSet<string>(StringComparer.Ordinal);
        var usedByOthers = new HashSet<string>(StringComparer.Ordinal);
        foreach (var other in existing?.Clips ?? [])
        {
            if (string.Equals(other.Id, clip.Id, StringComparison.Ordinal))
            {
                foreach (var frame in other.Frames)
                    staleFrames.Add(frame);
            }
            else
            {
                keptClips.Add(other);
                foreach (var frame in other.Frames)
                    usedByOthers.Add(frame);
            }
        }

        var replacedIds = new HashSet<string>(drawings.Select(static d => d.Id), StringComparer.Ordinal);
        var keptDrawings = new List<ToonAtlasDrawing>();
        foreach (var drawing in existing?.Drawings ?? [])
        {
            if (replacedIds.Contains(drawing.Id))
                continue;

            if (staleFrames.Contains(drawing.Id) && !usedByOthers.Contains(drawing.Id))
                continue;

            keptDrawings.Add(drawing);
        }

        keptDrawings.AddRange(drawings);
        keptClips.Add(clip);
        keptDrawings.Sort(static (a, b) => string.CompareOrdinal(a.Id, b.Id));
        keptClips.Sort(static (a, b) => string.CompareOrdinal(a.Id, b.Id));

        var merged = new ToonAtlasDocument
        {
            SchemaVersion = ToonAtlasDocument.CurrentSchemaVersion,
            Context = context,
            Variants = existing?.Variants ?? [],
            Drawings = keptDrawings,
            Clips = keptClips,
        };

        var violations = ToonAtlasDocumentValidator.Validate(merged, ToonAtlasStage.Job);
        if (violations.Count > 0)
            throw new InvalidDataException("O job resultante é inválido e não foi gravado: " + string.Join(" ", violations));

        return merged;
    }

    /// <summary>JSON do job: indentado, <c>\n</c>, com uma quebra de linha final (arquivo de texto versionado).</summary>
    public static string Serialize(ToonAtlasDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return document.ToJson() + "\n";
    }

    /// <summary>Lê (se existir) o job e calcula, em memória, o resultado da mescla — sem gravar nada.</summary>
    /// <exception cref="InvalidDataException">O resultado não passa na validação do job.</exception>
    public static ToonAtlasDocument PrepareMerge(string path, string? requestedContext, IReadOnlyList<ToonAtlasDrawing> drawings, ToonAtlasClip clip)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var existing = ReadIfExists(path);
        var context = ResolveContext(path, requestedContext, existing);
        return Merge(existing, context, drawings, clip);
    }

    /// <summary>Grava o job (UTF-8 sem BOM, troca atômica).</summary>
    public static void Write(string path, ToonAtlasDocument document)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ExportFiles.WriteAtomic(Path.GetFullPath(path), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(Serialize(document)));
    }

    /// <summary>Lê (se existir), mescla e grava o job; devolve o documento gravado.</summary>
    public static ToonAtlasDocument MergeIntoFile(string path, string? requestedContext, IReadOnlyList<ToonAtlasDrawing> drawings, ToonAtlasClip clip)
    {
        var merged = PrepareMerge(path, requestedContext, drawings, clip);
        Write(path, merged);
        return merged;
    }
}
