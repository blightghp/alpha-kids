using AlphaKids.Domain.Toon;

namespace AlphaKids.ArtBake.Tests;

/// <summary>Mescla determinística e idempotente do job versionado, sempre validada no estágio Job.</summary>
public class JobFileTests
{
    private static ToonAtlasDrawing Drawing(string id, float pivot = 32f, params ToonAtlasSocket[] sockets) => new()
    {
        Id = id,
        Width = 64,
        Height = 64,
        PivotX = pivot,
        PivotY = pivot,
        Sockets = sockets,
    };

    private static ToonAtlasClip Clip(string id, int fps, params string[] frames) => new()
    {
        Id = id,
        Fps = fps,
        Loop = ToonLoopMode.Loop,
        Cadence = ToonClipCadence.Effect,
        Frames = frames,
    };

    private static (IReadOnlyList<ToonAtlasDrawing> Drawings, ToonAtlasClip Clip) Asset(string id, int frames, int fps = 12)
    {
        var ids = Enumerable.Range(0, frames).Select(i => $"{id}_{i:D2}").ToArray();
        var socket = new ToonAtlasSocket { Name = "glint", X = 20.5f, Y = 14f, Rotation = 0f };
        return (ids.Select(i => Drawing(i, 32f, socket)).ToArray(), Clip(id, fps, ids));
    }

    [Fact]
    public void Merge_IntoNothing_CreatesAValidJobDocument()
    {
        var (drawings, clip) = Asset("prop_star_coin", 8);

        var job = JobFile.Merge(null, "toon_lab", drawings, clip);

        Assert.Equal("toon_lab", job.Context);
        Assert.Equal(ToonAtlasDocument.CurrentSchemaVersion, job.SchemaVersion);
        Assert.Equal(8, job.Drawings.Count);
        Assert.Single(job.Clips);
        Assert.Empty(job.Variants);
        Assert.Empty(ToonAtlasDocumentValidator.Validate(job, ToonAtlasStage.Job));
    }

    [Fact]
    public void Merge_SameAssetTwice_IsIdempotentByteForByte()
    {
        var (drawings, clip) = Asset("prop_star_coin", 8);
        var once = JobFile.Merge(null, "toon_lab", drawings, clip);

        var twice = JobFile.Merge(once, "toon_lab", drawings, clip);
        var thrice = JobFile.Merge(ToonAtlasDocument.Parse(JobFile.Serialize(twice)), "toon_lab", drawings, clip);

        Assert.Equal(JobFile.Serialize(once), JobFile.Serialize(twice));
        Assert.Equal(JobFile.Serialize(once), JobFile.Serialize(thrice));
    }

    [Fact]
    public void Merge_TwoAssets_IsIndependentOfTheOrderTheyAreAdded()
    {
        var coin = Asset("prop_star_coin", 8);
        var glint = Asset("vfx_star_glint", 8, fps: 24);

        var a = JobFile.Merge(JobFile.Merge(null, "toon_lab", coin.Drawings, coin.Clip), "toon_lab", glint.Drawings, glint.Clip);
        var b = JobFile.Merge(JobFile.Merge(null, "toon_lab", glint.Drawings, glint.Clip), "toon_lab", coin.Drawings, coin.Clip);

        Assert.Equal(JobFile.Serialize(a), JobFile.Serialize(b));
        Assert.Equal(16, a.Drawings.Count);
        Assert.Equal(["prop_star_coin", "vfx_star_glint"], a.Clips.Select(static c => c.Id));
        Assert.Equal(a.Drawings.Select(static d => d.Id).Order(StringComparer.Ordinal), a.Drawings.Select(static d => d.Id));
        Assert.Empty(ToonAtlasDocumentValidator.Validate(a, ToonAtlasStage.Job));
    }

