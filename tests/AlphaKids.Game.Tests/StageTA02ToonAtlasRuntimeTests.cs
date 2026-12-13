using System.Numerics;
using AlphaKids.Domain.Toon;
using AlphaKids.Game.Toon;
using Raylib_cs;

namespace AlphaKids.Game.Tests;

/// <summary>Fonte de páginas falsa: conta cargas e descargas e acusa descarga dupla — sem GPU e sem arquivos.</summary>
internal sealed class TA02FakePageSource : IToonPageSource
{
    private readonly HashSet<int> _live = [];
    private int _nextToken = 1;

    public int Attempts { get; private set; }

    public int Loads { get; private set; }

    public int Unloads { get; private set; }

    public int DoubleUnloads { get; private set; }

    public int LiveCount => _live.Count;

    public List<string> LoadedPaths { get; } = [];

    /// <summary>Recebe (caminho, número da tentativa começando em 1); verdadeiro faz a carga falhar.</summary>
    public Func<string, int, bool>? FailWhen { get; set; }

    public bool TryLoad(string path, int width, int height, out ToonPageHandle page, out string error)
    {
        Attempts++;
        if (FailWhen?.Invoke(path, Attempts) == true)
        {
            page = default;
            error = "falha simulada.";
            return false;
        }

        Loads++;
        LoadedPaths.Add(path);
        var token = _nextToken++;
        _live.Add(token);
        page = new ToonPageHandle(token, default, width, height);
        error = string.Empty;
        return true;
    }

    public void Unload(ToonPageHandle page)
    {
        if (_live.Remove(page.Token))
            Unloads++;
        else
            DoubleUnloads++;
    }
}

/// <summary>Pasta temporária para os JSON de atlas dos testes.</summary>
internal sealed class TA02Workspace : IDisposable
{
    public TA02Workspace()
    {
        Directory = Path.Combine(Path.GetTempPath(), "ak_ta02_" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(Directory);
    }

    public string Directory { get; }

    public void Write(ToonAtlasDocument doc) =>
        File.WriteAllText(Path.Combine(Directory, ToonAtlasNaming.AtlasFileName(doc.Context)), doc.ToJson());

    public void WriteRaw(string fileName, string text) => File.WriteAllText(Path.Combine(Directory, fileName), text);

    public void Dispose()
    {
        try
        {
            System.IO.Directory.Delete(Directory, recursive: true);
        }
        catch (IOException)
        {
            // Limpeza best-effort de arquivos temporários.
        }
    }
}

/// <summary>Documento de atlas sintético e válido (estágio Packed): 8 moedas + 8 brilhos + 3 poses = 19 desenhos, 3 páginas por variante.</summary>
internal static class TA02AtlasKit
{
    public const string Context = "toon_lab";
    public const int ItemsPerPage = 8;
    public static readonly float[] AllScales = [1f, 1.5f, 2f, 3f];

    public static ToonAtlasDocument MakeDocument(string context = Context, float[]? scales = null)
    {
        scales ??= AllScales;
        var drawings = new List<ToonAtlasDrawing>();

        void Add(string id, int w, int h, float px, float py, params ToonAtlasSocket[] sockets)
        {
            var index = drawings.Count;
            var rects = new List<ToonAtlasRect>();
            foreach (var s in scales)
            {
                var cell = ToonAtlasScalePolicy.ScaledSize(64, s) + 4;
                rects.Add(new ToonAtlasRect
                {
                    Scale = s,
                    Page = index / ItemsPerPage,
                    X = ((index % ItemsPerPage) * cell) + 2,
                    Y = 2,
                    Width = ToonAtlasScalePolicy.ScaledSize(w, s),
                    Height = ToonAtlasScalePolicy.ScaledSize(h, s),
                });
            }

            drawings.Add(new ToonAtlasDrawing { Id = id, Width = w, Height = h, PivotX = px, PivotY = py, Sockets = sockets, Rects = rects });
        }

        for (var i = 0; i < 8; i++)
            Add($"coin_0{i}", 64, 64, 24f, 48f, new ToonAtlasSocket { Name = "glint", X = 20.5f, Y = 14f, Rotation = 15f });
        for (var i = 0; i < 8; i++)
            Add($"glint_0{i}", 48, 48, 24f, 24f);
        Add("set_a", 64, 64, 32f, 64f);
        Add("set_b", 64, 64, 32f, 64f, new ToonAtlasSocket { Name = "mouth", X = 30f, Y = 20f, Rotation = -30f });
        Add("set_c", 64, 64, 32f, 64f);

        var pageCount = (drawings.Count + ItemsPerPage - 1) / ItemsPerPage;
        var variants = new List<ToonAtlasVariant>();
        foreach (var s in scales)
        {
            var cell = ToonAtlasScalePolicy.ScaledSize(64, s) + 4;
            var pages = new List<ToonAtlasPage>();
            for (var p = 0; p < pageCount; p++)
                pages.Add(new ToonAtlasPage { File = ToonAtlasNaming.PageFileName(context, s, p), Width = ItemsPerPage * cell, Height = cell });
            variants.Add(new ToonAtlasVariant { Scale = s, Pages = pages });
        }

        string[] coin = [.. Enumerable.Range(0, 8).Select(i => $"coin_0{i}")];
        string[] glint = [.. Enumerable.Range(0, 8).Select(i => $"glint_0{i}")];
        return new ToonAtlasDocument
        {
            Context = context,
            Variants = variants,
            Drawings = drawings,
            Clips =
            [
                new ToonAtlasClip { Id = "coin_spin", Fps = 12, Loop = ToonLoopMode.Loop, Cadence = ToonClipCadence.Effect, Frames = coin },
                new ToonAtlasClip { Id = "coin_once", Fps = 12, Loop = ToonLoopMode.Once, Cadence = ToonClipCadence.Effect, Frames = coin },
                new ToonAtlasClip { Id = "coin_pingpong", Fps = 12, Loop = ToonLoopMode.PingPong, Cadence = ToonClipCadence.Effect, Frames = coin },
                new ToonAtlasClip { Id = "glint_burst", Fps = 24, Loop = ToonLoopMode.Once, Cadence = ToonClipCadence.Effect, Frames = glint },
                new ToonAtlasClip { Id = "hero_run", Fps = 24, Loop = ToonLoopMode.Loop, Cadence = ToonClipCadence.Character, Frames = coin },
                new ToonAtlasClip { Id = "pose_set", Fps = 0, Loop = ToonLoopMode.Loop, Cadence = ToonClipCadence.Character, Frames = ["set_a", "set_b", "set_c"] },
            ],
        };
    }

    public static long VariantBytes(ToonAtlasDocument doc, float scale) =>
        doc.TryGetVariant(scale, out var v) ? v.TotalBytes() : -1L;

    public static ToonRenderProfile Profile(ToonRenderTier tier) => ToonRenderProfiles.ForTier(tier);

    public static ToonAtlasLibrary NewLibrary(TA02Workspace ws, TA02FakePageSource fake) => new(ws.Directory, fake);

    /// <summary>Carrega o contexto padrão no tier dado (escala de render = máxima do tier) e devolve o atlas.</summary>
    public static ToonAtlas LoadAtlas(ToonAtlasLibrary lib, ToonRenderTier tier, string context = Context)
    {
        var profile = Profile(tier);
        var result = lib.Load(context, profile, profile.MaxRenderScale);
        Assert.True(result.IsLoaded, result.Reason);
        Assert.True(lib.TryGetAtlas(context, out var atlas));
        return atlas;
    }
}

/// <summary>
/// Pacote TA-02, camada de runtime: leitura de regiões, escolha de variante por tier/orçamento, ciclo de vida sem vazamento,
/// arte de substituição, matemática de desenho/espelho, flipbook (0 B/quadro) e sockets — tudo sem janela OpenGL.
/// </summary>
public sealed class StageTA02ToonAtlasRuntimeTests
{
    private static readonly Vector2 Origin2 = new(100f, 50f);

    // ───────────────────────────── Leitura de regiões ─────────────────────────────

    [Fact]
    public void AtlasKit_SyntheticDocumentIsValidPacked()
    {
        var doc = TA02AtlasKit.MakeDocument();
        Assert.Empty(ToonAtlasDocumentValidator.Validate(doc, ToonAtlasStage.Packed));
    }

    [Fact]
    public void AtlasLayout_ReadsRegionsSocketsAndClipsFromSyntheticDocument()
    {
        var doc = TA02AtlasKit.MakeDocument();
        Assert.True(ToonAtlasLayout.TryBuild(doc, 2f, out var layout, out var error), error);
        Assert.NotNull(layout);

        Assert.Equal(19, layout.Regions.Length);
        Assert.Equal(2f, layout.Scale);
        Assert.Equal(3, layout.Pages.Count);

        // coin_03 (índice 3): célula 132 px a 2×; o retângulo interno vem do documento, na escala 2.
        Assert.True(layout.RegionByName.TryGetValue("coin_03", out var coin3));
        Assert.Equal(3, coin3);
        var region = layout.Regions[coin3];
        Assert.True(doc.TryGetRect("coin_03", 2f, out var rect));
        Assert.Equal(new ToonRegionData(0, rect.X, rect.Y, 128, 128, 64, 64, 24, 48, region.SocketStart, 1), region);
        Assert.Equal((3 * 132) + 2, rect.X);

        // glint_00 vai para a segunda página (índice 8).
        Assert.True(layout.RegionByName.TryGetValue("glint_00", out var glint0));
        Assert.Equal(1, layout.Regions[glint0].Page);
        Assert.Equal(96f, layout.Regions[glint0].SrcWidth);
        Assert.Equal(48f, layout.Regions[glint0].LogicalWidth);

        // Sockets: "glint" nas 8 moedas (mesmo slot), "mouth" só em set_b.
        Assert.Equal(2, layout.SocketSlots.Count);
        var glintSlot = layout.SocketSlots["glint"];
        var mouthSlot = layout.SocketSlots["mouth"];
        Assert.NotEqual(glintSlot, mouthSlot);
        Assert.Equal(9, layout.Sockets.Length);
        Assert.Equal(new ToonSocketData(glintSlot, 20.5f, 14f, 15f), layout.Sockets[region.SocketStart]);
        Assert.True(layout.RegionByName.TryGetValue("set_b", out var setB));
        Assert.Equal(new ToonSocketData(mouthSlot, 30f, 20f, -30f), layout.Sockets[layout.Regions[setB].SocketStart]);

        Assert.Equal(6, layout.Clips.Length);
        var spin = layout.Clips[0];
        Assert.Equal("coin_spin", spin.Id);
        Assert.Equal(Enumerable.Range(0, 8).ToArray(), spin.Regions);
    }

