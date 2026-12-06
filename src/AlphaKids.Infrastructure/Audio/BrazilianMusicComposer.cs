using System.Buffers.Binary;
using AlphaKids.Domain.Worlds;

namespace AlphaKids.Infrastructure.Audio;

/// <summary>
/// Pure-managed procedural Brazilian music synthesizer (Alpha Kids v2.1).
/// Composes five distinct, atmospheric, child-friendly looping themes rooted in iconic
/// Brazilian popular rhythms — one per biome (<see cref="WorldTheme"/>):
/// <list type="bullet">
///   <item><see cref="WorldTheme.Praia"/>: Bossa Nova &amp; MPB Praiana (nylon guitar batida, upright bass, vibraphone, soft flute, ganzá)</item>
///   <item><see cref="WorldTheme.Floresta"/>: MPB Amazônica &amp; Choro-Ambiente (nylon baixaria arpeggios, wooden marimba, bamboo flute, caxixi)</item>
///   <item><see cref="WorldTheme.Arraial"/>: Baião, Xote &amp; Samba-de-Roda (warm accordion/sanfona, zabumba, soft triângulo, acoustic guitar)</item>
///   <item><see cref="WorldTheme.Rio"/>: Samba-Canção &amp; MPB Fluvial (surdo marcação, brushed pandeiro, 7-string nylon guitar, vibraphone)</item>
///   <item><see cref="WorldTheme.Folclore"/>: Rock Nacional Acústico &amp; Folk-Rock Brasileiro (steel acoustic guitar, shimmering clean electric arpeggios, melodic bass, soft brushed kit)</item>
/// </list>
/// Output is deterministic 22,050 Hz 16-bit mono PCM WAV (~800–940 KB per theme) with seamless
/// wrapped loop tails, balanced RMS headroom for TTS narration, and zero clipping.
/// </summary>
/// <summary>Zero-crossing aligned 3-stem vertical music bundle for a Brazilian biome (Stage P-05 / v4.0).</summary>
public sealed record BrazilianMusicStemSet(
    WorldTheme Theme,
    byte[] Stem1BaseWav,
    byte[] Stem2HarmonyWav,
    byte[] Stem3FullWav,
    int SampleCount);

public static class BrazilianMusicComposer
{
    public const int MusicSampleRate = 22_050;
    private const double TwoPi = Math.PI * 2.0;

    /// <summary>Human-readable Brazilian musical style label for educator UI / diagnostics.</summary>
    public static string GetThemeStyleName(WorldTheme theme) => theme switch
    {
        WorldTheme.Praia => "Bossa Nova & MPB Praiana",
        WorldTheme.Floresta => "MPB Amazônica & Choro-Ambiente",
        WorldTheme.Arraial => "Baião, Xote & Samba-de-Roda",
        WorldTheme.Rio => "Samba-Canção & MPB Fluvial",
        WorldTheme.Folclore => "Rock Nacional Acústico & Folk Brasileiro",
        _ => "MPB Atmosférica",
    };

    /// <summary>Synthesizes a seamless looping 22,050 Hz PCM16 WAV for the requested Brazilian biome (full 3-stem mix).</summary>
    public static byte[] ComposeThemeWav(WorldTheme theme) => ComposeThemeWav(theme, MusicIntensityTier.Stem3Full);

    /// <summary>Synthesizes a seamless looping 22,050 Hz PCM16 WAV for the requested biome and vertical stem intensity.</summary>
    public static byte[] ComposeThemeWav(WorldTheme theme, MusicIntensityTier intensity) => theme switch
    {
        WorldTheme.Praia => ComposePraiaBossaNova(intensity),
        WorldTheme.Floresta => ComposeFlorestaMpbChoro(intensity),
        WorldTheme.Arraial => ComposeArraialBaiaoXote(intensity),
        WorldTheme.Rio => ComposeRioSambaCancao(intensity),
        WorldTheme.Folclore => ComposeFolcloreRockNacional(intensity),
        _ => ComposePraiaBossaNova(intensity),
    };

    /// <summary>
    /// Generates all 3 vertically synchronized zero-crossing loop stems (<see cref="MusicIntensityTier.Stem1Base"/>,
    /// <see cref="MusicIntensityTier.Stem2Harmony"/>, <see cref="MusicIntensityTier.Stem3Full"/>) with identical sample lengths.
    /// </summary>
    public static BrazilianMusicStemSet ComposeThemeStems(WorldTheme theme)
    {
        var s1 = ComposeThemeWav(theme, MusicIntensityTier.Stem1Base);
        var s2 = ComposeThemeWav(theme, MusicIntensityTier.Stem2Harmony);
        var s3 = ComposeThemeWav(theme, MusicIntensityTier.Stem3Full);
        var samples = Math.Max(0, (s3.Length - 44) / 2);
        return new BrazilianMusicStemSet(theme, s1, s2, s3, samples);
    }

