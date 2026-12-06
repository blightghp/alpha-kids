using AlphaKids.Domain.Adaptive;
using AlphaKids.Domain.Art;
using AlphaKids.Domain.Common;
using AlphaKids.Domain.Curriculum;
using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Worlds;
using LiteracyCurriculum = AlphaKids.Domain.Curriculum.Curriculum;

namespace AlphaKids.Domain.Tests;

/// <summary>
/// Stage 7 (v2.1.0) Automated Voice Calibration, Subtitle Settings, pt-BR Grammar/Orthography,
/// Exercise Quality, and 199-Glyph Latin-1 Font Atlas Safety Tests.
/// </summary>
public sealed class Stage7VoiceMusicSubtitlesAndQualityTests
{
    private static readonly char[] ForbiddenUiGlyphs = ['→', '←', '↑', '↓', '≥', '≤', 'θ', '≠'];

    [Fact]
    public void VoicePersonaCatalog_NaturalNonRoboticPitchAndRateBounds()
    {
        foreach (var desc in VoicePersonaCatalog.All)
        {
            // Pitch multiplier must stay strictly inside natural human non-chipmunk bounds [0.95, 1.06]
            Assert.InRange(desc.PitchMultiplier, 0.95f, 1.06f);
            Assert.InRange(desc.PitchPercent, -5, 6);
            Assert.InRange(desc.BaseSpeakingRate, 0.98f, 1.10f);

            var slow = VoicePersonaCatalog.ComputeEffectiveRate(desc.Persona, SpeechSpeed.Slow);
            var normal = VoicePersonaCatalog.ComputeEffectiveRate(desc.Persona, SpeechSpeed.Normal);
            var fast = VoicePersonaCatalog.ComputeEffectiveRate(desc.Persona, SpeechSpeed.Fast);

            Assert.InRange(slow, 0.85f, 0.95f);
            Assert.InRange(normal, 1.00f, 1.10f);
            Assert.InRange(fast, 1.12f, 1.32f);
            Assert.DoesNotContain("campeão", desc.PreviewPhrase, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void ProfileSettings_SubtitlesAndMusicEnabledByDefault()
    {
        var settings = new ProfileSettings();
        Assert.True(settings.SubtitlesEnabled);
        Assert.True(settings.MusicEnabled);
        Assert.True(settings.NarrationEnabled);
    }

    [Fact]
    public void Lexicon_AllWordsMatchConcatenatedSyllablesAndValidArtKeys()
    {
        Assert.True(Lexicon.Words.Count >= 200);
        foreach (var entry in Lexicon.Words)
        {
            Assert.False(string.IsNullOrWhiteSpace(entry.Word));
            Assert.NotEmpty(entry.Syllables);
            Assert.Equal(entry.Word, string.Concat(entry.Syllables));
            if (entry.ImageKey is not null)
                Assert.Contains(entry.ImageKey, ArtKeys.Words);
        }
    }

    [Fact]
    public void RiddleAndLadderBank_GrammaticallyCleanFourLineRiddlesAndRealWordLadders()
    {
        Assert.Equal(20, RiddleAndLadderBank.Riddles.Count);
        foreach (var r in RiddleAndLadderBank.Riddles)
        {
            var lines = r.RiddleText.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            Assert.Equal(4, lines.Length);
            Assert.False(string.IsNullOrWhiteSpace(r.Question));
            Assert.False(string.IsNullOrWhiteSpace(r.Answer));
            Assert.Contains(r.ImageKey, ArtKeys.Words);

            // Guard against duplicated adjacent words (e.g., "COR COR-DE-ROSA") or fixed grammar regressions
            Assert.DoesNotContain("COR COR-DE-ROSA", r.RiddleText, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("PÓC-PÓC", r.RiddleText, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("DESPACHO", r.RiddleText, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("PRETO E BRANCO", r.RiddleText, StringComparison.OrdinalIgnoreCase);

            // Check no identical adjacent token inside any single verse
            foreach (var line in lines)
            {
                var tokens = line.Split([' ', ',', '.', '!', '?'], StringSplitOptions.RemoveEmptyEntries);
                for (var i = 1; i < tokens.Length; i++)
                    Assert.False(string.Equals(tokens[i], tokens[i - 1], StringComparison.OrdinalIgnoreCase), $"Repeated word in riddle: {line}");
            }
        }

        Assert.Equal(20, RiddleAndLadderBank.Ladders.Count);
        foreach (var l in RiddleAndLadderBank.Ladders)
        {
            Assert.Equal(l.StartWord.Length, l.TargetWord.Length);
            Assert.InRange(l.DiffIndex, 0, l.TargetWord.Length - 1);
            Assert.Equal(l.TargetChar, l.TargetWord[l.DiffIndex]);
            Assert.NotEqual("PIPO", l.TargetWord, StringComparer.OrdinalIgnoreCase);

            var diffs = 0;
            for (var i = 0; i < l.StartWord.Length; i++)
            {
                if (l.StartWord[i] != l.TargetWord[i]) diffs++;
            }

            Assert.Equal(1, diffs);
        }
    }

    [Fact]
    public void SentenceBankAndNeuroInsights_GrammaticallyCleanPtBr()
    {
        Assert.True(SentenceBank.All.Count >= 30);
        foreach (var s in SentenceBank.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(s.Sentence));
            Assert.False(string.IsNullOrWhiteSpace(s.Question));
            Assert.False(string.IsNullOrWhiteSpace(s.CorrectAnswer));
            Assert.NotEmpty(s.Distractors);
        }

        foreach (var insight in NeuroLiteracyInsights.All)
        {
            var combined = $"{insight.HookQuestion} {insight.Body} {insight.AlphaKidsBridge}";
            Assert.DoesNotContain("sem stress", combined, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("game over", combined, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("mais de 300 palavras", combined, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void UiRenderedDomainStrings_ContainZeroUnsupportedFontAtlasGlyphs()
    {
        // HardwareTierAdvisor summaries
        foreach (var tier in Enum.GetValues<GraphicsQualityTier>())
        {
            var resolved = HardwareTierAdvisor.Resolve(new HardwareCapabilities(8.0, 4, "Intel UHD Graphics"), tier);
            AssertNoForbiddenGlyphs(resolved.SummaryLabel);
            AssertNoForbiddenGlyphs(resolved.DetectedGpuLabel);
        }

        // ErrorPatternAnalyzer examples + recommendations
        var profile = new ChildProfile { Skills = LiteracyCurriculum.InitialSkills() };
        for (var i = 0; i < 4; i++)
        {
            profile.RecentAnswers.Add(new AnswerRecord
            {
                SkillId = "D.ESPELHADAS",
                ExerciseType = nameof(ExerciseType.MirrorLetters),
                Expected = "B",
                Wrong = ["D"],
                FirstTryCorrect = false,
            });
        }

        var patterns = ErrorPatternAnalyzer.Analyze(profile);
        Assert.NotEmpty(patterns);
        foreach (var p in patterns)
        {
            AssertNoForbiddenGlyphs(p.Pattern);
            AssertNoForbiddenGlyphs(p.Description);
            AssertNoForbiddenGlyphs(p.Recommendation);
            foreach (var ex in p.Examples)
                AssertNoForbiddenGlyphs(ex);
        }

        // Worlds, Stages & Stickers
        foreach (var w in WorldCatalog.All)
        {
            AssertNoForbiddenGlyphs(w.Name);
            AssertNoForbiddenGlyphs(w.Welcome);
            var map = IslandStageCatalog.Get(w.Id);
            foreach (var n in map.Nodes)
            {
                AssertNoForbiddenGlyphs(n.Title);
                AssertNoForbiddenGlyphs(n.Subtitle);
                Assert.DoesNotContain("CVCV", n.Title, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("CCV", n.Title, StringComparison.OrdinalIgnoreCase);
            }
        }

        foreach (var st in StickerCatalog.All)
        {
            AssertNoForbiddenGlyphs(st.Name);
            AssertNoForbiddenGlyphs(st.Fact);
        }
    }

    [Fact]
    public void ExerciseGenerator_PhonemeBlendDoesNotSpoilWord_AndWordLadderDoesNotDuplicateSpeech()
    {
        var rng = new SeededDomainRandom(12345);

        // PhonemeBlend must speak separated chunks only (never spoiling the blended target word at start)
        for (var d = 1; d <= 5; d++)
        {
            var ex = ExerciseGenerator.Generate(new SkillId("W.CVCV"), ExerciseType.PhonemeBlend, d, rng);
            Assert.NotNull(ex.PromptSpeech);
            Assert.DoesNotContain($"... {ex.Focus.ToLowerInvariant()}", ex.PromptSpeech, StringComparison.OrdinalIgnoreCase);
        }

        // WordLadder PromptSpeech must not be identical to Instruction
        for (var d = 1; d <= 5; d++)
        {
            var ex = ExerciseGenerator.Generate(new SkillId("W.CVCV"), ExerciseType.WordLadder, d, rng);
            Assert.NotNull(ex.PromptSpeech);
            Assert.NotEqual(
                ex.Instruction.TrimEnd(':').Trim(),
                ex.PromptSpeech.TrimEnd('.', '?', '!').Trim(),
                StringComparer.OrdinalIgnoreCase);
        }

        // MirrorLetters vowel prompt uses clear pt-BR Lexicon.LetterSpeech ("é", not raw "E")
        var mirror = ExerciseGenerator.Generate(new SkillId("D.ESPELHADAS"), ExerciseType.MirrorLetters, 2, rng, focusItem: "E");
        Assert.NotNull(mirror.PromptSpeech);
        Assert.Contains("é", mirror.PromptSpeech, StringComparison.OrdinalIgnoreCase);
    }

    private static void AssertNoForbiddenGlyphs(string text)
    {
        foreach (var bad in ForbiddenUiGlyphs)
            Assert.DoesNotContain(bad, text);
    }
}
