namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// These tests translate LINQ calls whose lambdas read mutable state or have effects to loops, and verify them with Dafny.
[TestFixture]
[Category("Collections")]
internal class LinqEffectsEndToEndTest
{
    [Test]
    public void TestQueriesWithCalls()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;
            using System.Collections.Generic;
            using System.Linq;

            public class Filter
            {
                private static readonly string[] PrefixList = ["M:", "P:"];

                public int Calls;

                /// <nothrow/>
                /// <postcondition condition="result &gt;= 0"/>
                public int Weight(string text)
                {
                    if (Calls >= 0 && Calls < 1000)
                        Calls = Calls + 1;

                    return text.Length;
                }

                /// <nothrow/>
                public static bool Matches(string cref, string prefix)
                    => cref.Length >= prefix.Length;

                // The shape of the scanned case of AdptCore: a predicate that calls a method, in Any on a static array.
                /// <nothrow/>
                public static bool IsOtherPrefix(string cref, string prefix)
                    => PrefixList.Any(p => p != prefix && Matches(cref, p));

                // The scanned case of CawdScan: a predicate that calls a method of the class, spread into a list.
                /// <nothrow/>
                public List<string> Heavy(List<string> names)
                    => [.. names.Where(p => Weight(p) > 3)];

                /// <nothrow/>
                public bool AllLight(List<string> names)
                    => names.All(p => Weight(p) < 10);

                /// <nothrow/>
                public int CountHeavy(List<string> names)
                    => names.Count(p => Weight(p) > 3);

                /// <nothrow/>
                public string? FirstHeavy(List<string> names)
                    => names.Where(p => Weight(p) > 3).FirstOrDefault();

                /// <nothrow/>
                public int[] Weights(string[] names)
                    => names.Select(p => Weight(p)).ToArray();

                /// <nothrow/>
                public bool HasWeight(List<string> names, int weight)
                    => names.Select(p => Weight(p)).Contains(weight);
            }
            """;

        AssertVerifies(Source, "Filter");
    }

    [Test]
    public void TestThrowingLambda()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;
            using System.Collections.Generic;
            using System.Linq;

            public class Checker
            {
                public bool Check(string text)
                {
                    if (text.Length == 0)
                        throw new InvalidOperationException();

                    return text.Length > 2;
                }

                // The exception of a lambda leaves the loop to the catch clause, as C# throws it while enumerating.
                /// <nothrow/>
                public bool AnyLong(List<string> names)
                {
                    try
                    {
                        return names.Any(p => Check(p));
                    }
                    catch (Exception)
                    {
                        return false;
                    }
                }
            }
            """;

        AssertVerifies(Source, "Checker");
    }

    [Test]
    public void TestStateUnknownAfterQuery()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System.Collections.Generic;
            using System.Linq;

            public class Counter
            {
                public int Calls;

                /// <nothrow/>
                public bool Touch(string text)
                {
                    Calls = 1;
                    return text.Length > 0;
                }

                // The lambda calls Touch, which changes Calls: Calls is unknown after the query.
                /// <nothrow/>
                /// <postcondition condition="result == 0"/>
                public int Run(List<string> names)
                {
                    Calls = 0;
                    bool Found = names.Any(p => Touch(p));
                    return Calls;
                }
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];
        TranslationResult Result = EndToEnd.Translate(EndToEnd.CreateNetCompilation("Counter", Trees), Trees);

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
