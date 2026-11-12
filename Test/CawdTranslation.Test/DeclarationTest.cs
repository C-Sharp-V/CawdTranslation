namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class DeclarationTest
{
    [Test]
    public void TestEnum()
    {
        const string Source = "namespace My { public enum Color { Red, Green } }";

        string Name = Names.Get(IdentifierKind.Enum, "T:My.Color");
        TranslationResult Result = Translate(Source, "My.Color");
        DafnyFile File = Result.DafnyFiles.Single();

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success));
        Assert.That(File.Name, Is.EqualTo($"{Name}.dfy"));
        Assert.That(File.Content, Is.EqualTo($"newtype {Name} = int32\n"));
        Assert.That(File.TokenMap.Select(p => Source.Substring(p.CSharpSpan.Start, p.CSharpSpan.Length)), Is.All.EqualTo("Color"));
        Assert.That(Result.IdentifiersHashTable[Name].Source, Is.EqualTo("Color"));
        Assert.That(Result.IdentifiersHashTable[Name].FullIdentifier, Is.EqualTo("T:My.Color"));
    }

    [Test]
    public void TestEnumWithUnderlyingTypeAndFlags()
    {
        const string Source = "namespace My { [System.Flags] public enum Access : byte { None = 0, Read = 1 } }";

        string Name = Names.Get(IdentifierKind.Enum, "T:My.Access");
        DafnyFile File = Translate(Source, "My.Access").DafnyFiles.Single();

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(File.Content, Is.EqualTo($"newtype {Name} = uint8\n"));
        Assert.That(Source.Substring(File.TokenMap[^1].CSharpSpan.Start, File.TokenMap[^1].CSharpSpan.Length), Is.EqualTo("byte"));
    }

    [Test]
    public void TestEnumUnsupportedAttribute()
    {
        const string Source = "namespace My { public class MarkAttribute : System.Attribute { } [Mark] public enum Color { Red } }";

        AssertUnsupported(Translate(Source, "My.Color"), UnsupportedCode.UnsupportedAttribute, "The attribute My.MarkAttribute is not supported.", "Mark");
    }

    [Test]
    public void TestEnumMemberAttribute()
    {
        const string Source = "namespace My { public class MarkAttribute : System.Attribute { } public enum Color { [Mark] Red } }";

        AssertUnsupported(Translate(Source, "My.Color"), UnsupportedCode.UnsupportedAttribute, "The attribute My.MarkAttribute is not supported.", "Mark");
    }

    [Test]
    public void TestFlagsOnInterface()
    {
        const string Source = "namespace My { [System.Flags] public interface IShape { } }";

        AssertUnsupported(Translate(Source, "My.IShape"), UnsupportedCode.UnsupportedAttribute, "The attribute System.FlagsAttribute is not supported.", "System.Flags");
    }

    [Test]
    public void TestEnumUnsupportedModifier()
    {
        const string Source = "namespace My { public class Base { public enum Color { Red } } public class Derived : Base { public new enum Color { Blue } } }";

        AssertUnsupported(Translate(Source, "My.Derived+Color"), UnsupportedCode.UnsupportedModifier, "The modifier new of My.Derived.Color is not supported.", "new");
    }

    [Test]
    public void TestEmptyInterface()
    {
        const string Source = "namespace My { public interface IShape { } }";

        string Name = Names.Get(IdentifierKind.Interface, "T:My.IShape");
        DafnyFile File = Translate(Source, "My.IShape").DafnyFiles.Single();

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(File.Name, Is.EqualTo($"{Name}.dfy"));
        Assert.That(File.Content, Is.EqualTo($"trait {Name} extends object\n{{\n}}\n"));
    }

    [Test]
    public void TestInterfaceWithBases()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public interface IShape { }
                public interface IBox<T> where T : class { }
                public interface IRound : IShape, IBox<IShape> { }
            }
            """;

        string Round = Names.Get(IdentifierKind.Interface, "T:My.IRound");
        string Shape = Names.Get(IdentifierKind.Interface, "T:My.IShape");
        string Box = Names.Get(IdentifierKind.Interface, "T:My.IBox`1");
        string BoxParameter = Names.Get(IdentifierKind.TypeParameter, "T:My.IBox`1/T");
        TranslationResult Result = Translate(Source, "My.IRound");
        string[] ExpectedNames = [$"{Round}.dfy", $"{Shape}.dfy", $"{Box}.dfy"];

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.DafnyFiles.Select(p => p.Name), Is.EqualTo(ExpectedNames));
        Assert.That(Result.DafnyFiles[0].Content, Is.EqualTo($"trait {Round} extends object, {Shape}, {Box}<{Shape}>\n{{\n}}\n"));
        Assert.That(Result.DafnyFiles[2].Content, Is.EqualTo($"trait {Box}<{BoxParameter}(==)> extends object\n{{\n}}\n"));
    }

    [Test]
    public void TestTypeParameterBounds()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public interface IShape { }
                public interface IHolder<T, U> where T : notnull where U : class, IShape { }
            }
            """;

        string Holder = Names.Get(IdentifierKind.Interface, "T:My.IHolder`2");
        string Shape = Names.Get(IdentifierKind.Interface, "T:My.IShape");
        string T = Names.Get(IdentifierKind.TypeParameter, "T:My.IHolder`2/T");
        string U = Names.Get(IdentifierKind.TypeParameter, "T:My.IHolder`2/U");
        DafnyFile File = Translate(Source, "My.IHolder`2").DafnyFiles[0];

        Assert.That(File.Content, Is.EqualTo($"trait {Holder}<{T}, {U}(==) extends {Shape}> extends object\n{{\n}}\n"));
    }

    [TestCase("where T : struct", "struct, unmanaged, new() or allows ref struct")]
    [TestCase("where T : class?", "class?")]
    [TestCase("where T : IShape?", "My.IShape?")]
    [TestCase("where T : U", "U")]
    public void TestUnsupportedConstraints(string constraint, string displayed)
    {
        string Source = $$"""
            #nullable enable
            namespace My
            {
                public interface IShape { }
                public interface IHolder<T, U> {{constraint}} { }
            }
            """;

        TranslationResult Result = Translate(Source, "My.IHolder`2");

        AssertUnsupported(Result, UnsupportedCode.UnsupportedConstraint, $"The constraint {displayed} of the type parameter T is not supported.");
    }

    [Test]
    public void TestConstraintWithBases()
    {
        const string Source = """
            namespace My
            {
                public interface IShape { }
                public interface IRound : IShape { }
                public interface IHolder<T> where T : IRound { }
            }
            """;

        AssertUnsupported(Translate(Source, "My.IHolder`1"), UnsupportedCode.ConstraintWithBases, "The constraint My.IRound of the type parameter T has bases.", "IRound");
    }

    [Test]
    public void TestNestedInterface()
    {
        const string Source = "namespace My { public class Outer<T> { public interface IInner<U> { } } }";

        string Inner = Names.Get(IdentifierKind.Interface, "T:My.Outer`1.IInner`1");
        string T = Names.Get(IdentifierKind.TypeParameter, "T:My.Outer`1/T");
        string U = Names.Get(IdentifierKind.TypeParameter, "T:My.Outer`1.IInner`1/U");
        TranslationResult Result = Translate(Source, "My.Outer`1+IInner`1");
        string[] ExpectedCounterparts = ["IInner", "U"];

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.DafnyFiles.Single().Content, Is.EqualTo($"trait {Inner}<{T}, {U}> extends object\n{{\n}}\n"));
        Assert.That(Result.DafnyFiles.Single().TokenMap.Select(p => Source.Substring(p.CSharpSpan.Start, p.CSharpSpan.Length)).Distinct(), Is.EqualTo(ExpectedCounterparts), "The added type parameter T has the name of the nested type as its counterpart, and U its declaration.");
    }

    [Test]
    public void TestPartialInterface()
    {
        const string Source = """
            namespace My
            {
                public interface IA { }
                public interface IB { }
                public partial interface IShape : IA { }
                public partial interface IShape : IB, IA { }
            }
            """;

        string Shape = Names.Get(IdentifierKind.Interface, "T:My.IShape");
        string A = Names.Get(IdentifierKind.Interface, "T:My.IA");
        string B = Names.Get(IdentifierKind.Interface, "T:My.IB");
        DafnyFile File = Translate(Source, "My.IShape").DafnyFiles[0];
        TokenMapping FirstComma = File.TokenMap.First(p => File.Content.Substring(p.DafnySpan.Start, p.DafnySpan.Length) == ",");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(File.Content, Is.EqualTo($"trait {Shape} extends object, {A}, {B}\n{{\n}}\n"));
        Assert.That(FirstComma.CSharpSpan.Start, Is.EqualTo(Source.IndexOf("IShape : IA", StringComparison.Ordinal) + "IShape : ".Length), "IA is first listed in the first part.");
    }

    [Test]
    public void TestGenericBaseTwice()
    {
        const string Source = """
            namespace My
            {
                public interface IBox<T> { }
                public interface IIntBox : IBox<int> { }
                public interface IBoth : IIntBox, IBox<bool> { }
            }
            """;

        AssertUnsupported(Translate(Source, "My.IBoth"), UnsupportedCode.GenericBaseTwice, "The bases of My.IBoth contain My.IBox<T> with different type arguments.", "IBoth");
    }

    [Test]
    public void TestInheritedSignatureConflict()
    {
        const string Source = """
            namespace My
            {
                public interface I1 { void M(); }
                public interface I2 { void M(); }
                public interface I3 : I1, I2 { }
            }
            """;

        AssertUnsupported(Translate(Source, "My.I3"), UnsupportedCode.InheritedSignatureConflict, "My.I3 inherits two different methods with the signature M: My.I1.M() and My.I2.M().", "I3");
    }

    [Test]
    public void TestSameMethodThroughSeveralPaths()
    {
        const string Source = """
            namespace My
            {
                public interface IBase { }
                public interface I1 : IBase { }
                public interface I2 : IBase { }
                public interface I3 : I1, I2 { }
            }
            """;

        Assert.That(Translate(Source, "My.I3").Status, Is.EqualTo(TranslationStatus.Success));
    }

    [TestCase("static void M() { }", UnsupportedCode.InterfaceStaticMember, "The static member M of the interface My.IShape is not supported.")]
    [TestCase("void M() { }", UnsupportedCode.InterfaceMemberWithBody, "The member M of the interface My.IShape has a body.")]
    [TestCase("event System.EventHandler E;", UnsupportedCode.UnsupportedMemberKind, "The member E of the interface My.IShape is not a method or a property.")]
    public void TestUnsupportedInterfaceMembers(string member, UnsupportedCode code, string detail)
    {
        string Source = $"namespace My {{ public interface IShape {{ {member} }} }}";

        AssertUnsupported(Translate(Source, "My.IShape"), code, detail);
    }

    [Test]
    public void TestInterfaceMethods()
    {
        const string Source = "namespace My { public interface IShape { void Draw(); /** <nothrow/> */ int Area(); } }";
        const string Frame = "modifies (iset o: object {:nowarn} | true)";

        string Shape = Names.Get(IdentifierKind.Interface, "T:My.IShape");
        string Draw = Names.Get(IdentifierKind.Method, "Draw");
        string Area = Names.Get(IdentifierKind.Method, "Area");

        string Expected = $"trait {Shape} extends object\n{{\n    method {Draw}() returns (result: Outcome<()>)\n        {Frame}\n\n    method {Area}() returns (result: int32)\n        {Frame}\n}}\n";

        Assert.That(Translate(Source, "My.IShape").DafnyFiles[0].Content, Is.EqualTo(Expected));
    }

    [Test]
    public void TestInterfaceProperty()
    {
        const string Source = "namespace My { public interface IShape { int Size { get; } } }";

        string Getter = Names.Get(IdentifierKind.Method, "get_Size");

        Assert.That(Translate(Source, "My.IShape").DafnyFiles[0].Content, Does.Contain($"    function {Getter}(): int32\n        reads *\n}}"));
    }

    [Test]
    public void TestMutableStructure()
    {
        const string Source = "namespace My { public struct Point { } }";

        AssertUnsupported(Translate(Source, "My.Point"), UnsupportedCode.MutableStructure, "The structure My.Point is not readonly.", "Point");
    }

    [Test]
    public void TestUnsupportedSymbolKinds()
    {
        const string Source = "namespace My { public delegate void Handler(); public class Shape { public void M() { } } }";

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        ISymbol Method = GetType(Compilation, "My.Shape").GetMembers("M").Single();

        using IDisposable Scope = Assert.EnterMultipleScope();
        AssertUnsupported(Translate(Compilation, GetType(Compilation, "My.Handler")), UnsupportedCode.UnsupportedSymbolKind, "The symbol My.Handler is not a class, a record, an interface, an enum or a readonly structure.", "Handler");
        AssertUnsupported(Translate(Compilation, Method), UnsupportedCode.UnsupportedSymbolKind, "The symbol My.Shape.M() is not a class, a record, an interface, an enum or a readonly structure.", "M");
    }

    [Test]
    public void TestEmbeddedTypes()
    {
        const string Source = """
            namespace Microsoft.CodeAnalysis { internal sealed class EmbeddedAttribute : System.Attribute { } }
            namespace My
            {
                [Microsoft.CodeAnalysis.Embedded] internal enum Polyfill { A }
                [Microsoft.CodeAnalysis.Embedded] internal class Container { internal class Helper { } }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        TranslationResult Result = Translate(Compilation, GetType(Compilation, "Microsoft.CodeAnalysis.EmbeddedAttribute"), GetType(Compilation, "My.Polyfill"), GetType(Compilation, "My.Container+Helper"));

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success));
        Assert.That(Result.DafnyFiles, Is.Empty);
    }

    [Test]
    public void TestSymbolsWithoutSource()
    {
        Compilation Compilation = Sample.CreateCompilation();
        TranslationResult Declared = Translate(Compilation, Compilation.GetSpecialType(SpecialType.System_String));
        TranslationResult Undeclared = Translate(Compilation, GetType(Compilation, "System.Random"));

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Declared.Status, Is.EqualTo(TranslationStatus.Success));
        Assert.That(Declared.DafnyFiles, Is.Empty);
        AssertUnsupported(Undeclared, UnsupportedCode.SymbolWithoutSource, "The type System.Random has no source, and is not declared in the CAWD framework.");
        Assert.That(Undeclared.UnsupportedFeature.Location, Is.EqualTo(Location.None));
    }

    [Test]
    public void TestTypeOfAnotherCompilation()
    {
        Compilation Library = Sample.CreateCompilation("Sample.Library", "namespace Lib { public interface IShape { } }");
        Compilation Application = Sample.CreateCompilation("Sample.Application", "namespace App { public interface IRound : Lib.IShape { } }").AddReferences(Sample.CreateImageReference(Library));
        string Shape = Names.Get(IdentifierKind.Interface, "T:Lib.IShape");

        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate([Application, Library], [GetType(Application, "App.IRound")]);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success));
        Assert.That(Result.DafnyFiles.Select(p => p.Name), Has.Member($"{Shape}.dfy"));
    }

    [Test]
    public void TestTypeOfAnotherVersion()
    {
        const string VersionedSource = """[assembly: System.Reflection.AssemblyVersion("2.0.0.0")] namespace Lib { public interface IShape { } }""";

        Compilation Library = Sample.CreateCompilation("Sample.Library", "namespace Lib { public interface IShape { } }");
        Compilation Versioned = Sample.CreateCompilation("Sample.Library", VersionedSource);
        Compilation Application = Sample.CreateCompilation("Sample.Application", "namespace App { public interface IRound : Lib.IShape { } }").AddReferences(Sample.CreateImageReference(Library));

        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate([Application, Versioned], [GetType(Application, "App.IRound")]);

        AssertUnsupported(Result, UnsupportedCode.SymbolWithoutSource, "The type Lib.IShape belongs to version 0.0.0.0 of the assembly Sample.Library, but the compilation of that assembly has version 2.0.0.0.");
    }

    [Test]
    public void TestTypeMissingFromAnotherCompilation()
    {
        Compilation Library = Sample.CreateCompilation("Sample.Library", "namespace Lib { public interface IShape { } }");
        Compilation Changed = Sample.CreateCompilation("Sample.Library", "namespace Lib { public interface IForm { } }");
        Compilation Application = Sample.CreateCompilation("Sample.Application", "namespace App { public interface IRound : Lib.IShape { } }").AddReferences(Sample.CreateImageReference(Library));

        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate([Application, Changed], [GetType(Application, "App.IRound")]);

        AssertUnsupported(Result, UnsupportedCode.SymbolWithoutSource, "The type Lib.IShape is not found in the compilation of the assembly Sample.Library.");
    }

    [Test]
    public void TestPartWithoutBases()
    {
        const string Source = "namespace My { public interface IA { } public partial interface IShape { } public partial interface IShape : IA { } }";

        string Shape = Names.Get(IdentifierKind.Interface, "T:My.IShape");
        string A = Names.Get(IdentifierKind.Interface, "T:My.IA");

        Assert.That(Translate(Source, "My.IShape").DafnyFiles[0].Content, Is.EqualTo($"trait {Shape} extends object, {A}\n{{\n}}\n"));
    }

    [Test]
    public void TestFrameworkTypeAsConstraint()
    {
        const string Source = "#nullable enable\nnamespace My { public interface IHolder<T> where T : System.IDisposable { } }";

        string Holder = Names.Get(IdentifierKind.Interface, "T:My.IHolder`1");
        string T = Names.Get(IdentifierKind.TypeParameter, "T:My.IHolder`1/T");
        string Disposable = Names.Get(IdentifierKind.Interface, TestFramework.DisposableId);

        Assert.That(Translate(Source, "My.IHolder`1").DafnyFiles[0].Content, Is.EqualTo($"trait {Holder}<{T} extends {Disposable}> extends object\n{{\n}}\n"));
    }

    [Test]
    public void TestNestedTypeOfConstrainedType()
    {
        const string Source = "#nullable enable\nnamespace My { public interface IShape { } public class Outer<T> where T : class, IShape { public interface IInner { } } }";

        string Inner = Names.Get(IdentifierKind.Interface, "T:My.Outer`1.IInner");
        string T = Names.Get(IdentifierKind.TypeParameter, "T:My.Outer`1/T");
        string Shape = Names.Get(IdentifierKind.Interface, "T:My.IShape");
        DafnyFile File = Translate(Source, "My.Outer`1+IInner").DafnyFiles[0];
        string[] ExpectedCounterparts = ["IInner"];

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(File.Content, Is.EqualTo($"trait {Inner}<{T}(==) extends {Shape}> extends object\n{{\n}}\n"));
        Assert.That(File.TokenMap.Select(p => Source.Substring(p.CSharpSpan.Start, p.CSharpSpan.Length)).Distinct(), Is.EqualTo(ExpectedCounterparts));
    }

    [Test]
    public void TestAttributeInGlobalNamespace()
    {
        const string Source = "public class MarkAttribute : System.Attribute { } namespace My { [Mark] public interface IShape { } }";

        AssertUnsupported(Translate(Source, "My.IShape"), UnsupportedCode.UnsupportedAttribute, "The attribute MarkAttribute is not supported.", "Mark");
    }

    [Test]
    public void TestIgnoredAttributes()
    {
        const string Source = """
            namespace System.ComponentModel.DataAnnotations { public class RangeAttribute : System.Attribute { } }
            namespace My
            {
                [System.Diagnostics.DebuggerDisplay("Shape")] public interface IShape { }
                public enum Level { [System.ComponentModel.DataAnnotations.Range] Low }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);

        Assert.That(Translate(Compilation, GetType(Compilation, "My.IShape"), GetType(Compilation, "My.Level")).Status, Is.EqualTo(TranslationStatus.Success));
    }

    [TestCase("NUnit.Framework")]
    [TestCase("Microsoft.VisualStudio.TestTools.UnitTesting")]
    [TestCase("Xunit")]
    public void TestIgnoredTestFrameworkAttributes(string attributeNamespace)
    {
        string Source = $$"""
            namespace {{attributeNamespace}}
            {
                public class FixtureAttribute : System.Attribute { }
                public class CaseAttribute : System.Attribute { public CaseAttribute(int value) { } public string? Name { get; set; } }
                public class ValuesAttribute : System.Attribute { public ValuesAttribute(params int[] values) { } }
            }
            namespace My
            {
                [{{attributeNamespace}}.Fixture]
                public class Tests
                {
                    /// <nothrow/>
                    [{{attributeNamespace}}.Case(1, Name = "First")]
                    public int Check([{{attributeNamespace}}.Values(1, 2)] int value) => value;
                }
            }
            """;

        TranslationResult Result = Translate(Source, "My.Tests");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        Assert.That(Result.DafnyFiles[0].Content, Does.Contain(Names.Get(IdentifierKind.Method, "Check(System.Int32)")), "The test method is translated.");
    }

    private static TranslationResult Translate(string source, string typeName)
    {
        Compilation Compilation = Sample.CreateCompilation(source: source);

        return Translate(Compilation, GetType(Compilation, typeName));
    }

    private static TranslationResult Translate(Compilation compilation, params ReadOnlySpan<ISymbol> symbols)
        => new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(compilation, symbols);

    private static INamedTypeSymbol GetType(Compilation compilation, string metadataName)
        => compilation.GetTypeByMetadataName(metadataName) ?? throw new AssertionException($"The type {metadataName} is not found.");

    private static void AssertUnsupported(TranslationResult result, UnsupportedCode code, string detail, string? locationText = null)
    {
        Unsupported Feature = result.UnsupportedFeature;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(result.Status, Is.EqualTo(TranslationStatus.Unsupported));
        Assert.That(Feature.Code, Is.EqualTo(code));
        Assert.That(Feature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(code)}: {detail}"));

        if (locationText is not null)
            Assert.That(Feature.Location.SourceTree?.ToString().Substring(Feature.Location.SourceSpan.Start, Feature.Location.SourceSpan.Length), Does.StartWith(locationText));
    }
}
