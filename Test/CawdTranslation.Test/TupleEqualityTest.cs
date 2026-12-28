namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Linq;
using System.Text.RegularExpressions;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal partial class TupleEqualityTest
{
    [TestCase("(int A, int B)? a, (int A, int B) b", "a == b", "(a.HasValue? == HasValue(b).HasValue? && (a.NoValue? || ((a.Value.0 == HasValue(b).Value.0) && (a.Value.1 == HasValue(b).Value.1))))")]
    [TestCase("(int A, int B)? a, (int A, int B) b", "a != b", "!(a.HasValue? == HasValue(b).HasValue? && (a.NoValue? || ((a.Value.0 == HasValue(b).Value.0) && (a.Value.1 == HasValue(b).Value.1))))")]
    [TestCase("(int A, int B)? a, (int A, int B) b", "b == a", "(HasValue(b).HasValue? == a.HasValue? && (HasValue(b).NoValue? || ((HasValue(b).Value.0 == a.Value.0) && (HasValue(b).Value.1 == a.Value.1))))")]
    [TestCase("(int A, int B)? a, (int A, int B) b", "b != a", "!(HasValue(b).HasValue? == a.HasValue? && (HasValue(b).NoValue? || ((HasValue(b).Value.0 == a.Value.0) && (HasValue(b).Value.1 == a.Value.1))))")]
    [TestCase("(int, int)? a, (int, int)? b", "a == b", "(a.HasValue? == b.HasValue? && (a.NoValue? || ((a.Value.0 == b.Value.0) && (a.Value.1 == b.Value.1))))")]
    [TestCase("(int A, int B)? a, (int C, int D)? b", "a == b", "(a.HasValue? == b.HasValue? && (a.NoValue? || ((a.Value.0 == b.Value.0) && (a.Value.1 == b.Value.1))))")]
    [TestCase("(int, int)? a, (long, int) b", "a == b", "(a.HasValue? == HasValue(b).HasValue? && (a.NoValue? || (((a.Value.0 as int64) == HasValue(b).Value.0) && (a.Value.1 == HasValue(b).Value.1))))")]
    [TestCase("(int, int)? a, int b", "a == (b, 1)", "(a.HasValue? == HasValue((b, 1)).HasValue? && (a.NoValue? || ((a.Value.0 == HasValue((b, 1)).Value.0) && (a.Value.1 == HasValue((b, 1)).Value.1))))")]
    public void TestNullableTuple(string parameters, string expression, string expected)
        => Assert.That(TranslateExpression(parameters, expression), Is.EqualTo(expected));

    [TestCase("(int, (int A, int B)) a, (int, (int C, int D)) b", "a == b", "((a.0 == b.0) && ((a.1.0 == b.1.0) && (a.1.1 == b.1.1)))")]
    [TestCase("(int, (int A, int B)) a, (int, (long C, int D)) b", "a == b", "((a.0 == b.0) && (((a.1.0 as int64) == b.1.0) && (a.1.1 == b.1.1)))")]
    [TestCase("(int, (int, int)?) a, (int, (int, int)) b", "a == b", "((a.0 == b.0) && (a.1.HasValue? == HasValue(b.1).HasValue? && (a.1.NoValue? || ((a.1.Value.0 == HasValue(b.1).Value.0) && (a.1.Value.1 == HasValue(b.1).Value.1)))))")]
    [TestCase("(int, int?) a, (int, long?) b", "a == b", "((a.0 == b.0) && (a.1.HasValue? == b.1.HasValue? && (a.1.NoValue? || ((a.1.Value as int64) == b.1.Value))))")]
    [TestCase("(int, int?) a, (int, long) b", "a == b", "((a.0 == b.0) && (a.1.HasValue? == HasValue(b.1).HasValue? && (a.1.NoValue? || ((a.1.Value as int64) == HasValue(b.1).Value))))")]
    [TestCase("(double, int) a, (double, int) b", "a == b", "(FloatEqual(a.0, b.0) && (a.1 == b.1))")]
    [TestCase("(double, int)? a, (double, int) b", "a != b", "!(a.HasValue? == HasValue(b).HasValue? && (a.NoValue? || (FloatEqual(a.Value.0, HasValue(b).Value.0) && (a.Value.1 == HasValue(b).Value.1))))")]
    public void TestElements(string parameters, string expression, string expected)
        => Assert.That(TranslateExpression(parameters, expression), Is.EqualTo(expected));

    [TestCase("(int, int)? a, int b", "a == null", "a.NoValue?")]
    [TestCase("(int?, int) a, int b", "a == (null, b)", "(a.0.NoValue? && (a.1 == (null, b).1))")]
    [TestCase("(int?, int) a, int b", "(null, b) != a", "!(a.0.NoValue? && ((null, b).1 == a.1))")]
    [TestCase("(int, int)? a, int b", "(a, b) == (null, b)", "((a, b).0.NoValue? && ((a, b).1 == (null, b).1))")]
    [TestCase("(int?, int)? a, int b", "a == (null, b)", "(a.HasValue? == HasValue((null, b)).HasValue? && (a.NoValue? || (a.Value.0.NoValue? && (a.Value.1 == HasValue((null, b)).Value.1))))")]
    [TestCase("int a, int b", "(null, a) == (null, b)", "(true && ((null, a).1 == (null, b).1))")]
    [TestCase("(int, int)? a, int b", "a == default", "(a.HasValue? == Nullable<(int32, int32)>.NoValue.HasValue? && (a.NoValue? || ((a.Value.0 == Nullable<(int32, int32)>.NoValue.Value.0) && (a.Value.1 == Nullable<(int32, int32)>.NoValue.Value.1))))")]
    [TestCase("(int, int?) a, int b", "a == default", "((a.0 == (0, Nullable<int32>.NoValue).0) && (a.1.HasValue? == (0, Nullable<int32>.NoValue).1.HasValue? && (a.1.NoValue? || (a.1.Value == (0, Nullable<int32>.NoValue).1.Value))))")]
    [TestCase("(int?, int) a, int b", "a == ((int?)null, b)", "((a.0.HasValue? == (Nullable<int32>.NoValue, b).0.HasValue? && (a.0.NoValue? || (a.0.Value == (Nullable<int32>.NoValue, b).0.Value))) && (a.1 == (Nullable<int32>.NoValue, b).1))")]
    public void TestNullElements(string parameters, string expression, string expected)
        => Assert.That(TranslateExpression(parameters, expression), Is.EqualTo(expected));

    [TestCase("int? a, int b", "a == default", "a.NoValue?")]
    [TestCase("int? a, int b", "default != a", "a.HasValue?")]
    [TestCase("int? a, int b", "a == default(int?)", "a.NoValue?")]
    [TestCase("int? a, int b", "a == (int?)null", "a.NoValue?")]
    [TestCase("int? a, int b", "a == default(int)", "(a.HasValue? == HasValue(0).HasValue? && (a.NoValue? || (a.Value == HasValue(0).Value)))")]
    [TestCase("(int?, int) a, int b", "a == (default(int), b)", "((a.0.HasValue? == (HasValue(0), b).0.HasValue? && (a.0.NoValue? || (a.0.Value == (HasValue(0), b).0.Value))) && (a.1 == (HasValue(0), b).1))")]
    public void TestDefaultValues(string parameters, string expression, string expected)
        => Assert.That(TranslateExpression(parameters, expression), Is.EqualTo(expected));

    [TestCase("(int, double)? a, (int, int) b", "a == b", "CAWD5011: The comparison a == b compares tuple elements of types double and int.")]
    [TestCase("(Shape?, int) a, int b", "a == (null, b)", "CAWD5011: The comparison a == (null, b) compares tuple elements of types My.Shape? and object?.")]
    public void TestUnsupported(string parameters, string expression, string expected)
    {
        Unsupported Feature = Translate(parameters, expression).UnsupportedFeature;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Feature.Code, Is.EqualTo(UnsupportedCode.UnsupportedOperator));
        Assert.That(Feature.Message, Is.EqualTo(expected));
    }

    [TestCase("(System.Action, int) a, (System.Action, int) b", "a == b", "System.Action")]
    [TestCase("(System.Action, int)? a, (System.Action, int) b", "a != b", "System.Action")]
    [TestCase("(int, (System.Action, int)) a, (int, (System.Action, int)) b", "a == b", "System.Action")]
    [TestCase("(System.Func<int>, int) a, (System.Func<int>, int) b", "a == b", "System.Func<int>")]
    [TestCase("System.Action? a, int b", "(a, b) == (null, b)", "System.Action?")]
    public void TestDelegateElements(string parameters, string expression, string type)
        => Assert.That(Translate(parameters, expression).UnsupportedFeature.Message, Is.EqualTo($"CAWD5022: Values of the delegate type {type} are compared."));

    [GeneratedRegex(@"function m_\w+\((p_\w+): .*, (p_\w+): .*\): bool[^{]*\{\s*(.*?)\s*\n\s*\}")]
    private static partial Regex FunctionRegex();

    // The body of the function, with the names of the parameters in the source.
    private static string TranslateExpression(string parameters, string expression)
    {
        TranslationResult Result = Translate(parameters, expression);

        if (Result.Status != TranslationStatus.Success)
            throw new AssertionException(Result.UnsupportedFeature.Message);

        string Content = Result.DafnyFiles.First(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:My.Shape")}.dfy").Content;
        Match Function = FunctionRegex().Match(Content);

        Assert.That(Function.Success, Is.True, Content);
        return Function.Groups[3].Value.Replace(Function.Groups[1].Value, "a", StringComparison.Ordinal).Replace(Function.Groups[2].Value, "b", StringComparison.Ordinal);
    }

    private static TranslationResult Translate(string parameters, string expression)
    {
        string Source = $$"""
            #nullable enable
            namespace My
            {
                public class Shape
                {
                    /// <nothrow/>
                    public static bool Run({{parameters}}) => {{expression}};
                }
            }
            """;
        Compilation Compilation = Sample.CreateCompilation(source: Source);
        INamedTypeSymbol Shape = Compilation.GetTypeByMetadataName("My.Shape") ?? throw new AssertionException("No type My.Shape.");

        Assert.That(Compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error), Is.Empty);
        return new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, [Shape]);
    }
}
