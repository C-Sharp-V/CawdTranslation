namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class MemberTest
{
    [Test]
    public void TestDefaults()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public enum Color { Red }
                public class Shape
                {
                    bool flag; char letter; Color color; long big; int? maybe; (int, bool) pair; string? name; int[]? values;
                }
            }
            """;

        string Content = Translate(Source, "My.Shape").DafnyFiles.Single(p => p.Name.StartsWith("c_", StringComparison.Ordinal)).Content;
        string[] Expected = ["flag", "letter", "color", "big", "maybe", "pair", "name", "values"];
        string[] Defaults = ["false", "0", "0", "0", "NoValue", "(0, false)", "null", "null"];

        using IDisposable Scope = Assert.EnterMultipleScope();
        for (int i = 0; i < Expected.Length; i++)
            Assert.That(Content, Does.Contain($"{Names.Get(IdentifierKind.Field, $"F:My.Shape.{Expected[i]}")} := {Defaults[i]};"));
    }

    [Test]
    public void TestConstants()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public enum Color { Red, Green }
                public class Shape
                {
                    readonly int negative = -5; readonly char letter = 'a'; readonly string text = "ab"; readonly string? none = null; readonly bool flag = true; readonly Color color = Color.Green; readonly int sum = 1 + 2;
                }
            }
            """;

        string Content = Translate(Source, "My.Shape").DafnyFiles[0].Content;
        string[] Fields = ["negative", "letter", "text", "none", "flag", "color", "sum"];
        string[] Values = ["(-5)", "97", "StringLiteral([97, 98])", "null", "true", "1", "3"];

        using IDisposable Scope = Assert.EnterMultipleScope();
        for (int i = 0; i < Fields.Length; i++)
            Assert.That(Content, Does.Contain($"{Names.Get(IdentifierKind.Field, $"F:My.Shape.{Fields[i]}")} := {Values[i]};"));
    }

    [Test]
    public void TestReadonlyFieldWithDefault()
    {
        const string Source = "namespace My { public class Shape { readonly int size; } }";

        string Size = Names.Get(IdentifierKind.Field, "F:My.Shape.size");

        Assert.That(Translate(Source, "My.Shape").DafnyFiles[0].Content, Does.Contain($"{Size} := 0;\n        new;"));
    }

    [Test]
    public void TestImplicitConstructors()
    {
        const string Source = "namespace My { public class Base { } public class Derived : Base { } }";

        string BaseBody = Names.Get(IdentifierKind.ConstructorBody, "M:My.Base.#ctor");
        string DerivedBody = Names.Get(IdentifierKind.ConstructorBody, "M:My.Derived.#ctor");

        Assert.That(Translate(Source, "My.Derived").DafnyFiles[0].Content, Does.Contain($"new;\n        this.{BaseBody}();\n        this.{DerivedBody}();"));
    }

    [Test]
    public void TestDerivedFromFramework()
    {
        const string Source = "namespace My { public class Failure : System.Exception { public Failure() : base(\"failure\") { } } }";

        string Body = Names.Get(IdentifierKind.ConstructorBody, "M:My.Failure.#ctor");
        TranslationResult Result = Translate(Source, "My.Failure");
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.DafnyFiles[0].Content, Does.Contain($"new;\n        this.{Body}();\n    }}"), "The initializer of a class derived from a framework class is ignored.");
        Assert.That(Result.DafnyFiles[0].Content, Does.Contain($"extends object, {Names.Get(IdentifierKind.Trait, TestFramework.ExceptionId)}"));
    }

    [Test]
    public void TestBaseOfAnotherCompilation()
    {
        Compilation Library = Sample.CreateCompilation("Sample.Library", "namespace Lib { public class Base { protected readonly int x; public Base(int x) { this.x = x; } } }");
        Compilation Application = Sample.CreateCompilation("Sample.Application", "namespace App { public class Derived : Lib.Base { public Derived() : base(1) { } } }").AddReferences(Sample.CreateImageReference(Library));
        INamedTypeSymbol Derived = Application.GetTypeByMetadataName("App.Derived") ?? throw new AssertionException("No type.");
        string BaseBody = Names.Get(IdentifierKind.ConstructorBody, "M:Lib.Base.#ctor(System.Int32)");

        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate([Application, Library], [Derived]);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        Assert.That(Result.DafnyFiles[0].Content, Does.Contain($"this.{BaseBody}("));
    }

    [Test]
    public void TestBaseWithoutSource()
    {
        Compilation Library = Sample.CreateCompilation("Sample.Library", "namespace Lib { public class Base { } }");
        Compilation Application = Sample.CreateCompilation("Sample.Application", "namespace App { public class Derived : Lib.Base { } }").AddReferences(Sample.CreateImageReference(Library));
        INamedTypeSymbol Derived = Application.GetTypeByMetadataName("App.Derived") ?? throw new AssertionException("No type.");

        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate([Application], [Derived]);

        Assert.That(Result.UnsupportedFeature.Code, Is.EqualTo(UnsupportedCode.SymbolWithoutSource));
    }

    [Test]
    public void TestFactsOnlyForOwnParameters()
    {
        const string Source = """
            namespace My
            {
                public class Shape
                {
                    readonly int size;
                    int count;
                    public Shape(int size) { this.size = size; }
                    public Shape() : this(3) { }
                }
            }
            """;

        string Size = Names.Get(IdentifierKind.Field, "F:My.Shape.size");
        string Content = Translate(Source, "My.Shape").DafnyFiles[0].Content;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content.Split("requires").Length - 1, Is.EqualTo(1), "Only the constructor that assigns size has a fact.");
        Assert.That(Content, Does.Contain($"requires this.{Size} == "));
    }

    [Test]
    public void TestConstructorBody()
    {
        const string Source = "namespace My { public class Shape { int count; public Shape() { count = 1; } } }";

        string Body = Names.Get(IdentifierKind.ConstructorBody, "M:My.Shape.#ctor");
        string Count = Names.Get(IdentifierKind.Field, "F:My.Shape.count");

        Assert.That(Translate(Source, "My.Shape").DafnyFiles[0].Content, Does.Contain($"method {Body}()\n        modifies (iset o: object {{:nowarn}} | true)\n    {{\n        {Count} := 1;\n    }}"));
    }

    [TestCase("public Shape() { size = Get(); } int Get() => 0;")]
    [TestCase("public Shape() { size = count; }")]
    public void TestReadonlyFieldAssignedInConstructorBody(string members)
    {
        string Source = $"namespace My {{ public class Shape {{ readonly int size; int count; {members} }} }}";

        Assert.That(Translate(Source, "My.Shape").UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(UnsupportedCode.ReadonlyFieldAssignment)}: The readonly field size is assigned outside the first phase of a constructor."));
    }

    [Test]
    public void TestGenericMethod()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public interface IShape { }
                public class Shape
                {
                    public void Draw<T, U>(T first, U second, params int[] values) where U : class, IShape { }
                }
            }
            """;

        string Draw = Names.Get(IdentifierKind.Method, "Draw``2(``0,``1,System.Int32[])");
        string T = Names.Get(IdentifierKind.TypeParameter, "Draw``2(``0,``1,System.Int32[])/T");
        string U = Names.Get(IdentifierKind.TypeParameter, "Draw``2(``0,``1,System.Int32[])/U");
        string First = Names.Get(IdentifierKind.Parameter, "M:My.Shape.Draw``2(``0,``1,System.Int32[])/first");
        string Second = Names.Get(IdentifierKind.Parameter, "M:My.Shape.Draw``2(``0,``1,System.Int32[])/second");
        string Values = Names.Get(IdentifierKind.Parameter, "M:My.Shape.Draw``2(``0,``1,System.Int32[])/values");
        string Shape = Names.Get(IdentifierKind.Interface, "T:My.IShape");

        Assert.That(Translate(Source, "My.Shape").DafnyFiles[0].Content, Does.Contain($"method {Draw}<{T}, {U}(==) extends {Shape}>({First}: {T}, {Second}: {U}, {Values}: array<int32>)"));
    }

    [Test]
    public void TestOverridingGenericMethod()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public class Base { public virtual void Draw<T>(T value) where T : class { } }
                public class Derived : Base { public override void Draw<U>(U value) { } }
            }
            """;

        string Draw = Names.Get(IdentifierKind.Method, "Draw``1(``0)");
        string T = Names.Get(IdentifierKind.TypeParameter, "Draw``1(``0)/T");

        Assert.That(Translate(Source, "My.Derived").DafnyFiles[0].Content, Does.Contain($"method {Draw}<{T}(==)>("), "The overriding method repeats the inherited constraint, with the name of the root type parameter.");
    }

    [Test]
    public void TestReferenceParametersOfMethodThatCannotThrow()
    {
        const string Source = """
            namespace My
            {
                public abstract class Shape
                {
                    /// <nothrow/>
                    public abstract int Draw(int a, ref int b, out bool c, in int d);
                    public void Move(ref int x) { }
                }
            }
            """;

        string Draw = Names.Get(IdentifierKind.Method, "Draw(System.Int32,System.Int32@,System.Boolean@,System.Int32@)");
        string A = Names.Get(IdentifierKind.Parameter, "M:My.Shape.Draw(System.Int32,System.Int32@,System.Boolean@,System.Int32@)/a");
        string B = Names.Get(IdentifierKind.Parameter, "M:My.Shape.Draw(System.Int32,System.Int32@,System.Boolean@,System.Int32@)/b");
        string IncomingB = Names.Get(IdentifierKind.IncomingValue, "M:My.Shape.Draw(System.Int32,System.Int32@,System.Boolean@,System.Int32@)/b");
        string C = Names.Get(IdentifierKind.Parameter, "M:My.Shape.Draw(System.Int32,System.Int32@,System.Boolean@,System.Int32@)/c");
        string D = Names.Get(IdentifierKind.Parameter, "M:My.Shape.Draw(System.Int32,System.Int32@,System.Boolean@,System.Int32@)/d");
        string Move = Names.Get(IdentifierKind.Method, "Move(System.Int32@)");
        string X = Names.Get(IdentifierKind.Parameter, "M:My.Shape.Move(System.Int32@)/x");
        string IncomingX = Names.Get(IdentifierKind.IncomingValue, "M:My.Shape.Move(System.Int32@)/x");
        string Content = Translate(Source, "My.Shape").DafnyFiles[0].Content;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain($"method {Draw}({A}: int32, {IncomingB}: int32, {D}: int32) returns (result: int32, {B}: int32, {C}: bool)\n"));
        Assert.That(Content, Does.Contain($"method {Move}({IncomingX}: int32) returns ({X}: int32)\n"));
        Assert.That(Content, Does.Contain($"{{\n        {X} := {IncomingX};\n    }}"));
    }

    [Test]
    public void TestReferenceParametersOfMethodThatCanThrow()
    {
        const string Source = """
            namespace My
            {
                public abstract class Shape
                {
                    public virtual void Move(ref int x, in int z) { }
                    public abstract int Size(out bool y);
                }
            }
            """;

        const string Id = "M:My.Shape.Move(System.Int32@,System.Int32@)";

        string Move = Names.Get(IdentifierKind.Method, "Move(System.Int32@,System.Int32@)");
        string Implementation = Names.Get(IdentifierKind.ImplementationMethod, Id);
        string X = Names.Get(IdentifierKind.Parameter, $"{Id}/x");
        string IncomingX = Names.Get(IdentifierKind.IncomingValue, $"{Id}/x");
        string Z = Names.Get(IdentifierKind.Parameter, $"{Id}/z");
        string Size = Names.Get(IdentifierKind.Method, "Size(System.Boolean@)");
        string Content = Translate(Source, "My.Shape").DafnyFiles[0].Content;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain($"method {Move}({IncomingX}: int32, {Z}: int32) returns (result: Outcome<((), int32)>)\n"));
        Assert.That(Content, Does.Contain($"{{\n        result := {Implementation}({IncomingX}, {Z});\n        return;\n    }}"));
        Assert.That(Content, Does.Contain($"method {Implementation}({IncomingX}: int32, {Z}: int32) returns (result: Outcome<((), int32)>)\n"));
        Assert.That(Content, Does.Contain($"{{\n        var {X}: int32 := {IncomingX};\n        result := Normal(((), {X}));\n    }}"));
        Assert.That(Content, Does.Contain($"method {Size}() returns (result: Outcome<(int32, bool)>)\n"));
    }

    [Test]
    public void TestReferenceParametersOfDispatcherThatCannotThrow()
    {
        const string Source = """
            namespace My
            {
                public class Shape
                {
                    /// <nothrow/>
                    public virtual void Move(int a, ref int x) { }
                }
            }
            """;

        const string Id = "M:My.Shape.Move(System.Int32,System.Int32@)";

        string Implementation = Names.Get(IdentifierKind.ImplementationMethod, Id);
        string A = Names.Get(IdentifierKind.Parameter, $"{Id}/a");
        string X = Names.Get(IdentifierKind.Parameter, $"{Id}/x");
        string IncomingX = Names.Get(IdentifierKind.IncomingValue, $"{Id}/x");

        Assert.That(Translate(Source, "My.Shape").DafnyFiles[0].Content, Does.Contain($"{{\n        {X} := {Implementation}({A}, {IncomingX});\n        return;\n    }}"));
    }

    [TestCase("public Shape(ref int x) { }", "The ref parameter x of the constructor My.Shape.Shape(ref int) is not supported.")]
    [TestCase("public Shape(out int x) { x = 0; }", "The out parameter x of the constructor My.Shape.Shape(out int) is not supported.")]
    public void TestReferenceParametersOfConstructor(string member, string detail)
        => Assert.That(Translate($"namespace My {{ public class Shape {{ {member} }} }}", "My.Shape").UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(UnsupportedCode.UnsupportedParameterModifier)}: {detail}"));

    [Test]
    public void TestInParameterOfConstructor()
    {
        const string Source = "namespace My { public class Shape { public Shape(in int x) { } } }";

        string X = Names.Get(IdentifierKind.Parameter, "M:My.Shape.#ctor(System.Int32@)/x");

        Assert.That(Translate(Source, "My.Shape").DafnyFiles[0].Content, Does.Contain($"({X}: int32)"));
    }

    [Test]
    public void TestIgnoredReturnAttribute()
    {
        const string Source = "namespace My { public class Shape { [return: System.Diagnostics.CodeAnalysis.NotNull] public string Draw() => \"a\"; } }";

        TranslationResult Result = Translate(Source, "My.Shape");

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
    }

    [TestCase("public void Draw(params System.Collections.Generic.List<int> values) { }", UnsupportedCode.UnsupportedParameterModifier, "The modifier of the parameter values is not supported.")]
    [TestCase("public class MarkAttribute : System.Attribute { } public class Shape { [return: Mark] public int Draw() => 0; }", UnsupportedCode.UnsupportedAttribute, "The attribute My.MarkAttribute is not supported.")]
    [TestCase("public class MarkAttribute : System.Attribute { } public class Shape { public void Draw([Mark] int x) { } }", UnsupportedCode.UnsupportedAttribute, "The attribute My.MarkAttribute is not supported.")]
    public void TestUnsupportedMethods(string members, UnsupportedCode code, string detail)
    {
        string Source = members.Contains("class Shape", StringComparison.Ordinal) ? $"namespace My {{ {members} }}" : $"namespace My {{ public class Shape {{ {members} }} }}";

        Assert.That(Translate(Source, "My.Shape").UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(code)}: {detail}"));
    }

    [Test]
    public void TestCanThrow()
    {
        const string Source = """
            namespace My
            {
                public class Shape
                {
                    public void Throws() { throw new System.InvalidOperationException(); }
                    public void Guards(object? x) { if (x is null) throw new System.ArgumentNullException(nameof(x)); }
                    public int ThrowsInExpression() => throw new System.InvalidOperationException();
                    public void Calls() { Throws(); }
                    public void Clean() { }
                    public void PingA() { PingB(); }
                    public void PingB() { PingA(); }
                    public void CycleA() { CycleB(); }
                    public void CycleB() { CycleA(); Throws(); }
                    public void Rethrows() { try { } catch { throw; } }
                    public void Framework(System.Collections.Generic.List<int> list) { list.Add(1); }
                    public void FrameworkWithoutExceptions(System.IO.Stream stream, byte[] buffer) { stream.Read(buffer, 0, 1); }
                    public void Undeclared() { System.Math.Abs(1); }
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        INamedTypeSymbol Shape = Compilation.GetTypeByMetadataName("My.Shape") ?? throw new AssertionException("No type.");
        using TranslationSession Session = new(new TranslatorOptions(), TestFramework.CreateDescription(), [Compilation]);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Session.Analysis.CanThrow(GetMethod(Shape, "Throws")), Is.True);
        Assert.That(Session.Analysis.CanThrow(GetMethod(Shape, "Guards")), Is.False, "An argument exception is translated to an assertion.");
        Assert.That(Session.Analysis.CanThrow(GetMethod(Shape, "ThrowsInExpression")), Is.True);
        Assert.That(Session.Analysis.CanThrow(GetMethod(Shape, "Calls")), Is.True);
        Assert.That(Session.Analysis.CanThrow(GetMethod(Shape, "Calls")), Is.True, "The same query, from the cache.");
        Assert.That(Session.Analysis.CanThrow(GetMethod(Shape, "Clean")), Is.False);
        Assert.That(Session.Analysis.CanThrow(GetMethod(Shape, "PingA")), Is.False, "Methods that call each other, with no other reason to throw, cannot throw.");
        Assert.That(Session.Analysis.CanThrow(GetMethod(Shape, "PingB")), Is.False);
        Assert.That(Session.Analysis.CanThrow(GetMethod(Shape, "CycleA")), Is.True);
        Assert.That(Session.Analysis.CanThrow(GetMethod(Shape, "CycleB")), Is.True);
        Assert.That(Session.Analysis.CanThrow(GetMethod(Shape, "Rethrows")), Is.True);
        Assert.That(Session.Analysis.CanThrow(GetMethod(Shape, "Framework")), Is.False, "List<T>.Add has no entry in the catalog.");
        Assert.That(Session.Analysis.CanThrow(GetMethod(Shape, "FrameworkWithoutExceptions")), Is.False, "The contract of Stream.Read documents no exception other than its preconditions.");
        Assert.That(() => Session.Analysis.CanThrow(GetMethod(Shape, "Undeclared")), Throws.TypeOf<UnsupportedException>());
    }

    private static IMethodSymbol GetMethod(INamedTypeSymbol type, string name)
        => type.GetMembers(name).OfType<IMethodSymbol>().Single();

    private static TranslationResult Translate(string source, string typeName)
    {
        Compilation Compilation = Sample.CreateCompilation(source: source);
        INamedTypeSymbol Type = Compilation.GetTypeByMetadataName(typeName) ?? throw new AssertionException($"The type {typeName} is not found.");

        return new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, [Type]);
    }
}
