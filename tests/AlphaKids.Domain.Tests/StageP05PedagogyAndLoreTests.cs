using AlphaKids.Domain.Adaptive;
using AlphaKids.Domain.Art;
using AlphaKids.Domain.Common;
using AlphaKids.Domain.Curriculum;
using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Worlds;
using Xunit;

namespace AlphaKids.Domain.Tests;

public sealed class StageP05PedagogyAndLoreTests
{
    [Fact]
    public void SentenceBank_Has150CuratedProofreadSentencesWithValidArtKeys()
    {
        Assert.Equal(150, SentenceBank.All.Count);
        Assert.Equal(75, SentenceBank.Simple.Count);
        Assert.Equal(75, SentenceBank.Comprehension.Count);

        var seenSentences = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in SentenceBank.All)
        {
            Assert.True(seenSentences.Add(entry.Sentence), $"Duplicate sentence found: {entry.Sentence}");
            Assert.EndsWith(".", entry.Sentence);
            Assert.EndsWith("?", entry.Question);
            Assert.False(string.IsNullOrWhiteSpace(entry.CorrectAnswer));
            Assert.True(entry.Distractors.Count >= 3);

            if (entry.CorrectImageKey is not null)
                Assert.True(ArtKeys.IsWordPicture(entry.CorrectImageKey), $"Invalid image key '{entry.CorrectImageKey}' in '{entry.Sentence}'");

            foreach (var (text, img) in entry.Distractors)
            {
                Assert.False(string.IsNullOrWhiteSpace(text));
                Assert.NotEqual(entry.CorrectAnswer, text, StringComparer.OrdinalIgnoreCase);
                if (img is not null)
                    Assert.True(ArtKeys.IsWordPicture(img), $"Invalid distractor image key '{img}' in '{entry.Sentence}'");
            }
        }
    }

    [Theory]
    [InlineData("ch", 12)]
    [InlineData("lh", 12)]
    [InlineData("nh", 12)]
    [InlineData("rr", 12)]
    [InlineData("ss", 11)]
    [InlineData("qu_gu", 12)]
    public void Lexicon_HasRichCuratedCoverageForAllDigraphs(string tag, int minExpected)
    {
        var words = Lexicon.ByTag(tag);
        Assert.True(words.Count >= minExpected, $"Digraph '{tag}' expected >= {minExpected} words, got {words.Count}.");
        foreach (var w in words)
        {
            var joined = string.Concat(w.Syllables);
            Assert.Equal(w.Word, joined);
        }
    }

    [Fact]
    public void ExercisePresentationProfile_WithdrawsPictureSupportGraduallyWithDifficulty()
    {
        var easy = ExercisePresentationProfile.Resolve(new SkillId("F.COMPREENSAO"), 1);
        Assert.Equal(PictureScaffoldingMode.FullSupport, easy.PictureMode);
        Assert.True(easy.ShowSyllableColors);
        Assert.False(easy.FadeSentenceOptionPictures);

        var mid = ExercisePresentationProfile.Resolve(new SkillId("F.COMPREENSAO"), 4);
        Assert.Equal(PictureScaffoldingMode.HintOnly, mid.PictureMode);
        Assert.True(mid.FadeSentenceOptionPictures);

        var auto = ExercisePresentationProfile.Resolve(new SkillId("F.COMPREENSAO"), 5);
        Assert.Equal(PictureScaffoldingMode.AutonomousText, auto.PictureMode);
        Assert.False(auto.ShowSyllableColors);
        Assert.True(auto.FadeSentenceOptionPictures);

        var ex = ExerciseGenerator.Generate(new SkillId("F.COMPREENSAO"), ExerciseType.SentenceRead, 5, new SeededDomainRandom(42));
        Assert.Equal(PictureScaffoldingMode.AutonomousText, ex.Presentation.PictureMode);
        Assert.All(ex.Options, o => Assert.Null(o.ImageKey));
    }

    [Fact]
    public void ErrorPatternAnalyzerV2_WeightedPhonologicalEditDistancePrioritizesClinicalPairs()
    {
        var mirror = ErrorPatternAnalyzer.ComputePhonologicalEditDistance("BOLA", "DOLA");
        var voicing = ErrorPatternAnalyzer.ComputePhonologicalEditDistance("PATO", "BATO");
        var digraphRr = ErrorPatternAnalyzer.ComputePhonologicalEditDistance("CARRO", "CARO");
        var digraphCh = ErrorPatternAnalyzer.ComputePhonologicalEditDistance("CHAVE", "XAVE");
        var vowel = ErrorPatternAnalyzer.ComputePhonologicalEditDistance("PELO", "PILO");
        var unrelated = ErrorPatternAnalyzer.ComputePhonologicalEditDistance("CASA", "MOTO");

        Assert.Equal(0.25, mirror, 3);
        Assert.Equal(0.30, voicing, 3);
        Assert.Equal(0.35, digraphRr, 3);
        Assert.Equal(0.35, digraphCh, 3);
        Assert.Equal(0.40, vowel, 3);
        Assert.True(unrelated >= 3.0);
        Assert.Equal(0.0, ErrorPatternAnalyzer.ComputePhonologicalEditDistance("FOGUEIRA", "fogueira"));
    }

    [Fact]
    public void BossLoreCatalog_AndExpeditionJournalStickers_CoverAll5Islands()
    {
        Assert.Equal(5, BossLoreCatalog.All.Count);
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var w = 1; w <= 5; w++)
        {
            var v = BossLoreCatalog.GetForWorld(w);
            Assert.Equal(w, v.WorldId);
            Assert.True(keys.Add(v.VillainKey));
            Assert.False(string.IsNullOrWhiteSpace(v.VillainName));
            Assert.False(string.IsNullOrWhiteSpace(v.IntroBanner));
            Assert.False(string.IsNullOrWhiteSpace(v.IntroSpeech));
            Assert.False(string.IsNullOrWhiteSpace(v.VictoryRetreatLine));
        }

        Assert.Equal(24, StickerCatalog.All.Count);
        foreach (var s in StickerCatalog.All)
        {
            Assert.InRange(s.IslandNumber, 1, 5);
            Assert.False(string.IsNullOrWhiteSpace(s.FieldNote));
        }
    }
}
