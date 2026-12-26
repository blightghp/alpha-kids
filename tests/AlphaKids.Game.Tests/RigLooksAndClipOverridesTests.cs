using System.Numerics;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Toon.Lala;
using AlphaKids.Game.Toon;

namespace AlphaKids.Game.Tests;

public sealed class RigLooksAndClipOverridesTests
{
    private const string SyntheticRigJson = """
    {
      "schemaVersion": 1,
      "rigId": "chr_test_looks",
      "atlasContext": "test_rig",
      "driver": "poses",
      "boneCount": 1,
      "bones": [
        { "id": "root", "parent": -1, "bind": [0, 0] }
      ],
      "roles": {
        "root": "root",
        "chest": "root",
        "head": "root"
      },
      "meshes": [
        {
          "id": "quad",
          "regionId": "chr_quad",
          "vertices": [-10, -20, 10, -20, 10, 0, -10, 0],
          "uvs": [0, 0, 1, 0, 1, 1, 0, 1],
          "triangles": [0, 1, 2, 0, 2, 3],
          "weights": [[[0, 1.0]], [[0, 1.0]], [[0, 1.0]], [[0, 1.0]]]
        }
      ],
      "slots": [
        {
          "id": "hair",
          "order": 0,
          "attachments": {
            "bun_single": { "mesh": "quad", "region": "chr_hair_bun" },
            "puffs_double": { "mesh": "quad", "region": "chr_hair_puffs" }
          }
        },
        {
          "id": "glasses",
          "order": 1,
          "attachments": {
            "round_purple": { "mesh": "quad", "region": "chr_glasses_purple" }
          }
        },
        {
          "id": "prop",
          "order": 2,
          "attachments": {
            "book_closed": { "mesh": "quad", "region": "chr_book_closed" },
            "book_open": { "mesh": "quad", "region": "chr_book_open" }
          }
        }
      ],
      "states": {
        "Neutral":      { "hair": "puffs_double", "glasses": "round_purple", "prop": "book_closed" },
        "Speaking":     { "hair": "puffs_double", "glasses": "round_purple", "prop": "book_closed" },
        "Encouraging":  { "hair": "puffs_double", "glasses": "round_purple", "prop": "book_closed" },
        "Victory":      { "hair": "puffs_double", "glasses": "round_purple", "prop": "book_closed" },
        "GentleDoubt":  { "hair": "puffs_double", "glasses": "round_purple", "prop": "book_closed" },
        "ComicStartle": { "hair": "puffs_double", "glasses": "round_purple", "prop": "book_closed" }
      },
      "looks": {
        "sem_oculos": { "hair": "bun_single", "glasses": null }
      },
      "clips": [
        { "id": "idle", "expression": "Neutral", "loop": true },
        {
          "id": "read_note",
          "expression": "Encouraging",
          "loop": false,
          "durationSeconds": 1.0,
          "overrides": { "prop": "book_open", "hair": "puffs_double" }
        }
      ]
    }
    """;

    [Fact]
    public void SetLook_SwapsAndHidesSlots_AndResetRestoresDefaultState()
    {
        var meshes = TexturedMeshRig2D.ParseJson(SyntheticRigJson);
        var doc = TexturedRigDocument.Parse(SyntheticRigJson, meshes);
        var rig = new TexturedCharacterRig(meshes, doc);
        var controller = new LalaRigController();
        var profile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);

        rig.Pose(controller, new RigArtPose(Vector2.Zero, 1f, 1, LalaExpression.Neutral, null, 0f), profile, 1f / 60f);
        Assert.Equal("chr_hair_puffs", rig.VisibleRegion(0));
        Assert.Equal("chr_glasses_purple", rig.VisibleRegion(1));
        Assert.Equal("chr_book_closed", rig.VisibleRegion(2));

        Assert.True(rig.SetLook("sem_oculos"));
        Assert.Equal("sem_oculos", rig.Look);
        rig.Pose(controller, new RigArtPose(Vector2.Zero, 1f, 1, LalaExpression.Neutral, null, 0f), profile, 1f / 60f);
        Assert.Equal("chr_hair_bun", rig.VisibleRegion(0));
        Assert.Equal(-1, rig.VisibleMesh(1));
        Assert.Equal(string.Empty, rig.VisibleRegion(1));

        // Look desconhecido devolve false sem destruir o look atual
        Assert.False(rig.SetLook("inexistente"));
        Assert.Equal("sem_oculos", rig.Look);

        // Reset para o visual padrão
        Assert.True(rig.SetLook(null));
        Assert.Equal(string.Empty, rig.Look);
        rig.Pose(controller, new RigArtPose(Vector2.Zero, 1f, 1, LalaExpression.Neutral, null, 0f), profile, 1f / 60f);
        Assert.Equal("chr_hair_puffs", rig.VisibleRegion(0));
        Assert.Equal("chr_glasses_purple", rig.VisibleRegion(1));
    }

    [Fact]
    public void ClipOverrides_ApplyOnTopOfActiveLook_DuringClipPlayback()
    {
        var meshes = TexturedMeshRig2D.ParseJson(SyntheticRigJson);
        var doc = TexturedRigDocument.Parse(SyntheticRigJson, meshes);
        var rig = new TexturedCharacterRig(meshes, doc);
        var controller = new LalaRigController();
        var profile = GraphicsQualityProfiles.ForLevel(GraphicsQualityLevel.High);
        var readClip = doc.Clips.Single(c => c.Id == "read_note");

        Assert.True(rig.SetLook("sem_oculos"));
        rig.Pose(controller, new RigArtPose(Vector2.Zero, 1f, 1, LalaExpression.Encouraging, null, 0f, Clip: readClip), profile, 1f / 60f);

        // O clipe vence o look no cabelo; os óculos, que o clipe não define, continuam escondidos pelo look
        Assert.Equal("chr_hair_puffs", rig.VisibleRegion(0));
        Assert.Equal(-1, rig.VisibleMesh(1));
        Assert.Equal("chr_book_open", rig.VisibleRegion(2));
    }
}
