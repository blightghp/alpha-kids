using AlphaKids.Domain.Adaptive;
using AlphaKids.Domain.Art;
using AlphaKids.Domain.Common;
using AlphaKids.Domain.Curriculum;
using AlphaKids.Domain.Worlds;
using LiteracyCurriculum = AlphaKids.Domain.Curriculum.Curriculum;

namespace AlphaKids.Domain.Tests;

public sealed class CurriculumTests
{
    [Fact]
    public void Curriculum_MatchesEverySkillInWorldCatalog()
    {
        var worldSkills = WorldCatalog.All.SelectMany(w => w.Skills).ToList();
        var curriculumSkills = LiteracyCurriculum.All.Select(s => s.Id).ToList();

        Assert.Equal(worldSkills.Count, curriculumSkills.Count);
        Assert.All(worldSkills, skill =>
        {
            var def = LiteracyCurriculum.TryGet(skill.Value);
            Assert.NotNull(def);
            var world = WorldCatalog.ForSkill(skill);
            Assert.NotNull(world);
            Assert.Equal(world.Id, def.WorldId);
        });
    }

    [Fact]
    public void Curriculum_HasNoDuplicateSkillIds()
    {
        var distinct = LiteracyCurriculum.All.Select(s => s.Id.Value).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        Assert.Equal(LiteracyCurriculum.All.Count, distinct.Count);
    }

    [Fact]
    public void Curriculum_AllPrerequisitesExistInCurriculum()
    {
        var knownIds = new HashSet<string>(LiteracyCurriculum.All.Select(s => s.Id.Value), StringComparer.OrdinalIgnoreCase);

        Assert.All(LiteracyCurriculum.All, def =>
        {
            Assert.All(def.Prerequisites, prereq => Assert.Contains(prereq.Value, knownIds));
            Assert.NotEmpty(def.ExerciseTypes);
            Assert.False(string.IsNullOrWhiteSpace(def.Name));
        });
    }

    [Fact]
    public void Curriculum_PrerequisitesAreAcyclic()
    {
        // 0 = unvisited, 1 = visiting, 2 = visited
        var state = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        bool HasCycle(string skillId)
        {
            if (state.TryGetValue(skillId, out int s))
            {
                if (s == 1) return true;
                if (s == 2) return false;
            }

            state[skillId] = 1;
            var def = LiteracyCurriculum.Get(new SkillId(skillId));
            foreach (var prereq in def.Prerequisites)
            {
                if (HasCycle(prereq.Value))
                    return true;
            }

            state[skillId] = 2;
            return false;
        }

        Assert.All(LiteracyCurriculum.All, def => Assert.False(HasCycle(def.Id.Value)));
    }

    [Fact]
    public void Curriculum_InitialSkills_PopulatesAllSkillsWithInitialPrior()
    {
        var skills = LiteracyCurriculum.InitialSkills();

        Assert.Equal(LiteracyCurriculum.All.Count, skills.Count);
        Assert.All(skills.Values, st =>
        {
            Assert.Equal(KnowledgeTracer.InitialPKnown, st.PKnown);
            Assert.Equal(1, st.Difficulty);
            Assert.False(st.Mastered);
        });
    }

    [Fact]
    public void Curriculum_ArePrerequisitesMet_ReflectsMasteryState()
    {
        var skills = LiteracyCurriculum.InitialSkills();

        Assert.True(LiteracyCurriculum.ArePrerequisitesMet(new SkillId("L.A"), skills));
        Assert.False(LiteracyCurriculum.ArePrerequisitesMet(new SkillId("L.E"), skills));

        skills["L.A"].Mastered = true;
        Assert.True(LiteracyCurriculum.ArePrerequisitesMet(new SkillId("L.E"), skills));
    }

    [Fact]
    public void Lexicon_HasAtLeast150UniqueAuthenticWords()
    {
        Assert.InRange(Lexicon.Words.Count, 150, 1000);
        var unique = Lexicon.Words.Select(w => w.Word).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        Assert.Equal(Lexicon.Words.Count, unique.Count);
    }

