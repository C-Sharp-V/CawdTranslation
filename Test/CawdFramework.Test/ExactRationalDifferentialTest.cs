namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using CSharpV.Cawd.Translation;
using MpirDotNet;
using NUnit.Framework;

// These tests compare the translation of mpq_t and mpz_t with MpfrDotNet itself: for each operation whose result the model determines, such as a comparison,
// the sign of CompareTo, a floor division or an exact conversion, MpfrDotNet computes the result at run time, and Dafny must prove that the translation of
// the same C# expression has this result. Each assertion is a Debug.Assert in its own method, so that Dafny proves it alone (see FloatingPointDifferentialTest).
// A rounded conversion is checked here only where the model determines it, and against the rounding of the model by ExactRationalPropertyTest.
[TestFixture]
[Category("Rational")]
internal class ExactRationalDifferentialTest
{
    private const string TowardNegativeInfinity = "Rounding.TowardNegativeInfinity";

    private static readonly string[] ComparisonOperators = ["<", "<=", ">", ">=", "==", "!="];

    // The rationals compared with doubles: null, simple values, the exact value of 0.1 and its neighbors, a value beyond the largest double, and a negative
    // value nearer to zero than the smallest one.
    private static readonly string?[] ComparedRationals =
    [
        null, "0", "1/2", "-1/3", Exact(0.1), Offset(0.1, 1), Offset(0.1, -1), $"1{new string('0', 400)}", $"-1/1{new string('0', 400)}",
    ];

    private static readonly double[] ComparedDoubles =
    [
        double.NaN, double.PositiveInfinity, double.NegativeInfinity, 0, -0.0, 0.5, 0.1, double.MaxValue, double.Epsilon,
    ];

    private static readonly string?[] OrderedRationals = [null, "-1/3", "0", "1/2"];

    private static readonly string?[] OrderedIntegers = [null, "-1", "0", "1"];

    private static readonly long[] OrderedLongs = [long.MinValue, -1, 0];

    private static readonly string?[] ComparedIntegers = [null, "0", "3", "-1152921504606846976", "9007199254740993", Power(128)];

    private static readonly double[] IntegerComparedDoubles =
    [
        double.NaN, double.PositiveInfinity, double.NegativeInfinity, 3, 2.5, 9007199254740992, Math.ScaleB(1, 128),
    ];

    private static readonly float[] IntegerComparedSingles =
    [
        float.NaN, float.PositiveInfinity, 3, 2.5f, 16777216, float.MaxValue,
    ];

    private static readonly string[] Dividends =
    [
        "-7", "7", "-1", "0", "6", "-6", "1", "-1000000000000000000000000000007", "1000000000000000000000000000007", "-18446744073709551616",
    ];

    private static readonly string[] Divisors = ["1", "2", "3", "7", "100000000000000000003", "18446744073709551617"];

    // The comparisons of a rational and a double, with the rational on the left.
    [Test]
    public void TestRationalDoubleComparisons()
    {
        List<(string Condition, bool IsTrue)> AssertionList = [];

        foreach (string? X in ComparedRationals)
        {
            foreach (double D in ComparedDoubles)
            {
                using mpq_t? Value = CreateRational(X);

                foreach (string Operator in ComparisonOperators)
                    AssertionList.Add(($"{RationalSource(X)} {Operator} {DoubleSource(D)}", Compare(Value, Operator, D)));
            }
        }

        AssertProven(AssertionList);
    }

    // The comparisons of a double and a rational, with the rational on the right.
    [Test]
    public void TestDoubleRationalComparisons()
    {
        List<(string Condition, bool IsTrue)> AssertionList = [];

        foreach (string? X in ComparedRationals)
        {
            foreach (double D in ComparedDoubles)
            {
                using mpq_t? Value = CreateRational(X);

                foreach (string Operator in ComparisonOperators)
                    AssertionList.Add(($"{DoubleSource(D)} {Operator} {RationalSource(X)}", Compare(D, Operator, Value)));
            }
        }

        AssertProven(AssertionList);
    }

