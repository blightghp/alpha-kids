using System.Numerics;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Toon.Lala;
using AlphaKids.Game.Core;
using AlphaKids.Game.Toon;

namespace AlphaKids.Game.Tests;

/// <summary>
/// Lote 2 (WBS 0.5): a Lalá texturizada da Tela Inicial — densidade das malhas por perfil, sincronia do bico (os 7 bicos
/// sobre a cabeça sem bico), cabeças expressivas, piscada, asa apontando o JOGAR, roteiro de clipes, toque e 0 B por
/// quadro. Usa o <c>lala.rig.json</c> copiado para a saída e o atlas <c>lala_rig</c> empacotado, em modo headless.
/// </summary>
public sealed class Lote2LalaTexturedRigTests
{
    private const string RigFile = "Toon/rig/lala.rig.json";
    private const string RigAtlasFile = "Toon/atlas/lala_rig.atlas.json";

    private const float Step = 1f / 60f;

    private static readonly Vector2 Torso = new(162f, 518f); // pés em (150, 600)

    // Do bico fechado ao mais aberto: a ordem dos níveis do lipSync
    private static readonly string[] BeakRegions =
    [
        "chr_lala_beak_closed", "chr_lala_beak_soft", "chr_lala_beak_round_o", "chr_lala_beak_open_small",
        "chr_lala_beak_open_mid", "chr_lala_beak_open_wide", "chr_lala_beak_open_max",
    ];

    [PrivateArtTheory(RigFile, RigAtlasFile)]
    [InlineData(GraphicsQualityLevel.Low, RigDetail.Lite, 28)]
    [InlineData(GraphicsQualityLevel.Medium, RigDetail.Torso, 40)]
    [InlineData(GraphicsQualityLevel.High, RigDetail.Full, 84)]
    [InlineData(GraphicsQualityLevel.VeryHigh, RigDetail.Full, 84)]
    public void VisibleVertices_StayWithinTheProfileBudgetInEveryExpression(
        GraphicsQualityLevel level,
        RigDetail detail,
        int budget)
    {
        var profile = GraphicsQualityProfiles.ForLevel(level);
        foreach (var expression in Enum.GetValues<LalaExpression>())
        {
            var rig = LoadRig(out var controller);
            var most = 0;

            // 10 s cobrem piscadas e todos os desenhos do bico
            for (var i = 0; i < 600; i++)
            {
                var speech = expression == LalaExpression.Speaking ? MathF.Abs(MathF.Sin(i * 0.11f)) : 0f;
                Pose(rig, controller, profile, expression, speech, LalaSplashActor.PrimaryCtaPoint);
                most = Math.Max(most, rig.VisibleVertexCount);
            }

            Assert.Equal(detail, rig.Detail);
            Assert.InRange(most, 4, budget);
        }
    }

    [PrivateArtFact(RigFile, RigAtlasFile)]
    public void Beak_OpensWithSpeechAndRestsClosedInSilence()
    {
        var profile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        var rig = LoadRig(out var controller);
        var head = rig.Document.HeadSlot;
        var beak = Slot(rig, "beak");

        var opened = false;
        for (var i = 0; i < 90; i++)
        {
            Pose(rig, controller, profile, LalaExpression.Speaking, 0.8f, null);
            opened |= rig.IsMouthOpen && rig.VisibleRegion(beak) == "chr_lala_beak_open_max";
        }

        Assert.True(opened);
        Assert.Equal("chr_lala_head_beakless", rig.VisibleRegion(head));

        for (var i = 0; i < 30; i++)
            Pose(rig, controller, profile, LalaExpression.Neutral, 0f, null);

        Assert.False(rig.IsMouthOpen);
        Assert.Equal("chr_lala_beak_closed", rig.VisibleRegion(beak));
    }

