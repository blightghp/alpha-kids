using AlphaKids.Domain.Toon;

namespace AlphaKids.AtlasPacker;

/// <summary>
/// E/S de arquivos dos verbos <c>pack</c> e <c>validate</c>: leituras limitadas (CWE-400), nomes de arquivo sempre "simples" e
/// resolvidos dentro de um diretório-raiz (CWE-22) e gravação por arquivo temporário + troca (nunca segue um atalho/link simbólico
/// já existente no destino). Todas as falhas são <see cref="IOException"/> ou <see cref="InvalidDataException"/> em pt-BR.
/// </summary>
internal static class PackFiles
{
    /// <summary>Maior arquivo de <i>job</i> / <c>.atlas.json</c> lido (o mesmo teto de caracteres do Domain).</summary>
    public const long MaxJsonBytes = ToonAtlasLimits.MaxJsonCharacters;

    /// <summary>Maior PNG lido (exportação ou página): 128 MiB, acima de uma página 4096² quase incompressível.</summary>
    public const long MaxPngBytes = 128L * 1024 * 1024;

    /// <summary>Sufixo dos arquivos temporários de gravação.</summary>
    public const string TempSuffix = ".tmp";

    /// <summary>
    /// Resolve <paramref name="fileName"/> como filho direto de <paramref name="directory"/> (caminho completo). Recusa tudo que
    /// não for um nome de arquivo simples (<see cref="ToonAtlasNaming.IsPlainFileName"/>) ou que, resolvido, saia do diretório.
    /// </summary>
    /// <exception cref="InvalidDataException">Nome inseguro.</exception>
    public static string ResolveChild(string directory, string fileName)
    {
        if (!ToonAtlasNaming.IsPlainFileName(fileName))
            throw new InvalidDataException($"Nome de arquivo inseguro ou inválido: '{Printable(fileName)}' (use apenas o nome do arquivo, sem diretório, '..', unidade nem caracteres de controle).");

        var root = Path.GetFullPath(directory);
        var full = Path.GetFullPath(Path.Combine(root, fileName));
        var parent = Path.GetDirectoryName(full);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (parent is null || !string.Equals(parent.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), comparison))
            throw new InvalidDataException($"O arquivo '{Printable(fileName)}' sairia do diretório permitido.");

