using System.Numerics;
using System.Runtime.InteropServices;

namespace AlphaKids.Domain.Simulation;

/// <summary>
/// Octahedral unit-normal compression (<c>S² ↔ int8×2</c>, 2 bytes/normal — Cigolle et al., JCGT 2014;
/// MATH_AND_SYSTEMS_SPEC §5.1, ADR-0010). Cuts 3D normal storage by 83 % (12 B → 2 B) with &lt; 0.015 rad error.
/// </summary>
public static class OctahedralNormal
{
    public static (sbyte X, sbyte Y) Encode(Vector3 normal)
    {
        if (!IsFinite(normal))
            return (0, 0);

        var lenSq = normal.LengthSquared();
        var n = lenSq > 1e-10f ? normal / MathF.Sqrt(lenSq) : Vector3.UnitY;

        var invL1 = 1f / (MathF.Abs(n.X) + MathF.Abs(n.Y) + MathF.Abs(n.Z));
        var px = n.X * invL1;
        var py = n.Y * invL1;

        if (n.Z < 0f)
        {
            var ox = (1f - MathF.Abs(py)) * (px >= 0f ? 1f : -1f);
            var oy = (1f - MathF.Abs(px)) * (py >= 0f ? 1f : -1f);
            px = ox;
            py = oy;
        }

        var qx = (sbyte)Math.Clamp((int)MathF.Round(px * 127f), -127, 127);
        var qy = (sbyte)Math.Clamp((int)MathF.Round(py * 127f), -127, 127);
        return (qx, qy);
    }

    public static Vector3 Decode(sbyte qx, sbyte qy)
    {
        var ex = Math.Clamp(qx / 127f, -1f, 1f);
        var ey = Math.Clamp(qy / 127f, -1f, 1f);
        var nz = 1f - MathF.Abs(ex) - MathF.Abs(ey);

        var nx = ex;
        var ny = ey;
        if (nz < 0f)
        {
            nx = (1f - MathF.Abs(ey)) * (ex >= 0f ? 1f : -1f);
            ny = (1f - MathF.Abs(ex)) * (ey >= 0f ? 1f : -1f);
        }

        var v = new Vector3(nx, ny, nz);
        var lenSq = v.LengthSquared();
        return lenSq > 1e-10f ? v / MathF.Sqrt(lenSq) : Vector3.UnitY;
    }

    private static bool IsFinite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}

/// <summary>
/// Smallest-Three unit quaternion packing into 4 bytes (<c>uint</c>): 2-bit largest-component index +
/// 3 × 10-bit quantized signed components in <c>[-1/√2, 1/√2]</c> (MATH_AND_SYSTEMS_SPEC §5.1).
/// Cuts rotation pose storage by 75 % (16 B → 4 B) with angular error &lt; 0.002 rad.
/// </summary>
public static class SmallestThreeQuaternion
{
    private const float MaxRange = 0.70710678f; // 1 / sqrt(2)
    private const float InvMaxRange = 1.41421356f;
    private const int QuantMax = 511; // 10-bit signed [-511..511] stored with bias +511 in [0..1022]

    public static uint Pack(Quaternion q)
    {
        if (!float.IsFinite(q.X) || !float.IsFinite(q.Y) || !float.IsFinite(q.Z) || !float.IsFinite(q.W))
            q = Quaternion.Identity;

        var lenSq = (q.X * q.X) + (q.Y * q.Y) + (q.Z * q.Z) + (q.W * q.W);
        q = lenSq > 1e-10f ? Quaternion.Normalize(q) : Quaternion.Identity;

        Span<float> c = [q.X, q.Y, q.Z, q.W];
        var largestIdx = 0;
        var largestAbs = MathF.Abs(c[0]);
        for (var i = 1; i < 4; i++)
        {
            var a = MathF.Abs(c[i]);
            if (a > largestAbs)
            {
                largestAbs = a;
                largestIdx = i;
            }
        }

        // Canonicalize sign so dropped component is always non-negative
        var sign = c[largestIdx] < 0f ? -1f : 1f;
        uint packed = (uint)(largestIdx & 3) << 30;
        var shift = 20;
        for (var i = 0; i < 4; i++)
        {
            if (i == largestIdx) continue;
            var val = Math.Clamp((c[i] * sign) * InvMaxRange, -1f, 1f);
            var q10 = (uint)Math.Clamp((int)MathF.Round(val * QuantMax) + QuantMax, 0, 1022);
            packed |= (q10 & 0x3FFu) << shift;
            shift -= 10;
        }

        return packed;
    }

