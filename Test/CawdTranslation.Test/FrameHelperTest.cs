namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

// Tests the translation of the contract helpers on objects, IsUnmodified, ModifiesOnly and IsNew. Their proofs are tested with Dafny in the framework project.
[TestFixture]
internal class FrameHelperTest
{
    private const string OnlyPostcondition = "is supported only in the postconditions of a method that is neither a constructor nor asynchronous.";

    [TestCase("Proof.IsUnmodified(list)", "static void Run(List<int> list, int[] a) { a[0] = 1; }", ") :: unchanged(")]
    [TestCase("Proof.IsUnmodified(a)", "static void Run(int[] a) { int n = a.Length; }", "[..] == old(")]
    [TestCase("Proof.IsUnmodified(a)", "static void Run(int[]? a) { int n = 1; }", "ensures ((forall ")]
    [TestCase("Proof.IsUnmodified(text)", "static void Run(string text) { int n = text.Length; }", "ensures (true)")]
    [TestCase("Proof.IsUnmodified(Log.Items)", "static void Run() { int n = 1; }", " == old(")]
    [TestCase("Proof.IsUnmodified(span)", "static void Run(ReadOnlySpan<int> span) { int n = span.Length; }", ".Elements() == old(")]
    [TestCase("Proof.IsNew(result)", "static List<int> Run() { List<int> r = new(); return r; }", "ensures fresh(result)")]
    [TestCase("Proof.IsNew(result)", "static List<int>? Run() { List<int> r = new(); return r; }", "ensures (result != null && fresh(result))")]
    [TestCase("Proof.ModifiesOnly(span)", "static void Run(ReadOnlySpan<int> span) { int n = span.Length; }", ")) :: unchanged(")]
    [TestCase("Proof.ModifiesOnly(span)", "static void Run(Span<int> span) { int n = span.Length; }", ".WritableSpan? ==> ")]
    [TestCase("Proof.ModifiesOnly(Log.Items)", "static void Run() { int n = 1; }", " != old(")]
    public void TestPostcondition(string condition, string method, string expected)
    {
        TranslationResult Result = Translate(condition, method);

        Assert.That(Result.UnsupportedFeatures.Select(p => p.Message), Is.Empty);
        Assert.That(Result.DafnyFiles.SelectMany(p => p.Content.Split('\n')).Where(p => p.TrimStart().StartsWith("ensures ", StringComparison.Ordinal)), Has.Some.Contains(expected));
    }

    // A function changes and creates nothing.
    [TestCase("Proof.IsUnmodified(a)", "ensures true")]
    [TestCase("Proof.ModifiesOnly(a)", "ensures true")]
    [TestCase("!Proof.IsNew(a)", "ensures !false")]
    public void TestFunction(string condition, string expected)
    {
        TranslationResult Result = Translate(condition, "static int Run(int[] a) => a.Length; public static int Use(int[] a) { return Run(a); }");

        Assert.That(Result.UnsupportedFeatures.Select(p => p.Message), Is.Empty);
        Assert.That(Result.DafnyFiles.Select(p => p.Content), Has.Some.Contains(expected));
    }

    // The conditions joined with && that don't use the return value are also those of the loops.
    [TestCase("a.Length >= 0 &amp;&amp; Proof.ModifiesOnly(a)", 1)]
    [TestCase("Proof.IsUnmodified(b) &amp;&amp; Proof.ModifiesOnly(a)", 2)]
    [TestCase("a.Length == 0 || Proof.ModifiesOnly(a)", 0)]
    [TestCase("Proof.ModifiesOnly(a, result)", 0)]
    public void TestLoop(string condition, int expected)
    {
        TranslationResult Result = Translate(condition, "static int[] Run(int[] a, List<int> b) { for (int i = 0; i < a.Length; i++) a[i] = 0; return a; }");

        Assert.That(Result.UnsupportedFeatures.Select(p => p.Message), Is.Empty);
        Assert.That(Result.DafnyFiles.SelectMany(p => p.Content.Split('\n')).Count(p => p.TrimStart().StartsWith("invariant ", StringComparison.Ordinal) && p.Contains("unchanged(", StringComparison.Ordinal)), Is.EqualTo(expected));
    }

    [TestCase("Proof.IsNew(result)", "static string Run() { return \"a\"; }", "The argument result of the contract helper IsNew is not an object that can change.")]
    [TestCase("Proof.IsNew(a.Content)", "static void Run(int[] a) { int n = 1; }", "The argument a.Content of the contract helper IsNew is not an object that can change.")]
    [TestCase("Proof.ModifiesOnly(text)", "static void Run(string text) { int n = 1; }", "The argument text of the contract helper ModifiesOnly is not an object that can change.")]
    [TestCase("Proof.ModifiesOnly(a.Content)", "static void Run(int[] a) { int n = 1; }", "The argument a.Content of the contract helper ModifiesOnly is not an object that can change.")]
    [TestCase("Proof.IsUnmodified(a)", "User(int[] a) { int n = 1; }", "The contract helper IsUnmodified " + OnlyPostcondition)]
    [TestCase("Proof.ModifiesOnly(a)", "static async System.Threading.Tasks.Task Run(int[] a) { await System.Threading.Tasks.Task.Yield(); }", "The contract helper ModifiesOnly " + OnlyPostcondition)]
    [TestCase("Proof.IsUnmodified(a)", "static System.Threading.Tasks.Task Run(int[] a) { return System.Threading.Tasks.Task.CompletedTask; }", "The contract helper IsUnmodified " + OnlyPostcondition)]
    [TestCase("Proof.HasSameElements(a, b)", "static void Run(Log[] a, DerivedLog[] b) { int n = 1; }", "The elements of a and b in Proof.HasSameElements(a, b) have different types.")]
    public void TestUnsupported(string condition, string method, string expected)
        => Assert.That(Translate(condition, method).UnsupportedFeatures.Select(p => p.Message), Has.Some.EqualTo($"CAWD6017: {expected}"));

    // The caller of a method whose condition is not valid doesn't report it a second time.
    [Test]
    public void TestInvalidConditionOfCalledMethod()
    {
        TranslationResult Result = Translate("Proof.IsUnmodified(a, 1)", "static void Run(int[] a) { int n = 1; } public static void Use(int[] a) { Run(a); }");

        Assert.That(Result.UnsupportedFeatures.Select(p => p.Message), Is.EqualTo(["CAWD6001: The condition Proof.IsUnmodified(a, 1) of the postcondition tag of App.User.Run(int[]) is not valid."]));
    }

    private static TranslationResult Translate(string condition, string method)
    {
        string Source = $$"""
            #nullable enable
            namespace App;

            using System;
            using System.Collections.Generic;

            public class Log
            {
                public static List<int> Items { get; set; } = new();
            }

            public class DerivedLog : Log;

            public class User
            {
                /// <postcondition condition="{{condition}}"/>
                public {{method}}
            }
            """;

        Compilation Compilation = Sample.CreateNetCompilation(Source);
        INamedTypeSymbol User = Compilation.GetTypeByMetadataName("App.User") ?? throw new AssertionException("No type App.User.");

        Assert.That(Compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error), Is.Empty);

        return new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate([Compilation], [User]);
    }
}
