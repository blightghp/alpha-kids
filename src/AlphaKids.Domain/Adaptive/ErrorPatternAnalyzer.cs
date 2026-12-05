using AlphaKids.Domain.Common;
using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Progress;

namespace AlphaKids.Domain.Adaptive;

/// <summary>A flagged dyslexia-relevant error pattern detected across recent answers (docs/PEDAGOGY.md §4).</summary>
public sealed record DetectedErrorPattern(
    string Pattern,
    string Description,
    int Occurrences,
    IReadOnlyList<string> Examples,
    string Recommendation,
    SkillId RemediationSkill);

/// <summary>
/// Records recent child answers (capped at 60) and detects recurring dyslexia-relevant error patterns
/// over the last 30 answers (flagged when &gt;= 3 occurrences AND &gt;= 30 % of errors).
/// </summary>
public static class ErrorPatternAnalyzer
{
    public const int MaxStoredAnswers = 60;
    public const int AnalysisWindow = 30;
    public const int MinOccurrences = 3;
    public const double MinErrorShare = 0.30;

    public const string PatternMirror = "Espelhamento";
    public const string PatternVoicing = "SurdaSonora";
    public const string PatternVowels = "Vogais";
    public const string PatternSyllableOrder = "OrdemSilabas";
    public const string PatternDigraphs = "Digrafos";

    private static readonly (char A, char B)[] StrictMirrorPairs =
    [
        ('B', 'D'), ('P', 'Q'), ('D', 'Q'), ('N', 'U'), ('M', 'W'),
    ];

    private static readonly (char A, char B)[] VoicingCharPairs =
    [
        ('P', 'B'), ('T', 'D'), ('F', 'V'), ('C', 'G'), ('S', 'Z'), ('Ç', 'S'), ('X', 'J'),
    ];

    private static readonly (char A, char B)[] VowelPairs =
    [
        ('E', 'I'), ('O', 'U'),
    ];

    private static readonly (string A, string B)[] DigraphPairs =
    [
        ("CH", "X"),
        ("LH", "LI"),
        ("LH", "L"),
        ("NH", "NI"),
        ("NH", "N"),
        ("RR", "R"),
        ("SS", "S"),
        ("QU", "C"),
        ("QU", "K"),
        ("GU", "G"),
    ];

    /// <summary>Appends a compact answer record to <see cref="ChildProfile.RecentAnswers"/>, capping at 60.</summary>
    public static void Record(ChildProfile profile, ExerciseResult result, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(result);

        profile.RecentAnswers.Add(new AnswerRecord
        {
            At = now,
            SkillId = result.Exercise.Skill.Value,
            ExerciseType = result.Exercise.Type.ToString(),
            Expected = result.Exercise.Focus.ToUpperInvariant(),
            Wrong = result.WrongResponses.Select(w => w.ToUpperInvariant()).ToList(),
            FirstTryCorrect = result.FirstTryCorrect,
            Seconds = Math.Round(Math.Max(0, result.Duration.TotalSeconds), 2),
        });

        while (profile.RecentAnswers.Count > MaxStoredAnswers)
            profile.RecentAnswers.RemoveAt(0);
    }

    /// <summary>Classifies a single wrong response against an expected item, or returns null if uncategorized.</summary>
    public static string? Classify(string expected, string wrong, string exerciseType, string skillId)
    {
        string exp = NormalizeAccents(expected.Trim().ToUpperInvariant());
        string wrg = NormalizeAccents(wrong.Trim().ToUpperInvariant());

        if (string.IsNullOrEmpty(exp) || string.IsNullOrEmpty(wrg) || exp == wrg)
            return null;

        bool isMirrorContext = string.Equals(exerciseType, nameof(ExerciseType.MirrorLetters), StringComparison.OrdinalIgnoreCase)
            || string.Equals(skillId, "D.ESPELHADAS", StringComparison.OrdinalIgnoreCase);

        // 1. Syllable order in WordBuild (picked a valid syllable of the word in the wrong order, or reordered syllables)
        if (string.Equals(exerciseType, nameof(ExerciseType.WordBuild), StringComparison.OrdinalIgnoreCase))
        {
            if ((wrg.Length >= 2 && exp.Contains(wrg, StringComparison.Ordinal)) || IsAnagram(exp, wrg))
                return PatternSyllableOrder;
        }

        // 2. Digraph confusions (CH/X, LH/LI, NH/NI, RR/R, SS/S, QU/C, GU/G)
        if (IsDigraphConfusion(exp, wrg, skillId))
            return PatternDigraphs;

        // 3. Mirror letters (B/D, P/Q, D/Q, N/U, M/W, plus B/P in mirror context)
        if (IsMirrorConfusion(exp, wrg, isMirrorContext))
            return PatternMirror;

        // 4. Voicing / surdas vs. sonoras (P/B, T/D, F/V, C/G, S/Z, X/J, CH/J)
        if (IsVoicingConfusion(exp, wrg, skillId))
            return PatternVoicing;

        // 5. Vowel confusions (E/I, O/U)
        if (IsVowelConfusion(exp, wrg))
            return PatternVowels;

        return null;
    }

