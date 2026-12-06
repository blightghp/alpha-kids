using System.Numerics;
using AlphaKids.Game.Animation;
using AlphaKids.Game.Rendering;
using Raylib_cs;

namespace AlphaKids.Game.Map3D;

public sealed partial class BrazilianMap3D
{
    private static BuiltSculptedMesh BuildPraiaMesh(SculptedMeshBuilder b, int detail)
    {
        b.Clear();
        var radial = detail >= 3 ? 28 : detail == 2 ? 24 : detail == 1 ? 18 : 13;
        var sphSt = detail >= 2 ? 7 : detail == 1 ? 5 : 4;
        var sphSl = detail >= 2 ? 11 : detail == 1 ? 8 : 6;
        var frondSegs = detail >= 2 ? 5 : detail == 1 ? 4 : 3;

        // Warm golden-sand coastal island mound (richer sculptural contrast, zero blown-out white!)
        b.AddContouredIslandMound(
            Vector3.Zero, 1.98f, 1.76f, -0.42f, 0.46f, radial,
            Theme.Hex(0x46CFCB), Theme.Hex(0xE0B462), Theme.Hex(0xECCB80), noiseSeed: 1.1f);

        // Soft undulating golden sand dunes & grassy coastal knoll
        b.AddSmoothEllipsoid(new Vector3(-0.38f, 0.44f, -0.25f), new Vector3(0.86f, 0.38f, 0.72f), sphSt, sphSl, Theme.Hex(0xF5D993), Theme.Hex(0xD8A855));
        b.AddSmoothEllipsoid(new Vector3(0.52f, 0.38f, 0.28f), new Vector3(0.62f, 0.28f, 0.56f), sphSt, sphSl, Theme.Hex(0xEECA7E), Theme.Hex(0xCFA04E));
        b.AddSmoothEllipsoid(new Vector3(-0.88f, 0.46f, 0.36f), new Vector3(0.34f, 0.22f, 0.30f), 4, 7, Theme.Hex(0x52C96D), Theme.Hex(0x2B8F44), windWeight: 0.22f, windPhase: 0.2f);
        b.AddSmoothEllipsoid(new Vector3(0.86f, 0.42f, -0.58f), new Vector3(0.28f, 0.18f, 0.24f), 4, 7, Theme.Hex(0x9FA8AD), Theme.Hex(0x6E7880));

        // Two curved 3D coconut palm trees with GPU-wind-animated arched fronds!
        AddSculptedPalmTree(b, new Vector3(-0.52f, 0.62f, -0.34f), 1.72f, 0.44f, -0.22f, frondSegs, detail, phaseOffset: 0.15f);
        AddSculptedPalmTree(b, new Vector3(0.68f, 0.48f, -0.42f), 1.38f, -0.36f, -0.18f, frondSegs, detail, phaseOffset: 0.62f);

        // Cozy striped beach umbrella + towel + bright starfish
        var umb = new Vector3(0.42f, 0.56f, 0.48f);
        b.AddBox(umb + new Vector3(-0.24f, 0.03f, 0.24f), new Vector3(0.62f, 0.05f, 0.42f), Theme.Hex(0xFF77B4), Theme.Hex(0xE85796), Theme.Hex(0xCC447D));
        b.AddSmoothCylinder(umb, umb + new Vector3(0.04f, 0.96f, -0.02f), 0.04f, 0.035f, 7, Theme.Hex(0xEFE8DA), Theme.Hex(0xFFFDF8));
        b.AddSmoothCylinder(umb + new Vector3(0.04f, 0.84f, -0.02f), umb + new Vector3(0.04f, 1.12f, -0.02f), 0.64f, 0.04f, detail >= 2 ? 12 : 9, Theme.Hex(0xF25444), Theme.Hex(0xFFE066), capBottom: true, capTop: true, windBottom: 0.12f, windTop: 0.06f, windPhase: 0.4f);

        // Starfish & seashell accents on warm sand
        b.AddGemOctahedron(new Vector3(-0.26f, 0.52f, 0.88f), 0.13f, 0.06f, 0.13f, Theme.Orange, Theme.Red);
        b.AddSmoothEllipsoid(new Vector3(0.18f, 0.50f, 0.96f), new Vector3(0.09f, 0.06f, 0.08f), 4, 6, Theme.Hex(0xFFE8F2), Theme.Hex(0xE8B4CA));

        return b.BuildMesh(dynamic: false);
    }

