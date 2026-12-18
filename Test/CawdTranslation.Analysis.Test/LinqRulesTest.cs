namespace CSharpV.Cawd.Translation.Analysis.Test;

using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using NUnit.Framework;

[TestFixture]
internal class LinqRulesTest
{
    [TestCase("System.StringComparer.Ordinal", true, TestName = "The ordinal string comparer.")]
    [TestCase("System.StringComparer.OrdinalIgnoreCase", false, TestName = "Another string comparer.")]
    [TestCase("null", true, TestName = "A null comparer.")]
    public void TestDefaultComparer(string comparer, bool expected)
    {
        string Source = $"public class Holder {{ public System.Collections.Generic.IEqualityComparer<string>? Get() => {comparer}; }}";

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        SyntaxTree Tree = Compilation.SyntaxTrees.Single();
        ArrowExpressionClauseSyntax Body = Tree.GetRoot().DescendantNodes().OfType<ArrowExpressionClauseSyntax>().Single();
        IOperation Comparer = Compilation.GetSemanticModel(Tree).GetOperation(Body.Expression)?.Parent ?? throw new AssertionException("The expression has no converted operation.");

        Assert.That(LinqRules.IsDefaultComparer(Comparer), Is.EqualTo(expected));
    }

    [TestCase("seq.Select(x => x)", null, TestName = "Select with a lambda that takes an element.")]
    [TestCase("seq.Select((x, i) => x + i)", "CAWD5030: The overload of the LINQ method Select in seq.Select((x, i) => x + i) is not supported.", TestName = "Select with a lambda that takes the index.")]
    [TestCase("seq.Where(x => x > 0)", null, TestName = "Where with a predicate.")]
    [TestCase("seq.Append(1)", null, TestName = "Append.")]
    [TestCase("words.Contains(\"a\", null)", "CAWD5030: The overload of the LINQ method Contains in words.Contains(\"a\", null) is not supported.", TestName = "Contains with a comparer.")]
    [TestCase("seq.Skip(1)", null, TestName = "Skip with a count.")]
    [TestCase("seq.Take(1..2)", "CAWD5030: The overload of the LINQ method Take in seq.Take(1..2) is not supported.", TestName = "Take with a range.")]
    [TestCase("seq.Reverse()", null, TestName = "Reverse.")]
    [TestCase("seq.Count()", null, TestName = "Count without a predicate.")]
    [TestCase("seq.Count(x => x > 0)", null, TestName = "Count with a predicate.")]
    [TestCase("seq.FirstOrDefault(1)", "CAWD5030: The overload of the LINQ method FirstOrDefault in seq.FirstOrDefault(1) is not supported.", TestName = "FirstOrDefault with a default value.")]
    [TestCase("seq.SequenceEqual(seq)", null, TestName = "SequenceEqual without a comparer.")]
    [TestCase("seq.SequenceEqual(seq, null)", null, TestName = "SequenceEqual with the default comparer.")]
    [TestCase("words.SequenceEqual(words, System.StringComparer.OrdinalIgnoreCase)", "CAWD5030: The overload of the LINQ method SequenceEqual in words.SequenceEqual(words, System.StringComparer.OrdinalIgnoreCase) is not supported.", TestName = "SequenceEqual with another comparer.")]
    [TestCase("seq.Sum()", null, TestName = "Sum of integers.")]
    [TestCase("seq.Sum(x => (long)x)", null, TestName = "Sum of long integers given by a selector.")]
    [TestCase("reals.Sum()", "CAWD5030: The overload of the LINQ method Sum in reals.Sum() is not supported.", TestName = "Sum of floating-point numbers.")]
    [TestCase("seq.MaxBy(x => x)", null, TestName = "MaxBy with an integer key.")]
    [TestCase("seq.MaxBy(x => x.ToString())", "CAWD5030: The overload of the LINQ method MaxBy in seq.MaxBy(x => x.ToString()) is not supported.", TestName = "MaxBy with a string key.")]
    [TestCase("seq.MaxBy(x => x, null)", "CAWD5030: The overload of the LINQ method MaxBy in seq.MaxBy(x => x, null) is not supported.", TestName = "MaxBy with a comparer.")]
    [TestCase("seq.Aggregate((x, y) => x + y)", null, TestName = "Aggregate without a seed.")]
    [TestCase("seq.ToList()", null, TestName = "A materialization.")]
    [TestCase("seq.Distinct()", "CAWD5030: The LINQ method Distinct is not supported.", TestName = "A method that is not supported.")]
    [TestCase("Enumerable.Count(seq)", "CAWD5030: The LINQ call Enumerable.Count(seq) is not written in its reduced form.", TestName = "A call not written in its reduced form.")]
    [TestCase("(seq).Count()", null, TestName = "A source in parentheses.")]
    [TestCase("seq?.Count()", "CAWD5030: The LINQ call .Count() is not written in its reduced form.", TestName = "A call after a conditional access.")]
    public void TestCheckLinqCall(string expression, string? expected)
    {
        Compilation Compilation = Sample.CreateCompilation(source: CreateSource(expression), isLinqReferenced: true);
        IInvocationOperation Invocation = GetInvocation(Compilation);

        if (expected is null)
            Assert.That(() => LinqRules.CheckLinqCall(Invocation), Throws.Nothing);
        else
            Assert.That(() => LinqRules.CheckLinqCall(Invocation), Throws.TypeOf<UnsupportedException>().With.Message.EqualTo(expected));
    }

