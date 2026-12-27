namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using NUnit.Framework;

// These tests verify with Dafny the clauses that the contract catalog gives to the declarations of members without source. The catalog has an assembly made for
// tests, with the following conditions:
// - Throwing.Run(int): the precondition value > 0, and an exception.
// - Completed.Run(string): the precondition value is not null, and the postcondition result >= 0, and an exception.
// - Completing.ReplacePreconditions(string): the contract of Completed.Run, with the precondition value.Length > 0.
// - Completing.AddPostcondition(string): the contract of Completed.Run, with the postcondition result < 100.
[TestFixture]
[Category("Contracts")]
internal class CatalogContractEndToEndTest
{
    private const string FakeAssemblyName = "fake0123456789";

    private const string PreconditionError = "a precondition for this call could not be proved";
    private const string PostconditionError = "a postcondition could not be proved on this return path";

    private const string FakeDeclarations = """
        public class Throwing { public void Run(int value) { } }
        public class Completed { public int Run(string value) => 0; public int Value { get; set; } }
        public class Completing { public int ReplacePreconditions(string value) => 0; public int AddPostcondition(string value) => 0; }
        """;

    [TestCase("string s = System.Diagnostics.Stopwatch.StartNew().ToString(); return s.Length;", TestName = "The result of an override that is not null")]
    [TestCase("string s = new System.InvalidOperationException().ToString(); return s.Length;", TestName = "The result of an override of the framework that is not null")]
    [TestCase("System.Diagnostics.Stopwatch w = System.Diagnostics.Stopwatch.StartNew(); System.TimeSpan t = w.Elapsed; return t >= System.TimeSpan.Zero ? 0 : -1;", TestName = "The elapsed time")]
    [TestCase("System.Threading.Thread.Sleep(0); System.Threading.Thread.Sleep(System.Threading.Timeout.Infinite); return 0;", TestName = "A pause in milliseconds")]
    [TestCase("System.Threading.Thread.Sleep(System.TimeSpan.Zero); System.Threading.Thread.Sleep(System.TimeSpan.FromSeconds(1)); return 0;", TestName = "A pause with a duration")]
    [TestCase("System.Threading.Thread.Sleep(System.Threading.Timeout.InfiniteTimeSpan); return 0;", TestName = "An infinite pause with a duration")]
    [TestCase("return System.TimeSpan.Zero.Ticks == 0 && System.Threading.Timeout.InfiniteTimeSpan.Ticks == -10000 ? 0 : -1;", TestName = "The static readonly fields of durations")]
    [TestCase("return System.TimeSpan.Zero.TotalMilliseconds == 0 ? 0 : -1;", TestName = "The milliseconds of a duration")]
    [TestCase("System.TimeSpan t = System.TimeSpan.FromSeconds(1); return t.TotalMilliseconds <= int.MaxValue ? 0 : -1;", TestName = "The limit of the milliseconds of a duration")]
    public void TestRuntimeVerified(string body)
        => AssertVerified(body, []);

    [TestCase("System.Threading.Thread.Sleep(-2); return 0;", PreconditionError, TestName = "A pause with a negative number of milliseconds")]
    [TestCase("System.Threading.Thread.Sleep(System.TimeSpan.FromSeconds(-1)); return 0;", PreconditionError, TestName = "A pause with a negative duration")]
    [TestCase("System.Threading.Thread.Sleep(System.TimeSpan.FromSeconds(3000000)); return 0;", PreconditionError, TestName = "A pause with a duration that is too long")]
    public void TestRuntimeNotVerified(string body, string expected)
        => AssertNotVerified(body, expected, []);

    [TestCase("await System.Threading.Tasks.Task.Delay(1);", TestName = "A delay in milliseconds")]
    [TestCase("await System.Threading.Tasks.Task.Delay(-1, token).ConfigureAwait(false);", TestName = "An infinite delay with a cancellation token")]
    [TestCase("await System.Threading.Tasks.Task.Delay(System.TimeSpan.FromSeconds(3000000));", TestName = "A delay longer than the maximum of Sleep")]
    [TestCase("if (count >= 0) await System.Threading.Tasks.Task.Delay(count, token);", TestName = "A delay in milliseconds that is tested")]
    public void TestDelayVerified(string statement)
    {
        int ExitCode = VerifyDelay(statement, out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }

    [TestCase("await System.Threading.Tasks.Task.Delay(-2);", TestName = "A delay with a negative number of milliseconds")]
    [TestCase("await System.Threading.Tasks.Task.Delay(count).ConfigureAwait(false);", TestName = "A delay in milliseconds that is not tested")]
    [TestCase("await System.Threading.Tasks.Task.Delay(System.TimeSpan.FromSeconds(-1), token);", TestName = "A delay with a negative duration")]
    public void TestDelayNotVerified(string statement)
    {
        int ExitCode = VerifyDelay(statement, out string Output);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.Not.Zero);
        Assert.That(Output, Does.Contain("assertion might not hold"));
    }

