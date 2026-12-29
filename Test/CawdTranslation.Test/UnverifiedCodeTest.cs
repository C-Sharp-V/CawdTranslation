namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

[TestFixture]
internal class UnverifiedCodeTest
{
    // A body that is not supported, which shows whether a member is translated.
    private const string UnsupportedBody = "{ switch (a) { case 1: goto case 2; case 2: break; } }";

    [Test]
    public void TestListedUnverifiedType()
    {
        const string Source = $$"""
            namespace My
            {
                /// <unverified>
                ///     Called   only by
                ///     the serializer.
                /// </unverified>
                public class Helper { public void Run(int a) {{UnsupportedBody}} public class Inner { public void Other(int a) {{UnsupportedBody}} } }
            }
            """;

        TranslationResult Result = Translate(Source, "My.Helper", "My.Helper+Inner");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        Assert.That(Result.DafnyFiles, Is.Empty, "An unverified type that translated code doesn't use gives nothing, and so does a type nested in it.");
        Assert.That(Result.UnverifiedSymbols.Select(p => (p.Name, p.Description)), Is.EqualTo([("My.Helper", "Called only by the serializer.")]), "The nested type is not reported separately.");
        Assert.That(Result.UnverifiedSymbols[0].Location.SourceSpan.Length, Is.EqualTo("Helper".Length), "The location is the name of the type.");
    }

    [Test]
    public void TestUnverifiedPartialType()
    {
        const string Source = $$"""
            namespace My
            {
                public partial class Helper { public void First(int a) {{UnsupportedBody}} }
                /// <unverified/>
                public partial class Helper { public void Second(int a) {{UnsupportedBody}} }
            }
            """;

        TranslationResult Result = Translate(Source, "My.Helper");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        Assert.That(Result.UnverifiedSymbols.Select(p => (p.Name, p.Description)), Is.EqualTo([("My.Helper", string.Empty)]), "The tag on one part excludes the whole type.");
    }

