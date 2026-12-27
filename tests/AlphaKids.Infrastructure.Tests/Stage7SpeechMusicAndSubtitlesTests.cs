using AlphaKids.AI;
using AlphaKids.Application.Abstractions;
using AlphaKids.Domain.Adaptive;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Worlds;
using AlphaKids.Infrastructure.Audio;
using AlphaKids.Infrastructure.Speech;

namespace AlphaKids.Infrastructure.Tests;

/// <summary>
/// ISO Phase 0 Infrastructure verification covering:
/// 1. Clean closed-caption subtitle sanitization (CWE-91),
/// 2. WAV DSP normalization / soft-knee limiting for studio mastering,
/// 3. Synchronized subtitle capture in SilentSpeechService (even when muted),
/// 4. Pre-recorded 3-stem Brazilian island music &amp; ambience catalog mapping (REQ-ARC-002),
/// 5. Offline Gemma pedagogy &amp; Latin-1 glyph / pt-BR grammar safety.
/// </summary>
public sealed class Stage7SpeechMusicAndSubtitlesTests
{
    [Fact]
    public void SubtitleTextSanitizer_PreservesReadablePtBrTextAndStripsControlChars()
    {
        Assert.Equal("E de elefante", SubtitleTextSanitizer.SanitizeDisplaySubtitle("  E\u0001 de   elefante\n"));
        Assert.Equal("Olá, bem-vindo ao Alpha Kids!", SubtitleTextSanitizer.SanitizeDisplaySubtitle("Olá,   bem-vindo\t ao Alpha Kids!"));
        Assert.Equal("o sapo pula", SubtitleTextSanitizer.NormalizeLookupKey("  O SAPO PULA! "));
    }

    [Fact]
    public void VoiceProsodyDsp_TightensLongInternalPausesAndPreservesLinearBodyWithoutClipping()
    {
        const int sr = 16000;
        const int wordSamples = 4000;
        const int deadPause = 11200;
        var samples = new short[(wordSamples * 2) + deadPause];

        for (var i = 0; i < wordSamples; i++)
        {
            var t = (float)i / sr;
            var s = (short)(MathF.Sin(2f * MathF.PI * 320f * t) * 7000f);
            samples[i] = s;
            samples[wordSamples + deadPause + i] = s;
        }

        var wav = VoiceProsodyDsp.EncodePcm16MonoWav(samples, sr);
        var processed = VoiceProsodyDsp.ProcessWav(wav, VoicePersona.LalaJovem);

        Assert.True(VoiceProsodyDsp.TryParsePcm16Wav(processed, out var outPcm));
        Assert.Equal(sr, outPcm.SampleRate);
        Assert.True(outPcm.Samples.Length < samples.Length - 4000);

        var maxAbs = outPcm.Samples.Max(s => Math.Abs((int)s));
        Assert.True(maxAbs < 32600);
        Assert.Equal(0.50f, VoiceProsodyDsp.SoftKneeLimit(0.50f), 5);
        Assert.InRange(VoiceProsodyDsp.SoftKneeLimit(3.5f), 0.78f, 0.921f);
    }

    [Fact]
    public void SilentSpeechService_UpdatesSynchronizedSubtitlesEvenWhenMutedAndClearsOnStop()
    {
        using var silent = new SilentSpeechService();
        Assert.Null(silent.CurrentSubtitle);
        var seq0 = silent.SubtitleSequence;
        silent.Enabled = false;
        silent.Speak("Olá! Bem-vindo ao Alpha Kids!");
        Assert.Equal("Olá! Bem-vindo ao Alpha Kids!", silent.CurrentSubtitle);
        Assert.Equal(seq0 + 1, silent.SubtitleSequence);
        silent.Stop();
        Assert.Null(silent.CurrentSubtitle);
    }

    [PrivateArtFact("assets/audio/audio_manifest.json")]
    public void AudioManifestCatalog_RegistersAllSixIslandsThreeStemsAndAmbiences()
    {
        var catalog = AudioManifestCatalog.LoadDefault();
        Assert.True(catalog.TotalClips > 0, "assets/audio/audio_manifest.json presente mas vazio.");
        Assert.True(catalog.TryGetById("MUS-MAP-00", out var worldMapMusic));
        Assert.Equal("Music", worldMapMusic.Bus);

        for (var isl = 1; isl <= 6; isl++)
        {
            Assert.True(catalog.TryGetById($"AMB-ISL-0{isl}", out var amb));
            Assert.Equal("Ambience", amb.Bus);
            Assert.Equal(2, amb.Channels);

            for (var stem = 1; stem <= 3; stem++)
            {
                Assert.True(catalog.TryGetById($"MUS-ISL-0{isl}-S{stem}", out var mus));
                Assert.Equal("Music", mus.Bus);
                Assert.Equal(-23f, mus.IntegratedLufs, 2);
            }
        }
    }

    [Fact]
    public void GemmaLocalPedagogyAndManifest_UseCleanPtBrAndLatin1Glyphs()
    {
        Assert.DoesNotContain('≥', GemmaModelManifest.Gemma3_1B.DisplayName);
        Assert.Contains(">= 12 GB RAM", GemmaModelManifest.Gemma3_1B.DisplayName);

        using var svc = new GemmaLocalPedagogyService();
        var numericHint = svc.BuildTutorMicroFeedback(new TutorFeedbackRequest(
            ChildName: "Sofia",
            TargetWord: "3",
            ChosenWrongText: "2",
            ErrorPattern: null,
            CognitiveState: CognitiveState.IdealFlow,
            Action: TutorAction.PointWithIkHint,
            Difficulty: 1));
        Assert.True(numericHint.PassedSafetyGate);
        Assert.DoesNotContain("Começa com 3", numericHint.Text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(" pra ", numericHint.Text, StringComparison.OrdinalIgnoreCase);

        var mirrorTip = svc.BuildTutorMicroFeedback(new TutorFeedbackRequest(
            ChildName: "Lucas",
            TargetWord: "BOLA",
            ChosenWrongText: "DOLA",
            ErrorPattern: "espelhamento b/d",
            CognitiveState: CognitiveState.IdealFlow,
            Action: TutorAction.SlowDownAndFocus,
            Difficulty: 2));
        Assert.DoesNotContain(" pra ", mirrorTip.Text, StringComparison.OrdinalIgnoreCase);
    }
}