    [Fact]
    public void Merge_RebakingWithFewerFrames_DropsTheStaleDrawingsOfThatClipOnly()
    {
        var coin8 = Asset("prop_star_coin", 8);
        var glint = Asset("vfx_star_glint", 8, fps: 24);
        var job = JobFile.Merge(JobFile.Merge(null, "toon_lab", coin8.Drawings, coin8.Clip), "toon_lab", glint.Drawings, glint.Clip);

        var coin4 = Asset("prop_star_coin", 4);
        var rebaked = JobFile.Merge(job, "toon_lab", coin4.Drawings, coin4.Clip);

        Assert.Equal(4, rebaked.Drawings.Count(static d => d.Id.StartsWith("prop_star_coin_", StringComparison.Ordinal)));
        Assert.Equal(8, rebaked.Drawings.Count(static d => d.Id.StartsWith("vfx_star_glint_", StringComparison.Ordinal)));
        Assert.False(rebaked.TryGetDrawing("prop_star_coin_07", out _));
        Assert.True(rebaked.TryGetClip("prop_star_coin", out var clip));
        Assert.Equal(4, clip.Frames.Count);
        Assert.Empty(ToonAtlasDocumentValidator.Validate(rebaked, ToonAtlasStage.Job));
    }

    [Fact]
    public void Merge_ReplacesAChangedDrawingInPlace_AndKeepsUnrelatedEntries()
    {
        var coin = Asset("prop_star_coin", 2);
        var job = JobFile.Merge(null, "toon_lab", coin.Drawings, coin.Clip);
        var extra = new ToonAtlasDocument
        {
            Context = "toon_lab",
            Drawings = [.. job.Drawings, Drawing("ui_extra")],
            Clips = job.Clips,
        };

        var moved = coin.Drawings.Select(static d => d with { PivotX = 10f, PivotY = 12f }).ToArray();
        var merged = JobFile.Merge(extra, "toon_lab", moved, coin.Clip);

        Assert.Equal(3, merged.Drawings.Count);
        Assert.True(merged.TryGetDrawing("ui_extra", out var kept));
        Assert.Equal(32f, kept.PivotX);
        Assert.True(merged.TryGetDrawing("prop_star_coin_01", out var replaced));
        Assert.Equal(10f, replaced.PivotX);
        Assert.Equal(12f, replaced.PivotY);
    }

    [Fact]
    public void Merge_KeepsAFrameThatAnotherClipStillUses()
    {
        var shared = Drawing("shared_00");
        var other = new ToonAtlasDocument
        {
            Context = "toon_lab",
            Drawings = [shared],
            Clips = [Clip("other_clip", 12, "shared_00")],
        };
        var coin = new ToonAtlasDocument
        {
            Context = "toon_lab",
            Drawings = [shared, Drawing("mine_00")],
            Clips = [.. other.Clips, Clip("mine_clip", 12, "shared_00", "mine_00")],
        };

        var merged = JobFile.Merge(coin, "toon_lab", [Drawing("mine_00")], Clip("mine_clip", 12, "mine_00"));

        Assert.True(merged.TryGetDrawing("shared_00", out _));
        Assert.Empty(ToonAtlasDocumentValidator.Validate(merged, ToonAtlasStage.Job));
    }