    // The comparisons of an integer with a double, on both sides.
    [Test]
    public void TestIntegerDoubleComparisons()
    {
        List<(string Condition, bool IsTrue)> AssertionList = [];

        foreach (string? Z in ComparedIntegers)
        {
            foreach (double D in IntegerComparedDoubles)
            {
                using mpz_t? Value = CreateInteger(Z);

                foreach (string Operator in ComparisonOperators)
                {
                    AssertionList.Add(($"{IntegerSource(Z)} {Operator} {DoubleSource(D)}", Compare(Value, Operator, D)));
                    AssertionList.Add(($"{DoubleSource(D)} {Operator} {IntegerSource(Z)}", Compare(D, Operator, Value)));
                }
            }
        }

        AssertProven(AssertionList);
    }

    // The comparisons of an integer with a float, on both sides.
    [Test]
    public void TestIntegerSingleComparisons()
    {
        List<(string Condition, bool IsTrue)> AssertionList = [];

        foreach (string? Z in ComparedIntegers)
        {
            foreach (float F in IntegerComparedSingles)
            {
                using mpz_t? Value = CreateInteger(Z);

                foreach (string Operator in ComparisonOperators)
                {
                    AssertionList.Add(($"{IntegerSource(Z)} {Operator} {SingleSource(F)}", Compare(Value, Operator, F)));
                    AssertionList.Add(($"{SingleSource(F)} {Operator} {IntegerSource(Z)}", Compare(F, Operator, Value)));
                }
            }
        }

        AssertProven(AssertionList);
    }

    // The order of null, before any value, with the comparisons of two rationals, of a rational and an integer, of two integers, of a rational and a long,
    // and of an integer and an int, and Equals with null.
    [Test]
    public void TestNullOrder()
    {
        List<(string Condition, bool IsTrue)> AssertionList = [];

        foreach (string? X in OrderedRationals)
        {
            foreach (string? Y in OrderedRationals)
                AddRationalComparisons(AssertionList, X, Y);

            foreach (string? Z in OrderedIntegers)
                AddRationalIntegerComparisons(AssertionList, X, Z);

            foreach (long L in OrderedLongs)
                AddRationalLongComparisons(AssertionList, X, L);

            if (X is not null)
                AddRationalEquals(AssertionList, X);
        }

        foreach (string? Z in OrderedIntegers)
        {
            foreach (string? W in OrderedIntegers)
                AddIntegerComparisons(AssertionList, Z, W);

            if (Z is not null)
                AddIntegerEquals(AssertionList, Z);
        }

        AssertProven(AssertionList);
    }

    // The sign of CompareTo, which is all that MpfrDotNet specifies, with null, NaN and the infinities.
    [Test]
    public void TestCompareToSigns()
    {
        List<(string Condition, bool IsTrue)> AssertionList = [];

        foreach (string X in ComparedRationals.OfType<string>())
            AddRationalSigns(AssertionList, X);

        foreach (string Z in ComparedIntegers.OfType<string>())
            AddIntegerSigns(AssertionList, Z);

        AssertProven(AssertionList);
    }

    private static void AddRationalSigns(List<(string Condition, bool IsTrue)> assertionList, string x)
    {
        using mpq_t Value = new(x);

        foreach (double D in ComparedDoubles)
            AddSign(assertionList, $"{RationalSource(x)}.CompareTo({DoubleSource(D)})", Value.CompareTo(D));

        foreach (string? Y in OrderedRationals)
        {
            using mpq_t? Other = CreateRational(Y);

            AddSign(assertionList, $"{RationalSource(x)}.CompareTo({RationalSource(Y)})", Value.CompareTo(Other));
        }

        foreach (string? Z in OrderedIntegers)
        {
            using mpz_t? Other = CreateInteger(Z);

            AddSign(assertionList, $"{RationalSource(x)}.CompareTo({IntegerSource(Z)})", Value.CompareTo(Other));
        }

        foreach (long L in (long[])[long.MinValue, -1, 0, long.MaxValue])
            AddSign(assertionList, $"{RationalSource(x)}.CompareTo({LongSource(L)})", Value.CompareTo(L));

        foreach (ulong U in (ulong[])[0, 1, ulong.MaxValue])
            AddSign(assertionList, $"{RationalSource(x)}.CompareTo({U.ToString(CultureInfo.InvariantCulture)}UL)", Value.CompareTo(U));
    }

