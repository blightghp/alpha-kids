using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Worlds;

namespace AlphaKids.Domain.Adaptive;

/// <summary>A single selectable multiple-choice option in the intake triage questionnaire.</summary>
public sealed record TriageOption(
    string Id,
    string Label,
    string Detail,
    int PhonologicalDelta = 0,
    int DecodingDelta = 0,
    int VisualMirrorRiskDelta = 0,
    int AuditoryRiskDelta = 0,
    int AttentionDelta = 0,
    WorldTheme? FavoriteTheme = null,
    string? GoalTag = null);

/// <summary>An intake triage multiple-choice question guiding adaptive customization.</summary>
public sealed record TriageQuestion(
    string Id,
    string Prompt,
    string HelperText,
    IReadOnlyList<TriageOption> Options);

/// <summary>Persisted result of the intelligent intake triage stored on <see cref="ChildProfile"/>.</summary>
public sealed class TriageProfile
{
    public DateTimeOffset CompletedAt { get; set; }
    public Dictionary<string, string> Answers { get; set; } = [];

    /// <summary>0..100 estimated phonological awareness readiness.</summary>
    public int PhonologicalScore { get; set; }

    /// <summary>0..100 estimated grapheme-phoneme &amp; word decoding readiness.</summary>
    public int DecodingScore { get; set; }

    /// <summary>0..100 visual crowding / mirror-letter (b/d/p/q) risk index.</summary>
    public int VisualMirrorRisk { get; set; }

    /// <summary>0..100 auditory phonological / voicing-pair (p/b, f/v, t/d) risk index.</summary>
    public int AuditoryDiscriminationRisk { get; set; }

    /// <summary>0..100 attention &amp; session stamina index.</summary>
    public int AttentionStamina { get; set; }

    public ReadingLevel EstimatedLevel { get; set; }
    public int RecommendedStartWorld { get; set; } = 1;
    public WorldTheme FavoriteTheme { get; set; } = WorldTheme.Praia;
    public string PrimaryGoal { get; set; } = "alfabetizacao_inicial";
    public bool RecommendPlacementTest { get; set; } = true;

    public List<ExerciseType> PrioritizedGames { get; set; } = [];
    public string StartHeadline { get; set; } = "";
    public List<string> GuidanceSteps { get; set; } = [];
}

/// <summary>Computed customization bundle produced by <see cref="IntakeTriageEngine"/>.</summary>
public sealed record TriageEvaluation(
    TriageProfile Profile,
    ProfileSettings RecommendedSettings,
    int InitialDifficulty);

