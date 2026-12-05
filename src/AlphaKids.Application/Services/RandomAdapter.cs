using AlphaKids.Application.Abstractions;
using AlphaKids.Domain.Exercises;

namespace AlphaKids.Application.Services;

/// <summary>Bridges the Application <see cref="IRandomSource"/> port to the pure Domain <see cref="IDomainRandom"/>.</summary>
public sealed class RandomAdapter(IRandomSource source) : IDomainRandom
{
    private readonly IRandomSource _source = source ?? throw new ArgumentNullException(nameof(source));

    public int Next(int minInclusive, int maxExclusive) => _source.Next(minInclusive, maxExclusive);

    public double NextDouble() => _source.NextDouble();
}
