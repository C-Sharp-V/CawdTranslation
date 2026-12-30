namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class DecimalTest
{
    private const string RunId = "M:My.Shape.Run(System.Decimal,System.Decimal,System.Double,System.Int32,System.Int64,System.Char,System.Nullable{System.Decimal})";

    private static readonly string[] ParameterNames = ["x", "y", "f", "a", "l", "c", "n"];

    [TestCase("decimal", "x + y", "AddDecimal({x}, {y})")]
    [TestCase("decimal", "x - y * x", "SubtractDecimal({x}, MultiplyDecimal({y}, {x}))")]
    [TestCase("decimal", "x / y", "DivideDecimal({x}, {y})")]
    [TestCase("bool", "x < y", "({x} < {y})")]
    [TestCase("bool", "x >= 1.5m", "({x} >= LiteralDecimal(1.5, 1))")]
    [TestCase("bool", "x == y", "({x} == {y})")]
    [TestCase("bool", "x != 0", "({x} != LiteralDecimal(0.0, 0))")]
    [TestCase("decimal", "-x", "NegateDecimal({x})")]
    [TestCase("decimal", "+x", "{x}")]
    [TestCase("decimal", "x + a", "AddDecimal({x}, DecimalOfInteger({a} as int))")]
    [TestCase("decimal", "l", "DecimalOfInteger({l} as int)")]
    [TestCase("decimal", "c", "DecimalOfInteger({c} as int)")]
    [TestCase("decimal", "(decimal)a", "DecimalOfInteger({a} as int)")]
    [TestCase("decimal", "(decimal)x", "{x}")]
    [TestCase("int", "(int)x", "(DecimalTruncate({x}) as int32)")]
    [TestCase("byte", "unchecked((byte)x)", "(DecimalTruncate({x}) as uint8)")]
    [TestCase("char", "(char)x", "(DecimalTruncate({x}) as char16)")]
    [TestCase("bool", "x is > 0.5m", "({x} > LiteralDecimal(0.5, 1))")]
    [TestCase("bool", "x is 2", "({x} == LiteralDecimal(2.0, 0))")]
    [TestCase("bool", "n < x", "({n}.HasValue? && HasValue({x}).HasValue? && {n}.Value < HasValue({x}).Value)")]
    [TestCase("decimal?", "n + n", "(if {n}.HasValue? && {n}.HasValue? then HasValue(AddDecimal({n}.Value, {n}.Value)) else NoValue)")]
    [TestCase("decimal?", "-n", "(if {n}.HasValue? then HasValue(NegateDecimal({n}.Value)) else NoValue)")]
    [TestCase("decimal?", "+n", "(if {n}.HasValue? then HasValue({n}.Value) else NoValue)")]
    public void TestOperators(string type, string expression, string expected)
        => Assert.That(TranslateExpression(type, expression), Is.EqualTo(Expand(expected)));

    [TestCase("0.1m", "LiteralDecimal(0.1, 1)")]
    [TestCase("0.10m", "LiteralDecimal(0.1, 1)")]
    [TestCase("-2.50m", "LiteralDecimal(-2.5, 1)")]
    [TestCase("100m", "LiteralDecimal(100.0, 0)")]
    [TestCase("0.00m", "LiteralDecimal(0.0, 0)")]
    [TestCase("-0.0m", "LiteralDecimal(0.0, 0)")]
    [TestCase("1", "LiteralDecimal(1.0, 0)")]
    [TestCase("'a'", "LiteralDecimal(97.0, 0)")]
    [TestCase("0.1m + 0.2m", "LiteralDecimal(0.3, 1)")]
    [TestCase("1e-28m", "LiteralDecimal(0.0000000000000000000000000001, 28)")]
    [TestCase("decimal.MaxValue", "LiteralDecimal(79228162514264337593543950335.0, 0)")]
    [TestCase("decimal.MinusOne", "LiteralDecimal(-1.0, 0)")]
    [TestCase("default", "LiteralDecimal(0.0, 0)")]
    public void TestConstants(string expression, string expected)
        => Assert.That(TranslateExpression("decimal", expression), Is.EqualTo(expected));

    [Test]
    public void TestStatements()
    {
        const string Body = """
            decimal Total = default;
            Total += x;
            Total -= a;
            Total *= 2;
            Total /= y;
            Total++;
            Total--;
            return Total;
            """;

        string Total = Names.Get(IdentifierKind.Variable, $"{RunId}/Total");
        string Translated = TranslateBody(Body);

        Assert.That(Translated, Does.Contain(Expand(string.Join("\n", [
            $"var {Total}: decimal128 := LiteralDecimal(0.0, 0);",
            $"        {Total} := AddDecimal({Total}, {{x}});",
            $"        {Total} := SubtractDecimal({Total}, DecimalOfInteger({{a}} as int));",
            $"        {Total} := MultiplyDecimal({Total}, LiteralDecimal(2.0, 0));",
            $"        {Total} := DivideDecimal({Total}, {{y}});",
            $"        {Total} := AddDecimal({Total}, LiteralDecimal(1.0, 0));",
            $"        {Total} := SubtractDecimal({Total}, LiteralDecimal(1.0, 0));",
        ]))));
    }

    [TestCase("decimal", "x % y", UnsupportedCode.DecimalType, "The operator % is applied to the type decimal.")]
    [TestCase("decimal?", "n % 2m", UnsupportedCode.DecimalType, "The operator % is applied to the type decimal.")]
    [TestCase("double", "(double)x", UnsupportedCode.DecimalType, "The cast (double)x is not between decimal and an integer type or char.")]
    [TestCase("decimal", "(decimal)f", UnsupportedCode.DecimalType, "The cast (decimal)f is not between decimal and an integer type or char.")]
    [TestCase("System.DayOfWeek", "(System.DayOfWeek)x", UnsupportedCode.DecimalType, "The cast (System.DayOfWeek)x is not between decimal and an integer type or char.")]
    public void TestUnsupported(string type, string expression, UnsupportedCode code, string detail)
        => Assert.That(Translate(Source(type, $"=> {expression};")).UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(code)}: {detail}"));

    [Test]
    public void TestCompoundRemainder()
        => Assert.That(Translate(Source("decimal", "{ decimal z = x; z %= y; return z; }")).UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(UnsupportedCode.DecimalType)}: The operator % is applied to the type decimal."));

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
        => TranslateContent("decimal", $"{{ {body} }}");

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
                    public {{type}} Run(decimal x, decimal y, double f, int a, long l, char c, decimal? n) {{body}}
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
