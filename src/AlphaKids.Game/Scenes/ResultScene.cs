using System.Numerics;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Toon.Lala;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Animation;
using AlphaKids.Game.Art;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Map3D;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.Scenes;

/// <summary>Etapas do prêmio na casca ilustrada: baú fechado, rachando, aberto com brilho e recompensas.</summary>
internal enum RewardStep
{
    Closed = 0,
    Cracking = 1,
    Open = 2,
    Rewards = 3,
}

/// <summary>
/// Celebratory end-of-session reward screen featuring the treasure chest, popping effort stars, collectible
/// Brazilian sticker reveal with spoken fact, level-up banner, and gentle healthy-break encouragement.
/// </summary>
/// <remarks>
/// Com o atlas local <c>ui_universal</c> o baú é 2D e segue quatro etapas; sem ele, vale o <see cref="TreasureChest3D"/>.
/// Nada obriga a esperar: os botões respondem desde o primeiro quadro e um toque no baú pula para a abertura.
/// O Modo Conforto Visual mostra a versão calma (sem tremor, giro, confete nem explosões).
/// </remarks>
public sealed class ResultScene(GameServices services, SessionSummary summary, bool illustratedArt = true)
    : Scene(services), IDisposable, IPaintedBackdropScene
{
    internal const float CrackAtSeconds = 0.6f;
    internal const float OpenAtSeconds = 1.2f;
    private const float VectorOpenAtSeconds = 0.68f;
    private const float RewardsAfterOpenSeconds = 1.0f;

    // Baú 2D: o pivô do atlas (base do baú) fica neste ponto e as três artes compartilham a tela
    private const float ChestScale = 1.4f;
    private const float FountainSeconds = 0.9f;
    private static readonly Vector2 ChestPivot = new(436f, 562f);
    private static readonly Vector2 ChestCenter = new(436f, 448f);
    private const float ConfettiSeconds = 2.4f;
    private const float ChestTouchRadius = 150f;

    // A pose de vitória abre as asas cerca de 0,85 da altura para cada lado durante o salto: com 148 px de altura ela
    // cabe inteira na tela (x >= 0) sem encostar no baú à direita
    private static readonly Vector2 GuideFeet = new(132f, 598f);
    private const float GuideHeight = 148f;

    private static readonly Color HeadingTeal = new(31, 88, 102, 255);
    private static readonly Color BannerInk = new(96, 48, 14, 255);

    private readonly SessionSummary _summary = summary;
    private readonly TreasureChest3D _chest = new(cameraShiftX: 1.85f);
    private readonly float[] _starScale = new float[3];
    private readonly List<Sticker> _newStickers = [];

    private readonly bool _illustratedArt = illustratedArt;
    private readonly IllustratedUiKit _kit = new(
        services.ToonAtlases,
        "ui_banner_ribbon_gold", "ui_frame_panel_parchment_reward", "ui_btn_round_speaker_blue_idle",
        "ui_pill_reward_orange", "ui_pill_reward_green", "ui_pill_reward_teal", "ui_icon_padlock_gold",
        "ui_frame_card_sticker_ornate", "ui_btn_wood_orange_idle", "ui_btn_wood_blue_idle", "ui_btn_wood_green_idle",
        "ui_treasure_chest_closed", "ui_treasure_chest_cracking", "ui_treasure_chest_open_glow", "ui_treasure_rays",
        "ui_treasure_coins_pile", "ui_treasure_coin_1", "ui_treasure_coin_2", "ui_treasure_star");

    private ChildProfile? _profile;
    private CharacterRigActor? _lala;
    private string? _rewardStickerContext;
    private ToonAtlas? _rewardStickerAtlas;
    private bool _rewardStickerTried;
    private AlphaKids.Domain.Graphics.GraphicsQualityLevel _rewardStickerLevel;
    private float _rewardStickerScale;
    private WorldTheme _theme;
    private float _levelBannerScale;
    private const float RewardSweepDelay = 0.75f;
    private const float RewardSweepSeconds = 0.9f;

    private float _stickerScale;
    private float _openedAt;
    private float _fountainAt = -10f;
    private bool _openedOnce;

    // Textos e lambdas preparados ao entrar na tela: montá-los no desenho criava lixo em todo quadro
    private Action? _skyBackdrop;
    private Vector2 _chestPos;
    private string _worldName = "";
    private string _bannerText = "";
    private string _levelTitle = "";
    private string _countText = "";
    private string _starText = "";
    private string _skillsText = "";
    private string _badgeTitle = "";
    private string _bonusText = "";
    private string _unlockText = "";

    /// <summary>Verdadeiro quando a tela está com a casca ilustrada e o baú 2D.</summary>
    internal bool IsIllustrated => _illustratedArt && _kit.IsAvailable;

    internal bool IsChestOpen => _openedOnce;

    internal CharacterRigActor? Guide => _lala;

    /// <summary>Borda esquerda da arte do baú em repouso (com o atlas carregado).</summary>
    internal float ChestLeftEdge => ChestPivot.X - (_kit.Pivot("ui_treasure_chest_closed").X * ChestScale);

    internal RewardStep Step => !_openedOnce
        ? Time < CrackAtSeconds ? RewardStep.Closed : RewardStep.Cracking
        : Time - _openedAt < RewardsAfterOpenSeconds ? RewardStep.Open : RewardStep.Rewards;

    private bool Calm => Services.QualityManager.ActiveProfile.VisualComfortModeActive;

    // Em ambas as cascas a legenda vai para o alto à direita (y=10..102), acima do cartão de prêmio (y=108)
    // e à direita da faixa/título de celebração (x <= 595), com zero sobreposição
    public override SubtitleDockMode SubtitleDock => SubtitleDockMode.TopRight;

    public override SubtitleSafeBand? SubtitleSafeArea =>
        new(622f, 10f, 622f, 92f, GrowUpward: false, MaxLines: 3);

    /// <summary>Verdadeiro quando a miniatura ilustrada real da figurinha premiada está residente.</summary>
    internal bool HasIllustratedRewardSticker =>
        _newStickers.Count > 0
        && _rewardStickerAtlas is { IsDisposed: false } atlas
        && atlas.TryGetRegion(_newStickers[0].Key, out _);

    /// <summary>Contexto paginado da figurinha premiada carregado sob demanda (ou nulo).</summary>
    internal string? ResidentRewardStickerContext => _rewardStickerContext;

    public override void Enter()
    {
        _profile = Services.CurrentProfile;
        _theme = WorldCatalog.Get(Math.Clamp(_summary.WorldId, 1, 5)).Theme;
        Services.Sfx.SetMusicTheme(_theme);
        _newStickers.Clear();
        foreach (var key in _summary.NewStickers)
        {
            if (StickerCatalog.Find(key) is { } sticker)
                _newStickers.Add(sticker);
        }

        _rewardStickerContext = ResolvePrimaryStickerSpreadContext();
        _rewardStickerAtlas = null;
        _rewardStickerTried = false;

        BuildTexts();
        _levelBannerScale = 0f;
        _stickerScale = 0f;
        _openedOnce = false;
        _openedAt = 0f;
        _fountainAt = -10f;
        Array.Clear(_starScale);
        Services.Taa3D.ResetHistory();
        PrepareArt();
        if (IsIllustrated)
            _lala = CharacterRigActor.TryCreate(Services, CharacterRigCatalog.CharacterIdFor(VoicePersona.LalaJovem));

        // Na casca ilustrada as estrelas saltam do baú depois que ele abre
        if (!IsIllustrated)
            ScheduleStars(0.35f, 0.34f);

        if (_summary.LevelUp)
            Timeline.Tween(0.55f, t => _levelBannerScale = t, Easing.OutBack, delaySeconds: 0.25f);

        // Auto-open the treasure chest smoothly (can also be clicked earlier!)
        Timeline.After(IsIllustrated ? OpenAtSeconds : VectorOpenAtSeconds, TriggerChestOpen);

        SpeakCelebration();
    }

    public override void Exit()
    {
        Services.Speech.Stop();
        ReleaseRewardStickerAtlas();
        Dispose();
    }

    public void Dispose()
    {
        ReleaseRewardStickerAtlas();
        _chest.Dispose();
    }

    private void ReleaseRewardStickerAtlas()
    {
        if (_rewardStickerContext is not null)
        {
            Services.ToonAtlases.Unload(_rewardStickerContext);
            _rewardStickerContext = null;
            _rewardStickerAtlas = null;
            _rewardStickerTried = false;
        }
    }

    private void PrepareArt()
    {
        if (_illustratedArt)
        {
            _kit.Prepare(Services.QualityManager.ActiveProfile);
            EnsureRewardStickerAtlasLoaded();
        }
    }

    private string? ResolvePrimaryStickerSpreadContext()
    {
        if (_newStickers.Count == 0)
            return null;

        var key = _newStickers[0].Key;
        for (var i = 0; i < StickerCatalog.All.Count; i++)
        {
            if (string.Equals(StickerCatalog.All[i].Key, key, StringComparison.Ordinal))
                return StickerCatalog.AtlasContextForSpread(StickerCatalog.SpreadIndexForSticker(i));
        }

        return null;
    }

    private void EnsureRewardStickerAtlasLoaded()
    {
        if (_rewardStickerContext is null)
            return;

        var profile = Services.QualityManager.ActiveProfile;
        var levelChanged = _rewardStickerTried
            && (profile.Level != _rewardStickerLevel || MathF.Abs(profile.ToonAtlasScale - _rewardStickerScale) >= 0.01f);

        if (_rewardStickerAtlas is { IsDisposed: false } && !levelChanged
            && Services.ToonAtlases.TryGetAtlas(_rewardStickerContext, out var current)
            && ReferenceEquals(current, _rewardStickerAtlas))
        {
            return;
        }

        if (_rewardStickerTried && !levelChanged && _rewardStickerAtlas is null)
            return;

        _rewardStickerLevel = profile.Level;
        _rewardStickerScale = profile.ToonAtlasScale;
        if (!levelChanged && Services.ToonAtlases.TryGetAtlas(_rewardStickerContext, out var resident) && !resident.IsDisposed)
        {
            _rewardStickerAtlas = resident;
            _rewardStickerTried = true;
            return;
        }

        if (!File.Exists(Path.Combine(Services.ToonAtlases.AtlasDirectory, _rewardStickerContext + ".atlas.json")))
        {
            _rewardStickerAtlas = null;
            _rewardStickerTried = true;
            return;
        }

        var toon = profile.ToToonRenderProfile();
        var result = Services.ToonAtlases.Load(_rewardStickerContext, toon, profile.WorldRenderScale);
        if (result.IsLoaded && Services.ToonAtlases.TryGetAtlas(_rewardStickerContext, out var loaded))
        {
            _rewardStickerAtlas = loaded;
            _rewardStickerTried = true;
            return;
        }

        _rewardStickerAtlas = null;
        _rewardStickerTried = result.Status is ToonAtlasLoadStatus.NotFound or ToonAtlasLoadStatus.Invalid;
    }

    protected override void OnUpdate(float dt)
    {
        PrepareArt();
        _chest.Calm = Calm;
        _chest.Update(dt);
        if (IsIllustrated && _lala is { } lala)
        {
            var talking = Services.Speech.IsSpeaking;
            lala.Update(
                dt,
                GuideFeet,
                GuideHeight,
                facing: 1,
                talking ? LalaExpression.Speaking : Calm ? LalaExpression.Neutral : LalaExpression.Victory,
                pointTarget: null,
                talking ? Services.Speech.CurrentSpeechAmplitude : 0f,
                protectedZone: null,
                Services.QualityManager.ActiveProfile);
        }
    }

    protected override void OnDraw()
    {
        if (IsIllustrated)
            DrawIllustrated();
        else
            DrawVector();
    }

    // -------------------------------------------------------------------------
    // CASCA ILUSTRADA (atlas ui_universal)
    // -------------------------------------------------------------------------
    private void DrawIllustrated()
    {
        if (Raylib.IsWindowReady())
        {
            Services.Backdrop.Draw(_theme, Services.QualityManager.ActiveProfile, 0f);
            Raylib.DrawRectangle(0, 0, VirtualScreen.Width, VirtualScreen.Height, ToonPalette.ReadBackground.WithAlpha(0.18f));
        }

        DrawChestStage();

        if (Input.ClickedInCircle(ChestCenter, ChestTouchRadius))
            TouchChest(ChestCenter);

        DrawRibbon();
        DrawIllustratedCard();

        if (_kit.Button(new Rectangle(150, 616, 290, 76), "ui_btn_wood_orange_idle", "Ver Álbum", 28f, Color.White, shadow: true))
            GoToAlbum();
        else if (_kit.Button(new Rectangle(480, 616, 320, 76), "ui_btn_wood_blue_idle", "Voltar ao Mapa", 28f, Color.White, shadow: true))
            GoToMap();
        else if (_kit.Button(new Rectangle(840, 616, 290, 76), "ui_btn_wood_green_idle", "Jogar de Novo", 28f, Color.White, shadow: true))
            PlayAgain();
    }

    private void DrawChestStage()
    {
        var window = Raylib.IsWindowReady();
        var calm = Calm;
        var step = Step;
        var sinceOpen = _openedOnce ? Time - _openedAt : 0f;

        if (window)
        {
            Raylib.DrawEllipse((int)ChestPivot.X, (int)ChestPivot.Y - 2, 178f, 22f, new Color(40, 22, 10, 90));
        }

        if (_openedOnce)
        {
            var glow = calm ? 0.55f : Math.Clamp(sinceOpen / 0.4f, 0f, 1f) * 0.95f;
            var turn = calm ? 0f : sinceOpen * 9f;
            _kit.Sprite("ui_treasure_rays", ChestPoint(0f, -78f), new Vector2(ChestScale), turn, Color.White.WithAlpha(glow));
        }

        var position = ChestPivot;
        var rotation = 0f;
        var scale = ChestScale;
        var tint = Color.White;
        string art;
        switch (step)
        {
            case RewardStep.Closed:
                art = "ui_treasure_chest_closed";
                var arrive = Math.Clamp(Time / 0.35f, 0f, 1f);
                tint = Color.White.WithAlpha(arrive);
                if (!calm)
                {
                    position.Y -= (1f - arrive) * (1f - arrive) * 60f;
                    rotation = arrive >= 1f ? MathF.Sin(Time * 14f) * 1.1f : 0f;
                }

                break;
            case RewardStep.Cracking:
                art = "ui_treasure_chest_cracking";
                if (!calm)
                {
                    position.X += MathF.Sin(Time * 16f) * 4f;
                    rotation = MathF.Sin(Time * 15f) * 2.2f;
                }

                break;
            default:
                art = "ui_treasure_chest_open_glow";
                if (!calm)
                    scale *= 1f + (0.08f * (1f - Math.Clamp(sinceOpen / 0.3f, 0f, 1f)));
                break;
        }

        _kit.Sprite(art, position, new Vector2(scale), rotation, tint);

        if (_openedOnce)
        {
            var white = Color.White;
            _kit.Sprite("ui_treasure_coins_pile", ChestPoint(0f, -90f), new Vector2(ChestScale), 0f, white);
            _kit.Sprite("ui_treasure_coin_1", ChestPoint(73.5f, -2f), new Vector2(ChestScale), 0f, white);
            _kit.Sprite("ui_treasure_coin_2", ChestPoint(105.5f, -11f), new Vector2(ChestScale), 0f, white);
            DrawChestStars(calm);
            DrawCoinFountain();
            if (window && !calm)
                DrawConfetti(sinceOpen);
        }

        if (window)
            DrawGuide();

        if (!_openedOnce)
        {
            var hint = new Rectangle(ChestPivot.X - 150f, 571f, 300f, 34f);
            if (window)
                Raylib.DrawRectangleRounded(hint, 0.9f, 8, ToonPalette.ReadBackground);
            IllustratedUiKit.Centered("Toque no baú mágico!", hint, 20f, ToonPalette.ReadText, bold: true);
        }
    }

    private static Vector2 ChestPoint(float x, float y) => ChestPivot + (new Vector2(x, y) * ChestScale);

    private void DrawChestStars(bool calm)
    {
        var earned = Math.Clamp(_summary.Stars, 1, 3);
        var mouth = ChestPoint(0f, -100f);
        for (var i = 0; i < 3; i++)
        {
            var target = ChestPoint((i - 1) * 75f, i == 1 ? -218f : -188f);
            if (i >= earned)
            {
                _kit.Sprite("ui_treasure_star", target, new Vector2(1.1f), 0f, new Color(120, 104, 90, 150));
                continue;
            }

            var pop = _starScale[i];
            if (pop <= 0.01f)
                continue;

            var center = calm ? target : Vector2.Lerp(mouth, target, pop);
            var wobble = calm ? 0f : MathF.Sin((Time * 2.5f) + i) * 6f;
            var tint = calm ? Color.White.WithAlpha(Math.Clamp(pop, 0f, 1f)) : Color.White;
            _kit.Sprite("ui_treasure_star", center, new Vector2(ChestScale * (calm ? 1f : pop)), wobble, tint);
        }
    }

    // Moedas extras ao tocar no baú aberto: arcos fixos, só do lado do baú (longe das áreas de leitura)
    private void DrawCoinFountain()
    {
        var t = Time - _fountainAt;
        if (t < 0f || t >= FountainSeconds)
            return;

        var origin = ChestPoint(0f, -96f);
        var fade = Color.White.WithAlpha(Math.Clamp((FountainSeconds - t) * 3f, 0f, 1f));
        for (var k = 0; k < 10; k++)
        {
            var x = (k - 4.5f) * 44f * t;
            var y = (-(360f + ((k % 3) * 55f)) * t) + (640f * t * t);
            _kit.Sprite((k & 1) == 0 ? "ui_treasure_coin_1" : "ui_treasure_coin_2", origin + new Vector2(x, y), new Vector2(ChestScale), k * 24f * t, fade);
        }
    }

    // Confete só na metade do baú (nunca sobre o cartão de leitura nem a faixa), em trajetórias fixas
    private static void DrawConfetti(float t)
    {
        if (t >= ConfettiSeconds)
            return;

        var alpha = Math.Clamp(ConfettiSeconds - t, 0f, 1f);
        for (var i = 0; i < 40; i++)
        {
            var x = 50f + (i * 137 % 500) + (MathF.Sin((t * 3f) + i) * 14f);
            var y = 184f + (i * 71 % 150) + ((60f + (i * 29 % 90)) * t) + (40f * t * t);
            var size = 9f + (i % 5);
            Raylib.DrawRectanglePro(
                new Rectangle(x, y, size, size * 0.55f),
                new Vector2(size * 0.5f, size * 0.27f),
                (i * 47f) + (t * (90f + (i % 7 * 30f))),
                Theme.Playful[i % Theme.Playful.Length].WithAlpha(alpha));
        }
    }

    private void DrawGuide()
    {
        if (_lala is { IsDrawable: true } lala)
            lala.Draw();
        else
            MascotRenderer.Draw(new Vector2(104f, 525f), 1.05f, Services.Speech.IsSpeaking ? MascotMood.Talking : MascotMood.Celebrating, Calm ? 0f : Time);
    }

    private void DrawRibbon()
    {
        var pop = !_summary.LevelUp || Calm ? 1f : Math.Clamp(_levelBannerScale, 0.3f, 1.06f);
        var art = _kit.Size("ui_banner_ribbon_gold");
        var center = new Vector2(330f, 90f);
        var width = art.X * 1.6f * pop;
        var height = art.Y * 1.6f * pop;
        _kit.Image("ui_banner_ribbon_gold", new Rectangle(center.X - (width * 0.5f), center.Y - (height * 0.5f), width, height), Color.White);

        var face = new Rectangle(center.X - (170f * pop), center.Y - (52f * pop), 340f * pop, 40f * pop);
        if (_summary.LevelUp)
        {
            IllustratedUiKit.Centered("SUBIU DE NÍVEL!", face, 30f * pop, BannerInk, bold: true);
            IllustratedUiKit.Centered(_levelTitle, new Rectangle(face.X, face.Y + (42f * pop), face.Width, 34f * pop), 23f * pop, BannerInk, bold: true);
        }
        else
        {
            IllustratedUiKit.Centered(_bannerText, new Rectangle(face.X, center.Y - 34f, face.Width, 44f), 30f, BannerInk, bold: true);
        }
    }

    private void DrawIllustratedCard()
    {
        var card = new Rectangle(608, 108, 640, 492);
        var ink = ToonPalette.ReadText;
        _kit.Panel("ui_frame_panel_parchment_reward", card, Color.White, 1.25f);
        IllustratedUiKit.ReadingSurface(card, 30f, 30f, 30f);

        var centerX = card.X + (card.Width * 0.5f);
        IllustratedUiKit.Centered(_worldName, new Rectangle(card.X + 90f, card.Y + 26f, card.Width - 180f, 30f), 22f, HeadingTeal, bold: true);
        IllustratedUiKit.Centered(_countText, new Rectangle(card.X + 40f, card.Y + 58f, card.Width - 80f, 38f), 29f, ink, bold: true);

        // Pílulas de recompensa
        var hasSkills = _summary.SkillsMastered.Count > 0;
        var pillsWidth = hasSkills ? 170f + 14f + 330f : 190f;
        var starPill = new Rectangle(centerX - (pillsWidth * 0.5f), card.Y + 102f, hasSkills ? 170f : 190f, 40f);
        Pill("ui_pill_reward_orange", starPill, _starText, 19f);
        if (hasSkills)
            Pill("ui_pill_reward_green", new Rectangle(starPill.X + starPill.Width + 14f, starPill.Y, 330f, 40f), _skillsText, 17f);

        // Alto-falante no canto do cartão (a área de toque contém a da casca vetorial)
        var speaker = new Vector2(card.X + card.Width - 42f, card.Y + 42f);
        var muted = !Services.Speech.Enabled;
        _kit.Image("ui_btn_round_speaker_blue_idle", new Rectangle(speaker.X - 38f, speaker.Y - 37f, 76f, 75f), muted ? Color.LightGray : Color.White);
        if (muted && Raylib.IsWindowReady())
            Raylib.DrawLineEx(speaker + new Vector2(-20f, 20f), speaker + new Vector2(20f, -20f), 6f, Theme.Red);
        if (Input.ClickedInCircle(speaker, 38f))
            ReplayCelebration(muted);

        DrawIllustratedSticker(new Rectangle(card.X + 28f, card.Y + 154f, card.Width - 56f, 204f));

        var extraY = card.Y + 368f;
        if (_summary.WorldsUnlocked.Count > 0)
        {
            var unlockPill = new Rectangle(card.X + 28f, extraY, card.Width - 56f, 44f);
            _kit.Panel("ui_pill_reward_teal", unlockPill, Color.White, unlockPill.Height / 30f);
            _kit.Image("ui_icon_padlock_gold", new Rectangle(unlockPill.X + 22f, unlockPill.Y + 9f, 20f, 26f), Color.White);
            ShadowedCentered(_unlockText, new Rectangle(unlockPill.X + 44f, unlockPill.Y, unlockPill.Width - 62f, unlockPill.Height), 19f);
            extraY += 52f;
        }

        if (ShowsBreakTip)
        {
            IllustratedUiKit.Centered(
                BreakTip,
                new Rectangle(card.X + 28f, extraY, card.Width - 56f, 40f),
                16f,
                ink);
        }
    }

    private void DrawIllustratedSticker(Rectangle box)
    {
        var ink = ToonPalette.ReadText;
        _kit.Panel("ui_frame_card_sticker_ornate", box, Color.White);
        var window = Raylib.IsWindowReady();

        if (_newStickers.Count == 0)
        {
            if (window)
            {
                Shapes.DrawStar(new Vector2(box.X + 82f, box.Y + 104f), 40f, Theme.Yellow, 0f);
                Text.DrawWrapped(AlbumCompleteText, new Vector2(box.X + 150f, box.Y + 88f), box.Width - 174f, 18f, ink, lineSpacing: 1.3f);
            }

            IllustratedUiKit.Label("Álbum Completo!", box.X + 150f, box.Y + 46f, 27f, HeadingTeal, bold: true);
            return;
        }

        var primary = _newStickers[0];
        IllustratedUiKit.Centered(_badgeTitle, new Rectangle(box.X + 30f, box.Y + 10f, box.Width - 60f, 30f), 20f, ink, bold: true);
        IllustratedUiKit.Label(primary.Name, box.X + 164f, box.Y + 54f, 26f, HeadingTeal, bold: true);

        if (window)
        {
            // A figurinha dá um salto curto na abertura; o texto fica parado desde o primeiro quadro
            var s = Calm || !_openedOnce ? 1f : 0.7f + (0.3f * _stickerScale);
            var iconCenter = new Vector2(box.X + 90f, box.Y + 114f);
            if (!TryDrawIllustratedRewardSticker(primary.Key, iconCenter, s))
            {
                Raylib.DrawCircleV(iconCenter, 58f, new Color(225, 205, 170, 255));
                Raylib.DrawCircleV(iconCenter, 53f, Color.White);
                IconLibrary.Draw(primary.Key, iconCenter, 84f * s, Calm ? 0f : Time);
            }

            Text.DrawWrapped(primary.Fact, new Vector2(box.X + 164f, box.Y + 92f), box.Width - 188f, 18f, ink, lineSpacing: 1.28f);
        }

        if (_newStickers.Count > 1)
            Pill("ui_pill_reward_orange", new Rectangle(box.X + 164f, box.Y + 160f, box.Width - 188f, 32f), _bonusText, 15f);
    }

    private bool TryDrawIllustratedRewardSticker(string stickerKey, Vector2 center, float scale)
    {
        if (_rewardStickerAtlas is not { IsDisposed: false } atlas
            || !atlas.TryGetRegion(stickerKey, out var region)
            || !atlas.TryGetPageTexture(atlas.GetPage(region), out var tex))
        {
            return false;
        }

        var w = 96f * scale;
        var h = 128f * scale;
        var cardRect = new Rectangle(center.X - (w * 0.5f), center.Y - (h * 0.5f), w, h);

        // A arte já vem com a borda recortada: só a sombra dela e um lampejo único quando termina o salto.
        var sweep = Calm || !_openedOnce ? -1f : (Time - _openedAt - RewardSweepDelay) / RewardSweepSeconds;
        StickerFoil.Draw(Services.Shaders, tex, atlas.GetSourceRect(region), cardRect, Vector2.Zero, sweep is >= 0f and <= 1f ? sweep : -1f, 0f);
        return true;
    }

    private void Pill(string art, Rectangle rect, string text, float fontSize)
    {
        _kit.Panel(art, rect, Color.White, rect.Height / 30f);
        ShadowedCentered(text, rect, fontSize);
    }

    private static void ShadowedCentered(string text, Rectangle rect, float fontSize)
    {
        IllustratedUiKit.Centered(text, new Rectangle(rect.X + 1f, rect.Y + 2f, rect.Width, rect.Height), fontSize, new Color(40, 22, 8, 190), bold: true);
        IllustratedUiKit.Centered(text, rect, fontSize, Color.White, bold: true);
    }

    // -------------------------------------------------------------------------
    // CASCA VETORIAL (sem a arte local: baú 3D e cartões desenhados em código)
    // -------------------------------------------------------------------------
    private void DrawVector()
    {
        var window = Raylib.IsWindowReady();
        var chestPos = _chestPos = _chest.GetChestScreenPos();

        // 3D Wooden Treasure Chest (with sky gradient + golden sunburst inside 3D-only TAA pass so 2D text stays 100% crisp!)
        if (window)
            _chest.Draw(drawSkyBackdrop2D: _skyBackdrop ??= DrawSkyBackdrop);

        // Click the 3D chest directly to open it right away (or trigger bonus XPBD coin burst + sparkles when open!)
        if (Input.ClickedInCircle(chestPos, 130f))
            TouchChest(chestPos);

        if (window)
        {
            // Top celebration header / Level-Up banner
            DrawTopBanner();

            // Animated 1–3 stars row above the chest
            DrawStarsRow();

            // Hint below chest if not yet open
            if (!_chest.OpenTriggered)
                Text.DrawCentered("Toque no baú mágico!", chestPos.X, 558f, 22f, Theme.PrimaryDark, bold: true);

            // Lalá celebrating warmly on the bottom-left
            var mood = Services.Speech.IsSpeaking ? MascotMood.Talking : MascotMood.Celebrating;
            MascotRenderer.Draw(new Vector2(110f, 520f), 1.05f, mood, Calm ? 0f : Time);
        }

        // Right-side summary & new sticker reveal card
        DrawRewardCard();

        // Bottom Action Buttons
        DrawActionButtons();
    }

    private void DrawSkyBackdrop()
    {
        Raylib.DrawRectangleGradientV(
            0,
            0,
            VirtualScreen.Width,
            VirtualScreen.Height,
            Theme.Hex(0x8FD8FF),
            Theme.Background);

        Raylib.DrawCircleGradient(
            _chestPos,
            240f,
            Theme.Yellow.WithAlpha(_chest.OpenTriggered ? 0.52f : 0.28f),
            Theme.Yellow.WithAlpha(0f));
    }

    private void BuildTexts()
    {
        _worldName = WorldCatalog.Get(Math.Clamp(_summary.WorldId, 1, 5)).Name;
        _levelTitle = _summary.LevelAfter.ChildTitle();
        _bannerText = _summary.LevelUp
            ? $"SUBIU DE NÍVEL!  {_levelTitle}"
            : $"Parabéns, {_profile?.Name ?? "amiguinho"}!";
        _countText = _summary.Exercises == 1
            ? "Você completou 1 desafio!"
            : $"Você completou {_summary.Exercises} desafios!";
        _starText = $"+{_summary.Stars} {(_summary.Stars == 1 ? "estrela" : "estrelas")}";
        _skillsText = _summary.SkillsMastered.Count == 1
            ? "1 nova habilidade dominada!"
            : $"{_summary.SkillsMastered.Count} habilidades dominadas!";
        _badgeTitle = _newStickers.Count > 1
            ? $"Novas Figurinhas (+{_newStickers.Count})!"
            : "Nova Figurinha no Álbum!";
        _bonusText = _newStickers.Count > 1 ? $"Bônus de nível: {_newStickers[1].Name}!" : "";
        _unlockText = _summary.WorldsUnlocked.Count > 0
            ? $"Nova ilha aberta no mapa: {WorldCatalog.Get(_summary.WorldsUnlocked[0]).Name}!"
            : "";
    }

    private const string AlbumCompleteText =
        "Incrível! Você já colecionou todas as 48 figurinhas do Brasil! Continue explorando as ilhas!";

    private const string BreakTip = "Bom trabalho! Que tal descansar um pouquinho os olhos ou ver seu álbum?";

    // Lembrete de pausa nos marcos de sessão (a cada 2 sessões, ou quando há espaço)
    private bool ShowsBreakTip => (_profile?.SessionsCompleted ?? 1) >= 2 || _summary.WorldsUnlocked.Count == 0;

    private void DrawTopBanner()
    {
        if (_summary.LevelUp)
        {
            var s = Math.Clamp(_levelBannerScale, 0.3f, 1.05f);
            var w = 560f * s;
            var h = 76f * s;
            var banner = new Rectangle(315f - (w * 0.5f), 16f + ((76f - h) * 0.5f), w, h);
            Shapes.DrawCard(banner, Theme.Yellow, Theme.Orange, 0.45f, 4f, shadow: true);
            Text.DrawInRect(
                _bannerText,
                banner,
                26f * Math.Min(1f, s),
                Theme.PrimaryDark,
                bold: true);
        }
        else
        {
            Text.DrawShadowed(_bannerText, new Vector2(315f, 52f), 42f, Theme.PrimaryDark, bold: true);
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
                Shapes.DrawStar(center, r, Theme.Yellow, Calm ? 0f : MathF.Sin((Time * 2.5f) + i) * 6f);
            }
            else
            {
                Shapes.DrawStar(center, 34f, Theme.Gray.Lighten(0.2f), outlineOnly: true);
            }
        }
    }

    private void DrawRewardCard()
    {
        var window = Raylib.IsWindowReady();
        var card = new Rectangle(614, 112, 628, 482);
        if (window)
        {
            Shapes.DrawCard(card, Theme.Panel.WithAlpha(0.97f), Theme.Primary.WithAlpha(0.45f), 0.10f, 3.5f, shadow: true);

            // Encouraging effort summary
            Text.Draw(_worldName, card.X + 28f, card.Y + 22f, 22f, Theme.Primary, bold: true);
            Text.Draw(_countText, card.X + 28f, card.Y + 54f, 30f, Theme.Text, bold: true);

            // Positive reward pills row
            var pillX = card.X + 28f;
            var starPill = new Rectangle(pillX, card.Y + 100f, 178f, 38f);
            Shapes.DrawCard(starPill, Theme.Yellow.WithAlpha(0.28f), Theme.Orange, 0.5f, 1.5f, shadow: false);
            Text.DrawInRect(_starText, starPill, 19f, Theme.Text, bold: true);

            if (_summary.SkillsMastered.Count > 0)
            {
                var skillPill = new Rectangle(pillX + 190f, card.Y + 100f, 286f, 38f);
                Shapes.DrawCard(skillPill, Theme.Green.WithAlpha(0.20f), Theme.Green, 0.5f, 1.5f, shadow: false);
                Text.DrawInRect(_skillsText, skillPill, 17f, Theme.GreenDark, bold: true);
            }
        }

        // Speaker button top-right inside reward card
        var muted = !Services.Speech.Enabled;
        var speaker = new Vector2(card.X + card.Width - 46f, card.Y + 46f);
        if (window
                ? Widgets.SpeakerButton(speaker, 28f, Services.Speech.IsSpeaking, Calm ? 0f : Time, muted: muted)
                : Input.ClickedInCircle(speaker, 28f))
        {
            ReplayCelebration(muted);
        }

        if (!window)
            return;

        // New Sticker Reveal Box
        var stickerBox = new Rectangle(card.X + 24f, card.Y + 154f, card.Width - 48f, 206f);
        if (_newStickers.Count > 0)
        {
            Shapes.DrawCard(stickerBox, Theme.Background, Theme.Orange, 0.16f, 3f, shadow: false);

            var primary = _newStickers[0];
            Text.Draw(_badgeTitle, stickerBox.X + 20f, stickerBox.Y + 14f, 20f, Theme.Orange.Darken(0.15f), bold: true);

            var s = Math.Clamp(_stickerScale, 0.2f, 1.08f);
            var iconCenter = new Vector2(stickerBox.X + 88f, stickerBox.Y + 118f);
            Raylib.DrawCircleV(iconCenter, 58f * s, Theme.Yellow.WithAlpha(0.32f));
            Raylib.DrawCircleV(iconCenter, 50f * s, Color.White);
            IconLibrary.Draw(primary.Key, iconCenter, 84f * s, Calm ? 0f : Time);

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
                var bonusPill = new Rectangle(stickerBox.X + 162f, stickerBox.Y + 162f, stickerBox.Width - 184f, 32f);
                Shapes.DrawCard(bonusPill, Theme.Yellow.WithAlpha(0.28f), Theme.Orange, 0.5f, 1.5f, shadow: false);
                Text.DrawInRect(_bonusText, bonusPill, 16f, Theme.Text, bold: true);
            }
        }
        else
        {
            Shapes.DrawCard(stickerBox, Theme.Background, Theme.Sea, 0.16f, 2.5f, shadow: false);
            Shapes.DrawStar(new Vector2(stickerBox.X + 76f, stickerBox.Y + 103f), 38f, Theme.Yellow, Calm ? 0f : Time * 20f);
            Text.Draw("Álbum Completo!", stickerBox.X + 140f, stickerBox.Y + 56f, 28f, Theme.PrimaryDark, bold: true);
            Text.DrawWrapped(
                AlbumCompleteText,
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
            var unlockPill = new Rectangle(card.X + 24f, extraY, card.Width - 48f, 44f);
            Shapes.DrawCard(unlockPill, Theme.Sea.WithAlpha(0.22f), Theme.Sea, 0.4f, 2.5f, shadow: false);
            Text.DrawInRect(_unlockText, unlockPill, 20f, Theme.PrimaryDark, bold: true);
            extraY += 52f;
        }

        // Gentle healthy-break reminder
        if (ShowsBreakTip)
        {
            var tipRect = new Rectangle(card.X + 24f, Math.Min(extraY, card.Y + card.Height - 54f), card.Width - 48f, 44f);
            Shapes.DrawCard(tipRect, Theme.Purple.WithAlpha(0.11f), Theme.Purple.WithAlpha(0.35f), 0.35f, 1.5f, shadow: false);
            Text.DrawInRect(BreakTip, tipRect, 16f, Theme.Text, bold: false);
        }
    }

    private void DrawActionButtons()
    {
        const float y = 616f;
        const float h = 76f;

        if (VectorButton(new Rectangle(150, y, 290, h), "Ver Álbum", Theme.Orange))
            GoToAlbum();
        else if (VectorButton(new Rectangle(480, y, 320, h), "Voltar ao Mapa", Theme.Primary))
            GoToMap();
        else if (VectorButton(new Rectangle(840, y, 290, h), "Jogar de Novo", Theme.Green))
            PlayAgain();
    }

    private static bool VectorButton(Rectangle rect, string label, Color color) =>
        Raylib.IsWindowReady()
            ? Widgets.Button(rect, label, color, Color.White, fontSize: 28f)
            : Input.ClickedIn(rect);

    // -------------------------------------------------------------------------
    // Ações comuns às duas cascas
    // -------------------------------------------------------------------------
    private void TouchChest(Vector2 chestPos)
    {
        if (!_openedOnce)
        {
            TriggerChestOpen();
            return;
        }

        _chest.TriggerBonusCoinBurst();
        Services.Sfx.Play(SfxId.Sparkle);
        if (Calm || !Raylib.IsWindowReady())
            return;

        if (IsIllustrated)
            _fountainAt = Time;
        else
            Particles.BurstCelebration(chestPos, 28);
    }

    private void ReplayCelebration(bool muted)
    {
        Services.Sfx.Play(SfxId.Click);
        if (muted) Services.ToggleNarration();
        SpeakCelebration();
    }

    private void GoToAlbum()
    {
        Services.Sfx.Play(SfxId.PageTurn);
        Services.Scenes.Go(new StickerAlbumScene(Services));
    }

    private void GoToMap()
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
    }

    private void PlayAgain()
    {
        Services.Sfx.Play(SfxId.Sparkle);
        Services.Scenes.Go(new SessionScene(Services, _summary.WorldId, _summary.StageId));
    }

    private void ScheduleStars(float firstDelay, float gap)
    {
        var starsEarned = Math.Clamp(_summary.Stars, 1, 3);
        var illustrated = IsIllustrated;
        for (var i = 0; i < starsEarned; i++)
        {
            var idx = i;
            var delay = firstDelay + (idx * gap);
            Timeline.Tween(0.45f, t => _starScale[idx] = t, Easing.OutBack, delaySeconds: delay);
            Timeline.After(delay + 0.05f, () =>
            {
                Services.Sfx.Play(SfxId.Sparkle);

                // Sem janela não há o que desenhar; no Modo Conforto as estrelas aparecem sem faíscas
                if (Calm || !Raylib.IsWindowReady())
                    return;

                if (illustrated)
                    Particles.BurstSparkles(ChestPoint((idx - 1) * 75f, -188f), Theme.Yellow, 10, 60f);
                else
                    Particles.BurstSparkles(new Vector2(265f + (idx * 96f), 132f), Theme.Yellow, 14, 110f);
            });
        }
    }

    private void TriggerChestOpen()
    {
        if (_openedOnce) return;
        _openedOnce = true;
        _openedAt = Time;
        _chest.Open();
        Services.Sfx.Play(SfxId.Fanfare);
        Timeline.Tween(0.55f, t => _stickerScale = t, Easing.OutBack, delaySeconds: 0.18f);

        if (IsIllustrated)
            ScheduleStars(0.1f, 0.25f);

        if (Calm || !Raylib.IsWindowReady())
            return;

        // Na casca ilustrada a chuva de confete é desenhada ao lado do baú; aqui só as faíscas, curtas
        if (IsIllustrated)
        {
            Particles.BurstSparkles(ChestPoint(0f, -100f), Theme.Yellow, 24, 160f);
            return;
        }

        var chestPos = _chest.GetChestScreenPos();
        Particles.BurstCelebration(chestPos, 52);
        Particles.RainConfetti(48);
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
