using System.Numerics;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Toon.Lala;
using AlphaKids.Game.Core;

namespace AlphaKids.Game.Toon;

/// <summary>
/// Um personagem texturizado parado num ponto da cena (guia das lições e prévia de voz): residência do atlas, pose e
/// desenho. Sem o rig ou o atlas local não desenha nada, e a cena usa o desenho vetorial.
/// </summary>
public sealed class CharacterRigActor
{
    private readonly ToonAtlasLibrary _atlases;
    private readonly TexturedCharacterRig _rig;
    private readonly LalaRigController _controller = new();
    private bool _resident;
    private bool _loadTried;
    private GraphicsQualityLevel _loadLevel;
    private bool _posed;

    private CharacterRigActor(ToonAtlasLibrary atlases, TexturedCharacterRig rig, string characterId)
    {
        _atlases = atlases;
        _rig = rig;
        CharacterId = characterId;
        _rig.Performer = new CartoonPerformer(CartoonStyle.For(characterId), CartoonPerformer.SeedFor(characterId));
    }

    public string CharacterId { get; }
    public TexturedCharacterRig Rig => _rig;

    /// <summary>Atlas residente e pose calculada: pronto para desenhar.</summary>
    public bool IsDrawable => _posed && _atlases.TryGetAtlas(_rig.Document.AtlasContext, out _);

    public static CharacterRigActor? TryCreate(GameServices services, string characterId)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.CharacterRigs.TryCreate(characterId) is { } rig
            ? new CharacterRigActor(services.ToonAtlases, rig, characterId)
            : null;
    }

    /// <summary>Carrega o atlas quando preciso e calcula a pose com os pés em <paramref name="feet"/>.</summary>
    public void Update(
        float dt,
        Vector2 feet,
        float heightPx,
        int facing,
        LalaExpression expression,
        Vector2? pointTarget,
        float speechAmplitude,
        LalaRect2D? protectedZone,
        GraphicsQualityProfile profile,
        RigClip? clip = null,
        RigFlight? flight = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (!EnsureAtlas(profile))
        {
            _posed = false;
            return;
        }

        var pose = new RigArtPose(
            feet, _rig.ScaleForHeight(heightPx), facing, expression, pointTarget, speechAmplitude, protectedZone, clip, flight);
        _rig.Pose(_controller, in pose, profile, dt);
        _posed = true;
    }

    public void Draw()
    {
        if (_posed && _atlases.TryGetAtlas(_rig.Document.AtlasContext, out var atlas))
            _rig.Draw(atlas);
    }

    // Uma tentativa de carga por despejo ou troca de perfil: uma falha não vira E/S a cada quadro
    private bool EnsureAtlas(GraphicsQualityProfile profile)
    {
        var context = _rig.Document.AtlasContext;
        var resident = _atlases.TryGetAtlas(context, out _);
        var evicted = _resident && !resident;
        _resident = resident;
        if (_loadTried && !evicted && profile.Level == _loadLevel)
            return resident;

        _loadTried = true;
        _loadLevel = profile.Level;
        _resident = _atlases.Load(context, profile.ToToonRenderProfile(), profile.WorldRenderScale).IsLoaded;
        return _resident;
    }
}
