namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// These tests translate lambdas and method groups converted to action types into closures, and verify them with Dafny.
[TestFixture]
[Category("Features")]
internal class ClosureEndToEndTest
{
    [Test]
    public void TestActionModifiesLocalAndField()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;

            public class Counter
            {
                public int Count;

                /// <nothrow/>
                public void Run(Action<int> callback)
                {
                    int Total = 0;
                    Action Increment = () =>
                    {
                        if (Total < 1000)
                            Total++;

                        if (Count >= 0 && Count < 1000)
                            Count = Count + 1;
                    };

                    Increment();
                    Increment.Invoke();
                    callback(Total);

                    if (Total >= 0 && Total < 1000)
                        Total = Total + 1;
                }

                /// <nothrow/>
                public void Reset()
                {
                    Count = 0;
                }

                /// <nothrow/>
                public static void Log(string message)
                {
                }

                /// <nothrow/>
                public Action Prepare(string text)
                {
                    Action First = Reset;
                    Action<string> Second = Log;
                    Second(text);
                    return First;
                }

                /// <nothrow/>
                public void Notify(Action? done)
                {
                    done?.Invoke();

                    if (done != null)
                        done();
                }
            }
            """;

        AssertVerifies(Source, "Counter");
    }

    [Test]
    public void TestCallsForgetState()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;

            public class Counter
            {
                public int Count;

                // The invocation of an action can change any field: Count is unknown after it.
                /// <nothrow/>
                /// <postcondition condition="result == 0"/>
                public int Run(Action action)
                {
                    Count = 0;
                    action();
                    return Count;
                }
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];
        TranslationResult Result = EndToEnd.Translate(EndToEnd.CreateNetCompilation("Counter", Trees), Trees);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), $"{Result.UnsupportedFeature.Message} {Result.UnsupportedFeature.Location.GetLineSpan()}");

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.Not.Zero);
        Assert.That(Output, Does.Contain("a postcondition could not be proved"));
    }

    [Test]
    public void TestGenericClosure()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;
            using System.Collections.Generic;

            public class Store<T>
            {
                private readonly List<T> Items = new();

                /// <nothrow/>
                public Action<T> CreateAdder(T first)
                {
                    Items.Add(first);
                    return item => Items.Add(item);
                }
            }
            """;

        AssertVerifies(Source, "Store");
    }

    [Test]
    public void TestDelegatesWithResult()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;
            using System.Collections.Generic;

            public delegate int Transform(int value);

            public delegate T Pick<T>(T first, T second);

            public class Patterns
            {
                // The case of AdptCore: a method group converted to Comparison<string>, given to List<T>.Sort.
                /// <nothrow/>
                /// <postcondition condition="result"/>
                public bool Sorted(List<string> names)
                {
                    int Count = names.Count;
                    names.Sort(Compare);
                    return names.Count == Count;
                }

                /// <nothrow/>
                public int Compare(string x, string y)
                    => x.Length < y.Length ? -1 : x.Length > y.Length ? 1 : 0;

                // Predicate<T> and Comparison<T> from lambdas, with an expression body and a block body.
                /// <nothrow/>
                public static bool Test(int value)
                {
                    Predicate<int> IsPositive = x => x > 0;
                    Comparison<int> Order = (x, y) =>
                    {
                        if (x < y)
                            return -1;

                        return x == y ? 0 : 1;
                    };

                    return IsPositive(value) && Order(value, 3) == 0;
                }

                // Delegate types declared in the compilation, with a capture and a generic method group.
                /// <nothrow/>
                public static int Apply(int offset, int value)
                {
                    Transform Shift = x => x > -1000 && x < 1000 && offset > -1000 && offset < 1000 ? x + offset : 0;
                    Pick<string> Longest = First;
                    return Shift(value) == 0 || Longest("a", "bc").Length == 1 ? 1 : 0;
                }

                /// <nothrow/>
                public static string First(string first, string second)
                    => first;
            }
            """;

        AssertVerifies(Source, "Patterns");
    }

    private static void AssertVerifies(string source, string assemblyName)
    {
        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(source)];
        CSharpCompilation Compilation = EndToEnd.CreateNetCompilation(assemblyName, Trees);
        Diagnostic[] ErrorList = [.. Compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error)];

        Assert.That(ErrorList, Is.Empty, "The program compiles.");

        TranslationResult Result = EndToEnd.Translate(Compilation, Trees);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), $"{Result.UnsupportedFeature.Message} {Result.UnsupportedFeature.Location.GetLineSpan()}");

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }
}
