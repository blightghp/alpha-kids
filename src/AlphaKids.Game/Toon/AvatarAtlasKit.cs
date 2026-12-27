using System.Numerics;
using AlphaKids.Domain.Graphics;
using Raylib_cs;

namespace AlphaKids.Game.Toon;

/// <summary>
/// Medalhões ilustrados dos <b>8 avatares infantis</b> (<c>PR-UI-04</c>: Caio, Bia, Lucas, Tainá, Pedro, Mariana,
/// Yumi e Léo) e os <b>6 selos de coleção</b> empacotados no atlas local <c>avatars_ui</c>.
/// Mantém 100% de compatibilidade retroativa com as chaves legadas (<c>avatar_arara</c>.. <c>avatar_jabuti</c>)
/// salvas em <c>%USERPROFILE%\.alphakids</c> e devolve <c>false</c> sem a arte privada (fallback vetorial).
/// </summary>
public sealed class AvatarAtlasKit
{
    public const string AtlasContext = "avatars_ui";

    private static readonly string[] RequiredRegions =
    [
        "avatar_01_caio", "avatar_02_bia", "avatar_03_lucas", "avatar_04_taina",
        "avatar_05_pedro", "avatar_06_mariana", "avatar_07_yumi", "avatar_08_leo",
        "avatar_ring_selected", "avatar_slot_locked",
    ];

    private readonly ToonAtlasLibrary _atlases;
    private ToonAtlas? _atlas;
    private bool _loadTried;
    private bool _resident;
    private bool _complete;
    private GraphicsQualityLevel _loadLevel;

    public AvatarAtlasKit(ToonAtlasLibrary atlases)
    {
        ArgumentNullException.ThrowIfNull(atlases);
        _atlases = atlases;
    }

    public bool IsAvailable => _complete && _atlas is { IsDisposed: false };

    public bool Prepare(GraphicsQualityProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var resident = _atlases.TryGetAtlas(AtlasContext, out var atlas);
        var evicted = _resident && !resident;
        if (!_loadTried || evicted || profile.Level != _loadLevel)
        {
            _loadTried = true;
            _loadLevel = profile.Level;
            resident = _atlases.Load(AtlasContext, profile.ToToonRenderProfile(), profile.WorldRenderScale).IsLoaded
                && _atlases.TryGetAtlas(AtlasContext, out atlas);
        }

        _resident = resident;
        if (!resident || atlas is null)
        {
            _atlas = null;
            _complete = false;
            return false;
        }

        if (!ReferenceEquals(atlas, _atlas))
        {
            _atlas = atlas;
            _complete = HasAllRequired(atlas);
        }

        return _complete;
    }

    public void Release()
    {
        _atlases.Unload(AtlasContext);
        _atlas = null;
        _resident = false;
        _complete = false;
        _loadTried = false;
    }

    /// <summary>
    /// Mapeia qualquer chave de avatar salva (legada <c>avatar_arara</c>.. <c>avatar_jabuti</c> ou direta
    /// <c>avatar_01_caio</c>.. <c>avatar_08_leo</c>) para o id de região em <c>avatars_ui</c>.
    /// </summary>
    public static string RegionIdFor(string? avatarKey) => avatarKey?.Trim().ToLowerInvariant() switch
    {
        "avatar_arara" or "avatar_01_caio" or "avatar_caio" => "avatar_01_caio",
        "avatar_tucano" or "avatar_02_bia" or "avatar_bia" => "avatar_02_bia",
        "avatar_onca" or "avatar_03_lucas" or "avatar_lucas" => "avatar_03_lucas",
        "avatar_boto" or "avatar_04_taina" or "avatar_taina" => "avatar_04_taina",
        "avatar_mico" or "avatar_05_pedro" or "avatar_pedro" => "avatar_05_pedro",
        "avatar_tatu" or "avatar_06_mariana" or "avatar_mariana" => "avatar_06_mariana",
        "avatar_capivara" or "avatar_07_yumi" or "avatar_yumi" => "avatar_07_yumi",
        "avatar_jabuti" or "avatar_08_leo" or "avatar_leo" => "avatar_08_leo",
        _ => "avatar_01_caio",
    };

    /// <summary>Nome legível do avatar (infantil quando ilustrado, bichinho brasileiro no fallback vetorial).</summary>
    public static string DisplayNameFor(string? avatarKey, bool illustrated)
    {
        if (illustrated)
        {
            return RegionIdFor(avatarKey) switch
            {
                "avatar_01_caio" => "Caio",
                "avatar_02_bia" => "Bia",
                "avatar_03_lucas" => "Lucas",
                "avatar_04_taina" => "Tainá",
                "avatar_05_pedro" => "Pedro",
                "avatar_06_mariana" => "Mariana",
                "avatar_07_yumi" => "Yumi",
                "avatar_08_leo" => "Léo",
                _ => "Caio",
            };
        }

        return avatarKey?.Trim().ToLowerInvariant() switch
        {
            "avatar_arara" => "Arara",
            "avatar_tucano" => "Tucano",
            "avatar_onca" => "Onça",
            "avatar_boto" => "Boto",
            "avatar_mico" => "Mico",
            "avatar_tatu" => "Tatu",
            "avatar_capivara" => "Capivara",
            "avatar_jabuti" => "Jabuti",
            _ => "Amigo",
        };
    }

    /// <summary>Desenha o medalhão do avatar (com halo dourado opcional quando selecionado/hover).</summary>
    public bool DrawAvatar(string? avatarKey, Vector2 center, float diameter, bool selected = false)
    {
        if (!IsAvailable)
            return false;

        if (!Raylib.IsWindowReady())
            return true;

        var id = RegionIdFor(avatarKey);
        if (!TryDrawCentered(id, center, diameter, Color.White))
            return false;

        if (selected)
            TryDrawCentered("avatar_ring_selected", center, diameter * 1.24f, Color.White);

        return true;
    }

    /// <summary>Desenha um dos 6 selos de coleção (<c>seal_fauna</c>, <c>seal_folclore</c>, etc.).</summary>
    public bool DrawSeal(string sealRegionId, Vector2 center, float diameter, Color tint) =>
        IsAvailable && (!Raylib.IsWindowReady() || TryDrawCentered(sealRegionId, center, diameter, tint));

    private bool TryDrawCentered(string regionId, Vector2 center, float diameter, Color tint)
    {
        if (_atlas is not { IsDisposed: false } atlas
            || !atlas.TryGetRegion(regionId, out var region)
            || !atlas.TryGetPageTexture(atlas.GetPage(region), out var texture))
        {
            return false;
        }

        var half = diameter * 0.5f;
        Raylib.DrawTexturePro(
            texture,
            atlas.GetSourceRect(region),
            new Rectangle(center.X - half, center.Y - half, diameter, diameter),
            Vector2.Zero,
            0f,
            tint);
        return true;
    }

    private static bool HasAllRequired(ToonAtlas atlas)
    {
        for (var i = 0; i < RequiredRegions.Length; i++)
        {
            if (!atlas.TryGetRegion(RequiredRegions[i], out _))
                return false;
        }

        return true;
    }
}
