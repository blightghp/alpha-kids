using System.Numerics;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Art;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Map3D;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.Scenes;

/// <summary>
/// Interactive 3D Brazilian Archipelago world map scene.
/// Projects clickable island badges over the 3D diorama, handles unlock animations,
/// displays the child's progress HUD, and launches adaptive learning sessions.
/// </summary>
public sealed class WorldMapScene(GameServices services, int? newlyUnlockedWorldId = null) : Scene(services), IDisposable
{
    private readonly BrazilianMap3D _map3D = new();
    private readonly int? _newlyUnlockedWorldId = newlyUnlockedWorldId;

    private ChildProfile? _profile;
    private int _recommendedWorldId = 1;
    private int _selectedWorldId = 1;
    private int? _hoveredWorldId;
    private string _mascotMessage = "";
    private bool _lockedMessageActive;

    public override SubtitleDockMode SubtitleDock => SubtitleDockMode.TopCenter;

    public override void Enter()
    {
        _profile = Services.CurrentProfile;
        if (_profile is null)
        {
            Services.Scenes.Go(new ProfileSelectScene(Services));
            return;
        }

        _recommendedWorldId = Services.App.Learning.RecommendedWorld(_profile);
        _selectedWorldId = _recommendedWorldId;
        _hoveredWorldId = null;
        _lockedMessageActive = false;
        Services.Taa3D.ResetHistory();

        if (_newlyUnlockedWorldId is >= 1 and <= 5)
        {
            var unlockedId = _newlyUnlockedWorldId.Value;
            _selectedWorldId = unlockedId;
            _map3D.TriggerUnlockRise(unlockedId);
            var unlockedWorld = WorldCatalog.Get(unlockedId);
            Services.Sfx.SetMusicTheme(unlockedWorld.Theme);
            _mascotMessage = $"Uau! Nova ilha desbloqueada: {unlockedWorld.Name}! {unlockedWorld.Welcome}";
            Services.Sfx.Play(SfxId.Unlock);
            Services.Speech.Speak($"Uau! Uma nova ilha surgiu no mar! {unlockedWorld.Welcome}", interrupt: true);

            Timeline.After(0.45f, () =>
            {
                var pos = _map3D.GetIslandBaseScreenPos(unlockedId);
                Particles.BurstCelebration(pos, 40);
                Particles.BurstSparkles(pos, Theme.Yellow, 22, 160f);
            });
        }
        else
        {
            var world = WorldCatalog.Get(_selectedWorldId);
            Services.Sfx.SetMusicTheme(world.Theme);
            _mascotMessage = world.Welcome;
            Services.Speech.Speak($"Olá, {_profile.Name}! Escolha uma ilha no mapa! {world.Welcome}", interrupt: true);
        }
    }

    public override void Exit()
    {
        Services.Speech.Stop();
        Dispose();
    }

    public void Dispose() => _map3D.Dispose();

    protected override void OnUpdate(float dt)
    {
        var focusId = _hoveredWorldId ?? _selectedWorldId;
        _map3D.Update(dt, focusId);
    }

    protected override void OnDraw()
    {
        if (_profile is null) return;

        var unlockedSet = GetUnlockedWorldSet(_profile);
        var progressByWorld = new Dictionary<int, float>(5);
        foreach (var w in WorldCatalog.All)
            progressByWorld[w.Id] = (float)Math.Clamp(Services.App.Learning.WorldProgress(_profile, w.Id), 0.0, 1.0);

        // 1. Full-screen 3D Brazilian Archipelago diorama (with Island 6 silhouette & Borrão Cinzento progress veil!)
        _map3D.Draw(unlockedSet, _recommendedWorldId, _selectedWorldId, _hoveredWorldId, progressByWorld);

        // 2. Top HUD Bar (Child pill + navigation buttons)
        DrawTopHud(_profile);

        // 3. Interactive 2D Island Badges projected from 3D world positions + distant Island 6 teaser badge
        DrawIslandBadges(_profile, unlockedSet);
        DrawIsland6TeaserBadge();

        // 4. Bottom Selected-Island Info Card with Lalá & "Jogar nesta Ilha!" CTA
        DrawBottomInfoCard(_profile);
    }

    private HashSet<int> GetUnlockedWorldSet(ChildProfile profile)
    {
        var set = new HashSet<int>();
        foreach (var w in WorldCatalog.All)
        {
            if (Services.App.Learning.IsWorldUnlocked(profile, w.Id))
                set.Add(w.Id);
        }

        return set;
    }

