using AlphaKids.Application;
using AlphaKids.Application.Abstractions;
using AlphaKids.Application.Services;
using AlphaKids.Domain.Legal;
using AlphaKids.Domain.Progress;

namespace AlphaKids.Application.Tests;

public sealed class OnboardingServiceTests
{
    [Fact]
    public void OnboardingService_PersistsLegalAcceptanceValidatesGuardianAndAppliesTriage()
    {
        var profileRepo = new FakeProfileRepo();
        var consentRepo = new InMemoryLegalConsentRepository(initiallyAccepted: false);
        var clock = new FakeClock(new DateTimeOffset(2026, 12, 5, 15, 0, 0, TimeSpan.FromHours(-3)));
        var services = ApplicationFactory.Create(profileRepo, new FakeExporter(), clock, new SystemRandomSource(42), consentRepo);

        Assert.False(services.Onboarding.HasAcceptedCurrentTerms());
        var accepted = services.Onboarding.AcceptLegalTerms(AccessRole.Crianca);
        Assert.True(accepted.Accepted);
        Assert.True(services.Onboarding.HasAcceptedCurrentTerms());

        var auth = services.Onboarding.ValidateGuardianAuthorization("10/03/2018", "12/07/1986", "Avó", consentConfirmed: true);
        Assert.True(auth.IsValid);
        Assert.Equal(8, auth.Authorization!.ChildAgeYears);
        Assert.Equal("Avó", auth.Authorization.Relationship);

        var child = services.Profiles.Create("Davi", "avatar_boto");
        child.Guardian = auth.Authorization;
        child.BirthDate = auth.Authorization.ChildBirthDate;
        services.Profiles.Save(child);

        var eval = services.Onboarding.EvaluateTriage(
            new Dictionary<string, string>
            {
                ["q_stage"] = "stage_1",
                ["q_mirror"] = "mirror_high",
                ["q_phonology"] = "phono_mid_risk",
                ["q_visual"] = "vis_bastao_cor",
                ["q_attention"] = "att_short",
                ["q_theme"] = "theme_floresta",
                ["q_goal"] = "goal_dyslexia",
            },
            childAgeYears: 8);

        services.Onboarding.ApplyTriage(child, eval, markPlacementDone: false);

        var reloaded = profileRepo.Load(child.Id);
        Assert.NotNull(reloaded?.Triage);
        Assert.True(reloaded.Settings.AlwaysShowSyllableColors);
        Assert.Equal(6, reloaded.Settings.SessionLength);

        var report = services.Reports.Build(reloaded);
        Assert.Contains(report.Recommendations, r => r.Contains("Triagem inicial", StringComparison.Ordinal));
        Assert.Contains(report.Recommendations, r => r.Contains("LGPD Art. 14", StringComparison.Ordinal) && r.Contains("Avó", StringComparison.Ordinal));
    }

    private sealed class FakeProfileRepo : IProfileRepository
    {
        private readonly Dictionary<Guid, ChildProfile> _store = [];
        public IReadOnlyList<ChildProfile> LoadAll() => _store.Values.ToList();
        public ChildProfile? Load(Guid id) => _store.GetValueOrDefault(id);
        public void Save(ChildProfile profile) => _store[profile.Id] = profile;
        public void Delete(Guid id) => _store.Remove(id);
    }

    private sealed class FakeExporter : IReportExporter
    {
        public string Export(EducatorReport report) => "fake.html";
    }

    private sealed class FakeClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset Now => now;
    }
}
