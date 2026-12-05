using AlphaKids.Domain.Legal;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Core;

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
            "legal" => new LegalTermsScene(services),
            "welcome" => new WelcomeOnboardingScene(services),
            "welcome_child" => new WelcomeOnboardingScene(services, AccessRole.Crianca),
            "triage" => CreateWithProfile(services, () => new IntakeTriageScene(services, services.CurrentProfile!)),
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
            "profiles" => new ProfileSelectScene(services),
            "create" => new CreateProfileScene(services),
            "placement" => CreateWithProfile(services, () => new PlacementScene(services)),
            "map" => CreateWithProfile(services, () => new WorldMapScene(services)),
            "session" => CreateWithProfile(services, () =>
            {
                var worldId = services.App.Learning.RecommendedWorld(services.CurrentProfile!);
                return new SessionScene(services, worldId);
            }),
            "result" => CreateWithProfile(services, () => new ResultScene(services, CreateDemoSummary(services.CurrentProfile!))),
            "album" => CreateWithProfile(services, () => new StickerAlbumScene(services)),
            "educator" => CreateWithProfile(services, () => new EducatorPanelScene(services)),
            "settings" => CreateWithProfile(services, () => new SettingsScene(services)),
            _ => null,
        };

    private static IScene CreateWithProfile(GameServices services, Func<IScene> factory)
    {
        EnsureDemoProfile(services);
        return factory();
    }

    private static ChildProfile EnsureDemoProfile(GameServices services)
    {
        if (services.CurrentProfile is not null)
            return services.CurrentProfile;

        var profile = services.App.Profiles.ListProfiles().FirstOrDefault();
        if (profile is null)
        {
            profile = services.App.Profiles.Create("Lucas", "avatar_arara");
            profile.PlacementCompleted = true;
            profile.PlacementLevel = ReadingLevel.Silabico;
            profile.Level = ReadingLevel.SilabicoAlfabetico;
            profile.Stars = 12;
            profile.SessionsCompleted = 4;
            profile.UnlockedWorlds = [1, 2, 3];
            profile.Stickers = ["fig_arara_azul", "fig_tucano", "fig_caju", "fig_pipa", "fig_saci"];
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
