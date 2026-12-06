using System.Globalization;
using System.Security;
using System.Text;
using AlphaKids.Domain.Curriculum;
using AlphaKids.Domain.Progress;

namespace AlphaKids.Infrastructure.Speech;

/// <summary>
/// Preprocesses Brazilian Portuguese text for natural speech fluency, produces clean synchronized
/// closed-caption subtitles, and constructs W3C SSML 1.1 documents tuned per <see cref="VoicePersona"/>
/// and <see cref="SpeechSpeed"/>.
/// </summary>
public static class SsmlProsodyBuilder
{
    private static readonly CultureInfo PtBrCulture = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Maximum allowed characters per spoken utterance (CWE-770 memory/audio DoS bound).</summary>
    public const int MaxSpeechLength = 600;

    private static readonly Dictionary<string, string> UpperDigraphNamesPtBr = new(StringComparer.Ordinal)
    {
        ["CH"] = "cê agá",
        ["LH"] = "éle agá",
        ["NH"] = "éne agá",
        ["RR"] = "érre érre",
        ["SS"] = "ésse ésse",
        ["QU"] = "quê u",
        ["GU"] = "gê u",
    };

    private static readonly Dictionary<string, string> AcronymPronunciationsPtBr = new(StringComparer.Ordinal)
    {
        ["LGPD"] = "éle gê pê dê",
        ["AEE"] = "á é é",
        ["ECA"] = "éca",
        ["ZDP"] = "zê dê pê",
    };

    /// <summary>
    /// Explicit open-vowel pt-BR spoken forms for isolated literacy syllables (Stage P-02).
    /// Prevents Windows OneCore/SAPI5 from spelling isolated syllables like "BA" or "LHA" as acronyms
    /// ("bê-á" / "éle-agá-á") or clipping them into unintelligible unstressed fragments.
    /// </summary>
    private static readonly Dictionary<string, string> IsolatedSyllablePhonicsPtBr = new(StringComparer.OrdinalIgnoreCase)
    {
        // Digraph families (CH, LH, NH, QU, GU, RR, SS) — highest risk of acronym spelling
        ["CHA"] = "chá", ["CHE"] = "xê", ["CHI"] = "xí", ["CHO"] = "xô", ["CHU"] = "xú",
        ["LHA"] = "lhá", ["LHE"] = "lhê", ["LHI"] = "lhí", ["LHO"] = "lhô", ["LHU"] = "lhú",
        ["NHA"] = "nhá", ["NHE"] = "nhê", ["NHI"] = "nhí", ["NHO"] = "nhô", ["NHU"] = "nhú",
        ["QUA"] = "quá", ["QUE"] = "quê", ["QUI"] = "quí", ["QUO"] = "quô",
        ["GUA"] = "guá", ["GUE"] = "guê", ["GUI"] = "guí", ["GUO"] = "guô",
        ["RRA"] = "rá", ["RRE"] = "rê", ["RRI"] = "rí", ["RRO"] = "rô", ["RRU"] = "rú",
        ["SSA"] = "sá", ["SSE"] = "sê", ["SSI"] = "sí", ["SSO"] = "sô", ["SSU"] = "sú",
        // Canonical CV families
        ["BA"] = "bá", ["BE"] = "bê", ["BI"] = "bí", ["BO"] = "bó", ["BU"] = "bú",
        ["CA"] = "cá", ["CE"] = "sê", ["CI"] = "sí", ["CO"] = "có", ["CU"] = "cú",
        ["DA"] = "dá", ["DE"] = "dê", ["DI"] = "dí", ["DO"] = "dó", ["DU"] = "dú",
        ["FA"] = "fá", ["FE"] = "fê", ["FI"] = "fí", ["FO"] = "fó", ["FU"] = "fú",
        ["GA"] = "gá", ["GE"] = "jê", ["GI"] = "jí", ["GO"] = "gó", ["GU"] = "gú",
        ["JA"] = "já", ["JE"] = "jê", ["JI"] = "jí", ["JO"] = "jó", ["JU"] = "jú",
        ["LA"] = "lá", ["LE"] = "lê", ["LI"] = "lí", ["LO"] = "ló", ["LU"] = "lú",
        ["MA"] = "má", ["ME"] = "mê", ["MI"] = "mí", ["MO"] = "mó", ["MU"] = "mú",
        ["NA"] = "ná", ["NE"] = "nê", ["NI"] = "ní", ["NO"] = "nó", ["NU"] = "nú",
        ["PA"] = "pá", ["PE"] = "pé", ["PI"] = "pí", ["PO"] = "pó", ["PU"] = "pú",
        ["RA"] = "rá", ["RE"] = "rê", ["RI"] = "rí", ["RO"] = "ró", ["RU"] = "rú",
        ["SA"] = "sá", ["SE"] = "sê", ["SI"] = "sí", ["SO"] = "só", ["SU"] = "sú",
        ["TA"] = "tá", ["TE"] = "tê", ["TI"] = "tí", ["TO"] = "tó", ["TU"] = "tú",
        ["VA"] = "vá", ["VE"] = "vê", ["VI"] = "ví", ["VO"] = "vó", ["VU"] = "vú",
        ["XA"] = "xá", ["XE"] = "xê", ["XI"] = "xí", ["XO"] = "xó", ["XU"] = "xú",
        ["ZA"] = "zá", ["ZE"] = "zê", ["ZI"] = "zí", ["ZO"] = "zó", ["ZU"] = "zú",
        ["ÇA"] = "sá", ["ÇO"] = "só", ["ÇU"] = "sú",
        // Common CCV blends
        ["BRA"] = "brá", ["BRE"] = "brê", ["BRI"] = "brí", ["BRO"] = "bró", ["BRU"] = "brú",
        ["CRA"] = "crá", ["CRE"] = "crê", ["CRI"] = "crí", ["CRO"] = "cró", ["CRU"] = "crú",
        ["DRA"] = "drá", ["DRE"] = "drê", ["DRI"] = "drí", ["DRO"] = "dró", ["DRU"] = "drú",
        ["FRA"] = "frá", ["FRE"] = "frê", ["FRI"] = "frí", ["FRO"] = "fró", ["FRU"] = "frú",
        ["GRA"] = "grá", ["GRE"] = "grê", ["GRI"] = "grí", ["GRO"] = "gró", ["GRU"] = "grú",
        ["PRA"] = "prá", ["PRE"] = "prê", ["PRI"] = "prí", ["PRO"] = "pró", ["PRU"] = "prú",
        ["TRA"] = "trá", ["TRE"] = "trê", ["TRI"] = "trí", ["TRO"] = "tró", ["TRU"] = "trú",
        ["BLA"] = "blá", ["CLA"] = "clá", ["FLA"] = "flá", ["GLA"] = "glá", ["PLA"] = "plá",
    };

