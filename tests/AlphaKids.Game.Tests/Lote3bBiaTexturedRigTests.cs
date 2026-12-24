using System.Numerics;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Toon.Lala;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Core;
using AlphaKids.Game.Toon;

namespace AlphaKids.Game.Tests;

/// <summary>
/// Lote 3b: a Bia texturizada como guia das lições — densidade por perfil, troca de desenhos por expressão, caderno em
/// uma das mãos, óculos escondidos (DEC-11), puff com inércia, boca, piscada, IK apontando fora da zona de leitura, pés
/// plantados e 0 B por quadro. Os testes que precisam do <c>bia.rig.json</c> e do atlas <c>bia_rig</c> (ambos locais)
/// terminam cedo sem eles.
/// </summary>
public sealed class Lote3bBiaTexturedRigTests
{
    private const float Step = 1f / 60f;
    private const float HeightPx = 232f;

    private static readonly Vector2 Feet = new(640f, 600f);

    private static string RigPath => new CharacterRigCatalog().PathFor("bia");

    private static bool HasLocalRigAssets() =>
        File.Exists(RigPath)
        && File.Exists(Path.Combine(AppContext.BaseDirectory, "Assets", "Toon", "atlas", "bia_rig.atlas.json"));

    [Theory]
    [InlineData(GraphicsQualityLevel.Low, RigDetail.Lite, 96)]
    [InlineData(GraphicsQualityLevel.Medium, RigDetail.Torso, 112)]
    [InlineData(GraphicsQualityLevel.High, RigDetail.Full, 112)]
    [InlineData(GraphicsQualityLevel.VeryHigh, RigDetail.Full, 220)]
    public void VisibleVertices_StayWithinTheProfileBudgetInEveryExpression(
        GraphicsQualityLevel level,
        RigDetail detail,
        int budget)
    {
        if (!HasLocalRigAssets()) return;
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

    [Fact]
    public void Mouth_OpensWithSpeechAndClosesInSilence()
    {
        if (!HasLocalRigAssets()) return;
        var profile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        var rig = LoadRig(out var controller);
        var mouth = SlotIndex(rig, "mouth");

        var opened = false;
        for (var i = 0; i < 90; i++)
        {
            Pose(rig, controller, profile, LalaExpression.Speaking, 0.8f, null);
            opened |= rig.IsMouthOpen && rig.VisibleRegion(mouth).StartsWith("chr_bia_mouth_open_", StringComparison.Ordinal);
        }

        Assert.True(opened);

        for (var i = 0; i < 30; i++)
            Pose(rig, controller, profile, LalaExpression.Neutral, 0f, null);

        Assert.False(rig.IsMouthOpen);
        Assert.Equal("chr_bia_mouth_closed_smile", rig.VisibleRegion(mouth));
    }

    [Fact]
    public void Expressions_SwapHeadHandsAndNotebook()
    {
        if (!HasLocalRigAssets()) return;
        var profile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        var rig = LoadRig(out var controller);
        var head = rig.Document.HeadSlot;
        var handL = SlotIndex(rig, "hand_l");
        var handR = SlotIndex(rig, "hand_r");
        var propL = SlotIndex(rig, "prop");
        var propR = SlotIndex(rig, "prop_r");

        Pose(rig, controller, profile, LalaExpression.Neutral, 0f, null);
        Assert.Equal("chr_bia_head_base_closed", rig.VisibleRegion(head));
        Assert.Equal("chr_bia_prop_seed_notebook", rig.VisibleRegion(propL));
        Assert.Equal(string.Empty, rig.VisibleRegion(propR));

        // O braço esquerdo sai para falar: o caderno passa para a mão direita
        Pose(rig, controller, profile, LalaExpression.Speaking, 0f, null);
        Assert.Equal(string.Empty, rig.VisibleRegion(propL));
        Assert.Equal("chr_bia_prop_seed_notebook_r", rig.VisibleRegion(propR));
        Assert.Equal("chr_bia_hand_open_l", rig.VisibleRegion(handL));

        Pose(rig, controller, profile, LalaExpression.Victory, 0f, null);
        Assert.Equal("chr_bia_head_victory", rig.VisibleRegion(head));
        Assert.Equal("chr_bia_hand_fist_r", rig.VisibleRegion(handR));
        Assert.Equal("chr_bia_prop_seed_notebook", rig.VisibleRegion(propL));

        Pose(rig, controller, profile, LalaExpression.ComicStartle, 0f, null);
        Assert.Equal("chr_bia_head_startled", rig.VisibleRegion(head));
        Assert.Equal("chr_bia_hand_spread_r", rig.VisibleRegion(handR));
    }

    [Fact]
    public void EveryExpression_KeepsOneNotebookOnePuffAndNoGlasses()
    {
        if (!HasLocalRigAssets()) return;
        var profile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        var rig = LoadRig(out var controller);
        var propL = SlotIndex(rig, "prop");
        var propR = SlotIndex(rig, "prop_r");
        var puff = SlotIndex(rig, "hat");       // o slot "hat" entra no enquadramento do retrato
        var glasses = SlotIndex(rig, "glasses");

        foreach (var expression in Enum.GetValues<LalaExpression>())
        {
            Pose(rig, controller, profile, expression, 0f, null);
            Assert.True(
                (rig.VisibleRegion(propL).Length == 0) != (rig.VisibleRegion(propR).Length == 0),
                $"{expression}: o caderno deve estar em exatamente uma das mãos");
            Assert.Equal("chr_bia_hair_puff", rig.VisibleRegion(puff));
            Assert.Equal(string.Empty, rig.VisibleRegion(glasses));
        }
    }

    [Fact]
    public void HairPuff_FollowsTheExpressionWithInertia()
    {
        if (!HasLocalRigAssets()) return;
        var profile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        var rig = LoadRig(out var controller);
        var puff = BoneIndex(rig, "hair_puff");
        var head = BoneIndex(rig, "head");
        float Sway() => MathF.IEEERemainder(rig.BoneAngle(puff) - rig.BoneAngle(head), MathF.Tau) * 180f / MathF.PI;

        for (var i = 0; i < 120; i++)
            Pose(rig, controller, profile, LalaExpression.Neutral, 0f, null);
        var rest = Sway();

        var previous = rest;
        var first = 0f;
        var largest = 0f;
        for (var i = 0; i < 90; i++)
        {
            Pose(rig, controller, profile, LalaExpression.ComicStartle, 0f, null);
            var now = Sway();
            var moved = MathF.Abs(now - previous);
            if (i == 0)
                first = moved;
            largest = Math.Max(largest, moved);
            previous = now;
        }

        Assert.True(MathF.Abs(previous - rest) > 5f, $"o puff deveria balançar ({previous - rest:0.0} graus)");
        Assert.True(first < 3f && largest < 4f, $"o puff saltou (primeiro quadro {first:0.0}, maior {largest:0.0} graus)");
    }

    [Fact]
    public void Eyelid_BlinksOnlyOverTheNeutralHead()
    {
        if (!HasLocalRigAssets()) return;
        var profile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        var rig = LoadRig(out var controller);

        var blinked = false;
        for (var i = 0; i < 600; i++)
        {
            Pose(rig, controller, profile, LalaExpression.Neutral, 0f, null);
            blinked |= rig.IsBlinking;
        }

        Assert.True(blinked);

        foreach (var expression in new[] { LalaExpression.Victory, LalaExpression.ComicStartle })
        {
            for (var i = 0; i < 600; i++)
            {
                Pose(rig, controller, profile, expression, 0f, null);
                Assert.False(rig.IsBlinking);
            }
        }
    }

    [Fact]
    public void Point_AimsTheForearmAtTheHintAndLetsGoWithoutIt()
    {
        if (!HasLocalRigAssets()) return;
        var profile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        var rig = LoadRig(out var controller);
        var hand = SlotIndex(rig, "hand_l");
        var ik = rig.Document.PointIk!.Value;
        var target = Feet + new Vector2(300f, -220f);

        for (var i = 0; i < 90; i++)
            Pose(rig, controller, profile, LalaExpression.Encouraging, 0f, target);

        Assert.True(rig.IsPointing);
        Assert.Equal("chr_bia_hand_point_l", rig.VisibleRegion(hand));

        // O antebraço segue a direção do alvo (folga para o limite de alcance e o ângulo do cotovelo)
        var elbow = rig.BonePosition(ik.Lower);
        var wrist = rig.BonePosition(ik.Tip);
        var toTarget = Vector2.Normalize(target - elbow);
        Assert.True(Vector2.Dot(Vector2.Normalize(wrist - elbow), toTarget) > 0.8f, "o antebraço deveria apontar para a dica");

        for (var i = 0; i < 90; i++)
            Pose(rig, controller, profile, LalaExpression.Neutral, 0f, null);

        Assert.False(rig.IsPointing);
        Assert.Equal("chr_bia_hand_l", rig.VisibleRegion(hand));
    }

    [Fact]
    public void Point_DoesNotReachIntoTheProtectedReadingZone()
    {
        if (!HasLocalRigAssets()) return;
        var profile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        var rig = LoadRig(out var controller);
        var hand = SlotIndex(rig, "hand_l");
        var target = Feet + new Vector2(300f, -220f);
        var reading = new LalaRect2D(Feet.X + 40f, Feet.Y - 400f, 600f, 500f);

        for (var i = 0; i < 90; i++)
        {
            var pose = new RigArtPose(
                Feet, rig.ScaleForHeight(HeightPx), 1, LalaExpression.Encouraging, target, 0f, reading);
            rig.Pose(controller, in pose, profile, Step);
            Assert.False(rig.IsPointing);
        }

        Assert.Equal("chr_bia_hand_open_l", rig.VisibleRegion(hand));
    }

    [Theory]
    [InlineData(GraphicsQualityLevel.Low)]
    [InlineData(GraphicsQualityLevel.High)]
    public void Point_RaisesTheArmFromRestWithoutSnapping(GraphicsQualityLevel level)
    {
        if (!HasLocalRigAssets()) return;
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

    [Theory]
    [InlineData(GraphicsQualityLevel.Low)]
    [InlineData(GraphicsQualityLevel.High)]
    public void Point_TurnsTheHandSmoothlyWhenTheHintMovesOrEnds(GraphicsQualityLevel level)
    {
        if (!HasLocalRigAssets()) return;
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
        Assert.True(largest < 15f, $"a mão saltou {largest:0.0} graus num quadro");
    }

    [Theory]
    [InlineData(GraphicsQualityLevel.Low)]
    [InlineData(GraphicsQualityLevel.High)]
    public void Breathing_LiftsTheChestWhileTheSneakersStayPlanted(GraphicsQualityLevel level)
    {
        if (!HasLocalRigAssets()) return;
        var profile = GraphicsQualityProfiles.ForLevel(level);
        var rig = LoadRig(out var controller);
        var sneaker = SlotIndex(rig, "sneaker_l");
        var headBone = BoneIndex(rig, "head");

        Pose(rig, controller, profile, LalaExpression.Neutral, 0f, null);
        var mesh = rig.VisibleMesh(sneaker);
        var rest = rig.Meshes.GetDeformedVertices(mesh).ToArray();
        var highest = float.MaxValue;
        var lowest = float.MinValue;

        for (var i = 0; i < 240; i++)
        {
            Pose(rig, controller, profile, LalaExpression.Neutral, 0f, null);
            var now = rig.Meshes.GetDeformedVertices(mesh);
            for (var v = 0; v < rest.Length; v++)
                Assert.True(Vector2.Distance(rest[v], now[v]) < 0.01f, $"tênis mexeu no quadro {i} (vértice {v})");

            var head = rig.BonePosition(headBone).Y;
            highest = Math.Min(highest, head);
            lowest = Math.Max(lowest, head);
        }

        Assert.True(lowest - highest > 0.5f, $"a cabeça deveria subir e descer com a respiração ({lowest - highest:0.00} px)");
    }

    [Theory]
    [InlineData(GraphicsQualityLevel.Low)]
    [InlineData(GraphicsQualityLevel.Medium)]
    [InlineData(GraphicsQualityLevel.High)]
    public void Guide_AllocatesNothingOver12000Frames(GraphicsQualityLevel level)
    {
        if (!HasLocalRigAssets()) return;
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 45);
        var profile = GraphicsQualityProfiles.ForLevel(level);
        var actor = Assert.IsType<CharacterRigActor>(CharacterRigActor.TryCreate(services, "bia"));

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

    [Fact]
    public void TutorView_UsesTheTexturedBiaForHerVoice()
    {
        if (!HasLocalRigAssets()) return;
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 46);
        var profile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        var view = new LalaTutorStageView();
        view.UseTexturedGuides(services);

        for (var i = 0; i < 30; i++)
        {
            view.Update(
                Step, Feet, 1.48f, WorldTheme.Praia, LalaExpression.Neutral, 0f, profile, persona: VoicePersona.BiaSuave);
        }

        Assert.Equal("bia", view.TexturedGuide?.CharacterId);
    }

    [Theory]
    [InlineData("\"driver\": \"poses\"", "\"driver\": \"bones\"")]
    [InlineData("\"head\": \"head\" }", "\"head\": \"cabeca\" }")]
    [InlineData("\"id\": \"torso\", \"parent\": 1", "\"id\": \"torso\", \"parent\": 5")]
    [InlineData("\"tip\": 9", "\"tip\": 10")]
    [InlineData("\"attachment\": \"point\"", "\"attachment\": \"pointing\"")]
    [InlineData("\"attachment\": \"open_small\"", "\"attachment\": \"open_tiny\"")]
    [InlineData("\"meshes\": [", "\"meshes\": [null, ")]
    public void RigMetadata_OutsideTheContractIsRejected(string original, string replacement)
    {
        if (!HasLocalRigAssets()) return;
        var json = File.ReadAllText(RigPath);
        var broken = json.Replace(original, replacement, StringComparison.Ordinal);
        Assert.NotEqual(json, broken);

        Assert.Throws<InvalidDataException>(() => TexturedRigDocument.Parse(broken, TexturedMeshRig2D.ParseJson(broken)));
    }

    private static TexturedCharacterRig LoadRig(out LalaRigController controller)
    {
        controller = new LalaRigController();
        return Assert.IsType<TexturedCharacterRig>(new CharacterRigCatalog().TryCreate("bia"));
    }

    private static int SlotIndex(TexturedCharacterRig rig, string id) =>
        rig.Document.Slots.Select((slot, index) => (slot.Id, index)).Single(s => s.Id == id).index;

    private static int BoneIndex(TexturedCharacterRig rig, string id) =>
        rig.Document.Bones.Select((bone, index) => (bone.Id, index)).Single(b => b.Id == id).index;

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
