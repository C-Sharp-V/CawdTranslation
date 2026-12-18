namespace CSharpV.Cawd.Framework.Test;

using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// These tests check that a read hoisted because its statement contains a hoisted call is evaluated only under the condition of the operator that contains it,
// and verify the result with Dafny, which reports a null receiver or an index out of range otherwise.
[TestFixture]
[Category("Features")]
internal class HoistedReadEndToEndTest
{
    [Test]
    public void TestGuardedReads()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            public sealed class Node
            {
                public int Size { get; init; }
            }

            public static class Reads
            {
                // Make and Text have a body with several statements, so they are not pure methods, and their calls are hoisted.
                /// <nothrow/>
                public static int Make()
                {
                    int Value = 1;
                    return Value;
                }

                /// <nothrow/>
                public static string Text()
                {
                    string Value = "x";
                    return Value;
                }

                // The read of Size is evaluated only when the node is not null.
                /// <nothrow/>
                public static bool Conditional(Node? node)
                    => (node?.Size ?? 0) > Make();

                // The element is read only when the text is null.
                /// <nothrow/>
                /// <precondition condition="text != null || names.Length &gt; 0" cref="System.IndexOutOfRangeException"/>
                public static string Coalesce(string? text, string[] names)
                    => (text ?? names[0]) + Text();

                // The element is read only when the array is not empty.
                /// <nothrow/>
                public static bool Branch(string[] names)
                    => (names.Length > 0 ? names[0].Length : 0) > Make();

                // The element is read only when the left operand is true.
                /// <nothrow/>
                public static bool And(string[] names)
                    => names.Length > 0 && names[0].Length > 0 && Make() > 0;
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];
        CSharpCompilation Compilation = EndToEnd.CreateNetCompilation("Reads", Trees);
        Diagnostic[] ErrorList = [.. Compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error)];

        Assert.That(ErrorList, Is.Empty, "The program compiles.");

        TranslationResult Result = EndToEnd.Translate(Compilation, Trees);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), $"{Result.UnsupportedFeature.Message} {Result.UnsupportedFeature.Location.GetLineSpan()}");

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }
}