        return full;
    }

    /// <summary>Lê o arquivo inteiro, recusando-o se passar de <paramref name="maxBytes"/> (o tamanho é conferido antes de alocar).</summary>
    /// <exception cref="FileNotFoundException">Arquivo inexistente.</exception>
    /// <exception cref="InvalidDataException">Arquivo acima do limite.</exception>
    public static byte[] ReadAllBounded(string path, long maxBytes, string what)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"{what} não encontrado: '{path}'.", path);

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.SequentialScan);
        if (stream.Length > maxBytes)
            throw new InvalidDataException($"{what} '{Path.GetFileName(path)}' tem {stream.Length} bytes, acima do limite de {maxBytes} bytes.");

        var buffer = new byte[(int)stream.Length];
        stream.ReadExactly(buffer);
        return buffer;
    }

    /// <summary>Lê um arquivo JSON UTF-8 (BOM tolerado; bytes inválidos recusados) com limite de tamanho.</summary>
    /// <exception cref="InvalidDataException">Acima do limite ou não é UTF-8 válido.</exception>
    public static string ReadUtf8Text(string path, long maxBytes, string what)
    {
        var bytes = ReadAllBounded(path, maxBytes, what);
        try
        {
            return new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(bytes).TrimStart('﻿');
        }
        catch (System.Text.DecoderFallbackException ex)
        {
            throw new InvalidDataException($"{what} '{Path.GetFileName(path)}' não é um texto UTF-8 válido.", ex);
        }
    }

    /// <summary>Lê só o IHDR de um PNG (primeiros bytes do arquivo), sem decodificar os pixels.</summary>
    /// <exception cref="FileNotFoundException">Arquivo inexistente.</exception>
    /// <exception cref="FormatException">PNG corrompido ou truncado.</exception>
    public static PngHeader ReadPngHeader(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"PNG não encontrado: '{path}'.", path);

        var head = new byte[PngCodec.HeaderBytes];
        int read;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.SequentialScan))
        {
            read = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        }

        return PngCodec.ReadHeader(head.AsSpan(0, read));
    }

    /// <summary>Texto de um nome qualquer seguro para mensagens: caracteres de controle viram '?' e o comprimento é limitado.</summary>
    public static string Printable(string? text)
    {
        if (text is null)
            return string.Empty;

        var limit = Math.Min(text.Length, 80);
        var chars = new char[limit];
        for (var i = 0; i < limit; i++)
            chars[i] = char.IsControl(text[i]) ? '?' : text[i];

        return new string(chars) + (text.Length > limit ? "…" : string.Empty);
    }

    /// <summary>
    /// Conjunto de gravações em duas etapas: cada arquivo é escrito primeiro como <c>nome.tmp</c> e só <see cref="Commit"/> os troca
    /// pelos nomes finais (o <c>.atlas.json</c> por último). Se algo falhar antes do <see cref="Commit"/>, <see cref="Dispose"/> apaga
    /// os temporários e nada do destino é tocado. O próprio <see cref="Commit"/> é transacional: confere antes se todos os destinos
    /// podem ser substituídos (nada de pasta no lugar, arquivo somente leitura ou travado) e, se mesmo assim uma troca falhar, desfaz
    /// as anteriores restaurando os arquivos antigos (guardados como <c>nome.bak</c> durante a troca).
    /// </summary>
    internal sealed class StagedWrites : IDisposable
    {
        /// <summary>Sufixo dos backups temporários dos arquivos substituídos durante o <see cref="Commit"/>.</summary>
        public const string BackupSuffix = ".bak";

        private readonly string _directory;
        private readonly List<(string Temp, string Final)> _staged = [];
        private bool _committed;

        public StagedWrites(string directory)
        {
            _directory = Path.GetFullPath(directory);
        }

        /// <summary>Gancho de teste: chamado com o caminho final antes de cada troca da fase de gravação do <see cref="Commit"/>.</summary>
        internal Action<string>? BeforePlace { get; set; }

        /// <summary>Nomes finais já preparados, na ordem de preparo.</summary>
        public IReadOnlyList<string> FileNames => _staged.Select(static s => Path.GetFileName(s.Final)).ToList();

        /// <summary>Grava <paramref name="data"/> em um temporário ao lado do destino <paramref name="fileName"/>.</summary>
        public void Stage(string fileName, byte[] data)
        {
            var final = ResolveChild(_directory, fileName);
            var temp = ResolveChild(_directory, fileName + TempSuffix);
            if (File.Exists(temp))
                File.Delete(temp); // apaga o próprio nome (inclusive um link simbólico), nunca o alvo do link

            _staged.Add((temp, final));
            using var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            stream.Write(data, 0, data.Length);
        }

        /// <summary>
        /// Troca os temporários pelos nomes finais (substitui o arquivo, não segue links). Tudo ou nada: se um destino não puder ser
        /// substituído, nada é alterado; se uma troca falhar no meio, as anteriores são desfeitas.
        /// </summary>
        /// <exception cref="IOException">Destino impossível de substituir ou falha na troca (mensagem em pt-BR com o nome do arquivo).</exception>
        public void Commit()
        {
            Preflight();

            var backups = new List<(string Backup, string Final)>();
            var placed = new List<string>();
            var current = string.Empty;
            try
            {
                // Fase 1: guarda os arquivos antigos (renomeia, sem copiar).
                foreach (var (_, final) in _staged)
                {
                    current = final;
                    var backup = final + BackupSuffix;
                    if (IsPresent(backup))
                        File.Delete(backup); // sobra de uma execução interrompida

                    if (IsPresent(final))
                    {
                        File.Move(final, backup);
                        backups.Add((backup, final));
                    }
                }

                // Fase 2: coloca os novos (o .atlas.json, preparado por último, é o último a entrar).
                foreach (var (temp, final) in _staged)
                {
                    current = final;
                    BeforePlace?.Invoke(final);
                    File.Move(temp, final, overwrite: true);
                    placed.Add(final);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                var unrestored = Rollback(placed, backups);
                var message = $"Falha ao gravar '{Path.GetFileName(current)}' em '{_directory}': {ex.Message}";
                message += unrestored.Count == 0
                    ? " As gravações anteriores foram desfeitas e a pasta de saída ficou como estava."
                    : $" ATENÇÃO: não foi possível restaurar {string.Join(", ", unrestored.Select(static n => $"'{n}'"))}; a pasta de saída pode estar inconsistente — " +
                      "libere os arquivos e rode o pack de novo.";
                throw new IOException(message, ex);
            }

            foreach (var (backup, _) in backups)
            {
                try
                {
                    File.Delete(backup);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Sobra inofensiva: o próximo pack apaga o .bak.
                }
            }

            _committed = true;
        }

        public void Dispose()
        {
            if (_committed)
                return;

            foreach (var (temp, _) in _staged)
            {
                try
                {
                    File.Delete(temp);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Limpeza de melhor esforço: o erro original já está sendo propagado.
                }
            }
        }

        private static bool IsPresent(string path) =>
            File.Exists(path) || Directory.Exists(path) || new FileInfo(path).LinkTarget is not null;

        /// <summary>Confere, antes de mexer em qualquer arquivo, que cada destino pode ser substituído; reúne todos os problemas.</summary>
        private void Preflight()
        {
            var problems = new List<string>();
            foreach (var (_, final) in _staged)
            {
                var name = Path.GetFileName(final);
                if (Directory.Exists(final) || Directory.Exists(final + BackupSuffix))
                {
                    problems.Add($"'{name}': já existe uma pasta com esse nome (ou com '{name}{BackupSuffix}').");
                    continue;
                }

                // Um link simbólico é substituído, nunca seguido: não há o que testar no alvo dele.
                if (new FileInfo(final).LinkTarget is not null || !File.Exists(final))
                    continue;

                if ((File.GetAttributes(final) & FileAttributes.ReadOnly) != 0)
                {
                    problems.Add($"'{name}': o arquivo existente é somente leitura.");
                    continue;
                }

                try
                {
                    using var probe = new FileStream(final, FileMode.Open, FileAccess.Write, FileShare.None);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    problems.Add($"'{name}': o arquivo existente não pode ser substituído (em uso ou sem permissão): {ex.Message}");
                }
            }

            if (problems.Count > 0)
                throw new PackProblemsException($"Não é possível gravar em '{_directory}'; nada foi alterado:", problems);
        }

        /// <summary>Desfaz uma troca interrompida: apaga o que já foi colocado e devolve os arquivos antigos. Devolve os nomes que não deu para restaurar.</summary>
        private static List<string> Rollback(List<string> placed, List<(string Backup, string Final)> backups)
        {
            var unrestored = new List<string>();
            for (var i = placed.Count - 1; i >= 0; i--)
            {
                try
                {
                    File.Delete(placed[i]);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    unrestored.Add(Path.GetFileName(placed[i]));
                }
            }

            for (var i = backups.Count - 1; i >= 0; i--)
            {
                try
                {
                    File.Move(backups[i].Backup, backups[i].Final, overwrite: true);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    unrestored.Add(Path.GetFileName(backups[i].Final));
                }
            }

            return unrestored;
        }
    }
}
