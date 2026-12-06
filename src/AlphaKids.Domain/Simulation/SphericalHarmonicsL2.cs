using System.Numerics;
using AlphaKids.Domain.Worlds;

namespace AlphaKids.Domain.Simulation;

/// <summary>
/// Order-2 (L2) Spherical Harmonics diffuse irradiance probe (<c>9 × RGB = 108 bytes / island</c>;
/// Ramamoorthi &amp; Hanrahan, SIGGRAPH 2001; MATH_AND_SYSTEMS_SPEC §5.2, ADR-0010).
/// Captures tropical sky dome, golden sunlight, and colored water/bonfire/firefly ground bounce in ~12 FMAs.
/// </summary>
public sealed class SphericalHarmonicsL2
{
    public const int CoefficientCount = 9;
    public const int SizeBytes = CoefficientCount * 3 * sizeof(float); // 108 bytes!

    private readonly Vector3[] _c = new Vector3[CoefficientCount];

    public SphericalHarmonicsL2(ReadOnlySpan<Vector3> coefficients)
    {
        if (coefficients.Length != CoefficientCount)
            throw new ArgumentOutOfRangeException(nameof(coefficients), $"Expected exactly {CoefficientCount} L2 SH coefficients.");

        for (var i = 0; i < CoefficientCount; i++)
            _c[i] = Sanitize(coefficients[i]);
    }

    public ReadOnlySpan<Vector3> Coefficients => _c;

    /// <summary>Evaluates smooth indirect diffuse irradiance <c>E_SH(N)</c> for unit normal <paramref name="normal"/> in O(1).</summary>
    public Vector3 EvaluateIrradiance(Vector3 normal)
    {
        if (!float.IsFinite(normal.X) || !float.IsFinite(normal.Y) || !float.IsFinite(normal.Z))
            return _c[0];

        var lenSq = normal.LengthSquared();
        var n = lenSq > 1e-10f ? normal / MathF.Sqrt(lenSq) : Vector3.UnitY;

        var e = _c[0]
            + (_c[1] * n.Y)
            + (_c[2] * n.Z)
            + (_c[3] * n.X)
            + (_c[4] * (n.X * n.Y))
            + (_c[5] * (n.Y * n.Z))
            + (_c[6] * ((3f * n.Z * n.Z) - 1f))
            + (_c[7] * (n.X * n.Z))
            + (_c[8] * ((n.X * n.X) - (n.Y * n.Y)));

        return Vector3.Max(Vector3.Zero, e);
    }

    /// <summary>
    /// Projects a physical hemisphere sky + warm key sun + colored ground/water/fire bounce into exact L2 SH coefficients
    /// (zero runtime cost — precomputed per Brazilian island).
    /// </summary>
    public static SphericalHarmonicsL2 FromEnvironment(
        Vector3 skyColor,
        Vector3 groundBounceColor,
        Vector3 sunDirection,
        Vector3 sunColor,
        Vector3? accentDir = null,
        Vector3? accentColor = null)
    {
        Span<Vector3> c = stackalloc Vector3[CoefficientCount];

        // Analytical hemisphere + cosine-lobe directional light projection
        var avg = (skyColor + groundBounceColor) * 0.5f;
        var hemi = (skyColor - groundBounceColor) * 0.42f;
        c[0] = avg;
        c[1] = hemi; // Y-axis dipole (sky up vs water/earth bounce down)

        AddDirectionalLight(c, sunDirection, sunColor * 0.48f);
        if (accentDir is { } ad && accentColor is { } ac)
            AddDirectionalLight(c, ad, ac * 0.32f);

        return new SphericalHarmonicsL2(c);
    }

    private static void AddDirectionalLight(Span<Vector3> c, Vector3 dir, Vector3 radiance)
    {
        var d = dir.LengthSquared() > 1e-8f ? Vector3.Normalize(dir) : Vector3.UnitY;
        // Ramamoorthi & Hanrahan irradiance convolution constants (A0=π, A1=2π/3, A2=π/4 folded with Y_lm)
        c[0] += radiance * 0.282095f;
        c[1] += radiance * (0.488603f * d.Y);
        c[2] += radiance * (0.488603f * d.Z);
        c[3] += radiance * (0.488603f * d.X);
        c[4] += radiance * (0.315392f * d.X * d.Y);
        c[5] += radiance * (0.315392f * d.Y * d.Z);
        c[6] += radiance * (0.091046f * ((3f * d.Z * d.Z) - 1f));
        c[7] += radiance * (0.315392f * d.X * d.Z);
        c[8] += radiance * (0.157696f * ((d.X * d.X) - (d.Y * d.Y)));
    }

    /// <summary>Curated L2 SH probe catalog (108 bytes each) for the 5 Brazilian archipelago islands + Treasure Chest.</summary>
    public static SphericalHarmonicsL2 ForBiome(WorldTheme theme) => theme switch
    {
        WorldTheme.Praia => FromEnvironment(
            skyColor: new Vector3(0.68f, 0.88f, 1.00f),
            groundBounceColor: new Vector3(0.55f, 0.80f, 0.78f), // turquoise sea & warm sand bounce
            sunDirection: new Vector3(0.58f, 0.74f, 0.34f),
            sunColor: new Vector3(1.00f, 0.94f, 0.78f)),

        WorldTheme.Floresta => FromEnvironment(
            skyColor: new Vector3(0.58f, 0.86f, 0.72f),
            groundBounceColor: new Vector3(0.32f, 0.56f, 0.34f), // lush emerald canopy bounce
            sunDirection: new Vector3(0.42f, 0.82f, 0.38f),
            sunColor: new Vector3(0.98f, 0.95f, 0.74f)),

        WorldTheme.Arraial => FromEnvironment(
            skyColor: new Vector3(0.76f, 0.68f, 0.88f),
            groundBounceColor: new Vector3(0.86f, 0.54f, 0.32f), // warm bonfire bounce
            sunDirection: new Vector3(0.52f, 0.66f, 0.54f),
            sunColor: new Vector3(1.00f, 0.84f, 0.62f),
            accentDir: new Vector3(0f, -0.35f, 0.94f),
            accentColor: new Vector3(1.00f, 0.62f, 0.24f)),

        WorldTheme.Rio => FromEnvironment(
            skyColor: new Vector3(0.88f, 0.72f, 0.86f),
            groundBounceColor: new Vector3(0.52f, 0.74f, 0.80f), // sunset rose-gold & river reflection bounce
            sunDirection: new Vector3(0.66f, 0.58f, 0.48f),
            sunColor: new Vector3(1.00f, 0.86f, 0.72f)),

        WorldTheme.Folclore => FromEnvironment(
            skyColor: new Vector3(0.38f, 0.48f, 0.78f),
            groundBounceColor: new Vector3(0.34f, 0.46f, 0.42f), // cool moonlight + warm firefly bounce
            sunDirection: new Vector3(0.48f, 0.78f, 0.40f),
            sunColor: new Vector3(0.74f, 0.84f, 1.00f),
            accentDir: new Vector3(-0.3f, 0.25f, 0.92f),
            accentColor: new Vector3(0.95f, 0.92f, 0.48f)),

        _ => ForBiome(WorldTheme.Praia),
    };

    private static Vector3 Sanitize(Vector3 v) => new(
        float.IsFinite(v.X) ? v.X : 0f,
        float.IsFinite(v.Y) ? v.Y : 0f,
        float.IsFinite(v.Z) ? v.Z : 0f);
}
