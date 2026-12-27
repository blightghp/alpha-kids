using AlphaKids.Application.Abstractions;
using AlphaKids.Application.Services;
using AlphaKids.Domain.Legal;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Core;
using AlphaKids.Infrastructure.Reports;

namespace AlphaKids.Game.Scenes;

/// <summary>
/// Developer launcher for jumping directly to any named scene via <c>--scene &lt;name&gt;</c>.
/// Automatically selects a demo profile when launching authenticated scenes directly.
/// </summary>
public static class DevSceneLauncher
{
    public static IScene? TryCreate(string name, GameServices services) =>
        name.ToLowerInvariant() switch
        {
            "splash" => new SplashScene(services),
            "splash_floresta" => CreateSplashForTheme(services, WorldTheme.Floresta),
            "splash_arraial" => CreateSplashForTheme(services, WorldTheme.Arraial),
            "splash_rio" => CreateSplashForTheme(services, WorldTheme.Rio),
            "splash_folclore" => CreateSplashForTheme(services, WorldTheme.Folclore),
            "legal" => new LegalTermsScene(services),
            "legal_vetorial" => new LegalTermsScene(services, illustratedArt: false),
            "welcome" => new WelcomeOnboardingScene(services),
            "welcome_vetorial" => new WelcomeOnboardingScene(services, illustratedArt: false),
            "welcome_child" => new WelcomeOnboardingScene(services, AccessRole.Crianca),
            "triage" => CreateWithProfile(services, () => new IntakeTriageScene(services, services.CurrentProfile!)),
            "triage_vetorial" => CreateWithProfile(services, () => new IntakeTriageScene(services, services.CurrentProfile!, illustratedArt: false)),
            "triage_plan" => CreateWithProfile(services, () =>
            {
                var sampleEval = services.App.Onboarding.EvaluateTriage(
                    new Dictionary<string, string>
                    {
                        ["q_stage"] = "stage_1",
                        ["q_mirror"] = "mirror_high",
                        ["q_phonology"] = "phono_mid_risk",
                        ["q_visual"] = "vis_bastao_cor",
                        ["q_attention"] = "att_short",
                        ["q_theme"] = "theme_floresta",
                        ["q_goal"] = "goal_dyslexia",
                    },
                    childAgeYears: 7);
                return new IntakeTriageScene(services, services.CurrentProfile!, AccessRole.Responsavel, sampleEval);
            }),
            "loading" => CreateWithProfile(services, () => new LoadingTransitionScene(
                services,
                () => new WorldMapScene(services),
                WorldTheme.Praia,
                "Chegando à Praia das Vogais...",
                "mirror",
                allowAutoAdvance: false)),
            "loading_vetorial" => CreateWithProfile(services, () => new LoadingTransitionScene(
                services,
                () => new WorldMapScene(services),
                WorldTheme.Praia,
                "Chegando à Praia das Vogais...",
                "mirror",
                allowAutoAdvance: false,
                illustratedArt: false)),
            "profiles" => new ProfileSelectScene(services),
            "profiles_vetorial" => new ProfileSelectScene(services, illustratedArt: false),
            "create" => new CreateProfileScene(services),
            "create_vetorial" => new CreateProfileScene(services, illustratedArt: false),
            "placement" => CreateWithProfile(services, () => new PlacementScene(services)),
            "placement_vetorial" => CreateWithProfile(services, () => new PlacementScene(services, illustratedArt: false)),
            "map" => CreateWithProfile(services, () => new WorldMapScene(services)),
            "map_mockup" => CreateMockupWorldMapScene(services),
            "island_map" or "island_praia" => CreateWithProfile(services, () => new IslandMapScene(services, 1)),
            "island_floresta" => CreateWithProfile(services, () => new IslandMapScene(services, 2)),
            "island_arraial" => CreateWithProfile(services, () => new IslandMapScene(services, 3)),
            "island_rio" => CreateWithProfile(services, () => new IslandMapScene(services, 4)),
            "island_folclore" => CreateWithProfile(services, () => new IslandMapScene(services, 5)),
            "session" => CreateWithProfile(services, () =>
            {
                var worldId = services.App.Learning.RecommendedWorld(services.CurrentProfile!);
                return new SessionScene(services, worldId);
            }),
            "session_lucas" => CreateWithVoice(services, VoicePersona.LucasJovem, () => new SessionScene(services, 1, "p1_rimas")),
            "session_bia" => CreateWithVoice(services, VoicePersona.BiaSuave, () => new SessionScene(services, 1, "p1_rimas")),
            "boss_bia" => CreateWithVoice(services, VoicePersona.BiaSuave, () => new SessionScene(services, 1, "p_boss_farol")),
            "placement_bia" => CreateWithVoice(services, VoicePersona.BiaSuave, () => new PlacementScene(services)),
            "settings_bia" => CreateWithVoice(services, VoicePersona.BiaSuave, () => new SettingsScene(services, initialTab: 0)),
            "album_bia" => CreateWithVoice(services, VoicePersona.BiaSuave, () => new StickerAlbumScene(services)),
            "boss_praia" => CreateWithProfile(services, () => new SessionScene(services, 1, "p_boss_farol")),
            "boss_arraial" => CreateWithProfile(services, () => new SessionScene(services, 3, "a_boss_fogueira")),
            "result" => CreateWithProfile(services, () => new ResultScene(services, CreateDemoSummary(services.CurrentProfile!))),
            "album" => CreateWithProfile(services, () => new StickerAlbumScene(services)),
            "album_capa" => CreateWithProfile(services, () => new StickerAlbumScene(services, illustratedArt: true, startWithCover: true)),
            "album_p3" => CreateWithProfile(services, () => new StickerAlbumScene(services, illustratedArt: true, startWithCover: false, initialSpread: 2)),
            "album_vetorial" => CreateWithProfile(services, () => new StickerAlbumScene(services, illustratedArt: false)),
            "educator" => CreateWithProfile(services, () => new EducatorPanelScene(services)),
            "educator_system" => CreateWithProfile(services, () => new EducatorPanelScene(services, startOnSystemTab: true)),
            "educator_skills" => CreateWithProfile(services, () => new EducatorPanelScene(services, startOnSkillsTab: true)),
            // Painel com padrões de erro, sessões e habilidades preenchidos, e o desenho vetorial de cada aba
            "educator_erros" => CreateEducatorWithErrors(services, illustratedArt: true),
            "educator_erros_vetorial" => CreateEducatorWithErrors(services, illustratedArt: false),
            "educator_vetorial" => CreateWithProfile(services, () => new EducatorPanelScene(services, illustratedArt: false)),
            "educator_system_vetorial" => CreateWithProfile(services, () => new EducatorPanelScene(services, startOnSystemTab: true, illustratedArt: false)),
            "educator_skills_vetorial" => CreateWithProfile(services, () => new EducatorPanelScene(services, startOnSkillsTab: true, illustratedArt: false)),
            "settings" => CreateWithProfile(services, () => new SettingsScene(services, initialTab: 0)),
            "settings_graphics" => CreateWithProfile(services, () => new SettingsScene(services, initialTab: 1)),
            // Desenho vetorial (o mesmo do clone limpo) e prêmio no Modo Conforto, para conferir sem mexer na arte local
            "settings_vetorial" => CreateWithProfile(services, () => new SettingsScene(services, initialTab: 0, illustratedArt: false)),
            "settings_graphics_vetorial" => CreateWithProfile(services, () => new SettingsScene(services, initialTab: 1, illustratedArt: false)),
            "result_vetorial" => CreateWithProfile(services, () => new ResultScene(services, CreateDemoSummary(services.CurrentProfile!), illustratedArt: false)),
            "result_calmo" => CreateWithProfile(services, () =>
            {
                services.QualityManager.SetVisualComfortMode(true);
                return new ResultScene(services, CreateDemoSummary(services.CurrentProfile!));
            }),
            "style_pilot" => CreateWithProfile(services, () => new StyleGuidePilotScene(services, initialTab: 0)),
            "style_pilot_cast" => CreateWithProfile(services, () => new StyleGuidePilotScene(services, initialTab: 1)),
            "style_pilot_palette" => CreateWithProfile(services, () => new StyleGuidePilotScene(services, initialTab: 2)),
            "toon_lab" => CreateWithProfile(services, () => new ToonStyleLabScene(services, initialTab: 0)),
            "toon_lab_motion" => CreateWithProfile(services, () => new ToonStyleLabScene(services, initialTab: 1)),
            "toon_lab_palette" => CreateWithProfile(services, () => new ToonStyleLabScene(services, initialTab: 2)),
            "toon_lab_atlas" => CreateWithProfile(services, () => new ToonStyleLabScene(services, initialTab: 3)),
            "toon_lab_lala" => CreateWithProfile(services, () => new ToonStyleLabScene(services, initialTab: 4)),
            "toon_rigs" => CreateWithProfile(services, () => new ToonRigGalleryScene(services)),
            "toon_rigs_sem_oculos" => CreateWithProfile(services, () => new ToonRigGalleryScene(services, look: "sem_oculos")),
            "toon_rigs_espirro" => CreateWithProfile(services, () => new ToonRigGalleryScene(services, previewClip: "sneeze")),
            _ => null,
        };

