using System.Text.RegularExpressions;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Simulation;
using AlphaKids.Domain.Toon;
using AlphaKids.Domain.Worlds;

namespace AlphaKids.Domain.Tests;

/// <summary>
/// Pacote TA-01 do Programa de Repaginação Toon 2D (docs/toon2d): fundação de domínio — elenco e ilhas rastreáveis às pranchas,
/// registro auditável das pranchas, paleta medida com invariantes de leitura, matriz de tiers, matemática de animação cartum
/// e manifesto de assets validado.
/// </summary>
public sealed partial class StageTA01ToonFoundationTests
{
    // ───────────────────────────── Elenco e ilhas ─────────────────────────────

    [Fact]
    public void Cast_KeysAreUniqueSnakeCaseAndEveryBoardRefIsRegistered()
    {
        Assert.Equal(ToonCastCatalog.All.Count, ToonCastCatalog.All.Select(c => c.Key).Distinct(StringComparer.Ordinal).Count());
        Assert.All(ToonCastCatalog.All, c =>
        {
            Assert.Matches(SnakeCase(), c.Key);
            Assert.False(string.IsNullOrWhiteSpace(c.DisplayName));
            Assert.NotEmpty(c.BoardRefs);
            Assert.All(c.BoardRefs, b => Assert.True(ToonBoardRegistry.Contains(b), $"{c.Key}: prancha {b} não registrada"));
        });
    }

    [Fact]
    public void Cast_ProtagonistsFollowRiggingBoards()
    {
        var p = ToonCastCatalog.Protagonists;
        Assert.Equal(["lala", "lucas", "bia", "tico"], p.Select(c => c.Key).ToArray());
        Assert.Equal([1.5f, 1.5f, 1.4f, 1.5f], p.Select(c => c.HeightInBlocks).ToArray());
        Assert.Equal([150, 120, 120, 120], p.Select(c => c.CoyoteTimeMs).ToArray());
        Assert.Equal(["lala"], p.Where(c => c.CanFly).Select(c => c.Key).ToArray());
        Assert.All(p, c =>
        {
            Assert.True(c.IsPlayable);
            Assert.Equal(0, c.IslandId);
            Assert.Equal(ToonPaletteStatus.MeasuredFromBoard, c.PaletteStatus);
            Assert.InRange(c.SignaturePalette.Count, 3, 8);
            Assert.All(c.SignaturePalette, rgb => Assert.True(rgb <= 0xFFFFFFu));
        });

        Assert.All(ToonCastCatalog.All.Where(c => !c.IsPlayable), c =>
        {
            Assert.Equal(0f, c.HeightInBlocks);
            Assert.Equal(0, c.CoyoteTimeMs);
            Assert.InRange(c.IslandId, 1, 6);
        });
    }

    [Fact]
    public void Rosters_SixIslandsFourPhasesEachWithConsistentRoles()
    {
        Assert.Equal([1, 2, 3, 4, 5, 6], ToonCastCatalog.Islands.Select(r => r.IslandId).ToArray());
        foreach (var roster in ToonCastCatalog.Islands)
        {
            Assert.Equal(
                [$"{roster.IslandId}-A", $"{roster.IslandId}-B", $"{roster.IslandId}-C", $"{roster.IslandId}-D"],
                roster.Phases.Select(ph => ph.Code).ToArray());
            Assert.Equal([0, 1, 2, 3], roster.Phases.Select(ph => ph.ChallengeLevel).ToArray());
            Assert.All(roster.Phases.Where(ph => ph.BoardId is not null), ph => Assert.True(ToonBoardRegistry.Contains(ph.BoardId!)));
            Assert.True(ToonBoardRegistry.Contains(roster.ParallaxBoardId!));
            Assert.True(ToonBoardRegistry.Contains(roster.ModularKitBoardId!));
            Assert.True(ToonBoardRegistry.Contains(roster.WallpaperBoardId!));

            foreach (var host in roster.HostKeys)
            {
                var spec = ToonCastCatalog.Get(host);
                Assert.True(spec.Role is ToonRole.IslandHost or ToonRole.Protagonist, host);
            }

            var expectedBossRole = roster.IslandId == 6 ? ToonRole.FinalBoss : ToonRole.IslandBoss;
            Assert.All(roster.BossKeys, b =>
            {
                var boss = ToonCastCatalog.Get(b);
                Assert.Equal(expectedBossRole, boss.Role);
                Assert.Equal(roster.IslandId, boss.IslandId);
            });

            // Toda ilha tem sub-chefe na fase B (ADR-0032).
            var sub = ToonCastCatalog.Get(roster.SubBossKey!);
            Assert.Equal(ToonRole.SubBoss, sub.Role);
            Assert.Equal(roster.IslandId, sub.IslandId);
        }

        // As 18 fases A, B e C têm prancha registrada (DEC-05 fechada); as 6 fases do chefão ainda serão desenhadas.
        Assert.Equal(24, ToonCastCatalog.AllPhases().Count());
        Assert.All(ToonCastCatalog.AllPhases(), ph => Assert.Equal(ph.IsBossPhase, ph.BoardId is null));
        Assert.Equal(18, ToonCastCatalog.AllPhases().Count(ph => ph.BoardId is not null));
    }

