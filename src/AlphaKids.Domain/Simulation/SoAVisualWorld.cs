using System.Numerics;

namespace AlphaKids.Domain.Simulation;

/// <summary>
/// Data-Oriented Design (DOD) Structure-of-Arrays (SoA) arena for dynamic 2D visual entities
/// (particles, stars, confetti, sparkles, bubbles, fireflies, petals) with zero runtime heap allocations,
/// O(1) swap-and-pop removal, SIMD vectorized integration via <see cref="Vector{T}"/>, and previous-pose
/// storage for smooth fixed-timestep interpolation (ADR-0009 / Pillar 1.1).
/// </summary>
public sealed class SoAVisualWorld
{
    public const int DefaultCapacity = 2048;

    private readonly float[] _posX;
    private readonly float[] _posY;
    private readonly float[] _prevPosX;
    private readonly float[] _prevPosY;
    private readonly float[] _velX;
    private readonly float[] _velY;
    private readonly float[] _gravity;
    private readonly float[] _drag;
    private readonly float[] _size;
    private readonly float[] _rotation;
    private readonly float[] _spin;
    private readonly float[] _life;
    private readonly float[] _maxLife;
    private readonly float[] _phase;
    private readonly uint[] _colorRgba;
    private readonly byte[] _kind;

    public SoAVisualWorld(int capacity = DefaultCapacity)
    {
        Capacity = Math.Clamp(capacity, 64, 16_384);
        // Pad array length to a multiple of SIMD vector width so vectorized passes stay cleanly in bounds.
        var simdWidth = Math.Max(4, Vector<float>.Count);
        var padded = ((Capacity + simdWidth - 1) / simdWidth) * simdWidth;

        _posX = new float[padded];
        _posY = new float[padded];
        _prevPosX = new float[padded];
        _prevPosY = new float[padded];
        _velX = new float[padded];
        _velY = new float[padded];
        _gravity = new float[padded];
        _drag = new float[padded];
        _size = new float[padded];
        _rotation = new float[padded];
        _spin = new float[padded];
        _life = new float[padded];
        _maxLife = new float[padded];
        _phase = new float[padded];
        _colorRgba = new uint[padded];
        _kind = new byte[padded];
    }

    public int Capacity { get; }
    public int Count { get; private set; }

    public ReadOnlySpan<float> PosX => _posX.AsSpan(0, Count);
    public ReadOnlySpan<float> PosY => _posY.AsSpan(0, Count);
    public ReadOnlySpan<float> PrevPosX => _prevPosX.AsSpan(0, Count);
    public ReadOnlySpan<float> PrevPosY => _prevPosY.AsSpan(0, Count);
    public ReadOnlySpan<float> Size => _size.AsSpan(0, Count);
    public ReadOnlySpan<float> Rotation => _rotation.AsSpan(0, Count);
    public ReadOnlySpan<float> Life => _life.AsSpan(0, Count);
    public ReadOnlySpan<float> MaxLife => _maxLife.AsSpan(0, Count);
    public ReadOnlySpan<float> Phase => _phase.AsSpan(0, Count);
    public ReadOnlySpan<uint> ColorRgba => _colorRgba.AsSpan(0, Count);
    public ReadOnlySpan<byte> Kind => _kind.AsSpan(0, Count);

    public void Clear() => Count = 0;

    /// <summary>Packs RGBA8 bytes into a single <see cref="uint"/> (0xRRGGBBAA) for cache-compact SoA storage.</summary>
    public static uint PackRgba(byte r, byte g, byte b, byte a) =>
        ((uint)r << 24) | ((uint)g << 16) | ((uint)b << 8) | a;

    public static void UnpackRgba(uint packed, out byte r, out byte g, out byte b, out byte a)
    {
        r = (byte)(packed >> 24);
        g = (byte)(packed >> 16);
        b = (byte)(packed >> 8);
        a = (byte)packed;
    }

    /// <summary>
    /// Spawns an entity into the pre-allocated dense arena in O(1) with zero heap allocations.
    /// Returns false gracefully if the fixed capacity is reached.
    /// </summary>
    public bool Spawn(
        float x,
        float y,
        float vx,
        float vy,
        float gravity,
        float drag,
        float size,
        float rotation,
        float spin,
        float life,
        uint colorRgba,
        byte kind,
        float phase = 0f)
    {
        if (Count >= Capacity
            || !float.IsFinite(x) || !float.IsFinite(y)
            || !float.IsFinite(vx) || !float.IsFinite(vy)
            || !float.IsFinite(gravity) || !float.IsFinite(drag)
            || !float.IsFinite(size) || !float.IsFinite(rotation)
            || !float.IsFinite(spin) || !float.IsFinite(life)
            || !float.IsFinite(phase) || life <= 0f || size <= 0f)
            return false;

        var i = Count++;
        _posX[i] = x;
        _posY[i] = y;
        _prevPosX[i] = x;
        _prevPosY[i] = y;
        _velX[i] = vx;
        _velY[i] = vy;
        _gravity[i] = gravity;
        _drag[i] = Math.Clamp(drag, 0f, 8f);
        _size[i] = size;
        _rotation[i] = rotation;
        _spin[i] = spin;
        _life[i] = life;
        _maxLife[i] = MathF.Max(0.01f, life);
        _phase[i] = phase;
        _colorRgba[i] = colorRgba;
        _kind[i] = kind;
        return true;
    }

