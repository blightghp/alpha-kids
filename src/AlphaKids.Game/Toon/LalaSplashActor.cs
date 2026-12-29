using System.Numerics;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Toon.Lala;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using Raylib_cs;

namespace AlphaKids.Game.Toon;

/// <summary>
/// A Lalá texturizada da tela inicial: poleiro, rig (<see cref="TexturedCharacterRig"/>) e o roteiro de clipes do
/// <c>lala.rig.json</c> (saudação com a fala, apontar o JOGAR de tempos em tempos, comemorar, susto no toque e dúvida).
/// Só usa o atlas que o palco já carregou (<c>TryGetAtlas</c>): sem ele não desenha nada, nunca primitivas.
/// <b>0 B alocados por quadro</b> em <see cref="Update"/> e nos desenhos.
/// </summary>
public sealed class LalaSplashActor
{
    private const float ArtScale = 1f;
    private const int Facing = 1;
    private const float MaxStepSeconds = 0.1f;

    // Espera pela fala antes de encerrar o clipe (narração desligada: a saudação não fica batendo o bico)
    private const float SpeechGraceSeconds = 0.6f;

    /// <summary>Pés da Lalá em px da tela virtual, com o parallax em zero: as duas garras no meio da tábua.</summary>
    public static readonly Vector2 FeetAnchor = new(130f, 603f);

    /// <summary>Onde cai o pivô (topo da tábua) do poleiro.</summary>
    public static readonly Vector2 PerchAnchor = new(138f, 600f);

    /// <summary>Palavra entalhada na tábua do poleiro.</summary>
    public const string SignText = "LALÁ";

    /// <summary>Centro da face da tábua do poleiro, em px a partir de <see cref="PerchAnchor"/>.</summary>
    private static readonly Vector2 SignFaceOffset = new(-4f, 37f);

    /// <summary>Alvo semântico <c>cta_primary</c>: o centro do botão JOGAR.</summary>
    public static readonly Vector2 PrimaryCtaPoint = new(640f, 412f);

    private readonly GameServices _services;
    private readonly TexturedRigDocument _document;
    private readonly TexturedCharacterRig _rig;
    private readonly LalaRigController _controller = new();

    private ToonAtlas? _perchAtlas;
    private ToonSprite _perch;
    private Vector2 _parallax;
    private RigClip _clip;
    private float _clipTime;
    private float _timerCountdown;
    private bool _heardSpeech;
    private long _heardSequence;
    private GraphicsQualityProfile _profile;

    private LalaSplashActor(GameServices services, TexturedCharacterRig rig, GraphicsQualityProfile profile)
    {
        _services = services;
        _document = rig.Document;
        _rig = rig;
        _rig.Performer = new CartoonPerformer(CartoonStyle.For("lala"), CartoonPerformer.SeedFor("lala_splash"));
        _profile = profile;
        _clip = _document.IdleClip;
        _timerCountdown = _document.TimerClip?.FirstDelaySeconds ?? 0f;
    }

    /// <summary>Rig copiado para a saída do jogo (item do <c>AlphaKids.Game.csproj</c>).</summary>
    public static string DefaultRigPath => Path.Combine(CharacterRigCatalog.DefaultDirectory, "lala.rig.json");

    public TexturedCharacterRig Rig => _rig;

    /// <summary>Id do clipe em execução (<c>idle</c> quando nada foi disparado).</summary>
    public string CurrentClipId => _clip.Id;

    /// <summary>Lê o rig e prepara a pose de repouso; <c>null</c> quando o arquivo falta ou é inválido.</summary>
    public static LalaSplashActor? TryLoad(GameServices services, GraphicsQualityProfile profile)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(profile);
        if (services.CharacterRigs.TryCreate("lala") is not { } rig || rig.Document.PerchRegionId.Length == 0)
            return null;

        var actor = new LalaSplashActor(services, rig, profile);