    [Fact]
    public void AtlasLayout_RejectsMissingVariantRectPageOrFrame()
    {
        var doc = TA02AtlasKit.MakeDocument(scales: [1f]);
        Assert.False(ToonAtlasLayout.TryBuild(doc, 2f, out var none, out var error));
        Assert.Null(none);
        Assert.Contains("variante", error, StringComparison.Ordinal);

        var wrongPage = doc with
        {
            Drawings = [doc.Drawings[0] with { Rects = [doc.Drawings[0].Rects[0] with { Page = 9 }] }, .. doc.Drawings.Skip(1)],
        };
        Assert.False(ToonAtlasLayout.TryBuild(wrongPage, 1f, out _, out error));
        Assert.Contains("página", error, StringComparison.Ordinal);

        var outside = doc with
        {
            Drawings = [doc.Drawings[0] with { Rects = [doc.Drawings[0].Rects[0] with { X = 100000 }] }, .. doc.Drawings.Skip(1)],
        };
        Assert.False(ToonAtlasLayout.TryBuild(outside, 1f, out _, out _));

        var ghostFrame = doc with { Clips = [new ToonAtlasClip { Id = "x", Fps = 12, Frames = ["nao_existe"] }] };
        Assert.False(ToonAtlasLayout.TryBuild(ghostFrame, 1f, out _, out error));
        Assert.Contains("inexistente", error, StringComparison.Ordinal);

        var noRect = doc with { Drawings = [doc.Drawings[0] with { Rects = [] }, .. doc.Drawings.Skip(1)] };
        Assert.False(ToonAtlasLayout.TryBuild(noRect, 1f, out _, out _));
    }

    [Fact]
    public void ToonAtlas_ExposesRegionClipAndSocketQueries()
    {
        using var ws = new TA02Workspace();
        ws.Write(TA02AtlasKit.MakeDocument());
        var fake = new TA02FakePageSource();
        using var lib = TA02AtlasKit.NewLibrary(ws, fake);
        var atlas = TA02AtlasKit.LoadAtlas(lib, ToonRenderTier.Rich);

        Assert.Equal("toon_lab", atlas.Context);
        Assert.Equal(2f, atlas.Scale);
        Assert.Equal(19, atlas.RegionCount);
        Assert.Equal(3, atlas.PageCount);
        Assert.Equal(6, atlas.ClipCount);
        Assert.False(atlas.HasGpuTextures); // sem janela: só contabilidade
        Assert.Equal(TA02AtlasKit.VariantBytes(TA02AtlasKit.MakeDocument(), 2f), atlas.ResidentBytes);

        Assert.True(atlas.TryGetRegion("set_b", out var setB));
        Assert.Equal("set_b", atlas.RegionId(setB));
        Assert.Equal(new Vector2(64f, 64f), atlas.GetLogicalSize(setB));
        Assert.Equal(new Vector2(32f, 64f), atlas.GetPivot(setB));
        Assert.Equal(128f, atlas.GetSourceRect(setB).Width);
        Assert.Equal(2, atlas.GetPage(setB));
        Assert.False(atlas.TryGetRegion("nao_existe", out var missing));
        Assert.Equal(-1, missing);
        Assert.False(atlas.TryGetRegion(null!, out _));

        Assert.True(atlas.TryGetClip("coin_spin", out var clip));
        Assert.Equal(8, clip.FrameCount);
        Assert.Equal(12, clip.Fps);
        Assert.Equal(ToonLoopMode.Loop, clip.Loop);
        Assert.Equal(ToonClipCadence.Effect, clip.Cadence);
        Assert.False(clip.IsIndexed);
        Assert.Equal(8f / 12f, clip.Duration, 5);
        Assert.False(atlas.TryGetClip("nao_existe", out _));

        Assert.True(atlas.TryGetClip("pose_set", out var set));
        Assert.True(set.IsIndexed);
        Assert.Equal(0f, set.Duration);

        Assert.True(atlas.SocketSlot("glint") >= 0);
        Assert.True(atlas.SocketSlot("mouth") >= 0);
        Assert.Equal(-1, atlas.SocketSlot("hand_r"));
        Assert.Equal(-1, atlas.SocketSlot(null!));

        // Índice fora do intervalo: sprite de substituição, sem exceção.
        Assert.True(atlas.Sprite(-1).IsPlaceholder);
        Assert.True(atlas.Sprite(9999).IsPlaceholder);
        Assert.Equal(string.Empty, atlas.RegionId(9999));
        Assert.Equal(Vector2.Zero, atlas.GetLogicalSize(-3));
    }

    // ───────────────────────────── Escolha de variante por tier e orçamento ─────────────────────────────

