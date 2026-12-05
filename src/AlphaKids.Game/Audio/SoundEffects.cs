namespace AlphaKids.Game.Audio;

/// <summary>
/// Factory for <see cref="ISoundEffects"/>.
/// Owner: Squad Platform (M3) — replace <see cref="SilentSoundEffects"/> with procedural PCM wave &amp; music synthesizer.
/// </summary>
public static class SoundEffects
{
    public static ISoundEffects Create() => new SilentSoundEffects();

    private sealed class SilentSoundEffects : ISoundEffects
    {
        public float EffectsVolume { get; set; } = 0.8f;
        public float MusicVolume { get; set; } = 0.35f;
        public bool MusicEnabled { get; set; } = true;

        public void Play(SfxId sfx)
        {
        }

        public void Update()
        {
        }

        public void Dispose()
        {
        }
    }
}
