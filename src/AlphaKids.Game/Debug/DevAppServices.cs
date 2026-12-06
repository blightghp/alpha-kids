using AlphaKids.Application.Abstractions;
using AlphaKids.Application.Services;
using AlphaKids.Domain.Adaptive;
using AlphaKids.Domain.Common;
using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Legal;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Worlds;

namespace AlphaKids.Game.Debug;

/// <summary>
/// Sample exercises for every <see cref="ExerciseType"/> + lightweight in-memory <see cref="AppServices"/>
/// so scenes and minigames can be developed and tested in isolation before M2/M3 are wired.
/// </summary>
public static class DevAppServices
{
    public static AppServices Create(Random random, IGenerativePedagogyService? generativeAi = null)
    {
        var profiles = new DevProfileService();
        return new AppServices(
            profiles,
            new DevPlacementService(random),
            new DevLearningService(random),
            new DevReportService(generativeAi),
            new DevOnboardingService(profiles));
    }

    public static Exercise SampleExercise(ExerciseType type, int difficulty = 1) => type switch
    {
        ExerciseType.LetterSound => new Exercise
        {
            Type = ExerciseType.LetterSound,
            Skill = SkillId.Letter("M"),
            Difficulty = difficulty,
            Instruction = "Estoure o balão com a letra do som:",
            PromptSpeech = "M de macaco!",
            ImageKey = "macaco",
            Focus = "M",
            Options =
            [
                new("o1", "M", true, "éme"),
                new("o2", "A", false, "á"),
                new("o3", "S", false, "ésse"),
                new("o4", "B", false, "bê"),
            ],
        },
        ExerciseType.SyllableHunt => new Exercise
        {
            Type = ExerciseType.SyllableHunt,
            Skill = SkillId.SyllableFamily("B"),
            Difficulty = difficulty,
            Instruction = "Colha a fruta com a sílaba:",
            PromptSpeech = "BA",
            Focus = "BA",
            Options =
            [
                new("o1", "BA", true, "ba"),
                new("o2", "BE", false, "be"),
                new("o3", "BI", false, "bi"),
                new("o4", "BO", false, "bo"),
            ],
        },
        ExerciseType.WordBuild => new Exercise
        {
            Type = ExerciseType.WordBuild,
            Skill = new SkillId("W.CVCV"),
            Difficulty = difficulty,
            Instruction = "Monte a palavra nos vagões do trem:",
            PromptSpeech = "macaco",
            PromptText = "MACACO",
            PromptSyllables = ["MA", "CA", "CO"],
            ImageKey = "macaco",
            Focus = "MACACO",
            ShowSyllableColors = difficulty <= 3,
            TargetSequence = ["MA", "CA", "CO"],
            Options =
            [
                new("o1", "CA", true, "ca"),
                new("o2", "MA", true, "ma"),
                new("o3", "CO", true, "co"),
                new("o4", "PA", false, "pa"),
                new("o5", "LA", false, "la"),
            ],
        },
        ExerciseType.Rhyme => new Exercise
        {
            Type = ExerciseType.Rhyme,
            Skill = new SkillId("PA.RIMA"),
            Difficulty = difficulty,
            Instruction = "Qual palavra rima com:",
            PromptText = "BOLA",
            PromptSpeech = "bola",
            ImageKey = "bola",
            Focus = "BOLA",
            Options =
            [
                new("o1", "COLA", true, "cola"),
                new("o2", "GATO", false, "gato", "gato"),
                new("o3", "PIPA", false, "pipa", "pipa"),
            ],
        },
        ExerciseType.SyllableCount => new Exercise
        {
            Type = ExerciseType.SyllableCount,
            Skill = new SkillId("PA.SILABAS"),
            Difficulty = difficulty,
            Instruction = "Bata o tambor uma vez para cada sílaba:",
            PromptText = "BANANA",
            PromptSpeech = "banana",
            PromptSyllables = ["BA", "NA", "NA"],
            ImageKey = "banana",
            Focus = "BANANA",
            TargetSequence = ["BA", "NA", "NA"],
            ShowSyllableColors = true,
            Options =
            [
                new("o1", "1", false),
                new("o2", "2", false),
                new("o3", "3", true),
                new("o4", "4", false),
            ],
        },
        ExerciseType.MirrorLetters => new Exercise
        {
            Type = ExerciseType.MirrorLetters,
            Skill = new SkillId("D.ESPELHADAS"),
            Difficulty = difficulty,
            Instruction = "Encontre todas as conchas com a letra:",
            PromptText = "B",
            PromptSpeech = "letra B, de bola",
            Focus = "B",
            Options =
            [
                new("o1", "B", true), new("o2", "D", false), new("o3", "P", false), new("o4", "B", true),
                new("o5", "Q", false), new("o6", "D", false), new("o7", "B", true), new("o8", "P", false),
            ],
        },
        ExerciseType.WordListen => new Exercise
        {
            Type = ExerciseType.WordListen,
            Skill = new SkillId("D.SURDAS_SONORAS"),
            Difficulty = difficulty,
            Instruction = "Ouça e pesque o peixe com a palavra:",
            PromptSpeech = "pato",
            Focus = "PATO",
            ShowSyllableColors = difficulty <= 3,
            Options =
            [
                new("o1", "PATO", true, "pato"),
                new("o2", "BATO", false, "bato"),
                new("o3", "GATO", false, "gato"),
                new("o4", "RATO", false, "rato"),
            ],
        },
        ExerciseType.WordRead => new Exercise
        {
            Type = ExerciseType.WordRead,
            Skill = new SkillId("W.CVCV"),
            Difficulty = difficulty,
            Instruction = "Leia a palavra e toque na figura certa:",
            PromptText = "SAPO",
            PromptSpeech = "sapo",
            PromptSyllables = ["SA", "PO"],
            Focus = "SAPO",
            ShowSyllableColors = difficulty <= 3,
            Options =
            [
                new("o1", "SAPO", true, "sapo", "sapo"),
                new("o2", "GATO", false, "gato", "gato"),
                new("o3", "BOLA", false, "bola", "bola"),
            ],
        },
        ExerciseType.SentenceRead => new Exercise
        {
            Type = ExerciseType.SentenceRead,
            Skill = new SkillId("F.COMPREENSAO"),
            Difficulty = difficulty,
            Instruction = "Leia a frase e responda:",
            PromptText = "O GATO BEBE LEITE.",
            PromptSpeech = "O gato bebe leite.",
            Question = "O QUE O GATO BEBE?",
            Focus = "LEITE",
            Options =
            [
                new("o1", "LEITE", true, "leite", "leite"),
                new("o2", "SUCO", false, "suco", "suco"),
                new("o3", "BOLA", false, "bola", "bola"),
            ],
        },
        ExerciseType.LetterTrace => new Exercise
        {
            Type = ExerciseType.LetterTrace,
            Skill = SkillId.Letter("A"),
            Difficulty = difficulty,
            Instruction = "Desenhe a letra na areia seguindo os pontinhos:",
            PromptText = "A",
            PromptSpeech = "A de abacaxi",
            ImageKey = "abacaxi",
            Focus = "A",
            TargetSequence = ["A"],
        },
        ExerciseType.PhonemeBlend => new Exercise
        {
            Type = ExerciseType.PhonemeBlend,
            Skill = new SkillId("PA.SONS"),
            Difficulty = difficulty,
            Instruction = "Junte os sons da fábrica e descubra a palavra:",
            PromptText = "MACACO",
            PromptSyllables = ["MA", "CA", "CO"],
            PromptSpeech = "ma... ca... co... macaco",
            TargetSequence = ["MA", "CA", "CO"],
            ShowSyllableColors = true,
            Focus = "MACACO",
            Options =
            [
                new("o1", "MACACO", true, "macaco", "macaco"),
                new("o2", "TUCANO", false, "tucano", "tucano"),
                new("o3", "BANANA", false, "banana", "banana"),
            ],
        },
        ExerciseType.SyllableCloze => new Exercise
        {
            Type = ExerciseType.SyllableCloze,
            Skill = new SkillId("S.B"),
            Difficulty = difficulty,
            Instruction = "Qual sílaba completa a ponte da palavra?",
            PromptText = "BA - ___ - NA",
            PromptSyllables = ["BA", "NA", "NA"],
            PromptSpeech = "banana",
            ImageKey = "banana",
            TargetSequence = ["NA", "1"],
            ShowSyllableColors = true,
            Focus = "BANANA",
            Options =
            [
                new("o1", "NA", true, "na"),
                new("o2", "MA", false, "ma"),
                new("o3", "LA", false, "la"),
                new("o4", "PA", false, "pa"),
            ],
        },
        ExerciseType.MemoryMatch => new Exercise
        {
            Type = ExerciseType.MemoryMatch,
            Skill = new SkillId("W.CVCV"),
            Difficulty = difficulty,
            Instruction = "Encontre os pares: junte cada palavra com sua figura!",
            PromptText = "GATO",
            PromptSyllables = ["GA", "TO"],
            PromptSpeech = "Vire duas cartas para encontrar cada palavra e sua figura!",
            TargetSequence = ["GATO", "BOLA", "SAPO"],
            ShowSyllableColors = true,
            Focus = "GATO",
            Options =
            [
                new("o1", "GATO", true, "gato", null),
                new("o2", "BOLA", true, "bola", "bola"),
                new("o3", "SAPO", true, "sapo", null),
                new("o4", "GATO", true, "gato", "gato"),
                new("o5", "BOLA", true, "bola", null),
                new("o6", "SAPO", true, "sapo", "sapo"),
            ],
        },
        ExerciseType.RiddleRead => new Exercise
        {
            Type = ExerciseType.RiddleRead,
            Skill = new SkillId("F.COMPREENSAO"),
            Difficulty = difficulty,
            Instruction = "Leia a adivinha do Saci e descubra a resposta:",
            PromptText = "Tem coroa de folhas verdes e é docinho por dentro.\nNasce no Brasil e dá um suco bem fresquinho!",
            Question = "O QUE É, O QUE É?",
            PromptSpeech = "Tem coroa de folhas verdes e é docinho por dentro. Nasce no Brasil e dá um suco bem fresquinho! O que é, o que é?",
            ShowSyllableColors = true,
            Focus = "ABACAXI",
            Options =
            [
                new("o1", "ABACAXI", true, "abacaxi", "abacaxi"),
                new("o2", "BANANA", false, "banana", "banana"),
                new("o3", "CAJU", false, "caju", "caju"),
            ],
        },
        ExerciseType.SentenceBuild => new Exercise
        {
            Type = ExerciseType.SentenceBuild,
            Skill = new SkillId("F.FRASES"),
            Difficulty = difficulty,
            Instruction = "Coloque as palavras em ordem para formar a frase:",
            PromptText = "O GATO BEBE LEITE.",
            PromptSpeech = "o gato bebe leite",
            ImageKey = "leite",
            TargetSequence = ["O", "GATO", "BEBE", "LEITE."],
            Focus = "LEITE",
            Options =
            [
                new("o1", "BEBE", true, "bebe"),
                new("o2", "O", true, "o"),
                new("o3", "LEITE.", true, "leite"),
                new("o4", "GATO", true, "gato"),
            ],
        },
        ExerciseType.WordLadder => new Exercise
        {
            Type = ExerciseType.WordLadder,
            Skill = new SkillId("D.SURDAS_SONORAS"),
            Difficulty = difficulty,
            Instruction = "Troque uma letra de PATO para formar GATO:",
            PromptText = "PATO",
            Question = "GATO",
            PromptSyllables = ["GA", "TO"],
            PromptSpeech = "Troque uma letra de pato para formar gato",
            ImageKey = "gato",
            TargetSequence = ["PATO", "GATO", "0", "G"],
            ShowSyllableColors = true,
            Focus = "GATO",
            Options =
            [
                new("o1", "G", true, "gê"),
                new("o2", "B", false, "bê"),
                new("o3", "C", false, "cê"),
                new("o4", "R", false, "érre"),
            ],
        },
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    };