        // Pose válida já antes do primeiro Update (desenho e toque)
        actor.ApplyPose(0f, 0f, isSpeaking: false, profile);
        return actor;
    }

    /// <summary>Avança o roteiro de clipes e a pose.</summary>
    /// <param name="dt">Segundos desde o quadro anterior.</param>
    /// <param name="parallaxOffset">Deslocamento do plano da Lalá (zero no splash ilustrado).</param>
    /// <param name="speechAmplitude">Amplitude 0..1 da fala em curso.</param>
    /// <param name="isSpeaking">Verdadeiro enquanto há narração.</param>
    /// <param name="pointer">Ponteiro em px virtuais; a pose atual não o acompanha.</param>
    /// <param name="modalOpen">Com um modal aberto ela não aponta o botão.</param>
    /// <param name="profile">Perfil gráfico ativo (densidade das malhas e amplitude do movimento).</param>
    public void Update(
        float dt,
        Vector2 parallaxOffset,
        float speechAmplitude,
        bool isSpeaking,
        Vector2 pointer,
        bool modalOpen,
        GraphicsQualityProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var step = float.IsFinite(dt) ? Math.Clamp(dt, 0f, MaxStepSeconds) : 0f;
        _parallax = float.IsFinite(parallaxOffset.X) && float.IsFinite(parallaxOffset.Y) ? parallaxOffset : Vector2.Zero;
        _profile = profile;
        AdvanceClips(step, isSpeaking, modalOpen);
        ApplyPose(step, speechAmplitude, isSpeaking, profile);
    }

    /// <summary>Tronco do poleiro (a arte já vem espelhada: não espelhar de novo).</summary>
    public void DrawPerch()
    {
        if (!_services.ToonAtlases.TryGetAtlas(_document.AtlasContext, out var atlas))
            return;

        if (!ReferenceEquals(atlas, _perchAtlas))
        {
            _perchAtlas = atlas;
            _perch = atlas.TryGetRegion(_document.PerchRegionId, out var region) ? atlas.Sprite(region) : default;
        }

        _perch.Draw(PerchAnchor + _parallax, 1f, 0f, Color.White);
        Text.DrawCarved(SignText, PerchAnchor + _parallax + SignFaceOffset, 30f);
    }

    /// <summary>A Lalá na pose atual; sem o atlas do rig não desenha nada.</summary>
    public void Draw()
    {
        if (_services.ToonAtlases.TryGetAtlas(_document.AtlasContext, out var atlas))
            _rig.Draw(atlas);
    }

    /// <summary>
    /// Troca para o clipe (<c>greet</c>, <c>point_cta</c>, <c>cheer</c>, <c>startle</c>, <c>doubt</c>); outro id é
    /// ignorado. A pose nova vale na hora, mesmo sem outro <see cref="Update"/> (a tela que sai no fade não atualiza).
    /// </summary>
    public void Trigger(string clipId)
    {
        if (!_document.TryGetClip(clipId, out var clip))
            return;

        Play(clip);
        ApplyPose(0f, 0f, isSpeaking: false, _profile);
    }

    /// <summary>Verdadeiro com o atlas do rig carregado, ou seja, quando ela aparece na tela.</summary>
    public bool IsDrawable => _services.ToonAtlases.TryGetAtlas(_document.AtlasContext, out _);

    /// <summary>Toque no corpo da Lalá (só com ela na tela).</summary>
    public bool HitTest(Vector2 point) => IsDrawable && _rig.HitTest(point);

    // Alvos semânticos do rig: nenhuma coordenada de tela mora no JSON
    private static Vector2? ResolvePointTarget(string? target) =>
        string.Equals(target, "cta_primary", StringComparison.Ordinal) ? PrimaryCtaPoint : null;

    private void AdvanceClips(float dt, bool isSpeaking, bool modalOpen)
    {
        var timer = _document.TimerClip;
        if (timer is not null && !modalOpen)
            _timerCountdown = MathF.Max(0f, _timerCountdown - dt);

        if (!ReferenceEquals(_clip, _document.IdleClip))
        {
            _clipTime += dt;
            if (IsClipOver(isSpeaking) || (modalOpen && _clip.PointTarget is not null))
                Play(_document.IdleClip);
        }

        if (timer is not null && !modalOpen && _timerCountdown <= 0f && ReferenceEquals(_clip, _document.IdleClip))
            Play(timer);
    }

    private bool IsClipOver(bool isSpeaking)
    {
        if (_clip.WhileSpeaking)
        {
            if (isSpeaking)
            {
                // Acompanha só a fala que ouviu primeiro: outra que a interrompa (a do Tico, por exemplo) encerra o clipe
                var sequence = _services.Speech.SubtitleSequence;
                if (!_heardSpeech)
                {
                    _heardSpeech = true;
                    _heardSequence = sequence;
                }
                else if (sequence != _heardSequence)
                {
                    return true;
                }
            }
            else if (_heardSpeech || _clipTime >= SpeechGraceSeconds)
            {
                return true;
            }
        }

        if (_clip.Loop)
            return false;

        var limit = _clip.DurationSeconds > 0f ? _clip.DurationSeconds : _clip.MaxSeconds;
        return _clipTime >= limit;
    }

    private void Play(RigClip clip)
    {
        _clip = clip;
        _clipTime = 0f;
        _heardSpeech = false;
        if (ReferenceEquals(clip, _document.TimerClip))
            _timerCountdown = clip.RepeatSeconds;
    }

    private void ApplyPose(float dt, float speechAmplitude, bool isSpeaking, GraphicsQualityProfile profile)
    {
        var expression = _clip.Expression;
        var amplitude = 0f;
        if (_clip.WhileSpeaking)
        {
            // Só a fala acompanhada pelo clipe mexe o bico; em silêncio ela fica em repouso
            expression = isSpeaking ? expression : _document.IdleClip.Expression;
            amplitude = isSpeaking ? speechAmplitude : 0f;
        }

        var pose = new RigArtPose(
            FeetAnchor + _parallax,
            ArtScale,
            Facing,
            expression,
            ResolvePointTarget(_clip.PointTarget),
            amplitude,
            Clip: _clip.WhileSpeaking && !isSpeaking ? null : _clip);
        _rig.Pose(_controller, in pose, profile, dt);
    }
}
