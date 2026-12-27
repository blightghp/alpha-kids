using System.Numerics;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Toon;
using AlphaKids.Game.Core;
using Raylib_cs;

namespace AlphaKids.Game.Toon;

/// <summary>
/// Camada de arte ilustrada da <c>StickerAlbumScene</c> sobre os atlas privados:
/// <c>album_ui</c> (+ <c>album_ui.9slice.json</c>), <c>album_vfx</c> e apenas o atlas paginado
/// da página dupla visível (<c>album_stickers_p1</c>.. <c>album_stickers_p4</c>).
/// Libera todos os contextos ao sair da cena para manter residência mínima de VRAM e aloca <b>0 B/quadro</b>.
/// </summary>
public sealed class StickerAlbumArt
{
    public const string UiContext = "album_ui";
    public const string VfxContext = "album_vfx";

    private static readonly string[] RequiredUiRegions =
    [
        "album_bg_desk", "album_book_open", "album_book_cover", "album_spine_leather",
        "album_washi_tape", "album_slot_locked", "album_seal_nova", "album_star_gold",
        "album_progress_track", "album_progress_fill", "album_plaque_title", "album_plaque_category",
        "album_hint_balloon", "album_btn_back_idle", "album_btn_page_idle",
        "album_btn_round_audio_on_idle", "album_btn_round_audio_mute_idle", "album_btn_round_close_idle",
    ];

    private static readonly string[] ProtagonistIds = ["lala", "lucas", "bia", "tico"];
    private static readonly string[,] MedallionIds = BuildMedallionTable();

    private readonly ToonAtlasLibrary _atlases;
    private Dictionary<string, NineSliceMargins>? _slices;
    private bool _slicesRead;

    private ToonAtlas? _uiAtlas;
    private ToonAtlas? _vfxAtlas;
    private ToonAtlas? _stickersAtlas;
    private int _loadedSpread = -1;
    private bool _loadTried;
    private bool _uiResident;
    private bool _stickersResident;
    private bool _complete;
    private GraphicsQualityLevel _loadLevel;

    private readonly FlipbookPlayer _pageFlipPlayer = new();
    private readonly FlipbookPlayer _confettiPlayer = new();
    private readonly FlipbookPlayer _goldDustPlayer = new();
    private readonly FlipbookPlayer _holoPlayer = new();
    private bool _vfxBound;

    public StickerAlbumArt(ToonAtlasLibrary atlases)
    {
        ArgumentNullException.ThrowIfNull(atlases);
        _atlases = atlases;
    }

    /// <summary>Verdadeiro quando <c>album_ui</c> e o Sidecar 9-slice foram carregados com todas as peças base.</summary>
    public bool IsAvailable => _complete && _uiAtlas is { IsDisposed: false };

    /// <summary>Atlas paginado de figurinhas atualmente residente (apenas a página dupla visível).</summary>
    public int LoadedSpread => _loadedSpread;

    public bool IsPageFlipPlaying => IsActive(_pageFlipPlayer);
    public bool IsConfettiPlaying => IsActive(_confettiPlayer);
    public bool IsGoldDustPlaying => IsActive(_goldDustPlayer);

    private static bool IsActive(FlipbookPlayer player) =>
        player.Clip is not null && !player.IsFinished && !player.IsPaused;

    /// <summary>
    /// Prepara os atlas do álbum garantindo residência estrita de apenas 1 página dupla de figurinhas por vez.
    /// Ao trocar de spread, descarrega o atlas anterior antes de carregar o novo.
    /// </summary>
    public bool Prepare(GraphicsQualityProfile profile, int spreadIndex)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var clampedSpread = Math.Clamp(spreadIndex, 0, StickerCatalog.SpreadCount - 1);

        if (!_slicesRead)
        {
            _slicesRead = true;
            _slices = IllustratedUiKit.TryReadSlices(_atlases.AtlasDirectory, UiContext);
        }

        if (_slices is null)
            return false;

