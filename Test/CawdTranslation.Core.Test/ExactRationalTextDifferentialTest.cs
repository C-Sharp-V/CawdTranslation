namespace CSharpV.Cawd.Translation.Core.Test;

using System;
using System.Globalization;
using System.Numerics;
using System.Text;
using CSharpV.Cawd.Translation.Core;
using MpirDotNet;
using NUnit.Framework;

// These tests compare the parser of the constant strings of the mpq_t and mpz_t constructors with MpfrDotNet itself: a text that the parser accepts must give
// the value that MpfrDotNet gives, and a text that it rejects is either rejected by MpfrDotNet too, or accepted by it, which is allowed, since the parser
// supports a subset of the rules of GMP and MPIR. The values are compared through their decimal text, which MpfrDotNet writes.
[TestFixture]
internal class ExactRationalTextDifferentialTest
{
    private const int RandomCount = 300;
    private const ulong Seed = 20261126;
    private const string LongDecimal = "123456789012345678901234567890123456789012345678901234567890123456789012345678901234567890";

    [TestCase("0", 10)]
    [TestCase("-0", 10)]
    [TestCase("7", 10)]
    [TestCase("-7", 10)]
    [TestCase("007", 10)]
    [TestCase("-0007", 10)]
    [TestCase(LongDecimal, 10)]
    [TestCase($"-{LongDecimal}", 10)]
    [TestCase("101", 2)]
    [TestCase("-1111111111111111111111111111111111111111111111111111111111111111111111", 2)]
    [TestCase("777", 8)]
    [TestCase("1a", 11)]
    [TestCase("ABC", 13)]
    [TestCase("ff", 16)]
    [TestCase("FF", 16)]
    [TestCase("fF", 16)]
    [TestCase("zz", 36)]
    [TestCase("ZZ", 36)]
    [TestCase("-Zz09aA", 36)]
    [TestCase("0", 0)]
    [TestCase("00", 0)]
    [TestCase("-0", 0)]
    [TestCase("12", 0)]
    [TestCase("010", 0)]
    [TestCase("-010", 0)]
    [TestCase("000017", 0)]
    [TestCase("0x1F", 0)]
    [TestCase("0X1f", 0)]
    [TestCase("-0x1F", 0)]
    [TestCase("0x0", 0)]
    [TestCase("0x00ff", 0)]
    [TestCase("0xFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF", 0)]
    public void TestAcceptedIntegers(string text, int numberBase)
    {
        AssertSameRational(text, numberBase);
        AssertSameInteger(text, numberBase);
    }

    [TestCase("3/6", 10)]
    [TestCase("-3/6", 10)]
    [TestCase("0/5", 10)]
    [TestCase("-0/5", 10)]
    [TestCase("10/4", 10)]
    [TestCase("1/1", 10)]
    [TestCase("100/10", 10)]
    [TestCase("007/014", 10)]
    [TestCase($"{LongDecimal}/{LongDecimal}0", 10)]
    [TestCase($"-{LongDecimal}/9876543210987654321098765432109876543210", 10)]
    [TestCase("-101/11", 2)]
    [TestCase("ff/FF", 16)]
    [TestCase("-Zz/aA", 36)]
    [TestCase("0/7", 0)]
    [TestCase("0x10/010", 0)]
    [TestCase("10/0x10", 0)]
    [TestCase("-0x1F/0X2", 0)]
    [TestCase("-012/0xa", 0)]
    [TestCase("6/04", 0)]
    public void TestAcceptedRationals(string text, int numberBase)
        => AssertSameRational(text, numberBase);

    // Numbers and fractions in each base from 2 to 36, with letters of both cases, leading zeros and signs.
    [Test]
    public void TestGeneratedTexts()
    {
        SampleGenerator Generator = new(Seed);

        for (int i = 0; i < RandomCount; i++)
        {
            int Base = (int)Generator.Next(2, 37);
            BigInteger Numerator = CreateNumber(Generator);
            BigInteger Denominator = BigInteger.Abs(CreateNumber(Generator)) + BigInteger.One;
            string NumeratorText = Format(BigInteger.Abs(Numerator), Base, Generator);
            string Sign = Numerator.Sign < 0 || Generator.Next(0, 8) == 0 ? "-" : string.Empty;
            string Integer = $"{Sign}{NumeratorText}";

            AssertSameInteger(Integer, Base);
            AssertSameRational(Integer, Base);
            AssertSameRational($"{Integer}/{Format(Denominator, Base, Generator)}", Base);
        }
    }

