using System.Numerics;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Animation;
using AlphaKids.Game.Art;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Map3D;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.Scenes;

/// <summary>
/// Celebratory end-of-session reward screen featuring the animated 3D <see cref="TreasureChest3D"/>,
/// popping effort stars, collectible Brazilian sticker reveal with spoken fact, level-up banner,
/// and gentle healthy-break encouragement.
/// </summary>
public sealed class ResultScene(GameServices services, SessionSummary summary) : Scene(services), IDisposable
{
    private readonly SessionSummary _summary = summary;
    private readonly TreasureChest3D _chest = new(cameraShiftX: 1.85f);
    private readonly float[] _starScale = new float[3];
    private readonly List<Sticker> _newStickers = [];

    private ChildProfile? _profile;
    private float _levelBannerScale;
    private float _stickerScale;
    private bool _openedOnce;

    public override SubtitleDockMode SubtitleDock => SubtitleDockMode.TopCenter;

    public override void Enter()
    {
        _profile = Services.CurrentProfile;
        var worldTheme = WorldCatalog.Get(Math.Clamp(_summary.WorldId, 1, 5)).Theme;
        Services.Sfx.SetMusicTheme(worldTheme);
        _newStickers.Clear();
        foreach (var key in _summary.NewStickers)
        {
            if (StickerCatalog.Find(key) is { } sticker)
                _newStickers.Add(sticker);
        }

        _levelBannerScale = 0f;
        _stickerScale = 0f;
        _openedOnce = false;
        Array.Clear(_starScale);
        Services.Taa3D.ResetHistory();

        var starsEarned = Math.Clamp(_summary.Stars, 1, 3);
        for (var i = 0; i < starsEarned; i++)
        {
            var idx = i;
            var delay = 0.35f + (idx * 0.34f);
            Timeline.Tween(0.45f, t => _starScale[idx] = t, Easing.OutBack, delaySeconds: delay);
            Timeline.After(delay + 0.05f, () =>
            {
                Services.Sfx.Play(SfxId.Sparkle);
                Particles.BurstSparkles(new Vector2(265f + (idx * 96f), 132f), Theme.Yellow, 14, 110f);
            });
        }

        if (_summary.LevelUp)
            Timeline.Tween(0.55f, t => _levelBannerScale = t, Easing.OutBack, delaySeconds: 0.25f);

        // Auto-open the 3D treasure chest smoothly (can also be clicked earlier!)
        Timeline.After(0.68f, TriggerChestOpen);

        SpeakCelebration();
    }

    public override void Exit()
    {
        Services.Speech.Stop();
        Dispose();
    }

    public void Dispose() => _chest.Dispose();

    protected override void OnUpdate(float dt)
    {
        _chest.Update(dt);
    }

    protected override void OnDraw()
    {
        var chestPos = _chest.GetChestScreenPos();

        // 3D Wooden Treasure Chest (with sky gradient + golden sunburst inside 3D-only TAA pass so 2D text stays 100% crisp!)
        _chest.Draw(drawSkyBackdrop2D: () =>
        {
            Raylib.DrawRectangleGradientV(
                0,
                0,
                VirtualScreen.Width,
                VirtualScreen.Height,
                Theme.Hex(0x8FD8FF),
                Theme.Background);

            Raylib.DrawCircleGradient(
                chestPos,
                240f,
                Theme.Yellow.WithAlpha(_chest.OpenTriggered ? 0.52f : 0.28f),
                Theme.Yellow.WithAlpha(0f));
        });

        // Click the 3D chest directly to open it right away (or trigger bonus XPBD coin burst + sparkles when open!)
        if (Input.ClickedInCircle(chestPos, 130f))
        {
            if (!_openedOnce)
                TriggerChestOpen();
            else
            {
                _chest.TriggerBonusCoinBurst();
                Services.Sfx.Play(SfxId.Sparkle);
                Particles.BurstCelebration(chestPos, 28);
            }
        }

        // Top celebration header / Level-Up banner
        DrawTopBanner();

        // Animated 1–3 stars row above the chest
        DrawStarsRow();

        // Hint below chest if not yet open
        if (!_chest.OpenTriggered)
            Text.DrawCentered("Toque no baú mágico!", chestPos.X, 558f, 22f, Theme.PrimaryDark, bold: true);

        // Lalá celebrating warmly on the bottom-left
        var mood = Services.Speech.IsSpeaking ? MascotMood.Talking : MascotMood.Celebrating;
        MascotRenderer.Draw(new Vector2(110f, 520f), 1.05f, mood, Time);

        // Right-side summary & new sticker reveal card
        DrawRewardCard();

        // Bottom Action Buttons
        DrawActionButtons();
    }

