namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Numerics;
using MpirDotNet;
using NUnit.Framework;

// These tests check, on edge and random values, that the results of MpfrDotNet are those of the model of mpq_t and mpz_t, where the model relies on the
// rounding of the floating-point model, or where Dafny cannot check the results on many values: the conversions to double and float are rounded to
// nearest, ties to even, with the properties R1, R4 and R6 of the rounding that Dafny trusts, the conversions from double and float are exact or truncated,
// BigInteger converts back and forth exactly, Quotient and Remainder are the floor division, and the comparisons with a double compare its exact value.
[TestFixture]
[Category("Rational")]
internal class ExactRationalPropertyTest
{
    private const int RandomCount = 400;
    private const ulong Seed = 20261126;

    private static readonly Rational Overflow64 = Rational.FromBinary(BigInteger.One, 1024) - Rational.FromBinary(BigInteger.One, 970);
    private static readonly Rational Overflow32 = Rational.FromBinary(BigInteger.One, 128) - Rational.FromBinary(BigInteger.One, 103);
    private static readonly Rational Tiny = new(BigInteger.One, BigInteger.Pow(10, 40));
    private static readonly BigInteger LargePower = BigInteger.Pow(10, 400);

    // Rationals near the ties of double and float, near and beyond the overflow thresholds, and among the subnormal numbers.
    public static ImmutableArray<Rational> EdgeRationals { get; } =
    [
        Rational.Zero, new(1, 4), new(-3, 8), new(1, 3), new(-2, 3), new(1, 10), new(-1, 10), Rational.FromDouble(0.1),
        Binary(1, 0) + Binary(1, -53), Binary(1, 0) + Binary(3, -53), Binary(1, 0) + Binary(1, -53) + Tiny, Binary(1, 0) + Binary(1, -53) - Tiny,
        Binary(1, -1074), Binary(-1, -1074), Binary(1, -1075), Binary(3, -1075), Binary(1, -1075) + new Rational(BigInteger.One, LargePower),
        Binary(1, -1022), Binary(1, -1022) - Binary(1, -1074), Rational.FromDouble(double.MaxValue), Overflow64, Overflow64 - Tiny, -Overflow64, Binary(1, 1024),
        new(LargePower, BigInteger.One), new(-LargePower, BigInteger.One), new(BigInteger.One, LargePower),
        Binary(1, 0) + Binary(1, -24), Binary(1, 0) + Binary(3, -24), Binary(1, -149), Binary(1, -150), Binary(3, -150), Overflow32, Overflow32 - Tiny,
        -Overflow32, Rational.FromDouble(float.MaxValue),
    ];

    // Integers near the ties of double and float, near the overflow thresholds, and at the limits of long and ulong.
    public static ImmutableArray<BigInteger> EdgeIntegers { get; } =
    [
        0, 1, -1, Power(24), Power(24) + 1, Power(24) + 3, -(Power(24) + 1), Power(53), Power(53) + 1, Power(53) + 2, Power(53) + 3, -(Power(53) + 1),
        Power(53) - 1, Power(60), Power(64) + 1, long.MinValue, ulong.MaxValue, Power(128) - Power(103), Power(128) - Power(103) - 1, Power(128),
        Power(1024) - Power(970), Power(1024) - Power(970) - 1, -Power(1024), LargePower,
    ];

    // Doubles with a fractional part of both signs, large and subnormal.
    public static ImmutableArray<double> EdgeDoubles { get; } =
    [
        0, -0.0, 0.5, 0.1, -2.5, 2.5, 0.9, -0.9, 1.0 / 3, 9007199254740994, 1e300, double.MaxValue, -double.MaxValue, double.Epsilon, -double.Epsilon, Math.ScaleB(1, -1022),
    ];

    [Test]
    public void TestRationalConversions()
    {
        SampleGenerator Generator = new(Seed);
        IEnumerable<Rational> RandomList = Enumerable.Range(0, RandomCount).Select(_ => CreateRational(Generator));

        using IDisposable Scope = Assert.EnterMultipleScope();

        foreach (Rational X in EdgeRationals.Concat(RandomList))
        {
            using mpq_t Value = new($"{X.Numerator}/{X.Denominator}");
            using mpq_t Negated = -Value;

            AssertDouble($"{X}", X, (double)Value, (double)Negated);
            AssertSingle($"{X}", X, (float)Value, (float)Negated);
        }
    }

