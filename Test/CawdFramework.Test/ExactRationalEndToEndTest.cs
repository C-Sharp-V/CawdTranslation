namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// These tests translate code that uses mpq_t and mpz_t of MpfrDotNet, and verify it with Dafny. The Money class has the shapes of the bank demo of the Demo
// solution.
[TestFixture]
internal class ExactRationalEndToEndTest
{
    private const string Money = """
        public static class Money
        {
            public static readonly mpq_t Cent = new(1, 100UL);
            public static readonly mpq_t CentsPerUnit = new(100);

            /// <nothrow/>
            public static mpz_t Floor(mpq_t value)
                => value.GetNumerator().Quotient(value.GetDenominator(), Rounding.TowardNegativeInfinity);

            /// <nothrow/>
            public static bool IsWholeCents(mpq_t amount)
                => amount * CentsPerUnit == Floor(amount * CentsPerUnit);

            /// <precondition condition="amount is not null" cref="ArgumentNullException"/>
            /// <nothrow/>
            /// <postcondition condition="IsWholeCents(result)"/>
            /// <postcondition condition="result &lt;= amount"/>
            /// <postcondition condition="amount - result &lt; Cent"/>
            public static mpq_t RoundDownToCents(mpq_t amount)
            {
                ArgumentNullException.ThrowIfNull(amount);
                return new mpq_t(Floor(amount * CentsPerUnit)) / CentsPerUnit;
            }

            /// <nothrow/>
            /// <postcondition condition="result * CentsPerUnit == value"/>
            public static mpq_t Percent(long value)
                => new mpq_t(value, 100UL);
        }
        """;

    [Test]
    public void TestBankMoney()
    {
        const string Source = $$"""
            #nullable enable
            namespace Sample;

            using System;
            using System.Diagnostics;
            using MpirDotNet;

            {{Money}}

            /// <invariant condition="Balance.Sign &gt;= 0"/>
            /// <invariant condition="Money.IsWholeCents(Balance)"/>
            public class Account
            {
                /// <precondition condition="balance is not null" cref="ArgumentNullException"/>
                /// <precondition condition="balance.Sign &gt;= 0" cref="ArgumentOutOfRangeException"/>
                /// <precondition condition="Money.IsWholeCents(balance)" cref="ArgumentException"/>
                /// <nothrow/>
                /// <postcondition condition="Balance == balance"/>
                public Account(mpq_t balance)
                {
                    ArgumentNullException.ThrowIfNull(balance);

                    if (balance.Sign < 0)
                        throw new ArgumentOutOfRangeException(nameof(balance));

                    if (!Money.IsWholeCents(balance))
                        throw new ArgumentException("The balance is not a whole number of cents.", nameof(balance));

                    Balance = balance;
                }

                public mpq_t Balance { get; }

                /// <precondition condition="amount is not null" cref="ArgumentNullException"/>
                /// <precondition condition="amount.Sign &gt; 0" cref="ArgumentOutOfRangeException"/>
                /// <precondition condition="Money.IsWholeCents(amount)" cref="ArgumentException"/>
                /// <nothrow/>
                /// <postcondition condition="result.Balance == Balance + amount"/>
                public Account Deposit(mpq_t amount)
                {
                    ArgumentNullException.ThrowIfNull(amount);

                    if (amount.Sign <= 0)
                        throw new ArgumentOutOfRangeException(nameof(amount));

                    if (!Money.IsWholeCents(amount))
                        throw new ArgumentException("The amount is not a whole number of cents.", nameof(amount));

                    Debug.Assert((Balance + amount) * Money.CentsPerUnit == Money.Floor(Balance * Money.CentsPerUnit) + Money.Floor(amount * Money.CentsPerUnit));
                    return new(Balance + amount);
                }

                /// <precondition condition="amount is not null" cref="ArgumentNullException"/>
                /// <precondition condition="amount.Sign &gt; 0" cref="ArgumentOutOfRangeException"/>
                /// <precondition condition="amount &lt;= Balance" cref="ArgumentOutOfRangeException"/>
                /// <precondition condition="Money.IsWholeCents(amount)" cref="ArgumentException"/>
                /// <nothrow/>
                /// <postcondition condition="result.Balance == Balance - amount"/>
                public Account Withdraw(mpq_t amount)
                {
                    ArgumentNullException.ThrowIfNull(amount);

                    if (amount.Sign <= 0)
                        throw new ArgumentOutOfRangeException(nameof(amount));

                    if (amount > Balance)
                        throw new ArgumentOutOfRangeException(nameof(amount));

                    if (!Money.IsWholeCents(amount))
                        throw new ArgumentException("The amount is not a whole number of cents.", nameof(amount));

                    Debug.Assert((Balance - amount) * Money.CentsPerUnit == Money.Floor(Balance * Money.CentsPerUnit) - Money.Floor(amount * Money.CentsPerUnit));
                    return new(Balance - amount);
                }

                /// <precondition condition="rate is not null" cref="ArgumentNullException"/>
                /// <precondition condition="rate.Sign &gt;= 0" cref="ArgumentOutOfRangeException"/>
                /// <nothrow/>
                /// <postcondition condition="result.Balance &gt;= Balance"/>
                /// <postcondition condition="result.Balance &lt;= Balance + (Balance * rate)"/>
                /// <postcondition condition="Balance + (Balance * rate) - result.Balance &lt; Money.Cent"/>
                public Account PayInterest(mpq_t rate)
                {
                    ArgumentNullException.ThrowIfNull(rate);

                    if (rate.Sign < 0)
                        throw new ArgumentOutOfRangeException(nameof(rate));

                    mpq_t RoundedInterest = Money.RoundDownToCents(Balance * rate);
                    Debug.Assert((Balance + RoundedInterest) * Money.CentsPerUnit == Money.Floor(Balance * Money.CentsPerUnit) + Money.Floor(RoundedInterest * Money.CentsPerUnit));
                    return new(Balance + RoundedInterest);
                }

                /// <precondition condition="from is not null" cref="ArgumentNullException"/>
                /// <precondition condition="to is not null" cref="ArgumentNullException"/>
                /// <precondition condition="amount is not null" cref="ArgumentNullException"/>
                /// <precondition condition="amount.Sign &gt; 0" cref="ArgumentOutOfRangeException"/>
                /// <precondition condition="amount &lt;= from.Balance" cref="ArgumentOutOfRangeException"/>
                /// <precondition condition="Money.IsWholeCents(amount)" cref="ArgumentException"/>
                /// <nothrow/>
                /// <postcondition condition="newFrom.Balance == from.Balance - amount"/>
                /// <postcondition condition="newTo.Balance == to.Balance + amount"/>
                /// <postcondition condition="newFrom.Balance + newTo.Balance == from.Balance + to.Balance"/>
                public static void Transfer(Account from, Account to, mpq_t amount, out Account newFrom, out Account newTo)
                {
                    ArgumentNullException.ThrowIfNull(from);
                    ArgumentNullException.ThrowIfNull(to);
                    ArgumentNullException.ThrowIfNull(amount);

                    if (amount.Sign <= 0)
                        throw new ArgumentOutOfRangeException(nameof(amount));

                    if (amount > from.Balance)
                        throw new ArgumentOutOfRangeException(nameof(amount));

                    if (!Money.IsWholeCents(amount))
                        throw new ArgumentException("The amount is not a whole number of cents.", nameof(amount));

                    newFrom = from.Withdraw(amount);
                    newTo = to.Deposit(amount);
                }
            }
            """;

        AssertVerifies(Source);
    }

