using System.Globalization;
using System.Security;
using System.Text;
using AlphaKids.Domain.Progress;

namespace AlphaKids.Infrastructure.Speech;

/// <summary>
/// Preprocesses Brazilian Portuguese text for natural speech fluency and constructs W3C SSML 1.1 documents
/// tuned per <see cref="VoicePersona"/> and <see cref="SpeechSpeed"/>.
/// </summary>
public static class SsmlProsodyBuilder
{
    private static readonly CultureInfo PtBrCulture = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Maximum allowed characters per spoken utterance (CWE-770 memory/audio DoS bound).</summary>
    public const int MaxSpeechLength = 600;

    /// <summary>
    /// Normalizes whitespace, strips illegal XML 1.0 control characters (CWE-91), clamps length,
    /// and converts ALL-CAPS literacy tokens (e.g. "BOLA", "SAPO") to lowercase pt-BR
    /// so speech engines read them as natural words instead of spelling them letter by letter.
    /// </summary>
    public static string PreprocessForSpeech(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var trimmed = text.Trim();
        var normalized = new StringBuilder(Math.Min(trimmed.Length, MaxSpeechLength));
        var prevSpace = false;

        foreach (var ch in trimmed)
        {
            if (normalized.Length >= MaxSpeechLength)
            {
                break;
            }

            if (char.IsWhiteSpace(ch))
            {
                if (!prevSpace && normalized.Length > 0)
                {
                    normalized.Append(' ');
                    prevSpace = true;
                }

                continue;
            }

            // Strip XML 1.0 illegal control characters and non-character codepoints
            if (ch < 0x20 || ch == 0x7F || ch is '\uFFFE' or '\uFFFF')
            {
                continue;
            }

            normalized.Append(ch);
            prevSpace = false;
        }

        var clean = normalized.ToString().Trim();
        if (clean.Length == 0)
        {
            return string.Empty;
        }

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

        if (hasLetter && !hasLower)
        {
            return clean.ToLower(PtBrCulture);
        }

        var result = new StringBuilder(clean.Length);
        var i = 0;
        while (i < clean.Length)
        {
            if (!char.IsLetter(clean[i]))
            {
                result.Append(clean[i]);
                i++;
                continue;
            }

            var start = i;
            var allUpper = true;
            while (i < clean.Length && char.IsLetter(clean[i]))
            {
                if (!char.IsUpper(clean[i]))
                {
                    allUpper = false;
                }

                i++;
            }

            var length = i - start;
            var word = clean.AsSpan(start, length);
            if (allUpper && length >= 2)
            {
                result.Append(word.ToString().ToLower(PtBrCulture));
            }
            else
            {
                result.Append(word);
            }
        }

        return result.ToString();
    }

    /// <summary>
    /// Builds a W3C SSML 1.1 document with natural pt-BR phrasing breaks and persona-specific rate/pitch prosody.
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

    /// <summary>Maps <see cref="SpeechSpeed"/> to crisp, non-dragged SAPI5 integer rates (-10..+10).</summary>
    public static int MapSapi5Rate(VoicePersona persona, SpeechSpeed speed)
    {
        var baseOffset = persona switch
        {
            VoicePersona.LalaJovem => 2,
            VoicePersona.LucasJovem => 2,
            VoicePersona.BiaSuave => 1,
            _ => 2,
        };

        return speed switch
        {
            SpeechSpeed.Slow => Math.Clamp(baseOffset - 2, -1, 6),   // 0 (clear, never dragged)
            SpeechSpeed.Normal => Math.Clamp(baseOffset, 1, 6),      // +1..+2 (fluid human pace)
            SpeechSpeed.Fast => Math.Clamp(baseOffset + 2, 2, 6),    // +3..+4 (energetic)
            _ => baseOffset,
        };
    }

    private static string InsertNaturalBreaks(string xmlEscaped)
    {
        // Replace long pauses (" — " and "...") with crisp, human-length micro-breaks instead of robotic dead pauses.
        var s = xmlEscaped.Replace(" — ", "<break time='130ms'/>", StringComparison.Ordinal);
        s = s.Replace("...", "<break time='140ms'/>", StringComparison.Ordinal);
        return s;
    }
}
