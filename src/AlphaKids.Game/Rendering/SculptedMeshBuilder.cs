using System.Numerics;
using AlphaKids.Domain.Simulation;
using AlphaKids.Game.Animation;
using Raylib_cs;

namespace AlphaKids.Game.Rendering;

/// <summary>
/// GPU-resident sculpted 3D mesh produced by <see cref="SculptedMeshBuilder"/> with exact geometry,
/// compact <see cref="CompactVertex16"/> storage, VRAM accounting, and deterministic disposal (SEC-17 / SEC-26).
/// </summary>
public struct BuiltSculptedMesh : IDisposable
{
    public Mesh Mesh;
    public int VertexCount;
    public int TriangleCount;
    public int CompactCpuBytes;
    public long GpuVramBytes;
    public Vector3 BoundsMin;
    public Vector3 BoundsMax;
    public bool IsValid;

    public readonly Vector3 BoundsCenter => (BoundsMin + BoundsMax) * 0.5f;
    public readonly float BoundingRadius => Vector3.Distance(BoundsMin, BoundsMax) * 0.5f;

    public void Dispose()
    {
        if (!IsValid) return;
        IsValid = false;
        Raylib.UnloadMesh(Mesh);
        Mesh = default;
        VertexCount = 0;
        TriangleCount = 0;
        CompactCpuBytes = 0;
        GpuVramBytes = 0;
    }
}

/// <summary>
/// 100 % safe managed procedural 3D mesh sculptor (ZERO <c>unsafe</c> blocks — SEC-07).
/// Compacts every generated vertex through <see cref="CompactVertex16"/> (16 B/vertex with Half3 positions,
/// Octahedral int8×2 normals, UNORM16 botanical wind <c>(weight, phase)</c>, and RGBA8 albedo), enforces strict
/// geometry caps (SEC-26), and uploads a single static batched GPU <see cref="Mesh"/> (1 draw call per island!).
/// </summary>
public sealed class SculptedMeshBuilder
{
    public const int MaxVertices = 24_000;
    public const int MaxTriangles = 36_000;

    private readonly List<CompactVertex16> _vertices;
    private readonly List<ushort> _indices;
    private Vector3 _boundsMin = new(float.PositiveInfinity);
    private Vector3 _boundsMax = new(float.NegativeInfinity);

    public SculptedMeshBuilder(int initialVertexCapacity = 1024, int initialTriangleCapacity = 1536)
    {
        _vertices = new List<CompactVertex16>(Math.Clamp(initialVertexCapacity, 64, MaxVertices));
        _indices = new List<ushort>(Math.Clamp(initialTriangleCapacity * 3, 192, MaxTriangles * 3));
    }

    public int VertexCount => _vertices.Count;
    public int TriangleCount => _indices.Count / 3;

    public void Clear()
    {
        _vertices.Clear();
        _indices.Clear();
        _boundsMin = new Vector3(float.PositiveInfinity);
        _boundsMax = new Vector3(float.NegativeInfinity);
    }

    /// <summary>
    /// Adds a single compact vertex encoding GPU botanical wind <c>(windWeight, windPhase)</c> in <c>UV</c>
    /// (<c>windWeight</c> ∈ [0, 1], <c>windPhase</c> wrapped to [0, 1] representing <c>[0, 2π]</c>).
    /// </summary>
    public int AddVertex(Vector3 pos, Vector3 normal, Color color, float windWeight = 0f, float windPhase = 0f)
    {
        if (_vertices.Count >= MaxVertices)
            return -1;

        var safePos = SanitizeVec3(pos);
        var safeN = normal.LengthSquared() > 1e-8f ? Vector3.Normalize(SanitizeVec3(normal)) : Vector3.UnitY;
        var w = Math.Clamp(float.IsFinite(windWeight) ? windWeight : 0f, 0f, 1f);
        var p = float.IsFinite(windPhase) ? windPhase - MathF.Floor(windPhase) : 0f;

        _boundsMin = Vector3.Min(_boundsMin, safePos);
        _boundsMax = Vector3.Max(_boundsMax, safePos);

        var idx = _vertices.Count;
        _vertices.Add(new CompactVertex16(safePos, safeN, new Vector2(w, p), color.R, color.G, color.B, color.A));
        return idx;
    }

