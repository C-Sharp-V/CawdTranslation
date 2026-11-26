namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using NUnit.Framework;

// These tests check that the properties R1 to R10 of the floating-point model, which Dafny trusts, are true of the results of .NET: for each operation on edge
// and random values, the result of .NET is compared with the exact result, computed with rationals.
[TestFixture]
internal class FloatingPointPropertyTest
{
    private const int RandomCount = 400;
    private const ulong Seed = 20261125;

    private static readonly Rational Overflow64 = Rational.FromBinary(BigInteger.One, 1024) - Rational.FromBinary(BigInteger.One, 970);
    private static readonly Rational Overflow32 = Rational.FromBinary(BigInteger.One, 128) - Rational.FromBinary(BigInteger.One, 103);

    private static readonly int[] DoubleEdgeExponents = [-1074, 971, 0, -1];
    private static readonly int[] SingleEdgeExponents = [-149, 104, 0, -1];

    private static readonly double[] EdgeDoubles =
    [
        0, 1, -1, 0.1, 0.5, 3, 1.0 / 3, 2.5, -2.5,
        9007199254740992, 9007199254740994, 9007199254740993.0, 1e16,
        double.MaxValue, -double.MaxValue, Math.ScaleB(1, 970), Math.ScaleB(1, 969), Math.ScaleB(1, 1023), Math.ScaleB(1.5, 1023),
        double.Epsilon, -double.Epsilon, Math.ScaleB(1, -1022), Math.BitDecrement(Math.ScaleB(1, -1022)), Math.ScaleB(1, -1060), Math.ScaleB(3, -1074),
    ];

    private static readonly float[] EdgeSingles =
    [
        0, 1, -1, 0.1f, 0.5f, 3, 1.0f / 3, 2.5f, -2.5f,
        16777216, 16777218, 1e8f,
        float.MaxValue, -float.MaxValue, MathF.ScaleB(1, 103), MathF.ScaleB(1, 102), MathF.ScaleB(1, 127),
        float.Epsilon, -float.Epsilon, MathF.ScaleB(1, -126), MathF.BitDecrement(MathF.ScaleB(1, -126)), MathF.ScaleB(3, -149),
    ];

    [Test]
    public void TestDoubleArithmetic()
    {
        List<(Rational Exact, double Result)> PairList = [];

        foreach (double X in GetDoubles())
        {
            foreach (double Y in EdgeDoubles)
            {
                AddDouble(PairList, X, Y, X + Y, Rational.FromDouble(X) + Rational.FromDouble(Y), (-X) + (-Y));
                AddDouble(PairList, X, Y, X - Y, Rational.FromDouble(X) - Rational.FromDouble(Y), (-X) - (-Y));
                AddDouble(PairList, X, Y, X * Y, Rational.FromDouble(X) * Rational.FromDouble(Y), (-X) * Y);

                if (Y != 0)
                    AddDouble(PairList, X, Y, X / Y, Rational.FromDouble(X) / Rational.FromDouble(Y), (-X) / Y);
            }
        }

        AssertMonotonic(PairList, "R5");
    }

    [Test]
    public void TestSingleArithmetic()
    {
        List<(Rational Exact, double Result)> PairList = [];

        foreach (float X in GetSingles())
        {
            foreach (float Y in EdgeSingles)
            {
                AddSingle(PairList, X, Y, X + Y, Rational.FromDouble(X) + Rational.FromDouble(Y), (-X) + (-Y));
                AddSingle(PairList, X, Y, X - Y, Rational.FromDouble(X) - Rational.FromDouble(Y), (-X) - (-Y));
                AddSingle(PairList, X, Y, X * Y, Rational.FromDouble(X) * Rational.FromDouble(Y), (-X) * Y);

                if (Y != 0)
                    AddSingle(PairList, X, Y, X / Y, Rational.FromDouble(X) / Rational.FromDouble(Y), (-X) / Y);
            }
        }

        AssertMonotonic(PairList, "R5");
    }