    private void DrawTopHud(ChildProfile profile)
    {
        // Child summary pill (top-left)
        var pill = new Rectangle(18, 14, 588, 66);
        Shapes.DrawCard(pill, Theme.Panel.WithAlpha(0.95f), Theme.Primary.WithAlpha(0.45f), 0.45f, 2.5f, shadow: true);

        // Avatar
        var avCenter = new Vector2(54, 47);
        Raylib.DrawCircleV(avCenter, 25f, Theme.Background);
        Raylib.DrawCircleLinesV(avCenter, 25f, Theme.Primary);
        IconLibrary.Draw(profile.AvatarKey, avCenter, 42f, 0f);

        // Name & Level badge
        Text.Draw(profile.Name, 90, 21, 24f, Theme.Text, bold: true);
        Text.Draw(profile.Level.ChildTitle(), 90, 49, 16f, Theme.PrimaryDark, bold: true);

        // Stars counter
        Shapes.DrawStar(new Vector2(360, 47), 16f, Theme.Yellow);
        Text.Draw($"{profile.Stars}", 383, 34, 24f, Theme.Text, bold: true);

        // Stickers counter pill
        var stPill = new Rectangle(448, 26, 142, 42);
        Shapes.DrawCard(stPill, Theme.Orange.WithAlpha(0.16f), Theme.Orange.WithAlpha(0.6f), 0.45f, 1.5f, shadow: false);
        Text.DrawInRect($"{profile.Stickers.Count}/24 fig.", stPill, 18f, Theme.Text, bold: true);

        // Top-right Navigation buttons
        if (Widgets.Button(new Rectangle(622, 18, 134, 58), "Álbum", Theme.Orange, Color.White, fontSize: 22f))
        {
            Services.Sfx.Play(SfxId.PageTurn);
            Services.Scenes.Go(new StickerAlbumScene(Services));
            return;
        }

        if (Widgets.Button(new Rectangle(768, 18, 152, 58), "Educador", Theme.Purple, Color.White, fontSize: 22f))
        {
            Services.Sfx.Play(SfxId.Click);
            Services.Scenes.Push(new ParentalGateOverlay(Services, () =>
                Services.Scenes.Go(new EducatorPanelScene(Services))));
            return;
        }

        if (Widgets.Button(new Rectangle(932, 18, 138, 58), "Ajustes", Theme.Primary, Color.White, fontSize: 22f))
        {
            Services.Sfx.Play(SfxId.Click);
            Services.Scenes.Push(new ParentalGateOverlay(Services, () =>
                Services.Scenes.Go(new SettingsScene(Services))));
            return;
        }

        if (Widgets.Button(new Rectangle(1082, 18, 180, 58), "Trocar Perfil", Theme.Panel, Theme.Text, fontSize: 19f))
        {
            Services.Sfx.Play(SfxId.Click);
            Services.Scenes.Go(new ProfileSelectScene(Services));
        }
    }

