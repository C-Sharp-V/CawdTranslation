namespace CSharpV.Cawd.Translation.Analysis.Test;

using System;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;

[TestFixture]
internal class ConstructorLinkTest
{
    private const string Source = """
        public class Root { public Root(int x) { } }
        public class Explicit : Root { public Explicit() : base(1) { } }
        public class Primary(int y) : Root(y) { }
        public class Implicit { }
        """;

    [Test]
    public void TestInitializerArguments()
    {
        Compilation Compilation = Sample.CreateCompilation(source: Source);
        SyntaxNode Root = Compilation.SyntaxTrees.Single().GetRoot();
        ConstructorDeclarationSyntax ExplicitDeclaration = Root.DescendantNodes().OfType<ConstructorDeclarationSyntax>().Single(p => p.Identifier.ValueText == "Explicit");
        TypeDeclarationSyntax PrimaryDeclaration = Root.DescendantNodes().OfType<TypeDeclarationSyntax>().Single(p => p.Identifier.ValueText == "Primary");
        ConstructorLink Explicit = new(GetConstructor(Compilation, "Explicit"), ExplicitDeclaration, Primary: null);
        ConstructorLink Primary = new(GetConstructor(Compilation, "Primary"), Syntax: null, PrimaryDeclaration);
        ConstructorLink Implicit = new(GetConstructor(Compilation, "Implicit"), Syntax: null, Primary: null);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Explicit.InitializerArguments.Select(p => p.ToString()), Is.EqualTo(["1"]), "The arguments of a constructor initializer.");
        Assert.That(Primary.InitializerArguments.Select(p => p.ToString()), Is.EqualTo(["y"]), "The arguments of the base type of a primary constructor.");
        Assert.That(Implicit.InitializerArguments, Is.Empty, "An implicit constructor.");
    }

    private static IMethodSymbol GetConstructor(Compilation compilation, string typeName)
        => compilation.GetTypeByMetadataName(typeName)?.InstanceConstructors.Single() ?? throw new AssertionException($"The type {typeName} is not found.");
}