    public void AddTriangle(int i0, int i1, int i2)
    {
        if (i0 < 0 || i1 < 0 || i2 < 0) return;
        if (_indices.Count + 3 > MaxTriangles * 3) return;
        if (i0 >= _vertices.Count || i1 >= _vertices.Count || i2 >= _vertices.Count) return;

        _indices.Add((ushort)i0);
        _indices.Add((ushort)i1);
        _indices.Add((ushort)i2);
    }

    /// <summary>Adds a counter-clockwise quad (v0 -> v1 -> v2 -> v3) facing outward.</summary>
    public void AddQuad(int v0, int v1, int v2, int v3)
    {
        AddTriangle(v0, v1, v2);
        AddTriangle(v0, v2, v3);
    }

    /// <summary>
    /// Adds a flat-shaded triangle with automatic face normal (great for crisp faceted gems, roofs, and banners).
    /// </summary>
    public void AddFlatTriangle(Vector3 p0, Vector3 p1, Vector3 p2, Color c0, Color c1, Color c2, float w0 = 0f, float w1 = 0f, float w2 = 0f, float phase = 0f)
    {
        var n = Vector3.Cross(p1 - p0, p2 - p0);
        if (n.LengthSquared() < 1e-10f) n = Vector3.UnitY;
        var v0 = AddVertex(p0, n, c0, w0, phase);
        var v1 = AddVertex(p1, n, c1, w1, phase);
        var v2 = AddVertex(p2, n, c2, w2, phase);
        AddTriangle(v0, v1, v2);
    }

    /// <summary>
    /// Adds an organic sculpted Brazilian island landmass with undulating shoreline, soft terraced bevel,
    /// smooth outward normals, and blended shallow/shore/meadow vertex colors.
    /// </summary>
    public void AddContouredIslandMound(
        Vector3 center,
        float radiusX,
        float radiusZ,
        float baseY,
        float topY,
        int radialSegs,
        Color deepRimColor,
        Color shoreColor,
        Color topColor,
        float noiseSeed)
    {
        var segs = Math.Clamp(radialSegs, 12, 48);
        // 5 concentric sculptural profile rings: underwater skirt -> beach edge -> warm shore bank -> terrace rim -> lush crown
        ReadOnlySpan<float> rScale = [1.14f, 0.98f, 0.87f, 0.72f, 0.38f];
        ReadOnlySpan<float> yFrac = [0.00f, 0.24f, 0.68f, 0.94f, 1.00f];
        Span<int> ringStarts = stackalloc int[5];

        var centerTop = center + new Vector3(0f, topY + 0.08f, 0f);
        var topIdx = AddVertex(centerTop, Vector3.UnitY, topColor.Lighten(0.05f));

        for (var ring = 0; ring < 5; ring++)
        {
            ringStarts[ring] = _vertices.Count;
            var rf = rScale[ring];
            var yf = yFrac[ring];
            var ringCol = ring switch
            {
                0 => deepRimColor,
                1 => Theme.Lerp(deepRimColor, shoreColor, 0.65f),
                2 => shoreColor,
                3 => Theme.Lerp(shoreColor, topColor, 0.72f),
                _ => topColor,
            };

            for (var s = 0; s < segs; s++)
            {
                var ang = (s / (float)segs) * MathF.PI * 2f;
                var lobe = 1f
                    + (0.085f * MathF.Sin((ang * 3f) + noiseSeed))
                    + (0.045f * MathF.Cos((ang * 5f) - (noiseSeed * 1.4f)));
                var rx = radiusX * rf * lobe;
                var rz = radiusZ * rf * lobe;
                var x = MathF.Cos(ang) * rx;
                var z = MathF.Sin(ang) * rz;
                var hillBump = ring >= 3 ? (0.05f * MathF.Sin((ang * 2f) + (noiseSeed * 0.7f))) : 0f;
                var y = Easing.Lerp(baseY, topY, yf) + hillBump;

                // Smooth outward + upward sculpted normal
                var upWeight = ring switch
                {
                    0 => 0.40f,
                    1 => 0.45f,
                    2 => 0.55f,
                    3 => 0.85f,
                    _ => 0.98f,
                };
                var radialN = new Vector3(MathF.Cos(ang) / MathF.Max(0.2f, radiusX), 0f, MathF.Sin(ang) / MathF.Max(0.2f, radiusZ));
                var n = Vector3.Normalize((radialN * (1f - upWeight)) + (Vector3.UnitY * upWeight));

                AddVertex(center + new Vector3(x, y, z), n, ringCol);
            }
        }

        // Stitch rings outward -> inward with CCW outward normals
        for (var ring = 0; ring < 4; ring++)
        {
            var r0 = ringStarts[ring];
            var r1 = ringStarts[ring + 1];
            for (var s = 0; s < segs; s++)
            {
                var next = (s + 1) % segs;
                AddQuad(r0 + s, r1 + s, r1 + next, r0 + next);
            }
        }

        // Cap lush center crown
        var innerRing = ringStarts[4];
        for (var s = 0; s < segs; s++)
        {
            var next = (s + 1) % segs;
            AddTriangle(topIdx, innerRing + next, innerRing + s);
        }
    }

