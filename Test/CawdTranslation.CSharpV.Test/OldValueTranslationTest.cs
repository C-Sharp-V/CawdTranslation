namespace CSharpV.Cawd.Translation.CSharpV.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;

// These tests compile programs that use the old operator with the C#V compiler and translate them, without Dafny, so that they run with the fast tests.
[TestFixture]
internal class OldValueTranslationTest
{
    [Test]
    public void TestCompilerIsCSharpV()
    {
        CSharpParseOptions Options = CSharpParseOptions.Default.WithFeatures([new KeyValuePair<string, string>("csharpv-postcondition", "true")]);
        ExpressionSyntax Expression = SyntaxFactory.ParseExpression("Count == old Count + 1", options: Options);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Expression.DescendantNodes().Select(p => p.Kind().ToString()), Does.Contain("OldExpression"));
        Assert.That(Expression.ContainsDiagnostics, Is.False);
    }

    [TestCase("public class Counter { public int Total; /// <postcondition condition=\"Total == old Total + 1\"/>\npublic void Add() { Total++; } }", true, TestName = "The old value of a field.")]
    [TestCase("public static class Counters { /// <postcondition condition=\"x == old x + 1\"/>\npublic static void Increment(ref int x) { x++; } }", false, TestName = "The old value of a ref parameter, which is its incoming value.")]
    public void TestOldValue(string declaration, bool isOldWritten)
    {
        string Source = $"namespace Sample;\n\n{declaration}";

        TranslationResult Result = CSharpVProgram.Translate(CSharpVProgram.Compile(Source));

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        Assert.That(Result.DafnyFiles[0].Content, isOldWritten ? Does.Contain("old(") : Does.Not.Contain("old("));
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

    // The elements of a collection on entry.
    [TestCase("Proof.HasSameElements(items, old items.Content)")]
    [TestCase("items.SequenceEqual(old items.Content)")]
    [TestCase("(old items.Content).Contains(1)")]
    [TestCase("old items.Content is var before &amp;&amp; Proof.ForAll(0, before.Count, i => items[i] == before[i])")]
    public void TestOldContent(string condition)
    {
        TranslationResult Result = TranslateArrayMethod(condition);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        Assert.That(Result.DafnyFiles.Select(p => p.Content), Has.Some.Match(@"old\(p_[0-9a-f]+\[\.\.\]\)"));
    }

    // A sort is proved without a loop invariant: each function states with the helpers what it does. The elements of an array that has not changed are the same
    // sequence, otherwise the elements moved after the call of IndexOfMax would not be known to be those on entry.
    [Test]
    [Category("Contracts")]
    public void TestSort()
    {
        const string Source = """
            namespace Sample;

            using System.Linq;

            public static class Sorter
            {
                /// <nothrow/>
                /// <postcondition condition="Proof.ForAllPairs(items, (x, y) => x &lt;= y)"/>
                /// <postcondition condition="Proof.HasSameElements(items, old items.Content)"/>
                public static void Sort(int[] items) => SortFirst(items, items.Length, int.MaxValue);

                /// <precondition condition="0 &lt;= n &amp;&amp; n &lt;= items.Length" cref="System.ArgumentException"/>
                /// <precondition condition="items.Take(n).All(x => x &lt;= bound)" cref="System.ArgumentException"/>
                /// <nothrow/>
                /// <postcondition condition="items.Take(n).All(x => x &lt;= bound)"/>
                /// <postcondition condition="Proof.ForAllPairs(items.Take(n), (x, y) => x &lt;= y)"/>
                /// <postcondition condition="Proof.HasSameElements(items, old items.Content)"/>
                /// <postcondition condition="old items.Content is var before &amp;&amp; Proof.ForAll(n, items.Length, i => items[i] == before[i])"/>
                private static void SortFirst(int[] items, int n, int bound)
                {
                    if (n <= 1)
                        return;

                    int Best = IndexOfMax(items, n);
                    int Max = items[Best];

                    items[Best] = items[n - 1];
                    items[n - 1] = Max;
                    SortFirst(items, n - 1, Max);
                }

                /// <precondition condition="1 &lt;= n &amp;&amp; n &lt;= items.Length" cref="System.ArgumentException"/>
                /// <nothrow/>
                /// <postcondition condition="0 &lt;= result &amp;&amp; result &lt; n &amp;&amp; Proof.ForAll(0, n, i => items[i] &lt;= items[result])"/>
                /// <postcondition condition="Proof.IsUnmodified(items)"/>
                private static int IndexOfMax(int[] items, int n)
                {
                    if (n == 1)
                        return 0;

                    int Best = IndexOfMax(items, n - 1);

                    return items[Best] >= items[n - 1] ? Best : n - 1;
                }
            }
            """;

        _ = CSharpVProgram.AssertVerifies(Source);
    }

    // The caller keeps what it knew of all the elements, in whatever order they are.
    [TestCase("items[1] = First;", 0)]
    [TestCase("items[1] = items[0];", 1)]
    [Category("Contracts")]
    public void TestSameElements(string statement, int errorCount)
    {
        string Source = $$"""
            namespace Sample;

            using System.Linq;

            public static class Arrays
            {
                /// <precondition condition="items.Length &gt;= 2" cref="System.ArgumentException"/>
                /// <postcondition condition="Proof.HasSameElements(items, old items.Content)"/>
                /// <nothrow/>
                public static void Swap(int[] items)
                {
                    int First = items[0];

                    items[0] = items[1];
                    {{statement}}
                }

                /// <precondition condition="items.Length &gt;= 2 &amp;&amp; items.All(x => x &gt; 0)" cref="System.ArgumentException"/>
                /// <postcondition condition="items.All(x => x &gt; 0)"/>
                /// <nothrow/>
                public static void Use(int[] items)
                    => Swap(items);
            }
            """;

        TranslationResult Result = CSharpVProgram.Translate(CSharpVProgram.Compile(Source));

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        _ = CSharpVProgram.Verify(Result, out string Output);

        Assert.That(Output, Does.Contain($"{errorCount} error"), Output);
    }

    [TestCase("old (items.Content is var before) &amp;&amp; before.Count == 0", "CAWD6017: The variable before is declared in an old value, and used outside of it.")]
    public void TestUnsupportedOldContent(string condition, string expected)
        => Assert.That(TranslateArrayMethod(condition).UnsupportedFeature.Message, Is.EqualTo(expected));

    private static TranslationResult TranslateArrayMethod(string condition)
        => CSharpVProgram.Translate(CSharpVProgram.Compile($$"""
            namespace Sample;

            using System.Linq;

            public static class Arrays
            {
                /// <postcondition condition="{{condition}}"/>
                /// <nothrow/>
                public static void Keep(int[] items)
                {
                }
            }
            """));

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