    [Test]
    public void TestIntegerConversions()
    {
        SampleGenerator Generator = new(Seed);
        IEnumerable<BigInteger> RandomList = Enumerable.Range(0, RandomCount).Select(_ => CreateInteger(Generator));

        using IDisposable Scope = Assert.EnterMultipleScope();

        foreach (BigInteger N in EdgeIntegers.Concat(RandomList))
        {
            using mpz_t Value = new(Decimal(N));
            using mpz_t Negated = -Value;
            Rational X = new(N, BigInteger.One);

            AssertDouble(Decimal(N), X, (double)Value, (double)Negated);
            AssertSingle(Decimal(N), X, (float)Value, (float)Negated);
        }
    }

    // A double converts to its exact value, and to an integer truncated toward zero, as does a float.
    [Test]
    public void TestDoubleConversions()
    {
        SampleGenerator Generator = new(Seed);
        IEnumerable<double> RandomList = Enumerable.Range(0, RandomCount).Select(_ => Math.ScaleB(Generator.NextDouble() - 0.5, (int)Generator.Next(-1080, 1025)));

        using IDisposable Scope = Assert.EnterMultipleScope();

        foreach (double D in EdgeDoubles.Concat(RandomList))
        {
            float F = (float)D;
            string Description = D.ToString("R", CultureInfo.InvariantCulture);
            using mpq_t Exact = D;
            using mpz_t Truncated = D;

            Assert.That(Exact.ToString(10), Is.EqualTo(Text(Rational.FromDouble(D))), Description);
            Assert.That(Truncated.ToString(10), Is.EqualTo(Decimal(new BigInteger(D))), Description);

            if (!float.IsFinite(F))
                continue;

            using mpq_t ExactSingle = F;
            using mpz_t TruncatedSingle = F;

            Assert.That(ExactSingle.ToString(10), Is.EqualTo(Text(Rational.FromDouble(F))), $"{Description} as a float");
            Assert.That(TruncatedSingle.ToString(10), Is.EqualTo(Decimal(new BigInteger(F))), $"{Description} as a float");
        }
    }

    [Test]
    public void TestBigIntegerRoundTrip()
    {
        SampleGenerator Generator = new(Seed);
        IEnumerable<BigInteger> RandomList = Enumerable.Range(0, RandomCount).Select(_ => CreateInteger(Generator));

        using IDisposable Scope = Assert.EnterMultipleScope();

        foreach (BigInteger N in EdgeIntegers.Concat(RandomList))
        {
            using mpz_t Value = new(Decimal(N));
            using mpz_t Converted = N;
            BigInteger Back = (BigInteger)Value;
            using mpz_t RoundTrip = Back;

            Assert.That(Back, Is.EqualTo(N));
            Assert.That(Converted.ToString(10), Is.EqualTo(Decimal(N)));
            Assert.That(RoundTrip.ToString(10), Is.EqualTo(Decimal(N)));
        }
    }

    // Quotient and Remainder toward negative infinity, with a positive divisor, are the floor division, whose remainder is in [0, divisor).
    [Test]
    public void TestFloorDivision()
    {
        SampleGenerator Generator = new(Seed);

        using IDisposable Scope = Assert.EnterMultipleScope();

        for (int i = 0; i < RandomCount; i++)
        {
            BigInteger A = CreateInteger(Generator);
            BigInteger B = i % 2 == 0 ? (ulong)Generator.Next(1, long.MaxValue) : BigInteger.Abs(CreateInteger(Generator)) + 1;
            BigInteger Quotient = BigInteger.DivRem(A, B, out BigInteger Remainder);

            if (Remainder.Sign < 0)
            {
                Quotient -= 1;
                Remainder += B;
            }

            using mpz_t Dividend = new(Decimal(A));
            using mpz_t Divisor = new(Decimal(B));
            using mpz_t FloorQuotient = Dividend.Quotient(Divisor, Rounding.TowardNegativeInfinity);
            using mpz_t FloorRemainder = Dividend.Remainder(Divisor, Rounding.TowardNegativeInfinity);
            string Description = $"{A} by {B}";

            Assert.That(FloorQuotient.ToString(10), Is.EqualTo(Decimal(Quotient)), Description);
            Assert.That(FloorRemainder.ToString(10), Is.EqualTo(Decimal(Remainder)), Description);

            if (B > ulong.MaxValue)
                continue;

            using mpz_t SmallQuotient = Dividend.Quotient((ulong)B, Rounding.TowardNegativeInfinity);
            using mpz_t SmallRemainder = Dividend.Remainder((ulong)B, Rounding.TowardNegativeInfinity);

            Assert.That(SmallQuotient.ToString(10), Is.EqualTo(Decimal(Quotient)), $"{Description} as a ulong");
            Assert.That(SmallRemainder.ToString(10), Is.EqualTo(Decimal(Remainder)), $"{Description} as a ulong");
        }
    }