    /// <summary>
    /// Builds clean, grammatically faithful pt-BR display text for synchronized on-screen subtitles:
    /// strips illegal control characters, collapses whitespace, and preserves natural spelling and punctuation.
    /// </summary>
    public static string BuildDisplaySubtitle(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var trimmed = text.Trim();
        var sb = new StringBuilder(Math.Min(trimmed.Length, MaxSpeechLength));
        var prevSpace = false;

        foreach (var ch in trimmed)
        {
            if (sb.Length >= MaxSpeechLength)
            {
                break;
            }

            if (char.IsWhiteSpace(ch))
            {
                if (!prevSpace && sb.Length > 0)
                {
                    sb.Append(' ');
                    prevSpace = true;
                }

                continue;
            }

            // Strip XML 1.0 illegal control characters and non-character codepoints (CWE-91)
            if (ch < 0x20 || ch == 0x7F || ch is '\uFFFE' or '\uFFFF')
            {
                continue;
            }

            sb.Append(ch);
            prevSpace = false;
        }

        var clean = sb.ToString().Trim();
        return clean;
    }

    /// <summary>
    /// Normalizes whitespace, strips illegal XML 1.0 control characters (CWE-91), clamps length,
    /// fixes pt-BR phonics pronunciation traps (e.g. "E de elefante" -> "É, de elefante",
    /// "O de ovo" -> "Ó, de ovo", digraph names CH/LH/NH/RR/SS, cloze masks "___"),
    /// and converts ALL-CAPS literacy words (e.g. "BOLA", "SAPO") to lowercase pt-BR
    /// so speech engines read them fluidly instead of spelling them letter by letter.
    /// </summary>
    public static string PreprocessForSpeech(string text)
    {
        var clean = BuildDisplaySubtitle(text);
        if (clean.Length == 0)
        {
            return string.Empty;
        }

        // Replace cloze blank masks ("___" or "__") so TTS never reads "underline"
        if (clean.Contains('_'))
        {
            clean = ReplaceClozeMasks(clean);
            if (clean.Length == 0)
            {
                return string.Empty;
            }
        }

        // Replace slash pairs like "QU/GU", "P/B", "B/D" into smooth spoken pt-BR "e"
        if (clean.Contains('/'))
        {
            clean = NormalizeSlashPairs(clean);
        }

        // If the entire utterance is a single Latin letter (e.g. "E", "O", "B", "H"), speak its clear pt-BR name!
        if (clean.Length == 1 && IsAsciiLetter(clean[0]))
        {
            return Lexicon.LetterSpeech(clean);
        }

        // If the entire utterance is a standalone canonical syllable (e.g. "BA", "LHA", "NHA", "CHA"),
        // speak it as a crisp open speech syllable instead of letting OS TTS read it as an acronym!
        var bareSyllable = clean.TrimEnd('.', '!', '?');
        if (bareSyllable.Length is >= 2 and <= 3
            && !bareSyllable.Contains(' ')
            && IsolatedSyllablePhonicsPtBr.TryGetValue(bareSyllable, out var spokenSyllable))
        {
            return spokenSyllable;
        }

        // Token-aware pt-BR literacy normalization (O(N), zero regex backtracking)
        return NormalizeTokensForPtBrSpeech(clean);
    }

