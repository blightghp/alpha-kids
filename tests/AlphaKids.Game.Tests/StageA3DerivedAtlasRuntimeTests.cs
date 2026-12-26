using AlphaKids.Domain.Imaging;
using AlphaKids.Domain.Toon;
using AlphaKids.Game.Toon;

namespace AlphaKids.Game.Tests;

/// <summary>Fonte que pede pixels (como a da GPU) e guarda o que recebeu, sem abrir janela.</summary>
internal sealed class CapturingPageSource : IToonPageSource
{
    private int _nextToken = 1;

    public bool NeedsPixels => true;

    public List<(int Width, int Height, byte[] Pixels)> Captured { get; } = [];

    public int Unloads { get; private set; }

    public bool TryLoad(string path, int width, int height, out ToonPageHandle page, out string error)
    {
        page = new ToonPageHandle(_nextToken++, default, width, height);
        error = string.Empty;
        return true;
    }

    public bool TryLoadPixels(ReadOnlySpan<byte> rgba, int width, int height, out ToonPageHandle page, out string error)
    {
        Captured.Add((width, height, rgba.ToArray()));
        page = new ToonPageHandle(_nextToken++, default, width, height);
        error = string.Empty;
        return true;
    }

    public void Unload(ToonPageHandle page) => Unloads++;
}

/// <summary>
/// Atlas com só a página mestra em disco: as variantes menores são montadas na carga com o mesmo tamanho (e a mesma memória de
/// textura) das páginas que antes eram gravadas.
/// </summary>
public sealed class StageA3DerivedAtlasRuntimeTests
{
    private static readonly float[] Scales = [1f, 1.5f, 2f];

    private static ToonAtlasDocument DerivedDocument()
    {
        var full = TA02AtlasKit.MakeDocument(scales: Scales);
        return full with { Variants = [.. full.Variants.Select(static v => v.Scale < 2f ? v with { DerivedFrom = 2f } : v)] };
    }

    /// <summary>Página mestra: cada desenho com uma cor própria (opaca); o resto transparente.</summary>
    private static PngImage MasterPage(ToonAtlasDocument doc, int pageIndex)
    {
        Assert.True(doc.TryGetVariant(2f, out var master));
        var page = PngImage.CreateTransparent(master.Pages[pageIndex].Width, master.Pages[pageIndex].Height);
        for (var i = 0; i < doc.Drawings.Count; i++)
        {
            Assert.True(doc.Drawings[i].TryGetRect(2f, out var rect));
            if (rect.Page != pageIndex)
                continue;

            var color = ColorOf(i);
            for (var y = 0; y < rect.Height; y++)
            {
                for (var x = 0; x < rect.Width; x++)
                    page.SetPixel(rect.X + x, rect.Y + y, color);
            }
        }

        return page;
    }

    private static Rgba8 ColorOf(int index) => new((byte)(20 + (index * 11)), (byte)(200 - (index * 7)), (byte)(40 + (index * 5)), 255);

    private static void WriteMasters(TA02Workspace ws, ToonAtlasDocument doc)
    {
        Assert.True(doc.TryGetVariant(2f, out var master));
        for (var p = 0; p < master.Pages.Count; p++)
            File.WriteAllBytes(Path.Combine(ws.Directory, master.Pages[p].File), PngCodec.Encode(MasterPage(doc, p)));
    }

    [Fact]
    public void DerivedDocument_IsAcceptedByTheValidator()
    {
        Assert.Empty(ToonAtlasDocumentValidator.Validate(DerivedDocument(), ToonAtlasStage.Packed));
    }

    [Theory]
    [InlineData(ToonRenderTier.Essential)]
    [InlineData(ToonRenderTier.Rich)]
    public void Library_WithOnlyMasterPagesOnDisk_UsesTheSameTextureMemoryAsTheFullAtlas(ToonRenderTier tier)
    {
        using var ws = new TA02Workspace();
        var doc = DerivedDocument();
        ws.Write(doc);
        WriteMasters(ws, doc);
        using var lib = new ToonAtlasLibrary(ws.Directory);

        var atlas = TA02AtlasKit.LoadAtlas(lib, tier);

        var full = TA02AtlasKit.MakeDocument(scales: Scales);
        Assert.Equal(TA02AtlasKit.VariantBytes(full, atlas.Scale), lib.ResidentBytes);
        Assert.False(atlas.HasGpuTextures);
        lib.UnloadAll();
        Assert.Equal(0L, lib.ResidentBytes);
    }

