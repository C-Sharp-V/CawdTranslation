namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class AccessorTest
{
    private const string Frame = "        modifies (iset o: object {:nowarn} | true)\n";

    private const string Members = """
        public int L;
        public readonly int R;
        public bool A => L > 0;
        public int B { get { return R * 2; } }
        /// <nothrow/>
        public int C { get { int t = L; return t; } }
        /// <nothrow/>
        public int E { get => L; set => L = value; }
        /// <nothrow/>
        public int F { get => L; set { if (value > 0) L = value; } }
        /// <nothrow/>
        public virtual int H { get { int t = L; return t; } }
        /// <nothrow/>
        public int K { get { int t = L; return t; } set { L = value; } }
        """;

    [Test]
    public void TestPureGetters()
    {
        string Content = TranslateShape(string.Empty);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain(Expand("    function {A}(): bool\n        reads *\n    {\n        ({L} > 0)\n    }\n")), "A pure getter that reads a mutable field.");
        Assert.That(Content, Does.Contain(Expand("    function {B}(): int32\n    {\n        ({R} * 2)\n    }\n")), "A state-free pure getter.");
    }

    [Test]
    public void TestAccessorMethods()
    {
        string Content = TranslateShape(string.Empty);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain(Expand($"    method {{C}}() returns (result: int32)\n{Frame}    {{\n        var {{t}}: int32 := {{L}};\n        result := {{t}};\n        return;\n    }}\n")), "A get accessor that is not a pure getter.");
        Assert.That(Content, Does.Contain(Expand($"    method {{SetE}}({{valueE}}: int32)\n{Frame}    {{\n        {{L}} := {{valueE}};\n    }}\n")), "A set accessor with an expression body.");
        Assert.That(Content, Does.Contain(Expand($"    method {{SetF}}({{valueF}}: int32)\n{Frame}    {{\n        if ({{valueF}} > 0)\n        {{\n            {{L}} := {{valueF}};\n        }}\n    }}\n")), "A set accessor with a block body.");
        Assert.That(Content, Does.Contain(Expand($"    method {{H}}() returns (result: int32)\n{Frame}    {{\n        result := {{HImplementation}}();\n        return;\n    }}\n\n    method {{HImplementation}}() returns (result: int32)\n")), "A virtual get accessor.");
    }

    [Test]
    public void TestGettersThatReadEachOther()
    {
        string Content = TranslateShape("public int P => Q; public int Q => P;");
        string P = Names.Get(IdentifierKind.Method, "get_P");
        string Q = Names.Get(IdentifierKind.Method, "get_Q");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain($"    function {P}(): int32\n        reads *\n    {{\n        {Q}()\n    }}\n"), "A getter that reads itself is pure-eligible, but not state-free.");
        Assert.That(Content, Does.Contain($"    function {Q}(): int32\n        reads *\n    {{\n        {P}()\n    }}\n"));
    }

    [Test]
    public void TestCompoundAssignmentThroughGetterMethod()
    {
        string Content = TranslateShape("/// <nothrow/>\npublic void Run() { K |= 1; K++; }");

        Assert.That(Content, Does.Contain(Expand("        var h_1: int32 := {K}();\n        {SetK}(BitOr_int32(h_1, 1));\n        var h_2: int32 := {K}();\n        {SetK}(h_2 + 1);\n")));
    }

    [Test]
    public void TestNormalizingInit()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public record Person
                {
                    public Person(int age) { Age = age; }
                    public int Age { get; init => field = value < 0 ? 0 : value; }
                    public int Nick { get; init => field = value < 0 ? 0 : value; } = 5;
                }
                public class Shape
                {
                    /// <nothrow/>
                    public Person Make() => new Person(1) { Nick = 2 };
                }
            }
            """;
        const string ConstructorId = "M:My.Person.#ctor(System.Int32)";

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        INamedTypeSymbol Person = Compilation.GetTypeByMetadataName("My.Person") ?? throw new AssertionException("No type My.Person.");
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, [Person]);
        string Content = Result.DafnyFiles.First(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:My.Person")}.dfy").Content;
        string Age = Names.Get(IdentifierKind.Field, "P:My.Person.Age");
        string Nick = Names.Get(IdentifierKind.Field, "P:My.Person.Nick");
        string AgeParameter = Names.Get(IdentifierKind.Parameter, $"{ConstructorId}/age");
        string NickParameter = Names.Get(IdentifierKind.Parameter, $"{ConstructorId}/init/Nick/Nick");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain($"        {Nick} := 5;\n        {Age} := (if ({AgeParameter} < 0) then 0 else {AgeParameter});\n        new;\n"), "The initializer of the property bypasses the accessor, and the constructor assignment is normalized.");
        Assert.That(Content, Does.Contain($"        var _ := 5;\n        {Age} := (if ({AgeParameter} < 0) then 0 else {AgeParameter});\n        {Nick} := (if ({NickParameter} < 0) then 0 else {NickParameter});\n        new;\n"), "The value given to the initializer constructor is normalized.");
        Assert.That(Content, Does.Not.Contain($"requires this.{Nick}"), "The backing field of a normalizing init accessor has no phase one fact.");
    }

    [TestCase("public abstract class Base { public abstract int P { get; } } public class Shape : Base { public override int P { get { int t = 1; return t; } } }", UnsupportedCode.PureGetterNotEligible, "The get accessor of My.Shape.P overrides or implements a pure getter, but is not pure-eligible.")]
    [TestCase("public class Shape { public int L; public int V { get; init => field = value + L; } }", UnsupportedCode.InitAccessorWithBody, "The normalization of the init accessor of My.Shape.V reads mutable state or uses this.")]
    [TestCase("public class Shape { public int V { get; init => field = value + this.GetHashCode(); } }", UnsupportedCode.InitAccessorWithBody, "The normalization of the init accessor of My.Shape.V reads mutable state or uses this.")]
    public void TestUnsupported(string declarations, UnsupportedCode code, string detail)
        => Assert.That(Translate($"#nullable enable\nnamespace My {{ {declarations} }}").UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(code)}: {detail}"));

    private static string Expand(string text)
    {
        Dictionary<string, string> NameTable = new()
        {
            ["{L}"] = Names.Get(IdentifierKind.Field, "F:My.Shape.L"),
            ["{R}"] = Names.Get(IdentifierKind.Field, "F:My.Shape.R"),
            ["{A}"] = Names.Get(IdentifierKind.Method, "get_A"),
            ["{B}"] = Names.Get(IdentifierKind.Method, "get_B"),
            ["{C}"] = Names.Get(IdentifierKind.Method, "get_C"),
            ["{t}"] = Names.Get(IdentifierKind.Variable, "M:My.Shape.get_C/t"),
            ["{SetE}"] = Names.Get(IdentifierKind.Method, "set_E(System.Int32)"),
            ["{valueE}"] = Names.Get(IdentifierKind.Parameter, "M:My.Shape.set_E(System.Int32)/value"),
            ["{SetF}"] = Names.Get(IdentifierKind.Method, "set_F(System.Int32)"),
            ["{valueF}"] = Names.Get(IdentifierKind.Parameter, "M:My.Shape.set_F(System.Int32)/value"),
            ["{H}"] = Names.Get(IdentifierKind.Method, "get_H"),
            ["{HImplementation}"] = Names.Get(IdentifierKind.ImplementationMethod, "M:My.Shape.get_H"),
            ["{K}"] = Names.Get(IdentifierKind.Method, "get_K"),
            ["{SetK}"] = Names.Get(IdentifierKind.Method, "set_K(System.Int32)"),
        };

        string Result = text;

        foreach (KeyValuePair<string, string> Entry in NameTable)
            Result = Result.Replace(Entry.Key, Entry.Value, StringComparison.Ordinal);

        return Result;
    }

    private static string TranslateShape(string extraMembers)
    {
        TranslationResult Result = Translate($"#nullable enable\nnamespace My {{ public class Shape {{ {Members}\n{extraMembers} }} }}");

        return Result.Status == TranslationStatus.Success
            ? Result.DafnyFiles.First(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:My.Shape")}.dfy").Content
            : throw new AssertionException(Result.UnsupportedFeature.Message);
    }

    private static TranslationResult Translate(string source)
    {
        Compilation Compilation = Sample.CreateCompilation(source: source);
        INamedTypeSymbol Shape = Compilation.GetTypeByMetadataName("My.Shape") ?? throw new AssertionException("No type My.Shape.");

        return new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, [Shape]);
    }
}