    private sealed class DevProfileService : IProfileService
    {
        private readonly List<ChildProfile> _profiles =
        [
            new()
            {
                Name = "Lucas",
                AvatarKey = "avatar_arara",
                CreatedAt = DateTimeOffset.Now.AddDays(-5),
                LastPlayedAt = DateTimeOffset.Now.AddHours(-2),
                PlacementCompleted = true,
                Level = ReadingLevel.SilabicoAlfabetico,
                PlacementLevel = ReadingLevel.Silabico,
                Stars = 14,
                SessionsCompleted = 6,
                UnlockedWorlds = [1, 2, 3],
                Stickers = ["fig_arara_azul", "fig_tucano", "fig_caju", "fig_pipa", "fig_saci"],
            },
        ];

        public IReadOnlyList<ChildProfile> ListProfiles() => _profiles.AsReadOnly();

        public ChildProfile Create(string name, string avatarKey)
        {
            var p = new ChildProfile
            {
                Name = name.Trim(),
                AvatarKey = avatarKey,
                CreatedAt = DateTimeOffset.Now,
            };
            _profiles.Add(p);
            return p;
        }

        public void Save(ChildProfile profile)
        {
            if (!_profiles.Any(p => p.Id == profile.Id)) _profiles.Add(profile);
        }

