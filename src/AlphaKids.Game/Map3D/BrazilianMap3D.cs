using System.Numerics;
using AlphaKids.Game.Animation;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using Raylib_cs;

namespace AlphaKids.Game.Map3D;

/// <summary>
/// Interactive 3D Brazilian Archipelago map rendered via <see cref="VirtualScreen.Draw3D"/>.
/// Displays the 5 themed worlds connected by stepping-stone buoys, with gentle waves, drifting clouds,
/// animated landmarks, unlock rising animations, and 3D-to-2D screen projection for clickable badges.
/// </summary>
public sealed class BrazilianMap3D
{
    private static readonly Vector3[] IslandAnchors =
    [
        new(-6.7f, 0f, 1.75f),  // 1: Praia das Vogais
        new(-3.35f, 0f, -1.55f), // 2: Floresta Amazônica
        new(0.0f, 0f, 1.45f),   // 3: Arraial Junino
        new(3.45f, 0f, -1.55f), // 4: Rio dos Botos
        new(6.75f, 0f, 1.45f),  // 5: Sítio do Folclore
    ];

    private static readonly Color MistTint = Theme.Hex(0xB8C7D6);

    private readonly float[] _riseProgress = [1f, 1f, 1f, 1f, 1f];
    private readonly bool[] _rising = new bool[5];
    private float _time;
    private Vector3 _focusOffset;
    private Camera3D _camera;

    public BrazilianMap3D()
    {
        _camera = CreateCamera(0f, Vector3.Zero);
    }

    public Camera3D Camera => _camera;

    /// <summary>Starts the smooth "island rising from the sea" animation for a newly unlocked world (1..5).</summary>
    public void TriggerUnlockRise(int worldId)
    {
        var idx = worldId - 1;
        if (idx is < 0 or >= 5) return;
        _riseProgress[idx] = 0f;
        _rising[idx] = true;
    }

    public void Update(float dt, int? focusWorldId)
    {
        _time += dt;

        for (var i = 0; i < 5; i++)
        {
            if (!_rising[i]) continue;
            _riseProgress[i] = Math.Min(1f, _riseProgress[i] + (dt * 0.78f));
            if (_riseProgress[i] >= 1f) _rising[i] = false;
        }

        // Gentle camera focus shift toward hovered/selected island
        var desiredOffset = Vector3.Zero;
        if (focusWorldId is >= 1 and <= 5)
        {
            var anchor = IslandAnchors[focusWorldId.Value - 1];
            desiredOffset = new Vector3(anchor.X * 0.16f, 0f, anchor.Z * 0.14f);
        }

        var blend = 1f - MathF.Exp(-3.5f * dt);
        _focusOffset = Vector3.Lerp(_focusOffset, desiredOffset, blend);
        _camera = CreateCamera(_time, _focusOffset);
    }

    /// <summary>Projects a 3D world position above an island into 1280×720 virtual 2D screen coordinates.</summary>
    public Vector2 GetIslandScreenPos(int worldId, float yOffset = 2.45f)
    {
        var idx = Math.Clamp(worldId - 1, 0, 4);
        var pos = GetIslandPosition(idx) + new Vector3(0f, yOffset, 0f);
        return VirtualScreen.WorldToVirtual(pos, _camera);
    }

    /// <summary>Projects the center base of an island to 2D virtual coordinates (useful for clicking directly on the island).</summary>
    public Vector2 GetIslandBaseScreenPos(int worldId)
    {
        var idx = Math.Clamp(worldId - 1, 0, 4);
        var pos = GetIslandPosition(idx) + new Vector3(0f, 0.55f, 0f);
        return VirtualScreen.WorldToVirtual(pos, _camera);
    }

