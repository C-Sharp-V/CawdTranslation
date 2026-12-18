namespace CSharpV.Cawd.Translation.Analysis.Test;

using System;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class DependencyTrackerTest
{
    [Test]
    public void TestEmbeddedType()
    {
        const string Source = """
            namespace Microsoft.CodeAnalysis { internal sealed class EmbeddedAttribute : System.Attribute { } }
            [Microsoft.CodeAnalysis.Embedded] internal class Hidden { }
            public class Visible { }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        DependencyTracker Dependencies = new(new SourceCompilations([Compilation]), new TranslationProgress(heartbeat: null));
        INamedTypeSymbol Visible = GetType(Compilation, "Visible");

        Dependencies.RequireType(GetType(Compilation, "Hidden"));
        Dependencies.RequireType(Visible);

        bool HasFirst = Dependencies.TryTakeNext(out INamedTypeSymbol? First);
        bool HasSecond = Dependencies.TryTakeNext(out _);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(HasFirst, Is.True);
        Assert.That(First, Is.EqualTo(Visible).Using(SymbolEqualityComparer.Default), "An embedded type is not a dependency.");
        Assert.That(HasSecond, Is.False);
    }

    private static INamedTypeSymbol GetType(Compilation compilation, string name)
        => compilation.GetTypeByMetadataName(name) ?? throw new AssertionException($"The type {name} is not found.");
}
