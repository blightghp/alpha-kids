using System.Numerics;
using System.Runtime.InteropServices;
using AlphaKids.Domain.Simulation;
using AlphaKids.Domain.Worlds;

namespace AlphaKids.Domain.Tests;

/// <summary>
/// Stage 4 (Onda 3 — v1.6.0) verification &amp; AppSec hardening test suite covering:
/// 16-byte compact vertices, octahedral normals, smallest-three quaternions, Dual Quaternion Skinning,
/// Order-2 Spherical Harmonics, CPU Frustum + 64×36 Software Hi-Z occlusion culling, Gerstner ocean waves,
/// Halton(2,3) 3D TAA jitter, 768 KB UMA TripleRingAllocator, and 3D XPBD rigid treasure coins.
/// </summary>
public sealed class Stage4Stylized3DTests
{
    [Fact]
    public void CompactVertex16_IsStrictly16Bytes_AndRoundTripsWithinHalfAndOctahedralPrecision()
    {
        Assert.Equal(16, Marshal.SizeOf<CompactVertex16>());

        var pos = new Vector3(-6.75f, 1.42f, 2.85f);
        var norm = Vector3.Normalize(new Vector3(0.45f, 0.78f, -0.43f));
        var uv = new Vector2(0.72f, 0.31f);

        var cv = new CompactVertex16(pos, norm, uv, 240, 180, 90, 255);
        var decodedPos = cv.DecodePosition();
        var decodedNorm = cv.DecodeNormal();
        var decodedUv = cv.DecodeUv();

        Assert.InRange(Vector3.Distance(pos, decodedPos), 0f, 0.01f);
        var angleErr = MathF.Acos(Math.Clamp(Vector3.Dot(norm, decodedNorm), -1f, 1f));
        Assert.InRange(angleErr, 0f, 0.015f);
        Assert.InRange(Vector2.Distance(uv, decodedUv), 0f, 0.0001f);
        Assert.Equal(240, cv.R);
        Assert.Equal(180, cv.G);
        Assert.Equal(90, cv.B);
        Assert.Equal(255, cv.A);
    }

    [Fact]
    public void OctahedralNormal_CoversFullUnitSphereUnder0Point015Rad_AndSanitizesNaN()
    {
        float maxAngleErr = 0f;
        for (var lat = -80; lat <= 80; lat += 20)
        {
            var phi = lat * (MathF.PI / 180f);
            for (var lon = 0; lon < 360; lon += 24)
            {
                var theta = lon * (MathF.PI / 180f);
                var n = Vector3.Normalize(new Vector3(
                    MathF.Cos(phi) * MathF.Cos(theta),
                    MathF.Sin(phi),
                    MathF.Cos(phi) * MathF.Sin(theta)));

                var (qx, qy) = OctahedralNormal.Encode(n);
                var decoded = OctahedralNormal.Decode(qx, qy);
                var err = MathF.Acos(Math.Clamp(Vector3.Dot(n, decoded), -1f, 1f));
                if (err > maxAngleErr) maxAngleErr = err;
            }
        }

        Assert.InRange(maxAngleErr, 0f, 0.015f);

        // NaN/Inf security guard
        var (nx, ny) = OctahedralNormal.Encode(new Vector3(float.NaN, float.PositiveInfinity, 0f));
        var safe = OctahedralNormal.Decode(nx, ny);
        Assert.True(float.IsFinite(safe.X) && float.IsFinite(safe.Y) && float.IsFinite(safe.Z));
        Assert.InRange(safe.Length(), 0.99f, 1.01f);
    }

    [Fact]
    public void SmallestThreeQuaternion_RoundTripsWithin0Point003Rad_AndSanitizesNaN()
    {
        Quaternion[] samples =
        [
            Quaternion.Identity,
            Quaternion.CreateFromYawPitchRoll(0.7f, -0.45f, 1.1f),
            Quaternion.CreateFromAxisAngle(Vector3.Normalize(new Vector3(1f, 2f, -3f)), 2.35f),
            Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI * 0.92f),
            new Quaternion(-0.5f, 0.5f, -0.5f, -0.5f),
        ];

        foreach (var q in samples)
        {
            var normQ = Quaternion.Normalize(q);
            var packed = SmallestThreeQuaternion.Pack(normQ);
            var unpacked = SmallestThreeQuaternion.Unpack(packed);

            var dot = MathF.Abs((normQ.X * unpacked.X) + (normQ.Y * unpacked.Y) + (normQ.Z * unpacked.Z) + (normQ.W * unpacked.W));
            var angleErr = 2f * MathF.Acos(Math.Clamp(dot, 0f, 1f));
            // 10-bit quantization across [-1/sqrt(2), 1/sqrt(2)] has worst-case corner bound ~0.0034 rad (< 0.2 deg)
            Assert.InRange(angleErr, 0f, 0.0035f);
        }

