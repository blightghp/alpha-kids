using AlphaKids.Domain.Art;
using AlphaKids.Domain.Common;
using AlphaKids.Domain.Curriculum;
using AlphaKids.Domain.Exercises;
using LiteracyCurriculum = AlphaKids.Domain.Curriculum.Curriculum;

namespace AlphaKids.Domain.Tests;

public sealed class ExerciseGeneratorTests
{
    private static readonly HashSet<string> MirrorBdPq = ["B", "D", "P", "Q"];
    private static readonly HashSet<string> MirrorNu = ["N", "U"];
    private static readonly HashSet<string> MirrorMw = ["M", "W"];

    [Fact]
    public void Generate_AllCurriculumSkillsAcrossAllDifficulties_NeverFailsAndSatisfiesContracts()
    {
        var rng = new SeededDomainRandom(12345);

        foreach (var def in LiteracyCurriculum.All)
        {
            for (int difficulty = 1; difficulty <= 5; difficulty++)
            {
                var ex = ExerciseGenerator.Generate(def.Id, null, difficulty, rng);
                AssertValidExerciseContract(ex, difficulty);
            }
        }
    }

    [Fact]
    public void Generate_AllSixteenExerciseTypes_AcrossAllDifficulties_ObeyTypeContracts()
    {
        var rng = new SeededDomainRandom(777);
        var sampleSkillForType = new Dictionary<ExerciseType, SkillId>
        {
            [ExerciseType.LetterSound] = new("L.M"),
            [ExerciseType.SyllableHunt] = new("S.B"),
            [ExerciseType.WordBuild] = new("W.CVCV"),
            [ExerciseType.Rhyme] = new("PA.RIMA"),
            [ExerciseType.SyllableCount] = new("PA.SILABAS"),
            [ExerciseType.MirrorLetters] = new("D.ESPELHADAS"),
            [ExerciseType.WordListen] = new("D.SURDAS_SONORAS"),
            [ExerciseType.WordRead] = new("W.CVCVCV"),
            [ExerciseType.SentenceRead] = new("F.COMPREENSAO"),
            [ExerciseType.LetterTrace] = new("L.A"),
            [ExerciseType.PhonemeBlend] = new("PA.SONS"),
            [ExerciseType.SyllableCloze] = new("S.B"),
            [ExerciseType.MemoryMatch] = new("W.CVCV"),
            [ExerciseType.RiddleRead] = new("F.COMPREENSAO"),
            [ExerciseType.SentenceBuild] = new("F.FRASES"),
            [ExerciseType.WordLadder] = new("D.SURDAS_SONORAS"),
        };

        Assert.Equal(Enum.GetValues<ExerciseType>().Length, sampleSkillForType.Count);

        foreach (var (type, skill) in sampleSkillForType)
        {
            for (int dif = 1; dif <= 5; dif++)
            {
                var ex = ExerciseGenerator.Generate(skill, type, dif, rng);
                Assert.Equal(type, ex.Type);
                AssertValidExerciseContract(ex, dif);
            }
        }
    }

    [Fact]
    public void Generate_IsDeterministic_GivenSameSeed()
    {
        var ex1 = ExerciseGenerator.Generate(new SkillId("W.CVCV"), ExerciseType.WordBuild, 3, new SeededDomainRandom(42));
        var ex2 = ExerciseGenerator.Generate(new SkillId("W.CVCV"), ExerciseType.WordBuild, 3, new SeededDomainRandom(42));

        Assert.Equal(ex1.Id, ex2.Id);
        Assert.Equal(ex1.Focus, ex2.Focus);
        Assert.Equal(ex1.PromptSpeech, ex2.PromptSpeech);
        Assert.Equal(ex1.TargetSequence, ex2.TargetSequence);
        Assert.Equal(ex1.Options, ex2.Options);
    }

    [Fact]
    public void Generate_LetterSound_NeverPlacesMirrorLettersTogetherAtDifficulty1And2()
    {
        string[] mirrorLetters = ["B", "D", "P", "N", "U", "M"];

        foreach (var letter in mirrorLetters)
        {
            for (int dif = 1; dif <= 2; dif++)
            {
                for (int seed = 1; seed <= 25; seed++)
                {
                    var ex = ExerciseGenerator.Generate(SkillId.Letter(letter), ExerciseType.LetterSound, dif, new SeededDomainRandom(seed));
                    var texts = ex.Options.Select(o => o.Text).ToList();

                    Assert.InRange(texts.Count(t => MirrorBdPq.Contains(t)), 0, 1);
                    Assert.InRange(texts.Count(t => MirrorNu.Contains(t)), 0, 1);
                    Assert.InRange(texts.Count(t => MirrorMw.Contains(t)), 0, 1);
                }
            }
        }
    }

