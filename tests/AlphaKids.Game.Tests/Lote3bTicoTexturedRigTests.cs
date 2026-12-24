using System.Numerics;
using System.Text.Json;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Toon.Lala;
using AlphaKids.Game.Core;
using AlphaKids.Game.Toon;

namespace AlphaKids.Game.Tests;

/// <summary>
/// Lote 3B: o Tico texturizado (tucano anfitrião) — densidade por perfil, bico inferior pela amplitude da fala, asas e
/// olhos por expressão, piscada, IK apontando, lenço com mola, pés plantados, toque e 0 B por quadro.
/// Os testes que precisam do <c>tico.rig.json</c> e do atlas <c>tico_rig</c> (ambos locais) terminam cedo sem eles.
/// </summary>
public sealed class Lote3bTicoTexturedRigTests
{
    private const float Step = 1f / 60f;
    private const float HeightPx = 260f;

    private static readonly Vector2 Feet = new(640f, 600f);

    private static string RigPath => new CharacterRigCatalog().PathFor("tico");

    private static string AtlasPath =>
        Path.Combine(AppContext.BaseDirectory, "Assets", "Toon", "atlas", "tico_rig.atlas.json");

    private static bool HasLocalRigAssets() => File.Exists(RigPath) && File.Exists(AtlasPath);

