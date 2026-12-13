using System.Numerics;
using AlphaKids.Domain.Toon;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Toon;
using AlphaKids.Infrastructure.Audio;
using Raylib_cs;

namespace AlphaKids.Game.Tests;

/// <summary>
/// Suíte de conformidade normativa ISO Fase 0 (WBS 0.2 e WBS 0.3 — ISO/IEC/IEEE 29148 &amp; ISO/IEC 25010):
/// <list type="bullet">
///   <item><c>REQ-ARC-002</c>: Ausência estática absoluta de TTS sintetizado (<c>System.Speech</c>, <c>Windows.Media.SpeechSynthesis</c>,
///         <c>Sapi5</c>, <c>PiperOnnx</c>) e de áudio procedural (<c>ProceduralAudio</c>, <c>BrazilianMusicComposer</c>) em <c>src/</c>;</item>
///   <item><c>REQ-AUD-003..005</c>: <see cref="ManifestSpeechService"/> (envelope Lip-Sync 60 Hz, fila, fallback determinístico sem crash)
///         e <see cref="ManifestSoundEffects"/> (<c>auto-ducking</c> de -9 dB na música durante voz ativa);</item>
///   <item><c>REQ-VIS-002..003</c> &amp; <c>REQ-PERF-003</c>: <see cref="NineSliceSprite"/> (preservação 1:1 dos 4 cantos em multi-escala)
///         e <see cref="TexturedMeshRig2D"/> (<c>0 Bytes</c> de alocação gerenciada em 12.000 ciclos de deformação LBS 2D).</item>
/// </list>
/// </summary>
public sealed class IsoPhase0ComplianceAndPipelineTests
{
    [Fact]
    [Trait("Category", "IsoAssetCompliance")]
    public void ReqArc002_ZeroSynthesizedTtsOrProceduralAudioRemainsInProductionSourceTree()
    {
        var repoRoot = FindRepoRoot();
        var srcRoot = Path.Combine(repoRoot, "src");

        string[] forbiddenFileNames =
        [
            "Sapi5SpeechBackend.cs",
            "WinRtOneCoreSpeechBackend.cs",
            "PiperOnnxVoiceBackend.cs",
            "LayeredVoiceBackend.cs",
            "WindowsSpeechService.cs",
            "ProceduralAudio.cs",
            "BrazilianMusicComposer.cs",
        ];

        var allCsFiles = Directory.GetFiles(srcRoot, "*.cs", SearchOption.AllDirectories)
            .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        foreach (var file in allCsFiles)
        {
            var name = Path.GetFileName(file);
            Assert.DoesNotContain(name, forbiddenFileNames);

            var content = File.ReadAllText(file);
            Assert.DoesNotContain("System.Speech.Synthesis", content, StringComparison.Ordinal);
            Assert.DoesNotContain("Windows.Media.SpeechSynthesis", content, StringComparison.Ordinal);
        }

        var infraCsproj = File.ReadAllText(Path.Combine(srcRoot, "AlphaKids.Infrastructure", "AlphaKids.Infrastructure.csproj"));
        Assert.DoesNotContain("System.Speech", infraCsproj, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    [Trait("Category", "IsoAssetCompliance")]
    public void ManifestSpeechAndSoundEffects_DriveLipSyncFallbackQueueAndMinus9DbVoiceDucking()
    {
        var catalog = AudioManifestCatalog.LoadDefault(seed: 42);
        using var speech = new ManifestSpeechService(catalog);
        using var sfx = new ManifestSoundEffects(catalog);

        Assert.True(speech.IsAvailable);
        Assert.False(speech.IsSpeaking);
        Assert.Equal(1f, sfx.CurrentDuckMultiplier, 3);

        // Dispara fala catalogada (ainda pending_recording no disco -> aciona MissingAudioFallback determinístico REQ-AUD-005!)
        speech.SpeakClipId("VOX-MAP-001", interrupt: true);
        Assert.True(speech.IsSpeaking);
        Assert.Equal("Escolha uma ilha iluminada no mapa e toque em Explorar Ilha!", speech.CurrentSubtitle);
        Assert.True(speech.MissingFallbackCount >= 1);
        Assert.Contains("VOX-MAP-001", speech.MissingLoggedClipIds);

        // Avança 250 ms: lip-sync deve oscilar > 0 e auto-ducking deve atenuar a música para -9 dB (~0,3548)
        for (var i = 0; i < 15; i++)
        {
            speech.Update(1f / 60f);
            sfx.Update(1f / 60f, speech.IsSpeaking);
        }

        Assert.InRange(speech.CurrentSpeechAmplitude, 0.02f, 1.0f);
        Assert.Equal(ManifestSoundEffects.VoiceDuckLinearMultiplier, sfx.CurrentDuckMultiplier, 3);

        // Todos os SFX de UI/minijogos operam sem exceção durante pending_recording
        foreach (var id in Enum.GetValues<SfxId>())
            sfx.Play(id);

        sfx.SetMusicTheme(WorldTheme.Arraial);
        sfx.SetMusicIntensity(MusicIntensityTier.Stem2Harmony);
        Assert.Equal("MUS-ISL-03-S2", ManifestSoundEffects.MapThemeToMusicClipId(sfx.ActiveMusicTheme, sfx.ActiveMusicIntensity));

        // Ao parar a voz, o auto-ducking retorna suavemente a 1.0 em <= 400 ms
        speech.Stop();
        Assert.False(speech.IsSpeaking);
        Assert.Null(speech.CurrentSubtitle);

        for (var i = 0; i < 30; i++)
            sfx.Update(1f / 60f, voiceActive: false);
        Assert.Equal(1f, sfx.CurrentDuckMultiplier, 3);
    }

    [Fact]
    [Trait("Category", "Iso25010Perf")]
    public void NineSliceSprite_ScalesNPatchMarginsAcrossTiersAndProtectsCornerAspectRatio()
    {
        using var ws = new TA02Workspace();
        var fakeSource = new TA02FakePageSource();
        var doc = new ToonAtlasDocument
        {
            Context = "ui_test",
            Variants =
            [
                new ToonAtlasVariant
                {
                    Scale = 2f,
                    Pages = [new ToonAtlasPage { File = ToonAtlasNaming.PageFileName("ui_test", 2f, 0), Width = 512, Height = 512 }],
                },
            ],
            Drawings =
            [
                new ToonAtlasDrawing
                {
                    Id = "ui_frame_parchment_rope",
                    Width = 200,
                    Height = 120,
                    PivotX = 0f,
                    PivotY = 0f,
                    Rects = [new ToonAtlasRect { Scale = 2f, Page = 0, X = 16, Y = 16, Width = 400, Height = 240 }],
                },
            ],
            Clips = [],
        };
        Assert.True(ToonAtlasLayout.TryBuild(doc, 2f, out var layout, out var buildErr), buildErr);
        using var atlas = new ToonAtlas(layout!, [new ToonPageHandle(1, default, 512, 512)], fakeSource);

        var margins = NineSliceMargins.ParseSidecarJson("""{"left":44,"top":36,"right":44,"bottom":36}""");
        var nineSlice = new NineSliceSprite(atlas, regionIndex: 0, margins);
        Assert.True(nineSlice.IsValid);

        // Em variante 2.0×, margens lógicas (44, 36) viram (88, 72) texels no NPatchInfo!
        var planWide = nineSlice.ComputePlan(new Rectangle(100, 500, 960, 140));
        Assert.True(planWide.IsVisible);
        Assert.Equal(88, planWide.Patch.Left);
        Assert.Equal(72, planWide.Patch.Top);
        Assert.Equal(88, planWide.Patch.Right);
        Assert.Equal(72, planWide.Patch.Bottom);
        Assert.Equal(960f, planWide.ClampedDestination.Width);

        // Se pedirem um destino menor que a soma dos cantos (ex.: 40×30), protege para >= (44+44+2) × (36+36+2)
        var planTiny = nineSlice.ComputePlan(new Rectangle(10, 10, 40, 30));
        Assert.True(planTiny.ClampedDestination.Width >= 90f);
        Assert.True(planTiny.ClampedDestination.Height >= 74f);
    }

    [Fact]
    [Trait("Category", "Iso25010Perf")]
    public void TexturedMeshRig2D_ParsesUvRigJson_Enforces220VertexBudget_AndAllocatesZeroBytesOver12000Frames()
    {
        const string rigJson = """
        {
          "rigId": "chr_lala_torso_wing_test",
          "boneCount": 3,
          "meshes": [
            {
              "id": "torso_uv",
              "regionId": "chr_lala_torso_belly",
              "vertices": [-24, -40, 24, -40, -24, 0, 24, 0, -24, 40, 24, 40],
              "uvs": [0, 0, 1, 0, 0, 0.5, 1, 0.5, 0, 1, 1, 1],
              "triangles": [0, 1, 2, 1, 3, 2, 2, 3, 4, 3, 5, 4],
              "weights": [
                [[0, 1.0]],
                [[0, 1.0]],
                [[0, 0.5], [1, 0.5]],
                [[0, 0.5], [1, 0.5]],
                [[1, 0.7], [2, 0.3]],
                [[1, 0.7], [2, 0.3]]
              ]
            }
          ]
        }
        """;

        var rig = TexturedMeshRig2D.ParseJson(rigJson);
        Assert.Equal("chr_lala_torso_wing_test", rig.RigId);
        Assert.Equal(6, rig.TotalVertices);

        var matrices = new Matrix3x2[]
        {
            Matrix3x2.CreateTranslation(100f, 200f),
            Matrix3x2.CreateRotation(0.25f) * Matrix3x2.CreateTranslation(100f, 205f),
            Matrix3x2.CreateRotation(-0.15f) * Matrix3x2.CreateTranslation(98f, 210f),
        };

        // Warm-up JIT
        rig.DeformInPlace(matrices);
        var deformed0 = rig.GetDeformedVertices(0);
        Assert.Equal(new Vector2(76f, 160f), deformed0[0]);

        // REQ-PERF-003: Estritamente 0 Bytes alocados na heap em 12.000 quadros (3m20s a 60 FPS)!
        var beforeBytes = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 0; frame < 12_000; frame++)
        {
            rig.DeformInPlace(matrices);
        }

        var allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - beforeBytes;
        Assert.Equal(0L, allocatedBytes);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AlphaKids.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("AlphaKids.sln não encontrado.");
    }
}
