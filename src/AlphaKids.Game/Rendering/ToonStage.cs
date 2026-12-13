using AlphaKids.Domain.Graphics;

namespace AlphaKids.Game.Rendering;

/// <summary>Comando de desenho enfileirado no <see cref="ToonStage"/> em uma das 12 faixas canônicas de Z-Index.</summary>
public readonly record struct ToonStageCommand(int ZIndex, int Sequence, ToonZBand Band, Action Draw);

/// <summary>
/// Palco 2D ordenado pelas 12 faixas canônicas de Z-Index (0..1100, T-GDD §2.3 / Micro-Fase A.2).
/// Usa um buffer pré-alocado de 256 comandos com ordenação estável por inserção (0 B alocados por quadro)
/// para separar fisicamente o palco de mundo (Z 0..799, Pass 1..3.5) da Zona A e legendas (Z 800..1100, Pass 4..5).
/// </summary>
public sealed class ToonStage
{
    public const int MaxCommandsPerFrame = 256;

    private readonly ToonStageCommand[] _commands = new ToonStageCommand[MaxCommandsPerFrame];
    private int _count;
    private bool _sorted;

    /// <summary>Quantidade de comandos enfileirados para o quadro atual.</summary>
    public int Count => _count;

    /// <summary>Total de comandos executados no último quadro.</summary>
    public int LastExecutedCount { get; private set; }

    /// <summary>Comandos executados nos passes de mundo (Z 0..799) no último quadro.</summary>
    public int LastWorldCommandCount { get; private set; }

    /// <summary>Comandos executados na Zona A / HUD / Legendas (Z 800..1100) no último quadro.</summary>
    public int LastZoneACommandCount { get; private set; }

    /// <summary>Limpa a fila para o próximo quadro sem alocar memória.</summary>
    public void Clear()
    {
        // Zera referências de delegates para não reter closures entre cenas.
        if (_count > 0)
            Array.Clear(_commands, 0, _count);
        _count = 0;
        _sorted = true;
    }

    /// <summary>
    /// Enfileira um comando de desenho na faixa <paramref name="zIndex"/> (0..1100).
    /// Mantém a ordem relativa de inserção em empates de Z-Index.
    /// </summary>
    public bool Enqueue(int zIndex, Action draw)
    {
        ArgumentNullException.ThrowIfNull(draw);
        var band = ToonZIndex.Classify(zIndex);
        if (_count >= MaxCommandsPerFrame)
            return false;

        _commands[_count] = new ToonStageCommand(zIndex, _count, band, draw);
        _count++;
        _sorted = false;
        return true;
    }

    /// <summary>Ordenação estável por inserção em (ZIndex, Sequence): estritamente 0 B alocados.</summary>
    public void SortStableZeroAlloc()
    {
        if (_sorted || _count <= 1)
        {
            _sorted = true;
            return;
        }

        for (var i = 1; i < _count; i++)
        {
            var key = _commands[i];
            var j = i - 1;
            while (j >= 0 && Compare(_commands[j], key) > 0)
            {
                _commands[j + 1] = _commands[j];
                j--;
            }

            _commands[j + 1] = key;
        }

        _sorted = true;
    }

    /// <summary>Executa os comandos cuja faixa de Z-Index está em <c>[minZ, maxZ]</c> e devolve quantos rodaram.</summary>
    internal int ExecuteRange(int minZ, int maxZ)
    {
        SortStableZeroAlloc();
        var executed = 0;
        for (var i = 0; i < _count; i++)
        {
            var cmd = _commands[i];
            if (cmd.ZIndex < minZ)
                continue;
            if (cmd.ZIndex > maxZ)
                break;

            cmd.Draw();
            executed++;
        }

        return executed;
    }

    internal void RecordFrameSummary(int worldExecuted, int zoneAExecuted)
    {
        LastWorldCommandCount = worldExecuted;
        LastZoneACommandCount = zoneAExecuted;
        LastExecutedCount = worldExecuted + zoneAExecuted;
    }

    private static int Compare(in ToonStageCommand a, in ToonStageCommand b)
    {
        var cmp = a.ZIndex.CompareTo(b.ZIndex);
        return cmp != 0 ? cmp : a.Sequence.CompareTo(b.Sequence);
    }
}
