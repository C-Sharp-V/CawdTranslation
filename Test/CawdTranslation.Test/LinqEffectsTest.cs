namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class LinqEffectsTest
{
    private const string RunId = "M:My.Shape.Run(System.Int32[],System.Int32,System.Collections.Generic.List{System.Int32})";
    private const string Frame = "modifies (iset o: object {:nowarn} | true)";

    [Test]
    public void TestStatefulQuery()
    {
        string Big = Names.Get(IdentifierKind.Method, "Big(System.Int32)");
        string A = Names.Get(IdentifierKind.Parameter, $"{RunId}/a");
        string K = Names.Get(IdentifierKind.Parameter, $"{RunId}/k");
        string X1 = Names.Get(IdentifierKind.Parameter, $"{RunId}/1/x");
        string X2 = Names.Get(IdentifierKind.Parameter, $"{RunId}/2/x");
        string B = Names.Get(IdentifierKind.Variable, $"{RunId}/b");

        Assert.That(TranslateRun("bool b = a.Where(x => Big(x)).Any(x => x > k);"), Is.EqualTo(Lines(
            $"var h_1: seq<int32> := {A}[..];",
            "var h_2: bool := false;",
            "var h_3: int := 0;",
            "while h_3 < |h_1|",
            "    invariant 0 <= h_3 <= |h_1|",
            "{",
            "    var h_4: int32 := h_1[h_3];",
            "    h_3 := h_3 + 1;",
            $"    var {X1}: int32 := h_4;",
            $"    var h_5: bool := {Big}({X1});",
            "    if h_5",
            "    {",
            $"        var {X2}: int32 := h_4;",
            $"        if ({X2} > {K})",
            "        {",
            "            h_2 := true;",
            "            break;",
            "        }",
            "    }",
            "}",
            $"var {B}: bool := h_2;")));
    }

    [Test]
    public void TestStatefulSpread()
    {
        string Big = Names.Get(IdentifierKind.Method, "Big(System.Int32)");
        string List = Names.Get(IdentifierKind.Parameter, $"{RunId}/list");
        string X1 = Names.Get(IdentifierKind.Parameter, $"{RunId}/1/x");

        Assert.That(TranslateRun("int[] r = [.. list.Where(x => Big(x))];"), Does.StartWith(Lines(
            $"var h_1: seq<int32> := {List}.Elements();",
            "var h_2: seq<int32> := [];",
            "var h_3: int := 0;",
            "while h_3 < |h_1|",
            "    invariant 0 <= h_3 <= |h_1|",
            "    invariant |h_2| <= h_3",
            "{",
            "    var h_4: int32 := h_1[h_3];",
            "    h_3 := h_3 + 1;",
            $"    var {X1}: int32 := h_4;",
            $"    var h_5: bool := {Big}({X1});",
            "    if h_5",
            "    {",
            "        h_2 := h_2 + [h_4];",
            "    }",
            "}")));
    }

    [TestCase("int c = a.Where(x => Big(x)).Count();")]
    [TestCase("int c = a.Count(x => Big(x));")]
    public void TestStatefulCount(string body)
    {
        string Big = Names.Get(IdentifierKind.Method, "Big(System.Int32)");
        string A = Names.Get(IdentifierKind.Parameter, $"{RunId}/a");
        string X1 = Names.Get(IdentifierKind.Parameter, $"{RunId}/1/x");
        string C = Names.Get(IdentifierKind.Variable, $"{RunId}/c");

        Assert.That(TranslateRun(body), Is.EqualTo(Lines(
            $"var h_1: seq<int32> := {A}[..];",
            "var h_2: int := 0;",
            "var h_3: int := 0;",
            "while h_3 < |h_1|",
            "    invariant 0 <= h_3 <= |h_1|",
            "    invariant 0 <= h_2 <= h_3",
            "{",
            "    var h_4: int32 := h_1[h_3];",
            "    h_3 := h_3 + 1;",
            $"    var {X1}: int32 := h_4;",
            $"    var h_5: bool := {Big}({X1});",
            "    if h_5",
            "    {",
            "        h_2 := h_2 + 1;",
            "    }",
            "}",
            $"var {C}: int32 := (h_2 as int32);")));
    }

    [Test]
    public void TestStatefulAll()
    {
        string Big = Names.Get(IdentifierKind.Method, "Big(System.Int32)");
        string A = Names.Get(IdentifierKind.Parameter, $"{RunId}/a");
        string K = Names.Get(IdentifierKind.Parameter, $"{RunId}/k");
        string X1 = Names.Get(IdentifierKind.Parameter, $"{RunId}/1/x");
        string X2 = Names.Get(IdentifierKind.Parameter, $"{RunId}/2/x");
        string B = Names.Get(IdentifierKind.Variable, $"{RunId}/b");

        Assert.That(TranslateRun("bool b = a.Where(x => Big(x)).All(x => x > k);"), Is.EqualTo(Lines(
            $"var h_1: seq<int32> := {A}[..];",
            "var h_2: bool := true;",
            "var h_3: int := 0;",
            "while h_3 < |h_1|",
            "    invariant 0 <= h_3 <= |h_1|",
            "{",
            "    var h_4: int32 := h_1[h_3];",
            "    h_3 := h_3 + 1;",
            $"    var {X1}: int32 := h_4;",
            $"    var h_5: bool := {Big}({X1});",
            "    if h_5",
            "    {",
            $"        var {X2}: int32 := h_4;",
            $"        if !(({X2} > {K}))",
            "        {",
            "            h_2 := false;",
            "            break;",
            "        }",
            "    }",
            "}",
            $"var {B}: bool := h_2;")));
    }

    [Test]
    public void TestStatefulContains()
    {
        string Big = Names.Get(IdentifierKind.Method, "Big(System.Int32)");
        string A = Names.Get(IdentifierKind.Parameter, $"{RunId}/a");
        string K = Names.Get(IdentifierKind.Parameter, $"{RunId}/k");
        string X1 = Names.Get(IdentifierKind.Parameter, $"{RunId}/1/x");
        string B = Names.Get(IdentifierKind.Variable, $"{RunId}/b");

        Assert.That(TranslateRun("bool b = a.Where(x => Big(x)).Contains(k);"), Is.EqualTo(Lines(
            $"var h_1: seq<int32> := {A}[..];",
            $"var h_2: int32 := {K};",
            "var h_3: bool := false;",
            "var h_4: int := 0;",
            "while h_4 < |h_1|",
            "    invariant 0 <= h_4 <= |h_1|",
            "{",
            "    var h_5: int32 := h_1[h_4];",
            "    h_4 := h_4 + 1;",
            $"    var {X1}: int32 := h_5;",
            $"    var h_6: bool := {Big}({X1});",
            "    if h_6",
            "    {",
            "        if (h_5 == h_2)",
            "        {",
            "            h_3 := true;",
            "            break;",
            "        }",
            "    }",
            "}",
            $"var {B}: bool := h_3;")));
    }

    [Test]
    public void TestStatefulFirstOrDefault()
    {
        string Big = Names.Get(IdentifierKind.Method, "Big(System.Int32)");
        string A = Names.Get(IdentifierKind.Parameter, $"{RunId}/a");
        string X1 = Names.Get(IdentifierKind.Parameter, $"{RunId}/1/x");
        string F = Names.Get(IdentifierKind.Variable, $"{RunId}/f");

        Assert.That(TranslateRun("int f = a.Where(x => Big(x)).FirstOrDefault();"), Is.EqualTo(Lines(
            $"var h_1: seq<int32> := {A}[..];",
            "var h_2: int32 := 0;",
            "var h_3: int := 0;",
            "while h_3 < |h_1|",
            "    invariant 0 <= h_3 <= |h_1|",
            "{",
            "    var h_4: int32 := h_1[h_3];",
            "    h_3 := h_3 + 1;",
            $"    var {X1}: int32 := h_4;",
            $"    var h_5: bool := {Big}({X1});",
            "    if h_5",
            "    {",
            "        h_2 := h_4;",
            "        break;",
            "    }",
            "}",
            $"var {F}: int32 := h_2;")));
    }

    [Test]
    public void TestStatefulChain()
    {
        string Big = Names.Get(IdentifierKind.Method, "Big(System.Int32)");
        string A = Names.Get(IdentifierKind.Parameter, $"{RunId}/a");
        string X1 = Names.Get(IdentifierKind.Parameter, $"{RunId}/1/x");
        string X2 = Names.Get(IdentifierKind.Parameter, $"{RunId}/2/x");
        string B = Names.Get(IdentifierKind.Variable, $"{RunId}/b");

        Assert.That(TranslateRun("bool b = a.Where(x => Big(x)).Select(x => x + 1).Any();"), Is.EqualTo(Lines(
            $"var h_1: seq<int32> := {A}[..];",
            "var h_2: bool := false;",
            "var h_3: int := 0;",
            "while h_3 < |h_1|",
            "    invariant 0 <= h_3 <= |h_1|",
            "{",
            "    var h_4: int32 := h_1[h_3];",
            "    h_3 := h_3 + 1;",
            $"    var {X1}: int32 := h_4;",
            $"    var h_5: bool := {Big}({X1});",
            "    if h_5",
            "    {",
            $"        var {X2}: int32 := h_4;",
            $"        var h_6: int32 := ({X2} + 1);",
            "        h_2 := true;",
            "        break;",
            "    }",
            "}",
            $"var {B}: bool := h_2;")));
    }

    [Test]
    public void TestStatefulSpreadChain()
    {
        string Big = Names.Get(IdentifierKind.Method, "Big(System.Int32)");
        string List = Names.Get(IdentifierKind.Parameter, $"{RunId}/list");
        string X1 = Names.Get(IdentifierKind.Parameter, $"{RunId}/1/x");
        string X2 = Names.Get(IdentifierKind.Parameter, $"{RunId}/2/x");
        string R = Names.Get(IdentifierKind.Variable, $"{RunId}/r");

        Assert.That(TranslateRun("int[] r = [.. list.Where(x => Big(x)).Select(x => x + 1)];"), Is.EqualTo(Lines(
            $"var h_1: seq<int32> := {List}.Elements();",
            "var h_2: seq<int32> := [];",
            "var h_3: int := 0;",
            "while h_3 < |h_1|",
            "    invariant 0 <= h_3 <= |h_1|",
            "    invariant |h_2| <= h_3",
            "{",
            "    var h_4: int32 := h_1[h_3];",
            "    h_3 := h_3 + 1;",
            $"    var {X1}: int32 := h_4;",
            $"    var h_5: bool := {Big}({X1});",
            "    if h_5",
            "    {",
            $"        var {X2}: int32 := h_4;",
            $"        var h_6: int32 := ({X2} + 1);",
            "        h_2 := h_2 + [h_6];",
            "    }",
            "}",
            "var h_7: seq<int32> := h_2;",
            $"var {R}: array<int32> := new int32[|h_7|](i requires 0 <= i < |h_7| => h_7[i]);")));
    }

    // A Func value is stored in a temporary before the loop, and applied to each element.
    [Test]
    public void TestStatefulQueryWithFuncValue()
    {
        string Big = Names.Get(IdentifierKind.Method, "Big(System.Int32)");
        string A = Names.Get(IdentifierKind.Parameter, $"{RunId}/a");
        string K = Names.Get(IdentifierKind.Parameter, $"{RunId}/k");
        string X1 = Names.Get(IdentifierKind.Parameter, $"{RunId}/1/x");
        string X2 = Names.Get(IdentifierKind.Parameter, $"{RunId}/2/x");
        string B = Names.Get(IdentifierKind.Variable, $"{RunId}/b");
        string F = Names.Get(IdentifierKind.Variable, $"{RunId}/f");

        Assert.That(TranslateRun("System.Func<int, bool> f = x => x > k; bool b = a.Where(x => Big(x)).Any(f);"), Is.EqualTo(Lines(
            $"var {F}: int32 -> bool := (({X1}: int32) => ({X1} > {K}));",
            $"var h_1: seq<int32> := {A}[..];",
            $"var h_2: int32 -> bool := {F};",
            "var h_3: bool := false;",
            "var h_4: int := 0;",
            "while h_4 < |h_1|",
            "    invariant 0 <= h_4 <= |h_1|",
            "{",
            "    var h_5: int32 := h_1[h_4];",
            "    h_4 := h_4 + 1;",
            $"    var {X2}: int32 := h_5;",
            $"    var h_6: bool := {Big}({X2});",
            "    if h_6",
            "    {",
            "        if h_2(h_5)",
            "        {",
            "            h_3 := true;",
            "            break;",
            "        }",
            "    }",
            "}",
            $"var {B}: bool := h_3;")));
    }

    // A method group is converted to a lambda stored before the loop.
    [Test]
    public void TestStatefulQueryWithMethodGroup()
    {
        string Shape = Names.Get(IdentifierKind.Trait, "T:My.Shape");
        string Big = Names.Get(IdentifierKind.Method, "Big(System.Int32)");
        string IsPositive = Names.Get(IdentifierKind.Method, "IsPositive(System.Int32)");
        string A = Names.Get(IdentifierKind.Parameter, $"{RunId}/a");
        string X1 = Names.Get(IdentifierKind.Parameter, $"{RunId}/1/x");
        string B = Names.Get(IdentifierKind.Variable, $"{RunId}/b");

        Assert.That(TranslateRun("bool b = a.Where(x => Big(x)).Any(IsPositive);"), Is.EqualTo(Lines(
            $"var h_1: seq<int32> := {A}[..];",
            $"var h_2: int32 -> bool := ((i_1: int32) => {Shape}.{IsPositive}(i_1));",
            "var h_3: bool := false;",
            "var h_4: int := 0;",
            "while h_4 < |h_1|",
            "    invariant 0 <= h_4 <= |h_1|",
            "{",
            "    var h_5: int32 := h_1[h_4];",
            "    h_4 := h_4 + 1;",
            $"    var {X1}: int32 := h_5;",
            $"    var h_6: bool := {Big}({X1});",
            "    if h_6",
            "    {",
            "        if h_2(h_5)",
            "        {",
            "            h_3 := true;",
            "            break;",
            "        }",
            "    }",
            "}",
            $"var {B}: bool := h_3;")));
    }

    // A Func value given to Aggregate is applied to the accumulator and the element.
    [Test]
    public void TestStatefulAggregateWithFuncValue()
    {
        string Big = Names.Get(IdentifierKind.Method, "Big(System.Int32)");
        string A = Names.Get(IdentifierKind.Parameter, $"{RunId}/a");
        string X1 = Names.Get(IdentifierKind.Parameter, $"{RunId}/1/x");
        string X2 = Names.Get(IdentifierKind.Parameter, $"{RunId}/2/x");
        string Y1 = Names.Get(IdentifierKind.Parameter, $"{RunId}/1/y");
        string G = Names.Get(IdentifierKind.Variable, $"{RunId}/g");
        string S = Names.Get(IdentifierKind.Variable, $"{RunId}/s");

        Assert.That(TranslateRun("System.Func<int, int, int> g = (x, y) => x + y; int s = a.Where(x => Big(x)).Aggregate(0, g);"), Is.EqualTo(Lines(
            $"var {G}: (int32, int32) -> int32 := (({X1}: int32, {Y1}: int32) => ({X1} + {Y1}));",
            $"var h_1: seq<int32> := {A}[..];",
            "var h_2: int32 := 0;",
            "var h_3: int := 0;",
            "while h_3 < |h_1|",
            "    invariant 0 <= h_3 <= |h_1|",
            "{",
            "    var h_4: int32 := h_1[h_3];",
            "    h_3 := h_3 + 1;",
            $"    var {X2}: int32 := h_4;",
            $"    var h_5: bool := {Big}({X2});",
            "    if h_5",
            "    {",
            $"        h_2 := ({G})(h_2, h_4);",
            "    }",
            "}",
            $"var {S}: int32 := h_2;")));
    }

    [Test]
    public void TestStatefulAggregates()
    {
        string Big = Names.Get(IdentifierKind.Method, "Big(System.Int32)");
        string A = Names.Get(IdentifierKind.Parameter, $"{RunId}/a");
        string X1 = Names.Get(IdentifierKind.Parameter, $"{RunId}/1/x");
        string X2 = Names.Get(IdentifierKind.Parameter, $"{RunId}/2/x");
        string X3 = Names.Get(IdentifierKind.Parameter, $"{RunId}/3/x");
        string T = Names.Get(IdentifierKind.Variable, $"{RunId}/t");
        string M = Names.Get(IdentifierKind.Variable, $"{RunId}/m");

        Assert.That(TranslateRun("int t = a.Sum(x => Big(x) ? 1 : 0); int m = a.Where(x => Big(x)).MaxBy(x => -x);"), Is.EqualTo(Lines(
            $"var h_1: seq<int32> := {A}[..];",
            "var h_2: seq<int32> := [];",
            "var h_3: int := 0;",
            "while h_3 < |h_1|",
            "    invariant 0 <= h_3 <= |h_1|",
            "{",
            "    var h_4: int32 := h_1[h_3];",
            "    h_3 := h_3 + 1;",
            $"    var {X1}: int32 := h_4;",
            $"    var h_5: bool := {Big}({X1});",
            "    h_2 := h_2 + [(if h_5 then 1 else 0)];",
            "}",
            $"var {T}: int32 := LinqSumInt32(h_2);",
            $"var h_6: seq<int32> := {A}[..];",
            "var h_7: seq<int32> := [];",
            "var h_8: int := 0;",
            "while h_8 < |h_6|",
            "    invariant 0 <= h_8 <= |h_6|",
            "{",
            "    var h_9: int32 := h_6[h_8];",
            "    h_8 := h_8 + 1;",
            $"    var {X2}: int32 := h_9;",
            $"    var h_10: bool := {Big}({X2});",
            "    if h_10",
            "    {",
            "        h_7 := h_7 + [h_9];",
            "    }",
            "}",
            $"var {M}: int32 := LinqMaxByInt32(h_7, (({X3}: int32) => -{X3}));")));
    }

    [Test]
    public void TestStatefulAggregate()
    {
        string Big = Names.Get(IdentifierKind.Method, "Big(System.Int32)");
        string A = Names.Get(IdentifierKind.Parameter, $"{RunId}/a");
        string K = Names.Get(IdentifierKind.Parameter, $"{RunId}/k");
        string X1 = Names.Get(IdentifierKind.Parameter, $"{RunId}/1/x");
        string Y1 = Names.Get(IdentifierKind.Parameter, $"{RunId}/1/y");
        string G = Names.Get(IdentifierKind.Variable, $"{RunId}/g");

        Assert.That(TranslateRun("int g = a.Aggregate(k, (x, y) => Big(y) ? x : y);"), Is.EqualTo(Lines(
            $"var h_1: seq<int32> := {A}[..];",
            $"var h_2: int32 := {K};",
            "var h_3: int := 0;",
            "while h_3 < |h_1|",
            "    invariant 0 <= h_3 <= |h_1|",
            "{",
            "    var h_4: int32 := h_1[h_3];",
            "    h_3 := h_3 + 1;",
            $"    var {X1}: int32 := h_2;",
            $"    var {Y1}: int32 := h_4;",
            $"    var h_5: bool := {Big}({Y1});",
            $"    h_2 := (if h_5 then {X1} else {Y1});",
            "}",
            $"var {G}: int32 := h_2;")));
    }

    [TestCase("int g = a.Aggregate((x, y) => Big(y) ? x : y);", UnsupportedCode.UnsupportedLinqCall, "The LINQ query Aggregate without a seed in a.Aggregate((x, y) => Big(y) ? x : y) is not supported with a lambda that reads mutable state or has effects.")]
    [TestCase("int g = a.Aggregate(0, (x, y) => x + y, x => Big(x) ? 1 : 0);", UnsupportedCode.UnsupportedLinqCall, "The result selector x => Big(x) ? 1 : 0 of a.Aggregate(0, (x, y) => x + y, x => Big(x) ? 1 : 0) reads mutable state or has effects.")]
    [TestCase("int m = a.MaxBy(x => Big(x) ? 1 : 0);", UnsupportedCode.UnsupportedLinqCall, "The key x => Big(x) ? 1 : 0 of a.MaxBy(x => Big(x) ? 1 : 0) reads mutable state or has effects.")]
    [TestCase("int f = a.Where(x => Big(x)).First();", UnsupportedCode.UnsupportedLinqCall, "The LINQ query First in a.Where(x => Big(x)).First() is not supported with a lambda that reads mutable state or has effects.")]
    [TestCase("bool b = a.Where(x => Big(x)).Skip(1).Any();", UnsupportedCode.UnsupportedLinqCall, "The LINQ chain Skip in a.Where(x => Big(x)).Skip(1) is not supported with a lambda that reads mutable state or has effects.")]
    [TestCase("foreach (int v in a.Where(x => Big(x))) { }", UnsupportedCode.UnsupportedLinqCall, "The LINQ chain a.Where(x => Big(x)) has a lambda that reads mutable state or has effects, and is the collection of a foreach statement.")]
    [TestCase("while (a.Any(x => Big(x))) { break; }", UnsupportedCode.UnsupportedLinqCall, "The LINQ call a.Any(x => Big(x)), with a lambda that reads mutable state or has effects, is in the condition of a loop.")]
    [TestCase("bool b = a.Any(x => { int y = x; return Big(y); });", UnsupportedCode.LambdaWithState, "The body of the lambda x => { int y = x; return Big(y); } is not an expression or a block with only a return statement.")]
    [TestCase("System.Func<int, bool> f = y => a.Any(x => Big(x));", UnsupportedCode.LambdaWithState, "The lambda y => a.Any(x => Big(x)) contains a.Any(x => Big(x)), which reads mutable state, has an effect, or is not supported in a lambda.")]
    [TestCase("System.Collections.Generic.IEnumerable<int> e = a; bool b = e.Where(x => Big(x)).Any();", UnsupportedCode.ArrayConversion, "The array a is converted to System.Collections.Generic.IEnumerable<int>.")]
    [TestCase("do { } while (a.Where(x => Big(x)).Any());", UnsupportedCode.UnsupportedLinqCall, "The LINQ call a.Where(x => Big(x)).Any(), with a lambda that reads mutable state or has effects, is in the condition of a loop.")]
    [TestCase("for (; a.Where(x => Big(x)).Any();) { }", UnsupportedCode.UnsupportedLinqCall, "The LINQ call a.Where(x => Big(x)).Any(), with a lambda that reads mutable state or has effects, is in the condition of a loop.")]
    [TestCase("int s = a.Where(x => Big(x)).Aggregate(0, (x, y) => { int z = x + y; return z; });", UnsupportedCode.LambdaWithState, "The body of the lambda (x, y) => { int z = x + y; return z; } is not an expression or a block with only a return statement.")]
    public void TestUnsupported(string body, UnsupportedCode code, string detail)
        => Assert.That(Translate(Source(body)).UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(code)}: {detail}"));

    private static string Lines(params IEnumerable<string> lines)
        => string.Concat(lines.Select(p => $"        {p}\n"));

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
            using System.Linq;
            namespace My
            {
                public class Shape
                {
                    /// <nothrow/>
                    public bool Big(int value) { ; return value > 10; }

                    /// <nothrow/>
                    public static bool IsPositive(int value) => value > 0;

                    /// <nothrow/>
                    public void Run(int[] a, int k, System.Collections.Generic.List<int> list)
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