    public static Quaternion Unpack(uint packed)
    {
        var largestIdx = (int)((packed >> 30) & 3u);
        Span<float> c = stackalloc float[4];

        var sumSq = 0f;
        var shift = 20;
        for (var i = 0; i < 4; i++)
        {
            if (i == largestIdx) continue;
            var q10 = (int)((packed >> shift) & 0x3FFu);
            var v = Math.Clamp((q10 - QuantMax) / (float)QuantMax, -1f, 1f) * MaxRange;
            c[i] = v;
            sumSq += v * v;
            shift -= 10;
        }

        c[largestIdx] = MathF.Sqrt(MathF.Max(0f, 1f - sumSq));
        return Quaternion.Normalize(new Quaternion(c[0], c[1], c[2], c[3]));
    }
}

/// <summary>
/// Strictly 16-byte aligned compact 3D vertex (MATH_AND_SYSTEMS_SPEC §5.1, ADR-0010):
/// <c>pos_half3</c> (6 B) + <c>octNormal int8×2</c> (2 B) + <c>uv_unorm16</c> (4 B) + <c>rgba8</c> (4 B) = <b>16 bytes</b>
/// (−66 % vertex bandwidth on 8 GB UMA integrated GPUs vs uncompressed 48 B vertices).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public readonly struct CompactVertex16
{
    public readonly Half PosX;
    public readonly Half PosY;
    public readonly Half PosZ;
    public readonly sbyte OctNx;
    public readonly sbyte OctNy;
    public readonly ushort U;
    public readonly ushort V;
    public readonly byte R;
    public readonly byte G;
    public readonly byte B;
    public readonly byte A;

    public CompactVertex16(Vector3 pos, Vector3 normal, Vector2 uv, byte r, byte g, byte b, byte a = 255)
    {
        var sx = float.IsFinite(pos.X) ? Math.Clamp(pos.X, -65000f, 65000f) : 0f;
        var sy = float.IsFinite(pos.Y) ? Math.Clamp(pos.Y, -65000f, 65000f) : 0f;
        var sz = float.IsFinite(pos.Z) ? Math.Clamp(pos.Z, -65000f, 65000f) : 0f;
        PosX = (Half)sx;
        PosY = (Half)sy;
        PosZ = (Half)sz;

        (OctNx, OctNy) = OctahedralNormal.Encode(normal);
        U = (ushort)Math.Clamp((int)MathF.Round((float.IsFinite(uv.X) ? Math.Clamp(uv.X, 0f, 1f) : 0f) * 65535f), 0, 65535);
        V = (ushort)Math.Clamp((int)MathF.Round((float.IsFinite(uv.Y) ? Math.Clamp(uv.Y, 0f, 1f) : 0f) * 65535f), 0, 65535);
        R = r;
        G = g;
        B = b;
        A = a;
    }

    public Vector3 DecodePosition() => new((float)PosX, (float)PosY, (float)PosZ);
    public Vector3 DecodeNormal() => OctahedralNormal.Decode(OctNx, OctNy);
    public Vector2 DecodeUv() => new(U / 65535f, V / 65535f);
}

