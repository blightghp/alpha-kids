using AlphaKids.Application.Abstractions;
using AlphaKids.Domain.Progress;

namespace AlphaKids.Infrastructure.Persistence;

/// <summary>
/// Stores each profile as JSON in <c>%LOCALAPPDATA%/AlphaKids/profiles/{id}.json</c>.
/// Owner: Squad Platform (M3). Requirements: atomic writes (temp file + replace), corrupted files are
/// skipped (and backed up as *.corrupt), schema version handled.
/// </summary>
public sealed class JsonProfileRepository(string? rootDirectory = null) : IProfileRepository
{
    public string RootDirectory { get; } = rootDirectory
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AlphaKids");

    public IReadOnlyList<ChildProfile> LoadAll() => throw new NotImplementedException("Squad Platform: M3");

    public ChildProfile? Load(Guid id) => throw new NotImplementedException("Squad Platform: M3");

    public void Save(ChildProfile profile) => throw new NotImplementedException("Squad Platform: M3");

    public void Delete(Guid id) => throw new NotImplementedException("Squad Platform: M3");
}
