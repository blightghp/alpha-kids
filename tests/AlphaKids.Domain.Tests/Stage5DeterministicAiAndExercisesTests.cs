using System.Diagnostics;
using AlphaKids.Domain.Adaptive;
using AlphaKids.Domain.Art;
using AlphaKids.Domain.Curriculum;
using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Worlds;
using LiteracyCurriculum = AlphaKids.Domain.Curriculum.Curriculum;

namespace AlphaKids.Domain.Tests;

public sealed class Stage5DeterministicAiAndExercisesTests
{
    [Fact]
    public void CognitiveMicroNetInt8_FootprintAndZeroAllocationAndLatency_MeetStrictBudget()
    {
        Assert.Equal(528, CognitiveMicroNetInt8.WeightBytes);
        Assert.Equal(648, CognitiveMicroNetInt8.TotalParameterBytes);

        var features = new CognitiveFeatureVector(
            RecentAccuracy: 0.82f,
            ErrorStreakNorm: 0.0f,
            ResponseLatencyNorm: 0.30f,
            HesitationRate: 0.05f,
            ImpulsiveTapRate: 0.05f,
            HintRate: 0.05f,
            MirrorErrorRate: 0.0f,
            VoicingErrorRate: 0.0f,
            SyllableOrderErrorRate: 0.0f,
            SkillPKnown: 0.72f,
            EloAdvantageNorm: 0.55f,
            SessionProgress: 0.40f,
            CorrectStreakNorm: 0.40f,
            ConsecutiveRevealsNorm: 0.0f,
            VisualDensityLoad: 0.35f,
            SessionMinutesNorm: 0.25f);

        // Warmup JIT
        for (var i = 0; i < 500; i++)
            _ = CognitiveMicroNetInt8.Classify(in features);

        // Median of 20 batches of 500, so a batch preempted by other processes does not decide the result.
        // The per-inference budget is unchanged, and the allocations of every batch must still add up to zero.
        var batchMs = new double[20];
        var allocatedBytes = 0L;
        CognitiveClassification last = default;
        for (var batch = 0; batch < batchMs.Length; batch++)
        {
            Thread.Sleep(1); // yields between batches, outside both measurements

            var allocBefore = GC.GetAllocatedBytesForCurrentThread();
            var startTicks = Stopwatch.GetTimestamp();
            for (var i = 0; i < 500; i++)
                last = CognitiveMicroNetInt8.Classify(in features);
            batchMs[batch] = (Stopwatch.GetTimestamp() - startTicks) * 1000.0 / Stopwatch.Frequency;
            allocatedBytes += GC.GetAllocatedBytesForCurrentThread() - allocBefore;
        }

        Assert.Equal(0L, allocatedBytes);
        Array.Sort(batchMs);
        var avgMs = batchMs[batchMs.Length / 2] / 500.0;
        Assert.True(avgMs < 0.04, $"Expected INT8 inference < 0.04 ms, median batch measured {avgMs:0.0000} ms.");
        Assert.InRange(last.ConfidencePercent, 1, 100);
    }

