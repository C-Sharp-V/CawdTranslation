namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class RecordTest
{
    private const string Frame = "modifies (iset o: object {:nowarn} | true)";

    [Test]
    public void TestPositionalRecord()
    {
        const string Source = "#nullable enable\nnamespace My { public record Person(string Name, int Age); }";

        string Trait = Names.Get(IdentifierKind.Trait, "T:My.Person");
        string Name = Names.Get(IdentifierKind.Field, "P:My.Person.Name");
        string Age = Names.Get(IdentifierKind.Field, "P:My.Person.Age");
        string NameParameter = Names.Get(IdentifierKind.Parameter, "M:My.Person.#ctor(System.String,System.Int32)/Name");
        string AgeParameter = Names.Get(IdentifierKind.Parameter, "M:My.Person.#ctor(System.String,System.Int32)/Age");
        string Equality = Names.Get(IdentifierKind.Method, "op_Equality(My.Person,My.Person)");
        string Left = Names.Get(IdentifierKind.Parameter, "M:My.Person.op_Equality(My.Person,My.Person)/left");
        string Right = Names.Get(IdentifierKind.Parameter, "M:My.Person.op_Equality(My.Person,My.Person)/right");
        string StringEquality = Names.Get(IdentifierKind.Method, "op_Equality(System.String,System.String)");
        string String = Names.Get(IdentifierKind.Trait, TestFramework.StringId);
        string With = Names.Get(IdentifierKind.Constructor, "M:My.Person.#ctor(My.Person)");
        string WithName = Names.Get(IdentifierKind.Parameter, "M:My.Person.#ctor(My.Person)/Name");
        string WithAge = Names.Get(IdentifierKind.Parameter, "M:My.Person.#ctor(My.Person)/Age");
        TranslationResult Result = Translate(Source, "My.Person");
        string Content = Result.DafnyFiles[0].Content;

        string ExpectedEquality = $$"""
                static predicate {{Equality}}({{Left}}: {{Trait}}?, {{Right}}: {{Trait}}?)
                {
                    {{Left}} == {{Right}} || ({{Left}} != null && {{Right}} != null && {{String}}.{{StringEquality}}({{Left}}.{{Name}}, {{Right}}.{{Name}}) && ({{Left}}.{{Age}} == {{Right}}.{{Age}}))
                }
            """;

        string ExpectedWith = $$"""
                constructor {{With}}({{WithName}}: {{String}}, {{WithAge}}: int32)
                    {{Frame}}
                {
                    {{Name}} := {{WithName}};
                    {{Age}} := {{WithAge}};
                    new;
                }
            """;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        Assert.That(Content, Does.Contain($"const {Name}: {String}\n    const {Age}: int32\n"));
        Assert.That(Content, Does.Contain($"{Name} := {NameParameter};\n        {Age} := {AgeParameter};\n        new;"), "The primary constructor assigns the positional properties.");
        Assert.That(Content, Does.Contain($"requires this.{Name} == {NameParameter}"));
        Assert.That(Content, Does.Contain($"function {Names.Get(IdentifierKind.Method, "get_Name")}(): {String}\n    {{"), "The getter of a positional property is state-free.");
        Assert.That(Content, Does.Contain(Normalize(ExpectedEquality)), "The equality function of a record whose fields are readonly is state-free.");
        Assert.That(Content, Does.Contain(Normalize(ExpectedWith)));
        Assert.That(Content, Does.Not.Contain("IEquatable"));
    }

    [Test]
    public void TestRedeclaredPositionalProperty()
    {
        const string Source = "#nullable enable\nnamespace My { public record Person(string Name) { public string Name { get; init; } = Name ?? \"\"; } }";

        string Name = Names.Get(IdentifierKind.Field, "P:My.Person.Name");
        string Parameter = Names.Get(IdentifierKind.Parameter, "M:My.Person.#ctor(System.String)/Name");
        string Content = Translate(Source, "My.Person").DafnyFiles[0].Content;

        Assert.That(Content, Does.Contain($"{Name} := {Parameter};\n        new;\n        this."), "The left operand of ?? cannot be null, so the initializer is the parameter.");
    }

    [Test]
    public void TestRedeclaredPositionalPropertyWithParameter()
    {
        const string Source = "namespace My { public record Shape(int Size) { public int Size { get; init; } = Size; } }";

        string Size = Names.Get(IdentifierKind.Field, "P:My.Shape.Size");
        string Parameter = Names.Get(IdentifierKind.Parameter, "M:My.Shape.#ctor(System.Int32)/Size");
        string Content = Translate(Source, "My.Shape").DafnyFiles[0].Content;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain($"{Size} := {Parameter};\n        new;"), "The declared property is initialized from the parameter.");
        Assert.That(Content, Does.Not.Contain("f_" + Parameter[2..]), "The parameter is not captured.");
    }

    [Test]
    public void TestCapturedParameter()
    {
        const string Source = "namespace My { public class Counter(int start, int step) { private int first = step; public int Get() => start; } }";

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        INamedTypeSymbol Counter = Compilation.GetTypeByMetadataName("My.Counter") ?? throw new AssertionException("No type.");
        string[] ExpectedCaptured = ["start"];
        string[] ExpectedFields = ["first", "start"];

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(DeclarationRules.GetCapturedParameters(Counter).Select(p => p.Parameter.Name), Is.EqualTo(ExpectedCaptured), "step is only used in an initializer.");
        Assert.That(DeclarationRules.GetInstanceFields(Counter).Select(p => p.Member.Name), Is.EqualTo(ExpectedFields), "The captured parameters follow the fields.");
    }

    [TestCase("public record Base; public record Person : Base;", "My.Person", UnsupportedCode.RecordInheritance, "The record My.Person derives from the record My.Base.")]
    [TestCase("public abstract record Person;", "My.Person", UnsupportedCode.AbstractRecord, "The record My.Person is abstract.")]
    [TestCase("public record Person { protected Person(Person other) { } }", "My.Person", UnsupportedCode.RecordCustomEquality, "The record My.Person declares its own copy constructor.")]
    [TestCase("public record Person(System.Func<int, int> F);", "My.Person", UnsupportedCode.RecordFieldWithoutEquality, "The field F of My.Person has a type whose == is not supported.")]
    [TestCase("public class Counter(int start) { public void Reset() { start = 0; } }", "My.Counter", UnsupportedCode.AssignedPrimaryConstructorParameter, "The parameter start of the primary constructor of My.Counter is assigned.")]
    [TestCase("public readonly struct Point : System.IDisposable { public void Dispose() { } }", "My.Point", UnsupportedCode.StructureWithBases, "The structure My.Point implements the interface System.IDisposable.")]
    [TestCase("public readonly struct Box<T> where T : class { }", "My.Box`1", UnsupportedCode.UnsupportedConstraint, "The type parameter T of the structure My.Box<T> has a constraint other than notnull.")]
    public void TestUnsupported(string declarations, string typeName, UnsupportedCode code, string detail)
    {
        TranslationResult Result = Translate($"#nullable enable\nnamespace My {{ {declarations} }}", typeName);

        Assert.That(Result.UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(code)}: {detail}"));
    }

    [Test]
    public void TestReadonlyRecordStructure()
    {
        const string Source = "namespace My { public readonly record struct Point(int X, int Y); }";

        string Datatype = Names.Get(IdentifierKind.Datatype, "T:My.Point");
        string Constructor = Names.Get(IdentifierKind.DatatypeConstructor, "T:My.Point");
        string X = Names.Get(IdentifierKind.Field, "P:My.Point.X");
        string Y = Names.Get(IdentifierKind.Field, "P:My.Point.Y");
        string Create = Names.Get(IdentifierKind.Constructor, "M:My.Point.#ctor(System.Int32,System.Int32)");
        string XParameter = Names.Get(IdentifierKind.Parameter, "M:My.Point.#ctor(System.Int32,System.Int32)/X");
        string YParameter = Names.Get(IdentifierKind.Parameter, "M:My.Point.#ctor(System.Int32,System.Int32)/Y");
        string Equality = Names.Get(IdentifierKind.Method, "op_Equality(My.Point,My.Point)");
        string Left = Names.Get(IdentifierKind.Parameter, "M:My.Point.op_Equality(My.Point,My.Point)/left");
        string Right = Names.Get(IdentifierKind.Parameter, "M:My.Point.op_Equality(My.Point,My.Point)/right");
        TranslationResult Result = Translate(Source, "My.Point");
        string Content = Result.DafnyFiles[0].Content;

        string ExpectedConstructor = $$"""
                static method {{Create}}({{XParameter}}: int32, {{YParameter}}: int32) returns (result: {{Datatype}})
                    {{Frame}}
                {
                    var {{X}}: int32 := 0;
                    var {{Y}}: int32 := 0;
                    {{X}} := {{XParameter}};
                    {{Y}} := {{YParameter}};
                    result := {{Constructor}}({{X}}, {{Y}});
                }
            """;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        Assert.That(Result.DafnyFiles[0].Name, Is.EqualTo($"{Datatype}.dfy"));
        Assert.That(Content, Does.StartWith($"datatype {Datatype} = {Constructor}({X}: int32, {Y}: int32)\n{{\n"));
        Assert.That(Content, Does.Contain(Normalize(ExpectedConstructor)));
        Assert.That(Content, Does.Contain($"static predicate {Equality}({Left}: {Datatype}, {Right}: {Datatype})\n    {{\n        ({Left}.{X} == {Right}.{X}) && ({Left}.{Y} == {Right}.{Y})\n    }}"));
    }

    [Test]
    public void TestReadonlyStructure()
    {
        const string Source = """
            namespace My
            {
                public readonly struct Size
                {
                    public readonly int Width;
                    public int Height { get; }
                    public Size(int width, int height) { Width = width; Height = height; }
                    public void Draw() { }
                }

                public class Shape { private Size size; }
            }
            """;

        string Datatype = Names.Get(IdentifierKind.Datatype, "T:My.Size");
        string Constructor = Names.Get(IdentifierKind.DatatypeConstructor, "T:My.Size");
        string Width = Names.Get(IdentifierKind.Field, "F:My.Size.Width");
        string Height = Names.Get(IdentifierKind.Field, "P:My.Size.Height");
        string SizeField = Names.Get(IdentifierKind.Field, "F:My.Shape.size");
        TranslationResult Result = Translate(Source, "My.Shape");
        string Structure = Result.DafnyFiles.Single(p => p.Name == $"{Datatype}.dfy").Content;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        Assert.That(Structure, Does.StartWith($"datatype {Datatype} = {Constructor}({Width}: int32, {Height}: int32)"));
        Assert.That(Structure, Does.Contain($"{Width} := {Names.Get(IdentifierKind.Parameter, "M:My.Size.#ctor(System.Int32,System.Int32)/width")};"));
        Assert.That(Structure, Does.Not.Contain("predicate"), "A structure that is not a record has no equality function.");
        Assert.That(Result.DafnyFiles[0].Content, Does.Contain($"{SizeField} := {Constructor}(0, 0);"), "The default value of a structure.");
    }

    [Test]
    public void TestRecordWithStructureAndRecordFields()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public readonly record struct Point(int X, int Y);
                public record Tag(string Text);
                public record Shape(Point Origin, Tag? Label, (int, bool) Pair, int? Depth, int[] Values);
            }
            """;

        string Point = Names.Get(IdentifierKind.Datatype, "T:My.Point");
        string PointEquality = Names.Get(IdentifierKind.Method, "op_Equality(My.Point,My.Point)");
        string Tag = Names.Get(IdentifierKind.Trait, "T:My.Tag");
        string TagEquality = Names.Get(IdentifierKind.Method, "op_Equality(My.Tag,My.Tag)");
        string Content = Translate(Source, "My.Shape").DafnyFiles[0].Content;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain($"{Point}.{PointEquality}("));
        Assert.That(Content, Does.Contain($"{Tag}.{TagEquality}("));
        Assert.That(Content, Does.Contain(".0 == "));
        Assert.That(Content, Does.Contain(".HasValue? == "));
    }

    private static TranslationResult Translate(string source, string typeName)
    {
        Compilation Compilation = Sample.CreateCompilation(source: source);
        INamedTypeSymbol Type = Compilation.GetTypeByMetadataName(typeName) ?? throw new AssertionException($"The type {typeName} is not found.");

        return new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, [Type]);
    }

    private static string Normalize(string text)
        => text.Replace("\r\n", "\n", StringComparison.Ordinal);
}
