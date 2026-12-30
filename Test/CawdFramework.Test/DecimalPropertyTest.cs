namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using NUnit.Framework;

// These tests check the trusted properties of the rounding of decimal, D1 to D4 of the framework specification, against the operators of .NET, with the exact
// results computed on rational numbers.
[TestFixture]
[Category("FloatingPoint")]
internal class DecimalPropertyTest
{
    private const int Seed = 20261230;
    private const int RandomCount = 20000;
    private const int MaxDecimals = 28;

    // 2^96, and the overflow threshold 2^96 - 1/2.
    private static readonly BigInteger Limit = BigInteger.One << 96;
    private static readonly Rational Overflow = new((Limit * 2) - 1, 2);

    // 5 * 10^-29.
    private static readonly Rational SmallestError = new(BigInteger.One, 2 * BigInteger.Pow(10, MaxDecimals));

    private static readonly decimal[] EdgeDecimals =
    [
        0, 1, -1, 0.5m, 1.5m, 0.1m, 3, 7, 0.01m, 1000000.01m, decimal.MaxValue, decimal.MinValue, decimal.MaxValue - 1, 0.4m, 0.0000000000000000000000000001m, 0.0000000000000000000000000003m,
        7922816251426433759354395033.5m, 7.9228162514264337593543950335m, 39614081257132168796771975167.5m, 9.9999999999999999999999999999m * 0.7m,
    ];

    [Test]
    public void TestArithmetic()
    {
        List<(Rational Exact, decimal Result)> PairList = [];
        List<decimal> ValueList = [.. EdgeDecimals, .. GetRandomDecimals()];

        using IDisposable Scope = Assert.EnterMultipleScope();

        for (int i = 0; i < ValueList.Count; i++)
        {
            foreach (decimal Y in EdgeDecimals.Take(i < EdgeDecimals.Length ? EdgeDecimals.Length : 0).Append(ValueList[^(i + 1)]))
            {
                decimal X = ValueList[i];
                Rational ExactX = FromDecimal(X);
                Rational ExactY = FromDecimal(Y);

                Check(PairList, $"{X} + {Y}", () => X + Y, ExactX + ExactY);
                Check(PairList, $"{X} - {Y}", () => X - Y, ExactX - ExactY);
                Check(PairList, $"{X} * {Y}", () => X * Y, ExactX * ExactY);

                if (Y != 0)
                    Check(PairList, $"{X} / {Y}", () => X / Y, ExactX / ExactY);
            }
        }

        // D3: the rounding preserves order.
        List<(Rational Exact, decimal Result)> SortedList = [.. PairList.OrderBy(p => p.Exact)];

        for (int i = 1; i < SortedList.Count; i++)
            if (SortedList[i].Result < SortedList[i - 1].Result)
                Assert.Fail($"D3 between {SortedList[i - 1].Exact} and {SortedList[i].Exact}");
    }

    // The definitions of the model for the members that round to a number of decimals, whose results are exact.
    [Test]
    public void TestRound()
    {
        SampleGenerator Generator = new(Seed);

        using IDisposable Scope = Assert.EnterMultipleScope();

        foreach (decimal X in EdgeDecimals.Concat(GetRandomDecimals()))
        {
            int Decimals = (int)Generator.Next(0, MaxDecimals + 1);
            BigInteger Scale = BigInteger.Pow(10, Decimals);
            Rational Exact = FromDecimal(X);
            Rational Scaled = Exact * new Rational(Scale, BigInteger.One);

            CheckEqual($"Round({X}, {Decimals})", decimal.Round(X, Decimals), new Rational(RoundToInteger(Scaled, isAwayFromZero: false), Scale));
            CheckEqual($"Round({X}, {Decimals}, AwayFromZero)", Math.Round(X, Decimals, MidpointRounding.AwayFromZero), new Rational(RoundToInteger(Scaled, isAwayFromZero: true), Scale));
            CheckEqual($"Floor({X})", decimal.Floor(X), new Rational(Floor(Exact), BigInteger.One));
            CheckEqual($"Ceiling({X})", decimal.Ceiling(X), new Rational(-Floor(-Exact), BigInteger.One));
            CheckEqual($"Truncate({X})", decimal.Truncate(X), new Rational(X >= 0 ? Floor(Exact) : -Floor(-Exact), BigInteger.One));
        }
    }

