namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class PatternTest
{
    private const string RunId = "M:My.Shape.Run(System.Int32,My.IShape,System.String,System.Nullable{System.Int32},My.Shape,System.Char)";
    private const string Frame = "modifies (iset o: object {:nowarn} | true)";

    private static readonly string[] ParameterNames = ["a", "s", "t", "m", "o", "c"];

    [TestCase("s is null", "({s} == null)")]
    [TestCase("s is not null", "!(({s} == null))")]
    [TestCase("s is IShape", "({s} != null)")]
    [TestCase("o is IShape", "true")]
    [TestCase("o is Shape", "true")]
    [TestCase("s is Shape", "({s} != null && {s} is {Shape})")]
    [TestCase("o is Square", "({o} is {Square})")]
    [TestCase("m is int", "{m}.HasValue?")]
    [TestCase("a is 1 or 2", "(({a} == 1) || ({a} == 2))")]
    [TestCase("a is > 0 and <= 10", "(({a} > 0) && ({a} <= 10))")]
    [TestCase("c is >= 'a'", "({c} >= 97)")]
    [TestCase("t is \"a\"", "{String}.{Equality}({t}, StringLiteral([97]))")]
    [TestCase("t is null", "{String}.{Equality}({t}, null)")]
    [TestCase("count is > 0", "({count} > 0)")]
    [TestCase("m is > 3", "({m}.HasValue? && ({m}.Value > 3))")]
    [TestCase("m is > 0 and <= 10", "(({m}.HasValue? && ({m}.Value > 0)) && ({m}.HasValue? && ({m}.Value <= 10)))")]
    [TestCase("m is < 0 or > 10", "(({m}.HasValue? && ({m}.Value < 0)) || ({m}.HasValue? && ({m}.Value > 10)))")]
    [TestCase("m is not > 3", "!(({m}.HasValue? && ({m}.Value > 3)))")]
    [TestCase("m is not null and >= 3", "(!({m}.NoValue?) && ({m}.HasValue? && ({m}.Value >= 3)))")]
    public void TestPatternConditions(string expression, string expected)
        => Assert.That(TranslateRun($"; return {expression};"), Is.EqualTo(Lines($"result := {Expand(expected)};", "return;")), "The empty statement keeps Run from being a pure method.");

    [Test]
    public void TestPatternVariables()
    {
        string S = Parameter("s");
        string O = Parameter("o");
        string M = Parameter("m");
        string X = Local("x");
        string V = Local("v");
        string Y = Local("y");
        string W = Local("w");
        string Z = Local("z");
        string Shape = Names.Get(IdentifierKind.Trait, "T:My.Shape");
        string Count = Names.Get(IdentifierKind.Field, "F:My.Shape.count");

        Assert.That(TranslateRun("if (s is Shape x && x.count > 0) return true; bool y = o is var v; int z = m is int w ? w : 0; return false;"), Is.EqualTo(Lines(
            $"var {X}: {Shape};",
            $"var h_1: bool := ({S} != null && {S} is {Shape});",
            "if h_1",
            "{",
            $"    {X} := ({S} as {Shape});",
            "}",
            $"if (h_1 && ({X}.{Count} > 0))",
            "{",
            "    result := true;",
            "    return;",
            "}",
            $"var {V}: {Shape}?;",
            "var h_2: bool := true;",
            "if h_2",
            "{",
            $"    {V} := {O};",
            "}",
            $"var {Y}: bool := h_2;",
            $"var {W}: int32;",
            $"var h_3: bool := {M}.HasValue?;",
            "if h_3",
            "{",
            $"    {W} := {M}.Value;",
            "}",
            $"var {Z}: int32 := (if h_3 then {W} else 0);",
            "result := false;",
            "return;")));
    }

    [Test]
    public void TestLocalAndBindingsOfAnd()
    {
        const string Body = "IShape? v = s; return v is Square and var z;";

        string S = Parameter("s");
        string V = Local("v");
        string Z = Local("z");
        string Square = Names.Get(IdentifierKind.Trait, "T:My.Square");
        string IShape = Names.Get(IdentifierKind.Interface, "T:My.IShape");

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            $"var {V}: {IShape}? := {S};",
            $"var {Z}: {Square}?;",
            $"var h_1: bool := (({V} != null && {V} is {Square}) && true);",
            "if h_1",
            "{",
            $"    {Z} := ({V} as {Square});",
            "}",
            "result := h_1;",
            "return;")));
    }

    [Test]
    public void TestValueEvaluatedOnce()
    {
        const string Body = "return (a > 0 ? o : o) is Square q;";

        string A = Parameter("a");
        string O = Parameter("o");
        string Q = Local("q");
        string Shape = Names.Get(IdentifierKind.Trait, "T:My.Shape");
        string Square = Names.Get(IdentifierKind.Trait, "T:My.Square");

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            $"var {Q}: {Square};",
            $"var h_1: {Shape} := (if ({A} > 0) then {O} else {O});",
            $"var h_2: bool := (h_1 is {Square});",
            "if h_2",
            "{",
            $"    {Q} := (h_1 as {Square});",
            "}",
            "result := h_2;",
            "return;")));
    }

    [Test]
    public void TestConditionalEvaluation()
    {
        const string Body = "bool x = a > 0 || s is Shape p; int y = a > 0 ? 1 : (s is Shape r ? 2 : 3); return x;";

        string A = Parameter("a");
        string S = Parameter("s");
        string P = Local("p");
        string R = Local("r");
        string X = Local("x");
        string Y = Local("y");
        string Shape = Names.Get(IdentifierKind.Trait, "T:My.Shape");

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            $"var {P}: {Shape};",
            $"var h_1: bool := ({A} > 0);",
            "if !h_1",
            "{",
            $"    var h_2: bool := ({S} != null && {S} is {Shape});",
            "    if h_2",
            "    {",
            $"        {P} := ({S} as {Shape});",
            "    }",
            "    h_1 := h_2;",
            "}",
            $"var {X}: bool := h_1;",
            $"var {R}: {Shape};",
            "var h_3: int32;",
            $"if ({A} > 0)",
            "{",
            "    h_3 := 1;",
            "}",
            "else",
            "{",
            $"    var h_4: bool := ({S} != null && {S} is {Shape});",
            "    if h_4",
            "    {",
            $"        {R} := ({S} as {Shape});",
            "    }",
            "    h_3 := (if h_4 then 2 else 3);",
            "}",
            $"var {Y}: int32 := h_3;",
            $"result := {X};",
            "return;")));
    }

    [TestCase("return t is [];", UnsupportedCode.ListPattern, "The list pattern [] is not supported.")]
    [TestCase("return s is Tools;", UnsupportedCode.UnsupportedPattern, "The type pattern My.Tools is not related to the type My.IShape?.")]
    [TestCase("return a is long;", UnsupportedCode.UnsupportedPattern, "The type pattern long is not supported.")]
    [TestCase("return o is null;", UnsupportedCode.NullComparison, "A value of type My.Shape is compared with null, but its type cannot be null.")]
    [TestCase("System.Diagnostics.Debug.Assert(s is Shape x); return true;", UnsupportedCode.AssertionNeedsHoisting, "The condition s is Shape x of an assertion contains a call, a creation, a pattern variable or a throw expression.")]
    public void TestUnsupportedPatterns(string body, UnsupportedCode code, string detail)
        => Assert.That(TranslateResult(body).UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(code)}: {detail}"));

    private static string Parameter(string name)
        => Names.Get(IdentifierKind.Parameter, $"{RunId}/{name}");

    private static string Local(string name)
        => Names.Get(IdentifierKind.Variable, $"{RunId}/{name}");

    private static string Expand(string expected)
    {
        string Result = expected;

        foreach (string Name in ParameterNames)
            Result = Result.Replace($"{{{Name}}}", Parameter(Name), StringComparison.Ordinal);

        return Result.Replace("{Shape}", Names.Get(IdentifierKind.Trait, "T:My.Shape"), StringComparison.Ordinal)
                     .Replace("{Square}", Names.Get(IdentifierKind.Trait, "T:My.Square"), StringComparison.Ordinal)
                     .Replace("{String}", Names.Get(IdentifierKind.Trait, TestFramework.StringId), StringComparison.Ordinal)
                     .Replace("{Equality}", Names.Get(IdentifierKind.Method, "op_Equality(System.String,System.String)"), StringComparison.Ordinal)
                     .Replace("{count}", Names.Get(IdentifierKind.Field, "F:My.Shape.count"), StringComparison.Ordinal);
    }

    private static string Lines(params IEnumerable<string> lines)
        => string.Concat(lines.Select(p => $"        {p}\n"));

    // The statements of the body of Run, without the braces of the body.
    private static string TranslateRun(string body)
    {
        TranslationResult Result = TranslateResult(body);

        if (Result.Status != TranslationStatus.Success)
            throw new AssertionException(Result.UnsupportedFeature.Message);

        const string Header = $"{Frame}\n    {{\n";
        string Content = Result.DafnyFiles.First(p => p.Content.Contains("class c_", StringComparison.Ordinal) && p.Content.Contains(Parameter("a"), StringComparison.Ordinal)).Content;
        string Run = Names.Get(IdentifierKind.Method, RunId[(RunId.IndexOf(".Run(", StringComparison.Ordinal) + 1)..]);
        int Start = Content.IndexOf(Header, Content.IndexOf($"method {Run}(", StringComparison.Ordinal), StringComparison.Ordinal) + Header.Length;
        int End = Content.IndexOf("\n    }\n", Start - 1, StringComparison.Ordinal) + 1;

        return Content[Start..End];
    }

    private static TranslationResult TranslateResult(string body)
    {
        string Source = $$"""
            #nullable enable
            namespace My
            {
                public interface IShape { }
                public class Tools { public const int Origin = 0; }
                public class Shape : IShape
                {
                    private int count;

                    /// <nothrow/>
                    public Shape Get() => this;

                    public bool Run(int a, IShape? s, string? t, int? m, Shape o, char c)
                    {
                        {{body}}
                    }
                }

                public class Square : Shape { }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        string[] TypeNames = ["My.Shape", "My.Square"];
        ISymbol[] Symbols = [.. TypeNames.Select(p => Compilation.GetTypeByMetadataName(p) ?? throw new AssertionException($"No type {p}."))];

        return new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);
    }
}