/// <summary>
/// Unit Dual Quaternion (<c>Q = q_r + ε q_d</c>, 8 floats/bone — Kavan et al., ACM TOG 2008; ADR-0010 / Pillar 3.4).
/// Eliminates candy-wrapper volume collapse on twisting spines/wings while halving bone uniform bandwidth vs 4×4 matrices.
/// </summary>
public readonly struct DualQuaternion(Quaternion real, Quaternion dual)
{
    public readonly Quaternion Real = real;
    public readonly Quaternion Dual = dual;

    public static DualQuaternion Identity => new(Quaternion.Identity, new Quaternion(0f, 0f, 0f, 0f));

    /// <summary>Creates a unit dual quaternion from a rigid rotation and translation.</summary>
    public static DualQuaternion FromRigidTransform(Quaternion rotation, Vector3 translation)
    {
        var r = rotation.LengthSquared() > 1e-10f ? Quaternion.Normalize(rotation) : Quaternion.Identity;
        var tx = float.IsFinite(translation.X) ? translation.X : 0f;
        var ty = float.IsFinite(translation.Y) ? translation.Y : 0f;
        var tz = float.IsFinite(translation.Z) ? translation.Z : 0f;

        // q_d = 0.5 * (0, t) * q_r
        var tq = new Quaternion(tx, ty, tz, 0f);
        var d = Quaternion.Multiply(tq, r) * 0.5f;
        return new DualQuaternion(r, d);
    }

    /// <summary>Extracts the rigid translation vector <c>t = 2 * q_d * q_r*</c>.</summary>
    public Vector3 ExtractTranslation()
    {
        var conj = Quaternion.Conjugate(Real);
        var tq = Quaternion.Multiply(Dual, conj) * 2f;
        return new Vector3(tq.X, tq.Y, tq.Z);
    }

    /// <summary>Normalizes the dual quaternion cleanly to unit rigid form (<c>||q_r|| = 1, q_r · q_d = 0</c>).</summary>
    public DualQuaternion Normalize()
    {
        var len = Real.Length();
        if (len < 1e-8f)
            return Identity;

        var inv = 1f / len;
        var r = Real * inv;
        var d = Dual * inv;
        // Remove any residual scalar drift along real part so screw axis stays strictly rigid
        var dot = (r.X * d.X) + (r.Y * d.Y) + (r.Z * d.Z) + (r.W * d.W);
        d = new Quaternion(d.X - (r.X * dot), d.Y - (r.Y * dot), d.Z - (r.Z * dot), d.W - (r.W * dot));
        return new DualQuaternion(r, d);
    }

    /// <summary>Transforms a 3D point rigidly without scale shear or candy-wrapper collapse.</summary>
    public Vector3 TransformPoint(Vector3 p)
    {
        var rot = Vector3.Transform(p, Real);
        return rot + ExtractTranslation();
    }

    /// <summary>Transforms a 3D normal by the real rotation quaternion.</summary>
    public Vector3 TransformNormal(Vector3 n) => Vector3.Transform(n, Real);

    /// <summary>
    /// Antipodal-safe 2-bone Dual Quaternion Linear Blend (DLB) with zero heap allocations.
    /// Flips <paramref name="b"/> automatically when <c>dot(a.Real, b.Real) &lt; 0</c> (shortest arc).
    /// </summary>
    public static DualQuaternion Blend2(in DualQuaternion a, float weightA, in DualQuaternion b, float weightB)
    {
        var dot = (a.Real.X * b.Real.X) + (a.Real.Y * b.Real.Y) + (a.Real.Z * b.Real.Z) + (a.Real.W * b.Real.W);
        var wb = dot < 0f ? -weightB : weightB;

        var r = new Quaternion(
            (a.Real.X * weightA) + (b.Real.X * wb),
            (a.Real.Y * weightA) + (b.Real.Y * wb),
            (a.Real.Z * weightA) + (b.Real.Z * wb),
            (a.Real.W * weightA) + (b.Real.W * wb));

        var d = new Quaternion(
            (a.Dual.X * weightA) + (b.Dual.X * wb),
            (a.Dual.Y * weightA) + (b.Dual.Y * wb),
            (a.Dual.Z * weightA) + (b.Dual.Z * wb),
            (a.Dual.W * weightA) + (b.Dual.W * wb));

        return new DualQuaternion(r, d).Normalize();
    }
}
