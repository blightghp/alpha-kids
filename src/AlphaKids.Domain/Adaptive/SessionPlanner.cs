using AlphaKids.Domain.Common;
using AlphaKids.Domain.Curriculum;
using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Progress;

namespace AlphaKids.Domain.Adaptive;

/// <summary>Adaptive plan for the next exercise in a learning session.</summary>
public sealed record PlannedExercise(
    SkillId Skill,
    ExerciseType? PreferredType,
    int Difficulty,
    string? FocusItem,
    string Reason);

/// <summary>
/// Adaptively picks the next skill, exercise type, difficulty, and focus item for a session:
/// balances dyslexia error remediation (~20 %), Leitner spaced review (~25 %), and learning frontier.
/// </summary>
public static class SessionPlanner
{
    public const double RemediationProbability = 0.20;
    public const double SpacedReviewProbability = 0.25;
    public const int MaxRemediationPerSession = 2;

    public static PlannedExercise PickNext(
        ChildProfile profile,
        int worldId,
        IReadOnlyList<Exercise> alreadyPlayedInSession,
        IDomainRandom rng,
        IReadOnlyList<SkillId>? stageSkills = null,
        ExerciseType? stagePreferredType = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(alreadyPlayedInSession);
        ArgumentNullException.ThrowIfNull(rng);

        var worldSkills = Curriculum.Curriculum.ForWorld(worldId);
        if (worldSkills.Count == 0)
            worldSkills = Curriculum.Curriculum.ForWorld(1);

        // When playing a curated island stage station, focus the adaptive frontier on that stage's skill set
        IReadOnlyList<SkillDefinition> scopedSkills = worldSkills;
        if (stageSkills is { Count: > 0 })
        {
            var allowed = new HashSet<string>(stageSkills.Select(s => s.Value), StringComparer.OrdinalIgnoreCase);
            var filtered = worldSkills.Where(s => allowed.Contains(s.Id.Value)).ToList();
            if (filtered.Count == 0)
            {
                // Allow cross-world remediation skills explicitly listed on a Remediation bridge station
                foreach (var sid in stageSkills)
                {
                    if (Curriculum.Curriculum.TryGet(sid.Value) is { } def)
                        filtered.Add(def);
                }
            }

            if (filtered.Count > 0)
                scopedSkills = filtered;
        }

        IReadOnlyList<ExerciseType>? effectivePreferred = stagePreferredType.HasValue
            ? [stagePreferredType.Value]
            : profile.PreferredExerciseTypes;

        Exercise? lastExercise = alreadyPlayedInSession.Count > 0
            ? alreadyPlayedInSession[^1]
            : null;

        // 1. Targeted remediation for flagged dyslexia error patterns (~20%, or first slot when flagged)
        var patterns = ErrorPatternAnalyzer.Analyze(profile);
        if (patterns.Count > 0 && stageSkills is null)
        {
            var topPattern = patterns[0];
            int remediationCount = alreadyPlayedInSession.Count(e =>
                string.Equals(e.Skill.Value, topPattern.RemediationSkill.Value, StringComparison.OrdinalIgnoreCase));

            bool triggerRemediation = remediationCount < MaxRemediationPerSession
                && (alreadyPlayedInSession.Count == 0
                    || (lastExercise?.Skill != topPattern.RemediationSkill && rng.NextDouble() < RemediationProbability));

            if (triggerRemediation)
            {
                var remDef = Curriculum.Curriculum.TryGet(topPattern.RemediationSkill.Value);
                if (remDef is not null)
                {
                    int remDifficulty = GetDifficulty(profile, remDef.Id);
                    if (topPattern.Pattern == ErrorPatternAnalyzer.PatternSyllableOrder)
                        remDifficulty = Math.Max(1, remDifficulty - 1);

                    ExerciseType? remType = topPattern.Pattern == ErrorPatternAnalyzer.PatternSyllableOrder
                        ? ExerciseType.WordBuild
                        : PickVarietyType(remDef, lastExercise?.Type, effectivePreferred, rng);

                    string? remFocus = ExtractFocusFromExample(topPattern.Examples);
                    return new PlannedExercise(remDef.Id, remType, remDifficulty, remFocus, "remediation");
                }
            }
        }

        // 2. Spaced repetition review via Leitner due cards (~25%)
        var dueCards = LeitnerScheduler.GetDueCards(profile, worldId);
        if (stageSkills is { Count: > 0 })
        {
            var allowed = new HashSet<string>(stageSkills.Select(s => s.Value), StringComparer.OrdinalIgnoreCase);
            dueCards = dueCards.Where(c => allowed.Contains(c.SkillId)).ToList();
        }

        if (dueCards.Count > 0 && rng.NextDouble() < SpacedReviewProbability)
        {
            var freshDue = dueCards
                .Where(c => !alreadyPlayedInSession.Any(e =>
                    string.Equals(e.Skill.Value, c.SkillId, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(e.Focus, c.Item, StringComparison.OrdinalIgnoreCase)))
                .ToList();

            var card = freshDue.Count > 0 ? freshDue[0] : dueCards[0];
            var cardDef = Curriculum.Curriculum.TryGet(card.SkillId);
            if (cardDef is not null)
            {
                var type = PickVarietyType(cardDef, lastExercise?.Type, effectivePreferred, rng);
                return new PlannedExercise(cardDef.Id, type, GetDifficulty(profile, cardDef.Id), card.Item, "review");
            }
        }

        // 3. Learning frontier in the chosen world / stage (unmastered skills with met prerequisites)
        var unmastered = scopedSkills
            .Where(s => !IsMastered(profile, s.Id))
            .ToList();

        if (unmastered.Count > 0)
        {
            var frontier = unmastered
                .Where(s => Curriculum.Curriculum.ArePrerequisitesMet(s.Id, profile.Skills))
                .ToList();

            // Fallback if cross-world prereqs aren't all mastered yet (e.g. world unlocked via 80% rule)
            if (frontier.Count == 0)
            {
                var scopedSkillIds = new HashSet<string>(scopedSkills.Select(s => s.Id.Value), StringComparer.OrdinalIgnoreCase);
                frontier = unmastered
                    .Where(s => s.Prerequisites.All(p => !scopedSkillIds.Contains(p.Value) || IsMastered(profile, p)))
                    .ToList();
            }

            if (frontier.Count == 0)
                frontier = unmastered;

            var chosenSkill = PickFrontierSkill(profile, frontier, lastExercise?.Skill, rng);
            var chosenType = PickVarietyType(chosenSkill, lastExercise?.Type, effectivePreferred, rng);
            return new PlannedExercise(chosenSkill.Id, chosenType, GetDifficulty(profile, chosenSkill.Id), null, "frontier");
        }

        // 4. All skills in this world/stage are mastered → fluency / maintenance practice (lowest PKnown or due)
        var pool = scopedSkills
            .OrderBy(s => GetPKnown(profile, s.Id))
            .Take(Math.Min(4, scopedSkills.Count))
            .ToList();

        var variedPool = lastExercise is not null && pool.Count > 1
            ? pool.Where(s => s.Id != lastExercise.Skill).ToList()
            : pool;

        var reviewSkill = variedPool[rng.Next(0, variedPool.Count)];
        var reviewType = PickVarietyType(reviewSkill, lastExercise?.Type, effectivePreferred, rng);
        return new PlannedExercise(reviewSkill.Id, reviewType, GetDifficulty(profile, reviewSkill.Id), null, "fluency");
    }

    private static SkillDefinition PickFrontierSkill(
        ChildProfile profile,
        IReadOnlyList<SkillDefinition> frontier,
        SkillId? lastSkill,
        IDomainRandom rng)
    {
        IReadOnlyList<SkillDefinition> candidates = frontier;
        if (lastSkill is not null && frontier.Count > 1)
        {
            var rotated = frontier.Where(s => s.Id != lastSkill.Value).ToList();
            if (rotated.Count > 0)
                candidates = rotated;
        }

        // Prefer partially learned skills (~70%) so the child builds momentum toward mastery.
        var inProgress = candidates
            .Where(s => profile.Skills.TryGetValue(s.Id.Value, out var st)
                && (st.Attempts > 0 || st.PKnown > KnowledgeTracer.InitialPKnown + 0.01))
            .ToList();

        if (inProgress.Count > 0 && rng.NextDouble() < 0.70)
            return inProgress[rng.Next(0, inProgress.Count)];

        return candidates[rng.Next(0, candidates.Count)];
    }

    private static ExerciseType PickVarietyType(
        SkillDefinition skill,
        ExerciseType? lastType,
        IReadOnlyList<ExerciseType>? preferredTypes,
        IDomainRandom rng)
    {
        if (skill.ExerciseTypes.Count == 0)
            return ExerciseType.WordRead;

        var candidates = skill.ExerciseTypes;
        if (lastType is not null && candidates.Count > 1)
        {
            var other = candidates.Where(t => t != lastType.Value).ToList();
            if (other.Count > 0)
                candidates = other;
        }

        // Honor intake-triage game preferences ~70% of the time when compatible with this skill
        if (preferredTypes is { Count: > 0 } && candidates.Count > 1 && rng.NextDouble() < 0.70)
        {
            var matched = candidates.Where(t => preferredTypes.Contains(t)).ToList();
            if (matched.Count > 0)
                return matched[rng.Next(0, matched.Count)];
        }

        return candidates[rng.Next(0, candidates.Count)];
    }

    private static string? ExtractFocusFromExample(IReadOnlyList<string> examples)
    {
        if (examples.Count == 0)
            return null;

        int arrow = examples[0].IndexOfAny(['>', '→']);
        if (arrow <= 0)
            return null;

        string expected = examples[0][..arrow].Trim();
        return string.IsNullOrWhiteSpace(expected) ? null : expected;
    }

    private static bool IsMastered(ChildProfile profile, SkillId id) =>
        profile.Skills.TryGetValue(id.Value, out var state) && state.Mastered;

    private static double GetPKnown(ChildProfile profile, SkillId id) =>
        profile.Skills.TryGetValue(id.Value, out var state) ? state.PKnown : KnowledgeTracer.InitialPKnown;

    private static int GetDifficulty(ChildProfile profile, SkillId id)
    {
        if (!profile.Skills.TryGetValue(id.Value, out var state))
            return 1;
        return EloIrtCalibrator.RecommendZpdDifficulty(profile.ChildTheta, state.EloDifficulty, state.Difficulty);
    }
}