    [Theory]
    [InlineData(ToonRenderTier.Essential, 1f, 1f)]
    [InlineData(ToonRenderTier.Essential, 3f, 1f)]
    [InlineData(ToonRenderTier.Standard, 1f, 1f)]
    [InlineData(ToonRenderTier.Standard, 1.5f, 1.5f)]
    [InlineData(ToonRenderTier.Standard, 3f, 1.5f)]
    [InlineData(ToonRenderTier.Rich, 1.25f, 1.5f)]
    [InlineData(ToonRenderTier.Rich, 2f, 2f)]
    [InlineData(ToonRenderTier.Rich, 3f, 2f)]
    [InlineData(ToonRenderTier.Showcase, 1.25f, 1.5f)]
    [InlineData(ToonRenderTier.Showcase, 2f, 2f)]
    [InlineData(ToonRenderTier.Showcase, 3f, 3f)]
    [InlineData(ToonRenderTier.Showcase, float.NaN, 1f)]
    public void Library_Load_ChoosesVariantPerTierAndRenderScale(ToonRenderTier tier, float renderScale, float expectedScale)
    {
        using var ws = new TA02Workspace();
        var doc = TA02AtlasKit.MakeDocument();
        ws.Write(doc);
        var fake = new TA02FakePageSource();
        using var lib = TA02AtlasKit.NewLibrary(ws, fake);

        var result = lib.Load(TA02AtlasKit.Context, TA02AtlasKit.Profile(tier), renderScale);

        Assert.Equal(ToonAtlasLoadStatus.Loaded, result.Status);
        Assert.True(result.IsLoaded);
        Assert.Equal(expectedScale, result.Scale);
        Assert.Equal(expectedScale, result.WantedScale);
        Assert.Equal(TA02AtlasKit.VariantBytes(doc, expectedScale), result.Bytes);
        Assert.Equal(string.Empty, result.Reason);
        Assert.True(lib.TryGetAtlas(TA02AtlasKit.Context, out var atlas));
        Assert.Equal(expectedScale, atlas.Scale);
        Assert.Equal(3, fake.Loads);
        Assert.Equal(3, lib.LoadedPageCount);
        Assert.Equal(1, lib.LoadedContextCount);
        Assert.Equal(result.Bytes, lib.ResidentBytes);
        Assert.All(fake.LoadedPaths, p => Assert.Contains($"@{ToonAtlasNaming.ScaleText(expectedScale)}x_", p, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(new[] { 1f, 2f }, ToonRenderTier.Standard, 1f)] // 2× passa do limite 1,5× do tier: cai para 1×
    [InlineData(new[] { 1f, 1.5f }, ToonRenderTier.Showcase, 1.5f)] // nenhuma alcança 3×: a maior
    [InlineData(new[] { 1f, 2f }, ToonRenderTier.Rich, 2f)]
    public void Library_Load_HandlesPartialVariantSets(float[] scales, ToonRenderTier tier, float expectedScale)
    {
        using var ws = new TA02Workspace();
        ws.Write(TA02AtlasKit.MakeDocument(scales: scales));
        var fake = new TA02FakePageSource();
        using var lib = TA02AtlasKit.NewLibrary(ws, fake);

        var profile = TA02AtlasKit.Profile(tier);
        var result = lib.Load(TA02AtlasKit.Context, profile, profile.MaxRenderScale);

        Assert.True(result.IsLoaded, result.Reason);
        Assert.Equal(expectedScale, result.Scale);
        Assert.Equal(ToonAtlasLoadStatus.Loaded, result.Status);
    }

    [Fact]
    public void Library_Load_FallsBackToSmallerVariantWhenBudgetIsTight()
    {
        using var ws = new TA02Workspace();
        var doc = TA02AtlasKit.MakeDocument();
        ws.Write(doc);
        var fake = new TA02FakePageSource();
        using var lib = TA02AtlasKit.NewLibrary(ws, fake);

        // Vitrine pede 3× (3,52 MB) mas o orçamento é de 2 MB: cai para 2× (1,6 MB).
        var tight = TA02AtlasKit.Profile(ToonRenderTier.Showcase) with { TextureBudgetMb = 2 };
        var result = lib.Load(TA02AtlasKit.Context, tight, 3f);

        Assert.Equal(ToonAtlasLoadStatus.FellBackToSmallerVariant, result.Status);
        Assert.True(result.IsLoaded);
        Assert.Equal(2f, result.Scale);
        Assert.Equal(3f, result.WantedScale);
        Assert.Contains("3x", result.Reason, StringComparison.Ordinal);
        Assert.True(lib.ResidentBytes <= lib.BudgetBytes);
        Assert.Equal(2L * 1024 * 1024, lib.BudgetBytes);
        Assert.Equal(TA02AtlasKit.VariantBytes(doc, 2f), lib.ResidentBytes);
    }

    [Fact]
    public void Library_Load_ReportsOverBudgetAndLoadsNothing()
    {
        using var ws = new TA02Workspace();
        ws.Write(TA02AtlasKit.MakeDocument());
        var fake = new TA02FakePageSource();
        var logs = new List<string>();
        using var lib = TA02AtlasKit.NewLibrary(ws, fake);
        lib.Log = logs.Add;

        var none = TA02AtlasKit.Profile(ToonRenderTier.Standard) with { TextureBudgetMb = 0 };
        var result = lib.Load(TA02AtlasKit.Context, none, 1.5f);

        Assert.Equal(ToonAtlasLoadStatus.OverBudget, result.Status);
        Assert.False(result.IsLoaded);
        Assert.Equal(0f, result.Scale);
        Assert.Equal(0, fake.Attempts);
        Assert.Equal(0L, lib.ResidentBytes);
        Assert.False(lib.TryGetAtlas(TA02AtlasKit.Context, out _));
        Assert.Single(logs);

        // Repetir o pedido não repete o registro (uma vez por causa).
        lib.Load(TA02AtlasKit.Context, none, 1.5f);
        Assert.Single(logs);
    }

    [Fact]
    public void Library_Reload_OverBudgetUnloadsTheResidentVariant()
    {
        using var ws = new TA02Workspace();
        ws.Write(TA02AtlasKit.MakeDocument());
        var fake = new TA02FakePageSource();
        using var lib = TA02AtlasKit.NewLibrary(ws, fake);

        var atlas = TA02AtlasKit.LoadAtlas(lib, ToonRenderTier.Showcase);
        var sprite = atlas.Sprite(0);
        Assert.True(sprite.IsAlive);
        Assert.True(lib.ResidentBytes > 0);

        // Orçamento menor que qualquer variante: o contexto residente não pode continuar acima do teto.
        var none = TA02AtlasKit.Profile(ToonRenderTier.Showcase) with { TextureBudgetMb = 0 };
        var result = lib.Load(TA02AtlasKit.Context, none, 3f);

        Assert.Equal(ToonAtlasLoadStatus.OverBudget, result.Status);
        Assert.False(result.IsLoaded);
        Assert.Equal(0f, result.Scale);
        Assert.Equal(0L, result.Bytes);
        Assert.True(lib.ResidentBytes <= lib.BudgetBytes);
        Assert.Equal(0L, lib.ResidentBytes);
        Assert.False(lib.TryGetAtlas(TA02AtlasKit.Context, out _)); // o estado bate com o resultado
        Assert.True(atlas.IsDisposed);
        Assert.False(sprite.IsAlive);
        Assert.True(lib.Sprite(TA02AtlasKit.Context, "coin_00").IsPlaceholder);
        Assert.Equal(0, fake.LiveCount);
        Assert.Equal(fake.Loads, fake.Unloads);
        Assert.Equal(0, fake.DoubleUnloads);

        // Com folga de novo, o contexto volta a carregar normalmente.
        Assert.True(lib.Load(TA02AtlasKit.Context, TA02AtlasKit.Profile(ToonRenderTier.Standard), 1.5f).IsLoaded);
    }

    [Fact]
    public void Library_Reload_OverBudgetBecauseOfOtherContextsOnlyDropsThatContext()
    {
        using var ws = new TA02Workspace();
        ws.Write(TA02AtlasKit.MakeDocument("ctx_a"));
        ws.Write(TA02AtlasKit.MakeDocument("ctx_b"));
        var fake = new TA02FakePageSource();
        using var lib = TA02AtlasKit.NewLibrary(ws, fake);

        var roomy = TA02AtlasKit.Profile(ToonRenderTier.Rich) with { TextureBudgetMb = 4 };
        Assert.Equal(2f, lib.Load("ctx_a", roomy, 2f).Scale);
        Assert.Equal(2f, lib.Load("ctx_b", roomy, 2f).Scale);

        // ctx_b (1,6 MB) já ocupa mais que o orçamento de 1 MB: nem a menor variante de ctx_a (0,42 MB) cabe ao lado dele.
        var tight = roomy with { TextureBudgetMb = 1 };
        var result = lib.Load("ctx_a", tight, 2f);

        Assert.Equal(ToonAtlasLoadStatus.OverBudget, result.Status);
        Assert.False(lib.TryGetAtlas("ctx_a", out _));
        Assert.True(lib.TryGetAtlas("ctx_b", out var other)); // esta chamada não mexe nos outros contextos
        Assert.False(other.IsDisposed);
        Assert.Equal(1, lib.LoadedContextCount);
        Assert.Equal(3, fake.LiveCount);

        lib.UnloadAll();
        Assert.Equal(fake.Loads, fake.Unloads);
        Assert.Equal(0, fake.DoubleUnloads);
    }

    [Fact]
    public void Library_Reload_UnderTightBudgetDoesNotCountTheContextAgainstItself()
    {
        using var ws = new TA02Workspace();
        var doc = TA02AtlasKit.MakeDocument();
        ws.Write(doc);
        var fake = new TA02FakePageSource();
        using var lib = TA02AtlasKit.NewLibrary(ws, fake);

        // 2 MB cabem uma variante 2× (1,6 MB) mas não duas cópias dela (3,2 MB): a cópia antiga não conta contra a nova.
        var profile = TA02AtlasKit.Profile(ToonRenderTier.Rich) with { TextureBudgetMb = 2 };
        var bytes2 = TA02AtlasKit.VariantBytes(doc, 2f);
        var bytes15 = TA02AtlasKit.VariantBytes(doc, 1.5f);
        Assert.True(bytes2 <= 2L * 1024 * 1024);
        Assert.True(bytes2 * 2 > 2L * 1024 * 1024);

        var first = lib.Load(TA02AtlasKit.Context, profile, 2f);
        Assert.Equal(ToonAtlasLoadStatus.Loaded, first.Status);
        Assert.Equal(2f, first.Scale);
        Assert.Equal(3, fake.Loads);
        Assert.True(lib.TryGetAtlas(TA02AtlasKit.Context, out var atlas));

        // Pedir de novo a mesma variante: continua Loaded em 2× (sem queda espúria) e sem nenhuma carga extra.
        var again = lib.Load(TA02AtlasKit.Context, profile, 2f);
        Assert.Equal(ToonAtlasLoadStatus.Loaded, again.Status);
        Assert.Equal(2f, again.Scale);
        Assert.Equal(3, fake.Loads);
        Assert.True(lib.TryGetAtlas(TA02AtlasKit.Context, out var same));
        Assert.Same(atlas, same);

        // 2× -> 1,5× -> 2× sob o mesmo orçamento: trocas limpas, sem FellBack nem OverBudget.
        var down = lib.Load(TA02AtlasKit.Context, profile, 1.5f);
        Assert.Equal(ToonAtlasLoadStatus.Loaded, down.Status);
        Assert.Equal(1.5f, down.Scale);
        Assert.Equal(bytes15, lib.ResidentBytes);

        var up = lib.Load(TA02AtlasKit.Context, profile, 2f);
        Assert.Equal(ToonAtlasLoadStatus.Loaded, up.Status);
        Assert.Equal(2f, up.Scale);
        Assert.Equal(bytes2, lib.ResidentBytes);
        Assert.True(lib.ResidentBytes <= lib.BudgetBytes);
        Assert.Equal(9, fake.Loads);
        Assert.Equal(6, fake.Unloads);
        Assert.Equal(3, fake.LiveCount);

        lib.UnloadAll();
        Assert.Equal(fake.Loads, fake.Unloads);
        Assert.Equal(0, fake.DoubleUnloads);
    }

    [Fact]
    public void Library_Load_BudgetCountsAllResidentContexts()
    {
        using var ws = new TA02Workspace();
        foreach (var name in new[] { "ctx_a", "ctx_b", "ctx_c", "ctx_d" })
            ws.Write(TA02AtlasKit.MakeDocument(name));
        var fake = new TA02FakePageSource();
        using var lib = TA02AtlasKit.NewLibrary(ws, fake);
        var profile = TA02AtlasKit.Profile(ToonRenderTier.Rich) with { TextureBudgetMb = 3 };

        var a = lib.Load("ctx_a", profile, 2f);
        var b = lib.Load("ctx_b", profile, 2f);
        var c = lib.Load("ctx_c", profile, 2f);
        var d = lib.Load("ctx_d", profile, 2f);

        Assert.Equal((ToonAtlasLoadStatus.Loaded, 2f), (a.Status, a.Scale));
        Assert.Equal((ToonAtlasLoadStatus.FellBackToSmallerVariant, 1.5f), (b.Status, b.Scale));
        Assert.Equal((ToonAtlasLoadStatus.FellBackToSmallerVariant, 1f), (c.Status, c.Scale));
        Assert.Equal(ToonAtlasLoadStatus.OverBudget, d.Status);
        Assert.True(lib.ResidentBytes <= lib.BudgetBytes);
        Assert.Equal(3, lib.LoadedContextCount);

        // Liberar um contexto devolve folga: o quarto passa a caber.
        Assert.True(lib.Unload("ctx_a") > 0);
        Assert.True(lib.Load("ctx_d", profile, 2f).IsLoaded);
        Assert.True(lib.ResidentBytes <= lib.BudgetBytes);
    }

    // ───────────────────────────── Ciclo de vida: sem vazamento ─────────────────────────────

    [Fact]
    public void Library_UnloadAndReload_LeaksNothing()
    {
        using var ws = new TA02Workspace();
        ws.Write(TA02AtlasKit.MakeDocument());
        var fake = new TA02FakePageSource();
        using var lib = TA02AtlasKit.NewLibrary(ws, fake);
        var profile = TA02AtlasKit.Profile(ToonRenderTier.Standard);

        for (var cycle = 0; cycle < 5; cycle++)
        {
            Assert.True(lib.Load(TA02AtlasKit.Context, profile, 1.5f).IsLoaded);
            Assert.Equal(3, fake.LiveCount);
            Assert.True(lib.ResidentBytes > 0);
            var freed = lib.Unload(TA02AtlasKit.Context);
            Assert.True(freed > 0);
            Assert.Equal(0, fake.LiveCount);
            Assert.Equal(0L, lib.ResidentBytes);
            Assert.Equal(0, lib.LoadedPageCount);
        }

        Assert.Equal(15, fake.Loads);
        Assert.Equal(fake.Loads, fake.Unloads);
        Assert.Equal(0, fake.DoubleUnloads);
        Assert.Equal(0L, lib.Unload(TA02AtlasKit.Context)); // já descarregado
        Assert.Equal(0L, lib.Unload("nunca_carregado"));
        Assert.Equal(0L, lib.Unload(null!));

        // UnloadAll devolve os bytes liberados e zera tudo.
        Assert.True(lib.Load(TA02AtlasKit.Context, profile, 1.5f).IsLoaded);
        var resident = lib.ResidentBytes;
        Assert.Equal(resident, lib.UnloadAll());
        Assert.Equal(0L, lib.ResidentBytes);
        Assert.Equal(fake.Loads, fake.Unloads);
        Assert.Equal(0, fake.LiveCount);
        ToonAtlasLibrary.SuggestGcAfterUnload();
    }

    [Fact]
    public void Library_Dispose_IsIdempotentAndUnloadsEverything()
    {
        using var ws = new TA02Workspace();
        ws.Write(TA02AtlasKit.MakeDocument());
        var fake = new TA02FakePageSource();
        var lib = TA02AtlasKit.NewLibrary(ws, fake);
        var atlas = TA02AtlasKit.LoadAtlas(lib, ToonRenderTier.Standard);

        lib.Dispose();
        lib.Dispose();

        Assert.True(atlas.IsDisposed);
        Assert.Equal(0, fake.LiveCount);
        Assert.Equal(fake.Loads, fake.Unloads);
        Assert.Equal(0, fake.DoubleUnloads);
        Assert.Equal(0L, lib.ResidentBytes);

        // Depois de descartada a biblioteca recusa novas cargas e devolve arte de substituição, sem lançar.
        var result = lib.Load(TA02AtlasKit.Context, TA02AtlasKit.Profile(ToonRenderTier.Standard), 1.5f);
        Assert.Equal(ToonAtlasLoadStatus.Invalid, result.Status);
        Assert.True(lib.Sprite(TA02AtlasKit.Context, "coin_00").IsPlaceholder);
    }

    [Fact]
    public void Library_Reload_ChangesVariantWhenTierChangesAndSkipsWhenSame()
    {
        using var ws = new TA02Workspace();
        ws.Write(TA02AtlasKit.MakeDocument());
        var fake = new TA02FakePageSource();
        using var lib = TA02AtlasKit.NewLibrary(ws, fake);

        var showcase = TA02AtlasKit.LoadAtlas(lib, ToonRenderTier.Showcase);
        Assert.Equal(3f, showcase.Scale);
        var staleSprite = showcase.Sprite(0);
        Assert.True(staleSprite.IsAlive);

        var essential = TA02AtlasKit.Profile(ToonRenderTier.Essential);
        var swap = lib.Load(TA02AtlasKit.Context, essential, 1f);
        Assert.Equal(ToonAtlasLoadStatus.Loaded, swap.Status);
        Assert.Equal(1f, swap.Scale);
        Assert.True(showcase.IsDisposed);
        Assert.False(staleSprite.IsAlive);
        Assert.True(lib.TryGetAtlas(TA02AtlasKit.Context, out var small));
        Assert.NotSame(showcase, small);
        Assert.NotEqual(showcase.Generation, small.Generation);
        Assert.Equal(6, fake.Loads);
        Assert.Equal(3, fake.Unloads);
        Assert.Equal(3, fake.LiveCount);

        // Mesma variante de novo: nada é recarregado e o atlas é o mesmo objeto.
        var again = lib.Load(TA02AtlasKit.Context, essential, 1f);
        Assert.Equal(ToonAtlasLoadStatus.Loaded, again.Status);
        Assert.Equal(6, fake.Loads);
        Assert.True(lib.TryGetAtlas(TA02AtlasKit.Context, out var same));
        Assert.Same(small, same);

        lib.UnloadAll();
        Assert.Equal(fake.Loads, fake.Unloads);
    }

    [Fact]
    public void Library_Load_PartialPageFailureRollsBackLoadedPages()
    {
        using var ws = new TA02Workspace();
        ws.Write(TA02AtlasKit.MakeDocument());
        var fake = new TA02FakePageSource { FailWhen = static (_, attempt) => attempt == 3 };
        var logs = new List<string>();
        using var lib = TA02AtlasKit.NewLibrary(ws, fake);
        lib.Log = logs.Add;

        var result = lib.Load(TA02AtlasKit.Context, TA02AtlasKit.Profile(ToonRenderTier.Standard), 1.5f);

        Assert.Equal(ToonAtlasLoadStatus.Invalid, result.Status);
        Assert.Contains("toon_lab@1.5x_2.png", result.Reason, StringComparison.Ordinal);
        Assert.Equal(3, fake.Attempts);
        Assert.Equal(2, fake.Loads);
        Assert.Equal(2, fake.Unloads); // as duas páginas já carregadas foram desfeitas
        Assert.Equal(0, fake.LiveCount);
        Assert.Equal(0L, lib.ResidentBytes);
        Assert.Equal(0, lib.LoadedPageCount);
        Assert.False(lib.TryGetAtlas(TA02AtlasKit.Context, out _));
        Assert.Single(logs);

        // Tentar de novo (agora sem falha) funciona e não vaza.
        fake.FailWhen = null;
        Assert.True(lib.Load(TA02AtlasKit.Context, TA02AtlasKit.Profile(ToonRenderTier.Standard), 1.5f).IsLoaded);
        lib.UnloadAll();
        Assert.Equal(fake.Loads, fake.Unloads);
    }

    [Fact]
    public void Library_Reload_FailureRestoresPreviousVariant()
    {
        using var ws = new TA02Workspace();
        ws.Write(TA02AtlasKit.MakeDocument());
        var fake = new TA02FakePageSource();
        using var lib = TA02AtlasKit.NewLibrary(ws, fake);

        TA02AtlasKit.LoadAtlas(lib, ToonRenderTier.Showcase);
        fake.FailWhen = static (path, _) => path.Contains("@1x_", StringComparison.Ordinal);

        var result = lib.Load(TA02AtlasKit.Context, TA02AtlasKit.Profile(ToonRenderTier.Essential), 1f);

        Assert.Equal(ToonAtlasLoadStatus.Invalid, result.Status);
        Assert.True(lib.TryGetAtlas(TA02AtlasKit.Context, out var restored));
        Assert.Equal(3f, restored.Scale); // a variante anterior foi reposta
        Assert.False(restored.IsDisposed);
        Assert.Equal(3, fake.LiveCount);

        lib.UnloadAll();
        Assert.Equal(fake.Loads, fake.Unloads);
        Assert.Equal(0, fake.LiveCount);
        Assert.Equal(0, fake.DoubleUnloads);
    }

    [Fact]
    public void Library_AtlasDisposedExternally_IsForgottenAndReloadable()
    {
        using var ws = new TA02Workspace();
        ws.Write(TA02AtlasKit.MakeDocument());
        var fake = new TA02FakePageSource();
        using var lib = TA02AtlasKit.NewLibrary(ws, fake);
        var profile = TA02AtlasKit.Profile(ToonRenderTier.Standard);
        var atlas = TA02AtlasKit.LoadAtlas(lib, ToonRenderTier.Standard);

        atlas.Dispose();
        atlas.Dispose();

        Assert.Equal(0L, lib.ResidentBytes);
        Assert.Equal(0L, atlas.ResidentBytes);
        Assert.False(atlas.HasGpuTextures);
        Assert.False(lib.TryGetAtlas(TA02AtlasKit.Context, out _));
        Assert.Equal(3, fake.Unloads); // a segunda chamada de Dispose não descarrega de novo
        Assert.Equal(0, fake.DoubleUnloads);

        Assert.True(lib.Load(TA02AtlasKit.Context, profile, 1.5f).IsLoaded);
        Assert.Equal(6, fake.Loads);
        lib.UnloadAll();
        Assert.Equal(0, fake.DoubleUnloads);
    }

    // ───────────────────────────── Falta de arquivo/arte: placeholder, sem exceção ─────────────────────────────

    [Fact]
    public void Library_MissingContext_ReturnsNotFoundLogsOnceAndSpritesArePlaceholders()
    {
        using var ws = new TA02Workspace();
        var fake = new TA02FakePageSource();
        var logs = new List<string>();
        using var lib = TA02AtlasKit.NewLibrary(ws, fake);
        lib.Log = logs.Add;
        var profile = TA02AtlasKit.Profile(ToonRenderTier.Standard);

        var first = lib.Load("nao_existe", profile, 1.5f);
        var second = lib.Load("nao_existe", profile, 1.5f);

        Assert.Equal(ToonAtlasLoadStatus.NotFound, first.Status);
        Assert.Equal(ToonAtlasLoadStatus.NotFound, second.Status);
        Assert.Single(logs);
        Assert.Equal(0, fake.Attempts);

        for (var i = 0; i < 3; i++)
        {
            var sprite = lib.Sprite("nao_existe", "coin_00", new Vector2(40f, 30f));
            Assert.True(sprite.IsPlaceholder);
            Assert.True(sprite.IsAlive);
            Assert.Equal(new Vector2(40f, 30f), sprite.LogicalSize);
            Assert.Equal(new Vector2(20f, 15f), sprite.Pivot);
            Assert.Null(sprite.Label); // produção: sem rótulo
        }

        Assert.Equal(3, lib.PlaceholderCount);
        Assert.Equal(2, logs.Count); // 1 do Load + 1 (única) da arte ausente
        Assert.True(lib.Sprite(null!, null!).IsPlaceholder);
    }

    [Fact]
    public void Library_MissingDrawing_ReturnsPlaceholderWithOptionalDevLabel()
    {
        using var ws = new TA02Workspace();
        ws.Write(TA02AtlasKit.MakeDocument());
        var fake = new TA02FakePageSource();
        var logs = new List<string>();
        using var lib = TA02AtlasKit.NewLibrary(ws, fake);
        lib.Log = logs.Add;
        TA02AtlasKit.LoadAtlas(lib, ToonRenderTier.Standard);

        var real = lib.Sprite(TA02AtlasKit.Context, "coin_00");
        Assert.False(real.IsPlaceholder);
        Assert.True(real.IsAlive);
        Assert.Equal(new Vector2(64f, 64f), real.LogicalSize);
        Assert.Equal(0, lib.PlaceholderCount);

        var missing = lib.Sprite(TA02AtlasKit.Context, "arte_ausente");
        Assert.True(missing.IsPlaceholder);
        Assert.Equal(ToonPlaceholder.DefaultSize, missing.LogicalSize);
        Assert.Null(missing.Label);

        lib.ShowPlaceholderLabels = true;
        Assert.Equal("arte_ausente", lib.Sprite(TA02AtlasKit.Context, "arte_ausente").Label);

        lib.Sprite(TA02AtlasKit.Context, "arte_ausente");
        Assert.Single(logs); // só a primeira falta é registrada
        Assert.Contains("arte_ausente", logs[0], StringComparison.Ordinal);
        Assert.Equal(3, lib.PlaceholderCount);

        // Um sprite de substituição desenha e calcula sem lançar mesmo sem janela.
        var draw = missing.ComputeDraw(Origin2, 1f, 0f);
        Assert.True(draw.IsVisible);
        Assert.Equal(new Vector2(32f, 32f), draw.Origin);
        missing.Draw(Origin2, 1f, 0f, Color.White);
    }

    [Theory]
    [InlineData("")]
    [InlineData("../evil")]
    [InlineData("..\\evil")]
    [InlineData("C:/evil")]
    [InlineData("Com Espaco")]
    [InlineData("UPPER")]
    public void Library_Load_RejectsUnsafeContextNamesWithoutTouchingDisk(string context)
    {
        using var ws = new TA02Workspace();
        var fake = new TA02FakePageSource();
        using var lib = TA02AtlasKit.NewLibrary(ws, fake);

        var result = lib.Load(context, TA02AtlasKit.Profile(ToonRenderTier.Standard), 1.5f);

        Assert.Equal(ToonAtlasLoadStatus.Invalid, result.Status);
        Assert.Equal(0, fake.Attempts);
    }

    [Fact]
    public void Library_Load_NullContextAndNullProfile()
    {
        using var ws = new TA02Workspace();
        using var lib = TA02AtlasKit.NewLibrary(ws, new TA02FakePageSource());

        Assert.Equal(ToonAtlasLoadStatus.Invalid, lib.Load(null!, TA02AtlasKit.Profile(ToonRenderTier.Standard), 1f).Status);
        Assert.Throws<ArgumentNullException>(() => lib.Load("toon_lab", null!, 1f));
        Assert.Throws<ArgumentNullException>(() => lib.SetProfile(null!));
        Assert.Throws<ArgumentException>(() => MakeLibrary(" "));
    }

    [Theory]
    [InlineData("../evil.png")]
    [InlineData("..\\\\evil.png")]
    [InlineData("C:/evil.png")]
    [InlineData("sub/pagina.png")]
    [InlineData("pagina.txt")]
    public void Library_Load_RejectsPageFileNamesThatEscapeTheDirectory(string pageFile)
    {
        using var ws = new TA02Workspace();
        var json = TA02AtlasKit.MakeDocument(scales: [1f]).ToJson().Replace("toon_lab@1x_0.png", pageFile, StringComparison.Ordinal);
        ws.WriteRaw("toon_lab.atlas.json", json);
        var fake = new TA02FakePageSource();
        using var lib = TA02AtlasKit.NewLibrary(ws, fake);

        var result = lib.Load("toon_lab", TA02AtlasKit.Profile(ToonRenderTier.Essential), 1f);

        Assert.Equal(ToonAtlasLoadStatus.Invalid, result.Status);
        Assert.Equal(0, fake.Attempts);
        Assert.Equal(0L, lib.ResidentBytes);
    }

    [Fact]
    public void Library_Load_RejectsCorruptMismatchedAndInconsistentFiles()
    {
        using var ws = new TA02Workspace();
        var fake = new TA02FakePageSource();
        using var lib = TA02AtlasKit.NewLibrary(ws, fake);
        var profile = TA02AtlasKit.Profile(ToonRenderTier.Standard);

        ws.WriteRaw("quebrado.atlas.json", "{ isto nao e json");
        Assert.Equal(ToonAtlasLoadStatus.Invalid, lib.Load("quebrado", profile, 1.5f).Status);

        ws.WriteRaw("vazio.atlas.json", string.Empty);
        Assert.Equal(ToonAtlasLoadStatus.Invalid, lib.Load("vazio", profile, 1.5f).Status);

        ws.WriteRaw("nulo.atlas.json", "null");
        Assert.Equal(ToonAtlasLoadStatus.Invalid, lib.Load("nulo", profile, 1.5f).Status);

        // O arquivo "outro.atlas.json" declara outro contexto: recusado.
        var other = TA02AtlasKit.MakeDocument("declarado");
        ws.WriteRaw("outro.atlas.json", other.ToJson());
        var mismatch = lib.Load("outro", profile, 1.5f);
        Assert.Equal(ToonAtlasLoadStatus.Invalid, mismatch.Status);
        Assert.Contains("declarado", mismatch.Reason, StringComparison.Ordinal);

        // Retângulo fora da página: o validador reprova e nada é carregado.
        var doc = TA02AtlasKit.MakeDocument("fora");
        var bad = doc with { Drawings = [doc.Drawings[0] with { Rects = [.. doc.Drawings[0].Rects.Select(r => r with { X = 99999 })] }, .. doc.Drawings.Skip(1)] };
        ws.Write(bad);
        Assert.Equal(ToonAtlasLoadStatus.Invalid, lib.Load("fora", profile, 1.5f).Status);

        // Job (sem variantes) não é um atlas empacotado.
        var job = doc with { Context = "job_sem_variantes", Variants = [], Drawings = [.. doc.Drawings.Select(d => d with { Rects = [] })] };
        ws.Write(job);
        Assert.Equal(ToonAtlasLoadStatus.Invalid, lib.Load("job_sem_variantes", profile, 1.5f).Status);

        Assert.Equal(0, fake.Attempts);
        Assert.Equal(0L, lib.ResidentBytes);
    }

    [Fact]
    public void Library_Load_RejectsOversizedAtlasFile()
    {
        using var ws = new TA02Workspace();
        var fake = new TA02FakePageSource();
        using var lib = TA02AtlasKit.NewLibrary(ws, fake);
        var path = Path.Combine(ws.Directory, "gigante.atlas.json");
        using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write))
            stream.SetLength(ToonAtlasLimits.MaxJsonCharacters + 1L);

        var result = lib.Load("gigante", TA02AtlasKit.Profile(ToonRenderTier.Standard), 1.5f);

        Assert.Equal(ToonAtlasLoadStatus.Invalid, result.Status);
        Assert.Equal(0, fake.Attempts);
    }

