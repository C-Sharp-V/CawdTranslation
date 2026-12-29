namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class ExceptionTest
{
    private const string RunId = "M:My.Shape.Run(My.Shape,System.Int32,System.Collections.Generic.List{System.Int32})";
    private const string Frame = "modifies (iset o: object {:nowarn} | true)";

    [Test]
    public void TestThrowStatements()
    {
        const string Body = "if (a < 0) throw new System.ArgumentException(); if (a == 0) throw new MyException(); return 1;";

        Assert.That(TranslateRun(Body, isThrowing: true), Is.EqualTo(Lines(
            "if ({a} < 0)",
            "{",
            "    assert false;",
            "}",
            "if ({a} == 0)",
            "{",
            "    var h_1: {MyException} := new {MyExceptionClass}.{MyExceptionConstructor}();",
            "    return Thrown(h_1);",
            "}",
            "result := Normal(1);",
            "return;")));
    }

    [Test]
    public void TestThrowInMethodThatCannotThrow()
    {
        const string Body = "if (a == 0) throw new MyException(); return 1;";

        Assert.That(TranslateRun(Body, isThrowing: false), Does.Contain(Expand("var h_1: {MyException} := new {MyExceptionClass}.{MyExceptionConstructor}();\n            assert false;")));
    }

    [Test]
    public void TestCoalesce()
    {
        const string Body = "Shape t = s ?? throw new MyException(); Shape u = s ?? this; Shape v = this ?? s!; return 1;";

        Assert.That(TranslateRun(Body, isThrowing: true), Is.EqualTo(Lines(
            "var h_1: {Shape};",
            "if {s} != null",
            "{",
            "    h_1 := {s};",
            "}",
            "else",
            "{",
            "    var h_2: {MyException} := new {MyExceptionClass}.{MyExceptionConstructor}();",
            "    return Thrown(h_2);",
            "}",
            "var {t}: {Shape} := h_1;",
            "var {u}: {Shape} := (if {s} != null then {s} else this);",
            "var {v}: {Shape} := this;",
            "result := Normal(1);",
            "return;")));
    }

    [Test]
    public void TestTryCatchFinally()
    {
        const string Body = "int b = 0; try { int c = Risky(); if (c > 0) return c; } catch (MyException e) { b = 1; } catch { throw; } finally { b = 2; } return b;";

        Assert.That(TranslateRun(Body, isThrowing: true), Is.EqualTo(Lines(
            "var {b}: int32 := 0;",
            "var e_1: {Exception}? := null;",
            "var w_1: bool := false;",
            "label l_1:",
            "{",
            "    var h_1: Outcome<int32> := {Risky}();",
            "    if h_1.Thrown?",
            "    {",
            "        e_1 := h_1.exception; break l_1;",
            "    }",
            "    var {c}: int32 := h_1.value;",
            "    if ({c} > 0)",
            "    {",
            "        result := Normal({c});",
            "        w_1 := true; break l_1;",
            "    }",
            "}",
            "label d_1:",
            "{",
            "    if e_1 != null && e_1 is {MyException}",
            "    {",
            "        var {e}: {MyException} := e_1 as {MyException};",
            "        var r_1: {Exception} := e_1;",
            "        e_1 := null;",
            "        {b} := 1;",
            "    }",
            "    else",
            "    {",
            "        if e_1 != null",
            "        {",
            "            var r_1: {Exception} := e_1;",
            "            e_1 := null;",
            "            e_1 := r_1; break d_1;",
            "        }",
            "    }",
            "}",
            "{",
            "    {b} := 2;",
            "}",
            "if e_1 != null",
            "{",
            "    return Thrown(e_1);",
            "}",
            "if w_1",
            "{",
            "    return;",
            "}",
            "result := Normal({b});",
            "return;")));
    }

    [Test]
    public void TestFilterAndNestedTry()
    {
        const string Body = "try { try { return 1; } catch (System.Exception ex) when (a > 0) { return 2; } } finally { } return 3;";

        Assert.That(TranslateRun(Body, isThrowing: true), Is.EqualTo(Lines(
            "var e_1: {Exception}? := null;",
            "var w_1: bool := false;",
            "label l_1:",
            "{",
            "    var e_2: {Exception}? := null;",
            "    label l_2:",
            "    {",
            "        result := 1;",
            "        w_1 := true; break l_1;",
            "    }",
            "    label d_2:",
            "    {",
            "        if e_2 != null",
            "        {",
            "            var {ex}: {Exception} := e_2;",
            "            if ({a} > 0)",
            "            {",
            "                var r_2: {Exception} := e_2;",
            "                e_2 := null;",
            "                result := 2;",
            "                w_1 := true; break l_1;",
            "            }",
            "        }",
            "    }",
            "    if e_2 != null",
            "    {",
            "        e_1 := e_2; break l_1;",
            "    }",
            "}",
            "{",
            "}",
            "if e_1 != null",
            "{",
            "    assert false;",
            "}",
            "if w_1",
            "{",
            "    return;",
            "}",
            "result := 3;",
            "return;")));
    }

    [TestCase("while (a > 0) { try { break; } finally { } } return 1;", UnsupportedCode.JumpOutOfFinally, "The statement break; leaves a try statement that has a finally block.")]
    [TestCase("try { } catch when (Risky() > 0) { } return 1;", UnsupportedCode.ExceptionFilter, "The exception filter Risky() > 0 calls a method that can throw, or contains a throw expression.")]
    [TestCase("try { } catch when (a > 0 ? true : throw new System.InvalidOperationException()) { } return 1;", UnsupportedCode.ExceptionFilter, "The exception filter a > 0 ? true : throw new System.InvalidOperationException() calls a method that can throw, or contains a throw expression.")]
    [TestCase("new System.Random(); return 1;", UnsupportedCode.SymbolWithoutSource, "The type System.Random has no source, and is not declared in the CAWD framework.")]
    public void TestUnsupported(string body, UnsupportedCode code, string detail)
        => Assert.That(TranslateResult(body, isThrowing: true).UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(code)}: {detail}"));

    [Test]
    public void TestWhileLoopInTryWithFinally()
    {
        const string Body = "try { while (a > 0) { break; } } finally { } return 1;";

        Assert.That(TranslateRun(Body, isThrowing: true), Does.Contain("break;"));
    }

    [Test]
    public void TestRedeclarations()
    {
        const string Source = """
            namespace My
            {
                public class MyException : System.Exception { }
                public class OtherException : MyException { public override string ToString() => string.Empty; }
                public abstract class AbstractException : System.Exception { }
            }
            """;

        string ToString = Names.Get(IdentifierKind.Method, "ToString");
        string Message = Names.Get(IdentifierKind.Method, "get_Message");
        string String = Names.Get(IdentifierKind.Trait, TestFramework.StringId);
        string My = Translate(Source, "My.MyException").DafnyFiles.First(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:My.MyException")}.dfy").Content;
        string Other = Translate(Source, "My.OtherException").DafnyFiles.First(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:My.OtherException")}.dfy").Content;
        string Abstract = Translate(Source, "My.AbstractException").DafnyFiles.First(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:My.AbstractException")}.dfy").Content;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(My, Does.Contain($"method {{:axiom}} {ToString}() returns (result: {String})\n        {Frame}\n"));
        Assert.That(My, Does.Contain($"method {{:axiom}} {Message}() returns (result: {String})\n        {Frame}\n"));
        Assert.That(Other, Does.Not.Contain($"method {{:axiom}} {ToString}("), "ToString is overridden.");
        Assert.That(Other, Does.Contain($"method {{:axiom}} {Message}("));
        Assert.That(Abstract, Does.Not.Contain("{:axiom}"), "An abstract class has no Dafny class.");
    }

    private static string Lines(params IEnumerable<string> lines)
        => string.Concat(lines.Select(p => $"        {Expand(p)}\n"));

    private static string Expand(string line)
    {
        Dictionary<string, string> NameTable = new()
        {
            ["{MyException}"] = Names.Get(IdentifierKind.Trait, "T:My.MyException"),
            ["{MyExceptionClass}"] = Names.Get(IdentifierKind.Class, "T:My.MyException"),
            ["{MyExceptionConstructor}"] = Names.Get(IdentifierKind.Constructor, "M:My.MyException.#ctor"),
            ["{Exception}"] = Names.Get(IdentifierKind.Trait, TestFramework.ExceptionId),
            ["{Shape}"] = Names.Get(IdentifierKind.Trait, "T:My.Shape"),
            ["{Risky}"] = Names.Get(IdentifierKind.Method, "Risky"),
            ["{s}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/s"),
            ["{a}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/a"),
        };

        string Result = line;

        foreach (KeyValuePair<string, string> Entry in NameTable)
            Result = Result.Replace(Entry.Key, Entry.Value, StringComparison.Ordinal);

        foreach (string Local in new[] { "b", "c", "e", "ex", "t", "u", "v" })
            Result = Result.Replace($"{{{Local}}}", Names.Get(IdentifierKind.Variable, $"{RunId}/{Local}"), StringComparison.Ordinal);

        return Result;
    }

    // The statements of the body of Run, without the braces of the body and the statement that begins a method that can throw.
    private static string TranslateRun(string body, bool isThrowing)
    {
        TranslationResult Result = TranslateResult(body, isThrowing);

        if (Result.Status != TranslationStatus.Success)
            throw new AssertionException(Result.UnsupportedFeature.Message);

        const string Header = $"{Frame}\n    {{\n";
        string Content = Result.DafnyFiles.First(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:My.Shape")}.dfy").Content;
        string Run = Names.Get(IdentifierKind.Method, RunId[(RunId.IndexOf(".Run(", StringComparison.Ordinal) + 1)..]);
        int Start = Content.IndexOf(Header, Content.IndexOf($"method {Run}(", StringComparison.Ordinal), StringComparison.Ordinal) + Header.Length;
        int End = Content.IndexOf("\n    }\n", Start - 1, StringComparison.Ordinal) + 1;

        return Content[Start..End];
    }

    private static TranslationResult TranslateResult(string body, bool isThrowing)
        => Translate($$"""
            #nullable enable
            namespace My
            {
                public class MyException : System.Exception { }
                public class Shape
                {
                    public virtual int Risky() => 0;

                    {{(isThrowing ? string.Empty : "/// <nothrow/>")}}
                    public int Run(Shape? s, int a, System.Collections.Generic.List<int> list)
                    {
                        {{body}}
                    }
                }
            }
            """, "My.Shape");

    private static TranslationResult Translate(string source, string typeName)
    {
        Compilation Compilation = Sample.CreateCompilation(source: source);
        INamedTypeSymbol Type = Compilation.GetTypeByMetadataName(typeName) ?? throw new AssertionException($"No type {typeName}.");

        return new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, [Type]);
    }
}