    private static BuiltSculptedMesh BuildFlorestaMesh(SculptedMeshBuilder b, int detail)
    {
        b.Clear();
        var radial = detail >= 3 ? 28 : detail == 2 ? 24 : detail == 1 ? 18 : 13;
        var sphSt = detail >= 2 ? 7 : detail == 1 ? 5 : 4;
        var sphSl = detail >= 2 ? 11 : detail == 1 ? 8 : 6;

        // Lush emerald terraced Amazon island
        b.AddContouredIslandMound(
            Vector3.Zero, 2.02f, 1.82f, -0.42f, 0.50f, radial,
            Theme.Hex(0x3DBBB5), Theme.Hex(0xB88B54), Theme.Hex(0x41A658), noiseSeed: 2.4f);

        // Rolling moss hills
        b.AddSmoothEllipsoid(new Vector3(-0.62f, 0.50f, -0.25f), new Vector3(0.76f, 0.36f, 0.68f), sphSt, sphSl, Theme.Hex(0x47B560), Theme.Hex(0x2B7A3E));
        b.AddSmoothEllipsoid(new Vector3(0.60f, 0.46f, -0.18f), new Vector3(0.72f, 0.32f, 0.64f), sphSt, sphSl, Theme.Hex(0x3DA655), Theme.Hex(0x266B37));

        // Winding shimmering Amazon river ribbon
        var riverCol = Theme.Hex(0x2BC4EE);
        var riverDeep = Theme.Hex(0x1B9BC7);
        for (var s = 0; s < 8; s++)
        {
            var t = (s / 7f) - 0.5f;
            var rx = MathF.Sin(t * 4.4f) * 0.32f;
            var rz = t * 2.55f;
            b.AddSmoothCylinder(new Vector3(rx, 0.48f, rz), new Vector3(rx, 0.55f, rz), 0.28f, 0.26f, 10, riverDeep, riverCol);
        }

        // Layered sculpted rainforest trees swaying gently via GPU wind!
        AddSculptedRainforestTree(b, new Vector3(-0.82f, 0.62f, -0.46f), 1.42f, 0.56f, Theme.Hex(0x268A43), detail, 0.1f);
        AddSculptedRainforestTree(b, new Vector3(-0.28f, 0.68f, -0.82f), 1.72f, 0.64f, Theme.Hex(0x36AD55), detail, 0.32f);
        AddSculptedRainforestTree(b, new Vector3(0.72f, 0.62f, -0.58f), 1.56f, 0.58f, Theme.Hex(0x20753C), detail, 0.58f);
        AddSculptedRainforestTree(b, new Vector3(0.86f, 0.52f, 0.34f), 1.22f, 0.48f, Theme.Hex(0x44BF64), detail, 0.77f);
        AddSculptedRainforestTree(b, new Vector3(-0.74f, 0.52f, 0.56f), 1.12f, 0.44f, Theme.Hex(0x31A351), detail, 0.91f);

        // Bright tropical bromeliads & riverside orchids
        b.AddGemOctahedron(new Vector3(-0.38f, 0.58f, 0.72f), 0.11f, 0.10f, 0.11f, Theme.Yellow, Theme.Orange);
        b.AddGemOctahedron(new Vector3(0.44f, 0.58f, 0.64f), 0.11f, 0.10f, 0.11f, Theme.Pink, Theme.Red);
        b.AddGemOctahedron(new Vector3(0.28f, 0.62f, -0.52f), 0.10f, 0.09f, 0.10f, Theme.Hex(0xFFE066), Theme.Orange);

        return b.BuildMesh(dynamic: false);
    }