    [TestCase("seq.ToFrozenSet()", true, TestName = "ToFrozenSet.")]
    [TestCase("seq.ToFrozenDictionary(x => x)", true, TestName = "ToFrozenDictionary with a key selector.")]
    [TestCase("FrozenSet.ToFrozenSet(seq)", true, TestName = "ToFrozenSet not written in its reduced form.")]
    [TestCase("pairs.ToFrozenDictionary()", false, TestName = "ToFrozenDictionary of key and value pairs.")]
    [TestCase("seq.ToHashSet()", false, TestName = "Another extension method.")]
    [TestCase("seq.GetHashCode()", false, TestName = "A method that is not an extension method.")]
    public void TestFrozenCreation(string expression, bool expected)
    {
        Compilation Compilation = Sample.CreateCompilation(source: CreateSource(expression), isLinqReferenced: true);
        IInvocationOperation Invocation = GetInvocation(Compilation);

        Assert.That(LinqRules.IsFrozenCreation(Invocation.TargetMethod), Is.EqualTo(expected));
    }

    [TestCase("seq.Count()", "Count", TestName = "The name of the method of a call.")]
    [TestCase("seq?.Count()", ".Count()", TestName = "The whole call after a conditional access.")]
    public void TestLinqCounterpart(string expression, string expected)
    {
        string Source = CreateSource(expression);
        Compilation Compilation = Sample.CreateCompilation(source: Source, isLinqReferenced: true);
        IInvocationOperation Invocation = GetInvocation(Compilation);

        Counterpart Result = LinqRules.GetLinqCounterpart(Invocation);

        Assert.That(Source.Substring(Result.Span.Start, Result.Span.Length), Is.EqualTo(expected));
    }

    [TestCase("seq.Select(x => x).Count()", true, TestName = "A lambda given to a LINQ call.")]
    [TestCase("Apply(x => x)", false, TestName = "A lambda given to another method.")]
    [TestCase("(System.Func<int, int>)(x => x)", false, TestName = "A lambda that is not an argument.")]
    public void TestLinqLambda(string expression, bool expected)
    {
        Compilation Compilation = Sample.CreateCompilation(source: CreateSource(expression), isLinqReferenced: true);
        SyntaxTree Tree = Compilation.SyntaxTrees.Single();
        LambdaExpressionSyntax Lambda = Tree.GetRoot().DescendantNodes().OfType<LambdaExpressionSyntax>().Single();

        Assert.That(LinqRules.IsLinqLambda(Lambda, Compilation.GetSemanticModel(Tree)), Is.EqualTo(expected));
    }

    [TestCase("System.StringComparer.Ordinal", true, TestName = "The ordinal comparer, without conversion.")]
    [TestCase("(System.Collections.Generic.IEqualityComparer<string>)System.StringComparer.Ordinal", false, TestName = "The ordinal comparer with an explicit conversion.")]
    [TestCase("My.StringComparer.Ordinal", false, TestName = "A property named Ordinal of another type.")]
    public void TestOrdinalComparerExpression(string comparer, bool expected)
    {
        string Source = $$"""
            namespace My
            {
                public class StringComparer
                {
                    public static object Ordinal => new();
                }

                public class Holder
                {
                    public object Get() => {{comparer}};
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        SyntaxTree Tree = Compilation.SyntaxTrees.Single();
        ArrowExpressionClauseSyntax Body = Tree.GetRoot().DescendantNodes().OfType<ArrowExpressionClauseSyntax>().Last();
        IOperation Comparer = Compilation.GetSemanticModel(Tree).GetOperation(Body.Expression) ?? throw new AssertionException("The expression has no operation.");

        Assert.That(LinqRules.IsDefaultComparer(Comparer), Is.EqualTo(expected));
    }

    [Test]
    public void TestNoComparer()
        => Assert.That(LinqRules.IsDefaultComparer(comparer: null), Is.True);

    private static string CreateSource(string expression)
        => $$"""
            using System.Collections.Frozen;
            using System.Collections.Generic;
            using System.Linq;

            public class Holder
            {
                public object? Probe(IEnumerable<int> seq, IEnumerable<string> words, IEnumerable<double> reals, IEnumerable<KeyValuePair<int, int>> pairs) => {{expression}};

                private static int Apply(System.Func<int, int> f) => f(0);
            }
            """;

    // The first call of the expression body of Probe, the outer call unless it follows a conditional access.
    private static IInvocationOperation GetInvocation(Compilation compilation)
    {
        SyntaxTree Tree = compilation.SyntaxTrees.Single();
        ArrowExpressionClauseSyntax Body = Tree.GetRoot().DescendantNodes().OfType<ArrowExpressionClauseSyntax>().First();
        InvocationExpressionSyntax Call = Body.Expression.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>().First();
        Diagnostic[] ErrorList = [.. compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error)];

        return ErrorList.Length > 0
            ? throw new AssertionException($"The program doesn't compile: {ErrorList[0]}")
            : compilation.GetSemanticModel(Tree).GetOperation(Call) as IInvocationOperation ?? throw new AssertionException("The expression is not a call.");
    }
}
