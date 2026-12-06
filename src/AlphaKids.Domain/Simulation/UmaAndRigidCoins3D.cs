using System.Numerics;

namespace AlphaKids.Domain.Simulation;

/// <summary>
/// Deterministic 3-frame UMA Persistent Ring Buffer Allocator (<c>3 × 256 KB = 768 KB</c> total;
/// ADR-0009 / Pillar 1.3). Eliminates CPU↔iGPU stalls by rotating write regions across 3 frames with 0 B/frame GC.
/// </summary>
public sealed class TripleRingAllocator
{
    public const int SlotCount = 3;
    public const int DefaultSlotBytes = 256 * 1024; // 256 KB per frame -> 768 KB total UMA budget

    private readonly int _slotBytes;
    private int _activeSlot;
    private int _slotCursor;
    private long _totalFrames;

    public TripleRingAllocator(int slotBytes = DefaultSlotBytes)
    {
        _slotBytes = Math.Clamp(slotBytes, 4096, 2 * 1024 * 1024);
    }

    public int TotalBytes => _slotBytes * SlotCount;
    public int SlotBytes => _slotBytes;
    public int ActiveSlot => _activeSlot;
    public int BytesUsedThisFrame => _slotCursor;
    public long FrameNumber => _totalFrames;

    public void BeginFrame()
    {
        _activeSlot = (int)(_totalFrames % SlotCount);
        _slotCursor = 0;
        _totalFrames++;
    }

    /// <summary>Allocates a 64-byte-aligned slice inside the active frame slot. Returns global ring byte offset, or -1 if full.</summary>
    public int TryAllocateAligned(int byteLength, int alignment = 64)
    {
        if (byteLength <= 0) return -1;
        var align = Math.Clamp(alignment, 4, 256);
        var alignedOffset = (_slotCursor + (align - 1)) & ~(align - 1);
        if (alignedOffset + byteLength > _slotBytes)
            return -1;

        _slotCursor = alignedOffset + byteLength;
        return (_activeSlot * _slotBytes) + alignedOffset;
    }
}

/// <summary>
/// Zero-allocation 3D XPBD rigid coin &amp; jewel burst solver for <c>TreasureChest3D</c> (ADR-0010 / Stage 4).
/// Simulates golden coins &amp; sparkling gems bursting out of the chest, bouncing with soft sphere-sphere &amp;
/// pedestal collision, and gently settling into a glittering pile — 0 bytes/frame GC.
/// </summary>
public sealed class XpbdRigidCoins3D
{
    public const int MaxCoins = 24;

    private readonly Vector3[] _pos = new Vector3[MaxCoins];
    private readonly Vector3[] _prev = new Vector3[MaxCoins];
    private readonly Vector3[] _vel = new Vector3[MaxCoins];
    private readonly float[] _radius = new float[MaxCoins];
    private readonly float[] _spin = new float[MaxCoins];
    private readonly byte[] _kind = new byte[MaxCoins]; // 0 = gold coin, 1..4 = gem colors

    public int Count { get; private set; }
    public bool IsActive { get; private set; }

    public Vector3 GetPosition(int index) => _pos[index];
    public float GetRadius(int index) => _radius[index];
    public float GetSpin(int index) => _spin[index];
    public byte GetKind(int index) => _kind[index];

    public void Reset()
    {
        Count = 0;
        IsActive = false;
    }

    /// <summary>Launches a deterministic fountain of golden coins and colorful gems from inside the open chest.</summary>
    public void TriggerBurst(int coinCount = 18, int seed = 77)
    {
        Count = Math.Clamp(coinCount, 4, MaxCoins);
        IsActive = true;
        var rng = new Random(seed);

        for (var i = 0; i < Count; i++)
        {
            var angle = ((float)i / Count) * MathF.PI * 2f + ((float)rng.NextDouble() * 0.45f);
            var radial = 0.08f + ((float)rng.NextDouble() * 0.36f);
            var startPos = new Vector3(MathF.Cos(angle) * radial, 0.92f + ((float)rng.NextDouble() * 0.16f), MathF.Sin(angle) * (radial * 0.7f));
            var speedOut = 0.65f + ((float)rng.NextDouble() * 0.95f);
            var speedUp = 2.65f + ((float)rng.NextDouble() * 1.65f);

            _pos[i] = startPos;
            _prev[i] = startPos;
            _vel[i] = new Vector3(MathF.Cos(angle) * speedOut, speedUp, MathF.Sin(angle) * speedOut);
            _kind[i] = i < Count - 5 ? (byte)0 : (byte)(1 + (i % 4));
            _radius[i] = _kind[i] == 0 ? 0.11f : 0.125f;
            _spin[i] = (float)(rng.NextDouble() * MathF.PI * 2f);
        }
    }

