using System.Numerics;

namespace AlphaKids.Domain.Simulation;

/// <summary>
/// Coarse 2D Continuum Flow Field (<c>32×18 = 576</c> cells ≈ 4.6 KB fixed RAM, zero runtime allocations)
/// based on Treuille, Cooper &amp; Popović (ACM SIGGRAPH 2006; ADR-0010 / Pillar 4.2).
/// <para>
/// Reading cards, word displays, and text panels are registered as high-cost exclusion zones so living ambient
/// fauna (butterflies, fireflies, petals, dragonflies) steer smoothly <b>around</b> reading targets in <c>O(1)</c>,
/// keeping every Brazilian scene vibrantly alive without ever obstructing dyslexic reading clarity!
/// </para>
/// </summary>
public sealed class FlowField2D
{
    public const int GridWidth = 32;
    public const int GridHeight = 18;
    public const int CellCount = GridWidth * GridHeight;

    private readonly float _worldWidth;
    private readonly float _worldHeight;
    private readonly float _cellW;
    private readonly float _cellH;

    private readonly byte[] _cost = new byte[CellCount];
    private readonly float[] _potential = new float[CellCount];
    private readonly float[] _dirX = new float[CellCount];
    private readonly float[] _dirY = new float[CellCount];
    private readonly int[] _queue = new int[CellCount * 2];

    public FlowField2D(float worldWidth = 1280f, float worldHeight = 720f)
    {
        _worldWidth = float.IsFinite(worldWidth) ? Math.Clamp(worldWidth, 32f, 16384f) : 1280f;
        _worldHeight = float.IsFinite(worldHeight) ? Math.Clamp(worldHeight, 32f, 16384f) : 720f;
        _cellW = _worldWidth / GridWidth;
        _cellH = _worldHeight / GridHeight;
        ResetCostField();
    }

    public int FixedMemoryBytes =>
        _cost.Length + ((_potential.Length + _dirX.Length + _dirY.Length) * sizeof(float)) + (_queue.Length * sizeof(int));

    /// <summary>Clears all obstacle zones back to calm open airspace (cost = 1).</summary>
    public void ResetCostField()
    {
        Array.Fill(_cost, (byte)1);
    }

    /// <summary>
    /// Marks a rectangular screen zone (e.g., reading card, instruction banner, text panel) as a high-cost
    /// dyslexia-safe reading zone so ambient fauna smoothly deflect around it.
    /// </summary>
    public void AddExclusionRect(float x, float y, float width, float height, byte cost = 255)
    {
        if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(width) || !float.IsFinite(height) || width <= 0f || height <= 0f)
            return;

        var minCx = Math.Clamp((int)MathF.Floor(x / _cellW), 0, GridWidth - 1);
        var maxCx = Math.Clamp((int)MathF.Floor((x + width) / _cellW), 0, GridWidth - 1);
        var minCy = Math.Clamp((int)MathF.Floor(y / _cellH), 0, GridHeight - 1);
        var maxCy = Math.Clamp((int)MathF.Floor((y + height) / _cellH), 0, GridHeight - 1);