    private static BuiltSculptedMesh BuildArraialMesh(SculptedMeshBuilder b, int detail)
    {
        b.Clear();
        var radial = detail >= 3 ? 28 : detail == 2 ? 24 : detail == 1 ? 18 : 13;

        // Festive golden-earth & emerald Arraial island
        b.AddContouredIslandMound(
            Vector3.Zero, 2.02f, 1.80f, -0.42f, 0.48f, radial,
            Theme.Hex(0x4CCEC7), Theme.Hex(0xD9A462), Theme.Hex(0x6DC260), noiseSeed: 3.7f);

        // Warm central earthen festa plaza
        b.AddSmoothCylinder(new Vector3(0f, 0.46f, 0f), new Vector3(0f, 0.54f, 0f), 1.18f, 1.12f, 18, Theme.Hex(0xD8A76B), Theme.Hex(0xECC68B));

        // 4 rustic wooden poles with festive sagging bunting lines (GPU wind flutter!)
        Vector3[] stakes =
        [
            new(-0.98f, 0.50f, -0.78f),
            new(0.98f, 0.50f, -0.78f),
            new(0.94f, 0.50f, 0.76f),
            new(-0.94f, 0.50f, 0.76f),
        ];
        const float stakeH = 1.54f;
        foreach (var s in stakes)
            b.AddSmoothCylinder(s, s + new Vector3(0f, stakeH, 0f), 0.072f, 0.055f, 8, Theme.Hex(0x6E4422), Theme.Hex(0x966035));

        ReadOnlySpan<Color> flagPalette = [Theme.Pink, Theme.Yellow, Theme.Primary, Theme.Green, Theme.Orange];
        int[][] pairs = [[0, 1], [1, 2], [2, 3], [3, 0], [0, 2]];
        var flagsPerLine = detail >= 1 ? 6 : 4;
        for (var p = 0; p < pairs.Length; p++)
        {
            var a = stakes[pairs[p][0]] + new Vector3(0f, stakeH - 0.12f, 0f);
            var c = stakes[pairs[p][1]] + new Vector3(0f, stakeH - 0.12f, 0f);
            b.AddBuntingLine(a, c, 0.24f, flagsPerLine, flagPalette, Theme.Hex(0xFFF6DF), basePhase: p * 0.21f);
        }

        // Crossed oak campfire logs + river stone ring (animated flame renders dynamically on top!)
        var firePos = new Vector3(0f, 0.55f, 0.04f);
        b.AddSmoothCylinder(firePos + new Vector3(-0.36f, 0.02f, -0.22f), firePos + new Vector3(0.36f, 0.15f, 0.22f), 0.075f, 0.070f, 7, Theme.Hex(0x5A341A), Theme.Hex(0x7B4926));
        b.AddSmoothCylinder(firePos + new Vector3(-0.36f, 0.02f, 0.22f), firePos + new Vector3(0.36f, 0.15f, -0.22f), 0.075f, 0.070f, 7, Theme.Hex(0x5A341A), Theme.Hex(0x7B4926));
        b.AddSmoothCylinder(firePos + new Vector3(0f, 0.02f, -0.36f), firePos + new Vector3(0f, 0.16f, 0.36f), 0.075f, 0.070f, 7, Theme.Hex(0x643B1E), Theme.Hex(0x824E2A));

        for (var st = 0; st < 8; st++)
        {
            var ang = st * MathF.PI / 4f;
            b.AddSmoothEllipsoid(
                firePos + new Vector3(MathF.Cos(ang) * 0.44f, 0.04f, MathF.Sin(ang) * 0.44f),
                new Vector3(0.10f, 0.07f, 0.09f), 4, 6, Theme.Hex(0x9E9890), Theme.Hex(0x6D6862));
        }

        // Cozy wooden barraquinha kiosk on back edge
        var stall = new Vector3(-0.04f, 0.52f, -0.96f);
        b.AddBox(stall + new Vector3(0f, 0.24f, 0f), new Vector3(0.86f, 0.46f, 0.44f), Theme.Hex(0xC9884B), Theme.Hex(0xA66B36), Theme.Hex(0x7D4D23));
        b.AddBox(stall + new Vector3(0f, 0.88f, 0.02f), new Vector3(1.02f, 0.12f, 0.58f), Theme.Hex(0xF05248), Theme.Hex(0xFFD65A), Theme.Hex(0xD43F36));
        b.AddSmoothCylinder(stall + new Vector3(-0.38f, 0.44f, 0.18f), stall + new Vector3(-0.38f, 0.86f, 0.18f), 0.04f, 0.04f, 6, Theme.Hex(0x7D4D23), Theme.Hex(0x9A6132));
        b.AddSmoothCylinder(stall + new Vector3(0.38f, 0.44f, 0.18f), stall + new Vector3(0.38f, 0.86f, 0.18f), 0.04f, 0.04f, 6, Theme.Hex(0x7D4D23), Theme.Hex(0x9A6132));

        return b.BuildMesh(dynamic: false);
    }