    /// <summary>Advances the 3D rigid-body XPBD coins/gems with 2 sub-steps &amp; sphere-sphere + pedestal constraints. Zero allocations.</summary>
    public void Step(float dt, float floorY = 0.08f, float pedestalRadius = 1.52f)
    {
        if (!IsActive || Count == 0 || !float.IsFinite(dt) || dt <= 0f)
            return;

        var clampedDt = Math.Clamp(dt, 1f / 240f, 1f / 20f);
        const int subSteps = 2;
        var h = clampedDt / subSteps;
        var invH = 1f / h;
        const float gravity = -9.2f;

        for (var s = 0; s < subSteps; s++)
        {
            // 1. Predict under gravity
            for (var i = 0; i < Count; i++)
            {
                _prev[i] = _pos[i];
                _vel[i] = new Vector3(_vel[i].X * 0.992f, _vel[i].Y + (gravity * h), _vel[i].Z * 0.992f);
                _pos[i] += _vel[i] * h;
                _spin[i] += (_vel[i].Length() * 2.2f + 0.4f) * h;
            }

            // 2. Sphere-sphere XPBD non-penetration projection (symmetric 0.5 mass split)
            for (var i = 0; i < Count; i++)
            {
                for (var j = i + 1; j < Count; j++)
                {
                    var diff = _pos[j] - _pos[i];
                    var minDist = _radius[i] + _radius[j];
                    var dSq = diff.LengthSquared();
                    if (dSq >= minDist * minDist || dSq < 1e-8f) continue;

                    var d = MathF.Sqrt(dSq);
                    var corr = (diff / d) * ((minDist - d) * 0.48f);
                    _pos[i] -= corr;
                    _pos[j] += corr;
                }
            }

            // 3. Pedestal surface & rim containment + chest interior ledge bounce & side-wall push
            for (var i = 0; i < Count; i++)
            {
                var p = _pos[i];
                var r = _radius[i];
                var inChestFootprint = MathF.Abs(p.X) < 1.06f && MathF.Abs(p.Z) < 0.68f;
                float minY;
                if (inChestFootprint)
                {
                    if (_prev[i].Y >= 0.86f)
                    {
                        minY = 0.96f + r;
                    }
                    else
                    {
                        // Push coin gently outside oak chest side walls so it never clips into the wood
                        var dx = 1.12f + r - MathF.Abs(p.X);
                        var dz = 0.74f + r - MathF.Abs(p.Z);
                        if (dx < dz)
                            p.X = p.X >= 0f ? 1.12f + r : -(1.12f + r);
                        else
                            p.Z = p.Z >= 0f ? 0.74f + r : -(0.74f + r);
                        minY = floorY + r;
                    }
                }
                else
                {
                    minY = floorY + r;
                }

                var bouncedFloor = false;
                if (p.Y < minY)
                {
                    p.Y = minY;
                    bouncedFloor = true;
                }

                // Keep coins gracefully resting inside the golden pedestal rim
                var radialSq = (p.X * p.X) + (p.Z * p.Z);
                var maxR = MathF.Max(0.4f, pedestalRadius - r);
                if (radialSq > maxR * maxR)
                {
                    var rad = MathF.Sqrt(radialSq);
                    var scale = maxR / rad;
                    p.X *= scale;
                    p.Z *= scale;
                }

                _pos[i] = p;
                var newVel = (p - _prev[i]) * invH;
                if (bouncedFloor)
                {
                    newVel.X *= 0.68f;
                    newVel.Z *= 0.68f;
                    if (newVel.Y < 0f) newVel.Y = -newVel.Y * 0.38f;
                    if (MathF.Abs(newVel.Y) < 0.25f) newVel.Y = 0f;
                }

                _vel[i] = newVel;
            }
        }
    }
}
