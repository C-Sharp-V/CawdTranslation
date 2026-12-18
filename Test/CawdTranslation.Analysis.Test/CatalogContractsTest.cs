namespace CSharpV.Cawd.Translation.Analysis.Test;

using System;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

// The contract catalog embeds the contracts of a fake assembly, whose entries cover the cases of inherited documentation. The types below give these entries
// the members, overrides and interfaces that each case needs.
[TestFixture]
internal class CatalogContractsTest
{
    private const string FakeAssemblyName = "fake0123456789";

    private const string FakeSource = """
        [assembly: System.Reflection.AssemblyVersion("1.0.0.0")]

        namespace Fake0123456789
        {
            public class Target { public void Run() { } public void Unlisted() { } public int UnlistedValue { get; set; } }
            public class Inheriting { public void Run() { } }
            public class Cycle { public void First() { } public void Second() { } }
            public interface ITwo { void Second(); void Third(); }
            public interface IOther { void Other(); }
            public class Implementer : ITwo, IOther { public void Second() { } public void Third() { } public void Other() { } }
            public class MethodBase { public virtual void Run() { } }
            public class MethodDerived : MethodBase { public override void Run() { } }
            public class BothBase { public virtual void Run() { } }
            public interface IBoth { void Run(); }
            public class Both : BothBase, IBoth { public override void Run() { } }
            public class HolderBothBase { public virtual int Value { get; set; } }
            public interface IHolderBoth { int Value { get; set; } }
            public class HolderBoth : HolderBothBase, IHolderBoth { public override int Value { get; set; } }
            public class Completed { public void Run(string value) { } public int Value { get; set; } }
            public class Completing { public void AddException(string value) { } public void RemoveExceptions(string value) { } public void ReplacePreconditions(string value) { } public int Value { get; set; } }
            public class Holder { public int Value { get; set; } }
            public class HolderInheriting { public int Value { get; set; } public int Run { get; set; } }
            public class HolderCycle { public int First { get; set; } public int Second { get; set; } }
            public interface IHolder { int Value { get; set; } int Unlisted { get; } }
            public interface IOtherHolder { int Other { get; set; } }
            public class HolderImplementer : IHolder, IOtherHolder { public int Value { get; set; } public int Unlisted => 0; public int Other { get; set; } }
            public class HolderBase { public virtual int Value { get; set; } }
            public class HolderDerived : HolderBase { public override int Value { get; set; } }
        }
        """;

    private const string MainSource = """
        public class Local { public void Run() { } }
        """;

    private readonly Compilation Compilation;
    private readonly CatalogContracts Catalog;

    public CatalogContractsTest()
    {
        FrameworkDescription Framework = TestFramework.CreateDescription();
        MetadataReference Fake = Sample.CreateImageReference(Sample.CreateCompilation(FakeAssemblyName, FakeSource));

        Compilation = Sample.CreateCompilation(source: MainSource).AddReferences(Fake);

        SourceCompilations Sources = new([Compilation]);
        Catalog = new(Framework, Sources, new ExternalTypes(Framework, Sources, isBuildingFramework: false));
    }

    [TestCase("Target", "Run", false, TestName = "A method that doesn't throw.")]
    [TestCase("Target", "Unlisted", false, TestName = "A method without entry.")]
    [TestCase("Completed", "Run", true, TestName = "A method that may throw an exception that is not an argument exception.")]
    [TestCase("Completing", "AddException", true, TestName = "A local exception added to those of a named member.")]
    [TestCase("Completing", "ReplacePreconditions", true, TestName = "Local preconditions that replace the inherited ones, with the inherited exceptions.")]
    [TestCase("Completing", "RemoveExceptions", false, TestName = "A local NoThrow that removes the inherited exceptions.")]
    [TestCase("Inheriting", "Run", false, TestName = "The contract of a named member that doesn't throw.")]
    [TestCase("Cycle", "First", false, TestName = "A chain that comes back to a member already queried.")]
    [TestCase("Implementer", "Second", false, TestName = "The contract of the interface member that a method implements.")]
    [TestCase("Implementer", "Other", false, TestName = "A method that inherits from an interface member without entry.")]
    [TestCase("MethodDerived", "Run", false, TestName = "The contract of the method that a method overrides.")]
    [TestCase("Both", "Run", false, TestName = "A method that overrides a base method and implements an interface method.")]
    public void TestMethodCanThrow(string typeName, string methodName, bool expected)
        => Assert.That(Catalog.FrameworkMethodCanThrow(GetMember<IMethodSymbol>(typeName, methodName)), Is.EqualTo(expected));

