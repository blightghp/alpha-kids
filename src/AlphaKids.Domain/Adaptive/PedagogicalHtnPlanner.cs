using AlphaKids.Domain.Common;
using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;

namespace AlphaKids.Domain.Adaptive;

/// <summary>One concrete planned step inside a deterministic HTN pedagogical micro-arc.</summary>
public readonly record struct HtnStep(
    SkillId Skill,
    ExerciseType ExerciseType,
    int DifficultyDelta,
    string GoalTag);

/// <summary>Coherent multi-exercise micro-arc produced by <see cref="PedagogicalHtnPlanner"/>.</summary>
public sealed record PedagogicalArcPlan(
    string GoalName,
    string ExplanationPtBr,
    IReadOnlyList<HtnStep> Steps);

/// <summary>
/// Deterministic Hierarchical Task Network (HTN) Pedagogical Planner (Humphreys 2013; ADR-0010, Stage 5):
/// decomposes high-level reading/dyslexia intervention goals into ordered, scaffolded 3–4 step micro-arcs
/// validated against live <see cref="ChildProfile"/> preconditions in &lt; 0.02 ms CPU.
/// </summary>
public static class PedagogicalHtnPlanner
{
    public static PedagogicalArcPlan BuildArc(
        ChildProfile profile,
        int worldId,
        CognitiveState cognitiveState = CognitiveState.IdealFlow)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var patterns = ErrorPatternAnalyzer.Analyze(profile);
        var topPattern = patterns.Count > 0 ? patterns[0] : null;
        var calmDelta = cognitiveState is CognitiveState.VisualFatigue or CognitiveState.NeedsGentleBreak ? -1 : 0;

        // Method 1: Targeted Dyslexia Mirror-Letter Arc (Motor anchor -> Visual hunt -> Orthographic pair -> Contextual read)
        if (topPattern is { Pattern: ErrorPatternAnalyzer.PatternMirror })
        {
            return new PedagogicalArcPlan(
                "VencerEspelhamento",
                "Apoio ao espelhamento (B/D/P/Q): traçado, caça visual, escada e leitura.",
                [
                    new(new SkillId("L.B"), ExerciseType.LetterTrace, calmDelta, "htn_mirror_motor"),
                    new(new SkillId("D.ESPELHADAS"), ExerciseType.MirrorLetters, calmDelta, "htn_mirror_visual"),
                    new(new SkillId("W.CVCV"), ExerciseType.WordLadder, calmDelta, "htn_mirror_ladder"),
                    new(new SkillId("W.CVCV"), ExerciseType.WordRead, calmDelta, "htn_mirror_context"),
                ]);
        }

        // Method 2: Voiceless/Voiced Phonological Arc (Phonemic synthesis -> Auditory minimal pairs -> Word ladder)
        if (topPattern is { Pattern: ErrorPatternAnalyzer.PatternVoicing })
        {
            return new PedagogicalArcPlan(
                "DiscriminacaoAuditiva",
                "Discriminação auditiva (P/B, F/V, T/D): fábrica de sons, escuta e escada.",
                [
                    new(new SkillId("D.SURDAS_SONORAS"), ExerciseType.PhonemeBlend, calmDelta, "htn_voicing_blend"),
                    new(new SkillId("D.SURDAS_SONORAS"), ExerciseType.WordListen, calmDelta, "htn_voicing_listen"),
                    new(new SkillId("D.SURDAS_SONORAS"), ExerciseType.WordLadder, calmDelta, "htn_voicing_ladder"),
                ]);
        }

        // Method 3: Syllable-Order Sequencing Arc (Missing syllable cloze -> Syllable train -> Visual-phonological memory)
        if (topPattern is { Pattern: ErrorPatternAnalyzer.PatternSyllableOrder })
        {
            return new PedagogicalArcPlan(
                "OrdemSilabica",
                "Ordem silábica: ponte das sílabas, trem das sílabas e memória da floresta.",
                [
                    new(new SkillId("W.CVCV"), ExerciseType.SyllableCloze, Math.Min(-1, calmDelta), "htn_syl_cloze"),
                    new(new SkillId("W.CVCV"), ExerciseType.WordBuild, Math.Min(-1, calmDelta), "htn_syl_build"),
                    new(new SkillId("W.CVCV"), ExerciseType.MemoryMatch, calmDelta, "htn_syl_memory"),
                ]);
        }

        // Method 4: Digraph & Complex Syllable Arc (World 4 or flagged digraphs)
        if (topPattern is { Pattern: ErrorPatternAnalyzer.PatternDigraphs } || worldId == 4)
        {
            return new PedagogicalArcPlan(
                "DominioDigrafos",
                "Domínio de dígrafos (CH/LH/NH): ponte das sílabas, escada mágica e leitura.",
                [
                    new(new SkillId("G.CH"), ExerciseType.SyllableCloze, calmDelta, "htn_digraph_cloze"),
                    new(new SkillId("G.LH"), ExerciseType.WordLadder, calmDelta, "htn_digraph_ladder"),
                    new(new SkillId("G.NH"), ExerciseType.MemoryMatch, calmDelta, "htn_digraph_memory"),
                    new(new SkillId("C.NASAL"), ExerciseType.WordRead, calmDelta, "htn_digraph_read"),
                ]);
        }

        // Method 5: Fluency & Comprehension Arc (World 5 or Ortografico/Fluente readers)
        if (worldId == 5 || profile.Level >= ReadingLevel.Ortografico)
        {
            return new PedagogicalArcPlan(
                "RumoAFluencia",
                "Fluência e sentido: adivinha do Saci, trem das frases e livro mágico.",
                [
                    new(new SkillId("F.FRASE_SIMPLES"), ExerciseType.RiddleRead, calmDelta, "htn_fluency_riddle"),
                    new(new SkillId("F.FRASE_SIMPLES"), ExerciseType.SentenceBuild, calmDelta, "htn_fluency_build"),
                    new(new SkillId("F.COMPREENSAO"), ExerciseType.SentenceRead, calmDelta, "htn_fluency_read"),
                ]);
        }

        // Method 6: Early Phonics Synthesis Arc (World 1–2)
        if (worldId <= 2)
        {
            return new PedagogicalArcPlan(
                "DescobertaFonica",
                "Fônica inicial: fábrica de sons, caça às sílabas e memória da floresta.",
                [
                    new(new SkillId("PA.SOM_INICIAL"), ExerciseType.PhonemeBlend, calmDelta, "htn_early_blend"),
                    new(new SkillId("S.M"), ExerciseType.SyllableCloze, calmDelta, "htn_early_cloze"),
                    new(new SkillId("W.CVCV"), ExerciseType.MemoryMatch, calmDelta, "htn_early_memory"),
                ]);
        }

        // Default World 3 Structured Word Mastery Arc
        return new PedagogicalArcPlan(
            "ConstrucaoPalavras",
            "Palavras brasileiras: ponte das sílabas, escada mágica e livro mágico.",
            [
                new(new SkillId("W.CVCV"), ExerciseType.SyllableCloze, calmDelta, "htn_word_cloze"),
                new(new SkillId("W.CVCV"), ExerciseType.WordLadder, calmDelta, "htn_word_ladder"),
                new(new SkillId("W.CVCVCV"), ExerciseType.MemoryMatch, calmDelta, "htn_word_memory"),
                new(new SkillId("W.CVCVCV"), ExerciseType.WordRead, calmDelta, "htn_word_read"),
            ]);
    }
}
