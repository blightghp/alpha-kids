namespace AlphaKids.Domain.Common;

/// <summary>
/// Identifier of a curriculum skill, e.g. "L.M" (letter M sound), "S.M" (família silábica M), "W.CVCV".
/// See docs/PEDAGOGY.md §3 for the full list.
/// </summary>
public readonly record struct SkillId(string Value)
{
    public override string ToString() => Value;

    /// <summary>Category prefix: PA, L, S, W, D, G, C or F.</summary>
    public string Category => Value.Split('.')[0];

    /// <summary>Part after the dot, e.g. "M" for "L.M".</summary>
    public string Key => Value.Contains('.') ? Value[(Value.IndexOf('.') + 1)..] : Value;

    public static SkillId Letter(string letter) => new($"L.{letter.ToUpperInvariant()}");
    public static SkillId SyllableFamily(string consonant) => new($"S.{consonant.ToUpperInvariant()}");

    public static implicit operator string(SkillId id) => id.Value;
}