        for (var cy = minCy; cy <= maxCy; cy++)
        {
            var row = cy * GridWidth;
            for (var cx = minCx; cx <= maxCx; cx++)
            {
                if (cost > _cost[row + cx])
                    _cost[row + cx] = cost;
            }
        }
    }

    /// <summary>
    /// Recomputes the scalar potential <c>Φ(x,y)</c> and normalized gradient flow <c>-∇Φ / ||∇Φ||</c>
    /// around all registered reading-zone obstacles toward a gentle drift target (or outer calm ring).
    /// Zero heap allocations.
    /// </summary>
    public void Rebuild(Vector2 driftTarget, Vector2 ambientBreeze)
    {
        Array.Fill(_potential, 1e6f);

        // Seed potential at driftTarget cell (or calm screen perimeter if inside an exclusion rect)
        var tx = Math.Clamp((int)MathF.Floor((float.IsFinite(driftTarget.X) ? driftTarget.X : 640f) / _cellW), 0, GridWidth - 1);
        var ty = Math.Clamp((int)MathF.Floor((float.IsFinite(driftTarget.Y) ? driftTarget.Y : 360f) / _cellH), 0, GridHeight - 1);
        var seedIdx = (ty * GridWidth) + tx;

        var head = 0;
        var tail = 0;

        if (_cost[seedIdx] < 200)
        {
            _potential[seedIdx] = 0f;
            _queue[tail++] = seedIdx;
        }
        else
        {
            // Seed calm outer border cells so fauna always flows smoothly around central text zones
            for (var cx = 0; cx < GridWidth; cx++)
            {
                EnqueueBorder(cx, 0, ref tail);
                EnqueueBorder(cx, GridHeight - 1, ref tail);
            }

            for (var cy = 1; cy < GridHeight - 1; cy++)
            {
                EnqueueBorder(0, cy, ref tail);
                EnqueueBorder(GridWidth - 1, cy, ref tail);
            }
        }

        // Fixed-buffer Dijkstra-style wave relaxation (4-neighborhood)
        ReadOnlySpan<int> ox = [-1, 1, 0, 0];
        ReadOnlySpan<int> oy = [0, 0, -1, 1];

        while (head != tail)
        {
            var idx = _queue[head];
            head = (head + 1) % _queue.Length;

            var cx = idx % GridWidth;
            var cy = idx / GridWidth;
            var basePot = _potential[idx];

            for (var k = 0; k < 4; k++)
            {
                var nx = cx + ox[k];
                var ny = cy + oy[k];
                if ((uint)nx >= GridWidth || (uint)ny >= GridHeight) continue;

                var nIdx = (ny * GridWidth) + nx;
                var cellCost = _cost[nIdx] >= 250 ? 60f : _cost[nIdx];
                var cand = basePot + cellCost;
                if (cand + 1e-3f < _potential[nIdx])
                {
                    _potential[nIdx] = cand;
                    var nextTail = (tail + 1) % _queue.Length;
                    if (nextTail != head)
                    {
                        _queue[tail] = nIdx;
                        tail = nextTail;
                    }
                }
            }
        }

        // Extract normalized gradient v = -∇Φ / ||∇Φ|| blended with gentle ambient breeze
        var bx = float.IsFinite(ambientBreeze.X) ? ambientBreeze.X : 0.35f;
        var by = float.IsFinite(ambientBreeze.Y) ? ambientBreeze.Y : 0f;

        for (var cy = 0; cy < GridHeight; cy++)
        {
            for (var cx = 0; cx < GridWidth; cx++)
            {
                var idx = (cy * GridWidth) + cx;
                var left = _potential[(cy * GridWidth) + Math.Max(0, cx - 1)];
                var right = _potential[(cy * GridWidth) + Math.Min(GridWidth - 1, cx + 1)];
                var up = _potential[(Math.Max(0, cy - 1) * GridWidth) + cx];
                var down = _potential[(Math.Min(GridHeight - 1, cy + 1) * GridWidth) + cx];

                // Negative gradient pushes strictly down-potential (out of high-cost reading zones!)
                var gx = left - right;
                var gy = up - down;

                if (_cost[idx] < 200)
                {
                    gx += bx;
                    gy += by;
                }

                var len = MathF.Sqrt((gx * gx) + (gy * gy));
                if (len > 1e-5f)
                {
                    _dirX[idx] = gx / len;
                    _dirY[idx] = gy / len;
                }
                else
                {
                    _dirX[idx] = 1f;
                    _dirY[idx] = 0f;
                }
            }
        }
    }

    /// <summary>Bilinear <c>O(1)</c> direction lookup for any agent position. Zero allocations.</summary>
    public Vector2 SampleDirection(float x, float y)
    {
        if (!float.IsFinite(x) || !float.IsFinite(y))
            return Vector2.UnitX;

        var gx = Math.Clamp((x / _cellW) - 0.5f, 0f, GridWidth - 1.001f);
        var gy = Math.Clamp((y / _cellH) - 0.5f, 0f, GridHeight - 1.001f);

        var x0 = (int)gx;
        var y0 = (int)gy;
        var x1 = Math.Min(GridWidth - 1, x0 + 1);
        var y1 = Math.Min(GridHeight - 1, y0 + 1);
        var tx = gx - x0;
        var ty = gy - y0;

        var i00 = (y0 * GridWidth) + x0;
        var i10 = (y0 * GridWidth) + x1;
        var i01 = (y1 * GridWidth) + x0;
        var i11 = (y1 * GridWidth) + x1;

        var w00 = (1f - tx) * (1f - ty);
        var w10 = tx * (1f - ty);
        var w01 = (1f - tx) * ty;
        var w11 = tx * ty;

        var vx = (_dirX[i00] * w00) + (_dirX[i10] * w10) + (_dirX[i01] * w01) + (_dirX[i11] * w11);
        var vy = (_dirY[i00] * w00) + (_dirY[i10] * w10) + (_dirY[i01] * w01) + (_dirY[i11] * w11);
        var len = MathF.Sqrt((vx * vx) + (vy * vy));
        return len > 1e-5f ? new Vector2(vx / len, vy / len) : Vector2.UnitX;
    }

    /// <summary>Returns true if the cell at (<paramref name="x"/>, <paramref name="y"/>) lies inside a protected reading zone.</summary>
    public bool IsInsideExclusionZone(float x, float y)
    {
        if (!float.IsFinite(x) || !float.IsFinite(y)) return false;
        var cx = Math.Clamp((int)MathF.Floor(x / _cellW), 0, GridWidth - 1);
        var cy = Math.Clamp((int)MathF.Floor(y / _cellH), 0, GridHeight - 1);
        return _cost[(cy * GridWidth) + cx] >= 200;
    }

    private void EnqueueBorder(int cx, int cy, ref int tail)
    {
        var idx = (cy * GridWidth) + cx;
        if (_cost[idx] >= 200 || _potential[idx] == 0f) return;
        _potential[idx] = 0f;
        _queue[tail] = idx;
        tail = (tail + 1) % _queue.Length;
    }
}

