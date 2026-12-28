namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// These tests translate code that uses mpq_t and mpz_t of MpfrDotNet, with the framework embedded in the translation library. A name between double angle
// brackets is replaced with the name that the translation library gives to a member of mpq_t or mpz_t, and a parameter name between braces with the name of
// the parameter of Run.
[TestFixture]
internal class ExactRationalTest
{
    private const string RunId = "M:My.Shape.Run(MpirDotNet.mpq_t,MpirDotNet.mpq_t,MpirDotNet.mpz_t,System.Int64,System.Double)";
    private const string Rational = "MpirDotNet.mpq_t";
    private const string Integer = "MpirDotNet.mpz_t";

    private static readonly string[] ParameterNames = ["x", "y", "z", "l", "d"];

    private static readonly Regex PlaceholderRegex = new(@"<<(?<Name>\w+)>>", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    private static readonly Dictionary<string, string> MemberNameTable = new(StringComparer.Ordinal)
    {
        ["QAdd"] = Method($"op_Addition({Rational},{Rational})"),
        ["QSubtract"] = Method($"op_Subtraction({Rational},{Rational})"),
        ["QDivide"] = Method($"op_Division({Rational},{Rational})"),
        ["QNegate"] = Method($"op_UnaryNegation({Rational})"),
        ["QLessLong"] = Method($"op_LessThan({Rational},System.Int64)"),
        ["QLessOrEqualLong"] = Method($"op_LessThanOrEqual({Rational},System.Int64)"),
        ["QEqual"] = Method($"op_Equality({Rational},{Rational})"),
        ["QNotEqualInteger"] = Method($"op_Inequality({Rational},{Integer})"),
        ["QDoubleGreater"] = Method($"op_GreaterThan(System.Double,{Rational})"),
        ["QSign"] = Method("get_Sign"),
        ["QAbs"] = Method("Abs"),
        ["QInverse"] = Method("Inverse"),
        ["QEquals"] = Method($"Equals({Rational})"),
        ["QIsEqualTo"] = Method($"IsEqualTo({Rational})"),
        ["QCompare"] = Method($"CompareTo({Rational})"),
        ["QNumerator"] = Method("GetNumerator"),
        ["QDenominator"] = Method("GetDenominator"),
        ["QFromLong"] = Method($"op_Implicit(System.Int64)~{Rational}"),
        ["QFromInt"] = Method($"op_Implicit(System.Int32)~{Rational}"),
        ["QFromDouble"] = Method($"op_Implicit(System.Double)~{Rational}"),
        ["QToDouble"] = Method($"op_Explicit({Rational})~System.Double"),
        ["QToFloat"] = Method($"op_Explicit({Rational})~System.Single"),
        ["QNew"] = Constructor($"M:{Rational}.#ctor"),
        ["QNewFraction"] = Constructor($"M:{Rational}.#ctor(System.Int64,System.UInt64)"),
        ["QNewObsolete"] = Constructor($"M:{Rational}.#ctor(System.Int64,System.UInt64,System.Boolean)"),
        ["QNewIntegers"] = Constructor($"M:{Rational}.#ctor({Integer},{Integer})"),
        ["QNewInteger"] = Constructor($"M:{Rational}.#ctor({Integer})"),
        ["QNewDouble"] = Constructor($"M:{Rational}.#ctor(System.Double)"),
        ["QNewLong"] = Constructor($"M:{Rational}.#ctor(System.Int64)"),
        ["ZAdd"] = Method($"op_Addition({Integer},{Integer})"),
        ["ZAddLong"] = Method($"op_Addition({Integer},System.Int64)"),
        ["ZMultiplyLong"] = Method($"op_Multiply({Integer},System.Int64)"),
        ["ZIncrement"] = Method($"op_Increment({Integer})"),
        ["ZDecrement"] = Method($"op_Decrement({Integer})"),
        ["ZQuotient"] = Method($"Quotient({Integer},MpirDotNet.Rounding)"),
        ["ZRemainderLong"] = Method("Remainder(System.UInt64,MpirDotNet.Rounding)"),
        ["ZTen"] = Method("get_Ten"),
        ["ZToLong"] = Method($"op_Explicit({Integer})~System.Int64"),
        ["ZToBigInteger"] = Method($"op_Explicit({Integer})~System.Numerics.BigInteger"),
        ["ZFromBigInteger"] = Method($"op_Implicit(System.Numerics.BigInteger)~{Integer}"),
        ["ZFromDouble"] = Method($"op_Implicit(System.Double)~{Integer}"),
        ["ZNewDouble"] = Constructor($"M:{Integer}.#ctor(System.Double)"),
        ["ZNewInt"] = Constructor($"M:{Integer}.#ctor(System.Int32)"),
    };

    [Test]
    public void TestTypes()
    {
        string Content = TranslateContent("mpq_t", "=> x;");
        string Run = Names.Get(IdentifierKind.Method, RunId[(RunId.IndexOf(".Run(", StringComparison.Ordinal) + 1)..]);

        Assert.That(Content, Does.Contain(Expand($"function {Run}({{x}}: rational, {{y}}: Nullable<rational>, {{z}}: integer, {{l}}: int64, {{d}}: float64): rational")));
    }

    [Test]
    public void TestNullableDisabled()
    {
        const string Source = """
            #nullable disable
            namespace My
            {
                using MpirDotNet;

                public class Shape
                {
                    /// <nothrow/>
                    public mpz_t Run(mpz_t z) => z + z;
                }
            }
            """;

        string Parameter = Names.Get(IdentifierKind.Parameter, $"M:My.Shape.Run({Integer})/z");
        string Content = TranslateSource(Source);

        Assert.That(Content, Does.Contain(Expand($"({Parameter}: Nullable<integer>): Nullable<integer>")));
        Assert.That(Content, Does.Contain(Expand($"HasValue(integer.<<ZAdd>>({Parameter}.Value, {Parameter}.Value))")));
    }

    [TestCase("mpq_t", "x + x", "rational.<<QAdd>>({x}, {x})")]
    [TestCase("mpq_t", "x - x / x", "rational.<<QSubtract>>({x}, rational.<<QDivide>>({x}, {x}))")]
    [TestCase("mpq_t", "-x", "rational.<<QNegate>>({x})")]
    [TestCase("bool", "x < l", "rational.<<QLessLong>>(HasValue({x}), {l})")]
    [TestCase("bool", "x <= 2", "rational.<<QLessOrEqualLong>>(HasValue({x}), 2)")]
    [TestCase("bool", "x == y", "rational.<<QEqual>>(HasValue({x}), {y})")]
    [TestCase("bool", "x != z", "rational.<<QNotEqualInteger>>(HasValue({x}), HasValue({z}))")]
    [TestCase("bool", "d > x", "rational.<<QDoubleGreater>>({d}, HasValue({x}))")]
    [TestCase("bool", "1.5 > x", "rational.<<QDoubleGreater>>(Literal64(1.5, 3, -1), HasValue({x}))")]
    [TestCase("mpq_t", "x + y!", "rational.<<QAdd>>({x}, {y}.Value)")]
    [TestCase("mpz_t", "z * 2", "integer.<<ZMultiplyLong>>({z}, 2)")]
    [TestCase("mpz_t", "z + z", "integer.<<ZAdd>>({z}, {z})")]
    public void TestOperators(string type, string expression, string expected)
        => Assert.That(TranslateExpression(type, expression), Is.EqualTo(Expand(expected)));

    [TestCase("int", "x.Sign", "{x}.<<QSign>>()")]
    [TestCase("mpq_t", "x.Abs()", "{x}.<<QAbs>>()")]
    [TestCase("mpq_t", "x.Inverse()", "{x}.<<QInverse>>()")]
    [TestCase("int", "x.CompareTo(y)", "{x}.<<QCompare>>({y})")]
    [TestCase("bool", "x.Equals(x)", "{x}.<<QEquals>>(HasValue({x}))")]
    [TestCase("bool", "x.IsEqualTo(x)", "{x}.<<QIsEqualTo>>({x})")]
    [TestCase("mpz_t", "x.GetNumerator().Quotient(x.GetDenominator(), Rounding.TowardNegativeInfinity)", "{x}.<<QNumerator>>().<<ZQuotient>>({x}.<<QDenominator>>(), 2)")]
    [TestCase("mpz_t", "z.Remainder(3UL, Rounding.TowardNegativeInfinity)", "{z}.<<ZRemainderLong>>(3, 2)")]
    [TestCase("mpz_t", "mpz_t.Ten", "integer.<<ZTen>>()")]
    public void TestMembers(string type, string expression, string expected)
        => Assert.That(TranslateExpression(type, expression), Is.EqualTo(Expand(expected)));

    [TestCase("int", "y!.Sign", "{y}.Value.<<QSign>>()")]
    [TestCase("bool", "y is null", "{y}.NoValue?")]
    [TestCase("bool", "y is not null", "!({y}.NoValue?)")]
    [TestCase("mpq_t", "y ?? x", "(if {y}.HasValue? then {y}.Value else {x})")]
    [TestCase("mpq_t?", "y ?? null", "(if {y}.HasValue? then {y} else NoValue)")]
    [TestCase("mpq_t", "x ?? x.Abs()", "{x}")]
    [TestCase("mpq_t?", "x", "HasValue({x})")]
    [TestCase("mpq_t?", "null", "NoValue")]
    [TestCase("mpq_t?", "default", "NoValue")]
    [TestCase("mpq_t", "y!", "{y}.Value")]
    [TestCase("mpq_t?", "l > 0 ? x : y", "(if ({l} > 0) then HasValue({x}) else {y})")]
    [TestCase("int?", "y?.Sign", "(if {y}.HasValue? then HasValue({y}.Value.<<QSign>>()) else NoValue)")]
    [TestCase("mpq_t?", "y?.Abs()", "(if {y}.HasValue? then HasValue({y}.Value.<<QAbs>>()) else NoValue)")]
    public void TestNullable(string type, string expression, string expected)
        => Assert.That(TranslateExpression(type, expression), Is.EqualTo(Expand(expected)));

    [TestCase("mpq_t", "new mpq_t()", "rational.<<QNew>>()")]
    [TestCase("mpq_t", "new(1, 100UL)", "rational.<<QNewFraction>>(1, 100)")]
    [TestCase("mpq_t", "new mpq_t(z, z)", "rational.<<QNewIntegers>>({z}, {z})")]
    [TestCase("mpq_t", "new mpq_t(z)", "rational.<<QNewInteger>>({z})")]
    [TestCase("mpq_t", "new mpq_t(l)", "rational.<<QNewLong>>({l})")]
    [TestCase("mpq_t", "new mpq_t(0.5)", "rational.<<QNewDouble>>(Literal64(0.5, 1, -1))")]
    [TestCase("mpq_t", "new mpq_t(1, 2UL, true)", "rational.<<QNewObsolete>>(1, 2, true)")]
    [TestCase("mpz_t", "new mpz_t(d)", "integer.<<ZNewDouble>>({d})")]
    [TestCase("mpz_t", "new(3)", "integer.<<ZNewInt>>(3)")]
    [TestCase("mpq_t", "l", "rational.<<QFromLong>>({l})")]
    [TestCase("mpq_t", "d", "rational.<<QFromDouble>>({d})")]
    [TestCase("mpq_t", "0.25", "rational.<<QFromDouble>>(Literal64(0.25, 1, -2))")]
    [TestCase("double", "(double)x", "rational.<<QToDouble>>({x})")]
    [TestCase("float", "(float)x", "rational.<<QToFloat>>({x})")]
    [TestCase("mpz_t", "d", "integer.<<ZFromDouble>>({d})")]
    [TestCase("long", "(long)z", "integer.<<ZToLong>>({z})")]
    [TestCase("System.Numerics.BigInteger", "(System.Numerics.BigInteger)z", "integer.<<ZToBigInteger>>({z})")]
    [TestCase("mpz_t", "(System.Numerics.BigInteger)z", "integer.<<ZFromBigInteger>>(integer.<<ZToBigInteger>>({z}))")]
    public void TestCreations(string type, string expression, string expected)
        => Assert.That(TranslateExpression(type, expression), Is.EqualTo(Expand(expected)));

    [TestCase("mpq_t", "new mpq_t(\"3/6\")", "((1.0 / 2.0) as rational)")]
    [TestCase("mpq_t", "new mpq_t(\"-12\")", "(-12.0 as rational)")]
    [TestCase("mpq_t", "new mpq_t(\"0x1F/010\", 0)", "((31.0 / 8.0) as rational)")]
    [TestCase("mpq_t", "new mpq_t(\"ff/A\", 16)", "((51.0 / 2.0) as rational)")]
    [TestCase("mpq_t", "new mpq_t(\"0/7\")", "(0.0 as rational)")]
    [TestCase("mpq_t", "new mpq_t(\"-110/100\", 2)", "((-3.0 / 2.0) as rational)")]
    [TestCase("mpz_t", "new mpz_t(\"zz\", 36u)", "(1295 as integer)")]
    [TestCase("mpz_t", "new mpz_t(\"-0\")", "(0 as integer)")]
    [TestCase("mpz_t", "new mpz_t(\"0777\", 0u)", "(511 as integer)")]
    [TestCase("mpz_t", "new mpz_t(\"123456789012345678901234567890\")", "(123456789012345678901234567890 as integer)")]
    public void TestConstantStrings(string type, string expression, string expected)
        => Assert.That(TranslateExpression(type, expression), Is.EqualTo(expected));

    [TestCase("mpq_t", "new mpq_t(\"1/0\")", "The text \"1/0\" of the mpq_t constructor in base 10 is not supported: the denominator is zero.")]
    [TestCase("mpq_t", "new mpq_t(\"1 / 2\")", "The text \"1 / 2\" of the mpq_t constructor in base 10 is not supported: white space is not supported.")]
    [TestCase("mpq_t", "new mpq_t(\"1/2/3\")", "The text \"1/2/3\" of the mpq_t constructor in base 10 is not supported: the text has more than one /.")]
    [TestCase("mpq_t", "new mpq_t(\"1/-2\")", "The text \"1/-2\" of the mpq_t constructor in base 10 is not supported: '-' is not a digit in base 10.")]
    [TestCase("mpq_t", "new mpq_t(\"+1\")", "The text \"+1\" of the mpq_t constructor in base 10 is not supported: '+' is not a digit in base 10.")]
    [TestCase("mpq_t", "new mpq_t(\"\")", "The text \"\" of the mpq_t constructor in base 10 is not supported: a number has no digit.")]
    [TestCase("mpq_t", "new mpq_t(\"-\")", "The text \"-\" of the mpq_t constructor in base 10 is not supported: a number has no digit.")]
    [TestCase("mpq_t", "new mpq_t(\"12\", 2)", "The text \"12\" of the mpq_t constructor in base 2 is not supported: '2' is not a digit in base 2.")]
    [TestCase("mpq_t", "new mpq_t(\"0b101\", 0)", "The text \"0b101\" of the mpq_t constructor in base 0 is not supported: the prefix 0b is not supported.")]
    [TestCase("mpq_t", "new mpq_t(\"0x\", 0)", "The text \"0x\" of the mpq_t constructor in base 0 is not supported: a number has no digit.")]
    [TestCase("mpq_t", "new mpq_t(\"09\", 0)", "The text \"09\" of the mpq_t constructor in base 0 is not supported: '9' is not a digit in base 8.")]
    [TestCase("mpq_t", "new mpq_t(\"1\", 37)", "The text \"1\" of the mpq_t constructor in base 37 is not supported: only the bases 0 and 2 to 36 are supported.")]
    [TestCase("mpq_t", "new mpq_t(\"1\", 1)", "The text \"1\" of the mpq_t constructor in base 1 is not supported: only the bases 0 and 2 to 36 are supported.")]
    [TestCase("mpz_t", "new mpz_t(\"1/2\")", "The text \"1/2\" of the mpz_t constructor in base 10 is not supported: '/' is not a digit in base 10.")]
    [TestCase("mpq_t", "new mpq_t(x.Sign == 0 ? \"0\" : \"1\")", "The text x.Sign == 0 ? \"0\" : \"1\" of the mpq_t constructor is not a constant string: only constant strings are parsed by the translation.")]
    [TestCase("mpq_t", "new mpq_t(\"7\", (int)l)", "The base (int)l of the mpq_t constructor is not a constant.")]
    [TestCase("mpz_t", "z / z", "The member MpirDotNet.mpz_t.operator /(MpirDotNet.mpz_t, MpirDotNet.mpz_t) is not supported: use Quotient(divisor, Rounding.TowardNegativeInfinity) with a positive divisor, since / truncates toward zero.")]
    [TestCase("mpz_t", "z % 3", "The member MpirDotNet.mpz_t.operator %(MpirDotNet.mpz_t, long) is not supported: use Remainder(divisor, Rounding.TowardNegativeInfinity) with a positive divisor, since % truncates toward zero.")]
    [TestCase("mpq_t", "x << 2", "The member MpirDotNet.mpq_t.operator <<(MpirDotNet.mpq_t, int) is not supported: multiply by a power of two.")]
    [TestCase("string", "x.ToString()", "The member MpirDotNet.mpq_t.ToString() is not supported: the translation doesn't model the text of a value.")]
    [TestCase("bool", "z.IsPerfectSquare()", "The member MpirDotNet.mpz_t.IsPerfectSquare() is not supported: the CAWD framework doesn't declare it.")]
    [TestCase("mpz_t", "new mpz_t(new byte[] { 1 })", "The member MpirDotNet.mpz_t.mpz_t(byte[]) is not supported: the CAWD framework doesn't declare it.")]
    public void TestUnsupported(string type, string expression, string detail)
        => Assert.That(Translate(Source(type, $"=> {expression};")).UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(UnsupportedCode.RationalMember)}: {detail}"));

    [TestCase("x.SetNumerator(z);", "The member MpirDotNet.mpq_t.SetNumerator(MpirDotNet.mpz_t) is not supported: create a new instance, since an instance is modeled by its value.")]
    [TestCase("x.Canonicalize();", "The member MpirDotNet.mpq_t.Canonicalize() is not supported: every value is already canonical.")]
    [TestCase("mpq_t.Swap(x, x);", "The member MpirDotNet.mpq_t.Swap(MpirDotNet.mpq_t, MpirDotNet.mpq_t) is not supported: swap the variables.")]
    [TestCase("mpz_t Copy = z; Copy /= z;", "The member MpirDotNet.mpz_t.operator /(MpirDotNet.mpz_t, MpirDotNet.mpz_t) is not supported: use Quotient(divisor, Rounding.TowardNegativeInfinity) with a positive divisor, since / truncates toward zero.")]
    public void TestUnsupportedStatements(string body, string detail)
        => Assert.That(Translate(Source("void", $"{{ {body} }}")).UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(UnsupportedCode.RationalMember)}: {detail}"));

    [Test]
    public void TestStatements()
    {
        const string Body = """
            mpq_t Total = x;
            Total += x;
            Total -= 1;
            mpq_t? Maybe = y;
            Maybe *= x;
            mpz_t Count = z;
            Count += 2;
            Count++;
            Count--;
            return Total;
            """;

        string Total = Names.Get(IdentifierKind.Variable, $"{RunId}/Total");
        string Maybe = Names.Get(IdentifierKind.Variable, $"{RunId}/Maybe");
        string Count = Names.Get(IdentifierKind.Variable, $"{RunId}/Count");
        string Translated = TranslateContent("mpq_t", $"{{ {Body} }}");

        Assert.That(Translated, Does.Contain(Expand(string.Join("\n", [
            $"var {Total}: rational := {{x}};",
            $"        {Total} := rational.<<QAdd>>({Total}, {{x}});",
            $"        {Total} := rational.<<QSubtract>>({Total}, rational.<<QFromInt>>(1));",
            $"        var {Maybe}: Nullable<rational> := {{y}};",
            $"        {Maybe} := HasValue(rational.{Method($"op_Multiply({Rational},{Rational})")}({Maybe}.Value, {{x}}));",
            $"        var {Count}: integer := {{z}};",
            $"        {Count} := integer.<<ZAddLong>>({Count}, 2);",
            $"        {Count} := integer.<<ZIncrement>>({Count});",
            $"        {Count} := integer.<<ZDecrement>>({Count});",
        ]))));
    }

    [Test]
    public void TestDisposal()
    {
        const string Body = """
            using mpq_t First = new(2);
            using (mpq_t Second = new(3))
            {
                First.Dispose();
                Second.Dispose();
            }

            using (new mpq_t(4))
            {
            }

            return First;
            """;

        string First = Names.Get(IdentifierKind.Variable, $"{RunId}/First");
        string Second = Names.Get(IdentifierKind.Variable, $"{RunId}/Second");
        string Translated = TranslateContent("mpq_t", $"{{ {Body} }}");

        Assert.That(Translated, Does.Contain(Expand(string.Join("\n", [
            $"var {First}: rational := rational.<<QNewLong>>(2);",
            $"        var {Second}: rational := rational.<<QNewLong>>(3);",
            "        {",
            "        }",
            $"        result := {First};",
        ]))));
    }

    // The throw expression is unreachable in a method that doesn't throw.
    [Test]
    public void TestCoalesceThrow()
    {
        string Translated = TranslateContent("mpq_t", "{ ; return y ?? throw new System.ArgumentNullException(nameof(y)); }");

        Assert.That(Translated, Does.Contain(Expand(string.Join("\n", [
            "var h_1: rational;",
            "        if {y}.HasValue?",
            "        {",
            "            h_1 := {y}.Value;",
            "        }",
            "        else",
            "        {",
            "            assert false;",
            "        }",
            "        result := h_1;",
        ]))));
    }

    [Test]
    public void TestCoalesceThrowInFunction()
        => Assert.That(TranslateExpression("mpq_t", "y ?? throw new System.ArgumentNullException(nameof(y))"), Is.EqualTo(Expand("(assert {y}.HasValue?; {y}.Value)")));

    // The resource of a using statement and the receiver of Dispose are evaluated only if they contain a hoisted call: Make has several statements, so it is
    // not a pure method.
    [Test]
    public void TestHoistedDisposal()
    {
        string Shape = Names.Get(IdentifierKind.Trait, "T:My.Shape");
        string Make = $"{Shape}.{Names.Get(IdentifierKind.Method, "Make")}()";
        string X = Names.Get(IdentifierKind.Parameter, $"M:My.Shape.Run({Rational})/x");
        string Translated = TranslateSource(HoistedDisposalSource);

        Assert.That(Translated, Does.Contain(Expand(string.Join("\n", [
            $"var h_1: rational := {Make};",
            "        {",
            "        }",
            $"        var _ := {Make};",
            $"        var h_2: rational := {Make};",
            $"        var h_3: rational := rational.<<QAdd>>(h_2, {X});",
            "        var _ := h_3;",
            $"        result := {X};",
        ]))));
    }

    private const string HoistedDisposalSource = """
        #nullable enable
        namespace My
        {
            using MpirDotNet;

            public static class Shape
            {
                /// <nothrow/>
                public static mpq_t Make()
                {
                    mpq_t Value = new(2);
                    return Value;
                }

                /// <nothrow/>
                public static mpq_t Run(mpq_t x)
                {
                    using (Make())
                    {
                    }

                    Make().Dispose();
                    (Make() + x).Dispose();
                    x.Dispose();
                    return x;
                }
            }
        }
        """;

    [Test]
    public void TestPatternVariable()
    {
        string Value = Names.Get(IdentifierKind.Variable, $"{RunId}/Value");
        string Translated = TranslateContent("mpq_t", "=> y is mpq_t Value ? Value : x;");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Translated, Does.Contain(Expand("var h_1: bool := {y}.HasValue?;")));
        Assert.That(Translated, Does.Contain(Expand($"{Value} := {{y}}.Value;")));
    }