    [Fact]
    public void Generate_LetterSound_ShowsImageUpToDif3AndHidesAtDif4And5()
    {
        for (int dif = 1; dif <= 3; dif++)
        {
            var ex = ExerciseGenerator.Generate(SkillId.Letter("M"), ExerciseType.LetterSound, dif, new SeededDomainRandom(dif));
            Assert.Equal("macaco", ex.ImageKey);
        }

        for (int dif = 4; dif <= 5; dif++)
        {
            var ex = ExerciseGenerator.Generate(SkillId.Letter("M"), ExerciseType.LetterSound, dif, new SeededDomainRandom(dif));
            Assert.Null(ex.ImageKey);
        }
    }

    [Fact]
    public void Generate_WordBuild_PreservesRepeatedSyllableMultiplicityAndDistractors()
    {
        var ex = ExerciseGenerator.Generate(new SkillId("W.CVCVCV"), ExerciseType.WordBuild, 2, new SeededDomainRandom(99), "BANANA");

        Assert.Equal("BANANA", ex.Focus);
        Assert.Equal(["BA", "NA", "NA"], ex.TargetSequence);
        Assert.Single(ex.Options, o => o.IsCorrect && o.Text == "BA");
        Assert.Equal(2, ex.Options.Count(o => o.IsCorrect && o.Text == "NA"));
        Assert.InRange(ex.Options.Count(o => !o.IsCorrect), 1, 3);
        Assert.All(ex.Options.Where(o => !o.IsCorrect), d => Assert.DoesNotContain(d.Text, ex.TargetSequence));
    }

    [Fact]
    public void Generate_Rhyme_InitialSoundMode_UsesInitialSoundInstruction()
    {
        var ex = ExerciseGenerator.Generate(new SkillId("PA.SOM_INICIAL"), ExerciseType.Rhyme, 2, new SeededDomainRandom(10));

        Assert.Contains("mesmo som", ex.Instruction);
        Assert.Single(ex.CorrectOptions);
        Assert.All(ex.Options, o => Assert.False(string.IsNullOrWhiteSpace(o.Speech)));
    }

    [Fact]
    public void Generate_Rhyme_RhymeMode_PicksTrueRhymingMate()
    {
        var ex = ExerciseGenerator.Generate(new SkillId("PA.RIMA"), ExerciseType.Rhyme, 2, new SeededDomainRandom(11), "BOLA");

        Assert.Equal("BOLA", ex.PromptText);
        var correct = Assert.Single(ex.CorrectOptions);
        var refEntry = Lexicon.FindWord("BOLA")!;
        var correctEntry = Lexicon.FindWord(correct.Text)!;
        Assert.Equal(refEntry.RhymeGroup, correctEntry.RhymeGroup);
    }

    [Fact]
    public void Generate_SyllableCount_OptionsMatchSyllableCount()
    {
        var ex = ExerciseGenerator.Generate(new SkillId("PA.SILABAS"), ExerciseType.SyllableCount, 5, new SeededDomainRandom(17), "HIPOPÓTAMO");

        Assert.Equal(5, ex.TargetSequence.Count);
        var correct = Assert.Single(ex.CorrectOptions);
        Assert.Equal("5", correct.Text);
        Assert.Equal(5, ex.Options.Count);
    }

    [Theory]
    [InlineData(1, 8)]
    [InlineData(2, 8)]
    [InlineData(3, 12)]
    [InlineData(4, 12)]
    [InlineData(5, 16)]
    public void Generate_MirrorLetters_ScalesGridSizeAndHas2To5Targets(int difficulty, int expectedGridSize)
    {
        var ex = ExerciseGenerator.Generate(new SkillId("D.ESPELHADAS"), ExerciseType.MirrorLetters, difficulty, new SeededDomainRandom(difficulty + 50));

        Assert.Equal(expectedGridSize, ex.Options.Count);
        int correctCount = ex.Options.Count(o => o.IsCorrect);
        Assert.InRange(correctCount, 2, 5);
        Assert.All(ex.CorrectOptions, o => Assert.Equal(ex.PromptText, o.Text));
        Assert.All(ex.Options.Where(o => !o.IsCorrect), o => Assert.NotEqual(ex.PromptText, o.Text));
    }

