namespace AlphaKids.Domain.Literacy;

/// <summary>
/// Reading levels from 0 (pré-silábico) to 5 (leitor fluente), based on the psychogenesis of written
/// language (Ferreiro &amp; Teberosky), the framework Brazilian teachers use. See docs/PEDAGOGY.md §2.
/// </summary>
public enum ReadingLevel
{
    PreSilabico = 0,
    Silabico = 1,
    SilabicoAlfabetico = 2,
    Alfabetico = 3,
    Ortografico = 4,
    Fluente = 5,
}

public static class ReadingLevelExtensions
{
    public const int Max = (int)ReadingLevel.Fluente;

    /// <summary>Name shown to the educator.</summary>
    public static string DisplayName(this ReadingLevel level) => level switch
    {
        ReadingLevel.PreSilabico => "Pré-silábico",
        ReadingLevel.Silabico => "Silábico",
        ReadingLevel.SilabicoAlfabetico => "Silábico-alfabético",
        ReadingLevel.Alfabetico => "Alfabético",
        ReadingLevel.Ortografico => "Alfabético-ortográfico",
        ReadingLevel.Fluente => "Leitor(a) fluente",
        _ => level.ToString(),
    };

    /// <summary>Child-friendly badge title.</summary>
    public static string ChildTitle(this ReadingLevel level) => level switch
    {
        ReadingLevel.PreSilabico => "Explorador das Letras",
        ReadingLevel.Silabico => "Caçador de Sons",
        ReadingLevel.SilabicoAlfabetico => "Construtor de Sílabas",
        ReadingLevel.Alfabetico => "Leitor de Palavras",
        ReadingLevel.Ortografico => "Mestre das Sílabas",
        ReadingLevel.Fluente => "Leitor Campeão",
        _ => level.ToString(),
    };

    public static ReadingLevel Clamp(int value) =>
        (ReadingLevel)Math.Clamp(value, 0, Max);
}