    private static BuiltSculptedMesh BuildRioMesh(SculptedMeshBuilder b, int detail)
    {
        b.Clear();
        var radial = detail >= 3 ? 28 : detail == 2 ? 24 : detail == 1 ? 18 : 13;
        var sphSt = detail >= 2 ? 7 : detail == 1 ? 5 : 4;
        var sphSl = detail >= 2 ? 11 : detail == 1 ? 8 : 6;

        // Rose-gold sunset riverbank island
        b.AddContouredIslandMound(
            Vector3.Zero, 2.04f, 1.82f, -0.42f, 0.48f, radial,
            Theme.Hex(0xF2B198), Theme.Hex(0xEC9F7B), Theme.Hex(0x65B874), noiseSeed: 4.9f);

        // Wide sparkling turquoise-rose river channel running across the island
        b.AddBox(new Vector3(0f, 0.48f, 0f), new Vector3(1.16f, 0.08f, 2.86f), Theme.Hex(0x36BCE2), Theme.Hex(0x2198BF), Theme.Hex(0x1B7FA3));
        b.AddBox(new Vector3(0f, 0.525f, 0.08f), new Vector3(0.46f, 0.03f, 2.48f), Theme.Hex(0xFFA994), Theme.Hex(0xFF947D), Theme.Hex(0xF2846E));

        // Twin lush riverbanks + rose-pink ipê & emerald trees
        b.AddSmoothEllipsoid(new Vector3(-1.02f, 0.50f, -0.08f), new Vector3(0.64f, 0.34f, 0.72f), sphSt, sphSl, Theme.Hex(0x52B56E), Theme.Hex(0x2E804B));
        b.AddSmoothEllipsoid(new Vector3(1.02f, 0.48f, 0.14f), new Vector3(0.62f, 0.32f, 0.68f), sphSt, sphSl, Theme.Hex(0xEB9578), Theme.Hex(0xBD6E54));

        AddSculptedRainforestTree(b, new Vector3(-1.08f, 0.62f, -0.34f), 1.24f, 0.46f, Theme.Hex(0x38A35E), detail, 0.25f);
        AddSculptedRainforestTree(b, new Vector3(1.04f, 0.58f, -0.30f), 1.18f, 0.44f, Theme.Hex(0xF277B4), detail, 0.68f); // pink ipê tree!

        // Sculpted curved wooden arched bridge spanning the river
        const int segs = 8;
        var deckTop = Theme.Hex(0xB87A47);
        var deckDark = Theme.Hex(0x8A562D);
        var railCol = Theme.Hex(0xCE8E58);
        for (var s = 0; s < segs; s++)
        {
            var t0 = s / (float)segs;
            var t1 = (s + 1) / (float)segs;
            var p0 = new Vector3(Easing.Lerp(-0.94f, 0.94f, t0), 0.56f + (MathF.Sin(t0 * MathF.PI) * 0.52f), -0.46f);
            var p1 = new Vector3(Easing.Lerp(-0.94f, 0.94f, t1), 0.56f + (MathF.Sin(t1 * MathF.PI) * 0.52f), -0.46f);

            // Deck plank + twin arched handrails + vertical balusters
            b.AddSmoothCylinder(p0 + new Vector3(0f, 0f, -0.14f), p1 + new Vector3(0f, 0f, -0.14f), 0.08f, 0.08f, 6, deckDark, deckTop);
            b.AddSmoothCylinder(p0 + new Vector3(0f, 0f, 0.14f), p1 + new Vector3(0f, 0f, 0.14f), 0.08f, 0.08f, 6, deckDark, deckTop);
            b.AddSmoothCylinder(p0 + new Vector3(0f, 0.22f, -0.18f), p1 + new Vector3(0f, 0.22f, -0.18f), 0.032f, 0.032f, 5, railCol, railCol);
            b.AddSmoothCylinder(p0 + new Vector3(0f, 0.22f, 0.18f), p1 + new Vector3(0f, 0.22f, 0.18f), 0.032f, 0.032f, 5, railCol, railCol);
            if (s % 2 == 0)
            {
                b.AddSmoothCylinder(p0 + new Vector3(0f, 0f, -0.18f), p0 + new Vector3(0f, 0.22f, -0.18f), 0.025f, 0.025f, 5, deckDark, railCol);
                b.AddSmoothCylinder(p0 + new Vector3(0f, 0f, 0.18f), p0 + new Vector3(0f, 0.22f, 0.18f), 0.025f, 0.025f, 5, deckDark, railCol);
            }
        }

        return b.BuildMesh(dynamic: false);
    }

    private static BuiltSculptedMesh BuildFolcloreMesh(SculptedMeshBuilder b, int detail)
    {
        b.Clear();
        var radial = detail >= 3 ? 28 : detail == 2 ? 24 : detail == 1 ? 18 : 13;
        var sphSt = detail >= 2 ? 7 : detail == 1 ? 5 : 4;
        var sphSl = detail >= 2 ? 11 : detail == 1 ? 8 : 6;

        // Mystical moonlit teal-emerald Brazilian folklore island
        b.AddContouredIslandMound(
            Vector3.Zero, 2.02f, 1.80f, -0.42f, 0.48f, radial,
            Theme.Hex(0x4688A4), Theme.Hex(0x6B7D96), Theme.Hex(0x367C6D), noiseSeed: 6.3f);

        b.AddSmoothEllipsoid(new Vector3(-0.56f, 0.46f, -0.32f), new Vector3(0.72f, 0.34f, 0.62f), sphSt, sphSl, Theme.Hex(0x3A8A7B), Theme.Hex(0x255956));

        // Cozy handcrafted Brazilian folkloric cottage
        var hp = new Vector3(-0.34f, 0.50f, 0.14f);
        b.AddBox(hp + new Vector3(0f, 0.36f, 0f), new Vector3(0.96f, 0.72f, 0.84f), Theme.Hex(0xFFF6E0), Theme.Hex(0xF4E4C6), Theme.Hex(0xD8C5A5));
        // Overhanging terracotta pyramid roof + ridge crest
        b.AddSmoothCylinder(hp + new Vector3(0f, 0.70f, 0f), hp + new Vector3(0f, 1.32f, 0f), 0.82f, 0.06f, 4, Theme.Hex(0xB84630), Theme.Hex(0xDB6344));
        // Warm glowing golden window + carved oak door + stone porch step
        b.AddBox(hp + new Vector3(0.24f, 0.42f, 0.43f), new Vector3(0.24f, 0.24f, 0.05f), Theme.Yellow, Theme.Hex(0xFFE678), Theme.Orange);
        b.AddBox(hp + new Vector3(-0.18f, 0.24f, 0.43f), new Vector3(0.24f, 0.46f, 0.05f), Theme.Hex(0x8C562E), Theme.Hex(0x734222), Theme.Hex(0x5A3218));
        b.AddBox(hp + new Vector3(0.26f, 1.08f, -0.18f), new Vector3(0.16f, 0.38f, 0.16f), Theme.Hex(0x9E4232), Theme.Hex(0xB44E3A), Theme.Hex(0x7D3124));

        // Ancient mystical jacarandá / folklore tree (GPU wind-animated!)
        AddSculptedRainforestTree(b, new Vector3(0.76f, 0.54f, -0.26f), 1.68f, 0.62f, Theme.Hex(0x297585), detail, 0.44f);
        b.AddSmoothEllipsoid(new Vector3(0.76f, 1.62f, -0.26f), new Vector3(0.54f, 0.38f, 0.48f), sphSt, sphSl, Theme.Hex(0x6D5CC9), Theme.Hex(0x413E91), windWeight: 0.42f, windPhase: 0.44f);

        return b.BuildMesh(dynamic: false);
    }