    [Fact]
    public void Rosters_BossPhaseIsShortAndItsArenaFitsOneFixedScreen()
    {
        const int VirtualScreenWidthPx = 1280;
        Assert.Equal(VirtualScreenWidthPx, ToonCastCatalog.BossArenaWidthTiles * ToonCastCatalog.BlockSizePx);

        foreach (var phase in ToonCastCatalog.AllPhases())
        {
            if (!phase.IsBossPhase)
            {
                Assert.Equal(ToonCastCatalog.PhaseWidthTiles, phase.WidthTiles);
                Assert.Equal(0, phase.BossArenaStartTile);
                continue;
            }

            Assert.EndsWith("-D", phase.Code, StringComparison.Ordinal);
            Assert.Equal(ToonCastCatalog.BossPhaseWidthTiles, phase.WidthTiles);
            Assert.True(phase.WidthTiles < ToonCastCatalog.PhaseWidthTiles, phase.Code);
            // O chefão ocupa a segunda metade: a arena começa depois do meio da fase e vai até o fim.
            Assert.InRange(phase.BossArenaStartTile, phase.WidthTiles / 2, phase.WidthTiles - 1);
            Assert.Equal(phase.WidthTiles, phase.BossArenaStartTile + ToonCastCatalog.BossArenaWidthTiles);
        }
    }

    [Fact]
    public void Rosters_SubBossesFollowHenchmenBoardAndBossesMatchBossLoreCatalog()
    {
        string[] subBosses = ["beto_betoneira", "ze_faisca", "tio_tedio", "nando_nuvem_suja", "zuzu_zumbido"];
        for (var island = 1; island <= 5; island++)
        {
            var roster = ToonCastCatalog.RosterFor(island)!;
            Assert.Equal(subBosses[island - 1], roster.SubBossKey);

            var boss = ToonCastCatalog.Get(Assert.Single(roster.BossKeys));
            Assert.Equal(BossLoreCatalog.GetForWorld(island).VillainName, boss.DisplayName);
        }

        // A Ilha 6 tem o Robô-Cofre da prancha 6-B como sub-chefe e o Barão com o Cofre-Aranha na fase final.
        Assert.Equal("robo_cofre", ToonCastCatalog.RosterFor(6)!.SubBossKey);
        Assert.Equal(["barao_aurelio", "cofre_aranha"], ToonCastCatalog.RosterFor(6)!.BossKeys);

        Assert.Null(ToonCastCatalog.RosterFor(7));
        Assert.Throws<KeyNotFoundException>(() => ToonCastCatalog.Get("nao_existe"));
    }

    // ───────────────────────────── Registro de pranchas ─────────────────────────────

