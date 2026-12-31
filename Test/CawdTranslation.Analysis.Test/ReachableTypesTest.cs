namespace CSharpV.Cawd.Translation.Analysis.Test;

using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class ReachableTypesTest
{
    private const string Declarations = """
        #nullable enable
        using System;
        using System.Collections.Generic;
        public class Animal { public Owner? Master; private int[] Scores = []; }
        public class Dog : Animal { public Collar? Neck; }
        public sealed class Cat : Animal, INamed { public string Name => string.Empty; }
        public class Owner { public string Name = string.Empty; public static Bell? Shared; }
        public class Collar { public Tag Label; }
        public struct Tag { public Bell? Ring; }
        public class Bell { public Bell? Next; }
        public interface INamed { string Name { get; } }
        public interface IOther { }
        public class Box<T> { public T? Value; }
        public class Holder<T> { public __TYPE__? First; public __OTHER__? Second; }
        """;

    // An object has a single class. The elements of an array of a class can be of a derived class, and two constructed types can be the same type.
    [TestCase("Animal", "Owner", true)]
    [TestCase("Animal", "Dog", false)]
    [TestCase("Dog", "Animal", false)]
    [TestCase("Dog", "Cat", true)]
    [TestCase("Dog", "INamed", false)]
    [TestCase("INamed", "Dog", false)]
    [TestCase("Cat", "INamed", false)]
    [TestCase("INamed", "Cat", false)]
    [TestCase("Cat", "IOther", true)]
    [TestCase("IOther", "Cat", true)]
    [TestCase("INamed", "IOther", false)]
    [TestCase("Box<int>", "Box<string>", true)]
    [TestCase("Box<int>", "Box<int>", false)]
    [TestCase("Box<int>", "Box<T>", false)]
    [TestCase("Box<T>", "Box<int>", false)]
    [TestCase("Box<int>", "Animal", true)]
    [TestCase("int[]", "Animal", true)]
    [TestCase("Animal", "int[]", true)]
    [TestCase("int[]", "IList<int>", false)]
    [TestCase("IList<int>", "int[]", false)]
    [TestCase("int[]", "long[]", true)]
    [TestCase("int[]", "int[]", false)]
    [TestCase("int[]", "string[]", true)]
    [TestCase("Animal[]", "Dog[]", false)]
    [TestCase("Dog[]", "Owner[]", true)]
    [TestCase("T[]", "int[]", false)]
    [TestCase("int[]", "T[]", false)]
    [TestCase("T", "Animal", false)]
    [TestCase("List<int[]>", "List<T[]>", false)]
    public void TestIsUnrelated(string type, string other, bool expected)
    {
        GetTypes(type, other, out ITypeSymbol Type, out ITypeSymbol OtherType);

        Assert.That(ReachableTypes.IsUnrelated(Type, OtherType), Is.EqualTo(expected));
    }

    // The fields of the derived classes and of the classes that implement an interface are reached, and not the static fields.
    [TestCase("Animal", "Animal, Bell, Collar, Owner, int[]")]
    [TestCase("Cat", "Cat, Owner, int[]")]
    [TestCase("INamed", "INamed, Owner, int[]")]
    [TestCase("IOther", "IOther")]
    [TestCase("Owner", "Owner")]
    [TestCase("Bell", "Bell")]
    [TestCase("Bell[]", "Bell, Bell[]")]
    [TestCase("List<Tag>", "Bell, System.Collections.Generic.List<Tag>")]
    [TestCase("Box<Bell>", "Bell, Box<Bell>")]
    [TestCase("Action<Bell>", "")]
    [TestCase("DayOfWeek", "")]
    [TestCase("string", "")]
    public void TestGet(string type, string expected)
    {
        GetTypes(type, "string", out ITypeSymbol Type, out _);

        Assert.That(string.Join(", ", ReachableTypes.Get(Type).Select(p => p.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString().Replace("?", string.Empty, System.StringComparison.Ordinal)).Order(System.StringComparer.Ordinal)), Is.EqualTo(expected));
    }

    private static void GetTypes(string type, string other, out ITypeSymbol symbol, out ITypeSymbol otherSymbol)
    {
        Compilation Compilation = Sample.CreateCompilation(source: Declarations.Replace("__TYPE__", type, System.StringComparison.Ordinal).Replace("__OTHER__", other, System.StringComparison.Ordinal));
        INamedTypeSymbol Holder = Compilation.GetTypeByMetadataName("Holder`1") ?? throw new AssertionException("No type Holder.");

        Assert.That(Compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error), Is.Empty);

        symbol = Holder.GetMembers("First").OfType<IFieldSymbol>().Single().Type;
        otherSymbol = Holder.GetMembers("Second").OfType<IFieldSymbol>().Single().Type;
    }
}