    [Test]
    public void TestExact()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;
            using MpirDotNet;

            public static class Values
            {
                /// <nothrow/>
                /// <postcondition condition="result == a"/>
                public static mpq_t Cancel(mpq_t a, mpq_t b)
                {
                    mpq_t Total = a;
                    Total += b;
                    Total -= b;
                    return Total;
                }

                /// <nothrow/>
                /// <postcondition condition="result * 3 == 1"/>
                public static mpq_t Third() => new mpq_t("1/3");

                /// <nothrow/>
                /// <postcondition condition="result == 3"/>
                public static mpz_t Count()
                {
                    using mpz_t Counter = mpz_t.One;
                    mpz_t Next = Counter;
                    Next++;
                    Next += 1;
                    return Next;
                }

                /// <nothrow/>
                /// <postcondition condition="result &gt;= 0"/>
                public static int Sign(mpq_t? x) => x is null ? 0 : x.Abs().Sign;

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool NullOrder(mpq_t x, mpq_t? y) => y is not null || (y < x && y <= y && y == (mpq_t?)null);

                /// <nothrow/>
                /// <postcondition condition="result == 0.5"/>
                public static double Half() => (double)(new mpq_t(1, 2UL) + new mpq_t(0.0));
            }
            """;

        AssertVerifies(Source);
    }

    // The failing variants of the bank demo: 0.01 is not 1/100, and an interest that is not rounded is not in whole cents.
    [TestCase("/// <postcondition condition=\"result * Money.CentsPerUnit == value\"/>", "public static mpq_t Run(long value) => (mpq_t)value * 0.01;")]
    [TestCase("/// <precondition condition=\"Money.IsWholeCents(a)\" cref=\"ArgumentException\"/>\n/// <postcondition condition=\"Money.IsWholeCents(result)\"/>", "public static mpq_t Run(mpq_t a) => a + a * new mpq_t(3, 100UL);")]
    [TestCase("", "public static mpq_t Run(mpq_t a, mpq_t b) => a / b;")]
    [TestCase("", "public static mpq_t Run(double d) => d;")]
    [TestCase("", "public static long Run(mpz_t z) => (long)z;")]
    [TestCase("", "public static mpz_t Run(mpz_t a, mpz_t b) => a.Quotient(b, Rounding.TowardNegativeInfinity);")]
    [TestCase("", "public static mpz_t Run(mpz_t a) => a.Quotient(a.Abs(), Rounding.TowardZero);")]
    [TestCase("", "public static int Run(mpq_t? x) => x!.Sign;")]
    public void TestNotProvable(string tags, string member)
    {
        string Source = $$"""
            #nullable enable
            namespace Sample;

            using System;
            using MpirDotNet;

            {{Money}}

            public static class Values
            {
                /// <nothrow/>
                {{tags}}
                {{member}}
            }
            """;

        TranslationResult Result = Translate(Source);
        int ExitCode = EndToEnd.Verify(Result, out _);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        Assert.That(ExitCode, Is.Not.Zero);
    }

    private static TranslationResult Translate(string source)
    {
        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(source)];
        CSharpCompilation Compilation = EndToEnd.CreateNetCompilation("Sample", Trees).AddReferences(MetadataReference.CreateFromFile(Builder.MpfrDotNetPath));
        Diagnostic[] ErrorList = [.. Compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error)];

        Assert.That(ErrorList, Is.Empty, "The program compiles.");
        return EndToEnd.Translate(Compilation, Trees);
    }

    private static void AssertVerifies(string source)
    {
        TranslationResult Result = Translate(source);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), $"{Result.UnsupportedFeature.Message} {Result.UnsupportedFeature.Location.GetLineSpan()}");

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }
}