    [PrivateArtFact("Toon/atlas/lala_rig.atlas.json", "Toon/rig/lala.rig.json")]
    public void Beak_UsesTheSevenShapesInOrderOfOpening()
    {
        var profile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        var rig = LoadRig(out var controller);
        var beak = Slot(rig, "beak");
        var head = rig.Document.HeadSlot;
        Assert.True(rig.Document.Slots[head].Order < rig.Document.Slots[beak].Order, "o bico é desenhado sobre a cabeça");

        // Um volume dentro da faixa de cada nível (limiares de abertura 0,32 · 0,39 · 0,45 · 0,53 · 0,62 · 0,78)
        float[] volume = [0f, 0.35f, 0.42f, 0.49f, 0.57f, 0.70f, 0.90f];
        for (var level = 0; level < volume.Length; level++)
        {
            for (var i = 0; i < 20; i++)
                Pose(rig, controller, profile, LalaExpression.Speaking, volume[level], null);

            Assert.Equal(level, rig.MouthLevel);
            Assert.Equal(BeakRegions[level], rig.VisibleRegion(beak));
            Assert.Equal("chr_lala_head_beakless", rig.VisibleRegion(head));
        }

        // No silêncio volta ao bico fechado
        for (var i = 0; i < 30; i++)
            Pose(rig, controller, profile, LalaExpression.Speaking, 0f, null);

        Assert.Equal(BeakRegions[0], rig.VisibleRegion(beak));
    }

    [PrivateArtTheory("Toon/atlas/lala_rig.atlas.json", "Toon/rig/lala.rig.json")]
    [InlineData(LalaExpression.Victory, "chr_lala_head_victory")]
    [InlineData(LalaExpression.GentleDoubt, "chr_lala_head_gentle_doubt")]
    [InlineData(LalaExpression.Encouraging, "chr_lala_head_incentive")]
    [InlineData(LalaExpression.ComicStartle, "chr_lala_head_startled")]
    public void ExpressiveHeads_KeepTheirPaintedBeakWithoutTheSpeechBeak(LalaExpression expression, string headRegion)
    {
        var profile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        var rig = LoadRig(out var controller);
        var beak = Slot(rig, "beak");

        for (var i = 0; i < 30; i++)
            Pose(rig, controller, profile, expression, 0.9f, null);

        Assert.Equal(headRegion, rig.VisibleRegion(rig.Document.HeadSlot));
        Assert.Equal(-1, rig.VisibleMesh(beak));
    }

    [PrivateArtFact(RigFile, RigAtlasFile)]
    public void Beak_FollowsEverySyllableAndClosesInThePausesOfTheSpeech()
    {
        var profile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        var rig = LoadRig(out var controller);
        var open = 0;
        var run = 0;
        var longest = 0;

        // Envelope das falas sem áudio gravado (ManifestSpeechService): 0,35 + 0,28·sen(20t), durante 5 s
        for (var i = 0; i < 300; i++)
        {
            Pose(rig, controller, profile, LalaExpression.Speaking, 0.35f + (0.28f * MathF.Sin(i * Step * 20f)), null);
            run = rig.IsMouthOpen ? run + 1 : 0;
            longest = Math.Max(longest, run);
            open += rig.IsMouthOpen ? 1 : 0;
        }

        Assert.InRange(open, 90, 195); // aberto entre 30% e 65% do tempo
        Assert.InRange(longest, 4, 24); // nunca mais de 0,4 s sem fechar

        for (var i = 0; i < 30; i++)
            Pose(rig, controller, profile, LalaExpression.Speaking, 0f, null);

        Assert.False(rig.IsMouthOpen);
    }