        var levelChanged = _loadTried && profile.Level != _loadLevel;
        var uiResident = _atlases.TryGetAtlas(UiContext, out var uiAtlas);
        var uiEvicted = _uiResident && !uiResident;
        ToonRenderProfile? toonProfile = null;

        if (!_loadTried || levelChanged || uiEvicted)
        {
            _loadTried = true;
            _loadLevel = profile.Level;
            toonProfile ??= profile.ToToonRenderProfile();
            uiResident = _atlases.Load(UiContext, toonProfile, profile.WorldRenderScale).IsLoaded
                && _atlases.TryGetAtlas(UiContext, out uiAtlas);
            if (uiResident)
                _atlases.Load(VfxContext, toonProfile, profile.WorldRenderScale);
            _vfxBound = false;
        }

        _uiResident = uiResident;
        if (!uiResident || uiAtlas is null)
        {
            _uiAtlas = null;
            _complete = false;
            return false;
        }

        if (!ReferenceEquals(uiAtlas, _uiAtlas))
        {
            _uiAtlas = uiAtlas;
            _complete = HasAllRequired(uiAtlas);
        }

        if (!_complete)
            return false;

        _atlases.TryGetAtlas(VfxContext, out _vfxAtlas);
        if (!_vfxBound)
        {
            _vfxBound = true;
            toonProfile ??= profile.ToToonRenderProfile();
            _pageFlipPlayer.SetProfile(toonProfile);
            _confettiPlayer.SetProfile(toonProfile);
            _goldDustPlayer.SetProfile(toonProfile);
            _holoPlayer.SetProfile(toonProfile);
            if (_vfxAtlas is { IsDisposed: false } vfx && vfx.TryGetClip("album_holo_sheen", out var holoClip))
                _holoPlayer.Play(holoClip);
        }
        else if (levelChanged)
        {
            toonProfile ??= profile.ToToonRenderProfile();
            _pageFlipPlayer.SetProfile(toonProfile);
            _confettiPlayer.SetProfile(toonProfile);
            _goldDustPlayer.SetProfile(toonProfile);
            _holoPlayer.SetProfile(toonProfile);
        }

        // Residência enxuta: descarrega o lote de figurinhas anterior e carrega apenas a página dupla atual
        var targetContext = StickerCatalog.AtlasContextForSpread(clampedSpread);
        var stickerResident = _atlases.TryGetAtlas(targetContext, out var stickerAtlas);
        var stickersEvicted = _stickersResident && !stickerResident;
        if (_loadedSpread != clampedSpread || levelChanged || stickersEvicted)
        {
            if (_loadedSpread >= 0 && _loadedSpread != clampedSpread)
                _atlases.Unload(StickerCatalog.AtlasContextForSpread(_loadedSpread));

            _loadedSpread = clampedSpread;
            toonProfile ??= profile.ToToonRenderProfile();
            stickerResident = _atlases.Load(targetContext, toonProfile, profile.WorldRenderScale).IsLoaded
                && _atlases.TryGetAtlas(targetContext, out stickerAtlas);
            _stickersAtlas = stickerResident ? stickerAtlas : null;
        }
        else
        {
            _stickersAtlas = stickerAtlas;
        }