    /// <summary>Adds a smooth UV ellipsoid / organic dome with sunlit top-to-bottom tinting and optional GPU wind.</summary>
    public void AddSmoothEllipsoid(
        Vector3 center,
        Vector3 radii,
        int stacks,
        int slices,
        Color topColor,
        Color bottomColor,
        float windWeight = 0f,
        float windPhase = 0f)
    {
        var st = Math.Clamp(stacks, 4, 18);
        var sl = Math.Clamp(slices, 6, 28);
        var baseIdx = _vertices.Count;

        for (var i = 0; i <= st; i++)
        {
            var v = i / (float)st;
            var phi = v * MathF.PI;
            var sinP = MathF.Sin(phi);
            var cosP = MathF.Cos(phi);
            var col = Theme.Lerp(topColor, bottomColor, v);
            var vertWind = windWeight * MathF.Max(0f, 1f - (v * 0.45f));

            for (var j = 0; j <= sl; j++)
            {
                var u = j / (float)sl;
                var theta = u * MathF.PI * 2f;
                var dir = new Vector3(sinP * MathF.Cos(theta), cosP, sinP * MathF.Sin(theta));
                var pos = center + new Vector3(dir.X * radii.X, dir.Y * radii.Y, dir.Z * radii.Z);
                var n = new Vector3(
                    dir.X / MathF.Max(0.05f, radii.X),
                    dir.Y / MathF.Max(0.05f, radii.Y),
                    dir.Z / MathF.Max(0.05f, radii.Z));
                AddVertex(pos, n, col, vertWind, windPhase);
            }
        }

        var stride = sl + 1;
        for (var i = 0; i < st; i++)
        {
            for (var j = 0; j < sl; j++)
            {
                var a = baseIdx + (i * stride) + j;
                var b = a + stride;
                var c = b + 1;
                var d = a + 1;
                AddTriangle(a, d, b);
                AddTriangle(d, c, b);
            }
        }
    }

    /// <summary>Adds an arbitrary-axis smooth tapered cylinder or cone with progressive GPU wind weights.</summary>
    public void AddSmoothCylinder(
        Vector3 bottom,
        Vector3 top,
        float radiusBottom,
        float radiusTop,
        int sides,
        Color bottomColor,
        Color topColor,
        bool capBottom = true,
        bool capTop = true,
        float windBottom = 0f,
        float windTop = 0f,
        float windPhase = 0f)
    {
        var axis = top - bottom;
        var len = axis.Length();
        if (len < 1e-5f) return;

        var up = axis / len;
        var refVec = MathF.Abs(up.Y) < 0.92f ? Vector3.UnitY : Vector3.UnitX;
        var tangent = Vector3.Normalize(Vector3.Cross(refVec, up));
        var bitangent = Vector3.Cross(up, tangent);

        var segs = Math.Clamp(sides, 5, 28);
        var slope = (radiusBottom - radiusTop) / len;
        var sideStart = _vertices.Count;

        for (var s = 0; s <= segs; s++)
        {
            var ang = (s / (float)segs) * MathF.PI * 2f;
            var radial = (tangent * MathF.Cos(ang)) + (bitangent * MathF.Sin(ang));
            var n = Vector3.Normalize(radial + (up * slope));

            var pB = bottom + (radial * radiusBottom);
            var pT = top + (radial * radiusTop);
            AddVertex(pB, n, bottomColor, windBottom, windPhase);
            AddVertex(pT, n, topColor, windTop, windPhase);
        }

        for (var s = 0; s < segs; s++)
        {
            var i0 = sideStart + (s * 2);
            var i1 = i0 + 1;
            var i2 = i0 + 2;
            var i3 = i0 + 3;
            AddQuad(i0, i2, i3, i1);
        }

        if (capTop && radiusTop > 0.004f)
        {
            var cIdx = AddVertex(top, up, topColor.Lighten(0.06f), windTop, windPhase);
            var ringStart = _vertices.Count;
            for (var s = 0; s < segs; s++)
            {
                var ang = (s / (float)segs) * MathF.PI * 2f;
                var radial = (tangent * MathF.Cos(ang)) + (bitangent * MathF.Sin(ang));
                AddVertex(top + (radial * radiusTop), up, topColor, windTop, windPhase);
            }

            for (var s = 0; s < segs; s++)
            {
                var next = (s + 1) % segs;
                AddTriangle(cIdx, ringStart + s, ringStart + next);
            }
        }

        if (capBottom && radiusBottom > 0.004f)
        {
            var down = -up;
            var cIdx = AddVertex(bottom, down, bottomColor.Darken(0.08f), windBottom, windPhase);
            var ringStart = _vertices.Count;
            for (var s = 0; s < segs; s++)
            {
                var ang = (s / (float)segs) * MathF.PI * 2f;
                var radial = (tangent * MathF.Cos(ang)) + (bitangent * MathF.Sin(ang));
                AddVertex(bottom + (radial * radiusBottom), down, bottomColor, windBottom, windPhase);
            }

            for (var s = 0; s < segs; s++)
            {
                var next = (s + 1) % segs;
                AddTriangle(cIdx, ringStart + next, ringStart + s);
            }
        }
    }