    [Fact]
    public void CognitiveMicroNetInt8_DistinguishesAllSixPedagogicalStates()
    {
        var idealFlow = new CognitiveFeatureVector(0.80f, 0f, 0.28f, 0.05f, 0.05f, 0.05f, 0f, 0f, 0f, 0.65f, 0.50f, 0.45f, 0.35f, 0f, 0.30f, 0.25f);
        var visualFatigue = new CognitiveFeatureVector(0.35f, 0.65f, 0.78f, 0.65f, 0f, 0.60f, 0.90f, 0f, 0.70f, 0.30f, 0.25f, 0.70f, 0f, 0.30f, 0.95f, 0.60f);
        var auditoryHesitation = new CognitiveFeatureVector(0.42f, 0.50f, 0.85f, 0.92f, 0f, 0.65f, 0f, 0.95f, 0.20f, 0.35f, 0.30f, 0.50f, 0f, 0.25f, 0.30f, 0.35f);
        var impulsive = new CognitiveFeatureVector(0.28f, 0.75f, 0.05f, 0f, 0.98f, 0.10f, 0.15f, 0.10f, 0.10f, 0.40f, 0.35f, 0.40f, 0f, 0.15f, 0.40f, 0.20f);
        var readyToAdvance = new CognitiveFeatureVector(0.98f, 0f, 0.20f, 0f, 0f, 0f, 0f, 0f, 0f, 0.95f, 0.92f, 0.75f, 0.98f, 0f, 0.40f, 0.30f);
        var needsBreak = new CognitiveFeatureVector(0.20f, 0.95f, 0.92f, 0.80f, 0f, 0.90f, 0.20f, 0.20f, 0.20f, 0.25f, 0.15f, 0.92f, 0f, 0.95f, 0.75f, 0.98f);

        Assert.Equal(CognitiveState.IdealFlow, CognitiveMicroNetInt8.Classify(in idealFlow).State);
        Assert.Equal(CognitiveState.VisualFatigue, CognitiveMicroNetInt8.Classify(in visualFatigue).State);
        Assert.Equal(CognitiveState.AuditoryHesitation, CognitiveMicroNetInt8.Classify(in auditoryHesitation).State);
        Assert.Equal(CognitiveState.ImpulsiveGuessing, CognitiveMicroNetInt8.Classify(in impulsive).State);
        Assert.Equal(CognitiveState.ReadyToAdvance, CognitiveMicroNetInt8.Classify(in readyToAdvance).State);
        Assert.Equal(CognitiveState.NeedsGentleBreak, CognitiveMicroNetInt8.Classify(in needsBreak).State);
    }

