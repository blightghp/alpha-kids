namespace AlphaKids.Domain.Exercises;

/// <summary>
/// The kinds of exercise the adaptive engine can generate. Each is rendered by one minigame
/// (see docs/GAME_DESIGN.md §4).
/// </summary>
public enum ExerciseType
{
    /// <summary>Hear a sound cue, pick the letter. Minigame: Balões da Lalá.</summary>
    LetterSound,
    /// <summary>Hear a syllable, pick it among others. Minigame: Pomar do Cajueiro.</summary>
    SyllableHunt,
    /// <summary>Order syllable tiles to build a heard word. Minigame: Trem das Sílabas.</summary>
    WordBuild,
    /// <summary>Pick the word that rhymes / starts with the same sound. Minigame: Sapo da Lagoa.</summary>
    Rhyme,
    /// <summary>Count the syllables of a heard word. Minigame: Tambor do Boi-Bumbá.</summary>
    SyllableCount,
    /// <summary>Find all target letters among mirror letters. Minigame: Lagoa Espelhada.</summary>
    MirrorLetters,
    /// <summary>Hear a word, pick the written word (minimal pairs). Minigame: Pescaria Junina.</summary>
    WordListen,
    /// <summary>Read a written word (not spoken), pick the matching picture. Minigame: Livro Mágico.</summary>
    WordRead,
    /// <summary>Read a sentence, answer a comprehension question. Minigame: Livro Mágico.</summary>
    SentenceRead,
    /// <summary>Trace a letter following its strokes. Minigame: Areia Mágica.</summary>
    LetterTrace,
    /// <summary>Blend onset/phoneme chunks to recognize a heard word. Minigame: Fábrica de Sons da Capivara.</summary>
    PhonemeBlend,
    /// <summary>Complete the missing syllable in an illustrated word. Minigame: Ponte das Sílabas.</summary>
    SyllableCloze,
    /// <summary>Match written word cards with illustrated picture cards. Minigame: Memória da Floresta.</summary>
    MemoryMatch,
    /// <summary>Read a rhyming Brazilian riddle and infer the matching answer. Minigame: Adivinha do Saci.</summary>
    RiddleRead,
    /// <summary>Arrange shuffled Brazilian words into a coherent sentence. Minigame: Trem das Frases.</summary>
    SentenceBuild,
    /// <summary>Transform a word into a minimal-pair target by swapping one letter. Minigame: Escada Mágica.</summary>
    WordLadder,
}