        public void Delete(Guid id) => _profiles.RemoveAll(p => p.Id == id);
    }

    private sealed class DevPlacementService(Random rng) : IPlacementService
    {
        public IPlacementSession Start(ChildProfile profile) => new Session(profile, rng);

        private sealed class Session(ChildProfile profile, Random rng) : IPlacementSession
        {
            private readonly ExerciseType[] _types =
            [
                ExerciseType.Rhyme, ExerciseType.LetterSound, ExerciseType.SyllableHunt,
                ExerciseType.WordBuild, ExerciseType.WordRead, ExerciseType.SentenceRead,
            ];

            private int _index;
            private int _correct;

            public Exercise? Current => IsComplete ? null : SampleExercise(_types[_index], 1 + (_index / 2));
            public bool IsComplete => _index >= _types.Length;
            public int Answered => _index;
            public int MaxItems => _types.Length;

            public void Submit(ExerciseResult result)
            {
                if (result.FirstTryCorrect) _correct++;
                _index++;
            }

            public ReadingLevel Complete()
            {
                var level = ReadingLevelExtensions.Clamp(Math.Min(5, _correct));
                profile.PlacementCompleted = true;
                profile.PlacementLevel = level;
                profile.Level = level;
                profile.UnlockedWorlds = WorldCatalog.All.Where(w => w.MinLevel <= level).Select(w => w.Id).ToList();
                if (!profile.UnlockedWorlds.Contains(1)) profile.UnlockedWorlds.Insert(0, 1);
                _ = rng;
                return level;
            }
        }
    }

