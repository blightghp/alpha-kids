using AlphaKids.Domain.Curriculum;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Worlds;

namespace AlphaKids.Domain.Adaptive;

/// <summary>
/// Derives the child's reading level (0..5, never demoting) and unlocked worlds from curriculum mastery.
/// </summary>
public static class ReadingLevelEstimator
{
    public const double WorldUnlockMasteryShare = 0.80;

    /// <summary>
    /// Computes the child's <see cref="ReadingLevel"/> from current skill mastery.
    /// Growth-mindset rule: never demotes below <see cref="ChildProfile.Level"/>.
    /// </summary>
    public static ReadingLevel Estimate(ChildProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        int estimated = 0;

        int masteredVowels = Lexicon.Vowels.Count(v => IsMastered(profile, $"L.{v}"));
        int masteredPa = CountMasteredInWorld(profile, 1, s => s.StartsWith("PA.", StringComparison.Ordinal));
        double world1Share = MasteredShare(profile, 1);

        // Level 1 — Silábico: vowels + phonological awareness (or >= 75% of World 1)
        if ((masteredVowels >= 4 && masteredPa >= 1) || world1Share >= 0.75)
            estimated = 1;

        int masteredConsonantLetters = Lexicon.Consonants.Count(c => IsMastered(profile, $"L.{c}"));
        int masteredSyllableFamilies = Lexicon.Consonants.Count(c => IsMastered(profile, $"S.{c}"));
        double world2Share = MasteredShare(profile, 2);

        // Level 2 — Silábico-alfabético: vowels + several consonants & syllable families
        if (estimated >= 1 && ((masteredConsonantLetters >= 6 && masteredSyllableFamilies >= 4) || world2Share >= 0.35))
            estimated = 2;

        bool cvcvMastered = IsMastered(profile, "W.CVCV");
        bool cvcvcvMastered = IsMastered(profile, "W.CVCVCV");

        // Level 3 — Alfabético: solid CV syllable families or simple words mastered
        if (estimated >= 2 && (masteredSyllableFamilies >= 12 || world2Share >= 0.80 || cvcvMastered))
            estimated = 3;

        int world4Mastered = CountMasteredInWorld(profile, 4);

        // Level 4 — Alfabético-ortográfico: simple words + digraphs/complex syllables
        if (estimated >= 3 && cvcvMastered && cvcvcvMastered && world4Mastered >= 4)
            estimated = 4;

        bool simpleSentenceMastered = IsMastered(profile, "F.FRASE_SIMPLES");
        bool comprehensionMastered = IsMastered(profile, "F.COMPREENSAO");

        // Level 5 — Leitor fluente: sentences + comprehension
        if (estimated >= 4 && simpleSentenceMastered && comprehensionMastered)
            estimated = 5;

        int finalLevel = Math.Max((int)profile.Level, estimated);
        return ReadingLevelExtensions.Clamp(finalLevel);
    }

    /// <summary>
    /// Computes all unlocked world IDs (1..5):
    /// World 1 is always unlocked; World W unlocks when <see cref="ChildProfile.Level"/> &gt;= W.MinLevel
    /// OR &gt;= 80 % of World (W - 1)'s skills are mastered. Never locks an already-unlocked world.
    /// </summary>
    public static List<int> ComputeUnlockedWorlds(ChildProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var unlocked = new SortedSet<int>(profile.UnlockedWorlds.Where(id => id is >= 1 and <= 5))
        {
            1,
        };

        var effectiveLevel = Estimate(profile);

        foreach (var world in WorldCatalog.All)
        {
            if (world.Id == 1 || effectiveLevel >= world.MinLevel)
            {
                unlocked.Add(world.Id);
                continue;
            }

            if (world.Id > 1 && MasteredShare(profile, world.Id - 1) >= WorldUnlockMasteryShare)
                unlocked.Add(world.Id);
        }

        return unlocked.ToList();
    }

    /// <summary>
    /// Returns world progress in [0, 1] weighting mastered skills at 1.0 and practiced skills by PKnown.
    /// Untouched skills contribute 0.0 so a new island starts cleanly at 0 %.
    /// </summary>
    public static double WorldProgress(ChildProfile profile, int worldId)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var world = WorldCatalog.All.FirstOrDefault(w => w.Id == worldId);
        if (world is null || world.Skills.Count == 0)
            return 0.0;

        double total = 0.0;
        foreach (var skill in world.Skills)
        {
            if (!profile.Skills.TryGetValue(skill.Value, out var state))
                continue;

            if (state.Mastered)
                total += 1.0;
            else if (state.Attempts > 0 || state.PKnown > KnowledgeTracer.InitialPKnown + 0.01)
                total += Math.Clamp(state.PKnown, 0.0, 0.94);
        }

        return Math.Clamp(total / world.Skills.Count, 0.0, 1.0);
    }

    private static bool IsMastered(ChildProfile profile, string skillId) =>
        profile.Skills.TryGetValue(skillId, out var state) && state.Mastered;

    private static int CountMasteredInWorld(ChildProfile profile, int worldId, Func<string, bool>? filter = null)
    {
        var world = WorldCatalog.Get(worldId);
        int count = 0;
        foreach (var skill in world.Skills)
        {
            if (filter is not null && !filter(skill.Value))
                continue;

            if (IsMastered(profile, skill.Value))
                count++;
        }

        return count;
    }

    private static double MasteredShare(ChildProfile profile, int worldId)
    {
        var world = WorldCatalog.Get(worldId);
        if (world.Skills.Count == 0)
            return 0.0;

        int mastered = CountMasteredInWorld(profile, worldId);
        return (double)mastered / world.Skills.Count;
    }
}
