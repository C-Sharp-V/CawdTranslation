namespace CSharpV.Cawd.Framework.Test;

using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// These tests verify with Dafny programs that rely on the values of static readonly fields.
[TestFixture]
[Category("Features")]
internal class StaticInitializationEndToEndTest
{
    [Test]
    public void TestKnownValues()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;
            using System.Collections.Immutable;

            public enum Mode { None, Fast }

            public static class Constants
            {
                public const int BusyInterval = 2;
                public static readonly int Scale = 3;
            }

            public static class Settings
            {
                public static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(1);
                public static readonly TimeSpan Total = Poll + TimeSpan.FromSeconds(2);
                public static readonly TimeSpan Busy = TimeSpan.FromSeconds(Constants.BusyInterval);
                public static readonly int Count = 5;
                public static readonly long Large = 5;
                public static readonly int? Optional = 5;
                public static readonly int? Missing = null;
                public static readonly string Name = "abc";
                public static readonly string? NoName = null;
                public static readonly char Letter = 'a';
                public static readonly bool IsOn = true;
                public static readonly double Ratio = 1;
                public static readonly Mode Mode = Mode.Fast;
                public static readonly int Scaled = Twice(Count) * Constants.Scale;
                public static readonly ImmutableArray<int> Items = [1, 2];
                public static int Limit { get; } = 7;

                /// <nothrow/>
                /// <precondition condition="x &gt;= 0 &amp;&amp; x &lt;= 100" cref="System.ArgumentOutOfRangeException"/>
                public static int Twice(int x) => x + x;

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool AreDurationsKnown()
                    => Poll > TimeSpan.Zero && Poll.Ticks == 10000 && Total == TimeSpan.FromMilliseconds(2001);

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool AreNumbersKnown()
                    => Count == 5 && Large == 5 && Optional == 5 && Missing is null && Scaled == 30 && Limit == 7 && Letter == 'a' && IsOn && Mode == Mode.Fast;

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool AreReferencesKnown()
                    => Name.Length == 3 && NoName is null && Items.Length == 2;
            }
            """;

        int ExitCode = Verify(Source, "SampleKnownStatic", out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }

    [Test]
    public void TestNullableInitializers()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            public class Options
            {
                private static int? Shared = 5;
                private int? Size = 5;
                private int? NoSize = null;
                public int? Given { get; init; } = null;

                /// <nothrow/>
                public bool IsInitial() => Size == 5 && NoSize is null;

                /// <nothrow/>
                public static int? GetShared() => Shared;

                /// <nothrow/>
                public static Options Make() => new Options() { Given = 3 };
            }
            """;

        int ExitCode = Verify(Source, "SampleNullable", out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }

    // Each of these programs is false in C#, or not decided by it, and must not be proved.
    [TestCase("public static readonly int Early = Read(); public static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(1); static int Read() => Poll > TimeSpan.Zero ? 1 : 0;", "Early == 1", TestName = "A field read before it is set.")]
    [TestCase("public static readonly int Early = Late; public static readonly int Late = 5;", "Early == 5", TestName = "A later field.")]
    [TestCase("public static readonly int Early = Late; public static readonly int Late = 5;", "Late == 6", TestName = "Another value.")]
    [TestCase("public static readonly TimeSpan Poll = TimeSpan.FromDays(int.MaxValue);", "true", TestName = "A value out of range.")]
    public void TestNotProved(string members, string condition)
    {
        string Source = $$"""
            #nullable enable
            namespace Sample;

            using System;

            public static class Settings
            {
                {{members}}

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Run() => {{condition}};
            }
            """;

        int ExitCode = Verify(Source, "SampleUnknownStatic", out string Output);

        Assert.That(ExitCode, Is.EqualTo(4), Output);
    }

    private static int Verify(string source, string assemblyName, out string output)
    {
        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(source)];
        CSharpCompilation Compilation = EndToEnd.CreateNetCompilation(assemblyName, Trees);
        Diagnostic[] ErrorList = [.. Compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error)];

        Assert.That(ErrorList, Is.Empty, "The program compiles.");

        TranslationResult Result = EndToEnd.Translate(Compilation, Trees);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), $"{Result.UnsupportedFeature.Message} {Result.UnsupportedFeature.Location.GetLineSpan()}");

        return EndToEnd.Verify(Result, out output);
    }
}