    // An override whose result is not null while that of the method that it overrides can be, an override of this override, and an implementation.
    [TestCase("public class Target { public override string ToString() => string.Empty; }", "ToString()")]
    [TestCase("public class First { public override string ToString() => string.Empty; } public class Target : First { public override string ToString() => string.Empty; }", "ToString()")]
    [TestCase("public interface IRead { string? Read(); } public class Target : IRead { public virtual string Read() => string.Empty; }", "Read()")]
    [TestCase("public interface IRead { string? Name { get; } } public class Target : IRead { public string Name => string.Empty; }", "Name")]
    public void TestSourceOverride(string declarations, string member)
    {
        string Source = $$"""
            #nullable enable
            namespace Sample
            {
                {{declarations}}
                public static class User
                {
                    public static int Use(Target target) { string s = target.{{member}}; return s.Length; }
                }
            }
            """;

        int ExitCode = VerifySource(Source, [], out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }

    [TestCase("new Throwing().Run(1); return 0;", TestName = "A precondition that is met")]
    [TestCase("return new Completed().Run(string.Empty);", TestName = "A postcondition")]
    [TestCase("return new Completing().ReplacePreconditions(\"a\");", TestName = "An inherited postcondition, and a replaced precondition that is met")]
    [TestCase("int n = new Completing().AddPostcondition(\"a\"); return 100 - n;", TestName = "An inherited postcondition and an added one")]
    [TestCase("new Completed().Value = 0; return 0;", TestName = "A precondition of an accessor that is met")]
    public void TestFakeVerified(string body)
        => AssertVerified(body, [CreateFakeReference()]);

    [TestCase("new Throwing().Run(0); return 0;", PreconditionError, TestName = "A precondition that is not met")]
    [TestCase("try { new Throwing().Run(0); } catch (System.ArgumentException) { } return 0;", PreconditionError, TestName = "A precondition that is not met, whose exception is caught")]
    [TestCase("return new Completing().ReplacePreconditions(string.Empty);", PreconditionError, TestName = "A replaced precondition that is not met")]
    [TestCase("return new Completed().Run(string.Empty) - 1;", PostconditionError, TestName = "A result that the postcondition doesn't guarantee")]
    [TestCase("new Completed().Value = -1; return 0;", PreconditionError, TestName = "A precondition of an accessor that is not met")]
    public void TestFakeNotVerified(string body, string expected)
        => AssertNotVerified(body, expected, [CreateFakeReference()]);

    private static void AssertNotVerified(string body, string expected, ImmutableArray<MetadataReference> references)
    {
        int ExitCode = Verify(body, references, out string Output);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.Not.Zero);
        Assert.That(Output, Does.Contain(expected));
        Assert.That(Output, Does.Contain(" 1 error"));
    }

    private static void AssertVerified(string body, ImmutableArray<MetadataReference> references)
    {
        int ExitCode = Verify(body, references, out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }

    private static int Verify(string body, ImmutableArray<MetadataReference> references, out string output)
    {
        string Source = $$"""
            #nullable enable
            {{(references.IsEmpty ? string.Empty : "using Fake0123456789;")}}
            namespace Sample
            {
                public static class User
                {
                    /// <postcondition condition="result >= 0"/>
                    public static int Use() { {{body}} }
                }
            }
            """;

        return VerifySource(Source, references, out output);
    }

    private static int VerifyDelay(string statement, out string output)
    {
        string Source = $$"""
            #nullable enable
            namespace Sample
            {
                public static class User
                {
                    public static async System.Threading.Tasks.Task Use(int count, System.Threading.CancellationToken token) { {{statement}} }
                }
            }
            """;

        return VerifySource(Source, [], out output);
    }

    private static int VerifySource(string source, ImmutableArray<MetadataReference> references, out string output)
    {
        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(documentationMode: DocumentationMode.Diagnose))];
        CSharpCompilation Compilation = EndToEnd.CreateNetCompilation("Sample", Trees).AddReferences(references);

        Assert.That(Compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error), Is.Empty);

        TranslationResult Result = EndToEnd.Translate(Compilation, Trees);

        Assert.That(Result.UnsupportedFeatures.Select(p => p.Message), Is.Empty);

        return EndToEnd.Verify(Result, out output);
    }

    private static PortableExecutableReference CreateFakeReference()
    {
        const string Source = $$"""
            #nullable enable
            [assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
            namespace Fake0123456789
            {
                {{FakeDeclarations}}
            }
            """;

        using MemoryStream Stream = new();
        EmitResult Result = EndToEnd.CreateNetCompilation(FakeAssemblyName, [CSharpSyntaxTree.ParseText(Source)]).Emit(Stream);

        Assert.That(Result.Diagnostics.Where(p => p.Severity == DiagnosticSeverity.Error), Is.Empty);

        return MetadataReference.CreateFromImage(Stream.ToArray());
    }
}
