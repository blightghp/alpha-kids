using System.Xml.Linq;
using AlphaKids.Domain.Common;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;

namespace AlphaKids.Game.Tests;

public sealed class SceneManagerAndStageP01Tests
{
    [Fact]
    public void SceneManager_PushDuringDraw_DoesNotThrowCollectionModified_AndActivatesOverlayCleanly()
    {
        var log = new List<string>();
        var manager = new SceneManager(drawFadeOverlay: _ => { });
        manager.OnSceneTransition = (action, name) => log.Add($"{action}:{name}");

        StubScene? overlay = null;
        var pushed = false;
        var baseScene = new StubScene(
            "Base",
            onEnter: () => log.Add("Base.Enter"),
            onExit: () => log.Add("Base.Exit"),
            onDraw: () =>
            {
                log.Add("Base.Draw");
                if (!pushed)
                {
                    pushed = true;
                    overlay = new StubScene(
                        "ParentalGate",
                        onEnter: () => log.Add("Overlay.Enter"),
                        onExit: () => log.Add("Overlay.Exit"),
                        onDraw: () => log.Add("Overlay.Draw"));
                    // Reproduces exact v2.0.0 P0 crash: IMGUI button calls Push() inside Draw()
                    manager.Push(overlay);
                }
            });

        manager.Go(baseScene);
        Assert.Same(baseScene, manager.Current);
        Assert.Equal(1, manager.StackDepth);

        // Must NOT throw InvalidOperationException: Collection was modified!
        manager.Draw();

        Assert.NotNull(overlay);
        Assert.Same(overlay, manager.Current);
        Assert.Equal(2, manager.StackDepth);
        Assert.Contains("Overlay.Enter", log);

        // Second Draw renders both base and overlay without exception
        manager.Draw();
        Assert.Contains("Overlay.Draw", log);
    }

    [Fact]
    public void SceneManager_PopAndGoDuringDraw_ExecutesAtomicallyWithoutReentrancyCrash()
    {
        var manager = new SceneManager(drawFadeOverlay: _ => { });
        var events = new List<string>();

        var baseScene = new StubScene("Splash", onExit: () => events.Add("Splash.Exit"));
        var targetScene = new StubScene("Educator", onEnter: () => events.Add("Educator.Enter"));
        var popped = false;
        var overlay = new StubScene(
            "ParentalGate",
            onExit: () => events.Add("Gate.Exit"),
            onDraw: () =>
            {
                if (!popped)
                {
                    popped = true;
                    manager.Pop();
                    manager.Go(targetScene);
                }
            });

        manager.Go(baseScene);
        manager.Push(overlay);
        Assert.Equal(2, manager.StackDepth);

        // Pop + Go called inside Draw must execute after snapshot finishes
        manager.Draw();
        Assert.Equal(1, manager.StackDepth);
        Assert.Same(baseScene, manager.Current);
        Assert.True(manager.IsTransitioning);
        Assert.Contains("Gate.Exit", events);

        // Advance fade-out so Go() completes cleanly
        for (var i = 0; i < 30; i++)
            manager.Update(1f / 60f);

        Assert.Same(targetScene, manager.Current);
        Assert.Contains("Splash.Exit", events);
        Assert.Contains("Educator.Enter", events);
    }

    [Fact]
    public void SceneManager_Draw_IsolatesInputInteractionToTopmostOverlayOnly()
    {
        var manager = new SceneManager(drawFadeOverlay: _ => { });
        bool? baseInteractive = null;
        bool? overlayInteractive = null;

        var baseScene = new StubScene("WorldMap", onDraw: () => baseInteractive = Input.InteractionEnabled);
        var overlay = new StubScene("ParentalGate", onDraw: () => overlayInteractive = Input.InteractionEnabled);

        manager.Go(baseScene);
        manager.Push(overlay);
        manager.Draw();

        Assert.False(baseInteractive);
        Assert.True(overlayInteractive);
        Assert.True(Input.InteractionEnabled); // Restored cleanly after Draw()
    }