    [TestCase("Completed", "Value", true, false, TestName = "A property whose getter may throw and whose setter doesn't.")]
    [TestCase("Completing", "Value", true, true, TestName = "A getter that inherits the exceptions of a named property, and a setter that adds its own.")]
    [TestCase("Target", "UnlistedValue", false, false, TestName = "A property without entry.")]
    [TestCase("HolderInheriting", "Value", false, false, TestName = "The contract of a named property.")]
    [TestCase("HolderInheriting", "Run", false, false, TestName = "A property that names a member that is not a property.")]
    [TestCase("HolderCycle", "First", false, false, TestName = "A chain of properties that comes back to a property already queried.")]
    [TestCase("HolderImplementer", "Value", false, false, TestName = "The contract of the interface property that a property implements.")]
    [TestCase("HolderImplementer", "Other", false, false, TestName = "A property that inherits from an interface property without entry.")]
    [TestCase("HolderDerived", "Value", false, false, TestName = "The contract of the property that a property overrides.")]
    [TestCase("HolderBoth", "Value", false, false, TestName = "A property that overrides a base property and implements an interface property.")]
    public void TestAccessorCanThrow(string typeName, string propertyName, bool isGetterExpected, bool isSetterExpected)
    {
        IPropertySymbol Property = GetMember<IPropertySymbol>(typeName, propertyName);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Catalog.FrameworkMethodCanThrow(Property.GetMethod ?? throw new AssertionException("No get accessor.")), Is.EqualTo(isGetterExpected));
        Assert.That(Catalog.FrameworkMethodCanThrow(Property.SetMethod ?? throw new AssertionException("No set accessor.")), Is.EqualTo(isSetterExpected));
    }

    [Test]
    public void TestMethodOfCompilation()
        => Assert.That(Catalog.FrameworkMethodCanThrow(GetMember<IMethodSymbol>("Local", "Run", isFake: false)), Is.False);

    [TestCase("M:System.String.Substring(System.Int32)", false, TestName = "A framework function.")]
    [TestCase("M:System.Text.StringBuilder.Clear", false, TestName = "A method of a type of the framework whose assembly has no contracts.")]
    [TestCase("M:System.Collections.Generic.List`1.RemoveAt(System.Int32)", false, TestName = "A method of the framework without entry.")]
    [TestCase("M:System.Version.Parse(System.String)", false, TestName = "A method of the framework whose contract has only a precondition.")]
    public void TestFrameworkMethodCanThrow(string methodId, bool expected)
    {
        IMethodSymbol Method = DocumentationCommentId.GetFirstSymbolForDeclarationId(methodId, Compilation) as IMethodSymbol ?? throw new AssertionException($"The method {methodId} is not found.");

        Assert.That(Catalog.FrameworkMethodCanThrow(Method), Is.EqualTo(expected));
    }

    private TSymbol GetMember<TSymbol>(string typeName, string memberName, bool isFake = true)
        where TSymbol : ISymbol
    {
        string FullName = isFake ? $"Fake0123456789.{typeName}" : typeName;
        INamedTypeSymbol Type = Compilation.GetTypeByMetadataName(FullName) ?? throw new AssertionException($"The type {FullName} is not found.");

        return Type.GetMembers(memberName).OfType<TSymbol>().Single();
    }
}
