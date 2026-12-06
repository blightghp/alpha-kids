using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using AlphaKids.Domain.Adaptive;
using AlphaKids.Domain.Common;
using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Progress;

namespace AlphaKids.Domain.Simulation;

/// <summary>One recorded deterministic event inside a school/QA replay stream (Etapa 6 / Pillar 5.1).</summary>
public readonly record struct ReplayInputEvent(
    int FrameIndex,
    int ActionCode,
    int ValueA,
    int ValueB);

/// <summary>Bit-exact deterministic verification snapshot produced by <see cref="DeterministicReplayRunner"/>.</summary>
public sealed record GoldenFrameReport(
    int Seed,
    int TotalFrames,
    int ExercisesExecuted,
    string FinalChecksumHex,
    Fixed16 FinalTrajectoryX,
    Fixed16 FinalTrajectoryY,
    CognitiveState FinalCognitiveState,
    double FinalChildTheta,
    int TotalParticlesStepped);

/// <summary>
/// Stage 6 Deterministic "Golden Frame" Replay Engine (Pillar 5.1 / V2_MASTER_PLAN Etapa 6):
/// runs a fixed-timestep Q16.16 simulation + SoA visual step + INT8 cognitive inference + IAUS Utility AI +
/// Elo/IRT calibration + seeded 16-type exercise generation from a fixed seed and event tape, producing a
/// cryptographic SHA-256 golden checksum that is bit-for-bit identical across repeated runs and distinct CPUs.
/// </summary>
public static class DeterministicReplayRunner
{
    public const int DefaultGoldenFrames = 180; // 3 seconds at h_fix = 1/60 s

    /// <summary>Executes the canonical deterministic golden replay tape for a given seed.</summary>
    public static GoldenFrameReport RunCanonical(int seed = 42, int frames = DefaultGoldenFrames)
    {
        var safeFrames = Math.Clamp(frames, 16, 3600);
        var events = BuildCanonicalTape(safeFrames);
        return Run(seed, safeFrames, events);
    }

