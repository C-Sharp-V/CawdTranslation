namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// These tests translate the throw helpers that compare values, and verify them with Dafny.
[TestFixture]
[Category("Features")]
internal class ComparisonGuardEndToEndTest
{
    [Test]
    public void TestProved()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;
            using System.Numerics;

            public static class Program
            {
                /// <precondition cref="ArgumentOutOfRangeException" condition="wait &gt; TimeSpan.Zero &amp;&amp; wait != TimeSpan.MaxValue">The time is not valid.</precondition>
                /// <nothrow/>
                public static void Wait(TimeSpan wait)
                {
                    ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(wait, TimeSpan.Zero);
                    ArgumentOutOfRangeException.ThrowIfEqual(wait, TimeSpan.MaxValue);
                    ArgumentOutOfRangeException.ThrowIfLessThan(wait, TimeSpan.Zero);
                }

                /// <precondition cref="ArgumentOutOfRangeException" condition="first &lt; second &amp;&amp; day &lt;= last &amp;&amp; start == end">The dates are not valid.</precondition>
                /// <nothrow/>
                public static void Dates(DateTime first, DateTime second, DateOnly day, DateOnly last, TimeOnly start, TimeOnly end)
                {
                    ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(first, second);
                    ArgumentOutOfRangeException.ThrowIfGreaterThan(day, last);
                    ArgumentOutOfRangeException.ThrowIfNotEqual(start, end);
                }

                /// <precondition cref="ArgumentOutOfRangeException" condition="x &lt;= y &amp;&amp; u &gt; v &amp;&amp; b &gt;= c">The integers are not valid.</precondition>
                /// <nothrow/>
                public static void Integers(Int128 x, Int128 y, UInt128 u, UInt128 v, BigInteger b, BigInteger c)
                {
                    ArgumentOutOfRangeException.ThrowIfGreaterThan(x, y);
                    ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(u, v);
                    ArgumentOutOfRangeException.ThrowIfLessThan(b, c);
                }

                /// <precondition cref="ArgumentOutOfRangeException" condition="text != other &amp;&amp; id == key">The values are not valid.</precondition>
                /// <nothrow/>
                public static void Equality(string text, string? other, Guid id, Guid key)
                {
                    ArgumentOutOfRangeException.ThrowIfEqual(text, other);
                    ArgumentOutOfRangeException.ThrowIfNotEqual(id, key);
                }

                /// <precondition cref="ArgumentOutOfRangeException" condition="x &gt; 0 &amp;&amp; x &lt;= 1 &amp;&amp; y &gt;= 0.5f">The numbers are not valid.</precondition>
                /// <nothrow/>
                public static void Numbers(double x, float y)
                {
                    ArgumentOutOfRangeException.ThrowIfZero(x);
                    ArgumentOutOfRangeException.ThrowIfNegativeOrZero(x);
                    ArgumentOutOfRangeException.ThrowIfGreaterThan(x, 1);
                    ArgumentOutOfRangeException.ThrowIfLessThan(x, 0);
                    ArgumentOutOfRangeException.ThrowIfEqual(x, double.NaN);
                    ArgumentOutOfRangeException.ThrowIfLessThan(y, 0.5f);
                    ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(y, float.NaN);
                }

                /// <nothrow/>
                public static void NotANumber()
                {
                    ArgumentOutOfRangeException.ThrowIfGreaterThan(double.NaN, 1.0);
                    ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(double.NaN, double.NegativeInfinity);
                    ArgumentOutOfRangeException.ThrowIfNotEqual(double.NaN, double.NaN);
                    ArgumentOutOfRangeException.ThrowIfZero(double.NaN);
                }

                /// <precondition cref="ArgumentOutOfRangeException" condition="x &lt;= y &amp;&amp; z &gt; 1">The integers are not valid.</precondition>
                /// <nothrow/>
                public static void Conversions(long x, int y, double z)
                {
                    ArgumentOutOfRangeException.ThrowIfGreaterThan(x, y);
                    ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(z, 1);
                }
            }
            """;

        TranslationResult Result = Translate(Source);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }

    [TestCase("ThrowIfGreaterThan(wait, TimeSpan.Zero)")]
    [TestCase("ThrowIfEqual(wait, TimeSpan.Zero)")]
    [TestCase("ThrowIfNotEqual(x, x + 1)")]
    [TestCase("ThrowIfLessThan(x, 0)")]
    [TestCase("ThrowIfLessThan(double.NaN, x)")]
    [TestCase("ThrowIfEqual(double.NaN, double.NaN)")]
    [TestCase("ThrowIfNegativeOrZero(double.NaN)")]
    [TestCase("ThrowIfEqual(text, \"a\")")]
    [TestCase("ThrowIfGreaterThan(5L, count)")]
    public void TestNotProved(string call)
    {
        TranslationResult Result = Translate($$"""
            namespace Sample;

            using System;

            public static class Program
            {
                public static void Run(TimeSpan wait, double x, string text, int count)
                {
                    ArgumentOutOfRangeException.{{call}};
                }
            }
            """);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.EqualTo(4), Output);
        Assert.That(Output, Does.Contain("assertion might not hold"));
    }

    private static TranslationResult Translate(string source)
    {
        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(source)];
        CSharpCompilation Compilation = EndToEnd.CreateNetCompilation("SampleComparisonGuard", Trees);
        Diagnostic[] ErrorList = [.. Compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error)];

        Assert.That(ErrorList, Is.Empty, "The program compiles.");

        return EndToEnd.Translate(Compilation, Trees);
    }
}
