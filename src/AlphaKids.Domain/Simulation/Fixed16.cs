namespace AlphaKids.Domain.Simulation;

/// <summary>
/// Deterministic Q16.16 signed fixed-point number (16 integer bits, 16 fractional bits) backed by <see cref="int"/>.
/// Guarantees bit-exact reproducibility across CPU architectures and compiler optimizations for critical
/// simulation trajectories, pedagogical seeds, and Golden-Frame replay verification (ADR-0009 / Pillar 5.1).
/// </summary>
public readonly struct Fixed16 : IEquatable<Fixed16>, IComparable<Fixed16>
{
    public const int FractionalBits = 16;
    public const int Scale = 1 << FractionalBits; // 65536

    public static readonly Fixed16 Zero = new(0);
    public static readonly Fixed16 One = new(Scale);
    public static readonly Fixed16 Half = new(Scale >> 1);
    public static readonly Fixed16 NegativeOne = new(-Scale);

    /// <summary>Underlying raw Q16.16 integer representation.</summary>
    public int Raw { get; }

    public Fixed16(int raw) => Raw = raw;

    public static Fixed16 FromInt(int value)
    {
        var raw = (long)value << FractionalBits;
        return new Fixed16((int)Math.Clamp(raw, int.MinValue, int.MaxValue));
    }

    public static Fixed16 FromFloat(float value)
    {
        if (!float.IsFinite(value)) return Zero;
        var scaled = Math.Clamp(Math.Round(value * Scale), int.MinValue, int.MaxValue);
        return new Fixed16((int)scaled);
    }

    public static Fixed16 FromRatio(int numerator, int denominator)
    {
        if (denominator == 0) return Zero;
        var raw = ((long)numerator << FractionalBits) / denominator;
        return new Fixed16((int)Math.Clamp(raw, int.MinValue, int.MaxValue));
    }

    public float ToFloat() => Raw / (float)Scale;

    public double ToDouble() => Raw / (double)Scale;

    public int ToIntTruncated() => Raw >> FractionalBits;

    public static Fixed16 Abs(Fixed16 value) =>
        value.Raw == int.MinValue ? new Fixed16(int.MaxValue) : new Fixed16(Math.Abs(value.Raw));

    public static Fixed16 Min(Fixed16 a, Fixed16 b) => a.Raw <= b.Raw ? a : b;

    public static Fixed16 Max(Fixed16 a, Fixed16 b) => a.Raw >= b.Raw ? a : b;

    public static Fixed16 Clamp(Fixed16 value, Fixed16 min, Fixed16 max) =>
        value.Raw < min.Raw ? min : value.Raw > max.Raw ? max : value;

    public static Fixed16 Lerp(Fixed16 a, Fixed16 b, Fixed16 t)
    {
        var clamped = Clamp(t, Zero, One);
        var diff = (long)b.Raw - a.Raw;
        return new Fixed16((int)(a.Raw + ((diff * clamped.Raw) >> FractionalBits)));
    }

    public static Fixed16 operator +(Fixed16 a, Fixed16 b) =>
        new((int)Math.Clamp((long)a.Raw + b.Raw, int.MinValue, int.MaxValue));

    public static Fixed16 operator -(Fixed16 a, Fixed16 b) =>
        new((int)Math.Clamp((long)a.Raw - b.Raw, int.MinValue, int.MaxValue));

    public static Fixed16 operator -(Fixed16 a) =>
        a.Raw == int.MinValue ? new Fixed16(int.MaxValue) : new Fixed16(-a.Raw);

    public static Fixed16 operator *(Fixed16 a, Fixed16 b)
    {
        var prod = ((long)a.Raw * b.Raw) >> FractionalBits;
        return new Fixed16((int)Math.Clamp(prod, int.MinValue, int.MaxValue));
    }

    public static Fixed16 operator /(Fixed16 a, Fixed16 b)
    {
        if (b.Raw == 0) return Zero;
        var result = ((long)a.Raw << FractionalBits) / b.Raw;
        return new Fixed16((int)Math.Clamp(result, int.MinValue, int.MaxValue));
    }

    public static bool operator ==(Fixed16 a, Fixed16 b) => a.Raw == b.Raw;
    public static bool operator !=(Fixed16 a, Fixed16 b) => a.Raw != b.Raw;
    public static bool operator <(Fixed16 a, Fixed16 b) => a.Raw < b.Raw;
    public static bool operator >(Fixed16 a, Fixed16 b) => a.Raw > b.Raw;
    public static bool operator <=(Fixed16 a, Fixed16 b) => a.Raw <= b.Raw;
    public static bool operator >=(Fixed16 a, Fixed16 b) => a.Raw >= b.Raw;

    public bool Equals(Fixed16 other) => Raw == other.Raw;
    public int CompareTo(Fixed16 other) => Raw.CompareTo(other.Raw);
    public override bool Equals(object? obj) => obj is Fixed16 other && Equals(other);
    public override int GetHashCode() => Raw;
    public override string ToString() => ToFloat().ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);
}