    // A conversion out of range throws an exception in an unchecked expression too.
    [Test]
    public void TestUncheckedConversion()
    {
        decimal Large = EdgeDecimals.Max();

        Assert.That(() => unchecked((int)Large), Throws.TypeOf<OverflowException>());
    }

    private static void Check(List<(Rational Exact, decimal Result)> pairList, string operation, Func<decimal> compute, Rational exact)
    {
        bool IsOverflow = exact.Abs() >= Overflow;
        decimal Result;

        // D1: an operation overflows if and only if its exact result is at or above the threshold.
        try
        {
            Result = compute();
        }
        catch (OverflowException)
        {
            if (!IsOverflow)
                Assert.Fail($"D1 for {operation}");

            return;
        }

        Rational Rounded = FromDecimal(Result);
        Rational Error = (Rounded - exact).Abs();

        if (IsOverflow)
            Assert.Fail($"D1 for {operation}");

        // D2: a decimal is unchanged.
        if (IsDecimal(exact) && !Rounded.Equals(exact))
            Assert.Fail($"D2 for {operation}");

        // D4: the error is bounded.
        if (Error > SmallestError && Error > exact.Abs() * new Rational(5, BigInteger.One) / Overflow)
            Assert.Fail($"D4 for {operation}");

        pairList.Add((exact, Result));
    }

    private static void CheckEqual(string operation, decimal result, Rational expected)
    {
        if (!FromDecimal(result).Equals(expected))
            Assert.Fail($"{operation} gives {result.ToString(CultureInfo.InvariantCulture)}");
    }

    private static bool IsDecimal(Rational value)
    {
        for (int i = 0; i <= MaxDecimals; i++)
        {
            BigInteger Mantissa = BigInteger.DivRem(value.Numerator * BigInteger.Pow(10, i), value.Denominator, out BigInteger Remainder);

            if (Remainder.IsZero)
                return BigInteger.Abs(Mantissa) < Limit;
        }

        return false;
    }

    private static BigInteger Floor(Rational value)
        => BigInteger.DivRem(value.Numerator, value.Denominator, out BigInteger Remainder) - (Remainder.Sign < 0 ? 1 : 0);

    private static BigInteger RoundToInteger(Rational value, bool isAwayFromZero)
    {
        BigInteger Lower = Floor(value);
        Rational Fraction = value - new Rational(Lower, BigInteger.One);
        int Order = Fraction.CompareTo(new Rational(BigInteger.One, 2));
        bool IsRoundedUp = Order > 0 || (Order == 0 && (isAwayFromZero ? value.Numerator.Sign > 0 : !Lower.IsEven));

        return IsRoundedUp ? Lower + 1 : Lower;
    }

    private static Rational FromDecimal(decimal value)
    {
        int[] Bits = decimal.GetBits(value);
        BigInteger Mantissa = (uint)Bits[0] + ((BigInteger)(uint)Bits[1] << 32) + ((BigInteger)(uint)Bits[2] << 64);

        return new Rational(value < 0 ? -Mantissa : Mantissa, BigInteger.Pow(10, value.Scale));
    }

    // Values with 1 to 96 bits, and 0 to 28 decimals.
    private static IEnumerable<decimal> GetRandomDecimals()
    {
        SampleGenerator Generator = new(Seed);

        for (int i = 0; i < RandomCount; i++)
        {
            BigInteger Mantissa = Limit - 1;

            for (int j = 0; j < 3; j++)
                Mantissa = (Mantissa << 32) + Generator.Next(0, 1L << 32);

            Mantissa &= (BigInteger.One << (int)Generator.Next(1, 97)) - 1;

            yield return new decimal((int)(uint)(Mantissa & uint.MaxValue), (int)(uint)((Mantissa >> 32) & uint.MaxValue), (int)(uint)(Mantissa >> 64), Generator.Next(0, 2) == 0, (byte)Generator.Next(0, MaxDecimals + 1));
        }
    }
}
