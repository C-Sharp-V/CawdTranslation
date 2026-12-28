namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class OperatorTest
{
    private const string RunId = "M:My.Shape.Run(System.Int32,System.Int32,System.UInt32,System.UInt32,System.Boolean,System.Boolean,System.Char,System.String,System.String,My.Shape,My.Shape,My.Color,System.Int64,My.IShape,System.Nullable{System.Int32})";

    private static readonly string[] ParameterNames = ["a", "b", "u", "v", "f", "g", "c", "s", "t", "o", "n", "k", "l", "i", "m"];

    [TestCase("int", "a + b", "({a} + {b})")]
    [TestCase("int", "a - b * a", "({a} - ({b} * {a}))")]
    [TestCase("uint", "u / v", "({u} / {v})")]
    [TestCase("uint", "u % v", "({u} % {v})")]
    [TestCase("bool", "a < b", "({a} < {b})")]
    [TestCase("bool", "a <= b", "({a} <= {b})")]
    [TestCase("bool", "a > b", "({a} > {b})")]
    [TestCase("bool", "a >= b", "({a} >= {b})")]
    [TestCase("bool", "f && g || !f", "(({f} && {g}) || !{f})")]
    [TestCase("bool", "f & g", "({f} && {g})")]
    [TestCase("bool", "f | g", "({f} || {g})")]
    [TestCase("bool", "f ^ g", "({f} != {g})")]
    [TestCase("bool", "f == g", "({f} == {g})")]
    [TestCase("bool", "a != b", "({a} != {b})")]
    [TestCase("int", "-a", "-{a}")]
    [TestCase("int", "+a", "{a}")]
    [TestCase("long", "-u", "-({u} as int64)")]
    [TestCase("bool", "c >= 'a'", "(({c} as int32) >= 97)")]
    [TestCase("long", "a + u", "(({a} as int64) + ({u} as int64))")]
    [TestCase("long", "l * a", "({l} * ({a} as int64))")]
    [TestCase("int", "f ? a : b", "(if {f} then {a} else {b})")]
    [TestCase("int", "1 + 2", "3")]
    [TestCase("bool", "s == t", "{String}.{Equality}({s}, {t})")]
    [TestCase("string", "s + t", "{String}.{Concat}({s}, {t})")]
    [TestCase("bool", "o == this", "({o} == this)")]
    [TestCase("bool", "n != null", "({n} != null)")]
    [TestCase("bool", "null == n", "(null == {n})")]
    [TestCase("bool", "n == o", "({n} == {o})")]
    [TestCase("bool", "i == o", "({i} == {o})")]
    [TestCase("bool", "k == Color.Red", "({k} == 0)")]
    [TestCase("bool", "k < Color.Green", "({k} < 1)")]
    [TestCase("int", "count", "{count}")]
    [TestCase("int", "~a", "BitNot_int32({a})")]
    [TestCase("int", "a & b", "BitAnd_int32({a}, {b})")]
    [TestCase("int", "a | b", "BitOr_int32({a}, {b})")]
    [TestCase("int", "a ^ b", "BitXor_int32({a}, {b})")]
    [TestCase("int", "a << 1", "ShiftLeft_int32({a}, 1)")]
    [TestCase("int", "a >> 1", "ShiftRight_int32({a}, 1)")]
    [TestCase("uint", "u >>> b", "UnsignedShiftRight_uint32({u}, {b})")]
    [TestCase("long", "l & a", "BitAnd_int64({l}, ({a} as int64))")]
    [TestCase("Color", "k + 1", "({k} + 1)")]
    [TestCase("Color", "k - a", "({k} - ({a} as {Color}))")]
    [TestCase("int", "k - k", "(({k} - {k}) as int32)")]
    [TestCase("int", "(int)l", "({l} as int32)")]
    [TestCase("int", "(int)a", "{a}")]
    [TestCase("Color", "(Color)a", "({a} as {Color})")]
    [TestCase("byte", "unchecked((byte)a)", "Wrap_uint8({a} as int)")]
    [TestCase("Color", "unchecked((Color)l)", "(Wrap_int32({l} as int) as {Color})")]
    [TestCase("int", "checked((int)l)", "({l} as int32)")]
    [TestCase("IShape?", "o as IShape", "{o}")]
    [TestCase("Shape?", "i as Shape", "(if {i} is {Shape} then {i} as {Shape} else null)")]
    public void TestOperators(string type, string expression, string expected)
        => Assert.That(TranslateExpression(type, expression), Is.EqualTo(Expand(expected)));

    [TestCase("int", "a / b", UnsupportedCode.SignedDivision, "The operator / is applied to the signed type int.")]
    [TestCase("long", "l % l", UnsupportedCode.SignedDivision, "The operator % is applied to the signed type long.")]
    [TestCase("bool", "s != null", UnsupportedCode.NullComparison, "The value s is compared with null, but its type cannot be null.")]
    [TestCase("string", "s + a", UnsupportedCode.UnsupportedOperator, "The operator of s + a has an operand that is not a string.")]
    [TestCase("bool", "o == null", UnsupportedCode.NullComparison, "The value o is compared with null, but its type cannot be null.")]
    [TestCase("bool", "o == (n = o)", UnsupportedCode.AssignmentAsValue, "The assignment n = o is used as a value.")]
    [TestCase("int?", "m as int?", UnsupportedCode.AsOperator, "The as operator in m as int? is not between classes or interfaces.")]
    [TestCase("Color", "k | k", UnsupportedCode.BitwiseOperator, "The operator of k | k is applied to the enum My.Color, which doesn't have the Flags attribute.")]
    public void TestUnsupportedOperators(string type, string expression, UnsupportedCode code, string detail)
        => Assert.That(Translate(Source(type, expression)).UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(code)}: {detail}"));

    [Test]
    public void TestStringOperatorWithoutFrameworkFunction()
    {
        string Source = OperatorTest.Source("bool", "s == t");
        Compilation Compilation = Sample.CreateCompilation(source: Source);
        INamedTypeSymbol Shape = Compilation.GetTypeByMetadataName("My.Shape") ?? throw new AssertionException("No type My.Shape.");
        FrameworkDescription Framework = new(TestFramework.CreateManifest() with { Functions = [] });
        TranslationResult Result = new Translator(new TranslatorOptions(), Framework).Translate(Compilation, [Shape]);

        Assert.That(Result.UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(UnsupportedCode.UnsupportedOperator)}: The operator of s == t needs the framework function op_Equality(System.String,System.String)."));
    }

    [TestCase("where T : class", "x == y", "({x} == {y})")]
    [TestCase("where T : Shape", "x.count", "({x} as {Shape}).{count}")]
    public void TestTypeParameters(string constraint, string expression, string expected)
    {
        const string Id = "M:My.Shape.Generic``1(``0,``0)";

        string Source = $$"""
            namespace My
            {
                public class Shape
                {
                    protected int count;
                    public object Generic<T>(T x, T y) {{constraint}} => {{expression}};
                }
            }
            """.Replace("public object", expression.Contains("==", StringComparison.Ordinal) ? "public bool" : "public int", StringComparison.Ordinal);

        string X = Names.Get(IdentifierKind.Parameter, $"{Id}/x");
        string Y = Names.Get(IdentifierKind.Parameter, $"{Id}/y");
        string Expected = expected.Replace("{x}", X, StringComparison.Ordinal)
                                  .Replace("{y}", Y, StringComparison.Ordinal)
                                  .Replace("{Shape}", Names.Get(IdentifierKind.Trait, "T:My.Shape"), StringComparison.Ordinal)
                                  .Replace("{Color}", Names.Get(IdentifierKind.Enum, "T:My.Color"), StringComparison.Ordinal)
                     .Replace("{Shape}", Names.Get(IdentifierKind.Trait, "T:My.Shape"), StringComparison.Ordinal)
                     .Replace("{count}", Names.Get(IdentifierKind.Field, "F:My.Shape.count"), StringComparison.Ordinal);

        Assert.That(Translate(Source).DafnyFiles[0].Content, Does.Contain($"    {{\n        {Expected}\n    }}"), "Generic is a pure method, translated to a function.");
    }

    [Test]
    public void TestRecordEqualityAndReferenceConversion()
    {
        const string Source = """
            namespace My
            {
                public record Tag(int X);
                public class Shape { }
                public class Square : Shape { }
                public class Tools
                {
                    public bool Same(Tag a, Tag b) => a == b;
                    public bool Different(Tag a, Tag b) => a != b;
                    public Shape Up(Square q) => q;
                }
            }
            """;

        string Tag = Names.Get(IdentifierKind.Trait, "T:My.Tag");
        string Equality = Names.Get(IdentifierKind.Method, "op_Equality(My.Tag,My.Tag)");
        string SameA = Names.Get(IdentifierKind.Parameter, "M:My.Tools.Same(My.Tag,My.Tag)/a");
        string SameB = Names.Get(IdentifierKind.Parameter, "M:My.Tools.Same(My.Tag,My.Tag)/b");
        string DifferentA = Names.Get(IdentifierKind.Parameter, "M:My.Tools.Different(My.Tag,My.Tag)/a");
        string DifferentB = Names.Get(IdentifierKind.Parameter, "M:My.Tools.Different(My.Tag,My.Tag)/b");
        string Q = Names.Get(IdentifierKind.Parameter, "M:My.Tools.Up(My.Square)/q");
        Compilation Compilation = Sample.CreateCompilation(source: Source);
        INamedTypeSymbol Tools = Compilation.GetTypeByMetadataName("My.Tools") ?? throw new AssertionException("No type My.Tools.");
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, [Tools]);
        string Content = Result.DafnyFiles.First(p => p.Content.Contains(Q, StringComparison.Ordinal)).Content;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain($"    {{\n        {Tag}.{Equality}({SameA}, {SameB})\n    }}"), "A pure method is a function whose body is its expression.");
        Assert.That(Content, Does.Contain($"    {{\n        !{Tag}.{Equality}({DifferentA}, {DifferentB})\n    }}"));
        Assert.That(Content, Does.Contain($"    {{\n        {Q}\n    }}"));
    }

    [TestCase("bool Run<T>(T x, IFirst y) where T : class => x == y;", UnsupportedCode.TypeParameterEquality, "The operator of x == y compares values of the type parameter T, which doesn't have the class constraint, or with a value of another type.")]
    [TestCase("bool Run(IFirst x, ISecond y) => x == y;", UnsupportedCode.UnsupportedOperator, "The operator of x == y is not supported.")]
    [TestCase("void Run(bool x, bool y) { x &= y; }", UnsupportedCode.UnsupportedOperator, "The operator of the compound assignment x &= y is not supported.")]
    public void TestUnrelatedOperands(string method, UnsupportedCode code, string detail)
    {
        string Source = $"namespace My {{ public interface IFirst {{ }} public interface ISecond {{ }} public class Shape {{ public {method} }} }}";

        Assert.That(Translate(Source).UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(code)}: {detail}"));
    }

    [Test]
    public void TestTypeParameterWithoutClassConstraint()
    {
        const string Source = "namespace My { public class Shape { public bool Generic<T>(T x, T y) where T : Shape => x == y; } }";

        Assert.That(Translate(Source).UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(UnsupportedCode.TypeParameterEquality)}: The operator of x == y compares values of the type parameter T, which doesn't have the class constraint, or with a value of another type."));
    }

    private static string Expand(string expected)
    {
        string Result = expected;

        foreach (string Name in ParameterNames)
            Result = Result.Replace($"{{{Name}}}", Names.Get(IdentifierKind.Parameter, $"{RunId}/{Name}"), StringComparison.Ordinal);

        return Result.Replace("{String}", Names.Get(IdentifierKind.Trait, TestFramework.StringId), StringComparison.Ordinal)
                     .Replace("{Equality}", Names.Get(IdentifierKind.Method, "op_Equality(System.String,System.String)"), StringComparison.Ordinal)
                     .Replace("{Inequality}", Names.Get(IdentifierKind.Method, "op_Inequality(System.String,System.String)"), StringComparison.Ordinal)
                     .Replace("{Concat}", Names.Get(IdentifierKind.Method, "Concat(System.String,System.String)"), StringComparison.Ordinal)
                     .Replace("{Color}", Names.Get(IdentifierKind.Enum, "T:My.Color"), StringComparison.Ordinal)
                     .Replace("{Shape}", Names.Get(IdentifierKind.Trait, "T:My.Shape"), StringComparison.Ordinal)
                     .Replace("{count}", Names.Get(IdentifierKind.Field, "F:My.Shape.count"), StringComparison.Ordinal);
    }

    // The value assigned to result by Run.
    private static string TranslateExpression(string type, string expression)
    {
        TranslationResult Result = Translate(Source(type, expression));

        if (Result.Status != TranslationStatus.Success)
            throw new AssertionException(Result.UnsupportedFeature.Message);

        string Content = Result.DafnyFiles.First(p => p.Name.StartsWith("c_", StringComparison.Ordinal)).Content;
        string Run = Names.Get(IdentifierKind.Method, RunId[(RunId.IndexOf(".Run(", StringComparison.Ordinal) + 1)..]);

        // Run is a pure method, translated to a function whose body is the expression, unless the expression has a hoisted part.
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

    private static string Source(string type, string expression)
        => $$"""
            #nullable enable
            namespace My
            {
                public enum Color { Red, Green }
                public interface IShape { }
                public class Shape : IShape
                {
                    private int count;

                    /// <nothrow/>
                    public int Count { get; set; }

                    public {{type}} Run(int a, int b, uint u, uint v, bool f, bool g, char c, string s, string t, Shape o, Shape? n, Color k, long l, IShape i, int? m) => {{expression}};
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
