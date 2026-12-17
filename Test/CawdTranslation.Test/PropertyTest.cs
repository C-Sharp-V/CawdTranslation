namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class PropertyTest
{
    private const string Frame = "modifies (iset o: object {:nowarn} | true)";

    [Test]
    public void TestGetOnlyAutoProperty()
    {
        const string Source = "namespace My { public class Shape { public int Size { get; } public Shape(int size) { Size = size; } } }";

        string Field = Names.Get(IdentifierKind.Field, "P:My.Shape.Size");
        string Getter = Names.Get(IdentifierKind.Method, "get_Size");
        string Parameter = Names.Get(IdentifierKind.Parameter, "M:My.Shape.#ctor(System.Int32)/size");
        string Content = Translate(Source, "My.Shape").DafnyFiles[0].Content;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain($"const {Field}: int32\n"));
        Assert.That(Content, Does.Contain($"function {Getter}(): int32\n    {{\n        this.{Field}\n    }}"), "A get-only auto-property is a state-free pure getter, without reads clause.");
        Assert.That(Content, Does.Contain($"requires this.{Field} == {Parameter}"));
        Assert.That(Content, Does.Contain($"{Field} := {Parameter};\n        new;"));
    }

    [Test]
    public void TestReadWriteAutoProperty()
    {
        const string Source = "namespace My { public class Shape { public int Count { get; set; } = 2; } }";

        string Field = Names.Get(IdentifierKind.Field, "P:My.Shape.Count");
        string Getter = Names.Get(IdentifierKind.Method, "get_Count");
        string Setter = Names.Get(IdentifierKind.Method, "set_Count(System.Int32)");
        string Value = Names.Get(IdentifierKind.Parameter, "M:My.Shape.set_Count(System.Int32)/value");
        string Content = Translate(Source, "My.Shape").DafnyFiles[0].Content;

        string ExpectedAccessors = $$"""
                function {{Getter}}(): int32
                    reads *
                {
                    this.{{Field}}
                }

                method {{Setter}}({{Value}}: int32)
                    {{Frame}}
                {
                    {{Field}} := {{Value}};
                }
            """;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain($"var {Field}: int32\n"));
        Assert.That(Content, Does.Contain(Normalize(ExpectedAccessors)));
        Assert.That(Content, Does.Contain($"{Field} := 0;\n        {Field} := 2;\n        new;"));
    }

    [Test]
    public void TestInitProperty()
    {
        const string Source = "#nullable enable\nnamespace My { public class Shape { public string Name { get; init; } = \"shape\"; } }";

        string Field = Names.Get(IdentifierKind.Field, "P:My.Shape.Name");
        string Content = Translate(Source, "My.Shape").DafnyFiles[0].Content;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain($"const {Field}: "));
        Assert.That(Content, Does.Not.Contain("set_Name"));
        Assert.That(Content, Does.Not.Contain("reads *"));
        Assert.That(Content, Does.Contain($"{Field} := StringLiteral([115, 104, 97, 112, 101]);"));
    }

    [Test]
    public void TestVirtualAndOverridingProperties()
    {
        const string Source = """
            namespace My
            {
                public class Base { public virtual int Size { get; set; } }
                public class Derived : Base { public override int Size { get; set; } }
                public class Leaf : Derived { }
            }
            """;

        string Getter = Names.Get(IdentifierKind.Method, "get_Size");
        string BaseImplementation = Names.Get(IdentifierKind.ImplementationMethod, "M:My.Base.get_Size");
        string DerivedImplementation = Names.Get(IdentifierKind.ImplementationMethod, "M:My.Derived.get_Size");
        string DerivedField = Names.Get(IdentifierKind.Field, "P:My.Derived.Size");
        Compilation Compilation = Sample.CreateCompilation(source: Source);
        TranslationResult Result = Translate(Compilation, "My.Base", "My.Derived", "My.Leaf");
        string Base = Result.DafnyFiles[0].Content;
        string Derived = Result.DafnyFiles[1].Content;
        string Leaf = Result.DafnyFiles[2].Content;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Base, Does.Contain($"function {Getter}(): int32\n        reads *\n\n"), "The virtual getter is declared without body in the trait.");
        Assert.That(Base, Does.Contain($"function {BaseImplementation}(): int32"));
        Assert.That(Base, Does.Contain($"function {Getter}(): int32\n        reads *\n    {{\n        {BaseImplementation}()\n    }}"), "The class gets the function, with the body of its most derived override.");
        Assert.That(Derived, Does.Contain($"function {DerivedImplementation}(): int32\n        reads *\n    {{\n        this.{DerivedField}\n    }}"));
        Assert.That(Derived, Does.Contain($"{{\n        {DerivedImplementation}()\n    }}"));
        Assert.That(Leaf, Does.Contain($"{{\n        {DerivedImplementation}()\n    }}"), "An inherited override is used by derived classes.");
        Assert.That(Base, Does.Contain($"returns (result: Outcome<()>)"), "A virtual setter can throw.");
    }

    [Test]
    public void TestAbstractAndInterfaceProperties()
    {
        const string Source = """
            namespace My
            {
                public interface IShape { int Size { get; set; } }
                public abstract class Shape : IShape { public abstract int Size { get; set; } }
                public class Square : Shape { public override int Size { get; set; } }
            }
            """;

        string Getter = Names.Get(IdentifierKind.Method, "get_Size");
        string Setter = Names.Get(IdentifierKind.Method, "set_Size(System.Int32)");
        Compilation Compilation = Sample.CreateCompilation(source: Source);
        TranslationResult Result = Translate(Compilation, "My.IShape", "My.Square");
        string Interface = Result.DafnyFiles[0].Content;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        Assert.That(Interface, Does.Contain($"function {Getter}(): int32\n        reads *\n\n    method {Setter}("));
        Assert.That(Interface, Does.Contain($"returns (result: Outcome<()>)\n        {Frame}\n}}"));
        Assert.That(Result.DafnyFiles.Single(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:My.Square")}.dfy").Content, Does.Contain($"function {Getter}(): int32"));
    }

    [TestCase("public int Size { get => 1; set; }", UnsupportedCode.PropertyWithMixedAccessors, "The property My.Shape.Size has accessors with and without body.")]
    [TestCase("public int Size { get => field; } = 5;", UnsupportedCode.PropertyInitializer, "The property My.Shape.Size has an initializer, but is not an auto-property.")]
    [TestCase("public int Size { get; init { } }", UnsupportedCode.InitAccessorWithBody, "The init accessor of My.Shape.Size has a body that is not a normalization.")]
    [TestCase("public int this[int i] { get => i; }", UnsupportedCode.IndexerDeclaration, "The indexer of My.Shape is not supported.")]
    public void TestUnsupported(string member, UnsupportedCode code, string detail)
    {
        TranslationResult Result = Translate(Sample.CreateCompilation(source: $"namespace My {{ public class Shape {{ {member} }} }}"), "My.Shape");

        Assert.That(Result.UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(code)}: {detail}"));
    }

    private static TranslationResult Translate(string source, string typeName)
        => Translate(Sample.CreateCompilation(source: source), typeName);

    private static TranslationResult Translate(Compilation compilation, params ReadOnlySpan<string> typeNames)
    {
        ISymbol[] Symbols = new ISymbol[typeNames.Length];

        for (int i = 0; i < typeNames.Length; i++)
            Symbols[i] = compilation.GetTypeByMetadataName(typeNames[i]) ?? throw new AssertionException($"The type {typeNames[i]} is not found.");

        return new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(compilation, Symbols);
    }

    private static string Normalize(string text)
        => text.Replace("\r\n", "\n", StringComparison.Ordinal);
}
