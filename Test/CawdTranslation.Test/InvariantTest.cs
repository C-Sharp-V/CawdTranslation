namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class InvariantTest
{
    private const string Types = """
                /// <invariant condition="Min &lt;= Max">The bounds are ordered.</invariant>
                public class Range
                {
                    public readonly int Min;
                    public readonly int Max;

                    /// <precondition condition="min &lt;= max" cref="System.ArgumentException"/>
                    public Range(int min, int max) { Min = min; Max = max; }

                    /// <nothrow/>
                    public Range Self() => this;

                    /// <nothrow/>
                    public static bool Ordered(Range r, Range? s) => r.Min <= r.Max;
                }

                /// <invariant condition="Count &gt;= 0"/>
                public class Counted : Range
                {
                    public int Count { get; }

                    /// <precondition condition="count &gt;= 0" cref="System.ArgumentException"/>
                    public Counted(int count) : base(0, 1) { Count = count; }

                    /// <nothrow/>
                    public static Counted? Find(Range o) => o as Counted;
                }

                /// <invariant condition="W &gt;= 0"/>
                public readonly struct Size
                {
                    public int W { get; }

                    /// <precondition condition="w &gt;= 0" cref="System.ArgumentException"/>
                    public Size(int w) { W = w; }
                }

                /// <invariant condition="Age &gt;= 0"/>
                public record Person(int Age);
        """;

    [Test]
    public void TestClassDeclarations()
    {
        string Content = TranslateAll(CreateCompilation(Types), "My.Range");
        string Subset = Names.Get(IdentifierKind.InvariantSubset, "T:My.Range");
        string Nullable = Names.Get(IdentifierKind.NullableInvariantSubset, "T:My.Range");
        string Conversion = Names.Get(IdentifierKind.InvariantConversion, "T:My.Range");
        string Trait = Names.Get(IdentifierKind.Trait, "T:My.Range");
        string Invariant = $"(x.{Names.Get(IdentifierKind.Field, "F:My.Range.Min")} <= x.{Names.Get(IdentifierKind.Field, "F:My.Range.Max")})";

        Assert.That(Content, Does.Contain($"}}\n\ntype {Subset} = x: {Trait} | {Invariant} witness *\ntype {Nullable} = x: {Trait}? | x != null ==> {Invariant} witness *\nfunction {{:axiom}} {Conversion}(x: {Trait}): {Subset}\n    ensures {Conversion}(x) == x\n"));
    }

    [Test]
    public void TestStructureDeclarations()
    {
        string Content = TranslateAll(CreateCompilation(Types), "My.Size");
        string Subset = Names.Get(IdentifierKind.InvariantSubset, "T:My.Size");
        string Datatype = Names.Get(IdentifierKind.Datatype, "T:My.Size");
        string W = Names.Get(IdentifierKind.Method, "get_W");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain($"type {Subset} = x: {Datatype} | (x.{W}() >= 0) witness *\nfunction {{:axiom}} "), "A structure has no subset type of values that can be null.");
        Assert.That(Content, Does.Contain($"returns (result: {Subset})\n"), "The static method of a constructor returns the subset type.");
    }

    [Test]
    public void TestTypes()
    {
        Compilation Compilation = CreateCompilation(Types);
        string Content = TranslateAll(Compilation, "My.Range");
        string OrderedId = (Compilation.GetTypeByMetadataName("My.Range")?.GetMembers("Ordered").Single().GetDocumentationCommentId()) ?? throw new AssertionException("No method Ordered.");
        string R = Names.Get(IdentifierKind.Parameter, $"{OrderedId}/r");
        string S = Names.Get(IdentifierKind.Parameter, $"{OrderedId}/s");
        string Subset = Names.Get(IdentifierKind.InvariantSubset, "T:My.Range");
        string Nullable = Names.Get(IdentifierKind.NullableInvariantSubset, "T:My.Range");

        Assert.That(Content, Does.Contain($"({R}: {Subset}, {S}: {Nullable})"));
    }

    [Test]
    public void TestThis()
    {
        string Content = TranslateAll(CreateCompilation(Types), "My.Range");
        string Conversion = Names.Get(IdentifierKind.InvariantConversion, "T:My.Range");

        Assert.That(Content, Does.Contain($"    {{\n        {Conversion}(this)\n    }}"), "Self is a pure method, whose result is converted to the subset type.");
    }

    [Test]
    public void TestConstructor()
    {
        string Content = TranslateAll(CreateCompilation(Types), "My.Counted");
        string Min = Names.Get(IdentifierKind.Field, "F:My.Range.Min");
        string Max = Names.Get(IdentifierKind.Field, "F:My.Range.Max");
        string Count = Names.Get(IdentifierKind.Method, "get_Count");

        Assert.That(Content, Does.Contain($"        modifies (iset o: object {{:nowarn}} | true)\n        ensures ({Min} <= {Max}) && ({Count}() >= 0)\n    {{"), "The Dafny constructor ensures the invariants of the base classes, then those of its class.");
    }

    [Test]
    public void TestAsOperator()
    {
        string Content = TranslateAll(CreateCompilation(Types), "My.Counted");
        string Conversion = Names.Get(IdentifierKind.InvariantConversion, "T:My.Counted");
        string Trait = Names.Get(IdentifierKind.Trait, "T:My.Counted");

        Assert.That(Content, Does.Contain($" then {Conversion}("), "The converted value is converted to the subset type.");
        Assert.That(Content, Does.Contain($" as {Trait}) else null)"));
    }

    [Test]
    public void TestWithConstructor()
    {
        string Content = TranslateAll(CreateCompilation(Types), "My.Person");
        string Age = Names.Get(IdentifierKind.Field, "P:My.Person.Age");

        Assert.That(Content, Does.Match($@"ensures this\.{Age} == p_\w+\n    {{"), "The constructor of a with expression states the values of the fields.");
    }

    [Test]
    public void TestCatch()
    {
        const string Source = """
            /// <invariant condition="Code &gt;= 0"/>
            public class MyError : System.Exception
            {
                public readonly int Code;
            }

            public static class User
            {
                public static int Run()
                {
                    try
                    {
                        Fail();
                    }
                    catch (MyError e)
                    {
                        return e.Code;
                    }

                    return 0;
                }

                public static void Fail() { throw new MyError(); }
            }
            """;

        string Content = TranslateAll(CreateCompilation(Source), "My.User");
        string Subset = Names.Get(IdentifierKind.InvariantSubset, "T:My.MyError");
        string Conversion = Names.Get(IdentifierKind.InvariantConversion, "T:My.MyError");
        string Trait = Names.Get(IdentifierKind.Trait, "T:My.MyError");

        Assert.That(Content, Does.Match($@"var v_\w+: {Subset} := {Conversion}\(e_\w+ as {Trait}\);\n"), "The variable of a catch clause has the subset type.");
    }

    [Test]
    public void TestRequiresClause()
    {
        Compilation Compilation = CreateCompilation(Types);
        string Range = TranslateAll(Compilation, "My.Range");
        string Counted = TranslateAll(Compilation, "My.Counted");
        string Size = TranslateAll(Compilation, "My.Size");
        string Min = Names.Get(IdentifierKind.Field, "F:My.Range.Min");
        string Max = Names.Get(IdentifierKind.Field, "F:My.Range.Max");
        string Self = Names.Get(IdentifierKind.Method, "Self");
        string Count = Names.Get(IdentifierKind.Method, "get_Count");
        string W = Names.Get(IdentifierKind.Method, "get_W");
        string RangeBody = Names.Get(IdentifierKind.ConstructorBody, "M:My.Range.#ctor(System.Int32,System.Int32)");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Range, Does.Match($@"function {Self}\(\): \w+\n        requires \({Min} <= {Max}\)\n"), "An instance member requires the invariant of this.");
        Assert.That(Range, Does.Match($@"method {RangeBody}\([^)]*\)\n(        requires [^\n]*\n)*        requires \({Min} <= {Max}\)\n        modifies "), "The body method of a constructor requires the invariant after its facts.");
        Assert.That(Counted, Does.Match($@"function {Count}\(\): \w+\n    {{"), "A getter used by the invariant doesn't require it.");
        Assert.That(Size, Does.Match($@"function {W}\(\): \w+\n    {{"), "A getter of a structure used by the invariant doesn't require it.");
    }

    [TestCase("/// <invariant condition=\"true\"/>\npublic interface IBad { }", "My.IBad", "CAWD6001: The invariant tag of My.IBad is not supported: only classes that are not static and structures have invariants.")]
    [TestCase("/// <invariant condition=\"true\"/>\npublic static class Bad { }", "My.Bad", "CAWD6001: The invariant tag of My.Bad is not supported: only classes that are not static and structures have invariants.")]
    [TestCase("/// <invariant condition=\"true\" cref=\"System.ArgumentException\"/>\npublic class Bad { }", "My.Bad", "CAWD6001: The invariant tag of My.Bad has the attribute cref, which is not valid.")]
    [TestCase("/// <invariant/>\npublic class Bad { }", "My.Bad", "CAWD6001: The invariant tag of My.Bad is malformed: it has no condition attribute.")]
    [TestCase("/// <invariant condition=\"Unknown\"/>\npublic class Bad { }", "My.Bad", "CAWD6001: The condition Unknown of the invariant tag of My.Bad is not valid.")]
    [TestCase("/// <invariant condition=\"L &gt; 0\"/>\npublic class Bad { public int L; }", "My.Bad", "CAWD6001: The condition L > 0 of the invariant tag of My.Bad reads L, which can change after construction.")]
    [TestCase("/// <invariant condition=\"Items[0] &gt; 0\"/>\npublic class Bad { public readonly int[] Items = [1]; }", "My.Bad", "CAWD6006: The condition Items[0] > 0 of the invariant tag of My.Bad reads mutable state through Items[0].")]
    [TestCase("/// <invariant condition=\"Get() &gt; 0\"/>\npublic class Bad { /// <nothrow/>\npublic static int Get() { ; return 1; } }", "My.Bad", "CAWD6002: The condition Get() > 0 of the invariant tag of My.Bad calls My.Bad.Get(), which is not a pure method: its body is not an expression or a return statement, which only argument guards can precede.")]
    [TestCase("/// <invariant condition=\"true\"/>\npublic class Bad { }\npublic class User<T> where T : Bad { }", "My.User`1", "CAWD6007: The constraint My.Bad of the type parameter T is a class with invariants.")]
    public void TestUnsupported(string types, string typeName, string expected)
    {
        Compilation Compilation = CreateCompilation(types);
        INamedTypeSymbol Type = Compilation.GetTypeByMetadataName(typeName) ?? throw new AssertionException($"No type {typeName}.");
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, [Type]);

        Assert.That(Result.UnsupportedFeature.Message, Is.EqualTo(expected));
    }

    // The comparison gives a warning, since every int is less than the constant.
    [Test]
    public void TestWarningAsError()
    {
        Microsoft.CodeAnalysis.CSharp.CSharpCompilation Compilation = CreateCompilation("""
            /// <invariant condition="Count &lt; 3000000000"/>
            public class Counter { public int Count { get; } }
            """);
        Compilation Strict = Compilation.WithOptions(Compilation.Options.WithGeneralDiagnosticOption(ReportDiagnostic.Error));

        Assert.That(TranslateAll(Strict, "My.Counter"), Does.Contain("3000000000"));
    }

    private static Microsoft.CodeAnalysis.CSharp.CSharpCompilation CreateCompilation(string types)
        => Sample.CreateCompilation(source: $$"""
            #nullable enable
            namespace My
            {
                {{types}}
            }
            """);

    private static string TranslateAll(Compilation compilation, params IEnumerable<string> typeNames)
    {
        ISymbol[] Symbols = [.. typeNames.Select(p => compilation.GetTypeByMetadataName(p) ?? throw new AssertionException($"No type {p}."))];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(compilation, Symbols);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        return string.Join("\n", Result.DafnyFiles.Select(p => p.Content));
    }
}