    /// <summary>Adds a clean architectural box with crisp per-face normals and subtle top-bevel highlight.</summary>
    public void AddBox(
        Vector3 center,
        Vector3 size,
        Color topColor,
        Color sideColor,
        Color bottomColor,
        float windWeight = 0f,
        float windPhase = 0f)
    {
        var hx = size.X * 0.5f;
        var hy = size.Y * 0.5f;
        var hz = size.Z * 0.5f;

        // +Y Top
        AddFaceQuad(
            center + new Vector3(-hx, hy, -hz),
            center + new Vector3(-hx, hy, hz),
            center + new Vector3(hx, hy, hz),
            center + new Vector3(hx, hy, -hz),
            Vector3.UnitY, topColor, windWeight, windPhase);

        // -Y Bottom
        AddFaceQuad(
            center + new Vector3(-hx, -hy, hz),
            center + new Vector3(-hx, -hy, -hz),
            center + new Vector3(hx, -hy, -hz),
            center + new Vector3(hx, -hy, hz),
            -Vector3.UnitY, bottomColor, windWeight * 0.4f, windPhase);

        // +Z Front
        AddFaceQuad(
            center + new Vector3(-hx, -hy, hz),
            center + new Vector3(hx, -hy, hz),
            center + new Vector3(hx, hy, hz),
            center + new Vector3(-hx, hy, hz),
            Vector3.UnitZ, sideColor, windWeight, windPhase);

        // -Z Back
        AddFaceQuad(
            center + new Vector3(hx, -hy, -hz),
            center + new Vector3(-hx, -hy, -hz),
            center + new Vector3(-hx, hy, -hz),
            center + new Vector3(hx, hy, -hz),
            -Vector3.UnitZ, sideColor.Darken(0.06f), windWeight, windPhase);

        // +X Right
        AddFaceQuad(
            center + new Vector3(hx, -hy, hz),
            center + new Vector3(hx, -hy, -hz),
            center + new Vector3(hx, hy, -hz),
            center + new Vector3(hx, hy, hz),
            Vector3.UnitX, sideColor.Lighten(0.04f), windWeight, windPhase);

        // -X Left
        AddFaceQuad(
            center + new Vector3(-hx, -hy, -hz),
            center + new Vector3(-hx, -hy, hz),
            center + new Vector3(-hx, hy, hz),
            center + new Vector3(-hx, hy, -hz),
            -Vector3.UnitX, sideColor.Darken(0.04f), windWeight, windPhase);
    }

