namespace AlphaKids.Domain.Graphics;

/// <summary>
/// Resumo de uma janela de tempos de quadro <b>medidos</b> (ms), usado pelo <c>--bench-json</c>.
/// Percentis pelo método do posto mais próximo (o mesmo do governador em <see cref="GraphicsQualityManager"/>).
/// </summary>
/// <param name="Frames">Quantidade de quadros medidos.</param>
/// <param name="AverageMs">Média aritmética do tempo de quadro.</param>
/// <param name="AverageFps">Quadros por segundo sustentados na janela (quadros ÷ tempo total).</param>
/// <param name="P50Ms">Mediana.</param>
/// <param name="P95Ms">Percentil 95.</param>
/// <param name="P99Ms">Percentil 99.</param>
/// <param name="MaxMs">Pior quadro da janela.</param>
/// <param name="OnePercentLowFps">Quadros por segundo médios do 1% de quadros mais lentos.</param>
public sealed record FrameTimeStats(
    int Frames,
    double AverageMs,
    double AverageFps,
    double P50Ms,
    double P95Ms,
    double P99Ms,
    double MaxMs,
    double OnePercentLowFps)
{
    public static FrameTimeStats FromSamples(ReadOnlySpan<double> samplesMs)
    {
        if (samplesMs.IsEmpty)
            throw new ArgumentException("Nenhuma amostra de quadro.", nameof(samplesMs));

        var sorted = samplesMs.ToArray();
        var total = 0.0;
        foreach (var sample in sorted)
        {
            if (!double.IsFinite(sample) || sample <= 0)
                throw new ArgumentException($"Amostra de quadro inválida: {sample}.", nameof(samplesMs));
            total += sample;
        }

        Array.Sort(sorted);
        var n = sorted.Length;
        var slowest = Math.Max(1, (int)Math.Ceiling(n * 0.01));
        var slowestTotal = 0.0;
        for (var i = n - slowest; i < n; i++)
            slowestTotal += sorted[i];

        var average = total / n;
        return new FrameTimeStats(
            Frames: n,
            AverageMs: Round(average),
            AverageFps: Round(1000.0 / average),
            P50Ms: Round(Percentile(sorted, 0.50)),
            P95Ms: Round(Percentile(sorted, 0.95)),
            P99Ms: Round(Percentile(sorted, 0.99)),
            MaxMs: Round(sorted[n - 1]),
            OnePercentLowFps: Round(1000.0 * slowest / slowestTotal));
    }

    private static double Percentile(double[] sorted, double fraction) =>
        sorted[Math.Clamp((int)Math.Ceiling(fraction * sorted.Length) - 1, 0, sorted.Length - 1)];

    private static double Round(double value) => Math.Round(value, 3);
}
