namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// These tests translate loops with calls of Loop.Decreases, and verify them with Dafny.
[TestFixture]
[Category("Features")]
internal class LoopTerminationEndToEndTest
{
    [Test]
    public void TestProved()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;
            using System.Diagnostics;
            using CSharpV.Contracts;

            public static class Program
            {
                /// <precondition cref="ArgumentException" condition="first.Length &lt;= 1000 &amp;&amp; second.Length &lt;= 1000">The arrays are too long.</precondition>
                public static int[] Merge(int[] first, int[] second)
                {
                    int[] merged = new int[first.Length + second.Length];
                    int i = 0;
                    int j = 0;

                    while (i < first.Length || j < second.Length)
                    {
                        Loop.Invariant(0 <= i && i <= first.Length);
                        Loop.Invariant(0 <= j && j <= second.Length);
                        Loop.Decreases(first.Length - i + second.Length - j);

                        if (j == second.Length || (i < first.Length && first[i] <= second[j]))
                        {
                            merged[i + j] = first[i];
                            i++;
                        }
                        else
                        {
                            merged[i + j] = second[j];
                            j++;
                        }
                    }

                    return merged;
                }

                /// <precondition cref="ArgumentException" condition="left &gt;= 0 &amp;&amp; right &gt;= 0">A value is negative.</precondition>
                /// <nothrow/>
                public static void CountDown(int left, int right)
                {
                    int i = left;
                    int j = right;

                    while (i > 0 || j > 0)
                    {
                        Loop.Invariant(i >= 0 && j >= 0);
                        Loop.Decreases((long)i + j);

                        if (i > 0)
                            i--;
                        else
                            j--;
                    }
                }

                /// <precondition cref="ArgumentException" condition="rows &gt;= 0">The number of rows is negative.</precondition>
                public static void Scan(int rows)
                {
                    int row = rows;
                    int column = 5;

                    do
                    {
                        if (column > 0)
                        {
                            column--;
                        }
                        else
                        {
                            row--;
                            column = 5;
                        }

                        Loop.Invariant(row >= -1 && column >= 0);
                        Loop.Decreases(row, column);
                    }
                    while (row >= 0);
                }

                public static void CountByTwo(int n)
                {
                    for (int i = n; i > 0; i -= 2)
                    {
                        Loop.Decreases(i);

                        if (i == 7)
                            break;
                    }
                }

                public static void CountWithStopwatch(int n)
                {
                    int i = n;
                    Stopwatch Watch = Stopwatch.StartNew();

                    while (true)
                    {
                        Loop.Decreases(i);

                        if (Watch.Elapsed >= TimeSpan.MaxValue || i <= 0)
                            break;

                        i--;
                    }
                }
            }
            """;

        TranslationResult Result = Translate(Source);
        int ExitCode = EndToEnd.Verify(Result, out string Output);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.Zero, Output);
        Assert.That(string.Concat(Result.DafnyFiles.Select(p => p.Content)), Does.Not.Contain("lc_"));
    }

    [Test]
    [TestCase("while (i > 0) { Loop.Decreases(i); if (i != 3) i--; }", "decreases expression might not decrease", TestName = "The value doesn't change.")]
    [TestCase("while (i > 0) { Loop.Decreases(i); if (i == 3) continue; i--; }", "decreases expression might not decrease", TestName = "A continue statement skips the change.")]
    [TestCase("while (i > int.MinValue) { Loop.Decreases(i); i--; }", "decreases expression must be bounded below by 0", TestName = "The value has no lower bound.")]
    [TestCase("int j = 5; while (i > 0) { Loop.Invariant(0 <= j && j <= 5 && i <= 1000); Loop.Decreases(i + j); if (j > 0) j--; else { i--; j = 5; } }", "decreases expression might not decrease", TestName = "The sum increases when the other value starts again.")]
    [TestCase("int j = i; while (i > 0 && j > 0) { Loop.Decreases(i + j); i--; j--; }", "result of operation might violate newtype constraint", TestName = "The sum overflows.")]
    public void TestNotProved(string statements, string error)
    {
        TranslationResult Result = Translate($$"""
            namespace Sample;

            using CSharpV.Contracts;

            public static class Program
            {
                public static void Run(int n)
                {
                    int i = n;

                    {{statements}}
                }
            }
            """);

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.EqualTo(4), Output);
        Assert.That(Output, Does.Contain(error));
    }

    private static TranslationResult Translate(string source)
    {
        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(source), CSharpSyntaxTree.ParseText(LoopHelper.Source)];
        CSharpCompilation Compilation = EndToEnd.CreateNetCompilation("SampleLoopTermination", Trees);
        Diagnostic[] ErrorList = [.. Compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error)];

        Assert.That(ErrorList, Is.Empty, "The program compiles.");

        TranslationResult Result = EndToEnd.Translate(Compilation, [Trees[0]]);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        return Result;
    }
}