    private sealed class DevLearningService(Random rng) : ILearningSessionService
    {
        public ILearningSession Start(ChildProfile profile, int worldId) => new Session(profile, worldId, null, rng);

        public ILearningSession StartStage(ChildProfile profile, int worldId, string stageId) =>
            new Session(profile, worldId, stageId, rng);

        public int RecommendedWorld(ChildProfile profile) =>
            profile.UnlockedWorlds.Count > 0 ? profile.UnlockedWorlds.Max() : 1;

        public bool IsWorldUnlocked(ChildProfile profile, int worldId) =>
            worldId == 1 || profile.UnlockedWorlds.Contains(worldId);

        public double WorldProgress(ChildProfile profile, int worldId) =>
            worldId == 1 ? 0.65 : worldId == 2 ? 0.3 : 0.0;

        private sealed class Session(ChildProfile profile, int worldId, string? stageId, Random rng) : ILearningSession
        {
            private readonly DateTimeOffset _started = DateTimeOffset.Now;
            private readonly ExerciseType[] _all = Enum.GetValues<ExerciseType>();
            private readonly HashSet<string> _unlockedStagesBefore = IslandStageCatalog.Get(worldId).GetUnlockedStageIds(profile);
            private int _correct;

            public int WorldId { get; } = worldId;
            public string? StageId { get; } = stageId;
            public int Total => Math.Clamp(profile.Settings.SessionLength, 4, 12);
            public int Answered { get; private set; }
            public bool IsComplete => Answered >= Total;