    [Fact]
    public void Boards_IdsAndFileNamesAreUnique()
    {
        Assert.Equal(89, ToonBoardRegistry.All.Count);
        Assert.Equal(ToonBoardRegistry.All.Count, ToonBoardRegistry.All.Select(b => b.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(ToonBoardRegistry.All.Count, ToonBoardRegistry.All.Select(b => b.FileName).Distinct(StringComparer.Ordinal).Count());
        Assert.All(ToonBoardRegistry.All, b => Assert.StartsWith("PR-", b.Id, StringComparison.Ordinal));

        // TA-00 concluído: nenhuma prancha pode mentir na extensão (IsMislabeled == false e JPEG real em todas).
        Assert.All(ToonBoardRegistry.All, b =>
        {
            Assert.False(b.IsMislabeled, $"{b.Id} ({b.FileName}): extensão {b.DeclaredFormat} difere do formato real {b.ActualFormat}");
            Assert.Equal(ToonImageFormat.Jpeg, b.ActualFormat);
            Assert.DoesNotContain("..", b.FileName, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Boards_ContainAllSixModularKitsWithoutRedundantV2Duplicates()
    {
        Assert.DoesNotContain(ToonBoardRegistry.All, b => b.Id.EndsWith("-V2", StringComparison.Ordinal));
        for (var island = 1; island <= 6; island++)
        {
            Assert.True(ToonBoardRegistry.TryGet($"PR-B{island}", out var kit));
            Assert.Equal(ToonBoardKind.ModularKit, kit.Kind);
            Assert.Equal(ToonImageFormat.Jpeg, kit.ActualFormat);
            Assert.False(kit.IsMislabeled);
        }
    }

    [Fact]
    public void Boards_EveryBossAndSubBossHasItsOwnAnimationGuide()
    {
        var villains = ToonCastCatalog.All
            .Where(c => c.Role is ToonRole.SubBoss or ToonRole.IslandBoss or ToonRole.FinalBoss)
            .ToList();
        Assert.Equal(13, villains.Count);

        var linked = new HashSet<string>(StringComparer.Ordinal);
        var withoutGuide = new List<string>();
        foreach (var villain in villains)
        {
            var guides = villain.BoardRefs.Where(b => b.StartsWith("PR-RIG-", StringComparison.Ordinal)).ToList();
            if (guides.Count == 0)
            {
                withoutGuide.Add(villain.Key);
            }

            linked.UnionWith(guides);
        }

        // Única pendência conhecida (ADR-0032): o Robô-Cofre só aparece na prancha de fase PR-F6B; falta desenhar a PR-RIG-SUB6.
        // Quando a prancha chegar e for registrada, este teste falha até a lista ficar vazia.
        Assert.Equal(["robo_cofre"], withoutGuide);

        var guideIds = ToonBoardRegistry.All
            .Where(b => b.Id.StartsWith("PR-RIG-CHF", StringComparison.Ordinal) || b.Id.StartsWith("PR-RIG-SUB", StringComparison.Ordinal))
            .Select(b => b.Id)
            .ToList();
        Assert.Equal(13, guideIds.Count);
        Assert.All(guideIds, id => Assert.Contains(id, linked));
    }

    [PrivateArtFact("docs/toons")]
    public void Repository_BoardRegistryMatchesFilesOnDiskAndTheirRealFormats()
    {
        var toonsDir = Path.Combine(FindRepositoryRoot(), "docs", "toons");
        Assert.True(Directory.Exists(toonsDir), "Pasta docs/toons esperada.");

        var files = Directory.GetFiles(toonsDir);
        foreach (var file in files)
        {
            var name = Path.GetFileName(file);
            var spec = ToonBoardRegistry.FindByFileName(name);
            Assert.True(spec is not null, $"Prancha não registrada em ToonBoardRegistry: '{name}'");

            var header = new byte[ToonImageSignature.HeaderLength];
            using (var stream = File.OpenRead(file))
                stream.ReadExactly(header);

            Assert.Equal(spec!.ActualFormat, ToonImageSignature.Detect(header));
        }

        var onDisk = files.Select(f => Path.GetFileName(f).Normalize(System.Text.NormalizationForm.FormC)).ToHashSet(StringComparer.Ordinal);
        Assert.All(ToonBoardRegistry.All, b => Assert.Contains(b.FileName.Normalize(System.Text.NormalizationForm.FormC), onDisk));
    }

    [Theory]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 0, 0, 0, 0, 0, 0, 0 }, ToonImageFormat.Jpeg)]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0 }, ToonImageFormat.Png)]
    [InlineData(new byte[] { 0x52, 0x49, 0x46, 0x46, 1, 2, 3, 4, 0x57, 0x45, 0x42, 0x50 }, ToonImageFormat.WebP)]
    [InlineData(new byte[] { 0x52, 0x49, 0x46, 0x46, 1, 2, 3, 4, 0x57, 0x41, 0x56, 0x45 }, ToonImageFormat.Unknown)]
    [InlineData(new byte[] { 0xFF, 0xD8 }, ToonImageFormat.Unknown)]
    [InlineData(new byte[0], ToonImageFormat.Unknown)]
    public void ImageSignature_DetectsByMagicBytesNotExtension(byte[] header, ToonImageFormat expected)
    {
        Assert.Equal(expected, ToonImageSignature.Detect(header));
    }

