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

/// <summary>Procedural SFX and gentle background music player.</summary>
public interface ISoundEffects : IDisposable
{
    float EffectsVolume { get; set; }
    float MusicVolume { get; set; }
    bool MusicEnabled { get; set; }

    void Play(SfxId sfx);

    /// <summary>Called once per frame to feed procedural music streaming.</summary>
    void Update();
}