    [Fact]
    public void Library_DerivedPages_AreTheMasterDrawingsReducedIntoTheDeclaredRects()
    {
        using var ws = new TA02Workspace();
        var doc = DerivedDocument();
        ws.Write(doc);
        WriteMasters(ws, doc);
        var source = new CapturingPageSource();
        using var lib = new ToonAtlasLibrary(ws.Directory, source);

        var atlas = TA02AtlasKit.LoadAtlas(lib, ToonRenderTier.Essential);

        Assert.Equal(1f, atlas.Scale);
        Assert.True(doc.TryGetVariant(1f, out var variant));
        Assert.Equal(variant.Pages.Select(static p => (p.Width, p.Height)), source.Captured.Select(static c => (c.Width, c.Height)));
        for (var i = 0; i < doc.Drawings.Count; i++)
        {
            Assert.True(doc.Drawings[i].TryGetRect(1f, out var rect));
            var page = source.Captured[rect.Page];
            var centre = ((((rect.Y + (rect.Height / 2)) * page.Width) + rect.X + (rect.Width / 2)) * 4);
            var color = ColorOf(i);
            Assert.Equal((color.R, color.G, color.B, (byte)255), (page.Pixels[centre], page.Pixels[centre + 1], page.Pixels[centre + 2], page.Pixels[centre + 3]));

            // Extrusão de 1 px: o pixel à esquerda do retângulo repete a borda.
            var left = (((rect.Y * page.Width) + rect.X - 1) * 4);
            Assert.Equal(page.Pixels[(((rect.Y * page.Width) + rect.X) * 4) + 3], page.Pixels[left + 3]);
        }

        lib.UnloadAll();
        Assert.Equal(source.Captured.Count, source.Unloads);
        Assert.Equal(0L, lib.ResidentBytes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Library_WithMissingOrWrongSizedMasterPage_RefusesTheAtlas(bool wrongSize)
    {
        using var ws = new TA02Workspace();
        var doc = DerivedDocument();
        ws.Write(doc);
        WriteMasters(ws, doc);
        Assert.True(doc.TryGetVariant(2f, out var master));
        var path = Path.Combine(ws.Directory, master.Pages[0].File);
        if (wrongSize)
            File.WriteAllBytes(path, PngCodec.Encode(PngImage.CreateTransparent(16, 16)));
        else
            File.Delete(path);

        using var lib = new ToonAtlasLibrary(ws.Directory);
        var result = lib.Load(TA02AtlasKit.Context, TA02AtlasKit.Profile(ToonRenderTier.Essential), 1f);

        Assert.Equal(ToonAtlasLoadStatus.Invalid, result.Status);
        Assert.Equal(0L, lib.ResidentBytes);
    }

    [Fact]
    public void Library_FromStagedMasterBytes_ComposesWithoutTheFilesOnDisk()
    {
        using var ws = new TA02Workspace();
        var doc = DerivedDocument();
        ws.Write(doc);
        Assert.True(doc.TryGetVariant(2f, out var master));
        var staged = master.Pages.Select((page, p) => (page.File, Bytes: PngCodec.Encode(MasterPage(doc, p))))
            .ToDictionary(static x => x.File, static x => x.Bytes, StringComparer.Ordinal);
        var source = new CapturingPageSource();
        using var lib = new ToonAtlasLibrary(ws.Directory, source);

        var result = lib.LoadFromStaged(TA02AtlasKit.Context, doc, staged, TA02AtlasKit.Profile(ToonRenderTier.Essential), 1f);

        Assert.True(result.IsLoaded, result.Reason);
        Assert.NotEmpty(source.Captured);
        Assert.Contains(source.Captured[0].Pixels, static b => b != 0);
    }
}