    public void Draw(
        IReadOnlyCollection<int> unlockedWorlds,
        int recommendedWorldId,
        int? selectedWorldId,
        int? hoveredWorldId)
    {
        // 2D tropical sky gradient behind the 3D horizon
        Raylib.DrawRectangleGradientV(
            0,
            0,
            VirtualScreen.Width,
            VirtualScreen.Height,
            Theme.Hex(0x63BDF5),
            Theme.Hex(0xBFEFFF));

        // Warm tropical sun glow in upper-right sky
        var sunPos = new Vector2(1090f, 118f);
        Raylib.DrawCircleGradient(sunPos, 118f, Theme.Yellow.WithAlpha(0.55f), Theme.Yellow.WithAlpha(0f));
        Raylib.DrawCircleV(sunPos, 36f, Theme.Hex(0xFFF3B0));

        VirtualScreen.Draw3D(_camera, () =>
        {
            DrawOcean();
            DrawBuoyPaths(unlockedWorlds);

            // Opaque 3D island geometry
            for (var i = 0; i < 5; i++)
            {
                var worldId = i + 1;
                var unlocked = unlockedWorlds.Contains(worldId);
                var pos = GetIslandPosition(i);
                var isHighlight = unlocked && (worldId == selectedWorldId || worldId == hoveredWorldId || worldId == recommendedWorldId);

                DrawIslandBase(pos, i, unlocked);
                switch (worldId)
                {
                    case 1:
                        DrawPraiaIsland(pos, unlocked);
                        break;
                    case 2:
                        DrawFlorestaIsland(pos, unlocked);
                        break;
                    case 3:
                        DrawArraialIsland(pos, unlocked);
                        break;
                    case 4:
                        DrawRioIsland(pos, unlocked);
                        break;
                    case 5:
                        DrawFolcloreIsland(pos, unlocked);
                        break;
                }

                if (isHighlight)
                {
                    var isStrong = worldId == selectedWorldId || worldId == hoveredWorldId;
                    DrawIslandBeacon(pos, isStrong, worldId == recommendedWorldId);
                }
            }

            // Drifting fluffy 3D clouds in the background sky
            DrawDriftingClouds();

            // Translucent pass last: wave glints, foam rings, campfire glow, locked shrouds & firefly halos
            DrawOceanShimmerAndFoam(unlockedWorlds);
            DrawTranslucentAccents(unlockedWorlds);
        });
    }

    private Vector3 GetIslandPosition(int idx)
    {
        var anchor = IslandAnchors[idx];
        var rise = Easing.OutBack(_riseProgress[idx]);
        var y = Easing.Lerp(-3.1f, 0f, rise);
        var gentleBob = _rising[idx] ? 0f : MathF.Sin((_time * 1.4f) + (idx * 1.25f)) * 0.045f;
        return new Vector3(anchor.X, y + gentleBob, anchor.Z);
    }

    private static Camera3D CreateCamera(float time, Vector3 focusOffset)
    {
        var swayX = MathF.Sin(time * 0.34f) * 0.55f;
        var swayY = MathF.Cos(time * 0.27f) * 0.22f;
        return new Camera3D
        {
            Position = new Vector3(swayX + focusOffset.X, 11.1f + swayY, 15.1f + (focusOffset.Z * 0.5f)),
            Target = new Vector3(focusOffset.X * 0.75f, 0.25f, 0.25f + (focusOffset.Z * 0.65f)),
            Up = Vector3.UnitY,
            FovY = 38f,
            Projection = CameraProjection.Perspective,
        };
    }

    private void DrawOcean()
    {
        // Deep turquoise ocean horizon
        Raylib.DrawPlane(new Vector3(0f, -0.42f, -6f), new Vector2(120f, 88f), Theme.Hex(0x1C9EB2));
        // Sunlit mid-sea shallow water zone
        Raylib.DrawPlane(new Vector3(0f, -0.36f, 0.4f), new Vector2(26f, 14f), Theme.Hex(0x28C2C8));

        // Gentle animated low wave bars across the ocean
        var waveCol = Theme.Hex(0x52DCE0);
        for (var i = 0; i < 14; i++)
        {
            var row = i / 4;
            var col = i % 4;
            var baseX = -9.5f + (col * 6.2f) + ((row % 2) * 2.8f);
            var z = -4.2f + (row * 2.75f);
            var drift = MathF.Sin((_time * 1.15f) + (i * 0.9f)) * 0.65f;
            var w = 1.6f + (0.4f * MathF.Sin((_time * 1.7f) + i));
            Raylib.DrawCube(new Vector3(baseX + drift, -0.34f, z), w, 0.03f, 0.14f, waveCol);
        }
    }

    private void DrawBuoyPaths(IReadOnlyCollection<int> unlockedWorlds)
    {
        for (var i = 0; i < 4; i++)
        {
            var a = IslandAnchors[i];
            var b = IslandAnchors[i + 1];
            var mid = ((a + b) * 0.5f) + new Vector3(0f, 0f, (i % 2 == 0) ? -0.65f : 0.65f);
            var destUnlocked = unlockedWorlds.Contains(i + 2);

            const int steps = 5;
            for (var s = 1; s <= steps; s++)
            {
                var t = (float)s / (steps + 1);
                var inv = 1f - t;
                var p = (inv * inv * a) + (2f * inv * t * mid) + (t * t * b);
                var bob = MathF.Sin((_time * 2.6f) + (i * 1.9f) + (s * 0.7f)) * 0.055f;
                var pos = new Vector3(p.X, -0.26f + bob, p.Z);

                var baseCol = destUnlocked ? Theme.Yellow : Theme.Hex(0x9FB7C4);
                var capCol = destUnlocked ? Theme.Orange : Theme.Hex(0xCBD7DF);
                Raylib.DrawCylinder(pos, 0.18f, 0.22f, 0.16f, 10, baseCol);
                Raylib.DrawSphere(pos + new Vector3(0f, 0.19f, 0f), 0.11f, capCol);
            }
        }
    }

