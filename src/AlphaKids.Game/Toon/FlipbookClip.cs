using AlphaKids.Domain.Toon;

namespace AlphaKids.Game.Toon;

/// <summary>
/// Clipe de flipbook resolvido contra um <see cref="ToonAtlas"/> carregado: índices de região por quadro, cadência autorada,
/// modo de repetição e cadência-limite. Com <see cref="Fps"/> = 0 é um <b>conjunto indexado</b> (o estado escolhe o desenho; veja
/// <see cref="FlipbookPlayer.SetIndex"/>). Imutável; depois que o atlas é descarregado o clipe continua legível, mas
/// <see cref="IsAlive"/> é falso e seus sprites não desenham.
/// </summary>
public sealed class FlipbookClip
{
    private readonly int[] _regions;

    internal FlipbookClip(ToonAtlas atlas, ToonClipSpec spec)
    {
        ArgumentNullException.ThrowIfNull(atlas);
        ArgumentNullException.ThrowIfNull(spec);
        Atlas = atlas;
        Id = spec.Id;
        Fps = Math.Max(0, spec.Fps);
        Loop = spec.Loop;
        Cadence = spec.Cadence;
        _regions = spec.Regions.Length == 0 ? [0] : (int[])spec.Regions.Clone();
    }

    /// <summary>Atlas dono dos desenhos do clipe.</summary>
    public ToonAtlas Atlas { get; }

    /// <summary>ID do clipe (ex.: <c>prop_star_coin</c>).</summary>
    public string Id { get; }

    /// <summary>Cadência autorada em desenhos por segundo (0 = conjunto indexado).</summary>
    public int Fps { get; }

    /// <summary>Modo de repetição (ignorado em conjuntos indexados).</summary>
    public ToonLoopMode Loop { get; }

    /// <summary>Qual limite do perfil de render se aplica (personagem ou efeito).</summary>
    public ToonClipCadence Cadence { get; }

    /// <summary>Quantidade de desenhos do clipe (≥ 1).</summary>
    public int FrameCount => _regions.Length;

    /// <summary>Verdadeiro para conjunto indexado escolhido por estado (<see cref="Fps"/> = 0).</summary>
    public bool IsIndexed => Fps == 0;

    /// <summary>Verdadeiro enquanto o atlas dono não foi descarregado.</summary>
    public bool IsAlive => !Atlas.IsDisposed;

    /// <summary>Duração de uma passada, em segundos, na cadência autorada (0 para conjunto indexado).</summary>
    public float Duration => ToonFlipbook.Duration(Fps, FrameCount, Loop);

    /// <summary>Índice de região do quadro <paramref name="frame"/> (fora do intervalo é limitado a 0…n-1).</summary>
    public int RegionAt(int frame) => _regions[Math.Clamp(frame, 0, _regions.Length - 1)];

    /// <summary>Sprite do quadro <paramref name="frame"/> (limitado a 0…n-1).</summary>
    public ToonSprite SpriteAt(int frame) => Atlas.Sprite(RegionAt(frame));
}