    private static void AddSculptedPalmTree(
        SculptedMeshBuilder b,
        Vector3 root,
        float height,
        float bendX,
        float bendZ,
        int frondSegs,
        int detail,
        float phaseOffset)
    {
        var trunkDark = Theme.Hex(0x7E5229);
        var trunkLight = Theme.Hex(0xA67241);
        var sides = detail >= 2 ? 9 : 7;

        var p0 = root;
        var p1 = root + new Vector3(bendX * 0.30f, height * 0.34f, bendZ * 0.30f);
        var p2 = root + new Vector3(bendX * 0.68f, height * 0.69f, bendZ * 0.68f);
        var p3 = root + new Vector3(bendX, height, bendZ);

        // Curved segmented trunk with progressive GPU wind weight near crown
        b.AddSmoothCylinder(p0, p1, 0.135f, 0.108f, sides, trunkDark, trunkLight, false, false, 0f, 0.08f, phaseOffset);
        b.AddSmoothCylinder(p1, p2, 0.108f, 0.084f, sides, trunkLight, trunkDark, false, false, 0.08f, 0.18f, phaseOffset);
        b.AddSmoothCylinder(p2, p3, 0.084f, 0.062f, sides, trunkDark, trunkLight, false, true, 0.18f, 0.28f, phaseOffset);

        // Cluster of 3 coconuts tucked beneath crown
        var cocoTop = Theme.Hex(0x7A4E27);
        var cocoBot = Theme.Hex(0x523117);
        b.AddSmoothEllipsoid(p3 + new Vector3(0.08f, -0.07f, 0.06f), new Vector3(0.085f), 4, 6, cocoTop, cocoBot, 0.26f, phaseOffset);
        b.AddSmoothEllipsoid(p3 + new Vector3(-0.08f, -0.08f, -0.03f), new Vector3(0.085f), 4, 6, cocoTop, cocoBot, 0.26f, phaseOffset);
        b.AddSmoothEllipsoid(p3 + new Vector3(0.01f, -0.09f, -0.08f), new Vector3(0.080f), 4, 6, cocoTop, cocoBot, 0.26f, phaseOffset);

        // 7 graceful arched V-rib botanical palm fronds swaying in GPU vertex shader (0.00 ms CPU!)
        var fronds = detail >= 1 ? 7 : 5;
        for (var f = 0; f < fronds; f++)
        {
            var angle = (f / (float)fronds) * MathF.PI * 2f + (phaseOffset * 2.3f);
            var colBase = f % 2 == 0 ? Theme.Hex(0x2F9E4A) : Theme.Hex(0x3DB859);
            var colTip = f % 2 == 0 ? Theme.Hex(0x5BD46B) : Theme.Hex(0x72DF7A);
            b.AddPalmFrond(p3, angle, length: 0.94f, archHeight: 0.26f, droopY: 0.34f, halfWidth: 0.16f, colBase, colTip, phaseOffset + (f * 0.14f), frondSegs);
        }
    }