    /// <summary>
    /// Builds a W3C SSML 1.1 document with natural pt-BR phrasing breaks and optional rate/pitch prosody.
    /// </summary>
    public static string BuildSsml(
        string text,
        VoicePersona persona,
        SpeechSpeed speed,
        bool includeRateAndPitchAttributes = true)
    {
        var clean = PreprocessForSpeech(text);
        if (clean.Length == 0)
        {
            return string.Empty;
        }

        var desc = VoicePersonaCatalog.Get(persona);
        var effectiveRate = VoicePersonaCatalog.ComputeEffectiveRate(persona, speed);
        var escapedBody = InsertNaturalBreaks(SecurityElement.Escape(clean) ?? clean);

        var sb = new StringBuilder(escapedBody.Length + 180);
        sb.Append("<speak version='1.0' xmlns='http://www.w3.org/2001/10/synthesis' xml:lang='pt-BR'>");

        if (includeRateAndPitchAttributes)
        {
            var rateAttr = effectiveRate.ToString("0.00", CultureInfo.InvariantCulture);
            var pitchSign = desc.PitchPercent >= 0 ? "+" : "";
            var pitchAttr = string.Create(CultureInfo.InvariantCulture, $"{pitchSign}{desc.PitchPercent}%");
            sb.Append("<prosody rate='").Append(rateAttr).Append("' pitch='").Append(pitchAttr).Append("'>");
            sb.Append(escapedBody);
            sb.Append("</prosody>");
        }
        else
        {
            sb.Append(escapedBody);
        }

        sb.Append("</speak>");
        return sb.ToString();
    }

    /// <summary>
    /// Maps <see cref="SpeechSpeed"/> to natural SAPI5 integer rates (-10..+10) centered at 0 (1.00x)
    /// used ONLY in plain-text fallback when SSML prosody is not active (prevents double-rate speeding).
    /// </summary>
    public static int MapSapi5Rate(VoicePersona persona, SpeechSpeed speed)
    {
        _ = persona;
        return speed switch
        {
            SpeechSpeed.Slow => -1,
            SpeechSpeed.Normal => 0,
            SpeechSpeed.Fast => 1,
            _ => 0,
        };
    }