    private static IScene CreateSplashForTheme(GameServices services, WorldTheme theme)
    {
        EnsureDemoProfile(services);
        services.CurrentProfile!.Settings.PreferredTheme = theme;
        services.ApplySettings(services.CurrentProfile.Settings);
        return new SplashScene(services);
    }

    private static IScene CreateWithProfile(GameServices services, Func<IScene> factory)
    {
        EnsureDemoProfile(services);
        return factory();
    }

    // Cena com a voz (e o guia) pedida, para conferir cada personagem na tela
    private static IScene CreateWithVoice(GameServices services, VoicePersona persona, Func<IScene> factory) =>
        CreateWithProfile(services, () =>
        {
            services.CurrentProfile!.Settings.VoicePersona = persona;
            services.ApplySettings(services.CurrentProfile.Settings);
            services.Speech.Persona = persona;
            return factory();
        });

    private static IScene CreateMockupWorldMapScene(GameServices services)
    {
        var profile = services.App.Profiles.Create("Lucas", "avatar_arara");
        profile.PlacementCompleted = true;
        profile.PlacementLevel = ReadingLevel.SilabicoAlfabetico;
        profile.Level = ReadingLevel.SilabicoAlfabetico;
        profile.Stars = 14;
        profile.SessionsCompleted = 5;
        profile.UnlockedWorlds = [1, 2, 3];
        profile.Stickers = ["fig_arara_azul", "fig_tucano", "fig_caju", "fig_pipa", "fig_saci"];

        // Semeia progresso fiel à prancha de referência (Ilha 1 ~65%, Ilha 2 ~36%, Ilha 3 0%)
        var w1Skills = WorldCatalog.Get(1).Skills;
        for (var i = 0; i < (int)Math.Round(w1Skills.Count * 0.65); i++)
            profile.Skills[w1Skills[i].Value] = new SkillState { SkillId = w1Skills[i].Value, PKnown = 0.96, Attempts = 6, FirstTryCorrect = 6, Mastered = true };

        var w2Skills = WorldCatalog.Get(2).Skills;
        for (var i = 0; i < (int)Math.Round(w2Skills.Count * 0.36); i++)
            profile.Skills[w2Skills[i].Value] = new SkillState { SkillId = w2Skills[i].Value, PKnown = 0.96, Attempts = 5, FirstTryCorrect = 5, Mastered = true };

        services.SelectProfile(profile);
        return new WorldMapScene(services, initialSelectedWorldId: 3);
    }