    [PrivateArtTheory(RigFile, RigAtlasFile)]
    [InlineData(GraphicsQualityLevel.Medium)]
    [InlineData(GraphicsQualityLevel.High)]
    [InlineData(GraphicsQualityLevel.VeryHigh)]
    public void Breathing_MovesTheHeadButNeitherTheFeetNorTheAnkletCompass(GraphicsQualityLevel level)
    {
        var profile = GraphicsQualityProfiles.ForLevel(level);
        var rig = LoadRig(out var controller);
        var legs = rig.Document.Slots.Select((slot, index) => (slot.Id, index)).Single(s => s.Id == "legs").index;
        const int tailBone = 2, chestBone = 6, headBone = 14;

        Pose(rig, controller, profile, LalaExpression.Neutral, 0f, null);
        var mesh = rig.VisibleMesh(legs);
        var rest = rig.Meshes.GetDeformedVertices(mesh).ToArray();
        var tailToChest = rig.BonePosition(tailBone).Y - rig.BonePosition(chestBone).Y;
        var highest = float.MaxValue;
        var lowest = float.MinValue;

        // 3 s: mais de um ciclo de respiração
        for (var i = 0; i < 180; i++)
        {
            Pose(rig, controller, profile, LalaExpression.Neutral, 0f, null);
            var now = rig.Meshes.GetDeformedVertices(mesh);
            for (var v = 0; v < rest.Length; v++)
                Assert.True(Vector2.Distance(rest[v], now[v]) < 0.01f, $"perna mexeu no quadro {i} (vértice {v})");

            // A asa recolhida cobre um recorte da cauda: se as duas não respiram juntas, abre uma fresta
            var drift = rig.BonePosition(tailBone).Y - rig.BonePosition(chestBone).Y - tailToChest;
            Assert.InRange(drift, -0.5f, 0.5f);

            var head = rig.BonePosition(headBone).Y;
            highest = Math.Min(highest, head);
            lowest = Math.Max(lowest, head);
        }

        Assert.True(lowest - highest > 8f, $"a cabeça deveria subir e descer com a respiração ({lowest - highest:0.0} px)");
    }

    [PrivateArtFact(RigFile, RigAtlasFile)]
    public void VictorySquash_StretchesTheDrawingsAlongWithTheBones()
    {
        // No LOW a cabeça é um quad rígido: a altura desenhada mostra se o esticar vale para a arte, não só para os ossos
        // (só nos ossos, a cabeça se soltava do tronco e abria uma fresta no pescoço)
        var profile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.Low);
        var rig = LoadRig(out var controller);
        Pose(rig, controller, profile, LalaExpression.Neutral, 0f, null);
        Pose(rig, controller, profile, LalaExpression.Victory, 0f, null);

        var squash = controller.Skeleton.SquashScale;
        Assert.True(squash.Y > 1.05f, "a comemoração deveria esticar a figura");

        var head = rig.VisibleMesh(rig.Document.HeadSlot);
        var bind = rig.Meshes.Meshes[head].BindVertices;
        var drawn = rig.Meshes.GetDeformedVertices(head);
        var stretch = Vector2.Distance(drawn[0], drawn[2]) / Vector2.Distance(bind[0], bind[2]); // lado esquerdo do quad

