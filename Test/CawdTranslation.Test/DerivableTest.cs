namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Collections.Generic;
using System.Linq;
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

        Assert.That(TranslationSession.ReplaceNames(clause, NameTable), Is.EqualTo(expected));
    }

    [Test]
    public void TestReplaceNamesNull()
    {
        string NullClause = Sample.CreateNull<string>();
        Dictionary<string, string> NullTable = Sample.CreateNull<Dictionary<string, string>>();

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(() => TranslationSession.ReplaceNames(NullClause, new Dictionary<string, string>(StringComparer.Ordinal)), Throws.ArgumentNullException.With.Property(nameof(ArgumentNullException.ParamName)).EqualTo("clause"));
        Assert.That(() => TranslationSession.ReplaceNames("x", NullTable), Throws.ArgumentNullException.With.Property(nameof(ArgumentNullException.ParamName)).EqualTo("nameTable"));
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

    // The translation of string, which can be null in a nullable-oblivious context.
    private static string StringType => $"{Names.Get(IdentifierKind.Trait, TestFramework.StringId)}?";

    private static TranslationResult Translate(string source, string typeName)
    {
        Compilation Compilation = Sample.CreateNetCompilation(source);
        INamedTypeSymbol Type = Compilation.GetTypeByMetadataName(typeName) ?? throw new AssertionException($"The type {typeName} is not found.");

        // The test framework doesn't declare the interfaces of List<T>, which the derived class would inherit by several paths without them, and only Add, with
        // its clauses, is declared among the methods of List<T>: the framework builder would exclude some of the others.
        INamedTypeSymbol List = Compilation.GetTypeByMetadataName("System.Collections.Generic.List`1") ?? throw new AssertionException("List<T> is not found.");
        FrameworkManifest Manifest = TestFramework.CreateManifest();
        IEnumerable<string> ExcludedList = List.GetMembers().OfType<IMethodSymbol>().Select(p => p.GetDocumentationCommentId()).OfType<string>().Where(p => p != TestFramework.ListAddId);
        FrameworkDescription Framework = new(Manifest with
        {
            Types = [.. Manifest.Types.Select(p => p.Id == TestFramework.ListId ? p with { Interfaces = [] } : p)],
            ExcludedMethods = [.. Manifest.ExcludedMethods, .. ExcludedList],
        });

        return new Translator(new TranslatorOptions(), Framework).Translate(Compilation, [Type]);
    }
}
