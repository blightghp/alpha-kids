using System.Numerics;
using AlphaKids.Domain.Graphics;
using AlphaKids.Game.Core;
using Raylib_cs;

namespace AlphaKids.Game.Toon;

/// <summary>
/// O Tico texturizado como anfitrião clicável: galho (<c>chr_tico_perch_branch</c>), rig e um temporizador que escolhe
/// a expressão do clipe do <c>tico.rig.json</c> (aceno, espirro seguido da fala, comemoração). Sem o rig ou o atlas
/// local <see cref="IsDrawable"/> é falso e a cena mantém o tucano vetorial. Nenhum movimento pisca ou passa de 3 Hz, e
/// no modo de conforto a amplitude cai junto com o perfil. <b>0 B alocados por quadro</b>.
/// </summary>
public sealed class TicoHostActor
{
    public const string CharacterId = "tico";

    /// <summary>
    /// Duração do aceno de boas-vindas (quem narra a chegada é o guia, então o bico fica fechado) e o mínimo do gesto de
    /// fala, para o toque ter resposta mesmo com a narração desligada.
    /// </summary>
    public const float GreetSeconds = 2.2f;

    private const float MaxStepSeconds = 0.1f;

    private readonly GameServices _services;
    private readonly CharacterRigActor _actor;
    private readonly RigClip _idle;
    private readonly RigClip _greet;
    private readonly RigClip _speak;
    private readonly RigClip _sneeze;
    private readonly RigClip _celebrate;

    private ToonAtlas? _perchAtlas;
    private ToonSprite _perch;
    private Vector2 _feet;
    private float _scale = 1f;
    private RigClip _clip;
    private float _clipTime;
    private long _followedSpeech;
    private bool _followPending;

    private TicoHostActor(
        GameServices services,
        CharacterRigActor actor,
        RigClip greet,
        RigClip speak,
        RigClip sneeze,
        RigClip celebrate)
    {
        _services = services;
        _actor = actor;
        _idle = actor.Rig.Document.IdleClip;
        _greet = greet;
        _speak = speak;
        _sneeze = sneeze;
        _celebrate = celebrate;
        _clip = _idle;
    }

    public TexturedCharacterRig Rig => _actor.Rig;

    /// <summary>+1 olha para a direita (como na arte), -1 espelha ave e galho.</summary>
    public int Facing { get; set; } = 1;

    /// <summary>Id do clipe em execução (<c>idle</c> quando nada foi disparado).</summary>
    public string CurrentClipId => _clip.Id;

    /// <summary>Atlas residente e pose calculada: é ele que aparece na tela.</summary>
    public bool IsDrawable => _actor.IsDrawable;

    /// <summary><c>null</c> quando o rig local falta, é inválido ou não declara os clipes do anfitrião.</summary>
    public static TicoHostActor? TryCreate(GameServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (CharacterRigActor.TryCreate(services, CharacterId) is not { } actor)
            return null;

        var document = actor.Rig.Document;
        return document.TryGetClip("greet", out var greet)
            && document.TryGetClip("speak", out var speak)
            && document.TryGetClip("sneeze", out var sneeze)
            && document.TryGetClip("celebrate", out var celebrate)
                ? new TicoHostActor(services, actor, greet, speak, sneeze, celebrate)
                : null;
    }

    /// <summary>Aceno curto de chegada, de bico fechado.</summary>
    public void Greet() => Play(_greet);

    public void Celebrate() => Play(_celebrate);

    /// <summary>"Atchim!" e depois o bico acompanha o resto da fala que o toque disparou.</summary>
    public void Sneeze()
    {
        Play(_sneeze);
        _followPending = true;
    }

    /// <summary>A fala é do próprio Tico: o bico acompanha a narração em curso até ela acabar ou ser trocada.</summary>
    public void Talk()
    {
        Play(_speak);
        _followPending = true;
    }

    /// <summary>Avança o temporizador e a pose, com os pés (o ponto de apoio no galho) em <paramref name="feet"/>.</summary>
    public void Update(float dt, Vector2 feet, float heightPx, GraphicsQualityProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var step = float.IsFinite(dt) ? Math.Clamp(dt, 0f, MaxStepSeconds) : 0f;
        _feet = feet;
        _scale = _actor.Rig.ScaleForHeight(heightPx);

        var speech = _services.Speech;

        // A fala a acompanhar é lida aqui: a cena pode disparar a reação antes ou depois do Speak no mesmo quadro
        if (_followPending)
        {
            _followPending = false;
            _followedSpeech = speech.SubtitleSequence;
        }

        AdvanceClip(step);

        var amplitude = ReferenceEquals(_clip, _speak) && IsFollowedSpeechPlaying() ? speech.CurrentSpeechAmplitude : 0f;
        _actor.Update(step, feet, heightPx, Facing, _clip.Expression, pointTarget: null, amplitude, protectedZone: null, profile, _clip);
    }

    /// <summary>Toque no corpo (só com ele na tela).</summary>
    public bool HitTest(Vector2 point) => IsDrawable && _actor.Rig.HitTest(point);

    /// <summary>Galho e depois o tucano; sem o atlas do rig não desenha nada.</summary>
    public void Draw()
    {
        if (!IsDrawable || !_services.ToonAtlases.TryGetAtlas(_actor.Rig.Document.AtlasContext, out var atlas))
            return;

        if (!ReferenceEquals(atlas, _perchAtlas))
        {
            _perchAtlas = atlas;
            _perch = atlas.TryGetRegion(_actor.Rig.Document.PerchRegionId, out var region) ? atlas.Sprite(region) : default;
        }

        _perch.Draw(_feet, new Vector2(Facing < 0 ? -_scale : _scale, _scale), 0f, Color.White);
        _actor.Draw();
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

        if (ReferenceEquals(_clip, _sneeze) && IsFollowedSpeechPlaying())
            Play(_speak);
        else
            Play(_idle);
    }

    // Outra fala que interrompa (a escolha de uma etapa, por exemplo) não mexe o bico dele
    private bool IsFollowedSpeechPlaying() =>
        _services.Speech.IsSpeaking && _services.Speech.SubtitleSequence == _followedSpeech;

    private void Play(RigClip clip)
    {
        _clip = clip;
        _clipTime = 0f;
        _followPending = false;
    }
}