    /// <summary>Analyzes the last 30 answers and returns all flagged error patterns.</summary>
    public static IReadOnlyList<DetectedErrorPattern> Analyze(ChildProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        if (profile.RecentAnswers.Count == 0)
            return [];

        int start = Math.Max(0, profile.RecentAnswers.Count - AnalysisWindow);
        int totalErrors = 0;

        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var examples = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var skillVotes = new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);

        for (int i = start; i < profile.RecentAnswers.Count; i++)
        {
            var answer = profile.RecentAnswers[i];
            if (answer.FirstTryCorrect)
                continue;

            totalErrors++;
            var matchedThisAnswer = new HashSet<string>(StringComparer.Ordinal);

            foreach (var wrong in answer.Wrong)
            {
                string? pattern = Classify(answer.Expected, wrong, answer.ExerciseType, answer.SkillId);
                if (pattern is null)
                    continue;

                if (!examples.TryGetValue(pattern, out var exList))
                {
                    exList = [];
                    examples[pattern] = exList;
                }

                string sample = $"{answer.Expected} → {wrong}";
                if (exList.Count < 5 && !exList.Contains(sample, StringComparer.OrdinalIgnoreCase))
                    exList.Add(sample);

                if (matchedThisAnswer.Add(pattern))
                {
                    counts[pattern] = counts.TryGetValue(pattern, out int c) ? c + 1 : 1;

                    if (!skillVotes.TryGetValue(pattern, out var votes))
                    {
                        votes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                        skillVotes[pattern] = votes;
                    }

                    if (!string.IsNullOrWhiteSpace(answer.SkillId))
                        votes[answer.SkillId] = votes.TryGetValue(answer.SkillId, out int v) ? v + 1 : 1;
                }
            }
        }

        if (totalErrors == 0)
            return [];

        var detected = new List<DetectedErrorPattern>();

        foreach (var (pattern, occurrences) in counts)
        {
            double share = (double)occurrences / totalErrors;
            if (occurrences < MinOccurrences || share < MinErrorShare)
                continue;

            var exList = examples.TryGetValue(pattern, out var list) ? list : [];
            var votes = skillVotes.TryGetValue(pattern, out var v) ? v : null;
            detected.Add(BuildReport(pattern, occurrences, exList, votes));
        }