    /// <summary>
    /// Adds a graceful arched 3D botanical palm frond with V-rib folding and progressive GPU wind weight
    /// (sways fluidly in the Vertex Shader with 0.00 ms CPU cost!).
    /// </summary>
    public void AddPalmFrond(
        Vector3 crownPos,
        float angleRad,
        float length,
        float archHeight,
        float droopY,
        float halfWidth,
        Color baseColor,
        Color tipColor,
        float windPhase,
        int segments = 5)
    {
        var dir = new Vector3(MathF.Cos(angleRad), 0f, MathF.Sin(angleRad));
        var side = new Vector3(-dir.Z, 0f, dir.X);
        var segs = Math.Clamp(segments, 3, 8);

        var startIdx = _vertices.Count;
        for (var i = 0; i <= segs; i++)
        {
            var t = i / (float)segs;
            var yCurve = (MathF.Sin(t * MathF.PI) * archHeight) - (t * t * droopY);
            var spine = crownPos + (dir * (t * length)) + new Vector3(0f, yCurve, 0f);
            var w = halfWidth * MathF.Sin(MathF.Pow(t, 0.72f) * MathF.PI) * (1.12f - (t * 0.25f));
            var vFold = w * 0.24f;
            var wind = Math.Clamp(0.18f + (t * t * 0.82f), 0f, 1f);
            var col = Theme.Lerp(baseColor, tipColor, t);

            var leftPt = spine - (side * w) - new Vector3(0f, vFold, 0f);
            var midPt = spine + new Vector3(0f, vFold * 0.55f, 0f);
            var rightPt = spine + (side * w) - new Vector3(0f, vFold, 0f);

            var nLeft = Vector3.Normalize(Vector3.UnitY - (side * 0.36f) + (dir * (t * 0.22f)));
            var nMid = Vector3.Normalize(Vector3.UnitY + (dir * (t * 0.18f)));
            var nRight = Vector3.Normalize(Vector3.UnitY + (side * 0.36f) + (dir * (t * 0.22f)));

            AddVertex(leftPt, nLeft, col.Darken(0.06f), wind, windPhase);
            AddVertex(midPt, nMid, col.Lighten(0.07f), wind, windPhase);
            AddVertex(rightPt, nRight, col.Darken(0.06f), wind, windPhase);
        }

        for (var i = 0; i < segs; i++)
        {
            var r0 = startIdx + (i * 3);
            var r1 = r0 + 3;
            // Double-sided lush foliage (top + underside) so overhanging fronds never disappear at low angles
            AddQuad(r0, r0 + 1, r1 + 1, r1);
            AddQuad(r0 + 1, r0 + 2, r1 + 2, r1 + 1);
            AddQuad(r1, r1 + 1, r0 + 1, r0);
            AddQuad(r1 + 1, r1 + 2, r0 + 2, r0 + 1);
        }
    }

    /// <summary>Adds a festive sagging bunting line with sculpted triangular flags animated by GPU vertex wind.</summary>
    public void AddBuntingLine(
        Vector3 a,
        Vector3 b,
        float sag,
        int flagCount,
        ReadOnlySpan<Color> palette,
        Color ropeColor,
        float basePhase)
    {
        var steps = Math.Max(2, flagCount + 1);
        var prev = a;
        for (var i = 1; i <= steps; i++)
        {
            var t = i / (float)steps;
            var pt = Vector3.Lerp(a, b, t) - new Vector3(0f, MathF.Sin(t * MathF.PI) * sag, 0f);
            var windMid = MathF.Sin(t * MathF.PI) * 0.35f;
            AddSmoothCylinder(prev, pt, 0.018f, 0.018f, 5, ropeColor, ropeColor, false, false, windMid, windMid, basePhase);

            if (i <= flagCount)
            {
                var span = Vector3.Normalize(b - a);
                var pLeft = pt - (span * 0.095f);
                var pRight = pt + (span * 0.095f);
                var pTip = pt - new Vector3(0f, 0.22f, 0f);
                var col = palette[(i - 1) % palette.Length];
                var ph = basePhase + (i * 0.17f);

                // Double-sided pennant with stronger wind flutter on lower hanging tip!
                AddFlatTriangle(pLeft, pRight, pTip, col.Lighten(0.08f), col.Lighten(0.08f), col.Darken(0.06f), 0.15f, 0.15f, 0.85f, ph);
                AddFlatTriangle(pRight, pLeft, pTip, col.Lighten(0.08f), col.Lighten(0.08f), col.Darken(0.06f), 0.15f, 0.15f, 0.85f, ph);
            }

            prev = pt;
        }
    }