    private static string ReplaceClozeMasks(string input)
    {
        var sb = new StringBuilder(input.Length);
        var i = 0;
        while (i < input.Length)
        {
            if (input[i] == '_')
            {
                while (i < input.Length && input[i] == '_')
                {
                    i++;
                }

                if (sb.Length > 0 && sb[^1] != ' ')
                {
                    sb.Append(' ');
                }

                continue;
            }

            sb.Append(input[i]);
            i++;
        }

        return BuildDisplaySubtitle(sb.ToString());
    }

    private static string NormalizeSlashPairs(string input)
    {
        var sb = new StringBuilder(input.Length + 16);
        for (var i = 0; i < input.Length; i++)
        {
            if (input[i] == '/' && i > 0 && i + 1 < input.Length && char.IsLetter(input[i - 1]) && char.IsLetter(input[i + 1]))
            {
                sb.Append(", ");
            }
            else
            {
                sb.Append(input[i]);
            }
        }

        return sb.ToString();
    }

    private static string NormalizeTokensForPtBrSpeech(string clean)
    {
        // Detect if the entire sentence is ALL-CAPS (e.g. "O SAPO PULA.") so normal words don't get spelled out
        var hasLetter = false;
        var hasLower = false;
        foreach (var ch in clean)
        {
            if (char.IsLetter(ch))
            {
                hasLetter = true;
                if (char.IsLower(ch))
                {
                    hasLower = true;
                    break;
                }
            }
        }

        var entireInputAllCaps = hasLetter && !hasLower;

        // Parse into alternating letter-word tokens and separator chunks
        var tokens = new List<(string Text, bool IsWord)>();
        var idx = 0;
        while (idx < clean.Length)
        {
            var isWord = char.IsLetter(clean[idx]);
            var start = idx;
            while (idx < clean.Length && char.IsLetter(clean[idx]) == isWord)
            {
                idx++;
            }

            tokens.Add((clean[start..idx], isWord));
        }

        var sb = new StringBuilder(clean.Length + 24);
        string? prevWordLower = null;

        for (var t = 0; t < tokens.Count; t++)
        {
            var (tok, isWord) = tokens[t];
            if (!isWord)
            {
                sb.Append(tok);
                continue;
            }

            var nextWordLower = FindNextWordLower(tokens, t);
            var isAllUpperToken = IsAllUpper(tok);

            // 1. Standalone phonics letter cues: "A de abacaxi", "E de elefante", "O de ovo", "B de bola"
            if (tok.Length == 1 && IsAsciiLetter(tok[0]))
            {
                var isKeywordCue = string.Equals(nextWordLower, "de", StringComparison.Ordinal)
                    && (prevWordLower is null || prevWordLower is "letra" or "vogal" or "consoante" or "som" or "com");
                var isAfterLetterCue = prevWordLower is "letra" or "vogal" or "consoante"
                    || (prevWordLower == "com" && t >= 2 && IsPreviousWord(tokens, t, "começa"));
                var isExplicitUpperInMixedSentence = !entireInputAllCaps
                    && char.IsUpper(tok[0])
                    && (IsFollowedByCommaOrConjunctionLetter(tokens, t)
                        || (tok[0] is not ('A' or 'E' or 'O') && t > 0));

                if (isKeywordCue)
                {
                    sb.Append(Lexicon.LetterSpeech(tok));
                    sb.Append(',');
                    prevWordLower = tok.ToLower(PtBrCulture);
                    continue;
                }

                if (isAfterLetterCue || isExplicitUpperInMixedSentence)
                {
                    sb.Append(Lexicon.LetterSpeech(tok));
                    prevWordLower = tok.ToLower(PtBrCulture);
                    continue;
                }
            }

            // 2. Standalone uppercase Brazilian digraph names in mixed-case UI prompts (e.g. "CH e LH", "Dígrafo NH")
            if (!entireInputAllCaps && isAllUpperToken && UpperDigraphNamesPtBr.TryGetValue(tok, out var digraphSpoken))
            {
                sb.Append(digraphSpoken);
                prevWordLower = tok.ToLower(PtBrCulture);
                continue;
            }

            // 3. Known institutional/pedagogical acronyms
            if (isAllUpperToken && AcronymPronunciationsPtBr.TryGetValue(tok, out var acronymSpoken))
            {
                sb.Append(acronymSpoken);
                prevWordLower = tok.ToLower(PtBrCulture);
                continue;
            }

            // 3b. Explicit syllable cue in prompts ("sílaba BA", "som LHA", "a sílaba NHA")
            if (prevWordLower is "sílaba" or "silaba" or "família" or "familia"
                && tok.Length is >= 2 and <= 3
                && IsolatedSyllablePhonicsPtBr.TryGetValue(tok, out var inlineSyllable))
            {
                sb.Append(inlineSyllable);
                prevWordLower = tok.ToLower(PtBrCulture);
                continue;
            }

            // 4. Lowercase ALL-CAPS literacy words (length >= 2) or entire ALL-CAPS sentences so TTS reads them fluidly
            if (entireInputAllCaps || (isAllUpperToken && tok.Length >= 2))
            {
                sb.Append(tok.ToLower(PtBrCulture));
            }
            else
            {
                sb.Append(tok);
            }

            prevWordLower = tok.ToLower(PtBrCulture);
        }

        return sb.ToString();
    }

