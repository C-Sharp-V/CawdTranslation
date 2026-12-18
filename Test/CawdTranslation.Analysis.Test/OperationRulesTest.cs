namespace CSharpV.Cawd.Translation.Analysis.Test;

using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;

[TestFixture]
internal class OperationRulesTest
{
    [Test]
    public void TestTargetThatIsNotATuple()
    {
        const string Source = "public class Holder { public int Get(int x) => x; }";

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        SyntaxTree Tree = Compilation.SyntaxTrees.Single();
        ArrowExpressionClauseSyntax Body = Tree.GetRoot().DescendantNodes().OfType<ArrowExpressionClauseSyntax>().Single();
        IOperation Target = Compilation.GetSemanticModel(Tree).GetOperation(Body.Expression) ?? throw new AssertionException("The expression has no operation.");

        Assert.That(() => OperationRules.GetTargetTuple(Target), Throws.InvalidOperationException.With.Message.EqualTo("The deconstruction target x is not a tuple."));
    }
}