    /// <summary>Adds a sculpted barrel-vault arched lid (used on <c>TreasureChest3D</c>) around local origin (hinge at z=0).</summary>
    public void AddBarrelArch(
        Vector3 center,
        float width,
        float depth,
        float archHeight,
        int arcSegments,
        Color woodTop,
        Color woodSide,
        Color innerColor)
    {
        var segs = Math.Clamp(arcSegments, 6, 20);
        var halfW = width * 0.5f;
        var halfD = depth * 0.5f;

        // Extrude semi-elliptical arch along X from -halfW to +halfW
        var startIdx = _vertices.Count;
        for (var i = 0; i <= segs; i++)
        {
            var t = i / (float)segs;
            var theta = t * MathF.PI; // 0 (+Z front) -> PI (-Z back)
            var z = MathF.Cos(theta) * halfD;
            var y = MathF.Sin(theta) * archHeight;
            var n = Vector3.Normalize(new Vector3(0f, MathF.Sin(theta) / MathF.Max(0.1f, archHeight), MathF.Cos(theta) / MathF.Max(0.1f, halfD)));
            var shade = MathF.Sin(theta);
            var col = Theme.Lerp(woodSide, woodTop, shade);

            AddVertex(center + new Vector3(-halfW, y, z), n, col);
            AddVertex(center + new Vector3(halfW, y, z), n, col);
        }

        for (var i = 0; i < segs; i++)
        {
            var i0 = startIdx + (i * 2);
            var i1 = i0 + 1;
            var i2 = i0 + 2;
            var i3 = i0 + 3;
            AddQuad(i0, i1, i3, i2);
        }

        // Left (-X) & Right (+X) semicircular wood end caps
        var leftCenter = AddVertex(center + new Vector3(-halfW, 0.02f, 0f), -Vector3.UnitX, woodSide);
        var rightCenter = AddVertex(center + new Vector3(halfW, 0.02f, 0f), Vector3.UnitX, woodSide);
        var leftRing = _vertices.Count;
        for (var i = 0; i <= segs; i++)
        {
            var theta = (i / (float)segs) * MathF.PI;
            var z = MathF.Cos(theta) * halfD;
            var y = MathF.Sin(theta) * archHeight;
            AddVertex(center + new Vector3(-halfW, y, z), -Vector3.UnitX, woodSide.Darken(0.05f));
        }

        var rightRing = _vertices.Count;
        for (var i = 0; i <= segs; i++)
        {
            var theta = (i / (float)segs) * MathF.PI;
            var z = MathF.Cos(theta) * halfD;
            var y = MathF.Sin(theta) * archHeight;
            AddVertex(center + new Vector3(halfW, y, z), Vector3.UnitX, woodSide.Lighten(0.04f));
        }

        for (var i = 0; i < segs; i++)
        {
            AddTriangle(leftCenter, leftRing + i + 1, leftRing + i);
            AddTriangle(rightCenter, rightRing + i, rightRing + i + 1);
        }

        // Bottom inner dark oak underside closing the arch cleanly when lid opens!
        AddFaceQuad(
            center + new Vector3(-halfW, 0f, halfD),
            center + new Vector3(-halfW, 0f, -halfD),
            center + new Vector3(halfW, 0f, -halfD),
            center + new Vector3(halfW, 0f, halfD),
            -Vector3.UnitY,
            innerColor,
            0f,
            0f);
    }

    /// <summary>Adds a sparkling 8-facet octahedral gemstone (for <c>TreasureChest3D</c> coins &amp; jewels).</summary>
    public void AddGemOctahedron(Vector3 center, float radiusX, float radiusY, float radiusZ, Color topColor, Color bottomColor)
    {
        var top = center + new Vector3(0f, radiusY, 0f);
        var bot = center - new Vector3(0f, radiusY, 0f);
        var p0 = center + new Vector3(radiusX, 0f, 0f);
        var p1 = center + new Vector3(0f, 0f, radiusZ);
        var p2 = center + new Vector3(-radiusX, 0f, 0f);
        var p3 = center + new Vector3(0f, 0f, -radiusZ);

        var cBright = topColor.Lighten(0.18f);
        AddFlatTriangle(top, p1, p0, cBright, topColor, topColor);
        AddFlatTriangle(top, p2, p1, cBright, topColor, topColor);
        AddFlatTriangle(top, p3, p2, cBright, topColor, topColor);
        AddFlatTriangle(top, p0, p3, cBright, topColor, topColor);

        AddFlatTriangle(bot, p0, p1, bottomColor, topColor, topColor);
        AddFlatTriangle(bot, p1, p2, bottomColor, topColor, topColor);
        AddFlatTriangle(bot, p2, p3, bottomColor, topColor, topColor);
        AddFlatTriangle(bot, p3, p0, bottomColor, topColor, topColor);
    }