    // The texts that the parser rejects, and whether MpfrDotNet accepts them. Bases outside 0 and 2 to 62 are not passed to MpfrDotNet, since GMP and MPIR
    // don't check them.
    [TestCase(" 1", 10, true)]
    [TestCase("1 ", 10, true)]
    [TestCase("1 2", 10, true)]
    [TestCase("\t1", 10, true)]
    [TestCase("1 / 2", 10, true)]
    [TestCase("+1", 10, false)]
    [TestCase("1/+2", 10, false)]
    [TestCase("1/-2", 10, true)]
    [TestCase("--1", 10, false)]
    [TestCase("-", 10, false)]
    [TestCase("", 10, false)]
    [TestCase("/", 10, false)]
    [TestCase("1/", 10, false)]
    [TestCase("/2", 10, false)]
    [TestCase("1/2/3", 10, false)]
    [TestCase("1/0", 10, false)]
    [TestCase("0/0", 10, false)]
    [TestCase("1/00", 10, false)]
    [TestCase("1.5", 10, false)]
    [TestCase("1e3", 10, false)]
    [TestCase("1_000", 10, false)]
    [TestCase("١", 10, false)]
    [TestCase("1\u00002", 10, false)]
    [TestCase("12", 2, false)]
    [TestCase("0x1F", 16, false)]
    [TestCase("0b101", 0, true)]
    [TestCase("0B1", 0, true)]
    [TestCase("0x", 0, true)]
    [TestCase("-0x", 0, true)]
    [TestCase("0x/1", 0, true)]
    [TestCase("1/0x", 0, false)]
    [TestCase("08", 0, false)]
    [TestCase("0x1G", 0, false)]
    [TestCase("1", 37, true)]
    [TestCase("a", 37, true)]
    [TestCase("Zz", 62, true)]
    [TestCase("1", 1, false)]
    [TestCase("1", 63, false)]
    [TestCase("1", -10, false)]
    public void TestRejectedRationals(string text, int numberBase, bool isAcceptedByMpfrDotNet)
    {
        bool IsSupported = ExactRationalText.TryParse(text, numberBase, isRational: true, out _, out _, out string Reason);
        bool IsAccepted = IsPassedToMpfrDotNet(numberBase) && TryCreateRational(text, numberBase, out _);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(IsSupported, Is.False);
        Assert.That(Reason, Is.Not.Empty);
        Assert.That(IsAccepted, Is.EqualTo(isAcceptedByMpfrDotNet), "MpfrDotNet");
    }

    [TestCase(" 1", 10, true)]
    [TestCase("+1", 10, false)]
    [TestCase("1/2", 10, false)]
    [TestCase("-", 10, false)]
    [TestCase("", 10, false)]
    [TestCase("0b101", 0, true)]
    [TestCase("0x", 0, true)]
    [TestCase("09", 0, false)]
    [TestCase("z", 37, false)]
    [TestCase("Z", 37, true)]
    public void TestRejectedIntegers(string text, int numberBase, bool isAcceptedByMpfrDotNet)
    {
        bool IsSupported = ExactRationalText.TryParse(text, numberBase, isRational: false, out _, out _, out string Reason);
        bool IsAccepted = IsPassedToMpfrDotNet(numberBase) && TryCreateInteger(text, numberBase, out _);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(IsSupported, Is.False);
        Assert.That(Reason, Is.Not.Empty);
        Assert.That(IsAccepted, Is.EqualTo(isAcceptedByMpfrDotNet), "MpfrDotNet");
    }

    private static void AssertSameRational(string text, int numberBase)
    {
        bool IsSupported = ExactRationalText.TryParse(text, numberBase, isRational: true, out BigInteger Numerator, out BigInteger Denominator, out string Reason);

        Assert.That(IsSupported, Is.True, $"\"{text}\" in base {numberBase}: {Reason}");

        string Expected = Denominator.IsOne ? Decimal(Numerator) : $"{Decimal(Numerator)}/{Decimal(Denominator)}";
        bool IsAccepted = TryCreateRational(text, numberBase, out string Value);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(IsAccepted, Is.True, $"\"{text}\" in base {numberBase} for MpfrDotNet");
        Assert.That(Value, Is.EqualTo(Expected), $"\"{text}\" in base {numberBase}");
    }

