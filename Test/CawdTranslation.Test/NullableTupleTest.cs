namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class NullableTupleTest
{
    private const string RunId = "M:My.Shape.Run(System.Int32,System.Nullable{System.Int32},System.ValueTuple{System.Int32,System.String},My.Point,System.ValueTuple{System.Int32,System.Int32}[],System.Nullable{System.Boolean})";
    private const string Frame = "modifies (iset o: object {:nowarn} | true)";

    [Test]
    public void TestNullableValueTypes()
    {
        const string Body = "int? x = a; int? y = null; bool b1 = n == null; bool b2 = n.HasValue; bool c = n > a; int? d = n + 1; int? e = -n; bool f = n == x; int g = n ?? 0; int? h = n ?? x; int i = n.GetValueOrDefault(); int j = n.GetValueOrDefault(5); int k = (int)n; int l = n.Value; bool m = n is 1; bool o = n is null;";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {x}: Nullable<int32> := HasValue({a});",
            "var {y}: Nullable<int32> := NoValue;",
            "var {b1}: bool := {n}.NoValue?;",
            "var {b2}: bool := {n}.HasValue?;",
            "var {c}: bool := ({n}.HasValue? && HasValue({a}).HasValue? && {n}.Value > HasValue({a}).Value);",
            "var {d}: Nullable<int32> := (if {n}.HasValue? && HasValue(1).HasValue? then HasValue({n}.Value + HasValue(1).Value) else NoValue);",
            "var {e}: Nullable<int32> := (if {n}.HasValue? then HasValue(-{n}.Value) else NoValue);",
            "var {f}: bool := ({n}.HasValue? == {x}.HasValue? && ({n}.NoValue? || ({n}.Value == {x}.Value)));",
            "var {g}: int32 := (if {n}.HasValue? then {n}.Value else 0);",
            "var {h}: Nullable<int32> := (if {n}.HasValue? then {n} else {x});",
            "var {i}: int32 := (if {n}.HasValue? then {n}.Value else 0);",
            "var {j}: int32 := (if {n}.HasValue? then {n}.Value else 5);",
            "var {k}: int32 := {n}.Value;",
            "var {l}: int32 := {n}.Value;",
            "var {m}: bool := ({n}.HasValue? && ({n}.Value == 1));",
            "var {o}: bool := {n}.NoValue?;")));
    }

    [Test]
    public void TestNullableCoalesceWithThrow()
    {
        const string Body = "int g = n ?? throw new System.ArgumentException();";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var h_1: int32;",
            "if {n}.HasValue?",
            "{",
            "    h_1 := {n}.Value;",
            "}",
            "else",
            "{",
            "    assert false;",
            "}",
            "var {g}: int32 := h_1;")));
    }

    [Test]
    public void TestTuples()
    {
        const string Body = "(int, string?) t = (1, null); int u0 = t.Item1; var (u, v) = p; (int w, string? z) = t; var (px, py) = pt; bool ne = (a, 1) != (1, a); foreach (var (q1, q2) in pairs) { }";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {t}: (int32, {String}?) := (1, null);",
            "var {u0}: int32 := {t}.0;",
            "var h_1: (int32, {String}?) := {p};",
            "var {u}: int32 := h_1.0;",
            "var {v}: {String}? := h_1.1;",
            "var h_2: (int32, {String}?) := {t};",
            "var {w}: int32 := h_2.0;",
            "var {z}: {String}? := h_2.1;",
            "var h_3: {Point} := {pt};",
            "var {px}: int32 := h_3.{GetX}();",
            "var {py}: int32 := h_3.{GetY}();",
            "var {ne}: bool := !((({a}, 1).0 == (1, {a}).0) && (({a}, 1).1 == (1, {a}).1));",
            "{",
            "    var q_1: array<(int32, int32)> := {pairs};",
            "    var j_1: int := 0;",
            "    while j_1 < ArrayLength(q_1) as int",
            "    {",
            "        var h_4: (int32, int32) := q_1[j_1];",
            "        j_1 := j_1 + 1;",
            "        var {q1}: int32 := h_4.0;",
            "        var {q2}: int32 := h_4.1;",
            "    }",
            "}")));
    }

    [Test]
    public void TestTupleNames()
    {
        const string Body = "(int Count, string Name) t2 = (a, string.Empty); (int First, (int Second, string Third) Rest) t3 = (a, (1, string.Empty)); (string Name, int[] Values) t4 = (string.Empty, []);";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {t2}: (int32, {String}) := ({a}, StringLiteral([]));",
            "var {t3}: (int32, (int32, {String})) := ({a}, (1, StringLiteral([])));",
            "var h_1: array<int32> := new int32[0];",
            "var {t4}: ({String}, array<int32>) := (StringLiteral([]), h_1);")));
    }

    [Test]
    public void TestSwitchExpressions()
    {
        const string Body = "int s1 = a switch { 1 => 10, > 5 => 20, _ => 0 }; int s2 = n switch { int q when q > 0 => q, null => 0 };";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {s1}: int32 := (if ({a} == 1) then 10 else if ({a} > 5) then 20 else 0);",
            "var {q}: int32;",
            "var h_1: int32;",
            "var h_2: bool := {n}.HasValue?;",
            "if h_2",
            "{",
            "    {q} := {n}.Value;",
            "    h_2 := ({q} > 0);",
            "}",
            "if h_2",
            "{",
            "    h_1 := {q};",
            "}",
            "else",
            "{",
            "    var h_3: bool := {n}.NoValue?;",
            "    if h_3",
            "    {",
            "        h_1 := 0;",
            "    }",
            "    else",
            "    {",
            "        assert false;",
            "    }",
            "}",
            "var {s2}: int32 := h_1;")));
    }

    // A guard is added to the condition of its arm, a value that is not a local or a parameter is stored in a temporary, and an arm that throws in a
    // method that doesn't throw is not reachable.
    [Test]
    public void TestSwitchExpressionGuards()
    {
        const string Body = "int s1 = a switch { > 5 when a > 9 => 1, _ => 2 }; int s2 = (a + 1) switch { > 5 when a > 9 => 1, 0 => throw new System.ArgumentException(), _ => 2 };";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {s1}: int32 := (if (({a} > 5) && ({a} > 9)) then 1 else 2);",
            "var h_1: int32 := ({a} + 1);",
            "var h_2: int32;",
            "var h_3: bool := (h_1 > 5);",
            "if h_3",
            "{",
            "    h_3 := ({a} > 9);",
            "}",
            "if h_3",
            "{",
            "    h_2 := 1;",
            "}",
            "else",
            "{",
            "    var h_4: bool := (h_1 == 0);",
            "    if h_4",
            "    {",
            "        assert false;",
            "    }",
            "    else",
            "    {",
            "        h_2 := 2;",
            "    }",
            "}",
            "var {s2}: int32 := h_2;")));
    }

    // A nested tuple is stored in a temporary before it is deconstructed, default is zero for a floating-point type, and an element of an array of nullable
    // values can be the left operand of ??.
    [Test]
    public void TestNestedDeconstructionAndDefaults()
    {
        const string Body = "var (x1, (x2, x3)) = (1, (a, 3)); double dd = default; int?[] na = new int?[1]; int nv = na[0] ?? 3;";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var h_1: (int32, (int32, int32)) := (1, ({a}, 3));",
            "var {x1}: int32 := h_1.0;",
            "var h_2: (int32, int32) := h_1.1;",
            "var {x2}: int32 := h_2.0;",
            "var {x3}: int32 := h_2.1;",
            "var {dd}: float64 := Literal64(0.0, 0, 0);",
            "var {na}: array<Nullable<int32>> := new Nullable<int32>[1];",
            "var {nv}: int32 := (if {na}[0].HasValue? then {na}[0].Value else 3);")));
    }

    [Test]
    public void TestLiftedExclusiveOr()
        => Assert.That(TranslateRun("bool? x = flag ^ flag;"), Is.EqualTo(Lines("var {x}: Nullable<bool> := (if {flag}.HasValue? && {flag}.HasValue? then HasValue({flag}.Value != {flag}.Value) else NoValue);")));

    [TestCase("bool? r = flag & flag;", UnsupportedCode.LiftedBooleanLogic, "The operator of flag & flag on bool? is not supported.")]
    [TestCase("bool? r = flag | flag;", UnsupportedCode.LiftedBooleanLogic, "The operator of flag | flag on bool? is not supported.")]
    [TestCase("(int, int) t = (1, 2); t.Item1 = 3;", UnsupportedCode.TupleElementAssignment, "The tuple element t.Item1 is assigned.")]
    [TestCase("var (d1, d2) = new Pair();", UnsupportedCode.UnsupportedDeconstruction, "The deconstruction of (d1, d2) calls a Deconstruct method.")]
    [TestCase("var t = (1, 2, 3, 4, 5, 6, 7, 8);", UnsupportedCode.TupleArity, "The tuple (1, 2, 3, 4, 5, 6, 7, 8) doesn't have between 2 and 7 elements.")]
    [TestCase("int[] ar = new int[2]; (ar[0], ar[1]) = (1, 2);", UnsupportedCode.UnsupportedAssignmentTarget, "The deconstruction target ar[0] is not supported.")]
    [TestCase("System.DateTime dt = default;", UnsupportedCode.StructureWithoutDefault, "The type System.DateTime of default has no default value.")]
    [TestCase("bool e = n.Equals(1);", UnsupportedCode.SymbolWithoutSource, "The member int?.Equals(object?) has no source, and is not declared in the CAWD framework.")]
    public void TestUnsupported(string body, UnsupportedCode code, string detail)
        => Assert.That(Translate(Source(body)).UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(code)}: {detail}"));

    private static string Lines(params IEnumerable<string> lines)
        => string.Concat(lines.Select(p => $"        {Expand(p)}\n"));

    private static string Expand(string line)
    {
        Dictionary<string, string> NameTable = new()
        {
            ["{String}"] = Names.Get(IdentifierKind.Trait, TestFramework.StringId),
            ["{Point}"] = Names.Get(IdentifierKind.Trait, "T:My.Point"),
            ["{GetX}"] = Names.Get(IdentifierKind.Method, "get_X"),
            ["{GetY}"] = Names.Get(IdentifierKind.Method, "get_Y"),
            ["{a}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/a"),
            ["{n}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/n"),
            ["{p}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/p"),
            ["{pt}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/pt"),
            ["{pairs}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/pairs"),
            ["{flag}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/flag"),
        };

        string Result = line;

        foreach (KeyValuePair<string, string> Entry in NameTable)
            Result = Result.Replace(Entry.Key, Entry.Value, StringComparison.Ordinal);

        foreach (string Local in new[] { "x", "y", "b1", "b2", "c", "d", "e", "f", "g", "h", "i", "j", "k", "l", "m", "o", "t", "u0", "u", "v", "w", "z", "px", "py", "ne", "q1", "q2", "s1", "s2", "q", "t2", "t3", "t4", "x1", "x2", "x3", "dd", "na", "nv" })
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
                public class Pair { public void Deconstruct(out int a, out int b) { a = 1; b = 2; } }
                public class Shape
                {
                    /// <nothrow/>
                    public void Run(int a, int? n, (int, string?) p, Point pt, (int, int)[] pairs, bool? flag)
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
