namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// The contract catalog embeds the contracts of a fake assembly, with the following conditions:
// - Throwing.Run(int): the precondition value > 0.
// - Completed.Run(string): the precondition value is not null, and the postcondition result >= 0.
// - Completed.Value: the precondition value >= 0 of the set accessor.
// - Completing.ReplacePreconditions(string): the contract of Completed.Run, with the precondition value.Length > 0.
// - Completing.RemovePreconditions(string): the contract of Completed.Run, with the precondition true.
// - Completing.AddPostcondition(string): the contract of Completed.Run, with the postcondition result < 100.
[TestFixture]
internal partial class CatalogClauseTest
{
    private const string FakeAssemblyName = "fake0123456789";

    private const string ThrowingDeclaration = "public class Throwing { public void Run(int value) { } }";
    private const string CompletedDeclaration = "public class Completed { public int Run(string value) => 0; public int Value { get; set; } }";

    [TestCase(ThrowingDeclaration, "new Throwing().Run(1);", "requires (p > 0)", TestName = "A precondition")]
    [TestCase(CompletedDeclaration, "Completed c = new Completed(); c.Value = 1; _ = c.Run(string.Empty);", "requires (p >= 0);ensures result.Normal? ==> ((result.value >= 0))", TestName = "A postcondition, and a null test that always holds")]
    [TestCase(CompletedDeclaration + "public class Completing { public int ReplacePreconditions(string value) => 0; }", "_ = new Completing().ReplacePreconditions(\"a\");", "requires (p.m() > 0);ensures result.Normal? ==> ((result.value >= 0))", TestName = "A property of a parameter")]
    [TestCase("public class Throwing { public virtual void Run(int value) { } } public class Derived : Throwing { public override void Run(int number) { } }", "new Derived().Run(1);", "requires (p > 0)", TestName = "An override")]
    [TestCase("public class Base { public virtual void Run(int number) { } } public class Throwing : Base { public override void Run(int value) { } }", "new Throwing().Run(1);", "", TestName = "A precondition that the overridden method doesn't have")]
    [TestCase("public class Completed { public int Run(string? value) => 0; }", "_ = new Completed().Run(null);", "requires !(t.m(p, null));ensures result.Normal? ==> ((result.value >= 0))", TestName = "A null test of a nullable parameter")]
    [TestCase(CompletedDeclaration + "public class Completing { public int RemovePreconditions(string value) => 0; }", "_ = new Completing().RemovePreconditions(string.Empty);", "ensures result.Normal? ==> ((result.value >= 0))", TestName = "A precondition that is a constant")]
    public void TestClauses(string declarations, string statement, string expected)
        => Assert.That(string.Join(';', GetClauses(Translate(declarations, statement))), Is.EqualTo(expected));

    // The conditions are text, which may not match the member that is found in the assembly.
    [TestCase("public class Throwing { public void Run(string value) { } }", "new Throwing().Run(string.Empty);", TestName = "An operator that doesn't exist")]
    [TestCase("public class Throwing { public void Run(int count) { } }", "new Throwing().Run(1);", TestName = "A name that doesn't exist")]
    public void TestConditionNotBound(string declarations, string statement)
        => Assert.That(GetClauses(Translate(declarations, statement)), Is.Empty);

    // The warnings on the conditions are not errors, even in a project that reports all warnings as errors.
    [Test]
    public void TestWarningAsError()
    {
        TranslationResult Result = Translate(ThrowingDeclaration, "new Throwing().Run(1);", ReportDiagnostic.Error);

        Assert.That(GetClauses(Result), Is.EqualTo(["requires (p > 0)"]));
    }

    [Test]
    public void TestResultNotNull()
    {
        TranslationResult Result = Translate("public class Unlisted { public override string ToString() => string.Empty; }", "string s = new Unlisted().ToString();");

        Assert.That(GetClauses(Result), Has.Some.Contains("!= null"));
    }

    // The clauses of a member of the framework come from the manifest, not from the catalog.
    [Test]
    public void TestFrameworkMember()
    {
        FrameworkManifest Manifest = TestFramework.CreateManifest();
        ManifestType Throwing = Manifest.Types.Single(p => p.Id == TestFramework.StringBuilderId) with { Id = "T:Fake0123456789.Throwing", Assembly = FakeAssemblyName };
        FrameworkDescription Framework = new(Manifest with { Types = Manifest.Types.Add(Throwing) });
        TranslationResult Result = Translate(ThrowingDeclaration, "new Throwing().Run(1);", framework: Framework);

        Assert.That(GetClauses(Result), Is.Empty);
    }

    [GeneratedRegex("([mpt])_[0-9a-f]{16}")]
    private static partial Regex NamePattern { get; }

    private static TranslationResult Translate(string declarations, string statement, ReportDiagnostic generalOption = ReportDiagnostic.Default, FrameworkDescription? framework = null)
    {
        CSharpCompilation Fake = Sample.CreateCompilation(FakeAssemblyName, $$"""
            #nullable enable
            [assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
            namespace Fake0123456789
            {
                {{declarations}}
            }
            """);
        CSharpCompilation Application = Sample.CreateCompilation("Sample.Application", $$"""
            #nullable enable
            using Fake0123456789;
            public static class User
            {
                public static void Use() { {{statement}} }
            }
            """).AddReferences(Sample.CreateImageReference(Fake));

        Application = Application.WithOptions(Application.Options.WithGeneralDiagnosticOption(generalOption));

        INamedTypeSymbol User = Application.GetTypeByMetadataName("User") ?? throw new AssertionException("No type User.");
        TranslationResult Result = new Translator(new TranslatorOptions(), framework ?? TestFramework.CreateDescription()).Translate(Application, [User]);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        return Result;
    }

    // The different requires clauses of the declarations, then the ensures clauses, where the names of the parameters are replaced by p, and those of the methods by m.
    private static List<string> GetClauses(TranslationResult result)
    {
        List<string> LineList = [.. result.DafnyFiles.SelectMany(p => p.Content.Split('\n')).Select(p => NamePattern.Replace(p.Trim(), "$1")).Distinct(StringComparer.Ordinal)];

        return [.. LineList.Where(p => p.StartsWith("requires ", StringComparison.Ordinal)), .. LineList.Where(p => p.StartsWith("ensures ", StringComparison.Ordinal))];
    }
}