/// <summary>2D Morton Z-order curve encoder (Karras, HPG 2012) for cache-coherent spatial ordering.</summary>
public static class Morton2D
{
    public static uint Encode(ushort x, ushort y) => Part1By1(x) | (Part1By1(y) << 1);

    private static uint Part1By1(uint n)
    {
        n &= 0x0000_FFFFu;
        n = (n ^ (n << 8)) & 0x00FF_00FFu;
        n = (n ^ (n << 4)) & 0x0F0F_0F0Fu;
        n = (n ^ (n << 2)) & 0x3333_3333u;
        n = (n ^ (n << 1)) & 0x5555_5555u;
        return n;
    }
}

/// <summary>
/// Pointer-free fixed-bucket 2D Spatial Hash Grid (Teschner et al., VMV 2003; ADR-0010 / Pillar 4.2).
/// Supports zero-allocation <see cref="Clear"/>, <see cref="Insert"/>, and <see cref="QueryRadius"/> in <c>O(1)</c>
/// average time for letter-tracing checkpoint validation (<c>AreiaMagica</c>) and 2D proximity queries.
/// </summary>
public sealed class SpatialHashGrid2D
{
    public const int BucketCount = 512; // power-of-two bitmask wrap (& 511)
    private const int BucketMask = BucketCount - 1;

    private readonly float _invCellSize;
    private readonly int[] _bucketHead = new int[BucketCount];
    private readonly int[] _nextEntry;
    private readonly int[] _entryItemId;
    private readonly float[] _entryX;
    private readonly float[] _entryY;
    private int _entryCount;

