namespace CSharpV.Cawd.Translation.Analysis.Test;

using System;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;

[TestFixture]
internal sealed class LocalFunctionCapturesTest : IDisposable
{
    private const string Source = """
        public class Holder
        {
            private int Field;

            public int Run(int a, int b)
            {
                int c = a + 1;
                int d;
                d = 2;

                int First(int x) => x + a + Second(x) + c;
                int Second(int y) => y > 0 ? First(y - 1) + b : 0;
                int UsesField() => Field + Recursive(1);
                int Recursive(int n) => n > 0 ? Recursive(n - 1) : 0;
                int CallsUsesField() => UsesField();
                static int Alone(int n) => n;
                int Assigned() => d;

                return First(1) + CallsUsesField() + Alone(1) + Assigned();
            }
        }
        """;

    private readonly Compilation Compilation = Sample.CreateCompilation(source: Source);
    private readonly AnalysisServices Services;
    private readonly LocalFunctionCaptures Captures;

    public LocalFunctionCapturesTest()
    {
        Services = new(Compilation);
        Captures = new(Services.Sources, Services.Analysis);
    }

    [Test]
    public void TestCapturedVariables()
    {
        IMethodSymbol First = GetLocalFunction("First");

        Assert.That(Captures.GetCapturedVariables(First).Select(p => p.Name), Is.EqualTo(["a", "b", "c"]), "Second, which First calls and which calls First, captures b.");
    }

    [Test]
    public void TestCaptureInFieldInitializer()
    {
        const string FieldSource = "public class Holder { public System.Func<int, int> Twice = x => { int Inner() => x * 2; return Inner(); }; }";

        Compilation FieldCompilation = Sample.CreateCompilation(source: FieldSource);
        using AnalysisServices FieldServices = new(FieldCompilation);
        LocalFunctionCaptures FieldCaptures = new(FieldServices.Sources, FieldServices.Analysis);

        Assert.That(FieldCaptures.GetCapturedVariables(GetLocalFunction(FieldCompilation, "Inner")).Select(p => p.Name), Is.EqualTo(["x"]), "The parameter of a lambda in a field initializer.");
    }

    [Test]
    public void TestAssignedVariable()
    {
        IMethodSymbol Assigned = GetLocalFunction("Assigned");

        Assert.That(() => Captures.GetCapturedVariables(Assigned), Throws.TypeOf<UnsupportedException>().With.Message.EqualTo("CAWD2017: The local function Assigned captures the variable d, which is not initialized in its declaration, or is assigned."));
    }

    [TestCase("UsesField", false, TestName = "A local function that uses this.")]
    [TestCase("CallsUsesField", false, TestName = "A local function that calls a local function that uses this.")]
    [TestCase("Recursive", true, TestName = "A recursive local function that doesn't use this.")]
    [TestCase("Alone", true, TestName = "A static local function.")]
    public void TestStaticLocalFunction(string name, bool expected)
        => Assert.That(Captures.IsStaticLocalFunction(GetLocalFunction(name)), Is.EqualTo(expected));

    public void Dispose()
        => Services.Dispose();

    private IMethodSymbol GetLocalFunction(string name)
        => GetLocalFunction(Compilation, name);

    private static IMethodSymbol GetLocalFunction(Compilation compilation, string name)
    {
        SyntaxTree Tree = compilation.SyntaxTrees.Single();
        LocalFunctionStatementSyntax Declaration = Tree.GetRoot().DescendantNodes().OfType<LocalFunctionStatementSyntax>().Single(p => p.Identifier.ValueText == name);

        return compilation.GetSemanticModel(Tree).GetDeclaredSymbol(Declaration) as IMethodSymbol ?? throw new AssertionException($"The local function {name} has no symbol.");
    }
}
