namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// These tests translate code that uses float and double, and verify it with Dafny.
[TestFixture]
internal class FloatingPointEndToEndTest
{
    [Test]
    [Category("FloatingPoint")]
    public void TestArithmetic()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;

            public static class Prices
            {
                /// <nothrow/>
                /// <precondition condition="price &gt;= 0 &amp;&amp; tax &gt;= 0" cref="ArgumentOutOfRangeException"/>
                /// <postcondition condition="double.IsPositiveInfinity(result) || result &gt;= price"/>
                public static double WithTax(double price, double tax)
                    => price + tax;

                /// <nothrow/>
                /// <postcondition condition="double.IsNaN(value) || (result &gt;= low &amp;&amp; result &lt;= high)"/>
                /// <precondition condition="low &lt;= high" cref="ArgumentException"/>
                public static double Clamp(double value, double low, double high)
                {
                    if (double.IsNaN(value))
                        return value;

                    return Math.Max(low, Math.Min(value, high));
                }

                /// <nothrow/>
                /// <precondition condition="count &gt; 0" cref="ArgumentOutOfRangeException"/>
                public static double Average(double total, int count)
                    => total / count;

                /// <nothrow/>
                public static double Discount(double price)
                {
                    double Result = price * 0.9;
                    Result -= 1;
                    Result++;
                    return -Result;
                }

                /// <nothrow/>
                /// <postcondition condition="result == 3.0"/>
                public static double Literals()
                {
                    float Small = 1.5f;
                    double Widened = Small;
                    double Sum = 0.1 + 0.2;
                    return Widened + 1.5 + (Sum == 0.3 ? 1 : 0);
                }

                /// <nothrow/>
                /// <precondition condition="value &gt;= 0 &amp;&amp; value &lt; 1000" cref="ArgumentOutOfRangeException"/>
                /// <postcondition condition="result &gt;= 0 &amp;&amp; result &lt; 1000"/>
                public static int Truncate(double value)
                    => (int)value;

                /// <nothrow/>
                /// <postcondition condition="result &gt;= 0"/>
                public static byte Saturate(double value)
                    => unchecked((byte)value);

                /// <nothrow/>
                public static bool Patterns(double value)
                    => value is > 0.5 and < 2 || value is double.NaN || value.Equals(1.0) || value.CompareTo(3.0) == 0;
            }

            public record Point(double X, double Y);

            // 16777217 is not a float: the field starts at the nearest float, 16777216.
            public class Gauge
            {
                public float Level = 16777217;

                public double Limit = 2;
            }
            """;

        AssertVerifies(Source, "Prices");
    }

    [TestCase("public static double Run(double x) => x % 2;", "CAWD3002: The operator % is applied to the floating-point type double.")]
    [TestCase("public static bool Run(double x) => double.IsNegative(x);", "CAWD1")]
    [TestCase("public static double? Run(double? x) => x + 1;", "CAWD3002: The operator of x + 1 on a nullable floating-point type is not supported.")]
    public void TestUnsupported(string member, string expected)
    {
        string Source = $$"""
            #nullable enable
            namespace Sample;

            using System;

            public static class Values
            {
                /// <nothrow/>
                {{member}}
            }
            """;

        TranslationResult Result = Translate(Source, "Values");

        Assert.That(Result.UnsupportedFeature.Message, Does.StartWith(expected));
    }

    [TestCase("/// <postcondition condition=\"result\"/>", "public static bool Run(double x) => x + 1 > x;")]
    [TestCase("/// <postcondition condition=\"result\"/>", "public static bool Run(double x) => x == x;")]
    [TestCase("/// <postcondition condition=\"result\"/>", "public static bool Run() { double A = 0.1; double B = 0.2; double C = 0.3; return A + B == C; }")]
    [TestCase("", "public static double Run(double x, double y) => x / y;")]
    [TestCase("", "public static int Run(double x) => (int)x;")]
    [Category("FloatingPoint")]
    public void TestNotProvable(string tags, string member)
    {
        string Source = $$"""
            #nullable enable
            namespace Sample;

            public static class Values
            {
                /// <nothrow/>
                {{tags}}
                {{member}}
            }
            """;

        TranslationResult Result = Translate(Source, "Values");
        int ExitCode = EndToEnd.Verify(Result, out _);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        Assert.That(ExitCode, Is.Not.Zero);
    }

    private static TranslationResult Translate(string source, string assemblyName)
    {
        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(source)];
        CSharpCompilation Compilation = EndToEnd.CreateNetCompilation(assemblyName, Trees);
        Diagnostic[] ErrorList = [.. Compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error)];

        Assert.That(ErrorList, Is.Empty, "The program compiles.");
        return EndToEnd.Translate(Compilation, Trees);
    }

    private static void AssertVerifies(string source, string assemblyName)
    {
        TranslationResult Result = Translate(source, assemblyName);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), $"{Result.UnsupportedFeature.Message} {Result.UnsupportedFeature.Location.GetLineSpan()}");

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }
}