    private static void AddIntegerSigns(List<(string Condition, bool IsTrue)> assertionList, string z)
    {
        using mpz_t Value = new(z);

        foreach (double D in IntegerComparedDoubles)
            AddSign(assertionList, $"{IntegerSource(z)}.CompareTo({DoubleSource(D)})", Value.CompareTo(D));

        foreach (float F in IntegerComparedSingles)
            AddSign(assertionList, $"{IntegerSource(z)}.CompareTo({SingleSource(F)})", Value.CompareTo(F));

        foreach (string? W in ComparedIntegers)
        {
            using mpz_t? Other = CreateInteger(W);

            AddSign(assertionList, $"{IntegerSource(z)}.CompareTo({IntegerSource(W)})", Value.CompareTo(Other));
        }

        foreach (long L in (long[])[long.MinValue, 3, long.MaxValue])
            AddSign(assertionList, $"{IntegerSource(z)}.CompareTo({LongSource(L)})", Value.CompareTo(L));

        foreach (ulong U in (ulong[])[0, 3, ulong.MaxValue])
            AddSign(assertionList, $"{IntegerSource(z)}.CompareTo({U.ToString(CultureInfo.InvariantCulture)}UL)", Value.CompareTo(U));
    }

    // Quotient and Remainder toward negative infinity, with a positive divisor, an mpz_t or a ulong, for dividends of both signs.
    [Test]
    public void TestFloorDivision()
    {
        List<(string Condition, bool IsTrue)> AssertionList = [];

        foreach (string A in Dividends)
        {
            using mpz_t Dividend = new(A);

            foreach (string B in Divisors)
            {
                using mpz_t Divisor = new(B);
                using mpz_t Quotient = Dividend.Quotient(Divisor, Rounding.TowardNegativeInfinity);
                using mpz_t Remainder = Dividend.Remainder(Divisor, Rounding.TowardNegativeInfinity);

                AssertionList.Add(($"{IntegerSource(A)}.Quotient({IntegerSource(B)}, {TowardNegativeInfinity}) == {IntegerSource(Text(Quotient))}", true));
                AssertionList.Add(($"{IntegerSource(A)}.Remainder({IntegerSource(B)}, {TowardNegativeInfinity}) == {IntegerSource(Text(Remainder))}", true));

                if (!ulong.TryParse(B, NumberStyles.None, CultureInfo.InvariantCulture, out ulong Small))
                    continue;

                using mpz_t SmallQuotient = Dividend.Quotient(Small, Rounding.TowardNegativeInfinity);
                using mpz_t SmallRemainder = Dividend.Remainder(Small, Rounding.TowardNegativeInfinity);

                AssertionList.Add(($"{IntegerSource(A)}.Quotient({B}UL, {TowardNegativeInfinity}) == {IntegerSource(Text(SmallQuotient))}", true));
                AssertionList.Add(($"{IntegerSource(A)}.Remainder({B}UL, {TowardNegativeInfinity}) == {IntegerSource(Text(SmallRemainder))}", true));
            }
        }

        AssertProven(AssertionList);
    }

