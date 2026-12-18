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

    [TestCase("public void Run() { try { } catch { throw; } }", true, TestName = "A throw statement without expression.")]
    [TestCase("public void Run(string? s) { if (s is null) throw new System.ArgumentNullException(nameof(s)); }", false, TestName = "A throw of a type derived from ArgumentException.")]
    [TestCase("public void Run() => throw new System.InvalidOperationException();", true, TestName = "A throw expression of another exception.")]
    public void TestBodyCanThrow(string member, bool expected)
    {
        Compilation Compilation = Sample.CreateCompilation(source: $"public class Probe {{ {member} }}");
        using AnalysisServices Services = new(Compilation);
        IMethodSymbol Method = Compilation.GetTypeByMetadataName("Probe")?.GetMembers("Run").OfType<IMethodSymbol>().Single() ?? throw new KeyNotFoundException("The method Run is not found.");

        Assert.That(Services.Analysis.BodyCanThrow(Method), Is.EqualTo(expected));
    }

    [TestCase("/// <nothrow/>\npublic virtual void Run() { }", false, TestName = "An empty nothrow element.")]
    [TestCase("/// <nothrow></nothrow>\npublic virtual void Run() { }", false, TestName = "A nothrow element with a start and an end tag.")]
    [TestCase("/// <summary>Runs.</summary>\npublic virtual void Run() { }", true, TestName = "A virtual method without nothrow tag.")]
    public void TestNoThrowTag(string member, bool expected)
    {
        Compilation Compilation = Sample.CreateCompilation(source: $"public class Probe {{\n{member}\n}}");
        using AnalysisServices Services = new(Compilation);
        IMethodSymbol Method = Compilation.GetTypeByMetadataName("Probe")?.GetMembers("Run").OfType<IMethodSymbol>().Single() ?? throw new KeyNotFoundException("The method Run is not found.");

        Assert.That(Services.Analysis.CanThrow(Method), Is.EqualTo(expected));
    }
}
