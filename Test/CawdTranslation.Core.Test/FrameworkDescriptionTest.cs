namespace CSharpV.Cawd.Translation.Core.Test;

using System;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class FrameworkDescriptionTest
{
    private readonly Compilation Compilation = Sample.CreateCompilation();
    private readonly FrameworkDescription Framework = TestFramework.CreateDescription();

    [Test]
    public void TestCatalogVersion()
        => Assert.That(Framework.CatalogVersion, Is.EqualTo(TestFramework.CatalogVersion));

    [Test]
    public void TestTryGetType()
    {
        INamedTypeSymbol List = GetType("System.Collections.Generic.List`1");
        INamedTypeSymbol IntList = List.Construct(Compilation.GetSpecialType(SpecialType.System_Int32));

        bool IsListDeclared = Framework.TryGetType(IntList, out ManifestType? DeclaredList);
        bool IsRandomDeclared = Framework.TryGetType(GetType("System.Random"), out ManifestType? DeclaredRandom);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(IsListDeclared, Is.True);
        Assert.That(DeclaredList?.Id, Is.EqualTo(TestFramework.ListId));
        Assert.That(IsRandomDeclared, Is.False);
        Assert.That(DeclaredRandom, Is.Null);
    }

    [Test]
    public void TestIsFunction()
    {
        bool IsSubstringFunction = Framework.IsFunction(GetMethod("System.String", "Substring", "string.Substring(int)"), out bool SubstringReadsNoState);
        bool IsGetItemFunction = Framework.IsFunction(GetIndexer("System.Collections.Generic.List`1").GetMethod ?? throw new AssertionException("No get accessor."), out bool GetItemReadsNoState);
        bool IsTrimFunction = Framework.IsFunction(GetMethod("System.String", "Trim", "string.Trim()"), out bool TrimReadsNoState);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(IsSubstringFunction, Is.True);
        Assert.That(SubstringReadsNoState, Is.True);
        Assert.That(IsGetItemFunction, Is.True);
        Assert.That(GetItemReadsNoState, Is.False);
        Assert.That(IsTrimFunction, Is.False);
        Assert.That(TrimReadsNoState, Is.False);
    }

    [Test]
    public void TestDeclaredMethods()
    {
        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Framework.IsDeclaredMethod(GetMethod("System.Collections.Generic.List`1", "AddRange", "System.Collections.Generic.List<T>.AddRange(System.Collections.Generic.IEnumerable<T>)")), Is.True, "A method with a contract in the catalog.");
        Assert.That(Framework.IsDeclaredMethod(GetMethod("System.Collections.Generic.List`1", "Add", "System.Collections.Generic.List<T>.Add(T)")), Is.True, "A method without a contract in the catalog.");
        Assert.That(Framework.IsDeclaredMethod(GetMethod("System.Text.StringBuilder", "Clear", "System.Text.StringBuilder.Clear()")), Is.True, "A method of an assembly without contracts.");
        Assert.That(Framework.IsDeclaredMethod(GetMethod("System.String", "Substring", "string.Substring(int)")), Is.True, "A framework function.");
        Assert.That(Framework.IsDeclaredMethod(GetMethod("System.HashCode", "Combine", "System.HashCode.Combine<T1, T2>(T1, T2)")), Is.True, "A method of a modeled type.");
        Assert.That(GetProperty("System.Collections.Generic.List`1", "Count").GetMethod is IMethodSymbol GetCount && Framework.IsDeclaredMethod(GetCount), Is.True, "An accessor of a public property.");
        Assert.That(GetProperty("System.Diagnostics.Tracing.EventCommandEventArgs", "Command").GetMethod is IMethodSymbol GetCommand && Framework.IsDeclaredMethod(GetCommand), Is.True, "A public accessor of a property whose other accessor is not public.");
        Assert.That(GetIndexer("System.Collections.Generic.List`1").GetMethod is IMethodSymbol GetItem && Framework.IsDeclaredMethod(GetItem), Is.True, "The get accessor of an indexer that is a framework function.");
        Assert.That(GetIndexer("System.Collections.Generic.List`1").SetMethod is IMethodSymbol SetItem && Framework.IsDeclaredMethod(SetItem), Is.True, "The set accessor of the indexer of a collection.");
    }

    [Test]
    public void TestUndeclaredMethods()
    {
        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Framework.IsDeclaredMethod(GetMethod("System.Random", "Next", "System.Random.Next()")), Is.False, "A method of a type that is not declared.");
        Assert.That(Framework.IsDeclaredMethod(GetMethod("System.Collections.Generic.List`1", "InsertRange", "System.Collections.Generic.List<T>.InsertRange(int, System.Collections.Generic.IEnumerable<T>)")), Is.False, "An excluded method.");
        Assert.That(Framework.IsDeclaredMethod(GetMethod("System.Object", "MemberwiseClone", "object.MemberwiseClone()")), Is.False, "A protected method.");
        Assert.That(GetProperty("System.Diagnostics.Tracing.EventCommandEventArgs", "Command").SetMethod is IMethodSymbol SetCommand && Framework.IsDeclaredMethod(SetCommand), Is.False, "An accessor that is not public.");
        Assert.That(GetProperty("System.Collections.Generic.List`1", "Capacity").GetMethod is IMethodSymbol GetCapacity && Framework.IsDeclaredMethod(GetCapacity), Is.False, "An excluded accessor.");
        Assert.That(GetIndexer("System.Collections.BitArray").GetMethod is IMethodSymbol GetBit && Framework.IsDeclaredMethod(GetBit), Is.False, "The get accessor of an indexer that is not a framework function.");
        Assert.That(GetIndexer("System.Collections.BitArray").SetMethod is IMethodSymbol SetBit && Framework.IsDeclaredMethod(SetBit), Is.False, "The set accessor of the indexer of a type that is not a collection.");
    }

    [Test]
    public void TestExcludedIndexerOfCollection()
    {
        const string SetItemId = "M:System.Collections.Generic.List`1.set_Item(System.Int32,`0)";

        FrameworkDescription Excluding = new(TestFramework.CreateManifest() with { ExcludedMethods = [SetItemId] });
        IMethodSymbol SetItem = GetIndexer("System.Collections.Generic.List`1").SetMethod ?? throw new AssertionException("No set accessor.");

        Assert.That(Excluding.IsDeclaredMethod(SetItem), Is.False);
    }

    [Test]
    public void TestDeclaredFields()
    {
        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Framework.IsDeclaredField(GetField("System.String", "Empty")), Is.True, "string.Empty.");
        Assert.That(Framework.IsDeclaredField(GetField("System.Int32", "MaxValue")), Is.True, "A const field.");
        Assert.That(Framework.IsDeclaredField(GetField("System.DBNull", "Value")), Is.False, "A static readonly field.");
        Assert.That(Framework.IsDeclaredField(GetField("System.Int64", "MaxValue")), Is.False, "A const field of a type that is not declared.");
    }

    [TestCase("System.Runtime", true)]
    [TestCase("system.collections", true)]
    [TestCase("netstandard", true)]
    [TestCase("MSCORLIB", true)]
    [TestCase("Sample.NoContracts", false)]
    public void TestIsRuntimeAssembly(string assemblyName, bool expected)
        => Assert.That(Framework.IsRuntimeAssembly(assemblyName), Is.EqualTo(expected));

    [Test]
    public void TestTryGetContractVersion()
    {
        bool HasRuntimeVersion = Framework.TryGetContractVersion("SYSTEM.RUNTIME", out Version? RuntimeVersion);
        bool HasNoContractVersion = Framework.TryGetContractVersion(TestFramework.NoContractAssembly, out Version? NoContractVersion);
        bool HasUnknownVersion = Framework.TryGetContractVersion("Sample.Unknown", out Version? UnknownVersion);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(HasRuntimeVersion, Is.True);
        Assert.That(RuntimeVersion, Is.EqualTo(new Version(10, 0, 0, 0)));
        Assert.That(HasNoContractVersion, Is.False);
        Assert.That(NoContractVersion, Is.Null);
        Assert.That(HasUnknownVersion, Is.False);
        Assert.That(UnknownVersion, Is.Null);
    }

    // An array type has no documentation identifier.
    [Test]
    public void TestArrayType()
    {
        IArrayTypeSymbol Array = Compilation.CreateArrayTypeSymbol(Compilation.GetSpecialType(SpecialType.System_Int32));

        bool IsArrayDeclared = Framework.TryGetType(Array, out ManifestType? DeclaredArray);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(IsArrayDeclared, Is.False);
        Assert.That(DeclaredArray, Is.Null);
    }

    private INamedTypeSymbol GetType(string metadataName)
        => Compilation.GetTypeByMetadataName(metadataName) ?? throw new AssertionException($"The type {metadataName} is not found.");

    private IMethodSymbol GetMethod(string typeName, string name, string display)
        => GetType(typeName).GetMembers(name).OfType<IMethodSymbol>().SingleOrDefault(p => p.ToDisplayString() == display)
           ?? throw new AssertionException($"The method {display} is not found.");

    private IPropertySymbol GetProperty(string typeName, string name)
        => GetType(typeName).GetMembers(name).OfType<IPropertySymbol>().Single();

    private IPropertySymbol GetIndexer(string typeName)
        => GetType(typeName).GetMembers().OfType<IPropertySymbol>().Single(p => p.IsIndexer);

    private IFieldSymbol GetField(string typeName, string name)
        => GetType(typeName).GetMembers(name).OfType<IFieldSymbol>().Single();
}
