namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class AccessTest
{
    private const string RunId = "M:My.Shape.Run(System.Int32[],System.String,My.Shape,System.Nullable{System.Int32},System.Int32,My.Point,My.Size,System.Collections.Generic.List{System.Int32})";
    private const string Frame = "modifies (iset o: object {:nowarn} | true)";

    [Test]
    public void TestIndicesAndRanges()
    {
        const string Body = "int x = a[^1]; a[^2] = x; char c = s[^k]; int[] r = a[1..^2]; string t = s[2..]; string t2 = s[1..3];";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {x}: int32 := {a}[(ArrayLength({a}) - 1)];",
            "{a}[(ArrayLength({a}) - 2)] := {x};",
            "var {c}: char16 := {s}.{Chars}(({s}.{Length}() - {k}));",
            "var h_1: seq<int32> := {a}[1..(ArrayLength({a}) - 2)];",
            "var {r}: array<int32> := new int32[|h_1|](i requires 0 <= i < |h_1| => h_1[i]);",
            "var {t}: {String} := {s}.{Substring}(2);",
            "var {t2}: {String} := {s}.{SubstringRange}(1, (3 - 1));")));
    }

    [Test]
    public void TestNullConditional()
    {
        const string Body = "int? y = o?.L; int? y2 = o?.Get(); int? z = n?.CompareTo(1); Shape? w = o?.Next?.Next; o?.Do();";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {y}: Nullable<int32> := (if {o} != null then HasValue({o}.{L}) else NoValue);",
            "var h_1: Nullable<int32>;",
            "if {o} != null",
            "{",
            "    var h_2: int32 := {o}.{Get}();",
            "    h_1 := HasValue(h_2);",
            "}",
            "else",
            "{",
            "    h_1 := NoValue;",
            "}",
            "var {y2}: Nullable<int32> := h_1;",
            "var h_3: Nullable<int32>;",
            "if {n}.HasValue?",
            "{",
            "    var h_4: int32 := {n}.Value.{CompareTo}(1);",
            "    h_3 := HasValue(h_4);",
            "}",
            "else",
            "{",
            "    h_3 := NoValue;",
            "}",
            "var {z}: Nullable<int32> := h_3;",
            "var h_5: {Shape}?;",
            "if {o} != null",
            "{",
            "    var h_6: {Shape}? := {o}.{Next};",
            "    h_5 := (if h_6 != null then h_6.{Next} else null);",
            "}",
            "else",
            "{",
            "    h_5 := null;",
            "}",
            "var {w}: {Shape}? := h_5;",
            "if {o} != null",
            "{",
            "    {o}.{Do}();",
            "}")));
    }

    [Test]
    public void TestInterpolatedStrings()
    {
        const string Body = "string u = $\"a{s}b{s}\"; string u1 = $\"{s}\";";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {u}: {String} := {String}.{Concat}({String}.{Concat}({String}.{Concat}(StringLiteral([97]), {s}), StringLiteral([98])), {s});",
            "var {u1}: {String} := {String}.{Concat}(StringLiteral([]), {s});")));
    }

    [Test]
    public void TestCharacterAndIntegerHoles()
    {
        const string Body = "char c = '#'; string u = $\"{s}{c}{k}\"; string u1 = $\"{k}\";";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {c}: char16 := 35;",
            "var {u}: {String} := {String}.{Concat}({String}.{Concat}({s}, StringLiteral([{c}])), IntegerText({k} as int));",
            "var {u1}: {String} := {String}.{Concat}(StringLiteral([]), IntegerText({k} as int));")));
    }

    [Test]
    public void TestRecursivePatternsAndWith()
    {
        const string Body = "bool p = o is { L: > 1, Next: null } q; bool p2 = pt is (1, var py); bool p3 = s is { Length: > 2 }; Point pt2 = pt with { Y = 3 }; Size sz2 = sz with { W = 2 };";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {q}: {Shape}?;",
            "var h_1: bool := ({o} != null && ({o}.{L} > 1) && ({o}.{Next} == null));",
            "if h_1",
            "{",
            "    {q} := {o};",
            "}",
            "var {p}: bool := h_1;",
            "var {py}: int32;",
            "var h_2: bool := (({pt}.{GetX}() == 1) && true);",
            "if h_2",
            "{",
            "    {py} := {pt}.{GetY}();",
            "}",
            "var {p2}: bool := h_2;",
            "var {p3}: bool := (({s}.{Length}() > 2));",
            "var h_3: {Point} := {pt};",
            "var {pt2}: {Point} := new {PointClass}.{PointCopy}(h_3.{X}, 3, h_3.{Z});",
            "var {sz2}: {Size} := {sz}.({W} := 2);")));
    }

    [Test]
    public void TestNonNullReceiversAndOmittedBounds()
    {
        const string Body = "int? y3 = s?.Length; this?.Do(); int[] r2 = a[..2]; string u2 = $\"{s}c\";";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {y3}: Nullable<int32> := HasValue({s}.{Length}());",
            "var h_1: {Shape} := this;",
            "h_1.{Do}();",
            "var h_2: seq<int32> := {a}[0..2];",
            "var {r2}: array<int32> := new int32[|h_2|](i requires 0 <= i < |h_2| => h_2[i]);",
            "var {u2}: {String} := {String}.{Concat}({s}, StringLiteral([99]));")));
    }

    [Test]
    public void TestPropertyPatterns()
    {
        const string Body = "bool p4 = o is Derived { M: 1 }; bool p5 = n is { } v; bool p6 = k is { }; bool p7 = a is { Length: 2 }; bool p8 = o is { Next.L: 1 }; bool p10 = (k, 2) is { Item1: 1 }; Size sz3 = sz with { W = 2, H = 3 };";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {p4}: bool := (({o} != null && {o} is {Derived}) && (({o} as {Derived}).{M} == 1));",
            "var {v}: int32;",
            "var h_1: bool := ({n}.HasValue?);",
            "if h_1",
            "{",
            "    {v} := {n}.Value;",
            "}",
            "var {p5}: bool := h_1;",
            "var {p6}: bool := true;",
            "var {p7}: bool := ((ArrayLength({a}) == 2));",
            "var {p8}: bool := ({o} != null && ({o}.{Next} != null && ({o}.{Next}.{L} == 1)));",
            "var {p10}: bool := ((({k}, 2).0 == 1));",
            "var {sz3}: {Size} := {sz}.({W} := 2, {H} := 3);")));
    }

    [TestCase("string u = $\"{o}\";", UnsupportedCode.InterpolatedString, "The hole {o} of an interpolated string is not a string, a char or an integer, or has an alignment or a format.")]
    [TestCase("string u = $\"{s,5}\";", UnsupportedCode.InterpolatedString, "The hole {s,5} of an interpolated string is not a string, a char or an integer, or has an alignment or a format.")]
    [TestCase("System.FormattableString u = $\"a{s}\";", UnsupportedCode.InterpolatedString, "The interpolated string $\"a{s}\" is converted to System.FormattableString.")]
    [TestCase("int x = list[^1];", UnsupportedCode.RangeOrIndexFromEnd, "The index or the range of list[^1] is applied to a type other than an array, a string or a span.")]
    [TestCase("System.Index i = ^1;", UnsupportedCode.RangeOrIndexFromEnd, "The index or the range ^1 is a value of type System.Index or System.Range.")]
    [TestCase("System.Range g = 1..2;", UnsupportedCode.RangeOrIndexFromEnd, "The index or the range 1..2 is a value of type System.Index or System.Range.")]
    [TestCase("Scaled sc = new Scaled(1) with { Twice = 2 };", UnsupportedCode.NestedInitializer, "The member Twice of the with expression new Scaled(1) with { Twice = 2 } is not a field or an auto-property.")]
    [TestCase("Scaled sc = new Scaled(1) { Twice = 2 };", UnsupportedCode.NestedInitializer, "The member Twice in the initializer of new Scaled(1) { Twice = 2 } is not a field or an auto-property.")]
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
            ["{Chars}"] = Names.Get(IdentifierKind.Method, "get_Chars(System.Int32)"),
            ["{Substring}"] = Names.Get(IdentifierKind.Method, "Substring(System.Int32)"),
            ["{SubstringRange}"] = Names.Get(IdentifierKind.Method, "Substring(System.Int32,System.Int32)"),
            ["{CompareTo}"] = Names.Get(IdentifierKind.Method, "CompareTo(System.Int32)"),
            ["{Shape}"] = Names.Get(IdentifierKind.Trait, "T:My.Shape"),
            ["{L}"] = Names.Get(IdentifierKind.Field, "F:My.Shape.L"),
            ["{Next}"] = Names.Get(IdentifierKind.Field, "F:My.Shape.Next"),
            ["{Get}"] = Names.Get(IdentifierKind.Method, "Get"),
            ["{Do}"] = Names.Get(IdentifierKind.Method, "Do"),
            ["{Point}"] = Names.Get(IdentifierKind.Trait, "T:My.Point"),
            ["{PointClass}"] = Names.Get(IdentifierKind.Class, "T:My.Point"),
            ["{PointCopy}"] = Names.Get(IdentifierKind.Constructor, "M:My.Point.#ctor(My.Point)"),
            ["{GetX}"] = Names.Get(IdentifierKind.Method, "get_X"),
            ["{GetY}"] = Names.Get(IdentifierKind.Method, "get_Y"),
            ["{X}"] = Names.Get(IdentifierKind.Field, "P:My.Point.X"),
            ["{Z}"] = Names.Get(IdentifierKind.Field, "P:My.Point.Z"),
            ["{Size}"] = Names.Get(IdentifierKind.Datatype, "T:My.Size"),
            ["{W}"] = Names.Get(IdentifierKind.Field, "P:My.Size.W"),
            ["{H}"] = Names.Get(IdentifierKind.Field, "P:My.Size.H"),
            ["{Derived}"] = Names.Get(IdentifierKind.Trait, "T:My.Derived"),
            ["{M}"] = Names.Get(IdentifierKind.Field, "F:My.Derived.M"),
            ["{a}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/a"),
            ["{s}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/s"),
            ["{o}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/o"),
            ["{n}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/n"),
            ["{k}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/k"),
            ["{pt}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/pt"),
            ["{sz}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/sz"),
        };

        string Result = line;

        foreach (KeyValuePair<string, string> Entry in NameTable)
            Result = Result.Replace(Entry.Key, Entry.Value, StringComparison.Ordinal);

        foreach (string Local in new[] { "x", "c", "r", "t", "t2", "y", "y2", "z", "w", "u", "u1", "p", "p2", "p3", "q", "py", "pt2", "sz2", "y3", "r2", "u2", "p4", "p5", "p6", "p7", "p8", "p10", "v", "sz3" })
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
                public record Point(int X, int Y) { public int Z { get; init; } }
                public readonly record struct Size(int W, int H);
                public readonly record struct Scaled(int W)
                {
                    public int Twice { get => W * 2; init { } }
                }
                public class Derived : Shape { public int M; }
                public class Shape
                {
                    public int L;
                    public Shape? Next;
                    /// <nothrow/>
                    public int Get() { ; return 1; }
                    /// <nothrow/>
                    public void Do() { }

                    /// <nothrow/>
                    public void Run(int[] a, string s, Shape? o, int? n, int k, Point pt, Size sz, System.Collections.Generic.List<int> list)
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