    /// <summary>Builds a subdivided Gerstner Ocean plane scaled cleanly by graphics quality tier.</summary>
    public void AddOceanGrid(Vector3 center, float width, float depth, int segsX, int segsZ)
    {
        var sx = Math.Clamp(segsX, 8, 96);
        var sz = Math.Clamp(segsZ, 6, 72);
        var startIdx = _vertices.Count;
        var halfW = width * 0.5f;
        var halfD = depth * 0.5f;

        for (var iz = 0; iz <= sz; iz++)
        {
            var vz = iz / (float)sz;
            var z = center.Z + ((vz - 0.5f) * depth);
            for (var ix = 0; ix <= sx; ix++)
            {
                var ux = ix / (float)sx;
                var x = center.X + ((ux - 0.5f) * width);
                // Store normalized grid UV in U/V so shader can smoothly feather far horizon edges!
                var pos = new Vector3(x, center.Y, z);
                AddVertex(pos, Vector3.UnitY, Color.White, ux, vz);
            }
        }

        var stride = sx + 1;
        for (var iz = 0; iz < sz; iz++)
        {
            for (var ix = 0; ix < sx; ix++)
            {
                var a = startIdx + (iz * stride) + ix;
                var b = a + stride;
                var c = b + 1;
                var d = a + 1;
                // Winding facing +Y upward
                AddTriangle(a, b, d);
                AddTriangle(d, b, c);
            }
        }

        _ = halfW;
        _ = halfD;
    }

    /// <summary>
    /// Unpacks the <see cref="CompactVertex16"/> buffer into a safe managed Raylib <see cref="Mesh"/>,
    /// uploads it to GPU VRAM, and returns telemetry + bounds. Zero <c>unsafe</c> code!
    /// </summary>
    public BuiltSculptedMesh BuildMesh(bool dynamic = false)
    {
        var vCount = _vertices.Count;
        var tCount = _indices.Count / 3;
        if (vCount < 3 || tCount < 1 || !Raylib.IsWindowReady())
            return default;

        var mesh = new Mesh(vCount, tCount);
        mesh.AllocVertices();
        mesh.AllocNormals();
        mesh.AllocTexCoords();
        mesh.AllocColors();
        mesh.AllocIndices();

        var verts = mesh.VerticesAs<Vector3>();
        var norms = mesh.NormalsAs<Vector3>();
        var uvs = mesh.TexCoordsAs<Vector2>();
        var cols = mesh.ColorsAs<Color>();
        var inds = mesh.IndicesAs<ushort>();

        for (var i = 0; i < vCount; i++)
        {
            var cv = _vertices[i];
            verts[i] = cv.DecodePosition();
            norms[i] = cv.DecodeNormal();
            uvs[i] = cv.DecodeUv();
            cols[i] = new Color(cv.R, cv.G, cv.B, cv.A);
        }

        for (var i = 0; i < tCount * 3; i++)
            inds[i] = _indices[i];

        Raylib.UploadMesh(ref mesh, dynamic);

        // GPU VBO footprint: pos(12) + norm(12) + uv(8) + rgba(4) = 36 B/vert + indices(2 B/idx)
        var gpuBytes = ((long)vCount * 36L) + ((long)tCount * 3L * 2L);
        return new BuiltSculptedMesh
        {
            Mesh = mesh,
            VertexCount = vCount,
            TriangleCount = tCount,
            CompactCpuBytes = vCount * 16,
            GpuVramBytes = gpuBytes,
            BoundsMin = _boundsMin,
            BoundsMax = _boundsMax,
            IsValid = mesh.VaoId > 0,
        };
    }

    private void AddFaceQuad(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 normal, Color col, float wind, float phase)
    {
        var v0 = AddVertex(p0, normal, col, wind, phase);
        var v1 = AddVertex(p1, normal, col, wind, phase);
        var v2 = AddVertex(p2, normal, col, wind, phase);
        var v3 = AddVertex(p3, normal, col, wind, phase);
        AddQuad(v0, v1, v2, v3);
    }

    private static Vector3 SanitizeVec3(Vector3 v) => new(
        float.IsFinite(v.X) ? v.X : 0f,
        float.IsFinite(v.Y) ? v.Y : 0f,
        float.IsFinite(v.Z) ? v.Z : 0f);
}