    // =========================================================================
    // 1. PRAIA — Bossa Nova & MPB Praiana (96 BPM, 8 bars = 20.0 s)
    // =========================================================================
    private static byte[] ComposePraiaBossaNova(MusicIntensityTier intensity = MusicIntensityTier.Stem3Full)
    {
        const double beat = 60.0 / 96.0; // 0.625 s
        const double bar = beat * 4.0;   // 2.5 s
        const double loopSec = bar * 8.0; // 20.0 s
        var buf = CreateBuffer(loopSec);
        var rng = new Random(101);

        // Lush MPB / Bossa progression: Cmaj7(9) -> Am9 -> Dm9 -> G13 -> Em7(9) -> A7(9) -> Dm9 -> G6/9
        double[][] chords =
        [
            [261.63, 329.63, 392.00, 493.88, 587.33], // Cmaj9
            [220.00, 261.63, 329.63, 392.00, 493.88], // Am9
            [293.66, 349.23, 440.00, 523.25, 659.25], // Dm9
            [246.94, 329.63, 349.23, 440.00, 587.33], // G13 (rootless upper voicing)
            [246.94, 293.66, 392.00, 493.88, 659.25], // Em9
            [220.00, 277.18, 392.00, 493.88, 554.37], // A7(9)
            [293.66, 349.23, 440.00, 523.25, 659.25], // Dm9
            [246.94, 293.66, 329.63, 440.00, 587.33], // G6/9
        ];

        double[] bassRoots = [130.81, 110.00, 146.83, 98.00, 164.81, 110.00, 146.83, 98.00];
        double[] bassFifths = [98.00, 164.81, 110.00, 146.83, 123.47, 164.81, 110.00, 146.83];

        // Warm ocean-breeze Rhodes pad (quantized over 20s)
        AddHarmonicPad(buf, loopSec, [261.63, 329.63, 493.88], amplitude: 0.032, breathCycles: 2.0);

        for (var b = 0; b < 8; b++)
        {
            var t0 = b * bar;
            var chord = chords[b];

            // Stem 2: Iconic Bossa Nova nylon guitar batida (syncopated 2-bar clave)
            if (intensity >= MusicIntensityTier.Stem2Harmony)
            {
                double[] strumBeats = b % 2 == 0
                    ? [0.0, 1.5, 3.0]
                    : [0.5, 2.0, 3.5];

                foreach (var sb in strumBeats)
                {
                    AddNylonChord(buf, t0 + (sb * beat), chord, durationSec: 1.05, amplitude: 0.095, rng, brightness: 0.42);
                }
            }

            // Stem 1: Warm bossa upright bass pulse (1, 2.5, 3, 4.5)
            AddWarmBass(buf, t0 + (0.0 * beat), 0.72, bassRoots[b], 0.16);
            AddWarmBass(buf, t0 + (1.5 * beat), 0.45, bassFifths[b], 0.11);
            AddWarmBass(buf, t0 + (2.0 * beat), 0.72, bassRoots[b], 0.15);
            AddWarmBass(buf, t0 + (3.5 * beat), 0.45, bassFifths[b], 0.10);

            // Stem 2: Soft vibraphone atmospheric shimmer on beat 1 of alternate bars
            if (intensity >= MusicIntensityTier.Stem2Harmony && b % 2 == 0)
            {
                AddVibraphone(buf, t0 + (0.25 * beat), 2.2, chord[3], 0.055);
                AddVibraphone(buf, t0 + (2.25 * beat), 1.9, chord[4], 0.048);
            }

            // Gentle brushed ganzá shaker (16th-note beach breeze) + soft wood rim click
            for (var s = 0; s < 16; s++)
            {
                var accent = s % 4 == 0 ? 0.036 : s % 2 == 0 ? 0.024 : 0.015;
                AddShaker(buf, t0 + (s * beat * 0.25), 0.055, accent, rng, cutoff: 0.28);
            }

            // Classic bossa rim clave
            double[] rimHits = b % 2 == 0 ? [0.0, 1.5, 3.0] : [1.0, 2.5];
            foreach (var rh in rimHits)
            {
                AddRimClick(buf, t0 + (rh * beat), 0.052);
            }
        }

        // Sun-kissed lyrical bossa flute/vibraphone melody (calm breathing phrases)
        (double BeatPos, double Freq, double DurBeats)[] melody =
        [
            // Bars 1–2 (Cmaj9 -> Am9)
            (0.5, 659.25, 1.5), (2.0, 587.33, 1.0), (3.0, 523.25, 1.5),
            (4.5, 493.88, 1.5), (6.0, 523.25, 1.0), (7.0, 659.25, 1.5),
            // Bars 3–4 (Dm9 -> G13)
            (8.5, 698.46, 1.5), (10.0, 659.25, 1.0), (11.0, 587.33, 1.25),
            (12.5, 523.25, 1.5), (14.0, 587.33, 1.5),
            // Bars 5–6 (Em9 -> A7(9))
            (16.5, 783.99, 1.5), (18.0, 659.25, 1.0), (19.0, 587.33, 1.5),
            (20.5, 554.37, 1.5), (22.0, 587.33, 1.0), (23.0, 659.25, 1.5),
            // Bars 7–8 (Dm9 -> G6/9 -> resolve)
            (24.5, 659.25, 1.25), (26.0, 587.33, 1.25), (27.5, 523.25, 1.5),
            (29.0, 587.33, 1.5), (30.5, 493.88, 1.25),
        ];

        if (intensity >= MusicIntensityTier.Stem3Full)
        {
            foreach (var (pos, freq, dur) in melody)
            {
                AddBreathyFlute(buf, pos * beat, dur * beat, freq, amplitude: 0.088, rng);
                AddVibraphone(buf, pos * beat, Math.Min(1.6, dur * beat * 1.15), freq, amplitude: 0.048);
            }
        }

        return MasterAndEncodeWav(buf, targetRms: 0.135);
    }

