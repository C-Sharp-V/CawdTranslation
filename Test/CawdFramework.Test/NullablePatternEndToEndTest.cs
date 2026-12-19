namespace CSharpV.Cawd.Framework.Test;

using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// These tests translate relational patterns on nullable value types, and verify them with Dafny.
[TestFixture]
[Category("Features")]
internal class NullablePatternEndToEndTest
{
    [Test]
    public void TestRelationalPatterns()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            public enum Color { Red, Green, Blue }

            public class Reading
            {
                public int? Level { get; init; }
            }

            public static class Patterns
            {
                // The arms of the switch expression match only a value that is not null.
                /// <nothrow/>
                /// <postcondition condition="n == null ? result == 0 : n.Value &gt; 10 ? result == 2 : n.Value &gt; 0 ? result == 1 : result == 0"/>
                public static int Grade(int? n)
                    => n switch { > 10 => 2, > 0 and <= 10 => 1, _ => 0 };

                /// <nothrow/>
                /// <postcondition condition="result == (r.Level != null &amp;&amp; r.Level.Value &gt; 10)"/>
                public static bool IsHigh(Reading r)
                    => r is { Level: > 10 };

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Others()
                {
                    char? Letter = 'b';
                    char? NoLetter = null;
                    Color? Shade = Color.Blue;
                    double? Half = 0.75;
                    int? Missing = null;

                    return Letter is >= 'a' and <= 'z' && NoLetter is not >= 'a' && Shade is > Color.Green && Half is > 0.5 &&
                           Missing is not (< 0 or > 0);
                }
            }
            """;

        AssertVerifies(Source, "Patterns");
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
