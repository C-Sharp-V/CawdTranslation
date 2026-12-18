namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class TypeOfTest
{
    private const string RunId = "M:My.Shape`1.Run(`0)";

    [TestCase("typeof(int)", "TypeOf<int32>()")]
    [TestCase("typeof(long)", "TypeOf<int64>()")]
    [TestCase("typeof(int?)", "TypeOf<Nullable<int32>>()")]
    [TestCase("typeof(int[])", "TypeOf<array<int32>>()")]
    [TestCase("typeof((int, bool))", "TypeOf<(int32, bool)>()")]
    [TestCase("typeof(string)", "TypeOf<{String}>()")]
    [TestCase("typeof(Color)", "TypeOf<{Color}>()")]
    [TestCase("typeof(IShape)", "TypeOf<{IShape}>()")]
    [TestCase("typeof(Shape<int>)", "TypeOf<{Shape}<int32>>()")]
    [TestCase("typeof(T)", "TypeOf<{T}>()")]
    [TestCase("typeof(Shape<T>)", "TypeOf<{Shape}<{T}>>()")]
    [TestCase("typeof(nint)", "TypeOfId(\"System.IntPtr\")")]
    [TestCase("typeof(nuint)", "TypeOfId(\"System.UIntPtr\")")]
    [TestCase("typeof(Shape<nint>)", "TypeOfId(\"My.Shape{System.IntPtr}\")")]
    [TestCase("typeof(nint[])", "TypeOfId(\"System.IntPtr[]\")")]
    [TestCase("typeof(object)", "TypeOfId(\"System.Object\")")]
    [TestCase("typeof(double)", "TypeOf<float64>()")]
    [TestCase("typeof(Shape<>)", "TypeOfId(\"My.Shape`1\")")]
    [TestCase("typeof(System.Random)", "TypeOfId(\"System.Random\")")]
    [TestCase("typeof(int) == typeof(T)", "(TypeOf<int32>() == TypeOf<{T}>())")]
    [TestCase("typeof(int) != typeof(nint)", "(TypeOf<int32>() != TypeOfId(\"System.IntPtr\"))")]
    public void TestTypeOf(string expression, string expected)
    {
        string Type = expression.Contains("==", StringComparison.Ordinal) || expression.Contains("!=", StringComparison.Ordinal) ? "bool" : "System.Type";

        Assert.That(TranslateExpression(Type, expression), Is.EqualTo(Expand(expected)));
    }

    [TestCase("typeof((T, nint))")]
    [TestCase("typeof(System.Collections.Generic.Dictionary<T, object>)")]
    public void TestOpenTypeWithoutTranslation(string expression)
        => Assert.That(Translate(Source("System.Type", expression), TestFramework.CreateDescription()).UnsupportedFeature.Message,
                       Is.EqualTo($"{Unsupported.GetIdentifier(UnsupportedCode.UnsupportedExpression)}: The expression {expression} applies to a type that has a type parameter, and whose translation is shared with another type or is not supported."));

    [Test]
    public void TestTypeNotDeclared()
    {
        FrameworkManifest Manifest = TestFramework.CreateManifest();
        FrameworkManifest WithoutType = Manifest with { Types = [.. Manifest.Types.Where(p => p.Id != TestFramework.TypeId)] };
        TranslationResult Result = Translate(Source("bool", "typeof(int) == typeof(T)"), new FrameworkDescription(WithoutType));

        Assert.That(Result.UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(UnsupportedCode.SymbolWithoutSource)}: The type System.Type has no source, and is not declared in the CAWD framework."));
    }

    private static string Expand(string expected)
    {
        string Shape = Names.Get(IdentifierKind.Trait, "T:My.Shape`1");

        return expected.Replace("{String}", Names.Get(IdentifierKind.Trait, TestFramework.StringId), StringComparison.Ordinal)
                       .Replace("{Color}", Names.Get(IdentifierKind.Enum, "T:My.Color"), StringComparison.Ordinal)
                       .Replace("{IShape}", Names.Get(IdentifierKind.Interface, "T:My.IShape"), StringComparison.Ordinal)
                       .Replace("{Shape}", Shape, StringComparison.Ordinal)
                       .Replace("{T}", Names.Get(IdentifierKind.TypeParameter, "T:My.Shape`1/T"), StringComparison.Ordinal);
    }

    private static string TranslateExpression(string type, string expression)
    {
        TranslationResult Result = Translate(Source(type, expression), TestFramework.CreateDescription());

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
                public class Shape<T> : IShape
                {
                    /// <nothrow/>
                    public {{type}} Run(T value) => {{expression}};
                }
            }
            """;

    private static TranslationResult Translate(string source, FrameworkDescription framework)
    {
        Compilation Compilation = Sample.CreateCompilation(source: source);
        INamedTypeSymbol Shape = Compilation.GetTypeByMetadataName("My.Shape`1") ?? throw new AssertionException("No type My.Shape`1.");

        return new Translator(new TranslatorOptions(), framework).Translate(Compilation, [Shape]);
    }
}