/// <summary>
/// Advanced intake triage algorithm that turns structured multiple-choice observations into a
/// personalized presentation profile, prioritized minigame mix, starting world, initial priors,
/// and actionable "Por onde começar" guidance in Brazilian Portuguese.
/// </summary>
public static class IntakeTriageEngine
{
    public static readonly IReadOnlyList<TriageQuestion> Questions =
    [
        new(
            "q_stage",
            "Como a criança está na leitura hoje?",
            "Escolha a opção que mais se parece com o momento atual.",
            [
                new("stage_0", "Ainda não relaciona letras a sons", "Está começando do zero ou reconhece poucas letras pelo nome.", PhonologicalDelta: 15, DecodingDelta: 5, AttentionDelta: 40),
                new("stage_1", "Reconhece vogais e algumas consoantes", "Identifica A-E-I-O-U e letras do próprio nome, mas ainda não junta sílabas.", PhonologicalDelta: 35, DecodingDelta: 25, AttentionDelta: 50),
                new("stage_2", "Junta sílabas simples (BA, CA, MA)", "Lê sílabas isoladas e palavras curtinhas com ajuda.", PhonologicalDelta: 55, DecodingDelta: 50, AttentionDelta: 60),
                new("stage_3", "Lê palavras simples, mas trava nas difíceis", "Lê BOLA e SAPO, porém sente dificuldade em CH, LH, NH, RR ou sílabas longas.", PhonologicalDelta: 72, DecodingDelta: 72, AttentionDelta: 70),
                new("stage_4", "Já lê frases curtas e busca fluência", "Lê pequenos textos e quer ganhar velocidade, segurança e compreensão.", PhonologicalDelta: 88, DecodingDelta: 90, AttentionDelta: 80),
            ]),
        new(
            "q_mirror",
            "Ela costuma trocar letras parecidas ou se perder na linha?",
            "Ex.: confundir B com D, P com Q, N com U ou pular sílabas ao ler.",
            [
                new("mirror_high", "Sim, com frequência", "Troca letras espelhadas ou diz que as letras parecem 'dançar'.", VisualMirrorRiskDelta: 85, DecodingDelta: -5),
                new("mirror_mid", "Às vezes, quando está cansada", "Acontece em palavras novas ou com letras minúsculas.", VisualMirrorRiskDelta: 52),
                new("mirror_low", "Raramente ou não observei ainda", "Reconhece formatos de letras sem confusão visual aparente.", VisualMirrorRiskDelta: 15),
            ]),
        new(
            "q_phonology",
            "Como ela lida com sons, rimas e sílabas faladas?",
            "Ex.: perceber que BOLA rima com COLA, bater palmas nas sílabas ou diferenciar PATO de BATO.",
            [
                new("phono_high_risk", "Tem bastante dificuldade com sons parecidos", "Confunde P/B, F/V ou T/D e tem dificuldade para rimar ou contar sílabas.", PhonologicalDelta: -20, AuditoryRiskDelta: 85),
                new("phono_mid_risk", "Consegue rimar, mas confunde alguns sons", "Conta sílabas com apoio, mas troca letras com som parecido.", PhonologicalDelta: 5, AuditoryRiskDelta: 55),
                new("phono_strong", "Percebe bem rimas e sons das palavras", "Identifica som inicial e divide palavras faladas com facilidade.", PhonologicalDelta: 20, AuditoryRiskDelta: 15),
            ]),
        new(
            "q_visual",
            "Qual formato visual deixa a criança mais confortável?",
            "Isso ajusta automaticamente a tipografia, as cores das sílabas e o ritmo da voz.",
            [
                new("vis_bastao_cor", "Letra MAIÚSCULA (bastão) + sílabas coloridas", "Máximo contraste e separação visual para reduzir sobrecarga na dislexia.", VisualMirrorRiskDelta: 15, AuditoryRiskDelta: 10),
                new("vis_bastao", "Letra MAIÚSCULA (bastão) limpa", "Letras grandes e espaçadas, colorindo sílabas só nas dicas.", VisualMirrorRiskDelta: 0),
                new("vis_minuscula", "Já está acostumada com letra minúscula", "Ideal para transição a livros escolares e leitura fluente.", DecodingDelta: 8, VisualMirrorRiskDelta: -10),
            ]),
        new(
            "q_attention",
            "Qual é o ritmo ideal de foco e narração para ela?",
            "Sessões curtas e frequentes geram mais consolidação cerebral.",
            [
                new("att_short", "Sessões bem curtas (6 desafios) e voz devagar", "Se cansa rápido ou precisa de tempo extra para processar o som.", AttentionDelta: -30, AuditoryRiskDelta: 18),
                new("att_medium", "Sessões equilibradas (8 desafios) e voz natural", "Ritmo recomendado de 8 a 10 minutos diários.", AttentionDelta: 5),
                new("att_long", "Gosta de desafios maiores (10 desafios)", "Mantém o foco por mais tempo e adora colecionar figurinhas.", AttentionDelta: 30),
            ]),
        new(
            "q_theme",
            "Qual universo brasileiro mais encanta a criança?",
            "Usaremos esse tema para acolher e motivar a jornada desde o primeiro minuto!",
            [
                new("theme_praia", "Praia, mar e animais tropicais", "Sol, coqueiros, conchas e a arara-azul Lalá.", FavoriteTheme: WorldTheme.Praia),
                new("theme_floresta", "Floresta Amazônica e bichos", "Pomar de frutas, macacos, tucanos e onça-pintada.", FavoriteTheme: WorldTheme.Floresta),
                new("theme_arraial", "Festa Junina, trens e brincadeiras", "Maria-fumaça, pescaria junina, pipa e peteca.", FavoriteTheme: WorldTheme.Arraial),
                new("theme_folclore", "Folclore, livros mágicos e histórias", "Saci, Iara, Curupira, botos e mistérios da leitura.", FavoriteTheme: WorldTheme.Folclore),
            ]),
        new(
            "q_goal",
            "Qual é o principal objetivo agora?",
            "Orientará a sequência de jogos e o guia 'Por onde começar'.",
            [
                new("goal_zero", "Alfabetizar do zero, passo a passo", "Começar com sons, rimas, vogais e traçado multissensorial.", GoalTag: "alfabetizacao_inicial"),
                new("goal_dyslexia", "Superar trocas de letras e espelhamento", "Treino intensivo visual-fonológico sem frustração.", GoalTag: "remediacao_dislexia"),
                new("goal_syllables", "Destravar sílabas e leitura de palavras", "Famílias silábicas, trem das sílabas e livro mágico.", GoalTag: "destravar_palavras"),
                new("goal_fluency", "Consolidar dígrafos, frases e compreensão", "Aumentar confiança na leitura independente.", GoalTag: "fluencia_compreensao"),
            ]),
    ];