    private static string? FindNextWordLower(List<(string Text, bool IsWord)> tokens, int currentIndex)
    {
        for (var i = currentIndex + 1; i < tokens.Count; i++)
        {
            if (tokens[i].IsWord)
            {
                return tokens[i].Text.ToLower(PtBrCulture);
            }
        }

        return null;
    }

    private static bool IsPreviousWord(List<(string Text, bool IsWord)> tokens, int currentIndex, string expectedLower)
    {
        var wordsSeen = 0;
        for (var i = currentIndex - 1; i >= 0; i--)
        {
            if (!tokens[i].IsWord)
            {
                continue;
            }

            wordsSeen++;
            if (wordsSeen == 2)
            {
                return string.Equals(tokens[i].Text.ToLower(PtBrCulture), expectedLower, StringComparison.Ordinal);
            }
        }

        return false;
    }

    private static bool IsFollowedByCommaOrConjunctionLetter(List<(string Text, bool IsWord)> tokens, int currentIndex)
    {
        // Matches patterns like "A e E", "B, D, P e Q", "F, V, M e N"
        if (currentIndex + 2 < tokens.Count)
        {
            var sep = tokens[currentIndex + 1].Text;
            var nextTok = tokens[currentIndex + 2];
            if (nextTok.IsWord && nextTok.Text.Length == 1 && char.IsUpper(nextTok.Text[0]) && sep.Contains(','))
            {
                return true;
            }

            if (nextTok.IsWord && string.Equals(nextTok.Text, "e", StringComparison.Ordinal)
                && currentIndex + 4 < tokens.Count
                && tokens[currentIndex + 4].IsWord
                && tokens[currentIndex + 4].Text.Length == 1
                && char.IsUpper(tokens[currentIndex + 4].Text[0]))
            {
                return true;
            }
        }

        // Also match the trailing letter in "... e Q" or "... e U"
        if (currentIndex >= 4
            && tokens[currentIndex - 2].IsWord
            && string.Equals(tokens[currentIndex - 2].Text, "e", StringComparison.Ordinal)
            && tokens[currentIndex - 4].IsWord
            && tokens[currentIndex - 4].Text.Length == 1
            && char.IsUpper(tokens[currentIndex - 4].Text[0]))
        {
            return true;
        }

        return false;
    }

    private static bool IsAllUpper(string token)
    {
        foreach (var ch in token)
        {
            if (char.IsLetter(ch) && !char.IsUpper(ch))
            {
                return false;
            }
        }

        return token.Length > 0;
    }

    private static bool IsAsciiLetter(char ch) =>
        (ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z');

    private static string InsertNaturalBreaks(string xmlEscaped)
    {
        // Replace dashes, ellipses and colons with crisp, human-length prosody micro-breaks
        var s = xmlEscaped.Replace(" — ", "<break time='115ms'/>", StringComparison.Ordinal);
        s = s.Replace("...", "<break time='130ms'/>", StringComparison.Ordinal);
        s = s.Replace(": ", ":<break time='85ms'/> ", StringComparison.Ordinal);
        s = s.Replace("; ", ";<break time='100ms'/> ", StringComparison.Ordinal);
        return s;
    }
}
