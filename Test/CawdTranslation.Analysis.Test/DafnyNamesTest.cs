namespace CSharpV.Cawd.Translation.Analysis.Test;

using System;
using System.Collections.Generic;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal sealed class DafnyNamesTest : IDisposable
{
    private const string Source = """
        namespace My
        {
            public interface IShape { }
            public struct Point { }
            public class Circle { }
        }

        namespace MpirDotNet
        {
            public class mpq_t { }
        }
        """;

    private readonly Compilation Compilation = Sample.CreateCompilation(source: Source);
    private readonly DafnyNames Names = new(TestFramework.CreateDescription());

    [Test]
    public void TestFrameworkTypeNames()
    {
        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Names.GetFrameworkTypeNames(Compilation.GetSpecialType(SpecialType.System_Int32)), Is.EqualTo(["int32"]), "A type with a fixed name.");
        Assert.That(Names.GetFrameworkTypeNames(Compilation.GetSpecialType(SpecialType.System_Double)), Is.EqualTo(["FloatValue"]), "A floating-point type.");
        Assert.That(Names.GetFrameworkTypeNames(GetType("MpirDotNet.mpq_t")), Is.EqualTo(["rational"]), "An external value type.");
        Assert.That(Names.GetFrameworkTypeNames(GetType("My.IShape")), Is.EqualTo([Translation.Test.Names.Get(IdentifierKind.Interface, "T:My.IShape")]), "An interface.");
        Assert.That(Names.GetFrameworkTypeNames(GetType("My.Point")), Is.EqualTo([Translation.Test.Names.Get(IdentifierKind.Datatype, "T:My.Point")]), "A structure.");
        Assert.That(Names.GetFrameworkTypeNames(GetType("My.Circle")), Is.EqualTo([Translation.Test.Names.Get(IdentifierKind.Trait, "T:My.Circle"), Translation.Test.Names.Get(IdentifierKind.Class, "T:My.Circle")]), "A class.");
    }

    [Test]
    public void TestNullType()
    {
        INamedTypeSymbol NullType = Sample.CreateNull<INamedTypeSymbol>();

        Assert.That(() => Names.GetFrameworkTypeNames(NullType), Throws.ArgumentNullException);
    }

    public void Dispose()
        => Names.Dispose();

    private INamedTypeSymbol GetType(string name)
        => Compilation.GetTypeByMetadataName(name) ?? throw new KeyNotFoundException($"The type {name} is not found.");
}