    private static void AddSculptedRainforestTree(
        SculptedMeshBuilder b,
        Vector3 root,
        float height,
        float crownRadius,
        Color canopyColor,
        int detail,
        float phase)
    {
        var st = detail >= 2 ? 6 : detail == 1 ? 4 : 4;
        var sl = detail >= 2 ? 10 : detail == 1 ? 7 : 5;
        var trunkTop = root + new Vector3(0f, height * 0.68f, 0f);

        b.AddSmoothCylinder(root, trunkTop, 0.145f, 0.088f, detail >= 2 ? 7 : 5, Theme.Hex(0x6B4223), Theme.Hex(0x8D5A34), false, false, 0f, 0.12f, phase);
        var center = root + new Vector3(0f, height * 0.74f, 0f);

        // Organic foliage puffs with sunlit top tint and GPU wind sway (2 puffs on Low, 3 on Medium+)
        b.AddSmoothEllipsoid(center, new Vector3(crownRadius, crownRadius * 0.84f, crownRadius), st, sl, canopyColor.Lighten(0.16f), canopyColor.Darken(0.14f), 0.38f, phase);
        b.AddSmoothEllipsoid(center + new Vector3(crownRadius * 0.46f, -0.10f, 0.18f), new Vector3(crownRadius * 0.68f, crownRadius * 0.58f, crownRadius * 0.66f), st, sl, canopyColor.Lighten(0.24f), canopyColor.Darken(0.08f), 0.48f, phase + 0.22f);
        if (detail >= 1)
            b.AddSmoothEllipsoid(center + new Vector3(-crownRadius * 0.44f, 0.12f, -0.16f), new Vector3(crownRadius * 0.62f, crownRadius * 0.54f, crownRadius * 0.60f), st, sl, canopyColor.Lighten(0.18f), canopyColor.Darken(0.12f), 0.44f, phase + 0.51f);
    }

    private static BuiltSculptedMesh BuildBuoyMesh(SculptedMeshBuilder b, bool unlocked, int detail)
    {
        b.Clear();
        var sides = detail >= 2 ? 10 : detail == 1 ? 7 : 6;
        var baseCol = unlocked ? Theme.Hex(0xFFD644) : Theme.Hex(0xA4B9C6);
        var capCol = unlocked ? Theme.Hex(0xFF7D2D) : Theme.Hex(0xCFDCE4);
        b.AddSmoothCylinder(new Vector3(0f, -0.06f, 0f), new Vector3(0f, 0.16f, 0f), 0.23f, 0.18f, sides, baseCol.Darken(0.10f), baseCol);
        b.AddSmoothEllipsoid(new Vector3(0f, 0.22f, 0f), new Vector3(0.12f, 0.11f, 0.12f), detail >= 2 ? 4 : 3, sides, capCol.Lighten(0.14f), capCol.Darken(0.08f));
        return b.BuildMesh(dynamic: false);
    }

    private static BuiltSculptedMesh BuildCloudMesh(SculptedMeshBuilder b, int detail)
    {
        b.Clear();
        var st = detail >= 2 ? 6 : 4;
        var sl = detail >= 2 ? 9 : 6;
        var top = Color.White;
        var bot = Theme.Hex(0xDFF2FF);
        b.AddSmoothEllipsoid(Vector3.Zero, new Vector3(0.92f, 0.52f, 0.62f), st, sl, top, bot);
        b.AddSmoothEllipsoid(new Vector3(-0.72f, -0.10f, 0.08f), new Vector3(0.60f, 0.40f, 0.48f), st, sl, top, bot);
        b.AddSmoothEllipsoid(new Vector3(0.72f, -0.08f, -0.06f), new Vector3(0.64f, 0.44f, 0.50f), st, sl, top, bot);
        return b.BuildMesh(dynamic: false);
    }