    // Respostas com troca B/D e E/I o bastante para os dois alertas, sessões recentes e habilidades para rolar a lista
    private static IScene CreateEducatorWithErrors(GameServices services, bool illustratedArt)
    {
        var profile = services.App.Profiles.Create("Maria Eduarda", "avatar_arara");
        profile.PlacementCompleted = true;
        profile.PlacementLevel = ReadingLevel.PreSilabico;
        profile.Level = ReadingLevel.Ortografico;
        profile.SessionsCompleted = 3;

        var now = DateTimeOffset.Now;
        for (var i = 0; i < 8; i++)
        {
            var mirror = i % 2 == 0;
            profile.RecentAnswers.Add(new AnswerRecord
            {
                At = now,
                SkillId = mirror ? "D.ESPELHADAS" : "L.E",
                ExerciseType = mirror ? "MirrorLetters" : "LetterSound",
                Expected = mirror ? "B" : "E",
                Wrong = [mirror ? "D" : "I"],
                FirstTryCorrect = false,
                Seconds = 12,
            });
        }

        for (var day = 3; day >= 1; day--)
        {
            profile.History.Add(new SessionSummary
            {
                StartedAt = now.AddDays(-day).AddMinutes(-9),
                EndedAt = now.AddDays(-day),
                WorldId = day,
                Exercises = 8,
                FirstTryCorrect = 4,
                Stars = 2,
            });
        }

        var practiced = 0;
        foreach (var skill in WorldCatalog.Get(1).Skills.Concat(WorldCatalog.Get(2).Skills))
        {
            var mastered = practiced++ % 3 == 0;
            profile.Skills[skill.Value] = new SkillState
            {
                SkillId = skill.Value,
                PKnown = mastered ? 0.96 : 0.55,
                Attempts = 6,
                FirstTryCorrect = mastered ? 6 : 3,
                Mastered = mastered,
            };
        }

        services.SelectProfile(profile);
        // Os serviços de demonstração devolvem um relatório fixo: aqui o relatório é calculado do perfil acima
        var reports = new EducatorReportService(
            new HtmlReportExporter(Path.Combine(Path.GetTempPath(), "alphakids_dev_relatorios")),
            new SystemClock());
        return new EducatorPanelScene(services, illustratedArt: illustratedArt, reports: reports);
    }

