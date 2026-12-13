using AlphaKids.Domain.Toon;

namespace AlphaKids.Domain.Tests;

/// <summary>Gerador congruencial linear determinístico (sem <see cref="Random"/>): os testes de propriedade da TA-02 são reproduzíveis byte a byte.</summary>
internal sealed class Lcg(uint seed)
{
    private uint _state = seed;

    public uint NextUInt()
    {
        _state = unchecked((_state * 1664525u) + 1013904223u);
        return _state;
    }

    /// <summary>Inteiro em [<paramref name="minInclusive"/>, <paramref name="maxExclusive"/>).</summary>
    public int Next(int minInclusive, int maxExclusive) =>
        minInclusive + (int)((NextUInt() >> 8) % (uint)(maxExclusive - minInclusive));

    /// <summary>Real em [0, 1).</summary>
    public float NextFloat() => (NextUInt() >> 8) / 16777216f;
}

/// <summary>Construtores de documentos de atlas usados pelos testes de domínio da TA-02.</summary>
internal static class ToonAtlasTestKit
{
    /// <summary>Job válido e pequeno, na forma do exemplo da TA-02: moeda girando (2 desenhos), brilho (3) e um conjunto indexado.</summary>
    public static ToonAtlasDocument ValidJob() => new()
    {
        Context = "toon_lab",
        Drawings =
        [
            new ToonAtlasDrawing
            {
                Id = "prop_star_coin_00",
                Width = 64,
                Height = 64,
                PivotX = 32,
                PivotY = 32,
                Sockets = [new ToonAtlasSocket { Name = "glint", X = 20.5f, Y = 14f, Rotation = 0f }],
            },
            new ToonAtlasDrawing
            {
                Id = "prop_star_coin_01",
                Width = 64,
                Height = 64,
                PivotX = 32,
                PivotY = 32,
                Sockets = [new ToonAtlasSocket { Name = "glint", X = 40f, Y = 14f, Rotation = 15f }],
            },
            new ToonAtlasDrawing { Id = "vfx_star_glint_00", Width = 48, Height = 48, PivotX = 24, PivotY = 24 },
            new ToonAtlasDrawing { Id = "vfx_star_glint_01", Width = 48, Height = 48, PivotX = 24, PivotY = 24 },
            new ToonAtlasDrawing { Id = "vfx_star_glint_02", Width = 33, Height = 33, PivotX = 16.5f, PivotY = 16.5f },
        ],
        Clips =
        [
            new ToonAtlasClip
            {
                Id = "prop_star_coin",
                Fps = 12,
                Loop = ToonLoopMode.Loop,
                Cadence = ToonClipCadence.Effect,
                Frames = ["prop_star_coin_00", "prop_star_coin_01"],
            },
            new ToonAtlasClip
            {
                Id = "vfx_star_glint",
                Fps = 24,
                Loop = ToonLoopMode.Once,
                Cadence = ToonClipCadence.Effect,
                Frames = ["vfx_star_glint_00", "vfx_star_glint_01", "vfx_star_glint_02"],
            },
            new ToonAtlasClip
            {
                Id = "vfx_star_glint_set",
                Fps = 0,
                Loop = ToonLoopMode.PingPong,
                Cadence = ToonClipCadence.Character,
                Frames = ["vfx_star_glint_02", "vfx_star_glint_00"],
            },
        ],
    };

    /// <summary>Atlas empacotado válido (variantes 1× e 1,5×), gerado com o próprio <see cref="ToonAtlasPacker"/>.</summary>
    public static ToonAtlasDocument ValidPacked() => PackWithRealPacker(ValidJob(), 1f, 1.5f);

    /// <summary>Retângulo de atlas (atalho de leitura nos fixtures).</summary>
    public static ToonAtlasRect Rect(float scale, int page, int x, int y, int width, int height) =>
        new() { Scale = scale, Page = page, X = x, Y = y, Width = width, Height = height };

