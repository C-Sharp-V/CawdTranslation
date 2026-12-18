namespace CSharpV.Cawd.Translation.Analysis.Test;

using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class ThrowingTest
{
    private const string Source = """
        public class Holder
        {
            public int Length(int[] a) { return a.Length; }
            public int Value(int? x) { return x.HasValue ? x.Value : 0; }
        }
        """;

    [TestCase("System.Collections.Frozen.FrozenDictionary", "ToFrozenDictionary", true, TestName = "ToFrozenDictionary throws for two equal keys.")]
    [TestCase("System.Collections.Frozen.FrozenSet", "ToFrozenSet", false, TestName = "ToFrozenSet doesn't throw.")]
    public void TestFrozenCreation(string typeName, string methodName, bool expected)
    {
        Compilation Compilation = Sample.CreateCompilation(source: Source, isLinqReferenced: true);
        using AnalysisServices Services = new(Compilation);
        INamedTypeSymbol Type = Compilation.GetTypeByMetadataName(typeName) ?? throw new KeyNotFoundException($"The type {typeName} is not found.");
        IMethodSymbol Method = Type.GetMembers(methodName).OfType<IMethodSymbol>().First(LinqRules.IsFrozenCreation);

        Assert.That(Services.Analysis.CanThrow(Method), Is.EqualTo(expected));
    }

    [TestCase("Length", TestName = "The length of an array.")]
    [TestCase("Value", TestName = "The members of a nullable value type.")]
    public void TestPropertyThatCannotThrow(string methodName)
    {
        Compilation Compilation = Sample.CreateCompilation(source: Source);
        using AnalysisServices Services = new(Compilation);
        IMethodSymbol Method = Compilation.GetTypeByMetadataName("Holder")?.GetMembers(methodName).OfType<IMethodSymbol>().Single() ?? throw new KeyNotFoundException($"The method {methodName} is not found.");

        Assert.That(Services.Analysis.BodyCanThrow(Method), Is.False);
    }
}
