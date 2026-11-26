namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Diagnostics;
using System.Numerics;

// An exact rational number, with a positive denominator and no common factor, to compute the exact results of floating-point operations.
[DebuggerDisplay("{Numerator}/{Denominator}")]
internal sealed record Rational : IComparable<Rational>
{
    #region Init
    public static Rational Zero { get; } = new(BigInteger.Zero, BigInteger.One);

    public Rational(BigInteger numerator, BigInteger denominator)
    {
        if (denominator.IsZero)
            throw new ArgumentOutOfRangeException(nameof(denominator));

        BigInteger Divisor = BigInteger.GreatestCommonDivisor(numerator, denominator);
        int Sign = denominator.Sign;

        Numerator = Sign * numerator / Divisor;
        Denominator = Sign * denominator / Divisor;
    }

    // The exact value of a finite double, or of a float converted to double.
    public static Rational FromDouble(double value)
    {
        if (!double.IsFinite(value))
            throw new ArgumentOutOfRangeException(nameof(value));

        long Bits = BitConverter.DoubleToInt64Bits(value);
        int Exponent = (int)((Bits >> 52) & 0x7FF);
        long Fraction = Bits & 0xF_FFFF_FFFF_FFFF;
        BigInteger Significand = Exponent == 0 ? Fraction : Fraction | (1L << 52);

        return FromBinary(Bits < 0 ? -Significand : Significand, Math.Max(Exponent, 1) - 1075);
    }

    // m * 2^k.
    public static Rational FromBinary(BigInteger m, int k)
        => k >= 0 ? new(m << k, BigInteger.One) : new(m, BigInteger.One << -k);
    #endregion

    #region Properties
    public BigInteger Numerator { get; }

    public BigInteger Denominator { get; }
    #endregion

    public static Rational operator +(Rational x, Rational y)
    {
        return new((x.Numerator * y.Denominator) + (y.Numerator * x.Denominator), x.Denominator * y.Denominator);
    }

    public static Rational operator -(Rational x, Rational y)
    {
        return x + -y;
    }

    public static Rational operator -(Rational x)
    {
        return new(-x.Numerator, x.Denominator);
    }

    public static Rational operator *(Rational x, Rational y)
    {
        return new(x.Numerator * y.Numerator, x.Denominator * y.Denominator);
    }

    public static Rational operator /(Rational x, Rational y)
    {
        return new(x.Numerator * y.Denominator, x.Denominator * y.Numerator);
    }

    public static bool operator <(Rational x, Rational y)
    {
        return x.CompareTo(y) < 0;
    }

    public static bool operator >(Rational x, Rational y)
    {
        return x.CompareTo(y) > 0;
    }

    public static bool operator <=(Rational x, Rational y)
    {
        return x.CompareTo(y) <= 0;
    }

    public static bool operator >=(Rational x, Rational y)
    {
        return x.CompareTo(y) >= 0;
    }

    public Rational Abs()
        => Numerator.Sign < 0 ? -this : this;

    public int CompareTo(Rational? other)
        => other is null ? 1 : (Numerator * other.Denominator).CompareTo(other.Numerator * Denominator);

    // Whether the value is m * 2^k with |m| < 2^significandBits and minExponent <= k <= maxExponent: a finite value of a binary floating-point type.
    public bool IsRepresentable(int significandBits, int minExponent, int maxExponent)
    {
        if (Numerator.IsZero)
            return true;

        if (!Denominator.IsPowerOfTwo)
            return false;

        BigInteger Magnitude = BigInteger.Abs(Numerator);
        int Power = -(int)(Denominator.GetBitLength() - 1);

        while (Magnitude.IsEven)
        {
            Magnitude >>= 1;
            Power++;
        }

        // The odd significand can be shifted left, which lowers the exponent, as long as it keeps fewer bits than the type has.
        int Spare = significandBits - (int)Magnitude.GetBitLength();

        return Spare >= 0 && Power >= minExponent && Power - Spare <= maxExponent;
    }
}
