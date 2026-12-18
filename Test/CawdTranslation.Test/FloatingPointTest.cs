namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class FloatingPointTest
{
    private const string RunId = "M:My.Shape.Run(System.Double,System.Double,System.Single,System.Int32,System.Int64,System.Char)";

    private static readonly string[] ParameterNames = ["x", "y", "f", "a", "l", "c"];

    [TestCase("double", "x + y", "Add64({x}, {y})")]
    [TestCase("double", "x - y * x", "Subtract64({x}, Multiply64({y}, {x}))")]
    [TestCase("double", "x / y", "Divide64({x}, {y})")]
    [TestCase("float", "f * f", "Multiply32({f}, {f})")]
    [TestCase("bool", "x < y", "FloatLess({x}, {y})")]
    [TestCase("bool", "x <= y", "FloatLessOrEqual({x}, {y})")]
    [TestCase("bool", "x > y", "FloatGreater({x}, {y})")]
    [TestCase("bool", "x >= y", "FloatGreaterOrEqual({x}, {y})")]
    [TestCase("bool", "x == y", "FloatEqual({x}, {y})")]
    [TestCase("bool", "f != f", "FloatNotEqual({f}, {f})")]
    [TestCase("double", "-x", "Negate64({x})")]
    [TestCase("float", "-f", "Negate32({f})")]
    [TestCase("double", "+x", "{x}")]
    [TestCase("double", "x + a", "Add64({x}, IntegerToFloat64({a} as int))")]
    [TestCase("double", "x + f", "Add64({x}, Float32ToFloat64({f}))")]
    [TestCase("float", "f + l", "Add32({f}, IntegerToFloat32({l} as int))")]
    [TestCase("double", "c", "IntegerToFloat64({c} as int)")]
    [TestCase("float", "(float)x", "Float64ToFloat32({x})")]
    [TestCase("double", "(double)f", "Float32ToFloat64({f})")]
    [TestCase("float", "(float)a", "IntegerToFloat32({a} as int)")]
    [TestCase("int", "(int)x", "(FloatTruncate({x}) as int32)")]
    [TestCase("char", "(char)f", "(FloatTruncate({f}) as char16)")]
    [TestCase("long", "unchecked((long)x)", "Saturate64_int64({x})")]
    [TestCase("byte", "unchecked((byte)f)", "Saturate32_uint8({f})")]
    [TestCase("bool", "x is > 0.5", "FloatGreater({x}, Literal64(0.5, 1, -1))")]
    [TestCase("bool", "x is 2", "({x} == Literal64(2.0, 1, 1))")]
    [TestCase("bool", "x is double.NaN", "({x} == FloatValue.NaN)")]
    public void TestOperators(string type, string expression, string expected)
        => Assert.That(TranslateExpression(type, expression), Is.EqualTo(Expand(expected)));

    [TestCase("double", "0.1", "Literal64(0.1000000000000000055511151231257827021181583404541015625, 3602879701896397, -55)")]
    [TestCase("double", "-2.5", "Literal64(-2.5, -5, -1)")]
    [TestCase("double", "1e20", "Literal64(100000000000000000000.0, 95367431640625, 20)")]
    [TestCase("double", "0", "Literal64(0.0, 0, 0)")]
    [TestCase("double", "-0.0", "Literal64(0.0, 0, 0)")]
    [TestCase("double", "1", "Literal64(1.0, 1, 0)")]
    [TestCase("double", "'a'", "Literal64(97.0, 97, 0)")]
    [TestCase("double", "double.NaN", "FloatValue.NaN")]
    [TestCase("double", "double.PositiveInfinity", "FloatValue.PosInf")]
    [TestCase("double", "double.NegativeInfinity", "FloatValue.NegInf")]
    [TestCase("double", "double.MaxValue", "Literal64(179769313486231570814527423731704356798070567525844996598917476803157260780028538760589558632766878171540458953514382464234321326889464182768467546703537516986049910576551282076245490090389328944075868508455133942304583236903222948165808559332123348274797826204144723168738177180919299881250404026184124858368.0, 9007199254740991, 971)")]
    [TestCase("float", "0.1f", "Literal32(0.100000001490116119384765625, 13421773, -27)")]
    [TestCase("float", "float.MinValue", "Literal32(-340282346638528859811704183484516925440.0, -16777215, 104)")]
    [TestCase("float", "1", "Literal32(1.0, 1, 0)")]
    [TestCase("bool", "0.1 + 0.2 == 0.3", "false")]
    public void TestConstants(string type, string expression, string expected)
        => Assert.That(TranslateExpression(type, expression), Is.EqualTo(expected));

    [Test]
    public void TestSmallestSubnormal()
    {
        string Translated = TranslateExpression("double", "double.Epsilon");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Translated, Does.StartWith("Literal64(0.000000000000000000000000"));
        Assert.That(Translated, Does.EndWith("65625, 1, -1074)"));
    }

    [Test]
    public void TestStatements()
    {
        const string Body = """
            double Total = default;
            Total += x;
            Total -= f;
            Total *= 2;
            Total /= y;
            Total++;
            Total--;
            return Total;
            """;

        string Total = Names.Get(IdentifierKind.Variable, $"{RunId}/Total");
        string Translated = TranslateBody(Body);

        Assert.That(Translated, Does.Contain(Expand(string.Join("\n", [
            $"var {Total}: float64 := Literal64(0.0, 0, 0);",
            $"        {Total} := Add64({Total}, {{x}});",
            $"        {Total} := Subtract64({Total}, Float32ToFloat64({{f}}));",
            $"        {Total} := Multiply64({Total}, Literal64(2.0, 1, 1));",
            $"        {Total} := Divide64({Total}, {{y}});",
            $"        {Total} := Add64({Total}, Literal64(1.0, 1, 0));",
            $"        {Total} := Subtract64({Total}, Literal64(1.0, 1, 0));",
        ]))));
    }

    [TestCase("double", "x % y", UnsupportedCode.FloatingPoint, "The operator % is applied to the floating-point type double.")]
    [TestCase("double", "new double[] { x }[0] % 2", UnsupportedCode.FloatingPoint, "The operator % is applied to the floating-point type double.")]
    [TestCase("double?", "(double?)x + 1", UnsupportedCode.FloatingPoint, "The operator of (double?)x + 1 on a nullable floating-point type is not supported.")]
    [TestCase("System.DayOfWeek", "(System.DayOfWeek)x", UnsupportedCode.UnsupportedCast, "The cast (System.DayOfWeek)x is not between numeric types and char.")]
    public void TestUnsupported(string type, string expression, UnsupportedCode code, string detail)
        => Assert.That(Translate(Source(type, $"=> {expression};")).UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(code)}: {detail}"));

    [Test]
    public void TestCompoundRemainder()
        => Assert.That(Translate(Source("double", "{ double z = x; z %= y; return z; }")).UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(UnsupportedCode.FloatingPoint)}: The operator % is applied to the floating-point type double."));

    private static string Expand(string expected)
    {
        string Result = expected;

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

    private static string TranslateBody(string body)
        => TranslateContent("double", $"{{ {body} }}");

    private static string TranslateContent(string type, string body)
    {
        TranslationResult Result = Translate(Source(type, body));

        return Result.Status == TranslationStatus.Success
            ? Result.DafnyFiles.First(p => p.Name.StartsWith("c_", StringComparison.Ordinal)).Content
            : throw new AssertionException(Result.UnsupportedFeature.Message);
    }

    private static string Source(string type, string body)
        => $$"""
            #nullable enable
            namespace My
            {
                public class Shape
                {
                    /// <nothrow/>
                    public {{type}} Run(double x, double y, float f, int a, long l, char c) {{body}}
                }
            }
            """;

    private static TranslationResult Translate(string source)
    {
        Compilation Compilation = Sample.CreateCompilation(source: source);
        INamedTypeSymbol Shape = Compilation.GetTypeByMetadataName("My.Shape") ?? throw new AssertionException("No type My.Shape.");

        return new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, [Shape]);
    }
}
