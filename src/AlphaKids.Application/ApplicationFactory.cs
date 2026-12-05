using AlphaKids.Application.Abstractions;
using AlphaKids.Application.Services;

namespace AlphaKids.Application;

/// <summary>
/// Composition root of the application layer. Wires domain engine + ports into <see cref="AppServices"/>.
/// Owner: Squad Brain (M2).
/// </summary>
public static class ApplicationFactory
{
    public static AppServices Create(
        IProfileRepository repository,
        IReportExporter exporter,
        IClock clock,
        IRandomSource random)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(exporter);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(random);

        var profiles = new ProfileService(repository, clock);
        var placement = new PlacementService(repository, clock, random);
        var learning = new LearningSessionService(repository, clock, random);
        var reports = new EducatorReportService(exporter, clock);

        return new AppServices(profiles, placement, learning, reports);
    }
}
