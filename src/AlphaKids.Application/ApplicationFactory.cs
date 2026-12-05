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
        throw new NotImplementedException("Squad Brain: implement in M2.");
    }
}
