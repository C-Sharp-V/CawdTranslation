namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class OperatorFunctionTest
{
    private const string RunId = "M:My.Shape.Run(System.Version,System.Version,System.Nullable{System.Int32},System.Nullable{System.Int32},System.Nullable{My.E},System.Nullable{My.E},System.ValueTuple{System.Int32,System.Int64},System.ValueTuple{System.Int64,System.Int32},System.ValueTuple{System.Int32,System.Nullable{System.Int32}},System.ValueTuple{System.Int32,System.Int32},System.Nullable{My.G},My.D)";
    private const string Frame = "modifies (iset o: object {:nowarn} | true)";

    [Test]
    public void TestFrameworkOperators()
    {
        const string Body = "bool lt = v1 < v2; bool lt2 = Get() > 0 == v1 < v2; System.Func<System.Version, bool> fv = w => w < v1;";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {lt}: bool := {Version}.{LessThan}({v1}, {v2});",
            "var h_1: int32 := {Get}();",
            "var h_2: bool := {Version}.{LessThan}({v1}, {v2});",
            "var {lt2}: bool := ((h_1 > 0) == h_2);",
            "var {fv}: {Version} -> bool := (({w}: {Version}) => {Version}.{LessThan}({w}, {v1}));")));
    }

    [Test]
    public void TestOperatorReadInConditionalOperand()
    {
        const string Body = "bool lt2 = Get() > 0 && v1 < v2;";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var h_1: int32 := {Get}();",
            "var h_2: bool := (h_1 > 0);",
            "if h_2",
            "{",
            "    var h_3: bool := {Version}.{LessThan}({v1}, {v2});",
            "    h_2 := h_3;",
            "}",
            "var {lt2}: bool := h_2;")));
    }

    [Test]
    public void TestLiftedOperators()
    {
        const string Body = "int? b = x & y; int? s = x << 2; int? nb = ~x; E? e1 = f | f2; E? ne = ~f; bool c = x < y; bool c2 = x != y; System.Func<int, int> neg = z => -z;";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {b}: Nullable<int32> := (if {x}.HasValue? && {y}.HasValue? then HasValue(BitAnd_int32({x}.Value, {y}.Value)) else NoValue);",
            "var {s}: Nullable<int32> := (if {x}.HasValue? && HasValue(2).HasValue? then HasValue(ShiftLeft_int32({x}.Value, HasValue(2).Value)) else NoValue);",
            "var {nb}: Nullable<int32> := (if {x}.HasValue? then HasValue(BitNot_int32({x}.Value)) else NoValue);",
            "var {e1}: Nullable<{E}> := (if {f}.HasValue? && {f2}.HasValue? then HasValue((BitOr_int32({f}.Value as int32, {f2}.Value as int32) as {E})) else NoValue);",
            "var {ne}: Nullable<{E}> := (if {f}.HasValue? then HasValue((BitNot_int32({f}.Value as int32) as {E})) else NoValue);",
            "var {c}: bool := ({x}.HasValue? && {y}.HasValue? && {x}.Value < {y}.Value);",
            "var {c2}: bool := !({x}.HasValue? == {y}.HasValue? && ({x}.NoValue? || ({x}.Value == {y}.Value)));",
            "var {neg}: int32 -> int32 := (({z}: int32) => -{z});")));
    }

    [Test]
    public void TestTuplesOfDifferentTypes()
    {
        const string Body = "bool te = t1 == t2; bool te2 = t1 != t2; bool te3 = t5 == t4;";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {te}: bool := ((({t1}.0 as int64) == {t2}.0) && ({t1}.1 == ({t2}.1 as int64)));",
            "var {te2}: bool := !((({t1}.0 as int64) == {t2}.0) && ({t1}.1 == ({t2}.1 as int64)));",
            "var {te3}: bool := (({t5}.0 == {t4}.0) && ({t5}.1.HasValue? == HasValue({t4}.1).HasValue? && ({t5}.1.NoValue? || ({t5}.1.Value == HasValue({t4}.1).Value))));")));
    }

    [Test]
    public void TestEnumIsDefined()
    {
        const string Body = "bool i1 = System.Enum.IsDefined(typeof(D), d); bool i2 = System.Enum.IsDefined<D>(d); bool i3 = System.Enum.IsDefined((N)0); System.Func<D, bool> fd = q => System.Enum.IsDefined(q);";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {i1}: bool := ({d} == (-2) || {d} == 1 || {d} == 4);",
            "var {i2}: bool := ({d} == (-2) || {d} == 1 || {d} == 4);",
            "var {i3}: bool := false;",
            "var {fd}: {D} -> bool := (({q}: {D}) => ({q} == (-2) || {q} == 1 || {q} == 4));")));
    }

    [TestCase("bool gt = v1 > v2;", UnsupportedCode.UserDefinedOperator, "The operator op_GreaterThan of System.Version in v1 > v2 is not supported: only the operators of framework types that the framework declares as framework functions are.")]
    [TestCase("E? e2 = f + 1;", UnsupportedCode.UnsupportedOperator, "The lifted operator of f + 1 on the enum My.E is not supported.")]
    [TestCase("G? g2 = g & G.A;", UnsupportedCode.BitwiseOperator, "The operator of g & G.A is applied to the enum My.G, which doesn't have the Flags attribute.")]
    [TestCase("long? lx = x;", UnsupportedCode.UnsupportedExpression, "The conversion of x from int? to long? is not supported.")]
    [TestCase("bool i = System.Enum.IsDefined(typeof(D), 1);", UnsupportedCode.UnsupportedExpression, "Enum.IsDefined in System.Enum.IsDefined(typeof(D), 1) is not applied to an enum type, with a value of that type.")]
    [TestCase("bool te = t5 == (1, 2L);", UnsupportedCode.UnsupportedOperator, "The comparison t5 == (1, 2L) compares tuple elements of types int? and long?.")]
    public void TestUnsupported(string body, UnsupportedCode code, string detail)
        => Assert.That(Translate(Source(body)).UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(code)}: {detail}"));

    private static string Lines(params IEnumerable<string> lines)
        => string.Concat(lines.Select(p => $"        {Expand(p)}\n"));

    private static string Expand(string line)
    {
        Dictionary<string, string> NameTable = new()
        {
            ["{Version}"] = Names.Get(IdentifierKind.Trait, TestFramework.VersionId),
            ["{LessThan}"] = Names.Get(IdentifierKind.Method, "op_LessThan(System.Version,System.Version)"),
            ["{Get}"] = Names.Get(IdentifierKind.Method, "Get"),
            ["{E}"] = Names.Get(IdentifierKind.Enum, "T:My.E"),
            ["{D}"] = Names.Get(IdentifierKind.Enum, "T:My.D"),
            ["{q}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/1/q"),
            ["{w}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/1/w"),
            ["{z}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/1/z"),
        };

        string Result = line;

        foreach (KeyValuePair<string, string> Entry in NameTable)
            Result = Result.Replace(Entry.Key, Entry.Value, StringComparison.Ordinal);

        foreach (string Parameter in new[] { "v1", "v2", "x", "y", "f", "f2", "t1", "t2", "t5", "t4", "d" })
            Result = Result.Replace($"{{{Parameter}}}", Names.Get(IdentifierKind.Parameter, $"{RunId}/{Parameter}"), StringComparison.Ordinal);

        foreach (string Local in new[] { "lt", "lt2", "fv", "b", "s", "nb", "e1", "ne", "c", "te", "te2", "te3", "c2", "neg", "i1", "i2", "i3", "fd" })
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
                [System.Flags] public enum E { A = 1, B = 2 }
                public enum G { A = 1 }
                public enum D { A = 1, B = 4, C = 1, M = -2 }
                public enum N { }
                public class Shape
                {
                    /// <nothrow/>
                    public int Get() { ; return 1; }

                    /// <nothrow/>
                    public void Run(System.Version v1, System.Version v2, int? x, int? y, E? f, E? f2, (int, long) t1, (long, int) t2, (int, int?) t5, (int, int) t4, G? g, D d)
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
