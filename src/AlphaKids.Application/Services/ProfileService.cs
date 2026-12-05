using AlphaKids.Application.Abstractions;
using AlphaKids.Domain.Art;
using AlphaKids.Domain.Curriculum;
using AlphaKids.Domain.Progress;

namespace AlphaKids.Application.Services;

/// <summary>Manages creation, retrieval, persistence, and deletion of child profiles.</summary>
public sealed class ProfileService(IProfileRepository repository, IClock clock) : IProfileService
{
    private readonly IProfileRepository _repository = repository ?? throw new ArgumentNullException(nameof(repository));
    private readonly IClock _clock = clock ?? throw new ArgumentNullException(nameof(clock));

    public IReadOnlyList<ChildProfile> ListProfiles() => _repository.LoadAll();

    public ChildProfile Create(string name, string avatarKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        string safeAvatar = !string.IsNullOrWhiteSpace(avatarKey) && ArtKeys.Avatars.Contains(avatarKey.Trim())
            ? avatarKey.Trim()
            : ArtKeys.Avatars[0];

        var profile = new ChildProfile
        {
            Id = Guid.NewGuid(),
            Name = name.Trim(),
            AvatarKey = safeAvatar,
            CreatedAt = _clock.Now,
            Skills = Curriculum.InitialSkills(),
            UnlockedWorlds = [1],
        };

        _repository.Save(profile);
        return profile;
    }

    public void Save(ChildProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        Curriculum.EnsureAllSkills(profile);
        _repository.Save(profile);
    }

    public void Delete(Guid id) => _repository.Delete(id);
}
