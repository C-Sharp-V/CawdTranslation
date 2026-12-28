namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;

[TestFixture]
internal class LinqTest
{
    private const string RunId = "M:My.Shape.Run(System.Int32[],System.String,System.Int32,System.Collections.Generic.List{System.Int32})";
    private const string Frame = "modifies (iset o: object {:nowarn} | true)";

    [Test]
    public void TestCountingQueries()
    {
        const string Body = "bool b = a.Any(); bool b2 = a.Any(x => x > k); bool b3 = a.All(x => x > 0); int n = a.Count(); int n2 = a.Count(x => x > 1);";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {b}: bool := (|{a}[..]| > 0);",
            "var {b2}: bool := (exists i_1 {:nowarn} | 0 <= i_1 < {a}.Length :: (({1/x}: int32) => ({1/x} > {k}))({a}[i_1]));",
            "var {b3}: bool := (forall i_2 {:nowarn} | 0 <= i_2 < {a}.Length :: (({2/x}: int32) => ({2/x} > 0))({a}[i_2]));",
            "var {n}: int32 := (|{a}[..]| as int32);",
            "var {n2}: int32 := (|LinqWhere({a}[..], (({3/x}: int32) => ({3/x} > 1)))| as int32);")));
    }

    [Test]
    public void TestIndexedForms()
    {
        const string Body = "bool t = a.Take(k).All(x => x > 0); bool sk = a.Skip(k).Any(x => x > 0); bool u = a.Skip(1).Take(k).All(x => x > 0); bool v = list.Take(k).Contains(3); bool w = s.Skip(1).All(c => c != 'a');";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {t}: bool := (forall i_1 {:nowarn} | 0 <= i_1 < LinqClamp({k}, {a}.Length) :: (({1/x}: int32) => ({1/x} > 0))({a}[i_1]));",
            "var {sk}: bool := (exists i_2 {:nowarn} | LinqClamp({k}, {a}.Length) <= i_2 < {a}.Length :: (({2/x}: int32) => ({2/x} > 0))({a}[i_2]));",
            "var {u}: bool := (forall i_3 {:nowarn} | LinqClamp(1, {a}.Length) <= i_3 < (LinqClamp(1, {a}.Length) + LinqClamp({k}, {a}.Length - LinqClamp(1, {a}.Length))) :: (({3/x}: int32) => ({3/x} > 0))({a}[i_3]));",
            "var {v}: bool := (exists i_4 {:nowarn} | 0 <= i_4 < LinqClamp({k}, |{list}.Elements()|) :: ({list}.Elements()[i_4] == 3));",
            "var {w}: bool := (forall i_5 {:nowarn} | LinqClamp(1, |{s}.Elements()|) <= i_5 < |{s}.Elements()| :: (({4/c}: char16) => (({4/c} as int32) != 97))({s}.Elements()[i_5]));")));
    }

    [Test]
    public void TestSpanContains()
    {
        const string Body = "bool c = a.Contains(3); bool f = a.Take(k).Contains(2); System.ReadOnlySpan<int> r = a; bool e = r.Contains(k); System.Span<int> w = a; bool d = w.Contains(k); Shape[] xs = [this]; bool q = xs.Contains(this);";
        const string SpanComparer = "Shape[] xs = [this]; bool q = xs.Contains(this, null);";

        Compilation Compilation = Sample.CreateCompilation(source: Source(Body, isSystemImported: true), isLinqReferenced: true);
        SyntaxTree Tree = Compilation.SyntaxTrees.First();
        InvocationExpressionSyntax Call = Tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>().First();

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Compilation.GetSemanticModel(Tree).GetSymbolInfo(Call).Symbol?.ContainingType.ToDisplayString(), Is.EqualTo("System.MemoryExtensions"));
        Assert.That(Translate(Source(SpanComparer, isSystemImported: true)).UnsupportedFeature.Message, Is.EqualTo("CAWD5030: The overload of the LINQ method Contains in xs.Contains(this, null) is not supported."));
        Assert.That(TranslateRun(Body, isSystemImported: true), Is.EqualTo(Lines(
            "var {c}: bool := (exists i_1 {:nowarn} | 0 <= i_1 < {a}.Length :: ({a}[i_1] == 3));",
            "var {f}: bool := (exists i_2 {:nowarn} | 0 <= i_2 < LinqClamp({k}, {a}.Length) :: ({a}[i_2] == 2));",
            "var {r}: {ReadOnlySpan}<int32> := {ReadOnlySpanClass}<int32>.FromArray({a});",
            "var {e}: bool := (exists i_3 {:nowarn} | 0 <= i_3 < |{r}.Elements()| :: ({r}.Elements()[i_3] == {k}));",
            "var {w}: {Span}<int32> := {SpanClass}<int32>.FromArray({a});",
            "var {d}: bool := (exists i_4 {:nowarn} | 0 <= i_4 < |{w}.Elements()| :: ({w}.Elements()[i_4] == {k}));",
            "var {xs}: array<{Shape}> := new {Shape}[1][this];",
            "var {q}: bool := (exists i_5 {:nowarn} | 0 <= i_5 < {xs}.Length :: ({xs}[i_5] == this));")));
    }

    [Test]
    public void TestAssertionWithCapturedVariable()
    {
        const string Body = "int m = k; m = m + 1; System.Diagnostics.Debug.Assert(a.All(x => x <= m));";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {m}: int32 := {k};",
            "{m} := ({m} + 1);",
            "assert (forall i_1 {:nowarn} | 0 <= i_1 < {a}.Length :: (({1/x}: int32) => ({1/x} <= {m}))({a}[i_1]));")));
    }

    [Test]
    public void TestElementQueries()
    {
        const string Body = "int f = a.First(); int f2 = a.First(x => x > 1); int f3 = a.FirstOrDefault(); int f4 = a.FirstOrDefault(x => x > 1);";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {f}: int32 := {a}[..][0];",
            "var {f2}: int32 := LinqWhere({a}[..], (({1/x}: int32) => ({1/x} > 1)))[0];",
            "var {f3}: int32 := (if |{a}[..]| > 0 then {a}[..][0] else 0);",
            "var {f4}: int32 := (if |LinqWhere({a}[..], (({2/x}: int32) => ({2/x} > 1)))| > 0 then LinqWhere({a}[..], (({2/x}: int32) => ({2/x} > 1)))[0] else 0);")));
    }

    [Test]
    public void TestEqualityQueries()
    {
        const string Body = "bool c = a.Select(x => x + 1).Contains(3); bool e = a.Where(x => x > 0).SequenceEqual(a); bool d = a.SequenceEqual(a, null);";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {c}: bool := (exists i_1 {:nowarn} | 0 <= i_1 < |LinqSelect({a}[..], (({1/x}: int32) => ({1/x} + 1)))| :: (LinqSelect({a}[..], (({1/x}: int32) => ({1/x} + 1)))[i_1] == 3));",
            "var {e}: bool := (|LinqWhere({a}[..], (({2/x}: int32) => ({2/x} > 0)))| == |{a}[..]| && forall i_2 {:nowarn} | 0 <= i_2 < |LinqWhere({a}[..], (({2/x}: int32) => ({2/x} > 0)))| :: (LinqWhere({a}[..], (({2/x}: int32) => ({2/x} > 0)))[i_2] == {a}[..][i_2]));",
            "var {d}: bool := (|{a}[..]| == |{a}[..]| && forall i_3 {:nowarn} | 0 <= i_3 < |{a}[..]| :: ({a}[..][i_3] == {a}[..][i_3]));")));
    }

    [Test]
    public void TestChainsAndMaterializations()
    {
        const string Body = "int[] r = a.Where(x => x > 0).Select(x => x * 2).ToArray(); int[] r2 = [.. a.Skip(1).Take(2), 5]; int[] r3 = a.Reverse().Append(1).Concat(a).ToArray();";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var h_1: seq<int32> := LinqSelect(LinqWhere({a}[..], (({1/x}: int32) => ({1/x} > 0))), (({2/x}: int32) => ({2/x} * 2)));",
            "var {r}: array<int32> := new int32[|h_1|](i requires 0 <= i < |h_1| => h_1[i]);",
            "var h_2: seq<int32> := {a}[..][LinqClamp(1, |{a}[..]|)..][..LinqClamp(2, |{a}[..][LinqClamp(1, |{a}[..]|)..]|)] + [5];",
            "var {r2}: array<int32> := new int32[|h_2|](i requires 0 <= i < |h_2| => h_2[i]);",
            "var h_3: seq<int32> := ((LinqReverse({a}[..]) + [1]) + {a}[..]);",
            "var {r3}: array<int32> := new int32[|h_3|](i requires 0 <= i < |h_3| => h_3[i]);")));
    }

    [Test]
    public void TestAggregateQueries()
    {
        const string Body = "int u = a.Sum(); int u2 = a.Sum(x => x * 2); long u3 = a.Select(x => (long)x).Sum(); int m = a.MaxBy(x => -x);";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {u}: int32 := LinqSumInt32({a}[..]);",
            "var {u2}: int32 := LinqSumInt32(LinqSelect({a}[..], (({1/x}: int32) => ({1/x} * 2))));",
            "var {u3}: int64 := LinqSumInt64(LinqSelect({a}[..], (({2/x}: int32) => ({2/x} as int64))));",
            "var {m}: int32 := LinqMaxByInt32({a}[..], (({3/x}: int32) => -{3/x}));")));
    }

    [Test]
    public void TestAggregate()
    {
        Assert.That(TranslateRun("int g = a.Aggregate((x, y) => x + y); int g2 = a.Aggregate(k, (x, y) => x * y); int g3 = a.Aggregate(0, (x, y) => x - y, x => -x);"), Is.EqualTo(Lines(
            "var {g}: int32 := LinqReduce({a}[..], (({1/x}: int32, {1/y}: int32) => ({1/x} + {1/y})));",
            "var {g2}: int32 := LinqAggregate({a}[..], {k}, (({2/x}: int32, {2/y}: int32) => ({2/x} * {2/y})));",
            "var {g3}: int32 := ((({4/x}: int32) => -{4/x}))(LinqAggregate({a}[..], 0, (({3/x}: int32, {3/y}: int32) => ({3/x} - {3/y}))));")));
    }

    [Test]
    public void TestForeachOverChain()
    {
        const string Body = "foreach (int e in a.Where(x => x > k)) { }";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "{",
            "    var q_1: seq<int32> := LinqWhere({a}[..], (({1/x}: int32) => ({1/x} > {k})));",
            "    var j_1: int := 0;",
            "    while j_1 < |q_1|",
            "    {",
            "        var {e}: int32 := q_1[j_1];",
            "        j_1 := j_1 + 1;",
            "    }",
            "}")));
    }

    [Test]
    public void TestFrameworkCollections()
    {
        const string Body = "bool sb = s.Any(c => c == 'a'); System.Func<string, bool> h = t => t.Any(c => c == 'a'); bool lb = list.Any(); string? fs = new string[] { s }.FirstOrDefault();";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {sb}: bool := (exists i_1 {:nowarn} | 0 <= i_1 < |{s}.Elements()| :: (({1/c}: char16) => (({1/c} as int32) == 97))({s}.Elements()[i_1]));",
            "var {h}: {String} -> bool := (({2/t}: {String}) => (exists i_2 {:nowarn} | 0 <= i_2 < |{2/t}.Elements()| :: (({3/c}: char16) => (({3/c} as int32) == 97))({2/t}.Elements()[i_2])));",
            "var {lb}: bool := (|{list}.Elements()| > 0);",
            "var h_1: array<{String}> := new {String}[1][{s}];",
            "var {fs}: {String}? := (if |h_1[..]| > 0 then h_1[..][0] else null);")));
    }

    [TestCase("System.Func<int[], bool> h = t => t.Any();", UnsupportedCode.LambdaWithState, "The lambda t => t.Any() contains t.Any(), which reads mutable state, has an effect, or is not supported in a lambda.")]
    [TestCase("System.Func<string, bool> h = t => t.ToArray().Length > 0;", UnsupportedCode.LambdaWithState, "The lambda t => t.ToArray().Length > 0 contains t.ToArray(), which reads mutable state, has an effect, or is not supported in a lambda.")]
    [TestCase("int m = k; m = m + 1; System.Func<int, bool> f = x => x <= m; System.Diagnostics.Debug.Assert(a.All(f));", UnsupportedCode.LambdaWithState, "The lambda x => x <= m captures the variable m, which is not initialized in its declaration, or is assigned.")]
    [TestCase("_ = a.Where(x => x > 0);", UnsupportedCode.UnsupportedLinqCall, "The LINQ chain a.Where(x => x > 0) is not consumed in the expression where it is written.")]
    [TestCase("int m = a.Max();", UnsupportedCode.UnsupportedLinqCall, "The LINQ method Max is not supported.")]
    [TestCase("double m = a.Select(x => (double)x).Sum();", UnsupportedCode.UnsupportedLinqCall, "The overload of the LINQ method Sum in a.Select(x => (double)x).Sum() is not supported.")]
    [TestCase("int m = a.MaxBy(x => (short)x);", UnsupportedCode.UnsupportedLinqCall, "The overload of the LINQ method MaxBy in a.MaxBy(x => (short)x) is not supported.")]
    [TestCase("bool b = System.Linq.Enumerable.Any(a);", UnsupportedCode.UnsupportedLinqCall, "The LINQ call System.Linq.Enumerable.Any(a) is not written in its reduced form.")]
    [TestCase("System.Action[] h = new System.Action[1]; bool b = h.Contains(h[0]);", UnsupportedCode.FunctionComparison, "Values of the delegate type System.Action are compared.")]
    [TestCase("int m = a.MaxBy(x => x, null);", UnsupportedCode.UnsupportedLinqCall, "The overload of the LINQ method MaxBy in a.MaxBy(x => x, null) is not supported.")]
    [TestCase("int[] r = a.Select((x, i) => x + i).ToArray();", UnsupportedCode.UnsupportedLinqCall, "The overload of the LINQ method Select in a.Select((x, i) => x + i) is not supported.")]
    [TestCase("bool b = a.Take(1..2).Any();", UnsupportedCode.UnsupportedLinqCall, "The overload of the LINQ method Take in a.Take(1..2) is not supported.")]
    [TestCase("int f = a.FirstOrDefault(5);", UnsupportedCode.UnsupportedLinqCall, "The overload of the LINQ method FirstOrDefault in a.FirstOrDefault(5) is not supported.")]
    [TestCase("bool b = a.Contains(1, null);", UnsupportedCode.UnsupportedLinqCall, "The overload of the LINQ method Contains in a.Contains(1, null) is not supported.")]
    [TestCase("bool b = ((System.Collections.Generic.IEnumerable<int>)a).Any();", UnsupportedCode.UnsupportedLinqCall, "The source (System.Collections.Generic.IEnumerable<int>)a of the LINQ call ((System.Collections.Generic.IEnumerable<int>)a).Any() is not an array, a framework collection or a LINQ chain.")]
    [TestCase("bool b = a.Concat((System.Collections.Generic.IEnumerable<int>)a).Any();", UnsupportedCode.UnsupportedLinqCall, "The source (System.Collections.Generic.IEnumerable<int>)a of the LINQ call a.Concat((System.Collections.Generic.IEnumerable<int>)a) is not an array, a framework collection or a LINQ chain.")]
    [TestCase("int[] r = [.. (System.Collections.Generic.IEnumerable<int>)a];", UnsupportedCode.SpreadElement, "The source (System.Collections.Generic.IEnumerable<int>)a of a spread element is not an array, a framework collection or a LINQ chain.")]
    public void TestUnsupported(string body, UnsupportedCode code, string detail)
        => Assert.That(Translate(Source(body)).UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(code)}: {detail}"));

    private static string Lines(params IEnumerable<string> lines)
        => string.Concat(lines.Select(p => $"        {Expand(p)}\n"));

    private static string Expand(string line)
    {
        Dictionary<string, string> NameTable = new()
        {
            ["{String}"] = Names.Get(IdentifierKind.Trait, TestFramework.StringId),
            ["{Shape}"] = Names.Get(IdentifierKind.Trait, "T:My.Shape"),
            ["{ReadOnlySpan}"] = Names.Get(IdentifierKind.InvariantSubset, TestFramework.ReadOnlySpanId),
            ["{ReadOnlySpanClass}"] = Names.Get(IdentifierKind.Datatype, TestFramework.ReadOnlySpanId),
            ["{Span}"] = Names.Get(IdentifierKind.InvariantSubset, TestFramework.WritableSpanId),
            ["{SpanClass}"] = Names.Get(IdentifierKind.Datatype, TestFramework.WritableSpanId),
            ["{a}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/a"),
            ["{s}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/s"),
            ["{k}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/k"),
            ["{list}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/list"),
        };

        string Result = line;

        foreach (KeyValuePair<string, string> Entry in NameTable)
            Result = Result.Replace(Entry.Key, Entry.Value, StringComparison.Ordinal);

        for (int Number = 1; Number <= 4; Number++)
        {
            foreach (string Parameter in new[] { "x", "y", "c", "t" })
                Result = Result.Replace($"{{{Number}/{Parameter}}}", Names.Get(IdentifierKind.Parameter, $"{RunId}/{Number}/{Parameter}"), StringComparison.Ordinal);
        }

        foreach (string Local in new[] { "b", "b2", "b3", "n", "n2", "f", "f2", "f3", "f4", "c", "e", "d", "r", "r2", "r3", "sb", "h", "lb", "fs", "u", "u2", "u3", "m", "g", "g2", "g3", "t", "sk", "v", "w", "xs", "q" })
            Result = Result.Replace($"{{{Local}}}", Names.Get(IdentifierKind.Variable, $"{RunId}/{Local}"), StringComparison.Ordinal);

        return Result;
    }

    // The statements of the body of Run, without the braces of the body.
    private static string TranslateRun(string body)
        => TranslateRun(body, isSystemImported: false);

    // With System imported, C# 14 binds Contains on an array to MemoryExtensions, and Reverse to the method of MemoryExtensions that reverses a span.
    private static string TranslateRun(string body, bool isSystemImported)
    {
        TranslationResult Result = Translate(Source(body, isSystemImported));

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
        => Source(body, isSystemImported: false);

    private static string Source(string body, bool isSystemImported)
        => $$"""
            #nullable enable
            {{(isSystemImported ? "using System;" : string.Empty)}}
            using System.Linq;
            namespace My
            {
                public class Shape
                {
                    /// <nothrow/>
                    public void Run(int[] a, string s, int k, System.Collections.Generic.List<int> list)
                    {
                        {{body}}
                    }
                }
            }
            """;

    private static TranslationResult Translate(string source)
    {
        Compilation Compilation = Sample.CreateCompilation(source: source, isLinqReferenced: true);
        INamedTypeSymbol Shape = Compilation.GetTypeByMetadataName("My.Shape") ?? throw new AssertionException("No type My.Shape.");

        return new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, [Shape]);
    }
}
