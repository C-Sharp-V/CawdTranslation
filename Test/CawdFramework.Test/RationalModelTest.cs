namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using CSharpV.Cawd.Translation;
using CSharpV.Cawd.Translation.Core;
using NUnit.Framework;

// These tests verify Dafny code written against the model of mpq_t and mpz_t in the framework library: what the model must let Dafny prove, since the
// arithmetic of MpfrDotNet is exact, and what it must not, since MpfrDotNet throws or doesn't guarantee it. A name between double angle brackets is
// replaced with the name that the translation library gives to a member.
[TestFixture]
[Category("Rational")]
internal class RationalModelTest
{
    private static readonly Regex PlaceholderRegex = new(@"<<(?<Name>\w+)>>", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    private static readonly Dictionary<string, string> MemberNameTable = new(StringComparer.Ordinal)
    {
        ["QAdd"] = Method("op_Addition(MpirDotNet.mpq_t,MpirDotNet.mpq_t)"),
        ["QSubtract"] = Method("op_Subtraction(MpirDotNet.mpq_t,MpirDotNet.mpq_t)"),
        ["QMultiply"] = Method("op_Multiply(MpirDotNet.mpq_t,MpirDotNet.mpq_t)"),
        ["QDivide"] = Method("op_Division(MpirDotNet.mpq_t,MpirDotNet.mpq_t)"),
        ["QNegate"] = Method("op_UnaryNegation(MpirDotNet.mpq_t)"),
        ["QLess"] = Method("op_LessThan(MpirDotNet.mpq_t,MpirDotNet.mpq_t)"),
        ["QLessOrEqual"] = Method("op_LessThanOrEqual(MpirDotNet.mpq_t,MpirDotNet.mpq_t)"),
        ["QEqual"] = Method("op_Equality(MpirDotNet.mpq_t,MpirDotNet.mpq_t)"),
        ["QLessInteger"] = Method("op_LessThan(MpirDotNet.mpq_t,MpirDotNet.mpz_t)"),
        ["QLessLong"] = Method("op_LessThan(MpirDotNet.mpq_t,System.Int64)"),
        ["QLessDouble"] = Method("op_LessThan(MpirDotNet.mpq_t,System.Double)"),
        ["QDoubleLess"] = Method("op_LessThan(System.Double,MpirDotNet.mpq_t)"),
        ["QNotEqualDouble"] = Method("op_Inequality(MpirDotNet.mpq_t,System.Double)"),
        ["QEqualDouble"] = Method("op_Equality(MpirDotNet.mpq_t,System.Double)"),
        ["QSign"] = Method("get_Sign"),
        ["QAbs"] = Method("Abs"),
        ["QInverse"] = Method("Inverse"),
        ["QEquals"] = Method("Equals(MpirDotNet.mpq_t)"),
        ["QCompare"] = Method("CompareTo(MpirDotNet.mpq_t)"),
        ["QCompareDouble"] = Method("CompareTo(System.Double)"),
        ["QNumerator"] = Method("GetNumerator"),
        ["QDenominator"] = Method("GetDenominator"),
        ["QFromLong"] = Method("op_Implicit(System.Int64)~MpirDotNet.mpq_t"),
        ["QFromDouble"] = Method("op_Implicit(System.Double)~MpirDotNet.mpq_t"),
        ["QToDouble"] = Method("op_Explicit(MpirDotNet.mpq_t)~System.Double"),
        ["QNew"] = Constructor("M:MpirDotNet.mpq_t.#ctor"),
        ["QNewFraction"] = Constructor("M:MpirDotNet.mpq_t.#ctor(System.Int64,System.UInt64)"),
        ["QNewObsolete"] = Constructor("M:MpirDotNet.mpq_t.#ctor(System.Int64,System.UInt64,System.Boolean)"),
        ["QNewIntegers"] = Constructor("M:MpirDotNet.mpq_t.#ctor(MpirDotNet.mpz_t,MpirDotNet.mpz_t)"),
        ["ZAdd"] = Method("op_Addition(MpirDotNet.mpz_t,MpirDotNet.mpz_t)"),
        ["ZAddLong"] = Method("op_Addition(MpirDotNet.mpz_t,System.Int64)"),
        ["ZIncrement"] = Method("op_Increment(MpirDotNet.mpz_t)"),
        ["ZLessInt"] = Method("op_LessThan(MpirDotNet.mpz_t,System.Int32)"),
        ["ZIntLess"] = Method("op_LessThan(System.Int32,MpirDotNet.mpz_t)"),
        ["ZEqualFloat"] = Method("op_Equality(MpirDotNet.mpz_t,System.Single)"),
        ["ZSign"] = Method("get_Sign"),
        ["ZCompare"] = Method("CompareTo(MpirDotNet.mpz_t)"),
        ["ZQuotient"] = Method("Quotient(MpirDotNet.mpz_t,MpirDotNet.Rounding)"),
        ["ZRemainder"] = Method("Remainder(MpirDotNet.mpz_t,MpirDotNet.Rounding)"),
        ["ZQuotientLong"] = Method("Quotient(System.UInt64,MpirDotNet.Rounding)"),
        ["ZTen"] = Method("get_Ten"),
        ["ZNegativeTen"] = Method("get_NegativeTen"),
        ["ZZero"] = Method("get_Zero"),
        ["ZFromDouble"] = Method("op_Implicit(System.Double)~MpirDotNet.mpz_t"),
        ["ZFromBigInteger"] = Method("op_Implicit(System.Numerics.BigInteger)~MpirDotNet.mpz_t"),
        ["ZToBigInteger"] = Method("op_Explicit(MpirDotNet.mpz_t)~System.Numerics.BigInteger"),
        ["ZToInt"] = Method("op_Explicit(MpirDotNet.mpz_t)~System.Int32"),
        ["ZToLong"] = Method("op_Explicit(MpirDotNet.mpz_t)~System.Int64"),
        ["ZToDouble"] = Method("op_Explicit(MpirDotNet.mpz_t)~System.Double"),
        ["ZNewDouble"] = Constructor("M:MpirDotNet.mpz_t.#ctor(System.Double)"),
        ["BigInteger"] = Builder.GetName(IdentifierKind.Datatype, "T:System.Numerics.BigInteger"),
    };

    [Test]
    public void TestProvable()
    {
        const string Source = """
            // The arithmetic is exact, unlike that of double.
            method Exact(a: rational, b: rational, c: rational)
                requires c != 0.0
            {
                assert rational.<<QSubtract>>(rational.<<QAdd>>(a, b), b) == a;
                assert rational.<<QMultiply>>(rational.<<QDivide>>(a, c), c) == a;
                assert rational.<<QAdd>>(a, rational.<<QNegate>>(a)) == rational.<<QNew>>();
                assert rational.<<QNewFraction>>(1, 3) * 3.0 == 1.0 && rational.<<QNewObsolete>>(-2, 6, false) == rational.<<QNewFraction>>(-1, 3);
                assert rational.<<QNewIntegers>>(6, 4) == 1.5;
                assert c.<<QInverse>>() * c == 1.0;
                assert rational.<<QFromLong>>(-3) == -3.0;
            }

            // MpfrDotNet orders null before any value.
            method NullOrder(x: rational)
            {
                assert rational.<<QLess>>(NoValue, HasValue(x)) && !rational.<<QLess>>(NoValue, NoValue);
                assert rational.<<QLessOrEqual>>(NoValue, NoValue) && rational.<<QEqual>>(NoValue, NoValue) && !rational.<<QEqual>>(HasValue(x), NoValue);
                assert rational.<<QLessLong>>(NoValue, -5) && rational.<<QLessInteger>>(NoValue, HasValue(0));
                assert !x.<<QEquals>>(NoValue) && x.<<QEquals>>(HasValue(x));
                assert x.<<QCompare>>(NoValue) > 0;
            }

            // A comparison with a double compares with its exact value: false for NaN, except !=, and an infinity is beyond any value. Null is before NaN.
            method Doubles(x: rational)
            {
                assert !rational.<<QLessDouble>>(HasValue(x), NaN) && !rational.<<QDoubleLess>>(NaN, HasValue(x)) && rational.<<QNotEqualDouble>>(HasValue(x), NaN);
                assert rational.<<QLessDouble>>(HasValue(x), PosInf) && rational.<<QDoubleLess>>(NegInf, HasValue(x));
                assert rational.<<QLessDouble>>(NoValue, NaN);
                assert rational.<<QEqualDouble>>(HasValue(0.5), Literal64(0.5, 1, -1)) && rational.<<QLessDouble>>(HasValue(0.25), Literal64(0.5, 1, -1));
                assert x.<<QCompareDouble>>(NaN) > 0 && x.<<QCompareDouble>>(PosInf) < 0;
                assert rational.<<QFromDouble>>(Literal64(0.5, 1, -1)) == 0.5;
            }

            // The sign of CompareTo is the sign of the difference.
            method Compare(a: rational, b: rational)
                requires a < b
            {
                assert a.<<QCompare>>(HasValue(b)) < 0 && b.<<QCompare>>(HasValue(a)) > 0 && a.<<QCompare>>(HasValue(a)) == 0;
                assert a.<<QSign>>() <= b.<<QSign>>();
                assert a.<<QAbs>>() >= 0.0;
            }

            // The numerator and the denominator give back the value, and the floor is the quotient toward negative infinity.
            method Fraction(x: rational)
            {
                var n := x.<<QNumerator>>();
                var d := x.<<QDenominator>>();
                assert d > 0;
                assert (n as int as real) / (d as int as real) == x as real;
                var q := n.<<ZQuotient>>(d, 2);
                var r := n.<<ZRemainder>>(d, 2);
                assert n == q * d + r && 0 <= r < d;
            }

            // The integer operations are exact, and the quotient and the remainder toward negative infinity are those of Dafny for a positive divisor.
            method Integers(a: integer, b: integer)
            {
                var m: integer := -7;
                assert m.<<ZQuotient>>(2, 2) == -4 && m.<<ZRemainder>>(2, 2) == 1 && m.<<ZQuotientLong>>(2, 2) == -4;
                assert integer.<<ZIncrement>>(a) == integer.<<ZAddLong>>(a, 1);
                assert integer.<<ZAdd>>(integer.<<ZTen>>(), integer.<<ZNegativeTen>>()) == integer.<<ZZero>>();
                assert integer.<<ZLessInt>>(NoValue, 0) && !integer.<<ZIntLess>>(0, NoValue);
                assert !integer.<<ZEqualFloat>>(HasValue(a), NaN) && integer.<<ZEqualFloat>>(HasValue(3), IntegerToFloat32(3));
                assert m.<<ZSign>>() == -1 && a.<<ZCompare>>(NoValue) > 0;
                assert a < b ==> a.<<ZCompare>>(HasValue(b)) < 0;
                assert integer.<<ZToInt>>(m) == -7;
                assert integer.<<ZToDouble>>(m) == Finite(-7.0);
                assert integer.<<ZFromDouble>>(Literal64(-2.5, -5, -1)) == -2 && integer.<<ZNewDouble>>(Literal64(2.5, 5, -1)) == 2;
            }

            // An integer converts to BigInteger and back exactly.
            method RoundTrip(b: <<BigInteger>>, z: integer)
            {
                assert integer.<<ZToBigInteger>>(integer.<<ZFromBigInteger>>(b)) == b;
                assert integer.<<ZFromBigInteger>>(integer.<<ZToBigInteger>>(z)) == z;
            }

            // The fraction of an integer value is the value over 1, so its floor is the value, which gives the floor of an integer value without nonlinear
            // reasoning.
            method IntegerFraction(k: int, x: rational)
                requires x as real == k as real
            {
                assert x.<<QDenominator>>() == 1 && x.<<QNumerator>>() as int == k;
                assert x.<<QNumerator>>().<<ZQuotient>>(x.<<QDenominator>>(), 2) as int == k;
            }

            // A small rational converts to a finite double.
            method ToDouble(x: rational)
                requires -1.0 < x < 1.0
            {
                assert rational.<<QToDouble>>(x).Finite?;
            }
            """;

        int ExitCode = Verify(Expand(Source), out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }

    [TestCase("method M(a: rational, b: rational) { var r := rational.<<QDivide>>(a, b); }", "function precondition could not be proved")]
    [TestCase("method M(a: rational) { var r := a.<<QInverse>>(); }", "function precondition could not be proved")]
    [TestCase("method M(n: int64, d: uint64) { var r := rational.<<QNewFraction>>(n, d); }", "function precondition could not be proved")]
    [TestCase("method M(d: float64) { var r := rational.<<QFromDouble>>(d); }", "function precondition could not be proved")]
    [TestCase("method M(d: float64) { var r := integer.<<ZFromDouble>>(d); }", "function precondition could not be proved")]
    [TestCase("method M(a: integer) { var q := a.<<ZQuotient>>(2, 0); }", "function precondition could not be proved")]
    [TestCase("method M(a: integer, b: integer) { var q := a.<<ZQuotient>>(b, 2); }", "function precondition could not be proved")]
    [TestCase("method M(a: integer) { var l := integer.<<ZToLong>>(a); }", "function precondition could not be proved")]
    [TestCase("method M(x: rational) requires x == 0.5 { assert x.<<QDenominator>>() == 2; }", "assertion might not hold")]
    [TestCase("method M(x: rational) requires x == 0.5 { assert x.<<QDenominator>>() == 1; }", "assertion might not hold")]
    [TestCase("method M(x: rational) requires x != 0.5 { assert x.<<QDenominator>>() == 1; }", "assertion might not hold")]
    [TestCase("method M(a: rational, b: rational) requires a < b { assert a.<<QCompare>>(HasValue(b)) == -1; }", "assertion might not hold")]
    [TestCase("method M(x: rational) { assert rational.<<QLessDouble>>(HasValue(x), NaN) || rational.<<QEqualDouble>>(HasValue(x), NaN); }", "assertion might not hold")]
    public void TestNotProvable(string source, string error)
    {
        int ExitCode = Verify(Expand(source), out string Output);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.Not.Zero);
        Assert.That(Output, Does.Contain(error));
    }

    private static string Method(string signature)
        => Builder.GetName(IdentifierKind.Method, signature);

    private static string Constructor(string id)
        => Builder.GetName(IdentifierKind.Constructor, id);

    private static string Expand(string source)
        => PlaceholderRegex.Replace(source, p => MemberNameTable[p.Groups["Name"].Value]);

    private static int Verify(string source, out string output)
        => EndToEnd.Verify(new TranslationResult { DafnyFiles = [new DafnyFile { Name = "Probe.dfy", Content = source }] }, out output);
}
