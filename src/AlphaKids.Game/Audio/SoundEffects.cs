namespace AlphaKids.Game.Audio;

/// <summary>
/// Factory for <see cref="ISoundEffects"/>.
/// Returns the procedural PCM wave &amp; pentatonic background music synthesizer.
/// </summary>
public static class SoundEffects
{
    public static ISoundEffects Create() => new ProceduralAudio();
}