    [Test]
    public void TestArrayAndProperty()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                using MpirDotNet;

                public class Shape
                {
                    public mpq_t? Limit { get; init; }

                    /// <nothrow/>
                    public mpq_t Run(mpq_t?[] values) => (values[0] ?? Limit)!.Abs();
                }
            }
            """;

        string Values = Names.Get(IdentifierKind.Parameter, $"M:My.Shape.Run({Rational}[])/values");
        string Limit = Names.Get(IdentifierKind.Method, "get_Limit");

        Assert.That(TranslateSource(Source), Does.Contain(Expand($"(if {Values}[0].HasValue? then {Values}[0] else {Limit}()).Value.<<QAbs>>()")));
    }

    [Test]
    public void TestNullGuard()
    {
        string Translated = TranslateContent("int", "{ System.ArgumentNullException.ThrowIfNull(x); System.ArgumentNullException.ThrowIfNull(y); ; return y.Sign; }");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Translated, Does.Contain(Expand("assert {y}.HasValue?;")));
        Assert.That(Translated, Does.Not.Contain(Expand("assert {x}")));
        Assert.That(Translated, Does.Contain(Expand("result := {y}.Value.<<QSign>>();")));
    }

    [Test]
    public void TestLambda()
    {
        string Translated = TranslateContent("bool", "=> new System.Collections.Generic.List<mpq_t>().TrueForAll(p => p.Sign > 0 && p < new mpq_t(10) && p != new mpq_t(\"1/3\"));");

        Assert.That(Translated, Does.Contain(Expand($"rational.<<QNewLong>>(10)")));
    }

    [Test]
    public void TestStaticConstantField()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                using MpirDotNet;

                public static class Shape
                {
                    public static readonly mpq_t Cent = new(1, 100UL);
                    public static readonly mpq_t Tenth = new("1/10");
                    // The value of a static field that reads other static fields is not known: C# reads a field that is not initialized yet as null.
                    public static readonly mpq_t Sum = Cent + Tenth;
                    public static readonly mpz_t Ten = mpz_t.Ten;
                    public static readonly mpq_t? Missing = null;

                    /// <nothrow/>
                    /// <postcondition condition="result == Cent"/>
                    public static mpq_t Run() => new(1, 100UL);
                }
            }
            """;

        string Content = TranslateSource(Source);
        string Cent = Names.Get(IdentifierKind.Field, "F:My.Shape.Cent");
        string Tenth = Names.Get(IdentifierKind.Field, "F:My.Shape.Tenth");
        string Sum = Names.Get(IdentifierKind.Field, "F:My.Shape.Sum");
        string Ten = Names.Get(IdentifierKind.Field, "F:My.Shape.Ten");
        string Missing = Names.Get(IdentifierKind.Field, "F:My.Shape.Missing");

        Assert.That(Content, Does.Contain(Expand(string.Join("\n", [
            $"    const {Cent}: rational := rational.<<QNewFraction>>(1, 100)",
            $"    const {Tenth}: rational := ((1.0 / 10.0) as rational)",
            $"    const {Sum}: rational",
            $"    const {Ten}: integer := integer.<<ZTen>>()",
            $"    const {Missing}: Nullable<rational> := NoValue",
        ]))));
    }

    [Test]
    public void TestStaticFieldWithStaticConstructor()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                using MpirDotNet;

                public static class Shape
                {
                    public static readonly mpq_t Cent = new(1, 100UL);

                    static Shape()
                    {
                    }

                    /// <nothrow/>
                    public static mpq_t Run() => Cent;
                }
            }
            """;

        string Cent = Names.Get(IdentifierKind.Field, "F:My.Shape.Cent");

        Assert.That(TranslateSource(Source), Does.Contain($"    const {Cent}: rational\n"));
    }

    [TestCase("1.1.0.17", "Version 1.1.1.18 of the assembly MpfrDotNet is referenced, but the CAWD framework declares its types for version 1.1.0.17 only.")]
    [TestCase(null, "The assembly MpfrDotNet is not an external assembly of the CAWD framework.")]
    public void TestVersion(string? listedVersion, string detail)
    {
        FrameworkManifest Manifest = ReadFrameworkManifest();
        FrameworkManifest Changed = Manifest with { ExternalAssemblies = listedVersion is null ? [] : [new(TestFramework.ExternalAssembly, [Version.Parse(listedVersion)])] };
        Compilation Compilation = CreateCompilation(Source("mpq_t", "=> x;"));
        INamedTypeSymbol Shape = Compilation.GetTypeByMetadataName("My.Shape") ?? throw new AssertionException("No type My.Shape.");
        TranslationResult Result = new Translator(new TranslatorOptions(), new FrameworkDescription(Changed)).Translate(Compilation, [Shape]);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.UnsupportedFeature.Code, Is.EqualTo(UnsupportedCode.ExternalAssemblyVersion));
        Assert.That(Result.UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(UnsupportedCode.ExternalAssemblyVersion)}: {detail}"));
    }

    [Test]
    public void TestExternalValueType()
    {
        Compilation Compilation = CreateCompilation(Source("mpq_t", "=> x;"));
        INamedTypeSymbol Rational = Compilation.GetTypeByMetadataName("MpirDotNet.mpq_t") ?? throw new AssertionException("No type mpq_t.");
        INamedTypeSymbol Rounding = Compilation.GetTypeByMetadataName("MpirDotNet.Rounding") ?? throw new AssertionException("No type Rounding.");
        Compilation Other = Sample.CreateCompilation(source: "namespace MpirDotNet { public class mpq_t { } }");
        INamedTypeSymbol OtherRational = Other.GetTypeByMetadataName("MpirDotNet.mpq_t") ?? throw new AssertionException("No type mpq_t.");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(TypeRules.IsExternalValueType(Rational), Is.True);
        Assert.That(TypeRules.IsExternalValueType(Rational.WithNullableAnnotation(NullableAnnotation.Annotated)), Is.True);
        Assert.That(TypeRules.IsExternalValueType(Rounding), Is.False);
        Assert.That(TypeRules.IsExternalValueType(OtherRational), Is.False);
        Assert.That(TypeRules.IsExternalValueType(null), Is.False);
    }

    private static string Method(string signature)
        => Names.Get(IdentifierKind.Method, signature);

    private static string Constructor(string id)
        => Names.Get(IdentifierKind.Constructor, id);

    private static string Expand(string expected)
    {
        string Result = PlaceholderRegex.Replace(expected, p => MemberNameTable[p.Groups["Name"].Value]);

        foreach (string Name in ParameterNames)
            Result = Result.Replace($"{{{Name}}}", Names.Get(IdentifierKind.Parameter, $"{RunId}/{Name}"), StringComparison.Ordinal);

        return Result;
    }

    // The value of the expression body of Run: the body of a function for a pure method, or the value assigned to result otherwise.
    private static string TranslateExpression(string type, string expression)
    {
        string Content = TranslateContent(type, $"=> {expression};");
        string Run = Names.Get(IdentifierKind.Method, RunId[(RunId.IndexOf(".Run(", StringComparison.Ordinal) + 1)..]);
        int Function = Content.IndexOf($"function {Run}(", StringComparison.Ordinal);

        if (Function >= 0)
        {
            const string BodyStart = "    {\n        ";
            int Expression = Content.IndexOf(BodyStart, Function, StringComparison.Ordinal) + BodyStart.Length;

            return Content[Expression..Content.IndexOf('\n', Expression)];
        }

        int Start = Content.IndexOf("result := ", Content.IndexOf($"method {Run}(", StringComparison.Ordinal), StringComparison.Ordinal) + "result := ".Length;

        return Content[Start..Content.IndexOf(";\n", Start, StringComparison.Ordinal)];
    }

    private static string TranslateContent(string type, string body)
        => TranslateSource(Source(type, body));

    private static string TranslateSource(string source)
    {
        TranslationResult Result = Translate(source);

        return Result.Status == TranslationStatus.Success
            ? Result.DafnyFiles.First(p => p.Name.StartsWith("c_", StringComparison.Ordinal)).Content
            : throw new AssertionException(Result.UnsupportedFeature.Message);
    }

    private static string Source(string type, string body)
        => $$"""
            #nullable enable
            namespace My
            {
                using MpirDotNet;

                public static class Shape
                {
                    /// <nothrow/>
                    public static {{type}} Run(mpq_t x, mpq_t? y, mpz_t z, long l, double d) {{body}}
                }
            }
            """;

    private static TranslationResult Translate(string source)
    {
        Compilation Compilation = CreateCompilation(source);
        INamedTypeSymbol Shape = Compilation.GetTypeByMetadataName("My.Shape") ?? throw new AssertionException("No type My.Shape.");

        return TranslatorFactory.Create(new TranslatorOptions()).Translate(Compilation, [Shape]);
    }

    // A compilation for .NET that references MpfrDotNet, with nullable reference types enabled.
    private static CSharpCompilation CreateCompilation(string source)
    {
        CSharpCompilation Compilation = Sample.CreateNetCompilation(source);

        return Compilation.AddReferences(MetadataReference.CreateFromFile(typeof(MpirDotNet.mpq_t).Assembly.Location))
                          .WithOptions(Compilation.Options.WithNullableContextOptions(NullableContextOptions.Enable));
    }

    private static FrameworkManifest ReadFrameworkManifest()
    {
        using Stream Manifest = FrameworkResources.Open(FrameworkResources.ManifestName);

        return FrameworkManifestReader.Read(Manifest);
    }
}
