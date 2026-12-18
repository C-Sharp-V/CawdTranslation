namespace CSharpV.Cawd.Translation.Analysis.Test;

using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using NUnit.Framework;

[TestFixture]
internal class OperationRulesTest
{
    [TestCase("public class Holder { public long Get(double x) => unchecked((long)x); }", true, TestName = "A conversion in an unchecked expression.")]
    [TestCase("public class Holder { public long Get(double x) => unchecked(checked((long)x)); }", false, TestName = "A conversion in a checked expression in an unchecked one.")]
    [TestCase("public class Holder { public System.Func<long> Get(double x) => unchecked(() => (long)x); }", false, TestName = "A conversion in a lambda in an unchecked expression.")]
    [TestCase("public class Holder { public long Get(double x) => (long)x; }", false, TestName = "A conversion outside a checked or unchecked expression.")]
    public void TestIsUnchecked(string source, bool expected)
    {
        Compilation Compilation = Sample.CreateCompilation(source: source);
        CastExpressionSyntax Cast = Compilation.SyntaxTrees.Single().GetRoot().DescendantNodes().OfType<CastExpressionSyntax>().Single();

        Assert.That(OperationRules.IsUnchecked(Cast), Is.EqualTo(expected));
    }

    [Test]
    public void TestIsUncheckedOutsideMember()
        => Assert.That(OperationRules.IsUnchecked(SyntaxFactory.ParseExpression("(long)x")), Is.False);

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

    [TestCase("public long Run() { return Make(); }", "long", TestName = "A returned value.")]
    [TestCase("public async System.Threading.Tasks.Task<long> Run() { await System.Threading.Tasks.Task.Yield(); return Make(); }", "long", TestName = "A returned value of an async method.")]
    [TestCase("public void Run() { long x = Make(); }", "long", TestName = "A local initializer.")]
    [TestCase("public void Run() { Use(Make()); }\nprivate static void Use(long x) { }", "long", TestName = "An argument.")]
    [TestCase("public void Run() { long x; x = Make(); }", "long", TestName = "An assigned value.")]
    [TestCase("public long Field = Make();", "long", TestName = "A field initializer.")]
    [TestCase("public long Property { get; } = Make();", "long", TestName = "A property initializer.")]
    [TestCase("public void Run() { _ = Make() + 1; }", null, TestName = "An operand.")]
    public void TestTargetType(string member, string? expected)
    {
        Compilation Compilation = Sample.CreateCompilation(source: $"public class Probe {{\n{member}\nprivate static int Make() => 1;\n}}");
        SyntaxTree Tree = Compilation.SyntaxTrees.Single();
        InvocationExpressionSyntax Call = Tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>().First(p => p.Expression.ToString() == "Make");
        IOperation Operation = Compilation.GetSemanticModel(Tree).GetOperation(Call) ?? throw new AssertionException("The call has no operation.");
        IOperation Converted = Operation.Parent is IConversionOperation { IsImplicit: true } Conversion ? Conversion : Operation;

        Assert.That(OperationRules.GetTargetType(Converted)?.ToDisplayString(), Is.EqualTo(expected));
    }
}
