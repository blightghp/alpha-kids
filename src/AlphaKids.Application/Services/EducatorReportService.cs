using AlphaKids.Application.Abstractions;
using AlphaKids.Domain.Adaptive;
using AlphaKids.Domain.Curriculum;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Worlds;

namespace AlphaKids.Application.Services;

/// <summary>Builds and exports the pedagogical Painel do Educador report in pt-BR.</summary>
public sealed class EducatorReportService(
    IReportExporter exporter,
    IClock clock,
    IGenerativePedagogyService? generativeAi = null) : IEducatorReportService
{
    private readonly IReportExporter _exporter = exporter ?? throw new ArgumentNullException(nameof(exporter));
    private readonly IClock _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    private readonly IGenerativePedagogyService? _generativeAi = generativeAi;

    public EducatorReport Build(ChildProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var skillReports = new List<SkillReport>(Curriculum.All.Count);
        foreach (var def in Curriculum.All)
        {
            profile.Skills.TryGetValue(def.Id.Value, out var state);
            int attempts = state?.Attempts ?? 0;
            double accuracy = attempts > 0 && state is not null
                ? (double)state.FirstTryCorrect / attempts
                : 0.0;

            skillReports.Add(new SkillReport(
                def.Id.Value,
                def.Name,
                def.WorldId,
                state?.PKnown ?? KnowledgeTracer.InitialPKnown,
                state?.Mastered ?? false,
                attempts,
                accuracy));
        }

        double recentAccuracy = ComputeRecentAccuracy(profile);
        TimeSpan totalPlayTime = ComputeTotalPlayTime(profile);

        var detectedPatterns = ErrorPatternAnalyzer.Analyze(profile);
        var errorReports = detectedPatterns
            .Select(p => new ErrorPatternReport(
                p.Pattern,
                p.Description,
                p.Occurrences,
                p.Examples,
                p.Recommendation))
            .ToList();

        var recommendations = BuildRecommendations(profile, skillReports, detectedPatterns);
        var recentSessions = profile.History.TakeLast(10).ToList();

        // Stage 5 Deterministic + Optional Local Generative AI summary
        var unlocked = ReadingLevelEstimator.ComputeUnlockedWorlds(profile);
        var focusWorld = unlocked.Count > 0 ? unlocked[^1] : 1;
        var htnArc = PedagogicalHtnPlanner.BuildArc(profile, focusWorld, profile.LastCognitiveState);
        var thetaBand = EloIrtCalibrator.FormatThetaBand(profile.ChildTheta);
        var cogLabel = new CognitiveClassification(profile.LastCognitiveState, 100, 0, 0, 0, 0, 0, 0).DisplayNamePtBr;
        var dominantPattern = detectedPatterns.Count > 0 ? detectedPatterns[0].Description : null;
        var narrative = _generativeAi is not null
            ? _generativeAi.BuildEducatorNarrative(new EducatorNarrativeRequest(
                profile.Name,
                profile.Level,
                profile.ChildTheta,
                recentAccuracy,
                profile.LastCognitiveState,
                dominantPattern,
                htnArc.ExplanationPtBr,
                profile.SessionsCompleted)).Text
            : $"{profile.Name} está na etapa {profile.Level.DisplayName()} ({thetaBand}), com {(int)Math.Round(recentAccuracy * 100.0)}% de acerto recente e perfil cognitivo: {cogLabel}.";
        var aiEngine = _generativeAi?.GetStatus().EngineSummary
            ?? "Offline • Camada 1 Determinística ativa (INT8 + IAUS + HTN + Elo/IRT)";

        return new EducatorReport(
            profile.Name,
            _clock.Now,
            profile.Level,
            profile.PlacementLevel,
            profile.SessionsCompleted,
            recentAccuracy,
            totalPlayTime,
            skillReports,
            errorReports,
            recommendations,
            recentSessions,
            ChildTheta: profile.ChildTheta,
            ThetaBandLabel: thetaBand,
            CognitiveState: profile.LastCognitiveState,
            CognitiveStateLabel: cogLabel,
            ActiveHtnArcSummary: htnArc.ExplanationPtBr,
            GenerativeNarrative: narrative,
            AiEngineSummary: aiEngine);
    }

    public string Export(ChildProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var report = Build(profile);
        return _exporter.Export(report);
    }

    private static double ComputeRecentAccuracy(ChildProfile profile)
    {
        if (profile.RecentAnswers.Count > 0)
        {
            var window = profile.RecentAnswers.TakeLast(ErrorPatternAnalyzer.AnalysisWindow).ToList();
            int correct = window.Count(a => a.FirstTryCorrect);
            return (double)correct / window.Count;
        }

        if (profile.History.Count > 0)
        {
            var recent = profile.History.TakeLast(5).Where(h => h.Exercises > 0).ToList();
            if (recent.Count > 0)
                return recent.Average(h => h.Accuracy);
        }

        return 0.0;
    }

    private static TimeSpan ComputeTotalPlayTime(ChildProfile profile)
    {
        TimeSpan total = TimeSpan.Zero;
        foreach (var session in profile.History)
        {
            var span = session.EndedAt - session.StartedAt;
            if (span > TimeSpan.Zero)
                total += span;
        }

        if (total == TimeSpan.Zero && profile.RecentAnswers.Count > 0)
        {
            double seconds = profile.RecentAnswers.Sum(a => Math.Max(0, a.Seconds));
            total = TimeSpan.FromSeconds(seconds);
        }

        return total;
    }

    private static List<string> BuildRecommendations(
        ChildProfile profile,
        IReadOnlyList<SkillReport> skills,
        IReadOnlyList<DetectedErrorPattern> patterns)
    {
        var tips = new List<string>();

        // 1. Celebrate growth when the child has progressed since placement
        if (profile.PlacementLevel is not null && profile.Level > profile.PlacementLevel.Value)
        {
            tips.Add(
                $"Excelente evolução! {profile.Name} avançou do nível {profile.PlacementLevel.Value.DisplayName()} " +
                $"para {profile.Level.DisplayName()}. Celebre esse progresso junto com a criança!");
        }

        // 1.5 Include intake triage summary & guardian authorization note when present
        if (profile.Triage is { } triage)
        {
            tips.Add(
                $"Triagem inicial: {triage.StartHeadline} " +
                $"(Risco visual/espelhamento: {triage.VisualMirrorRisk}%, risco fonológico/auditivo: {triage.AuditoryDiscriminationRisk}%).");
        }

        if (profile.Guardian is { ConsentConfirmed: true } g)
        {
            tips.Add(
                $"Autorização parental registrada (LGPD Art. 14): responsável ({g.Relationship}, {g.GuardianAgeYears} anos) " +
                $"para criança de {g.ChildAgeYears} anos em {g.AuthorizedAt:dd/MM/yyyy}.");
        }

        // 2. Targeted recommendations from any flagged dyslexia error patterns
        foreach (var pattern in patterns)
            tips.Add(pattern.Recommendation);

        // 3. Level-appropriate pedagogical guidance
        tips.Add(LevelGuidance(profile.Level));

        // 4. Highlight up to 3 practiced skills that still need warm reinforcement
        var focusSkills = skills
            .Where(s => !s.Mastered && s.Attempts >= 2)
            .OrderBy(s => s.PKnown)
            .Take(3)
            .ToList();

        if (focusSkills.Count > 0)
        {
            string names = string.Join(", ", focusSkills.Select(s => s.Name));
            var world = WorldCatalog.Get(focusSkills[0].WorldId);
            tips.Add(
                $"Habilidades em construção para reforçar com calma: {names} (especialmente na ilha {world.Name}).");
        }

        // 5. General dyslexia-friendly study rhythm
        tips.Add(
            "Manter sessões curtas e frequentes (8 a 12 minutos por dia), sempre valorizando o esforço e " +
            "ativando as sílabas coloridas nas configurações se a criança se sentir mais segura.");

        return tips;
    }

    private static string LevelGuidance(ReadingLevel level) => level switch
    {
        ReadingLevel.PreSilabico =>
            "Na fase Pré-silábica, brincadeiras orais com rimas, cantigas e bater palmas para cada sílaba fortalecem a consciência fonológica antes da leitura.",
        ReadingLevel.Silabico =>
            "Na fase Silábica, associe cada vogal e consoante ao seu som e à figura-chave (como A de abacaxi e M de macaco) usando também o traçado na Areia Mágica.",
        ReadingLevel.SilabicoAlfabetico =>
            "Na fase Silábico-alfabética, pratique ler em voz alta as famílias silábicas (BA-BE-BI-BO-BU) juntando sons contínuos sem pressa.",
        ReadingLevel.Alfabetico =>
            "Na fase Alfabética, estimule a leitura de palavras simples do cotidiano em placas, embalagens e livros ilustrados, dividindo por sílabas quando precisar.",
        ReadingLevel.Ortografico =>
            "Na fase Alfabético-ortográfica, explore palavras com dígrafos (CH, LH, NH, RR, SS) e sons nasais em histórias curtas e divertidas.",
        ReadingLevel.Fluente =>
            "Como Leitor(a) fluente, incentive a leitura compartilhada de pequenas histórias e converse sobre os personagens e o que aconteceu no texto.",
        _ => "Continue praticando com leveza e incentivo constante.",
    };
}