        Assert.InRange(stretch, squash.Y - 0.02f, squash.Y + 0.02f);
    }

    [PrivateArtFact(RigFile, RigAtlasFile)]
    public void Eyelid_BlinksOnlyOverTheBeaklessHead()
    {
        var profile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        var rig = LoadRig(out var controller);

        var blinked = false;
        for (var i = 0; i < 600; i++)
        {
            Pose(rig, controller, profile, LalaExpression.Neutral, 0f, null);
            blinked |= rig.IsBlinking;
        }

        Assert.True(blinked);

        foreach (var expression in new[]
                 {
                     LalaExpression.Victory, LalaExpression.GentleDoubt,
                     LalaExpression.Encouraging, LalaExpression.ComicStartle,
                 })
        {
            for (var i = 0; i < 600; i++)
            {
                Pose(rig, controller, profile, expression, 0f, null);
                Assert.False(rig.IsBlinking);
            }
        }
    }

    [PrivateArtFact(RigFile, RigAtlasFile)]
    public void FarWing_OnlyAppearsPointingWhenThereIsATarget()
    {
        var profile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        var rig = LoadRig(out var controller);
        var slot = rig.Document.PointIk!.Value.Slot;

        Pose(rig, controller, profile, LalaExpression.Encouraging, 0f, null);
        Assert.Equal(-1, rig.VisibleMesh(slot));

        for (var i = 0; i < 60; i++)
            Pose(rig, controller, profile, LalaExpression.Encouraging, 0f, LalaSplashActor.PrimaryCtaPoint);

        Assert.Equal("chr_lala_wing_far_point", rig.VisibleRegion(slot));
        var ik = rig.Document.PointIk!.Value;
        Assert.True(rig.BonePosition(ik.Tip).X > rig.BonePosition(ik.Upper).X + 20f); // aponta para o JOGAR, à direita
    }

    [PrivateArtFact(RigFile, RigAtlasFile)]
    public void Clips_EndOnTimeOrWithTheSpeechAndReturnToIdle()
    {
        var actor = LoadActor(loadAtlas: false, out var profile);
        Assert.Equal("idle", actor.CurrentClipId);

        actor.Trigger("nao_existe");
        Assert.Equal("idle", actor.CurrentClipId);

        // A saudação acompanha a fala e termina com ela
        actor.Trigger("greet");
        Run(actor, profile, 2f, isSpeaking: true);
        Assert.Equal("greet", actor.CurrentClipId);
        Run(actor, profile, Step, isSpeaking: false);
        Assert.Equal("idle", actor.CurrentClipId);

        // Sem voz alguma espera um instante e desiste
        actor.Trigger("greet");
        Run(actor, profile, 0.4f);
        Assert.Equal("greet", actor.CurrentClipId);
        Run(actor, profile, 0.4f);
        Assert.Equal("idle", actor.CurrentClipId);

        // Fala longa: no máximo 6 s
        actor.Trigger("greet");
        Run(actor, profile, 5.8f, isSpeaking: true);
        Assert.Equal("greet", actor.CurrentClipId);
        Run(actor, profile, 0.4f, isSpeaking: true);
        Assert.NotEqual("greet", actor.CurrentClipId);

        actor = LoadActor(loadAtlas: false, out profile);
        foreach (var (clip, seconds) in new[] { ("cheer", 0.9f), ("startle", 1.0f), ("doubt", 1.6f) })
        {
            actor.Trigger(clip);
            Run(actor, profile, seconds - 0.1f);
            Assert.Equal(clip, actor.CurrentClipId);
            Run(actor, profile, 0.2f);
            Assert.Equal("idle", actor.CurrentClipId);
        }
    }

    [PrivateArtFact(RigFile, RigAtlasFile)]
    public void Greet_EndsWhenAnotherLineCutsIn()
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 42);
        var profile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        var actor = Assert.IsType<LalaSplashActor>(LalaSplashActor.TryLoad(services, profile));

        services.Speech.Speak("Olá! Bem-vindo ao Alpha Kids!");
        actor.Trigger("greet");
        Run(actor, profile, 1f, isSpeaking: true);
        Assert.Equal("greet", actor.CurrentClipId);

        // Toque no Tico: a fala em curso passa a ser a dele e a Lalá não o dubla
        services.Speech.Speak("Oi, eu sou o Tico!");
        Run(actor, profile, Step, isSpeaking: true);
        Assert.Equal("idle", actor.CurrentClipId);
    }

    [PrivateArtFact(RigFile, RigAtlasFile)]
    public void PointingAtPlay_FollowsItsTimerAndStaysQuietUnderAModal()
    {
        var actor = LoadActor(loadAtlas: false, out var profile);

        Run(actor, profile, 6.8f);
        Assert.Equal("idle", actor.CurrentClipId);
        Run(actor, profile, 0.4f);
        Assert.Equal("point_cta", actor.CurrentClipId);
        Run(actor, profile, 2.4f);
        Assert.Equal("idle", actor.CurrentClipId);

        // Próxima vez 12 s depois da primeira
        Run(actor, profile, 9.2f);
        Assert.Equal("idle", actor.CurrentClipId);
        Run(actor, profile, 0.8f);
        Assert.Equal("point_cta", actor.CurrentClipId);

        // Abrir um modal interrompe o apontar e o tempo para de contar
        Run(actor, profile, Step, modalOpen: true);
        Assert.Equal("idle", actor.CurrentClipId);
        Run(actor, profile, 30f, modalOpen: true);
        Assert.Equal("idle", actor.CurrentClipId);
    }

    [PrivateArtFact(RigFile, RigAtlasFile)]
    public void HitTest_OnlyWorksOverHerBodyWhileTheAtlasIsResident()
    {
        Assert.False(LoadActor(loadAtlas: false, out _).HitTest(Torso));

        var actor = LoadActor(loadAtlas: true, out _);
        Assert.True(actor.HitTest(Torso));
        Assert.False(actor.HitTest(new Vector2(640f, 412f)));
        Assert.False(actor.HitTest(new Vector2(150f, 300f)));
    }

    [PrivateArtTheory(RigFile, RigAtlasFile)]
    [InlineData(GraphicsQualityLevel.Low)]
    [InlineData(GraphicsQualityLevel.Medium)]
    [InlineData(GraphicsQualityLevel.High)]
    public void Actor_AllocatesNothingOver12000Frames(GraphicsQualityLevel level)
    {
        var actor = LoadActor(loadAtlas: true, out _);
        var profile = GraphicsQualityProfiles.ForLevel(level);

        for (var i = 0; i < 600; i++)
            Frame(i);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 600; i < 12_600; i++)
            Frame(i);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, allocated);

        void Frame(int i)
        {
            if (i % 900 == 100)
                actor.Trigger("greet");
            else if (i % 900 == 400)
                actor.Trigger("cheer");
            else if (i % 900 == 600)
                actor.Trigger("startle");
            else if (i % 900 == 750)
                actor.Trigger("doubt");

            var speaking = i % 240 < 120;
            var amplitude = speaking ? MathF.Abs(MathF.Sin(i * 0.13f)) : 0f;
            var pointer = new Vector2(640f + (MathF.Sin(i * 0.01f) * 500f), 360f);
            actor.Update(Step, Vector2.Zero, amplitude, speaking, pointer, modalOpen: false, profile);
            actor.DrawPerch();
            actor.Draw();
            actor.HitTest(pointer);
        }
    }

    [PrivateArtTheory(RigFile, RigAtlasFile)]
    [InlineData("\"schemaVersion\": 1", "\"schemaVersion\": 2")]
    [InlineData("\"id\": \"tail_tip\", \"parent\": 2", "\"id\": \"tail_tip\", \"parent\": 1")]
    [InlineData("\"wing_far\": \"point\"", "\"wing_far\": \"fist\"")]
    [InlineData("\"durationSeconds\": 1.6", "\"durationSeconds\": 0")]
    [InlineData("\"attachment\": \"round_o\"", "\"attachment\": \"round_x\"")]
    [InlineData("\"meshes\": [", "\"meshes\": [null, ")]
    public void RigMetadata_OutsideTheContractIsRejected(string original, string replacement)
    {
        var json = File.ReadAllText(LalaSplashActor.DefaultRigPath);
        var broken = json.Replace(original, replacement, StringComparison.Ordinal);
        Assert.NotEqual(json, broken);

        Assert.Throws<InvalidDataException>(() => TexturedRigDocument.Parse(broken, TexturedMeshRig2D.ParseJson(broken)));
    }

    private static int Slot(TexturedCharacterRig rig, string id) =>
        rig.Document.Slots.Select((slot, index) => (slot.Id, index)).Single(s => s.Id == id).index;

    private static TexturedCharacterRig LoadRig(out LalaRigController controller)
    {
        var json = File.ReadAllText(LalaSplashActor.DefaultRigPath);
        var meshes = TexturedMeshRig2D.ParseJson(json);
        controller = new LalaRigController();
        return new TexturedCharacterRig(meshes, TexturedRigDocument.Parse(json, meshes));
    }

    private static void Pose(
        TexturedCharacterRig rig,
        LalaRigController controller,
        GraphicsQualityProfile profile,
        LalaExpression expression,
        float speech,
        Vector2? target)
    {
        var pose = new RigArtPose(LalaSplashActor.FeetAnchor, 1f, 1, expression, target, speech);
        rig.Pose(controller, in pose, profile, Step);
    }

    private static LalaSplashActor LoadActor(bool loadAtlas, out GraphicsQualityProfile profile)
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 42);
        profile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        if (loadAtlas)
        {
            var result = services.ToonAtlases.Load("lala_rig", profile.ToToonRenderProfile(), profile.WorldRenderScale);
            Assert.True(result.IsLoaded, result.Reason);
        }

        return Assert.IsType<LalaSplashActor>(LalaSplashActor.TryLoad(services, profile));
    }

    private static void Run(
        LalaSplashActor actor,
        GraphicsQualityProfile profile,
        float seconds,
        bool isSpeaking = false,
        bool modalOpen = false)
    {
        var frames = Math.Max(1, (int)MathF.Round(seconds / Step));
        for (var i = 0; i < frames; i++)
            actor.Update(Step, Vector2.Zero, isSpeaking ? 0.6f : 0f, isSpeaking, Vector2.Zero, modalOpen, profile);
    }
}
