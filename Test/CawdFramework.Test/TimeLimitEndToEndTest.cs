namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// These tests translate loops that end when a stopwatch reaches a time limit, and verify them with Dafny.
[TestFixture]
[Category("Features")]
internal class TimeLimitEndToEndTest
{
    private const string Header = """
        #nullable enable
        namespace Sample;

        using System;
        using System.Diagnostics;
        using System.Threading;
        using System.Threading.Tasks;

        public static class TimerExtensions
        {
            extension(Stopwatch stopwatch)
            {
                /// <precondition cref="ArgumentNullException" condition="stopwatch is not null">The stopwatch is null.</precondition>
                public bool IsTimedOut(TimeSpan timeout) => (stopwatch ?? throw new ArgumentNullException(nameof(stopwatch))).Elapsed >= timeout;
            }

            /// <nothrow/>
            public static bool IsRunningFor(this Stopwatch stopwatch, TimeSpan timeout)
            {
                return !(timeout < stopwatch.Elapsed);
            }

            /// <nothrow/>
            public static bool IsLong(Stopwatch stopwatch) => stopwatch.Elapsed > TimeSpan.FromMinutes(1);

            /// <nothrow/>
            public static void Reset(Stopwatch stopwatch) => stopwatch.Restart();
        }

        """;

    [Test]
    public void TestLoops()
    {
        const string Source = Header + """
            public sealed class Poller(TimeSpan timeout)
            {
                private static readonly TimeSpan Shared = TimeSpan.FromSeconds(5);
                private readonly TimeSpan Timeout = timeout;

                /// <nothrow/>
                public static bool WaitUntil(Func<bool> condition, TimeSpan maxWait)
                {
                    if (maxWait >= TimeSpan.MaxValue)
                        return false;

                    Stopwatch Watch = Stopwatch.StartNew();

                    while (!condition())
                    {
                        if (Watch.IsTimedOut(maxWait))
                            return false;

                        Thread.Sleep(1);
                    }

                    return true;
                }

                /// <precondition cref="ArgumentOutOfRangeException" condition="maxWait &lt; TimeSpan.MaxValue">The time is infinite.</precondition>
                /// <nothrow/>
                public static async Task<bool> WaitUntilAsync(Func<bool> condition, TimeSpan maxWait)
                {
                    Stopwatch Watch = Stopwatch.StartNew();

                    while (!condition())
                    {
                        if (Watch.IsTimedOut(maxWait))
                            return false;

                        await Task.Delay(1).ConfigureAwait(false);
                    }

                    return true;
                }

                /// <precondition cref="ArgumentOutOfRangeException" condition="maxWait &lt; TimeSpan.MaxValue">The time is infinite.</precondition>
                /// <nothrow/>
                public static string? Find(TimeSpan maxWait)
                {
                    Stopwatch Watch = Stopwatch.StartNew();
                    string? Found = TryFind();

                    while (Found is null && !Watch.IsTimedOut(maxWait))
                    {
                        Thread.Sleep(1);
                        Found = TryFind();
                    }

                    return Found;
                }

                /// <nothrow/>
                public static int WaitForms()
                {
                    TimeSpan Limit = TimeSpan.FromSeconds(2);
                    Stopwatch Watch = Stopwatch.StartNew();
                    int Count = 0;

                    do
                    {
                        Thread.Sleep(1);
                    }
                    while (Watch.Elapsed < Limit);

                    do
                    {
                        if (TimerExtensions.IsLong(Watch))
                            break;

                        if (Count > 10)
                            continue;

                        Count++;
                    }
                    while (TryFind() is null);

                    for (int i = 0; Watch.IsRunningFor(TimeSpan.FromSeconds(3)) && TryFind() is null; i = 1)
                        Count = i;

                    while (true)
                    {
                        if (Shared <= Watch.Elapsed || TryFind() is not null)
                            break;

                        while (true)
                        {
                            if (Watch.Elapsed > Limit + Shared)
                                return Count;

                            if (TryFind() is not null)
                                break;
                        }
                    }

                    return Count;
                }

                /// <nothrow/>
                public bool WaitWithField()
                {
                    if (Timeout == TimeSpan.MaxValue)
                        return false;

                    Stopwatch Watch = Stopwatch.StartNew();

                    while (!Watch.IsTimedOut(Timeout))
                        Thread.Sleep(1);

                    return true;
                }

                /// <nothrow/>
                public static string? TryFind() => null;
            }
            """;

        TranslationResult Result = Translate(Source, "SampleTimeLimit");

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }

    // The limit is reached at some time, but Dafny must not prove more than the end of the loop, nor the end of a loop that can run forever.
    [TestCase("while (true) { if (Watch.IsTimedOut(Limit)) Thread.Sleep(1); }", "decreases expression might not decrease", TestName = "The loop doesn't end at the limit.")]
    [TestCase("while (true) { if (Watch.IsTimedOut(maxWait)) break; }", "assertion might not hold", TestName = "The limit can be infinite.")]
    [TestCase("while (true) { if (Watch.IsTimedOut(TimeSpan.MaxValue)) break; }", "assertion might not hold", TestName = "The limit is infinite.")]
    [TestCase("while (!Watch.IsTimedOut(Limit)) { } if (Watch.Elapsed < Limit) { int[] Empty = []; Empty[0] = 1; }", "index out of range", TestName = "Nothing is known of the time after the loop.")]
    [TestCase("while (!Watch.IsTimedOut(Limit)) { } if (!Other.IsTimedOut(Limit)) { int[] Empty = []; Empty[0] = 1; }", "index out of range", TestName = "Nothing is known of another stopwatch.")]
    public void TestNotProved(string statements, string error)
    {
        int ExitCode = EndToEnd.Verify(TranslateLoop(statements), out string Output);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.EqualTo(4), Output);
        Assert.That(Output, Does.Contain(error));
        Assert.That(Output, Does.Contain(" verified, 1 error"));
    }

    // The conditions of the rule are not met, and the loop is translated without it.
    [TestCase("while (true) { Stopwatch Local = Stopwatch.StartNew(); if (Local.IsTimedOut(Limit)) break; }", TestName = "The stopwatch is started in the loop.")]
    [TestCase("while (true) { if (Watch.IsTimedOut(Limit)) break; Watch.Restart(); }", TestName = "The stopwatch is restarted.")]
    [TestCase("while (true) { if (Watch.IsTimedOut(Limit)) break; TimerExtensions.Reset(Watch); }", TestName = "The stopwatch is passed to a method.")]
    [TestCase("while (true) { if (Watch.IsTimedOut(Limit)) break; Watch = Stopwatch.StartNew(); }", TestName = "The stopwatch is assigned.")]
    [TestCase("Stopwatch Alias = Watch; while (true) { if (Watch.IsTimedOut(Limit)) break; Alias.Restart(); }", TestName = "The stopwatch has another name.")]
    [TestCase("Action Reset = () => Watch.Restart(); while (true) { if (Watch.IsTimedOut(Limit)) break; Reset(); }", TestName = "The stopwatch is captured.")]
    [TestCase("Stopwatch Stopped = new(); while (true) { if (Stopped.IsTimedOut(Limit)) break; }", TestName = "The stopwatch is not started.")]
    [TestCase("while (true) { if (Watch.IsTimedOut(Limit)) break; Limit = Limit == maxWait ? TimeSpan.Zero : maxWait; }", TestName = "The limit is assigned in the loop.")]
    [TestCase("int i = 0; while (true) { TimeSpan Next = TimeSpan.FromSeconds(i); if (Watch.IsTimedOut(Next)) break; i = 5; }", TestName = "The limit is declared in the loop.")]
    [TestCase("Action Grow = () => Limit = TimeSpan.FromSeconds(9); while (true) { if (Watch.IsTimedOut(Limit)) break; Grow(); }", TestName = "The limit is captured.")]
    [TestCase("while (true) { if (Watch.IsTimedOut(Mutable)) break; }", TestName = "The limit is a field that can change.")]
    [TestCase("while (true) { if (Watch.IsTimedOut(GetLimit())) break; }", TestName = "The limit is the result of a method.")]
    [TestCase("while (true) { if (maxWait == Limit) continue; if (Watch.IsTimedOut(Limit)) break; }", TestName = "A continue statement skips the check.")]
    [TestCase("while (true) { if (maxWait == Limit && Watch.IsTimedOut(Limit)) break; }", TestName = "An operator skips the check.")]
    [TestCase("while (true) { if (maxWait == Limit) { if (Watch.IsTimedOut(Limit)) break; } }", TestName = "The check is in a nested statement.")]
    [TestCase("while (maxWait == Limit || !Watch.IsTimedOut(Limit)) { }", TestName = "The condition of the loop skips the check.")]
    [TestCase("while (Watch.IsTimedOut(Limit)) { }", TestName = "The loop goes on after the limit.")]
    public void TestNotApplied(string statements)
    {
        TranslationResult Result = TranslateLoop(statements);
        string Content = string.Concat(Result.DafnyFiles.Select(p => p.Content));

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain("while "));
        Assert.That(Content, Does.Not.Contain("lc_"));
        Assert.That(Content, Does.Not.Contain("assume"));
    }

    [Test]
    public void TestTranslation()
    {
        string Content = string.Concat(TranslateLoop("while (!Watch.IsTimedOut(Limit)) { } while (true) { if (Watch.IsTimedOut(Limit)) break; }").DafnyFiles.Select(p => p.Content));

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain("ghost var lc_1: nat := *;"));
        Assert.That(Content, Does.Contain("then lc_1 + 1 else 0"));
        Assert.That(Content, Does.Contain("assume {:axiom} lc_1 > 0;"));
        Assert.That(Content, Does.Contain("lc_1 := lc_1 - 1;"));
        Assert.That(Content, Does.Contain("ghost var lc_2: nat := *;"));
        Assert.That(Content, Does.Contain("decreases lc_2"));
    }

    private static TranslationResult TranslateLoop(string statements)
    {
        TranslationResult Result = Translate($$"""
            {{Header}}
            public static class Program
            {
                private static TimeSpan Mutable;

                /// <nothrow/>
                public static void Run(TimeSpan maxWait)
                {
                    TimeSpan Limit = TimeSpan.FromSeconds(2);
                    Stopwatch Other = Stopwatch.StartNew();
                    Stopwatch Watch = Stopwatch.StartNew();

                    {{statements}}
                }

                /// <nothrow/>
                public static void SetMutable(TimeSpan value) => Mutable = value;

                /// <nothrow/>
                public static TimeSpan GetLimit() => Mutable;
            }
            """, "SampleTimeLimitLoop");

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        return Result;
    }

    private static TranslationResult Translate(string source, string assemblyName)
    {
        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(source)];
        CSharpCompilation Compilation = EndToEnd.CreateNetCompilation(assemblyName, Trees);
        Diagnostic[] ErrorList = [.. Compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error)];

        Assert.That(ErrorList, Is.Empty, "The program compiles.");

        return EndToEnd.Translate(Compilation, Trees);
    }
}
