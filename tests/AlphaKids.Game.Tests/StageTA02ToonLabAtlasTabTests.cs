using System.Numerics;
using AlphaKids.Domain.Toon;
using AlphaKids.Game.Core;
using AlphaKids.Game.Scenes;
using AlphaKids.Game.Toon;
using Raylib_cs;

namespace AlphaKids.Game.Tests;

/// <summary>
/// Pacote TA-02: aba 4 do <c>toon_lab</c> (atlas de exemplo pelo runtime real), dirigida só por <c>Update</c>, sem janela.
/// Usa o atlas empacotado de verdade (moeda-estrela + brilho) e também o caminho de arte ausente.
/// </summary>
[Collection("HeadlessInput")]
public sealed class StageTA02ToonLabAtlasTabTests : IDisposable
{
    public void Dispose() => Input.ResetHeadlessForTest();

    private static void Step(GameServices services, KeyboardKey key = KeyboardKey.Null)
    {
        Input.SetHeadlessFrameForTest(new Vector2(-100f, -100f), pressedKey: key);
        services.Scenes.Update(1f / 60f);
    }

    private static (GameServices Services, ToonStyleLabScene Lab) Open(int seed, string? atlasDirectory = null)
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed);
        var lab = new ToonStyleLabScene(services, initialTab: ToonStyleLabScene.AtlasTabIndex);
        if (atlasDirectory is not null)
            lab.AtlasDirectory = atlasDirectory;

        services.Scenes.Go(lab);
        for (var i = 0; i < 60; i++)
            Step(services); // conclui a transição de entrada
        return (services, lab);
    }

    [Fact]
    public void AtlasTab_LoadsShippedAtlas_AndPlaysCoinAndGlintClips()
    {
        var (services, lab) = Open(seed: 31);
        Assert.Equal(ToonStyleLabScene.AtlasTabIndex, lab.ActiveTab);

        Assert.NotNull(lab.AtlasLoad);
        var load = lab.AtlasLoad!.Value;
        Assert.True(load.IsLoaded, load.Reason);
        Assert.NotNull(lab.AtlasLibrary);
        Assert.True(lab.AtlasLibrary!.ResidentBytes > 0);
        Assert.True(lab.AtlasLibrary.ResidentBytes <= lab.AtlasLibrary.BudgetBytes);

        Assert.Equal(ToonStyleLabScene.CoinClipId, lab.CoinPlayer.Clip?.Id);
        Assert.Equal(ToonStyleLabScene.GlintClipId, lab.GlintPlayer.Clip?.Id);
        Assert.Equal(8, lab.CoinPlayer.Clip!.FrameCount);

        // A moeda roda em laço: ao longo de 2 s passa por todos os quadros e o índice nunca sai da faixa.
        var seen = new HashSet<int>();
        for (var i = 0; i < 120; i++)
        {
            Step(services);
            seen.Add(lab.CoinPlayer.FrameIndex);
            Assert.InRange(lab.CoinPlayer.FrameIndex, 0, 7);
        }

        Assert.Equal(8, seen.Count);
        lab.Exit();
    }

    [Fact]
    public void AtlasTab_GlintSocketResolvesOnCoinFrames()
    {
        var (_, lab) = Open(seed: 32);
        var coin = lab.CoinPlayer.Clip!;
        var atlas = coin.Atlas;
        var slot = atlas.SocketSlot(ToonStyleLabScene.GlintSocketName);
        Assert.True(slot >= 0);

        var resolved = 0;
        for (var i = 0; i < coin.FrameCount; i++)
        {
            var sprite = coin.SpriteAt(i);
            if (SocketRig.TryResolve(sprite, slot, new Vector2(100f, 100f), new Vector2(3f, 3f), 0f, out var pose))
            {
                resolved++;
                Assert.False(float.IsNaN(pose.Position.X) || float.IsNaN(pose.Position.Y));

                // Espelhado: o socket vai para o lado oposto do pivô.
                Assert.True(SocketRig.TryResolve(sprite, slot, new Vector2(100f, 100f), new Vector2(-3f, 3f), 0f, out var mirrored));
                Assert.Equal(pose.Position.Y, mirrored.Position.Y, 3);
                Assert.Equal(200f - pose.Position.X, mirrored.Position.X, 3);
            }
        }

        Assert.True(resolved >= 1, "pelo menos um quadro da moeda deve ter o socket 'glint'");
        lab.Exit();
    }

    [Fact]
    public void AtlasTab_Keys_PauseMirrorAndReload()
    {
        var (services, lab) = Open(seed: 33);
        for (var i = 0; i < 20; i++)
            Step(services);

        Step(services, KeyboardKey.Space);
        Assert.True(lab.AtlasPaused);
        var time = lab.CoinPlayer.Time;
        for (var i = 0; i < 30; i++)
            Step(services);
        Assert.Equal(time, lab.CoinPlayer.Time);

        Step(services, KeyboardKey.Space);
        Assert.False(lab.AtlasPaused);
        for (var i = 0; i < 10; i++)
            Step(services);
        Assert.True(lab.CoinPlayer.Time > time);

        Assert.False(lab.AtlasMirrored);
        Step(services, KeyboardKey.M);
        Assert.True(lab.AtlasMirrored);

        var before = lab.AtlasLibrary;
        Step(services, KeyboardKey.R);
        Assert.NotNull(lab.AtlasLibrary);
        Assert.NotSame(before, lab.AtlasLibrary);
        Assert.True(lab.AtlasLoad?.IsLoaded);
        Assert.NotNull(lab.CoinPlayer.Clip);
        lab.Exit();
    }

    [Fact]
    public void AtlasTab_ReachedByKey4_AndExitReleasesEveryTexture()
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 34);
        var lab = new ToonStyleLabScene(services);
        services.Scenes.Go(lab);
        for (var i = 0; i < 60; i++)
            Step(services);

        Assert.Null(lab.AtlasLibrary); // as abas 1-3 nunca tocam no atlas
        Step(services, KeyboardKey.Four);
        Assert.Equal(ToonStyleLabScene.AtlasTabIndex, lab.ActiveTab);
        Step(services);
        Assert.NotNull(lab.AtlasLibrary);
        var library = lab.AtlasLibrary!;
        Assert.True(library.ResidentBytes > 0);

        lab.Exit();
        Assert.Null(lab.AtlasLibrary);
        Assert.Equal(0L, library.ResidentBytes);
        Assert.Null(lab.CoinPlayer.Clip);
    }

    [Fact]
    public void AtlasTab_MissingArt_FallsBackToPlaceholderWithoutThrowing()
    {
        var empty = Path.Combine(Path.GetTempPath(), "alphakids-lab-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(empty);
        try
        {
            var (services, lab) = Open(seed: 35, empty);
            for (var i = 0; i < 30; i++)
                Step(services);

            Assert.NotNull(lab.AtlasLoad);
            var load = lab.AtlasLoad!.Value;
            Assert.Equal(ToonAtlasLoadStatus.NotFound, load.Status);
            Assert.False(load.IsLoaded);
            Assert.Null(lab.CoinPlayer.Clip);
            Assert.Null(lab.GlintPlayer.Clip);
            Assert.Equal(0L, lab.AtlasLibrary!.ResidentBytes);
            lab.Exit();
        }
        finally
        {
            Directory.Delete(empty, recursive: true);
        }
    }

    [Fact]
    public void AtlasTab_ComfortModeKeepsTheAtlasResidentWithinBudget()
    {
        var (services, lab) = Open(seed: 36);
        var library = lab.AtlasLibrary!;
        Assert.True(lab.AtlasLoad?.IsLoaded);

        // Comfort mode keeps the tier, so the atlas stays loaded; players follow the profile without reloading.
        Step(services, KeyboardKey.C);
        Assert.True(lab.ComfortMode);
        Step(services);
        Assert.Same(library, lab.AtlasLibrary);
        Assert.True(library.ResidentBytes <= library.BudgetBytes);
        lab.Exit();
    }
}
