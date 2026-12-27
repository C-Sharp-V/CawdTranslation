namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// These tests translate constructors that check their arguments before assigning readonly members, and preconditions that compare a value with null, and verify
// them with Dafny.
[TestFixture]
[Category("Contracts")]
internal class FirstPhaseGuardEndToEndTest
{
    [Test]
    public void TestGuardsBeforeAssignments()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;

            /// <invariant condition="Month &gt;= 1 &amp;&amp; Month &lt;= 12">The month is valid.</invariant>
            public class Date
            {
                /// <precondition cref="ArgumentOutOfRangeException" condition="year &gt;= 1"><paramref name="year"/> is positive.</precondition>
                /// <precondition cref="ArgumentOutOfRangeException" condition="IsValidMonth(month)"><paramref name="month"/> is valid.</precondition>
                /// <nothrow/>
                /// <postcondition condition="Year == year &amp;&amp; Month == month">The date is initialized.</postcondition>
                public Date(int year, int month)
                {
                    ArgumentOutOfRangeException.ThrowIfLessThan(year, 1);
                    Year = year;

                    if (!IsValidMonth(month))
                        throw new ArgumentOutOfRangeException(nameof(month));

                    Month = month;
                }

                /// <nothrow/>
                public int Year { get; }

                /// <nothrow/>
                public int Month { get; }

                /// <nothrow/>
                public static bool IsValidMonth(int month)
                    => month >= 1 && month <= 12;
            }

            public class Range
            {
                /// <precondition cref="ArgumentNullException" condition="start is not null"><paramref name="start"/> is not <see langword="null"/>.</precondition>
                /// <precondition cref="ArgumentNullException" condition="end != null"><paramref name="end"/> is not <see langword="null"/>.</precondition>
                /// <precondition cref="ArgumentException" condition="start.Year &lt;= end.Year">The range doesn't end before it starts.</precondition>
                /// <nothrow/>
                /// <postcondition condition="Start == start &amp;&amp; End == end">The range is initialized.</postcondition>
                public Range(Date start, Date end)
                {
                    ArgumentNullException.ThrowIfNull(start);

                    if (end is null)
                        throw new ArgumentNullException(nameof(end));

                    if (end.Year < start.Year)
                        throw new ArgumentException("The range ends before it starts.", nameof(end));

                    Start = start;
                    End = end;
                }

                /// <nothrow/>
                public Date Start { get; }

                /// <nothrow/>
                public Date End { get; }
            }

            public class NamedRange : Range
            {
                /// <precondition cref="ArgumentNullException" condition="start is not null"><paramref name="start"/> is not <see langword="null"/>.</precondition>
                /// <precondition cref="ArgumentNullException" condition="end is not null"><paramref name="end"/> is not <see langword="null"/>.</precondition>
                /// <precondition cref="ArgumentException" condition="start.Year &lt;= end.Year">The range doesn't end before it starts.</precondition>
                /// <precondition cref="ArgumentException" condition="name.Length &gt; 0"><paramref name="name"/> is not empty.</precondition>
                /// <nothrow/>
                public NamedRange(Date start, Date end, string name)
                    : base(start, end)
                {
                    ArgumentException.ThrowIfNullOrEmpty(name);
                    Name = name;
                }

                /// <nothrow/>
                public string Name { get; }
            }
            """;

        AssertVerifies(Source, "Dates");
    }

    [Test]
    public void TestGuardWithoutPrecondition()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;

            public class Counter
            {
                /// <nothrow/>
                public Counter(int start)
                {
                    if (start < 0)
                        throw new ArgumentOutOfRangeException(nameof(start));

                    Start = start;
                }

                /// <nothrow/>
                public int Start { get; }
            }
            """;

        TranslationResult Result = Translate(Source, "Counters");
        int ExitCode = EndToEnd.Verify(Result, out string Output);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.Not.Zero);
        Assert.That(Output, Does.Contain("assertion might not hold"));
    }

    private static TranslationResult Translate(string source, string assemblyName)
    {
        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(source)];
        CSharpCompilation Compilation = EndToEnd.CreateNetCompilation(assemblyName, Trees);
        Diagnostic[] ErrorList = [.. Compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error)];

        Assert.That(ErrorList, Is.Empty, "The program compiles.");

        TranslationResult Result = EndToEnd.Translate(Compilation, Trees);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), $"{Result.UnsupportedFeature.Message} {Result.UnsupportedFeature.Location.GetLineSpan()}");
        return Result;
    }

    private static void AssertVerifies(string source, string assemblyName)
    {
        TranslationResult Result = Translate(source, assemblyName);
        int ExitCode = EndToEnd.Verify(Result, out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }
}