    private static BuiltSculptedMesh BuildSailboatMesh(SculptedMeshBuilder b, int detail)
    {
        b.Clear();
        var sides = detail >= 1 ? 8 : 6;
        // Carved Brazilian jangada / wooden sailboat hull with crisp red-and-cream stripe
        b.AddSmoothEllipsoid(new Vector3(0f, 0.04f, 0f), new Vector3(0.52f, 0.15f, 0.24f), 4, sides, Theme.Hex(0xC98245), Theme.Hex(0x8C5124));
        b.AddBox(new Vector3(0f, 0.12f, 0f), new Vector3(0.62f, 0.06f, 0.26f), Theme.Hex(0xF5D29A), Theme.Hex(0xD85A42), Theme.Hex(0x8A5024));
        // Wooden mast + lower boom spar
        b.AddSmoothCylinder(new Vector3(0.08f, 0.12f, 0f), new Vector3(0.08f, 1.06f, 0f), 0.028f, 0.022f, 6, Theme.Hex(0x7A4B24), Theme.Hex(0xA66C3C));
        b.AddSmoothCylinder(new Vector3(0.08f, 0.28f, 0f), new Vector3(-0.56f, 0.30f, 0.12f), 0.020f, 0.018f, 5, Theme.Hex(0x7A4B24), Theme.Hex(0xA66C3C));
        // Billowing warm white-and-gold lateen Brazilian sail (flutters gently on GPU wind!)
        var sTop = new Vector3(0.08f, 1.04f, 0f);
        var sBot = new Vector3(0.08f, 0.28f, 0f);
        var sTip = new Vector3(-0.56f, 0.30f, 0.16f);
        var sailCream = Theme.Hex(0xFFFDF2);
        var sailGold = Theme.Hex(0xFFE07A);
        b.AddFlatTriangle(sTop, sBot, sTip, sailCream, sailCream, sailGold, 0.15f, 0.15f, 0.95f, 0.3f);
        b.AddFlatTriangle(sBot, sTop, sTip, sailCream, sailCream, sailGold, 0.15f, 0.15f, 0.95f, 0.3f);
        // Bright orange-gold pennant at masthead
        b.AddFlatTriangle(sTop, sTop + new Vector3(0f, -0.10f, 0f), sTop + new Vector3(-0.22f, -0.05f, 0.05f), Theme.Orange, Theme.Orange, Theme.Yellow, 0.2f, 0.2f, 1.0f, 0.7f);
        b.AddFlatTriangle(sTop + new Vector3(0f, -0.10f, 0f), sTop, sTop + new Vector3(-0.22f, -0.05f, 0.05f), Theme.Orange, Theme.Orange, Theme.Yellow, 0.2f, 0.2f, 1.0f, 0.7f);
        return b.BuildMesh(dynamic: false);
    }

    private static BuiltSculptedMesh BuildBeaconMesh(SculptedMeshBuilder b)
    {
        b.Clear();
        // Faceted downward golden jewel pointer hovering over selected/recommended island
        b.AddSmoothCylinder(new Vector3(0f, 0.36f, 0f), new Vector3(0f, 0f, 0f), 0.24f, 0.02f, 8, Theme.Yellow, Theme.Orange);
        b.AddSmoothCylinder(new Vector3(0f, 0.36f, 0f), new Vector3(0f, 0.62f, 0f), 0.11f, 0.11f, 8, Theme.Orange, Theme.Hex(0xFFF29C));
        return b.BuildMesh(dynamic: false);
    }

    private static BuiltSculptedMesh BuildFlameMesh(SculptedMeshBuilder b)
    {
        b.Clear();
        b.AddSmoothCylinder(Vector3.Zero, new Vector3(0f, 0.62f, 0f), 0.28f, 0.02f, 9, Theme.Hex(0xF25426), Theme.Yellow, true, true, 0f, 0.9f, 0.2f);
        b.AddSmoothEllipsoid(new Vector3(0f, 0.20f, 0f), new Vector3(0.18f, 0.24f, 0.18f), 5, 8, Theme.Hex(0xFFF699), Theme.Orange, 0.45f, 0.6f);
        return b.BuildMesh(dynamic: false);
    }

