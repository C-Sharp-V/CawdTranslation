namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// These tests translate programs that use decimal, and verify them with Dafny.
[TestFixture]
[Category("Features")]
internal class DecimalEndToEndTest
{
    [Test]
    public void TestAmounts()
        => AssertVerified("""
            #nullable enable
            namespace Sample;

            using System;
            using CSharpV.Contracts;

            /// <invariant condition="decimal.Round(Balance, 2) == Balance &amp;&amp; Balance &gt;= 0 &amp;&amp; Balance &lt;= 1000000000"/>
            public class Account
            {
                public decimal Balance { get; private set; }

                /// <precondition cref="ArgumentException" condition="decimal.Round(amount, 2) == amount &amp;&amp; amount &gt; 0 &amp;&amp; amount &lt;= 1000000">The amount is not valid.</precondition>
                /// <precondition cref="InvalidOperationException" condition="Balance &lt;= 999000000">The account is full.</precondition>
                /// <postcondition condition="Balance &gt;= amount"/>
                public void Deposit(decimal amount) => Balance += amount;
            }

            public static class Program
            {
                /// <precondition cref="ArgumentException" condition="decimal.Round(x, 2) == x &amp;&amp; decimal.Round(y, 2) == y">The amounts are not in cents.</precondition>
                /// <precondition cref="ArgumentException" condition="x &gt;= 0 &amp;&amp; x &lt;= 1000000 &amp;&amp; y &gt;= 0 &amp;&amp; y &lt;= 1000000">The amounts are not valid.</precondition>
                /// <postcondition condition="result &gt;= 0 &amp;&amp; result &lt;= 2000000 &amp;&amp; result - x == y &amp;&amp; decimal.Round(result, 2) == result"/>
                public static decimal Add(decimal x, decimal y) => x + y;

                /// <precondition cref="ArgumentException" condition="price &gt;= 0 &amp;&amp; price &lt;= 1000000">The price is not valid.</precondition>
                /// <postcondition condition="decimal.Round(result, 2) == result"/>
                /// <postcondition condition="result &gt;= 0 &amp;&amp; result &lt;= 1000000 &amp;&amp; result - price * 0.19m &lt;= 0.00500001m &amp;&amp; price * 0.19m - result &lt;= 0.00500001m"/>
                public static decimal GetTax(decimal price) => decimal.Round(price * 0.19m, 2);

                /// <precondition cref="ArgumentException" condition="count &gt;= 0 &amp;&amp; count &lt;= 1000">The count is not valid.</precondition>
                /// <postcondition condition="result &gt;= 0 &amp;&amp; result &lt;= count"/>
                public static decimal Repeat(int count)
                {
                    decimal total = 0;

                    for (int i = 0; i < count; i++)
                    {
                        Loop.Invariant(0 <= i && i <= count && 0 <= total && total <= i && decimal.Round(total, 2) == total);
                        total += 0.25m;
                    }

                    return total;
                }
            }
            """);

    [Test]
    public void TestMembers()
        => AssertVerified("""
            #nullable enable
            namespace Sample;

            using System;

            public record Price(decimal Amount, decimal? Discount);

            public static class Program
            {
                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Constants()
                    => decimal.Round(2.5m) == 2m && decimal.Round(3.5m) == 4m && decimal.Round(-2.5m) == -2m &&
                       Math.Round(2.5m, MidpointRounding.AwayFromZero) == 3m && Math.Round(-2.5m, MidpointRounding.AwayFromZero) == -3m &&
                       decimal.Floor(-1.5m) == -2m && Math.Ceiling(-1.5m) == -1m && decimal.Truncate(-1.5m) == -1m && Math.Sign(-0.1m) == -1 &&
                       Math.Max(1.5m, 2) == 2m && Math.Min(1.5m, 2) == 1.5m && Math.Abs(-1.5m) == 1.5m && 1.0m.Equals(1.00m) && 1.5m.CompareTo(2m) == -1;

                /// <nothrow/>
                /// <postcondition condition="result &gt;= 0"/>
                public static decimal Absolute(decimal x) => x < 0 ? -x : x;

                /// <nothrow/>
                /// <postcondition condition="result == -3"/>
                public static int Cast()
                {
                    decimal x = -3.9m;
                    return (int)x;
                }

                /// <precondition cref="DivideByZeroException" condition="y != 0">The divisor is zero.</precondition>
                /// <precondition cref="ArgumentException" condition="y &gt;= 1 &amp;&amp; x &gt;= 0">The values are not valid.</precondition>
                /// <postcondition condition="result &gt;= 0"/>
                public static decimal Divide(decimal x, decimal y)
                {
                    ArgumentOutOfRangeException.ThrowIfNegativeOrZero(y);
                    ArgumentOutOfRangeException.ThrowIfLessThan(x, 0);
                    return x / y;
                }

                /// <nothrow/>
                /// <postcondition condition="price.Discount is not null || result == price.Amount"/>
                public static decimal GetPrice(Price price) => price.Discount.HasValue ? price.Discount.Value : price.Amount;

                /// <precondition cref="ArgumentException" condition="amount &gt;= 0 &amp;&amp; amount &lt;= 100">The amount is not valid.</precondition>
                /// <postcondition condition="result &gt;= amount"/>
                public static decimal Rounded(decimal amount) => decimal.Add(amount, 0.0000000000000000000000000001m);
            }
            """);

    [TestCase("x + y", "function precondition could not be proved")]
    [TestCase("x * x", "function precondition could not be proved")]
    [TestCase("x / y", "function precondition could not be proved")]
    [TestCase("(int)x", "result of operation might violate newtype constraint")]
    [TestCase("unchecked((int)x)", "result of operation might violate newtype constraint")]
    [TestCase("decimal.Round(x, count)", "function precondition could not be proved")]
    [TestCase("decimal.Round(x, MidpointRounding.ToZero)", "function precondition could not be proved")]
    [TestCase("Exact(z, z * 0.1m)", "function precondition could not be proved")]
    [TestCase("Exact(z + 0.1m - z, 0.1m)", "function precondition could not be proved")]
    public void TestNotProved(string expression, string error)
    {
        TranslationResult Result = Translate($$"""
            namespace Sample;

            using System;

            public static class Program
            {
                /// <precondition cref="ArgumentException" condition="z &gt;= 0 &amp;&amp; z &lt;= 1000">The value is not valid.</precondition>
                public static decimal Run(decimal x, decimal y, decimal z, int count) => {{expression}};

                /// <precondition cref="ArgumentException" condition="a == b">The values are different.</precondition>
                public static decimal Exact(decimal a, decimal b) => a;
            }
            """);

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.EqualTo(4), Output);
        Assert.That(Output, Does.Contain(error));
    }

    private static void AssertVerified(string source)
    {
        int ExitCode = EndToEnd.Verify(Translate(source), out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }

    private static TranslationResult Translate(string source)
    {
        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(source), CSharpSyntaxTree.ParseText(LoopHelper.Source)];
        CSharpCompilation Compilation = EndToEnd.CreateNetCompilation("SampleDecimal", Trees);
        Diagnostic[] ErrorList = [.. Compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error)];

        Assert.That(ErrorList, Is.Empty, "The program compiles.");

        TranslationResult Result = EndToEnd.Translate(Compilation, [Trees[0]]);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        return Result;
    }
}
