namespace CSharpV.Cawd.Translation.Core.Test;

using System;
using System.Collections.Generic;
using System.Numerics;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class CoreRulesTest
{
    [TestCase("Item", "Item", TestName = "A type of the global namespace.")]
    [TestCase("My.Item", "My.Item", TestName = "A type of a namespace.")]
    [TestCase("My.Outer+Inner", "My.Outer.Inner", TestName = "A nested type.")]
    [TestCase("My.Box`1", "My.Box`1", TestName = "A generic type.")]
    public void TestGetFullName(string metadataName, string expected)
    {
        const string Source = "public class Item { } namespace My { public class Item { } public class Outer { public class Inner { } } public class Box<T> { } }";

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        INamedTypeSymbol Type = Compilation.GetTypeByMetadataName(metadataName) ?? throw new AssertionException($"No type {metadataName}.");

        Assert.That(AttributeRules.GetFullName(Type), Is.EqualTo(expected));
    }

    [Test]
    public void TestConditionTreeOfNull()
        => Assert.That(Counterpart.IsConditionTree(tree: null), Is.False);

    [TestCase("-", TestName = "A sign without digits.")]
    [TestCase("1/", TestName = "A denominator without digits.")]
    public void TestNumberWithoutDigit(string text)
    {
        bool IsParsed = ExactRationalText.TryParse(text, numberBase: 0, isRational: true, out BigInteger _, out BigInteger _, out string Reason);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(IsParsed, Is.False);
        Assert.That(Reason, Is.EqualTo("a number has no digit"));
    }

    // A type that is completed twice, or that was never counted, adds nothing to the progress.
    [Test]
    public void TestCompleteTypeOnce()
    {
        const string Source = "namespace My { public class First { public int A; } public class Second { public int B; } public class Other { } }";

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        INamedTypeSymbol First = Compilation.GetTypeByMetadataName("My.First") ?? throw new AssertionException("No type My.First.");
        INamedTypeSymbol Second = Compilation.GetTypeByMetadataName("My.Second") ?? throw new AssertionException("No type My.Second.");
        INamedTypeSymbol Other = Compilation.GetTypeByMetadataName("My.Other") ?? throw new AssertionException("No type My.Other.");
        List<int> PercentageList = [];
        TranslationProgress Progress = new(PercentageList.Add);

        Progress.Start([First, Second]);
        Progress.StartType(First);
        Progress.CompleteType(First);
        Progress.Report();
        Progress.CompleteType(First);
        Progress.CompleteType(Other);
        Progress.Report();

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(PercentageList[^2], Is.GreaterThan(0).And.LessThan(99));
        Assert.That(PercentageList[^1], Is.EqualTo(PercentageList[^2]));
    }
}