    private void BuildBotoDynamicMesh()
    {
        // Sculpted sleek pink dolphin rest mesh along X ∈ [-0.52, +0.52], rigged smoothly across 5 spine bones!
        var b = new SculptedMeshBuilder(320, 480);
        const int rings = 11;
        const int radial = 10;

        // Tapered organic body loft from tail (-0.48) -> wide torso (0.04) -> forehead (0.30) -> slender snout (+0.52)
        ReadOnlySpan<float> xs = [-0.48f, -0.36f, -0.24f, -0.10f, 0.04f, 0.16f, 0.26f, 0.34f, 0.42f, 0.48f, 0.54f];
        ReadOnlySpan<float> rY = [0.025f, 0.055f, 0.105f, 0.155f, 0.175f, 0.165f, 0.135f, 0.085f, 0.045f, 0.032f, 0.015f];
        ReadOnlySpan<float> rZ = [0.160f, 0.060f, 0.095f, 0.145f, 0.165f, 0.155f, 0.125f, 0.070f, 0.040f, 0.030f, 0.014f];

        var pinkBack = Theme.Hex(0xFF72AE);
        var pinkBelly = Theme.Hex(0xFFC2DC);

        for (var r = 0; r < rings; r++)
        {
            for (var s = 0; s < radial; s++)
            {
                var ang = (s / (float)radial) * MathF.PI * 2f;
                var y = MathF.Sin(ang) * rY[r];
                var z = MathF.Cos(ang) * rZ[r];
                var col = y < -0.02f ? pinkBelly : pinkBack;
                var n = Vector3.Normalize(new Vector3(0f, MathF.Sin(ang) / MathF.Max(0.02f, rY[r]), MathF.Cos(ang) / MathF.Max(0.02f, rZ[r])));
                b.AddVertex(new Vector3(xs[r], y, z), n, col);
            }
        }

        for (var r = 0; r < rings - 1; r++)
        {
            var r0 = r * radial;
            var r1 = (r + 1) * radial;
            for (var s = 0; s < radial; s++)
            {
                var next = (s + 1) % radial;
                b.AddQuad(r0 + s, r1 + s, r1 + next, r0 + next);
            }
        }

        // Sleek dorsal fin + twin pectoral flippers + wide horizontal tail flukes
        b.AddFlatTriangle(new Vector3(0.08f, 0.15f, 0f), new Vector3(-0.14f, 0.13f, 0f), new Vector3(-0.12f, 0.30f, 0f), pinkBack, pinkBack, pinkBack.Lighten(0.12f));
        b.AddFlatTriangle(new Vector3(-0.14f, 0.13f, 0f), new Vector3(0.08f, 0.15f, 0f), new Vector3(-0.12f, 0.30f, 0f), pinkBack, pinkBack, pinkBack.Lighten(0.12f));

        b.AddFlatTriangle(new Vector3(0.10f, -0.04f, 0.14f), new Vector3(-0.04f, -0.08f, 0.13f), new Vector3(-0.06f, -0.14f, 0.30f), pinkBack, pinkBelly, pinkBack);
        b.AddFlatTriangle(new Vector3(-0.04f, -0.08f, 0.13f), new Vector3(0.10f, -0.04f, 0.14f), new Vector3(-0.06f, -0.14f, 0.30f), pinkBack, pinkBelly, pinkBack);

        b.AddFlatTriangle(new Vector3(0.10f, -0.04f, -0.14f), new Vector3(-0.04f, -0.08f, -0.13f), new Vector3(-0.06f, -0.14f, -0.30f), pinkBack, pinkBelly, pinkBack);
        b.AddFlatTriangle(new Vector3(-0.04f, -0.08f, -0.13f), new Vector3(0.10f, -0.04f, -0.14f), new Vector3(-0.06f, -0.14f, -0.30f), pinkBack, pinkBelly, pinkBack);

        _botoMesh = b.BuildMesh(dynamic: true);
        if (!_botoMesh.IsValid) return;

        var vCount = _botoMesh.VertexCount;
        _botoRestPos = new Vector3[vCount];
        _botoRestNorm = new Vector3[vCount];
        _botoSkinnedPos = new Vector3[vCount];
        _botoSkinnedNorm = new Vector3[vCount];
        _botoBoneA = new byte[vCount];
        _botoBoneB = new byte[vCount];
        _botoWeightA = new float[vCount];

        var verts = _botoMesh.Mesh.VerticesAs<Vector3>();
        var norms = _botoMesh.Mesh.NormalsAs<Vector3>();
        for (var i = 0; i < vCount; i++)
        {
            var p = verts[i];
            _botoRestPos[i] = p;
            _botoRestNorm[i] = norms[i];

            // Assign smooth 2-bone DQS weights along X ∈ [-0.46, 0.47]
            var u = Math.Clamp((p.X + 0.46f) / 0.93f, 0f, 1f) * 4f;
            var bA = Math.Clamp((int)MathF.Floor(u), 0, 3);
            var frac = Math.Clamp(u - bA, 0f, 1f);
            _botoBoneA[i] = (byte)bA;
            _botoBoneB[i] = (byte)(bA + 1);
            _botoWeightA[i] = 1f - frac;
        }
    }

    private static BuiltSculptedMesh BuildTorreCifraCinzaMesh(SculptedMeshBuilder b)
    {
        b.Clear();
        var slateDark = Theme.Hex(0x454E63);
        var slateMid = Theme.Hex(0x636E85);
        var slateLight = Theme.Hex(0x8E99B0);
        var glass = Theme.Hex(0xA6B8CC);
        // Rocky northern islet base + stylized geometric Cifra-Cinza citadel spire
        b.AddContouredIslandMound(Vector3.Zero, 1.45f, 1.15f, -0.35f, 0.52f, 16, slateDark, slateMid, slateLight, 4.2f);
        b.AddContouredIslandMound(new Vector3(0f, 0.45f, 0f), 0.62f, 0.56f, 0f, 1.35f, 12, slateDark, slateMid, glass, 1.1f);
        b.AddContouredIslandMound(new Vector3(0f, 1.65f, 0f), 0.34f, 0.32f, 0f, 0.85f, 10, slateMid, glass, Theme.Hex(0xC9D8E6), 2.3f);
        return b.BuildMesh(dynamic: false);
    }

    private void DisposeMeshes()
    {
        for (var i = 0; i < 5; i++)
            _islandMeshes[i].Dispose();

        _oceanMesh.Dispose();
        _buoyUnlockedMesh.Dispose();
        _buoyLockedMesh.Dispose();
        _cloudMesh.Dispose();
        _sailboatMesh.Dispose();
        _beaconMesh.Dispose();
        _flameMesh.Dispose();
        _torreCifraCinzaMesh.Dispose();
        _botoMesh.Dispose();
        _totalMeshVramBytes = 0;
    }
}