    [Fact]
    public void Rig_DeclaresTheHostClipsAndOnlyRegionsPresentInTheAtlas()
    {
        if (!HasLocalRigAssets()) return;
        var rig = LoadRig(out _);
        var document = rig.Document;

        Assert.Equal(RigDriver.DomainSkeleton, document.Driver);
        Assert.Equal("tico_rig", document.AtlasContext);
        foreach (var clip in new[] { "idle", "greet", "speak", "point_cta", "celebrate", "sneeze", "startle", "doubt" })
            Assert.True(document.TryGetClip(clip, out _), $"clipe ausente: {clip}");

        using var atlas = JsonDocument.Parse(File.ReadAllText(AtlasPath));
        var atlasText = atlas.RootElement.GetRawText();
        var regions = document.Slots.SelectMany(s => s.Attachments).Select(a => a.RegionId)
            .Append(document.PerchRegionId).Distinct();
        foreach (var region in regions)
            Assert.Contains($"\"{region}\"", atlasText, StringComparison.Ordinal);
    }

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
                Pose(rig, controller, profile, expression, speech, Feet + new Vector2(260f, -60f));
                most = Math.Max(most, rig.VisibleVertexCount);
            }

            Assert.Equal(detail, rig.Detail);
            Assert.InRange(most, 4, budget);
        }
    }

    [Fact]
    public void Jaw_FollowsTheSpeechAmplitudeAndClosesInSilence()
    {
        if (!HasLocalRigAssets()) return;
        var profile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        var rig = LoadRig(out var controller);
        var jaw = SlotIndex(rig, "jaw");

        string Hold(float speech)
        {
            for (var i = 0; i < 30; i++)
                Pose(rig, controller, profile, LalaExpression.Speaking, speech, null);
            return rig.VisibleRegion(jaw);
        }

        Assert.Equal("chr_tico_jaw_closed", Hold(0f));
        Assert.Equal("chr_tico_jaw_small", Hold(0.2f));
        Assert.Equal("chr_tico_jaw_mid", Hold(0.45f));
        Assert.Equal("chr_tico_jaw_wide", Hold(0.9f));
        Assert.True(rig.IsMouthOpen);
        Assert.Equal("chr_tico_jaw_closed", Hold(0f));
        Assert.False(rig.IsMouthOpen);
    }

    [Fact]
    public void Expressions_SwapWingsEyesAndBeak()
    {
        if (!HasLocalRigAssets()) return;
        var profile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        var rig = LoadRig(out var controller);
        var far = SlotIndex(rig, "wing_far");
        var near = SlotIndex(rig, "wing_near");
        var front = SlotIndex(rig, "wing_front");
        var mood = SlotIndex(rig, "eye_mood");
        var jaw = SlotIndex(rig, "jaw");

        void Settle(LalaExpression expression)
        {
            for (var i = 0; i < 20; i++)
                Pose(rig, controller, profile, expression, 0f, null);
        }

        Settle(LalaExpression.Neutral);
        Assert.Equal("chr_tico_wing_far_closed", rig.VisibleRegion(far));
        Assert.Equal("chr_tico_wing_near_closed", rig.VisibleRegion(near));
        Assert.Equal(string.Empty, rig.VisibleRegion(mood));
        Assert.Equal(string.Empty, rig.VisibleRegion(front));

        Settle(LalaExpression.Speaking);
        Assert.Equal("chr_tico_wing_far_point", rig.VisibleRegion(far));

        // Sem alvo, o "encorajando" mostra o punho de incentivo em vez da asa que aponta
        Settle(LalaExpression.Encouraging);
        Assert.Equal("chr_tico_wing_far_incentive", rig.VisibleRegion(far));
        Assert.Equal("chr_tico_jaw_small", rig.VisibleRegion(jaw));

        Settle(LalaExpression.Victory);
        Assert.Equal("chr_tico_wing_far_open", rig.VisibleRegion(far));
        Assert.Equal("chr_tico_wing_near_open", rig.VisibleRegion(near));
        Assert.Equal("chr_tico_eye_happy", rig.VisibleRegion(mood));
        Assert.Equal("chr_tico_jaw_wide", rig.VisibleRegion(jaw));

        Settle(LalaExpression.GentleDoubt);
        Assert.Equal(string.Empty, rig.VisibleRegion(far));
        Assert.Equal("chr_tico_wing_front_doubt", rig.VisibleRegion(front));

        Settle(LalaExpression.ComicStartle);
        Assert.Equal("chr_tico_eye_sneeze", rig.VisibleRegion(mood));
        Assert.Equal("chr_tico_jaw_sneeze", rig.VisibleRegion(jaw));
    }

    [Fact]
    public void Eyelid_BlinksButNeverOverTheSqueezedEyes()
    {
        if (!HasLocalRigAssets()) return;
        var profile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        var rig = LoadRig(out var controller);
        var lid = SlotIndex(rig, "eyelid");

        var blinked = false;
        for (var i = 0; i < 600; i++)
        {
            Pose(rig, controller, profile, LalaExpression.Neutral, 0f, null);
            blinked |= rig.IsBlinking && rig.VisibleRegion(lid) == "chr_tico_eyelid_closed";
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
    public void Wings_FlapOnlyWhenOpen()
    {
        if (!HasLocalRigAssets()) return;
        var profile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        var rig = LoadRig(out var controller);
        var shoulder = BoneIndex(rig, "wing_r_shoulder");

        float Swing(LalaExpression expression)
        {
            var low = float.MaxValue;
            var high = float.MinValue;
            for (var i = 0; i < 180; i++)
            {
                Pose(rig, controller, profile, expression, 0f, null);
                if (i < 60)
                    continue;
                low = Math.Min(low, rig.BoneAngle(shoulder));
                high = Math.Max(high, rig.BoneAngle(shoulder));
            }

            return high - low;
        }

        Assert.True(Swing(LalaExpression.Victory) > 0.15f, "a asa aberta deveria bater");
        Assert.True(Swing(LalaExpression.Neutral) < 0.05f, "a asa recolhida não bate");
    }

    [Theory]
    [InlineData(GraphicsQualityLevel.Low, "scarf_root", 8f)]
    [InlineData(GraphicsQualityLevel.High, "scarf_mid", 11f)]
    [InlineData(GraphicsQualityLevel.High, "scarf_tip", 15f)]
    public void ScarfEnds_SwingOnTheSpringWithinTheirLimit(GraphicsQualityLevel level, string bone, float limitDeg)
    {
        if (!HasLocalRigAssets()) return;
        var profile = GraphicsQualityProfiles.ForLevel(level);
        var rig = LoadRig(out var controller);
        var index = BoneIndex(rig, bone);
        var parent = rig.Document.Bones[index].Parent;
        var low = float.MaxValue;
        var high = float.MinValue;

        for (var i = 0; i < 600; i++)
        {
            var expression = i / 150 % 2 == 0 ? LalaExpression.Victory : LalaExpression.ComicStartle;
            Pose(rig, controller, profile, expression, 0f, null);
            var own = (rig.BoneAngle(index) - rig.BoneAngle(parent)) * 180f / MathF.PI;
            Assert.InRange(MathF.Abs(own), 0f, limitDeg + 0.01f);
            low = Math.Min(low, own);
            high = Math.Max(high, own);
        }

        Assert.True(high - low > 1f, $"a ponta do lenço quase não se mexeu ({high - low:0.00} graus)");
    }

    [Theory]
    [InlineData(GraphicsQualityLevel.Low)]
    [InlineData(GraphicsQualityLevel.High)]
    public void Point_AimsTheWingAtTheTargetWithoutSnappingAndLetsGo(GraphicsQualityLevel level)
    {
        if (!HasLocalRigAssets()) return;
        var profile = GraphicsQualityProfiles.ForLevel(level);
        var rig = LoadRig(out var controller);
        var far = SlotIndex(rig, "wing_far");
        var ik = rig.Document.PointIk!.Value;
        var target = Feet + new Vector2(360f, -90f);

        for (var i = 0; i < 60; i++)
            Pose(rig, controller, profile, LalaExpression.Neutral, 0f, null);

        var previous = rig.BonePosition(ik.Tip);
        var first = 0f;
        var largest = 0f;
        for (var i = 0; i < 90; i++)
        {
            Pose(rig, controller, profile, LalaExpression.Encouraging, 0f, target);
            var tip = rig.BonePosition(ik.Tip);
            var moved = Vector2.Distance(previous, tip);
            if (i == 0)
                first = moved;
            largest = Math.Max(largest, moved);
            previous = tip;
        }

        Assert.True(rig.IsPointing);
        Assert.Equal("chr_tico_wing_far_point", rig.VisibleRegion(far));
        Assert.True(first < 8f && largest < 14f, $"a asa saltou (primeiro quadro {first:0.0} px, maior {largest:0.0} px)");

        var shoulder = rig.BonePosition(ik.Upper);
        var aim = Vector2.Normalize(rig.BonePosition(ik.Tip) - shoulder);
        Assert.True(Vector2.Dot(aim, Vector2.Normalize(target - shoulder)) > 0.9f, "a asa deveria apontar para o alvo");

        for (var i = 0; i < 90; i++)
            Pose(rig, controller, profile, LalaExpression.Neutral, 0f, null);

        Assert.False(rig.IsPointing);
        Assert.Equal("chr_tico_wing_far_closed", rig.VisibleRegion(far));
    }

    [Theory]
    [InlineData(GraphicsQualityLevel.Low)]
    [InlineData(GraphicsQualityLevel.High)]
    public void Breathing_LiftsTheChestWhileTheFeetStayPlanted(GraphicsQualityLevel level)
    {
        if (!HasLocalRigAssets()) return;
        var profile = GraphicsQualityProfiles.ForLevel(level);
        var rig = LoadRig(out var controller);
        var foot = SlotIndex(rig, "foot_near");
        var head = BoneIndex(rig, "head");

        Pose(rig, controller, profile, LalaExpression.Neutral, 0f, null);
        var mesh = rig.VisibleMesh(foot);
        var rest = rig.Meshes.GetDeformedVertices(mesh).ToArray();
        var highest = float.MaxValue;
        var lowest = float.MinValue;

        for (var i = 0; i < 240; i++)
        {
            Pose(rig, controller, profile, LalaExpression.Neutral, 0f, null);
            var now = rig.Meshes.GetDeformedVertices(mesh);
            for (var v = 0; v < rest.Length; v++)
                Assert.True(Vector2.Distance(rest[v], now[v]) < 0.01f, $"o pé mexeu no quadro {i} (vértice {v})");

            var y = rig.BonePosition(head).Y;
            highest = Math.Min(highest, y);
            lowest = Math.Max(lowest, y);
        }

        Assert.True(lowest - highest > 0.5f, $"a cabeça deveria subir e descer com a respiração ({lowest - highest:0.00} px)");
    }

    [Fact]
    public void HitTest_AnswersToATapOnTheBodyOnly()
    {
        if (!HasLocalRigAssets()) return;
        var profile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        var rig = LoadRig(out var controller);
        Pose(rig, controller, profile, LalaExpression.Neutral, 0f, null);

        Assert.True(rig.HitTest(rig.BonePosition(BoneIndex(rig, "spine_chest"))));
        Assert.True(rig.HitTest(rig.BonePosition(BoneIndex(rig, "head"))));
        Assert.False(rig.HitTest(Feet + new Vector2(-400f, -100f)));
        Assert.False(rig.HitTest(Feet + new Vector2(0f, 60f)));
    }

    [Theory]
    [InlineData(GraphicsQualityLevel.Low)]
    [InlineData(GraphicsQualityLevel.Medium)]
    [InlineData(GraphicsQualityLevel.High)]
    public void Host_AllocatesNothingOver12000Frames(GraphicsQualityLevel level)
    {
        if (!HasLocalRigAssets()) return;
        var services = StageP06SwiftHandScenesAndMinigamesTests.CreateHeadlessServices(seed: 47);
        var profile = GraphicsQualityProfiles.ForLevel(level);
        var actor = Assert.IsType<CharacterRigActor>(CharacterRigActor.TryCreate(services, "tico"));

        for (var i = 0; i < 1800; i++)
            Frame(i);

        Assert.True(actor.IsDrawable);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 1800; i < 13_800; i++)
            Frame(i);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, allocated);

        void Frame(int i)
        {
            var expression = (LalaExpression)(i / 300 % 6);
            Vector2? target = expression is LalaExpression.Encouraging ? new Vector2(1000f, 500f) : null;
            var speech = expression is LalaExpression.Speaking ? MathF.Abs(MathF.Sin(i * 0.13f)) : 0f;
            actor.Update(Step, Feet, HeightPx, 1, expression, target, speech, null, profile);
            actor.Draw();
            _ = actor.Rig.HitTest(Feet);
        }
    }

    [Theory]
    [InlineData("\"driver\": \"domainSkeleton\"", "\"driver\": \"bones\"")]
    [InlineData("\"region\": \"chr_tico_perch_branch\"", "\"region\": \"\"")]
    [InlineData("\"root\": 16, \"mid\": 17", "\"root\": 16, \"mid\": 6")]
    [InlineData("\"attachment\": \"small\"", "\"attachment\": \"tiny\"")]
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
        return Assert.IsType<TexturedCharacterRig>(new CharacterRigCatalog().TryCreate("tico"));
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