    [Fact]
    public void Sprites_AfterUnload_DegradeSafely()
    {
        using var ws = new TA02Workspace();
        ws.Write(TA02AtlasKit.MakeDocument());
        var fake = new TA02FakePageSource();
        using var lib = TA02AtlasKit.NewLibrary(ws, fake);
        var atlas = TA02AtlasKit.LoadAtlas(lib, ToonRenderTier.Rich);
        Assert.True(atlas.TryGetClip("coin_spin", out var clip));
        var sprite = lib.Sprite(TA02AtlasKit.Context, "coin_01");
        var player = new FlipbookPlayer(TA02AtlasKit.Profile(ToonRenderTier.Rich));
        player.Play(clip);
        var slot = atlas.SocketSlot("glint");
        Assert.True(SocketRig.TryResolve(atlas, 1, slot, Origin2, Vector2.One, 0f, out _));

        lib.Unload(TA02AtlasKit.Context);

        Assert.False(sprite.IsAlive);
        Assert.False(sprite.IsPlaceholder);
        Assert.False(sprite.IsEmpty);
        Assert.False(clip.IsAlive);
        Assert.False(sprite.ComputeDraw(Origin2, 1f, 0f).IsVisible);
        sprite.Draw(Origin2, 2f, 10f, Color.White); // não lança
        Assert.False(atlas.TryGetPageTexture(0, out _));
        Assert.False(SocketRig.TryResolve(atlas, 1, slot, Origin2, Vector2.One, 0f, out _));
        Assert.False(SocketRig.TryResolve(sprite, slot, Origin2, Vector2.One, 0f, out _));

        player.Update(0.5f); // o reprodutor continua válido
        Assert.False(player.CurrentSprite.IsAlive);
        Assert.False(player.CurrentSprite.ComputeDraw(Origin2, 1f, 0f).IsVisible);

        // Depois de recarregar, um novo pedido volta a funcionar; o sprite antigo continua morto.
        Assert.True(lib.Load(TA02AtlasKit.Context, TA02AtlasKit.Profile(ToonRenderTier.Rich), 2f).IsLoaded);
        Assert.False(sprite.IsAlive);
        Assert.True(lib.Sprite(TA02AtlasKit.Context, "coin_01").IsAlive);
    }

