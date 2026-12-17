namespace CSharpV.Cawd.Translation.Core.Test;

using System;
using System.Collections.Immutable;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class NameTableTest
{
    [TestCase(IdentifierKind.Variable, "M:My.Namespace.Foo.test(System.Int32)/x", "v_5d57c7d78a5c8281")]
    [TestCase(IdentifierKind.Class, "T:My.Namespace.Foo", "c_985e960edf4f891a")]
    public void TestSpecificationExamples(IdentifierKind kind, string fullIdentifier, string expected)
    {
        using NameTable Table = new();

        Assert.That(Table.GetName(kind, fullIdentifier), Is.EqualTo(expected));
    }

    [TestCase(IdentifierKind.Class, "c_")]
    [TestCase(IdentifierKind.Interface, "i_")]
    [TestCase(IdentifierKind.Method, "m_")]
    [TestCase(IdentifierKind.ImplementationMethod, "b_")]
    [TestCase(IdentifierKind.Field, "f_")]
    [TestCase(IdentifierKind.ConstructorBody, "k_")]
    [TestCase(IdentifierKind.Constructor, "n_")]
    [TestCase(IdentifierKind.Parameter, "p_")]
    [TestCase(IdentifierKind.Variable, "v_")]
    [TestCase(IdentifierKind.TypeParameter, "g_")]
    [TestCase(IdentifierKind.Trait, "t_")]
    [TestCase(IdentifierKind.StaticStateTrait, "z_")]
    [TestCase(IdentifierKind.StaticStateFunction, "s_")]
    [TestCase(IdentifierKind.StaticInitializer, "a_")]
    [TestCase(IdentifierKind.IncomingValue, "o_")]
    [TestCase(IdentifierKind.Enum, "u_")]
    [TestCase(IdentifierKind.Datatype, "x_")]
    [TestCase(IdentifierKind.DatatypeConstructor, "y_")]
    [TestCase(IdentifierKind.InvariantSubset, "e_")]
    [TestCase(IdentifierKind.NullableInvariantSubset, "d_")]
    [TestCase(IdentifierKind.InvariantConversion, "l_")]
    public void TestPrefix(IdentifierKind kind, string expected)
    {
        using NameTable Table = new();
        string Name = Table.GetName(kind, "T:My.Namespace.Foo");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(NameTable.GetPrefix(kind), Is.EqualTo(expected));
        Assert.That(Name, Does.StartWith(expected));
        Assert.That(Name, Has.Length.EqualTo(18));
    }

    [Test]
    public void TestUndefinedKind()
        => Assert.That(() => NameTable.GetPrefix((IdentifierKind)100), Throws.TypeOf<ArgumentOutOfRangeException>().With.Message.StartsWith("The value is not a kind of name."));

    [TestCase(IdentifierKind.Trait, false)]
    [TestCase(IdentifierKind.StaticStateTrait, false)]
    [TestCase(IdentifierKind.StaticStateFunction, false)]
    [TestCase(IdentifierKind.StaticInitializer, false)]
    [TestCase(IdentifierKind.Class, true)]
    [TestCase(IdentifierKind.InvariantConversion, true)]
    public void TestIsStored(IdentifierKind kind, bool expected)
        => Assert.That(NameTable.IsStored(kind), Is.EqualTo(expected));

    [Test]
    public void TestAdd()
    {
        const string FullIdentifier = "M:My.Namespace.Foo.test(System.Int32)/x";
        const string Source = "x";

        using NameTable Table = new();
        bool IsAdded = Table.TryAdd(IdentifierKind.Variable, FullIdentifier, Source, Location.None, out string Name, out Unsupported Feature);
        bool IsAddedAgain = Table.TryAdd(IdentifierKind.Variable, FullIdentifier, Source, Location.None, out string NameAgain, out Unsupported FeatureAgain);
        ImmutableDictionary<string, CSharpIdentifier> Identifiers = Table.ToImmutable();

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(IsAdded, Is.True);
        Assert.That(Name, Is.EqualTo("v_5d57c7d78a5c8281"));
        Assert.That(Feature, Is.SameAs(Unsupported.Empty));
        Assert.That(IsAddedAgain, Is.True);
        Assert.That(NameAgain, Is.EqualTo(Name));
        Assert.That(FeatureAgain, Is.SameAs(Unsupported.Empty));
        Assert.That(Identifiers, Has.Count.EqualTo(1));
        Assert.That(Identifiers[Name].Source, Is.EqualTo(Source));
        Assert.That(Identifiers[Name].FullIdentifier, Is.EqualTo(FullIdentifier));
    }

    [Test]
    public void TestSameIdentifierWithOtherKinds()
    {
        const string FullIdentifier = "T:My.Namespace.Foo";

        using NameTable Table = new();
        _ = Table.TryAdd(IdentifierKind.Class, FullIdentifier, "Foo", Location.None, out string ClassName, out _);
        _ = Table.TryAdd(IdentifierKind.InvariantSubset, FullIdentifier, "Foo", Location.None, out string SubsetName, out _);
        ImmutableDictionary<string, CSharpIdentifier> Identifiers = Table.ToImmutable();

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ClassName, Is.EqualTo("c_985e960edf4f891a"));
        Assert.That(SubsetName, Is.EqualTo("e_985e960edf4f891a"));
        Assert.That(Identifiers, Has.Count.EqualTo(2));
    }

    [Test]
    public void TestNotStored()
    {
        using NameTable Table = new();
        bool IsAdded = Table.TryAdd(IdentifierKind.Trait, "T:My.Namespace.Foo", "Foo", Location.None, out string Name, out _);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(IsAdded, Is.True);
        Assert.That(Name, Is.EqualTo("t_985e960edf4f891a"));
        Assert.That(Table.ToImmutable(), Is.Empty);
    }
}
