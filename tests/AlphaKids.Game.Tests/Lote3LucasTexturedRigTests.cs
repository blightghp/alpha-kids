using System.Numerics;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Toon.Lala;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Core;
using AlphaKids.Game.Toon;

namespace AlphaKids.Game.Tests;

/// <summary>
/// Lote 3 (WBS 0.5.2): o Lucas texturizado como guia das lições — densidade por perfil, troca de desenhos por expressão,
/// boca, piscada, IK apontando, pés plantados, 0 B por quadro e a volta ao desenho vetorial sem a arte local.
/// Os testes que precisam do <c>lucas.rig.json</c> e do atlas <c>lucas_rig</c> (ambos locais) terminam cedo sem eles;
/// os dos visemas, da gola e do braço erguido aparecem como ignorados (<see cref="PrivateArtFactAttribute"/>).
/// </summary>
public sealed class Lote3LucasTexturedRigTests
{
    private const string RigFile = "Toon/rig/lucas.rig.json";
    private const string RigAtlasFile = "Toon/atlas/lucas_rig.atlas.json";

    private const float Step = 1f / 60f;
    private const float HeightPx = 232f;

    private static readonly Vector2 Feet = new(640f, 600f);

    private static string RigPath => new CharacterRigCatalog().PathFor("lucas");

    [Fact]
    public void Catalog_WithoutLocalArtLeavesTheSceneWithTheVectorGuides()
    {
        var empty = new CharacterRigCatalog(Path.Combine(Path.GetTempPath(), "alphakids-sem-arte-" + Guid.NewGuid().ToString("N")));
        Assert.Null(empty.TryCreate("lucas"));
        Assert.Null(empty.TryCreate("lala"));

        // O id vira nome de arquivo: só o formato dos atlas passa
        Assert.Null(empty.TryCreate("..\\lala"));
        Assert.Null(empty.TryCreate("Lucas"));

        Assert.Equal("lala", CharacterRigCatalog.CharacterIdFor(VoicePersona.LalaJovem));
        Assert.Equal("lucas", CharacterRigCatalog.CharacterIdFor(VoicePersona.LucasJovem));
        Assert.Equal("bia", CharacterRigCatalog.CharacterIdFor(VoicePersona.BiaSuave));
    }

    [PrivateArtTheory(RigFile, RigAtlasFile)]
    [InlineData(GraphicsQualityLevel.Low, RigDetail.Lite, 96)]
    [InlineData(GraphicsQualityLevel.Medium, RigDetail.Torso, 112)]
    [InlineData(GraphicsQualityLevel.High, RigDetail.Full, 112)]
    [InlineData(GraphicsQualityLevel.VeryHigh, RigDetail.Full, 220)]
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
            for (var i = 0; i < 600; i++)
            {
                var speech = expression == LalaExpression.Speaking ? MathF.Abs(MathF.Sin(i * 0.11f)) : 0f;
                Pose(rig, controller, profile, expression, speech, Feet + new Vector2(200f, -200f));
                most = Math.Max(most, rig.VisibleVertexCount);
            }

