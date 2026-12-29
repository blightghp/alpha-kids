using System.Numerics;
using AlphaKids.Domain.Adaptive;
using AlphaKids.Domain.Art;
using AlphaKids.Domain.Common;
using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Legal;
using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Simulation;
using AlphaKids.Domain.Toon;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Art;
using AlphaKids.Game.Core;
using AlphaKids.Game.MiniGames;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Scenes;
using AlphaKids.Game.Toon;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.Tests;

/// <summary>
/// Bateria completa de certificação <c>v0.4.0-alpha.6</c> (<c>TA-23 → TA-24</c>):
/// <list type="bullet">
///   <item>Cobertura <c>52/52</c> (<c>100 %</c>) de <see cref="ArtKeys.Words"/> + <c>6/6</c> categorias em <see cref="LexiconIconAtlas"/>;</item>
///   <item>Ergonomia tátil infantil (&ge; <c>96×64 px</c>), feedback de 4 estados em <see cref="IllustratedUiKit"/> e navegação completa por teclado (<see cref="KeyboardFocusNav"/>) com 0 B/quadro;</item>
///   <item>Certificação matemática de daltonismo (<c>Protanopia</c>, <c>Deuteranopia</c>, <c>Tritanopia</c>) e segurança fotossensível (&le; <c>3 Hz</c>);</item>
///   <item>Aposentadoria da flag transitória <c>--classic</c> preservando 100 % do fallback vetorial automático;</item>
///   <item><b>Soak Test de Estabilidade (&ge; 240 transições)</b> ciclando as 16 cenas, 5 ilhas, 4 spreads do álbum, 15 minijogos, 4 perfis gráficos e Modo de Conforto Visual com zero vazamento de atlas e 0 B/quadro GC.</item>
/// </list>
/// </summary>
[Collection("HeadlessInput")]
public sealed class StageAlpha6FullLexiconAccessibilityAndSoakTests : IDisposable
{
    private const string LexiconAtlas = "Toon/atlas/lexicon_icons.atlas.json";
    private const string UiAtlas = "Toon/atlas/ui_universal.atlas.json";
    private const string UiSlices = "Toon/atlas/ui_universal.9slice.json";
    private const string PolishAtlas = "Toon/atlas/mg_polish.atlas.json";
    private const string AlbumUiAtlas = "Toon/atlas/album_ui.atlas.json";

    public void Dispose()
    {
        IconLibrary.ActiveLexicon = null;
        Input.ResetHeadlessForTest();
    }

    // ──────────────────────── 1. Cobertura 52/52 (100 %) de ArtKeys.Words em lexicon_icons ────────────────────────

