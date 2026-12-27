using AlphaKids.Domain.Worlds;
using AlphaKids.Infrastructure.Audio;

namespace AlphaKids.Infrastructure.Tests;

public sealed class StageP05ThreeStemMusicTests
{
    [PrivateArtTheory("assets/audio/audio_manifest.json")]
    [InlineData(WorldTheme.Praia, 1)]
    [InlineData(WorldTheme.Floresta, 2)]
    [InlineData(WorldTheme.Arraial, 3)]
    [InlineData(WorldTheme.Rio, 4)]
    [InlineData(WorldTheme.Folclore, 5)]
    public void AudioManifestCatalog_DefinesThreeSynchronizedPreRecordedStemsAndAmbiencePerBiome(WorldTheme theme, int islandId)
    {
        var catalog = AudioManifestCatalog.LoadDefault();
        Assert.True(catalog.TotalClips > 0, "assets/audio/audio_manifest.json presente mas vazio.");
        Assert.True(catalog.TryGetById($"AMB-ISL-0{islandId}", out var amb), $"Missing ambience for {theme}");
        Assert.Equal(AudioLoadStrategy.StreamDisk, amb.LoadStrategy);
        Assert.Equal(-28f, amb.IntegratedLufs, 2);

        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var stem = 1; stem <= 3; stem++)
        {
            Assert.True(catalog.TryGetById($"MUS-ISL-0{islandId}-S{stem}", out var mus), $"Missing stem {stem} for {theme}");
            Assert.Equal("ogg_vorbis", mus.Format);
            Assert.Equal(AudioLoadStrategy.StreamDisk, mus.LoadStrategy);
            Assert.Equal(2, mus.Channels);
            Assert.Equal(-23f, mus.IntegratedLufs, 2);
            Assert.True(paths.Add(mus.RelativePath));
        }
    }
}