    private static void DrawIslandBase(Vector3 pos, int idx, bool unlocked)
    {
        var shallowCol = idx switch
        {
            0 => Theme.Hex(0x6CE6DE),
            3 => Theme.Hex(0xF5B59B),
            4 => Theme.Hex(0x4E91A8),
            _ => Theme.Hex(0x52D6D0),
        };
        var shoreCol = idx switch
        {
            0 => Theme.Hex(0xF6D992),
            1 => Theme.Hex(0xC99E67),
            2 => Theme.Hex(0xDFB16F),
            3 => Theme.Hex(0xF0A682),
            4 => Theme.Hex(0x6E8099),
            _ => Theme.Sand,
        };
        var topCol = idx switch
        {
            0 => Theme.Hex(0xFBE4A6),
            1 => Theme.Hex(0x43A85A),
            2 => Theme.Hex(0x6CC05E),
            3 => Theme.Hex(0x6DB874),
            4 => Theme.Hex(0x3B7D6E),
            _ => Theme.Green,
        };

        // Shallow turquoise lagoon ring
        Raylib.DrawCylinder(pos + new Vector3(0f, -0.33f, 0f), 2.15f, 2.30f, 0.08f, 20, Tint(shallowCol, unlocked));
        // Sandy / rocky shore base
        Raylib.DrawCylinder(pos + new Vector3(0f, -0.28f, 0f), 1.62f, 1.88f, 0.48f, 18, Tint(shoreCol, unlocked));
        // Lush upper terrain
        Raylib.DrawCylinder(pos + new Vector3(0f, 0.16f, 0f), 1.38f, 1.56f, 0.32f, 18, Tint(topCol, unlocked));
    }

    private void DrawPraiaIsland(Vector3 pos, bool unlocked)
    {
        // Soft sandy dune hill
        Raylib.DrawSphere(pos + new Vector3(-0.35f, 0.25f, -0.2f), 0.78f, Tint(Theme.Hex(0xFDE9B2), unlocked));
        Raylib.DrawSphere(pos + new Vector3(0.45f, 0.18f, 0.35f), 0.56f, Tint(Theme.Hex(0xF4D58D), unlocked));
        // Small grassy coastal tuft
        Raylib.DrawSphere(pos + new Vector3(-0.78f, 0.46f, 0.32f), 0.24f, Tint(Theme.Hex(0x4FC06A), unlocked));

        // Two curved 3D palm trees
        DrawPalmTree(pos + new Vector3(-0.52f, 0.52f, -0.35f), 1.65f, 0.42f, -0.22f, unlocked);
        DrawPalmTree(pos + new Vector3(0.65f, 0.42f, -0.45f), 1.32f, -0.35f, -0.18f, unlocked);

        // Striped beach umbrella + towel
        var umbBase = pos + new Vector3(0.45f, 0.46f, 0.48f);
        Raylib.DrawCube(umbBase + new Vector3(-0.22f, 0.03f, 0.22f), 0.58f, 0.05f, 0.38f, Tint(Theme.Pink, unlocked));
        Raylib.DrawCylinder(umbBase, 0.04f, 0.04f, 0.92f, 8, Tint(Theme.Hex(0xEDE6D8), unlocked));
        Raylib.DrawCylinder(umbBase + new Vector3(0f, 0.80f, 0f), 0.04f, 0.62f, 0.28f, 12, Tint(Theme.Red, unlocked));
        Raylib.DrawCylinder(umbBase + new Vector3(0f, 0.83f, 0f), 0.04f, 0.42f, 0.20f, 6, Tint(Theme.Yellow, unlocked));

        // Tiny bright starfish on the sand
        Raylib.DrawSphere(pos + new Vector3(-0.25f, 0.48f, 0.85f), 0.11f, Tint(Theme.Orange, unlocked));
    }