    private void DrawIslandBadges(ChildProfile profile, HashSet<int> unlockedSet)
    {
        int? nextHover = null;

        foreach (var world in WorldCatalog.All)
        {
            var unlocked = unlockedSet.Contains(world.Id);
            var progress = (float)Math.Clamp(Services.App.Learning.WorldProgress(profile, world.Id), 0.0, 1.0);
            var isSelected = unlocked && world.Id == _selectedWorldId;
            var isRecommended = unlocked && world.Id == _recommendedWorldId;

            var yOff = world.Id is 2 or 4 ? 3.05f : 3.22f;
            var anchor = _map3D.GetIslandScreenPos(world.Id, yOffset: yOff);
            var basePos = _map3D.GetIslandBaseScreenPos(world.Id);

            // Keep floating badge cleanly above palm crowns/bunting and below top HUD bar
            var cx = Math.Clamp(anchor.X, 114f, VirtualScreen.Width - 114f);
            var cy = Math.Clamp(anchor.Y - 14f, 124f, 466f);

            const float bw = 202f;
            const float bh = 70f;
            var badgeRect = new Rectangle(cx - (bw * 0.5f), cy - (bh * 0.5f), bw, bh);

            var hoverBadge = Input.IsHover(badgeRect);
            var hoverIsland = Input.IsHoverCircle(basePos, 64f);
            var hovered = hoverBadge || hoverIsland;
            if (hovered) nextHover = world.Id;

            var accent = AccentForTheme(world.Theme);
            var drawRect = hovered && unlocked
                ? new Rectangle(badgeRect.X - 3, badgeRect.Y - 4, badgeRect.Width + 6, badgeRect.Height + 6)
                : badgeRect;

            if (unlocked)
            {
                var border = isSelected ? Theme.Yellow : hovered ? accent : accent.WithAlpha(0.75f);
                var fill = isSelected ? Theme.Panel : Theme.Panel.WithAlpha(0.94f);
                Shapes.DrawCard(drawRect, fill, border, 0.24f, isSelected ? 4f : 2.5f, shadow: true);

                // World title
                Text.DrawCentered(
                    $"{world.Id}. {ShortWorldName(world)}",
                    drawRect.X + (drawRect.Width * 0.5f),
                    drawRect.Y + 23f,
                    18f,
                    Theme.Text,
                    bold: true);

                // Mini mastery progress bar
                var barRect = new Rectangle(drawRect.X + 16, drawRect.Y + 44, drawRect.Width - 46, 18);
                Widgets.ProgressBar(barRect, progress, accent);

                // Completion star or recommended sparkle at right side of progress bar
                var iconPos = new Vector2(drawRect.X + drawRect.Width - 18f, drawRect.Y + 53f);
                if (progress >= 0.8f)
                    Shapes.DrawStar(iconPos, 11f, Theme.Yellow);
                else if (isRecommended)
                    Shapes.DrawSparkle(iconPos, 10f, Theme.Orange, Time * 40f);
                else
                    Shapes.DrawStar(iconPos, 9f, Theme.Gray.Lighten(0.2f), outlineOnly: true);
            }
            else
            {
                // Locked island badge with crisp padlock icon
                Shapes.DrawCard(drawRect, Theme.Panel.WithAlpha(0.84f), Theme.Gray, 0.24f, 2f, shadow: true);
                DrawPadlockIcon(new Vector2(drawRect.X + 24f, drawRect.Y + 37f), Theme.TextSoft);
                Text.Draw(
                    ShortWorldName(world),
                    drawRect.X + 46f,
                    drawRect.Y + 14f,
                    17f,
                    Theme.TextSoft,
                    bold: true);
                Text.Draw(
                    $"Abre no Nível {(int)world.MinLevel}",
                    drawRect.X + 46f,
                    drawRect.Y + 42f,
                    14f,
                    Theme.TextSoft);
            }

            // Click handling (either badge OR 3D island directly)
            if (Input.ClickedIn(badgeRect) || Input.ClickedInCircle(basePos, 64f))
            {
                if (!unlocked)
                {
                    Services.Sfx.Play(SfxId.TryAgain);
                    _lockedMessageActive = true;
                    _mascotMessage = $"Continue brincando nas ilhas abertas para liberar {world.Name}!";
                    Services.Speech.Speak(_mascotMessage, interrupt: true);
                }
                else if (_selectedWorldId == world.Id && !_lockedMessageActive)
                {
                    OpenIslandStageMap(world.Id);
                    return;
                }
                else
                {
                    Services.Sfx.Play(SfxId.Click);
                    _selectedWorldId = world.Id;
                    _lockedMessageActive = false;
                    _mascotMessage = world.Welcome;
                    Services.Sfx.SetMusicTheme(world.Theme);
                    Particles.BurstSparkles(basePos, Theme.Yellow, 14, 110f);
                    Services.Speech.Speak(world.Welcome, interrupt: true);
                }
            }
        }

        _hoveredWorldId = nextHover;
    }

    private void DrawIsland6TeaserBadge()
    {
        var anchor = _map3D.GetIsland6ScreenPos();
        // Keep neatly in the open northeastern sky right above Island 5, 100% clear of Rio dos Botos & subtitle bar!
        var cx = Math.Clamp(anchor.X, 1100f, VirtualScreen.Width - 134f);
        var cy = Math.Clamp(anchor.Y - 14f, 152f, 182f);
        var rect = new Rectangle(cx - 124f, cy - 17f, 248f, 34f);
        var hover = Input.IsHover(rect);

        Shapes.DrawCard(
            rect,
            Theme.Hex(0xE8EEF5).WithAlpha(hover ? 0.96f : 0.88f),
            Theme.Hex(0x6D7D94).WithAlpha(0.85f),
            0.45f,
            1.8f,
            shadow: true);
        Text.DrawInRect("Ilha 6: Torre Cifra-Cinza (Em breve)", rect, 12.5f, Theme.Hex(0x2F3A4D), bold: true);

        if (Input.ClickedIn(rect))
        {
            Services.Sfx.Play(SfxId.Sparkle);
            _lockedMessageActive = true;
            _mascotMessage = "Ao norte, entre a névoa, ergue-se a Torre Cifra-Cinza! Complete as 5 ilhas para se preparar para essa grande expedição!";
            Services.Speech.Speak(_mascotMessage, interrupt: true);
        }
    }