    // The conversions of integers are roundings too: those of long, exact up to 2^53, and of int to float, exact up to 2^24.
    [Test]
    public void TestIntegerConversions()
    {
        List<(Rational Exact, double Result)> DoubleList = [];
        List<(Rational Exact, double Result)> SingleList = [];
        SampleGenerator Generator = new(Seed);

        long[] EdgeList = [0, 1, -1, 16777216, 16777217, 16777219, -16777217, 9007199254740992, 9007199254740993, 9007199254740995, -9007199254740993, long.MaxValue, long.MinValue, int.MaxValue, int.MinValue];

        foreach (long N in EdgeList.Concat(Enumerable.Range(0, RandomCount).Select(_ => Generator.Next(long.MinValue, long.MaxValue) >> (int)Generator.Next(0, 64))))
        {
            Rational Exact = new(N, BigInteger.One);

            AddDouble(DoubleList, N, 0, N, Exact, -(double)N);
            AddSingle(SingleList, N, 0, N, Exact, -(float)N);
        }

        using IDisposable Scope = Assert.EnterMultipleScope();
        AssertMonotonic(DoubleList, "R5 for long to double");
        AssertMonotonic(SingleList, "R5 for long to float");
    }

    // The conversion of a double to a float is a rounding too, tested on doubles of all magnitudes and on doubles in the range of float.
    [Test]
    public void TestNarrowingConversion()
    {
        List<(Rational Exact, double Result)> PairList = [];
        SampleGenerator Generator = new(Seed);
        IEnumerable<double> SingleRange = Enumerable.Range(0, RandomCount).Select(_ => Math.ScaleB(Generator.NextDouble() - 0.5, (int)Generator.Next(-155, 129)));

        foreach (double X in GetDoubles().Concat(SingleRange))
            AddSingle(PairList, X, 0, (float)X, Rational.FromDouble(X), (float)-X);

        AssertMonotonic(PairList, "R5 for double to float");
    }

    // R10: m * 2^k is representable if |m| < 2^53 and -1074 <= k <= 971, and R3 follows from it. R7: the integral parts of a representable value are
    // representable. R8: so is its negation. R9: a float is a double.
    [Test]
    public void TestRepresentability()
    {
        SampleGenerator Generator = new(Seed);

        using IDisposable Scope = Assert.EnterMultipleScope();

        for (int i = 0; i < RandomCount; i++)
        {
            long M = Generator.Next(-(1L << 53) + 1, 1L << 53) >> (int)Generator.Next(0, 53);
            int K = i < DoubleEdgeExponents.Length ? DoubleEdgeExponents[i] : (int)Generator.Next(-1074, 972);
            double Value = Math.ScaleB(M, K);

            Assert.That(Rational.FromDouble(Value), Is.EqualTo(Rational.FromBinary(M, K)), $"R10 for {M} * 2^{K}");
            Assert.That(Rational.FromBinary(M, K).IsRepresentable(53, -1074, 971), Is.True, $"IsRepresentable for {M} * 2^{K}");
        }

        for (int i = 0; i < RandomCount; i++)
        {
            int M = (int)(Generator.Next(-(1 << 24) + 1, 1 << 24) >> (int)Generator.Next(0, 24));
            int K = i < SingleEdgeExponents.Length ? SingleEdgeExponents[i] : (int)Generator.Next(-149, 105);
            float Value = MathF.ScaleB(M, K);

            Assert.That(Rational.FromDouble(Value), Is.EqualTo(Rational.FromBinary(M, K)), $"R10 for {M} * 2^{K} as a float");
            Assert.That(Rational.FromBinary(M, K).IsRepresentable(24, -149, 104), Is.True, $"IsRepresentable for {M} * 2^{K} as a float");
            Assert.That(Rational.FromDouble(Value).IsRepresentable(53, -1074, 971), Is.True, $"R9 for {Value}");
        }

        foreach (double Value in GetDoubles())
        {
            Rational Exact = Rational.FromDouble(Value);

            Assert.That(Exact.IsRepresentable(53, -1074, 971), Is.True, $"Each double is representable: {Value}");
            Assert.That((-Exact).IsRepresentable(53, -1074, 971), Is.True, $"R8 for {Value}");
            Assert.That(Rational.FromDouble(Math.Floor(Value)), Is.EqualTo(new Rational(BigInteger.Divide(Exact.Numerator - (Exact.Numerator.Sign < 0 ? Exact.Denominator - 1 : 0), Exact.Denominator), BigInteger.One)), $"R7 floor of {Value}");
            Assert.That(Rational.FromDouble(Math.Ceiling(Value)), Is.EqualTo(-new Rational(BigInteger.Divide(-Exact.Numerator - (Exact.Numerator.Sign > 0 ? Exact.Denominator - 1 : 0), Exact.Denominator), BigInteger.One)), $"R7 ceiling of {Value}");
        }

        Assert.That(Rational.FromBinary(BigInteger.One, -1075).IsRepresentable(53, -1074, 971), Is.False, "Half of Epsilon is not representable.");
        Assert.That(Overflow64.IsRepresentable(53, -1074, 971), Is.False, "The overflow threshold is not representable.");
        Assert.That(Rational.FromBinary((BigInteger.One << 53) + 1, 0).IsRepresentable(53, -1074, 971), Is.False, "2^53 + 1 is not representable.");
    }

