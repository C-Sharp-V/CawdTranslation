namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

[TestFixture]
internal class AuditReportTest
{
    private const string ReferencePackVersion = "10.0.14";
    private const string CatalogVersion = "1.2.3";

    private static readonly CSharpCompilation References = CSharpCompilation.Create("Test", syntaxTrees: [], [.. Directory.GetFiles(Builder.ReferenceDirectory, "*.dll").Select(p => MetadataReference.CreateFromFile(p))]);

    [Test]
    public void TestReport()
    {
        string Report = FrameworkBuilder.CreateAuditReport(CreateDescription(), References, [], [], ReferencePackVersion, CatalogVersion);
        List<string> Collections = GetSection(Report, "Collections");
        List<string> Derivables = GetSection(Report, "Derivable Classes");
        List<string> Structures = GetSection(Report, "Readonly Structures");
        List<string> RefStructs = GetSection(Report, "Ref Structs");
        int FlaggedCount = Collections.Concat(Derivables).Concat(Structures).Concat(RefStructs).Distinct(StringComparer.Ordinal).Count();

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Report, Does.StartWith($"# CAWD Framework Audit\r\n\r\nReference pack: {ReferencePackVersion}\r\nContract catalog: {CatalogVersion}\r\nAudited types: "));
        Assert.That(Report, Does.Contain($"\r\nAccepted types: 0\r\nFlagged types: {FlaggedCount}\r\n\r\n## Collections ({Collections.Count})\r\n\r\n- `"), "A flagged type that meets several criteria is counted once.");
        Assert.That(Collections, Has.Member("- `` T:System.Collections.Generic.Dictionary`2 `` (System.Collections)"));
        Assert.That(Derivables, Has.Member("- `` T:System.IO.Stream `` (System.Runtime)"));
        Assert.That(Structures, Has.Member("- `` T:System.DateTime `` (System.Runtime)"));
        Assert.That(RefStructs, Has.Member("- `` T:System.Span`1 `` (System.Runtime)"));
        Assert.That(new[] { Collections, Derivables, Structures, RefStructs }.Select(p => p.Select(GetId)), Has.All.Ordered.Using((IComparer<string>)StringComparer.Ordinal), "The types are in the ordinal order of their IDs.");
        Assert.That(Collections, Has.No.Member("- `` T:System.Span`1 `` (System.Runtime)"), "A ref struct is not a candidate collection.");
        Assert.That(Report, Does.Not.Contain("`` T:System.IO.TextWriter ``"), "A declared type is not audited.");
        Assert.That(Report, Does.Not.Contain("`` T:System.Int64 ``"), "A built-in type is not audited.");
        Assert.That(Report, Does.Not.Contain("`` T:System.Action ``"), "A delegate is not audited.");
        Assert.That(Report, Does.EndWith("\r\n## Accepted Types Not Flagged (0)\r\n\r\nNone.\r\n\r\n## Conditions Not Translated (0)\r\n\r\nNone.\r\n"));
    }

    [Test]
    public void TestAcceptedTypes()
    {
        const string Dictionary = "T:System.Collections.Generic.Dictionary`2";
        const string Uri = "T:System.Uri";
        const string Int64 = "T:System.Int64";

        string Flagged = FrameworkBuilder.CreateAuditReport(CreateDescription(), References, [], [], ReferencePackVersion, CatalogVersion);
        string Report = FrameworkBuilder.CreateAuditReport(CreateDescription(), References, [Dictionary, Uri, Int64], [], ReferencePackVersion, CatalogVersion);
        int FlaggedCount = int.Parse(GetHeader(Flagged, "Flagged types"), System.Globalization.CultureInfo.InvariantCulture);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(GetSection(Report, "Collections"), Has.No.Member($"- `` {Dictionary} `` (System.Collections)"), "An accepted type is not flagged.");
        Assert.That(GetHeader(Report, "Accepted types"), Is.EqualTo("2"), "The accepted types that are audited are counted.");
        Assert.That(GetHeader(Report, "Flagged types"), Is.EqualTo($"{FlaggedCount - 1}"));
        Assert.That(GetSection(Report, "Accepted Types Not Flagged"), Is.EqualTo([$"- `` {Int64} ``", $"- `` {Uri} ``"]), "An accepted type that is not audited, or that meets no criterion, is listed.");
    }

    [Test]
    public void TestUntranslatedConditions()
    {
        const string Line = "- `` M:A.B(System.Int32) ``: `` c / 2 > 0 `` (a division can fail)";

        string Report = FrameworkBuilder.CreateAuditReport(CreateDescription(), CSharpCompilation.Create("Empty"), [], [Line], ReferencePackVersion, CatalogVersion);

        Assert.That(Report, Does.EndWith($"\r\n## Conditions Not Translated (1)\r\n\r\n{Line}\r\n"));
    }

    [Test]
    public void TestEmptyReport()
    {
        const string Expected = $"# CAWD Framework Audit\r\n\r\nReference pack: {ReferencePackVersion}\r\nContract catalog: {CatalogVersion}\r\nAudited types: 0\r\nAccepted types: 0\r\nFlagged types: 0\r\n" +
                                "\r\n## Collections (0)\r\n\r\nNone.\r\n" +
                                "\r\n## Derivable Classes (0)\r\n\r\nNone.\r\n" +
                                "\r\n## Readonly Structures (0)\r\n\r\nNone.\r\n" +
                                "\r\n## Ref Structs (0)\r\n\r\nNone.\r\n" +
                                "\r\n## Accepted Types Not Flagged (0)\r\n\r\nNone.\r\n" +
                                "\r\n## Conditions Not Translated (0)\r\n\r\nNone.\r\n";

        Assert.That(FrameworkBuilder.CreateAuditReport(CreateDescription(), CSharpCompilation.Create("Empty"), [], [], ReferencePackVersion, CatalogVersion), Is.EqualTo(Expected));
    }

    [Test]
    public void TestNullArguments()
    {
        FrameworkDescription NullFramework = Builder.CreateNull<FrameworkDescription>();
        Compilation NullReferences = Builder.CreateNull<Compilation>();
        IEnumerable<string> NullAccepted = Builder.CreateNull<IEnumerable<string>>();

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(() => FrameworkBuilder.CreateAuditReport(NullFramework, References, [], [], ReferencePackVersion, CatalogVersion), Throws.ArgumentNullException.With.Property(nameof(ArgumentNullException.ParamName)).EqualTo("framework"));
        Assert.That(() => FrameworkBuilder.CreateAuditReport(CreateDescription(), NullReferences, [], [], ReferencePackVersion, CatalogVersion), Throws.ArgumentNullException.With.Property(nameof(ArgumentNullException.ParamName)).EqualTo("references"));
        Assert.That(() => FrameworkBuilder.CreateAuditReport(CreateDescription(), References, NullAccepted, [], ReferencePackVersion, CatalogVersion), Throws.ArgumentNullException.With.Property(nameof(ArgumentNullException.ParamName)).EqualTo("acceptedTypes"));
        Assert.That(() => FrameworkBuilder.CreateAuditReport(CreateDescription(), References, [], NullAccepted, ReferencePackVersion, CatalogVersion), Throws.ArgumentNullException.With.Property(nameof(ArgumentNullException.ParamName)).EqualTo("untranslatedConditions"));
    }

    // The value of a line of the header, such as "Flagged types: 12".
    private static string GetHeader(string report, string name)
        => report.Split("\r\n").Single(p => p.StartsWith($"{name}: ", StringComparison.Ordinal))[(name.Length + 2)..];

    // The lines of the types of a section, from its title to the next section.
    private static List<string> GetSection(string report, string title)
        => [.. report.Split("\r\n").SkipWhile(p => !p.StartsWith($"## {title} (", StringComparison.Ordinal)).Skip(1).TakeWhile(p => !p.StartsWith("## ", StringComparison.Ordinal)).Where(p => p.StartsWith("- ", StringComparison.Ordinal))];

    // The documentation comment ID of a line of a section, in its code span.
    private static string GetId(string line)
        => line["- `` ".Length..line.LastIndexOf(" `` (", StringComparison.Ordinal)];

    private static FrameworkDescription CreateDescription()
    {
        ManifestType[] Types =
        [
            new("T:System.IO.TextWriter", "System.Runtime", BaseClass: null, [], IsCollection: false, ElementsReadsNoState: false, IsDerivable: false, IsModeled: false, HasDefault: false),
        ];
        string[] RuntimeAssemblies = [.. References.References.Select(References.GetAssemblyOrModuleSymbol).OfType<IAssemblySymbol>().Select(p => p.Identity.Name)];

        return new FrameworkDescription(new FrameworkManifest("1.0.0", Builder.ReferencePackVersion, [.. RuntimeAssemblies], [], [new ManifestAssembly("System.Runtime", ContractVersion: null)], [.. Types], [], [], []));
    }
}