    // =========================================================================
    // 2. FLORESTA — MPB Amazônica & Choro-Ambiente (90 BPM, 8 bars = 21.333 s)
    // =========================================================================
    private static byte[] ComposeFlorestaMpbChoro(MusicIntensityTier intensity = MusicIntensityTier.Stem3Full)
    {
        const double beat = 60.0 / 90.0; // 0.6667 s
        const double bar = beat * 4.0;   // 2.6667 s
        const double loopSec = bar * 8.0; // 21.333 s
        var buf = CreateBuffer(loopSec);
        var rng = new Random(202);

        // Pastoral MPB / Choro-Ambiente in G major: Gmaj7 -> Em9 -> Cmaj7 -> D6/9 -> Bm7 -> Em9 -> Am9 -> D13
        double[][] arps =
        [
            [196.00, 293.66, 369.99, 493.88, 392.00, 493.88, 369.99, 293.66], // Gmaj7
            [164.81, 246.94, 329.63, 392.00, 493.88, 392.00, 329.63, 246.94], // Em9
            [130.81, 261.63, 329.63, 493.88, 392.00, 493.88, 329.63, 261.63], // Cmaj7
            [146.83, 220.00, 293.66, 369.99, 493.88, 369.99, 293.66, 220.00], // D6/9
            [123.47, 246.94, 293.66, 369.99, 440.00, 369.99, 293.66, 246.94], // Bm7
            [164.81, 246.94, 329.63, 493.88, 392.00, 493.88, 329.63, 246.94], // Em9
            [110.00, 220.00, 261.63, 392.00, 493.88, 392.00, 261.63, 220.00], // Am9
            [146.83, 220.00, 329.63, 369.99, 493.88, 369.99, 329.63, 220.00], // D13
        ];

        // Walking nylon baixaria bass (expressive Choro counter-line)
        double[][] baixaria =
        [
            [98.00, 110.00, 123.47, 146.83],  // G -> A -> B -> D
            [164.81, 146.83, 123.47, 146.83], // E -> D -> B -> D
            [130.81, 146.83, 164.81, 130.81], // C -> D -> E -> C
            [146.83, 130.81, 123.47, 110.00], // D -> C -> B -> A
            [123.47, 146.83, 164.81, 146.83], // B -> D -> E -> D
            [164.81, 146.83, 130.81, 123.47], // E -> D -> C -> B
            [110.00, 123.47, 130.81, 146.83], // A -> B -> C -> D
            [146.83, 164.81, 146.83, 110.00], // D -> E -> D -> A
        ];

        // Sunlit canopy pad in Gmaj7
        AddHarmonicPad(buf, loopSec, [196.00, 246.94, 369.99], amplitude: 0.030, breathCycles: 3.0);

        for (var b = 0; b < 8; b++)
        {
            var t0 = b * bar;

            // Stem 2: Rolling nylon fingerpicking arpeggios (8th notes)
            if (intensity >= MusicIntensityTier.Stem2Harmony)
            {
                for (var step = 0; step < 8; step++)
                {
                    var amp = step == 0 ? 0.105 : step % 2 == 0 ? 0.082 : 0.068;
                    AddPluckedString(buf, t0 + (step * beat * 0.5), 1.15, arps[b][step], amp, rng, damping: 0.9945, nylonWarmth: true);
                }
            }

            // Expressive baixaria bassline
            for (var q = 0; q < 4; q++)
            {
                AddWarmBass(buf, t0 + (q * beat), 0.72, baixaria[b][q], q == 0 ? 0.15 : 0.11);
            }

            // Gentle wooden caxixi shaker & soft rainforest log tap
            for (var s = 0; s < 8; s++)
            {
                var acc = s % 4 == 0 ? 0.030 : 0.017;
                AddShaker(buf, t0 + (s * beat * 0.5), 0.070, acc, rng, cutoff: 0.22);
            }

            AddRimClick(buf, t0 + (1.5 * beat), 0.042);
            AddRimClick(buf, t0 + (3.5 * beat), 0.034);
        }

        // Enchanting Bamboo Flute & Wooden Marimba call-and-response melody
        (double BeatPos, double Freq, double DurBeats, bool Flute)[] forestMelody =
        [
            // Call (Bamboo Flute)
            (0.0, 587.33, 1.0, true), (1.0, 659.25, 0.5, true), (1.5, 739.99, 1.5, true), (3.0, 587.33, 1.0, true),
            (4.0, 493.88, 1.5, true), (5.5, 587.33, 1.0, true), (6.5, 659.25, 1.5, true),
            // Response (Wooden Marimba)
            (8.0, 783.99, 0.75, false), (8.75, 739.99, 0.75, false), (9.5, 659.25, 1.0, false), (10.5, 587.33, 1.0, false),
            (12.0, 587.33, 1.0, false), (13.0, 659.25, 1.0, false), (14.0, 739.99, 1.5, false),
            // Second half (soaring woodland motif)
            (16.0, 739.99, 1.0, true), (17.0, 783.99, 1.0, true), (18.0, 880.00, 1.5, true), (19.5, 739.99, 1.0, true),
            (20.5, 659.25, 1.5, true), (22.0, 587.33, 1.5, true),
            // Gentle wooden cadence
            (24.0, 523.25, 0.75, false), (24.75, 587.33, 0.75, false), (25.5, 659.25, 1.0, false), (26.5, 739.99, 1.0, false),
            (28.0, 659.25, 1.0, true), (29.0, 587.33, 1.5, true), (30.5, 493.88, 1.5, true),
        ];

        if (intensity >= MusicIntensityTier.Stem3Full)
        {
            foreach (var (pos, freq, dur, isFlute) in forestMelody)
            {
                if (isFlute)
                    AddBreathyFlute(buf, pos * beat, dur * beat, freq, amplitude: 0.095, rng);
                else
                    AddWoodenMarimba(buf, pos * beat, Math.Min(1.1, dur * beat * 1.25), freq, amplitude: 0.13);
            }
        }

        return MasterAndEncodeWav(buf, targetRms: 0.135);
    }

    // =========================================================================
    // 3. ARRAIAL — Baião, Xote & Samba-de-Roda (104 BPM, 8 bars = 18.4615 s)
    // =========================================================================
    private static byte[] ComposeArraialBaiaoXote(MusicIntensityTier intensity = MusicIntensityTier.Stem3Full)
    {
        const double beat = 60.0 / 104.0; // ~0.5769 s
        const double bar = beat * 4.0;    // ~2.3077 s
        const double loopSec = bar * 8.0; // ~18.4615 s
        var buf = CreateBuffer(loopSec);
        var rng = new Random(303);

        // Joyful Northeastern Mixolydian Baião/Xote in D:
        // D6/9 -> A7 -> Gmaj7 -> A7 -> D6/9 -> Cadd9 (bVII modal color!) -> G6 -> A7sus4
        double[][] chords =
        [
            [293.66, 369.99, 440.00, 493.88], // D6
            [220.00, 277.18, 329.63, 392.00], // A7
            [196.00, 246.94, 293.66, 369.99], // Gmaj7
            [220.00, 277.18, 329.63, 392.00], // A7
            [293.66, 369.99, 440.00, 493.88], // D6
            [261.63, 329.63, 392.00, 440.00], // C6 (Nordestino Mixolydian!)
            [196.00, 246.94, 329.63, 392.00], // G6
            [220.00, 293.66, 329.63, 392.00], // A7sus4
        ];

        double[] roots = [146.83, 110.00, 98.00, 110.00, 146.83, 130.81, 98.00, 110.00];
        double[] fifths = [110.00, 164.81, 146.83, 164.81, 110.00, 98.00, 146.83, 164.81];

        AddHarmonicPad(buf, loopSec, [146.83, 220.00, 293.66], amplitude: 0.024, breathCycles: 2.0);

        for (var b = 0; b < 8; b++)
        {
            var t0 = b * bar;

            // Unmistakable Baião Zabumba pattern: boom on 1, syncopated boom on 2.5, soft bacalhau on 4
            AddZabumbaBoom(buf, t0 + (0.0 * beat), 0.21, pitchStart: 122.0, pitchEnd: 62.0);
            AddZabumbaBoom(buf, t0 + (1.5 * beat), 0.17, pitchStart: 118.0, pitchEnd: 64.0);
            AddZabumbaBoom(buf, t0 + (3.0 * beat), 0.13, pitchStart: 132.0, pitchEnd: 72.0);
            AddRimClick(buf, t0 + (3.5 * beat), 0.055);

            // Sparkling metallic Triângulo ostinato (softly shaped so pleasant & never shrill)
            for (var s = 0; s < 16; s++)
            {
                var open = s == 2 || s == 6 || s == 10 || s == 14;
                var amp = open ? 0.034 : s % 2 == 0 ? 0.017 : 0.011;
                AddTriangle(buf, t0 + (s * beat * 0.25), open ? 0.14 : 0.045, amp, open);
            }

            // Bouncy Baião bass (1, 1.5, 3, 3.5)
            AddWarmBass(buf, t0 + (0.0 * beat), 0.45, roots[b], 0.16);
            AddWarmBass(buf, t0 + (1.5 * beat), 0.55, fifths[b], 0.13);
            AddWarmBass(buf, t0 + (3.0 * beat), 0.45, roots[b], 0.14);

            // Stem 2: Nylon acoustic guitar comping on offbeats (Xote/Baião swing)
            if (intensity >= MusicIntensityTier.Stem2Harmony)
            {
                AddNylonChord(buf, t0 + (0.5 * beat), chords[b], 0.52, 0.088, rng, brightness: 0.48);
                AddNylonChord(buf, t0 + (2.0 * beat), chords[b], 0.48, 0.080, rng, brightness: 0.46);
                AddNylonChord(buf, t0 + (3.5 * beat), chords[b], 0.45, 0.075, rng, brightness: 0.44);
            }
        }

        // Warm Sanfona (Accordion) cheerful Northeastern Baião melody
        (double BeatPos, double Freq, double DurBeats)[] sanfona =
        [
            // Bars 1–2 (D6 -> A7)
            (0.0, 587.33, 0.75), (0.75, 659.25, 0.75), (1.5, 739.99, 1.0), (2.5, 587.33, 0.75), (3.25, 659.25, 0.75),
            (4.0, 554.37, 1.0), (5.0, 493.88, 0.75), (5.75, 440.00, 1.5),
            // Bars 3–4 (Gmaj7 -> A7)
            (8.0, 493.88, 0.75), (8.75, 587.33, 0.75), (9.5, 659.25, 1.0), (10.5, 587.33, 1.0),
            (12.0, 659.25, 0.75), (12.75, 554.37, 0.75), (13.5, 440.00, 1.5),
            // Bars 5–6 (D6 -> Cadd9 Nordestino bVII!)
            (16.0, 587.33, 0.75), (16.75, 739.99, 0.75), (17.5, 880.00, 1.0), (18.5, 739.99, 0.75), (19.25, 659.25, 0.75),
            (20.0, 523.25, 1.0), (21.0, 587.33, 0.75), (21.75, 659.25, 1.5), // C5 natural!
            // Bars 7–8 (G6 -> A7 -> home to D)
            (24.0, 587.33, 0.75), (24.75, 493.88, 0.75), (25.5, 587.33, 1.0), (26.5, 659.25, 1.0),
            (28.0, 659.25, 0.75), (28.75, 587.33, 0.75), (29.5, 554.37, 1.0), (30.5, 587.33, 1.25),
        ];

        if (intensity >= MusicIntensityTier.Stem3Full)
        {
            foreach (var (pos, freq, dur) in sanfona)
            {
                AddWarmAccordion(buf, pos * beat, dur * beat, freq, amplitude: 0.095);
            }
        }

        return MasterAndEncodeWav(buf, targetRms: 0.135);
    }