    [Theory]
    [InlineData("a.jpg", ToonImageFormat.Jpeg)]
    [InlineData("a.JPEG", ToonImageFormat.Jpeg)]
    [InlineData("a.png", ToonImageFormat.Png)]
    [InlineData("a.webp", ToonImageFormat.WebP)]
    [InlineData("a.kra", ToonImageFormat.Unknown)]
    public void ImageSignature_ExtensionMapping(string fileName, ToonImageFormat expected)
    {
        Assert.Equal(expected, ToonImageSignature.FromExtension(fileName));
    }

    // ───────────────────────────── Paleta ─────────────────────────────

    [Fact]
    public void Palette_ReadingInvariantsAreUntouchedAndTokensTraceable()
    {
        Assert.Equal(ToonPaletteTokens.All.Count, ToonPaletteTokens.All.Select(t => t.Key).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(PindoramaPalette.ZoneACream, SrgbColor.FromHex(ToonPaletteTokens.ReadBackground.Rgb));
        Assert.Equal(0x2B2B2Bu, ToonPaletteTokens.ReadText.Rgb);
        Assert.Equal(0x1A66CCu, ToonPaletteTokens.ReadSyllableA.Rgb);
        Assert.Equal(0xC62828u, ToonPaletteTokens.ReadSyllableB.Rgb);

        Assert.All(ToonPaletteTokens.All, t =>
        {
            Assert.True(t.Rgb <= 0xFFFFFFu);
            Assert.True(
                t.BoardRef == ToonPaletteTokens.Invariant ? t.Key.StartsWith("read.", StringComparison.Ordinal) : ToonBoardRegistry.Contains(t.BoardRef),
                t.Key);
        });

        // Tinta cartum nunca é preto puro e o fundo de leitura nunca é branco puro (BDA).
        Assert.NotEqual(0x000000u, ToonPaletteTokens.Ink.Rgb);
        Assert.True(AccessibilityContrastAudit.IsDyslexiaSoftBackground(ToonPaletteTokens.ReadBackground.Rgb));
        Assert.Equal(ToonPaletteTokens.PortraitLucas, ToonPaletteTokens.PortraitFor("lucas"));
        Assert.Equal(ToonPaletteTokens.LockFace, ToonPaletteTokens.PortraitFor("desconhecido"));
    }

    [Theory]
    [InlineData(0x2B1608u, 0xFBF5E6u, AccessibilityContrastAudit.WcagAaaNormalTextMin)] // tinta × creme de leitura
    [InlineData(0x2B2B2Bu, 0xF9F1DBu, AccessibilityContrastAudit.WcagAaaNormalTextMin)] // texto × creme de UI
    [InlineData(0x2B2B2Bu, 0x93C446u, AccessibilityContrastAudit.WcagAaNormalTextMin)]  // rótulo × verde de ação
    [InlineData(0x2B2B2Bu, 0x2BACB9u, AccessibilityContrastAudit.WcagAaNormalTextMin)]  // rótulo grande × azul de ação (AAA texto grande)
    [InlineData(0x2B2B2Bu, 0xC4935Du, AccessibilityContrastAudit.WcagAaNormalTextMin)]  // rótulo × madeira
    [InlineData(0x935F38u, 0xFAF3DAu, 3.0)]                                             // ícone × face creme (não-texto, WCAG 1.4.11)
    public void Palette_ContrastRulesOfTheArtBibleHold(uint foreground, uint background, double minimum)
    {
        Assert.True(
            AccessibilityContrastAudit.ContrastRatio(foreground, background) >= minimum,
            $"#{foreground:X6} × #{background:X6} abaixo de {minimum}:1");
    }

    [Fact]
    public void Palette_WhiteTextOnActionGreenIsForbidden()
    {
        // Regra da Bíblia de Arte: rótulos sobre botões de ação usam a cor de leitura, nunca branco.
        Assert.True(AccessibilityContrastAudit.ContrastRatio(0xFFFFFFu, ToonPaletteTokens.ActionGreen.Rgb) < AccessibilityContrastAudit.WcagAaLargeTextMin);
    }

    // ───────────────────────────── Matriz de tiers ─────────────────────────────

    [Theory]
    [InlineData(GraphicsQualityTier.Low, ToonRenderTier.Essential)]
    [InlineData(GraphicsQualityTier.Medium, ToonRenderTier.Standard)]
    [InlineData(GraphicsQualityTier.High, ToonRenderTier.Rich)]
    [InlineData(GraphicsQualityTier.Ultra, ToonRenderTier.Showcase)]
    [InlineData(GraphicsQualityTier.Auto, ToonRenderTier.Standard)]
    public void Tiers_MapOneToOneFromHardwareQualityTier(GraphicsQualityTier quality, ToonRenderTier expected)
    {
        Assert.Equal(expected, ToonRenderProfiles.TierFor(quality));
        Assert.Equal(expected, ToonRenderProfiles.Resolve(quality).Tier);
    }

    [Fact]
    public void Tiers_BudgetsGrowMonotonicallyAndEssentialNeedsNoShaders()
    {
        var all = ToonRenderProfiles.All;
        Assert.Equal(4, all.Count);
        Assert.Equal(ToonRenderProfiles.AtlasScales, all.Select(p => p.AtlasScale).ToArray());
        for (var i = 1; i < all.Count; i++)
        {
            Assert.True(all[i].MaxRenderScale >= all[i - 1].MaxRenderScale);
            Assert.True(all[i].CharacterFps >= all[i - 1].CharacterFps);
            Assert.True(all[i].ParallaxLayers >= all[i - 1].ParallaxLayers);
            Assert.True(all[i].MaxParticles > all[i - 1].MaxParticles);
            Assert.True(all[i].DrawCallBudget > all[i - 1].DrawCallBudget);
            Assert.True(all[i].TextureBudgetMb > all[i - 1].TextureBudgetMb);
        }

        var essential = ToonRenderProfiles.ForTier(ToonRenderTier.Essential);
        Assert.False(essential.InkBoil || essential.PaperGrain || essential.FilmGrainAndVignette || essential.Lighting2D || essential.SecondaryMotion);
        Assert.Equal(CartoonMotion.OnTwos, essential.CharacterFps);
        Assert.All(all, p => Assert.Equal(1f, p.MotionAmplitude));
    }

    [Fact]
    public void Tiers_ComfortModeRemovesVestibularTriggersWithoutLoweringFidelity()
    {
        foreach (var tier in Enum.GetValues<ToonRenderTier>())
        {
            var normal = ToonRenderProfiles.ForTier(tier);
            var comfort = ToonRenderProfiles.ApplyComfort(normal);
            Assert.False(comfort.ScreenShake);
            Assert.False(comfort.InkBoil);
            Assert.False(comfort.FilmGrainAndVignette);
            Assert.Equal(ToonRenderProfiles.ComfortMotionAmplitude, comfort.MotionAmplitude);
            Assert.Equal(normal.AtlasScale, comfort.AtlasScale);
            Assert.Equal(normal.CharacterFps, comfort.CharacterFps);
            Assert.Equal(normal.ParallaxLayers, comfort.ParallaxLayers);
        }

        Assert.False(ToonRenderProfiles.Resolve(GraphicsQualityTier.Ultra, comfortMode: true).ScreenShake);
    }

    [Fact]
    public void Tiers_DynamicDownshiftStepsAreGradual()
    {
        var showcase = ToonRenderProfiles.ForTier(ToonRenderTier.Showcase);
        Assert.Equal(showcase, ToonRenderProfiles.ApplyDownshift(showcase, 0));

        var l1 = ToonRenderProfiles.ApplyDownshift(showcase, 1);
        Assert.Equal(ToonRenderTier.Showcase, l1.Tier);
        Assert.False(l1.FilmGrainAndVignette);
        Assert.False(l1.InkBoil);
        Assert.Equal(showcase.MaxParticles, l1.MaxParticles);

        var l2 = ToonRenderProfiles.ApplyDownshift(showcase, 2);
        Assert.Equal(showcase.MaxParticles / 2, l2.MaxParticles);
        Assert.Equal(showcase.ParallaxLayers - 1, l2.ParallaxLayers);
        Assert.False(l2.SecondaryMotion);
        Assert.False(l2.Lighting2D);

        Assert.Equal(ToonRenderTier.Rich, ToonRenderProfiles.ApplyDownshift(showcase, 3).Tier);
        Assert.Equal(ToonRenderTier.Essential, ToonRenderProfiles.ApplyDownshift(showcase, 4).Tier);
        Assert.Equal(ToonRenderTier.Essential, ToonRenderProfiles.ApplyDownshift(ToonRenderProfiles.ForTier(ToonRenderTier.Essential), 3).Tier);
        Assert.Equal(ToonRenderTier.Essential, ToonRenderProfiles.ApplyDownshift(showcase, 99).Tier);
    }

    [Fact]
    public void Tiers_FromFeaturesFollowsTheExistingHardwareAdvisor()
    {
        var rich = HardwareTierAdvisor.BuildPresetFeatures(GraphicsQualityTier.High, isIntegratedOrSoftwareGpu: false);
        Assert.Equal(ToonRenderTier.Rich, ToonRenderProfiles.FromFeatures(rich).Tier);

        var throttled = rich with { DynamicDownshiftLevel = 3 };
        Assert.Equal(ToonRenderTier.Standard, ToonRenderProfiles.FromFeatures(throttled).Tier);
    }

    // ───────────────────────────── Movimento cartum ─────────────────────────────

    [Theory]
    [InlineData(-0.6f)]
    [InlineData(-0.25f)]
    [InlineData(0f)]
    [InlineData(0.3f)]
    [InlineData(0.8f)]
    public void Motion_SquashAndStretchPreservesArea(float stretch)
    {
        var s = CartoonMotion.SquashStretch(stretch);
        Assert.Equal(1f, s.X * s.Y, 4);
        Assert.Equal(1f + stretch, s.Y, 4);
    }

    [Fact]
    public void Motion_SquashAndStretchIsClampedAndNaNSafe()
    {
        Assert.Equal(CartoonMotion.SquashStretch(CartoonMotion.MaxStretch), CartoonMotion.SquashStretch(5f));
        Assert.Equal(CartoonMotion.SquashStretch(CartoonMotion.MaxSquash), CartoonMotion.SquashStretch(-5f));
        Assert.Equal(CartoonMotion.SquashStretch(0f), CartoonMotion.SquashStretch(float.NaN));
    }

    [Fact]
    public void Motion_OnTwosHoldsEachDrawingForFiveFramesAt60Fps()
    {
        for (var frame = 0; frame < 240; frame++)
        {
            var t = frame / 60f;
            Assert.Equal(frame / 5, CartoonMotion.DrawingStep(t, CartoonMotion.OnTwos));
            Assert.Equal(frame / 5 / 12f, CartoonMotion.QuantizeTime(t, CartoonMotion.OnTwos), 5);
        }

        Assert.Equal(0, CartoonMotion.DrawingStep(-1f, 12));
        Assert.Equal(0, CartoonMotion.DrawingStep(float.NaN, 12));
        Assert.Throws<ArgumentOutOfRangeException>(() => CartoonMotion.DrawingStep(1f, 0));
    }

    [Fact]
    public void Motion_FrameIndexLoopsOrHoldsLastDrawing()
    {
        Assert.Equal(0, CartoonMotion.FrameIndex(0f, 12, 4));
        Assert.Equal(1, CartoonMotion.FrameIndex(1f / 12f, 12, 4));
        Assert.Equal(1, CartoonMotion.FrameIndex(5f / 12f, 12, 4));
        Assert.Equal(3, CartoonMotion.FrameIndex(5f / 12f, 12, 4, loop: false));
        Assert.Throws<ArgumentOutOfRangeException>(() => CartoonMotion.FrameIndex(1f, 12, 0));
    }

    [Fact]
    public void Motion_AnticipationOvershootCurveHasCanonicalShape()
    {
        Assert.Equal(0f, CartoonMotion.AnticipateOvershoot(0f), 5);
        Assert.Equal(1f, CartoonMotion.AnticipateOvershoot(1f), 5);
        Assert.Equal(-0.12f, CartoonMotion.AnticipateOvershoot(0.2f), 5);
        Assert.Equal(1.10f, CartoonMotion.AnticipateOvershoot(0.7f), 5);

        var samples = Enumerable.Range(0, 201).Select(i => CartoonMotion.AnticipateOvershoot(i / 200f)).ToArray();
        Assert.Equal(-0.12f, samples.Min(), 4);
        Assert.Equal(1.10f, samples.Max(), 4);
        Assert.Equal(1f, CartoonMotion.AnticipateOvershoot(float.NaN), 5);
    }

    [Fact]
    public void Motion_InkBoilIsDeterministicBoundedAndStepped()
    {
        var a = CartoonMotion.BoilOffset(7, 10, 3, 2f);
        Assert.Equal(a, CartoonMotion.BoilOffset(7, 10, 3, 2f));
        Assert.InRange(a.X, -2f, 2f);
        Assert.InRange(a.Y, -2f, 2f);

        var distinct = Enumerable.Range(0, 12).Select(step => CartoonMotion.BoilOffset(7, step, 3, 2f)).Distinct().Count();
        Assert.True(distinct >= 10, "o traço deve variar entre passos de desenho");
        Assert.Equal(System.Numerics.Vector2.Zero, CartoonMotion.BoilOffset(7, 10, 3, 0f));
        Assert.Equal(System.Numerics.Vector2.Zero, CartoonMotion.BoilOffset(7, 10, 3, float.NaN));
    }

    [Fact]
    public void Motion_IrisClosesMonotonicallyAndOpenRadiusCoversTheScreen()
    {
        var open = CartoonMotion.IrisOpenRadius(1280f, 720f, 640f, 360f);
        Assert.True(open >= MathF.Sqrt((640f * 640f) + (360f * 360f)));
        Assert.Equal(open, CartoonMotion.IrisRadius(0f, open), 3);
        Assert.Equal(0f, CartoonMotion.IrisRadius(1f, open), 3);

        var previous = float.MaxValue;
        for (var i = 0; i <= 50; i++)
        {
            var r = CartoonMotion.IrisRadius(i / 50f, open);
            Assert.True(r <= previous + 1e-3f);
            previous = r;
        }

        var corner = CartoonMotion.IrisOpenRadius(1280f, 720f, 100f, 600f);
        Assert.True(corner >= MathF.Sqrt((1180f * 1180f) + (600f * 600f)));
        Assert.Equal(0f, CartoonMotion.IrisRadius(float.NaN, open), 3);
    }

    [Fact]
    public void Motion_ElasticSmearAndHopHelpersBehave()
    {
        Assert.Equal(1f, CartoonMotion.ElasticSettle(0f));
        Assert.True(MathF.Abs(CartoonMotion.ElasticSettle(0.8f)) < 0.01f);
        Assert.Equal(0f, CartoonMotion.ElasticSettle(5f));

        Assert.Equal(0f, CartoonMotion.SmearStretch(500f));
        Assert.True(CartoonMotion.SmearStretch(1800f) > 0f);
        Assert.Equal(0.6f, CartoonMotion.SmearStretch(100_000f), 5);

        Assert.Equal(0f, CartoonMotion.HopArc(0f), 5);
        Assert.Equal(1f, CartoonMotion.HopArc(0.5f), 5);
        Assert.Equal(0f, CartoonMotion.HopArc(1f), 5);
    }

    // ───────────────────────────── Manifesto de assets ─────────────────────────────

    private const string ValidManifestJson = """
        {
          "schema_version": 1,
          "assets": [
            { "id": "chr_lala_idle", "kind": "character", "board_ref": "PR-RIG-LALA", "status": "planned",
              "frames": 8, "fps": 12, "variants": [1, 1.5], "sockets": ["mouth", "wing_r"] },
            { "id": "ui_btn_round_wood", "kind": "ui", "board_ref": "PR-G3", "status": "final",
              "variants": [1, 1.5, 2, 3] },
            { "id": "vfx_burst_star", "kind": "vfx", "board_ref": "PR-G2", "status": "placeholder",
              "frames": 6, "fps": 24 },
            { "id": "chr_lala_expressions", "kind": "character", "board_ref": "PR-ELENCO", "status": "planned",
              "frames": 6, "fps": 0 }
          ]
        }
        """;

    [Fact]
    public void Manifest_ValidSampleParsesAndPassesAllRules()
    {
        var manifest = ToonAssetManifest.Parse(ValidManifestJson);
        Assert.Equal(4, manifest.Assets.Count);
        Assert.Equal(ToonAssetKind.Character, manifest.Assets[0].Kind);
        Assert.Equal(ToonAssetStatus.Final, manifest.Assets[1].Status);
        Assert.Equal([1f], manifest.Assets[2].Variants);
        Assert.Empty(ToonAssetManifestValidator.Validate(manifest));

        var roundTrip = ToonAssetManifest.Parse(manifest.ToJson());
        Assert.Equal(manifest.Assets.Select(a => a.Id), roundTrip.Assets.Select(a => a.Id));
        Assert.Empty(ToonAssetManifestValidator.Validate(roundTrip));
    }

    [Fact]
    public void Manifest_EveryRuleViolationIsReported()
    {
        var manifest = new ToonAssetManifest
        {
            SchemaVersion = 2,
            Assets =
            [
                new ToonAssetEntry { Id = "chr_dup", Kind = ToonAssetKind.Character, BoardRef = "PR-ELENCO" },
                new ToonAssetEntry { Id = "chr_dup", Kind = ToonAssetKind.Character, BoardRef = "PR-ELENCO" },
                new ToonAssetEntry { Id = "lala_idle", Kind = ToonAssetKind.Character, BoardRef = "PR-ELENCO" },
                new ToonAssetEntry { Id = "Ui-Bad", Kind = ToonAssetKind.Ui, BoardRef = "PR-G3" },
                new ToonAssetEntry { Id = "ui_unknown_board", Kind = ToonAssetKind.Ui, BoardRef = "PR-NAO-EXISTE" },
                new ToonAssetEntry { Id = "prop_static_fps", Kind = ToonAssetKind.Prop, BoardRef = "PR-B1", Fps = 12 },
                new ToonAssetEntry { Id = "vfx_bad_fps", Kind = ToonAssetKind.Vfx, BoardRef = "PR-G2", Frames = 4, Fps = 30 },
                new ToonAssetEntry { Id = "bg_no_1x", Kind = ToonAssetKind.Backdrop, BoardRef = "PR-PLX-1", Variants = [2f] },
                new ToonAssetEntry { Id = "tile_bad_variant", Kind = ToonAssetKind.Tileset, BoardRef = "PR-B1", Variants = [1f, 4f] },
                new ToonAssetEntry { Id = "ui_final_partial", Kind = ToonAssetKind.Ui, BoardRef = "PR-G3", Status = ToonAssetStatus.Final },
                new ToonAssetEntry { Id = "chr_bad_socket", Kind = ToonAssetKind.Character, BoardRef = "PR-ELENCO", Sockets = ["Mão"] },
                new ToonAssetEntry { Id = "prop_zero_frames", Kind = ToonAssetKind.Prop, BoardRef = "PR-B1", Frames = 0 },
                new ToonAssetEntry { Id = "prop_bad_wp", Kind = ToonAssetKind.Prop, BoardRef = "PR-B1", WorkPackage = "sprint-3" },
            ],
        };

        var errors = ToonAssetManifestValidator.Validate(manifest);
        Assert.Contains(errors, e => e.Contains("schema_version", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("chr_dup: ID duplicado", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("lala_idle:", StringComparison.Ordinal) && e.Contains("chr_", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("Ui-Bad:", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("ui_unknown_board:", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("prop_static_fps:", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("vfx_bad_fps:", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("bg_no_1x:", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("tile_bad_variant:", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("ui_final_partial:", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("chr_bad_socket:", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("prop_zero_frames:", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("prop_bad_wp:", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("""{ "schema_version": 1, "assets": [ { "kind": "ui", "board_ref": "PR-G3" } ] }""")]
    [InlineData("""{ "schema_version": 1, "assets": [ { "id": "ui_x", "kind": "banana", "board_ref": "PR-G3" } ] }""")]
    [InlineData("null")]
    public void Manifest_MalformedJsonIsRejectedAsFormatException(string json)
    {
        Assert.Throws<FormatException>(() => ToonAssetManifest.Parse(json));
    }

    [PrivateArtFact("art/manifest/toon_assets.json")]
    public void Repository_ArtManifestIsValid()
    {
        var path = Path.Combine(FindRepositoryRoot(), "art", "manifest", "toon_assets.json");
        Assert.True(File.Exists(path), "Manifesto art/manifest/toon_assets.json esperado.");

        var manifest = ToonAssetManifest.Parse(File.ReadAllText(path));
        Assert.NotEmpty(manifest.Assets);
        Assert.Empty(ToonAssetManifestValidator.Validate(manifest));

        // Todo protagonista tem pelo menos um asset planejado no manifesto (rastreabilidade elenco → produção).
        Assert.All(ToonCastCatalog.Protagonists, c =>
            Assert.Contains(manifest.Assets, a => a.Id.StartsWith($"chr_{c.Key}_", StringComparison.Ordinal)));
    }

    private static string FindRepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AlphaKids.sln")))
            dir = dir.Parent;

        Assert.NotNull(dir);
        return dir!.FullName;
    }

    [GeneratedRegex("^[a-z0-9]+(_[a-z0-9]+)*$")]
    private static partial Regex SnakeCase();
}
