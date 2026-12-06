using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Worlds;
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
        const int count = 11_025; // 500 ms voiced phrase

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

        var qLufs = MeasureWavLufs(qPcm.Samples);
        var lLufs = MeasureWavLufs(lPcm.Samples);

        // Both quiet and loud sources converge cleanly around -16.0 LUFS (± 1.5 LU)
        Assert.InRange(qLufs, -17.5f, -14.5f);
        Assert.InRange(lLufs, -17.5f, -14.5f);

        // Strict -1.5 dBTP ceiling (0.8414 * 32767 ≈ 27,570)
        var maxPeak = Math.Max(
            qPcm.Samples.Max(s => Math.Abs((int)s)),
            lPcm.Samples.Max(s => Math.Abs((int)s)));
        Assert.True(maxPeak <= 28_000, $"Expected true-peak ceiling <= -1.5 dBTP, got {maxPeak}");
    }

    [Fact]
    public void SsmlProsodyBuilder_SpeaksIsolatedSyllablesAndDigraphsClearly_NotAsAcronyms()
    {
        Assert.Equal("bá", SsmlProsodyBuilder.PreprocessForSpeech("BA"));
        Assert.Equal("lhá", SsmlProsodyBuilder.PreprocessForSpeech("LHA"));
        Assert.Equal("nhá", SsmlProsodyBuilder.PreprocessForSpeech("NHA"));
        Assert.Equal("chá", SsmlProsodyBuilder.PreprocessForSpeech("CHA"));
        Assert.Equal("quê", SsmlProsodyBuilder.PreprocessForSpeech("QUE"));
        Assert.Equal("rá", SsmlProsodyBuilder.PreprocessForSpeech("RRA"));
        Assert.Equal("sá", SsmlProsodyBuilder.PreprocessForSpeech("SSA"));
        Assert.Equal("Toque na sílaba lhá!", SsmlProsodyBuilder.PreprocessForSpeech("Toque na sílaba LHA!"));

        // Normal words remain fluid lowercase Portuguese
        Assert.Equal("bola", SsmlProsodyBuilder.PreprocessForSpeech("BOLA"));
        Assert.Equal("o sapo pula.", SsmlProsodyBuilder.PreprocessForSpeech("O SAPO PULA."));

        // SAPI5 rate centered at 0 for Normal (1.00x)
        Assert.Equal(-1, SsmlProsodyBuilder.MapSapi5Rate(VoicePersona.LalaJovem, SpeechSpeed.Slow));
        Assert.Equal(0, SsmlProsodyBuilder.MapSapi5Rate(VoicePersona.LalaJovem, SpeechSpeed.Normal));
        Assert.Equal(1, SsmlProsodyBuilder.MapSapi5Rate(VoicePersona.LucasJovem, SpeechSpeed.Fast));
    }

    [Fact]
    public void ClosedAudioBankStore_RoundTripsAkvoxPack_AndBuildsFullCanonicalManifest()
    {
        var manifest = ClosedAudioBankStore.BuildCanonicalManifest();
        Assert.True(manifest.Count >= 450, $"Expected full closed pedagogical bank manifest >= 450 entries, got {manifest.Count}");
        Assert.Contains(manifest, e => e.Category == "letter" && e.Key == "a");
        Assert.Contains(manifest, e => e.Category == "syllable" && e.Key == "lha");
        Assert.Contains(manifest, e => e.Category == "word" && e.Key == "bola");
        Assert.Contains(manifest, e => e.Category == "sentence" && e.Key.Contains("sapo", StringComparison.Ordinal));

        var sampleWav = VoiceProsodyDsp.EncodePcm16MonoWav([1000, -1000, 2000, -2000], 22_050);
        var packBytes = ClosedAudioBankStore.BuildAkvoxBytes(
        [
            (VoicePersona.LalaJovem, "LHA", sampleWav),
            (VoicePersona.LucasJovem, "BA", sampleWav),
            (VoicePersona.LalaJovem, "O SAPO PULA.", sampleWav),
        ]);

        var store = new ClosedAudioBankStore();
        var loaded = store.LoadAkvoxBytes(packBytes);
        Assert.Equal(3, loaded);
        Assert.True(store.HasBankForPersona(VoicePersona.LalaJovem));
        Assert.True(store.HasBankForPersona(VoicePersona.LucasJovem));
        Assert.False(store.HasBankForPersona(VoicePersona.BiaSuave));

        Assert.True(store.TryGetClip("LHA!", VoicePersona.LalaJovem, out var lhaClip));
        Assert.Equal(sampleWav.Length, lhaClip.Length);
        Assert.True(store.TryGetClip("  ba ", VoicePersona.LucasJovem, out _));
        Assert.True(store.TryGetClip("O SAPO PULA!", VoicePersona.LalaJovem, out _));
        Assert.False(store.TryGetClip("LHA", VoicePersona.LucasJovem, out _));
    }

    [Fact]
    public void LayeredVoiceBackend_PrioritizesClosedBank_ExposesOnlyDistinctVoices_AndTracksFallback()
    {
        var bankWav = VoiceProsodyDsp.EncodePcm16MonoWav([1200, -1200, 1200, -1200], 22_050);
        var bank = new ClosedAudioBankStore();
        bank.LoadAkvoxBytes(ClosedAudioBankStore.BuildAkvoxBytes([(VoicePersona.LalaJovem, "LHA", bankWav)]));

        var osFallback = new FakeOsBackend(distinctPersonas: [VoicePersona.LalaJovem, VoicePersona.LucasJovem]);
        using var layered = new LayeredVoiceBackend(bank, neuralBackend: null, osFallback);

        // Only Lalá and Lucas are exposed (Bia is NOT exposed as a fake clone!)
        var distinct = layered.GetAvailableDistinctPersonas();
        Assert.Equal([VoicePersona.LalaJovem, VoicePersona.LucasJovem], distinct);

        // Layer 1 hit ("LHA") resolves instantly from .akvox without calling OS TTS
        var hit = layered.Synthesize("LHA", VoicePersona.LalaJovem, SpeechSpeed.Normal);
        Assert.NotNull(hit);
        Assert.Equal(0, osFallback.CallCount);

        // Variable text ("Olá, Pedro!") falls through cleanly to Layer 3 OS backend
        var dynamicUtterance = layered.Synthesize("Olá, Pedro!", VoicePersona.LucasJovem, SpeechSpeed.Normal);
        Assert.NotNull(dynamicUtterance);
        Assert.Equal(1, osFallback.CallCount);
        Assert.Equal(VoicePersona.LucasJovem, osFallback.LastPersona);

        // Requesting an unavailable persona (Bia) logs a tracked fallback instead of failing silently
        _ = layered.Synthesize("Olá", VoicePersona.BiaSuave, SpeechSpeed.Normal);
        Assert.Equal(1, layered.FallbackCount);
        Assert.Equal(VoicePersona.LalaJovem, osFallback.LastPersona);

        var diag = layered.GetDiagnostics();
        Assert.Equal(2, diag.DistinctVoiceCount);
        Assert.Equal(1, diag.ClosedBankClipCount);
        Assert.False(diag.NeuralOnnxReady);
        Assert.Equal(1, diag.FallbackCount);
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

        // Verify Schema v5 -> v6 migration populates MasterVolume & NarrationVolume safely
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

    [Fact]
    public void PiperOnnxVoiceBackend_RejectsTamperedSha256ModelGracefully()
    {
        var voicesDir = Path.Combine(_tempRoot, "voices");
        Directory.CreateDirectory(voicesDir);
        File.WriteAllText(Path.Combine(voicesDir, "piper.exe"), "stub");
        File.WriteAllBytes(Path.Combine(voicesDir, "pt_BR-faber-medium.onnx"), new byte[2048]);
        File.WriteAllText(
            Path.Combine(voicesDir, "voices_manifest.sha256"),
            new string('0', 64) + "  pt_BR-faber-medium.onnx");

        using var piper = new PiperOnnxVoiceBackend(voicesDirOverride: voicesDir);
        Assert.False(piper.IsAvailable);
        Assert.Equal(0, piper.Status.DistinctModelCount);
    }

    private sealed class FakeOsBackend(VoicePersona[] distinctPersonas) : IVoiceSynthesizerBackend
    {
        private readonly HashSet<VoicePersona> _distinct = [.. distinctPersonas];
        public int CallCount { get; private set; }
        public VoicePersona LastPersona { get; private set; }
        public bool IsAvailable => true;
        public string BackendName => "FakeOS";
        public bool HasDistinctVoiceFor(VoicePersona persona) => _distinct.Contains(persona);
        public string GetVoiceDisplayName(VoicePersona persona) => persona.ToString();

        public SynthesizedWav? Synthesize(string text, VoicePersona persona, SpeechSpeed speed)
        {
            CallCount++;
            LastPersona = persona;
            return new SynthesizedWav(VoiceProsodyDsp.EncodePcm16MonoWav([500, -500, 500, -500], 16_000), persona.ToString());
        }

        public void Dispose()
        {
        }
    }
}