    // =========================================================================
    // 4. RIO — Samba-Canção & MPB Fluvial (94 BPM, 8 bars = 20.4255 s)
    // =========================================================================
    private static byte[] ComposeRioSambaCancao(MusicIntensityTier intensity = MusicIntensityTier.Stem3Full)
    {
        const double beat = 60.0 / 94.0; // ~0.6383 s
        const double bar = beat * 4.0;   // ~2.5532 s
        const double loopSec = bar * 8.0; // ~20.4255 s
        var buf = CreateBuffer(loopSec);
        var rng = new Random(404);

        // Warm Samba-Canção / MPB in F major: Fmaj7 -> Dm9 -> Gm9 -> C13 -> Am7 -> D7(9) -> Gm9 -> C7(9)
        double[][] chords =
        [
            [174.61, 220.00, 261.63, 329.63, 392.00], // Fmaj9
            [293.66, 349.23, 440.00, 523.25, 659.25], // Dm9
            [196.00, 233.08, 293.66, 349.23, 440.00], // Gm9
            [233.08, 293.66, 329.63, 440.00, 523.25], // C13
            [220.00, 261.63, 329.63, 392.00, 493.88], // Am9
            [293.66, 369.99, 523.25, 659.25, 440.00], // D7(9)
            [196.00, 233.08, 293.66, 349.23, 440.00], // Gm9
            [233.08, 293.66, 329.63, 392.00, 523.25], // C9
        ];

        double[] surdoLow = [87.31, 146.83, 98.00, 130.81, 110.00, 146.83, 98.00, 130.81];
        double[] bassWalk = [130.81, 110.00, 146.83, 98.00, 164.81, 110.00, 146.83, 98.00];

        AddHarmonicPad(buf, loopSec, [174.61, 220.00, 329.63], amplitude: 0.028, breathCycles: 2.0);

        for (var b = 0; b < 8; b++)
        {
            var t0 = b * bar;

            // Heartbeat of Samba: Surdo marcação (muffled beat 1 & 3, resonant open boom on beat 2 & 4!)
            AddZabumbaBoom(buf, t0 + (0.0 * beat), 0.12, pitchStart: 96.0, pitchEnd: 68.0);
            AddZabumbaBoom(buf, t0 + (1.0 * beat), 0.21, pitchStart: 105.0, pitchEnd: 56.0);
            AddZabumbaBoom(buf, t0 + (2.0 * beat), 0.12, pitchStart: 96.0, pitchEnd: 68.0);
            AddZabumbaBoom(buf, t0 + (3.0 * beat), 0.20, pitchStart: 105.0, pitchEnd: 56.0);

            // Light buoyant Pandeiro / Ganzá 16th-note samba swing
            for (var s = 0; s < 16; s++)
            {
                var acc = s % 4 == 2 ? 0.036 : s % 4 == 0 ? 0.028 : 0.016;
                AddShaker(buf, t0 + (s * beat * 0.25), 0.055, acc, rng, cutoff: 0.30);
            }

            // Subtle Tamborim telecoteco rhythm
            double[] tambo = b % 2 == 0 ? [0.5, 1.25, 2.0, 3.25] : [0.0, 1.5, 2.5, 3.5];
            foreach (var th in tambo)
            {
                AddRimClick(buf, t0 + (th * beat), 0.044);
            }

            // Stem 2: 7-string nylon guitar comping + melodic baixaria pickup
            if (intensity >= MusicIntensityTier.Stem2Harmony)
            {
                AddNylonChord(buf, t0 + (0.0 * beat), chords[b], 0.80, 0.090, rng, brightness: 0.45);
                AddNylonChord(buf, t0 + (1.5 * beat), chords[b], 0.65, 0.078, rng, brightness: 0.42);
                AddNylonChord(buf, t0 + (2.75 * beat), chords[b], 0.72, 0.082, rng, brightness: 0.44);
            }

            // Warm bass supporting the surdo
            AddWarmBass(buf, t0 + (0.0 * beat), 0.65, surdoLow[b], 0.15);
            AddWarmBass(buf, t0 + (2.0 * beat), 0.65, bassWalk[b], 0.13);
            AddWarmBass(buf, t0 + (3.5 * beat), 0.40, surdoLow[(b + 1) % 8] * 0.9438, 0.10); // chromatic pickup!
        }

        // Flowing Samba-Canção Vibraphone & Flute melody
        (double BeatPos, double Freq, double DurBeats)[] rioMelody =
        [
            (0.5, 523.25, 1.25), (1.75, 587.33, 0.75), (2.5, 659.25, 1.5),
            (4.5, 587.33, 1.0), (5.5, 523.25, 1.0), (6.5, 440.00, 1.5),
            (8.5, 466.16, 1.0), (9.5, 523.25, 1.0), (10.5, 587.33, 1.5),
            (12.5, 523.25, 1.5), (14.0, 440.00, 1.25),
            (16.5, 659.25, 1.25), (17.75, 698.46, 0.75), (18.5, 783.99, 1.5),
            (20.5, 739.99, 1.0), (21.5, 659.25, 1.0), (22.5, 587.33, 1.5),
            (24.5, 587.33, 1.0), (25.5, 523.25, 1.0), (26.5, 466.16, 1.25),
            (28.0, 523.25, 1.25), (29.5, 440.00, 1.75),
        ];

        if (intensity >= MusicIntensityTier.Stem3Full)
        {
            foreach (var (pos, freq, dur) in rioMelody)
            {
                AddVibraphone(buf, pos * beat, Math.Min(1.75, dur * beat * 1.2), freq, amplitude: 0.088);
                AddBreathyFlute(buf, pos * beat, dur * beat, freq, amplitude: 0.056, rng);
            }
        }

        return MasterAndEncodeWav(buf, targetRms: 0.135);
    }