            public Exercise? Next()
            {
                if (IsComplete) return null;
                var stage = IslandStageCatalog.FindStage(WorldId, StageId);
                var type = stage?.PreferredType ?? _all[(Answered + rng.Next(_all.Length)) % _all.Length];
                return SampleExercise(type, 2);
            }

            public void Submit(ExerciseResult result)
            {
                if (result.FirstTryCorrect) _correct++;
                Answered++;
            }

            public SessionSummary Complete()
            {
                var stars = Answered == 0 ? 1 : (double)_correct / Answered >= 0.85 ? 3 : (double)_correct / Answered >= 0.6 ? 2 : 1;
                profile.Stars += stars;
                profile.SessionsCompleted++;
                profile.LastPlayedAt = DateTimeOffset.Now;

                List<string> newlyUnlockedStages = [];
                if (!string.IsNullOrWhiteSpace(StageId))
                {
                    if (!profile.Stages.TryGetValue(StageId, out var rec))
                    {
                        rec = new StageProgressRecord { StageId = StageId, WorldId = WorldId };
                        profile.Stages[StageId] = rec;
                    }

                    rec.BestStars = Math.Max(rec.BestStars, stars);
                    rec.Completions++;
                    rec.BestAccuracy = Math.Max(rec.BestAccuracy, Answered > 0 ? (double)_correct / Answered : 1.0);
                    rec.CompletedAt = DateTimeOffset.Now;
                    profile.LastStageByWorld[WorldId] = StageId;

                    var after = IslandStageCatalog.Get(WorldId).GetUnlockedStageIds(profile);
                    newlyUnlockedStages = after.Where(id => !_unlockedStagesBefore.Contains(id)).ToList();
                }

                var newStickers = new List<string>();
                var nextSticker = StickerCatalog.All.FirstOrDefault(s => !profile.Stickers.Contains(s.Key));
                if (nextSticker is not null)
                {
                    profile.Stickers.Add(nextSticker.Key);
                    newStickers.Add(nextSticker.Key);
                }

                var summary = new SessionSummary
                {
                    StartedAt = _started,
                    EndedAt = DateTimeOffset.Now,
                    WorldId = WorldId,
                    StageId = StageId,
                    Exercises = Answered,
                    FirstTryCorrect = _correct,
                    Stars = stars,
                    NewStickers = newStickers,
                    LevelBefore = profile.Level,
                    LevelAfter = profile.Level,
                    NewlyUnlockedStageIds = newlyUnlockedStages,
                };
                profile.History.Add(summary);
                return summary;
            }
        }
    }