    [Fact]
    public void UtilityTutorBrain_SelectsEmpatheticActionsWithHysteresisAndZeroAllocation()
    {
        var brain = new UtilityTutorBrain();

        // 1. Visual fatigue without syllable colors -> EnableSyllableColors
        var ctxFatigue = new TutorWorldContext(CognitiveState.VisualFatigue, 1, 8f, false, false, 0, 5f, true);
        var decFatigue = brain.Evaluate(in ctxFatigue);
        Assert.Equal(TutorAction.EnableSyllableColors, decFatigue.Action);
        Assert.True(decFatigue.ShouldActivateSyllableColors);

        // 2. Impulsive guessing -> SlowDownAndFocus
        brain.Reset();
        var ctxImpulsive = new TutorWorldContext(CognitiveState.ImpulsiveGuessing, 1, 0.5f, false, true, 0, 3f, false);
        Assert.Equal(TutorAction.SlowDownAndFocus, brain.Evaluate(in ctxImpulsive).Action);

        // 3. Two errors without hint -> PointWithIkHint
        brain.Reset();
        var ctxHint = new TutorWorldContext(CognitiveState.IdealFlow, 2, 11f, false, true, 0, 4f, false);
        var decHint = brain.Evaluate(in ctxHint);
        Assert.Equal(TutorAction.PointWithIkHint, decHint.Action);
        Assert.True(decHint.ShouldTriggerIkHint);

        // 4. Auditory hesitation -> ReplaySlowAudioCue
        brain.Reset();
        var ctxAudio = new TutorWorldContext(CognitiveState.AuditoryHesitation, 1, 10f, true, true, 0, 4f, false);
        var decAudio = brain.Evaluate(in ctxAudio);
        Assert.Equal(TutorAction.ReplaySlowAudioCue, decAudio.Action);
        Assert.True(decAudio.ShouldReplayAudio);

        // 5. Ready to advance on streak -> CelebrateAndChallenge
        brain.Reset();
        var ctxAdvance = new TutorWorldContext(CognitiveState.ReadyToAdvance, 0, 3f, false, false, 6, 4f, false);
        Assert.Equal(TutorAction.CelebrateAndChallenge, brain.Evaluate(in ctxAdvance).Action);

        // 6. Needs gentle break after long session -> SuggestGentleBreak
        brain.Reset();
        var ctxBreak = new TutorWorldContext(CognitiveState.NeedsGentleBreak, 2, 14f, true, true, 0, 14f, true);
        Assert.Equal(TutorAction.SuggestGentleBreak, brain.Evaluate(in ctxBreak).Action);

        // 7. Zero-allocation check across 500 evaluations + NaN safety
        var ctxNan = new TutorWorldContext(CognitiveState.IdealFlow, 0, float.NaN, false, false, 0, float.PositiveInfinity, false);
        _ = brain.Evaluate(in ctxNan);
        var allocBefore = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 500; i++)
            _ = brain.Evaluate(in ctxFatigue);
        var allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, allocAfter - allocBefore);
    }

    [Fact]
    public void PedagogicalHtnPlanner_ProducesValidOrderedArcsForErrorPatternsAndWorlds()
    {
        var allSkillIds = LiteracyCurriculum.All.Select(s => s.Id).ToHashSet();

        // Mirror pattern profile
        var mirrorProfile = new ChildProfile { Name = "Bia", Level = ReadingLevel.Alfabetico };
        for (var i = 0; i < 4; i++)
            mirrorProfile.RecentAnswers.Add(new AnswerRecord { At = DateTimeOffset.UtcNow, SkillId = "D.ESPELHADAS", Expected = "B", FirstTryCorrect = false, Wrong = ["D"], Seconds = 4.0 });
        var mirrorArc = PedagogicalHtnPlanner.BuildArc(mirrorProfile, 3);
        Assert.Equal("VencerEspelhamento", mirrorArc.GoalName);
        Assert.InRange(mirrorArc.Steps.Count, 3, 4);
        Assert.All(mirrorArc.Steps, s => Assert.Contains(s.Skill, allSkillIds));

        // Voicing pattern profile
        var voiceProfile = new ChildProfile { Name = "Leo", Level = ReadingLevel.Alfabetico };
        for (var i = 0; i < 4; i++)
            voiceProfile.RecentAnswers.Add(new AnswerRecord { At = DateTimeOffset.UtcNow, SkillId = "D.SURDAS_SONORAS", Expected = "PATO", FirstTryCorrect = false, Wrong = ["BATO"], Seconds = 4.0 });
        var voiceArc = PedagogicalHtnPlanner.BuildArc(voiceProfile, 3);
        Assert.Equal("DiscriminacaoAuditiva", voiceArc.GoalName);
        Assert.All(voiceArc.Steps, s => Assert.Contains(s.Skill, allSkillIds));

        // Clean world 1..5 baseline arcs
        for (var worldId = 1; worldId <= 5; worldId++)
        {
            var p = new ChildProfile { Name = "Ana", Level = ReadingLevel.SilabicoAlfabetico };
            var arc = PedagogicalHtnPlanner.BuildArc(p, worldId, CognitiveState.VisualFatigue);
            Assert.InRange(arc.Steps.Count, 3, 4);
            Assert.False(string.IsNullOrWhiteSpace(arc.ExplanationPtBr));
            Assert.All(arc.Steps, s => Assert.Contains(s.Skill, allSkillIds));
        }
    }

    [Fact]
    public void EloIrtCalibrator_Obeys3PlMonotonicityAndBoundsAndZpdTargeting()
    {
        var pLow = EloIrtCalibrator.PredictSuccessProbability(-1.5, 0.0, 4);
        var pMid = EloIrtCalibrator.PredictSuccessProbability(0.0, 0.0, 4);
        var pHigh = EloIrtCalibrator.PredictSuccessProbability(1.5, 0.0, 4);
        Assert.True(pLow < pMid && pMid < pHigh);

        var pEasy = EloIrtCalibrator.PredictSuccessProbability(0.0, -1.5, 4);
        var pHard = EloIrtCalibrator.PredictSuccessProbability(0.0, 1.5, 4);
        Assert.True(pEasy > pHard);

        var profile = new ChildProfile { Name = "Lucas", ChildTheta = 0.0 };
        var skill = new SkillState { SkillId = "W.CVCV", EloDifficulty = 0.0, Difficulty = 2 };

        EloIrtCalibrator.Update(profile, skill, firstTryCorrect: true, optionCount: 4);
        Assert.True(profile.ChildTheta > 0.0);
        Assert.True(skill.EloDifficulty < 0.0);

        var thetaBeforeMiss = profile.ChildTheta;
        EloIrtCalibrator.Update(profile, skill, firstTryCorrect: false, optionCount: 4);
        Assert.True(profile.ChildTheta < thetaBeforeMiss);

        // NaN resilience
        profile.ChildTheta = double.NaN;
        skill.EloDifficulty = double.PositiveInfinity;
        EloIrtCalibrator.Update(profile, skill, firstTryCorrect: true, optionCount: 4);
        Assert.True(double.IsFinite(profile.ChildTheta));
        Assert.True(double.IsFinite(skill.EloDifficulty));

        Assert.Equal(4, EloIrtCalibrator.RecommendZpdDifficulty(1.8, 0.0, 3));
        Assert.Equal(2, EloIrtCalibrator.RecommendZpdDifficulty(-1.5, 0.0, 3));
        Assert.Equal(3, EloIrtCalibrator.RecommendZpdDifficulty(0.2, 0.0, 3));
    }

    [Fact]
    public void RiddleAndLadderBank_AllAssetsAndSingleLetterLadderInvariantsAreValid()
    {
        Assert.True(RiddleAndLadderBank.Riddles.Count >= 20);
        Assert.True(RiddleAndLadderBank.Ladders.Count >= 20);

        foreach (var riddle in RiddleAndLadderBank.Riddles)
        {
            Assert.False(string.IsNullOrWhiteSpace(riddle.RiddleText));
            Assert.False(string.IsNullOrWhiteSpace(riddle.Question));
            Assert.False(string.IsNullOrWhiteSpace(riddle.Answer));
            Assert.True(ArtKeys.IsWordPicture(riddle.ImageKey), $"Invalid riddle image '{riddle.ImageKey}'.");
            Assert.True(riddle.Distractors.Count >= 3);
            Assert.All(riddle.Distractors, d =>
            {
                Assert.NotEqual(riddle.Answer, d.Word, StringComparer.OrdinalIgnoreCase);
                Assert.True(ArtKeys.IsWordPicture(d.ImageKey), $"Invalid riddle distractor image '{d.ImageKey}'.");
            });
        }

        foreach (var pair in RiddleAndLadderBank.Ladders)
        {
            Assert.Equal(pair.StartWord.Length, pair.TargetWord.Length);
            Assert.InRange(pair.DiffIndex, 0, pair.StartWord.Length - 1);

            var diffCount = 0;
            for (var i = 0; i < pair.StartWord.Length; i++)
            {
                if (pair.StartWord[i] != pair.TargetWord[i])
                {
                    diffCount++;
                    Assert.Equal(pair.DiffIndex, i);
                }
            }

            Assert.Equal(1, diffCount);
            Assert.Equal(pair.TargetChar, pair.TargetWord[pair.DiffIndex]);
            if (pair.StartImageKey is not null)
                Assert.True(ArtKeys.IsWordPicture(pair.StartImageKey), $"Invalid ladder start image '{pair.StartImageKey}'.");
            if (pair.TargetImageKey is not null)
                Assert.True(ArtKeys.IsWordPicture(pair.TargetImageKey), $"Invalid ladder target image '{pair.TargetImageKey}'.");
        }
    }

    [Fact]
    public void IslandStageCatalog_IntegratesAllSixNewStage5ExerciseVarietyStations()
    {
        var preferredTypes = IslandStageCatalog.All
            .SelectMany(g => g.Nodes)
            .Where(n => n.PreferredType.HasValue)
            .Select(n => n.PreferredType!.Value)
            .ToHashSet();

        Assert.Contains(ExerciseType.PhonemeBlend, preferredTypes);
        Assert.Contains(ExerciseType.SyllableCloze, preferredTypes);
        Assert.Contains(ExerciseType.MemoryMatch, preferredTypes);
        Assert.Contains(ExerciseType.RiddleRead, preferredTypes);
        Assert.Contains(ExerciseType.SentenceBuild, preferredTypes);
        Assert.Contains(ExerciseType.WordLadder, preferredTypes);
    }
}
