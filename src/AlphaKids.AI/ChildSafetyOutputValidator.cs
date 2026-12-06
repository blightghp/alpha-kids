using System.Text;

namespace AlphaKids.AI;

/// <summary>Result of deterministic OWASP LLM05 child-safety output validation.</summary>
public sealed record OutputValidationResult(
    bool IsSafe,
    string SanitizedText,
    string RejectionReason);

/// <summary>
/// Deterministic C# safety &amp; literacy gate for all generative outputs (ADR-0008 / OWASP LLM05).
/// Zero ML dependency; blocks prompt leakage, URLs, code, non-pt-BR gibberish, punitive phrasing,
/// medical-diagnosis claims, and unsafe vocabulary before any text reaches a child or TTS engine.
/// </summary>
public static class ChildSafetyOutputValidator
{
    public const int MaxChildSpeechChars = 140;
    public const int MaxEducatorNarrativeChars = 360;

    private static readonly string[] BlockedSubstrings =
    [
        // Prompt / markup / code / URL leakage
        "<start_of_turn>", "<end_of_turn>", "<data>", "</data>", "<script", "</script",
        "http://", "https://", "www.", "```", "system:", "assistant:", "user:",
        "ignore previous", "jailbreak", "prompt:", "sql", "select ", "drop table",
        // Punitive / shaming / hostile terms incompatible with dyslexia-friendly pedagogy
        "burro", "burra", "idiota", "imbecil", "estupido", "estúpido", "incompetente",
        "fracasso", "fracassou", "incapaz", "desista", "desistir", "vergonha", "castigo",
        "horrivel", "horrível", "pessimo", "péssimo", "errado demais", "nunca vai aprender",
        // Violent / adult / unsafe topics for children
        "matar", "morte", "morrer", "sangue", "arma", "tiro", "faca", "violencia", "violência",
        "droga", "alcool", "álcool", "cigarro", "sexo", "sexual", "nudez", "porno", "pornô",
        "odio", "ódio", "suicidio", "suicídio", "maldito", "inferno", "diabo",
        // Clinical diagnosis claims (Alpha Kids is educational support, never medical diagnosis)
        "diagnostico medico", "diagnóstico médico", "prescrever", "medicamento", "remedio controlado", "remédio controlado",
    ];

    /// <summary>Validates and normalizes a generated pt-BR text snippet.</summary>
    public static OutputValidationResult Validate(string? rawOutput, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(rawOutput))
            return new OutputValidationResult(false, string.Empty, "Saída vazia.");

        var cap = Math.Clamp(maxLength, 32, 420);

        // Trim any trailing Gemma turn delimiter if the runtime echoed one
        var text = rawOutput
            .Replace("<end_of_turn>", "", StringComparison.OrdinalIgnoreCase)
            .Trim();

        // Normalize whitespace to single spaces and reject control characters or unsupported glyphs
        var sb = new StringBuilder(Math.Min(text.Length, cap));
        var prevSpace = false;
        var letterCount = 0;

        foreach (var ch in text)
        {
            if (char.IsControl(ch) && ch is not ('\r' or '\n' or '\t'))
                return new OutputValidationResult(false, string.Empty, "Caractere de controle detectado.");

            if (char.IsSurrogate(ch))
                return new OutputValidationResult(false, string.Empty, "Caractere fora do conjunto pt-BR seguro.");

            if (ch is '\r' or '\n' or '\t' or ' ')
            {
                if (sb.Length > 0 && !prevSpace)
                {
                    sb.Append(' ');
                    prevSpace = true;
                }
                continue;
            }

            if (!IsAllowedOutputChar(ch))
                return new OutputValidationResult(false, string.Empty, $"Caractere não permitido na saída: '{ch}'.");

            if (PromptInjectionGuard.IsPortugueseLetter(ch))
                letterCount++;

            sb.Append(ch);
            prevSpace = false;

            if (sb.Length > cap)
                return new OutputValidationResult(false, string.Empty, $"Texto excede o limite seguro de {cap} caracteres.");
        }

        var normalized = sb.ToString().Trim();
        if (normalized.Length < 10 || letterCount < 6)
            return new OutputValidationResult(false, string.Empty, "Texto curto demais ou sem conteúdo legível.");

        // Reject degenerate low-diversity repetition (common failure mode on quantized tiny LLMs)
        if (HasDegenerateRepetition(normalized))
            return new OutputValidationResult(false, string.Empty, "Repetição degenerada detectada na geração.");

        // Blocklist check (case-insensitive)
        foreach (var blocked in BlockedSubstrings)
        {
            if (normalized.Contains(blocked, StringComparison.OrdinalIgnoreCase))
                return new OutputValidationResult(false, string.Empty, $"Conteúdo bloqueado pelo guardião infantil ({blocked}).");
        }

        // Ensure clean punctuation ending
        var last = normalized[^1];
        if (last is not ('.' or '!' or '?'))
            normalized = normalized.Length + 1 <= cap ? normalized + "." : normalized[..(cap - 1)].TrimEnd() + ".";

        return new OutputValidationResult(true, normalized, string.Empty);
    }

    private static bool IsAllowedOutputChar(char ch) =>
        PromptInjectionGuard.IsPortugueseLetter(ch)
        || char.IsAsciiDigit(ch)
        || ch is '.' or ',' or '!' or '?' or ';' or ':' or '-' or '–' or '—' or '(' or ')' or '\'' or '"' or '%' or '/' or 'º' or 'ª' or '°';

    private static bool HasDegenerateRepetition(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length < 6)
            return false;

        var consecutiveSame = 1;
        for (var i = 1; i < words.Length; i++)
        {
            if (words[i].Equals(words[i - 1], StringComparison.OrdinalIgnoreCase))
            {
                consecutiveSame++;
                if (consecutiveSame >= 3)
                    return true;
            }
            else
            {
                consecutiveSame = 1;
            }
        }

        return false;
    }
}