    /// <summary>
    /// Atlas empacotado escrito <b>à mão</b> (sem passar pelo empacotador), com layout conhecido, para os testes de regra do
    /// validador mexerem em um valor de cada vez sem depender da geometria do empacotador. 1×: página 256×128; 1,5×: 256×256.
    /// </summary>
    public static ToonAtlasDocument HandPacked() => new()
    {
        Context = "hand",
        Variants =
        [
            new ToonAtlasVariant { Scale = 1f, Pages = [new ToonAtlasPage { File = "hand@1x_0.png", Width = 256, Height = 128 }] },
            new ToonAtlasVariant { Scale = 1.5f, Pages = [new ToonAtlasPage { File = "hand@1.5x_0.png", Width = 256, Height = 256 }] },
        ],
        Drawings =
        [
            new ToonAtlasDrawing
            {
                Id = "alfa",
                Width = 64,
                Height = 64,
                PivotX = 32,
                PivotY = 32,
                Sockets = [new ToonAtlasSocket { Name = "glint", X = 20.5f, Y = 14f, Rotation = 15f }],
                Rects = [Rect(1f, 0, 4, 4, 64, 64), Rect(1.5f, 0, 4, 4, 96, 96)],
            },
            new ToonAtlasDrawing
            {
                Id = "beta",
                Width = 48,
                Height = 32,
                PivotX = 24,
                PivotY = 16,
                Rects = [Rect(1f, 0, 80, 4, 48, 32), Rect(1.5f, 0, 104, 4, 72, 48)],
            },
            new ToonAtlasDrawing
            {
                Id = "gama",
                Width = 33,
                Height = 33,
                PivotX = 16.5f,
                PivotY = 16.5f,
                Rects = [Rect(1f, 0, 4, 80, 33, 33), Rect(1.5f, 0, 4, 104, 50, 50)],
            },
        ],
        Clips = [new ToonAtlasClip { Id = "alfa_beta", Fps = 12, Loop = ToonLoopMode.Loop, Cadence = ToonClipCadence.Effect, Frames = ["alfa", "beta"] }],
    };

    /// <summary>
    /// Empacota <paramref name="job"/> como a ferramenta: pegada = tamanho escalado + 2 px de extrusão, margem
    /// <c>ceil(2 × escala)</c>, páginas <c>&lt;contexto&gt;@&lt;escala&gt;x_&lt;n&gt;.png</c> e retângulo interno (sem extrusão).
    /// </summary>
    public static ToonAtlasDocument PackWithRealPacker(ToonAtlasDocument job, params float[] scales)
    {
        var variants = new List<ToonAtlasVariant>();
        var rects = job.Drawings.Select(_ => new List<ToonAtlasRect>()).ToList();
        foreach (var scale in scales)
        {
            var items = job.Drawings
                .Select(d => new ToonPackItem(
                    ToonAtlasScalePolicy.ScaledSize(d.Width, scale) + 2,
                    ToonAtlasScalePolicy.ScaledSize(d.Height, scale) + 2))
                .ToList();
            var margin = (int)Math.Ceiling(2f * scale);
            var result = ToonAtlasPacker.Pack(items, new ToonPackSettings(margin));

            variants.Add(new ToonAtlasVariant
            {
                Scale = scale,
                Pages = result.Pages
                    .Select((p, i) => new ToonAtlasPage
                    {
                        File = ToonAtlasNaming.PageFileName(job.Context, scale, i),
                        Width = p.Width,
                        Height = p.Height,
                    })
                    .ToList(),
            });

            for (var i = 0; i < items.Count; i++)
            {
                var placement = result.Placements[i];
                rects[i].Add(new ToonAtlasRect
                {
                    Scale = scale,
                    Page = placement.Page,
                    X = placement.X + 1,
                    Y = placement.Y + 1,
                    Width = items[i].Width - 2,
                    Height = items[i].Height - 2,
                });
            }
        }

        return job with
        {
            Variants = variants,
            Drawings = job.Drawings.Select((d, i) => d with { Rects = rects[i] }).ToList(),
        };
    }

    /// <summary>Substitui o desenho <paramref name="id"/> aplicando <paramref name="change"/>.</summary>
    public static ToonAtlasDocument WithDrawing(ToonAtlasDocument doc, string id, Func<ToonAtlasDrawing, ToonAtlasDrawing> change) =>
        doc with { Drawings = doc.Drawings.Select(d => d.Id == id ? change(d) : d).ToList() };

    /// <summary>Substitui o clipe <paramref name="id"/> aplicando <paramref name="change"/>.</summary>
    public static ToonAtlasDocument WithClip(ToonAtlasDocument doc, string id, Func<ToonAtlasClip, ToonAtlasClip> change) =>
        doc with { Clips = doc.Clips.Select(c => c.Id == id ? change(c) : c).ToList() };

    /// <summary>Substitui a variante de escala <paramref name="scale"/> aplicando <paramref name="change"/>.</summary>
    public static ToonAtlasDocument WithVariant(ToonAtlasDocument doc, float scale, Func<ToonAtlasVariant, ToonAtlasVariant> change) =>
        doc with { Variants = doc.Variants.Select(v => v.Scale == scale ? change(v) : v).ToList() };

    /// <summary>Altera o retângulo de <paramref name="drawingId"/> na escala <paramref name="scale"/>.</summary>
    public static ToonAtlasDocument WithRect(ToonAtlasDocument doc, string drawingId, float scale, Func<ToonAtlasRect, ToonAtlasRect> change) =>
        WithDrawing(doc, drawingId, d => d with { Rects = d.Rects.Select(r => r.Scale == scale ? change(r) : r).ToList() });
}
