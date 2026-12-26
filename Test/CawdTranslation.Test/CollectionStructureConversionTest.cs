namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// The conversions of ImmutableArray<T> to IReadOnlyList<T> and IReadOnlyCollection<T>.
[TestFixture]
internal class CollectionStructureConversionTest
{
    private static readonly string Datatype = Names.Get(IdentifierKind.Datatype, TestFramework.ImmutableArrayId);
    private static readonly string Collection = Names.Get(IdentifierKind.Interface, "T:System.Collections.Generic.IReadOnlyCollection`1");
    private static readonly string List = Names.Get(IdentifierKind.Interface, "T:System.Collections.Generic.IReadOnlyList`1");

    [Test]
    public void TestConversions()
    {
        string Content = TranslateContent("IReadOnlyList<int> l = a; return Size(a);");
        string Array = Names.Get(IdentifierKind.Parameter, "M:App.User.Use(System.Collections.Immutable.ImmutableArray{System.Int32})/a");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain($"var h_1: {List}<int32> := {Datatype}<int32>.ToReadOnlyList({Array});"));
        Assert.That(Content, Does.Contain($": {Collection}<int32> := {Datatype}<int32>.ToReadOnlyList({Array});"));
    }

    // The conversion in a branch is evaluated only under its condition.
    [Test]
    public void TestBranch()
    {
        string Content = TranslateContent("return a.IsDefault ? 0 : Size(a);");

        Assert.That(Content.IndexOf(".ToReadOnlyList(", StringComparison.Ordinal), Is.GreaterThan(Content.IndexOf("else", StringComparison.Ordinal)));
    }

    // The receiver of a position is not evaluated, so it is not converted.
    [Test]
    public void TestPosition()
    {
        string Content = TranslateContent("int n = 0; foreach (int i in a) { Loop.Invariant(n >= 0 && a.Position >= 0); n = i > 0 ? i : 0; } return n;");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain("invariant "));
        Assert.That(Content, Does.Not.Contain("ToReadOnlyList"));
    }

    [TestCase("Func<int, IReadOnlyList<int>> f = p => a; return f(1).Count;", "CAWD5021: The lambda p => a contains a, which reads mutable state, has an effect, or is not supported in a lambda.")]
    [TestCase("ImmutableArray<string> s = []; IReadOnlyList<string?> l = s; return l.Count;", "CAWD3006: The value s is converted from System.Collections.Immutable.ImmutableArray<string> to System.Collections.Generic.IReadOnlyList<string?>, which differ in the nullable annotations of their type arguments or elements.")]
    [TestCase("ImmutableArray<string> s = []; IReadOnlyList<object> l = s; return l.Count;", "CAWD5001: The conversion of s from System.Collections.Immutable.ImmutableArray<string> to System.Collections.Generic.IReadOnlyList<object> is not supported.")]
    [TestCase("ICollection<int> l = a; return 0;", "CAWD5001: The conversion of a from System.Collections.Immutable.ImmutableArray<int> to System.Collections.Generic.ICollection<int> is not supported.")]
    [TestCase("return 0; }\n/// <precondition condition=\"Size(b) &gt; 0\" cref=\"System.ArgumentException\"/>\npublic static int Other(ImmutableArray<int> b) { return 0;", "CAWD6002: The condition Size(b) > 0 of App.User.Other(System.Collections.Immutable.ImmutableArray<int>) contains a call, a creation or a pattern variable.")]
    public void TestUnsupported(string body, string expected)
        => Assert.That(Translate(body).UnsupportedFeatures.Select(p => p.Message), Does.Contain(expected));

    private static string TranslateContent(string body)
    {
        TranslationResult Result = Translate(body);

        Assert.That(Result.UnsupportedFeatures.Select(p => p.Message), Is.Empty);

        return Result.DafnyFiles.Single(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:App.User")}.dfy").Content;
    }

    private static TranslationResult Translate(string body)
    {
        Compilation Compilation = Sample.CreateNetCompilation($$"""
            #nullable enable
            namespace App
            {
                using System;
                using System.Collections.Generic;
                using System.Collections.Immutable;
                using CSharpV.Contracts;

                public static class User
                {
                    /// <nothrow/>
                    public static int Size(IReadOnlyCollection<int> items) => items.Count;

                    public static int Use(ImmutableArray<int> a) { {{body}} }
                }
            }
            """).AddSyntaxTrees(CSharpSyntaxTree.ParseText(LoopHelper.Source));
        INamedTypeSymbol User = Compilation.GetTypeByMetadataName("App.User") ?? throw new AssertionException("No type App.User.");

        Assert.That(Compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error), Is.Empty);

        return TranslatorFactory.Create(new TranslatorOptions()).Translate([Compilation], [User]);
    }
}
