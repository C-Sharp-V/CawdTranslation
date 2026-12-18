namespace CSharpV.Cawd.Translation.Analysis.Test;

using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class SupportRulesTest
{
    // The translation library doesn't reject a compilation with errors: an extension block that declares a field, which C# rejects, still has a field symbol.
    [Test]
    public void TestExtensionMemberThatIsNotMethodOrProperty()
    {
        const string Source = "public static class Extensions { extension(int x) { public int Field; } }";

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        INamedTypeSymbol Extension = Compilation.GetTypeByMetadataName("Extensions")?.GetTypeMembers().Single() ?? throw new AssertionException("The extension block is not found.");

        Assert.That(() => SupportRules.CheckExtensionBlock(Extension), Throws.TypeOf<UnsupportedException>().With.Message.EqualTo("CAWD2023: The extension member Field is not a method or a property."));
    }
}
