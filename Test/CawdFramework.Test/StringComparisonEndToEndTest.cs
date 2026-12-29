namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// These tests translate the members of System.String that take a StringComparison, and verify them with Dafny.
[TestFixture]
[Category("Features")]
internal class StringComparisonEndToEndTest
{
    // An occurrence is entirely inside the string, and not before the start index.
    [TestCase("int n = text.IndexOf('='); return n < 0 ? text : text.Substring(n + 1);")]
    [TestCase("int n = text.IndexOf('=', System.StringComparison.Ordinal); return n < 0 ? text : text.Substring(n + 1);")]
    [TestCase("int n = text.IndexOf(\"=>\", System.StringComparison.Ordinal); return n < 0 ? text : text.Substring(n + 2);")]
    [TestCase("if (text.Length < 3) return text; int n = text.IndexOf(\"=>\", 3, System.StringComparison.Ordinal); return n < 0 ? text : text.Substring(3, n - 3) + text.Substring(n + 2);")]
    [TestCase("int n = text.LastIndexOf(\"=>\", System.StringComparison.Ordinal); return n < 0 ? text : text.Substring(n + 2);")]
    public void TestPositionInside(string body)
        => Assert.That(VerifyPosition(body, out string Output), Is.Zero, Output);

    // A linguistic comparison can find fewer characters than those of the value, so nothing is known of the end of the occurrence.
    [Test]
    public void TestLinguisticPosition()
        => Assert.That(VerifyPosition("int n = text.IndexOf(\"=>\", System.StringComparison.CurrentCulture); return n < 0 ? text : text.Substring(n + 2);", out _), Is.Not.Zero);

    private static int VerifyPosition(string body, out string output)
    {
        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText($"namespace Sample {{ public static class Texts {{ public static string Cut(string text) {{ {body} }} }} }}")];
        TranslationResult Result = EndToEnd.Translate(EndToEnd.CreateNetCompilation("Sample.Texts", Trees), Trees);

        Assert.That(Result.UnsupportedFeatures.Select(p => p.Message), Is.Empty);

        return EndToEnd.Verify(Result, out output);
    }

    [Test]
    public void TestOrdinalMembers()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;
            using System.Linq;

            public static class Crefs
            {
                private static readonly string[] MemberPrefixList = ["M:", "P:", "T:", "F:", "E:"];

                // The case of AdptCore: StartsWith with a StringComparison in a LINQ predicate.
                /// <nothrow/>
                public static bool IsOtherMemberCref(string cref, string memberPrefix)
                    => MemberPrefixList.Any(p => p != memberPrefix && cref.StartsWith(p, StringComparison.Ordinal));

                // The ordinal members are specified, so their results can be proved.
                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Prefix() => "M:Sample.Run".StartsWith("M:", StringComparison.Ordinal);

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool NotPrefix() => !"M:Sample.Run".StartsWith("P:", StringComparison.Ordinal);

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Suffix() => "M:Sample.Run".EndsWith("Run", StringComparison.Ordinal);

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Inside() => "M:Sample.Run".Contains("Sample", StringComparison.Ordinal);

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Characters() => "M:Sample.Run".StartsWith('M') && "M:Sample.Run".EndsWith('n') && "M:Sample.Run".Contains(':');

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Position() => "M:Sample.Run".IndexOf(':') == 1;

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Same() => "M:Sample.Run".Equals("M:Sample.Run", StringComparison.Ordinal) && string.Equals("M:Sample.Run", "M:Sample.Run", StringComparison.OrdinalIgnoreCase);

                // An ordinal match is a match ignoring the case.
                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool IgnoreCase(string text)
                    => !text.StartsWith("x", StringComparison.Ordinal) || text.StartsWith("x", StringComparison.OrdinalIgnoreCase);

                /// <nothrow/>
                public static int Find(string text)
                    => text.IndexOf("a", StringComparison.Ordinal) >= 0 ? text.LastIndexOf("a", StringComparison.CurrentCulture) : -1;
            }
            """;

        AssertVerifies(Source, "Crefs");
    }

    [Test]
    public void TestIndexOfCharAndReplace()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;

            public static class Patterns
            {
                /// <nothrow/>
                /// <postcondition condition="result.Length &gt; 0"/>
                public static string Placeholder(int index) => index == 0 ? "{0}" : "{1}";

                // The cases of AdptCore: IndexOf with a character and a StringComparison, and Replace with a StringComparison.
                /// <nothrow/>
                public static int NameLength(string signature)
                    => signature.IndexOf('(', StringComparison.Ordinal);

                /// <nothrow/>
                public static string Expand(string pattern, string name)
                    => pattern.Replace(Placeholder(0), name, StringComparison.Ordinal);

                // The ordinal members are specified on the characters.
                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Position() => "M(x)".IndexOf('(', StringComparison.Ordinal) == 1;

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Replaced() => "a-b".Replace("-", "+", StringComparison.Ordinal) == "a+b";

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Removed() => "a-b".Replace("-", null) == "ab";

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Characters() => "a-b".Replace('-', '+') == "a+b";
            }
            """;

        AssertVerifies(Source, "Patterns");
    }

    [Test]
    public void TestContainsChar()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;

            public static class Names
            {
                // The case of AdptCore: Contains with a character and a StringComparison.
                /// <nothrow/>
                public static bool IsSimple(string name)
                    => !name.Contains('#', StringComparison.Ordinal);

                // The ordinal member is specified on the characters.
                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Inside() => "T:A#1".Contains('#', StringComparison.Ordinal);

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool NotInside() => !"T:A".Contains('#', StringComparison.Ordinal);

                // An ordinal match is a match ignoring the case.
                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool IgnoreCase(string text)
                    => !text.Contains('x', StringComparison.Ordinal) || text.Contains('x', StringComparison.OrdinalIgnoreCase);

                /// <nothrow/>
                public static bool Culture(string text)
                    => text.Contains('x', StringComparison.InvariantCulture);
            }
            """;

        AssertVerifies(Source, "Names");
    }

    [Test]
    public void TestCultureNotSpecified()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;

            public static class Culture
            {
                // A culture-sensitive comparison is not specified: StartsWith may be false.
                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Run(string text)
                    => (text + "a").StartsWith(text, StringComparison.CurrentCulture);
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];
        TranslationResult Result = EndToEnd.Translate(EndToEnd.CreateNetCompilation("Culture", Trees), Trees);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), $"{Result.UnsupportedFeature.Message} {Result.UnsupportedFeature.Location.GetLineSpan()}");

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.Not.Zero);
        Assert.That(Output, Does.Contain("a postcondition could not be proved"));
    }

    private static void AssertVerifies(string source, string assemblyName)
    {
        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(source)];
        CSharpCompilation Compilation = EndToEnd.CreateNetCompilation(assemblyName, Trees);
        Diagnostic[] ErrorList = [.. Compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error)];

        Assert.That(ErrorList, Is.Empty, "The program compiles.");

        TranslationResult Result = EndToEnd.Translate(Compilation, Trees);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), $"{Result.UnsupportedFeature.Message} {Result.UnsupportedFeature.Location.GetLineSpan()}");

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }
}
