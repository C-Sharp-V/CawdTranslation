namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// These tests translate conditions that use the contract helpers, the members of the class Proof.
[TestFixture]
internal class ProofTest
{
    private const string Parameters = "int[] a, ReadOnlySpan<int> s, Span<int> w, string t";

    private static readonly string ArrayName = Names.Get(IdentifierKind.Parameter, "M:App.User.Use(System.Int32[],System.ReadOnlySpan{System.Int32},System.Span{System.Int32},System.String)/a");
    private static readonly string SpanName = Names.Get(IdentifierKind.Parameter, "M:App.User.Use(System.Int32[],System.ReadOnlySpan{System.Int32},System.Span{System.Int32},System.String)/s");
    private static readonly string TextName = Names.Get(IdentifierKind.Parameter, "M:App.User.Use(System.Int32[],System.ReadOnlySpan{System.Int32},System.Span{System.Int32},System.String)/t");

    [TestCase("s.Content.Count == 2", "((|$s.Elements()| as int32) == 2)")]
    [TestCase("a.Content.Count == 2", "((|$a[..]| as int32) == 2)")]
    [TestCase("s.Content[0] == 2", "($s.Elements()[0] == 2)")]
    [TestCase("Proof.ForAll(0, a.Length, i => a[i] &gt; 0)", "(forall i_1: int32 {:nowarn} | 0 <= i_1 < ArrayLength($a) :: ($a[i_1] > 0))")]
    [TestCase("Proof.Exists(1, 5, i => { return a[i] == i; })", "(exists i_1: int32 {:nowarn} | 1 <= i_1 < 5 :: ($a[i_1] == i_1))")]
    [TestCase("Proof.ForAllPairs(a, (x, y) => x &lt; y)", "(forall i_1: int, i_2: int {:nowarn} | 0 <= i_1 < i_2 < $a.Length :: ($a[i_1] < $a[i_2]))")]
    [TestCase("Proof.ForAllPairs(s.Content.Skip(1), (x, y) => x != y)", "(forall i_1: int, i_2: int {:nowarn} | LinqClamp(1, |$s.Elements()|) <= i_1 < i_2 < |$s.Elements()| :: ($s.Elements()[i_1] != $s.Elements()[i_2]))")]
    [TestCase("s.Content is var c &amp;&amp; Proof.ForAll(0, c.Count, i => c[i] &gt; 0)", "(true && (forall i_1: int32 {:nowarn} | 0 <= i_1 < (|$s.Elements()| as int32) :: ($s.Elements()[i_1] > 0)))")]
    [TestCase("Proof.Split(t, '.').Count == 2", "((|SplitText($t, 46)| as int32) == 2)")]
    [TestCase("Proof.HasSameElements(a, s.Content)", "HasSameElements($a[..], $s.Elements())")]
    [TestCase("Proof.Fits(a.Length + 1)", "(-0x8000_0000 <= ((ArrayLength($a) as int) + 1) < 0x8000_0000)")]
    [TestCase("Proof.Fits((byte)(-a.Length % 3))", "(0 <= CsMod((-(ArrayLength($a) as int)), 3) < 0x100)")]
    [TestCase("Proof.Fits((long)a.Length / 2)", "(-0x8000_0000_0000_0000 <= CsDiv((ArrayLength($a) as int), 2) < 0x8000_0000_0000_0000)")]
    [TestCase("Proof.Fits(a.Sum() * 2)", "(-0x8000_0000 <= (LinqTotalInt32($a[..]) * 2) < 0x8000_0000)")]
    [TestCase("Proof.Fits(+a.Length + unchecked(a.Length + 1))", "(-0x8000_0000 <= (((ArrayLength($a) as int)) + ((ArrayLength($a) + 1) as int)) < 0x8000_0000)")]
    [TestCase("Proof.Fits(a.Length * 1.5m)", "(-79228162514264337593543950335.0 <= RealProduct((DecimalOfInteger(ArrayLength($a) as int) as real), (LiteralDecimal(1.5, 1) as real)) <= 79228162514264337593543950335.0)")]
    [TestCase("Proof.Fits(1.5m / a.Length)", "RealQuotient(")]
    [TestCase("Proof.Fits((decimal)(a.Length + 1) + 1.5m)", "((ArrayLength($a) as int) + 1) as real)")]
    [TestCase("Proof.Fits((decimal)a.Length - 1.5m)", " - ")]
    [TestCase("Proof.Fits(a.Sum(x => x * 2))", "LinqTotalInt32(LinqSelect($a[..], ")]
    [TestCase("Proof.ForAll(0, 2, Checks.IsPositive)", ")(i_1))")]
    [TestCase("Proof.ForAllPairs(a, Checks.IsOrdered)", ")($a[i_1], $a[i_2]))")]
    [TestCase("Proof.IsSafeCall(new System.Text.RegularExpressions.Regex(&quot;a+&quot;))", "requires true")]
    [TestCase("Proof.IsSafeCall(new System.Text.RegularExpressions.Regex(&quot;(&quot;))", "requires false")]
    public void TestCondition(string condition, string expected)
    {
        const string Declaration = "public static class Checks { public static bool IsPositive(int i) => i > 0; public static bool IsOrdered(int x, int y) => x < y; }";

        TranslationResult Result = Translate(condition, declaration: Declaration);

        Assert.That(Result.UnsupportedFeatures.Select(p => p.Message), Is.Empty);
        Assert.That(Result.DafnyFiles.Select(p => p.Content), Has.Some.Contains(expected.Replace("$a", ArrayName, StringComparison.Ordinal).Replace("$s", SpanName, StringComparison.Ordinal).Replace("$t", TextName, StringComparison.Ordinal)));
    }