    [Fact]
    public void Lexicon_AllWordsAreUppercaseAndSyllablesConcatToExactWord()
    {
        Assert.All(Lexicon.Words, entry =>
        {
            Assert.Equal(entry.Word.ToUpperInvariant(), entry.Word);
            Assert.NotEmpty(entry.Syllables);
            Assert.All(entry.Syllables, syl => Assert.Equal(syl.ToUpperInvariant(), syl));
            Assert.Equal(entry.Word, string.Concat(entry.Syllables));
            Assert.NotEmpty(entry.Tags);
        });
    }

    [Fact]
    public void Lexicon_CoversAll52ArtKeysWords()
    {
        var lexiconKeys = new HashSet<string>(
            Lexicon.Words.Where(w => w.ImageKey is not null).Select(w => w.ImageKey!),
            StringComparer.Ordinal);

        Assert.Equal(52, ArtKeys.Words.Count);
        Assert.All(ArtKeys.Words, artKey => Assert.Contains(artKey, lexiconKeys));
    }

    [Fact]
    public void Lexicon_EveryImageKeyIsValidInArtKeys()
    {
        Assert.All(Lexicon.Words, entry =>
        {
            if (entry.ImageKey is not null)
                Assert.True(ArtKeys.IsWordPicture(entry.ImageKey), $"Invalid ImageKey '{entry.ImageKey}' on word '{entry.Word}'.");
        });
    }

    [Fact]
    public void Lexicon_EveryRhymeGroupHasAtLeastThreeWords()
    {
        var groups = Lexicon.Words
            .Where(w => !string.IsNullOrWhiteSpace(w.RhymeGroup))
            .GroupBy(w => w.RhymeGroup!, StringComparer.OrdinalIgnoreCase)
            .ToList();

        Assert.NotEmpty(groups);
        Assert.All(groups, g => Assert.InRange(g.Count(), 3, 100));
    }

    [Fact]
    public void Lexicon_AllLetterCuesMatchArtKeysAndSyllableFamiliesCoverAll17Consonants()
    {
        Assert.Equal(22, Lexicon.LetterCues.Count);
        Assert.All(Lexicon.LetterCues, cue =>
        {
            Assert.True(ArtKeys.IsWordPicture(cue.ImageKey), $"Invalid ImageKey '{cue.ImageKey}' on letter '{cue.Letter}'.");
            Assert.False(string.IsNullOrWhiteSpace(cue.SpokenCue));
        });

        Assert.Equal(17, Lexicon.Consonants.Count);
        Assert.All(Lexicon.Consonants, c =>
        {
            Assert.True(Lexicon.SyllableFamilies.TryGetValue(c, out var fam));
            Assert.NotNull(fam);
            int expectedCount = c is "C" or "G" ? 3 : 5;
            Assert.Equal(expectedCount, fam.Count);
        });
    }

    [Fact]
    public void Lexicon_AllMinimalPairsExistInWords()
    {
        Assert.NotEmpty(Lexicon.MinimalPairs);
        Assert.All(Lexicon.MinimalPairs, pair =>
        {
            Assert.NotNull(Lexicon.FindWord(pair.Voiceless));
            Assert.NotNull(Lexicon.FindWord(pair.Voiced));
            Assert.NotEqual(pair.Voiceless, pair.Voiced);
        });
    }

    [Fact]
    public void SentenceBank_HasAtLeast24SentencesWithValidArtKeysAndUniqueDistractors()
    {
        Assert.InRange(SentenceBank.All.Count, 24, 200);
        Assert.NotEmpty(SentenceBank.Simple);
        Assert.NotEmpty(SentenceBank.Comprehension);

        Assert.All(SentenceBank.All, entry =>
        {
            Assert.False(string.IsNullOrWhiteSpace(entry.Sentence));
            Assert.False(string.IsNullOrWhiteSpace(entry.Question));
            Assert.False(string.IsNullOrWhiteSpace(entry.CorrectAnswer));
            if (entry.CorrectImageKey is not null)
                Assert.True(ArtKeys.IsWordPicture(entry.CorrectImageKey));

            Assert.Equal(3, entry.Distractors.Count);
            var texts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { entry.CorrectAnswer };
            foreach (var (text, img) in entry.Distractors)
            {
                Assert.True(texts.Add(text), $"Duplicate distractor '{text}' in sentence '{entry.Sentence}'.");
                if (img is not null)
                    Assert.True(ArtKeys.IsWordPicture(img), $"Invalid distractor ImageKey '{img}'.");
            }
        });
    }
}
