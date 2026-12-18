namespace CSharpV.Cawd.Translation.Analysis.Test;

using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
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

    [Test]
    public void TestNoComparer()
        => Assert.That(LinqRules.IsDefaultComparer(comparer: null), Is.True);
}