    /// <summary>Evaluates multiple-choice answers and builds the full adaptive customization plan.</summary>
    public static TriageEvaluation Evaluate(
        IReadOnlyDictionary<string, string> selectedOptionByQuestionId,
        int? childAgeYears,
        DateTimeOffset now)
    {
        var phono = 10;
        var decoding = 5;
        var mirrorRisk = 0;
        var auditoryRisk = 0;
        var attention = 50;
        var theme = WorldTheme.Praia;
        var goal = "alfabetizacao_inicial";

        foreach (var q in Questions)
        {
            if (!selectedOptionByQuestionId.TryGetValue(q.Id, out var optId)) continue;
            var opt = q.Options.FirstOrDefault(o => o.Id == optId);
            if (opt is null) continue;

            phono += opt.PhonologicalDelta;
            decoding += opt.DecodingDelta;
            mirrorRisk += opt.VisualMirrorRiskDelta;
            auditoryRisk += opt.AuditoryRiskDelta;
            attention += opt.AttentionDelta;
            if (opt.FavoriteTheme is { } fav) theme = fav;
            if (opt.GoalTag is not null) goal = opt.GoalTag;
        }

        // Gentle age calibration when starting from zero or older child catching up
        if (childAgeYears is <= 5)
            attention -= 10;
        else if (childAgeYears is >= 9)
            attention += 8;

        phono = Math.Clamp(phono, 0, 100);
        decoding = Math.Clamp(decoding, 0, 100);
        mirrorRisk = Math.Clamp(mirrorRisk, 0, 100);
        auditoryRisk = Math.Clamp(auditoryRisk, 0, 100);
        attention = Math.Clamp(attention, 0, 100);

        // Estimate starting reading level from decoding + phonology
        var composite = (decoding * 0.65) + (phono * 0.35);
        var estimatedLevel = composite switch
        {
            < 20 => ReadingLevel.PreSilabico,
            < 38 => ReadingLevel.Silabico,
            < 56 => ReadingLevel.SilabicoAlfabetico,
            < 74 => ReadingLevel.Alfabetico,
            < 88 => ReadingLevel.Ortografico,
            _ => ReadingLevel.Fluente,
        };

        // Never jump ahead of foundational phonics if auditory risk is severe and decoding is low
        if (auditoryRisk >= 75 && estimatedLevel > ReadingLevel.Silabico && decoding < 45)
            estimatedLevel = ReadingLevel.Silabico;

        // Recommended starting world (1..5)
        var startWorld = estimatedLevel switch
        {
            ReadingLevel.PreSilabico => 1,
            ReadingLevel.Silabico or ReadingLevel.SilabicoAlfabetico => 2,
            ReadingLevel.Alfabetico => 3,
            ReadingLevel.Ortografico => 4,
            ReadingLevel.Fluente => 5,
            _ => 1,
        };
        if (goal == "alfabetizacao_inicial" && startWorld > 2) startWorld = 1;
        if (goal == "remediacao_dislexia" && startWorld > 3) startWorld = 3;

        // Customize visual & audio presentation settings
        var visualAnswer = selectedOptionByQuestionId.GetValueOrDefault("q_visual");
        var attentionAnswer = selectedOptionByQuestionId.GetValueOrDefault("q_attention");

        var letterCase = visualAnswer == "vis_minuscula" && estimatedLevel >= ReadingLevel.Alfabetico
            ? LetterCase.Lower
            : LetterCase.Upper;

        var alwaysColorSyllables = visualAnswer == "vis_bastao_cor"
            || mirrorRisk >= 55
            || goal == "remediacao_dislexia";

        var speechSpeed = attentionAnswer == "att_short" || auditoryRisk >= 60
            ? SpeechSpeed.Slow
            : SpeechSpeed.Normal;

        var sessionLength = attentionAnswer switch
        {
            "att_short" => 6,
            "att_long" => 10,
            _ => attention < 38 ? 6 : attention > 75 ? 10 : 8,
        };

        var settings = new ProfileSettings
        {
            LetterCase = letterCase,
            AlwaysShowSyllableColors = alwaysColorSyllables,
            SpeechSpeed = speechSpeed,
            SessionLength = sessionLength,
            EffectsVolume = 0.8f,
            MusicVolume = 0.35f,
        };

        // Prioritize minigames matched to the child's cognitive profile
        var prioritized = new List<ExerciseType>();
        void AddUnique(ExerciseType t)
        {
            if (!prioritized.Contains(t)) prioritized.Add(t);
        }

        if (mirrorRisk >= 50 || goal == "remediacao_dislexia")
        {
            AddUnique(ExerciseType.MirrorLetters);
            AddUnique(ExerciseType.LetterTrace);
        }

        if (auditoryRisk >= 50)
        {
            AddUnique(ExerciseType.Rhyme);
            AddUnique(ExerciseType.SyllableCount);
            AddUnique(ExerciseType.WordListen);
        }

        switch (estimatedLevel)
        {
            case ReadingLevel.PreSilabico:
                AddUnique(ExerciseType.Rhyme);
                AddUnique(ExerciseType.SyllableCount);
                AddUnique(ExerciseType.LetterSound);
                AddUnique(ExerciseType.LetterTrace);
                break;
            case ReadingLevel.Silabico:
            case ReadingLevel.SilabicoAlfabetico:
                AddUnique(ExerciseType.LetterSound);
                AddUnique(ExerciseType.SyllableHunt);
                AddUnique(ExerciseType.LetterTrace);
                AddUnique(ExerciseType.WordBuild);
                break;
            case ReadingLevel.Alfabetico:
                AddUnique(ExerciseType.WordBuild);
                AddUnique(ExerciseType.WordRead);
                AddUnique(ExerciseType.WordListen);
                AddUnique(ExerciseType.MirrorLetters);
                break;
            case ReadingLevel.Ortografico:
                AddUnique(ExerciseType.WordBuild);
                AddUnique(ExerciseType.WordListen);
                AddUnique(ExerciseType.WordRead);
                AddUnique(ExerciseType.SyllableHunt);
                break;
            case ReadingLevel.Fluente:
                AddUnique(ExerciseType.SentenceRead);
                AddUnique(ExerciseType.WordRead);
                AddUnique(ExerciseType.WordListen);
                break;
        }

        var world = WorldCatalog.Get(startWorld);
        var headline = $"Comece pela Ilha {world.Id}: {world.Name} ({estimatedLevel.ChildTitle()})";

        var guidance = BuildGuidance(estimatedLevel, world, mirrorRisk, auditoryRisk, settings, goal);
        var initialDifficulty = estimatedLevel >= ReadingLevel.Alfabetico && mirrorRisk < 55 && auditoryRisk < 55 ? 2 : 1;

        var triageProfile = new TriageProfile
        {
            CompletedAt = now,
            Answers = new Dictionary<string, string>(selectedOptionByQuestionId),
            PhonologicalScore = phono,
            DecodingScore = decoding,
            VisualMirrorRisk = mirrorRisk,
            AuditoryDiscriminationRisk = auditoryRisk,
            AttentionStamina = attention,
            EstimatedLevel = estimatedLevel,
            RecommendedStartWorld = startWorld,
            FavoriteTheme = theme,
            PrimaryGoal = goal,
            RecommendPlacementTest = true,
            PrioritizedGames = prioritized,
            StartHeadline = headline,
            GuidanceSteps = guidance,
        };

        return new TriageEvaluation(triageProfile, settings, initialDifficulty);
    }

