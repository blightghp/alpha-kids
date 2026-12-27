using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Worlds;
using AlphaKids.Infrastructure.Audio;
using AlphaKids.Infrastructure.Persistence;
using AlphaKids.Infrastructure.Speech;

namespace AlphaKids.Infrastructure.Tests;

public sealed class StageP02VoiceAndSettingsTests : IDisposable
{
    private readonly string _tempRoot;

    public StageP02VoiceAndSettingsTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "AlphaKids_StageP02_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
                Directory.Delete(_tempRoot, recursive: true);
        }
        catch
        {
            // Ignore transient cleanup locks.
        }
    }

    [Fact]
    public void VoiceProsodyDsp_NormalizesQuietAndLoudVoiceToMinus16Lufs_WithinTruePeakCeiling()
    {
        const int sr = 22_050;
        const int count = 11_025;

        byte[] MakeSineWav(float amplitude)
        {
            var pcm = new short[count];
            for (var i = 0; i < count; i++)
            {
                var t = (float)i / sr;
                var val = (0.7f * MathF.Sin(2f * MathF.PI * 240f * t))
                    + (0.3f * MathF.Sin(2f * MathF.PI * 1100f * t));
                pcm[i] = (short)Math.Clamp((int)MathF.Round(val * amplitude * 32767f), short.MinValue, short.MaxValue);
            }

            return VoiceProsodyDsp.EncodePcm16MonoWav(pcm, sr);
        }

        var quietProcessed = VoiceProsodyDsp.ProcessWav(MakeSineWav(0.08f), VoicePersona.LalaJovem);
        var loudProcessed = VoiceProsodyDsp.ProcessWav(MakeSineWav(0.65f), VoicePersona.LucasJovem);

        Assert.True(VoiceProsodyDsp.TryParsePcm16Wav(quietProcessed, out var qPcm));
        Assert.True(VoiceProsodyDsp.TryParsePcm16Wav(loudProcessed, out var lPcm));

        float MeasureWavLufs(short[] samples)
        {
            var mono = new float[samples.Length];
            for (var i = 0; i < samples.Length; i++) mono[i] = samples[i] / 32768f;
            return VoiceProsodyDsp.MeasureIntegratedLufs(mono, sr);
        }

        Assert.InRange(MeasureWavLufs(qPcm.Samples), -17.5f, -14.5f);
        Assert.InRange(MeasureWavLufs(lPcm.Samples), -17.5f, -14.5f);

        var maxPeak = Math.Max(
            qPcm.Samples.Max(s => Math.Abs((int)s)),
            lPcm.Samples.Max(s => Math.Abs((int)s)));
        Assert.True(maxPeak <= 28_000);
    }

    [Fact]
    public void ClosedAudioBankStore_RoundTripsAkvoxPack_AndBuildsFullCanonicalManifest()
    {
        var manifest = ClosedAudioBankStore.BuildCanonicalManifest();
        Assert.True(manifest.Count >= 450);
        Assert.Contains(manifest, e => e.Category == "letter" && e.Key == "a");
        Assert.Contains(manifest, e => e.Category == "syllable" && e.Key == "lha");
        Assert.Contains(manifest, e => e.Category == "word" && e.Key == "bola");

        var sampleWav = VoiceProsodyDsp.EncodePcm16MonoWav([1000, -1000, 2000, -2000], 22_050);
        var packBytes = ClosedAudioBankStore.BuildAkvoxBytes(
        [
            (VoicePersona.LalaJovem, "LHA", sampleWav),
            (VoicePersona.LucasJovem, "BA", sampleWav),
            (VoicePersona.LalaJovem, "O SAPO PULA.", sampleWav),
        ]);

        var store = new ClosedAudioBankStore();
        Assert.Equal(3, store.LoadAkvoxBytes(packBytes));
        Assert.True(store.TryGetClip("LHA!", VoicePersona.LalaJovem, out var lhaClip));
        Assert.Equal(sampleWav.Length, lhaClip.Length);
        Assert.True(store.TryGetClip("  ba ", VoicePersona.LucasJovem, out _));
        Assert.True(store.TryGetClip("O SAPO PULA!", VoicePersona.LalaJovem, out _));
    }

    [PrivateArtFact("assets/audio/audio_manifest.json")]
    public void AudioManifestCatalog_DefaultManifest_ResolvesLucasGreetingUtterance()
    {
        var catalog = AudioManifestCatalog.LoadDefault();
        Assert.True(catalog.TotalClips > 0);
        Assert.True(catalog.TryResolveUtterance("Oi! Eu sou o Lucas! Cada letra que aprendemos abre um novo caminho de aventura!", VoicePersona.LucasJovem, out var lucasPreview));
        Assert.Equal("VOX-UI-009", lucasPreview.Id);
        Assert.Equal("LUCAS", lucasPreview.CharacterCode);
    }

    [Fact]
    public void AudioManifestCatalog_ResolvesUtterancesByPersonaAndTranscript_AndInterpolatesLipSync60Hz()
    {
        // Interpolate 60 Hz Base64 lip-sync envelope deterministically (REQ-AUD-003)
        var envBase64 = Convert.ToBase64String([0, 128, 255, 64, 0]);
        var customJson = $$"""
        {
          "schemaVersion": "1.0.0",
          "baselineTag": "test",
          "clips": [
            {
              "id": "VOX-TST-001",
              "category": "A_CharacterVoice",
              "subcategory": "ui_onboarding",
              "bus": "Voice",
              "character": "LALA",
              "relativePath": "vozes/ui_onboarding/test.ogg",
              "productionStatus": "mastered",
              "format": "ogg_vorbis",
              "loadStrategy": "stream_disk",
              "sampleRateHz": 44100,
              "channels": 1,
              "durationMs": 100,
              "transcriptPtBr": "Teste sincronizado",
              "triggerEvent": "Test",
              "priority": 2,
              "interruptPolicy": "cancel_previous_fade15ms",
              "lipSyncEnvelope60Hz": "{{envBase64}}"
            }
          ]
        }
        """;
        var parsed = AudioManifestCatalog.ParseJson(customJson, _tempRoot);
        Assert.True(parsed.TryGetById("VOX-TST-001", out var clip));
        Assert.Equal(0f, clip.SampleLipSyncAmplitude(0f), 3);
        Assert.InRange(clip.SampleLipSyncAmplitude(1f / 60f), 0.49f, 0.51f);
        Assert.Equal(1f, clip.SampleLipSyncAmplitude(2f / 60f), 3);
        Assert.Equal(0f, clip.SampleLipSyncAmplitude(1.0f), 3);
    }

    [Fact]
    public void DevicePreferencesStore_AndProfileV6Migration_PersistAndClampVolumesSafely()
    {
        var store = new DevicePreferencesStore(_tempRoot);
        var saved = new ProfileSettings
        {
            MasterVolume = 0.75f,
            NarrationVolume = 0.85f,
            VoicePersona = VoicePersona.LucasJovem,
            SpeechSpeed = SpeechSpeed.Slow,
            GraphicsQuality = GraphicsQualityTier.High,
            PreferredTheme = WorldTheme.Floresta,
        };

        store.Save(saved);
        Assert.True(File.Exists(store.FilePath));

        var loaded = store.Load();
        Assert.Equal(0.75f, loaded.MasterVolume, 3);
        Assert.Equal(0.85f, loaded.NarrationVolume, 3);
        Assert.Equal(VoicePersona.LucasJovem, loaded.VoicePersona);
        Assert.Equal(SpeechSpeed.Slow, loaded.SpeechSpeed);
        Assert.Equal(GraphicsQualityTier.High, loaded.GraphicsQuality);
        Assert.Equal(WorldTheme.Floresta, loaded.PreferredTheme);

        var repo = new JsonProfileRepository(_tempRoot);
        var p = new ChildProfile { Name = "Ana", SchemaVersion = 5 };
        p.Settings.NarrationVolume = float.NaN;
        p.Settings.MasterVolume = 5f;
        repo.Save(p);

        var reloaded = repo.Load(p.Id);
        Assert.NotNull(reloaded);
        Assert.Equal(ChildProfile.CurrentSchemaVersion, reloaded!.SchemaVersion);
        Assert.Equal(1.00f, reloaded.Settings.NarrationVolume, 3);
        Assert.Equal(1.00f, reloaded.Settings.MasterVolume, 3);
    }
}