    [Fact]
    public void Merge_ResultFailingJobValidation_ThrowsAndExplainsInPortuguese()
    {
        var bad = new ToonAtlasDrawing { Id = "ruim_00", Width = 0, Height = 64 };

        var ex = Assert.Throws<InvalidDataException>(() => JobFile.Merge(null, "toon_lab", [bad], Clip("ruim", 12, "ruim_00")));

        Assert.Contains("inválido", ex.Message, StringComparison.Ordinal);
        Assert.Contains("não foi gravado", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Merge_ExistingPackedDocument_IsRefusedInsteadOfBeingSilentlyStripped()
    {
        var packed = new ToonAtlasDocument
        {
            Context = "toon_lab",
            Variants = [new ToonAtlasVariant { Scale = 1f, Pages = [new ToonAtlasPage { File = "toon_lab@1x_0.png", Width = 64, Height = 64 }] }],
        };
        var (drawings, clip) = Asset("prop_star_coin", 2);

        Assert.Throws<InvalidDataException>(() => JobFile.Merge(packed, "toon_lab", drawings, clip));
    }

    [Theory]
    [InlineData("toon_lab.job.json", "toon_lab")]
    [InlineData("art/jobs/ilha1.job.json", "ilha1")]
    [InlineData("toon_lab.json", null)]
    [InlineData(".job.json", null)]
    [InlineData("Toon Lab.job.json", null)]
    public void ContextFromFileName_FollowsTheJobNamingConvention(string path, string? expected)
    {
        Assert.Equal(expected, JobFile.ContextFromFileName(path));
    }

    [Fact]
    public void ResolveContext_PrefersExplicitThenExistingThenFileName()
    {
        var existing = new ToonAtlasDocument { Context = "cast" };

        Assert.Equal("explicito", JobFile.ResolveContext("a.job.json", "explicito", null));
        Assert.Equal("cast", JobFile.ResolveContext("job.json", null, existing));
        Assert.Equal("cast", JobFile.ResolveContext("cast.job.json", null, existing));
        Assert.Throws<InvalidDataException>(() => JobFile.ResolveContext("a.job.json", null, existing)); // nome diz "a", conteúdo diz "cast"
        Assert.Equal("a", JobFile.ResolveContext("a.job.json", null, null));
        Assert.Throws<BakeUsageException>(() => JobFile.ResolveContext("job.json", null, null));
        Assert.Throws<BakeUsageException>(() => JobFile.ResolveContext("a.job.json", "Inválido", null));
        Assert.Throws<InvalidDataException>(() => JobFile.ResolveContext("a.job.json", "outro", existing));
    }

    [Fact]
    public void MergeIntoFile_WritesParsableJsonWithATrailingNewline_AndRewritingChangesNothing()
    {
        using var temp = new TempDir();
        var path = temp.Combine("sub", "toon_lab.job.json");
        var (drawings, clip) = Asset("prop_star_coin", 8);

        var written = JobFile.MergeIntoFile(path, null, drawings, clip);
        var firstBytes = File.ReadAllBytes(path);
        JobFile.MergeIntoFile(path, null, drawings, clip);
        var secondBytes = File.ReadAllBytes(path);

        Assert.Equal(firstBytes, secondBytes);
        var text = System.Text.Encoding.UTF8.GetString(firstBytes);
        Assert.EndsWith("\n", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\r", text, StringComparison.Ordinal);
        Assert.NotEqual(0xEF, firstBytes[0]); // sem BOM
        var parsed = ToonAtlasDocument.Parse(text);
        Assert.Equal(written.ToJson(), parsed.ToJson());
        Assert.Empty(ToonAtlasDocumentValidator.Validate(parsed, ToonAtlasStage.Job));
        Assert.Empty(Directory.GetFiles(temp.Combine("sub"), "*.tmp"));
    }

    [Fact]
    public void ReadIfExists_MissingFileIsNull_BrokenJsonIsAFormatError_AndInvalidUtf8IsRejected()
    {
        using var temp = new TempDir();

        Assert.Null(JobFile.ReadIfExists(temp.Combine("nao_existe.job.json")));

        var broken = temp.Combine("quebrado.job.json");
        File.WriteAllText(broken, "{ isto não é json");
        Assert.Throws<FormatException>(() => JobFile.ReadIfExists(broken));

        var unknown = temp.Combine("desconhecido.job.json");
        File.WriteAllText(unknown, "{ \"schema_version\": 1, \"contexto_errado\": \"x\" }");
        Assert.Throws<FormatException>(() => JobFile.ReadIfExists(unknown));

        var utf8 = temp.Combine("latin1.job.json");
        File.WriteAllBytes(utf8, [0x7B, 0xE9, 0x7D]);
        Assert.Throws<InvalidDataException>(() => JobFile.ReadIfExists(utf8));
    }

    [Fact]
    public void PrepareMerge_DoesNotTouchTheDisk()
    {
        using var temp = new TempDir();
        var path = temp.Combine("toon_lab.job.json");
        var (drawings, clip) = Asset("prop_star_coin", 4);

        var prepared = JobFile.PrepareMerge(path, null, drawings, clip);

        Assert.False(File.Exists(path));
        Assert.Equal(4, prepared.Drawings.Count);
    }
}
