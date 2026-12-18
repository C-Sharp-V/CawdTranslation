namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class ResourceTest
{
    private const string RunId = "M:My.Shape.Run(System.Int32[],System.Byte[],System.Collections.Generic.List{System.Int64},System.IO.Stream,System.IO.Stream,System.String)";
    private const string Frame = "modifies (iset o: object {:nowarn} | true)";

    [Test]
    public void TestForeach()
    {
        const string Body = "foreach (int v in values) { if (v < 0) continue; } foreach (int b in bytes) { } foreach (long w in list) { break; }";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "{",
            "    var q_1: array<int32> := {values};",
            "    var j_1: int := 0;",
            "    while j_1 < ArrayLength(q_1) as int",
            "    {",
            "        var {v}: int32 := q_1[j_1];",
            "        j_1 := j_1 + 1;",
            "        if ({v} < 0)",
            "        {",
            "            continue;",
            "        }",
            "    }",
            "}",
            "{",
            "    var q_2: array<uint8> := {bytes};",
            "    var j_2: int := 0;",
            "    while j_2 < ArrayLength(q_2) as int",
            "    {",
            "        var {b}: int32 := (q_2[j_2] as int32);",
            "        j_2 := j_2 + 1;",
            "    }",
            "}",
            "{",
            "    var q_3: seq<int64> := {list}.Elements();",
            "    var j_3: int := 0;",
            "    while j_3 < |q_3|",
            "    {",
            "        var {w}: int64 := q_3[j_3];",
            "        j_3 := j_3 + 1;",
            "        break;",
            "    }",
            "}")));
    }

    [Test]
    public void TestUsing()
    {
        const string Body = "using (s) { } using System.IO.Stream x = t, y = t;";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var h_1: {Stream}? := {s};",
            "var e_1: {Exception}? := null;",
            "var w_1: bool := false;",
            "label l_1:",
            "{",
            "}",
            "{",
            "    if h_1 != null",
            "    {",
            "        h_1.{Dispose}();",
            "    }",
            "}",
            "if e_1 != null",
            "{",
            "    assert false;",
            "}",
            "if w_1",
            "{",
            "    return;",
            "}",
            "var {x}: {Stream} := {t};",
            "var e_2: {Exception}? := null;",
            "var w_2: bool := false;",
            "label l_2:",
            "{",
            "    var {y}: {Stream} := {t};",
            "    var e_3: {Exception}? := null;",
            "    var w_3: bool := false;",
            "    label l_3:",
            "    {",
            "    }",
            "    {",
            "        {y}.{Dispose}();",
            "    }",
            "    if e_3 != null",
            "    {",
            "        e_2 := e_3; break l_2;",
            "    }",
            "    if w_3",
            "    {",
            "        w_2 := true; break l_2;",
            "    }",
            "}",
            "{",
            "    {x}.{Dispose}();",
            "}",
            "if e_2 != null",
            "{",
            "    assert false;",
            "}",
            "if w_2",
            "{",
            "    return;",
            "}")));
    }

    [Test]
    public void TestLock()
    {
        const string Body = "lock (this) { }";

        Assert.That(TranslateRun(Body), Does.StartWith(Lines(
            "var h_1: {Shape} := this;",
            "{Monitor}.{Enter}(h_1);",
            "var e_1: {Exception}? := null;")));
        Assert.That(TranslateRun(Body), Does.Contain(Expand("{\n            {Monitor}.{Exit}(h_1);\n        }")));
    }

    [Test]
    public void TestLocalFunctions()
    {
        const string Body = "int k = 3; int Same(int x) => k; static int Twice(int x) => x; int Get() => count; int Both() => Same(1); int a = Both() + Twice(2) + Get();";

        string Content = Translate(Source(Body)).DafnyFiles[0].Content;
        string Same = Names.Get(IdentifierKind.Method, $"{RunId}/1/Same");
        string Twice = Names.Get(IdentifierKind.Method, $"{RunId}/2/Twice");
        string Get = Names.Get(IdentifierKind.Method, $"{RunId}/3/Get");
        string Both = Names.Get(IdentifierKind.Method, $"{RunId}/4/Both");
        string SameX = Names.Get(IdentifierKind.Parameter, $"{RunId}/1/Same/x");
        string K = Names.Get(IdentifierKind.Variable, $"{RunId}/k");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain($"static method {Same}({SameX}: int32, {K}: int32) returns (result: int32)\n        {Frame}\n    {{\n        result := {K};"));
        Assert.That(Content, Does.Contain($"static method {Both}({K}: int32) returns (result: int32)"), "Both captures what Same captures.");
        Assert.That(Content, Does.Contain($"result := {Expand("{ShapeTrait}")}.{Same}(1, {K});"));
        Assert.That(Content, Does.Contain($"\n    method {Get}() returns (result: int32)"), "Get uses this.");
        Assert.That(Content, Does.Contain($"var h_1: int32 := {Expand("{ShapeTrait}")}.{Both}({K});\n        var h_2: int32 := {Expand("{ShapeTrait}")}.{Twice}(2);\n        var h_3: int32 := {Get}();"));
    }

    [TestCase("foreach (int v in (System.Collections.Generic.IEnumerable<int>)list) { }", UnsupportedCode.UnsupportedCollection, "The collection (System.Collections.Generic.IEnumerable<int>)list of type System.Collections.Generic.IEnumerable<int> is not an array, a framework collection or a LINQ chain.")]
    [TestCase("foreach (byte v in values) { }", UnsupportedCode.ForeachExplicitConversion, "The iteration variable v needs an explicit conversion from int.")]
    [TestCase("int k = 3; k = 4; int Get() => k; int a = Get();", UnsupportedCode.LocalFunctionCapture, "The local function Get captures the variable k, which is not initialized in its declaration, or is assigned.")]
    public void TestUnsupported(string body, UnsupportedCode code, string detail)
        => Assert.That(Translate(Source(body)).UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(code)}: {detail}"));

    private static string Lines(params IEnumerable<string> lines)
        => string.Concat(lines.Select(p => $"        {Expand(p)}\n"));

    private static string Expand(string line)
    {
        Dictionary<string, string> NameTable = new()
        {
            ["{Stream}"] = Names.Get(IdentifierKind.Trait, TestFramework.StreamId),
            ["{Exception}"] = Names.Get(IdentifierKind.Trait, TestFramework.ExceptionId),
            ["{Shape}"] = Names.Get(IdentifierKind.Trait, "T:My.Shape"),
            ["{ShapeTrait}"] = Names.Get(IdentifierKind.Trait, "T:My.Shape"),
            ["{Monitor}"] = Names.Get(IdentifierKind.Trait, TestFramework.MonitorId),
            ["{Enter}"] = Names.Get(IdentifierKind.Method, "Enter(System.Object)"),
            ["{Exit}"] = Names.Get(IdentifierKind.Method, "Exit(System.Object)"),
            ["{Dispose}"] = Names.Get(IdentifierKind.Method, "Dispose"),
            ["{values}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/values"),
            ["{bytes}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/bytes"),
            ["{list}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/list"),
            ["{s}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/s"),
            ["{t}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/t"),
        };

        string Result = line;

        foreach (KeyValuePair<string, string> Entry in NameTable)
            Result = Result.Replace(Entry.Key, Entry.Value, StringComparison.Ordinal);

        foreach (string Local in new[] { "v", "b", "w", "x", "y" })
            Result = Result.Replace($"{{{Local}}}", Names.Get(IdentifierKind.Variable, $"{RunId}/{Local}"), StringComparison.Ordinal);

        return Result;
    }

    // The statements of the body of Run, without the braces of the body.
    private static string TranslateRun(string body)
    {
        TranslationResult Result = Translate(Source(body));

        if (Result.Status != TranslationStatus.Success)
            throw new AssertionException(Result.UnsupportedFeature.Message);

        const string Header = $"{Frame}\n    {{\n";
        string Content = Result.DafnyFiles[0].Content;
        string Run = Names.Get(IdentifierKind.Method, RunId[(RunId.IndexOf(".Run(", StringComparison.Ordinal) + 1)..]);
        int Start = Content.IndexOf(Header, Content.IndexOf($"method {Run}(", StringComparison.Ordinal), StringComparison.Ordinal) + Header.Length;
        int End = Content.IndexOf("\n    }\n", Start - 1, StringComparison.Ordinal) + 1;

        return Content[Start..End];
    }

    private static string Source(string body)
        => $$"""
            #nullable enable
            namespace My
            {
                public class Shape
                {
                    private int count;

                    /// <nothrow/>
                    public void Run(int[] values, byte[] bytes, System.Collections.Generic.List<long> list, System.IO.Stream? s, System.IO.Stream t, string text)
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
