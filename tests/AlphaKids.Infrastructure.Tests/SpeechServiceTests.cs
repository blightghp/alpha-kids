using AlphaKids.Domain.Progress;
using AlphaKids.Infrastructure.Audio;
using AlphaKids.Infrastructure.Speech;

namespace AlphaKids.Infrastructure.Tests;

public sealed class SpeechServiceTests
{
    [Fact]
    public void SilentSpeechService_ReportsUnavailableAndNeverThrows()
    {
        using var speech = new SilentSpeechService();

        Assert.False(speech.IsAvailable);
        Assert.False(speech.IsSpeaking);
        Assert.True(speech.Enabled);
        Assert.Equal(VoicePersona.LalaJovem, speech.Persona);
        Assert.False(string.IsNullOrWhiteSpace(speech.VoiceName));
        Assert.False(string.IsNullOrWhiteSpace(speech.EngineName));

        speech.Speak("Olá, vamos brincar com as letras!");
        speech.Speak("Segunda frase na fila.", interrupt: false);
        speech.SpeakPreview(VoicePersona.LucasJovem);
        speech.Enabled = false;
        speech.Speak("Não deve lançar exceção.");
        speech.Speak("");
        speech.Speak("   ");
        speech.Stop();
        speech.Dispose();
        speech.Dispose();

        Assert.False(speech.IsSpeaking);
    }

    [Fact]
    public void SilentSpeechService_ClampsVolumeAndStoresSpeechSpeedAndPersona()
    {
        using var speech = new SilentSpeechService();

        speech.Speed = SpeechSpeed.Slow;
        Assert.Equal(SpeechSpeed.Slow, speech.Speed);

        speech.Speed = SpeechSpeed.Fast;
        Assert.Equal(SpeechSpeed.Fast, speech.Speed);

        speech.Persona = VoicePersona.BiaSuave;
        Assert.Equal(VoicePersona.BiaSuave, speech.Persona);

        speech.Enabled = false;
        Assert.False(speech.Enabled);

        speech.Volume = -0.5f;
        Assert.Equal(0f, speech.Volume);

        speech.Volume = 1.8f;
        Assert.Equal(1f, speech.Volume);

        speech.Volume = 0.65f;
        Assert.Equal(0.65f, speech.Volume, 4);
    }

    [Fact]
    public void VoiceProsodyDsp_TrimsDeadAirAndSculptsPreRecordedWavWithoutClipping()
    {
        const int sampleRate = 16000;
        const int leadSilence = 6400;  // 400 ms dead air
        const int toneLen = 4800;      // 300 ms active tone
        const int tailSilence = 6400;  // 400 ms dead air
        var samples = new short[leadSilence + toneLen + tailSilence];

        for (var i = 0; i < toneLen; i++)
        {
            var t = (float)i / sampleRate;
            var val = 0.12f * MathF.Sin(2f * MathF.PI * 440f * t) + 0.05f * MathF.Sin(2f * MathF.PI * 1200f * t);
            samples[leadSilence + i] = (short)(val * 32767f);
        }

        var rawWav = VoiceProsodyDsp.EncodePcm16MonoWav(samples, sampleRate);

        foreach (var persona in Enum.GetValues<VoicePersona>())
        {
            var processed = VoiceProsodyDsp.ProcessWav(rawWav, persona);
            Assert.True(VoiceProsodyDsp.TryParsePcm16Wav(processed, out var outPcm));
            Assert.Equal(sampleRate, outPcm.SampleRate);
            Assert.Equal(1, outPcm.Channels);
            Assert.True(outPcm.Samples.Length < samples.Length * 0.55);
            Assert.True(outPcm.Samples.Length >= toneLen * 0.90);

            var peak = outPcm.Samples.Max(s => Math.Abs((int)s));
            Assert.InRange(peak, 4000, 32700);
        }
    }

    [Fact]
    public void AudioManifestCatalog_LoadsBaselineManifest_SeparatesLettersFromIsolatedPhonemes_AndAvoidsConsecutiveRepeats()
    {
        var catalog = AudioManifestCatalog.LoadDefault(seed: 42);
        if (catalog.TotalClips == 0)
            return; // assets/audio/ é local-only e não é distribuído no repositório público.
        Assert.True(catalog.TotalClips >= 1100, $"Expected >= 1100 clips in baseline manifest, got {catalog.TotalClips}");
        Assert.Equal(26, catalog.LetterNameCount);
        Assert.True(catalog.IsolatedPhonemeCount >= 31);

        // REQ-AUD-001: Letter name ("éfe") MUST be strictly separated from pure isolated phoneme ("/f/")!
        Assert.True(catalog.TryGetLetterName("F", out var letterF));
        Assert.Equal("éfe", letterF.TranscriptPtBr);
        Assert.False(letterF.IsIsolatedPhoneme);

        Assert.True(catalog.TryGetIsolatedPhoneme("/f/", out var phonemeF));
        Assert.True(phonemeF.IsIsolatedPhoneme);
        Assert.Equal("/f/", phonemeF.PhoneticIpa);
        Assert.NotEqual(letterF.Id, phonemeF.Id);

        // REQ-AUD-002: Non-repeating shuffle-bag across 50 consecutive draws!
        string? prevId = null;
        for (var i = 0; i < 50; i++)
        {
            Assert.True(catalog.TryPickVariation("fdb_correct_first", out var picked));
            Assert.NotEqual(prevId, picked.Id);
            prevId = picked.Id;
        }
    }
}
