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

    // The types that only the tests of the translation use.
    private const string CheckTypes = """
        public sealed class Options
        {
            public TimeSpan Timeout { get; set; }
        }

        public class Checker
        {
            public readonly TimeSpan Timeout;

            /// <nothrow/>
            public virtual bool IsPast(Stopwatch watch, TimeSpan limit) => watch.Elapsed > limit;
        }

        public static class Tools
        {
            public static readonly TimeSpan Fixed = TimeSpan.FromSeconds(4);
            public static readonly Stopwatch Watch = Stopwatch.StartNew();
            private static TimeSpan Mutable;

            /// <nothrow/>
            public static bool IsPast(TimeSpan time, TimeSpan limit) => time > limit;

            /// <nothrow/>
            public static bool IsPastFixed(Stopwatch watch) => watch.Elapsed > Fixed;

            /// <nothrow/>
            public static bool IsPastMutable(Stopwatch watch) => watch.Elapsed > Mutable;

            /// <nothrow/>
            public static bool IsPastSum(Stopwatch watch, TimeSpan limit) => watch.Elapsed > limit + Fixed;

            /// <nothrow/>
            public static bool IsPastShared(TimeSpan limit) => Watch.Elapsed > limit;

            /// <nothrow/>
            public static bool IsPastBoth(Stopwatch watch, Stopwatch other) => watch.Elapsed > other.Elapsed;

            /// <nothrow/>
            public static bool IsKnown(Stopwatch watch) => true;

            /// <nothrow/>
            public static bool IsWithin(Stopwatch watch, TimeSpan maxWait) => !(watch.Elapsed >= maxWait);

            /// <nothrow/>
            public static bool IsPastSlowly(Stopwatch watch, TimeSpan limit)
            {
                bool Result = watch.Elapsed > limit;

                return Result;
            }

            /// <precondition cref="ArgumentNullException" condition="watch is not null">The stopwatch is null.</precondition>
            public static bool IsPastGuarded(Stopwatch watch, TimeSpan limit)
            {
                ArgumentNullException.ThrowIfNull(watch);

                return watch.Elapsed > limit;
            }

            /// <nothrow/>
            public static void SetMutable(TimeSpan value) => Mutable = value;
        }

        """;

    [Test]
    [Category("Features")]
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
    [Category("Features")]
    public void TestNotProved(string statements, string error)
    {
        int ExitCode = EndToEnd.Verify(TranslateLoop(statements, types: string.Empty), out string Output);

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
    [TestCase("while (true) { if (Watch.ElapsedMilliseconds >= 5) break; }", TestName = "Another property of the stopwatch is compared.")]
    [TestCase("while (true) { if (Watch.Elapsed == Limit) break; }", TestName = "The time is compared for equality.")]
    [TestCase("while (true) { if (maxWait > Limit) break; }", TestName = "No stopwatch is compared.")]
    [TestCase("while (true) { if (Watch.Elapsed > Optional) break; }", TestName = "The limit can be null.")]
    [TestCase("while (true) { if (Tools.IsPast(Limit, maxWait)) break; }", TestName = "The method compares two limits.")]
    [TestCase("while (true) { if (Tools.IsPastMutable(Watch)) break; }", TestName = "The method has a limit that can change.")]
    [TestCase("while (true) { if (Tools.IsPastSum(Watch, Limit)) break; }", TestName = "The method computes its limit from a parameter.")]
    [TestCase("while (true) { if (Tools.IsPastShared(Limit)) break; }", TestName = "The method has its own stopwatch.")]
    [TestCase("while (true) { if (Tools.IsKnown(Watch)) break; }", TestName = "The method compares nothing.")]
    [TestCase("while (true) { if (Tools.IsPastSlowly(Watch, Limit)) break; }", TestName = "The method has several statements.")]
    [TestCase("while (true) { if (Tools.IsPastGuarded(Watch, Limit)) break; }", TestName = "The method has a guard.")]
    [TestCase("while (true) { if (new Checker().IsPast(Watch, Limit)) break; }", TestName = "The method can be overridden.")]
    [TestCase("while (true) { if (Tools.IsPastBoth(Watch, Other)) break; }", TestName = "The method compares two stopwatches.")]
    [TestCase("while (true) { if (Tools.Watch.IsTimedOut(Limit)) break; }", TestName = "The stopwatch is a field.")]
    [TestCase("Stopwatch Late; Late = Stopwatch.StartNew(); while (true) { if (Late.IsTimedOut(Limit)) break; }", TestName = "The stopwatch is declared without a value.")]
    [TestCase("Stopwatch Same = Watch; while (true) { if (Same.IsTimedOut(Limit)) break; }", TestName = "The stopwatch is that of another variable.")]
    [TestCase("while (true) { if (Watch.IsTimedOut(Limit)) break; Watch.Stop(); }", TestName = "The stopwatch is stopped.")]
    [TestCase("Action Wait = () => { while (true) { if (Watch.IsTimedOut(Limit)) break; } };", TestName = "The loop is in a lambda, and the stopwatch is not.")]
    [TestCase("Action Wait = () => { Stopwatch Inner = Stopwatch.StartNew(); while (true) { if (Inner.IsTimedOut(maxWait)) break; } };", TestName = "The loop is in a lambda, and the limit is not.")]
    [TestCase("while (true) { if (Watch.IsTimedOut(Limits[0])) break; }", TestName = "The limit is an element of an array.")]
    [TestCase("while (true) { if (Watch.IsTimedOut(new Options().Timeout)) break; }", TestName = "The limit is a property of an object.")]
    [TestCase("while (true) { if (Watch.IsTimedOut(new Checker().Timeout)) break; }", TestName = "The limit is a field of another object.")]
    [TestCase("while (true) { if (Watch.IsTimedOut(Mutable + Limit)) break; }", TestName = "The limit is computed from a field that can change.")]
    [TestCase("while (true) { if (Watch.IsTimedOut(TimeSpan.FromSeconds(Mutable.Seconds))) break; }", TestName = "The limit is converted from a field that can change.")]
    [TestCase("while (true) { if (Watch.IsTimedOut(maxWait == Limit ? maxWait : Limit)) break; }", TestName = "The limit is a conditional expression.")]
    [TestCase("while (!(Watch.IsTimedOut(Limit) && maxWait == Limit)) { }", TestName = "The negated condition of the loop skips the check.")]
    public void TestNotApplied(string statements)
    {
        TranslationResult Result = TranslateLoop(statements, CheckTypes);
        string Content = GetContent(Result);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain("while "));
        Assert.That(Content, Does.Not.Contain("lc_"));
        Assert.That(Content, Does.Not.Contain("assume"));
    }

    // The rule applies to a loop with other forms of the limit and of the check.
    [TestCase("while (true) { if (Watch.IsTimedOut(Limit + Limit)) break; }", TestName = "The limit is a sum.")]
    [TestCase("while (true) { if (Watch.IsTimedOut(-Limit)) break; }", TestName = "The limit is negated.")]
    [TestCase("while (true) { if (Watch.IsTimedOut(Limit.Negate())) break; }", TestName = "The limit is the result of a function.")]
    [TestCase("while (true) { if (Watch.IsTimedOut(TimeSpan.FromSeconds(Limit.Seconds))) break; }", TestName = "The limit is computed from a property.")]
    [TestCase("while (true) { if (Watch.IsTimedOut(default)) break; }", TestName = "The limit is a default value.")]
    [TestCase("while (true) { if (Watch.IsTimedOut(Tools.Fixed)) break; }", TestName = "The limit is a readonly field.")]
    [TestCase("while (true) { if (Watch.IsTimedOut(Limit) || Watch.IsTimedOut(Limit)) break; }", TestName = "The check is the first operand.")]
    [TestCase("while (true) { if (!Watch.IsTimedOut(Limit) && maxWait == Limit) { } else break; }", TestName = "The check is negated.")]
    [TestCase("while (!!(maxWait == Limit) && !Watch.IsTimedOut(Limit)) { }", TestName = "The condition has other operands.")]
    [TestCase("while (true) { int i = 0; while (i < 2) { i++; continue; } if (Watch.IsTimedOut(Limit)) break; }", TestName = "A nested loop has a continue statement.")]
    [TestCase("while (Limit > Watch.Elapsed) { }", TestName = "The time is the right operand.")]
    [TestCase("while (true) { if (Watch.Elapsed >= Limit) break; }", TestName = "The time is the left operand.")]
    [TestCase("while (true) { if (Tools.IsPastFixed(Watch)) break; }", TestName = "The method has a readonly limit.")]
    [TestCase("while (true) { if (!Tools.IsWithin(maxWait: Limit, watch: Watch)) break; }", TestName = "The arguments of the method are named.")]
    public void TestApplied(string statements)
    {
        string Content = GetContent(TranslateLoop(statements, CheckTypes));

        Assert.That(Content, Does.Contain("ghost var lc_1: nat := *;"));
    }

    // The loop is in a member of a class that has the limit.
    [TestCase("public sealed class Poller(TimeSpan timeout) { private readonly TimeSpan Timeout = timeout; /// <nothrow/>\npublic void Wait() { WAIT } }", true, TestName = "The limit is a readonly field of this.")]
    [TestCase("public sealed class Poller { private readonly TimeSpan Timeout; /// <nothrow/>\npublic Poller(TimeSpan timeout) { Timeout = timeout; WAIT } }", false, TestName = "The limit is a readonly field that the constructor assigns.")]
    [TestCase("public sealed class Poller { private TimeSpan Timeout; /// <nothrow/>\npublic void Wait() { WAIT } /// <nothrow/>\npublic void Set(TimeSpan timeout) => Timeout = timeout; }", false, TestName = "The limit is a field of this that can change.")]
    [TestCase("public sealed class Poller(TimeSpan Timeout) { /// <nothrow/>\npublic void Wait() { WAIT } }", false, TestName = "The limit is a parameter of a primary constructor.")]
    [TestCase("public static class Poller { extension(TimeSpan Timeout) { /// <nothrow/>\npublic void Wait() { WAIT } } }", true, TestName = "The limit is the receiver of an extension block.")]
    [TestCase("public static class Poller { /// <nothrow/>\npublic static void Wait(ref TimeSpan Timeout) { WAIT } }", false, TestName = "The limit is a parameter passed by reference.")]
    public void TestLimitOfMember(string type, bool isApplied)
    {
        string Type = type.Replace("WAIT", "Stopwatch Watch = Stopwatch.StartNew(); while (true) { if (Watch.IsTimedOut(Timeout)) break; }", StringComparison.Ordinal).Replace("/// <nothrow/>", "\n/// <nothrow/>", StringComparison.Ordinal);
        TranslationResult Result = Translate(Header + Type, "SampleTimeLimitMember");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        Assert.That(GetContent(Result).Contains("ghost var lc_1: nat := *;", StringComparison.Ordinal), Is.EqualTo(isApplied));
    }

    [Test]
    public void TestTranslation()
    {
        string Content = GetContent(TranslateLoop("while (!Watch.IsTimedOut(Limit)) { } while (true) { if (Watch.IsTimedOut(Limit)) break; }", types: string.Empty));

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain("ghost var lc_1: nat := *;"));
        Assert.That(Content, Does.Contain("then lc_1 + 1 else 0"));
        Assert.That(Content, Does.Contain("assume {:axiom} lc_1 > 0;"));
        Assert.That(Content, Does.Contain("lc_1 := lc_1 - 1;"));
        Assert.That(Content, Does.Contain("ghost var lc_2: nat := *;"));
        Assert.That(Content, Does.Contain("decreases lc_2"));
    }

    private static string GetContent(TranslationResult result)
        => string.Concat(result.DafnyFiles.Select(p => p.Content));

    private static TranslationResult TranslateLoop(string statements, string types)
    {
        TranslationResult Result = Translate($$"""
            {{Header}}
            {{types}}
            public static class Program
            {
                private static TimeSpan Mutable;

                /// <nothrow/>
                public static void Run(TimeSpan maxWait)
                {
                    TimeSpan Limit = TimeSpan.FromSeconds(2);
                    TimeSpan? Optional = null;
                    TimeSpan[] Limits = [Limit];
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