    [Test]
    public void TestUsedUnverifiedMember()
    {
        const string Source = $$"""
            namespace My
            {
                public class Account
                {
                    /// <unverified>Uses a goto.</unverified>
                    /// <precondition condition="a &gt; 0" cref="System.ArgumentOutOfRangeException"/>
                    /// <postcondition condition="result &gt;= a"/>
                    /// <nothrow/>
                    public int Grow(int a) { switch (a) { case 1: goto case 2; case 2: break; } return a; }

                    /// <unverified>Uses a goto.</unverified>
                    public void Reset(int a) {{UnsupportedBody}}

                    /// <nothrow/>
                    public int Use() { int Value = Grow(1); return Value; }
                }
            }
            """;

        string Grow = Names.Get(IdentifierKind.Method, "Grow(System.Int32)");
        string Reset = Names.Get(IdentifierKind.Method, "Reset(System.Int32)");
        string A = Names.Get(IdentifierKind.Parameter, "M:My.Account.Grow(System.Int32)/a");
        TranslationResult Result = Translate(Source, "My.Account");

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        string Content = Result.DafnyFiles[0].Content;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain($"    method {Grow}({A}: int32) returns (result: int32)\n        requires ({A} > 0)\n        modifies (iset o: object {{:nowarn}} | true)\n        ensures (result >= {A})\n"), "The contracts of an unverified member are trusted, and it doesn't throw with <nothrow/>.");
        Assert.That(Content, Does.Contain($"    method {Reset}({Names.Get(IdentifierKind.Parameter, "M:My.Account.Reset(System.Int32)/a")}: int32) returns (result: Outcome<()>)\n"), "An unverified member without <nothrow/> can throw.");
        Assert.That(Content, Does.Contain($"method {{:axiom}} {Grow}("), "The class redeclares the unverified instance methods.");
        Assert.That(Content, Does.Not.Contain("goto"));
        Assert.That(Result.UnverifiedSymbols.Select(p => (p.Name, p.Description)), Is.EqualTo([("My.Account.Grow(int)", "Uses a goto."), ("My.Account.Reset(int)", "Uses a goto.")]));
    }

    [Test]
    public void TestUnverifiedProperty()
    {
        const string Source = """
            namespace My
            {
                public class Account
                {
                    /// <unverified>Computed elsewhere.</unverified>
                    public int Total { get { int a = 1; switch (a) { case 1: goto case 2; case 2: break; } return a; } }

                    public int Use() { int Value = Total; return Value; }
                }
            }
            """;

        TranslationResult Result = Translate(Source, "My.Account");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        Assert.That(Result.DafnyFiles.Single().Content, Does.Contain($"method {Names.Get(IdentifierKind.Method, "get_Total")}() returns (result: Outcome<int32>)\n"), "The accessor of an unverified property is declared without body, as a method.");
        Assert.That(Result.UnverifiedSymbols.Select(p => p.Name), Is.EqualTo(["My.Account.Total"]), "The accessors are not reported separately.");
    }

    [Test]
    public void TestUsedUnverifiedType()
    {
        const string Source = """
            namespace My
            {
                /// <unverified>Called by the serializer.</unverified>
                public class Converter
                {
                    /// <precondition condition="a &gt;= 0" cref="System.ArgumentOutOfRangeException"/>
                    /// <nothrow/>
                    public static int Convert(int a) { switch (a) { case 1: goto case 2; case 2: break; } return a; }
                }

                public static class User
                {
                    /// <nothrow/>
                    public static int Use() { int Value = Converter.Convert(2); return Value; }
                }
            }
            """;

        string Convert = Names.Get(IdentifierKind.Method, "Convert(System.Int32)");
        string A = Names.Get(IdentifierKind.Parameter, "M:My.Converter.Convert(System.Int32)/a");
        TranslationResult Result = Translate(Source, "My.Converter", "My.User");

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        string Converter = Result.DafnyFiles.Single(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:My.Converter")}.dfy").Content;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Converter, Does.Contain($"    static method {{:axiom}} {Convert}({A}: int32) returns (result: int32)\n        requires ({A} >= 0)\n"), "A member of an unverified type has the clauses of its contracts, and a static one is an axiom.");
        Assert.That(Result.UnverifiedSymbols.Select(p => p.Name), Is.EqualTo(["My.Converter"]), "The members of an unverified type are not reported separately.");
    }

    [Test]
    public void TestDerivedFromUnverifiedType()
    {
        const string Source = "namespace My { /// <unverified/>\npublic class Base { } public class Derived : Base { } }";

        TranslationResult Result = Translate(Source, "My.Derived");

        Assert.That(Result.UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(UnsupportedCode.FrameworkBaseClass)}: The base class My.Base of My.Derived is unverified code, which is not derivable."));
    }

    [TestCase("private int Counter;", "field My.Patterns.Counter")]
    [TestCase("public event System.Action Changed { add { } remove { } }", "event My.Patterns.Changed")]
    [TestCase("public Patterns(int a) { }", "constructor My.Patterns.Patterns(int)")]
    [TestCase("public static Patterns operator +(Patterns a, Patterns b) => a;", "operator My.Patterns.operator +(My.Patterns, My.Patterns)")]
    public void TestUnverifiedMemberNotSupported(string member, string description)
    {
        TranslationResult Result = Translate($"namespace My {{ public class Patterns {{ public Patterns() {{ }} public int Other() => 1;\n/// <unverified/>\n{member} }} }}", "My.Patterns");

        Assert.That(Result.UnsupportedFeatures.Select(p => p.Message), Does.Contain($"{Unsupported.GetIdentifier(UnsupportedCode.UnsupportedUnverifiedMember)}: The unverified {description} of My.Patterns is not supported in a verified type."));
    }

    [Test]
    public void TestUnverifiedMemberOfInvariantType()
    {
        const string Source = $$"""
            namespace My
            {
                /// <invariant condition="Count &gt;= 0"/>
                public class Counter
                {
                    public int Count { get; }

                    /// <unverified/>
                    public void Reset(int a) {{UnsupportedBody}}
                }
            }
            """;

        TranslationResult Result = Translate(Source, "My.Counter");

        Assert.That(Result.UnsupportedFeatures.Select(p => p.Message), Is.EqualTo([$"{Unsupported.GetIdentifier(UnsupportedCode.UnsupportedUnverifiedMember)}: The unverified member My.Counter.Reset(int) of My.Counter is not supported, since the type has invariants."]));
    }

    [Test]
    public void TestUndeclaredUnverifiedMember()
    {
        const string Source = "namespace My { public class Patterns { /// <unverified/>\nprivate System.Threading.Thread Current() => System.Threading.Thread.CurrentThread; public void Run() { Current(); } } }";

        TranslationResult Result = Translate(Source, "My.Patterns");

        Assert.That(Result.UnsupportedFeatures.Select(p => p.Message), Does.Contain($"{Unsupported.GetIdentifier(UnsupportedCode.SymbolWithoutSource)}: The member My.Patterns.Current() is unverified code, which is not declared."));
    }

    [Test]
    public void TestGeneratedAndUnverified()
    {
        const string Generated = $$"""
            // <auto-generated/>
            namespace My
            {
                /// <unverified/>
                public class Helper { public void Run(int a) {{UnsupportedBody}} }
            }
            """;

        CSharpCompilation Compilation = Sample.CreateCompilation(source: string.Empty).AddSyntaxTrees(CSharpSyntaxTree.ParseText(Generated));
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, [Compilation.GetTypeByMetadataName("My.Helper") ?? throw new AssertionException("No type My.Helper.")]);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        Assert.That(Result.UnverifiedSymbols, Is.Empty, "Generated code is not reported as unverified.");
    }

    // An extension member is declared without body as its implementation method, with the receiver as its first parameter.
    [Test]
    public void TestUnverifiedExtensionMembers()
    {
        const string Source = $$"""
            namespace My
            {
                public class Box { public int Value { get; set; } }

                public static class Extensions
                {
                    extension(Box box)
                    {
                        /// <unverified/>
                        /// <precondition condition="a &gt; 0" cref="System.ArgumentOutOfRangeException"/>
                        /// <postcondition condition="result &gt;= a"/>
                        /// <nothrow/>
                        public int Grow(int a) { switch (a) { case 1: goto case 2; case 2: break; } return a; }

                        /// <unverified/>
                        public int Twice { get { int a = 0; {{UnsupportedBody}} return a; } set { int a = 0; {{UnsupportedBody}} } }

                        /// <unverified/>
                        public void Convert(decimal value) { }
                    }
                }

                public static class User { public static int Use(Box box) { box.Twice = 1; int x = box.Twice; return x + box.Grow(1); } }
            }
            """;

        string Grow = Names.Get(IdentifierKind.Method, "Grow(My.Box,System.Int32)");
        string GetTwice = Names.Get(IdentifierKind.Method, "get_Twice(My.Box)");
        string SetTwice = Names.Get(IdentifierKind.Method, "set_Twice(My.Box,System.Int32)");
        string Convert = Names.Get(IdentifierKind.Method, "Convert(My.Box,System.Decimal)");
        TranslationResult Result = Translate(Source, "My.Extensions", "My.User");

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        string Content = Result.DafnyFiles.Single(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:My.Extensions")}.dfy").Content;
        string User = Result.DafnyFiles.Single(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:My.User")}.dfy").Content;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Match($@"static method {{:axiom}} {Grow}\(p_\w+: \w+\?, (p_\w+): int32\) returns \(result: int32\)\n        requires \(\1 > 0\)\n        modifies [^\n]*\n        ensures \(result >= \1\)\n"), "The contracts of the member are trusted.");
        Assert.That(Content, Does.Match($@"static method {{:axiom}} {GetTwice}\(p_\w+: \w+\?\) returns \(result: Outcome<int32>\)\n"), "The get accessor is a method that can throw.");
        Assert.That(Content, Does.Match($@"static method {{:axiom}} {SetTwice}\(p_\w+: \w+\?, p_\w+: int32\) returns \(result: Outcome<\(\)>\)\n"), "The set accessor is a method that can throw.");
        Assert.That(Content, Does.Not.Contain(Convert), "A member whose declaration cannot be generated is not declared.");
        Assert.That(User, Does.Contain($".{Grow}(").And.Contain($".{GetTwice}(").And.Contain($".{SetTwice}("));
        Assert.That(Result.UnverifiedSymbols, Has.Length.EqualTo(3));
    }

    [Test]
    public void TestExtensionMembersOfUnverifiedClass()
    {
        const string Source = $$"""
            namespace My
            {
                /// <unverified/>
                public static class Extensions
                {
                    extension(string text)
                    {
                        public int Size { get { int a = 0; {{UnsupportedBody}} return a; } }
                        public void Run(int a) {{UnsupportedBody}}
                    }
                }

                public static class User { public static int Use(string text) { text.Run(1); return text.Size; } }
            }
            """;

        string Size = Names.Get(IdentifierKind.Method, "get_Size(System.String)");
        string Run = Names.Get(IdentifierKind.Method, "Run(System.String,System.Int32)");
        TranslationResult Result = Translate(Source, "My.Extensions", "My.User");

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        string Content = Result.DafnyFiles.Single(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:My.Extensions")}.dfy").Content;

        Assert.That(Content, Does.Contain($"static method {{:axiom}} {Size}(").And.Contain($"static method {{:axiom}} {Run}("));
    }

    [Test]
    public void TestUnverifiedOverride()
    {
        const string Source = """
            namespace My
            {
                public class Base
                {
                    /// <nothrow/>
                    public virtual int Get() { ; return 1; }

                    public virtual int Compute() { ; return 1; }
                }

                public class Derived : Base
                {
                    /// <unverified/>
                    public override int Get() => 2;

                    /// <unverified/>
                    public override int Compute() => 2;
                }
            }
            """;

        string Get = Names.Get(IdentifierKind.Method, "Get");
        string Compute = Names.Get(IdentifierKind.Method, "Compute");
        TranslationResult Result = Translate(Source, "My.Derived");

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        string Content = Result.DafnyFiles.Single(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:My.Derived")}.dfy").Content;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain($"{Get}() returns (result: int32)\n"), "The overridden method decides that the unverified method cannot throw.");
        Assert.That(Content, Does.Contain($"{Compute}() returns (result: Outcome<int32>)\n"));
    }

    [Test]
    public void TestUndeclaredUnverifiedExtensionMember()
    {
        const string Source = """
            namespace My
            {
                public static class Extensions
                {
                    extension(int value)
                    {
                        /// <unverified/>
                        public void Convert(decimal other) { }
                    }
                }

                public static class User { public static void Use() { 1.Convert(2m); } }
            }
            """;

        TranslationResult Result = Translate(Source, "My.User");

        Assert.That(Result.UnsupportedFeatures.Select(p => p.Code), Does.Contain(UnsupportedCode.SymbolWithoutSource));
    }

    private static TranslationResult Translate(string source, params ReadOnlySpan<string> typeNames)
    {
        CSharpCompilation Compilation = Sample.CreateCompilation(source: source);
        List<ISymbol> SymbolList = [];

        foreach (string Name in typeNames)
            SymbolList.Add(Compilation.GetTypeByMetadataName(Name) ?? throw new AssertionException($"The type {Name} is not found."));

        return new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, [.. SymbolList]);
    }
}
