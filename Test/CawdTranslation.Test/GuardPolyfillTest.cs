namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class GuardPolyfillTest
{
    private const string RunId = "M:My.Shape.Run(System.String,System.String,System.Int32)";
    private const string Frame = "modifies (iset o: object {:nowarn} | true)";

    private const string CallerArgumentExpression = """
        namespace System.Runtime.CompilerServices
        {
            [AttributeUsage(AttributeTargets.Parameter)]
            internal sealed class CallerArgumentExpressionAttribute : Attribute
            {
                public CallerArgumentExpressionAttribute(string parameterName) { ParameterName = parameterName; }
                public string ParameterName { get; }
            }
        }
        """;

    private const string Polyfills = """
        internal static class Polyfills
        {
            extension(ArgumentNullException)
            {
                public static void ThrowIfNull(object? argument, [CallerArgumentExpression(nameof(argument))] string? paramName = null) { if (argument is null) throw new ArgumentNullException(paramName); }
            }

            extension(ArgumentException)
            {
                public static void ThrowIfNullOrEmpty(string? argument, [CallerArgumentExpression(nameof(argument))] string? paramName = null) { }
            }

            extension(ArgumentOutOfRangeException)
            {
                public static void ThrowIfNegative(int value, [CallerArgumentExpression(nameof(value))] string? paramName = null) { }
                public static void ThrowIfZero(int value, [CallerArgumentExpression(nameof(value))] string? paramName = null) { }
                public static void ThrowIfGreaterThan(int value, int other, [CallerArgumentExpression(nameof(value))] string? paramName = null) { }
            }
        }
        """;

    [Test]
    public void TestPolyfillCalls()
    {
        const string Body = "ArgumentNullException.ThrowIfNull(s); ArgumentException.ThrowIfNullOrEmpty(t); ArgumentOutOfRangeException.ThrowIfNegative(k); ArgumentOutOfRangeException.ThrowIfGreaterThan(k, 10); ArgumentOutOfRangeException.ThrowIfZero(k, nameof(k));";
        string String = Names.Get(IdentifierKind.Trait, TestFramework.StringId);
        string Inequality = Names.Get(IdentifierKind.Method, "op_Inequality(System.String,System.String)");
        string Length = Names.Get(IdentifierKind.Method, "get_Length");
        string S = Names.Get(IdentifierKind.Parameter, $"{RunId}/s");
        string T = Names.Get(IdentifierKind.Parameter, $"{RunId}/t");
        string K = Names.Get(IdentifierKind.Parameter, $"{RunId}/k");
        string Expected = string.Concat(new[]
        {
            $"assert {String}.{Inequality}({S}, null);",
            $"assert ({String}.{Inequality}({T}, null) && ({T}.{Length}() > 0));",
            $"assert ({K} >= 0);",
            $"assert ({K} <= 10);",
            $"assert ({K} != 0);",
        }.Select(p => $"        {p}\n"));

        Assert.That(TranslateRun(Source(Polyfills, Body)), Is.EqualTo(Expected));
    }

    [Test]
    public void TestPolyfillDeclarations()
    {
        TranslationResult Result = Translate(Source(Polyfills, string.Empty), "My.Polyfills");
        string Trait = Names.Get(IdentifierKind.Trait, "T:My.Polyfills");
        string[] Expected = [$"trait {Trait} extends object\n{{\n}}\n"];

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success));
        Assert.That(Result.DafnyFiles.Select(p => p.Content), Is.EqualTo(Expected));
    }

    [TestCase("extension(ArgumentNullException) { public static void ThrowIfNull(object? argument, string? paramName = null) { } }", "ArgumentNullException.ThrowIfNull(s);", "CAWD3008: The string s is converted to object?.")]
    [TestCase("extension(ArgumentNullException) { public static void ThrowIfNull(object? argument, [System.Diagnostics.CodeAnalysis.NotNull] string? paramName = null) { } }", "ArgumentNullException.ThrowIfNull(s);", "CAWD3008: The string s is converted to object?.")]
    [TestCase("extension(ArgumentNullException) { public static void ThrowIfNull(string? argument, [CallerArgumentExpression(nameof(argument))] string? paramName = null) { } }", "ArgumentNullException.ThrowIfNull(s);", null)]
    [TestCase("extension(ArgumentNullException) { public static void ThrowIfNull(object? argument, [CallerArgumentExpression(nameof(argument))] int paramName = 0) { } }", "ArgumentNullException.ThrowIfNull(s);", "CAWD3008: The string s is converted to object?.")]
    [TestCase("extension(ArgumentException) { public static void ThrowIfNull(object? argument, [CallerArgumentExpression(nameof(argument))] string? paramName = null) { } }", "ArgumentException.ThrowIfNull(s);", "CAWD3008: The string s is converted to object?.")]
    [TestCase("extension(ArgumentException) { public static void ThrowIfNullOrEmpty(object? argument, [CallerArgumentExpression(nameof(argument))] string? paramName = null) { } }", "ArgumentException.ThrowIfNullOrEmpty(t);", "CAWD3008: The string t is converted to object?.")]
    [TestCase("extension(ArgumentNullException) { public static void ThrowIfNullOrEmpty(string? argument, [CallerArgumentExpression(nameof(argument))] string? paramName = null) { } }", "ArgumentNullException.ThrowIfNullOrEmpty(t);", null)]
    [TestCase("extension(ArgumentException a) { public static void ThrowIfNullOrEmpty(string? argument, [CallerArgumentExpression(nameof(argument))] string? paramName = null) { } }", "ArgumentException.ThrowIfNullOrEmpty(t);", null)]
    [TestCase("extension(InvalidOperationException) { public static void ThrowIfNull(object? argument, [CallerArgumentExpression(nameof(argument))] string? paramName = null) { } }", "InvalidOperationException.ThrowIfNull(s);", "CAWD3008: The string s is converted to object?.")]
    [TestCase("extension(ArgumentException) { public static void ThrowIfNegative(int value, [CallerArgumentExpression(nameof(value))] string? paramName = null) { } }", "ArgumentException.ThrowIfNegative(k);", null)]
    [TestCase("extension(ArgumentOutOfRangeException) { public static void ThrowIfShrinking(int value, [CallerArgumentExpression(nameof(value))] string? paramName = null) { } }", "ArgumentOutOfRangeException.ThrowIfShrinking(k);", null)]
    [TestCase("extension(ArgumentOutOfRangeException) { public static void ThrowIfNegative(string value, [CallerArgumentExpression(nameof(value))] string? paramName = null) { } }", "ArgumentOutOfRangeException.ThrowIfNegative(\"a\");", null)]
    [TestCase("extension(ArgumentOutOfRangeException) { public static void ThrowIfZero(int value, int other, [CallerArgumentExpression(nameof(value))] string? paramName = null) { } }", "ArgumentOutOfRangeException.ThrowIfZero(k, 1);", null)]
    [TestCase("extension(ArgumentOutOfRangeException) { public static void ThrowIfGreaterThan(int value, long other, [CallerArgumentExpression(nameof(value))] string? paramName = null) { } }", "ArgumentOutOfRangeException.ThrowIfGreaterThan(k, 10);", null)]
    [TestCase("extension(ArgumentOutOfRangeException) { public static void ThrowIfGreaterThan(int value, [CallerArgumentExpression(nameof(value))] string? paramName = null) { } }", "ArgumentOutOfRangeException.ThrowIfGreaterThan(k);", null)]
    [TestCase("extension(ArgumentOutOfRangeException) { public static void ThrowIfNegative(double value, [CallerArgumentExpression(nameof(value))] string? paramName = null) { } }", "ArgumentOutOfRangeException.ThrowIfNegative(1.5);", null)]
    public void TestOrdinaryExtensionMembers(string declaration, string body, string? error)
    {
        string Source = GuardPolyfillTest.Source($"internal static class Helpers {{ {declaration} }}", body);

        // A member with an object parameter is called as an ordinary method, whose string argument is converted to object, which is not supported.
        if (error is not null)
        {
            Assert.That(Translate(Source, "My.Shape").UnsupportedFeature.Message, Is.EqualTo(error));
            return;
        }

        string Helpers = Names.Get(IdentifierKind.Trait, "T:My.Helpers");
        string Body = TranslateRun(Source);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Body, Does.StartWith($"        {Helpers}."), "The member is an ordinary extension member, called with its implementation method.");
        Assert.That(Body, Does.Not.Contain("assert"), "The call is not translated as an argument guard.");
    }

    // The statements of the body of Run, without the braces of the body.
    private static string TranslateRun(string source)
    {
        TranslationResult Result = Translate(source, "My.Shape");

        if (Result.Status != TranslationStatus.Success)
            throw new AssertionException(Result.UnsupportedFeature.Message);

        const string Header = $"{Frame}\n    {{\n";
        string Content = Result.DafnyFiles.First(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:My.Shape")}.dfy").Content;
        string Run = Names.Get(IdentifierKind.Method, RunId[(RunId.IndexOf(".Run(", StringComparison.Ordinal) + 1)..]);
        int Start = Content.IndexOf(Header, Content.IndexOf($"method {Run}(", StringComparison.Ordinal), StringComparison.Ordinal) + Header.Length;
        int End = Content.IndexOf("\n    }\n", Start - 1, StringComparison.Ordinal) + 1;

        return Content[Start..End];
    }

    private static string Source(string helpers, string body)
        => $$"""
            #nullable enable
            using System;
            using System.Runtime.CompilerServices;
            {{CallerArgumentExpression}}
            namespace My
            {
                {{helpers}}

                public class Shape
                {
                    public void Run(string? s, string? t, int k)
                    {
                        {{body}}
                    }
                }
            }
            """;

    private static TranslationResult Translate(string source, string typeName)
    {
        Compilation Compilation = Sample.CreateNetStandardCompilation(source);
        INamedTypeSymbol Type = Compilation.GetTypeByMetadataName(typeName) ?? throw new AssertionException($"No type {typeName}.");

        return new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, [Type]);
    }
}
