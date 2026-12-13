using AlphaKids.Domain.Toon;

namespace AlphaKids.Game.Toon;

/// <summary>
/// Reprodutor de um <see cref="FlipbookClip"/>: avança o tempo e escolhe o desenho pela lógica pura <see cref="ToonFlipbook"/> do
/// domínio. <b>0 B por quadro</b> em <see cref="Update"/> e em todos os acessores. A cadência efetiva respeita o perfil de render
/// (<see cref="ToonRenderProfile.CharacterFps"/>/<see cref="ToonRenderProfile.EffectsFps"/> segundo a cadência do clipe).
/// </summary>
/// <remarks>
/// <para>O flipbook é <b>estado</b>, não movimento de câmera: o modo conforto (<see cref="ToonRenderProfile.MotionAmplitude"/>) e o
/// movimento reduzido <b>não</b> o interrompem.</para>
/// <para>Trocar o perfil no meio da reprodução mantém o tempo: o desenho muda no máximo para um vizinho, nunca volta ao quadro 0.
/// Se o atlas do clipe for descarregado, o jogador continua válido (o <see cref="CurrentSprite"/> deixa de desenhar).</para>
/// </remarks>
public sealed class FlipbookPlayer
{
    private ToonRenderProfile _profile;
    private FlipbookClip? _clip;
    private float _time;
    private int _effectiveFps;
    private int _frame;
    private int _region;
    private bool _paused;

    /// <summary>Cria um reprodutor com o perfil dado (sem perfil: o tier Padrão).</summary>
    public FlipbookPlayer(ToonRenderProfile? profile = null)
    {
        _profile = profile ?? ToonRenderProfiles.ForTier(ToonRenderTier.Standard);
        _region = -1;
    }

    /// <summary>Clipe em reprodução (nulo antes do primeiro <see cref="Play"/>).</summary>
    public FlipbookClip? Clip => _clip;

    /// <summary>Tempo decorrido desde o início do clipe, em segundos (cadência autorada).</summary>
    public float Time => _time;

    /// <summary>Índice do desenho atual dentro do clipe (0…n-1).</summary>
    public int FrameIndex => _frame;

    /// <summary>Índice da região do desenho atual no atlas (-1 sem clipe).</summary>
    public int RegionIndex => _region;

    /// <summary>Cadência efetiva em desenhos por segundo: <c>min(autorada, limite do perfil)</c>; 0 em conjunto indexado ou sem clipe.</summary>
    public int EffectiveFps => _effectiveFps;

    /// <summary>Verdadeiro quando a reprodução está pausada.</summary>
    public bool IsPaused => _paused;

    /// <summary>Verdadeiro só para <see cref="ToonLoopMode.Once"/> depois que o último desenho terminou de ser exibido.</summary>
    public bool IsFinished => _clip is not null && ToonFlipbook.IsFinished(_time, _clip.Fps, _clip.FrameCount, _clip.Loop);

    /// <summary>Perfil de render em uso.</summary>
    public ToonRenderProfile Profile => _profile;

    /// <summary>Sprite do desenho atual; sprite vazio (não desenha) sem clipe.</summary>
    public ToonSprite CurrentSprite => _clip is null ? default : _clip.Atlas.Sprite(_region);

    /// <summary>
    /// Troca o perfil de render (tier). O tempo é mantido: com o mesmo tempo, o desenho escolhido muda no máximo para um
    /// vizinho — a animação continua de onde estava.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="profile"/> é nulo.</exception>
    public void SetProfile(ToonRenderProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _profile = profile;
        Refresh();
    }

    /// <summary>
    /// Começa (ou reinicia) <paramref name="clip"/> em <paramref name="startTime"/> segundos (tempo não finito ou negativo vale 0)
    /// e retoma a reprodução. Em conjunto indexado o índice volta a 0.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="clip"/> é nulo.</exception>
    public void Play(FlipbookClip clip, float startTime = 0f)
    {
        ArgumentNullException.ThrowIfNull(clip);
        _clip = clip;
        _time = float.IsFinite(startTime) && startTime > 0f ? startTime : 0f;
        _paused = false;
        _frame = 0;
        Refresh();
    }

    /// <summary>Para e solta o clipe (o jogador volta ao estado inicial).</summary>
    public void Stop()
    {
        _clip = null;
        _time = 0f;
        _frame = 0;
        _region = -1;
        _effectiveFps = 0;
        _paused = false;
    }

    /// <summary>Congela a reprodução no desenho atual.</summary>
    public void Pause() => _paused = true;

    /// <summary>Retoma a reprodução.</summary>
    public void Resume() => _paused = false;

    /// <summary>
    /// Avança <paramref name="dt"/> segundos (≤ 0 ou não finito é ignorado) e atualiza o desenho. Em conjunto indexado só o
    /// tempo corre — o desenho é o escolhido por <see cref="SetIndex"/>. Sem alocação.
    /// </summary>
    public void Update(float dt)
    {
        if (_clip is null || _paused || !float.IsFinite(dt) || dt <= 0f)
            return;

        _time += dt;
        Refresh();
    }

    /// <summary>Escolhe o desenho de um conjunto indexado (<see cref="FlipbookClip.IsIndexed"/>); o índice é limitado a 0…n-1. Sem efeito em flipbooks por tempo.</summary>
    public void SetIndex(int index)
    {
        if (_clip is null || !_clip.IsIndexed)
            return;

        _frame = Math.Clamp(index, 0, _clip.FrameCount - 1);
        _region = _clip.RegionAt(_frame);
    }

    private void Refresh()
    {
        if (_clip is null)
            return;

        _effectiveFps = ToonFlipbook.EffectiveFps(_clip.Fps, _clip.Cadence, _profile);
        if (!_clip.IsIndexed)
            _frame = ToonFlipbook.FrameAt(_time, _clip.Fps, _effectiveFps, _clip.FrameCount, _clip.Loop);

        _region = _clip.RegionAt(_frame);
    }
}