    // A comparison with a double compares its exact value: false with NaN, except !=, and an infinity is beyond any value. CompareTo has the sign of the
    // difference, and is positive for NaN.
    [Test]
    public void TestDoubleComparisons()
    {
        SampleGenerator Generator = new(Seed);

        using IDisposable Scope = Assert.EnterMultipleScope();

        for (int i = 0; i < RandomCount; i++)
        {
            double D = Math.ScaleB(Generator.NextDouble() - 0.5, (int)Generator.Next(-1080, 1025));
            Rational X = (i % 4) switch
            {
                0 => Rational.FromDouble(D),
                1 => Rational.FromDouble(D) + new Rational(BigInteger.One, Rational.FromDouble(D).Denominator * 2),
                2 => Rational.FromDouble(D) - new Rational(BigInteger.One, Rational.FromDouble(D).Denominator * 2),
                _ => CreateRational(Generator),
            };

            using mpq_t Value = new($"{X.Numerator}/{X.Denominator}");

            foreach (double Other in (double[])[D, double.NaN, double.PositiveInfinity, double.NegativeInfinity])
                AssertComparisons(Value, X, Other);
        }
    }

    private static void AssertComparisons(mpq_t value, Rational exact, double other)
    {
        int Sign = GetExpectedSign(exact, other);
        bool IsOrdered = !double.IsNaN(other);
        string Description = $"{exact} and {other.ToString("R", CultureInfo.InvariantCulture)}";

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Math.Sign(value.CompareTo(other)), Is.EqualTo(Sign), Description);
        Assert.That((value < other, value <= other, value > other, value >= other, value == other, value != other), Is.EqualTo((IsOrdered && Sign < 0, IsOrdered && Sign <= 0, IsOrdered && Sign > 0, IsOrdered && Sign >= 0, IsOrdered && Sign == 0, !IsOrdered || Sign != 0)), Description);
        Assert.That((other > value, other >= value, other < value, other <= value, other == value, other != value), Is.EqualTo((IsOrdered && Sign < 0, IsOrdered && Sign <= 0, IsOrdered && Sign > 0, IsOrdered && Sign >= 0, IsOrdered && Sign == 0, !IsOrdered || Sign != 0)), Description);
    }

    private static int GetExpectedSign(Rational exact, double other)
        => double.IsNaN(other) || double.IsNegativeInfinity(other) ? 1 : double.IsPositiveInfinity(other) ? -1 : exact.CompareTo(Rational.FromDouble(other));

    private static void AssertDouble(string description, Rational exact, double result, double negated)
    {
        Assert.That(result, Is.EqualTo(RoundToNearest(exact, 53, -1074, Overflow64)), $"The nearest double to {description}");
        AssertRounding(description, exact, result, negated, Overflow64, Rational.FromBinary(BigInteger.One, -53), Rational.FromBinary(BigInteger.One, -1075));
    }

    private static void AssertSingle(string description, Rational exact, float result, float negated)
    {
        Assert.That(result, Is.EqualTo(RoundToNearest(exact, 24, -149, Overflow32)), $"The nearest float to {description}");
        AssertRounding($"{description} as a float", exact, result, negated, Overflow32, Rational.FromBinary(BigInteger.One, -24), Rational.FromBinary(BigInteger.One, -150));
    }

    // R1: a value at or above the threshold overflows to the infinity of its sign, and a value below it gives a finite value. R4: the rounding is symmetric.
    // R6: the error is bounded.
    private static void AssertRounding(string description, Rational exact, double result, double negated, Rational overflow, Rational unit, Rational eta)
    {
        bool IsOverflow = exact.Abs() >= overflow;

        if (IsOverflow)
            Assert.That(result, Is.EqualTo(exact.Numerator.Sign > 0 ? double.PositiveInfinity : double.NegativeInfinity), $"R1 for {description}");
        else
            Assert.That(double.IsFinite(result), Is.True, $"R1 for {description}");

        Assert.That(negated, Is.EqualTo(-result), $"R4 for {description}");

        if (!IsOverflow)
            Assert.That((Rational.FromDouble(result) - exact).Abs(), Is.LessThanOrEqualTo((exact.Abs() * unit) + eta), $"R6 for {description}");
    }

    // The nearest value m * 2^k with |m| <= 2^significandBits and k >= minExponent, ties to even, or an infinity at or beyond the overflow threshold.
    private static double RoundToNearest(Rational exact, int significandBits, int minExponent, Rational overflow)
    {
        if (exact.Abs() >= overflow)
            return exact.Numerator.Sign > 0 ? double.PositiveInfinity : double.NegativeInfinity;

        if (exact.Numerator.IsZero)
            return 0;

        BigInteger Numerator = BigInteger.Abs(exact.Numerator);
        BigInteger Denominator = exact.Denominator;
        int Exponent = (int)(Numerator.GetBitLength() - Denominator.GetBitLength());

        // 2^e <= |x| < 2^(e + 1).
        if (Exponent >= 0 ? Numerator < Denominator << Exponent : Numerator << -Exponent < Denominator)
            Exponent--;

        int Scale = Math.Max(Exponent - (significandBits - 1), minExponent);
        BigInteger Scaled = Scale >= 0 ? Numerator : Numerator << -Scale;
        BigInteger Divisor = Scale >= 0 ? Denominator << Scale : Denominator;
        BigInteger Significand = BigInteger.DivRem(Scaled, Divisor, out BigInteger Remainder);
        BigInteger Twice = Remainder * 2;

        if (Twice > Divisor || (Twice == Divisor && !Significand.IsEven))
            Significand++;

        double Magnitude = Math.ScaleB((double)Significand, Scale);

        return exact.Numerator.Sign < 0 ? -Magnitude : Magnitude;
    }

    // A rational of up to 62 bits over up to 62 bits, scaled by a power of two from 2^-1150 to 2^1100, which covers the subnormal numbers and the overflows.
    private static Rational CreateRational(SampleGenerator generator)
    {
        long Numerator = generator.Next(long.MinValue, long.MaxValue) >> (int)generator.Next(1, 63);
        long Denominator = generator.Next(1, long.MaxValue) >> (int)generator.Next(0, 62);

        return new Rational(Numerator, Math.Max(Denominator, 1)) * Rational.FromBinary(BigInteger.One, (int)generator.Next(-1150, 1101));
    }

    // An integer of up to 63 bits, or a tie of double or float, scaled by a power of two up to 2^1100.
    private static BigInteger CreateInteger(SampleGenerator generator)
    {
        BigInteger Significand = generator.Next(0, 4) switch
        {
            0 => Power(53) + (2 * generator.Next(0, 8)) + 1,
            1 => Power(24) + (2 * generator.Next(0, 8)) + 1,
            _ => generator.Next(long.MinValue, long.MaxValue) >> (int)generator.Next(0, 63),
        };

        return Significand << (int)generator.Next(0, 1101);
    }

    private static Rational Binary(long m, int k)
        => Rational.FromBinary(m, k);

    private static BigInteger Power(int exponent)
        => BigInteger.Pow(2, exponent);

    private static string Decimal(BigInteger value)
        => value.ToString(CultureInfo.InvariantCulture);

    private static string Text(Rational value)
        => value.Denominator.IsOne ? Decimal(value.Numerator) : $"{Decimal(value.Numerator)}/{Decimal(value.Denominator)}";
}