        return detected.OrderByDescending(p => p.Occurrences).ToList();
    }

    private static DetectedErrorPattern BuildReport(
        string pattern,
        int occurrences,
        IReadOnlyList<string> examples,
        Dictionary<string, int>? skillVotes) => pattern switch
    {
        PatternMirror => new(
            PatternMirror,
            "Troca visual entre letras espelhadas (como B/D, P/Q, N/U ou M/W).",
            occurrences,
            examples,
            "Praticar jogos de discriminação visual na Lagoa Espelhada e o traçado tátil na Areia Mágica, destacando o lado da barriguinha de cada letra.",
            new SkillId("D.ESPELHADAS")),

        PatternVoicing => new(
            PatternVoicing,
            "Confusão entre sons surdos e sonoros (como P/B, T/D, F/V, C/G, S/Z ou X/J).",
            occurrences,
            examples,
            "Brincar de sentir a vibração na garganta ao falar pares como PATO/BATO e FACA/VACA, reforçando a Pescaria Junina com pares mínimos.",
            new SkillId("D.SURDAS_SONORAS")),

        PatternVowels => new(
            PatternVowels,
            "Confusão entre vogais próximas (E/I ou O/U).",
            occurrences,
            examples,
            "Retomar os sons das vogais na Praia das Vogais exagerando o formato da boca em frente ao espelho (sorriso no I, biquinho no U).",
            PickVowelRemediationSkill(examples)),

        PatternSyllableOrder => new(
            PatternSyllableOrder,
            "Reconhece as sílabas da palavra, mas troca a ordem ao montar.",
            occurrences,
            examples,
            "Praticar o Trem das Sílabas batendo palmas na sequência da palavra (primeira, segunda, última sílaba) com palavras de 2 sílabas.",
            new SkillId("W.CVCV")),

        PatternDigraphs => new(
            PatternDigraphs,
            "Dificuldade na leitura ou escrita de dígrafos (CH, LH, NH, RR, SS, QU/GU).",
            occurrences,
            examples,
            "Destacar em cor diferente os pares de letras que formam um único som e revisar as sílabas complexas no Rio dos Botos.",
            PickDigraphRemediationSkill(skillVotes)),

        _ => new(
            pattern,
            "Padrão de erro identificado nas últimas atividades.",
            occurrences,
            examples,
            "Revisar as habilidades recentes em sessões curtas e acolhedoras.",
            new SkillId("W.CVCV")),
    };

    private static SkillId PickVowelRemediationSkill(IReadOnlyList<string> examples)
    {
        int ei = examples.Count(e => e.Contains('E') || e.Contains('I'));
        int ou = examples.Count(e => e.Contains('O') || e.Contains('U'));
        return ou > ei ? new SkillId("L.O") : new SkillId("L.E");
    }

    private static SkillId PickDigraphRemediationSkill(Dictionary<string, int>? skillVotes)
    {
        if (skillVotes is not null)
        {
            var topDigraph = skillVotes
                .Where(kv => kv.Key.StartsWith("G.", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(kv => kv.Value)
                .FirstOrDefault();

            if (!string.IsNullOrEmpty(topDigraph.Key))
                return new SkillId(topDigraph.Key);
        }

        return new SkillId("G.CH");
    }

    private static bool IsMirrorConfusion(string exp, string wrg, bool allowBpAsMirror)
    {
        if (exp.Length != wrg.Length)
            return false;

        int diffs = 0;
        bool hasMirrorDiff = false;
        for (int i = 0; i < exp.Length; i++)
        {
            if (exp[i] == wrg[i])
                continue;

            diffs++;
            if (MatchesPair(exp[i], wrg[i], StrictMirrorPairs)
                || (allowBpAsMirror && MatchesSinglePair(exp[i], wrg[i], 'B', 'P')))
            {
                hasMirrorDiff = true;
            }
            else
            {
                return false;
            }
        }

        return diffs >= 1 && diffs <= 2 && hasMirrorDiff;
    }

    private static bool IsVoicingConfusion(string exp, string wrg, string skillId)
    {
        // Special CH <-> J contrast (e.g. CHATO <-> JATO, CHA <-> JA)
        if ((exp.Replace("CH", "J") == wrg && exp.Contains("CH", StringComparison.Ordinal))
            || (wrg.Replace("CH", "J") == exp && wrg.Contains("CH", StringComparison.Ordinal)))
        {
            return true;
        }

        if (exp.Length != wrg.Length)
            return false;

        int diffs = 0;
        for (int i = 0; i < exp.Length; i++)
        {
            if (exp[i] == wrg[i])
                continue;

            diffs++;
            if (!MatchesPair(exp[i], wrg[i], VoicingCharPairs))
                return false;
        }

        if (diffs >= 1 && diffs <= 2)
            return true;

        return string.Equals(skillId, "D.SURDAS_SONORAS", StringComparison.OrdinalIgnoreCase) && exp != wrg;
    }

    private static bool IsVowelConfusion(string exp, string wrg)
    {
        if (exp.Length != wrg.Length)
            return false;

        int diffs = 0;
        for (int i = 0; i < exp.Length; i++)
        {
            if (exp[i] == wrg[i])
                continue;

            diffs++;
            if (!MatchesPair(exp[i], wrg[i], VowelPairs))
                return false;
        }

        return diffs >= 1 && diffs <= 2;
    }

    private static bool IsDigraphConfusion(string exp, string wrg, string skillId)
    {
        foreach (var (a, b) in DigraphPairs)
        {
            if ((exp.Contains(a, StringComparison.Ordinal) && exp.Replace(a, b) == wrg)
                || (wrg.Contains(a, StringComparison.Ordinal) && wrg.Replace(a, b) == exp))
            {
                return true;
            }
        }

        if (skillId.StartsWith("G.", StringComparison.OrdinalIgnoreCase))
        {
            string key = skillId[2..];
            if (key == "QU_GU")
            {
                if (exp.Contains("QU", StringComparison.Ordinal) || exp.Contains("GU", StringComparison.Ordinal))
                    return true;
            }
            else if (exp.Contains(key, StringComparison.Ordinal) && !wrg.Contains(key, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool MatchesPair(char a, char b, (char A, char B)[] pairs)
    {
        foreach (var (pA, pB) in pairs)
        {
            if (MatchesSinglePair(a, b, pA, pB))
                return true;
        }

        return false;
    }

    private static bool MatchesSinglePair(char a, char b, char pA, char pB) =>
        (a == pA && b == pB) || (a == pB && b == pA);

    private static bool IsAnagram(string a, string b)
    {
        if (a.Length != b.Length || a.Length < 3)
            return false;

        char[] ca = a.ToCharArray();
        char[] cb = b.ToCharArray();
        Array.Sort(ca);
        Array.Sort(cb);
        return ca.SequenceEqual(cb);
    }

    private static string NormalizeAccents(string text)
    {
        Span<char> buffer = text.Length <= 64 ? stackalloc char[text.Length] : new char[text.Length];
        for (int i = 0; i < text.Length; i++)
        {
            buffer[i] = text[i] switch
            {
                'Á' or 'Â' or 'Ã' or 'À' => 'A',
                'É' or 'Ê' => 'E',
                'Í' => 'I',
                'Ó' or 'Ô' or 'Õ' => 'O',
                'Ú' => 'U',
                _ => text[i],
            };
        }

        return new string(buffer);
    }
}