    // A double operation: R1, R2, R4 and R6, and the pair for R5.
    private static void AddDouble(List<(Rational Exact, double Result)> pairList, double x, double y, double result, Rational exact, double negated)
        => Add(pairList, string.Create(CultureInfo.InvariantCulture, $"{x:R} and {y:R}"), result, exact, negated, Overflow64, 53, -1074, 971, Rational.FromBinary(BigInteger.One, -53), Rational.FromBinary(BigInteger.One, -1075));

    private static void AddSingle(List<(Rational Exact, double Result)> pairList, double x, double y, float result, Rational exact, float negated)
        => Add(pairList, string.Create(CultureInfo.InvariantCulture, $"{x:R} and {y:R} as floats"), result, exact, negated, Overflow32, 24, -149, 104, Rational.FromBinary(BigInteger.One, -24), Rational.FromBinary(BigInteger.One, -150));

    private static void Add(List<(Rational Exact, double Result)> pairList, string operands, double result, Rational exact, double negated, Rational overflow, int significandBits, int minExponent, int maxExponent, Rational unit, Rational eta)
    {
        bool IsOverflow = exact.Abs() >= overflow;

        // R1: a value at or above the threshold overflows to the infinity of its sign, and a value below it gives a finite value.
        if (IsOverflow)
            Assert.That(result, Is.EqualTo(exact.Numerator.Sign > 0 ? double.PositiveInfinity : double.NegativeInfinity), $"R1 for {operands}");
        else
            Assert.That(double.IsFinite(result), Is.True, $"R1 for {operands}");

        // R2: a representable value is unchanged.
        if (exact.IsRepresentable(significandBits, minExponent, maxExponent))
            Assert.That(Rational.FromDouble(result), Is.EqualTo(exact), $"R2 for {operands}");

        // R4: the rounding is symmetric.
        Assert.That(negated, Is.EqualTo(-result), $"R4 for {operands}");

        // R6: the error is bounded.
        if (!IsOverflow)
            Assert.That((Rational.FromDouble(result) - exact).Abs(), Is.LessThanOrEqualTo((exact.Abs() * unit) + eta), $"R6 for {operands}");

        pairList.Add((exact, result));
    }

    // R5: the rounding preserves order, for the finite results.
    private static void AssertMonotonic(List<(Rational Exact, double Result)> pairList, string property)
    {
        List<(Rational Exact, double Result)> SortedList = [.. pairList.Where(p => double.IsFinite(p.Result)).OrderBy(p => p.Exact)];

        for (int i = 1; i < SortedList.Count; i++)
            Assert.That(SortedList[i].Result, Is.GreaterThanOrEqualTo(SortedList[i - 1].Result), $"{property} between {SortedList[i - 1].Exact} and {SortedList[i].Exact}");
    }

    private static IEnumerable<double> GetDoubles()
    {
        SampleGenerator Generator = new(Seed);

        return EdgeDoubles.Concat(Enumerable.Range(0, RandomCount).Select(_ => Math.ScaleB(Generator.NextDouble() - 0.5, (int)Generator.Next(-1080, 1025))));
    }

    private static IEnumerable<float> GetSingles()
    {
        SampleGenerator Generator = new(Seed);

        return EdgeSingles.Concat(Enumerable.Range(0, RandomCount).Select(_ => MathF.ScaleB((float)(Generator.NextDouble() - 0.5), (int)Generator.Next(-155, 129))));
    }
}