    // =========================================================================
    // 5. FOLCLORE — Rock Nacional Acústico & Folk Brasileiro (102 BPM, 8 bars = 18.8235 s)
    // =========================================================================
    private static byte[] ComposeFolcloreRockNacional(MusicIntensityTier intensity = MusicIntensityTier.Stem3Full)
    {
        const double beat = 60.0 / 102.0; // ~0.5882 s
        const double bar = beat * 4.0;    // ~2.3529 s
        const double loopSec = bar * 8.0; // ~18.8235 s
        var buf = CreateBuffer(loopSec);
        var rng = new Random(505);

        // Uplifting atmospheric Brazilian Pop-Rock / Acoustic Rock progression:
        // Am9 -> Fmaj7 -> Cadd9 -> G6 -> Am9 -> Fmaj7 -> Dm9 -> Gsus4
        double[][] chords =
        [
            [220.00, 261.63, 329.63, 493.88], // Am9
            [174.61, 220.00, 261.63, 329.63], // Fmaj7
            [261.63, 293.66, 329.63, 392.00], // Cadd9
            [196.00, 246.94, 293.66, 329.63], // G6
            [220.00, 261.63, 329.63, 493.88], // Am9
            [174.61, 220.00, 261.63, 329.63], // Fmaj7
            [293.66, 349.23, 440.00, 659.25], // Dm9
            [196.00, 261.63, 293.66, 392.00], // Gsus4
        ];

        double[] bassRoots = [110.00, 87.31, 130.81, 98.00, 110.00, 87.31, 146.83, 98.00];

        // Atmospheric warm stadium-folk string pad
        AddHarmonicPad(buf, loopSec, [220.00, 261.63, 329.63], amplitude: 0.032, breathCycles: 2.0);

        for (var b = 0; b < 8; b++)
        {
            var t0 = b * bar;
            var ch = chords[b];

            // Stem 2: Driving warm acoustic steel-guitar strum + clean electric arpeggio
            if (intensity >= MusicIntensityTier.Stem2Harmony)
            {
                double[] strums = [0.0, 1.5, 2.0, 3.0, 3.5];
                double[] strumAmps = [0.095, 0.072, 0.082, 0.075, 0.064];
                for (var si = 0; si < strums.Length; si++)
                {
                    AddAcousticRockChord(buf, t0 + (strums[si] * beat), ch, 0.72, strumAmps[si], rng);
                }

                // Shimmering clean electric guitar 8th-note arpeggio (iconic Brazilian Pop-Rock atmosphere!)
                int[] arpOrder = [0, 1, 2, 3, 2, 1, 3, 2];
                for (var step = 0; step < 8; step++)
                {
                    var freq = ch[arpOrder[step]] * 2.0; // sparkling upper octave
                    AddCleanElectricArp(buf, t0 + (step * beat * 0.5), 0.85, freq, amplitude: 0.056, rng);
                }
            }

            // Groovy melodic rock-nacional bassline (root, root, 5th/passing)
            AddWarmBass(buf, t0 + (0.0 * beat), 0.58, bassRoots[b], 0.17);
            AddWarmBass(buf, t0 + (1.5 * beat), 0.42, bassRoots[b], 0.13);
            AddWarmBass(buf, t0 + (2.0 * beat), 0.58, bassRoots[b] * 1.5, 0.13);
            AddWarmBass(buf, t0 + (3.5 * beat), 0.36, bassRoots[(b + 1) % 8], 0.11);

            // Soft, warm acoustic folk-rock kit (Kick on 1 & 2.5, gentle brushed snare on 2 & 4, light 8th hat)
            AddZabumbaBoom(buf, t0 + (0.0 * beat), 0.19, pitchStart: 118.0, pitchEnd: 52.0);
            AddZabumbaBoom(buf, t0 + (1.5 * beat), 0.14, pitchStart: 115.0, pitchEnd: 54.0);
            AddZabumbaBoom(buf, t0 + (2.5 * beat), 0.15, pitchStart: 118.0, pitchEnd: 52.0);

            AddSoftBrushSnare(buf, t0 + (1.0 * beat), 0.105, rng);
            AddSoftBrushSnare(buf, t0 + (3.0 * beat), 0.115, rng);

            for (var h = 0; h < 8; h++)
            {
                AddShaker(buf, t0 + (h * beat * 0.5), 0.048, h % 2 == 0 ? 0.028 : 0.016, rng, cutoff: 0.34);
            }
        }

        // Inspiring, uplifting Folk-Rock lead motif (clean bell-guitar + warm flute unison)
        (double BeatPos, double Freq, double DurBeats)[] rockLead =
        [
            // Bars 1–2 (Am9 -> Fmaj7)
            (0.0, 659.25, 1.5), (1.5, 587.33, 1.0), (2.5, 523.25, 1.5),
            (4.0, 523.25, 1.0), (5.0, 587.33, 1.0), (6.0, 659.25, 2.0),
            // Bars 3–4 (Cadd9 -> G6)
            (8.0, 783.99, 1.5), (9.5, 659.25, 1.0), (10.5, 587.33, 1.5),
            (12.0, 587.33, 1.0), (13.0, 659.25, 1.0), (14.0, 587.33, 1.75),
            // Bars 5–6 (Am9 -> Fmaj7 — soaring chorus lift!)
            (16.0, 880.00, 1.5), (17.5, 783.99, 1.0), (18.5, 659.25, 1.5),
            (20.0, 659.25, 1.0), (21.0, 783.99, 1.0), (22.0, 659.25, 1.75),
            // Bars 7–8 (Dm9 -> Gsus4 -> resolve back to Am9)
            (24.0, 698.46, 1.5), (25.5, 659.25, 1.0), (26.5, 587.33, 1.5),
            (28.0, 587.33, 1.25), (29.5, 523.25, 1.25), (30.75, 587.33, 1.25),
        ];

        if (intensity >= MusicIntensityTier.Stem3Full)
        {
            foreach (var (pos, freq, dur) in rockLead)
            {
                AddBreathyFlute(buf, pos * beat, dur * beat, freq, amplitude: 0.080, rng);
                AddCleanElectricArp(buf, pos * beat, Math.Min(1.5, dur * beat * 1.1), freq, amplitude: 0.055, rng);
            }
        }

        return MasterAndEncodeWav(buf, targetRms: 0.135);
    }

