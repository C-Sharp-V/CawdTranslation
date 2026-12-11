namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// The features of C# 15 that the translation doesn't support. .NET 10 doesn't declare the types that the compiler requires for them, which the sources declare.
[TestFixture]
internal class CSharp15Test
{
    private const string CompilerServices = """
        namespace System.Runtime.CompilerServices
        {
            public interface IUnion { object? Value { get; } }
            [System.AttributeUsage(System.AttributeTargets.Class | System.AttributeTargets.Struct)]
            public sealed class UnionAttribute : System.Attribute { }
            public sealed class IsClosedTypeAttribute : System.Attribute { }
        }
        """;

    private const string Pets = """
        namespace My
        {
            public class Cat { }
            public class Dog { }
            public union Pet(Cat, Dog);
        }
        """;

    [Test]
    public void TestListedUnion()
    {
        TranslationResult Result = Translate($"#nullable enable\n{CompilerServices}\n{Pets}", "My.Pet");

        AssertUnsupported(Result, UnsupportedCode.UnionType, "The union My.Pet is not supported.");
    }

    [TestCase("public class Owner { public Pet P { get; init; } }", "P")]
    [TestCase("public class Owner { /** <nothrow/> */ public void Adopt(Cat c) { Pet p = c; } }", "c")]
    public void TestUnionDependency(string declarations, string locationText)
    {
        TranslationResult Result = Translate($"#nullable enable\n{CompilerServices}\n{Pets}\nnamespace My {{ {declarations} }}", "My.Owner");

        AssertUnsupported(Result, UnsupportedCode.UnionType, "The union My.Pet is not supported.", locationText);
    }

    [Test]
    public void TestReferencedUnion()
    {
        CSharpCompilation Library = CSharpCompilation.Create("Pets", [CSharpSyntaxTree.ParseText($"#nullable enable\n{CompilerServices}\n{Pets}")], [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Compilation Compilation = Sample.CreateCompilation(source: "namespace Shop { public class Owner { public My.Pet P { get; init; } } }").AddReferences(Sample.CreateImageReference(Library));

        TranslationResult Result = Translate(Compilation, "Shop.Owner");

        AssertUnsupported(Result, UnsupportedCode.UnionType, "The union My.Pet is not supported.", "P");
    }

    [Test]
    public void TestClosedClass()
    {
        TranslationResult Result = Translate($"{CompilerServices}\nnamespace My {{ public closed class Shape {{ }} public class Square : Shape {{ }} }}", "My.Shape");

        AssertUnsupported(Result, UnsupportedCode.UnsupportedModifier, "The modifier closed of My.Shape is not supported.", "closed");
    }

    private static TranslationResult Translate(string source, string typeName)
        => Translate(Sample.CreateCompilation(source: source), typeName);

    private static TranslationResult Translate(Compilation compilation, string typeName)
    {
        Diagnostic[] ErrorList = [.. compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error)];

        if (ErrorList.Length > 0)
            throw new AssertionException($"The compilation has errors: {ErrorList[0]}");

        INamedTypeSymbol Type = compilation.GetTypeByMetadataName(typeName) ?? throw new AssertionException($"The type {typeName} is not found.");

        return new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(compilation, [Type]);
    }

    private static void AssertUnsupported(TranslationResult result, UnsupportedCode code, string detail, string? locationText = null)
    {
        Unsupported Feature = result.UnsupportedFeature;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(result.Status, Is.EqualTo(TranslationStatus.Unsupported));
        Assert.That(Feature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(code)}: {detail}"));

        if (locationText is not null)
            Assert.That(Feature.Location.SourceTree?.ToString().Substring(Feature.Location.SourceSpan.Start, Feature.Location.SourceSpan.Length), Does.StartWith(locationText));
    }
}
