namespace CSharpV.Cawd.Translation.CSharpV.Test;

using System;
using NUnit.Framework;

// These tests compile programs that use the old operator with the C#V compiler, translate them, and verify them with Dafny.
[TestFixture]
[Category("Contracts")]
internal class OldValueTest
{
    private const string OldText = "old(";

    [Test]
    public void TestField()
    {
        const string Source = """
            namespace Sample;

            public class Counter
            {
                public int Total;

                /// <precondition condition="Total &lt; int.MaxValue" cref="System.ArgumentException"/>
                /// <postcondition condition="Total == old Total + 1"/>
                /// <nothrow/>
                public void Add()
                {
                    Total++;
                }
            }
            """;

        TranslationResult Result = CSharpVProgram.AssertVerifies(Source);

        Assert.That(Result.DafnyFiles[0].Content, Does.Contain(OldText));
    }

    [Test]
    public void TestProperty()
    {
        const string Source = """
            namespace Sample;

            public class Counter
            {
                private int Value;

                public int Count => Value;

                /// <precondition condition="Count &lt; int.MaxValue" cref="System.ArgumentException"/>
                /// <postcondition condition="Count == old Count + 1"/>
                /// <nothrow/>
                public void Add()
                {
                    Value++;
                }
            }
            """;

        TranslationResult Result = CSharpVProgram.AssertVerifies(Source);

        Assert.That(Result.DafnyFiles[0].Content, Does.Contain(OldText));
    }

    [Test]
    public void TestMutableInvariant()
    {
        const string Source = """
            namespace Sample;

            /// <invariant condition="Balance &gt;= 0"/>
            public class Account
            {
                /// <nothrow/>
                public int Balance { get; private set; }

                /// <precondition condition="amount &gt; 0 &amp;&amp; amount &lt;= int.MaxValue - Balance" cref="System.ArgumentException"/>
                /// <postcondition condition="Balance == old Balance + amount"/>
                /// <nothrow/>
                public void Deposit(int amount)
                {
                    Balance += amount;
                }

                /// <precondition condition="amount &gt; 0 &amp;&amp; amount &lt;= Balance" cref="System.ArgumentException"/>
                /// <postcondition condition="Balance == old Balance - amount"/>
                /// <nothrow/>
                public void Withdraw(int amount)
                {
                    Balance -= amount;
                }
            }
            """;

        TranslationResult Result = CSharpVProgram.AssertVerifies(Source);

        Assert.That(Result.DafnyFiles[0].Content, Does.Contain(OldText));
    }

    [Test]
    public void TestRefParameter()
    {
        const string Source = """
            namespace Sample;

            public static class Counters
            {
                /// <precondition condition="x &lt; int.MaxValue" cref="System.ArgumentException"/>
                /// <postcondition condition="x == old x + 1"/>
                /// <nothrow/>
                public static void Increment(ref int x)
                {
                    x++;
                }
            }
            """;

        TranslationResult Result = CSharpVProgram.AssertVerifies(Source);

        Assert.That(Result.DafnyFiles[0].Content, Does.Not.Contain(OldText));
    }

    [Test]
    public void TestRefParameterOfThrowingMethod()
    {
        const string Source = """
            namespace Sample;

            public static class Counters
            {
                /// <precondition condition="x &lt; int.MaxValue" cref="System.ArgumentException"/>
                /// <postcondition condition="x == old x + 1"/>
                public static void Increment(ref int x)
                {
                    if (x < 0)
                        throw new System.InvalidOperationException();

                    x++;
                }
            }
            """;

        TranslationResult Result = CSharpVProgram.AssertVerifies(Source);

        Assert.That(Result.DafnyFiles[0].Content, Does.Not.Contain(OldText));
    }

    [Test]
    public void TestParameters()
    {
        const string Source = """
            namespace Sample;

            public static class Values
            {
                /// <postcondition condition="result == old a &amp;&amp; b == old b"/>
                /// <nothrow/>
                public static int First(in int a, int b) => a;
            }
            """;

        TranslationResult Result = CSharpVProgram.AssertVerifies(Source);

        Assert.That(Result.DafnyFiles[0].Content, Does.Not.Contain(OldText));
    }

    [Test]
    public void TestStructure()
    {
        const string Source = """
            namespace Sample;

            public readonly struct Point
            {
                public Point(int x)
                {
                    X = x;
                }

                public int X { get; }

                /// <postcondition condition="result == old this.X"/>
                /// <nothrow/>
                public int GetX() => X;
            }
            """;

        TranslationResult Result = CSharpVProgram.AssertVerifies(Source);

        Assert.That(Result.DafnyFiles[0].Content, Does.Not.Contain(OldText));
    }

    [Test]
    public void TestPureGetter()
    {
        const string Source = """
            namespace Sample;

            public class Counter
            {
                public int Total;

                /// <postcondition condition="result == old Total"/>
                public int Current => Total;
            }
            """;

        TranslationResult Result = CSharpVProgram.AssertVerifies(Source);

        Assert.That(Result.DafnyFiles[0].Content, Does.Not.Contain(OldText));
    }

    [Test]
    public void TestResultAndImplies()
    {
        const string Source = """
            namespace Sample;

            public class Counter
            {
                public int Total;

                /// <precondition condition="Total &lt; int.MaxValue" cref="System.ArgumentException"/>
                /// <postcondition condition="result implies Total == old Total + 1"/>
                /// <postcondition condition="!result implies Total == old Total"/>
                /// <nothrow/>
                public bool TryAdd(bool isAdding)
                {
                    if (!isAdding)
                        return false;

                    Total++;
                    return true;
                }
            }
            """;

        _ = CSharpVProgram.AssertVerifies(Source);
    }

    [Test]
    public void TestEscapedName()
    {
        const string Source = """
            namespace Sample;

            public class Counter
            {
                public int @old;

                /// <precondition condition="@old &lt; int.MaxValue" cref="System.ArgumentException"/>
                /// <postcondition condition="@old == old @old + 1"/>
                /// <nothrow/>
                public void Bump()
                {
                    @old++;
                }
            }
            """;

        _ = CSharpVProgram.AssertVerifies(Source);
    }

    [Test]
    public void TestConstructorParameter()
    {
        const string Source = """
            namespace Sample;

            public class Counter
            {
                public readonly int Total;

                /// <postcondition condition="Total == old start"/>
                public Counter(int start)
                {
                    Total = start;
                }
            }
            """;

        TranslationResult Result = CSharpVProgram.AssertVerifies(Source);

        Assert.That(Result.DafnyFiles[0].Content, Does.Not.Contain(OldText));
    }

    [Test]
    public void TestPostconditionNotMet()
    {
        const string Source = """
            namespace Sample;

            public class Counter
            {
                public int Total;

                /// <precondition condition="Total &lt; 1000" cref="System.ArgumentException"/>
                /// <postcondition condition="Total == old Total + 1"/>
                /// <nothrow/>
                public void Add()
                {
                    Total += 2;
                }
            }
            """;

        TranslationResult Result = CSharpVProgram.Translate(CSharpVProgram.Compile(Source));

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        int ExitCode = CSharpVProgram.Verify(Result, out string Output);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.Not.Zero);
        Assert.That(Output, Does.Contain("postcondition"));
    }
}