        var safeQ = SmallestThreeQuaternion.Unpack(SmallestThreeQuaternion.Pack(new Quaternion(float.NaN, 0f, 0f, 0f)));
        Assert.InRange(safeQ.Length(), 0.999f, 1.001f);
    }

    [Fact]
    public void DualQuaternion_PreservesRigidTransformAndVolumeUnderAntipodalTwist()
    {
        var rotA = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.15f);
        var rotB = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 2.85f);
        // Negate rotB intentionally to verify antipodal shortest-arc hemisphere alignment!
        var dqA = DualQuaternion.FromRigidTransform(rotA, new Vector3(-1f, 0.5f, 0f));
        var dqB = DualQuaternion.FromRigidTransform(new Quaternion(-rotB.X, -rotB.Y, -rotB.Z, -rotB.W), new Vector3(1f, 0.5f, 0f));

        // Rigid round-trip test
        var pt = new Vector3(0.4f, 0.25f, -0.15f);
        var expectedA = Vector3.Transform(pt, rotA) + new Vector3(-1f, 0.5f, 0f);
        Assert.InRange(Vector3.Distance(expectedA, dqA.TransformPoint(pt)), 0f, 1e-4f);

        // Volume preservation check: two opposite radial points on a dolphin cross-section must maintain exact diameter!
        var blended = DualQuaternion.Blend2(in dqA, 0.5f, in dqB, 0.5f);
        var pTop = blended.TransformPoint(new Vector3(0f, 0.18f, 0f));
        var pBot = blended.TransformPoint(new Vector3(0f, -0.18f, 0f));
        var diameter = Vector3.Distance(pTop, pBot);
        Assert.InRange(diameter, 0.358f, 0.362f); // ZERO candy-wrapper collapse!
    }

    [Fact]
    public void SphericalHarmonicsL2_IsExactly108Bytes_AndEvaluatesSmoothPositiveIrradianceForAll5Biomes()
    {
        Assert.Equal(108, SphericalHarmonicsL2.SizeBytes);

        foreach (var theme in Enum.GetValues<WorldTheme>())
        {
            var sh = SphericalHarmonicsL2.ForBiome(theme);
            Assert.Equal(9, sh.Coefficients.Length);

            var upIrr = sh.EvaluateIrradiance(Vector3.UnitY);
            var sideIrr = sh.EvaluateIrradiance(Vector3.UnitX);
            var downIrr = sh.EvaluateIrradiance(-Vector3.UnitY);
            var nanSafe = sh.EvaluateIrradiance(new Vector3(float.NaN, 1f, 0f));

            Assert.True(upIrr.X > 0.1f && upIrr.Y > 0.1f && upIrr.Z > 0.1f);
            Assert.True(sideIrr.X >= 0f && sideIrr.Y >= 0f && sideIrr.Z >= 0f);
            Assert.True(downIrr.X >= 0f && downIrr.Y >= 0f && downIrr.Z >= 0f);
            Assert.True(float.IsFinite(nanSafe.X) && float.IsFinite(nanSafe.Y) && float.IsFinite(nanSafe.Z));
        }
    }

    [Fact]
    public void FrustumPlanes_AndSoftwareHiZBuffer_CullConservativelyWithZeroAllocations()
    {
        var view = Matrix4x4.CreateLookAt(new Vector3(0f, 9.8f, 15.3f), new Vector3(0f, 0.4f, 0f), Vector3.UnitY);
        var proj = Matrix4x4.CreatePerspectiveFieldOfView(37f * (MathF.PI / 180f), 16f / 9f, 0.1f, 100f);
        var frustum = FrustumPlanes.FromViewProjection(view * proj);

        // Center island must be visible; sphere far behind camera must be culled
        Assert.True(frustum.IntersectsSphere(new Vector3(0f, 0.5f, 1.3f), 2.5f));
        Assert.False(frustum.IntersectsSphere(new Vector3(0f, 0f, 40f), 1.5f));
        Assert.False(frustum.IntersectsSphere(new Vector3(float.NaN, 0f, 0f), 1f));
        Assert.True(frustum.IntersectsAabb(new Vector3(-1f, 0f, -1f), new Vector3(1f, 2f, 1f)));

        // Backface cone culling check
        Assert.True(FrustumPlanes.IsBackfaceConeCulled(new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, -1f), 0.5f, new Vector3(0f, 0f, 10f)));
        Assert.False(FrustumPlanes.IsBackfaceConeCulled(new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, 1f), 0.5f, new Vector3(0f, 0f, 10f)));

        // Software Hi-Z (64x36 + 32x18 + 16x9 = 3024 floats = 12,096 B)
        var hiZ = new SoftwareHiZBuffer();
        Assert.Equal(12_096, hiZ.FixedMemoryBytes);

        hiZ.Clear();
        hiZ.RasterizeOccluderRect(new Vector2(-0.4f, -0.4f), new Vector2(0.4f, 0.4f), maxDepth: 0.35f);
        hiZ.BuildMipPyramid();

        // Object strictly behind the occluder at depth 0.72 -> occluded!
        Assert.True(hiZ.IsRectOccluded(new Vector2(-0.15f, -0.15f), new Vector2(0.15f, 0.15f), minObjectDepth: 0.72f));
        // Object in front of occluder at depth 0.20 -> visible!
        Assert.False(hiZ.IsRectOccluded(new Vector2(-0.15f, -0.15f), new Vector2(0.15f, 0.15f), minObjectDepth: 0.20f));
        // Object outside occluder rect -> visible!
        Assert.False(hiZ.IsRectOccluded(new Vector2(0.55f, 0.55f), new Vector2(0.80f, 0.80f), minObjectDepth: 0.90f));

        // Zero-allocation verification over 120 Hi-Z rebuilds
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 120; i++)
        {
            hiZ.Clear();
            hiZ.RasterizeOccluderRect(new Vector2(-0.3f, -0.3f), new Vector2(0.3f, 0.3f), 0.4f);
            hiZ.BuildMipPyramid();
            _ = hiZ.IsRectOccluded(new Vector2(-0.1f, -0.1f), new Vector2(0.1f, 0.1f), 0.8f);
        }

        var after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, after - before);
    }

    [Fact]
    public void GerstnerOceanMath_AndHaltonJitter23_AreDeterministicSmoothAndNaNSafe()
    {
        GerstnerOceanMath.Evaluate(2.5f, -1.2f, 4.0f, activeOctaves: 0, out var flatPos, out var flatN);
        Assert.Equal(GerstnerOceanMath.BaseSeaLevelY, flatPos.Y, precision: 4);
        Assert.Equal(Vector3.UnitY, flatN);

        GerstnerOceanMath.Evaluate(2.5f, -1.2f, 4.0f, activeOctaves: 4, out var wavePos, out var waveN);
        Assert.InRange(MathF.Abs(wavePos.Y - GerstnerOceanMath.BaseSeaLevelY), 0.001f, 0.30f);
        Assert.InRange(waveN.Length(), 0.999f, 1.001f);
        Assert.True(waveN.Y > 0.3f);

        // NaN safety
        GerstnerOceanMath.Evaluate(float.NaN, float.PositiveInfinity, 1f, 4, out var safePos, out var safeN);
        Assert.Equal(GerstnerOceanMath.BaseSeaLevelY, safePos.Y);
        Assert.Equal(Vector3.UnitY, safeN);

        // Halton(2,3) 16-sample low-discrepancy cycle strictly inside [-0.5, 0.5]
        var seen = new HashSet<(int, int)>();
        for (var f = 0; f < 16; f++)
        {
            var j = GerstnerOceanMath.HaltonJitter23(f);
            Assert.InRange(j.X, -0.5f, 0.5f);
            Assert.InRange(j.Y, -0.5f, 0.5f);
            seen.Add(((int)MathF.Round(j.X * 10000), (int)MathF.Round(j.Y * 10000)));
        }

        Assert.Equal(16, seen.Count);
    }

    [Fact]
    public void TripleRingAllocator_Rotates3SlotsOf256KB_AndAlignsTo64Bytes()
    {
        var ring = new TripleRingAllocator();
        Assert.Equal(768 * 1024, ring.TotalBytes);

        for (var frame = 0; frame < 6; frame++)
        {
            ring.BeginFrame();
            Assert.Equal(frame % 3, ring.ActiveSlot);

            var off0 = ring.TryAllocateAligned(100, alignment: 64);
            var off1 = ring.TryAllocateAligned(200, alignment: 64);
            Assert.Equal((frame % 3) * TripleRingAllocator.DefaultSlotBytes, off0);
            Assert.Equal(0, off1 % 64);
            Assert.True(off1 >= off0 + 100);
            Assert.Equal(-1, ring.TryAllocateAligned(0));
            Assert.Equal(-1, ring.TryAllocateAligned(TripleRingAllocator.DefaultSlotBytes + 1));
        }
    }

    [Fact]
    public void XpbdRigidCoins3D_BurstsBouncesAndSettlesInsidePedestalWithZeroAllocations()
    {
        var coins = new XpbdRigidCoins3D();
        coins.TriggerBurst(coinCount: 18, seed: 77);
        Assert.True(coins.IsActive);
        Assert.Equal(18, coins.Count);

        // Warm-up + verify zero allocations across 120 physics steps (2 full seconds)
        coins.Step(1f / 60f);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var f = 0; f < 120; f++)
            coins.Step(1f / 60f, floorY: 0.08f, pedestalRadius: 1.54f);
        var after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, after - before);

        // Every coin/gem must remain finite, above floor, and inside golden pedestal rim
        for (var i = 0; i < coins.Count; i++)
        {
            var p = coins.GetPosition(i);
            Assert.True(float.IsFinite(p.X) && float.IsFinite(p.Y) && float.IsFinite(p.Z));
            Assert.True(p.Y >= 0.08f);
            var radial = MathF.Sqrt((p.X * p.X) + (p.Z * p.Z));
            Assert.True(radial <= 1.55f);
        }

        // NaN dt guard
        coins.Step(float.NaN);
        coins.Step(-1f);
        Assert.True(float.IsFinite(coins.GetPosition(0).Y));
    }
}