    private sealed class DevReportService(IGenerativePedagogyService? generativeAi) : IEducatorReportService
    {
        public EducatorReport Build(ChildProfile profile)
        {
            var arc = PedagogicalHtnPlanner.BuildArc(profile, 2, profile.LastCognitiveState);
            var thetaBand = EloIrtCalibrator.FormatThetaBand(profile.ChildTheta);
            var cogLabel = new CognitiveClassification(profile.LastCognitiveState, 100, 0, 0, 0, 0, 0, 0).DisplayNamePtBr;
            var narrative = generativeAi is not null
                ? generativeAi.BuildEducatorNarrative(new EducatorNarrativeRequest(
                    profile.Name, profile.Level, profile.ChildTheta, 0.78, profile.LastCognitiveState,
                    null, arc.ExplanationPtBr, profile.SessionsCompleted)).Text
                : $"{profile.Name} está na etapa {profile.Level.DisplayName()} ({thetaBand}), com 78% de acerto recente e perfil {cogLabel}.";
            var aiSummary = generativeAi?.GetStatus().EngineSummary
                ?? "Offline • Camada 1 Determinística ativa (INT8 + IAUS + HTN)";

            return new EducatorReport(
                profile.Name,
                DateTimeOffset.Now,
                profile.Level,
                profile.PlacementLevel,
                profile.SessionsCompleted,
                0.78,
                TimeSpan.FromMinutes(Math.Max(1, profile.SessionsCompleted * 8)),
                [new("L.A", "Vogal A", 1, 0.96, true, 5, 1.0), new("S.B", "Família BA-BE-BI-BO-BU", 2, 0.62, false, 6, 0.67)],
                [],
                [
                    "Continuar praticando sessões curtas de 8 a 12 minutos na Floresta Amazônica.",
                    $"Micro-arco HTN ativo: {arc.ExplanationPtBr}",
                ],
                profile.History,
                ChildTheta: profile.ChildTheta,
                ThetaBandLabel: thetaBand,
                CognitiveState: profile.LastCognitiveState,
                CognitiveStateLabel: cogLabel,
                ActiveHtnArcSummary: arc.ExplanationPtBr,
                GenerativeNarrative: narrative,
                AiEngineSummary: aiSummary);
        }

        public string Export(ChildProfile profile) => Path.Combine(Path.GetTempPath(), $"relatorio_{profile.Name}.html");
    }

    private sealed class DevOnboardingService(DevProfileService profiles) : IOnboardingService
    {
        private LegalConsentRecord _consent = new()
        {
            Accepted = true,
            TermsVersion = LegalDocuments.CurrentVersion,
            AcceptedAt = DateTimeOffset.Now,
        };

        public LegalConsentRecord GetLegalConsent() => _consent;

        public bool HasAcceptedCurrentTerms() => _consent.Accepted;

        public LegalConsentRecord AcceptLegalTerms(AccessRole? initialRole = null)
        {
            _consent = new LegalConsentRecord
            {
                Accepted = true,
                TermsVersion = LegalDocuments.CurrentVersion,
                AcceptedAt = DateTimeOffset.Now,
                InitialAccessRole = initialRole,
            };
            return _consent;
        }

        public GuardianValidationResult ValidateGuardianAuthorization(
            string? childBirthRaw,
            string? guardianBirthRaw,
            string? relationship,
            bool consentConfirmed)
        {
            var now = DateTimeOffset.Now;
            return AgeVerification.ValidateChildWithGuardian(
                childBirthRaw,
                guardianBirthRaw,
                relationship,
                consentConfirmed,
                DateOnly.FromDateTime(now.Date),
                now);
        }

        public TriageEvaluation EvaluateTriage(IReadOnlyDictionary<string, string> answers, int? childAgeYears) =>
            IntakeTriageEngine.Evaluate(answers, childAgeYears, DateTimeOffset.Now);

        public void ApplyTriage(ChildProfile profile, TriageEvaluation evaluation, bool markPlacementDone = false)
        {
            IntakeTriageEngine.ApplyToProfile(profile, evaluation, markPlacementDone);
            profiles.Save(profile);
        }
    }
}
