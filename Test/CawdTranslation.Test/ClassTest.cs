namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

[TestFixture]
internal class ClassTest
{
    private const string Frame = "modifies (iset o: object {:nowarn} | true)";

    [Test]
    public void TestEmptyClass()
    {
        const string Source = "namespace My { public class Shape { } }";

        string Class = Names.Get(IdentifierKind.Class, "T:My.Shape");
        string Trait = Names.Get(IdentifierKind.Trait, "T:My.Shape");
        string Body = Names.Get(IdentifierKind.ConstructorBody, "M:My.Shape.#ctor");
        string Constructor = Names.Get(IdentifierKind.Constructor, "M:My.Shape.#ctor");
        TranslationResult Result = Translate(Source, "My.Shape");

        string Expected = $$"""
            trait {{Trait}} extends object
            {
                method {{Body}}()
                    {{Frame}}
                {
                }
            }

            class {{Class}} extends {{Trait}}
            {
                constructor {{Constructor}}()
                    {{Frame}}
                {
                    new;
                    this.{{Body}}();
                }
            }

            """;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success));
        Assert.That(Result.DafnyFiles.Single().Name, Is.EqualTo($"{Class}.dfy"));
        Assert.That(Result.DafnyFiles.Single().Content, Is.EqualTo(Normalize(Expected)));
    }

    [Test]
    public void TestFieldsAndConstructor()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public class Shape
                {
                    private int count;
                    private readonly int size = 3;
                    private string? name;
                    private readonly string label;

                    public Shape(string label)
                    {
                        this.label = label;
                    }
                }
            }
            """;

        string Count = Names.Get(IdentifierKind.Field, "F:My.Shape.count");
        string Size = Names.Get(IdentifierKind.Field, "F:My.Shape.size");
        string Name = Names.Get(IdentifierKind.Field, "F:My.Shape.name");
        string Label = Names.Get(IdentifierKind.Field, "F:My.Shape.label");
        string Parameter = Names.Get(IdentifierKind.Parameter, "M:My.Shape.#ctor(System.String)/label");
        string Body = Names.Get(IdentifierKind.ConstructorBody, "M:My.Shape.#ctor(System.String)");
        string Constructor = Names.Get(IdentifierKind.Constructor, "M:My.Shape.#ctor(System.String)");
        string String = Names.Get(IdentifierKind.Trait, TestFramework.StringId);
        string Content = Translate(Source, "My.Shape").DafnyFiles.Single().Content;

        string ExpectedFields = $"""
                var {Count}: int32
                const {Size}: int32
                var {Name}: {String}?
                const {Label}: {String}
            """;

        string ExpectedBody = $$"""
                method {{Body}}({{Parameter}}: {{String}})
                    requires this.{{Label}} == {{Parameter}}
                    requires this.{{Size}} == 3
                    {{Frame}}
            """;

        string ExpectedConstructor = $$"""
                constructor {{Constructor}}({{Parameter}}: {{String}})
                    {{Frame}}
                {
                    {{Count}} := 0;
                    {{Name}} := null;
                    {{Size}} := 3;
                    {{Label}} := {{Parameter}};
                    new;
                    this.{{Body}}({{Parameter}});
                }
            """;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain(Normalize(ExpectedFields)));
        Assert.That(Content, Does.Contain(Normalize(ExpectedBody)));
        Assert.That(Content, Does.Contain(Normalize(ExpectedConstructor)));
    }

    [Test]
    public void TestConstructorChain()
    {
        const string Source = """
            namespace My
            {
                public class Base
                {
                    protected readonly int x;
                    public Base(int x) { this.x = x; }
                }

                public class Derived : Base
                {
                    public Derived() : this(5) { }
                    public Derived(int y) : base(y) { }
                }
            }
            """;

        string X = Names.Get(IdentifierKind.Field, "F:My.Base.x");
        string BaseX = Names.Get(IdentifierKind.Parameter, "M:My.Base.#ctor(System.Int32)/x");
        string DerivedY = Names.Get(IdentifierKind.Parameter, "M:My.Derived.#ctor(System.Int32)/y");
        string BaseBody = Names.Get(IdentifierKind.ConstructorBody, "M:My.Base.#ctor(System.Int32)");
        string DerivedBody = Names.Get(IdentifierKind.ConstructorBody, "M:My.Derived.#ctor");
        string DerivedIntBody = Names.Get(IdentifierKind.ConstructorBody, "M:My.Derived.#ctor(System.Int32)");
        string Constructor = Names.Get(IdentifierKind.Constructor, "M:My.Derived.#ctor");
        TranslationResult Result = Translate(Source, "My.Derived");
        string Content = Result.DafnyFiles[0].Content;

        string Expected = $$"""
                constructor {{Constructor}}()
                    {{Frame}}
                {
                    var {{DerivedY}}: int32 := 5;
                    var {{BaseX}}: int32 := {{DerivedY}};
                    {{X}} := {{BaseX}};
                    new;
                    this.{{BaseBody}}({{BaseX}});
                    this.{{DerivedIntBody}}({{DerivedY}});
                    this.{{DerivedBody}}();
                }
            """;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.DafnyFiles, Has.Length.EqualTo(2), "The base class is a dependency.");
        Assert.That(Content, Does.Contain(Normalize(Expected)));
    }

    [Test]
    public void TestMethods()
    {
        const string Source = """
            namespace My
            {
                public interface IShape { void Draw(); }

                public abstract class Shape : IShape
                {
                    public abstract void Draw();
                    public abstract int Area();
                    public virtual void Move() { }
                    /// <nothrow/>
                    public virtual void Reset() { }
                    public void Clear() { }
                    public static void Log() { }
                }
            }
            """;

        string Trait = Names.Get(IdentifierKind.Trait, "T:My.Shape");
        string Draw = Names.Get(IdentifierKind.Method, "Draw");
        string Area = Names.Get(IdentifierKind.Method, "Area");
        string Move = Names.Get(IdentifierKind.Method, "Move");
        string MoveImplementation = Names.Get(IdentifierKind.ImplementationMethod, "M:My.Shape.Move");
        string Reset = Names.Get(IdentifierKind.Method, "Reset");
        string ResetImplementation = Names.Get(IdentifierKind.ImplementationMethod, "M:My.Shape.Reset");
        string Clear = Names.Get(IdentifierKind.Method, "Clear");
        string Log = Names.Get(IdentifierKind.Method, "Log");
        string Content = Translate(Source, "My.Shape").DafnyFiles[0].Content;

        string Expected = $$"""
                method {{Draw}}() returns (result: Outcome<()>)
                    {{Frame}}

                method {{Area}}() returns (result: Outcome<int32>)
                    {{Frame}}

                method {{Move}}() returns (result: Outcome<()>)
                    {{Frame}}
                {
                    result := {{MoveImplementation}}();
                    return;
                }

                method {{MoveImplementation}}() returns (result: Outcome<()>)
                    {{Frame}}
                {
                    result := Normal(());
                }

                method {{Reset}}()
                    {{Frame}}
                {
                    {{ResetImplementation}}();
                }

                method {{ResetImplementation}}()
                    {{Frame}}
                {
                }

                method {{Clear}}()
                    {{Frame}}
                {
                }

                static method {{Log}}()
                    {{Frame}}
                {
                }
            }
            """;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.StartWith($"trait {Trait} extends object, {Names.Get(IdentifierKind.Interface, "T:My.IShape")}"));
        Assert.That(Content, Does.EndWith(Normalize(Expected) + "\n"), "An abstract class has no class part.");
    }

    [TestCase("public class Shape { public string Name; }", UnsupportedCode.FieldNotInitialized, "The field Name has no default value, and is not assigned in the first phase of the constructor My.Shape.Shape().")]
    [TestCase("public class Shape { readonly int x = 1; public Shape() { x = 2; } }", UnsupportedCode.ReadonlyFieldAssignedTwice, "The readonly field x is assigned more than once in the first phase of the constructor My.Shape.Shape().")]
    [TestCase("public class Shape { public new void M() { } }", UnsupportedCode.UnsupportedModifier, "The modifier new of My.Shape.M() is not supported.")]
    [TestCase("public class Base { public void M() { } } public class Shape : Base { public void M() { } }", UnsupportedCode.MethodHiding, "The method My.Shape.M() has the signature of My.Base.M(), which it doesn't override or implement.")]
    [TestCase("public class Shape { public event System.EventHandler E; }", UnsupportedCode.EventDeclaration, "The event E of My.Shape is not supported.")]
    [TestCase("public class Shape { public int this[int i] => i; }", UnsupportedCode.IndexerDeclaration, "The indexer of My.Shape is not supported.")]
    [TestCase("public class Shape { ~Shape() { } }", UnsupportedCode.Finalizer, "The finalizer of My.Shape is not supported.")]
    [TestCase("public class Shape { public static Shape operator +(Shape s) => s; }", UnsupportedCode.UserDefinedOperator, "The operator op_UnaryPlus of My.Shape is not supported.")]
    [TestCase("public class Shape : System.IDisposable { void System.IDisposable.Dispose() { } }", UnsupportedCode.ExplicitInterfaceImplementation, "The explicit interface implementation My.Shape.System.IDisposable.Dispose() is not supported.")]
    [TestCase("public abstract class Shape : System.IO.Stream { }", UnsupportedCode.FrameworkBaseClass, "The base class System.IO.Stream of My.Shape is declared in the CAWD framework, but is not derivable.")]
    [TestCase("public class Shape { volatile int x; }", UnsupportedCode.SharedState, "The volatile field x is not supported.")]
    [TestCase("public class Shape { public extern void M(); }", UnsupportedCode.MethodWithoutBody, "The method My.Shape.M() has no body.")]
    [TestCase("public partial class Shape { partial void M(); }", UnsupportedCode.PartialMethod, "The partial method My.Shape.M() is not supported.")]
    [TestCase("public unsafe class Shape { }", UnsupportedCode.UnsupportedModifier, "The modifier unsafe of My.Shape is not supported.")]
    [TestCase("public class Shape { private readonly int[] a = new int[1]; public ref int First() => ref a[0]; }", UnsupportedCode.RefReturnOrLocal, "The ref return of My.Shape.First() is not supported.")]
    [TestCase("public class Shape { private readonly int[] a = new int[1]; public ref int First => ref a[0]; }", UnsupportedCode.RefReturnOrLocal, "The ref return of My.Shape.First is not supported.")]
    [TestCase("public class Shape { public void M(int[] a) { ref int First() => ref a[0]; } }", UnsupportedCode.RefReturnOrLocal, "The ref return of the local function First is not supported.")]
    [TestCase("public class Shape { /** <nothrow/> */ public System.Collections.Generic.List<string?> Widen(System.Collections.Generic.List<string> l) => l; }", UnsupportedCode.NullableAnnotationConversion, "The value l is converted from System.Collections.Generic.List<string> to System.Collections.Generic.List<string?>, which differ in the nullable annotations of their type arguments or elements.")]
    [TestCase("public class Shape { /** <nothrow/> */ public int Count(string?[] a) => a.Length; /** <nothrow/> */ public int Pass(string[] b) => Count(b); }", UnsupportedCode.NullableAnnotationConversion, "The value b is converted from string[] to string?[], which differ in the nullable annotations of their type arguments or elements.")]
    [TestCase("public class Animal { } public class Cat : Animal { } public interface IProducer<out T> { T Get(); } public class Shape { public IProducer<Animal> Open(IProducer<Cat> c) => c; }", UnsupportedCode.VarianceConversion, "The value c is converted from My.IProducer<My.Cat> to My.IProducer<My.Animal>, which relies on variance.")]
    [TestCase("public record Person(string Name); public class Shape { /** <nothrow/> */ public string Describe(Person p) => p.ToString(); }", UnsupportedCode.RecordGeneratedMemberCall, "The method My.Person.ToString() is generated for a record, or is its GetHashCode method, and is not translated.")]
    [TestCase("public record Person(string Name) { public override int GetHashCode() => 0; } public class Shape { /** <nothrow/> */ public int Hash(Person p) => p.GetHashCode(); }", UnsupportedCode.RecordGeneratedMemberCall, "The method My.Person.GetHashCode() is generated for a record, or is its GetHashCode method, and is not translated.")]
    [TestCase("public interface IGetter { System.Collections.Generic.List<string?> Get(); } public class Shape : IGetter { public System.Collections.Generic.List<string> Get() => new(); }", UnsupportedCode.NullableAnnotationConversion, "The method My.Shape.Get() has the type System.Collections.Generic.List<string>, which differs from System.Collections.Generic.List<string?> in the method it overrides or implements, in the nullable annotations of its type arguments or elements.")]
    [TestCase("public abstract class Base { public abstract string? Name { get; } } public class Shape : Base { public override string Name => \"a\"; }", UnsupportedCode.NullableAnnotationConversion, "The method My.Shape.Name.get differs from My.Base.Name.get in the nullable annotations of its parameters or return value, and is abstract, an init accessor, a virtual or overriding pure getter, or has ref or out parameters or contracts.")]
    [TestCase("public interface INamed { string? Name { get; init; } } public class Shape : INamed { public string Name { get; init; } = \"a\"; }", UnsupportedCode.NullableAnnotationConversion, "The method My.Shape.Name.init differs from My.INamed.Name.init in the nullable annotations of its parameters or return value, and is abstract, an init accessor, a virtual or overriding pure getter, or has ref or out parameters or contracts.")]
    [TestCase("public interface ICounter { int Count(string? text); } public class Shape : ICounter { /** <postcondition condition=\"result &gt;= 0\"/> */ public int Count(string text) => 0; }", UnsupportedCode.NullableAnnotationConversion, "The method My.Shape.Count(string) differs from My.ICounter.Count(string?) in the nullable annotations of its parameters or return value, and is abstract, an init accessor, a virtual or overriding pure getter, or has ref or out parameters or contracts.")]
    [TestCase("public class Shape { public async void M() { } }", UnsupportedCode.AsynchronousCode, "The async method My.Shape.M() returns void.")]
    public void TestUnsupported(string declarations, UnsupportedCode code, string detail)
    {
        TranslationResult Result = Translate($"#nullable enable\nnamespace My {{ {declarations} }}", "My.Shape");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Unsupported));
        Assert.That(Result.UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(code)}: {detail}"));
    }

    [Test]
    public void TestDifferentAnnotationDispatcher()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public interface ICounter
                {
                    /// <nothrow/>
                    int Count(string? text);
                }

                public class Shape : ICounter
                {
                    public int Count(string text) => 0;
                }
            }
            """;

        string Content = Translate(Source, "My.Shape").DafnyFiles.First(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:My.Shape")}.dfy").Content;
        string String = Names.Get(IdentifierKind.Trait, TestFramework.StringId);
        string Count = Names.Get(IdentifierKind.Method, "Count(System.String)");
        string Implementation = Names.Get(IdentifierKind.ImplementationMethod, "M:My.Shape.Count(System.String)");
        string Text = Names.Get(IdentifierKind.Parameter, "M:My.Shape.Count(System.String)/text");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain($"    method {Count}({Text}: {String}?) returns (result: int32)\n        {Frame}\n    {{\n        result := {Implementation}({Text});\n    }}\n"), "The dispatcher has the types of the interface method, and calls the implementation method.");
        Assert.That(Content, Does.Contain($"    method {Implementation}({Text}: {String}) returns (result: int32)\n"), "The implementation method has the types of the C# method.");
    }

    [Test]
    public void TestStaticConstructorBody()
    {
        const string Expected = "CAWD1002: The member System.Math.Abs(int) has no source, and is not declared in the CAWD framework.";

        Assert.That(Translate("namespace My { public class Shape { static Shape() { System.Math.Abs(1); } } }", "My.Shape").UnsupportedFeature.Message, Is.EqualTo(Expected), "The body of the static constructor is translated.");
    }

    [Test]
    public void TestStaticInitializerWithoutStaticConstructor()
    {
        string Content = Translate("namespace My { public class Shape { public static int Count = 3; } }", "My.Shape").DafnyFiles[0].Content;
        string Initializer = Names.Get(IdentifierKind.StaticInitializer, "T:My.Shape");
        string State = Names.Get(IdentifierKind.StaticStateFunction, "T:My.Shape");
        string Count = Names.Get(IdentifierKind.Field, "F:My.Shape.Count");

        Assert.That(Content, Does.Contain($"method {Initializer}()\n    modifies (iset o: object {{:nowarn}} | true)\n{{\n    {State}().{Count} := 3;\n}}\n"));
    }

    // The class generated for top-level statements has no type declaration, or a partial one when the program completes it.
    [TestCase("")]
    [TestCase("public partial class Program { public static int Count() => 0; }")]
    public void TestTopLevelStatements(string programPart)
    {
        const string Statements = "return;";

        SyntaxTree DeclarationTree = CSharpSyntaxTree.ParseText($"namespace N {{ public class C {{ }} }} {programPart}");
        SyntaxTree StatementTree = CSharpSyntaxTree.ParseText(Statements);
        CSharpCompilation Compilation = CSharpCompilation.Create(Sample.AssemblyName, [DeclarationTree, StatementTree], [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)], new CSharpCompilationOptions(OutputKind.ConsoleApplication));
        INamedTypeSymbol Declared = Compilation.GetTypeByMetadataName("N.C") ?? throw new AssertionException("The type N.C is not found.");
        INamedTypeSymbol Program = Compilation.GetTypeByMetadataName("Program") ?? throw new AssertionException("The type Program is not found.");

        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, [Declared, Program]);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Unsupported));
        Assert.That(Result.UnsupportedFeature.Message, Is.EqualTo("CAWD1020: The top-level statements of Program are not supported."));
        Assert.That(Result.UnsupportedFeature.Location.SourceTree, Is.SameAs(StatementTree));
        Assert.That(Result.UnsupportedFeature.Location.SourceSpan.Length, Is.EqualTo(Statements.Length));
        Assert.That(Result.DafnyFiles, Has.Length.EqualTo(1), "The class declared before the program is translated.");
    }

    private static TranslationResult Translate(string source, string typeName)
    {
        Compilation Compilation = Sample.CreateCompilation(source: source);
        INamedTypeSymbol Type = Compilation.GetTypeByMetadataName(typeName) ?? throw new AssertionException($"The type {typeName} is not found.");

        return new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, [Type]);
    }

    // The raw strings of the tests have the line breaks of the source file, and the translation uses \n.
    private static string Normalize(string text)
        => text.Replace("\r\n", "\n", StringComparison.Ordinal);
}