    /// <summary>Executes an arbitrary deterministic replay tape and computes its SHA-256 Golden Frame checksum.</summary>
    public static GoldenFrameReport Run(int seed, int frames, IReadOnlyList<ReplayInputEvent> events)
    {
        ArgumentNullException.ThrowIfNull(events);
        var safeFrames = Math.Clamp(frames, 1, 3600);

        var rng = new SeededDomainRandom(seed);
        var soa = new SoAVisualWorld(capacity: 64);
        var tutor = new UtilityTutorBrain();
        var profile = new ChildProfile
        {
            Id = new Guid(seed, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1),
            Name = "Estudante",
            ChildTheta = 0.0,
        };
        var skill = new SkillState { SkillId = "W.CVCV", PKnown = KnowledgeTracer.InitialPKnown, Difficulty = 2, EloDifficulty = 0.0 };
        profile.Skills[skill.SkillId] = skill;

        // Seed 8 deterministic Q16.16 trajectory bodies + SoA particles
        var posX = Fixed16.FromInt(120);
        var posY = Fixed16.FromInt(360);
        var velX = Fixed16.FromFloat(96f);
        var velY = Fixed16.FromFloat(-48f);
        var gravity = Fixed16.FromFloat(180f);
        var dtFix = Fixed16.FromRatio(1, 60); // exact Q16.16 representation of 1/60 s

        for (var p = 0; p < 8; p++)
        {
            soa.Spawn(
                x: 160f + (p * 110f),
                y: 260f + ((p % 3) * 40f),
                vx: p % 2 == 0 ? 18f : -18f,
                vy: -24f - (p * 3f),
                gravity: 65f,
                drag: 0.98f,
                size: 8f,
                rotation: 0f,
                spin: 1.5f,
                life: 6f,
                colorRgba: 0xFFC93CFFu,
                kind: 1);
        }

        var allTypes = Enum.GetValues<ExerciseType>();
        var exercisesRun = 0;
        var eventCursor = 0;
        var lastCog = CognitiveState.IdealFlow;
        var totalParticlesStepped = 0;

        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> buf = stackalloc byte[32];
        BinaryPrimitives.WriteInt32LittleEndian(buf[0..4], seed);
        BinaryPrimitives.WriteInt32LittleEndian(buf[4..8], safeFrames);
        hasher.AppendData(buf[0..8]);

        for (var f = 0; f < safeFrames; f++)
        {
            // 1. Exact Q16.16 integer fixed-point kinematics (100% identical across x64/ARM64 CPUs!)
            velY += gravity * dtFix;
            posX += velX * dtFix;
            posY += velY * dtFix;
            if (posY.Raw > Fixed16.FromInt(540).Raw)
            {
                posY = Fixed16.FromInt(540);
                velY = new Fixed16(-(velY.Raw * 3 / 4));
            }

            if (posX.Raw > Fixed16.FromInt(1140).Raw || posX.Raw < Fixed16.FromInt(80).Raw)
            {
                velX = new Fixed16(-velX.Raw);
            }

            // 2. Fixed-step SoA simulation
            soa.StepFixed(FixedTimestepClock.DefaultFixedStep);
            totalParticlesStepped += soa.Count;

            // 3. Process deterministic tape events scheduled on this frame
            while (eventCursor < events.Count && events[eventCursor].FrameIndex <= f)
            {
                var ev = events[eventCursor++];
                var type = allTypes[Math.Abs(ev.ActionCode) % allTypes.Length];
                var difficulty = Math.Clamp(1 + (Math.Abs(ev.ValueA) % 5), 1, 5);
                var ex = ExerciseGenerator.Generate(new SkillId("W.CVCV"), type, difficulty, rng);
                var firstTry = (ev.ValueB & 1) == 0;
                exercisesRun++;

                KnowledgeTracer.Update(skill, firstTry, Math.Max(2, ex.Options.Count), new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero).AddSeconds(f));
                EloIrtCalibrator.Update(profile, skill, firstTry, Math.Max(2, ex.Options.Count));

                var feat = new CognitiveFeatureVector(
                    RecentAccuracy: firstTry ? 0.85f : 0.45f,
                    ErrorStreakNorm: firstTry ? 0f : 0.5f,
                    ResponseLatencyNorm: 0.30f,
                    HesitationRate: 0.10f,
                    ImpulsiveTapRate: 0.05f,
                    HintRate: 0.05f,
                    MirrorErrorRate: firstTry ? 0f : 0.25f,
                    VoicingErrorRate: 0f,
                    SyllableOrderErrorRate: 0f,
                    SkillPKnown: (float)skill.PKnown,
                    EloAdvantageNorm: Math.Clamp((float)((profile.ChildTheta + 3.0) / 6.0), 0f, 1f),
                    SessionProgress: (float)(f + 1) / safeFrames,
                    CorrectStreakNorm: firstTry ? 0.4f : 0f,
                    ConsecutiveRevealsNorm: 0f,
                    VisualDensityLoad: 0.35f,
                    SessionMinutesNorm: 0.20f);

                lastCog = CognitiveMicroNetInt8.Classify(in feat).State;
                var ctx = new TutorWorldContext(lastCog, firstTry ? 0 : 1, 4.5f, false, false, firstTry ? 2 : 0, 2.0f, false);
                var dec = tutor.Evaluate(in ctx);

                // Fold exercise focus, cognitive state, and tutor action into cryptographic golden digest
                var focusBytes = Encoding.UTF8.GetBytes(ex.Focus);
                hasher.AppendData(focusBytes);
                BinaryPrimitives.WriteInt32LittleEndian(buf[0..4], (int)lastCog);
                BinaryPrimitives.WriteInt32LittleEndian(buf[4..8], (int)dec.Action);
                BinaryPrimitives.WriteInt32LittleEndian(buf[8..12], (int)Math.Round(profile.ChildTheta * 10000.0));
                hasher.AppendData(buf[0..12]);
            }

            // Fold frame's exact Q16.16 raw bits every 15 frames (4 Hz golden checkpoints)
            if ((f % 15) == 0 || f == safeFrames - 1)
            {
                BinaryPrimitives.WriteInt32LittleEndian(buf[0..4], f);
                BinaryPrimitives.WriteInt32LittleEndian(buf[4..8], posX.Raw);
                BinaryPrimitives.WriteInt32LittleEndian(buf[8..12], posY.Raw);
                BinaryPrimitives.WriteInt32LittleEndian(buf[12..16], velX.Raw);
                BinaryPrimitives.WriteInt32LittleEndian(buf[16..20], velY.Raw);
                BinaryPrimitives.WriteInt32LittleEndian(buf[20..24], soa.Count);
                hasher.AppendData(buf[0..24]);
            }
        }

        var digest = Convert.ToHexString(hasher.GetHashAndReset()).ToLowerInvariant();
        return new GoldenFrameReport(
            Seed: seed,
            TotalFrames: safeFrames,
            ExercisesExecuted: exercisesRun,
            FinalChecksumHex: digest,
            FinalTrajectoryX: posX,
            FinalTrajectoryY: posY,
            FinalCognitiveState: lastCog,
            FinalChildTheta: profile.ChildTheta,
            TotalParticlesStepped: totalParticlesStepped);
    }

    private static List<ReplayInputEvent> BuildCanonicalTape(int frames)
    {
        var list = new List<ReplayInputEvent>(16);
        var step = Math.Max(1, frames / 16);
        for (var i = 0; i < 16; i++)
        {
            var frame = Math.Min(frames - 1, i * step);
            // Exercises all 16 ExerciseType values across difficulties 1..5 with alternating outcomes
            list.Add(new ReplayInputEvent(frame, ActionCode: i, ValueA: i, ValueB: i % 4 == 3 ? 1 : 0));
        }

        return list;
    }
}