    // The conversions of rationals and integers to double and float: the exact value if it is representable, an infinity at or beyond the overflow threshold,
    // and otherwise a finite value, which the model doesn't determine further. And the exact conversions of doubles and floats to rationals, their
    // truncation to integers, and the round trip of an integer through BigInteger.
    [Test]
    public void TestConversions()
    {
        List<(string Condition, bool IsTrue)> AssertionList = [];

        foreach (Rational X in ExactRationalPropertyTest.EdgeRationals)
        {
            string Text = $"{X.Numerator}/{X.Denominator}";
            using mpq_t Value = new(Text);

            AddRounded(AssertionList, $"(double){RationalSource(Text)}", X, (double)Value, isSingle: false);
            AddRounded(AssertionList, $"(float){RationalSource(Text)}", X, (float)Value, isSingle: true);
        }

        foreach (BigInteger N in ExactRationalPropertyTest.EdgeIntegers)
        {
            string Text = N.ToString(CultureInfo.InvariantCulture);
            using mpz_t Value = new(Text);
            Rational X = new(N, BigInteger.One);

            AddRounded(AssertionList, $"(double){IntegerSource(Text)}", X, (double)Value, isSingle: false);
            AddRounded(AssertionList, $"(float){IntegerSource(Text)}", X, (float)Value, isSingle: true);
            AssertionList.Add(($"(mpz_t)(BigInteger){IntegerSource(Text)} == {IntegerSource(Text)}", true));
        }

        foreach (double D in ExactRationalPropertyTest.EdgeDoubles)
        {
            using mpq_t Exact = new(D);
            using mpq_t Converted = D;
            using mpz_t Truncated = new(D);
            using mpz_t ConvertedInteger = D;

            AssertionList.Add(($"new mpq_t({DoubleSource(D)}) == {RationalSource(Text(Exact))}", true));
            AssertionList.Add(($"(mpq_t){DoubleSource(D)} == {RationalSource(Text(Converted))}", true));
            AssertionList.Add(($"new mpz_t({DoubleSource(D)}) == {IntegerSource(Text(Truncated))}", true));
            AssertionList.Add(($"(mpz_t){DoubleSource(D)} == {IntegerSource(Text(ConvertedInteger))}", true));

            float F = (float)D;

            if (!float.IsFinite(F))
                continue;

            using mpq_t ExactSingle = F;
            using mpz_t TruncatedSingle = F;

            AssertionList.Add(($"(mpq_t){SingleSource(F)} == {RationalSource(Text(ExactSingle))}", true));
            AssertionList.Add(($"(mpz_t){SingleSource(F)} == {IntegerSource(Text(TruncatedSingle))}", true));
        }

        AssertProven(AssertionList);
    }

    // A rounded result whose value the model determines: an infinity, or a representable value. Otherwise, only that it is finite.
    private static void AddRounded(List<(string Condition, bool IsTrue)> assertionList, string expression, Rational exact, double result, bool isSingle)
    {
        string Type = isSingle ? "float" : "double";
        string Result = isSingle ? SingleSource((float)result) : DoubleSource(result);

        if (!double.IsFinite(result))
            assertionList.Add(($"{expression} == {Result}", true));
        else if (Rational.FromDouble(result) == exact)
            assertionList.Add(($"{expression} == {Result}", true));
        else
            assertionList.Add(($"{Type}.IsFinite({expression})", true));
    }

    private static void AddRationalComparisons(List<(string Condition, bool IsTrue)> assertionList, string? x, string? y)
    {
        using mpq_t? Left = CreateRational(x);
        using mpq_t? Right = CreateRational(y);

        foreach (string Operator in ComparisonOperators)
            assertionList.Add(($"{RationalSource(x)} {Operator} {RationalSource(y)}", Compare(Left, Operator, Right)));
    }

    private static void AddRationalIntegerComparisons(List<(string Condition, bool IsTrue)> assertionList, string? x, string? z)
    {
        using mpq_t? Left = CreateRational(x);
        using mpz_t? Right = CreateInteger(z);

        foreach (string Operator in ComparisonOperators)
            assertionList.Add(($"{RationalSource(x)} {Operator} {IntegerSource(z)}", Compare(Left, Operator, Right)));
    }

    private static void AddRationalLongComparisons(List<(string Condition, bool IsTrue)> assertionList, string? x, long l)
    {
        using mpq_t? Value = CreateRational(x);

        foreach (string Operator in ComparisonOperators)
        {
            assertionList.Add(($"{RationalSource(x)} {Operator} {LongSource(l)}", Compare(Value, Operator, l)));
            assertionList.Add(($"{LongSource(l)} {Operator} {RationalSource(x)}", Compare(l, Operator, Value)));
        }
    }