    [TestCase("s.Content.All(x => x &gt; 0)")]
    [TestCase("w.Content.Any(x => x &gt; 0)")]
    [TestCase("a.Content.Contains(1)")]
    [TestCase("s.Content.SequenceEqual(a.Content)")]
    [TestCase("t.Content.All(x => x != 'a')")]
    [TestCase("Proof.Succeeds((int.TryParse(t, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out _)))")]
    [TestCase("Proof.ForAllPairs(a.Content, (x, y) => Proof.Exists(0, a.Length, i => a[i] == x + y))")]
    public void TestSupported(string condition)
        => Assert.That(Translate(condition).UnsupportedFeatures.Select(p => p.Message), Is.Empty);

    [TestCase(LanguageVersion.CSharp7_3)]
    [TestCase(LanguageVersion.CSharp8)]
    [TestCase(LanguageVersion.CSharp9)]
    [TestCase(LanguageVersion.CSharp10)]
    [TestCase(LanguageVersion.CSharp11)]
    [TestCase(LanguageVersion.CSharp12)]
    [TestCase(LanguageVersion.CSharp13)]
    [TestCase(LanguageVersion.CSharp14)]
    public void TestLanguageVersion(LanguageVersion version)
        => Assert.That(Translate("s.Content.All(x => x &gt; 0) &amp;&amp; Proof.ForAll(0, a.Length, i => a[i] &gt; 0)", version).UnsupportedFeatures.Select(p => p.Message), Is.Empty);

    // An error of the same kind that is not about a helper, or another error, makes the condition invalid.
    [TestCase("s.Content.Count == 1 &amp;&amp; a is [1, ..]", LanguageVersion.CSharp10)]
    [TestCase("Proof.IsNew(1)", LanguageVersion.CSharp14)]
    [TestCase("Proof.Unknown(a)", LanguageVersion.CSharp14)]
    [TestCase("int.TryParse(t, out _) &amp;&amp; s.Content.Count == 1", LanguageVersion.CSharp14)]
    [TestCase("Proof.Succeeds(int.TryParse(t, out int n))", LanguageVersion.CSharp14)]
    public void TestInvalid(string condition, LanguageVersion version)
        => Assert.That(Translate(condition, version).UnsupportedFeature.Message, Is.EqualTo($"CAWD6001: The condition {condition.Replace("&amp;", "&", StringComparison.Ordinal)} of the precondition tag of {MemberName} is not valid."));

