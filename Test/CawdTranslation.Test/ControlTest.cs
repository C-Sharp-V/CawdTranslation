namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class ControlTest
{
    private const string RunId = "M:My.Shape.Run(System.Int32,My.Shape,System.String,System.Nullable{System.Int32},System.Char)";
    private const string Frame = "modifies (iset o: object {:nowarn} | true)";

    [Test]
    public void TestFor()
    {
        const string Body = "int t = 0; for (int i = 0, j = 1; i < a; i++, j--) { t = j; while (t > 0) { t--; continue; } } for (t = 1, count = 2; ; t++) break;";

        string A = Parameter("a");
        string T = Local("t");
        string I = Local("i");
        string J = Local("j");
        string Count = Names.Get(IdentifierKind.Field, "F:My.Shape.count");

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            $"var {T}: int32 := 0;",
            "{",
            $"    var {I}: int32 := 0;",
            $"    var {J}: int32 := 1;",
            $"    while ({I} < {A})",
            "    {",
            $"        {T} := {J};",
            $"        while ({T} > 0)",
            "        {",
            $"            {T} := {T} - 1;",
            "            continue;",
            "        }",
            $"        {I} := {I} + 1;",
            $"        {J} := {J} - 1;",
            "    }",
            "}",
            "{",
            $"    {T} := 1;",
            $"    {Count} := 2;",
            "    while true",
            "    {",
            "        break;",
            $"        {T} := {T} + 1;",
            "    }",
            "}")));
    }

    [Test]
    public void TestSwitch()
    {
        const string Body = "int t = 0; switch (a) { case 1: case 2: t = 1; break; case > 10 and < 20: break; case int x when x < 0: t = x; break; default: return; }";

        string A = Parameter("a");
        string T = Local("t");
        string X = Local("x");

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            $"var {T}: int32 := 0;",
            $"var h_1: int32 := {A};",
            "label sw_1:",
            "{",
            "    var h_2: bool := ((h_1 == 1) || (h_1 == 2));",
            "    if h_2",
            "    {",
            $"        {T} := 1;",
            "        break sw_1;",
            "    }",
            "    else",
            "    {",
            "        var h_3: bool := ((h_1 > 10) && (h_1 < 20));",
            "        if h_3",
            "        {",
            "            break sw_1;",
            "        }",
            "        else",
            "        {",
            $"            var {X}: int32;",
            "            var h_4: bool := true;",
            "            if h_4",
            "            {",
            $"                {X} := h_1;",
            $"                h_4 := ({X} < 0);",
            "            }",
            "            if h_4",
            "            {",
            $"                {T} := {X};",
            "                break sw_1;",
            "            }",
            "            else",
            "            {",
            "                return;",
            "            }",
            "        }",
            "    }",
            "}")));
    }

    [Test]
    public void TestSwitchWithoutDefault()
    {
        const string Body = "while (a > 0) { switch (t) { case \"a\": continue; } break; } do { switch (c) { case 'a': continue; } } while (a > 0);";

        string A = Parameter("a");
        string T = Parameter("t");
        string C = Parameter("c");
        string String = Names.Get(IdentifierKind.Trait, TestFramework.StringId);
        string Equality = Names.Get(IdentifierKind.Method, "op_Equality(System.String,System.String)");

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            $"while ({A} > 0)",
            "{",
            $"    var h_1: {String}? := {T};",
            "    label sw_1:",
            "    {",
            $"        var h_2: bool := {String}.{Equality}(h_1, StringLiteral([97]));",
            "        if h_2",
            "        {",
            "            continue;",
            "        }",
            "    }",
            "    break;",
            "}",
            "label dw_1:",
            "{",
            "    label dc_1:",
            "    {",
            $"        var h_3: char16 := {C};",
            "        label sw_2:",
            "        {",
            "            var h_4: bool := (h_3 == 97);",
            "            if h_4",
            "            {",
            "                break dc_1;",
            "            }",
            "        }",
            "    }",
            $"    while ({A} > 0)",
            "    {",
            $"        var h_5: char16 := {C};",
            "        label sw_3:",
            "        {",
            "            var h_6: bool := (h_5 == 97);",
            "            if h_6",
            "            {",
            "                continue;",
            "            }",
            "        }",
            "    }",
            "}")));
    }

    [Test]
    public void TestArgumentGuards()
    {
        const string Body = """
            System.ArgumentNullException.ThrowIfNull(o);
            System.ArgumentNullException.ThrowIfNull(t);
            System.ArgumentNullException.ThrowIfNull(m);
            System.ArgumentNullException.ThrowIfNull(this);
            System.ArgumentOutOfRangeException.ThrowIfZero(a);
            System.ArgumentOutOfRangeException.ThrowIfNegative(a);
            System.ArgumentOutOfRangeException.ThrowIfNegativeOrZero(c);
            System.ArgumentOutOfRangeException.ThrowIfEqual(a, 1);
            System.ArgumentOutOfRangeException.ThrowIfNotEqual(true, a > 0);
            System.ArgumentOutOfRangeException.ThrowIfGreaterThan(a, 2);
            System.ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(a, 3);
            System.ArgumentOutOfRangeException.ThrowIfLessThan(a, 4);
            System.ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(a, 5);
            System.ArgumentOutOfRangeException.ThrowIfGreaterThan(6L, a);
            System.ArgumentOutOfRangeException.ThrowIfEqual(t, null);
            """;

        string A = Parameter("a");
        string O = Parameter("o");
        string T = Parameter("t");
        string M = Parameter("m");
        string C = Parameter("c");
        string String = Names.Get(IdentifierKind.Trait, TestFramework.StringId);
        string Inequality = Names.Get(IdentifierKind.Method, "op_Inequality(System.String,System.String)");

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            $"assert ({O} != null);",
            $"assert {String}.{Inequality}({T}, null);",
            $"assert {M}.HasValue?;",
            $"assert ({A} != 0);",
            $"assert ({A} >= 0);",
            $"assert ({C} > 0);",
            $"assert ({A} != 1);",
            $"assert (true == ({A} > 0));",
            $"assert ({A} <= 2);",
            $"assert ({A} < 3);",
            $"assert ({A} >= 4);",
            $"assert ({A} > 5);",
            $"assert (6 <= ({A} as int64));",
            $"assert {String}.{Inequality}({T}, null);")));
    }

    [Test]
    public void TestDelegateGuards()
    {
        const string Body = """
            System.Action<int>? act = null;
            System.Func<int, int> f = x => x;
            System.ArgumentNullException.ThrowIfNull(act);
            System.ArgumentNullException.ThrowIfNull(f);
            """;

        string Translated = TranslateRun(Body);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Translated, Does.Contain($"assert ({Local("act")} != null);"), "A closure type is a trait, as a class.");
        Assert.That(Translated, Does.Not.Contain($"{Local("f")} != null"), "A Func value is never null.");
    }

    [Test]
    public void TestEmptySwitch()
        => Assert.That(TranslateRun("switch (a) { }"), Is.EqualTo(Lines($"var h_1: int32 := {Parameter("a")};", "label sw_1:", "{", "}")));

    [Test]
    public void TestStringGuards()
    {
        const string Body = "System.ArgumentException.ThrowIfNullOrEmpty(t); System.ArgumentException.ThrowIfNullOrWhiteSpace(t);";

        string T = Parameter("t");
        string String = Names.Get(IdentifierKind.Trait, TestFramework.StringId);
        string Inequality = Names.Get(IdentifierKind.Method, "op_Inequality(System.String,System.String)");
        string Length = Names.Get(IdentifierKind.Method, "get_Length");
        string WhiteSpace = Names.Get(IdentifierKind.Method, "IsNullOrWhiteSpace(System.String)");

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            $"assert ({String}.{Inequality}({T}, null) && ({T}.{Length}() > 0));",
            $"assert !{String}.{WhiteSpace}({T});")));
    }

    [TestCase("for (int i = 0; i < a; i++) { if (i == 1) continue; }", UnsupportedCode.ContinueInFor, "A continue statement applies to a for loop.")]
    [TestCase("switch (a) { case 1: goto case 2; case 2: break; }", UnsupportedCode.GotoCase, "The statement goto case 2; is not supported.")]
    [TestCase("switch (o) { case Square x: case Shape y: break; }", UnsupportedCode.SwitchSectionVariables, "A switch section with several labels declares pattern variables.")]
    [TestCase("System.ArgumentNullException.ThrowIfNull(a);", UnsupportedCode.UnsupportedArgumentGuard, "The argument a of ThrowIfNull has a type that is not supported.")]
    [TestCase("System.ArgumentOutOfRangeException.ThrowIfEqual(o, o);", UnsupportedCode.UnsupportedArgumentGuard, "The throw helper ArgumentOutOfRangeException.ThrowIfEqual is not supported with these arguments.")]
    [TestCase("System.ArgumentOutOfRangeException.ThrowIfGreaterThan(t, t);", UnsupportedCode.UnsupportedArgumentGuard, "The throw helper ArgumentOutOfRangeException.ThrowIfGreaterThan is not supported with these arguments.")]
    public void TestUnsupported(string body, UnsupportedCode code, string detail)
        => Assert.That(TranslateResult(body).UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(code)}: {detail}"));

    private static string Parameter(string name)
        => Names.Get(IdentifierKind.Parameter, $"{RunId}/{name}");

    private static string Local(string name)
        => Names.Get(IdentifierKind.Variable, $"{RunId}/{name}");

    private static string Lines(params IEnumerable<string> lines)
        => string.Concat(lines.Select(p => $"        {p}\n"));

    // The statements of the body of Run, without the braces of the body.
    private static string TranslateRun(string body)
    {
        TranslationResult Result = TranslateResult(body);

        if (Result.Status != TranslationStatus.Success)
            throw new AssertionException(Result.UnsupportedFeature.Message);

        const string Header = $"{Frame}\n    {{\n";
        string Content = Result.DafnyFiles.First(p => p.Content.Contains(Parameter("a"), StringComparison.Ordinal)).Content;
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
                public class Shape
                {
                    private int count;

                    public void Run(int a, Shape? o, string? t, int? m, char c)
                    {
                        {{body}}
                    }
                }

                public class Square : Shape { }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        INamedTypeSymbol Shape = Compilation.GetTypeByMetadataName("My.Shape") ?? throw new AssertionException("No type My.Shape.");

        return new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, [Shape]);
    }
}
