namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

[TestFixture]
internal class LoopInvariantTest
{
    private const string RunId = "M:My.Shape.Run(System.Int32[],System.Collections.Generic.List{System.Int32},System.String,System.Int32)";
    private const string Frame = "modifies (iset o: object {:nowarn} | true)";

    [Test]
    public void TestWhile()
    {
        const string Body = "int i = 0; while (i < n) { Loop.Invariant(0 <= i && i <= n); Loop.Invariant(i >= 0); i = i + 1; }";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {i}: int32 := 0;",
            "while ({i} < {n})",
            "    invariant ((0 <= {i}) && ({i} <= {n}))",
            "    invariant ({i} >= 0)",
            "{",
            "    {i} := ({i} + 1);",
            "}")));
    }

    [Test]
    public void TestFor()
    {
        const string Body = "int s = 0; for (int i = 0; i < n; i++) { Loop.Invariant(0 <= i && i <= n); Loop.Invariant(s == i); s = s + 1; }";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {s}: int32 := 0;",
            "{",
            "    var {i}: int32 := 0;",
            "    while ({i} < {n})",
            "        invariant ((0 <= {i}) && ({i} <= {n}))",
            "        invariant ({s} == {i})",
            "    {",
            "        {s} := ({s} + 1);",
            "        {i} := {i} + 1;",
            "    }",
            "}")));
    }

    [Test]
    public void TestDo()
    {
        const string Body = "int i = 0; do { i = i + 1; Loop.Invariant(1 <= i); } while (i < n);";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {i}: int32 := 0;",
            "label dw_1:",
            "{",
            "    label dc_1:",
            "    {",
            "        {i} := ({i} + 1);",
            "    }",
            "    while ({i} < {n})",
            "        invariant (1 <= {i})",
            "    {",
            "        {i} := ({i} + 1);",
            "    }",
            "}")));
    }

    [Test]
    [TestCase("Loop.Decreases(n - i);", "({n} - {i})")]
    [TestCase("Loop.Decreases((long)n - i);", "(({n} as int64) - ({i} as int64))")]
    [TestCase("Loop.Decreases(n, i, n - i);", "{n}, {i}, ({n} - {i})")]
    [TestCase("Loop.Decreases(nextValues: i, value: n);", "{n}, {i}")]
    public void TestDecreases(string call, string clause)
    {
        string Body = $"int i = 0; while (i < n) {{ Loop.Invariant(i >= 0); {call} i = i + 1; }}";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {i}: int32 := 0;",
            "while ({i} < {n})",
            "    invariant ({i} >= 0)",
            $"    decreases {clause}",
            "{",
            "    {i} := ({i} + 1);",
            "}")));
    }

    [Test]
    [TestCase("Loop.Decreases(n - i); Loop.Invariant(i >= 0); Loop.Invariant(i <= n);")]
    [TestCase("Loop.Invariant(i >= 0); Loop.Decreases(n - i); Loop.Invariant(i <= n);")]
    [TestCase("Loop.Invariant(i >= 0); Loop.Invariant(i <= n); Loop.Decreases(n - i);")]
    public void TestDecreasesOrder(string calls)
    {
        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(TranslateRun($"for (int i = 0; i < n; i++) {{ {calls} }}"), Is.EqualTo(Lines(
            "{",
            "    var {i}: int32 := 0;",
            "    while ({i} < {n})",
            "        invariant ({i} >= 0)",
            "        invariant ({i} <= {n})",
            "        decreases ({n} - {i})",
            "    {",
            "        {i} := {i} + 1;",
            "    }",
            "}")));
        Assert.That(TranslateRun($"int i = 0; do {{ i = i + 1; {calls} }} while (i < n);"), Is.EqualTo(Lines(
            "var {i}: int32 := 0;",
            "label dw_1:",
            "{",
            "    label dc_1:",
            "    {",
            "        {i} := ({i} + 1);",
            "    }",
            "    while ({i} < {n})",
            "        invariant ({i} >= 0)",
            "        invariant ({i} <= {n})",
            "        decreases ({n} - {i})",
            "    {",
            "        {i} := ({i} + 1);",
            "    }",
            "}")));
    }

    [Test]
    public void TestDecreasesAlone()
    {
        const string Body = "int i = n; while (i > 0) { Loop.Decreases(i); i = i - 1; }";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {i}: int32 := {n};",
            "while ({i} > 0)",
            "    decreases {i}",
            "{",
            "    {i} := ({i} - 1);",
            "}")));
    }

    [Test]
    public void TestForeachPosition()
    {
        const string Body = "int c = 0; foreach (int v in values) { Loop.Invariant(c <= values.Position); } foreach (int w in list) { Loop.Invariant(list.Position >= 0); } foreach (char x in text) { Loop.Invariant(text.Position >= 0); }";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {c}: int32 := 0;",
            "{",
            "    var q_1: array<int32> := {values};",
            "    var j_1: int := 0;",
            "    while j_1 < ArrayLength(q_1) as int",
            "        invariant 0 <= j_1 <= ArrayLength(q_1) as int",
            "        invariant ({c} <= (j_1 as int32))",
            "    {",
            "        var {v}: int32 := q_1[j_1];",
            "        j_1 := j_1 + 1;",
            "    }",
            "}",
            "{",
            "    var q_2: seq<int32> := {list}.Elements();",
            "    var j_2: int := 0;",
            "    while j_2 < |q_2|",
            "        invariant 0 <= j_2 <= |q_2|",
            "        invariant ((j_2 as int32) >= 0)",
            "    {",
            "        var {w}: int32 := q_2[j_2];",
            "        j_2 := j_2 + 1;",
            "    }",
            "}",
            "{",
            "    var q_3: seq<char16> := {text}.Elements();",
            "    var j_3: int := 0;",
            "    while j_3 < |q_3|",
            "        invariant 0 <= j_3 <= |q_3|",
            "        invariant ((j_3 as int32) >= 0)",
            "    {",
            "        var {x}: char16 := q_3[j_3];",
            "        j_3 := j_3 + 1;",
            "    }",
            "}")));
    }

    [Test]
    public void TestNestedPosition()
    {
        const string Body = "int c = 0; foreach (int v in values) { foreach (int w in list) { Loop.Invariant(c == values.Position + list.Position); c = c + 1; } int i = 0; while (i < n) { Loop.Invariant(values.Position >= 0); i = i + 1; } }";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {c}: int32 := 0;",
            "{",
            "    var q_1: array<int32> := {values};",
            "    var j_1: int := 0;",
            "    while j_1 < ArrayLength(q_1) as int",
            "        invariant 0 <= j_1 <= ArrayLength(q_1) as int",
            "    {",
            "        var {v}: int32 := q_1[j_1];",
            "        j_1 := j_1 + 1;",
            "        {",
            "            var q_2: seq<int32> := {list}.Elements();",
            "            var j_2: int := 0;",
            "            while j_2 < |q_2|",
            "                invariant 0 <= j_2 <= |q_2|",
            "                invariant ({c} == (((j_1 - 1) as int32) + (j_2 as int32)))",
            "            {",
            "                var {w}: int32 := q_2[j_2];",
            "                j_2 := j_2 + 1;",
            "                {c} := ({c} + 1);",
            "            }",
            "        }",
            "        var {i}: int32 := 0;",
            "        while ({i} < {n})",
            "            invariant (((j_1 - 1) as int32) >= 0)",
            "        {",
            "            {i} := ({i} + 1);",
            "        }",
            "    }",
            "}")));
    }

    [Test]
    public void TestPositionOfMemberChain()
    {
        const string Body = "foreach (int v in this.items) { Loop.Invariant(items.Position >= 0); foreach (int w in items) { Loop.Invariant(this.items.Position >= 0); } }";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "{",
            "    var q_1: array<int32> := this.{items};",
            "    var j_1: int := 0;",
            "    while j_1 < ArrayLength(q_1) as int",
            "        invariant 0 <= j_1 <= ArrayLength(q_1) as int",
            "        invariant ((j_1 as int32) >= 0)",
            "    {",
            "        var {v}: int32 := q_1[j_1];",
            "        j_1 := j_1 + 1;",
            "        {",
            "            var q_2: array<int32> := {items};",
            "            var j_2: int := 0;",
            "            while j_2 < ArrayLength(q_2) as int",
            "                invariant 0 <= j_2 <= ArrayLength(q_2) as int",
            "                invariant ((j_2 as int32) >= 0)",
            "            {",
            "                var {w}: int32 := q_2[j_2];",
            "                j_2 := j_2 + 1;",
            "            }",
            "        }",
            "    }",
            "}")));
    }

    [Test]
    [TestCase("foreach (int v in Shape.Stored) { Loop.Invariant(Stored.Position >= 0); }")]
    [TestCase("foreach (int v in My.Shape.Stored) { Loop.Invariant(Shape.Stored.Position >= 0); }")]
    [TestCase("foreach (int v in Values) { Loop.Invariant(this.Values.Position >= 0); }")]
    [TestCase("int[] a = values; foreach (int v in a) { Loop.Invariant(a.Position >= 0); }")]
    [TestCase("System.ReadOnlySpan<int> a = values; foreach (int v in a) { Loop.Invariant(a.Position >= 0); }")]
    [TestCase("System.Span<int> a = values; foreach (int v in a) { Loop.Invariant(a.Position >= 0); }")]
    [TestCase("foreach (int v in Self.items) { Loop.Invariant(this.Self.items.Position >= 0); }")]
    public void TestPositionOfChain(string body)
        => Assert.That(TranslateRun(body), Does.Contain("invariant ((j_1 as int32) >= 0)\n"));

    [Test]
    public void TestCapturedVariable()
    {
        const string Body = "int m = 0; for (int i = 0; i < n; i++) { Loop.Invariant(values.Take(i).All(x => x <= m)); m = m + 1; }";

        Assert.That(TranslateRun(Body), Does.Contain(Lines("    invariant (forall i_1 {:nowarn} | 0 <= i_1 < LinqClamp({i}, {values}.Length) :: (({1/x}: int32) => ({1/x} <= {m}))({values}[i_1]))")));
    }

    [Test]
    public void TestInvariantCallsDontThrow()
    {
        const string Body = "int i = 0; while (i < n) { Loop.Invariant(i >= 0); i = i + 1; }";

        TranslationResult Result = Translate(Source(Body), LoopHelper.Source);
        string Run = Names.Get(IdentifierKind.Method, RunId[(RunId.IndexOf(".Run(", StringComparison.Ordinal) + 1)..]);

        Assert.That(Result.DafnyFiles[0].Content, Does.Contain(Expand($"method {Run}({{values}}: array<int32>, {{list}}: {{List}}<int32>, {{text}}: {{String}}, {{n}}: int32)\n        {Frame}\n")));
    }

    [Test]
    [TestCase("namespace CSharpV.Contracts { internal static class Loop { public static void Invariant(bool condition) { } } }")]
    [TestCase("namespace CSharpV.Contracts { [System.CodeDom.Compiler.GeneratedCode(\"Other\", \"1.0.0\")] internal static class Loop { public static void Invariant(bool condition) { } } }")]
    [TestCase("namespace CSharpV.Contracts { [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage] internal static class Loop { public static void Invariant(bool condition) { } } }")]
    [TestCase("namespace CSharpV.Contracts { [System.CodeDom.Compiler.GeneratedCode(\"C-Sharp-V.LoopInvariant\", \"1.0.0\")] internal class Loop { public static void Invariant(bool condition) { } } }")]
    [TestCase("namespace CSharpV.Contracts { [System.CodeDom.Compiler.GeneratedCode(\"C-Sharp-V.LoopInvariant\", \"1.0.0\")] internal static class Loop { public static bool Invariant(bool condition) => condition; } }")]
    [TestCase("namespace CSharpV.Contracts { internal static class Unused { } } namespace My { [System.CodeDom.Compiler.GeneratedCode(\"C-Sharp-V.LoopInvariant\", \"1.0.0\")] internal static class Loop { public static void Invariant(bool condition) { } } }")]
    [TestCase("namespace CSharpV.Contracts { internal static class Unused { } } namespace My { public partial class Shape { [System.CodeDom.Compiler.GeneratedCode(\"C-Sharp-V.LoopInvariant\", \"1.0.0\")] internal static class Loop { public static void Invariant(bool condition) { } } } }")]
    public void TestOtherLoopClass(string loopSource)
    {
        const string Body = "int i = 0; while (i < n) { Loop.Invariant(i >= 0); i = i + 1; }";

        TranslationResult Result = Translate(Source(Body), loopSource);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        Assert.That(Result.DafnyFiles[0].Content, Does.Not.Contain("invariant"));
    }

    [Test]
    [TestCase("int i = 0; while (i < n) { i = i + 1; Loop.Invariant(i > 0); }", UnsupportedCode.MisplacedLoopInvariant, "The loop invariant Loop.Invariant(i > 0) is not among the first statements of the body of a while, for or foreach statement, or the last statements of the body of a do statement.")]
    [TestCase("int i = 0; do { Loop.Invariant(i >= 0); i = i + 1; } while (i < n);", UnsupportedCode.MisplacedLoopInvariant, "The loop invariant Loop.Invariant(i >= 0) is not among the first statements of the body of a while, for or foreach statement, or the last statements of the body of a do statement.")]
    [TestCase("while (n > 0) Loop.Invariant(n > 0);", UnsupportedCode.MisplacedLoopInvariant, "The loop invariant Loop.Invariant(n > 0) is not among the first statements of the body of a while, for or foreach statement, or the last statements of the body of a do statement.")]
    [TestCase("foreach (int v in values) { void F() { Loop.Invariant(n > 0); } F(); }", UnsupportedCode.MisplacedLoopInvariant, "The loop invariant Loop.Invariant(n > 0) is not in a loop.")]
    [TestCase("foreach (int v in values) { int k = 0; Loop.Invariant(n > 0); }", UnsupportedCode.MisplacedLoopInvariant, "The loop invariant Loop.Invariant(n > 0) is not among the first statements of the body of a while, for or foreach statement, or the last statements of the body of a do statement.")]
    [TestCase("for (int i = 0; i < n; i++) { int k = 0; Loop.Invariant(n > 0); }", UnsupportedCode.MisplacedLoopInvariant, "The loop invariant Loop.Invariant(n > 0) is not among the first statements of the body of a while, for or foreach statement, or the last statements of the body of a do statement.")]
    [TestCase("Loop.Invariant(n > 0);", UnsupportedCode.MisplacedLoopInvariant, "The loop invariant Loop.Invariant(n > 0) is not in a loop.")]
    [TestCase("int k = values.Position;", UnsupportedCode.MisplacedLoopPosition, "The loop position values.Position is not in the condition of a loop invariant.")]
    [TestCase("int K() => values.Position; int k = K();", UnsupportedCode.MisplacedLoopPosition, "The loop position values.Position is not in the condition of a loop invariant.")]
    [TestCase("System.Diagnostics.Debug.Assert(values.Position >= 0);", UnsupportedCode.MisplacedLoopPosition, "The loop position values.Position is not in the condition of a loop invariant.")]
    [TestCase("foreach (int v in values) { Loop.Invariant(list.Position >= 0); }", UnsupportedCode.UnsupportedLoopPositionReceiver, "The loop position list.Position is not read on the collection of an enclosing foreach statement, written as a name or a chain of member accesses.")]
    [TestCase("foreach (int v in Make().items) { Loop.Invariant(items.Position >= 0); }", UnsupportedCode.UnsupportedLoopPositionReceiver, "The loop position items.Position is not read on the collection of an enclosing foreach statement, written as a name or a chain of member accesses.")]
    [TestCase("foreach (int v in values) { Loop.Invariant((values).Position >= 0); }", UnsupportedCode.UnsupportedLoopPositionReceiver, "The loop position (values).Position is not read on the collection of an enclosing foreach statement, written as a name or a chain of member accesses.")]
    [TestCase("foreach (int v in values) { System.Func<int, bool> f = x => x >= values.Position; }", UnsupportedCode.MisplacedLoopPosition, "The loop position values.Position is not in the condition of a loop invariant.")]
    [TestCase("foreach (int v in values) { void F() { int i = 0; while (i < n) { Loop.Invariant(values.Position >= 0); i = i + 1; } } F(); }", UnsupportedCode.UnsupportedLoopPositionReceiver, "The loop position values.Position is not read on the collection of an enclosing foreach statement, written as a name or a chain of member accesses.")]
    [TestCase("foreach (int v in values) { Loop.Invariant(v >= 0); }", UnsupportedCode.LoopInvariantOutOfScope, "The loop invariant v >= 0 uses the variable v, which is declared in the loop.")]
    [TestCase("int i = 0; do { int k = i; i = i + 1; Loop.Invariant(k >= 0); } while (i < n);", UnsupportedCode.LoopInvariantOutOfScope, "The loop invariant k >= 0 uses the variable k, which is declared in the loop.")]
    [TestCase("List<int>? l = list; while (l is List<int> s) { Loop.Invariant(s != null); l = null; }", UnsupportedCode.LoopInvariantOutOfScope, "The loop invariant s != null uses the variable s, which is declared in the loop.")]
    [TestCase("int i = 0; while (i < n) { Loop.Invariant(Check(i)); i = i + 1; }", UnsupportedCode.ConditionNeedsHoisting, "The condition Check(i) of the loop invariant calls My.Shape.Check(int), which is not a pure method: its body is not an expression or a return statement, which only argument guards can precede.")]
    [TestCase("int i = 0; while (i < n) { i = i + 1; Loop.Decreases(n - i); }", UnsupportedCode.MisplacedLoopInvariant, "The call Loop.Decreases(n - i) is not among the first statements of the body of a while, for or foreach statement, or the last statements of the body of a do statement.")]
    [TestCase("int i = 0; do { Loop.Decreases(n - i); i = i + 1; } while (i < n);", UnsupportedCode.MisplacedLoopInvariant, "The call Loop.Decreases(n - i) is not among the first statements of the body of a while, for or foreach statement, or the last statements of the body of a do statement.")]
    [TestCase("while (n > 0) Loop.Decreases(n);", UnsupportedCode.MisplacedLoopInvariant, "The call Loop.Decreases(n) is not among the first statements of the body of a while, for or foreach statement, or the last statements of the body of a do statement.")]
    [TestCase("Loop.Decreases(n);", UnsupportedCode.MisplacedLoopInvariant, "The call Loop.Decreases(n) is not in a loop.")]
    [TestCase("while (n > 0) { Loop.Decreases(n); Loop.Invariant(n > 0); Loop.Decreases(n + 1); n = n - 1; }", UnsupportedCode.UnsupportedLoopTermination, "The call Loop.Decreases(n + 1) is the second call of Loop.Decreases in the same loop.")]
    [TestCase("int i = 0; do { i = i + 1; Loop.Decreases(n); Loop.Decreases(n - i); } while (i < n);", UnsupportedCode.UnsupportedLoopTermination, "The call Loop.Decreases(n - i) is the second call of Loop.Decreases in the same loop.")]
    [TestCase("foreach (int v in values) { Loop.Decreases(n); }", UnsupportedCode.UnsupportedLoopTermination, "The call Loop.Decreases(n) is in a foreach statement, which always ends.")]
    [TestCase("long[] m = new long[1]; while (n > 0) { Loop.Decreases(n, m); n = n - 1; }", UnsupportedCode.UnsupportedLoopTermination, "The argument m of Loop.Decreases is an array.")]
    [TestCase("char c = 'a'; while (n > 0) { Loop.Decreases(n, c); n = n - 1; }", UnsupportedCode.UnsupportedLoopTermination, "The type of the value c of Loop.Decreases is not an integer type.")]
    [TestCase("foreach (int v in values) { while (n > 0) { Loop.Decreases(values.Position); n = n - 1; } }", UnsupportedCode.MisplacedLoopPosition, "The loop position values.Position is not in the condition of a loop invariant.")]
    [TestCase("int i = 0; do { int k = n - i; i = i + 1; Loop.Decreases(k); } while (i < n);", UnsupportedCode.LoopInvariantOutOfScope, "The value k of Loop.Decreases uses the variable k, which is declared in the loop.")]
    [TestCase("while (n > 0) { Loop.Decreases(Check(n) ? 1 : 0); n = n - 1; }", UnsupportedCode.ConditionNeedsHoisting, "The value Check(n) ? 1 : 0 of Loop.Decreases calls My.Shape.Check(int), which is not a pure method: its body is not an expression or a return statement, which only argument guards can precede.")]
    public void TestUnsupported(string body, UnsupportedCode code, string detail)
        => Assert.That(Translate(Source(body), LoopHelper.Source).UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(code)}: {detail}"));

    private static string Lines(params IEnumerable<string> lines)
        => string.Concat(lines.Select(p => $"        {Expand(p)}\n"));

    private static string Expand(string line)
    {
        Dictionary<string, string> NameTable = new()
        {
            ["{List}"] = Names.Get(IdentifierKind.Trait, TestFramework.ListId),
            ["{String}"] = Names.Get(IdentifierKind.Trait, TestFramework.StringId),
            ["{items}"] = Names.Get(IdentifierKind.Field, "F:My.Shape.items"),
        };

        string Result = line;

        foreach (KeyValuePair<string, string> Entry in NameTable)
            Result = Result.Replace(Entry.Key, Entry.Value, StringComparison.Ordinal);

        foreach (string Parameter in new[] { "values", "list", "text", "n" })
            Result = Result.Replace($"{{{Parameter}}}", Names.Get(IdentifierKind.Parameter, $"{RunId}/{Parameter}"), StringComparison.Ordinal);

        Result = Result.Replace("{1/x}", Names.Get(IdentifierKind.Parameter, $"{RunId}/1/x"), StringComparison.Ordinal);

        foreach (string Local in new[] { "i", "s", "c", "v", "w", "x", "m" })
            Result = Result.Replace($"{{{Local}}}", Names.Get(IdentifierKind.Variable, $"{RunId}/{Local}"), StringComparison.Ordinal);

        return Result;
    }

    // The statements of the body of Run, without the braces of the body.
    private static string TranslateRun(string body)
    {
        TranslationResult Result = Translate(Source(body), LoopHelper.Source);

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
                using System.Collections.Generic;
                using System.Linq;
                using CSharpV.Contracts;

                public partial class Shape
                {
                    private static readonly int[] Stored = new int[0];
                    private int[] items = new int[0];

                    private int[] Values => items;

                    private Shape Self => this;

                    private Shape Make() => this;

                    public void Run(int[] values, List<int> list, string text, int n)
                    {
                        {{body}}
                    }

                    private bool Check(int x)
                    {
                        int y = x;
                        return y > 0;
                    }
                }
            }
            """;

    private static TranslationResult Translate(string source, string loopSource)
    {
        CSharpCompilation Compilation = Sample.CreateCompilation(source: source, isLinqReferenced: true).AddSyntaxTrees(CSharpSyntaxTree.ParseText(loopSource));
        INamedTypeSymbol Shape = Compilation.GetTypeByMetadataName("My.Shape") ?? throw new AssertionException("No type My.Shape.");

        return new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, [Shape]);
    }
}
