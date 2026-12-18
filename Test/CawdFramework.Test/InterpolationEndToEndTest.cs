namespace CSharpV.Cawd.Framework.Test;

using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// These tests translate interpolated strings with holes of type char and of integer types, and verify them with Dafny.
[TestFixture]
[Category("Features")]
internal class InterpolationEndToEndTest
{
    [Test]
    public void TestCharacterAndIntegerHoles()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            public static class Names
            {
                private const char Backtick = '`';
                private const string DoubleBacktick = "``";
                private const char Separator = '.';

                // The cases of DataModelExtensions: a char constant and an int.
                /// <nothrow/>
                public static string TypeParameter(int typeParameterIndex)
                    => $"{Backtick}{typeParameterIndex}";

                /// <nothrow/>
                public static string MethodTypeParameter(int typeParameterIndex)
                    => $"{DoubleBacktick}{typeParameterIndex}";

                /// <nothrow/>
                public static string Member(string typeName, string name)
                    => $"{typeName}{Separator}{name}";

                // The text of a char and of a non-negative integer is known, whatever the culture.
                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Literals()
                    => $"{Backtick}{2}" == "`2" && $"{DoubleBacktick}{10}" == "``10" && $"a{Separator}b" == "a.b" && $"{0}" == "0";

                // For a negative integer, only the digits are known.
                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Negative()
                    => $"{-5}".EndsWith('5') && $"{(long)7}" == "7" && $"{(byte)255}" == "255";
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];
        CSharpCompilation Compilation = EndToEnd.CreateNetCompilation("Names", Trees);
        Diagnostic[] ErrorList = [.. Compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error)];

        Assert.That(ErrorList, Is.Empty, "The program compiles.");

        TranslationResult Result = EndToEnd.Translate(Compilation, Trees);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), $"{Result.UnsupportedFeature.Message} {Result.UnsupportedFeature.Location.GetLineSpan()}");

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }
}