    [TestCase("Proof.IsNew(a)", "CAWD6017: The contract helper IsNew is supported only in the postconditions of a method that is neither a constructor nor asynchronous.")]
    [TestCase("s.Content != null", "CAWD6017: The sequence s.Content is used other than as the source of a LINQ call, the argument of a contract helper or of a sequence parameter, or for its count and its elements.")]
    [TestCase("a.Content == s.Content", "CAWD6017: The sequence a.Content is used other than as the source of a LINQ call, the argument of a contract helper or of a sequence parameter, or for its count and its elements.")]
    [TestCase("Proof.HasSameElements(new object[0], t.Content.Select(x => t))", "CAWD6002: The condition Proof.HasSameElements(new object[0], t.Content.Select(x => t)) of App.User.Use(int[], System.ReadOnlySpan<int>, System.Span<int>, string) contains a call, a creation or a pattern variable.")]
    [TestCase("Proof.Fits(1.5 * a.Length)", "CAWD6017: The type double of the calculation 1.5 * a.Length is not supported by the contract helper Fits.")]
    [TestCase("Proof.Fits(a.Length &amp; 1)", "CAWD6017: The argument a.Length & 1 of the contract helper Fits is not a calculation: an arithmetic operator, a cast between integer types or a sum.")]
    [TestCase("Proof.Fits(~a.Length)", "CAWD6017: The argument ~a.Length of the contract helper Fits is not a calculation: an arithmetic operator, a cast between integer types or a sum.")]
    [TestCase("Proof.Fits(a.Max())", "CAWD6017: The argument a.Max() of the contract helper Fits is not a calculation: an arithmetic operator, a cast between integer types or a sum.")]
    [TestCase("Proof.Fits((decimal)a.Length)", "CAWD6017: The argument (decimal)a.Length of the contract helper Fits is not a calculation: an arithmetic operator, a cast between integer types or a sum.")]
    [TestCase("Proof.Fits((int)1.5m)", "CAWD6017: The argument (int)1.5m of the contract helper Fits is not a calculation: an arithmetic operator, a cast between integer types or a sum.")]
    [TestCase("Proof.Fits(a[0])", "CAWD6017: The argument a[0] of the contract helper Fits is not a calculation: an arithmetic operator, a cast between integer types or a sum.")]
    [TestCase("a.Content.All(x => a[0] == x)", "CAWD5021: The lambda x => a[0] == x contains a[0], which reads mutable state, has an effect, or is not supported in a lambda.")]
    [TestCase("a.Content.All(x => Proof.ForAll(0, 2, i => a[i] == x))", "CAWD5021: The lambda x => Proof.ForAll(0, 2, i => a[i] == x) contains a[i], which reads mutable state, has an effect, or is not supported in a lambda.")]
    [TestCase("Proof.ForAll(0, 2, i => { int j = i; return a[j] == 0; })", "CAWD5021: The body of the lambda i => { int j = i; return a[j] == 0; } is not an expression or a block with only a return statement.")]
    public void TestUnsupported(string condition, string expected)
        => Assert.That(Translate(condition).UnsupportedFeature.Message, Is.EqualTo(expected));

    // The members of the user's code win over the helpers.
    [Test]
    public void TestOwnMembers()
    {
        const string Declaration = "public static class Proof { public static bool IsNew(int[] x) => x.Length == 0; }";

        Assert.That(Translate("Proof.IsNew(a)", declaration: Declaration).UnsupportedFeatures.Select(p => p.Message), Is.Empty);
    }

    // The helpers don't exist in normal code.
    [Test]
    public void TestNormalCode()
        => Assert.That(Sample.CreateNetCompilation("public static class User { public static bool Use(int[] a) => Proof.IsNew(a); }").GetDiagnostics().Select(p => p.Id), Does.Contain("CS0103"));

    private const string MemberName = "App.User.Use(int[], System.ReadOnlySpan<int>, System.Span<int>, string)";

    private static TranslationResult Translate(string condition, LanguageVersion version = LanguageVersion.CSharp14, string declaration = "")
    {
        Compilation Net = Sample.CreateNetCompilation(string.Empty);
        SyntaxTree Tree = CSharpSyntaxTree.ParseText($$"""
            namespace App
            {
                using System;
                using System.Linq;

                {{declaration}}

                public static class User
                {
                    /// <precondition condition="{{condition}}" cref="System.ArgumentException"/>
                    public static void Use({{Parameters}}) { }
                }
            }
            """, CSharpParseOptions.Default.WithLanguageVersion(version));
        Compilation Compilation = Net.RemoveAllSyntaxTrees().AddSyntaxTrees(Tree);
        INamedTypeSymbol User = Compilation.GetTypeByMetadataName("App.User") ?? throw new AssertionException("No type App.User.");

        return new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate([Compilation], [User]);
    }
}
