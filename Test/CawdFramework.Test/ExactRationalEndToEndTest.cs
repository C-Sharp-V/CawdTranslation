namespace CSharpV.Cawd.Framework.Test;

using System;
using CSharpV.Cawd.Translation;
using NUnit.Framework;

// These tests translate code that uses mpq_t and mpz_t of MpfrDotNet, and verify it with Dafny. The Money class has the shapes of the bank demo of the Demo
// solution.
[TestFixture]
[Category("Rational")]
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

    private const string Bank = $$"""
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

    [Test]
    public void TestBankMoney()
        => AssertVerifies(Bank);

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

                /// <nothrow/>
                /// <postcondition condition="result == a"/>
                public static mpq_t AddSubtract(mpq_t a, mpq_t b) => (a + b) - b;

                /// <nothrow/>
                /// <postcondition condition="x &gt;= result"/>
                /// <postcondition condition="x &lt; result + 1"/>
                public static mpz_t Floor(mpq_t x) => x.GetNumerator().Quotient(x.GetDenominator(), Rounding.TowardNegativeInfinity);
            }
            """;

        AssertVerifies(Source);
    }

    // A null check with a throw expression, and the disposal of a resource whose expression has a call that is hoisted: Make has several statements, so it
    // is not a pure method.
    [Test]
    public void TestThrowAndHoistedDisposal()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;
            using MpirDotNet;

            public static class Resources
            {
                /// <nothrow/>
                /// <postcondition condition="result == 2"/>
                public static mpq_t Make()
                {
                    mpq_t Value = new(2);
                    return Value;
                }

                /// <precondition condition="y is not null" cref="ArgumentNullException"/>
                /// <nothrow/>
                /// <postcondition condition="result == y"/>
                public static mpq_t OrThrow(mpq_t? y) => y ?? throw new ArgumentNullException(nameof(y));

                /// <nothrow/>
                /// <postcondition condition="result == 3"/>
                public static mpq_t Use()
                {
                    using (Make())
                    {
                    }

                    Make().Dispose();
                    (Make() + 1).Dispose();

                    using mpq_t Sum = Make() + 1;
                    return Sum;
                }
            }
            """;

        AssertVerifies(Source);
    }

    // The failing variants of the bank demo: 0.01 is not 1/100, and an interest that is not rounded is not in whole cents. Then a division by a value that
    // can be zero, the conversion of a double that can be NaN or an infinity, the conversion to long of a value out of range, the roundings that the model
    // doesn't support, a value that can be null, the double 0.03, which is not 3/100, and a throw in a method that must not throw.
    [TestCase("/// <postcondition condition=\"result * Money.CentsPerUnit == value\"/>", "public static mpq_t Run(long value) => (mpq_t)value * 0.01;")]
    [TestCase("/// <precondition condition=\"Money.IsWholeCents(a)\" cref=\"ArgumentException\"/>\n/// <postcondition condition=\"Money.IsWholeCents(result)\"/>", "public static mpq_t Run(mpq_t a) => a + a * new mpq_t(3, 100UL);")]
    [TestCase("", "public static mpq_t Run(mpq_t a, mpq_t b) => a / b;")]
    [TestCase("", "public static mpq_t Run(double d) => d;")]
    [TestCase("", "public static long Run(mpz_t z) => (long)z;")]
    [TestCase("", "public static mpz_t Run(mpz_t a, mpz_t b) => a.Quotient(b, Rounding.TowardNegativeInfinity);")]
    [TestCase("", "public static mpz_t Run(mpz_t a) => a.Quotient(a.Abs(), Rounding.TowardZero);")]
    [TestCase("", "public static int Run(mpq_t? x) => x!.Sign;")]
    [TestCase("/// <postcondition condition=\"result == new mpq_t(3, 100UL)\"/>", "public static mpq_t Run() { mpq_t Rate = 0.03; return Rate; }")]
    [TestCase("", "public static mpq_t Run(mpq_t? y) => y ?? throw new ArgumentNullException(nameof(y));")]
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

        TranslationResult Result = EndToEnd.TranslateWithMpfrDotNet(Source);
        int ExitCode = EndToEnd.Verify(Result, out _);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        Assert.That(ExitCode, Is.Not.Zero);
    }

    // The third failing variant of the bank demo: without its check, Withdraw can create an account with a negative balance, which the constructor rejects.
    [Test]
    public void TestBankWithdrawWithoutCheck()
    {
        const string Precondition = """
                /// <precondition condition="amount &lt;= Balance" cref="ArgumentOutOfRangeException"/>

            """;
        const string Check = """
                    if (amount > Balance)
                        throw new ArgumentOutOfRangeException(nameof(amount));


            """;

        string Source = Bank.Replace(Precondition, string.Empty, StringComparison.Ordinal).Replace(Check, string.Empty, StringComparison.Ordinal);

        Assert.That(Source, Has.Length.EqualTo(Bank.Length - Precondition.Length - Check.Length));

        TranslationResult Result = EndToEnd.TranslateWithMpfrDotNet(Source);
        int ExitCode = EndToEnd.Verify(Result, out string Output);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        Assert.That(ExitCode, Is.Not.Zero);
        Assert.That(Output, Does.Contain("1 error"));
        Assert.That(Output, Does.Contain("precondition"));
    }

    private static void AssertVerifies(string source)
    {
        TranslationResult Result = EndToEnd.TranslateWithMpfrDotNet(source);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), $"{Result.UnsupportedFeature.Message} {Result.UnsupportedFeature.Location.GetLineSpan()}");

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }
}