    // ───────────────────────────── Fonte de páginas do Raylib (headless) ─────────────────────────────

    [Fact]
    public void RaylibPageSource_Headless_ValidatesPngHeaderAndSucceedsWithoutGpu()
    {
        Assert.False(Raylib.IsWindowReady());
        using var ws = new TA02Workspace();
        var good = Path.Combine(ws.Directory, "ok.png");
        File.WriteAllBytes(good, PngHeader(256, 128));
        var source = RaylibPageSource.Instance;

        Assert.True(source.TryLoad(good, 256, 128, out var page, out var error), error);
        Assert.False(page.HasGpuTexture);
        Assert.Equal((256, 128), (page.Width, page.Height));
        source.Unload(page); // no-op sem GPU

        Assert.False(source.TryLoad(good, 128, 128, out _, out error)); // tamanho diferente do declarado
        Assert.Contains("difere", error, StringComparison.Ordinal);
        Assert.False(source.TryLoad(Path.Combine(ws.Directory, "falta.png"), 8, 8, out _, out error));

        var junk = Path.Combine(ws.Directory, "lixo.png");
        File.WriteAllBytes(junk, [1, 2, 3, 4]);
        Assert.False(source.TryLoad(junk, 8, 8, out _, out _));

        var huge = Path.Combine(ws.Directory, "enorme.png");
        File.WriteAllBytes(huge, PngHeader(100_000, 10));
        Assert.False(source.TryLoad(huge, 100_000, 10, out _, out _));
        Assert.False(source.TryLoad(string.Empty, 8, 8, out _, out _));
    }

    [Fact]
    public void Library_WithRealPageSource_LoadsHeadlessAndUnloadsToZero()
    {
        using var ws = new TA02Workspace();
        var doc = TA02AtlasKit.MakeDocument(scales: [1f, 2f]);
        ws.Write(doc);
        foreach (var variant in doc.Variants)
        {
            foreach (var page in variant.Pages)
                File.WriteAllBytes(Path.Combine(ws.Directory, page.File), PngHeader(page.Width, page.Height));
        }

        using var lib = new ToonAtlasLibrary(ws.Directory);
        var profile = TA02AtlasKit.Profile(ToonRenderTier.Rich);
        var result = lib.Load(TA02AtlasKit.Context, profile, 2f);

        Assert.Equal(ToonAtlasLoadStatus.Loaded, result.Status);
        Assert.True(lib.TryGetAtlas(TA02AtlasKit.Context, out var atlas));
        Assert.False(atlas.HasGpuTextures);
        Assert.Equal(TA02AtlasKit.VariantBytes(doc, 2f), lib.ResidentBytes);

        // Sem janela o desenho é um no-op seguro.
        lib.Sprite(TA02AtlasKit.Context, "coin_00").Draw(Origin2, 1f, 0f, Color.White);
        lib.Sprite(TA02AtlasKit.Context, "faltando").Draw(Origin2, 1f, 0f, Color.White);

        // PNG com tamanho errado → carga recusada.
        var first = doc.Variants[0].Pages[0];
        File.WriteAllBytes(Path.Combine(ws.Directory, first.File), PngHeader(first.Width + 1, first.Height));
        lib.Unload(TA02AtlasKit.Context);
        var broken = lib.Load(TA02AtlasKit.Context, TA02AtlasKit.Profile(ToonRenderTier.Essential), 1f);
        Assert.Equal(ToonAtlasLoadStatus.Invalid, broken.Status);
        Assert.Equal(0L, lib.ResidentBytes);

        Assert.Equal(0L, lib.UnloadAll());
        Assert.EndsWith(Path.Combine("Assets", "Toon", "atlas"), ToonAtlasLibrary.DefaultDirectory, StringComparison.Ordinal);
    }

    [Fact]
    public void Library_ShippedToonLabAtlas_LoadsWhenPresentInTheBuildOutput()
    {
        // Integração com o atlas de amostra empacotado (copiado por Assets\**\*): precisa existir no build.
        var path = Path.Combine(ToonAtlasLibrary.DefaultDirectory, ToonAtlasNaming.AtlasFileName("toon_lab"));
        Assert.True(File.Exists(path), $"atlas de amostra ausente do build: {path}");

        using var lib = new ToonAtlasLibrary(ToonAtlasLibrary.DefaultDirectory);
        foreach (var tier in Enum.GetValues<ToonRenderTier>())
        {
            var profile = TA02AtlasKit.Profile(tier);
            var result = lib.Load("toon_lab", profile, profile.MaxRenderScale);
            Assert.True(result.IsLoaded, result.Reason);
            Assert.True(lib.TryGetAtlas("toon_lab", out var atlas));
            Assert.True(atlas.TryGetClip("prop_star_coin", out var clip));
            Assert.True(clip.FrameCount >= 1);
            Assert.True(lib.ResidentBytes <= lib.BudgetBytes);
        }

        lib.UnloadAll();
        Assert.Equal(0L, lib.ResidentBytes);
    }

    // ───────────────────────────── Sprite: matemática de desenho e espelho ─────────────────────────────

