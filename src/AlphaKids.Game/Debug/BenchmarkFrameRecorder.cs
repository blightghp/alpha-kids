using AlphaKids.Domain.Graphics;

namespace AlphaKids.Game.Debug;

/// <summary>
/// Acumula os quadros de uma cena do <c>--bench-json</c>: descarta o aquecimento (transição, carga de atlas) e guarda
/// os quadros medidos em um vetor pré-alocado, para que medir não aloque nada por quadro.
/// </summary>
internal sealed class BenchmarkFrameRecorder
{
    private readonly int _warmupFrames;
    private readonly double[] _frameMs;
    private int _seen;
    private double _updateTotalMs;
    private double _drawTotalMs;
    private long _allocatedBytes;
    private int _gen0AtStart;
    private int _gen0Collections;

    public BenchmarkFrameRecorder(int warmupFrames, int measuredFrames)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(warmupFrames);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(measuredFrames);
        _warmupFrames = warmupFrames;
        _frameMs = new double[measuredFrames];
        Reset();
    }

    public int MeasuredCount => Math.Max(0, _seen - _warmupFrames);

    public bool IsComplete => MeasuredCount >= _frameMs.Length;

    public double UpdateAvgMs => Average(_updateTotalMs);

    public double DrawAvgMs => Average(_drawTotalMs);

    public double AllocatedBytesPerFrame => Average(_allocatedBytes);

    public int Gen0Collections => _gen0Collections;

    public FrameTimeStats Stats() => FrameTimeStats.FromSamples(_frameMs.AsSpan(0, MeasuredCount));

    public void Add(double frameMs, double updateMs, double drawMs, long allocatedBytes)
    {
        if (IsComplete)
            return;

        var index = _seen - _warmupFrames;
        _seen++;
        if (index < 0)
        {
            _gen0AtStart = GC.CollectionCount(0);
            return;
        }

        // O relógio de alta resolução nunca devolve zero num quadro desenhado; o piso só protege a estatística
        _frameMs[index] = Math.Max(frameMs, 0.001);
        _updateTotalMs += updateMs;
        _drawTotalMs += drawMs;
        _allocatedBytes += allocatedBytes;
        _gen0Collections = GC.CollectionCount(0) - _gen0AtStart;
    }

    /// <summary>Quadro fora da medição (esmaecimento): as coletas de lixo até aqui não são da cena.</summary>
    public void SkipFrame()
    {
        if (MeasuredCount == 0)
            _gen0AtStart = GC.CollectionCount(0);
    }

    public void Reset()
    {
        _seen = 0;
        _updateTotalMs = 0;
        _drawTotalMs = 0;
        _allocatedBytes = 0;
        _gen0AtStart = GC.CollectionCount(0);
        _gen0Collections = 0;
    }

    private double Average(double total) => MeasuredCount == 0 ? 0 : Math.Round(total / MeasuredCount, 3);
}
