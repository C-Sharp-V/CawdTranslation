namespace CSharpV.Cawd.Translation.Analysis.Test;

using System.Linq;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;

[TestFixture]
internal class StatefulPartTest
{
    [TestCase("p + 1", "", TestName = "A built-in operator on a parameter.")]
    [TestCase("-p", "", TestName = "A built-in unary operator.")]
    [TestCase("(long)p", "", TestName = "A built-in conversion.")]
    [TestCase("p > 0 ? p : 0", "", TestName = "A conditional expression.")]
    [TestCase("typeof(int)", "", TestName = "A typeof expression.")]
    [TestCase("(p, p) == (p, 1)", "(p, p) == (p, 1)", TestName = "A comparison of tuples, which is not a binary operation.")]
    [TestCase("Field", "Field", TestName = "A mutable field.")]
    [TestCase("ReadOnlyField + Constant", "", TestName = "A readonly field and a constant.")]
    [TestCase("Auto", "", TestName = "An auto-property without set accessor.")]
    [TestCase("Mutable", "Mutable", TestName = "An auto-property with a set accessor.")]
    [TestCase("Make()", "", TestName = "A call of a pure method that reads no state.")]
    [TestCase("Next()", "Next()", TestName = "A call of a method with an effect.")]
    [TestCase("a.Length", "", TestName = "The length of an array.")]
    [TestCase("a[0]", "a[0]", TestName = "An element of an array.")]
    [TestCase("s + s", "", TestName = "A concatenation of strings.")]
    [TestCase("s == s", "", TestName = "A comparison of strings.")]
    [TestCase("s[^1]", "", TestName = "An index from the end of a string.")]
    [TestCase("s[1..]", "", TestName = "A range of a string.")]
    [TestCase("u == v", "", TestName = "A comparison of records whose fields are compared without state.")]
    [TestCase("m == n", "m == n", TestName = "A comparison of records whose comparison depends on itself.")]
    [TestCase("seq.Count()", "", TestName = "A LINQ call on a sequence parameter.")]
    [TestCase("a.Count()", "a.Count()", TestName = "A LINQ call on an array.")]
    [TestCase("seq.ToList()", "seq.ToList()", TestName = "A materialization to a class.")]
    [TestCase("seq.Concat(seq).Count()", "", TestName = "A chain whose second source is a sequence parameter.")]
    [TestCase("seq.Concat(a).Count()", "seq.Concat(a)", TestName = "A chain whose second source is an array.")]
    public void TestFindStatefulPart(string expression, string expected)
    {
        string Source = $$"""
            #nullable enable
            using System.Collections.Generic;
            using System.Linq;

            namespace My
            {
                public record Point(int X, int Y);
                public record Node(int Value, Node? Next);

                public class Holder
                {
                    public const int Constant = 2;
                    public int Field;
                    public readonly int ReadOnlyField = 1;
                    public int Auto { get; }
                    public int Mutable { get; set; }
                    public static int Make() => 1;
                public int Next() => Field++;
                    public object Probe(int p, int[] a, string s, IEnumerable<int> seq, Point u, Point v, Node m, Node n) => {{expression}};
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source, isLinqReferenced: true);
        using AnalysisServices Services = new(Compilation);
        IMethodSymbol Probe = Compilation.GetTypeByMetadataName("My.Holder")?.GetMembers("Probe").OfType<IMethodSymbol>().Single() ?? throw new AssertionException("The method Probe is not found.");
        MethodDeclarationSyntax Declaration = (MethodDeclarationSyntax)Probe.DeclaringSyntaxReferences.Single().GetSyntax();
        ExpressionSyntax Body = Declaration.ExpressionBody?.Expression ?? throw new AssertionException("The method Probe has no expression body.");
        IOperation Operation = Compilation.GetSemanticModel(Declaration.SyntaxTree).GetOperation(Body) ?? throw new AssertionException("The expression has no operation.");

        Assert.That(Compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error), Is.Empty);

        IOperation? Part = Services.Analysis.FindStatefulPart(Operation, Probe);

        Assert.That(Part?.Syntax.ToString() ?? string.Empty, Is.EqualTo(expected));
    }
}
