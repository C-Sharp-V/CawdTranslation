namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class StatementTest
{
    private const string RunId = "M:My.Shape.Run(System.Int32,System.UInt32)";
    private const string Frame = "modifies (iset o: object {:nowarn} | true)";

    [Test]
    public void TestLocalsAndAssignments()
    {
        const string Body = "int total = a; int other; other = 1; total += a; total++; total--; uint u = b / 2u; u %= 3u; _ = u; return total;";

        string A = Parameter("a");
        string B = Parameter("b");
        string Total = Local("total");
        string Other = Local("other");
        string U = Local("u");

        Assert.That(TranslateRun("int", Body), Is.EqualTo(Lines(
            $"var {Total}: int32 := {A};",
            $"var {Other}: int32;",
            $"{Other} := 1;",
            $"{Total} := {Total} + ({A});",
            $"{Total} := {Total} + 1;",
            $"{Total} := {Total} - 1;",
            $"var {U}: uint32 := ({B} / 2);",
            $"{U} := {U} % (3);",
            $"var _ := {U};",
            $"result := {Total};",
            "return;")));
    }

    [Test]
    public void TestCompoundAssignmentWithConversions()
    {
        const string Body = "small += 1; wide *= a; letter++;";

        string Small = Names.Get(IdentifierKind.Field, "F:My.Shape.small");
        string Wide = Names.Get(IdentifierKind.Field, "F:My.Shape.wide");
        string Letter = Names.Get(IdentifierKind.Field, "F:My.Shape.letter");
        string A = Parameter("a");

        Assert.That(TranslateRun("void", Body), Is.EqualTo(Lines(
            $"{Small} := ((({Small} as int32) + (1)) as uint8);",
            $"{Wide} := {Wide} * (({A} as int64));",
            $"{Letter} := {Letter} + 1;")));
    }

    [Test]
    public void TestIfStatements()
    {
        const string Body = "if (a > 0) return; else if (a < 0) { return; } else return; if (a == 0) return;";

        string A = Parameter("a");

        Assert.That(TranslateRun("void", Body), Is.EqualTo(Lines(
            $"if ({A} > 0)",
            "{",
            "    return;",
            "}",
            "else",
            "{",
            $"    if ({A} < 0)",
            "    {",
            "        return;",
            "    }",
            "    else",
            "    {",
            "        return;",
            "    }",
            "}",
            $"if ({A} == 0)",
            "{",
            "    return;",
            "}")));
    }

    [Test]
    public void TestLoops()
    {
        const string Body = "int i = 0; while (i < a) { i++; if (i == 5) break; } do { i++; if (i == 3) continue; if (i > 9) break; } while (i < 10); do i--; while (i > 0);";

        string A = Parameter("a");
        string I = Local("i");

        Assert.That(TranslateRun("void", Body), Is.EqualTo(Lines(
            $"var {I}: int32 := 0;",
            $"while ({I} < {A})",
            "{",
            $"    {I} := {I} + 1;",
            $"    if ({I} == 5)",
            "    {",
            "        break;",
            "    }",
            "}",
            "label dw_1:",
            "{",
            "    label dc_1:",
            "    {",
            $"        {I} := {I} + 1;",
            $"        if ({I} == 3)",
            "        {",
            "            break dc_1;",
            "        }",
            $"        if ({I} > 9)",
            "        {",
            "            break dw_1;",
            "        }",
            "    }",
            $"    while ({I} < 10)",
            "    {",
            $"        {I} := {I} + 1;",
            $"        if ({I} == 3)",
            "        {",
            "            continue;",
            "        }",
            $"        if ({I} > 9)",
            "        {",
            "            break;",
            "        }",
            "    }",
            "}",
            "label dw_2:",
            "{",
            "    label dc_2:",
            "    {",
            $"        {I} := {I} - 1;",
            "    }",
            $"    while ({I} > 0)",
            "    {",
            $"        {I} := {I} - 1;",
            "    }",
            "}")));
    }

    [Test]
    public void TestAssertionsAndThrows()
    {
        const string Body = "System.Diagnostics.Debug.Assert(a > 0); System.Diagnostics.Debug.Assert(b > 1u, \"message\"); if (a < 0) throw new System.ArgumentOutOfRangeException(nameof(a)); { ; }";

        string A = Parameter("a");
        string B = Parameter("b");

        Assert.That(TranslateRun("void", Body), Is.EqualTo(Lines(
            $"assert ({A} > 0);",
            $"assert ({B} > 1);",
            $"if ({A} < 0)",
            "{",
            "    assert false;",
            "}",
            "{",
            "}")));
    }

    [Test]
    public void TestExpressionBodies()
    {
        const string Source = """
            namespace My
            {
                public class Shape
                {
                    private int count;
                    /// <nothrow/>
                    public virtual int Twice(int x) => x * 2;
                    public void Set(int x) => count = x;
                    public int Fail(int x) => throw new System.ArgumentException();
                }
            }
            """;

        string Count = Names.Get(IdentifierKind.Field, "F:My.Shape.count");
        string X = Names.Get(IdentifierKind.Parameter, "M:My.Shape.Twice(System.Int32)/x");
        string SetX = Names.Get(IdentifierKind.Parameter, "M:My.Shape.Set(System.Int32)/x");
        string Content = Translate(Source).DafnyFiles[0].Content;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain($"    {{\n        result := ({X} * 2);\n        return;\n    }}"));
        Assert.That(Content, Does.Contain($"    {{\n        {Count} := {SetX};\n    }}"));
        Assert.That(Content, Does.Contain("    {\n        assert false;\n    }"));
    }

    [Test]
    public void TestReturnsOfMethodThatCanThrow()
    {
        const string Source = """
            namespace My
            {
                public class Shape
                {
                    public virtual int Get(int a) { if (a > 0) return a; return 0; }
                    public virtual void Move(ref int x, out bool y) { y = false; if (x > 0) return; x = 1; }
                    public virtual void Stop(int a) { if (a > 0) return; }
                }
            }
            """;

        const string MoveId = "M:My.Shape.Move(System.Int32@,System.Boolean@)";

        string A = Names.Get(IdentifierKind.Parameter, "M:My.Shape.Get(System.Int32)/a");
        string X = Names.Get(IdentifierKind.Parameter, $"{MoveId}/x");
        string IncomingX = Names.Get(IdentifierKind.IncomingValue, $"{MoveId}/x");
        string Y = Names.Get(IdentifierKind.Parameter, $"{MoveId}/y");
        string StopA = Names.Get(IdentifierKind.Parameter, "M:My.Shape.Stop(System.Int32)/a");
        string Content = Translate(Source).DafnyFiles[0].Content;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain($"    {{\n        if ({A} > 0)\n        {{\n            result := Normal({A});\n            return;\n        }}\n        result := Normal(0);\n        return;\n    }}"));
        Assert.That(Content, Does.Contain($"    {{\n        var {X}: int32 := {IncomingX};\n        var {Y}: bool;\n        {Y} := false;\n        if ({X} > 0)\n        {{\n            result := Normal(((), {X}, {Y}));\n            return;\n        }}\n        {X} := 1;\n        result := Normal(((), {X}, {Y}));\n    }}"));
        Assert.That(Content, Does.Contain($"    {{\n        result := Normal(());\n        if ({StopA} > 0)\n        {{\n            return;\n        }}\n    }}"));
    }

    [Test]
    public void TestFieldAccesses()
    {
        const string Source = """
            namespace My
            {
                public class Shape
                {
                    protected int count;
                    public int Read<T>(T x) where T : Shape => x.count;
                    public void Write(Shape other) { this.count = 1; other.count = count; }
                }

                public class Square : Shape
                {
                    public int Base() => base.count;
                }
            }
            """;

        string Count = Names.Get(IdentifierKind.Field, "F:My.Shape.count");
        string Shape = Names.Get(IdentifierKind.Trait, "T:My.Shape");
        string X = Names.Get(IdentifierKind.Parameter, "M:My.Shape.Read``1(``0)/x");
        string Other = Names.Get(IdentifierKind.Parameter, "M:My.Shape.Write(My.Shape)/other");
        TranslationResult Result = Translate(Source, "My.Shape", "My.Square");
        string Content = string.Join("\n", Result.DafnyFiles.Select(p => p.Content));

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain($"    {{\n        ({X} as {Shape}).{Count}\n    }}"), "Read is a pure method, translated to a function.");
        Assert.That(Content, Does.Contain($"this.{Count} := 1;\n        {Other}.{Count} := {Count};"));
        Assert.That(Content, Does.Contain($"    {{\n        this.{Count}\n    }}"), "Base is a pure method, and base.count is this.count.");
    }

    [TestCase("a = 1;", UnsupportedCode.ParameterAssignment, "The parameter a is assigned.")]
    [TestCase("label: ;", UnsupportedCode.UnsupportedStatement, "The statement LabeledStatement is not supported.")]
    [TestCase("checked { b = 1u; }", UnsupportedCode.UnsupportedStatement, "The statement CheckedStatement is not supported.")]
    [TestCase("ref int r = ref count;", UnsupportedCode.RefReturnOrLocal, "A ref local is not supported.")]
    [TestCase("int x = 0; int y = x = 1;", UnsupportedCode.AssignmentAsValue, "The assignment x = 1 is used as a value.")]
    [TestCase("static T Pick<T>(T v) where T : class => v; string s = Pick(\"a\");", UnsupportedCode.StringConversion, "The type argument string of the type parameter T has the class constraint.")]
    [TestCase("string s = \"a\"; bool n = s == null;", UnsupportedCode.NullComparison, "The value s is compared with null, but its type cannot be null.")]
    [TestCase("static void Read(out int v) { v = 1; throw new System.InvalidOperationException(); } int x = 0; try { Read(out x); } catch (System.InvalidOperationException) { }", UnsupportedCode.RefArgumentInTry, "The variable x is passed as a ref or out argument of a method that can throw, in a try block, but is declared outside that block.")]
    [TestCase("next ??= this;", UnsupportedCode.NullCoalescingAssignment, "The operator ??= in next ??= this is not supported.")]
    [TestCase("Shape s = next ??= this;", UnsupportedCode.NullCoalescingAssignment, "The operator ??= in next ??= this is not supported.")]
    [TestCase("System.Func<int, int> f = x => x > 0 ? x : throw new System.InvalidOperationException();", UnsupportedCode.ThrowExpressionPosition, "The lambda x => x > 0 ? x : throw new System.InvalidOperationException() contains the throw expression throw new System.InvalidOperationException().")]
    [TestCase("static int Hash<T>(T v) where T : notnull => v.GetHashCode(); int h = Hash(1);", UnsupportedCode.TypeParameterReceiver, "The method object.GetHashCode() is called on a value of the type parameter T, through a type that is not one of its bounds.")]
    [TestCase("static int Twice(in int v) => v; int r = Twice(count);", UnsupportedCode.InArgumentAliasing, "The argument count of the in or ref readonly parameter v is a field that is not readonly, or an array element.")]
    [TestCase("static int Twice(in int v) => v; int[] t = [1]; int r = Twice(in t[0]);", UnsupportedCode.InArgumentAliasing, "The argument t[0] of the in or ref readonly parameter v is a field that is not readonly, or an array element.")]
    public void TestUnsupportedStatements(string body, UnsupportedCode code, string detail)
        => Assert.That(TranslateResult("void", body).UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(code)}: {detail}"));

    [TestCase("static void Read(out int v) { v = 1; throw new System.InvalidOperationException(); } try { Read(out int x); } catch (System.InvalidOperationException) { }")]
    [TestCase("static int Twice(in int v) => v; int c = count; int r = Twice(c);")]
    [TestCase("static T Pick<T>(T v) where T : class => v; Shape s = Pick(this);")]
    [TestCase("string? s = null; bool n = s == null;")]
    [TestCase("if ((a > 1)) count = 1;")]
    [TestCase("while (((a > 1))) count = 1;")]
    [TestCase("do { count = 1; } while ((a > 1));")]
    [TestCase("for (int i = 0; (i < 3); i++) count = i;")]
    [TestCase("if (a > 1) throw (new System.InvalidOperationException());")]
    [TestCase("try { count = 1; } catch (System.Exception) when ((a > 1)) { }")]
    [TestCase("int[]? t = null; foreach (int v in t!) count = v;")]
    [TestCase("int[] t = [1]; foreach (int v in (t)) count = v;")]
    public void TestSupportedVariants(string body)
        => Assert.That(TranslateResult("void", body).Status, Is.EqualTo(TranslationStatus.Success), "A ref argument declared in the try block, an in argument that is a local variable, a class type argument and a string that can be null are supported.");

    [Test]
    public void TestLocalConstant()
    {
        const string Body = "const int Limit = 3; int x = Limit;";

        Assert.That(TranslateRun("void", Body), Is.EqualTo(Lines($"var {Local("x")}: int32 := 3;")));
    }

    [Test]
    public void TestOutParameterOfMethodThatCannotThrow()
    {
        const string Source = "namespace My { public class Shape { public void Move(out int x, ref int y) { x = 1; y = x; } } }";

        string X = Names.Get(IdentifierKind.Parameter, "M:My.Shape.Move(System.Int32@,System.Int32@)/x");
        string Y = Names.Get(IdentifierKind.Parameter, "M:My.Shape.Move(System.Int32@,System.Int32@)/y");
        string IncomingY = Names.Get(IdentifierKind.IncomingValue, "M:My.Shape.Move(System.Int32@,System.Int32@)/y");

        Assert.That(Translate(Source).DafnyFiles[0].Content, Does.Contain($"    {{\n        {Y} := {IncomingY};\n        {X} := 1;\n        {Y} := {X};\n    }}"));
    }

    [Test]
    public void TestFieldOfTypeParameterAssigned()
    {
        const string Source = "namespace My { public class Shape { int count; public void Run<T>(T x) where T : Shape { x.count = 1; } } }";

        Assert.That(Translate(Source).UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(UnsupportedCode.UnsupportedAssignmentTarget)}: The field count is assigned through a value of a type parameter type."));
    }

    private static string Parameter(string name)
        => Names.Get(IdentifierKind.Parameter, $"{RunId}/{name}");

    private static string Local(string name)
        => Names.Get(IdentifierKind.Variable, $"{RunId}/{name}");

    private static string Lines(params IEnumerable<string> lines)
        => string.Concat(lines.Select(p => $"        {p}\n"));

    // The parentheses and the null-forgiving operator don't change the translation.
    [TestCase("public class Shape(int size) { public int Size { get; } = (size + 1); }", "(size + 1)", "size + 1")]
    [TestCase("public class Shape(string? name) { public string Name { get; } = (name ?? \"a\")!; }", "(name ?? \"a\")!", "name ?? \"a\"")]
    [TestCase("public class Shape { public int Size { get; } public Shape(int size) { Size = (size + 1); } }", "(size + 1)", "size + 1")]
    [TestCase("public static class Shape { /// <nothrow/>\npublic static int Next(int x) => (x + 1); }", "(x + 1)", "x + 1")]
    [TestCase("public class Shape { private int size; /// <nothrow/>\npublic int Size { get { return (size); } } }", "(size)", "size")]
    [TestCase("public static class Shape { public static readonly int Limit = (Next(1)); /// <nothrow/>\npublic static int Next(int x) => x + 1; }", "(Next(1))", "Next(1)")]
    [TestCase("public class Shape { public string Name { get; init => field = (value ?? throw new System.ArgumentNullException(nameof(value))); } = string.Empty; }", "(value ?? throw new System.ArgumentNullException(nameof(value)))", "value ?? throw new System.ArgumentNullException(nameof(value))")]
    public void TestParentheses(string type, string parenthesized, string plain)
        => Assert.That(TranslateType(type), Is.EqualTo(TranslateType(type.Replace(parenthesized, plain, StringComparison.Ordinal))));

    private static string TranslateType(string type)
    {
        TranslationResult Result = Translate($"#nullable enable\nnamespace My {{ {type.Replace("///", "\n///", StringComparison.Ordinal)} }}");

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        return Result.DafnyFiles[0].Content;
    }

    // The statements of the body of Run, without the braces of the body.
    private static string TranslateRun(string returnType, string body)
    {
        TranslationResult Result = TranslateResult(returnType, body);

        if (Result.Status != TranslationStatus.Success)
            throw new AssertionException(Result.UnsupportedFeature.Message);

        string Content = Result.DafnyFiles[0].Content;
        const string Header = $"{Frame}\n    {{\n";
        string Run = Names.Get(IdentifierKind.Method, "Run(System.Int32,System.UInt32)");
        int Start = Content.IndexOf(Header, Content.IndexOf($"method {Run}(", StringComparison.Ordinal), StringComparison.Ordinal) + Header.Length;
        int End = Content.IndexOf("\n    }\n", Start - 1, StringComparison.Ordinal) + 1;

        return Content[Start..End];
    }

    private static TranslationResult TranslateResult(string returnType, string body)
        => Translate($$"""
            #nullable enable
            namespace My
            {
                public enum Color { Red }
                public class Shape
                {
                    private int count;
                    private byte small;
                    private long wide;
                    private char letter;
                    private Shape? next;
                    private Color color;
                    private static int total;

                    /// <nothrow/>
                    public int Value { get; set; }

                    /// <nothrow/>
                    public int Get() { ; return 0; }

                    public {{returnType}} Run(int a, uint b)
                    {
                        {{body}}
                    }
                }
            }
            """);

    private static TranslationResult Translate(string source, params IEnumerable<string> typeNames)
    {
        Compilation Compilation = Sample.CreateCompilation(source: source);
        List<string> Names = [.. typeNames];

        if (Names.Count == 0)
            Names.Add("My.Shape");

        ISymbol[] Symbols = [.. Names.Select(p => Compilation.GetTypeByMetadataName(p) ?? throw new AssertionException($"No type {p}."))];

        return new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, Symbols);
    }
}