    // The comparisons of two integers, and of an integer with the int 0.
    private static void AddIntegerComparisons(List<(string Condition, bool IsTrue)> assertionList, string? z, string? w)
    {
        using mpz_t? Left = CreateInteger(z);
        using mpz_t? Right = CreateInteger(w);

        foreach (string Operator in ComparisonOperators)
        {
            assertionList.Add(($"{IntegerSource(z)} {Operator} {IntegerSource(w)}", Compare(Left, Operator, Right)));

            if (w is null)
            {
                assertionList.Add(($"{IntegerSource(z)} {Operator} 0", Compare(Left, Operator, 0)));
                assertionList.Add(($"0 {Operator} {IntegerSource(z)}", Compare(0, Operator, Left)));
            }
        }
    }

    private static void AddRationalEquals(List<(string Condition, bool IsTrue)> assertionList, string x)
    {
        using mpq_t Value = new(x);
        using mpq_t Same = new(x);

        assertionList.Add(($"{RationalSource(x)}.Equals((mpq_t?)null)", Value.Equals(null)));
        assertionList.Add(($"{RationalSource(x)}.Equals({RationalSource(x)})", Value.Equals(Same)));
    }

    private static void AddIntegerEquals(List<(string Condition, bool IsTrue)> assertionList, string z)
    {
        using mpz_t Value = new(z);
        using mpz_t Same = new(z);

        assertionList.Add(($"{IntegerSource(z)}.Equals((mpz_t?)null)", Value.Equals(null)));
        assertionList.Add(($"{IntegerSource(z)}.Equals({IntegerSource(z)})", Value.Equals(Same)));
    }

    private static void AddSign(List<(string Condition, bool IsTrue)> assertionList, string comparison, int result)
        => assertionList.Add(($"{comparison} {(result < 0 ? "<" : result > 0 ? ">" : "==")} 0", true));

    private static bool Compare(mpq_t? x, string comparison, double y)
        => comparison switch
        {
            "<" => x < y,
            "<=" => x <= y,
            ">" => x > y,
            ">=" => x >= y,
            "==" => x == y,
            _ => x != y,
        };

    private static bool Compare(double x, string comparison, mpq_t? y)
        => comparison switch
        {
            "<" => x < y,
            "<=" => x <= y,
            ">" => x > y,
            ">=" => x >= y,
            "==" => x == y,
            _ => x != y,
        };

    private static bool Compare(mpq_t? x, string comparison, mpq_t? y)
        => comparison switch
        {
            "<" => x < y,
            "<=" => x <= y,
            ">" => x > y,
            ">=" => x >= y,
            "==" => x == y,
            _ => x != y,
        };

    private static bool Compare(mpq_t? x, string comparison, mpz_t? y)
        => comparison switch
        {
            "<" => x < y,
            "<=" => x <= y,
            ">" => x > y,
            ">=" => x >= y,
            "==" => x == y,
            _ => x != y,
        };

    private static bool Compare(mpq_t? x, string comparison, long y)
        => comparison switch
        {
            "<" => x < y,
            "<=" => x <= y,
            ">" => x > y,
            ">=" => x >= y,
            "==" => x == y,
            _ => x != y,
        };

    private static bool Compare(long x, string comparison, mpq_t? y)
        => comparison switch
        {
            "<" => x < y,
            "<=" => x <= y,
            ">" => x > y,
            ">=" => x >= y,
            "==" => x == y,
            _ => x != y,
        };

    private static bool Compare(mpz_t? x, string comparison, mpz_t? y)
        => comparison switch
        {
            "<" => x < y,
            "<=" => x <= y,
            ">" => x > y,
            ">=" => x >= y,
            "==" => x == y,
            _ => x != y,
        };

    private static bool Compare(mpz_t? x, string comparison, int y)
        => comparison switch
        {
            "<" => x < y,
            "<=" => x <= y,
            ">" => x > y,
            ">=" => x >= y,
            "==" => x == y,
            _ => x != y,
        };

    private static bool Compare(int x, string comparison, mpz_t? y)
        => comparison switch
        {
            "<" => x < y,
            "<=" => x <= y,
            ">" => x > y,
            ">=" => x >= y,
            "==" => x == y,
            _ => x != y,
        };