    // =========================================================================
    // PHYSICAL & ADDITIVE BRAZILIAN INSTRUMENT SYNTHESIZERS (100% Loop-Wrapped)
    // =========================================================================

    private static double[] CreateBuffer(double durationSec) =>
        new double[(int)Math.Round(durationSec * MusicSampleRate)];

    private static void AddHarmonicPad(double[] buf, double loopSec, ReadOnlySpan<double> freqs, double amplitude, double breathCycles)
    {
        Span<double> quantized = stackalloc double[freqs.Length];
        for (var k = 0; k < freqs.Length; k++)
            quantized[k] = Math.Round(freqs[k] * loopSec) / loopSec;

        for (var i = 0; i < buf.Length; i++)
        {
            var t = (double)i / MusicSampleRate;
            var breath = 0.80 + (0.20 * Math.Sin(TwoPi * (breathCycles / loopSec) * t));
            var sum = 0.0;
            for (var k = 0; k < quantized.Length; k++)
            {
                sum += Math.Sin(TwoPi * quantized[k] * t) * (k == 0 ? 1.0 : 0.72);
            }

            buf[i] += sum * amplitude * breath;
        }
    }

    /// <summary>Karplus-Strong physical plucked string (nylon violão or steel acoustic guitar).</summary>
    private static void AddPluckedString(
        double[] buf,
        double startSec,
        double durationSec,
        double freqHz,
        double amplitude,
        Random rng,
        double damping,
        bool nylonWarmth)
    {
        var period = Math.Max(4, (int)Math.Round(MusicSampleRate / freqHz));
        var delay = new double[period];

        // Exciter: warm low-passed noise burst + subtle fundamental pluck
        var lp = 0.0;
        var excAlpha = nylonWarmth ? 0.24 : 0.52;
        for (var i = 0; i < period; i++)
        {
            var white = (rng.NextDouble() * 2.0) - 1.0;
            lp += excAlpha * (white - lp);
            var fund = 0.32 * Math.Sin(TwoPi * i / period);
            delay[i] = lp + fund;
        }

        // Remove DC from delay line
        var mean = 0.0;
        for (var i = 0; i < period; i++) mean += delay[i];
        mean /= period;
        for (var i = 0; i < period; i++) delay[i] -= mean;

        var startIdx = (int)Math.Round(startSec * MusicSampleRate);
        var count = (int)Math.Round(durationSec * MusicSampleRate);
        var fadeStart = (int)(count * 0.84);
        var pos = 0;
        var bodyLp = 0.0;

        for (var i = 0; i < count; i++)
        {
            var nextPos = (pos + 1) % period;
            var sample = 0.5 * (delay[pos] + delay[nextPos]) * damping;
            delay[pos] = sample;
            pos = nextPos;

            // Gentle acoustic guitar wooden body resonance filter
            bodyLp += (nylonWarmth ? 0.34 : 0.58) * (sample - bodyLp);
            var env = i > fadeStart ? (double)(count - i) / Math.Max(1, count - fadeStart) : 1.0;
            var targetIdx = (startIdx + i) % buf.Length;
            buf[targetIdx] += bodyLp * amplitude * env;
        }
    }

    private static void AddNylonChord(
        double[] buf,
        double startSec,
        double[] notes,
        double durationSec,
        double amplitude,
        Random rng,
        double brightness)
    {
        var perVoice = amplitude / Math.Sqrt(notes.Length);
        var damp = 0.992 + (brightness * 0.005);
        for (var n = 0; n < notes.Length; n++)
        {
            // Natural subtle thumb-to-finger strum spread (14 ms per string)
            AddPluckedString(buf, startSec + (n * 0.014), durationSec, notes[n], perVoice, rng, damp, nylonWarmth: true);
        }
    }

    private static void AddAcousticRockChord(
        double[] buf,
        double startSec,
        double[] notes,
        double durationSec,
        double amplitude,
        Random rng)
    {
        var perVoice = amplitude / Math.Sqrt(notes.Length);
        for (var n = 0; n < notes.Length; n++)
        {
            AddPluckedString(buf, startSec + (n * 0.010), durationSec, notes[n], perVoice, rng, damping: 0.9945, nylonWarmth: false);
        }
    }

    /// <summary>Dreamy shimmering clean electric-guitar arpeggio with gentle stereo-like delay echo.</summary>
    private static void AddCleanElectricArp(
        double[] buf,
        double startSec,
        double durationSec,
        double freqHz,
        double amplitude,
        Random rng)
    {
        AddPluckedString(buf, startSec, durationSec, freqHz, amplitude, rng, damping: 0.9958, nylonWarmth: false);
        // Atmospheric dotted-eighth slapback bloom (subtle Pop-Rock shimmer)
        AddPluckedString(buf, startSec + 0.294, durationSec * 0.72, freqHz, amplitude * 0.34, rng, damping: 0.994, nylonWarmth: true);
    }

    /// <summary>Warm acoustic / electric bass with mellow fundamental + subtle woody 2nd harmonic.</summary>
    private static void AddWarmBass(double[] buf, double startSec, double durationSec, double freqHz, double amplitude)
    {
        var startIdx = (int)Math.Round(startSec * MusicSampleRate);
        var count = (int)Math.Round(durationSec * MusicSampleRate);

        for (var i = 0; i < count; i++)
        {
            var t = (double)i / MusicSampleRate;
            var attack = t < 0.016 ? t / 0.016 : 1.0;
            var release = t > durationSec - 0.04 ? Math.Clamp((durationSec - t) / 0.04, 0.0, 1.0) : 1.0;
            var env = attack * release * Math.Exp(-t * 3.1);
            var h2 = Math.Exp(-t * 6.5) * 0.24;
            var wave = Math.Sin(TwoPi * freqHz * t) + (h2 * Math.Sin(TwoPi * freqHz * 2.0 * t));
            buf[(startIdx + i) % buf.Length] += wave * env * amplitude;
        }
    }

