using System.Xml.Linq;
using AlphaKids.Domain.Progress;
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
    public void SsmlProsodyBuilder_LowercasesAllCapsGeneratesValidXmlAndFluentRates()
    {
        Assert.Equal("bola", SsmlProsodyBuilder.PreprocessForSpeech("  BOLA  "));
        Assert.Equal("Toque na palavra sapo!", SsmlProsodyBuilder.PreprocessForSpeech("Toque na palavra SAPO!"));

        foreach (var persona in Enum.GetValues<VoicePersona>())
        {
            var ssml = SsmlProsodyBuilder.BuildSsml("Olá — vamos ler BOLA & CASA...", persona, SpeechSpeed.Normal, includeRateAndPitchAttributes: true);
            Assert.False(string.IsNullOrWhiteSpace(ssml));

            var doc = XDocument.Parse(ssml);
            Assert.Equal("speak", doc.Root?.Name.LocalName);
            Assert.Contains("bola", ssml, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("<break", ssml, StringComparison.OrdinalIgnoreCase);

            // SAPI5 plain-text fallback rates must never be dragged (-3/-2) or frantic (+3/+4)
            var slowRate = SsmlProsodyBuilder.MapSapi5Rate(persona, SpeechSpeed.Slow);
            var normalRate = SsmlProsodyBuilder.MapSapi5Rate(persona, SpeechSpeed.Normal);
            var fastRate = SsmlProsodyBuilder.MapSapi5Rate(persona, SpeechSpeed.Fast);
            Assert.True(slowRate >= -1);
            Assert.True(normalRate >= 0);
            Assert.True(fastRate > normalRate && normalRate > slowRate);
        }
    }

    [Fact]
    public void VoiceProsodyDsp_TrimsDeadAirAndSculptsWithoutClipping()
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

            // Must have trimmed most of the 800 ms leading/trailing dead air
            Assert.True(outPcm.Samples.Length < samples.Length * 0.55,
                $"Expected silence trimming to shrink buffer significantly ({outPcm.Samples.Length} vs {samples.Length})");
            Assert.True(outPcm.Samples.Length >= toneLen * 0.90,
                "Silence trimming must preserve active speech content.");

            // Must stay smoothly bounded under limiter ceiling (no hard rail clipping)
            var peak = outPcm.Samples.Max(s => Math.Abs((int)s));
            Assert.InRange(peak, 3000, 32000);
        }
    }

    [Fact]
    public void WindowsSpeechService_RespectsNarrationToggleThreePersonasAndLruCache()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
        {
            return;
        }

        var fakeBackend = new FakeSynthesizerBackend();
        using var speech = new WindowsSpeechService(fakeBackend);
        speech.Volume = 0f; // Silent playback during unit tests

        Assert.True(speech.IsAvailable);
        Assert.True(speech.Enabled);
        Assert.Equal("FakeBackend", speech.EngineName);

        // Disabled narration must NOT invoke backend synthesis
        speech.Enabled = false;
        speech.Speak("Silencioso agora");
        Thread.Sleep(60);
        Assert.Equal(0, fakeBackend.Calls);

        // Re-enable and verify 3 distinct personas + LRU cache hit on repeated utterance
        speech.Enabled = true;
        speech.Persona = VoicePersona.LalaJovem;
        speech.Speak("BOLA", interrupt: false);
        speech.Speak("BOLA", interrupt: false); // Should hit LRU cache!
        speech.Persona = VoicePersona.LucasJovem;
        speech.Speak("BOLA", interrupt: false); // Different persona -> new synthesis

        // Wait for queued utterances to complete: 3 Speak() calls -> exactly 2 backend synthesis calls (1 cache hit!)
        Assert.True(SpinWait.SpinUntil(() => fakeBackend.Calls == 2 && !speech.IsSpeaking, TimeSpan.FromSeconds(3)));

        // Preview uses interrupt: true and synthesizes the 3rd persona
        speech.Persona = VoicePersona.BiaSuave;
        speech.SpeakPreview(VoicePersona.BiaSuave);
        Assert.True(SpinWait.SpinUntil(() => fakeBackend.Calls == 3 && !speech.IsSpeaking, TimeSpan.FromSeconds(3)));

        Assert.Equal(3, fakeBackend.Calls);

        // Disabling narration immediately stops any speech
        speech.Enabled = false;
        Assert.False(speech.IsSpeaking);
    }

    [Fact]
    public void WindowsSpeechService_InitializesRealWindowsBackendSafelyAndExposesThreeVoices()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
        {
            return;
        }

        using var speech = new WindowsSpeechService();
        speech.Volume = 0f;

        Assert.False(string.IsNullOrWhiteSpace(speech.VoiceName));
        Assert.False(string.IsNullOrWhiteSpace(speech.EngineName));
        Assert.Equal(SpeechSpeed.Normal, speech.Speed);
        Assert.Equal(VoicePersona.LalaJovem, speech.Persona);
        Assert.True(speech.Enabled);

        speech.Persona = VoicePersona.LucasJovem;
        Assert.Contains("Lucas", speech.VoiceName, StringComparison.OrdinalIgnoreCase);

        speech.Persona = VoicePersona.BiaSuave;
        Assert.Contains("Bia", speech.VoiceName, StringComparison.OrdinalIgnoreCase);

        speech.Speak("BOLA", interrupt: true);
        speech.Stop();
        speech.Dispose();
        speech.Dispose();

        Assert.False(speech.IsSpeaking);
    }

    private sealed class FakeSynthesizerBackend : IVoiceSynthesizerBackend
    {
        private int _calls;

        public int Calls => Volatile.Read(ref _calls);
        public bool IsAvailable => true;
        public string BackendName => "FakeBackend";

        public string GetVoiceDisplayName(VoicePersona persona) => VoicePersonaCatalog.Get(persona).DisplayName;

        public SynthesizedWav? Synthesize(string text, VoicePersona persona, SpeechSpeed speed)
        {
            Interlocked.Increment(ref _calls);
            var samples = new short[800];
            for (var i = 0; i < samples.Length; i++)
                samples[i] = (short)(MathF.Sin(i * 0.1f) * 8000f);
            return new SynthesizedWav(VoiceProsodyDsp.EncodePcm16MonoWav(samples, 16000), GetVoiceDisplayName(persona));
        }

        public void Dispose()
        {
        }
    }
}
