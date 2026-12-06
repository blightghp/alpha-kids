using AlphaKids.Domain.Worlds;

namespace AlphaKids.Game.Audio;

/// <summary>Sound effects available to all scenes and minigames.</summary>
public enum SfxId
{
    Click,
    Pop,
    Correct,
    /// <summary>Gentle, warm "hmm" — never a harsh buzzer.</summary>
    TryAgain,
    Sparkle,
    Drum,
    Whoosh,
    Splash,
    PageTurn,
    Fanfare,
    Unlock,
}

/// <summary>Procedural SFX and Brazilian atmospheric background music player with smooth voice ducking.</summary>
public interface ISoundEffects : IDisposable
{
    float EffectsVolume { get; set; }
    float MusicVolume { get; set; }
    bool MusicEnabled { get; set; }

    /// <summary>Currently active Brazilian biome music theme.</summary>
    WorldTheme ActiveMusicTheme { get; }

    /// <summary>Requests a smooth crossfade transition to the Brazilian atmospheric theme for <paramref name="theme"/>.</summary>
    void SetMusicTheme(WorldTheme theme);

    void Play(SfxId sfx);

    /// <summary>Called once per frame to drive seamless music looping, theme crossfades, and automatic voice ducking.</summary>
    void Update(float dt = 1f / 60f, bool voiceActive = false);
}
