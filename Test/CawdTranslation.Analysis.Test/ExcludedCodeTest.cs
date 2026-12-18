namespace CSharpV.Cawd.Translation.Analysis.Test;

using System;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class ExcludedCodeTest
{
    // The tags are on the implementation parts of the partial members.
    private const string Source = """
        public partial class Parts
        {
            public partial void Run();
            /// <unverified>Checked by hand.</unverified>
            public partial void Run() { }
            public partial int Value { get; }
            /// <unverified/>
            public partial int Value => 1;
            public void Other() { }
        }
        """;

    private readonly Compilation Compilation = Sample.CreateCompilation(source: Source);

    [TestCase("Run", true)]
    [TestCase("Value", true)]
    [TestCase("Other", false)]
    public void TestUnverifiedPartialMember(string name, bool expected)
    {
        ExcludedCode Excluded = new();

        Assert.That(Excluded.IsUnverifiedMember(GetParts().GetMembers(name).Single()), Is.EqualTo(expected));
    }

    [Test]
    public void TestCollectUnverifiedPartialMembers()
    {
        ExcludedCode Excluded = new();

        Excluded.CollectUnverifiedSymbols(GetParts());

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Excluded.UnverifiedSymbols.Select(p => (p.Name, p.Description)), Is.EquivalentTo([("Parts.Run()", "Checked by hand."), ("Parts.Value", string.Empty)]));
        Assert.That(Excluded.UnverifiedSymbols.Select(p => p.Location.GetLineSpan().StartLinePosition.Line), Is.EquivalentTo([4, 7]), "The location of a member is that of the part with the tag.");
    }

    private INamedTypeSymbol GetParts()
        => Compilation.GetTypeByMetadataName("Parts") ?? throw new AssertionException("The type Parts is not found.");
}