    /// <summary>Soft, breathy wooden/bamboo flute with natural vibrato onset.</summary>
    private static void AddBreathyFlute(double[] buf, double startSec, double durationSec, double freqHz, double amplitude, Random rng)
    {
        var startIdx = (int)Math.Round(startSec * MusicSampleRate);
        var count = (int)Math.Round(durationSec * MusicSampleRate);
        var phase = 0.0;
        var breathLp = 0.0;

        for (var i = 0; i < count; i++)
        {
            var t = (double)i / MusicSampleRate;
            var attack = t < 0.055 ? t / 0.055 : 1.0;
            var release = t > durationSec - 0.08 ? Math.Clamp((durationSec - t) / 0.08, 0.0, 1.0) : 1.0;
            var env = attack * release * (0.85 + (0.15 * Math.Exp(-t * 1.8)));

            // Gentle delayed vibrato (4.8 Hz)
            var vibDepth = Math.Clamp((t - 0.14) / 0.25, 0.0, 1.0) * 0.0055;
            var instFreq = freqHz * (1.0 + (vibDepth * Math.Sin(TwoPi * 4.8 * t)));
            phase += TwoPi * instFreq / MusicSampleRate;

            var tone = Math.Sin(phase) + (0.16 * Math.Sin(phase * 2.0)) + (0.04 * Math.Sin(phase * 3.0));

            // Soft chiff / air breathiness
            var white = (rng.NextDouble() * 2.0) - 1.0;
            breathLp += 0.18 * (white - breathLp);
            var chiff = breathLp * Math.Exp(-t * 14.0) * 0.18;

            buf[(startIdx + i) % buf.Length] += (tone + chiff) * env * amplitude;
        }
    }

    /// <summary>Shimmering mellow vibraphone bar with slow tremolo motor.</summary>
    private static void AddVibraphone(double[] buf, double startSec, double durationSec, double freqHz, double amplitude)
    {
        var startIdx = (int)Math.Round(startSec * MusicSampleRate);
        var count = (int)Math.Round(durationSec * MusicSampleRate);

        for (var i = 0; i < count; i++)
        {
            var t = (double)i / MusicSampleRate;
            var attack = t < 0.008 ? t / 0.008 : 1.0;
            var release = t > durationSec - 0.06 ? Math.Clamp((durationSec - t) / 0.06, 0.0, 1.0) : 1.0;
            var tremolo = 0.88 + (0.12 * Math.Sin(TwoPi * 4.2 * t));
            var env = attack * release * Math.Exp(-t * 1.85) * tremolo;

            // Vibraphone overtone at ~4x fundamental decays quickly
            var bar = Math.Sin(TwoPi * freqHz * t) + (0.15 * Math.Sin(TwoPi * freqHz * 4.0 * t) * Math.Exp(-t * 11.0));
            buf[(startIdx + i) % buf.Length] += bar * env * amplitude;
        }
    }

    /// <summary>Resonant wooden tropical marimba.</summary>
    private static void AddWoodenMarimba(double[] buf, double startSec, double durationSec, double freqHz, double amplitude)
    {
        var startIdx = (int)Math.Round(startSec * MusicSampleRate);
        var count = (int)Math.Round(durationSec * MusicSampleRate);

        for (var i = 0; i < count; i++)
        {
            var t = (double)i / MusicSampleRate;
            var attack = t < 0.005 ? t / 0.005 : 1.0;
            var env = attack * Math.Exp(-t * 6.2);
            var wood = Math.Sin(TwoPi * freqHz * t) + (0.20 * Math.Sin(TwoPi * freqHz * 3.98 * t) * Math.Exp(-t * 18.0));
            buf[(startIdx + i) % buf.Length] += wood * env * amplitude;
        }
    }

    /// <summary>Warm Brazilian Sanfona (accordion) with gentle dual-reed musette detuning.</summary>
    private static void AddWarmAccordion(double[] buf, double startSec, double durationSec, double freqHz, double amplitude)
    {
        var startIdx = (int)Math.Round(startSec * MusicSampleRate);
        var count = (int)Math.Round(durationSec * MusicSampleRate);
        var lp = 0.0;

        for (var i = 0; i < count; i++)
        {
            var t = (double)i / MusicSampleRate;
            var attack = t < 0.035 ? t / 0.035 : 1.0;
            var release = t > durationSec - 0.045 ? Math.Clamp((durationSec - t) / 0.045, 0.0, 1.0) : 1.0;
            var env = attack * release;

            // Classic warm French/Nordestino musette beat (~1.4 Hz detuned pair)
            var reedA = Math.Sin(TwoPi * freqHz * t)
                + (0.38 * Math.Sin(TwoPi * freqHz * 2.0 * t))
                + (0.16 * Math.Sin(TwoPi * freqHz * 3.0 * t));
            var reedB = Math.Sin(TwoPi * (freqHz * 1.0025) * t)
                + (0.30 * Math.Sin(TwoPi * (freqHz * 1.0025) * 2.0 * t));

            var raw = (reedA + (0.75 * reedB)) * 0.55;
            lp += 0.30 * (raw - lp);
            buf[(startIdx + i) % buf.Length] += lp * env * amplitude;
        }
    }

    /// <summary>Warm Brazilian Zabumba / Surdo / Soft Acoustic Kick boom.</summary>
    private static void AddZabumbaBoom(double[] buf, double startSec, double amplitude, double pitchStart, double pitchEnd)
    {
        var startIdx = (int)Math.Round(startSec * MusicSampleRate);
        var count = (int)Math.Round(0.24 * MusicSampleRate);
        var phase = 0.0;

        for (var i = 0; i < count; i++)
        {
            var t = (double)i / MusicSampleRate;
            var freq = pitchEnd + ((pitchStart - pitchEnd) * Math.Exp(-t * 34.0));
            phase += TwoPi * freq / MusicSampleRate;
            var env = (t < 0.004 ? t / 0.004 : 1.0) * Math.Exp(-t * 14.5);
            buf[(startIdx + i) % buf.Length] += Math.Sin(phase) * env * amplitude;
        }
    }

    /// <summary>Gentle brushed snare drum for Acoustic Rock Nacional.</summary>
    private static void AddSoftBrushSnare(double[] buf, double startSec, double amplitude, Random rng)
    {
        var startIdx = (int)Math.Round(startSec * MusicSampleRate);
        var count = (int)Math.Round(0.14 * MusicSampleRate);
        var lp = 0.0;
        var prev = 0.0;

        for (var i = 0; i < count; i++)
        {
            var t = (double)i / MusicSampleRate;
            var white = (rng.NextDouble() * 2.0) - 1.0;
            var hp = white - (0.62 * prev);
            prev = white;
            lp += 0.34 * (hp - lp);

            var brushEnv = (t < 0.004 ? t / 0.004 : 1.0) * Math.Exp(-t * 24.0);
            var body = Math.Sin(TwoPi * 190.0 * t) * Math.Exp(-t * 36.0) * 0.35;
            buf[(startIdx + i) % buf.Length] += ((lp * 0.85) + body) * brushEnv * amplitude;
        }
    }