    [Fact]
    public void Generate_WordListen_SurdasSonoras_AlwaysIncludesMinimalPairDistractor()
    {
        for (int seed = 1; seed <= 20; seed++)
        {
            var ex = ExerciseGenerator.Generate(new SkillId("D.SURDAS_SONORAS"), ExerciseType.WordListen, 3, new SeededDomainRandom(seed));
            var correct = Assert.Single(ex.CorrectOptions);
            var partners = Lexicon.MinimalPairs
                .Where(p => p.Voiceless == correct.Text || p.Voiced == correct.Text)
                .Select(p => p.Voiceless == correct.Text ? p.Voiced : p.Voiceless)
                .ToHashSet(StringComparer.Ordinal);
            Assert.NotEmpty(partners);
            Assert.Contains(ex.Options, o => !o.IsCorrect && partners.Contains(o.Text));
        }
    }

    [Fact]
    public void Generate_WordRead_AllOptionsHaveValidArtKeysImageKey_EvenForDigraphWithoutPictures()
    {
        var ex = ExerciseGenerator.Generate(new SkillId("G.SS"), ExerciseType.WordRead, 3, new SeededDomainRandom(88));

        Assert.InRange(ex.Options.Count, 2, 4);
        Assert.Single(ex.CorrectOptions);
        Assert.All(ex.Options, o =>
        {
            Assert.NotNull(o.ImageKey);
            Assert.True(ArtKeys.IsWordPicture(o.ImageKey));
        });
    }

    [Fact]
    public void Generate_LetterTrace_HasEmptyOptionsAndSingleTargetSequence()
    {
        var ex = ExerciseGenerator.Generate(SkillId.Letter("A"), ExerciseType.LetterTrace, 1, new SeededDomainRandom(5));

        Assert.Empty(ex.Options);
        Assert.Equal(["A"], ex.TargetSequence);
        Assert.Equal("A", ex.PromptText);
        Assert.Equal("abacaxi", ex.ImageKey);
        Assert.Equal("A de abacaxi", ex.PromptSpeech);
    }

