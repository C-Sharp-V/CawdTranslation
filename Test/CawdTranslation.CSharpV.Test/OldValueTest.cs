namespace CSharpV.Cawd.Translation.CSharpV.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;

// These tests compile programs that use the old operator with the C#V compiler, translate them, and verify them with Dafny.
[TestFixture]
[Category("Features")]
internal class OldValueTest
{
    private const string OldText = "old(";

    [Test]
    public void TestCompilerIsCSharpV()
    {
        CSharpParseOptions Options = CSharpParseOptions.Default.WithFeatures([new KeyValuePair<string, string>("csharpv-postcondition", "true")]);
        ExpressionSyntax Expression = SyntaxFactory.ParseExpression("Count == old Count + 1", options: Options);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Expression.DescendantNodes().Select(p => p.Kind().ToString()), Does.Contain("OldExpression"));
        Assert.That(Expression.ContainsDiagnostics, Is.False);
    }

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

    [TestCase("public int Total = 10;", "Total == old Total + start", "old Total")]
    [TestCase("public readonly int Limit = 10;", "Limit == old Limit", "old Limit")]
    [TestCase("public static int Shared;", "Shared == old Shared", "old Shared")]
    public void TestConstructor(string field, string condition, string old)
    {
        string Source = $$"""
            namespace Sample;

            public class Counter
            {
                {{field}}

                /// <postcondition condition="{{condition}}"/>
                public Counter(int start)
                {
                }
            }
            """;

        TranslationResult Result = CSharpVProgram.Translate(CSharpVProgram.Compile(Source));

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Unsupported));
        Assert.That(Result.UnsupportedFeature.Message, Is.EqualTo($"CAWD6009: The old value {old} in a postcondition of Sample.Counter.Counter(int) reads mutable state or uses this."));
    }

    [Test]
    public void TestStructureConstructor()
    {
        const string Source = """
            namespace Sample;

            public readonly struct Point
            {
                /// <postcondition condition="X == old X + x"/>
                public Point(int x)
                {
                    X = x;
                }

                public int X { get; }
            }
            """;

        TranslationResult Result = CSharpVProgram.Translate(CSharpVProgram.Compile(Source));

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Unsupported));
        Assert.That(Result.UnsupportedFeature.Message, Is.EqualTo("CAWD6009: The old value old X in a postcondition of Sample.Point.Point(int) reads mutable state or uses this."));
    }

    [TestCase("old result == 0")]
    [TestCase("old (old Total) == 0")]
    [TestCase("old value == 0")]
    [TestCase("values.All(i => old i == 0)")]
    [TestCase("old null == null")]
    [TestCase("Total is int old")]
    [TestCase("nameof(old Total) == string.Empty")]
    [TestCase("Total == old -Total")]
    [TestCase("Total == old")]
    public void TestInvalidCondition(string condition)
    {
        string Source = $$"""
            namespace Sample;

            using System.Linq;

            public class Counter
            {
                public int Total;

                /// <postcondition condition="{{condition}}"/>
                /// <nothrow/>
                public int Add(int[] values, out int value)
                {
                    value = 0;
                    return Total;
                }
            }
            """;

        TranslationResult Result = CSharpVProgram.Translate(CSharpVProgram.Compile(Source));

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Unsupported));
        Assert.That(Result.UnsupportedFeature.Message, Is.EqualTo($"CAWD6001: The condition {condition} of the postcondition tag of Sample.Counter.Add(int[], out int) is not valid."));
    }
}
