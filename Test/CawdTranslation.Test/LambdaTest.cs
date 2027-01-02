namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class LambdaTest
{
    private const string RunId = "M:My.Shape.Run(System.Int32[],System.String,System.Int32,My.Point,System.Func{System.Int32,System.Int32},System.Collections.Generic.List{System.Int32})";
    private const string Frame = "modifies (iset o: object {:nowarn} | true)";

    [Test]
    public void TestLambdasAndInvocations()
    {
        const string Body = "System.Func<int, bool> f = x => x > k; bool b = f(3); bool b2 = f.Invoke(k); f(1);";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {f}: int32 -> bool := (({1/x}: int32) => ({1/x} > {k}));",
            "var {b}: bool := {f}(3);",
            "var {b2}: bool := {f}({k});",
            "var _ := {f}(1);")));
    }

    [Test]
    public void TestCaptures()
    {
        const string Body = "int c = 2; System.Func<int, int, int> h = (x, y) => x * y + c + R; System.Func<int> z = () => s.Length; System.Func<string, string> w = t => t + s;";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {c}: int32 := 2;",
            "var {h}: (int32, int32) -> int32 := (({1/x}: int32, {1/y}: int32) => ((({1/x} * {1/y}) + {c}) + {R}));",
            "var {z}: () -> int32 := (() => {s}.{Length}());",
            "var {w}: {String} -> {String} := (({3/t}: {String}) => {String}.{Concat}({3/t}, {s}));")));
    }

    [Test]
    public void TestNestedLambdas()
    {
        const string Body = "System.Func<int, System.Func<int, int>> curry = x => y => x - y; int v = curry(1)(2);";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {curry}: int32 -> (int32 -> int32) := (({1/x}: int32) => (({2/y}: int32) => ({1/x} - {2/y})));",
            "var {v}: int32 := {curry}(1)(2);")));
    }

    [Test]
    public void TestRecordMembersAndHoisting()
    {
        const string Body = "System.Func<Point, int> px = p => p.X; System.Func<Point, Point, bool> eq = (p, q) => p == q; int r = Get() + g(k);";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {px}: {Point} -> int32 := (({1/p}: {Point}) => {1/p}.{GetX}());",
            "var {eq}: ({Point}, {Point}) -> bool := (({2/p}: {Point}, {2/q}: {Point}) => {Point}.{PointEquality}({2/p}, {2/q}));",
            "var h_1: int32 := {Get}();",
            "var {r}: int32 := (h_1 + {g}({k}));")));
    }

    [Test]
    public void TestFieldInitializer()
    {
        TranslationResult Result = Translate(Source(string.Empty));
        string Parameter = Names.Get(IdentifierKind.Parameter, "F:My.Shape.F/1/x");
        string Content = Result.DafnyFiles.First(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:My.Shape")}.dfy").Content;

        Assert.That(Content, Does.Contain($"{Names.Get(IdentifierKind.Field, "F:My.Shape.F")} := (({Parameter}: int32) => {Parameter});"));
    }

    [Test]
    public void TestForeachCapture()
    {
        const string Body = "foreach (int e in a) { System.Func<int> fe = () => e; }";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "{",
            "    var q_1: array<int32> := {a};",
            "    var j_1: int := 0;",
            "    while j_1 < ArrayLength(q_1) as int",
            "    {",
            "        var {e}: int32 := q_1[j_1];",
            "        j_1 := j_1 + 1;",
            "        var {fe}: () -> int32 := (() => {e});",
            "    }",
            "}")));
    }

    [Test]
    public void TestStringRanges()
    {
        const string Body = "System.Func<string, string> f = t => t.Length > 2 ? t[..2] : t; System.Func<string, char> c = t => t.Length > 0 ? t[^1] : 'a';";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {f}: {String} -> {String} := (({1/t}: {String}) => (if ({1/t}.{Length}() > 2) then {1/t}.{SubstringRange}(0, (2 - 0)) else {1/t}));",
            "var {c}: {String} -> char16 := (({2/t}: {String}) => (if ({2/t}.{Length}() > 0) then {2/t}.{Chars}(({2/t}.{Length}() - 1)) else 97));")));
    }

    // A pattern that only compares the value with constants reads no state, and declares no variable.
    [TestCase("System.Func<int, bool> f = x => x is > 1 and < 5 or 7;")]
    [TestCase("System.Func<int, bool> f = x => x is not 3;")]
    [TestCase("System.Func<string?, bool> f = t => t is not null;")]
    public void TestPatterns(string body)
        => Assert.That(Translate(Source(body)).Status, Is.EqualTo(TranslationStatus.Success));

    [TestCase("System.Func<int, bool> u = x => x is int n;", UnsupportedCode.LambdaWithState, "The lambda x => x is int n contains int n, which reads mutable state, has an effect, or is not supported in a lambda.")]
    [TestCase("System.Func<int, int> u = x => x + L;", UnsupportedCode.LambdaWithState, "The lambda x => x + L contains L, which reads mutable state, has an effect, or is not supported in a lambda.")]
    [TestCase("System.Func<int, int> u = x => P;", UnsupportedCode.LambdaWithState, "The lambda x => P contains P, which reads mutable state, has an effect, or is not supported in a lambda.")]
    [TestCase("System.Func<int, int> u = x => Get();", UnsupportedCode.LambdaWithState, "The lambda x => Get() calls My.Shape.Get(), which is not a state-free pure method: its body is not an expression or a return statement, which only argument guards can precede.")]
    [TestCase("System.Func<int, int> lst = i => list[i];", UnsupportedCode.LambdaWithState, "The lambda i => list[i] contains list[i], which reads mutable state, has an effect, or is not supported in a lambda.")]
    [TestCase("int m = 1; m = 2; System.Func<int> fm = () => m;", UnsupportedCode.LambdaWithState, "The lambda () => m captures the variable m, which is not initialized in its declaration, or is assigned.")]
    [TestCase("int m = 1; int n = 0; (m, n) = (2, 3); System.Func<int> fm = () => m;", UnsupportedCode.LambdaWithState, "The lambda () => m captures the variable m, which is not initialized in its declaration, or is assigned.")]
    [TestCase("int m; m = 2; System.Func<int> fm = () => m;", UnsupportedCode.LambdaWithState, "The lambda () => m captures the variable m, which is not initialized in its declaration, or is assigned.")]
    [TestCase("int m = 1; m++; System.Func<int> fm = () => m;", UnsupportedCode.LambdaWithState, "The lambda () => m captures the variable m, which is not initialized in its declaration, or is assigned.")]
    [TestCase("int m = 1; Change(ref m); System.Func<int> fm = () => m;", UnsupportedCode.LambdaWithState, "The lambda () => m captures the variable m, which is not initialized in its declaration, or is assigned.")]
    [TestCase("System.Func<int, int> st = x => { int y = x; return y; };", UnsupportedCode.LambdaWithState, "The body of the lambda x => { int y = x; return y; } is not an expression or a block with only a return statement.")]
    [TestCase("System.Func<int, int, int> u = (_, _) => 1;", UnsupportedCode.UnsupportedParameterModifier, "The parameter _ of a lambda has a modifier or a default value, or is a discard.")]
    [TestCase("System.Predicate<int> test = x => true;", UnsupportedCode.UnsupportedDelegateType, "The delegate type System.Predicate<int> is not supported: only Func types, and the delegate types declared in the framework or in the compilation are.")]
    [TestCase("System.Func<int> mg = Get;", UnsupportedCode.MethodGroupConversion, "The method Get is converted to System.Func<int>: only lambdas, and the method groups of framework functions and pure methods that read no mutable state, are converted to delegates.")]
    [TestCase("System.Func<int, int> am = delegate (int x) { return x; };", UnsupportedCode.UnsupportedDelegateType, "The conversion of delegate (int x) { return x; } to System.Func<int, int> is not supported: only lambdas are converted to delegates.")]
    [TestCase("bool same = g == g;", UnsupportedCode.FunctionComparison, "The operator of g == g compares a Func value.")]
    [TestCase("bool same = g != null;", UnsupportedCode.FunctionComparison, "The operator of g != null compares a Func value.")]
    public void TestUnsupported(string body, UnsupportedCode code, string detail)
        => Assert.That(Translate(Source(body)).UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(code)}: {detail}"));

    private static string Lines(params IEnumerable<string> lines)
        => string.Concat(lines.Select(p => $"        {Expand(p)}\n"));

    private static string Expand(string line)
    {
        Dictionary<string, string> NameTable = new()
        {
            ["{String}"] = Names.Get(IdentifierKind.Trait, TestFramework.StringId),
            ["{Concat}"] = Names.Get(IdentifierKind.Method, "Concat(System.String,System.String)"),
            ["{Length}"] = Names.Get(IdentifierKind.Method, "get_Length"),
            ["{SubstringRange}"] = Names.Get(IdentifierKind.Method, "Substring(System.Int32,System.Int32)"),
            ["{Chars}"] = Names.Get(IdentifierKind.Method, "get_Chars(System.Int32)"),
            ["{Point}"] = Names.Get(IdentifierKind.Trait, "T:My.Point"),
            ["{GetX}"] = Names.Get(IdentifierKind.Method, "get_X"),
            ["{PointEquality}"] = Names.Get(IdentifierKind.Method, "op_Equality(My.Point,My.Point)"),
            ["{R}"] = Names.Get(IdentifierKind.Field, "F:My.Shape.R"),
            ["{Get}"] = Names.Get(IdentifierKind.Method, "Get"),
            ["{a}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/a"),
            ["{s}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/s"),
            ["{k}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/k"),
            ["{g}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/g"),
        };

        string Result = line;

        foreach (KeyValuePair<string, string> Entry in NameTable)
            Result = Result.Replace(Entry.Key, Entry.Value, StringComparison.Ordinal);

        for (int Number = 1; Number <= 3; Number++)
        {
            foreach (string Parameter in new[] { "x", "y", "t", "p", "q" })
                Result = Result.Replace($"{{{Number}/{Parameter}}}", Names.Get(IdentifierKind.Parameter, $"{RunId}/{Number}/{Parameter}"), StringComparison.Ordinal);
        }

        foreach (string Local in new[] { "f", "b", "b2", "c", "h", "z", "w", "curry", "v", "px", "eq", "r", "e", "fe" })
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
        string Content = Result.DafnyFiles.First(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:My.Shape")}.dfy").Content;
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
                public record Point(int X, int Y);
                public class Shape
                {
                    public int L;
                    public readonly int R;
                    public int P { get; set; }
                    public readonly System.Func<int, int> F = x => x;
                    /// <nothrow/>
                    public void Change(ref int v) { }
                    /// <nothrow/>
                    public int Get() { ; return 1; }

                    /// <nothrow/>
                    public void Run(int[] a, string s, int k, Point pt, System.Func<int, int> g, System.Collections.Generic.List<int> list)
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