    /// <summary>Brushed Brazilian Ganzá / Caxixi / Soft Hi-Hat shaker.</summary>
    private static void AddShaker(double[] buf, double startSec, double durationSec, double amplitude, Random rng, double cutoff)
    {
        var startIdx = (int)Math.Round(startSec * MusicSampleRate);
        var count = (int)Math.Round(durationSec * MusicSampleRate);
        var prev = 0.0;
        var lp = 0.0;

        for (var i = 0; i < count; i++)
        {
            var t = (double)i / MusicSampleRate;
            var white = (rng.NextDouble() * 2.0) - 1.0;
            var hp = white - (0.72 * prev);
            prev = white;
            lp += cutoff * (hp - lp);

            var env = Math.Sin(Math.PI * (t / durationSec)) * Math.Exp(-t * 20.0);
            buf[(startIdx + i) % buf.Length] += lp * env * amplitude;
        }
    }

    /// <summary>Warm wooden rim-click / soft tamborim pulse.</summary>
    private static void AddRimClick(double[] buf, double startSec, double amplitude)
    {
        var startIdx = (int)Math.Round(startSec * MusicSampleRate);
        var count = (int)Math.Round(0.042 * MusicSampleRate);

        for (var i = 0; i < count; i++)
        {
            var t = (double)i / MusicSampleRate;
            var env = (t < 0.002 ? t / 0.002 : 1.0) * Math.Exp(-t * 95.0);
            var click = (Math.Sin(TwoPi * 940.0 * t) + (0.45 * Math.Sin(TwoPi * 1810.0 * t))) * 0.7;
            buf[(startIdx + i) % buf.Length] += click * env * amplitude;
        }
    }

    /// <summary>Delicate metallic Northeastern Baião Triângulo (inharmonic ring softly damped).</summary>
    private static void AddTriangle(double[] buf, double startSec, double durationSec, double amplitude, bool open)
    {
        var startIdx = (int)Math.Round(startSec * MusicSampleRate);
        var count = (int)Math.Round(durationSec * MusicSampleRate);
        var decay = open ? 18.0 : 52.0;

        for (var i = 0; i < count; i++)
        {
            var t = (double)i / MusicSampleRate;
            var env = (t < 0.002 ? t / 0.002 : 1.0) * Math.Exp(-t * decay);
            var ring = (0.55 * Math.Sin(TwoPi * 2640.0 * t))
                + (0.30 * Math.Sin(TwoPi * 4120.0 * t))
                + (0.15 * Math.Sin(TwoPi * 5980.0 * t));
            buf[(startIdx + i) % buf.Length] += ring * env * amplitude;
        }
    }

    // =========================================================================
    // WARM MASTERING & PCM16 WAV ENCODING
    // =========================================================================

    private static byte[] MasterAndEncodeWav(double[] samples, double targetRms)
    {
        if (samples.Length == 0)
            return [];

        // 1. Remove DC offset
        var mean = 0.0;
        for (var i = 0; i < samples.Length; i++) mean += samples[i];
        mean /= samples.Length;

        // 2. Gentle 45 Hz high-pass (subsonic cleanup) + 7.5 kHz warmth low-pass
        var hpAlpha = 1.0 / (1.0 + (TwoPi * 45.0 / MusicSampleRate));
        var lpAlpha = (TwoPi * 7500.0 / MusicSampleRate) / (1.0 + (TwoPi * 7500.0 / MusicSampleRate));

        var prevIn = 0.0;
        var prevHp = 0.0;
        var prevLp = 0.0;
        var sumSq = 0.0;

        for (var i = 0; i < samples.Length; i++)
        {
            var x = samples[i] - mean;
            var hp = hpAlpha * (prevHp + x - prevIn);
            prevIn = x;
            prevHp = hp;

            prevLp += lpAlpha * (hp - prevLp);
            samples[i] = prevLp;
            sumSq += prevLp * prevLp;
        }

        // 3. Consistent musical loudness across all 5 biomes + transparent soft-knee ceiling
        var rms = Math.Sqrt(sumSq / samples.Length);
        var gain = rms > 1e-5 ? Math.Clamp(targetRms / rms, 0.4, 2.8) : 1.0;

        const int headerSize = 44;
        var dataSize = samples.Length * 2;
        var wav = new byte[headerSize + dataSize];
        var span = wav.AsSpan();

        span[0] = (byte)'R';
        span[1] = (byte)'I';
        span[2] = (byte)'F';
        span[3] = (byte)'F';
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(4, 4), 36 + dataSize);
        span[8] = (byte)'W';
        span[9] = (byte)'A';
        span[10] = (byte)'V';
        span[11] = (byte)'E';

        span[12] = (byte)'f';
        span[13] = (byte)'m';
        span[14] = (byte)'t';
        span[15] = (byte)' ';
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(16, 4), 16);
        BinaryPrimitives.WriteInt16LittleEndian(span.Slice(20, 2), 1); // PCM
        BinaryPrimitives.WriteInt16LittleEndian(span.Slice(22, 2), 1); // Mono
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(24, 4), MusicSampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(28, 4), MusicSampleRate * 2);
        BinaryPrimitives.WriteInt16LittleEndian(span.Slice(32, 2), 2);
        BinaryPrimitives.WriteInt16LittleEndian(span.Slice(34, 2), 16);

        span[36] = (byte)'d';
        span[37] = (byte)'a';
        span[38] = (byte)'t';
        span[39] = (byte)'a';
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(40, 4), dataSize);

        // 4. Zero-crossing 24-sample cosine loop boundary taper (~1.1 ms) guaranteeing mathematically click-free wraps
        var edge = Math.Min(24, samples.Length / 8);
        for (var i = 0; i < edge; i++)
        {
            var fade = 0.5 * (1.0 - Math.Cos(Math.PI * i / edge));
            samples[i] *= fade;
            samples[samples.Length - 1 - i] *= fade;
        }

        for (var i = 0; i < samples.Length; i++)
        {
            var s = samples[i] * gain;
            // Transparent linear body below 0.72, gentle soft-knee ceiling at 0.88
            var abs = Math.Abs(s);
            if (abs > 0.72)
            {
                var excess = abs - 0.72;
                const double headroom = 0.16;
                var limited = 0.72 + (headroom * (excess / (excess + headroom)));
                s = s >= 0.0 ? limited : -limited;
            }

            var pcm = (short)Math.Clamp(Math.Round(s * 32767.0), short.MinValue, short.MaxValue);
            BinaryPrimitives.WriteInt16LittleEndian(span.Slice(headerSize + (i * 2), 2), pcm);
        }

        return wav;
    }
}
