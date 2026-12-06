using AlphaKids.Application.Abstractions;
using AlphaKids.Application.Expansion;
using AlphaKids.Application.Services;

namespace AlphaKids.Application;

/// <summary>
/// Composition root of the application layer. Wires domain engine + ports + optional v4.0 expansion hooks into <see cref="AppServices"/>.
/// </summary>
public static class ApplicationFactory
{
    public static AppServices Create(
        IProfileRepository repository,
        IReportExporter exporter,
        IClock clock,
        IRandomSource random,
        ILegalConsentRepository? legalConsentRepository = null,
        IGenerativePedagogyService? generativeAi = null,
        IStoryUnlockPolicy? storyUnlockPolicy = null,
        IPlatformerStageCatalog? platformerStageCatalog = null,
        IPlatformerLauncher? platformerLauncher = null)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(exporter);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(random);

        var consentRepo = legalConsentRepository ?? new InMemoryLegalConsentRepository();
        var profiles = new ProfileService(repository, clock);
        var placement = new PlacementService(repository, clock, random);
        var learning = new LearningSessionService(repository, clock, random);
        var reports = new EducatorReportService(exporter, clock, generativeAi);
        var onboarding = new OnboardingService(consentRepo, repository, clock);

        return new AppServices(profiles, placement, learning, reports, onboarding)
        {
            StoryUnlocks = storyUnlockPolicy ?? NoOpStoryUnlockPolicy.Instance,
            PlatformerCatalog = platformerStageCatalog ?? EmptyPlatformerStageCatalog.Instance,
            PlatformerLauncher = platformerLauncher ?? NoOpPlatformerLauncher.Instance,
        };
    }
}
