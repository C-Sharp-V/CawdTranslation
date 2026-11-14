namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class SpanTest
{
    private static readonly string Datatype = Names.Get(IdentifierKind.Datatype, TestFramework.ReadOnlySpanId);
    private static readonly string Subset = Names.Get(IdentifierKind.InvariantSubset, TestFramework.ReadOnlySpanId);
    private static readonly string Default = Names.Get(IdentifierKind.DatatypeConstructor, TestFramework.ReadOnlySpanId);

    [Test]
    public void TestConversions()
    {
        const string Body = "ReadOnlySpan<int> x = a; ReadOnlySpan<char> y = s; return x.Length + y.Length;";

        string Content = TranslateContent(Body, "int[] a, string s");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain($": {Subset}<int32> := {Datatype}<int32>.FromArray({Names.Get(IdentifierKind.Parameter, "M:App.User.Use(System.Int32[],System.String)/a")})"));
        Assert.That(Content, Does.Contain($": {Subset}<char16> := {Datatype}<char16>.FromString({Names.Get(IdentifierKind.Parameter, "M:App.User.Use(System.Int32[],System.String)/s")})"));
    }

    [Test]
    public void TestParams()
    {
        const string Body = "return Count(1, 2) + Count(); }\npublic static int Count(params ReadOnlySpan<int> items) { return items.Length;";

        string Content = TranslateContent(Body);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain($"{Datatype}<int32>.FromElements([1] + [2])"), "Arguments given separately are a span over a sequence.");
        Assert.That(Content, Does.Contain($"{Datatype}<int32>.FromElements([])"), "No argument is an empty span.");
        Assert.That(Content, Does.Contain($": {Subset}<int32>)"), "The parameter has the subset type.");
    }

    [Test]
    public void TestDefault()
    {
        string Content = TranslateContent("ReadOnlySpan<int> d = default; return d.Length;");

        Assert.That(Content, Does.Contain($": {Subset}<int32> := {Datatype}<int32>.{Default};"));
    }

    [Test]
    public void TestForeach()
    {
        string Content = TranslateContent("int n = 0; foreach (int i in s) n = i; return n;", "ReadOnlySpan<int> s");
        string Length = Names.Get(IdentifierKind.Method, "get_Length");
        string Item = Names.Get(IdentifierKind.Method, "get_Item(System.Int32)");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain($"while j_1 < q_1.{Length}() as int"));
        Assert.That(Content, Does.Contain($" := q_1.{Item}(j_1 as int32);"), "Each element is read when the loop reaches it.");
    }

    [Test]
    public void TestRanges()
    {
        string Content = TranslateContent("ReadOnlySpan<int> t = s[1..]; return s[^1] + t.Slice(0, 1)[0];", "ReadOnlySpan<int> s");
        string Length = Names.Get(IdentifierKind.Method, "get_Length");
        string Item = Names.Get(IdentifierKind.Method, "get_Item(System.Int32)");
        string Slice = Names.Get(IdentifierKind.Method, "Slice(System.Int32)");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain($".{Slice}(1)"), "A range is a slice.");
        Assert.That(Content, Does.Contain($".{Item}(({Names.Get(IdentifierKind.Parameter, "M:App.User.Use(System.ReadOnlySpan{System.Int32})/s")}.{Length}() - 1))"), "An index from the end reads the length.");
    }

    [TestCase("System.Span<int> s = new System.Span<int>(new int[1]); return 0;", "", "CAWD1001: The structure System.Span<int> is a ref struct.")]
    [TestCase("ReadOnlySpan<Base> b = d; return b.Length; }\npublic class Base { }\npublic class Derived : Base { }\npublic static int Other() { return 0;", "ReadOnlySpan<Derived> d", "CAWD3007: The value d is converted from System.ReadOnlySpan<App.User.Derived> to System.ReadOnlySpan<App.User.Base>, which relies on variance.")]
    [TestCase("ReadOnlySpan<Base> b = d; return b.Length; }\npublic class Base { }\npublic class Derived : Base { }\npublic static int Other() { return 0;", "Derived[] d", "CAWD3007: The array d is converted to System.ReadOnlySpan<App.User.Base>, which relies on array covariance.")]
    [TestCase("ReadOnlySpan<int> s = stackalloc int[2]; return s.Length;", "", "CAWD1001: The structure System.Span<int> is a ref struct.")]
    [TestCase("return 0; }\npublic static int Count(params System.Collections.Generic.IEnumerable<int> items) { return 0;", "", "CAWD2015: The modifier of the parameter items is not supported.")]
    public void TestUnsupported(string body, string parameters, string expected)
        => Assert.That(Translate(body, parameters).UnsupportedFeature.Message, Is.EqualTo(expected));

    private static string TranslateContent(string body, string parameters = "")
    {
        TranslationResult Result = Translate(body, parameters);

        Assert.That(Result.UnsupportedFeatures.Select(p => p.Message), Is.Empty);

        return Result.DafnyFiles.Single(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:App.User")}.dfy").Content;
    }

    private static TranslationResult Translate(string body, string parameters)
    {
        Compilation Compilation = Sample.CreateNetCompilation($$"""
            #nullable enable
            namespace App
            {
                using System;

                public static class User
                {
                    public static int Use({{parameters}}) { {{body}} }
                }
            }
            """);
        INamedTypeSymbol User = Compilation.GetTypeByMetadataName("App.User") ?? throw new AssertionException("No type App.User.");

        return new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate([Compilation], [User]);
    }
}