    private void DrawTopBanner()
    {
        var childName = _profile?.Name ?? "amiguinho";

        if (_summary.LevelUp)
        {
            var s = Math.Clamp(_levelBannerScale, 0.3f, 1.05f);
            var w = 820f * s;
            var h = 76f * s;
            var banner = new Rectangle((VirtualScreen.Width - w) * 0.5f, 16f + ((76f - h) * 0.5f), w, h);
            Shapes.DrawCard(banner, Theme.Yellow, Theme.Orange, 0.45f, 4f, shadow: true);
            Text.DrawInRect(
                $"SUBIU DE NÍVEL!  {_summary.LevelAfter.ChildTitle()}",
                banner,
                30f * Math.Min(1f, s),
                Theme.PrimaryDark,
                bold: true);
        }
        else
        {
            var title = $"Parabéns, {childName}!";
            Text.DrawShadowed(title, new Vector2(640f, 52f), 46f, Theme.PrimaryDark, bold: true);
        }
    }

    private void DrawStarsRow()
    {
        var starsEarned = Math.Clamp(_summary.Stars, 1, 3);
        for (var i = 0; i < 3; i++)
        {
            var center = new Vector2(265f + (i * 96f), 132f);
            var earned = i < starsEarned;
            if (earned && _starScale[i] > 0.01f)
            {
                var r = 40f * _starScale[i];
                Shapes.DrawStar(center + new Vector2(0, 4), r, Theme.Shadow);
                Shapes.DrawStar(center, r, Theme.Yellow, MathF.Sin((Time * 2.5f) + i) * 6f);
            }
            else
            {
                Shapes.DrawStar(center, 34f, Theme.Gray.Lighten(0.2f), outlineOnly: true);
            }
        }
    }

