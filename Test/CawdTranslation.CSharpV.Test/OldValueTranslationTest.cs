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
