using System.Numerics;
using AlphaKids.Domain.Graphics;
using AlphaKids.Game.Core;

namespace AlphaKids.Game.Toon;

/// <summary>
/// Anfitrião animado texturizado das Ilhas 2 a 5 (<c>host_caju</c>, <c>host_capivara</c>, <c>host_pipoca</c>,
/// <c>host_saci</c> e <c>host_boibumba</c>): respiração, piscada natural, reação ao toque e sincronia labial
/// com <see cref="Audio.ISpeechService"/> (<b>0 B alocados por quadro</b>).
/// Sem o rig ou o atlas local <see cref="IsDrawable"/> é falso e a cena mantém o recorte pintado ou o desenho vetorial.
/// Chame <see cref="Release"/> ao sair da cena ou trocar de ilha para manter estritamente apenas o anfitrião atual em VRAM.
/// </summary>
public sealed class IslandHostActor
{
    public const string CajuId = "host_caju";
    public const string CapivaraId = "host_capivara";
    public const string PipocaId = "host_pipoca";
    public const string SaciId = "host_saci";
    public const string BoiBumbaId = "host_boibumba";

    public const float GreetSeconds = 2.2f;
    private const float MaxStepSeconds = 0.1f;

    public static readonly string[] AllHostAtlasContexts =
    [
        "host_caju_rig",
        "host_capivara_rig",
        "host_pipoca_rig",
        "host_saci_rig",
        "host_boibumba_rig",
    ];

    private readonly GameServices _services;
    private readonly CharacterRigActor _actor;
    private readonly RigClip _idle;
    private readonly RigClip _greet;
    private readonly RigClip _speak;
    private readonly RigClip _react;
    private readonly RigClip _celebrate;

    private RigClip _clip;
    private Vector2 _feet;
    private float _height;
    private float _clipTime;
    private long _followedSpeech;
    private bool _followPending;
    private bool _released;

    private IslandHostActor(
        GameServices services,
        CharacterRigActor actor,
        RigClip greet,
        RigClip speak,
        RigClip react,
        RigClip celebrate)
    {
        _services = services;
        _actor = actor;
        _idle = actor.Rig.Document.IdleClip;
        _greet = greet;
        _speak = speak;
        _react = react;
        _celebrate = celebrate;
        _clip = _idle;
    }

    public string CharacterId => _actor.CharacterId;
    public string AtlasContext => _actor.Rig.Document.AtlasContext;
    public TexturedCharacterRig Rig => _actor.Rig;

    /// <summary>+1 olha para a direita (pose canônica), -1 espelha.</summary>
    public int Facing { get; set; } = 1;

    /// <summary>Id do clipe em execução (<c>idle</c> quando nada foi disparado).</summary>
    public string CurrentClipId => _clip.Id;

    /// <summary>Atlas residente e pose calculada: pronto para desenhar.</summary>
    public bool IsDrawable => !_released && _actor.IsDrawable;

    /// <summary>Anfitrião principal (e co-anfitrião na Ilha 5) de cada ilha (2..5).</summary>
    public static (string? Primary, string? Secondary) HostIdsForWorld(int worldId) => worldId switch
    {
        2 => (CajuId, null),
        3 => (CapivaraId, null),
        4 => (PipocaId, null),
        5 => (SaciId, BoiBumbaId),
        _ => (null, null),
    };

    /// <summary><c>null</c> quando o rig local falta, é inválido ou não declara os clipes do anfitrião.</summary>
    public static IslandHostActor? TryCreate(GameServices services, string characterId)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (string.IsNullOrWhiteSpace(characterId))
            return null;

        if (CharacterRigActor.TryCreate(services, characterId) is not { } actor)
            return null;