    private void DrawRewardCard()
    {
        var card = new Rectangle(614, 112, 628, 482);
        Shapes.DrawCard(card, Theme.Panel.WithAlpha(0.97f), Theme.Primary.WithAlpha(0.45f), 0.10f, 3.5f, shadow: true);

        // Encouraging effort summary
        var world = WorldCatalog.Get(Math.Clamp(_summary.WorldId, 1, 5));
        Text.Draw(world.Name, card.X + 28f, card.Y + 22f, 22f, Theme.Primary, bold: true);

        var countText = _summary.Exercises == 1
            ? "Você completou 1 desafio!"
            : $"Você completou {_summary.Exercises} desafios!";
        Text.Draw(countText, card.X + 28f, card.Y + 54f, 30f, Theme.Text, bold: true);

        // Positive reward pills row
        var pillX = card.X + 28f;
        var starPill = new Rectangle(pillX, card.Y + 100f, 178f, 38f);
        Shapes.DrawCard(starPill, Theme.Yellow.WithAlpha(0.28f), Theme.Orange, 0.5f, 1.5f, shadow: false);
        var starWord = _summary.Stars == 1 ? "estrela" : "estrelas";
        Text.DrawInRect($"+{_summary.Stars} {starWord}", starPill, 19f, Theme.Text, bold: true);

        if (_summary.SkillsMastered.Count > 0)
        {
            var skillPill = new Rectangle(pillX + 190f, card.Y + 100f, 286f, 38f);
            Shapes.DrawCard(skillPill, Theme.Green.WithAlpha(0.20f), Theme.Green, 0.5f, 1.5f, shadow: false);
            var lbl = _summary.SkillsMastered.Count == 1
                ? "1 nova habilidade dominada!"
                : $"{_summary.SkillsMastered.Count} habilidades dominadas!";
            Text.DrawInRect(lbl, skillPill, 17f, Theme.GreenDark, bold: true);
        }

        // Speaker button top-right inside reward card
        var muted = !Services.Speech.Enabled;
        if (Widgets.SpeakerButton(new Vector2(card.X + card.Width - 46f, card.Y + 46f), 28f, Services.Speech.IsSpeaking, Time, muted: muted))
        {
            Services.Sfx.Play(SfxId.Click);
            if (muted) Services.ToggleNarration();
            SpeakCelebration();
        }

        // New Sticker Reveal Box
        var stickerBox = new Rectangle(card.X + 24f, card.Y + 154f, card.Width - 48f, 206f);
        if (_newStickers.Count > 0)
        {
            Shapes.DrawCard(stickerBox, Theme.Background, Theme.Orange, 0.16f, 3f, shadow: false);

            var primary = _newStickers[0];
            var badgeTitle = _newStickers.Count > 1
                ? $"Novas Figurinhas (+{_newStickers.Count})!"
                : "Nova Figurinha no Álbum!";
            Text.Draw(badgeTitle, stickerBox.X + 20f, stickerBox.Y + 14f, 20f, Theme.Orange.Darken(0.15f), bold: true);

            var s = Math.Clamp(_stickerScale, 0.2f, 1.08f);
            var iconCenter = new Vector2(stickerBox.X + 88f, stickerBox.Y + 118f);
            Raylib.DrawCircleV(iconCenter, 58f * s, Theme.Yellow.WithAlpha(0.32f));
            Raylib.DrawCircleV(iconCenter, 50f * s, Color.White);
            IconLibrary.Draw(primary.Key, iconCenter, 84f * s, Time);

            Text.Draw(primary.Name, stickerBox.X + 162f, stickerBox.Y + 50f, 28f, Theme.PrimaryDark, bold: true);
            Text.DrawWrapped(
                primary.Fact,
                new Vector2(stickerBox.X + 162f, stickerBox.Y + 88f),
                stickerBox.Width - 184f,
                19f,
                Theme.Text,
                lineSpacing: 1.28f);

            // If a bonus level-up sticker was also won, show it right below the name!
            if (_newStickers.Count > 1)
            {
                var bonus = _newStickers[1];
                var bonusPill = new Rectangle(stickerBox.X + 162f, stickerBox.Y + 162f, stickerBox.Width - 184f, 32f);
                Shapes.DrawCard(bonusPill, Theme.Yellow.WithAlpha(0.28f), Theme.Orange, 0.5f, 1.5f, shadow: false);
                Text.DrawInRect($"Bônus de nível: {bonus.Name}!", bonusPill, 16f, Theme.Text, bold: true);
            }
        }
        else
        {
            Shapes.DrawCard(stickerBox, Theme.Background, Theme.Sea, 0.16f, 2.5f, shadow: false);
            Shapes.DrawStar(new Vector2(stickerBox.X + 76f, stickerBox.Y + 103f), 38f, Theme.Yellow, Time * 20f);
            Text.Draw("Álbum Completo!", stickerBox.X + 140f, stickerBox.Y + 56f, 28f, Theme.PrimaryDark, bold: true);
            Text.DrawWrapped(
                "Incrível! Você já colecionou todas as 24 figurinhas do Brasil! Continue explorando as ilhas!",
                new Vector2(stickerBox.X + 140f, stickerBox.Y + 98f),
                stickerBox.Width - 164f,
                20f,
                Theme.Text,
                lineSpacing: 1.3f);
        }

        // Newly unlocked world celebration pill (if any)
        var extraY = card.Y + 374f;
        if (_summary.WorldsUnlocked.Count > 0)
        {
            var unlockedWorld = WorldCatalog.Get(_summary.WorldsUnlocked[0]);
            var unlockPill = new Rectangle(card.X + 24f, extraY, card.Width - 48f, 44f);
            Shapes.DrawCard(unlockPill, Theme.Sea.WithAlpha(0.22f), Theme.Sea, 0.4f, 2.5f, shadow: false);
            Text.DrawInRect($"Nova ilha aberta no mapa: {unlockedWorld.Name}!", unlockPill, 20f, Theme.PrimaryDark, bold: true);
            extraY += 52f;
        }

        // Gentle healthy-break reminder on session milestones (every 2 sessions, or when space allows)
        var sessionsDone = _profile?.SessionsCompleted ?? 1;
        if (sessionsDone >= 2 || _summary.WorldsUnlocked.Count == 0)
        {
            var tipRect = new Rectangle(card.X + 24f, Math.Min(extraY, card.Y + card.Height - 54f), card.Width - 48f, 44f);
            Shapes.DrawCard(tipRect, Theme.Purple.WithAlpha(0.11f), Theme.Purple.WithAlpha(0.35f), 0.35f, 1.5f, shadow: false);
            Text.DrawInRect(
                "Bom trabalho! Que tal descansar um pouquinho os olhos ou ver seu álbum?",
                tipRect,
                16f,
                Theme.Text,
                bold: false);
        }
    }