    private void DrawPalmTree(Vector3 root, float height, float bendX, float bendZ, bool unlocked)
    {
        var trunkCol = Tint(Theme.Hex(0x9C6B3C), unlocked);
        var trunkDark = Tint(Theme.Hex(0x7E532B), unlocked);
        var frondCol = Tint(Theme.Hex(0x36A852), unlocked);
        var frondLight = Tint(Theme.Hex(0x52C767), unlocked);
        var sway = MathF.Sin((_time * 1.9f) + root.X) * 0.07f;

        var p0 = root;
        var p1 = root + new Vector3(bendX * 0.35f, height * 0.36f, bendZ * 0.35f);
        var p2 = root + new Vector3((bendX * 0.75f) + (sway * 0.5f), height * 0.72f, bendZ * 0.75f);
        var p3 = root + new Vector3(bendX + sway, height, bendZ);

        Raylib.DrawCylinderEx(p0, p1, 0.13f, 0.10f, 8, trunkDark);
        Raylib.DrawCylinderEx(p1, p2, 0.10f, 0.08f, 8, trunkCol);
        Raylib.DrawCylinderEx(p2, p3, 0.08f, 0.06f, 8, trunkDark);

        // Coconuts
        var cocoCol = Tint(Theme.Hex(0x6B4423), unlocked);
        Raylib.DrawSphere(p3 + new Vector3(0.08f, -0.07f, 0.06f), 0.09f, cocoCol);
        Raylib.DrawSphere(p3 + new Vector3(-0.08f, -0.07f, -0.04f), 0.09f, cocoCol);

        // 6 graceful arching fronds
        for (var f = 0; f < 6; f++)
        {
            var angle = (f * MathF.PI / 3f) + (sway * 0.5f);
            var dir = new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle));
            var mid = p3 + (dir * 0.42f) + new Vector3(0f, 0.16f, 0f);
            var tip = p3 + (dir * 0.86f) + new Vector3(0f, -0.18f, 0f);
            var col = f % 2 == 0 ? frondCol : frondLight;
            Raylib.DrawCylinderEx(p3, mid, 0.08f, 0.12f, 6, col);
            Raylib.DrawCylinderEx(mid, tip, 0.11f, 0.02f, 6, col);
        }
    }

    private void DrawFlorestaIsland(Vector3 pos, bool unlocked)
    {
        // Layered rainforest hills
        Raylib.DrawSphere(pos + new Vector3(-0.55f, 0.32f, -0.25f), 0.75f, Tint(Theme.Hex(0x36944D), unlocked));
        Raylib.DrawSphere(pos + new Vector3(0.55f, 0.28f, -0.15f), 0.68f, Tint(Theme.Hex(0x2E8547), unlocked));

        // Winding blue Amazon river ribbon slicing through the island
        var riverCol = Tint(Theme.Hex(0x27B5E8), unlocked);
        for (var s = 0; s < 7; s++)
        {
            var t = (s / 6f) - 0.5f;
            var rx = MathF.Sin(t * 4.2f) * 0.32f;
            var rz = t * 2.55f;
            Raylib.DrawCylinder(pos + new Vector3(rx, 0.46f, rz), 0.25f, 0.25f, 0.07f, 10, riverCol);
        }

        // Cluster of lush rainforest trees
        DrawJungleTree(pos + new Vector3(-0.78f, 0.52f, -0.45f), 1.35f, 0.52f, Theme.Hex(0x237A3E), unlocked);
        DrawJungleTree(pos + new Vector3(-0.32f, 0.62f, -0.78f), 1.65f, 0.60f, Theme.Hex(0x2E9B4E), unlocked);
        DrawJungleTree(pos + new Vector3(0.68f, 0.54f, -0.58f), 1.48f, 0.55f, Theme.Hex(0x1F6E3A), unlocked);
        DrawJungleTree(pos + new Vector3(0.82f, 0.44f, 0.32f), 1.15f, 0.46f, Theme.Hex(0x39B35C), unlocked);
        DrawJungleTree(pos + new Vector3(-0.72f, 0.44f, 0.55f), 1.05f, 0.42f, Theme.Hex(0x2C964B), unlocked);

        // Tropical flower accents
        Raylib.DrawSphere(pos + new Vector3(-0.35f, 0.54f, 0.68f), 0.09f, Tint(Theme.Yellow, unlocked));
        Raylib.DrawSphere(pos + new Vector3(0.42f, 0.54f, 0.62f), 0.09f, Tint(Theme.Pink, unlocked));
    }

    private void DrawJungleTree(Vector3 root, float height, float crownRadius, Color canopyColor, bool unlocked)
    {
        var sway = MathF.Sin((_time * 1.5f) + root.X + root.Z) * 0.04f;
        Raylib.DrawCylinder(root, 0.09f, 0.14f, height * 0.65f, 8, Tint(Theme.Hex(0x7A4F2C), unlocked));
        var top = root + new Vector3(sway, height * 0.72f, 0f);
        Raylib.DrawSphere(top, crownRadius, Tint(canopyColor, unlocked));
        Raylib.DrawSphere(top + new Vector3(crownRadius * 0.45f, -0.12f, 0.18f), crownRadius * 0.68f, Tint(canopyColor.Lighten(0.14f), unlocked));
        Raylib.DrawSphere(top + new Vector3(-crownRadius * 0.42f, 0.14f, -0.15f), crownRadius * 0.62f, Tint(canopyColor.Lighten(0.08f), unlocked));
    }

    private void DrawArraialIsland(Vector3 pos, bool unlocked)
    {
        // Festive plaza dirt circle
        Raylib.DrawCylinder(pos + new Vector3(0f, 0.45f, 0f), 1.02f, 1.06f, 0.06f, 16, Tint(Theme.Hex(0xE8C082), unlocked));

        // 4 rustic wooden stakes for Festa Junina bunting
        var stakeCol = Tint(Theme.Hex(0x8A5A32), unlocked);
        Vector3[] stakes =
        [
            pos + new Vector3(-0.95f, 0.48f, -0.75f),
            pos + new Vector3(0.95f, 0.48f, -0.75f),
            pos + new Vector3(0.92f, 0.48f, 0.75f),
            pos + new Vector3(-0.92f, 0.48f, 0.75f),
        ];

        const float stakeH = 1.48f;
        foreach (var s in stakes)
            Raylib.DrawCylinder(s, 0.055f, 0.07f, stakeH, 8, stakeCol);

        // Colorful bunting lines strung across the arraial
        int[][] pairs = [[0, 1], [1, 2], [2, 3], [3, 0], [0, 2]];
        Color[] flagPalette = [Theme.Pink, Theme.Yellow, Theme.Primary, Theme.Green, Theme.Orange];
        for (var p = 0; p < pairs.Length; p++)
        {
            var a = stakes[pairs[p][0]] + new Vector3(0f, stakeH - 0.1f, 0f);
            var b = stakes[pairs[p][1]] + new Vector3(0f, stakeH - 0.1f, 0f);
            const int flags = 5;
            var prev = a;
            for (var f = 1; f <= flags; f++)
            {
                var t = (float)f / (flags + 1);
                var sag = MathF.Sin(t * MathF.PI) * 0.22f;
                var flutter = MathF.Sin((_time * 4.5f) + (p * 1.4f) + f) * 0.04f;
                var pt = Vector3.Lerp(a, b, t) + new Vector3(flutter, -sag, flutter * 0.5f);
                Raylib.DrawLine3D(prev, pt, Tint(Theme.Hex(0xFFF6E0), unlocked));
                var flagCol = Tint(flagPalette[(p + f) % flagPalette.Length], unlocked);
                Raylib.DrawCube(pt + new Vector3(0f, -0.10f, 0f), 0.14f, 0.16f, 0.08f, flagCol);
                prev = pt;
            }

            Raylib.DrawLine3D(prev, b, Tint(Theme.Hex(0xFFF6E0), unlocked));
        }

        // Animated 3D campfire in the center
        var firePos = pos + new Vector3(0f, 0.50f, 0.05f);
        var logCol = Tint(Theme.Hex(0x6E4223), unlocked);
        Raylib.DrawCylinderEx(firePos + new Vector3(-0.34f, 0.04f, -0.22f), firePos + new Vector3(0.34f, 0.14f, 0.22f), 0.07f, 0.07f, 6, logCol);
        Raylib.DrawCylinderEx(firePos + new Vector3(-0.34f, 0.04f, 0.22f), firePos + new Vector3(0.34f, 0.14f, -0.22f), 0.07f, 0.07f, 6, logCol);
        Raylib.DrawCylinderEx(firePos + new Vector3(0f, 0.03f, -0.35f), firePos + new Vector3(0f, 0.15f, 0.35f), 0.07f, 0.07f, 6, logCol);

        // River stones around campfire
        var stoneCol = Tint(Theme.Hex(0x8D8882), unlocked);
        for (var st = 0; st < 8; st++)
        {
            var a = st * MathF.PI / 4f;
            Raylib.DrawSphere(firePos + new Vector3(MathF.Cos(a) * 0.42f, 0.05f, MathF.Sin(a) * 0.42f), 0.08f, stoneCol);
        }

        // Flickering flames
        var flicker1 = 0.85f + (0.22f * MathF.Sin(_time * 9.5f));
        var flicker2 = 0.85f + (0.25f * MathF.Cos(_time * 12.2f));
        Raylib.DrawCylinder(firePos + new Vector3(0f, 0.12f, 0f), 0.02f, 0.30f, 0.62f * flicker1, 10, Tint(Theme.Hex(0xF25C2A), unlocked));
        Raylib.DrawCylinder(firePos + new Vector3(0.03f, 0.15f, 0.02f), 0.01f, 0.20f, 0.50f * flicker2, 10, Tint(Theme.Orange, unlocked));
        Raylib.DrawSphere(firePos + new Vector3(0f, 0.26f, 0f), 0.15f * flicker1, Tint(Theme.Yellow, unlocked));

        // Rising embers
        if (unlocked)
        {
            for (var e = 0; e < 3; e++)
            {
                var et = ((_time * 0.7f) + (e * 0.33f)) % 1f;
                var ex = MathF.Sin((_time * 3f) + (e * 2.1f)) * 0.18f;
                var ey = 0.45f + (et * 0.85f);
                Raylib.DrawCube(firePos + new Vector3(ex, ey, 0f), 0.06f, 0.06f, 0.06f, Theme.Yellow);
            }
        }
    }

    private void DrawRioIsland(Vector3 pos, bool unlocked)
    {
        // Sunset twin riverbanks + wide shimmering river channel
        var riverCol = Tint(Theme.Hex(0x38B9DE), unlocked);
        var sunsetGloss = Tint(Theme.Hex(0xFF9F89), unlocked);
        Raylib.DrawCube(pos + new Vector3(0f, 0.46f, 0f), 1.12f, 0.07f, 2.75f, riverCol);
        Raylib.DrawCube(pos + new Vector3(0f, 0.50f, 0.1f), 0.42f, 0.03f, 2.35f, sunsetGloss);

        // Twin coral-emerald banks
        Raylib.DrawSphere(pos + new Vector3(-0.98f, 0.38f, -0.1f), 0.58f, Tint(Theme.Hex(0x52AD6E), unlocked));
        Raylib.DrawSphere(pos + new Vector3(0.98f, 0.36f, 0.15f), 0.56f, Tint(Theme.Hex(0xE88F73), unlocked));
        DrawJungleTree(pos + new Vector3(-1.05f, 0.56f, -0.35f), 1.15f, 0.42f, Theme.Hex(0x37995B), unlocked);
        DrawJungleTree(pos + new Vector3(1.02f, 0.52f, -0.32f), 1.05f, 0.38f, Theme.Hex(0x47AB64), unlocked);

        // Wooden arched river bridge
        var wood = Tint(Theme.Hex(0xA46A3C), unlocked);
        const int segs = 7;
        for (var s = 0; s < segs; s++)
        {
            var t0 = (float)s / segs;
            var t1 = (float)(s + 1) / segs;
            var p0 = pos + new Vector3(Easing.Lerp(-0.88f, 0.88f, t0), 0.56f + (MathF.Sin(t0 * MathF.PI) * 0.48f), -0.45f);
            var p1 = pos + new Vector3(Easing.Lerp(-0.88f, 0.88f, t1), 0.56f + (MathF.Sin(t1 * MathF.PI) * 0.48f), -0.45f);
            Raylib.DrawCylinderEx(p0, p1, 0.08f, 0.08f, 6, wood);
            Raylib.DrawCylinderEx(p0 + new Vector3(0f, 0.18f, 0f), p1 + new Vector3(0f, 0.18f, 0f), 0.03f, 0.03f, 6, wood);
        }

        // Animated leaping pink 3D boto-cor-de-rosa!
        var cycle = (_time * 0.46f) % 1f;
        // Dolphin leaps during 0..0.72, rests underwater briefly during 0.72..1.0
        if (cycle < 0.76f)
        {
            var t = cycle / 0.76f;
            var dx = Easing.Lerp(-0.46f, 0.46f, t);
            var dy = 0.38f + (MathF.Sin(t * MathF.PI) * 1.15f);
            var dz = 0.52f;
            var pitch = MathF.Cos(t * MathF.PI) * 52f;

            var pink = Tint(Theme.Hex(0xFF7CB2), unlocked);
            var belly = Tint(Theme.Hex(0xFFB7D5), unlocked);

            Rlgl.PushMatrix();
            Rlgl.Translatef(pos.X + dx, pos.Y + dy, pos.Z + dz);
            Rlgl.Rotatef(pitch, 0f, 0f, 1f);
            // Sleek dolphin body + snout + dorsal fin + tail
            Raylib.DrawCapsule(new Vector3(-0.26f, 0f, 0f), new Vector3(0.24f, 0f, 0f), 0.15f, 8, 8, pink);
            Raylib.DrawSphere(new Vector3(0.02f, -0.05f, 0f), 0.12f, belly);
            // Snout
            Raylib.DrawCylinderEx(new Vector3(0.25f, -0.02f, 0f), new Vector3(0.45f, -0.05f, 0f), 0.07f, 0.03f, 6, pink);
            // Dorsal fin
            Raylib.DrawCylinderEx(new Vector3(-0.02f, 0.12f, 0f), new Vector3(-0.14f, 0.27f, 0f), 0.07f, 0.02f, 6, pink);
            // Tail flukes
            Raylib.DrawCube(new Vector3(-0.42f, 0f, 0f), 0.18f, 0.04f, 0.32f, pink);
            Rlgl.PopMatrix();
        }
    }

    private void DrawFolcloreIsland(Vector3 pos, bool unlocked)
    {
        // Mystical mossy plateau
        Raylib.DrawSphere(pos + new Vector3(-0.55f, 0.34f, -0.35f), 0.65f, Tint(Theme.Hex(0x2F6B68), unlocked));

        // Cozy Brazilian folkloric cottage
        var housePos = pos + new Vector3(-0.35f, 0.48f, 0.12f);
        Raylib.DrawCube(housePos + new Vector3(0f, 0.36f, 0f), 0.92f, 0.72f, 0.80f, Tint(Theme.Hex(0xF7ECD3), unlocked));
        // Pitched terracotta roof (layered stepped prism)
        Raylib.DrawCylinder(housePos + new Vector3(0f, 0.72f, 0f), 0.04f, 0.76f, 0.56f, 4, Tint(Theme.Hex(0xC95238), unlocked));
        // Warm glowing golden window & wooden door
        Raylib.DrawCube(housePos + new Vector3(0.22f, 0.42f, 0.41f), 0.22f, 0.22f, 0.04f, Tint(Theme.Yellow, unlocked));
        Raylib.DrawCube(housePos + new Vector3(-0.18f, 0.24f, 0.41f), 0.22f, 0.42f, 0.04f, Tint(Theme.Hex(0x784827), unlocked));
        // Tiny chimney
        Raylib.DrawCube(housePos + new Vector3(0.24f, 1.05f, -0.18f), 0.14f, 0.34f, 0.14f, Tint(Theme.Hex(0xA64432), unlocked));

        // Ancient mystical folklore tree
        DrawJungleTree(pos + new Vector3(0.75f, 0.48f, -0.28f), 1.62f, 0.58f, Theme.Hex(0x266A73), unlocked);

        // Orbiting golden fireflies
        for (var f = 0; f < 7; f++)
        {
            var angle = (_time * (0.9f + (f * 0.14f))) + (f * 1.15f);
            var radius = 0.85f + (0.45f * MathF.Sin((_time * 1.3f) + f));
            var height = 0.95f + (0.55f * MathF.Sin((_time * 2.1f) + (f * 1.7f)));
            var fPos = pos + new Vector3(MathF.Cos(angle) * radius, height, MathF.Sin(angle) * radius);
            Raylib.DrawSphere(fPos, 0.07f, Tint(Theme.Hex(0xFFE96E), unlocked));
        }
    }

    private void DrawIslandBeacon(Vector3 pos, bool strong, bool isRecommended)
    {
        var pulse = 0.5f + (0.5f * MathF.Sin(_time * 4.2f));
        var ringRadius = 2.08f + (pulse * 0.22f);
        var ringCol = strong ? Theme.Yellow : Theme.Hex(0xFFE073);

        // Glowing ground halo ring (tilted flat into XZ plane)
        Raylib.DrawCircle3D(pos + new Vector3(0f, -0.20f, 0f), ringRadius, Vector3.UnitX, 90f, ringCol);
        Raylib.DrawCircle3D(pos + new Vector3(0f, -0.18f, 0f), ringRadius + 0.14f, Vector3.UnitX, 90f, ringCol.WithAlpha(0.6f));

        // Bouncing 3D pointer arrow above selected / recommended island
        if (strong || isRecommended)
        {
            var bob = MathF.Sin(_time * 4.8f) * 0.20f;
            var tipY = 2.42f + bob;
            var arrowCol = strong ? Theme.Yellow : Theme.Orange;
            Raylib.DrawCylinder(pos + new Vector3(0f, tipY, 0f), 0.26f, 0.01f, 0.36f, 8, arrowCol);
            Raylib.DrawCylinder(pos + new Vector3(0f, tipY + 0.34f, 0f), 0.11f, 0.11f, 0.26f, 8, arrowCol);
        }
    }

    private void DrawDriftingClouds()
    {
        for (var i = 0; i < 6; i++)
        {
            var x = -14f + (((_time * (0.28f + (i * 0.04f))) + (i * 5.2f)) % 28f);
            var y = 4.6f + ((i % 3) * 0.75f);
            var z = -6.8f - ((i % 2) * 2.2f);
            var c = new Vector3(x, y, z);
            var col = Color.White;
            Raylib.DrawSphere(c, 0.72f, col);
            Raylib.DrawSphere(c + new Vector3(-0.62f, -0.14f, 0.08f), 0.52f, col);
            Raylib.DrawSphere(c + new Vector3(0.64f, -0.12f, -0.06f), 0.56f, col);
        }
    }

    private void DrawOceanShimmerAndFoam(IReadOnlyCollection<int> unlockedWorlds)
    {
        // Expanding white foam rings around each island
        for (var i = 0; i < 5; i++)
        {
            var pos = GetIslandPosition(i);
            var phase = ((_time * 0.55f) + (i * 0.23f)) % 1f;
            var r = 1.92f + (phase * 0.65f);
            var alpha = (1f - phase) * 0.55f;
            Raylib.DrawCircle3D(new Vector3(pos.X, -0.30f, pos.Z), r, Vector3.UnitX, 90f, Color.White.WithAlpha(alpha));

            // Extra rising splash ring when unlocking
            if (_rising[i])
            {
                var splashR = 2.0f + (_riseProgress[i] * 1.4f);
                Raylib.DrawCircle3D(new Vector3(pos.X, -0.25f, pos.Z), splashR, Vector3.UnitX, 90f, Theme.Yellow.WithAlpha(1f - _riseProgress[i]));
            }
        }

        // Boto splash ripple on Island 4 when leaping out/in
        if (unlockedWorlds.Contains(4))
        {
            var p4 = GetIslandPosition(3);
            var splash = ((_time * 0.92f) % 1f);
            Raylib.DrawCircle3D(p4 + new Vector3(-0.46f, 0.51f, 0.52f), 0.12f + (splash * 0.35f), Vector3.UnitX, 90f, Color.White.WithAlpha((1f - splash) * 0.7f));
            Raylib.DrawCircle3D(p4 + new Vector3(0.46f, 0.51f, 0.52f), 0.12f + (((splash + 0.5f) % 1f) * 0.35f), Vector3.UnitX, 90f, Color.White.WithAlpha((1f - ((splash + 0.5f) % 1f)) * 0.7f));
        }
    }

    private void DrawTranslucentAccents(IReadOnlyCollection<int> unlockedWorlds)
    {
        for (var i = 0; i < 5; i++)
        {
            var worldId = i + 1;
            var pos = GetIslandPosition(i);

            if (!unlockedWorlds.Contains(worldId))
            {
                // Soft translucent cloud shroud floating gently around locked islands
                var drift = MathF.Sin((_time * 0.9f) + i) * 0.18f;
                var mist = Color.White.WithAlpha(0.68f);
                Raylib.DrawSphere(pos + new Vector3(-0.55f + drift, 1.35f, 0.25f), 0.65f, mist);
                Raylib.DrawSphere(pos + new Vector3(0.45f - drift, 1.48f, -0.15f), 0.72f, mist);
                Raylib.DrawSphere(pos + new Vector3(0.05f, 1.62f, 0.35f), 0.58f, mist);
            }
            else if (worldId == 5)
            {
                // Soft firefly glow halos on Sítio do Folclore
                for (var f = 0; f < 7; f++)
                {
                    var angle = (_time * (0.9f + (f * 0.14f))) + (f * 1.15f);
                    var radius = 0.85f + (0.45f * MathF.Sin((_time * 1.3f) + f));
                    var height = 0.95f + (0.55f * MathF.Sin((_time * 2.1f) + (f * 1.7f)));
                    var fPos = pos + new Vector3(MathF.Cos(angle) * radius, height, MathF.Sin(angle) * radius);
                    Raylib.DrawSphere(fPos, 0.16f, Theme.Yellow.WithAlpha(0.26f));
                }
            }
        }
    }

    private static Color Tint(Color color, bool unlocked) =>
        unlocked ? color : Theme.Lerp(color, MistTint, 0.58f);
}
