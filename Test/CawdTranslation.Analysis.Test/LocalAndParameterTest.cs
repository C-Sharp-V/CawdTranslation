namespace CSharpV.Cawd.Translation.Analysis.Test;

using System.Linq;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class LocalAndParameterTest
{
    private const string Source = """
        #nullable enable
        using System.Collections.Generic;
        using System.Linq;

        public class Holder
        {
            public int Run(int[] items, (int, int)[] pairs)
            {
                int initialized = 1;
                int assigned = 2;
                assigned = 3;
                int declared;
                declared = 4;
                int total = 0;

                foreach (int item in items)
                    total += item;

                foreach ((int x, int y) in pairs)
                    total += x + y;

                foreach (var (z, w) in pairs)
                    total += z + w;

                try
                {
                    total++;
                }
                catch (System.Exception error)
                {
                    total += error.HResult;
                }

                _ = int.TryParse("1", out int parsed);
                return initialized + assigned + declared + total + parsed;
            }

            public void Sequences(IEnumerable<int> a, IEnumerable<int>? b, ref IEnumerable<int> c, List<int> e, params IEnumerable<int> d)
            {
                void Local(IEnumerable<int> f) { }
                Local(a);
                _ = a.Count();
            }

            public Holder(IEnumerable<int> g) { }
        }
        """;

    private readonly Compilation Compilation = Sample.CreateCompilation(source: Source, isLinqReferenced: true);

    [TestCase("initialized", true, TestName = "A local initialized in its declaration.")]
    [TestCase("assigned", false, TestName = "A local assigned after its declaration.")]
    [TestCase("declared", false, TestName = "A local not initialized in its declaration.")]
    [TestCase("total", false, TestName = "A local changed by a compound assignment.")]
    [TestCase("item", true, TestName = "A foreach variable.")]
    [TestCase("x", true, TestName = "A variable of a foreach deconstruction.")]
    [TestCase("z", true, TestName = "A variable of a foreach deconstruction with var.")]
    [TestCase("error", true, TestName = "A catch variable.")]
    [TestCase("parsed", false, TestName = "An out variable.")]
    public void TestUnchangedLocal(string name, bool expected)
    {
        using AnalysisServices Services = new(Compilation);
        IMethodSymbol Run = GetMethod("Run");
        SyntaxTree Tree = Compilation.SyntaxTrees.Single();
        SemanticModel Model = Compilation.GetSemanticModel(Tree);
        ILocalSymbol Local = Tree.GetRoot().DescendantNodes().Select(p => Model.GetDeclaredSymbol(p)).OfType<ILocalSymbol>().First(p => p.Name == name);

        Assert.That(Services.Analysis.IsUnchangedLocal(Run, Local), Is.EqualTo(expected));
    }

    [TestCase("a", true, TestName = "A parameter of type IEnumerable<T>.")]
    [TestCase("b", false, TestName = "A parameter that can be null.")]
    [TestCase("c", false, TestName = "A ref parameter.")]
    [TestCase("d", false, TestName = "A params parameter.")]
    [TestCase("e", false, TestName = "A parameter of another collection type.")]
    [TestCase("f", false, TestName = "A parameter of a local function.")]
    [TestCase("g", true, TestName = "A parameter of a constructor.")]
    public void TestSequenceParameter(string name, bool expected)
    {
        using AnalysisServices Services = new(Compilation);
        SyntaxTree Tree = Compilation.SyntaxTrees.Single();
        SemanticModel Model = Compilation.GetSemanticModel(Tree);
        IParameterSymbol Parameter = Tree.GetRoot().DescendantNodes().Select(p => Model.GetDeclaredSymbol(p)).OfType<IParameterSymbol>().First(p => p.Name == name);

        Assert.That(Services.Analysis.IsSequenceParameter(Parameter), Is.EqualTo(expected));
    }

    [Test]
    public void TestParameterOfExternalMethod()
    {
        using AnalysisServices Services = new(Compilation);
        IMethodSymbol Count = Compilation.GetTypeByMetadataName("System.Linq.Enumerable")?.GetMembers("Count").OfType<IMethodSymbol>().First(p => p.Parameters.Length == 1) ?? throw new AssertionException("The method Count is not found.");

        Assert.That(Services.Analysis.IsSequenceParameter(Count.Parameters[0]), Is.False);
    }

    private IMethodSymbol GetMethod(string name)
        => Compilation.GetTypeByMetadataName("Holder")?.GetMembers(name).OfType<IMethodSymbol>().Single() ?? throw new AssertionException($"The method {name} is not found.");
}