        _stickersResident = stickerResident;
        return true;
    }

    public void UpdateAnimations(float dt, bool comfortMode)
    {
        if (comfortMode)
        {
            _pageFlipPlayer.Stop();
            _confettiPlayer.Stop();
            _goldDustPlayer.Stop();
            return;
        }

        _pageFlipPlayer.Update(dt);
        _confettiPlayer.Update(dt);
        _goldDustPlayer.Update(dt);
        _holoPlayer.Update(dt);
    }

    public void TriggerPageFlip(bool comfortMode)
    {
        if (comfortMode || _uiAtlas is not { IsDisposed: false } ui)
            return;
        if (ui.TryGetClip("album_page_turn", out var clip))
            _pageFlipPlayer.Play(clip);
    }

    public void TriggerStickerRevealFx(bool comfortMode)
    {
        if (comfortMode || _vfxAtlas is not { IsDisposed: false } vfx)
            return;
        if (vfx.TryGetClip("album_confetti", out var confetti))
            _confettiPlayer.Play(confetti);
        if (vfx.TryGetClip("album_gold_dust", out var dust))
            _goldDustPlayer.Play(dust);
    }

    /// <summary>Libera todos os atlas do álbum (casca, VFX e todas as páginas de figurinhas) ao sair da cena.</summary>
    public void Release()
    {
        _atlases.Unload(UiContext);
        _atlases.Unload(VfxContext);
        for (var i = 0; i < StickerCatalog.SpreadCount; i++)
            _atlases.Unload(StickerCatalog.AtlasContextForSpread(i));

        _uiAtlas = null;
        _vfxAtlas = null;
        _stickersAtlas = null;
        _loadedSpread = -1;
        _loadTried = false;
        _uiResident = false;
        _stickersResident = false;
        _complete = false;
        _vfxBound = false;
        _pageFlipPlayer.Stop();
        _confettiPlayer.Stop();
        _goldDustPlayer.Stop();
        _holoPlayer.Stop();
    }

    public void DrawUiImage(string regionId, Rectangle destination, Color tint)
    {
        DrawRegion(_uiAtlas, regionId, destination, tint);
    }

    public void DrawUiPanel(string regionId, Rectangle destination, Color tint, float scale = 1f)
    {
        if (!Raylib.IsWindowReady() || _uiAtlas is not { IsDisposed: false } atlas
            || !atlas.TryGetRegion(regionId, out var region))
        {
            return;
        }

        if (_slices is null || !_slices.TryGetValue(regionId, out var margins))
        {
            DrawRegion(atlas, regionId, destination, tint);
            return;
        }

        var sprite = new NineSliceSprite(atlas, region, margins);
        if (scale <= 0f || MathF.Abs(scale - 1f) < 0.01f)
        {
            sprite.Draw(destination, tint);
            return;
        }

        Rlgl.PushMatrix();
        Rlgl.Translatef(destination.X, destination.Y, 0f);
        Rlgl.Scalef(scale, scale, 1f);
        sprite.Draw(new Rectangle(0f, 0f, destination.Width / scale, destination.Height / scale), tint);
        Rlgl.PopMatrix();
    }

    public bool DrawStickerCard(string stickerKey, Rectangle destination, Color tint)
    {
        if (!Raylib.IsWindowReady() || _stickersAtlas is not { IsDisposed: false } atlas
            || !atlas.TryGetRegion(stickerKey, out var region)
            || !atlas.TryGetPageTexture(atlas.GetPage(region), out var texture))
        {
            return false;
        }

        Raylib.DrawTexturePro(texture, atlas.GetSourceRect(region), destination, Vector2.Zero, 0f, tint);
        return true;
    }

    public void DrawHoloSheen(Rectangle destination, byte alpha = 155)
    {
        if (!Raylib.IsWindowReady() || !IsActive(_holoPlayer) || _vfxAtlas is not { IsDisposed: false } vfx)
            return;

        var frameRegion = _holoPlayer.RegionIndex;
        if (frameRegion < 0 || !vfx.TryGetPageTexture(vfx.GetPage(frameRegion), out var texture))
            return;

        Raylib.DrawTexturePro(
            texture,
            vfx.GetSourceRect(frameRegion),
            destination,
            Vector2.Zero,
            0f,
            new Color((byte)255, (byte)255, (byte)255, alpha));
    }

    public void DrawPageFlipOverlay(Rectangle bookRect)
    {
        if (!Raylib.IsWindowReady() || !IsActive(_pageFlipPlayer) || _uiAtlas is not { IsDisposed: false } ui)
            return;

        var frameRegion = _pageFlipPlayer.RegionIndex;
        if (frameRegion < 0 || !ui.TryGetPageTexture(ui.GetPage(frameRegion), out var texture))
            return;

        Raylib.DrawTexturePro(texture, ui.GetSourceRect(frameRegion), bookRect, Vector2.Zero, 0f, Color.White);
    }

    public void DrawRevealVfx(Vector2 center, float size)
    {
        if (!Raylib.IsWindowReady() || _vfxAtlas is not { IsDisposed: false } vfx)
            return;

        var rect = new Rectangle(center.X - (size * 0.5f), center.Y - (size * 0.5f), size, size);
        if (IsActive(_goldDustPlayer))
        {
            var r = _goldDustPlayer.RegionIndex;
            if (r >= 0 && vfx.TryGetPageTexture(vfx.GetPage(r), out var tex))
                Raylib.DrawTexturePro(tex, vfx.GetSourceRect(r), rect, Vector2.Zero, 0f, Color.White);
        }

        if (IsActive(_confettiPlayer))
        {
            var r = _confettiPlayer.RegionIndex;
            if (r >= 0 && vfx.TryGetPageTexture(vfx.GetPage(r), out var tex))
                Raylib.DrawTexturePro(tex, vfx.GetSourceRect(r), rect, Vector2.Zero, 0f, Color.White);
        }
    }

    public void DrawSunburst(Vector2 center, float diameter, float angleDeg, byte alpha = 190)
    {
        if (!Raylib.IsWindowReady() || _vfxAtlas is not { IsDisposed: false } vfx
            || !vfx.TryGetRegion("album_sunburst", out var region)
            || !vfx.TryGetPageTexture(vfx.GetPage(region), out var tex))
        {
            return;
        }

        var half = diameter * 0.5f;
        Raylib.DrawTexturePro(
            tex,
            vfx.GetSourceRect(region),
            new Rectangle(center.X, center.Y, diameter, diameter),
            new Vector2(half, half),
            angleDeg,
            new Color((byte)255, (byte)255, (byte)255, alpha));
    }

    public void DrawStarFlare(Vector2 center, float size, float angleDeg, byte alpha = 220)
    {
        if (!Raylib.IsWindowReady() || _vfxAtlas is not { IsDisposed: false } vfx
            || !vfx.TryGetRegion("album_star_flare", out var region)
            || !vfx.TryGetPageTexture(vfx.GetPage(region), out var tex))
        {
            return;
        }

        var half = size * 0.5f;
        Raylib.DrawTexturePro(
            tex,
            vfx.GetSourceRect(region),
            new Rectangle(center.X, center.Y, size, size),
            new Vector2(half, half),
            angleDeg,
            new Color((byte)255, (byte)255, (byte)255, alpha));
    }

    /// <summary>
    /// Desenha o medalhão expressivo de um protagonista (0=Lalá, 1=Lucas, 2=Bia, 3=Tico; expressão 0..5).
    /// </summary>
    public void DrawProtagonistMedallion(int protagonistIndex, int expressionIndex, Rectangle destination)
    {
        var p = Math.Clamp(protagonistIndex, 0, ProtagonistIds.Length - 1);
        var e = Math.Clamp(expressionIndex, 0, 5);
        DrawUiImage(MedallionIds[p, e], destination, Color.White);
    }

    private static void DrawRegion(ToonAtlas? atlas, string regionId, Rectangle destination, Color tint)
    {
        if (!Raylib.IsWindowReady() || atlas is not { IsDisposed: false }
            || !atlas.TryGetRegion(regionId, out var region)
            || !atlas.TryGetPageTexture(atlas.GetPage(region), out var texture))
        {
            return;
        }

        Raylib.DrawTexturePro(texture, atlas.GetSourceRect(region), destination, Vector2.Zero, 0f, tint);
    }

    private static bool HasAllRequired(ToonAtlas atlas)
    {
        for (var i = 0; i < RequiredUiRegions.Length; i++)
        {
            if (!atlas.TryGetRegion(RequiredUiRegions[i], out _))
                return false;
        }

        return true;
    }

    private static string[,] BuildMedallionTable()
    {
        var table = new string[ProtagonistIds.Length, 6];
        for (var p = 0; p < ProtagonistIds.Length; p++)
        {
            for (var e = 0; e < 6; e++)
                table[p, e] = $"album_medallion_{ProtagonistIds[p]}_{e + 1:00}";
        }

        return table;
    }
}