    private static void AssertValidExerciseContract(Exercise ex, int difficulty)
    {
        Assert.Equal(difficulty, ex.Difficulty);
        Assert.False(string.IsNullOrWhiteSpace(ex.Instruction));
        Assert.False(string.IsNullOrWhiteSpace(ex.Focus));

        if (ex.ImageKey is not null)
            Assert.True(ArtKeys.IsWordPicture(ex.ImageKey), $"Invalid exercise ImageKey '{ex.ImageKey}'.");

        var optionIds = ex.Options.Select(o => o.Id).ToList();
        Assert.Equal(optionIds.Count, optionIds.Distinct(StringComparer.Ordinal).Count());

        Assert.All(ex.Options, o =>
        {
            Assert.False(string.IsNullOrWhiteSpace(o.Id));
            Assert.False(string.IsNullOrWhiteSpace(o.Text));
            if (o.ImageKey is not null)
                Assert.True(ArtKeys.IsWordPicture(o.ImageKey), $"Invalid option ImageKey '{o.ImageKey}'.");
        });

        switch (ex.Type)
        {
            case ExerciseType.LetterSound:
                Assert.InRange(ex.Options.Count, 2, 5);
                Assert.Single(ex.CorrectOptions);
                Assert.Equal(ex.Options.Count, ex.Options.Select(o => o.Text).Distinct().Count());
                Assert.False(string.IsNullOrWhiteSpace(ex.PromptSpeech));
                break;

            case ExerciseType.SyllableHunt:
                Assert.InRange(ex.Options.Count, 2, 6);
                Assert.Single(ex.CorrectOptions);
                Assert.Equal(ex.Options.Count, ex.Options.Select(o => o.Text).Distinct().Count());
                Assert.False(string.IsNullOrWhiteSpace(ex.PromptSpeech));
                break;

            case ExerciseType.WordBuild:
                Assert.NotEmpty(ex.TargetSequence);
                Assert.Equal(
                    ex.TargetSequence.OrderBy(s => s, StringComparer.Ordinal),
                    ex.Options.Where(o => o.IsCorrect).Select(o => o.Text).OrderBy(s => s, StringComparer.Ordinal));
                Assert.InRange(ex.Options.Count(o => !o.IsCorrect), 1, 3);
                Assert.Equal(difficulty <= 3, ex.ShowSyllableColors);
                break;

            case ExerciseType.Rhyme:
                Assert.InRange(ex.Options.Count, 2, 4);
                Assert.Single(ex.CorrectOptions);
                Assert.All(ex.Options, o => Assert.False(string.IsNullOrWhiteSpace(o.Speech)));
                break;

            case ExerciseType.SyllableCount:
                Assert.NotEmpty(ex.TargetSequence);
                Assert.InRange(ex.Options.Count, 4, 5);
                var countOpt = Assert.Single(ex.CorrectOptions);
                Assert.Equal(ex.TargetSequence.Count.ToString(), countOpt.Text);
                break;

            case ExerciseType.MirrorLetters:
                Assert.InRange(ex.Options.Count, 8, 16);
                Assert.InRange(ex.Options.Count(o => o.IsCorrect), 2, 5);
                Assert.False(string.IsNullOrWhiteSpace(ex.PromptText));
                break;

            case ExerciseType.WordListen:
                Assert.InRange(ex.Options.Count, 2, 5);
                Assert.Single(ex.CorrectOptions);
                Assert.Equal(ex.Options.Count, ex.Options.Select(o => o.Text).Distinct().Count());
                Assert.False(string.IsNullOrWhiteSpace(ex.PromptSpeech));
                break;

            case ExerciseType.WordRead:
                Assert.InRange(ex.Options.Count, 2, 4);
                Assert.Single(ex.CorrectOptions);
                Assert.False(string.IsNullOrWhiteSpace(ex.PromptText));
                Assert.NotEmpty(ex.PromptSyllables);
                Assert.All(ex.Options, o =>
                {
                    Assert.NotNull(o.ImageKey);
                    Assert.True(ArtKeys.IsWordPicture(o.ImageKey));
                });
                break;

            case ExerciseType.SentenceRead:
                Assert.InRange(ex.Options.Count, 2, 4);
                Assert.Single(ex.CorrectOptions);
                Assert.False(string.IsNullOrWhiteSpace(ex.PromptText));
                Assert.False(string.IsNullOrWhiteSpace(ex.Question));
                break;

            case ExerciseType.LetterTrace:
                Assert.Empty(ex.Options);
                Assert.Single(ex.TargetSequence);
                Assert.False(string.IsNullOrWhiteSpace(ex.PromptText));
                break;

            case ExerciseType.PhonemeBlend:
                Assert.InRange(ex.Options.Count, 3, 4);
                Assert.Single(ex.CorrectOptions);
                Assert.NotEmpty(ex.TargetSequence);
                Assert.False(string.IsNullOrWhiteSpace(ex.PromptSpeech));
                Assert.All(ex.Options, o =>
                {
                    Assert.NotNull(o.ImageKey);
                    Assert.True(ArtKeys.IsWordPicture(o.ImageKey));
                });
                break;

            case ExerciseType.SyllableCloze:
                Assert.InRange(ex.Options.Count, 3, 4);
                Assert.Single(ex.CorrectOptions);
                Assert.Equal(2, ex.TargetSequence.Count);
                Assert.True(ex.PromptSyllables.Count >= 2);
                Assert.Contains("___", ex.PromptText ?? string.Empty);
                break;

            case ExerciseType.MemoryMatch:
                Assert.True(ex.Options.Count is 6 or 8);
                Assert.Equal(ex.Options.Count / 2, ex.TargetSequence.Count);
                Assert.Equal(ex.Options.Count / 2, ex.Options.Count(o => o.ImageKey is null));
                Assert.Equal(ex.Options.Count / 2, ex.Options.Count(o => o.ImageKey is not null));
                break;

            case ExerciseType.RiddleRead:
                Assert.InRange(ex.Options.Count, 3, 4);
                Assert.Single(ex.CorrectOptions);
                Assert.False(string.IsNullOrWhiteSpace(ex.PromptText));
                Assert.False(string.IsNullOrWhiteSpace(ex.Question));
                Assert.All(ex.Options, o =>
                {
                    Assert.NotNull(o.ImageKey);
                    Assert.True(ArtKeys.IsWordPicture(o.ImageKey));
                });
                break;

            case ExerciseType.SentenceBuild:
                Assert.NotEmpty(ex.TargetSequence);
                Assert.True(ex.Options.Count >= ex.TargetSequence.Count);
                Assert.Equal(ex.TargetSequence.Count, ex.Options.Count(o => o.IsCorrect));
                break;

            case ExerciseType.WordLadder:
                Assert.InRange(ex.Options.Count, 3, 5);
                Assert.Single(ex.CorrectOptions);
                Assert.Equal(4, ex.TargetSequence.Count);
                Assert.False(string.IsNullOrWhiteSpace(ex.PromptText));
                Assert.False(string.IsNullOrWhiteSpace(ex.Question));
                break;
        }
    }
}