    public SpatialHashGrid2D(float cellSize = 48f, int maxItems = 512)
    {
        var cs = float.IsFinite(cellSize) ? Math.Clamp(cellSize, 4f, 512f) : 48f;
        _invCellSize = 1f / cs;
        MaxItems = Math.Clamp(maxItems, 16, 4096);
        _nextEntry = new int[MaxItems];
        _entryItemId = new int[MaxItems];
        _entryX = new float[MaxItems];
        _entryY = new float[MaxItems];
        Clear();
    }

    public int MaxItems { get; }
    public int Count => _entryCount;

    public void Clear()
    {
        Array.Fill(_bucketHead, -1);
        _entryCount = 0;
    }

    public bool Insert(int itemId, float x, float y)
    {
        if (_entryCount >= MaxItems || !float.IsFinite(x) || !float.IsFinite(y))
            return false;

        var ix = (int)MathF.Floor(x * _invCellSize);
        var iy = (int)MathF.Floor(y * _invCellSize);
        var bucket = HashCell(ix, iy);

        var slot = _entryCount++;
        _entryItemId[slot] = itemId;
        _entryX[slot] = x;
        _entryY[slot] = y;
        _nextEntry[slot] = _bucketHead[bucket];
        _bucketHead[bucket] = slot;
        return true;
    }

    /// <summary>
    /// Writes all item IDs within <paramref name="radius"/> of (<paramref name="x"/>, <paramref name="y"/>)
    /// into caller-provided <paramref name="resultsBuffer"/> with zero heap allocations. Returns match count.
    /// Enforces a hard cell-span cap to prevent CWE-400 CPU DoS and verifies exact cell coordinates to eliminate
    /// duplicate matches across hash bucket collisions.
    /// </summary>
    public int QueryRadius(float x, float y, float radius, Span<int> resultsBuffer)
    {
        const int maxCellsPerAxis = 32;

        if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(radius) || radius < 0f || resultsBuffer.IsEmpty)
            return 0;

        var clampedRadius = MathF.Min(radius, 4096f);
        var rSq = clampedRadius * clampedRadius;

        var minIxF = MathF.Floor((x - clampedRadius) * _invCellSize);
        var maxIxF = MathF.Floor((x + clampedRadius) * _invCellSize);
        var minIyF = MathF.Floor((y - clampedRadius) * _invCellSize);
        var maxIyF = MathF.Floor((y + clampedRadius) * _invCellSize);

        // Guard against extreme coordinate overflow (CWE-190) and excessive cell scans (CWE-400)
        if (MathF.Abs(minIxF) > 1_000_000f || MathF.Abs(maxIxF) > 1_000_000f
            || MathF.Abs(minIyF) > 1_000_000f || MathF.Abs(maxIyF) > 1_000_000f)
            return 0;

        var minIx = (int)minIxF;
        var maxIx = Math.Min((int)maxIxF, minIx + maxCellsPerAxis - 1);
        var minIy = (int)minIyF;
        var maxIy = Math.Min((int)maxIyF, minIy + maxCellsPerAxis - 1);

        var written = 0;
        for (var iy = minIy; iy <= maxIy; iy++)
        {
            for (var ix = minIx; ix <= maxIx; ix++)
            {
                var slot = _bucketHead[HashCell(ix, iy)];
                while (slot >= 0)
                {
                    // Verify exact owning cell so hash collisions across cells never emit duplicate items
                    var entryIx = (int)MathF.Floor(_entryX[slot] * _invCellSize);
                    var entryIy = (int)MathF.Floor(_entryY[slot] * _invCellSize);
                    if (entryIx == ix && entryIy == iy)
                    {
                        var dx = _entryX[slot] - x;
                        var dy = _entryY[slot] - y;
                        if (((dx * dx) + (dy * dy)) <= rSq)
                        {
                            resultsBuffer[written++] = _entryItemId[slot];
                            if (written >= resultsBuffer.Length)
                                return written;
                        }
                    }

                    slot = _nextEntry[slot];
                }
            }
        }

        return written;
    }

    private static int HashCell(int ix, int iy) =>
        ((ix * 73856093) ^ (iy * 19349663)) & BucketMask;
}