    private static bool Compare(mpz_t? x, string comparison, double y)
        => comparison switch
        {
            "<" => x < y,
            "<=" => x <= y,
            ">" => x > y,
            ">=" => x >= y,
            "==" => x == y,
            _ => x != y,
        };

    private static bool Compare(double x, string comparison, mpz_t? y)
        => comparison switch
        {
            "<" => x < y,
            "<=" => x <= y,
            ">" => x > y,
            ">=" => x >= y,
            "==" => x == y,
            _ => x != y,
        };

    private static bool Compare(mpz_t? x, string comparison, float y)
        => comparison switch
        {
            "<" => x < y,
            "<=" => x <= y,
            ">" => x > y,
            ">=" => x >= y,
            "==" => x == y,
            _ => x != y,
        };

    private static bool Compare(float x, string comparison, mpz_t? y)
        => comparison switch
        {
            "<" => x < y,
            "<=" => x <= y,
            ">" => x > y,
            ">=" => x >= y,
            "==" => x == y,
            _ => x != y,
        };

    private static mpq_t? CreateRational(string? text)
        => text is null ? null : new mpq_t(text);

    private static mpz_t? CreateInteger(string? text)
        => text is null ? null : new mpz_t(text);

    // The exact value of a double, and this value offset by a tiny amount.
    private static string Exact(double value)
    {
        Rational Exact = Rational.FromDouble(value);

        return $"{Exact.Numerator}/{Exact.Denominator}";
    }

    private static string Offset(double value, int sign)
    {
        Rational Offset = Rational.FromDouble(value) + new Rational(sign, BigInteger.Pow(10, 40));

        return $"{Offset.Numerator}/{Offset.Denominator}";
    }

    private static string Power(int exponent)
        => BigInteger.Pow(2, exponent).ToString(CultureInfo.InvariantCulture);

    private static string Text(mpq_t value)
        => value.ToString(10);

    private static string Text(mpz_t value)
        => value.ToString(10);

    private static string RationalSource(string? text)
        => text is null ? "(mpq_t?)null" : $"new mpq_t(\"{text}\")";

    private static string IntegerSource(string? text)
        => text is null ? "(mpz_t?)null" : $"new mpz_t(\"{text}\")";

    private static string LongSource(long value)
        => value == long.MinValue ? "long.MinValue" : value == long.MaxValue ? "long.MaxValue" : $"({value.ToString(CultureInfo.InvariantCulture)}L)";

    private static string DoubleSource(double value)
        => double.IsNaN(value) ? "double.NaN"
            : double.IsPositiveInfinity(value) ? "double.PositiveInfinity"
            : double.IsNegativeInfinity(value) ? "double.NegativeInfinity"
            : $"({value.ToString("R", CultureInfo.InvariantCulture)}D)";

    private static string SingleSource(float value)
        => float.IsNaN(value) ? "float.NaN"
            : float.IsPositiveInfinity(value) ? "float.PositiveInfinity"
            : float.IsNegativeInfinity(value) ? "float.NegativeInfinity"
            : $"({value.ToString("R", CultureInfo.InvariantCulture)}F)";

    // The assertions are translated as Debug.Assert in methods of a class, each in its own method, and the translation is verified with Dafny.
    private static void AssertProven(List<(string Condition, bool IsTrue)> assertionList)
    {
        StringBuilder Builder = new();

        _ = Builder.Append("""
            #nullable enable
            namespace Sample;

            using System.Diagnostics;
            using System.Numerics;
            using MpirDotNet;

            public static class Differential
            {

            """);

        for (int i = 0; i < assertionList.Count; i++)
        {
            (string Condition, bool IsTrue) = assertionList[i];
            string Assertion = IsTrue ? Condition : $"!({Condition})";

            _ = Builder.Append(CultureInfo.InvariantCulture, $"    /// <nothrow/>\n    public static void Check{i}()\n    {{\n        Debug.Assert({Assertion});\n    }}\n\n");
        }

        _ = Builder.Append("}\n");

        TranslationResult Result = EndToEnd.TranslateWithMpfrDotNet(Builder.ToString());

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), $"{Result.UnsupportedFeature.Message} {Result.UnsupportedFeature.Location.GetLineSpan()}");

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }
}
