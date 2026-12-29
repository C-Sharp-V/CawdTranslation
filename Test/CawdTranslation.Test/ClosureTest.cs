namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class ClosureTest
{
    private const string RunId = "M:My.Shape.Run";
    private const string Frame = "modifies (iset o: object {:nowarn} | true)";

    [Test]
    public void TestLambdaClosure()
    {
        const string Body = """
            int Total = 0;
            int Step = 2;
            System.Action Increment = () => { Total = Total + Step; Count = Total; };
            Increment();
            """;

        string Content = TranslateRun(Body);
        string Closure = Names.Get(IdentifierKind.Closure, $"{RunId}/=>1");
        string Action = Names.Get(IdentifierKind.Trait, TestFramework.ActionId);
        string Invoke = Names.Get(IdentifierKind.Method, "Invoke");
        string Shape = Names.Get(IdentifierKind.Trait, "T:My.Shape");
        string Count = Names.Get(IdentifierKind.Field, "F:My.Shape.Count");
        string Total = Local("Total");
        string Step = Local("Step");
        string IncrementName = Local("Increment");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(GetRunBody(Content), Is.EqualTo(Lines(
            $"var {Total}: Cell<int32> := new Cell<int32>(0);",
            $"var {Step}: int32 := 2;",
            $"var h_1: {Action} := new {Closure}({Total}, {Step}, this);",
            $"var {IncrementName}: {Action} := h_1;",
            $"{IncrementName}.{Invoke}();")));
        Assert.That(Content, Does.Contain(string.Join("\n",
            $"class {Closure} extends {Action}",
            "{",
            $"    const {Total}: Cell<int32>",
            $"    const {Step}: int32",
            $"    const Receiver: {Shape}",
            string.Empty,
            $"    constructor({Total}: Cell<int32>, {Step}: int32, Receiver: {Shape})",
            "    {",
            $"        this.{Total} := {Total};",
            $"        this.{Step} := {Step};",
            "        this.Receiver := Receiver;",
            "    }",
            string.Empty,
            $"    method {Invoke}()",
            $"        {Frame}",
            "    {",
            $"        {Total}.Value := ({Total}.Value + {Step});",
            $"        Receiver.{Count} := {Total}.Value;",
            "    }",
            "}")));
    }

    [Test]
    public void TestMethodGroupClosures()
    {
        const string Body = """
            System.Action<int> Log = Write;
            System.Action Clear = Reset;
            Log(1);
            """;

        string Content = TranslateRun(Body);
        string Static = Names.Get(IdentifierKind.Closure, $"{RunId}/=>1");
        string Instance = Names.Get(IdentifierKind.Closure, $"{RunId}/=>2");
        string Action = Names.Get(IdentifierKind.Trait, TestFramework.ActionId);
        string ActionOfT = Names.Get(IdentifierKind.Trait, TestFramework.ActionOfTId);
        string Invoke = Names.Get(IdentifierKind.Method, "Invoke");
        string InvokeOfT = Names.Get(IdentifierKind.Method, "Invoke(`0)");
        string Obj = Names.Get(IdentifierKind.Parameter, "M:System.Action`1.Invoke(`0)/obj");
        string Shape = Names.Get(IdentifierKind.Trait, "T:My.Shape");
        string Write = Names.Get(IdentifierKind.Method, "Write(System.Int32)");
        string Reset = Names.Get(IdentifierKind.Method, "Reset");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(GetRunBody(Content), Is.EqualTo(Lines(
            $"var h_1: {ActionOfT}<int32> := new {Static}();",
            $"var {Local("Log")}: {ActionOfT}<int32> := h_1;",
            $"var h_2: {Action} := new {Instance}(this);",
            $"var {Local("Clear")}: {Action} := h_2;",
            $"{Local("Log")}.{InvokeOfT}(1);")));
        Assert.That(Content, Does.Contain($"class {Static} extends {ActionOfT}<int32>\n{{\n    constructor()\n    {{\n    }}\n\n    method {InvokeOfT}({Obj}: int32)\n        {Frame}\n    {{\n        {Shape}.{Write}({Obj});\n    }}\n}}"));
        Assert.That(Content, Does.Contain($"    method {Invoke}()\n        {Frame}\n    {{\n        Receiver.{Reset}();\n    }}"));
    }

    [Test]
    public void TestDeclaredDelegate()
    {
        TranslationResult Result = Translate(Source("Transform Next = x => x + 1; int y = Next(2);"));
        string Transform = Names.Get(IdentifierKind.Trait, "T:My.Transform");
        string Invoke = Names.Get(IdentifierKind.Method, "Invoke(System.Int32)");
        string Value = Names.Get(IdentifierKind.Parameter, "M:My.Transform.Invoke(System.Int32)/value");
        string Closure = Names.Get(IdentifierKind.Closure, $"{RunId}/=>1");
        string X = Names.Get(IdentifierKind.Parameter, $"{RunId}/1/x");
        string Next = Local("Next");

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        string Content = Result.DafnyFiles[0].Content;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.DafnyFiles.Single(p => p.Name == $"{Transform}.dfy").Content, Is.EqualTo(string.Join("\n",
            $"trait {Transform} extends object",
            "{",
            $"    method {Invoke}({Value}: int32) returns (result: int32)",
            $"        {Frame}",
            "}",
            string.Empty)));
        Assert.That(GetRunBody(Content), Is.EqualTo(Lines(
            $"var h_1: {Transform} := new {Closure}();",
            $"var {Next}: {Transform} := h_1;",
            $"var {Local("y")}: int32 := {Next}.{Invoke}(2);")));
        Assert.That(Content, Does.Contain(string.Join("\n",
            $"class {Closure} extends {Transform}",
            "{",
            "    constructor()",
            "    {",
            "    }",
            string.Empty,
            $"    method {Invoke}({Value}: int32) returns (result: int32)",
            $"        {Frame}",
            "    {",
            $"        var {X}: int32 := {Value};",
            $"        result := ({X} + 1);",
            "    }",
            "}")));
    }

    [TestCase("Changer<int> c = v => { };", UnsupportedCode.UnsupportedDelegateType, "The type parameter T of the delegate type My.Changer<T> is variant.")]
    [TestCase("ByRef? r = null;", UnsupportedCode.UnsupportedDelegateType, "The delegate type My.ByRef has ref, out or in parameters, or returns by reference.")]
    [TestCase("System.Action a = () => throw new System.InvalidOperationException();", UnsupportedCode.ThrowingClosure, "The lambda () => throw new System.InvalidOperationException() is converted to System.Action, and its body can throw.")]
    [TestCase("System.Action a = Fail;", UnsupportedCode.ThrowingClosure, "The method My.Shape.Fail() is converted to System.Action, and can throw.")]
    [TestCase("System.Action<int> a = Generic<int>;", UnsupportedCode.MethodGroupConversion, "The method My.Shape.Generic<int>(int) is converted to System.Action<int>, and returns another type than the delegate, has out or ref parameters or type parameters, or is a local function, an extension member or a method of a structure.")]
    [TestCase("void Local() { } System.Action a = Local;", UnsupportedCode.MethodGroupConversion, "The method Local() is converted to System.Action, and returns another type than the delegate, has out or ref parameters or type parameters, or is a local function, an extension member or a method of a structure.")]
    [TestCase("int x; x = 1; System.Action a = () => x = 2;", UnsupportedCode.UnsupportedCapture, "The variable x is captured by a closure and assigned, and is not declared by a local declaration with an initializer.")]
    [TestCase("int x = 0; System.Action a = () => x = 2; Set(out x);", UnsupportedCode.UnsupportedCapture, "The variable x is captured by a closure and assigned, and is passed as a ref or out argument.")]
    [TestCase("int Twice(int v) => v; System.Action a = () => Count = Twice(1);", UnsupportedCode.UnsupportedCapture, "The lambda () => Count = Twice(1) is converted to System.Action, and calls the local function Twice.")]
    [TestCase("System.Action a = () => { void Inner() { } };", UnsupportedCode.UnsupportedCapture, "The lambda () => { void Inner() { } } is converted to System.Action, and declares a local function.")]
    [TestCase("System.Action a = Reset; System.Action b = Reset; bool same = a == b;", UnsupportedCode.FunctionComparison, "The operator of a == b compares two action values.")]
    public void TestUnsupported(string body, UnsupportedCode code, string detail)
        => Assert.That(Translate(Source(body)).UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(code)}: {detail}"));

    [TestCase("System.Action?", "a == null", "({a} == null)")]
    [TestCase("System.Action?", "a != null", "({a} != null)")]
    [TestCase("System.Action?", "null == a", "(null == {a})")]
    [TestCase("Transform?", "a != null", "({a} != null)")]
    public void TestNullComparison(string type, string expression, string expected)
        => Assert.That(GetRunBody(TranslateRun($"{type} a = null; bool b = {expression};")), Does.EndWith(Lines($"var {Local("b")}: bool := {expected.Replace("{a}", Local("a"), StringComparison.Ordinal)};")));

    private static string Local(string name)
        => Names.Get(IdentifierKind.Variable, $"{RunId}/{name}");

    private static string Lines(params IEnumerable<string> lines)
        => string.Concat(lines.Select(p => $"        {p}\n"));

    // The statements of the body of Run, without the braces of the body.
    private static string GetRunBody(string content)
    {
        const string Header = $"{Frame}\n    {{\n";
        string Run = Names.Get(IdentifierKind.Method, "Run");
        int Start = content.IndexOf(Header, content.IndexOf($"method {Run}(", StringComparison.Ordinal), StringComparison.Ordinal) + Header.Length;
        int End = content.IndexOf("\n    }\n", Start - 1, StringComparison.Ordinal) + 1;

        return content[Start..End];
    }

    private static string TranslateRun(string body)
    {
        TranslationResult Result = Translate(Source(body));

        return Result.Status == TranslationStatus.Success ? Result.DafnyFiles[0].Content : throw new AssertionException(Result.UnsupportedFeature.Message);
    }

    private static string Source(string body)
        => $$"""
            #nullable enable
            namespace My
            {
                public delegate int Transform(int value);

                public delegate void Changer<in T>(T value);

                public delegate void ByRef(ref int value);

                public class Shape
                {
                    public int Count;

                    /// <nothrow/>
                    public static void Write(int value) { }

                    /// <nothrow/>
                    public void Reset() { Count = 0; }

                    public void Fail() { throw new System.InvalidOperationException(); }

                    /// <nothrow/>
                    public void Generic<T>(T value) { }

                    /// <nothrow/>
                    public static void Set(out int value) { value = 0; }

                    /// <nothrow/>
                    public void Run()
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
