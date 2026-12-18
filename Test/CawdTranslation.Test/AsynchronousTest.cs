namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class AsynchronousTest
{
    private const string RunId = "M:My.Shape.Run";
    private const string Frame = "modifies (iset o: object {:nowarn} | true)";

    [Test]
    public void TestAsyncMethods()
    {
        string Content = TranslateRun("return await NextAsync();");
        string Next = Names.Get(IdentifierKind.Method, "NextAsync");
        string Fail = Names.Get(IdentifierKind.Method, "FailAsync");
        string Nothing = Names.Get(IdentifierKind.Method, "NothingAsync");
        string Forward = Names.Get(IdentifierKind.Method, "ForwardAsync");
        string Constant = Names.Get(IdentifierKind.Method, "ConstantAsync");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain($"method {Next}() returns (result: int32)\n        {Frame}\n    {{\n        Interleave();\n        result := 1;\n        return;\n    }}"));
        Assert.That(Content, Does.Contain($"method {Fail}() returns (result: Outcome<int32>)\n        {Frame}\n    {{\n        Interleave();\n"));
        Assert.That(Content, Does.Contain($"method {Nothing}()\n        {Frame}\n    {{\n        return;\n    }}"));
        Assert.That(Content, Does.Contain($"method {Forward}() returns (result: int32)\n        {Frame}\n    {{\n        result := {Next}();\n        return;\n    }}"));
        Assert.That(Content, Does.Contain($"method {Constant}() returns (result: int32)\n        {Frame}\n    {{\n        result := 3;\n        return;\n    }}"));
    }

    // A task of a result type returned as a task without result type: the result is evaluated, and not used.
    [Test]
    public void TestResultTaskReturnedAsTask()
    {
        string Content = Translate(Source("return 0;", "/** <nothrow/> */ public Task ForgetAsync() => NextAsync();")).DafnyFiles[0].Content;
        string Next = Names.Get(IdentifierKind.Method, "NextAsync");
        string Forget = Names.Get(IdentifierKind.Method, "ForgetAsync");

        Assert.That(Content, Does.Contain($"method {Forget}()\n        {Frame}\n    {{\n        var _ := {Next}();\n        return;\n    }}"));
    }

    [Test]
    public void TestTaskVariables()
    {
        const string Body = """
            Task<int> First = NextAsync();
            Task<int> Second = FailAsync();
            Task Third = NothingAsync();
            int a = await First;
            int b = await Second.ConfigureAwait(false);
            await Third;
            await Task.Delay(1);
            return await NextAsync() + a + b;
            """;

        string Next = Names.Get(IdentifierKind.Method, "NextAsync");
        string Fail = Names.Get(IdentifierKind.Method, "FailAsync");
        string Nothing = Names.Get(IdentifierKind.Method, "NothingAsync");
        string First = Local("First");
        string Second = Local("Second");
        string A = Local("a");
        string B = Local("b");

        Assert.That(GetRunBody(TranslateRun(Body)), Is.EqualTo(Lines(
            $"var {First}: int32 := {Next}();",
            "Interleave();",
            $"var {Second}: Outcome<int32> := {Fail}();",
            "Interleave();",
            $"{Nothing}();",
            "Interleave();",
            "Interleave();",
            $"var {A}: int32 := {First};",
            "Interleave();",
            $"if {Second}.Thrown?",
            "{",
            $"    return Thrown({Second}.exception);",
            "}",
            $"var {B}: int32 := {Second}.value;",
            "Interleave();",
            "Interleave();",
            $"var h_1: int32 := {Next}();",
            $"result := Normal(((h_1 + {A}) + {B}));",
            "return;")));
    }

    [Test]
    public void TestWhenAll()
    {
        const string Body = """
            Task<int> First = FailAsync();
            await Task.WhenAll(First, NothingAsync());
            return 0;
            """;

        string Fail = Names.Get(IdentifierKind.Method, "FailAsync");
        string Nothing = Names.Get(IdentifierKind.Method, "NothingAsync");
        string First = Local("First");

        Assert.That(GetRunBody(TranslateRun(Body)), Is.EqualTo(Lines(
            $"var {First}: Outcome<int32> := {Fail}();",
            "Interleave();",
            $"{Nothing}();",
            "Interleave();",
            "Interleave();",
            $"if {First}.Thrown?",
            "{",
            $"    return Thrown({First}.exception);",
            "}",
            "Interleave();",
            "result := Normal(0);",
            "return;")));
    }

    [TestCase("public async void M() { }", UnsupportedCode.AsynchronousCode, "The async method My.Shape.M() returns void.")]
    [TestCase("public void M(Task t) { }", UnsupportedCode.AsynchronousCode, "The task type System.Threading.Tasks.Task is only supported as the return type of a method, or as the type of a task variable.")]
    [TestCase("public Task? Field;", UnsupportedCode.AsynchronousCode, "The task type System.Threading.Tasks.Task? is only supported as the return type of a method, or as the type of a task variable.")]
    [TestCase("/** <nothrow/> */ public void M() { NothingAsync(); }", UnsupportedCode.AsynchronousCode, "The task of NothingAsync() is not awaited, returned or stored in a task variable.")]
    [TestCase("/** <nothrow/> */ public int M() => NextAsync().Result;", UnsupportedCode.AsynchronousCode, "The member System.Threading.Tasks.Task<int>.Result of a task type is not supported here.")]
    [TestCase("/** <nothrow/> */ public void M() { NothingAsync().Wait(); }", UnsupportedCode.AsynchronousCode, "The member System.Threading.Tasks.Task.Wait() of a task type is not supported here.")]
    [TestCase("/** <nothrow/> */ public async Task M() { Task t = Task.CompletedTask; await t; }", UnsupportedCode.AsynchronousCode, "The task variable t is not initialized with the call of a method that returns a task.")]
    [TestCase("/** <nothrow/> */ public async Task M() { Task t = NothingAsync(); Task u = NothingAsync(); u = t; await u; }", UnsupportedCode.AsynchronousCode, "The expression u is not a supported task expression.")]
    [TestCase("/** <nothrow/> */ public async Task<int[]> M() => await Task.WhenAll(NextAsync());", UnsupportedCode.AsynchronousCode, "The await of Task.WhenAll(NextAsync()) is not an expression statement.")]
    [TestCase("/** <nothrow/> */ public async Task M() { await Task.WhenAll(new[] { NothingAsync() }); }", UnsupportedCode.AsynchronousCode, "The expression new[] { NothingAsync() } is not a supported task expression.")]
    [TestCase("/** <nothrow/> */ public async Task M() { await Task.Delay(Count()); }", UnsupportedCode.AsynchronousCode, "An argument of Task.Delay(Count()) contains a call, a creation or a pattern variable.")]
    [TestCase("/** <nothrow/> */ public async Task M() { await Task.Run(() => 1); }", UnsupportedCode.AsynchronousCode, "The expression Task.Run(() => 1) is not a supported task expression.")]
    [TestCase("/** <nothrow/> */ public int M() { System.Func<Task<int>> f = async () => 1; return 0; }", UnsupportedCode.AsynchronousCode, "An async lambda is not supported.")]
    [TestCase("/** <nothrow/> */ public async Task M(Shape s) { await using (s) { } }", UnsupportedCode.UnsupportedResource, "The resource of type My.Shape is not a class or an interface that implements System.IAsyncDisposable.")]
    public void TestUnsupported(string member, UnsupportedCode code, string detail)
        => Assert.That(Translate(Source("return 0;", member)).UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(code)}: {detail}"));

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

    private static string Source(string body, string member = "")
        => $$"""
            #nullable enable
            namespace My
            {
                using System.Threading.Tasks;

                public class Shape
                {
                    /// <nothrow/>
                    public async Task<int> NextAsync() { await Task.Yield(); return 1; }

                    public async Task<int> FailAsync() { await Task.Yield(); throw new System.InvalidOperationException(); }

                    /// <nothrow/>
                    public Task NothingAsync() => Task.CompletedTask;

                    /// <nothrow/>
                    public Task<int> ForwardAsync() => NextAsync();

                    /// <nothrow/>
                    public Task<int> ConstantAsync() => Task.FromResult(3);

                    /// <nothrow/>
                    public int Count() { ; return 1; }

                    public async Task<int> Run()
                    {
                        {{body}}
                    }

                    {{member}}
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
