namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class RecordEqualityTest
{
    [Test]
    public void TestRecord()
    {
        const string Equals = "public virtual bool Equals(Person? other) => other is not null && EqualityContract == other.EqualityContract && Age == other.Age;";

        Compilation Compilation = CreateCompilation(Equals);
        string Content = Translate(Compilation, "My.Person").DafnyFiles[0].Content;
        IMethodSymbol Operator = GetEqualityOperator(Compilation, "My.Person");
        string Left = Names.Get(IdentifierKind.Parameter, $"M:My.Person.op_Equality(My.Person,My.Person)/{Operator.Parameters[0].Name}");
        string Right = Names.Get(IdentifierKind.Parameter, $"M:My.Person.op_Equality(My.Person,My.Person)/{Operator.Parameters[1].Name}");
        string Age = Names.Get(IdentifierKind.Method, "get_Age");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain($"    {{\n        {Left} == {Right} || ({Left} != null && {Right} != null && true && ({Left}.{Age}() == {Right}.{Age}()))\n    }}\n"), "The expression of Equals replaces the comparison of the fields, without reads clause.");
        Assert.That(Content, Does.Not.Contain(Names.Get(IdentifierKind.Method, "Equals(My.Person)")), "The Equals method is not translated as a method.");
        Assert.That(Content, Does.Not.Contain(Names.Get(IdentifierKind.Method, "GetHashCode")), "The GetHashCode method is not translated.");
    }

    [Test]
    public void TestStructure()
    {
        Compilation Compilation = CreateCompilation("public virtual bool Equals(Person? other) => other is not null && Age == other.Age;");
        string Content = Translate(Compilation, "My.Pair").DafnyFiles[0].Content;
        IMethodSymbol Operator = GetEqualityOperator(Compilation, "My.Pair");
        string Left = Names.Get(IdentifierKind.Parameter, $"M:My.Pair.op_Equality(My.Pair,My.Pair)/{Operator.Parameters[0].Name}");
        string Right = Names.Get(IdentifierKind.Parameter, $"M:My.Pair.op_Equality(My.Pair,My.Pair)/{Operator.Parameters[1].Name}");
        string A = Names.Get(IdentifierKind.Method, "get_A");

        Assert.That(Content, Does.Contain($"    {{\n        ({Left}.{A}() == {Right}.{A}())\n    }}\n"), "The whole expression of Equals is the equality of a structure.");
    }

    [TestCase("public virtual bool Equals(Person? other) => Age == other?.Age;", "CAWD1018: The Equals method of My.Person doesn't have the form other is not null && <<equality>>.")]
    [TestCase("public virtual bool Equals(Person? other) => other?.Age == Age && other is not null;", "CAWD1018: The Equals method of My.Person doesn't have the form other is not null && <<equality>>.")]
    [TestCase("public virtual bool Equals(Person? other) { if (other is null) return false; return Age == other.Age; }", "CAWD1018: The Equals method of My.Person doesn't have the form other is not null && <<equality>>.")]
    [TestCase("public int L; public virtual bool Equals(Person? other) => other != null && L == other.L;", "CAWD1018: The Equals method of My.Person contains L, which reads mutable state, has an effect, or is not supported in a lambda.")]
    public void TestUnsupported(string equals, string expected)
        => Assert.That(Translate(CreateCompilation(equals), "My.Person").UnsupportedFeature.Message, Is.EqualTo(expected));

    [Test]
    public void TestEqualsCall()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public record Person(int Age);

                public class Shape
                {
                    /// <nothrow/>
                    public bool Same(Person first, Person second) => first.Equals(second);
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        string Content = Translate(Compilation, "My.Shape").DafnyFiles.First(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:My.Shape")}.dfy").Content;
        string Person = Names.Get(IdentifierKind.Trait, "T:My.Person");
        string Equality = Names.Get(IdentifierKind.Method, "op_Equality(My.Person,My.Person)");
        string First = Names.Get(IdentifierKind.Parameter, "M:My.Shape.Same(My.Person,My.Person)/first");
        string Second = Names.Get(IdentifierKind.Parameter, "M:My.Shape.Same(My.Person,My.Person)/second");

        Assert.That(Content, Does.Contain($"{Person}.{Equality}({First}, {Second})"), "Equals of a record is a call of its equality function.");
    }

    [Test]
    public void TestTypesWithInvariants()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                /// <invariant condition="Age >= 0">The age is not negative.</invariant>
                public record Person(int Age);

                /// <invariant condition="A >= 0">A is not negative.</invariant>
                public readonly record struct Pair(int A, int B);
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        string PersonContent = Translate(Compilation, "My.Person").DafnyFiles[0].Content;
        string PairContent = Translate(Compilation, "My.Pair").DafnyFiles[0].Content;
        IMethodSymbol PersonOperator = GetEqualityOperator(Compilation, "My.Person");
        IMethodSymbol PairOperator = GetEqualityOperator(Compilation, "My.Pair");
        string PersonLeft = Names.Get(IdentifierKind.Parameter, $"M:My.Person.op_Equality(My.Person,My.Person)/{PersonOperator.Parameters[0].Name}");
        string PersonRight = Names.Get(IdentifierKind.Parameter, $"M:My.Person.op_Equality(My.Person,My.Person)/{PersonOperator.Parameters[1].Name}");
        string PairLeft = Names.Get(IdentifierKind.Parameter, $"M:My.Pair.op_Equality(My.Pair,My.Pair)/{PairOperator.Parameters[0].Name}");
        string PairRight = Names.Get(IdentifierKind.Parameter, $"M:My.Pair.op_Equality(My.Pair,My.Pair)/{PairOperator.Parameters[1].Name}");
        string PersonSubset = Names.Get(IdentifierKind.NullableInvariantSubset, "T:My.Person");
        string PairSubset = Names.Get(IdentifierKind.InvariantSubset, "T:My.Pair");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(PersonContent, Does.Contain($"({PersonLeft}: {PersonSubset}, {PersonRight}: {PersonSubset})"), "The parameters of the equality function of a record with invariants have the subset type that can be null.");
        Assert.That(PairContent, Does.Contain($"({PairLeft}: {PairSubset}, {PairRight}: {PairSubset})"), "The parameters of the equality function of a structure with invariants have its subset type.");
    }

    private static Microsoft.CodeAnalysis.CSharp.CSharpCompilation CreateCompilation(string equals)
        => Sample.CreateCompilation(source: $$"""
            #nullable enable
            namespace My
            {
                public record Person(int Id, int Age)
                {
                    {{equals}}
                    public override int GetHashCode() => Age;
                }
                public readonly record struct Pair(int A, int B)
                {
                    public bool Equals(Pair other) => A == other.A;
                    public override int GetHashCode() => A;
                }
            }
            """);

    private static IMethodSymbol GetEqualityOperator(Compilation compilation, string typeName)
        => (compilation.GetTypeByMetadataName(typeName) ?? throw new AssertionException($"No type {typeName}.")).GetMembers("op_Equality").OfType<IMethodSymbol>().First();

    private static TranslationResult Translate(Compilation compilation, string typeName)
    {
        INamedTypeSymbol Type = compilation.GetTypeByMetadataName(typeName) ?? throw new AssertionException($"No type {typeName}.");

        return new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(compilation, [Type]);
    }
}
