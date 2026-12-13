using AlphaKids.Infrastructure.Audio;

namespace AlphaKids.Game.Audio;

/// <summary>Factory for <see cref="ISoundEffects"/> backed strictly by <see cref="AudioManifestCatalog"/> (REQ-ARC-002).</summary>
public static class SoundEffects
{
    public static ISoundEffects Create(AudioManifestCatalog? catalog = null) =>
        new ManifestSoundEffects(catalog ?? AudioManifestCatalog.LoadDefault());
}
