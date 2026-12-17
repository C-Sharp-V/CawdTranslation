namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class ReferencedCompilationTest
{
    private const string LibrarySource = """
        #nullable enable
        namespace Lib
        {
            public class Account
            {
                public int Balance;
                public static int Count;

                public Account(int id) { }

                public int Floor { get; init; }
            }

            public record Person(int Id, int Age);

            public readonly struct Size
            {
                public int W { get; init; }
            }

            public class Box<T>
            {
                public readonly T Item;

                public Box(T item) { Item = item; }
            }
        }
        """;

    [Test]
    public void TestCreation()
    {
        TranslationResult Result = Translate("Account a = new Account(1); return 0;");
        string Class = Names.Get(IdentifierKind.Class, "T:Lib.Account");
        string Constructor = Names.Get(IdentifierKind.Constructor, "M:Lib.Account.#ctor(System.Int32)");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        Assert.That(GetUserContent(Result), Does.Contain($"new {Class}.{Constructor}(1)"));
        Assert.That(Result.DafnyFiles.Select(p => p.Name), Has.Member($"{Class}.dfy"), "The type of another compilation is translated from its source.");
    }

    [Test]
    public void TestInitializerConstructor()
    {
        TranslationResult Result = Translate("Account a = new Account(1) { Floor = 2 }; return 0;");
        string Class = Names.Get(IdentifierKind.Class, "T:Lib.Account");
        string Constructor = Names.Get(IdentifierKind.Constructor, "M:Lib.Account.#ctor(System.Int32)/init/Floor");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(GetUserContent(Result), Does.Contain($"new {Class}.{Constructor}(1, 2)"));
        Assert.That(Result.DafnyFiles.Single(p => p.Name == $"{Class}.dfy").Content, Does.Contain($"constructor {Constructor}("), "The class declares the initializer constructor that another compilation uses.");
    }

    [Test]
    public void TestFields()
    {
        TranslationResult Result = Translate("Account a = new Account(1); a.Balance = 2; Account.Count = a.Balance; Box<int> b = new Box<int>(3); return b.Item;");
        string Balance = Names.Get(IdentifierKind.Field, "F:Lib.Account.Balance");
        string Count = Names.Get(IdentifierKind.Field, "F:Lib.Account.Count");
        string Item = Names.Get(IdentifierKind.Field, "F:Lib.Box`1.Item");
        string State = Names.Get(IdentifierKind.StaticStateFunction, "T:Lib.Account");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        Assert.That(GetUserContent(Result), Does.Contain($".{Balance} := 2;"));
        Assert.That(GetUserContent(Result), Does.Contain($"{State}().{Count}"), "A static field of another compilation is in its static state.");
        Assert.That(GetUserContent(Result), Does.Contain($".{Item}"), "A field of a generic type of another compilation is the field of its source.");
    }

    [Test]
    public void TestWith()
    {
        TranslationResult Result = Translate("Person p = new Person(1, 2); Person q = p with { Age = 3 }; Size s = new Size { W = 1 }; Size t = s with { W = 2 }; return 0;");
        string W = Names.Get(IdentifierKind.Field, "P:Lib.Size.W");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        Assert.That(GetUserContent(Result), Does.Contain($".({W} := 2)"));
    }

    [Test]
    public void TestMissingMember()
    {
        const string Changed = """
            namespace Lib
            {
                public class Account
                {
                    public Account(int id) { }
                }
            }
            """;

        Compilation Library = Sample.CreateCompilation("Sample.Library", LibrarySource);
        Compilation Application = CreateApplication("Account a = new Account(1); return a.Balance;", Library);
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate([Application, Sample.CreateCompilation("Sample.Library", Changed)], [GetUser(Application)]);

        Assert.That(Result.UnsupportedFeature.Message, Is.EqualTo("CAWD1002: The member Lib.Account.Balance is not found in the compilation of the assembly Sample.Library."));
    }

    [Test]
    public void TestCompilationReference()
    {
        const string Records = """
            #nullable enable
            namespace Lib
            {
                public record Contract(int A)
                {
                    public virtual bool Equals(Contract? other)
                        => other is not null &&
                           EqualityContract == other.EqualityContract &&
                           A == other.A;

                    public override int GetHashCode() => A;

                    /// <precondition condition="b &gt; 0" cref="System.ArgumentOutOfRangeException"/>
                    /// <nothrow/>
                    public int Scale(int b) => b;
                }
            }
            """;

        // The library is referenced as a compilation, as a project of a solution: the application sees copies of its symbols, made for its own references.
        Compilation Library = Sample.CreateCompilation("Sample.Library", Records);
        Compilation Application = Sample.CreateCompilation("Sample.Application", """
            namespace App
            {
                public static class User
                {
                    /// <nothrow/>
                    public static int Use(Lib.Contract a, Lib.Contract b) { int Scaled = a.Scale(1); return a == b ? Scaled : 0; }
                }
            }
            """).AddReferences(Library.ToMetadataReference());
        INamedTypeSymbol User = GetUser(Application);
        ITypeSymbol Seen = User.GetMembers("Use").OfType<IMethodSymbol>().First().Parameters[0].Type;

        Assert.That(Seen, Is.Not.EqualTo(Library.GetTypeByMetadataName("Lib.Contract")).Using(SymbolEqualityComparer.Default), "The test needs a copy of the symbol of the library.");

        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate([Application, Library], [User]);
        string Scale = Names.Get(IdentifierKind.Method, "Scale(System.Int32)");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        Assert.That(Result.DafnyFiles.Single(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:Lib.Contract")}.dfy").Content, Does.Contain($"function {Scale}(").And.Contain("requires ("), "The record is translated from the symbols of its own compilation, where Scale is a pure method.");
        Assert.That(GetUserContent(Result), Does.Contain($".{Scale}(1)"));
    }

    private static TranslationResult Translate(string body)
    {
        Compilation Library = Sample.CreateCompilation("Sample.Library", LibrarySource);
        Compilation Application = CreateApplication(body, Library);

        return new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate([Application, Library], [GetUser(Application)]);
    }

    private static Microsoft.CodeAnalysis.CSharp.CSharpCompilation CreateApplication(string body, Compilation library)
        => Sample.CreateCompilation("Sample.Application", $$"""
            #nullable enable
            using Lib;
            namespace App
            {
                public static class User
                {
                    /// <nothrow/>
                    public static int Use() { {{body}} }
                }
            }
            """).AddReferences(Sample.CreateImageReference(library));

    private static INamedTypeSymbol GetUser(Compilation application)
        => application.GetTypeByMetadataName("App.User") ?? throw new AssertionException("No type App.User.");

    private static string GetUserContent(TranslationResult result)
        => result.DafnyFiles.Single(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:App.User")}.dfy").Content;
}