    private static void AssertSameInteger(string text, int numberBase)
    {
        bool IsSupported = ExactRationalText.TryParse(text, numberBase, isRational: false, out BigInteger Numerator, out BigInteger Denominator, out string Reason);

        Assert.That(IsSupported, Is.True, $"\"{text}\" in base {numberBase}: {Reason}");

        bool IsAccepted = TryCreateInteger(text, numberBase, out string Value);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Denominator.IsOne, Is.True);
        Assert.That(IsAccepted, Is.True, $"\"{text}\" in base {numberBase} for MpfrDotNet");
        Assert.That(Value, Is.EqualTo(Decimal(Numerator)), $"\"{text}\" in base {numberBase}");
    }

    private static bool IsPassedToMpfrDotNet(int numberBase)
        => numberBase is 0 or (>= 2 and <= 62);

    // The canonical value that MpfrDotNet gives, with the constructor with a base, and with the constructor without a base for base 10, which must agree.
    private static bool TryCreateRational(string text, int numberBase, out string value)
    {
        bool IsAccepted = TryCreateRationalWithBase(text, numberBase, out value);

        if (numberBase != ExactRationalText.DefaultBase)
            return IsAccepted;

        bool IsDefaultAccepted = TryCreateRationalWithDefaultBase(text, out string DefaultValue);

        Assert.That((IsDefaultAccepted, DefaultValue), Is.EqualTo((IsAccepted, value)), $"\"{text}\" with the default base");
        return IsAccepted;
    }

    private static bool TryCreateRationalWithBase(string text, int numberBase, out string value)
    {
        try
        {
            using mpq_t Rational = new(text, numberBase);

            value = Rational.ToString(ExactRationalText.DefaultBase);
            return true;
        }
        catch (Exception args) when (args is ArgumentException or DivideByZeroException)
        {
            value = string.Empty;
            return false;
        }
    }

    private static bool TryCreateRationalWithDefaultBase(string text, out string value)
    {
        try
        {
            using mpq_t Rational = new(text);

            value = Rational.ToString(ExactRationalText.DefaultBase);
            return true;
        }
        catch (Exception args) when (args is ArgumentException or DivideByZeroException)
        {
            value = string.Empty;
            return false;
        }
    }

    private static bool TryCreateInteger(string text, int numberBase, out string value)
    {
        bool IsAccepted = TryCreateIntegerWithBase(text, numberBase, out value);

        if (numberBase != ExactRationalText.DefaultBase)
            return IsAccepted;

        bool IsDefaultAccepted = TryCreateIntegerWithDefaultBase(text, out string DefaultValue);

        Assert.That((IsDefaultAccepted, DefaultValue), Is.EqualTo((IsAccepted, value)), $"\"{text}\" with the default base");
        return IsAccepted;
    }

    private static bool TryCreateIntegerWithBase(string text, int numberBase, out string value)
    {
        try
        {
            using mpz_t Integer = new(text, (uint)numberBase);

            value = Integer.ToString(ExactRationalText.DefaultBase);
            return true;
        }
        catch (ArgumentException)
        {
            value = string.Empty;
            return false;
        }
    }

    private static bool TryCreateIntegerWithDefaultBase(string text, out string value)
    {
        try
        {
            using mpz_t Integer = new(text);

            value = Integer.ToString(ExactRationalText.DefaultBase);
            return true;
        }
        catch (ArgumentException)
        {
            value = string.Empty;
            return false;
        }
    }

    // A number of 0 to about 40 decimal digits, zero one time in ten.
    private static BigInteger CreateNumber(SampleGenerator generator)
    {
        if (generator.Next(0, 10) == 0)
            return BigInteger.Zero;

        BigInteger Result = BigInteger.Zero;
        long PartCount = generator.Next(1, 5);

        for (long i = 0; i < PartCount; i++)
            Result = (Result * 10_000_000_000) + generator.Next(0, 10_000_000_000);

        return generator.Next(0, 2) == 0 ? Result : -Result;
    }

    // The digits of a natural number in a base, each letter in a random case, with up to two leading zeros.
    private static string Format(BigInteger value, int numberBase, SampleGenerator generator)
    {
        const string Digits = "0123456789abcdefghijklmnopqrstuvwxyz";

        StringBuilder Builder = new();
        BigInteger Remaining = value;

        do
        {
            char Digit = Digits[(int)(Remaining % numberBase)];

            _ = Builder.Insert(0, generator.Next(0, 2) == 0 ? Digit : char.ToUpperInvariant(Digit));
            Remaining /= numberBase;
        }
        while (!Remaining.IsZero);

        return $"{new string('0', (int)generator.Next(0, 3))}{Builder}";
    }

    private static string Decimal(BigInteger value)
        => value.ToString(CultureInfo.InvariantCulture);
}