    [Fact]
    public void ToonSprite_ComputeDraw_UsesRegionLogicalSizeAndPivotTimesScale()
    {
        var atlas = LoadRichAtlas(out var lib, out var ws);
        using (ws)
        using (lib)
        {
            Assert.True(atlas.TryGetRegion("coin_03", out var index));
            var sprite = atlas.Sprite(index);
            Assert.True(sprite.IsAlive);
            Assert.False(sprite.IsPlaceholder);
            Assert.Equal(index, sprite.RegionIndex);
            Assert.Same(atlas, sprite.Atlas);
            Assert.True(atlas.TryGetRegion("coin_03", out _));

            var draw = sprite.ComputeDraw(new Vector2(300f, 200f), 1.5f, 12f);

            Assert.True(draw.IsVisible);
            Assert.Equal(0, draw.Page);
            Assert.Equal(new Rectangle((3 * 132) + 2, 2, 128, 128), draw.Source); // retângulo interno a 2×
            Assert.Equal(new Rectangle(300f, 200f, 96f, 96f), draw.Destination); // 64 × 1,5
            Assert.Equal(new Vector2(36f, 72f), draw.Origin); // pivô (24, 48) × 1,5
            Assert.Equal(12f, draw.RotationDegrees);

            // Escala anisotrópica.
            var wide = sprite.ComputeDraw(new Vector2(10f, 20f), new Vector2(2f, 0.5f), 0f);
            Assert.Equal(new Rectangle(10f, 20f, 128f, 32f), wide.Destination);
            Assert.Equal(new Vector2(48f, 24f), wide.Origin);
        }
    }

    [Fact]
    public void ToonSprite_ComputeDraw_MirrorsAroundThePivot()
    {
        var atlas = LoadRichAtlas(out var lib, out var ws);
        using (ws)
        using (lib)
        {
            Assert.True(atlas.TryGetRegion("coin_00", out var index));
            var sprite = atlas.Sprite(index);
            var normal = sprite.ComputeDraw(new Vector2(100f, 100f), new Vector2(2f, 3f), 0f);
            var mirrorX = sprite.ComputeDraw(new Vector2(100f, 100f), new Vector2(-2f, 3f), 0f);
            var mirrorY = sprite.ComputeDraw(new Vector2(100f, 100f), new Vector2(2f, -3f), 0f);
            var both = sprite.ComputeDraw(new Vector2(100f, 100f), new Vector2(-2f, -3f), 0f);

            // O destino não muda de tamanho (|escala|) e o pivô continua caindo na posição pedida.
            Assert.Equal(normal.Destination, mirrorX.Destination);
            Assert.Equal(normal.Destination, both.Destination);
            Assert.Equal(new Vector2(48f, 144f), normal.Origin); // (24, 48) × (2, 3)

            // Espelho em X: fonte com largura negativa; pivô refletido (64 − 24 = 40) × 2.
            Assert.Equal(-normal.Source.Width, mirrorX.Source.Width);
            Assert.Equal(normal.Source.Height, mirrorX.Source.Height);
            Assert.Equal(new Vector2(80f, 144f), mirrorX.Origin);

            // Espelho em Y: altura negativa; pivô refletido (64 − 48 = 16) × 3.
            Assert.Equal(normal.Source.Width, mirrorY.Source.Width);
            Assert.Equal(-normal.Source.Height, mirrorY.Source.Height);
            Assert.Equal(new Vector2(48f, 48f), mirrorY.Origin);

            Assert.Equal(new Vector2(80f, 48f), both.Origin);
            Assert.True(both.Source.Width < 0f && both.Source.Height < 0f);
            Assert.Equal(normal.Source.X, mirrorX.Source.X);
            Assert.Equal(normal.Source.Y, mirrorY.Source.Y);
        }
    }

    [Theory]
    [InlineData(float.NaN, 1f)]
    [InlineData(1f, float.PositiveInfinity)]
    [InlineData(0f, 1f)]
    [InlineData(1f, 0f)]
    public void ToonSprite_ComputeDraw_InvalidScaleDrawsNothing(float sx, float sy)
    {
        var sprite = ToonSprite.Placeholder(new Vector2(32f, 32f));
        Assert.False(sprite.ComputeDraw(Origin2, new Vector2(sx, sy), 0f).IsVisible);
        Assert.False(sprite.ComputeDraw(new Vector2(float.NaN, 0f), 1f, 0f).IsVisible);
        Assert.False(default(ToonSprite).ComputeDraw(Origin2, 1f, 0f).IsVisible);
        Assert.True(default(ToonSprite).IsEmpty);
        Assert.False(default(ToonSprite).IsAlive);
        default(ToonSprite).Draw(Origin2, 1f, 0f, Color.White); // não lança
        Assert.Equal(Vector2.Zero, default(ToonSprite).LogicalSize);
        Assert.Equal(-1, default(ToonSprite).RegionIndex);
    }

    [Fact]
    public void ToonSprite_ComputeDraw_NonFiniteRotationBecomesZero()
    {
        var draw = ToonSprite.Placeholder(new Vector2(32f, 32f)).ComputeDraw(Origin2, 1f, float.NaN);
        Assert.True(draw.IsVisible);
        Assert.Equal(0f, draw.RotationDegrees);
    }

    [Fact]
    public void ToonSprite_ComputeDraw_SquashStretchKeepsAreaAndSignOfScale()
    {
        var sprite = ToonSprite.Placeholder(new Vector2(40f, 40f));
        var pivot = new Vector2(10f, 10f);

        var stretched = sprite.ComputeDraw(pivot, 1f, 0f, 0.4f);
        var expected = CartoonMotion.SquashStretch(0.4f);
        Assert.Equal(40f * expected.X, stretched.Destination.Width, 3);
        Assert.Equal(40f * expected.Y, stretched.Destination.Height, 3);
        Assert.Equal(40f * 40f, stretched.Destination.Width * stretched.Destination.Height, 1); // área constante
        Assert.True(stretched.Destination.Height > stretched.Destination.Width);

        var squashed = sprite.ComputeDraw(pivot, 1f, 0f, -0.3f);
        Assert.True(squashed.Destination.Height < squashed.Destination.Width);

        var mirrored = sprite.ComputeDraw(pivot, -1f, 0f, 0.4f);
        Assert.Equal(stretched.Destination, mirrored.Destination);
        Assert.Equal(sprite.ComputeDraw(pivot, 1f, 0f, 0f), sprite.ComputeDraw(pivot, 1f, 0f));

        // Valor não finito de stretch é neutro.
        Assert.Equal(sprite.ComputeDraw(pivot, 1f, 0f), sprite.ComputeDraw(pivot, 1f, 0f, float.NaN));
    }

    [Fact]
    public void ToonSpriteDraw_Compute_IsPureAndDeterministic()
    {
        var src = new Rectangle(10f, 20f, 30f, 40f);
        var a = ToonSpriteDraw.Compute(2, src, new Vector2(15f, 20f), new Vector2(5f, 8f), new Vector2(50f, 60f), new Vector2(2f, 3f), 33f);
        var b = ToonSpriteDraw.Compute(2, src, new Vector2(15f, 20f), new Vector2(5f, 8f), new Vector2(50f, 60f), new Vector2(2f, 3f), 33f);
        Assert.Equal(a, b);
        Assert.Equal(2, a.Page);
        Assert.Equal(new Rectangle(50f, 60f, 30f, 60f), a.Destination);
        Assert.Equal(new Vector2(10f, 24f), a.Origin);
        Assert.Equal(src, a.Source);
        Assert.False(ToonSpriteDraw.Compute(0, src, new Vector2(0f, 20f), Vector2.Zero, Vector2.Zero, Vector2.One, 0f).IsVisible);
        Assert.False(ToonSpriteDraw.None.IsVisible);
    }

    // ───────────────────────────── Sockets ─────────────────────────────

    [Theory]
    [InlineData(1f, 1f, 0f)]
    [InlineData(2f, 2f, 0f)]
    [InlineData(2f, 0.5f, 25f)]
    [InlineData(1.5f, 1.5f, 90f)]
    [InlineData(-1f, 1f, 0f)]
    [InlineData(-2f, 1f, 33f)]
    [InlineData(1f, -1.5f, 0f)]
    [InlineData(1f, -1.5f, 120f)]
    [InlineData(-1f, -1f, 45f)]
    [InlineData(-0.5f, -2f, 270f)]
    public void SocketRig_MatchesTheSpriteDrawTransformIncludingMirror(float sx, float sy, float rotation)
    {
        var atlas = LoadRichAtlas(out var lib, out var ws);
        using (ws)
        using (lib)
        {
            Assert.True(atlas.TryGetRegion("coin_02", out var index));
            var sprite = atlas.Sprite(index);
            var pivotWorld = new Vector2(400f, 300f);
            var scale = new Vector2(sx, sy);
            var draw = sprite.ComputeDraw(pivotWorld, scale, rotation);
            var slot = atlas.SocketSlot("glint");

            Assert.True(SocketRig.TryResolve(atlas, index, slot, pivotWorld, scale, rotation, out var pose));

            // Verdade independente: o ponto do socket dentro do retângulo de destino, relativo à origem, girado em torno do pivô.
            var socketLogical = new Vector2(20.5f, 14f);
            var logical = new Vector2(64f, 64f);
            var inDest = new Vector2(
                (sx < 0f ? logical.X - socketLogical.X : socketLogical.X) * MathF.Abs(sx),
                (sy < 0f ? logical.Y - socketLogical.Y : socketLogical.Y) * MathF.Abs(sy));
            var offset = inDest - draw.Origin;
            var rad = rotation * MathF.PI / 180f;
            var expected = pivotWorld + new Vector2(
                (offset.X * MathF.Cos(rad)) - (offset.Y * MathF.Sin(rad)),
                (offset.X * MathF.Sin(rad)) + (offset.Y * MathF.Cos(rad)));

            Assert.Equal(expected.X, pose.Position.X, 2);
            Assert.Equal(expected.Y, pose.Position.Y, 2);

            // A rotação do socket segue o espelhamento (θ → 180−θ em X; −θ em Y; θ+180 nos dois).
            var socketRotation = 15f;
            var mirrored = sx < 0f ? (sy < 0f ? socketRotation + 180f : 180f - socketRotation) : (sy < 0f ? -socketRotation : socketRotation);
            Assert.Equal(rotation + mirrored, pose.RotationDegrees, 3);

            // As três formas de chamada concordam.
            Assert.True(SocketRig.TryResolve(sprite, slot, pivotWorld, scale, rotation, out var viaSprite));
            Assert.True(SocketRig.TryResolve(atlas, index, "glint", pivotWorld, scale, rotation, out var viaName));
            Assert.Equal(pose, viaSprite);
            Assert.Equal(pose, viaName);
        }
    }

