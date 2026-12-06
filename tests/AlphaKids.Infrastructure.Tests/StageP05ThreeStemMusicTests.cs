using System.Buffers.Binary;
using AlphaKids.Domain.Worlds;
using AlphaKids.Infrastructure.Audio;
using Xunit;

namespace AlphaKids.Infrastructure.Tests;

public sealed class StageP05ThreeStemMusicTests
{
    [Theory]
    [InlineData(WorldTheme.Praia)]
    [InlineData(WorldTheme.Floresta)]
    [InlineData(WorldTheme.Arraial)]
    [InlineData(WorldTheme.Rio)]
    [InlineData(WorldTheme.Folclore)]
    public void ComposeThemeStems_Produces3SynchronizedZeroCrossingDistinctStems(WorldTheme theme)
    {
        var stems = BrazilianMusicComposer.ComposeThemeStems(theme);

        Assert.Equal(theme, stems.Theme);
        Assert.True(stems.SampleCount > BrazilianMusicComposer.MusicSampleRate * 15);
        Assert.Equal(stems.Stem1BaseWav.Length, stems.Stem2HarmonyWav.Length);
        Assert.Equal(stems.Stem2HarmonyWav.Length, stems.Stem3FullWav.Length);

        // Stems must differ acoustically (Stem 1 groove != Stem 2 harmony != Stem 3 full melody)
        Assert.False(stems.Stem1BaseWav.AsSpan().SequenceEqual(stems.Stem2HarmonyWav));
        Assert.False(stems.Stem2HarmonyWav.AsSpan().SequenceEqual(stems.Stem3FullWav));

        // Zero-crossing boundary check (first and last PCM16 sample == 0 for click-free loop wrap!)
        foreach (var wav in new[] { stems.Stem1BaseWav, stems.Stem2HarmonyWav, stems.Stem3FullWav })
        {
            Assert.Equal((byte)'R', wav[0]);
            Assert.Equal((byte)'I', wav[1]);
            Assert.Equal((byte)'F', wav[2]);
            Assert.Equal((byte)'F', wav[3]);

            var firstSample = BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(44, 2));
            var lastSample = BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(wav.Length - 2, 2));
            Assert.InRange(Math.Abs((int)firstSample), 0, 8);
            Assert.InRange(Math.Abs((int)lastSample), 0, 8);
        }
    }
}