    private void DrawActionButtons()
    {
        const float y = 616f;
        const float h = 76f;

        if (Widgets.Button(new Rectangle(150, y, 290, h), "Ver Álbum", Theme.Orange, Color.White, fontSize: 28f))
        {
            Services.Sfx.Play(SfxId.PageTurn);
            Services.Scenes.Go(new StickerAlbumScene(Services));
            return;
        }

        if (Widgets.Button(new Rectangle(480, y, 320, h), "Voltar ao Mapa", Theme.Primary, Color.White, fontSize: 28f))
        {
            Services.Sfx.Play(SfxId.Click);
            if (_summary.WorldsUnlocked.Count > 0)
            {
                Services.Scenes.Go(new WorldMapScene(Services, _summary.WorldsUnlocked[0]));
            }
            else if (!string.IsNullOrWhiteSpace(_summary.StageId))
            {
                Services.Scenes.Go(new IslandMapScene(
                    Services,
                    _summary.WorldId,
                    newlyCompletedStageId: _summary.StageId,
                    newlyUnlockedStageIds: _summary.NewlyUnlockedStageIds));
            }
            else
            {
                Services.Scenes.Go(new IslandMapScene(Services, _summary.WorldId));
            }

            return;
        }

        if (Widgets.Button(new Rectangle(840, y, 290, h), "Jogar de Novo", Theme.Green, Color.White, fontSize: 28f))
        {
            Services.Sfx.Play(SfxId.Sparkle);
            Services.Scenes.Go(new SessionScene(Services, _summary.WorldId, _summary.StageId));
        }
    }

    private void TriggerChestOpen()
    {
        if (_openedOnce) return;
        _openedOnce = true;
        _chest.Open();
        Services.Sfx.Play(SfxId.Fanfare);

        var chestPos = _chest.GetChestScreenPos();
        Particles.BurstCelebration(chestPos, 52);
        Particles.RainConfetti(48);
        Timeline.Tween(0.55f, t => _stickerScale = t, Easing.OutBack, delaySeconds: 0.18f);
    }

    private void SpeakCelebration()
    {
        var name = _profile?.Name ?? "amiguinho";
        var starWord = _summary.Stars == 1 ? "estrela" : "estrelas";
        var parts = new List<string> { $"Parabéns, {name}! Você ganhou {_summary.Stars} {starWord}!" };

        if (_summary.LevelUp)
            parts.Add($"Incrível! Você subiu de nível e agora é {_summary.LevelAfter.ChildTitle()}!");

        if (_newStickers.Count > 0)
        {
            var s = _newStickers[0];
            parts.Add($"Você ganhou a figurinha {s.Name}! {s.Fact}");
        }

        if (_summary.WorldsUnlocked.Count > 0)
        {
            var w = WorldCatalog.Get(_summary.WorldsUnlocked[0]);
            parts.Add($"Uma nova ilha se abriu no mapa: {w.Name}!");
        }

        Services.Speech.Speak(string.Join(" ", parts), interrupt: true);
    }
}
