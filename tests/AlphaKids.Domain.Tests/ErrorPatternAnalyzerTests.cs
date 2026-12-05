using AlphaKids.Domain.Adaptive;
using AlphaKids.Domain.Common;
using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Progress;

namespace AlphaKids.Domain.Tests;

public sealed class ErrorPatternAnalyzerTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Record_CapsStoredAnswersAt60()
    {
        var profile = new ChildProfile();
        var ex = ExerciseGenerator.Generate(new SkillId("L.A"), ExerciseType.LetterSound, 1, new SeededDomainRandom(1));
        var result = new ExerciseResult(ex, 0, false, false, [], TimeSpan.FromSeconds(2));

        for (int i = 0; i < 80; i++)
            ErrorPatternAnalyzer.Record(profile, result, Now.AddSeconds(i));

        Assert.Equal(ErrorPatternAnalyzer.MaxStoredAnswers, profile.RecentAnswers.Count);
    }

    [Fact]
    public void Analyze_DetectsEspelhamentoForB_DAndP_Q()
    {
        var profile = new ChildProfile();
        AddError(profile, "D.ESPELHADAS", nameof(ExerciseType.MirrorLetters), "B", "D");
        AddError(profile, "D.ESPELHADAS", nameof(ExerciseType.MirrorLetters), "P", "Q");
        AddError(profile, "L.D", nameof(ExerciseType.LetterSound), "D", "B");

        var patterns = ErrorPatternAnalyzer.Analyze(profile);

        var mirror = Assert.Single(patterns);
        Assert.Equal(ErrorPatternAnalyzer.PatternMirror, mirror.Pattern);
        Assert.Equal(3, mirror.Occurrences);
        Assert.Equal(new SkillId("D.ESPELHADAS"), mirror.RemediationSkill);
        Assert.NotEmpty(mirror.Examples);
    }

    [Fact]
    public void Analyze_DetectsSurdaSonoraForP_B_F_V_T_D()
    {
        var profile = new ChildProfile();
        AddError(profile, "D.SURDAS_SONORAS", nameof(ExerciseType.WordListen), "PATO", "BATO");
        AddError(profile, "D.SURDAS_SONORAS", nameof(ExerciseType.WordListen), "FACA", "VACA");
        AddError(profile, "D.SURDAS_SONORAS", nameof(ExerciseType.WordListen), "TELA", "DELA");

        var patterns = ErrorPatternAnalyzer.Analyze(profile);

        var voicing = Assert.Single(patterns);
        Assert.Equal(ErrorPatternAnalyzer.PatternVoicing, voicing.Pattern);
        Assert.Equal(3, voicing.Occurrences);
        Assert.Equal(new SkillId("D.SURDAS_SONORAS"), voicing.RemediationSkill);
    }

    [Fact]
    public void Analyze_DetectsVogaisForE_IAndO_U()
    {
        var profile = new ChildProfile();
        AddError(profile, "L.E", nameof(ExerciseType.LetterSound), "E", "I");
        AddError(profile, "L.O", nameof(ExerciseType.LetterSound), "O", "U");
        AddError(profile, "S.B", nameof(ExerciseType.SyllableHunt), "BE", "BI");

        var patterns = ErrorPatternAnalyzer.Analyze(profile);

        var vowels = Assert.Single(patterns);
        Assert.Equal(ErrorPatternAnalyzer.PatternVowels, vowels.Pattern);
        Assert.Equal(3, vowels.Occurrences);
    }

    [Fact]
    public void Analyze_DetectsOrdemSilabasInWordBuild()
    {
        var profile = new ChildProfile();
        AddError(profile, "W.CVCV", nameof(ExerciseType.WordBuild), "BOLA", "LA");
        AddError(profile, "W.CVCV", nameof(ExerciseType.WordBuild), "SAPO", "PO");
        AddError(profile, "W.CVCVCV", nameof(ExerciseType.WordBuild), "MACACO", "CO");

        var patterns = ErrorPatternAnalyzer.Analyze(profile);

        var order = Assert.Single(patterns);
        Assert.Equal(ErrorPatternAnalyzer.PatternSyllableOrder, order.Pattern);
        Assert.Equal(3, order.Occurrences);
        Assert.Equal(new SkillId("W.CVCV"), order.RemediationSkill);
    }

    [Fact]
    public void Analyze_DetectsDigrafosConfusions()
    {
        var profile = new ChildProfile();
        AddError(profile, "G.CH", nameof(ExerciseType.WordListen), "CHUVA", "XUVA");
        AddError(profile, "G.RR", nameof(ExerciseType.WordListen), "CARRO", "CARO");
        AddError(profile, "G.LH", nameof(ExerciseType.WordListen), "MILHO", "MILIO");

        var patterns = ErrorPatternAnalyzer.Analyze(profile);

        var digraphs = Assert.Single(patterns);
        Assert.Equal(ErrorPatternAnalyzer.PatternDigraphs, digraphs.Pattern);
        Assert.Equal(3, digraphs.Occurrences);
    }

    [Fact]
    public void Analyze_DoesNotFlagBelowMinOccurrencesThreshold()
    {
        var profile = new ChildProfile();
        AddError(profile, "D.ESPELHADAS", nameof(ExerciseType.MirrorLetters), "B", "D");
        AddError(profile, "D.ESPELHADAS", nameof(ExerciseType.MirrorLetters), "P", "Q");

        var patterns = ErrorPatternAnalyzer.Analyze(profile);

        Assert.Empty(patterns);
    }

    [Fact]
    public void Analyze_DoesNotFlagBelow30PercentErrorShare()
    {
        var profile = new ChildProfile();
        // 3 mirror errors out of 12 total errors = 25% (< 30%)
        AddError(profile, "D.ESPELHADAS", nameof(ExerciseType.MirrorLetters), "B", "D");
        AddError(profile, "D.ESPELHADAS", nameof(ExerciseType.MirrorLetters), "P", "Q");
        AddError(profile, "D.ESPELHADAS", nameof(ExerciseType.MirrorLetters), "N", "U");

        for (int i = 0; i < 9; i++)
            AddError(profile, "W.CVCV", nameof(ExerciseType.WordRead), "BOLA", "GATO");

        var patterns = ErrorPatternAnalyzer.Analyze(profile);

        Assert.DoesNotContain(patterns, p => p.Pattern == ErrorPatternAnalyzer.PatternMirror);
    }

    [Fact]
    public void Analyze_OnlyConsidersLast30Answers()
    {
        var profile = new ChildProfile();
        // 4 mirror errors pushed out of the 30-answer analysis window
        for (int i = 0; i < 4; i++)
            AddError(profile, "D.ESPELHADAS", nameof(ExerciseType.MirrorLetters), "B", "D");

        for (int i = 0; i < 30; i++)
        {
            profile.RecentAnswers.Add(new AnswerRecord
            {
                At = Now.AddMinutes(i + 5),
                SkillId = "L.A",
                ExerciseType = nameof(ExerciseType.LetterSound),
                Expected = "A",
                Wrong = [],
                FirstTryCorrect = true,
                Seconds = 2,
            });
        }

        var patterns = ErrorPatternAnalyzer.Analyze(profile);

        Assert.Empty(patterns);
    }

    private static void AddError(ChildProfile profile, string skillId, string exerciseType, string expected, string wrong)
    {
        profile.RecentAnswers.Add(new AnswerRecord
        {
            At = Now,
            SkillId = skillId,
            ExerciseType = exerciseType,
            Expected = expected,
            Wrong = [wrong],
            FirstTryCorrect = false,
            Seconds = 4,
        });
    }
}
