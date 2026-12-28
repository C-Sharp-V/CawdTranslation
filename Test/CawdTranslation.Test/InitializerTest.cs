namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class InitializerTest
{
    private const string Source = """
        #nullable enable
        namespace My
        {
            public class Base { public int Id { get; init; } }
            public class Person : Base
            {
                public required string Name { get; set; }
                public int Age { get; init; } = 3;
                public int Count { get; set; }
                public int field;
                public Person() { }
                [System.Diagnostics.CodeAnalysis.SetsRequiredMembers]
                public Person(string name) { Name = name; }
            }
            public static class Tools
            {
                /// <nothrow/>
                public static void Named(int a, int b) { }
                /// <nothrow/>
                public static Person Make(string s)
                {
                    Named(b: 1, a: 2);
                    Person p = new Person { Name = s, Count = 2, Id = 4, field = 5 };
                    Person q = new Person("x") { Age = 1 };
                    return new Person("y");
                }
            }
        }
        """;

    [Test]
    public void TestInitializerConstructors()
    {
        const string DefaultId = "M:My.Person.#ctor/init/Id,Name";
        const string NamedId = "M:My.Person.#ctor(System.String)/init/Age";

        string Content = Translate(Source, "My.Person").DafnyFiles.First(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:My.Person")}.dfy").Content;
        string Default = Names.Get(IdentifierKind.Constructor, "M:My.Person.#ctor");
        string Initializer = Names.Get(IdentifierKind.Constructor, DefaultId);
        string Id = Names.Get(IdentifierKind.Field, "P:My.Base.Id");
        string Name = Names.Get(IdentifierKind.Field, "P:My.Person.Name");
        string Age = Names.Get(IdentifierKind.Field, "P:My.Person.Age");
        string IdParameter = Names.Get(IdentifierKind.Parameter, $"{DefaultId}/Id");
        string NameParameter = Names.Get(IdentifierKind.Parameter, $"{DefaultId}/Name");
        string AgeParameter = Names.Get(IdentifierKind.Parameter, $"{NamedId}/Age");
        string String = Names.Get(IdentifierKind.Trait, TestFramework.StringId);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Not.Contain($"constructor {Default}("), "The class has a required member without default value.");
        Assert.That(Content, Does.Contain($"constructor {Initializer}({IdParameter}: int32, {NameParameter}: {String})"));
        Assert.That(Content, Does.Contain($"{Id} := {IdParameter};\n        {Name} := {NameParameter};\n        new;"));
        Assert.That(Content, Does.Contain($"var _ := 3;"));
        Assert.That(Content, Does.Contain($"{Age} := {AgeParameter};\n        new;"));
        Assert.That(Content, Does.Not.Contain($"requires this.{Age} == 3"), "Age is given to an initializer constructor.");
    }

    [Test]
    public void TestCreationsWithInitializers()
    {
        string Content = string.Join("\n", Translate(Source, "My.Tools").DafnyFiles.Select(p => p.Content));
        string Person = Names.Get(IdentifierKind.Class, "T:My.Person");
        string PersonTrait = Names.Get(IdentifierKind.Trait, "T:My.Person");
        string Initializer = Names.Get(IdentifierKind.Constructor, "M:My.Person.#ctor/init/Id,Name");
        string NamedInitializer = Names.Get(IdentifierKind.Constructor, "M:My.Person.#ctor(System.String)/init/Age");
        string SetCount = Names.Get(IdentifierKind.Method, "set_Count(System.Int32)");
        string Field = Names.Get(IdentifierKind.Field, "F:My.Person.field");
        string Named = Names.Get(IdentifierKind.Method, "Named(System.Int32,System.Int32)");
        string Tools = Names.Get(IdentifierKind.Trait, "T:My.Tools");
        string S = Names.Get(IdentifierKind.Parameter, "M:My.Tools.Make(System.String)/s");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain($"var h_1: int32 := 1;\n        var h_2: int32 := 2;\n        {Tools}.{Named}(h_2, h_1);"));
        Assert.That(Content, Does.Contain($"var h_3: {PersonTrait} := new {Person}.{Initializer}(4, {S});\n        h_3.{SetCount}(2);\n        h_3.{Field} := 5;"));
        Assert.That(Content, Does.Contain($"var h_4: {PersonTrait} := new {Person}.{NamedInitializer}(StringLiteral([120]), 1);"));
    }

    [Test]
    public void TestHoistedInitValues()
    {
        const string Declarations = "public class Shape { public int Size { get; init; } public int Area { get; init; } /// <nothrow/>\n public static int Get() { ; return 1; } /// <nothrow/>\n public static Shape Make() => new Shape { Area = Get(), Size = Get() }; }";

        string Content = Translate($"namespace My {{ {Declarations} }}", "My.Shape").DafnyFiles.Single().Content;
        string Shape = Names.Get(IdentifierKind.Class, "T:My.Shape");
        string ShapeTrait = Names.Get(IdentifierKind.Trait, "T:My.Shape");
        string Initializer = Names.Get(IdentifierKind.Constructor, "M:My.Shape.#ctor/init/Size,Area");
        string Get = Names.Get(IdentifierKind.Method, "Get");

        Assert.That(Content, Does.Contain($"var h_1: int32 := {ShapeTrait}.{Get}();\n        var h_2: int32 := h_1;\n        var h_3: int32 := {ShapeTrait}.{Get}();\n        var h_4: int32 := h_3;\n        var h_5: {ShapeTrait}? := new {Shape}.{Initializer}(h_4, h_2);"), "The values are evaluated in the order of the source, and passed in the order of the members.");
    }

    [TestCase("public class Inner { public int X { get; set; } } public class Shape { public Inner Inner { get; } = new Inner(); /// <nothrow/>\n public static Shape Make() => new Shape { Inner = { X = 1 } }; }", UnsupportedCode.NestedInitializer, "The initializer Inner = { X = 1 } is a nested initializer or an index initializer.")]
    [TestCase("public class Shape { public Shape() { Touch(); } public int Size { get; init; } /// <nothrow/>\n public static void Touch() { } /// <nothrow/>\n public static int Get() { ; return 1; } /// <nothrow/>\n public static Shape Make() => new Shape { Size = Get() }; }", UnsupportedCode.InitializerValueWithCall, "The value of the member Size in the initializer of new Shape { Size = Get() } contains a call.")]
    [TestCase("public class Shape { public static int Count { get; set; } public Shape() { Count++; } public int Size { get; init; } /// <nothrow/>\n public static int Get() { ; return 1; } /// <nothrow/>\n public static Shape Make() => new Shape { Size = Get() }; }", UnsupportedCode.InitializerValueWithCall, "The value of the member Size in the initializer of new Shape { Size = Get() } contains a call.")]
    [TestCase("public class Shape { public Shape(int a) { } public int Size { get; init; } /// <nothrow/>\n public static int Get() { ; return 1; } /// <nothrow/>\n public static Shape Make() => new Shape(Get()) { Size = Get() }; }", UnsupportedCode.InitializerValueWithCall, "The value of the member Size in the initializer of new Shape(Get()) { Size = Get() } contains a call.")]
    public void TestUnsupportedInitializers(string declarations, UnsupportedCode code, string detail)
        => Assert.That(Translate($"namespace My {{ {declarations} }}", "My.Shape").UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(code)}: {detail}"));

    private static TranslationResult Translate(string source, string typeName)
    {
        Compilation Compilation = Sample.CreateCompilation(source: source);
        INamedTypeSymbol Type = Compilation.GetTypeByMetadataName(typeName) ?? throw new AssertionException($"No type {typeName}.");

        return new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, [Type]);
    }
}