        var document = actor.Rig.Document;
        return document.TryGetClip("greet", out var greet)
            && document.TryGetClip("speak", out var speak)
            && document.TryGetClip("react", out var react)
            && document.TryGetClip("celebrate", out var celebrate)
                ? new IslandHostActor(services, actor, greet, speak, react, celebrate)
                : null;
    }

    /// <summary>Descarrega todos os atlas de anfitriões das Ilhas 2–5, exceto os contextos listados em <paramref name="keepA"/>/<paramref name="keepB"/>.</summary>
    public static void UnloadAllExcept(ToonAtlasLibrary library, string? keepA = null, string? keepB = null)
    {
        ArgumentNullException.ThrowIfNull(library);
        for (var i = 0; i < AllHostAtlasContexts.Length; i++)
        {
            var ctx = AllHostAtlasContexts[i];
            if (!string.Equals(ctx, keepA, StringComparison.Ordinal)
                && !string.Equals(ctx, keepB, StringComparison.Ordinal))
            {
                library.Unload(ctx);
            }
        }
    }

    /// <summary>Aceno curto de chegada à ilha.</summary>
    public void Greet() => Play(_greet);

    /// <summary>Comemoração ao voltar de uma etapa vencida.</summary>
    public void Celebrate() => Play(_celebrate);

    /// <summary>Reação ao toque (papo inflado, sanfona aberta, respingo, dança) seguida de sincronia labial.</summary>
    public void React()
    {
        Play(_react);
        _followPending = true;
    }

    /// <summary>Fala sincronizada acompanhando a narração em curso.</summary>
    public void Talk()
    {
        Play(_speak);
        _followPending = true;
    }

    /// <summary>Avança temporizador e pose LBS sem alocar, com os pés apoiados em <paramref name="feet"/>.</summary>
    public void Update(float dt, Vector2 feet, float heightPx, GraphicsQualityProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (_released)
            return;

        var step = float.IsFinite(dt) ? Math.Clamp(dt, 0f, MaxStepSeconds) : 0f;
        var speech = _services.Speech;
        _feet = feet;
        _height = heightPx;

        if (_followPending)
        {
            _followPending = false;
            _followedSpeech = speech.SubtitleSequence;
        }

        AdvanceClip(step);

        var amplitude = ReferenceEquals(_clip, _speak) && IsFollowedSpeechPlaying()
            ? speech.CurrentSpeechAmplitude
            : 0f;
        _actor.Update(step, feet, heightPx, Facing, _clip.Expression, pointTarget: null, amplitude, protectedZone: null, profile, _clip);
    }

    /// <summary>Toque no corpo deformado do anfitrião.</summary>
    public bool HitTest(Vector2 point) => IsDrawable && _actor.Rig.HitTest(point);

    /// <summary>Desenha a sombra de contato e o anfitrião; no-op se o atlas não estiver residente ou sem janela.</summary>
    public void Draw()
    {
        if (!IsDrawable)
            return;

        var rig = _actor.Rig;
        GroundShadow.Draw(_feet, _height * (rig.RestMax.X - rig.RestMin.X) / rig.RestHeight, rig.CartoonLift);
        _actor.Draw();
    }

    /// <summary>Descarrega imediatamente o atlas deste anfitrião da VRAM.</summary>
    public void Release()
    {
        if (_released)
            return;
        _released = true;
        _services.ToonAtlases.Unload(AtlasContext);
    }

    private void AdvanceClip(float dt)
    {
        if (ReferenceEquals(_clip, _idle))
            return;

        _clipTime += dt;
        if (ReferenceEquals(_clip, _speak))
        {
            if ((_clipTime >= GreetSeconds && !IsFollowedSpeechPlaying()) || _clipTime >= _speak.MaxSeconds)
                Play(_idle);
            return;
        }

        var limit = ReferenceEquals(_clip, _greet) ? GreetSeconds : _clip.DurationSeconds;
        if (_clipTime < limit)
            return;

        if (ReferenceEquals(_clip, _react) && IsFollowedSpeechPlaying())
            Play(_speak);
        else
            Play(_idle);
    }

    private bool IsFollowedSpeechPlaying() =>
        _services.Speech.IsSpeaking && _services.Speech.SubtitleSequence == _followedSpeech;

    private void Play(RigClip clip)
    {
        _clip = clip;
        _clipTime = 0f;
        _followPending = false;
    }
}
