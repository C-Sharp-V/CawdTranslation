namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class GenericLocalFunctionTest
{
    private const string RunId = "M:My.Shape.Run``1(System.String,System.Int32[],``0)";

    [Test]
    public void TestGenericLocalFunction()
    {
        const string Body = "T Id<T>(T x) => x; int a = Id(1); string b = Id<string>(s);";
        string Content = TranslateShape(Body);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain(Expand("        var {a}: int32 := {Shape}.{Id}<{W}, int32>(1);\n        var {b}: {String} := {Shape}.{Id}<{W}, {String}>({s});\n")));
        Assert.That(Content, Does.Contain(Expand("    static method {Id}<{W}, {T}>({x}: {T}) returns (result: {T})\n")));
    }

    [Test]
    public void TestNestedGenericLocalFunctions()
    {
        const string Body = "U Outer<U>(U u) { U Inner<V>(V v, U w) => w; return Inner(1, u); } int c = Outer(2);";
        string Content = TranslateShape(Body);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain(Expand("        var {c}: int32 := {Shape}.{Outer}<{W}, int32>(2);\n")));
        Assert.That(Content, Does.Contain(Expand("    static method {Outer}<{W}, {U}>({u}: {U}) returns (result: {U})\n")));
        Assert.That(Content, Does.Contain(Expand("        result := {Shape}.{Inner}<{W}, {U}, int32>(1, {u});\n")));
        Assert.That(Content, Does.Contain(Expand("    static method {Inner}<{W}, {U}, {V}>({v}: {V}, {w}: {U}) returns (result: {U})\n")));
    }

    [Test]
    public void TestNullableIterationVariable()
    {
        const string Body = "foreach (int? e in arr) { }";

        Assert.That(TranslateShape(Body), Does.Contain(Expand("            var {e}: Nullable<int32> := HasValue(q_1[j_1]);\n")));
    }

    [TestCase("foreach (long? e in arr) { }", UnsupportedCode.UnsupportedExpression, "The conversion of the elements of type int to long? is not supported.")]
    public void TestUnsupported(string body, UnsupportedCode code, string detail)
        => Assert.That(Translate(Source(body)).UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(code)}: {detail}"));

    private static string Expand(string text)
    {
        const string Outer = $"{RunId}/1/Outer";
        const string Inner = $"{RunId}/2/Inner";

        Dictionary<string, string> NameTable = new()
        {
            ["{Shape}"] = Names.Get(IdentifierKind.Trait, "T:My.Shape"),
            ["{String}"] = Names.Get(IdentifierKind.Trait, TestFramework.StringId),
            ["{W}"] = Names.Get(IdentifierKind.TypeParameter, "Run``1(System.String,System.Int32[],``0)/W"),
            ["{Id}"] = Names.Get(IdentifierKind.Method, $"{RunId}/1/Id"),
            ["{T}"] = Names.Get(IdentifierKind.TypeParameter, $"{RunId}/1/Id/T"),
            ["{x}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/1/Id/x"),
            ["{Outer}"] = Names.Get(IdentifierKind.Method, Outer),
            ["{U}"] = Names.Get(IdentifierKind.TypeParameter, $"{Outer}/U"),
            ["{u}"] = Names.Get(IdentifierKind.Parameter, $"{Outer}/u"),
            ["{Inner}"] = Names.Get(IdentifierKind.Method, Inner),
            ["{V}"] = Names.Get(IdentifierKind.TypeParameter, $"{Inner}/V"),
            ["{v}"] = Names.Get(IdentifierKind.Parameter, $"{Inner}/v"),
            ["{w}"] = Names.Get(IdentifierKind.Parameter, $"{Inner}/w"),
            ["{s}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/s"),
        };

        string Result = text;

        foreach (KeyValuePair<string, string> Entry in NameTable)
            Result = Result.Replace(Entry.Key, Entry.Value, StringComparison.Ordinal);

        foreach (string Local in new[] { "a", "b", "c", "e" })
            Result = Result.Replace($"{{{Local}}}", Names.Get(IdentifierKind.Variable, $"{RunId}/{Local}"), StringComparison.Ordinal);

        return Result;
    }

    private static string TranslateShape(string body)
    {
        TranslationResult Result = Translate(Source(body));

        return Result.Status == TranslationStatus.Success
            ? Result.DafnyFiles.First(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:My.Shape")}.dfy").Content
            : throw new AssertionException(Result.UnsupportedFeature.Message);
    }

    private static string Source(string body)
        => $$"""
            #nullable enable
            namespace My
            {
                public class Shape
                {
                    /// <nothrow/>
                    public void Run<W>(string s, int[] arr, W g)
                    {
                        {{body}}
                    }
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