    [Fact]
    public void SceneManager_Draw_AllocatesZeroHeapBytesInSteadyState()
    {
        var manager = new SceneManager(drawFadeOverlay: _ => { });
        manager.Go(new StubScene("Base"));
        manager.Push(new StubScene("Overlay"));

        // Clear fade and warm up JIT/buffers
        for (var i = 0; i < 30; i++)
            manager.Update(1f / 60f);
        manager.Draw();

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 120; i++)
            manager.Draw();
        var delta = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, delta);
    }

    [Fact]
    public void SceneManager_Shutdown_ExitsInLifoOrderEvenWhenExitCallsPop()
    {
        var manager = new SceneManager(drawFadeOverlay: _ => { });
        var order = new List<string>();

        var baseScene = new StubScene("Base", onExit: () => order.Add("Base"));
        var overlay = new StubScene("Overlay", onExit: () =>
        {
            order.Add("Overlay");
            manager.Pop(); // Re-entrant call during shutdown must not throw
        });

        manager.Go(baseScene);
        manager.Push(overlay);
        manager.Shutdown();

        Assert.Equal(["Overlay", "Base"], order);
        Assert.Equal(0, manager.StackDepth);
    }

    [Fact]
    public void Fonts_BuildPortugueseCodepoints_IncludesRightArrowAndInlineFallbackDetectsArrows()
    {
        var codepoints = Fonts.BuildPortugueseCodepoints();
        var set = new HashSet<int>(codepoints);

        Assert.Contains(0x2192, set); // → (error pattern & ladder arrow)
        Assert.Contains('Ç', set);
        Assert.Contains('ã', set);
        Assert.Contains('é', set);

        Assert.True(Text.ContainsInlineArrow("PATO → GATO"));
        Assert.True(Text.ContainsInlineArrow("b ← d"));
        Assert.False(Text.ContainsInlineArrow("PATO > GATO"));
    }

    [Fact]
    public void SingleSourceOfTruth_VersionInDirectoryBuildProps_MatchesRuntimeAndHasNoDuplicates()
    {
        var repoRoot = FindRepoRoot();
        var propsPath = Path.Combine(repoRoot, "Directory.Build.props");
        var propsDoc = XDocument.Load(propsPath);
        var prefix = propsDoc.Descendants("VersionPrefix").Single().Value.Trim();
        var suffix = propsDoc.Descendants("VersionSuffix").SingleOrDefault()?.Value.Trim();
        var propsVersion = string.IsNullOrEmpty(suffix) ? prefix : $"{prefix}-{suffix}";

        Assert.Empty(propsDoc.Descendants("Version"));
        Assert.Equal(propsVersion, AppVersionInfo.Current);
        Assert.Equal(prefix + ".0", propsDoc.Descendants("AssemblyVersion").Single().Value.Trim());
        Assert.Equal(prefix + ".0", propsDoc.Descendants("FileVersion").Single().Value.Trim());

        // AlphaKids.Game.csproj must NOT duplicate the version
        var gameCsproj = XDocument.Load(Path.Combine(repoRoot, "src", "AlphaKids.Game", "AlphaKids.Game.csproj"));
        Assert.Empty(gameCsproj.Descendants("Version"));
        Assert.Empty(gameCsproj.Descendants("VersionPrefix"));

        // installer/AlphaKids.iss must NOT hardcode a literal MyAppVersion string
        var iss = File.ReadAllText(Path.Combine(repoRoot, "installer", "AlphaKids.iss"));
        Assert.DoesNotContain("#define MyAppVersion \"", iss, StringComparison.Ordinal);
        Assert.Contains("GetStringFileInfo", iss, StringComparison.Ordinal);
        Assert.Contains("VersionScheme", iss, StringComparison.Ordinal);

        // Directory.Build.props NoWarn must not contain duplicate codes
        var noWarn = propsDoc.Descendants("NoWarn").FirstOrDefault()?.Value ?? "";
        var codes = noWarn.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(c => !c.StartsWith("$(", StringComparison.Ordinal))
            .ToList();
        Assert.Equal(codes.Count, codes.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AlphaKids.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }

        throw new InvalidOperationException("Could not locate AlphaKids.sln.");
    }

    private sealed class StubScene(
        string name,
        Action? onEnter = null,
        Action? onExit = null,
        Action? onUpdate = null,
        Action? onDraw = null) : IScene
    {
        public string Name { get; } = name;
        public void Enter() => onEnter?.Invoke();
        public void Exit() => onExit?.Invoke();
        public void Update(float dt) => onUpdate?.Invoke();
        public void Draw() => onDraw?.Invoke();
    }
}