    [Fact]
    public void SocketRig_FailsSilentlyForMissingSocketRegionOrAtlas()
    {
        var atlas = LoadRichAtlas(out var lib, out var ws);
        using (ws)
        using (lib)
        {
            Assert.True(atlas.TryGetRegion("glint_00", out var noSocket));
            Assert.True(atlas.TryGetRegion("set_b", out var setB));
            Assert.True(atlas.TryGetRegion("coin_00", out var coin));
            var glint = atlas.SocketSlot("glint");
            var mouth = atlas.SocketSlot("mouth");

            Assert.False(SocketRig.TryResolve(atlas, noSocket, glint, Origin2, Vector2.One, 0f, out var pose));
            Assert.Equal(default, pose);
            Assert.False(SocketRig.TryResolve(atlas, coin, mouth, Origin2, Vector2.One, 0f, out _)); // slot existe no atlas, mas não nesse desenho
            Assert.True(SocketRig.TryResolve(atlas, setB, mouth, Origin2, Vector2.One, 0f, out _));
            Assert.False(SocketRig.TryResolve(atlas, coin, -1, Origin2, Vector2.One, 0f, out _));
            Assert.False(SocketRig.TryResolve(atlas, 9999, glint, Origin2, Vector2.One, 0f, out _));
            Assert.False(SocketRig.TryResolve(atlas, -5, glint, Origin2, Vector2.One, 0f, out _));
            Assert.False(SocketRig.TryResolve(null!, 0, glint, Origin2, Vector2.One, 0f, out _));
            Assert.False(SocketRig.TryResolve(null!, 0, "glint", Origin2, Vector2.One, 0f, out _));
            Assert.False(SocketRig.TryResolve(atlas, coin, "inexistente", Origin2, Vector2.One, 0f, out _));
            Assert.False(SocketRig.TryResolve(ToonSprite.Placeholder(default), glint, Origin2, Vector2.One, 0f, out _));

            // Valores não finitos: o socket cai no próprio pivô (nunca NaN).
            Assert.True(SocketRig.TryResolve(atlas, coin, glint, Origin2, new Vector2(float.NaN, 1f), 0f, out var safe));
            Assert.Equal(Origin2, safe.Position);
        }
    }

    // ───────────────────────────── FlipbookPlayer ─────────────────────────────

    [Fact]
    public void FlipbookPlayer_Loop_AdvancesOneDrawingPerStepAndWraps()
    {
        var atlas = LoadRichAtlas(out var lib, out var ws);
        using (ws)
        using (lib)
        {
            Assert.True(atlas.TryGetClip("coin_spin", out var clip));
            var player = new FlipbookPlayer(TA02AtlasKit.Profile(ToonRenderTier.Rich));
            Assert.Null(player.Clip);
            player.Play(clip, 0.5f / 12f); // centro do primeiro passo

            Assert.Equal(12, player.EffectiveFps);
            Assert.Equal(0, player.FrameIndex);
            Assert.Equal(clip.RegionAt(0), player.RegionIndex);
            Assert.False(player.IsFinished);

            for (var k = 1; k <= 20; k++)
            {
                player.Update(1f / 12f);
                Assert.Equal(k % 8, player.FrameIndex);
                Assert.Equal(clip.RegionAt(k % 8), player.RegionIndex);
                Assert.Equal(atlas.RegionId(player.RegionIndex), $"coin_0{k % 8}");
                Assert.False(player.IsFinished);
            }

            Assert.True(player.CurrentSprite.IsAlive);
            Assert.Equal(player.RegionIndex, player.CurrentSprite.RegionIndex);
        }
    }

    [Fact]
    public void FlipbookPlayer_Once_HoldsTheLastDrawingAndFinishes()
    {
        var atlas = LoadRichAtlas(out var lib, out var ws);
        using (ws)
        using (lib)
        {
            Assert.True(atlas.TryGetClip("coin_once", out var clip));
            var player = new FlipbookPlayer(TA02AtlasKit.Profile(ToonRenderTier.Rich));
            player.Play(clip, 0.5f / 12f);

            for (var k = 1; k <= 14; k++)
            {
                player.Update(1f / 12f);
                Assert.Equal(Math.Min(k, 7), player.FrameIndex);
                // Só termina depois que o último desenho (índice 7) cumpriu seu passo inteiro.
                Assert.Equal(k >= 8, player.IsFinished);
            }

            player.Play(clip); // reiniciar zera o estado de término
            Assert.False(player.IsFinished);
            Assert.Equal(0, player.FrameIndex);
            Assert.Equal(0f, player.Time);
        }
    }

    [Fact]
    public void FlipbookPlayer_PingPong_GoesThereAndBackWithoutRepeatingTheEnds()
    {
        var atlas = LoadRichAtlas(out var lib, out var ws);
        using (ws)
        using (lib)
        {
            Assert.True(atlas.TryGetClip("coin_pingpong", out var clip));
            var player = new FlipbookPlayer(TA02AtlasKit.Profile(ToonRenderTier.Rich));
            player.Play(clip, 0.5f / 12f);

            int[] expected = [0, 1, 2, 3, 4, 5, 6, 7, 6, 5, 4, 3, 2, 1, 0, 1, 2, 3];
            var seen = new List<int> { player.FrameIndex };
            for (var k = 1; k < expected.Length; k++)
            {
                player.Update(1f / 12f);
                seen.Add(player.FrameIndex);
            }

            Assert.Equal(expected, seen);
            Assert.False(player.IsFinished);
        }
    }

    [Fact]
    public void FlipbookPlayer_AuthoredAt24_OnLowTiersShowsOnlyBaseDrawingsInTheSameDuration()
    {
        var atlas = LoadRichAtlas(out var lib, out var ws);
        using (ws)
        using (lib)
        {
            Assert.True(atlas.TryGetClip("glint_burst", out var clip));
            var essential = new FlipbookPlayer(TA02AtlasKit.Profile(ToonRenderTier.Essential));
            var rich = new FlipbookPlayer(TA02AtlasKit.Profile(ToonRenderTier.Rich));
            essential.Play(clip);
            rich.Play(clip);
            Assert.Equal(12, essential.EffectiveFps);
            Assert.Equal(24, rich.EffectiveFps);

            var seenLow = new SortedSet<int>();
            var seenHigh = new SortedSet<int>();
            var finishedLow = -1;
            var finishedHigh = -1;
            for (var tick = 1; tick <= 120; tick++)
            {
                essential.Update(1f / 120f);
                rich.Update(1f / 120f);
                seenLow.Add(essential.FrameIndex);
                seenHigh.Add(rich.FrameIndex);
                if (finishedLow < 0 && essential.IsFinished)
                    finishedLow = tick;
                if (finishedHigh < 0 && rich.IsFinished)
                    finishedHigh = tick;
            }

            Assert.Equal(new[] { 0, 2, 4, 6 }, seenLow.Where(i => i < 7).ToArray()); // pares: base "em dois"
            Assert.True(seenLow.All(i => i % 2 == 0 || i == 7)); // 7 só aparece como o desenho final retido
            Assert.Equal(Enumerable.Range(0, 8).ToArray(), seenHigh.ToArray());
            Assert.Equal(finishedLow, finishedHigh); // a duração é a autorada em qualquer tier
            Assert.True(finishedHigh > 0);
        }
    }

    [Theory]
    [InlineData(ToonRenderTier.Essential, "coin_spin", 12)]
    [InlineData(ToonRenderTier.Standard, "glint_burst", 24)]
    [InlineData(ToonRenderTier.Standard, "hero_run", 12)]
    [InlineData(ToonRenderTier.Rich, "hero_run", 24)]
    [InlineData(ToonRenderTier.Showcase, "glint_burst", 24)]
    [InlineData(ToonRenderTier.Essential, "glint_burst", 12)]
    public void FlipbookPlayer_EffectiveFps_HonorsClipCadenceAndTier(ToonRenderTier tier, string clipId, int expectedFps)
    {
        var atlas = LoadRichAtlas(out var lib, out var ws);
        using (ws)
        using (lib)
        {
            Assert.True(atlas.TryGetClip(clipId, out var clip));
            var player = new FlipbookPlayer(TA02AtlasKit.Profile(tier));
            player.Play(clip);
            Assert.Equal(expectedFps, player.EffectiveFps);
        }
    }

    [Fact]
    public void FlipbookPlayer_ProfileSwitchMidPlay_KeepsTheDrawingContinuous()
    {
        var atlas = LoadRichAtlas(out var lib, out var ws);
        using (ws)
        using (lib)
        {
            Assert.True(atlas.TryGetClip("hero_run", out var clip)); // 24 qps, personagem, em loop
            var player = new FlipbookPlayer(TA02AtlasKit.Profile(ToonRenderTier.Rich));
            var low = TA02AtlasKit.Profile(ToonRenderTier.Essential);
            var high = TA02AtlasKit.Profile(ToonRenderTier.Rich);

            for (var i = 1; i <= 200; i++)
            {
                var t = 0.0137f * i;
                player.SetProfile(high);
                player.Play(clip, t);
                var before = player.FrameIndex;
                var timeBefore = player.Time;

                player.SetProfile(low);
                var after = player.FrameIndex;

                Assert.Equal(12, player.EffectiveFps);
                Assert.Equal(timeBefore, player.Time); // o tempo é mantido: nada reinicia
                var distance = ((before - after) % 8 + 8) % 8;
                Assert.True(distance <= 1, $"t={t}: {before} -> {after}"); // no máximo um vizinho
                if (before >= 2 && before <= 6)
                    Assert.NotEqual(0, after);

                player.SetProfile(high);
                Assert.Equal(before, player.FrameIndex); // voltar ao tier alto devolve o mesmo desenho
            }

            // Mesmo com o clipe em curso, SetProfile no meio do Update contínuo não volta ao quadro 0.
            player.SetProfile(high);
            player.Play(clip, 0.30f);
            var frame = player.FrameIndex;
            Assert.Equal(7, frame);
            player.SetProfile(low);
            Assert.Equal(6, player.FrameIndex);
        }
    }

    [Fact]
    public void FlipbookPlayer_IndexedSet_IsChosenByStateNotByTime()
    {
        var atlas = LoadRichAtlas(out var lib, out var ws);
        using (ws)
        using (lib)
        {
            Assert.True(atlas.TryGetClip("pose_set", out var set));
            Assert.True(atlas.TryGetRegion("set_c", out var setC));
            Assert.True(atlas.TryGetRegion("set_a", out var setA));
            var player = new FlipbookPlayer(TA02AtlasKit.Profile(ToonRenderTier.Rich));
            player.Play(set);

            Assert.Equal(0, player.EffectiveFps);
            Assert.Equal(setA, player.RegionIndex);

            player.SetIndex(2);
            Assert.Equal(2, player.FrameIndex);
            Assert.Equal(setC, player.RegionIndex);

            for (var i = 0; i < 300; i++)
                player.Update(1f / 60f);
            Assert.Equal(2, player.FrameIndex); // o tempo corre, mas o estado manda
            Assert.False(player.IsFinished);

            player.SetIndex(99);
            Assert.Equal(2, player.FrameIndex); // limitado ao último
            player.SetIndex(-4);
            Assert.Equal(0, player.FrameIndex);

            player.SetProfile(TA02AtlasKit.Profile(ToonRenderTier.Essential));
            Assert.Equal(0, player.FrameIndex);

            // SetIndex num flipbook por tempo não tem efeito.
            Assert.True(atlas.TryGetClip("coin_spin", out var timed));
            player.Play(timed);
            player.SetIndex(5);
            Assert.Equal(0, player.FrameIndex);
        }
    }