    /// <summary>Applies the triage customization directly onto a child's profile.</summary>
    public static void ApplyToProfile(ChildProfile profile, TriageEvaluation evaluation, bool markPlacementDone = false)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(evaluation);

        Curriculum.Curriculum.EnsureAllSkills(profile);

        profile.Triage = evaluation.Profile;
        profile.Settings.LetterCase = evaluation.RecommendedSettings.LetterCase;
        profile.Settings.AlwaysShowSyllableColors = evaluation.RecommendedSettings.AlwaysShowSyllableColors;
        profile.Settings.SpeechSpeed = evaluation.RecommendedSettings.SpeechSpeed;
        profile.Settings.SessionLength = evaluation.RecommendedSettings.SessionLength;
        profile.Settings.PreferredTheme = evaluation.Profile.FavoriteTheme;
        profile.PreferredExerciseTypes = [.. evaluation.Profile.PrioritizedGames];

        // Set initial difficulty gently on unattempted skills
        foreach (var state in profile.Skills.Values)
        {
            if (state.Attempts == 0)
                state.Difficulty = evaluation.InitialDifficulty;
        }

        if (markPlacementDone)
        {
            var level = evaluation.Profile.EstimatedLevel;
            profile.PlacementCompleted = true;
            profile.PlacementLevel ??= level;
            if (level > profile.Level)
                profile.Level = level;

            // Seed gentle priors consistent with estimated starting level
            foreach (var def in Curriculum.Curriculum.All)
            {
                if (!profile.Skills.TryGetValue(def.Id.Value, out var state) || state.Attempts > 0) continue;
                if (def.MinLevel < level)
                {
                    state.PKnown = Math.Max(state.PKnown, 0.90);
                    state.Mastered = true;
                }
                else if (def.MinLevel == level)
                {
                    state.PKnown = Math.Max(state.PKnown, 0.40);
                }
            }

            profile.UnlockedWorlds = ReadingLevelEstimator.ComputeUnlockedWorlds(profile);
            if (!profile.UnlockedWorlds.Contains(evaluation.Profile.RecommendedStartWorld))
            {
                profile.UnlockedWorlds.Add(evaluation.Profile.RecommendedStartWorld);
                profile.UnlockedWorlds.Sort();
            }
        }
    }

    private static List<string> BuildGuidance(
        ReadingLevel level,
        World world,
        int mirrorRisk,
        int auditoryRisk,
        ProfileSettings settings,
        string goal)
    {
        var list = new List<string>
        {
            $"Ponto de partida ideal: Ilha {world.Id} ({world.Name}) com sessões de {settings.SessionLength} desafios (~{settings.SessionLength} min/dia).",
        };

        if (settings.AlwaysShowSyllableColors)
            list.Add("Coloração alternada de sílabas (azul/vermelho) e letra bastão ativadas para aliviar o esforço visual da dislexia.");
        else if (settings.LetterCase == LetterCase.Lower)
            list.Add("Modo letra minúscula ativado para aproximar a prática dos livros escolares.");
        else
            list.Add("Letra bastão (MAIÚSCULA) com fonte Lexend ativada para máxima clareza na decodificação.");

        if (mirrorRisk >= 50)
            list.Add("Priorizamos 'Lagoa Espelhada' (b/d/p/q) e 'Areia Mágica' (traçado multissensorial) para vencer a simetria em espelho.");

        if (auditoryRisk >= 50)
            list.Add("Voz da Lalá ajustada para ritmo pausado, com foco em rimas, batidas de sílabas e pares mínimos (P/B, F/V, T/D).");

        if (level <= ReadingLevel.Silabico || goal == "alfabetizacao_inicial")
            list.Add("Dica para o adulto: celebre cada tentativa e repita os sons juntos em voz alta — o cérebro consolida melhor sem pressa.");
        else
            list.Add("Dica para o adulto: acompanhe os padrões de erro no Painel do Educador após 2 ou 3 sessões para ver a evolução real.");

        return list;
    }
}