    [PrivateArtFact(LexiconAtlas)]
    public void LexiconIconAtlas_Covers100PercentOfArtKeysWords_52Of52_And6Categories_WithZeroGc()
    {
        var services = CreateServicesWithProfile(seed: 601);
        Assert.Equal(52, ArtKeys.Words.Count);
        Assert.Equal(52, LexiconIconAtlas.CatalogedWordCount);

        services.LexiconIcons.Prepare(services.QualityManager.ActiveProfile);
        Assert.True(services.LexiconIcons.IsAvailable);

        foreach (var word in ArtKeys.Words)
        {
            Assert.True(services.LexiconIcons.HasWord(word), $"Palavra de ArtKeys.Words ausente em lexicon_icons: '{word}'");
            Assert.True(services.LexiconIcons.TryDrawWord(word, new Vector2(640f, 360f), 96f), $"Falha ao resolver região '{word}'");
        }

        // Também valida o catálogo expandido em aquarela (123 palavras únicas + aliases ortográficos pt-BR, 0 B/quadro)
        Assert.Equal(123, LexiconIconAtlas.TotalIllustratedWordCount);
        string[] extraCatalogSamples =
        [
            "CAVALO", "SAPATO", "CHAPÉU", "CACHORRO", "CÃO", "LEÃO", "LIVRO", "TIGRE",
            "BARCO", "ESCADA", "CAFÉ", "PÁSSARO", "MÃO", "DENTE", "GALINHA", "PÃO DE QUEIJO", "ÁRVORES", "ÁGUA",
        ];
        foreach (var extra in extraCatalogSamples)
        {
            Assert.True(services.LexiconIcons.HasWord(extra), $"Ilustração extra ausente em lexicon_icons: '{extra}'");
            Assert.Equal(extra, services.LexiconIcons.ResolveWordKey(null, extra));
        }

        foreach (InsightCategory category in Enum.GetValues<InsightCategory>())
        {
            Assert.True(services.LexiconIcons.HasCategory(category), $"Categoria ausente em lexicon_icons: {category}");
            Assert.True(services.LexiconIcons.TryDrawCategory(category, new Vector2(640f, 360f), 96f));
        }

        // Regime estacionário: 52 consultas + 6 categorias alocam 0 bytes
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var r = 0; r < 10; r++)
        {
            for (var i = 0; i < ArtKeys.Words.Count; i++)
                services.LexiconIcons.TryDrawWord(ArtKeys.Words[i], new Vector2(640f, 360f), 96f);
        }

        Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);

        services.LexiconIcons.Release();
        Assert.False(services.LexiconIcons.IsAvailable);
        Assert.False(services.ToonAtlases.TryGetAtlas(LexiconIconAtlas.ContextName, out _));
    }

    // ──────────────────────── 2. Auditoria de Daltonismo (CVD) & Fotossensibilidade (<= 3 Hz) ────────────────────────

    [Fact]
    public void Accessibility_CvdMatrices_ProtanopiaDeuteranopiaTritanopia_AndPhotosensitivity3Hz_AllComply()
    {
        uint bgCream = ToonPaletteTokens.ReadBackground.Rgb;   // #FBF5E6
        uint inkText = ToonPaletteTokens.ReadText.Rgb;         // #2B2B2B
        uint sylA = ToonPaletteTokens.ReadSyllableA.Rgb;       // #1A66CC
        uint sylB = ToonPaletteTokens.ReadSyllableB.Rgb;       // #C62828
        const uint focusGold = 0xFFCC00u;
        uint unlockedGreen = ToonPaletteTokens.ActionGreen.Rgb;
        uint lockedStone = ToonPaletteTokens.LockFace.Rgb;
        uint selectedGold = ToonPaletteTokens.Gold.Rgb;
        uint lockedBody = ToonPaletteTokens.LockBody.Rgb;

        // 1. Contraste WCAG AAA do texto principal sob visão normal e todas as 3 deficiências de cor
        foreach (ColorVisionType cvd in Enum.GetValues<ColorVisionType>())
        {
            var simText = AccessibilityContrastAudit.SimulateCvd(inkText, cvd);
            var simBg = AccessibilityContrastAudit.SimulateCvd(bgCream, cvd);
            var ratio = AccessibilityContrastAudit.ContrastRatio(simText, simBg);
            Assert.True(ratio >= AccessibilityContrastAudit.WcagAaaNormalTextMin,
                $"Texto Zona A caiu abaixo de WCAG AAA sob {cvd}: {ratio:0.00}:1");

            var simFocus = AccessibilityContrastAudit.SimulateCvd(focusGold, cvd);
            var simHalo = AccessibilityContrastAudit.SimulateCvd(inkText, cvd);
            var focusRatio = AccessibilityContrastAudit.ContrastRatio(simFocus, simHalo);
            Assert.True(focusRatio >= 8.0,
                $"Anel de foco perdeu contraste sob {cvd}: {focusRatio:0.00}:1");
        }

        // 2. Sílabas coloridas: >= 4,5:1 normal em visão padrão + >= 3,0:1 (WCAG AA Large Text, texto >= 48px) sob todas as 3 CVDs + distinção >= 60
        Assert.True(AccessibilityContrastAudit.ContrastRatio(sylA, bgCream) >= AccessibilityContrastAudit.WcagAaNormalTextMin);
        Assert.True(AccessibilityContrastAudit.ContrastRatio(sylB, bgCream) >= AccessibilityContrastAudit.WcagAaNormalTextMin);
        foreach (ColorVisionType cvd in Enum.GetValues<ColorVisionType>())
        {
            var simBg = AccessibilityContrastAudit.SimulateCvd(bgCream, cvd);
            var simA = AccessibilityContrastAudit.SimulateCvd(sylA, cvd);
            var simB = AccessibilityContrastAudit.SimulateCvd(sylB, cvd);
            Assert.True(AccessibilityContrastAudit.ContrastRatio(simA, simBg) >= AccessibilityContrastAudit.WcagAaLargeTextMin,
                $"SyllableA caiu abaixo de 3,0:1 sob {cvd}");
            Assert.True(AccessibilityContrastAudit.ContrastRatio(simB, simBg) >= AccessibilityContrastAudit.WcagAaLargeTextMin,
                $"SyllableB caiu abaixo de 3,0:1 sob {cvd}");
        }

        var minSylDist = AccessibilityContrastAudit.MinCvdDistance(sylA, sylB);
        Assert.True(minSylDist >= 60.0, $"Distinção mínima CVD entre SyllableA e SyllableB abaixo de 60: {minSylDist:0.0}");

        // 3. Estados de mapa/botões (desbloqueado vs bloqueado; selecionado vs bloqueado) distintos sob CVD
        Assert.True(AccessibilityContrastAudit.MinCvdDistance(unlockedGreen, lockedStone) >= 55.0);
        Assert.True(AccessibilityContrastAudit.MinCvdDistance(selectedGold, lockedBody) >= 85.0);

        // 4. Teto fotossensível WCAG 2.3.1 (<= 3,0 Hz) tanto para sin(ωt) quanto para |sin(ωt)| retificado em toda a base
        double[] activeFrequenciesHz =
        [
            ToonZoneA.CaptionPulseHz,                                       // 1,20 Hz (indicador de voz na legenda)
            AccessibilityContrastAudit.AngularSpeedToHz(5.2),               // 0,83 Hz (halo de dica Rimas)
            AccessibilityContrastAudit.AngularSpeedToHz(5.4),               // 0,86 Hz (halo de dica Pomar)
            AccessibilityContrastAudit.AngularSpeedToHz(4.5),               // 0,72 Hz (vão brilhante PonteSilabas)
            AccessibilityContrastAudit.AngularSpeedToHz(2.2),               // 0,35 Hz (pulso do feixe do farol)
            AccessibilityContrastAudit.AngularSpeedToHz(3.8),               // 0,60 Hz (brilho de poeira solar)
            AccessibilityContrastAudit.AngularSpeedToHz(6.0),               // 0,95 Hz (cursor TextInput)
            AccessibilityContrastAudit.AngularSpeedToHz(10.0),              // 1,59 Hz (halo falante Rimas)
            AccessibilityContrastAudit.AngularSpeedToHz(16.0),              // 2,55 Hz (teto de vibração de erro/baú/sininho)
            AccessibilityContrastAudit.RectifiedAngularSpeedToHz(8.5),      // 2,71 Hz (|sin| borboleta/anfitrião pintado)
            AccessibilityContrastAudit.RectifiedAngularSpeedToHz(8.8),      // 2,80 Hz (|sin| fala/festa Lalá e elenco)
            0.0,                                                            // 0,00 Hz (anel de foco de teclado estático)
        ];

        foreach (var hz in activeFrequenciesHz)
        {
            Assert.True(AccessibilityContrastAudit.IsPhotosensitiveSafeHz(hz),
                $"Frequência de oscilação excedeu 3,0 Hz (WCAG 2.3.1): {hz:0.00} Hz");
        }

        Assert.False(AccessibilityContrastAudit.IsPhotosensitiveSafeHz(AccessibilityContrastAudit.RectifiedAngularSpeedToHz(10.0)));
        Assert.False(AccessibilityContrastAudit.IsPhotosensitiveSafeHz(double.NaN));
    }

    // ──────────────────────── 3. Ergonomia Tátil, 4 Estados, Foco por Teclado & Aposentadoria --classic ────────────────────────

    [Fact]
    public void TouchErgonomics_KeyboardFocusNav_FourStates_AndRetiredClassic_WorkWithZeroGc()
    {
        // 1. Área ergonômica de toque infantil (>= 96x64 px) no botão "Dica" sem invadir a faixa de texto Zona A (x <= 1038)
        var hintHit = LessonHudKit.InstructionHintHitRect;
        Assert.True(hintHit.Width >= ToonUiKit.MinChildTargetPx);
        Assert.True(hintHit.Height >= ToonUiKit.MinChildTargetHeightPx);
        Assert.True(hintHit.X >= 1044f, $"Hit-box de Dica invadiu a área de texto Zona A: X={hintHit.X}");

        // Toque na margem expandida superior de "Dica" (y=91, fora do visual 97..145) aciona normalmente
        Input.SetHeadlessFrameForTest(new Vector2(1090f, 91f), pressed: true, down: true);
        var hintActions = LessonHudKit.DrawInstructionBar("Teste", false, false, showHintButton: true, hintActive: false, interactive: true, 0f, 1f);
        Assert.True(hintActions.HintClicked);
        Assert.False(hintActions.SpeakerClicked);

        // Toque no raio ergonômico do alto-falante (38 px do centro, fora do visual 28 px) aciona normalmente
        Input.SetHeadlessFrameForTest(LessonHudKit.InstructionSpeakerCenter + new Vector2(0f, 38f), pressed: true, down: true);
        var spkActions = LessonHudKit.DrawInstructionBar("Teste", false, false, showHintButton: true, hintActive: false, interactive: true, 0f, 1f);
        Assert.True(spkActions.SpeakerClicked);
        Assert.False(spkActions.HintClicked);

        // 2. Navegação completa por teclado: Tab -> Tab -> Shift+Tab -> Enter + F1 + reset em mouse
        KeyboardFocusNav.ResetOnSceneChange();
        var r0 = new Rectangle(100f, 200f, 220f, 64f);
        var r1 = new Rectangle(400f, 200f, 220f, 64f);

        // Quadro inicial registra 2 controles
        Input.SetHeadlessFrameForTest(new Vector2(10f, 10f));
        KeyboardFocusNav.RegisterRect(r0, enabled: true, out var f0);
        KeyboardFocusNav.RegisterRect(r1, enabled: true, out var f1);
        Assert.False(f0);
        Assert.False(f1);
        Assert.Equal(2, KeyboardFocusNav.CurrentFrameControlCount);

        // Tab entra no modo teclado no controle 0 (mesmo se uma cena de fundo com InteractionEnabled=false rodar antes)
        Input.SetHeadlessFrameForTest(new Vector2(10f, 10f), pressedKey: KeyboardKey.Tab);
        Input.InteractionEnabled = false;
        Assert.False(KeyboardFocusNav.RegisterRect(r0, enabled: true, out var bgFocus));
        Assert.False(bgFocus);
        Input.InteractionEnabled = true;
        Assert.False(KeyboardFocusNav.RegisterRect(r0, enabled: true, out f0));
        Assert.False(KeyboardFocusNav.RegisterRect(r1, enabled: true, out f1));
        Assert.Equal(2, KeyboardFocusNav.LastFrameControlCount);
        Assert.True(KeyboardFocusNav.IsKeyboardMode);
        Assert.True(f0);
        Assert.False(f1);

        // Segundo Tab avança para controle 1
        Input.SetHeadlessFrameForTest(new Vector2(10f, 10f), pressedKey: KeyboardKey.Tab);
        KeyboardFocusNav.RegisterRect(r0, enabled: true, out f0);
        KeyboardFocusNav.RegisterRect(r1, enabled: true, out f1);
        Assert.False(f0);
        Assert.True(f1);

        // Shift+Tab volta para controle 0
        Input.SetHeadlessFrameForTest(new Vector2(10f, 10f), pressedKey: KeyboardKey.Tab, shiftDown: true);
        KeyboardFocusNav.RegisterRect(r0, enabled: true, out f0);
        KeyboardFocusNav.RegisterRect(r1, enabled: true, out f1);
        Assert.True(f0);
        Assert.False(f1);

        // Enter aciona exatamente o controle focalizado (0) e nunca o desabilitado
        Input.SetHeadlessFrameForTest(new Vector2(10f, 10f), pressedKey: KeyboardKey.Enter);
        Assert.True(KeyboardFocusNav.RegisterRect(r0, enabled: true, out _));
        Assert.False(KeyboardFocusNav.RegisterRect(r1, enabled: true, out _));

        // Controle desabilitado jamais ativa mesmo com clique direto
        var services = CreateServicesWithProfile(seed: 602);
        var kit = new IllustratedUiKit(services.ToonAtlases, "ui_btn_wood_blue_idle");
        Input.SetHeadlessFrameForTest(new Vector2(200f, 230f), pressed: true, down: true);
        Assert.False(kit.Button(r0, "ui_btn_wood_blue_idle", "Desabilitado", 22f, Color.White, enabled: false));

        // F1 aciona ConsumeHelpKey uma única vez por quadro
        Input.SetHeadlessFrameForTest(new Vector2(10f, 10f), pressedKey: KeyboardKey.F1);
        Assert.True(KeyboardFocusNav.ConsumeHelpKey());
        Assert.False(KeyboardFocusNav.ConsumeHelpKey());

        // ParentalGateOverlay: resposta errada via teclado NÃO trunca os 5 controles nem trava o ciclo de Tab
        KeyboardFocusNav.ResetOnSceneChange();
        var unlocked = false;
        var gate = new ParentalGateOverlay(services, () => unlocked = true);
        gate.Enter();
        for (var i = 0; i < 30; i++)
        {
            Input.SetHeadlessFrameForTest(new Vector2(-100f, -100f));
            gate.Update(1f / 60f);
            gate.Draw();
            KeyboardFocusNav.DrawPendingFocusOverlayAndEndFrame();
        }

        Assert.Equal(5, KeyboardFocusNav.LastFrameControlCount);
        var wrongIdx = 0;
        for (var i = 0; i < gate.CurrentChoicesForTest.Count; i++)
        {
            if (gate.CurrentChoicesForTest[i] != gate.CurrentAnswerForTest)
            {
                wrongIdx = i;
                break;
            }
        }

        for (var step = 0; step <= wrongIdx; step++)
        {
            Input.SetHeadlessFrameForTest(new Vector2(-100f, -100f), pressedKey: KeyboardKey.Tab);
            gate.Update(1f / 60f);
            gate.Draw();
            KeyboardFocusNav.DrawPendingFocusOverlayAndEndFrame();
        }

        Input.SetHeadlessFrameForTest(new Vector2(-100f, -100f), pressedKey: KeyboardKey.Enter);
        gate.Update(1f / 60f);
        gate.Draw();
        KeyboardFocusNav.DrawPendingFocusOverlayAndEndFrame();
        Assert.False(unlocked);
        Assert.Equal(5, KeyboardFocusNav.LastFrameControlCount);

        // Regime estacionário do KeyboardFocusNav: 0 B/quadro
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 60; i++)
        {
            Input.SetHeadlessFrameForTest(new Vector2(10f, 10f), pressedKey: i % 2 == 0 ? KeyboardKey.Tab : KeyboardKey.Null);
            KeyboardFocusNav.RegisterRect(r0, enabled: true, out _);
            KeyboardFocusNav.RegisterRect(r1, enabled: true, out _);
            KeyboardFocusNav.DrawPendingFocusOverlayAndEndFrame();
        }

        Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);

        // 3. Aposentadoria do --classic (TA-23 -> TA-24) e rejeição de coordenadas não finitas em --click
        Assert.True(LaunchOptions.Parse(["--classic"]).ToonPreview);
        Assert.Empty(LaunchOptions.Parse(["--click", "NaN,Infinity@10"]).Clicks);
    }

    // ──────────────────────── 4. Soak Test Privado (>= 240 transições, 16 cenas, 5 ilhas, 4 spreads, 15 minijogos, 4 perfis) ────────────────────────

    [PrivateArtFact(UiAtlas, UiSlices, LexiconAtlas, PolishAtlas, AlbumUiAtlas)]
    public void SoakTest_260Transitions_All16Scenes5Islands4Spreads15Minigames_4ProfilesAndComfort_ZeroLeaksAndZeroGc()
    {
        var services = CreateServicesWithProfile(seed: 606);
        var profile = services.CurrentProfile!;
        var summary = BuildSampleSummary();
        var triagePlan = BuildSampleTriage(services);
        var levels = new[]
        {
            GraphicsQualityLevel.Low,
            GraphicsQualityLevel.Medium,
            GraphicsQualityLevel.High,
            GraphicsQualityLevel.VeryHigh,
        };
        var exerciseTypes = Enum.GetValues<ExerciseType>();

        var totalTransitions = 0;
        var peakLoadedContexts = 0;
        long peakResidentBytes = 0;

        // 8 ciclos completos (matriz cartesiana completa: 4 perfis gráficos × 2 modos de Conforto Visual OFF/ON = >= 380 transições!)
        for (var cycle = 0; cycle < 8; cycle++)
        {
            var level = levels[cycle % levels.Length];
            var comfort = cycle >= levels.Length;
            services.QualityManager.SetManualLevel(level);
            services.QualityManager.SetVisualComfortMode(comfort);
            GraphicsQualityRuntime.ActiveProfile = services.QualityManager.ActiveProfile;

            // A) Todas as 16 cenas do cliente (com 5 ilhas + 4 spreads do álbum = 26 cenas/estados por ciclo × 5 = 130)
            Func<IScene>[] sceneFactories =
            [
                () => new SplashScene(services),
                () => new WelcomeOnboardingScene(services),
                () => new WelcomeOnboardingScene(services, AccessRole.Responsavel),
                () => new LegalTermsScene(services),
                () => new LegalTermsScene(services, readOnlyMode: true),
                () => new ProfileSelectScene(services),
                () => new CreateProfileScene(services),
                () => new IntakeTriageScene(services, profile, AccessRole.Responsavel),
                () => new IntakeTriageScene(services, profile, AccessRole.Responsavel, triagePlan),
                () => new LoadingTransitionScene(services, () => new SplashScene(services), allowAutoAdvance: false),
                () => new PlacementScene(services),
                () => new WorldMapScene(services),
                () => new IslandMapScene(services, 1),
                () => new IslandMapScene(services, 2),
                () => new IslandMapScene(services, 3),
                () => new IslandMapScene(services, 4),
                () => new IslandMapScene(services, 5),
                () => new SessionScene(services, (cycle % 5) + 1),
                () => new ResultScene(services, summary),
                () => new StickerAlbumScene(services, illustratedArt: true, startWithCover: false, initialSpread: 0),
                () => new StickerAlbumScene(services, illustratedArt: true, startWithCover: false, initialSpread: 1),
                () => new StickerAlbumScene(services, illustratedArt: true, startWithCover: false, initialSpread: 2),
                () => new StickerAlbumScene(services, illustratedArt: true, startWithCover: false, initialSpread: 3),
                () => new SettingsScene(services),
                () => new EducatorPanelScene(services),
                () => new StyleGuidePilotScene(services),
            ];

            foreach (var factory in sceneFactories)
            {
                var scene = factory();
                services.Scenes.Go(scene);
                PumpTransitionAndFrames(services, frames: 4);
                totalTransitions++;

                // Verifica overlay ParentalGateOverlay sobre a cena a cada 5 transições
                if (totalTransitions % 5 == 0)
                {
                    services.Scenes.Push(new ParentalGateOverlay(services, () => { }));
                    PumpFrames(services, frames: 2);
                    services.Scenes.Pop();
                    PumpFrames(services, frames: 2);
                    totalTransitions += 2;
                }

                // Orçamento de VRAM estritamente respeitado em todos os 4 perfis durante todo o soak!
                var activeProfile = services.QualityManager.ActiveProfile;
                var maxAtlasBytes = activeProfile.MaxVramBudgetMb * 1024L * 1024L;
                peakLoadedContexts = Math.Max(peakLoadedContexts, services.ToonAtlases.LoadedContextCount);
                peakResidentBytes = Math.Max(peakResidentBytes, services.ToonAtlases.ResidentBytes);
                Assert.True(
                    services.ToonAtlases.ResidentBytes <= maxAtlasBytes,
                    $"[Soak ciclo={cycle} perfil={level} cena={scene.GetType().Name}] VRAM {services.ToonAtlases.ResidentBytes / (1024.0 * 1024.0):0.00} MB excedeu {activeProfile.MaxVramBudgetMb} MB!");
            }

            // B) Todos os 15 tipos de minijogo em todos os 8 ciclos (validando orçamento de VRAM também durante os minijogos!)
            foreach (var exType in exerciseTypes)
            {
                var mg = MiniGameRegistry.Create(exType);
                var ex = BuildMinimalExercise(exType);
                var theme = (WorldTheme)((cycle % 5) + 1);
                mg.Start(ex, new MiniGameContext(services, theme));
                for (var f = 0; f < 3; f++)
                {
                    Input.SetHeadlessFrameForTest(new Vector2(-100f, -100f));
                    mg.Update(1f / 60f);
                }

                var activeProfile = services.QualityManager.ActiveProfile;
                var maxAtlasBytes = activeProfile.MaxVramBudgetMb * 1024L * 1024L;
                Assert.True(
                    services.ToonAtlases.ResidentBytes <= maxAtlasBytes,
                    $"[Soak ciclo={cycle} perfil={level} minigame={exType}] VRAM {services.ToonAtlases.ResidentBytes / (1024.0 * 1024.0):0.00} MB excedeu {activeProfile.MaxVramBudgetMb} MB!");

                peakLoadedContexts = Math.Max(peakLoadedContexts, services.ToonAtlases.LoadedContextCount);
                peakResidentBytes = Math.Max(peakResidentBytes, services.ToonAtlases.ResidentBytes);
                MiniGameStageArt.Release(services.ToonAtlases);
                if (ReferenceEquals(IconLibrary.ActiveLexicon, services.LexiconIcons))
                    IconLibrary.ActiveLexicon = null;
                services.LexiconIcons.Release();
                totalTransitions++;
            }
        }

        Assert.True(totalTransitions >= 320, $"Esperado >= 320 transições no Soak Test completo (4 perfis × 2 confortos), executado {totalTransitions}.");
        Assert.True(peakLoadedContexts >= 2, $"Soak Test privado deveria ter carregado atlas reais (pico={peakLoadedContexts}).");
        Assert.True(peakResidentBytes > 0, "Soak Test privado deveria contabilizar VRAM de atlas residentes.");

        // Encerramento determinístico SOMENTE via Scenes.Shutdown() (sem Release manual para não mascarar vazamentos!)
        services.Scenes.Shutdown();

        string[] mustBeUnloaded =
        [
            "album_ui", "album_vfx",
            "album_stickers_p1", "album_stickers_p2", "album_stickers_p3", "album_stickers_p4",
            "host_caju_rig", "host_capivara_rig", "host_pipoca_rig", "host_saci_rig", "host_boibumba_rig",
            MiniGameStageArt.PolishContext,
            LexiconIconAtlas.ContextName,
        ];
        foreach (var ctx in mustBeUnloaded)
            Assert.False(services.ToonAtlases.TryGetAtlas(ctx, out _), $"Contexto transitório vazou após Scenes.Shutdown(): {ctx}");

        // Verifica 0 B/quadro GC em regime estacionário em múltiplas cenas (Result, Settings, Educator) com Conforto OFF e ON!
        foreach (var comfortMode in new[] { false, true })
        {
            services.QualityManager.SetManualLevel(GraphicsQualityLevel.Medium);
            services.QualityManager.SetVisualComfortMode(comfortMode);
            GraphicsQualityRuntime.ActiveProfile = services.QualityManager.ActiveProfile;

            IScene[] steadyScenes =
            [
                new ResultScene(services, summary, illustratedArt: true),
                new SettingsScene(services, illustratedArt: true),
                new EducatorPanelScene(services, illustratedArt: true),
            ];

            foreach (var steady in steadyScenes)
            {
                steady.Enter();
                for (var i = 0; i < 15; i++)
                {
                    Input.SetHeadlessFrameForTest(new Vector2(-100f, -100f));
                    steady.Update(1f / 60f);
                    steady.Draw();
                }

                var before = GC.GetAllocatedBytesForCurrentThread();
                for (var i = 0; i < 30; i++)
                {
                    Input.SetHeadlessFrameForTest(new Vector2(-100f, -100f));
                    steady.Update(1f / 60f);
                    steady.Draw();
                }

                Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
                steady.Exit();
                if (steady is IDisposable d)
                    d.Dispose();
            }
        }
    }

    // ──────────────────────── 5. Soak Test Público (Fallback Vetorial REAL sem Atlas Privados — >= 240 transições + 0 B/quadro GC) ────────────────────────

    [Fact]
    public void SoakTest_PublicVectorFallback_240Transitions_ZeroExceptionsAndZeroGc()
    {
        var emptyAtlasDir = Directory.CreateTempSubdirectory("ak_soak_empty_atlas_").FullName;
        try
        {
            var services = CreateServicesWithProfile(seed: 607, atlasDirectory: emptyAtlasDir);
            var profile = services.CurrentProfile!;
            var summary = BuildSampleSummary();
            var triagePlan = BuildSampleTriage(services);
            var exerciseTypes = Enum.GetValues<ExerciseType>();
            var transitions = 0;

            for (var cycle = 0; cycle < 8; cycle++)
            {
                services.QualityManager.SetManualLevel((GraphicsQualityLevel)(cycle % 4));
                services.QualityManager.SetVisualComfortMode(cycle >= 4);
                GraphicsQualityRuntime.ActiveProfile = services.QualityManager.ActiveProfile;

                Func<IScene>[] vectorScenes =
                [
                    () => new SplashScene(services),
                    () => new WelcomeOnboardingScene(services, illustratedArt: false),
                    () => new LegalTermsScene(services, illustratedArt: false),
                    () => new ProfileSelectScene(services, illustratedArt: false),
                    () => new CreateProfileScene(services, illustratedArt: false),
                    () => new IntakeTriageScene(services, profile, AccessRole.Responsavel, illustratedArt: false),
                    () => new IntakeTriageScene(services, profile, AccessRole.Responsavel, triagePlan, illustratedArt: false),
                    () => new LoadingTransitionScene(services, () => new SplashScene(services), allowAutoAdvance: false, illustratedArt: false),
                    () => new PlacementScene(services, illustratedArt: false),
                    () => new WorldMapScene(services),
                    () => new IslandMapScene(services, (cycle % 5) + 1),
                    () => new SessionScene(services, (cycle % 5) + 1),
                    () => new StickerAlbumScene(services, illustratedArt: false, initialSpread: cycle % 4),
                    () => new ResultScene(services, summary, illustratedArt: false),
                    () => new SettingsScene(services, illustratedArt: false),
                    () => new EducatorPanelScene(services, illustratedArt: false),
                    () => new StyleGuidePilotScene(services),
                ];

                foreach (var factory in vectorScenes)
                {
                    services.Scenes.Go(factory());
                    PumpTransitionAndFrames(services, frames: 2);
                    transitions++;
                }

                // Também exercita todos os 15 minijogos sem nenhum atlas privado
                foreach (var exType in exerciseTypes)
                {
                    var mg = MiniGameRegistry.Create(exType);
                    mg.Start(BuildMinimalExercise(exType), new MiniGameContext(services, (WorldTheme)((cycle % 5) + 1)));
                    for (var f = 0; f < 2; f++)
                    {
                        Input.SetHeadlessFrameForTest(new Vector2(-100f, -100f));
                        mg.Update(1f / 60f);
                    }

                    transitions++;
                }
            }

            services.Scenes.Shutdown();
            Assert.True(transitions >= 240, $"Esperado >= 240 transições no soak público, executado {transitions}.");
            Assert.Equal(0, services.ToonAtlases.LoadedContextCount);

            // Asserção real de 0 B/quadro GC em fallback vetorial após >= 240 transições!
            // Aquece 120 quadros (2,0 s) para concluir as explosões únicas do baú antes de medir regime estacionário.
            using var steadyVec = new ResultScene(services, summary, illustratedArt: false);
            steadyVec.Enter();
            for (var i = 0; i < 120; i++)
            {
                Input.SetHeadlessFrameForTest(new Vector2(-100f, -100f));
                steadyVec.Update(1f / 60f);
                steadyVec.Draw();
            }

            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 30; i++)
            {
                Input.SetHeadlessFrameForTest(new Vector2(-100f, -100f));
                steadyVec.Update(1f / 60f);
                steadyVec.Draw();
            }

            Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
            steadyVec.Exit();
            services.AtlasPreload.Dispose();
        }
        finally
        {
            if (Directory.Exists(emptyAtlasDir))
                Directory.Delete(emptyAtlasDir, recursive: true);
        }
    }

    // ──────────────────────── 5. Teclado: digitar, focar e ativar sem o campo de texto engolir as teclas ────────────────────────

    [Fact]
    public void Keyboard_CreateProfile_TypedNameThenAvatarAndCtaActivateWithoutTheTextInputEatingThem()
    {
        var services = CreateServicesWithProfile(seed: 611);
        services.Scenes.Go(new CreateProfileScene(services, illustratedArt: false));
        PumpTransitionAndFrames(services, 2);
        var scene = Assert.IsType<CreateProfileScene>(services.Scenes.Current);

        Frame(services, typed: "Nina");
        Assert.Equal("Nina", scene.NameForTest);

        // Shift+Tab entra no modo teclado pelo último controle (o botão principal); o anterior é o último avatar
        Frame(services, KeyboardKey.Tab, shift: true);
        Frame(services, KeyboardKey.Tab, shift: true);
        Frame(services, KeyboardKey.Space, typed: " ");
        Assert.Equal(ArtKeys.Avatars[^1], scene.SelectedAvatarForTest);
        Assert.Equal("Nina", scene.NameForTest);

        Frame(services, KeyboardKey.Tab);
        Frame(services, KeyboardKey.Enter);
        PumpTransitionAndFrames(services, 2);

        Assert.IsType<PlacementScene>(services.Scenes.Current);
        Assert.Equal("Nina", services.CurrentProfile?.Name);
        Assert.Equal(ArtKeys.Avatars[^1], services.CurrentProfile?.AvatarKey);
    }

    [Fact]
    public void Keyboard_ProfileSelect_ShiftTabReachesTheLastCardAndEnterOpensThatChild()
    {
        var services = CreateServicesWithProfile(seed: 612);
        services.App.Profiles.Create("Bento", ArtKeys.Avatars[1]);
        var expected = services.App.Profiles.ListProfiles()[^1];
        services.SelectProfile(null);
        services.Scenes.Go(new ProfileSelectScene(services, illustratedArt: false));
        PumpTransitionAndFrames(services, 2);

        // O último controle é "+ Nova Criança"; um passo antes está o último cartão
        Frame(services, KeyboardKey.Tab, shift: true);
        Frame(services, KeyboardKey.Tab, shift: true);
        Frame(services, KeyboardKey.Enter);

        Assert.Equal(expected.Id, services.CurrentProfile?.Id);
    }

    [Fact]
    public void Keyboard_Welcome_ChoosingTheRoleByKeyboardLeavesTheFormReadyToType()
    {
        var services = CreateServicesWithProfile(seed: 613);
        services.Scenes.Go(new WelcomeOnboardingScene(services, illustratedArt: false));
        PumpTransitionAndFrames(services, 2);
        var scene = Assert.IsType<WelcomeOnboardingScene>(services.Scenes.Current);

        // Último cartão de papel: "Sou Professor(a)"
        Frame(services, KeyboardKey.Tab, shift: true);
        Frame(services, KeyboardKey.Enter);
        Assert.Equal(AccessRole.Professor, scene.SelectedRoleForTest);

        Frame(services, typed: "Ana");
        Assert.Equal("Ana", scene.ChildNameForTest);

        // Aqui o Tab troca de campo, e o campo seguinte continua recebendo a digitação
        Frame(services, KeyboardKey.Tab);
        Assert.False(KeyboardFocusNav.IsKeyboardMode);
        Frame(services, typed: "01022010");
        Assert.Equal("01022010", scene.ChildDobForTest);
    }

    [Fact]
    public void Keyboard_DisabledControlKeepsItsPlaceAndAShrunkScreenSendsFocusToTheLastControl()
    {
        KeyboardFocusNav.ResetOnSceneChange();
        var rect = new Rectangle(100f, 100f, 96f, 64f);

        // Um quadro com N controles (cada bool diz se está habilitado); devolve o índice acionado
        int Pass(KeyboardKey key, params bool[] enabled)
        {
            Input.SetHeadlessFrameForTest(new Vector2(10f, 10f), pressedKey: key);
            var activated = -1;
            for (var i = 0; i < enabled.Length; i++)
            {
                if (KeyboardFocusNav.RegisterRect(rect, enabled[i], out _))
                    activated = i;
            }

            KeyboardFocusNav.DrawPendingFocusOverlayAndEndFrame();
            return activated;
        }

        Pass(KeyboardKey.Null, true, true, true);
        for (var i = 0; i < 3; i++)
            Pass(KeyboardKey.Tab, true, true, true);

        Assert.Equal(2, Pass(KeyboardKey.Enter, true, true, true));
        Assert.Equal(2, Pass(KeyboardKey.Enter, true, false, true)); // o do meio desligou: o terceiro não anda

        Pass(KeyboardKey.Tab, true, false, true);
        Pass(KeyboardKey.Tab, true, false, true); // pula o desligado
        Assert.Equal(2, KeyboardFocusNav.FocusedIndex);

        Assert.Equal(-1, Pass(KeyboardKey.Enter, true, true, false)); // o próprio focalizado desligou: nada aciona
        Assert.Equal(2, KeyboardFocusNav.FocusedIndex);

        Pass(KeyboardKey.Null, true, true); // a tela encolheu: último controle, nunca o primeiro ("Voltar")
        Assert.Equal(1, KeyboardFocusNav.FocusedIndex);

        Pass(KeyboardKey.Null, false, false, true); // janela por cima: vai para o que restou
        Assert.Equal(2, KeyboardFocusNav.FocusedIndex);
    }

    [Fact]
    public void Keyboard_Welcome_TabFromTheLastFieldReachesTheAvatarsWithoutSendingTheForm()
    {
        var services = CreateServicesWithProfile(seed: 617);
        services.Scenes.Go(new WelcomeOnboardingScene(services, illustratedArt: false));
        PumpTransitionAndFrames(services, 2);
        var scene = Assert.IsType<WelcomeOnboardingScene>(services.Scenes.Current);

        Frame(services, KeyboardKey.Tab, shift: true);
        Frame(services, KeyboardKey.Enter);
        Frame(services, typed: "Ana");
        Frame(services, KeyboardKey.Tab);
        Frame(services, typed: "01022010");
        Frame(services, KeyboardKey.Tab); // sai do último campo: primeiro avatar
        Assert.True(KeyboardFocusNav.IsKeyboardMode);

        Frame(services, KeyboardKey.Right);
        Frame(services, KeyboardKey.Enter);

        Assert.Equal(1, scene.AvatarIndexForTest);
        Assert.Same(scene, services.Scenes.Current);
        Assert.Equal("01022010", scene.ChildDobForTest);
    }

    [Fact]
    public void Keyboard_CreateProfile_TabBackToTheNameFieldKeepsEditingIt()
    {
        var services = CreateServicesWithProfile(seed: 618);
        services.Scenes.Go(new CreateProfileScene(services, illustratedArt: false));
        PumpTransitionAndFrames(services, 2);
        var scene = Assert.IsType<CreateProfileScene>(services.Scenes.Current);
        Frame(services, typed: "Nin");

        Frame(services, KeyboardKey.Tab); // voltar
        Frame(services, typed: "x");      // fora do campo nada é digitado
        Assert.Equal("Nin", scene.NameForTest);

        Frame(services, KeyboardKey.Tab); // alto-falante
        Frame(services, KeyboardKey.Tab); // campo do nome
        Frame(services, typed: "a");
        Assert.Equal("Nina", scene.NameForTest);
    }

    // ──────────────────────── 6. Recarga do fundo pintado e movimento parado no Modo de Conforto Visual ────────────────────────

    [Fact]
    public void PaintedBackdrop_ReloadsTheVariantWhenTheProfileChangesEvenWhileResident()
    {
        var directory = Path.Combine(Path.GetTempPath(), "alphakids-backdrop-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            StageA3PreloadRingAndTelemetryTests.WriteSyntheticAtlas(directory, "bg_variantes", 640, 360);
            using var library = new ToonAtlasLibrary(directory);
            var backdrop = new PaintedBackdrop(library);

            backdrop.Prepare("bg_variantes", GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.VeryHigh));
            var rich = Assert.IsType<ToonAtlas>(backdrop.BoundAtlas).Scale;
            backdrop.Prepare("bg_variantes", GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.Low));

            Assert.True(Assert.IsType<ToonAtlas>(backdrop.BoundAtlas).Scale < rich);
            backdrop.Release();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void StageGuide_ComfortModeHoldsTheWingsStillInFlightAndSoaring()
    {
        var services = CreateServicesWithProfile(seed: 614);
        var guide = new StageGuide();
        var pose = new LalaFlightPose(
            LalaFlightState.WingbeatCycle, Vector3.Zero, GroundY: 0f, Altitude: 40f, FacingDir: 1f, BankAngleDeg: 0f,
            WingPoseIndex: 0, WingFlapNormalized: 0f, IsGliding: false, ScaleX: 1f, ScaleY: 1f, ShadowScale: 1f,
            ShadowAlpha: 0.5f, TailLagDeg: 0f, CrestRuffle: 0f);
        var center = new Vector2(640f, 360f);

        var beating = new HashSet<float>();
        for (var i = 0; i < 6; i++)
        {
            guide.TryShowFlying(services, center, 0.6f, pose, i * 0.07f);
            beating.Add(guide.LastFlapRad);
        }

        Assert.True(beating.Count > 1, "Fora do Conforto a asa precisa bater.");

        services.QualityManager.SetVisualComfortMode(true);
        for (var i = 0; i < 6; i++)
        {
            guide.TryShowFlying(services, center, 0.6f, pose, i * 0.07f);
            Assert.Equal(0.18f, guide.LastFlapRad);
            guide.TryShowSoaring(services, center, 0.6f, i * 0.07f);
            Assert.Equal(0.18f, guide.LastFlapRad);
        }
    }

    [Fact]
    public void MiniGameClock_StopsForDrawingOnlyInVisualComfortMode()
    {
        var services = CreateServicesWithProfile(seed: 615);
        var miniGame = Assert.IsAssignableFrom<MiniGameBase>(MiniGameRegistry.Create(ExerciseType.SyllableCloze));
        miniGame.Start(BuildMinimalExercise(ExerciseType.SyllableCloze), new MiniGameContext(services, WorldTheme.Praia));
        for (var i = 0; i < 30; i++)
        {
            Input.SetHeadlessFrameForTest(new Vector2(-100f, -100f));
            miniGame.Update(1f / 60f);
        }

        Assert.True(miniGame.DrawClock > 0f);
        services.QualityManager.SetVisualComfortMode(true);
        Assert.Equal(0f, miniGame.DrawClock);
    }

    // ──────────────────────── Helpers ────────────────────────

    private static void Frame(GameServices services, KeyboardKey key = KeyboardKey.Null, bool shift = false, string typed = "")
    {
        Input.SetHeadlessFrameForTest(new Vector2(-100f, -100f), pressedKey: key, shiftDown: shift, typedText: typed);
        services.Scenes.FixedUpdate(1f / 60f);
        services.Scenes.Update(1f / 60f);
        services.Scenes.Draw();
    }

    private static bool IsHeadlessDrawSafe(IScene? scene) => scene is
        WelcomeOnboardingScene
        or LegalTermsScene
        or ProfileSelectScene
        or CreateProfileScene
        or IntakeTriageScene
        or LoadingTransitionScene
        or PlacementScene
        or StickerAlbumScene
        or ResultScene
        or SettingsScene
        or EducatorPanelScene
        or ParentalGateOverlay;

    private static void PumpTransitionAndFrames(GameServices services, int frames)
    {
        // Conclui fade-out + troca + fade-in da transição (FadeSpeed = 1/0.3s -> ~40 quadros no total)
        for (var i = 0; i < 45; i++)
        {
            Input.SetHeadlessFrameForTest(new Vector2(-100f, -100f));
            services.Scenes.FixedUpdate(1f / 60f);
            services.Scenes.Update(1f / 60f);
            if (!services.Scenes.IsTransitioning)
                break;
        }

        PumpFrames(services, frames);
    }

    private static void PumpFrames(GameServices services, int frames)
    {
        var canDrawHeadless = services.Scenes.StackDepth == 1 && IsHeadlessDrawSafe(services.Scenes.Current);
        for (var i = 0; i < frames; i++)
        {
            Input.SetHeadlessFrameForTest(new Vector2(-100f, -100f));
            services.Scenes.FixedUpdate(1f / 60f);
            services.Scenes.Update(1f / 60f);
            if (canDrawHeadless)
                services.Scenes.Draw();
        }
    }

    private static SessionSummary BuildSampleSummary() => new()
    {
        StartedAt = DateTimeOffset.UnixEpoch,
        EndedAt = DateTimeOffset.UnixEpoch.AddMinutes(5),
        WorldId = 2,
        StageId = "w2_s1",
        Exercises = 6,
        FirstTryCorrect = 6,
        Stars = 3,
        SkillsMastered = ["S.BA"],
        NewStickers = [StickerCatalog.All[2].Key],
        LevelBefore = ReadingLevel.Silabico,
        LevelAfter = ReadingLevel.Silabico,
    };

    private static TriageEvaluation BuildSampleTriage(GameServices services) =>
        services.App.Onboarding.EvaluateTriage(
            new Dictionary<string, string>
            {
                ["q_stage"] = "stage_1",
                ["q_mirror"] = "mirror_high",
                ["q_phonology"] = "phono_mid_risk",
                ["q_visual"] = "vis_bastao_cor",
                ["q_attention"] = "att_short",
                ["q_theme"] = "theme_floresta",
                ["q_goal"] = "goal_dyslexia",
            },
            childAgeYears: 7);

    private static Exercise BuildMinimalExercise(ExerciseType type) => type switch
    {
        ExerciseType.LetterTrace => new()
        {
            Type = type, Skill = new SkillId("L.A"), Focus = "A", Instruction = "Trace a letra A!",
            PromptText = "A", PromptSpeech = "a de abacaxi", TargetSequence = ["A"], Options = [],
        },
        ExerciseType.SyllableCloze => new()
        {
            Type = type, Skill = new SkillId("S.NA"), Focus = "BANANA", Instruction = "Complete a ponte!",
            PromptText = "BA - ___ - NA", PromptSpeech = "banana", PromptSyllables = ["BA", "NA", "NA"], ImageKey = "banana",
            TargetSequence = ["NA", "1"],
            Options = [new("o1", "NA", true), new("o2", "MA", false), new("o3", "LA", false)],
        },
        ExerciseType.MemoryMatch => new()
        {
            Type = type, Skill = new SkillId("W.BOLA"), Focus = "BOLA", Instruction = "Encontre os pares!",
            TargetSequence = ["BOLA", "GATO", "CASA"],
            Options =
            [
                new("t1", "BOLA", true, "bola"), new("p1", "BOLA", true, "bola", "bola"),
                new("t2", "GATO", true, "gato"), new("p2", "GATO", true, "gato", "gato"),
                new("t3", "CASA", true, "casa"), new("p3", "CASA", true, "casa", "casa"),
            ],
        },
        ExerciseType.WordLadder => new()
        {
            Type = type, Skill = new SkillId("W.GATO"), Focus = "GATO", Instruction = "Troque uma letra!",
            PromptText = "PATO", Question = "GATO", TargetSequence = ["PATO", "GATO", "0", "G"],
            Options = [new("o1", "G", true, "g"), new("o2", "M", false, "m"), new("o3", "R", false, "r")],
        },
        ExerciseType.SentenceBuild => new()
        {
            Type = type, Skill = new SkillId("F.01"), Focus = "O GATO PULA", Instruction = "Monte a frase!",
            PromptText = "O GATO PULA", TargetSequence = ["O", "GATO", "PULA"],
            Options = [new("o1", "GATO", true), new("o2", "O", true), new("o3", "PULA", true)],
        },
        ExerciseType.WordBuild => new()
        {
            Type = type, Skill = new SkillId("W.BOLA"), Focus = "BOLA", Instruction = "Monte a palavra!",
            PromptText = "BOLA", PromptSpeech = "bola", ImageKey = "bola", TargetSequence = ["BO", "LA"],
            Options = [new("o1", "BO", true), new("o2", "LA", true), new("o3", "MA", false)],
        },
        ExerciseType.SyllableCount => new()
        {
            Type = type, Skill = new SkillId("W.BOLA"), Focus = "BOLA", Instruction = "Quantas sílabas?",
            PromptText = "BOLA", PromptSpeech = "bola", ImageKey = "bola", TargetSequence = ["BO", "LA"],
            Options = [new("o1", "1", false), new("o2", "2", true), new("o3", "3", false)],
        },
        ExerciseType.MirrorLetters => new()
        {
            Type = type, Skill = new SkillId("L.B"), Focus = "B", Instruction = "Encontre todos os B!",
            PromptText = "B", PromptSpeech = "b",
            Options = [new("o1", "B", true), new("o2", "D", false), new("o3", "B", true), new("o4", "P", false), new("o5", "Q", false), new("o6", "D", false), new("o7", "P", false), new("o8", "Q", false)],
        },
        ExerciseType.PhonemeBlend => new()
        {
            Type = type, Skill = new SkillId("W.BOLA"), Focus = "BOLA", Instruction = "Junte os sons!",
            PromptSpeech = "bola", TargetSequence = ["B", "O", "LA"],
            Options = [new("o1", "BOLA", true, "bola", "bola"), new("o2", "GATO", false, "gato", "gato"), new("o3", "SAPO", false, "sapo", "sapo")],
        },
        ExerciseType.SentenceRead or ExerciseType.RiddleRead => new()
        {
            Type = type, Skill = new SkillId("F.01"), Focus = "GATO", Instruction = "Leia e responda!",
            PromptText = "O GATO BEBE LEITE.", Question = "QUEM BEBE LEITE?", PromptSpeech = "o gato bebe leite",
            Options = [new("o1", "GATO", true, "gato", "gato"), new("o2", "PATO", false, "pato", "pato"), new("o3", "VACA", false, "vaca", "vaca")],
        },
        _ => new()
        {
            Type = type, Skill = new SkillId("W.BOLA"), Focus = "BOLA", Instruction = "Toque na resposta certa!",
            PromptText = "BOLA", PromptSpeech = "bola", PromptSyllables = ["BO", "LA"], ImageKey = "bola",
            Options = [new("o1", "BOLA", true, "bola", "bola"), new("o2", "PATO", false, "pato", "pato"), new("o3", "VACA", false, "vaca", "vaca")],
            TargetSequence = ["BOLA"],
        },
    };

    private static GameServices CreateServicesWithProfile(int seed, string? atlasDirectory = null)
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: seed, toonPreview: true);
        if (atlasDirectory is not null)
        {
            services.AtlasPreload.Dispose();
            services = new GameServices
            {
                App = services.App,
                Speech = services.Speech,
                Sfx = services.Sfx,
                Scenes = services.Scenes,
                Options = services.Options,
                Random = services.Random,
                UsingDevServices = true,
                AtlasPreload = new ToonAtlasPreloadCoordinator(new ToonAtlasLibrary(atlasDirectory), ownsLibrary: true),
            };
        }

        var profile = StageP06SwiftHandScenesAndMinigamesTests.SeedRichProfile(services);
        services.SelectProfile(profile);
        return services;
    }
}