    /// <summary>
    /// Advances all active entities by fixed step <paramref name="dt"/> using SIMD vectorized loops
    /// (<see cref="Vector{T}"/>) and O(1) swap-and-pop compaction. Strictly 0 bytes allocated.
    /// </summary>
    public void StepFixed(float dt)
    {
        var count = Count;
        if (count == 0 || dt <= 0f || !float.IsFinite(dt))
            return;

        // 1. Snapshot previous positions for smooth render interpolation (vectorized memcpy)
        Array.Copy(_posX, 0, _prevPosX, 0, count);
        Array.Copy(_posY, 0, _prevPosY, 0, count);

        // 2. SIMD vectorized integration pass over contiguous SoA lanes
        var width = Vector<float>.Count;
        var vDt = new Vector<float>(dt);
        var vOne = Vector<float>.One;
        var vZero = Vector<float>.Zero;

        var i = 0;
        if (Vector.IsHardwareAccelerated && count >= width)
        {
            var simdLimit = count - (count % width);
            for (; i < simdLimit; i += width)
            {
                var px = new Vector<float>(_posX, i);
                var py = new Vector<float>(_posY, i);
                var vx = new Vector<float>(_velX, i);
                var vy = new Vector<float>(_velY, i);
                var grav = new Vector<float>(_gravity, i);
                var drag = new Vector<float>(_drag, i);
                var rot = new Vector<float>(_rotation, i);
                var spin = new Vector<float>(_spin, i);
                var life = new Vector<float>(_life, i);

                var damp = Vector.Max(vZero, vOne - (drag * vDt));
                vy += grav * vDt;
                vx *= damp;
                vy *= damp;
                px += vx * vDt;
                py += vy * vDt;
                rot += spin * vDt;
                life -= vDt;

                px.CopyTo(_posX, i);
                py.CopyTo(_posY, i);
                vx.CopyTo(_velX, i);
                vy.CopyTo(_velY, i);
                rot.CopyTo(_rotation, i);
                life.CopyTo(_life, i);
            }
        }

        // Scalar tail for remaining < Vector<float>.Count elements
        for (; i < count; i++)
        {
            var damp = MathF.Max(0f, 1f - (_drag[i] * dt));
            _velY[i] += _gravity[i] * dt;
            _velX[i] *= damp;
            _velY[i] *= damp;
            _posX[i] += _velX[i] * dt;
            _posY[i] += _velY[i] * dt;
            _rotation[i] += _spin[i] * dt;
            _life[i] -= dt;
        }

        // 3. O(1) swap-and-pop compaction removing expired entities without shifting arrays
        var alive = count;
        var idx = 0;
        while (idx < alive)
        {
            if (_life[idx] > 0f)
            {
                idx++;
                continue;
            }

            alive--;
            if (idx != alive)
                CopySlot(alive, idx);
        }

        Count = alive;
    }

    /// <summary>Returns the visually interpolated position between previous and current fixed step.</summary>
    public Vector2 GetInterpolatedPosition(int index, float alpha)
    {
        if ((uint)index >= (uint)Count)
            throw new ArgumentOutOfRangeException(nameof(index), index, $"Index must be in [0, {Count}).");

        var t = float.IsFinite(alpha) ? Math.Clamp(alpha, 0f, 1f) : 1f;
        var x = _prevPosX[index] + ((_posX[index] - _prevPosX[index]) * t);
        var y = _prevPosY[index] + ((_posY[index] - _prevPosY[index]) * t);
        return new Vector2(x, y);
    }

    /// <summary>Estimates fixed RAM footprint of this SoA arena in bytes.</summary>
    public int FixedMemoryBytes =>
        _posX.Length * ((14 * sizeof(float)) + sizeof(uint) + sizeof(byte));

    private void CopySlot(int from, int to)
    {
        _posX[to] = _posX[from];
        _posY[to] = _posY[from];
        _prevPosX[to] = _prevPosX[from];
        _prevPosY[to] = _prevPosY[from];
        _velX[to] = _velX[from];
        _velY[to] = _velY[from];
        _gravity[to] = _gravity[from];
        _drag[to] = _drag[from];
        _size[to] = _size[from];
        _rotation[to] = _rotation[from];
        _spin[to] = _spin[from];
        _life[to] = _life[from];
        _maxLife[to] = _maxLife[from];
        _phase[to] = _phase[from];
        _colorRgba[to] = _colorRgba[from];
        _kind[to] = _kind[from];
    }
}