    private static ChildProfile EnsureDemoProfile(GameServices services)
    {
        if (services.CurrentProfile is not null)
            return services.CurrentProfile;

        var existingProfiles = services.App.Profiles.ListProfiles();
        var profile = existingProfiles.Count > 0 ? existingProfiles[0] : null;
        if (profile is null)
        {
            profile = services.App.Profiles.Create("Lucas", "avatar_arara");
            profile.PlacementCompleted = true;
            profile.PlacementLevel = ReadingLevel.Silabico;
            profile.Level = ReadingLevel.SilabicoAlfabetico;
            profile.Stars = 12;
            profile.SessionsCompleted = 4;
            profile.UnlockedWorlds = [1, 2, 3, 4, 5];
            profile.Stickers = ["fig_arara_azul", "fig_tucano", "fig_caju", "fig_pipa", "fig_saci"];
        }

        // Seed sample stage mastery across islands for panoramic stage-map dev showcase & QA (when unseeded)
        if (profile.Stages.Count == 0)
        {
            profile.Stages["p1_rimas"] = new StageProgressRecord { StageId = "p1_rimas", WorldId = 1, BestStars = 3, Completions = 2, BestAccuracy = 1.0 };
            profile.Stages["p2_silabas"] = new StageProgressRecord { StageId = "p2_silabas", WorldId = 1, BestStars = 3, Completions = 1, BestAccuracy = 1.0 };
            profile.Stages["p3_som_inicial"] = new StageProgressRecord { StageId = "p3_som_inicial", WorldId = 1, BestStars = 2, Completions = 1, BestAccuracy = 0.88 };
            profile.Stages["p4_vogais_ae"] = new StageProgressRecord { StageId = "p4_vogais_ae", WorldId = 1, BestStars = 3, Completions = 1, BestAccuracy = 1.0 };
            profile.Stages["p5_vogais_iou"] = new StageProgressRecord { StageId = "p5_vogais_iou", WorldId = 1, BestStars = 2, Completions = 1, BestAccuracy = 0.90 };
            profile.Stages["a1_cvcv"] = new StageProgressRecord { StageId = "a1_cvcv", WorldId = 3, BestStars = 3, Completions = 1, BestAccuracy = 1.0 };
            profile.Stages["a2_cvcvcv"] = new StageProgressRecord { StageId = "a2_cvcvcv", WorldId = 3, BestStars = 3, Completions = 1, BestAccuracy = 1.0 };
            profile.Stages["a5_leitura"] = new StageProgressRecord { StageId = "a5_leitura", WorldId = 3, BestStars = 2, Completions = 1, BestAccuracy = 0.86 };
            profile.Stages["s1_frases_curtas"] = new StageProgressRecord { StageId = "s1_frases_curtas", WorldId = 5, BestStars = 3, Completions = 1, BestAccuracy = 1.0 };
            profile.Stages["s2_frases_vivas"] = new StageProgressRecord { StageId = "s2_frases_vivas", WorldId = 5, BestStars = 2, Completions = 1, BestAccuracy = 0.86 };
        }

        services.SelectProfile(profile);
        return profile;
    }

    private static SessionSummary CreateDemoSummary(ChildProfile profile)
    {
        var levelBefore = profile.Level;
        var levelAfter = ReadingLevelExtensions.Clamp(Math.Min(ReadingLevelExtensions.Max, (int)levelBefore + 1));
        var newSticker = StickerCatalog.All.FirstOrDefault(s => !profile.Stickers.Contains(s.Key))?.Key
            ?? StickerCatalog.All[0].Key;

        return new SessionSummary
        {
            StartedAt = DateTimeOffset.Now.AddMinutes(-8),
            EndedAt = DateTimeOffset.Now,
            WorldId = profile.UnlockedWorlds.Count > 0 ? profile.UnlockedWorlds.Max() : 1,
            Exercises = 8,
            FirstTryCorrect = 7,
            Stars = 3,
            NewStickers = [newSticker],
            SkillsMastered = ["L.A"],
            LevelBefore = levelBefore,
            LevelAfter = levelAfter,
            WorldsUnlocked = levelAfter > levelBefore && !profile.UnlockedWorlds.Contains(4) ? [4] : [],
        };
    }
}
