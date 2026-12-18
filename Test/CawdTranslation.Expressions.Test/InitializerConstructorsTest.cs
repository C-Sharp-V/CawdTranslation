namespace CSharpV.Cawd.Translation.Expressions.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class InitializerConstructorsTest
{
    private const string Source = """
        namespace My
        {
            public class Base
            {
                public int A { get; set; }
                public int B { get; set; }
            }
            public class Derived : Base
            {
                public int C { get; set; }
                public int D { get; set; }
            }
        }
        """;

    private readonly Compilation Compilation = Sample.CreateCompilation(source: Source);

    [Test]
    public void TestConstructorId()
    {
        const string ConstructorId = "M:My.Derived.#ctor";

        INamedTypeSymbol Derived = GetType("My.Derived");
        IMethodSymbol Constructor = Derived.InstanceConstructors.Single();

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(InitializerConstructors.GetConstructorId(Constructor, []), Is.EqualTo(ConstructorId));
        Assert.That(InitializerConstructors.GetConstructorId(Constructor, [GetMember("My.Base", "A"), GetMember("My.Derived", "C")]), Is.EqualTo($"{ConstructorId}/init/A,C"));
    }

    [Test]
    public void TestOrderMembers()
    {
        ISymbol[] MemberList = [GetMember("My.Derived", "D"), GetMember("My.Derived", "C"), GetMember("My.Base", "B")];
        string[] ExpectedNames = ["B", "C", "D"];

        List<ISymbol> OrderedList = InitializerConstructors.OrderMembers(GetType("My.Derived"), MemberList);

        Assert.That(OrderedList.Select(p => p.Name), Is.EqualTo(ExpectedNames));
    }

    private INamedTypeSymbol GetType(string name)
        => Compilation.GetTypeByMetadataName(name) ?? throw new InvalidOperationException($"The type {name} is not found.");

    private ISymbol GetMember(string typeName, string name)
        => GetType(typeName).GetMembers(name).Single();
}
