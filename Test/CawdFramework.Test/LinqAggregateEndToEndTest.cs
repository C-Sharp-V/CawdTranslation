namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// These tests translate the LINQ queries Sum and MaxBy, with and without lambdas that read mutable state or have effects, and verify them with Dafny.
[TestFixture]
[Category("Collections")]
internal class LinqAggregateEndToEndTest
{
    [Test]
    public void TestPureAggregates()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;
            using System.Collections.Generic;
            using System.Collections.Immutable;
            using System.Linq;

            public static class Totals
            {
                // The results are specified on the elements.
                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Total()
                {
                    ImmutableArray<int> Values = [1, 2, 3];
                    return Values.Sum() == 6 && Values.Sum(p => p < 100 && p > -100 ? p * 2 : 0) == 12;
                }

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool LongTotal()
                {
                    ImmutableArray<long> Values = [5, -2];
                    return Values.Sum() == 3;
                }

                // The first element with the largest key.
                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Longest()
                {
                    ImmutableArray<string> Names = ["a", "abc", "xyz", "ab"];
                    string? Found = Names.MaxBy(p => p.Length);
                    return Found is not null && Found.Length == 3 && Found[0] == 'a';
                }

                // MaxBy returns null for an empty source of a reference type.
                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool NoneFound()
                {
                    string[] Names = [];
                    return Names.MaxBy(p => p.Length) is null;
                }

                // The largest key is the largest of all the keys.
                /// <nothrow/>
                /// <precondition condition="values.Length &gt; 0" cref="System.InvalidOperationException"/>
                /// <postcondition condition="result &gt;= values[0]"/>
                public static int Largest(int[] values)
                    => values.MaxBy(p => p);
            }
            """;

        AssertVerifies(Source, "Totals");
    }

    [Test]
    public void TestAggregatesWithCalls()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;
            using System.Collections.Generic;
            using System.Linq;

            public class Table
            {
                /// <nothrow/>
                public static bool IsTypeOf(string typeFullName, string memberFullName)
                    => memberFullName.Length > typeFullName.Length &&
                       memberFullName[typeFullName.Length] == '.' &&
                       memberFullName.StartsWith(typeFullName, StringComparison.Ordinal);

                // The case of AdptCore: MaxBy on a chain whose predicate calls a method, on the keys of a dictionary.
                /// <nothrow/>
                public static string FindType(Dictionary<string, int> typeTable, string memberFullName)
                    => typeTable.Keys.Where(p => IsTypeOf(p, memberFullName)).MaxBy(p => p.Length) ?? string.Empty;

            }
            """;

        AssertVerifies(Source, "Table");
    }

    [Test]
    public void TestAggregate()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;
            using System.Collections.Generic;
            using System.Collections.Immutable;
            using System.Linq;

            [Flags]
            public enum Accessors
            {
                None = 0,
                Getter = 1,
                Setter = 2,
            }

            public class Folds
            {
                public int Calls;

                // The case of AdptCore: the union of flags.
                /// <nothrow/>
                public static Accessors Union(List<Accessors> accessorsList)
                    => accessorsList.Aggregate(Accessors.None, (p, q) => p | q);

                // The fold is specified on the elements.
                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Literals()
                {
                    ImmutableArray<int> Values = [1, 2, 3];
                    return Values.Aggregate(10, (p, q) => p > -100 && p < 100 && q > -100 && q < 100 ? p + q : 0) == 16 &&
                           Values.Aggregate((p, q) => p > -100 && p < 100 && q > -100 && q < 100 ? p * q : 0) == 6 &&
                           Values.Aggregate(0, (p, q) => p > -100 && p < 100 && q > -100 && q < 100 ? p + q : 0, p => p > 0) == true;
                }

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool BothFlags()
                {
                    ImmutableArray<Accessors> Values = [Accessors.Getter, Accessors.Setter];
                    return Values.Aggregate(Accessors.None, (p, q) => p | q) == (Accessors.Getter | Accessors.Setter);
                }

                /// <nothrow/>
                public int Touch(int value)
                {
                    if (Calls >= 0 && Calls < 1000)
                        Calls = Calls + 1;

                    return value;
                }

                // A function that calls a method is applied in a loop.
                /// <nothrow/>
                public int Last(List<int> values)
                    => values.Aggregate(0, (p, q) => Touch(q));
            }
            """;

        AssertVerifies(Source, "Folds");
    }

    [Test]
    public void TestSumNotBounded()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System.Collections.Generic;
            using System.Linq;

            public static class Patterns
            {
                // The case of AdptCore: nothing bounds the values of the dictionary, so the sum can overflow.
                /// <nothrow/>
                public static int Total(Dictionary<string, int> patternTable)
                    => patternTable.Values.Sum();

                // A selector that reads mutable state: nothing is known of the values after the loop, as for the other stateful queries.
                /// <nothrow/>
                public static int Weight(List<List<int>> lists)
                    => lists.Sum(p => p.Count);
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];
        TranslationResult Result = EndToEnd.Translate(EndToEnd.CreateNetCompilation("Patterns", Trees), Trees);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), $"{Result.UnsupportedFeature.Message} {Result.UnsupportedFeature.Location.GetLineSpan()}");

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.Not.Zero);
        Assert.That(Output, Does.Contain("function precondition could not be proved"));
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