            Assert.Equal(detail, rig.Detail);
            Assert.InRange(most, 4, budget);
        }
    }

    [PrivateArtFact(RigFile, RigAtlasFile)]
    public void Mouth_OpensWithSpeechAndClosesInSilence()
    {
        var profile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        var rig = LoadRig(out var controller);
        var mouth = SlotIndex(rig, "mouth");

        var opened = false;
        for (var i = 0; i < 90; i++)
        {
            Pose(rig, controller, profile, LalaExpression.Speaking, 0.8f, null);
            opened |= rig.IsMouthOpen && rig.VisibleRegion(mouth).StartsWith("chr_lucas_mouth_open_", StringComparison.Ordinal);
        }

        Assert.True(opened);

        for (var i = 0; i < 30; i++)
            Pose(rig, controller, profile, LalaExpression.Neutral, 0f, null);

        Assert.False(rig.IsMouthOpen);
        Assert.Equal("chr_lucas_mouth_closed_smile", rig.VisibleRegion(mouth));
    }

    [PrivateArtFact(RigFile, RigAtlasFile)]
    public void Expressions_SwapHeadHandsAndProps()
    {
        var profile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        var rig = LoadRig(out var controller);
        var head = rig.Document.HeadSlot;
        var hand = SlotIndex(rig, "hand_l");
        var prop = SlotIndex(rig, "prop");

        Pose(rig, controller, profile, LalaExpression.Neutral, 0f, null);
        Assert.Equal("chr_lucas_head_base_closed", rig.VisibleRegion(head));
        Assert.Equal(string.Empty, rig.VisibleRegion(prop));

        Pose(rig, controller, profile, LalaExpression.Victory, 0f, null);
        Assert.Equal("chr_lucas_head_victory", rig.VisibleRegion(head));
        Assert.Equal("chr_lucas_hand_fist_l", rig.VisibleRegion(hand));

        Pose(rig, controller, profile, LalaExpression.GentleDoubt, 0f, null);
        Assert.Equal("chr_lucas_prop_compass", rig.VisibleRegion(prop));
        Assert.Equal("chr_lucas_hand_hold_compass_l", rig.VisibleRegion(hand));

        Pose(rig, controller, profile, LalaExpression.ComicStartle, 0f, null);
        Assert.Equal("chr_lucas_head_startled", rig.VisibleRegion(head));
        Assert.Equal("chr_lucas_hand_spread_l", rig.VisibleRegion(hand));
    }

    [PrivateArtFact("Toon/atlas/lucas_rig.atlas.json", "Toon/rig/lucas.rig.json")]
    public void Visemes_StepThroughEightLevelsByOpennessAndCloseInSilence()
    {
        var profile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        var rig = LoadRig(out var controller);
        var mouth = SlotIndex(rig, "mouth");

        // Uma amplitude dentro de cada faixa, da boca fechada à mais aberta; 12 quadros passam do tempo de cada desenho
        (float Speech, string Name)[] steps =
        [
            (0f, "closed_smile"), (0.10f, "mbp"), (0.20f, "teeth"), (0.32f, "open_small"),
            (0.44f, "round_o"), (0.58f, "open_tall"), (0.72f, "open_mid"), (0.90f, "open_wide"),
        ];

        for (var level = 0; level < steps.Length; level++)
        {
            for (var i = 0; i < 12; i++)
                Pose(rig, controller, profile, LalaExpression.Speaking, steps[level].Speech, null);

            Assert.Equal(level, rig.MouthLevel);
            Assert.Equal("chr_lucas_mouth_" + steps[level].Name, rig.VisibleRegion(mouth));
        }

        for (var i = 0; i < 30; i++)
            Pose(rig, controller, profile, LalaExpression.Speaking, 0f, null);

        Assert.False(rig.IsMouthOpen);
        Assert.Equal("chr_lucas_mouth_closed_smile", rig.VisibleRegion(mouth));
    }

    [PrivateArtFact("Toon/atlas/lucas_rig.atlas.json", "Toon/rig/lucas.rig.json")]
    public void RestMouths_FollowTheExpressionAndGiveWayToSpeech()
    {
        var profile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        var rig = LoadRig(out var controller);
        var mouth = SlotIndex(rig, "mouth");

        // Os nove desenhos da folha de bocas e a boca da dúvida estão todos no slot
        var drawings = rig.Document.Slots[mouth].Attachments.Select(a => a.RegionId).Order(StringComparer.Ordinal);
        string[] names =
        [
            "closed_smile", "doubt", "grin", "mbp", "open_mid", "open_small", "open_tall", "open_wide", "round_o", "teeth",
        ];
        Assert.Equal(names.Select(name => "chr_lucas_mouth_" + name), drawings);

        void Settle(LalaExpression expression, float speech, string region)
        {
            for (var i = 0; i < 30; i++)
                Pose(rig, controller, profile, expression, speech, null);

            Assert.Equal(region, rig.VisibleRegion(mouth));
        }

        Settle(LalaExpression.Neutral, 0f, "chr_lucas_mouth_closed_smile");
        Settle(LalaExpression.Encouraging, 0f, "chr_lucas_mouth_grin");
        Settle(LalaExpression.Encouraging, 0.9f, "chr_lucas_mouth_open_wide");
        Settle(LalaExpression.GentleDoubt, 0f, "chr_lucas_mouth_doubt");
        Settle(LalaExpression.Victory, 0f, string.Empty);       // cabeças com a boca pintada
        Settle(LalaExpression.ComicStartle, 0f, string.Empty);
    }

    [PrivateArtFact("Toon/atlas/lucas_rig.atlas.json", "Toon/rig/lucas.rig.json")]
    public void RaisedArms_FillTheFarShoulderAndKeepTheNearStrapOverTheSleeve()
    {
        var profile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        var rig = LoadRig(out var controller);
        var shoulder = SlotIndex(rig, "shoulder_l");
        var strap = SlotIndex(rig, "strap_r");

        // A cunha do ombro de lá fica atrás do tronco; a alça de cá passa por cima da manga, mas sob o antebraço
        Assert.True(shoulder < SlotIndex(rig, "torso"));
        Assert.InRange(strap, SlotIndex(rig, "arm_r_upper") + 1, SlotIndex(rig, "arm_r_fore") - 1);

        foreach (var expression in Enum.GetValues<LalaExpression>())
        {
            Pose(rig, controller, profile, expression, 0f, null);
            var (wedge, band) = expression switch
            {
                LalaExpression.Victory => ("chr_lucas_shoulder_l_victory", "chr_lucas_strap_r"),
                LalaExpression.ComicStartle => ("chr_lucas_shoulder_l_startled", "chr_lucas_strap_r"),
                _ => (string.Empty, string.Empty),
            };

            Assert.Equal(wedge, rig.VisibleRegion(shoulder));
            Assert.Equal(band, rig.VisibleRegion(strap));
        }
    }

    [PrivateArtFact("Toon/atlas/lucas_rig.atlas.json", "Toon/rig/lucas.rig.json")]
    public void Neck_IsPartOfTheTorsoAndReachesUnderTheChinInEveryExpression()
    {
        // Gola fechada e pescoço inteiro fazem parte do tronco: sem peça solta, e o desenho do tronco sobe além da
        // base da cabeça, sem fresta sob o queixo
        var profile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        var rig = LoadRig(out var controller);
        Assert.DoesNotContain(rig.Document.Slots, slot => slot.Id is "neck" or "neck_bleed");

        foreach (var expression in Enum.GetValues<LalaExpression>())
        {
            for (var i = 0; i < 60; i++)
                Pose(rig, controller, profile, expression, 0f, null);

            var torsoTop = float.MaxValue;
            foreach (var vertex in rig.Meshes.GetDeformedVertices(rig.VisibleMesh(rig.Document.TorsoSlot)))
                torsoTop = MathF.Min(torsoTop, vertex.Y);
            var headBottom = float.MinValue;
            foreach (var vertex in rig.Meshes.GetDeformedVertices(rig.VisibleMesh(rig.Document.HeadSlot)))
                headBottom = MathF.Max(headBottom, vertex.Y);
            Assert.True(torsoTop < headBottom, $"{expression}: tronco a partir de {torsoTop:0.0}, queixo em {headBottom:0.0}");
        }
    }

    [PrivateArtFact(RigFile, RigAtlasFile)]
    public void Eyelid_BlinksOnlyOverTheNeutralHead()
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

        for (var i = 0; i < 600; i++)
        {
            Pose(rig, controller, profile, LalaExpression.Victory, 0f, null);
            Assert.False(rig.IsBlinking);
        }
    }

    [PrivateArtFact(RigFile, RigAtlasFile)]
    public void Point_AimsTheForearmAtTheHintAndLetsGoWithoutIt()
    {
        var profile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        var rig = LoadRig(out var controller);
        var hand = SlotIndex(rig, "hand_l");
        var ik = rig.Document.PointIk!.Value;
        var target = Feet + new Vector2(300f, -220f);

        for (var i = 0; i < 90; i++)
            Pose(rig, controller, profile, LalaExpression.Encouraging, 0f, target);

        Assert.True(rig.IsPointing);
        Assert.Equal("chr_lucas_hand_point_l", rig.VisibleRegion(hand));

        // O antebraço segue a direção do alvo (folga para o limite de alcance e o ângulo do cotovelo)
        var elbow = rig.BonePosition(ik.Lower);
        var wrist = rig.BonePosition(ik.Tip);
        var toTarget = Vector2.Normalize(target - elbow);
        Assert.True(Vector2.Dot(Vector2.Normalize(wrist - elbow), toTarget) > 0.8f, "o antebraço deveria apontar para a dica");

        for (var i = 0; i < 90; i++)
            Pose(rig, controller, profile, LalaExpression.Neutral, 0f, null);

        Assert.False(rig.IsPointing);
        Assert.Equal("chr_lucas_hand_l", rig.VisibleRegion(hand));
    }

    [PrivateArtTheory(RigFile, RigAtlasFile)]
    [InlineData(GraphicsQualityLevel.Low)]
    [InlineData(GraphicsQualityLevel.High)]
    public void Point_RaisesTheArmFromRestWithoutSnapping(GraphicsQualityLevel level)
    {
        var profile = GraphicsQualityProfiles.ForLevel(level);
        var rig = LoadRig(out var controller);
        var ik = rig.Document.PointIk!.Value;
        var target = Feet + new Vector2(300f, -220f);

        for (var i = 0; i < 60; i++)
            Pose(rig, controller, profile, LalaExpression.Neutral, 0f, null);

        var previous = rig.BonePosition(ik.Tip);
        var first = 0f;
        var largest = 0f;
        for (var i = 0; i < 90; i++)
        {
            Pose(rig, controller, profile, LalaExpression.Encouraging, 0f, target);
            var wrist = rig.BonePosition(ik.Tip);
            var moved = Vector2.Distance(previous, wrist);
            if (i == 0)
                first = moved;
            largest = Math.Max(largest, moved);
            previous = wrist;
        }

        Assert.True(rig.IsPointing);
        Assert.True(first < 6f && largest < 12f, $"o punho saltou (primeiro quadro {first:0.0} px, maior {largest:0.0} px)");
    }

    [PrivateArtTheory(RigFile, RigAtlasFile)]
    [InlineData(GraphicsQualityLevel.Low)]
    [InlineData(GraphicsQualityLevel.High)]
    public void Point_TurnsTheHandSmoothlyWhenTheHintMovesOrEnds(GraphicsQualityLevel level)
    {
        var profile = GraphicsQualityProfiles.ForLevel(level);
        var rig = LoadRig(out var controller);
        var ik = rig.Document.PointIk!.Value;
        float Wrist() => MathF.IEEERemainder(rig.BoneAngle(ik.Tip) - rig.BoneAngle(ik.Lower), MathF.Tau) * 180f / MathF.PI;

        for (var i = 0; i < 60; i++)
            Pose(rig, controller, profile, LalaExpression.Neutral, 0f, null);
        for (var i = 0; i < 90; i++)
            Pose(rig, controller, profile, LalaExpression.Encouraging, 0f, Feet + new Vector2(300f, -220f));

        var previous = Wrist();
        var largest = 0f;
        void Track(LalaExpression expression, Vector2? target)
        {
            for (var i = 0; i < 60; i++)
            {
                Pose(rig, controller, profile, expression, 0f, target);
                largest = Math.Max(largest, MathF.Abs(Wrist() - previous));
                previous = Wrist();
            }
        }

        Track(LalaExpression.Encouraging, Feet + new Vector2(-420f, -120f));    // a dica trocou de carta
        Track(LalaExpression.Encouraging, Feet + new Vector2(120f, -420f));
        Track(LalaExpression.Neutral, null);                                    // a dica acabou
        Assert.False(rig.IsPointing);
        // o braço balançando de um lado ao outro gira a mão até ~11°/quadro; um salto de verdade passa de 30°
        Assert.True(largest < 15f, $"a mão saltou {largest:0.0} graus num quadro");
    }

    [PrivateArtTheory(RigFile, RigAtlasFile)]
    [InlineData(GraphicsQualityLevel.Low)]
    [InlineData(GraphicsQualityLevel.High)]
    public void Breathing_LiftsTheChestWhileTheBootsStayPlanted(GraphicsQualityLevel level)
    {
        var profile = GraphicsQualityProfiles.ForLevel(level);
        var rig = LoadRig(out var controller);
        var boot = SlotIndex(rig, "boot_l");
        var headBone = BoneOfHead(rig);

        Pose(rig, controller, profile, LalaExpression.Neutral, 0f, null);
        var mesh = rig.VisibleMesh(boot);
        var rest = rig.Meshes.GetDeformedVertices(mesh).ToArray();
        var highest = float.MaxValue;
        var lowest = float.MinValue;

        for (var i = 0; i < 240; i++)
        {
            Pose(rig, controller, profile, LalaExpression.Neutral, 0f, null);
            var now = rig.Meshes.GetDeformedVertices(mesh);
            for (var v = 0; v < rest.Length; v++)
                Assert.True(Vector2.Distance(rest[v], now[v]) < 0.01f, $"bota mexeu no quadro {i} (vértice {v})");

            var head = rig.BonePosition(headBone).Y;
            highest = Math.Min(highest, head);
            lowest = Math.Max(lowest, head);
        }

        Assert.True(lowest - highest > 0.5f, $"a cabeça deveria subir e descer com a respiração ({lowest - highest:0.00} px)");
    }

    [PrivateArtTheory(RigFile, RigAtlasFile)]
    [InlineData(GraphicsQualityLevel.Low)]
    [InlineData(GraphicsQualityLevel.Medium)]
    [InlineData(GraphicsQualityLevel.High)]
    public void Guide_AllocatesNothingOver12000Frames(GraphicsQualityLevel level)
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 43);
        var profile = GraphicsQualityProfiles.ForLevel(level);
        var actor = Assert.IsType<CharacterRigActor>(CharacterRigActor.TryCreate(services, "lucas"));

        for (var i = 0; i < 600; i++)
            Frame(i);

        Assert.True(actor.IsDrawable);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 600; i < 12_600; i++)
            Frame(i);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, allocated);

        void Frame(int i)
        {
            var expression = (LalaExpression)(i / 300 % 6);
            Vector2? target = expression is LalaExpression.Encouraging ? new Vector2(900f, 300f) : null;
            var speech = expression is LalaExpression.Speaking ? MathF.Abs(MathF.Sin(i * 0.13f)) : 0f;
            actor.Update(Step, Feet, HeightPx, 1, expression, target, speech, null, profile);
            actor.Draw();
        }
    }

    [PrivateArtFact(RigFile, RigAtlasFile)]
    public void TutorView_UsesTheTexturedGuideOfTheChosenVoice()
    {
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 44);
        var profile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        var view = new LalaTutorStageView();
        view.UseTexturedGuides(services);

        for (var i = 0; i < 30; i++)
        {
            view.Update(
                Step, Feet, 1.48f, WorldTheme.Praia, LalaExpression.Neutral, 0f, profile, persona: VoicePersona.LucasJovem);
        }

        Assert.Equal("lucas", view.TexturedGuide?.CharacterId);

        // Persona sem rig local: volta ao desenho vetorial
        if (!File.Exists(new CharacterRigCatalog().PathFor("bia")))
        {
            view.Update(Step, Feet, 1.48f, WorldTheme.Praia, LalaExpression.Neutral, 0f, profile, persona: VoicePersona.BiaSuave);
            Assert.Null(view.TexturedGuide);
        }
    }

    [PrivateArtTheory(RigFile, RigAtlasFile)]
    [InlineData("\"driver\": \"poses\"", "\"driver\": \"bones\"")]
    [InlineData("\"head\": \"head\" }", "\"head\": \"cabeca\" }")]
    [InlineData("\"id\": \"torso\", \"parent\": 1", "\"id\": \"torso\", \"parent\": 5")]
    [InlineData("\"attachment\": \"open_small\"", "\"attachment\": \"open_tiny\"")]
    [InlineData("\"meshes\": [", "\"meshes\": [null, ")]
    public void RigMetadata_OutsideTheContractIsRejected(string original, string replacement)
    {
        var json = File.ReadAllText(RigPath);
        var broken = json.Replace(original, replacement, StringComparison.Ordinal);
        Assert.NotEqual(json, broken);

        Assert.Throws<InvalidDataException>(() => TexturedRigDocument.Parse(broken, TexturedMeshRig2D.ParseJson(broken)));
    }

    private static TexturedCharacterRig LoadRig(out LalaRigController controller)
    {
        controller = new LalaRigController();
        return Assert.IsType<TexturedCharacterRig>(new CharacterRigCatalog().TryCreate("lucas"));
    }

    private static int SlotIndex(TexturedCharacterRig rig, string id) =>
        rig.Document.Slots.Select((slot, index) => (slot.Id, index)).Single(s => s.Id == id).index;

    private static int BoneOfHead(TexturedCharacterRig rig) =>
        rig.Document.Bones.Select((bone, index) => (bone.Id, index)).Single(b => b.Id == "head").index;

    private static void Pose(
        TexturedCharacterRig rig,
        LalaRigController controller,
        GraphicsQualityProfile profile,
        LalaExpression expression,
        float speech,
        Vector2? target)
    {
        var pose = new RigArtPose(Feet, rig.ScaleForHeight(HeightPx), 1, expression, target, speech);
        rig.Pose(controller, in pose, profile, Step);
    }
}
