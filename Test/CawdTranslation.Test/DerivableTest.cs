namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Expressions;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class DerivableTest
{
    [TestCase("x + y", "a + y")]
    [TestCase("s[..x] + s[x..]", "s[..a] + s[a..]")]
    [TestCase("o.x == x", "o.x == a")]
    [TestCase("x' == xx && _x == x_", "x' == xx && _x == x_")]
    [TestCase("forall e: T :: e in s", "forall e: int :: e in s")]
    [TestCase("T? == T", "int? == int")]
    public void TestReplaceNames(string clause, string expected)
    {
        Dictionary<string, string> NameTable = new(StringComparer.Ordinal) { ["x"] = "a", ["T"] = "int" };

        Assert.That(ClauseText.ReplaceNames(clause, NameTable), Is.EqualTo(expected));
    }

    [Test]
    public void TestReplaceNamesNull()
    {
        string NullClause = Sample.CreateNull<string>();
        Dictionary<string, string> NullTable = Sample.CreateNull<Dictionary<string, string>>();

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(() => ClauseText.ReplaceNames(NullClause, new Dictionary<string, string>(StringComparer.Ordinal)), Throws.ArgumentNullException.With.Property(nameof(ArgumentNullException.ParamName)).EqualTo("clause"));
        Assert.That(() => ClauseText.ReplaceNames("x", NullTable), Throws.ArgumentNullException.With.Property(nameof(ArgumentNullException.ParamName)).EqualTo("nameTable"));
    }

    [Test]
    public void TestRedeclaredClauses()
    {
        const string Source = "namespace My { public class NameList : System.Collections.Generic.List<string> { } }";

        string Add = Names.Get(IdentifierKind.Method, "Add(`0)");
        TranslationResult Result = Translate(Source, "My.NameList");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        Assert.That(Result.DafnyFiles[0].Content, Does.Contain($"method {{:axiom}} {Add}({TestFramework.ListAddItem}: {StringType})\n        modifies (iset o: object {{:nowarn}} | true)\n        ensures Elements() == old(Elements()) + [{TestFramework.ListAddItem}]\n        ensures forall x: {StringType} :: x in old(Elements()) ==> x in Elements()\n"));
    }

    [Test]
    public void TestRedeclaredClausesOfGenericClass()
    {
        const string Source = "namespace My { public class Items<T> : System.Collections.Generic.List<T> { } }";

        string T = Names.Get(IdentifierKind.TypeParameter, "T:My.Items`1/T");
        TranslationResult Result = Translate(Source, "My.Items`1");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        Assert.That(Result.DafnyFiles[0].Content, Does.Contain($"        ensures forall x: {T} :: x in old(Elements()) ==> x in Elements()\n"));
    }

    [Test]
    public void TestBaseConstructorWithArgument()
    {
        const string Source = "namespace My { public class NameList : System.Collections.Generic.List<string> { public NameList(int size, string tag) : base(size) { } } }";
        const string ConstructorId = "M:My.NameList.#ctor(System.Int32,System.String)";

        string Base = Names.Get(IdentifierKind.ConstructorBody, ListCapacityId);
        string Body = Names.Get(IdentifierKind.ConstructorBody, ConstructorId);
        string Size = Names.Get(IdentifierKind.Parameter, $"{ConstructorId}/size");
        string Tag = Names.Get(IdentifierKind.Parameter, $"{ConstructorId}/tag");
        TranslationResult Result = Translate(Source, "My.NameList", new(ListCapacityId, [$"requires 0 <= {Capacity}", "ensures Elements() == []", $"ensures {Capacity} >= 0"]));
        string Content = Result.DafnyFiles[0].Content;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        Assert.That(Content, Does.Contain($"    method {{:axiom}} {Base}({Capacity}: int32)\n        modifies (iset o: object {{:nowarn}} | true)\n        requires 0 <= {Capacity}\n        ensures Elements() == []\n        ensures {Capacity} >= 0\n"));
        Assert.That(Content, Does.Contain($"        var {Capacity}: int32 := {Size};\n        new;\n        this.{Base}({Capacity});\n        this.{Body}({Size}, {Tag});\n"));
        Assert.That(Content, Does.Contain($"    method {Body}({Size}: int32, {Tag}: {StringType})\n        requires Elements() == []\n        modifies"), "A postcondition that uses a parameter of the base constructor is not a base fact.");
    }

    [Test]
    public void TestBaseConstructorArgumentIgnored()
    {
        const string Source = "namespace My { public class NameList : System.Collections.Generic.List<string> { public NameList() : base(Size()) { } public static int Size() => 1; } }";

        string Base = Names.Get(IdentifierKind.ConstructorBody, ListCapacityId);
        TranslationResult Result = Translate(Source, "My.NameList", new(ListCapacityId, ["ensures Elements() == []"]));
        string Content = Result.DafnyFiles[0].Content;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        Assert.That(Content, Does.Contain($"    method {{:axiom}} {Base}()\n"));
        Assert.That(Content, Does.Contain($"    {{\n        new;\n        this.{Base}();\n"), "The argument of a parameter that no clause uses is not evaluated.");
    }

    [Test]
    public void TestBaseConstructorImplicit()
    {
        const string Source = "namespace My { public class Items<T> : System.Collections.Generic.List<T> { } public class NameList : Items<string> { } }";

        string Base = Names.Get(IdentifierKind.ConstructorBody, ListDefaultId);
        string T = Names.Get(IdentifierKind.TypeParameter, "T:My.Items`1/T");
        TranslationResult Result = Translate(Source, "My.Items`1", "My.NameList", new(ListDefaultId, [$"ensures forall x: {TestFramework.ListElementType} :: x !in Elements()"]));
        string Items = Result.DafnyFiles[0].Content;
        string NameList = Result.DafnyFiles[1].Content;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        Assert.That(Items, Does.Contain($"        requires forall x: {T} :: x !in Elements()\n"), "The base fact uses the type argument of the class of the body method.");
        Assert.That(NameList, Does.Contain($"    method {{:axiom}} {Base}()\n        modifies (iset o: object {{:nowarn}} | true)\n        ensures forall x: {StringType} :: x !in Elements()\n"), "The redeclaration uses the type argument of the derived class.");
        Assert.That(NameList, Does.Contain($"        new;\n        this.{Base}();\n"));
    }

    [Test]
    public void TestBaseConstructorWithoutClauses()
    {
        const string Source = "namespace My { public class NameList : System.Collections.Generic.List<string> { } }";

        string Base = Names.Get(IdentifierKind.ConstructorBody, ListDefaultId);
        TranslationResult Result = Translate(Source, "My.NameList");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        Assert.That(Result.DafnyFiles[0].Content, Does.Not.Contain(Base));
    }

    private const string ListDefaultId = "M:System.Collections.Generic.List`1.#ctor";
    private const string ListCapacityId = "M:System.Collections.Generic.List`1.#ctor(System.Int32)";

    // The name of the parameter of the constructor List(int capacity).
    private static string Capacity => Names.Get(IdentifierKind.Parameter, $"{ListCapacityId}/capacity");

    // The translation of string, which can be null in a nullable-oblivious context.
    private static string StringType => $"{Names.Get(IdentifierKind.Trait, TestFramework.StringId)}?";

    private static TranslationResult Translate(string source, string typeName, ManifestMemberClauses? constructorClauses = null)
        => Translate(source, [typeName], constructorClauses);

    private static TranslationResult Translate(string source, string firstTypeName, string secondTypeName, ManifestMemberClauses constructorClauses)
        => Translate(source, [firstTypeName, secondTypeName], constructorClauses);

    private static TranslationResult Translate(string source, string[] typeNames, ManifestMemberClauses? constructorClauses)
    {
        Compilation Compilation = Sample.CreateNetCompilation(source);
        List<INamedTypeSymbol> TypeList = [.. typeNames.Select(p => Compilation.GetTypeByMetadataName(p) ?? throw new AssertionException($"The type {p} is not found."))];

        // The test framework doesn't declare the interfaces of List<T>, which the derived class would inherit by several paths without them, and only Add, with
        // its clauses, is declared among the methods of List<T>: the framework builder would exclude some of the others. The clauses of a constructor are used
        // whether it is declared or not.
        INamedTypeSymbol List = Compilation.GetTypeByMetadataName("System.Collections.Generic.List`1") ?? throw new AssertionException("List<T> is not found.");
        FrameworkManifest Manifest = TestFramework.CreateManifest();
        IEnumerable<string> ExcludedList = List.GetMembers().OfType<IMethodSymbol>().Select(p => p.GetDocumentationCommentId()).OfType<string>().Where(p => p != TestFramework.ListAddId);
        FrameworkDescription Framework = new(Manifest with
        {
            Types = [.. Manifest.Types.Select(p => p.Id == TestFramework.ListId ? p with { Interfaces = [] } : p)],
            MemberClauses = constructorClauses is null ? Manifest.MemberClauses : [constructorClauses, .. Manifest.MemberClauses],
            ExcludedMethods = [.. Manifest.ExcludedMethods, .. ExcludedList],
        });

        return new Translator(new TranslatorOptions(), Framework).Translate(Compilation, [.. TypeList]);
    }
}