    [Fact]
    public void FlipbookPlayer_PauseResumeStopAndInvalidInputs()
    {
        var atlas = LoadRichAtlas(out var lib, out var ws);
        using (ws)
        using (lib)
        {
            Assert.True(atlas.TryGetClip("coin_spin", out var clip));
            var player = new FlipbookPlayer();
            Assert.Equal(ToonRenderTier.Standard, player.Profile.Tier);

            player.Update(1f); // sem clipe: não lança
            Assert.True(player.CurrentSprite.IsEmpty);
            Assert.Equal(-1, player.RegionIndex);
            Assert.False(player.IsFinished);
            Assert.Throws<ArgumentNullException>(() => player.Play(null!));
            Assert.Throws<ArgumentNullException>(() => player.SetProfile(null!));

            player.Play(clip, float.NaN);
            Assert.Equal(0f, player.Time);
            player.Play(clip, -3f);
            Assert.Equal(0f, player.Time);

            player.Update(0.25f);
            var frozenTime = player.Time;
            var frozenFrame = player.FrameIndex;
            player.Pause();
            Assert.True(player.IsPaused);
            player.Update(5f);
            Assert.Equal(frozenTime, player.Time);
            Assert.Equal(frozenFrame, player.FrameIndex);
            player.Resume();
            player.Update(0.25f);
            Assert.True(player.Time > frozenTime);

            var t = player.Time;
            player.Update(float.NaN);
            player.Update(-1f);
            player.Update(float.PositiveInfinity);
            Assert.Equal(t, player.Time);

            player.Stop();
            Assert.Null(player.Clip);
            Assert.True(player.CurrentSprite.IsEmpty);
            Assert.Equal(0, player.EffectiveFps);
        }
    }

    [Fact]
    public void FlipbookPlayer_ReducedMotionDoesNotStopTheFlipbook()
    {
        var atlas = LoadRichAtlas(out var lib, out var ws);
        using (ws)
        using (lib)
        {
            Assert.True(atlas.TryGetClip("coin_spin", out var clip));
            var comfort = ToonRenderProfiles.ApplyComfort(TA02AtlasKit.Profile(ToonRenderTier.Standard));
            Assert.True(comfort.MotionAmplitude < 1f);
            var player = new FlipbookPlayer(comfort);
            player.Play(clip, 0.5f / 12f);

            var seen = new HashSet<int>();
            for (var i = 0; i < 90; i++)
            {
                player.Update(1f / 60f);
                seen.Add(player.FrameIndex);
            }

            Assert.Equal(8, seen.Count); // gira por todos os desenhos mesmo em modo conforto
        }
    }

    // ───────────────────────────── P5: 0 B por quadro ─────────────────────────────

    [Fact]
    public void FlipbookPlayerSocketsAndComputeDraw_AllocateZeroBytesPerFrame()
    {
        var atlas = LoadRichAtlas(out var lib, out var ws);
        using (ws)
        using (lib)
        {
            Assert.True(atlas.TryGetClip("coin_spin", out var spin));
            Assert.True(atlas.TryGetClip("glint_burst", out var burst));
            Assert.True(atlas.TryGetClip("pose_set", out var set));
            var slot = atlas.SocketSlot("glint");
            var profiles = ToonRenderProfiles.All.ToArray();
            var player = new FlipbookPlayer(profiles[2]);
            var pivotWorld = new Vector2(640f, 360f);
            var mirror = new Vector2(-2f, 2f);
            var checksum = 0.0;

            // Aquecimento (JIT, caches de dicionário).
            for (var i = 0; i < 4000; i++)
                checksum += Iterate(player, atlas, spin, burst, set, slot, profiles, pivotWorld, mirror, i);

            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 12_000; i++)
                checksum += Iterate(player, atlas, spin, burst, set, slot, profiles, pivotWorld, mirror, i);
            var after = GC.GetAllocatedBytesForCurrentThread();

            Assert.Equal(0L, after - before);
            Assert.True(double.IsFinite(checksum) && checksum != 0.0);
        }

        static double Iterate(
            FlipbookPlayer player,
            ToonAtlas atlas,
            FlipbookClip spin,
            FlipbookClip burst,
            FlipbookClip set,
            int slot,
            ToonRenderProfile[] profiles,
            Vector2 pivotWorld,
            Vector2 mirror,
            int i)
        {
            if ((i & 255) == 0)
            {
                player.Play((i >> 8) % 3 == 0 ? spin : (i >> 8) % 3 == 1 ? burst : set);
                if (player.Clip is { IsIndexed: true })
                    player.SetIndex(i & 3);
            }

            if ((i & 63) == 0)
                player.SetProfile(profiles[(i >> 6) & 3]);

            player.Update(1f / 60f);
            var sum = player.FrameIndex + player.EffectiveFps + (player.IsFinished ? 1 : 0) + player.Time;
            var region = player.RegionIndex;
            if (atlas.TryGetRegion("coin_03", out var other))
                sum += other;

            if (SocketRig.TryResolve(atlas, region, slot, pivotWorld, mirror, i * 0.5f, out var pose))
                sum += pose.Position.X + pose.Position.Y + pose.RotationDegrees;
            if (SocketRig.TryResolve(atlas, region, "glint", pivotWorld, Vector2.One, 0f, out var byName))
                sum += byName.Position.X;

            var sprite = player.CurrentSprite;
            var plain = sprite.ComputeDraw(pivotWorld, mirror, i * 0.25f);
            var squash = sprite.ComputeDraw(pivotWorld, 1.5f, 0f, 0.2f);
            sum += plain.Destination.Width + plain.Origin.X + plain.Source.Width + squash.Destination.Height + (sprite.IsAlive ? 1 : 0);
            sum += atlas.SocketSlot("glint") + atlas.GetLogicalSize(region).X + atlas.GetPivot(region).Y + atlas.GetSourceRect(region).X;
            return sum;
        }
    }

    // ───────────────────────────── ToonPlaceholder (forma pura) ─────────────────────────────

    [Fact]
    public void ToonPlaceholder_NormalizeSizeAndLayoutStayInsideBounds()
    {
        Assert.Equal(ToonPlaceholder.DefaultSize, ToonPlaceholder.NormalizeSize(default));
        Assert.Equal(ToonPlaceholder.DefaultSize, ToonPlaceholder.NormalizeSize(new Vector2(float.NaN, 10f)));
        Assert.Equal(ToonPlaceholder.DefaultSize, ToonPlaceholder.NormalizeSize(new Vector2(-4f, 10f)));
        Assert.Equal(new Vector2(ToonPlaceholder.MinSide, 100f), ToonPlaceholder.NormalizeSize(new Vector2(1f, 100f)));
        Assert.Equal(new Vector2(ToonPlaceholder.MaxSide, 2048f), ToonPlaceholder.NormalizeSize(new Vector2(1e9f, 2048f)));

        foreach (var size in new[] { new Vector2(64f, 64f), new Vector2(200f, 40f), new Vector2(8f, 8f), new Vector2(900f, 700f) })
        {
            var bounds = new Rectangle(-size.X / 2f, -size.Y / 2f, size.X, size.Y);
            var layout = ToonPlaceholder.Layout(bounds);

            Assert.Equal(bounds, layout.Outer);
            Assert.True(layout.Ink >= 1f && layout.Ink <= ToonShapesInkMax(size));
            Assert.True(layout.Inner.X >= bounds.X && layout.Inner.Y >= bounds.Y);
            Assert.True(layout.Inner.X + layout.Inner.Width <= bounds.X + bounds.Width + 0.001f);
            Assert.True(layout.Inner.Y + layout.Inner.Height <= bounds.Y + bounds.Height + 0.001f);
            Assert.InRange(layout.HatchCount, 0, 48);

            var drawn = 0;
            for (var i = 0; i < layout.HatchCount; i++)
            {
                if (!ToonPlaceholder.TryGetHatchSegment(layout, i, out var a, out var b))
                    continue;

                drawn++;
                Assert.Equal(a.X + a.Y, b.X + b.Y, 2); // diagonal x + y = constante
                foreach (var p in new[] { a, b })
                {
                    Assert.InRange(p.X, layout.Inner.X - 0.01f, layout.Inner.X + layout.Inner.Width + 0.01f);
                    Assert.InRange(p.Y, layout.Inner.Y - 0.01f, layout.Inner.Y + layout.Inner.Height + 0.01f);
                }
            }

            Assert.True(layout.HatchCount == 0 || drawn > 0);
            Assert.False(ToonPlaceholder.TryGetHatchSegment(layout, -1, out _, out _));
            Assert.False(ToonPlaceholder.TryGetHatchSegment(layout, layout.HatchCount, out _, out _));
            Assert.True(layout.GlyphSize >= 10f);
            Assert.True(layout.LabelSize is >= 10f and <= 18f);
        }

        // Entradas degeneradas não lançam e produzem números finitos.
        var weird = ToonPlaceholder.Layout(new Rectangle(float.NaN, float.PositiveInfinity, -5f, float.NaN));
        Assert.True(float.IsFinite(weird.Outer.Width) && float.IsFinite(weird.Outer.X) && float.IsFinite(weird.GlyphSize));
    }

    private static float ToonShapesInkMax(Vector2 size) => MathF.Min(MathF.Min(size.X, size.Y) * 0.25f, ToonShapes.MaxInk) + 0.001f;

    // ───────────────────────────── Utilidades ─────────────────────────────

    private static ToonAtlasLibrary MakeLibrary(string directory) => new(directory);

    /// <summary>Carrega o atlas sintético no tier Rico (2×) e entrega também o workspace e a biblioteca para o chamador descartar.</summary>
    private static ToonAtlas LoadRichAtlas(out ToonAtlasLibrary lib, out TA02Workspace ws)
    {
        ws = new TA02Workspace();
        ws.Write(TA02AtlasKit.MakeDocument());
        lib = TA02AtlasKit.NewLibrary(ws, new TA02FakePageSource());
        return TA02AtlasKit.LoadAtlas(lib, ToonRenderTier.Rich);
    }

    /// <summary>Cabeçalho mínimo de PNG (assinatura + IHDR) com as dimensões dadas — basta para a validação do carregador headless.</summary>
    private static byte[] PngHeader(int width, int height)
    {
        var bytes = new byte[33];
        byte[] signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R'];
        signature.CopyTo(bytes, 0);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16), width);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20), height);
        bytes[24] = 8;
        bytes[25] = 6;
        return bytes;
    }
}
