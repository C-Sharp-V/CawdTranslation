namespace CSharpV.Cawd.Translation.CSharpV.Test;

using System;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;

// These tests compile programs that use the implies operator with the C#V compiler, translate them, and verify them with Dafny.
[TestFixture]
internal class ImpliesTest
{
    [Test]
    public void TestCompilerIsCSharpV()
    {
        ExpressionSyntax Expression = SyntaxFactory.ParseExpression("a implies b");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Expression.Kind().ToString(), Is.EqualTo("ImpliesExpression"));
        Assert.That(Expression.ContainsDiagnostics, Is.False);
    }

    [Test]
    public void TestExpression()
    {
        const string Source = """
            namespace Sample;

            public static class Logic
            {
                /// <postcondition condition="result == (!a || b)"/>
                /// <nothrow/>
                public static bool Imply(bool a, bool b) => a implies b;

                /// <postcondition condition="result == (!a || !b || c)"/>
                /// <nothrow/>
                public static bool Chain(bool a, bool b, bool c) => a implies b implies c;

                /// <postcondition condition="result == (!(a || b) || (b &amp;&amp; c))"/>
                /// <nothrow/>
                public static bool Mixed(bool a, bool b, bool c) => a || b implies b && c;
            }
            """;

        TranslationResult Result = AssertVerifies(Source);

        Assert.That(Result.DafnyFiles[0].Content, Does.Contain(" ==> "));
    }

    [Test]
    public void TestPrecondition()
    {
        const string Source = """
            namespace Sample;

            public static class Texts
            {
                /// <precondition condition="text != null implies text.Length &gt; 0" cref="System.ArgumentException"/>
                /// <nothrow/>
                public static char First(string? text) => text is null ? 'a' : text[0];
            }
            """;

        _ = AssertVerifies(Source);
    }

    [Test]
    public void TestPostcondition()
    {
        const string Source = """
            namespace Sample;

            public static class Counters
            {
                /// <postcondition condition="flag implies result &gt; 0"/>
                /// <postcondition condition="result &gt; 0 implies flag"/>
                /// <nothrow/>
                public static int Count(bool flag) => flag ? 1 : 0;
            }
            """;

        _ = AssertVerifies(Source);
    }

    [Test]
    public void TestPostconditionNotMet()
    {
        const string Source = """
            namespace Sample;

            public static class Counters
            {
                /// <postcondition condition="flag implies result &gt; 0"/>
                /// <nothrow/>
                public static int Count(bool flag) => flag ? 0 : 1;
            }
            """;

        TranslationResult Result = CSharpVProgram.Translate(CSharpVProgram.Compile(Source));

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        int ExitCode = CSharpVProgram.Verify(Result, out string Output);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.Not.Zero);
        Assert.That(Output, Does.Contain("postcondition"));
    }

    [Test]
    public void TestInvariant()
    {
        const string Source = """
            namespace Sample;

            /// <invariant condition="IsOpen implies Count &gt;= 0"/>
            public class Session
            {
                /// <nothrow/>
                public Session(bool isOpen)
                {
                    IsOpen = isOpen;
                    Count = isOpen ? 0 : -1;
                }

                public bool IsOpen { get; }

                public int Count { get; }
            }
            """;

        _ = AssertVerifies(Source);
    }

    [Test]
    public void TestHoistedRightOperand()
    {
        const string Source = """
            namespace Sample;

            public static class Items
            {
                /// <precondition condition="items.Length &gt; 0" cref="System.ArgumentException"/>
                /// <nothrow/>
                public static int Get(int[] items) => items[0];

                /// <postcondition condition="items.Length == 0 implies result"/>
                /// <nothrow/>
                public static bool IsPositive(int[] items) => items.Length > 0 implies Get(items) > 0;
            }
            """;

        _ = AssertVerifies(Source);
    }

    [Test]
    public void TestLambda()
    {
        const string Source = """
            namespace Sample;

            using System;

            public static class Rules
            {
                /// <nothrow/>
                public static Func<bool, bool, bool> Create() => (a, b) => a implies b;
            }
            """;

        _ = AssertVerifies(Source);
    }

    private static TranslationResult AssertVerifies(string source)
    {
        TranslationResult Result = CSharpVProgram.Translate(CSharpVProgram.Compile(source));

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        int ExitCode = CSharpVProgram.Verify(Result, out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
        return Result;
    }
}
