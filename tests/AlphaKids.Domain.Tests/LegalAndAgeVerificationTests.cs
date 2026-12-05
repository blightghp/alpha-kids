using AlphaKids.Domain.Legal;

namespace AlphaKids.Domain.Tests;

public sealed class LegalAndAgeVerificationTests
{
    [Fact]
    public void LegalDocuments_ContainsExactCompanyNameCnpjFooterAndKeyStatutes()
    {
        Assert.Equal("Lexikognos Apoio A Educacao LTDA", LegalDocuments.CompanyName);
        Assert.Equal("68.352.391/0001-47", LegalDocuments.CompanyCnpj);
        Assert.Equal("Desenvolvido por Léxikognos", LegalDocuments.FooterCredit);
        Assert.True(LegalDocuments.Sections.Count >= 5);

        var fullText = string.Join("\n", LegalDocuments.Sections.Select(s => $"{s.Title}\n{s.Body}"));
        Assert.Contains("Lexikognos Apoio A Educacao LTDA", fullText);
        Assert.Contains("68.352.391/0001-47", fullText);
        Assert.Contains("9.610/1998", fullText);
        Assert.Contains("9.609/1998", fullText);
        Assert.Contains("13.709/2018", fullText);
        Assert.Contains("Art. 14", fullText);
        Assert.Contains("8.069/1990", fullText);
    }

    [Theory]
    [InlineData("10/05/2019", "10/05/2026", 7)]
    [InlineData("11/05/2019", "10/05/2026", 6)]
    [InlineData("01/01/1990", "05/12/2026", 36)]
    public void CalculateAge_AccountsForBirthdayBeforeAndAfterToday(string birthRaw, string todayRaw, int expectedAge)
    {
        Assert.True(AgeVerification.TryParseBrazilianDate(birthRaw, out var birth));
        Assert.True(AgeVerification.TryParseBrazilianDate(todayRaw, out var today));
        Assert.Equal(expectedAge, AgeVerification.CalculateAge(birth, today));
    }

    [Fact]
    public void TryParseBrazilianDate_HandlesFormattedDigitsAndRejectsInvalidDates()
    {
        Assert.True(AgeVerification.TryParseBrazilianDate("15042019", out var date));
        Assert.Equal(new DateOnly(2019, 4, 15), date);
        Assert.Equal("15/04/2019", AgeVerification.FormatBrazilianDateDigits("15042019"));

        Assert.False(AgeVerification.TryParseBrazilianDate("31/02/2020", out _));
        Assert.False(AgeVerification.TryParseBrazilianDate("1234", out _));
        Assert.False(AgeVerification.TryParseBrazilianDate("", out _));
    }

    [Fact]
    public void ValidateChildWithGuardian_AcceptsValidChildAndAdultGuardianWithRelationship()
    {
        var today = new DateOnly(2026, 12, 5);
        var now = new DateTimeOffset(2026, 12, 5, 14, 0, 0, TimeSpan.FromHours(-3));

        var result = AgeVerification.ValidateChildWithGuardian(
            "15/04/2019",
            "20/08/1988",
            "Mãe",
            consentConfirmed: true,
            today,
            now);

        Assert.True(result.IsValid);
        Assert.Null(result.ErrorMessage);
        Assert.NotNull(result.Authorization);
        Assert.Equal(7, result.Authorization.ChildAgeYears);
        Assert.Equal(38, result.Authorization.GuardianAgeYears);
        Assert.Equal("Mãe", result.Authorization.Relationship);
        Assert.True(result.Authorization.ConsentConfirmed);
    }

    [Fact]
    public void ValidateChildWithGuardian_RejectsUnderageGuardianOrMissingRelationshipOrConsent()
    {
        var today = new DateOnly(2026, 12, 5);
        var now = new DateTimeOffset(2026, 12, 5, 14, 0, 0, TimeSpan.FromHours(-3));

        var underage = AgeVerification.ValidateChildWithGuardian("15/04/2019", "10/06/2010", "Irmão", true, today, now);
        Assert.False(underage.IsValid);
        Assert.Contains("18 anos", underage.ErrorMessage);

        var missingRel = AgeVerification.ValidateChildWithGuardian("15/04/2019", "10/06/1988", " ", true, today, now);
        Assert.False(missingRel.IsValid);
        Assert.Contains("parentesco", missingRel.ErrorMessage);

        var noConsent = AgeVerification.ValidateChildWithGuardian("15/04/2019", "10/06/1988", "Pai", false, today, now);
        Assert.False(noConsent.IsValid);
        Assert.Contains("autorização", noConsent.ErrorMessage);
    }
}
