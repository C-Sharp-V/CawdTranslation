namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using CSharpV.Cawd.Translation;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

[TestFixture]
internal class GeneratedDeclarationTest
{
    private const string Frame = "        modifies (iset o: object {:nowarn} | true)\n";

    [Test]
    public void TestInterface()
    {
        string Content = Generate("T:System.IProgress`1", out string FileName, out ImmutableArray<ExcludedMember> Excluded);
        string Interface = Builder.GetName(IdentifierKind.Interface, "T:System.IProgress`1");
        string T = Builder.GetName(IdentifierKind.TypeParameter, "T:System.IProgress`1/T");
        string Report = Builder.GetName(IdentifierKind.Method, "Report(`0)");
        string Value = Builder.GetName(IdentifierKind.Parameter, "M:System.IProgress`1.Report(`0)/value");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(FileName, Is.EqualTo($"{Interface}.dfy"));
        Assert.That(Content, Is.EqualTo($"trait {Interface}<{T}> extends object\n{{\n    method {Report}({Value}: {T})\n{Frame}}}\n"));
        Assert.That(Excluded, Is.Empty);
    }

    [Test]
    public void TestClass()
    {
        string Content = Generate("T:System.Progress`1", out string FileName, out ImmutableArray<ExcludedMember> Excluded);
        string Trait = Builder.GetName(IdentifierKind.Trait, "T:System.Progress`1");
        string Class = Builder.GetName(IdentifierKind.Class, "T:System.Progress`1");
        string Interface = Builder.GetName(IdentifierKind.Interface, "T:System.IProgress`1");
        string T = Builder.GetName(IdentifierKind.TypeParameter, "T:System.Progress`1/T");
        string Constructor = Builder.GetName(IdentifierKind.Constructor, "M:System.Progress`1.#ctor");
        string Report = Builder.GetName(IdentifierKind.Method, "Report(`0)");
        string Value = Builder.GetName(IdentifierKind.Parameter, "M:System.IProgress`1.Report(`0)/value");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(FileName, Is.EqualTo($"{Trait}.dfy"), "The file is named after the trait of the class.");
        Assert.That(Content, Does.StartWith($"trait {Trait}<{T}> extends object, {Interface}<{T}>\n{{\n}}\n\nclass {Class}<{T}> extends {Trait}<{T}>\n{{\n    constructor {{:axiom}} {Constructor}()\n{Frame}"), "The trait extends the declared interface.");
        Assert.That(Content, Does.EndWith($"    method {{:axiom}} {Report}({Value}: {T})\n{Frame}}}\n"), "The class redeclares the methods of the declared interface.");
        Assert.That(Excluded.Select(p => (p.Id, p.Feature.Code)), Is.EqualTo([("M:System.Progress`1.#ctor(System.Action{`0})", UnsupportedCode.UnsupportedDelegateType)]), "A constructor with an Action parameter cannot be generated when the framework doesn't declare the action type.");
    }

    [Test]
    public void TestImplementedDeclarationTypes()
    {
        string Content = Generate("T:System.StringComparer", out _, out _);
        string String = Builder.GetName(IdentifierKind.Trait, "T:System.String");
        string GetHashCodeName = Builder.GetName(IdentifierKind.Method, "GetHashCode(`0)");
        string Obj = Builder.GetName(IdentifierKind.Parameter, "M:System.StringComparer.GetHashCode(System.String)/obj");

        Assert.That(Content, Does.Contain($"    method {GetHashCodeName}({Obj}: {String}?) returns (result: int32)\n"), "GetHashCode(string) implements IEqualityComparer<string?>.GetHashCode, and takes its parameter type.");
    }

    [Test]
    public void TestOperators()
    {
        _ = Generate("T:System.Version", out _, out ImmutableArray<ExcludedMember> Excluded);
        UnsupportedCode[] OperatorCodes = [.. Excluded.Where(p => p.Id.Contains("op_", StringComparison.Ordinal)).Select(p => p.Feature.Code)];

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(OperatorCodes, Is.Not.Empty);
        Assert.That(OperatorCodes, Is.All.EqualTo(UnsupportedCode.UserDefinedOperator));
    }

    [Test]
    public void TestNotDeclared()
    {
        CSharpCompilation References = LoadReferences();
        using TranslationSession Session = new(new TranslatorOptions(), CreateDescription(References), [], isBuildingFramework: true);
        INamedTypeSymbol Type = (INamedTypeSymbol)(DocumentationCommentId.GetFirstSymbolForDeclarationId("T:System.Text.StringBuilder", References) ?? throw new AssertionException("No type."));

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(() => Session.FrameworkTypes.GetFrameworkMembers(Type), Throws.ArgumentException.With.Message.StartWith("The type System.Text.StringBuilder is not declared in the framework."));
        Assert.That(() => Session.FrameworkTypes.GenerateFrameworkType(Type, out _, out _), Throws.ArgumentException.With.Message.StartWith("The type System.Text.StringBuilder is not a class or an interface declared in the framework."));
    }

    private static string Generate(string id, out string fileName, out ImmutableArray<ExcludedMember> excluded)
    {
        CSharpCompilation References = LoadReferences();
        using TranslationSession Session = new(new TranslatorOptions(), CreateDescription(References), [], isBuildingFramework: true);
        INamedTypeSymbol Type = (INamedTypeSymbol)(DocumentationCommentId.GetFirstSymbolForDeclarationId(id, References) ?? throw new AssertionException($"No type {id}."));

        return Session.FrameworkTypes.GenerateFrameworkType(Type, out fileName, out excluded);
    }

    private static CSharpCompilation LoadReferences()
        => CSharpCompilation.Create("Test", syntaxTrees: [], [.. Directory.GetFiles(Builder.ReferenceDirectory, "*.dll").Select(p => MetadataReference.CreateFromFile(p))]);

    private static FrameworkDescription CreateDescription(CSharpCompilation references)
    {
        ManifestType[] Types =
        [
            new("T:System.IProgress`1", "System.Runtime", BaseClass: null, [], IsCollection: false, ElementsReadsNoState: false, IsDerivable: false, IsModeled: false, HasDefault: false),
            new("T:System.Progress`1", "System.Runtime", BaseClass: null, ["System.IProgress{`0}"], IsCollection: false, ElementsReadsNoState: false, IsDerivable: false, IsModeled: false, HasDefault: false),
            new("T:System.Version", "System.Runtime", BaseClass: null, [], IsCollection: false, ElementsReadsNoState: false, IsDerivable: false, IsModeled: false, HasDefault: false),
            new("T:System.String", "System.Runtime", BaseClass: null, [], IsCollection: false, ElementsReadsNoState: false, IsDerivable: false, IsModeled: true, HasDefault: false),
            new("T:System.Collections.Generic.IEqualityComparer`1", "System.Runtime", BaseClass: null, [], IsCollection: false, ElementsReadsNoState: false, IsDerivable: false, IsModeled: false, HasDefault: false),
            new("T:System.StringComparer", "System.Runtime", BaseClass: null, ["System.Collections.Generic.IEqualityComparer{System.String}"], IsCollection: false, ElementsReadsNoState: false, IsDerivable: false, IsModeled: false, HasDefault: false),
        ];
        string[] RuntimeAssemblies = [.. references.References.Select(references.GetAssemblyOrModuleSymbol).OfType<IAssemblySymbol>().Select(p => p.Identity.Name)];

        return new FrameworkDescription(new FrameworkManifest("1.0.0", Builder.ReferencePackVersion, [.. RuntimeAssemblies], [], [new ManifestAssembly("System.Runtime", ContractVersion: null)], [.. Types], [], [], []));
    }
}
