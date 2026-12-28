namespace CSharpV.Cawd.Translation.Analysis.Test;

using System;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class IdentifiersTest
{
    private const string Source = """
        namespace My.Namespace
        {
            public interface IBox<T> { void Set(T value); T Get(); }
            public class Foo : IBox<int>
            {
                private int count;
                public int Count { get; set; }
                public Foo(int x) { }
                public void test(int x) { }
                public void Set(int value) { }
                public int Get() => count;
                public virtual void Generic<TA>(TA a) { }
            }
            public class Bar : Foo
            {
                public Bar() : base(0) { }
                public override void Generic<TB>(TB b) { }
            }
            public interface IA { void M(); void G<U>(); }
            public interface IB { void M(); void G<V>(); }
            public class Both : IA, IB { public void M() { } public void G<W>() { } }
            public class Gen<T> { public void Use(T t) { } }
            public class Empty { }
            public class Items : System.Collections.Generic.List<int> { }
            public class Outer<TO> { public class Inner<TI> { public void Use<TM>(TI[] a, TO o, TM m, dynamic d) { } } }
        }
        """;

    private readonly Compilation Compilation = Sample.CreateCompilation(source: Source);
    private readonly FrameworkDescription Framework = TestFramework.CreateDescription();
    private readonly FrameworkDescription NoFramework = new(TestFramework.CreateManifest() with { Types = [] });

    [Test]
    public void TestTypeIds()
    {
        INamedTypeSymbol Gen = GetType("My.Namespace.Gen`1");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Identifiers.GetTypeId(GetType("My.Namespace.Foo")), Is.EqualTo("T:My.Namespace.Foo"));
        Assert.That(Identifiers.GetTypeId(Gen.Construct(Compilation.GetSpecialType(SpecialType.System_Int32))), Is.EqualTo("T:My.Namespace.Gen`1"));
    }

    [Test]
    public void TestMemberIds()
    {
        INamedTypeSymbol Foo = GetType("My.Namespace.Foo");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Identifiers.GetMemberId(Foo.GetMembers("count").Single()), Is.EqualTo("F:My.Namespace.Foo.count"));
        Assert.That(Identifiers.GetMemberId(Foo.GetMembers("Count").Single()), Is.EqualTo("P:My.Namespace.Foo.Count"));
        Assert.That(Identifiers.GetMemberId(Foo.InstanceConstructors.Single()), Is.EqualTo("M:My.Namespace.Foo.#ctor(System.Int32)"));
        Assert.That(Identifiers.GetMemberId(GetType("My.Namespace.Empty").InstanceConstructors.Single()), Is.EqualTo("M:My.Namespace.Empty.#ctor"));
        Assert.That(Identifiers.GetMemberId(GetMethod("My.Namespace.Bar", "Generic")), Is.EqualTo("M:My.Namespace.Bar.Generic``1(``0)"));
    }

    [Test]
    public void TestLocalAndNestedIds()
    {
        const string MemberId = "M:My.Namespace.Foo.test(System.Int32)";

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Identifiers.GetLocalId(MemberId, "x"), Is.EqualTo("M:My.Namespace.Foo.test(System.Int32)/x"));
        Assert.That(Identifiers.GetNestedId(MemberId, 2, "x"), Is.EqualTo("M:My.Namespace.Foo.test(System.Int32)/2/x"));
        Assert.That(Identifiers.GetNestedId(MemberId, 1, "Helper"), Is.EqualTo("M:My.Namespace.Foo.test(System.Int32)/1/Helper"));
    }

    [Test]
    public void TestSignatures()
    {
        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Identifiers.GetSignature(GetMethod("My.Namespace.Foo", "test")), Is.EqualTo("test(System.Int32)"));
        Assert.That(Identifiers.GetSignature(GetMethod("My.Namespace.Gen`1", "Use")), Is.EqualTo("Use(`0)"));
    }

    [Test]
    public void TestMethodIds()
    {
        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(GetMethodId(GetMethod("My.Namespace.Foo", "test")), Is.EqualTo("test(System.Int32)"), "A method that is its own root.");
        Assert.That(GetMethodId(GetMethod("My.Namespace.Foo", "Set")), Is.EqualTo("Set(`0)"), "A method that implements a method of a generic interface.");
        Assert.That(GetMethodId(GetMethod("My.Namespace.Bar", "Generic")), Is.EqualTo("Generic``1(``0)"), "An overriding method.");
        Assert.That(GetMethodId(GetProperty("My.Namespace.Foo", "Count").GetMethod), Is.EqualTo("get_Count"), "An accessor.");
    }

    // A method of an external type that hides an inherited method has a name of its own, and the methods that implement it have the same one.
    [Test]
    public void TestHidingMethodIds()
    {
        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(GetMethodId(GetMethod("System.Collections.IEnumerable", "GetEnumerator")), Is.EqualTo("GetEnumerator"), "The hidden method.");
        Assert.That(GetMethodId(GetMethod("System.Collections.Generic.IEnumerable`1", "GetEnumerator")), Is.EqualTo("M:System.Collections.Generic.IEnumerable`1.GetEnumerator"), "The hiding method.");
        Assert.That(GetMethodId(GetProperty("System.Collections.Generic.IEnumerator`1", "Current").GetMethod), Is.EqualTo("M:System.Collections.Generic.IEnumerator`1.get_Current"), "An accessor that hides another one.");
        Assert.That(GetMethodId(GetMethod("System.Collections.IEnumerator", "MoveNext")), Is.EqualTo("MoveNext"), "A method that hides nothing.");
    }

    [Test]
    public void TestSeveralRootMethods()
    {
        bool IsSupported = Identifiers.TryGetMethodId(GetMethod("My.Namespace.Both", "M"), Framework, out string MethodId, out Unsupported Feature);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(IsSupported, Is.False);
        Assert.That(MethodId, Is.Empty);
        Assert.That(Feature.Code, Is.EqualTo(UnsupportedCode.SeveralRootMethods));
        Assert.That(Feature.Message, Is.EqualTo("CAWD1006: The method My.Namespace.Both.M() overrides or implements several methods: My.Namespace.IA.M(), My.Namespace.IB.M()."));
        Assert.That(Feature.Location.IsInSource, Is.True);
    }

    [Test]
    public void TestFrameworkRestriction()
    {
        IMethodSymbol GetCount = GetProperty("System.Collections.Generic.List`1", "Count").GetMethod ?? throw new AssertionException("No get accessor.");
        IMethodSymbol GetItem = GetType("System.Collections.Generic.List`1").GetMembers().OfType<IPropertySymbol>().Single(p => p.IsIndexer).GetMethod ?? throw new AssertionException("No get accessor.");
        bool IsSupportedWithoutFramework = Identifiers.TryGetMethodId(GetCount, NoFramework, out _, out Unsupported Feature);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(GetMethodId(GetCount), Is.EqualTo("get_Count"), "Only the declared interface IReadOnlyList<T> is followed, which doesn't declare Count.");
        Assert.That(GetMethodId(GetItem), Is.EqualTo("get_Item(System.Int32)"), "The indexer of IReadOnlyList<T>.");
        Assert.That(IsSupportedWithoutFramework, Is.False, "ICollection<T>, ICollection and IReadOnlyCollection<T> all declare Count.");
        Assert.That(Feature.Code, Is.EqualTo(UnsupportedCode.SeveralRootMethods));
    }

    [Test]
    public void TestTypeParameterIds()
    {
        ITypeParameterSymbol ClassParameter = GetType("My.Namespace.Gen`1").TypeParameters[0];
        ITypeParameterSymbol OverrideParameter = GetMethod("My.Namespace.Bar", "Generic").TypeParameters[0];
        ITypeParameterSymbol AmbiguousParameter = GetMethod("My.Namespace.Both", "G").TypeParameters[0];

        bool IsClassSupported = Identifiers.TryGetTypeParameterId(ClassParameter, Framework, out string ClassParameterId, out _);
        bool IsOverrideSupported = Identifiers.TryGetTypeParameterId(OverrideParameter, Framework, out string OverrideParameterId, out _);
        bool IsAmbiguousSupported = Identifiers.TryGetTypeParameterId(AmbiguousParameter, Framework, out string AmbiguousParameterId, out Unsupported Feature);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(IsClassSupported, Is.True);
        Assert.That(ClassParameterId, Is.EqualTo("T:My.Namespace.Gen`1/T"));
        Assert.That(IsOverrideSupported, Is.True);
        Assert.That(OverrideParameterId, Is.EqualTo("Generic``1(``0)/TA"));
        Assert.That(IsAmbiguousSupported, Is.False);
        Assert.That(AmbiguousParameterId, Is.Empty);
        Assert.That(Feature.Code, Is.EqualTo(UnsupportedCode.SeveralRootMethods));
    }

    [Test]
    public void TestTypeReferences()
    {
        INamedTypeSymbol Inner = GetType("My.Namespace.Outer`1+Inner`1");
        IMethodSymbol Use = Inner.GetMembers("Use").OfType<IMethodSymbol>().Single();

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Identifiers.GetTypeReference(Inner), Is.EqualTo("My.Namespace.Outer{`0}.Inner{`1}"), "A nested generic type.");
        Assert.That(Use.Parameters.Select(p => Identifiers.GetTypeReference(p.Type)), Is.EqualTo(["`1[]", "`0", "``0", "dynamic"]), "An array, type parameters of the types and of the method, and dynamic.");
    }

    [TestCase("System.Object", "T:System.Object")]
    [TestCase("System.Collections.Generic.IReadOnlyList{`0}", "T:System.Collections.Generic.IReadOnlyList`1")]
    [TestCase("System.Collections.Generic.Dictionary{`0,System.Collections.Generic.List{`1}}", "T:System.Collections.Generic.Dictionary`2")]
    public void TestDefinitionId(string reference, string expected)
        => Assert.That(FrameworkDescription.ToDefinitionId(reference), Is.EqualTo(expected));

    [Test]
    public void TestIsFollowed()
    {
        const string ReadOnlyCollectionReference = "System.Collections.Generic.IReadOnlyCollection{`0}";

        FrameworkManifest Manifest = TestFramework.CreateManifest();
        ManifestType ReadOnlyList = new("T:System.Collections.Generic.IReadOnlyList`1", TestFramework.CollectionsAssembly, null, [ReadOnlyCollectionReference], IsCollection: false, ElementsReadsNoState: false, IsDerivable: false, IsModeled: false, HasDefault: false);
        ManifestType DeclaredList = Manifest.Types.Single(p => p.Id == TestFramework.ListId);

        // IReadOnlyCollection<T> is declared both for List<T> and for IReadOnlyList<T>, so that it is reached twice.
        ManifestType ListWithBoth = DeclaredList with { Interfaces = DeclaredList.Interfaces.Add(ReadOnlyCollectionReference) };
        FrameworkDescription Transitive = new(Manifest with { Types = Manifest.Types.Replace(DeclaredList, ListWithBoth).Add(ReadOnlyList) });
        INamedTypeSymbol List = GetType("System.Collections.Generic.List`1");
        INamedTypeSymbol ReadOnlyCollection = GetType("System.Collections.Generic.IReadOnlyCollection`1");
        INamedTypeSymbol Collection = GetType("System.Collections.Generic.ICollection`1");
        INamedTypeSymbol Box = GetType("My.Namespace.IBox`1");
        INamedTypeSymbol Items = GetType("My.Namespace.Items");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Framework.IsFollowed(GetType("My.Namespace.Foo"), Box), Is.True, "An interface of a type of the compilation.");
        Assert.That(Framework.IsFollowed(GetType("My.Namespace.Bar"), Box), Is.True, "An interface of a base of the compilation.");
        Assert.That(Framework.IsFollowed(GetType("My.Namespace.Foo"), Collection), Is.False, "A type that is not a base.");
        Assert.That(Framework.IsFollowed(Items, List), Is.True, "A base class declared in the framework.");
        Assert.That(Framework.IsFollowed(Items, GetType("System.Collections.Generic.IReadOnlyList`1")), Is.True, "An interface that a base declared in the framework declares.");
        Assert.That(Framework.IsFollowed(Items, Collection), Is.False, "An interface that a base declared in the framework doesn't declare.");
        Assert.That(Framework.IsFollowed(List, GetType("System.Object")), Is.True, "The declared base class.");
        Assert.That(Framework.IsFollowed(List, GetType("System.Collections.Generic.IReadOnlyList`1")), Is.True, "A declared interface.");
        Assert.That(Framework.IsFollowed(List, ReadOnlyCollection), Is.False, "An interface of an interface that is not declared.");
        Assert.That(Framework.IsFollowed(List, Collection), Is.False, "An interface that is not declared.");
        Assert.That(Transitive.IsFollowed(List, ReadOnlyCollection), Is.True, "An interface of a declared interface.");
        Assert.That(Transitive.IsFollowed(List, ReadOnlyCollection), Is.True, "The same query, from the cache.");
    }

    private string GetMethodId(IMethodSymbol? method)
        => method is not null && Identifiers.TryGetMethodId(method, Framework, out string MethodId, out _) ? MethodId : throw new AssertionException("No method identifier.");

    private INamedTypeSymbol GetType(string metadataName)
        => Compilation.GetTypeByMetadataName(metadataName) ?? throw new AssertionException($"The type {metadataName} is not found.");

    private IMethodSymbol GetMethod(string typeName, string name)
        => GetType(typeName).GetMembers(name).OfType<IMethodSymbol>().Single();

    private IPropertySymbol GetProperty(string typeName, string name)
        => GetType(typeName).GetMembers(name).OfType<IPropertySymbol>().Single();
}