    private void DrawBottomInfoCard(ChildProfile profile)
    {
        var world = WorldCatalog.Get(_selectedWorldId);
        var accent = AccentForTheme(world.Theme);
        var progressPct = (int)Math.Round(Services.App.Learning.WorldProgress(profile, world.Id) * 100.0);

        var card = new Rectangle(116, 568, 1048, 134);
        Shapes.DrawCard(card, Theme.Panel.WithAlpha(0.96f), accent, 0.22f, 3.5f, shadow: true);

        // Active talking guide (Lalá, Lucas, or Bia — matching chosen voice!) standing warmly on the left edge
        var mood = Services.Speech.IsSpeaking
            ? MascotMood.Talking
            : _lockedMessageActive
                ? MascotMood.Encouraging
                : MascotMood.Happy;
        CompanionRenderer.DrawActiveGuide(
            Services.Speech.Persona,
            new Vector2(182, 636),
            0.86f,
            mood,
            Time,
            speechAmplitude: Services.Speech.CurrentSpeechAmplitude);

        // Replay voice speaker button (or re-enable narration if muted)
        if (Widgets.SpeakerButton(new Vector2(268, 636), 28, Services.Speech.IsSpeaking, Time, accent, muted: !Services.Speech.Enabled))
        {
            Services.Sfx.Play(SfxId.Click);
            if (!Services.Speech.Enabled)
                Services.ToggleNarration();
            Services.Speech.Speak(_mascotMessage, interrupt: true);
        }

        // World name + quick narration toggle + mastery progress tag
        Text.Draw(world.Name, 316, 584, 26f, accent.Darken(0.22f), bold: true);

        var vozPill = new Rectangle(586, 583, 108, 32);
        var vozOn = Services.Speech.Enabled;
        if (Widgets.Button(vozPill, vozOn ? "Voz: ON" : "Voz: OFF", vozOn ? Theme.Primary : Theme.Gray, Color.White, fontSize: 14f))
        {
            Services.Sfx.Play(SfxId.Click);
            Services.ToggleNarration();
        }

        var progPill = new Rectangle(704, 583, 128, 32);
        Shapes.DrawCard(progPill, accent.WithAlpha(0.16f), accent.WithAlpha(0.5f), 0.5f, 1.5f, shadow: false);
        Text.DrawInRect($"{progressPct}% domínio", progPill, 15f, Theme.Text, bold: true);

        // Warm description / welcome text
        Text.DrawWrapped(
            _mascotMessage,
            new Vector2(316, 622),
            516f,
            20f,
            Theme.Text,
            bold: false,
            lineSpacing: 1.25f);

        // Big inviting "Explorar esta Ilha!" CTA button opening the panoramic stage-progression map
        var playRect = new Rectangle(854, 594, 286, 82);
        if (Widgets.Button(playRect, "Explorar Ilha!", Theme.Green, Color.White, fontSize: 26f))
            OpenIslandStageMap(_selectedWorldId);
    }

    private void OpenIslandStageMap(int worldId)
    {
        Services.Sfx.Play(SfxId.Sparkle);
        var world = WorldCatalog.Get(worldId);
        LoadingTransitionScene.Go(
            Services,
            () => new IslandMapScene(Services, worldId),
            world.Theme,
            $"Chegando em {world.Name}...",
            $"world_{world.Id}");
    }

    private static void DrawPadlockIcon(Vector2 center, Color color)
    {
        // Shackle arc
        Raylib.DrawRing(new Vector2(center.X, center.Y - 6f), 6f, 9f, 180f, 360f, 12, color);
        // Lock body
        Raylib.DrawRectangleRounded(new Rectangle(center.X - 11f, center.Y - 5f, 22f, 18f), 0.25f, 6, color);
        // Keyhole dot
        Raylib.DrawCircleV(new Vector2(center.X, center.Y + 3f), 2.8f, Theme.Panel);
    }

    private static string ShortWorldName(World world) => world.Id switch
    {
        1 => "Praia das Vogais",
        2 => "Floresta Amazônica",
        3 => "Arraial Junino",
        4 => "Rio dos Botos",
        5 => "Sítio do Folclore",
        _ => world.Name,
    };

    private static Color AccentForTheme(WorldTheme theme) => theme switch
    {
        WorldTheme.Praia => Theme.Orange,
        WorldTheme.Floresta => Theme.Forest,
        WorldTheme.Arraial => Theme.Red,
        WorldTheme.Rio => Theme.Pink,
        WorldTheme.Folclore => Theme.Purple,
        _ => Theme.Primary,
    };
}
