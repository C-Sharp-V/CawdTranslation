namespace CSharpV.Cawd.Framework.Test;

using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// These tests translate methods with IEnumerable<T> parameters, translated as sequences, and verify them with Dafny.
[TestFixture]
[Category("Collections")]
internal class SequenceParameterEndToEndTest
{
    [Test]
    public void TestSequenceParameters()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;
            using System.Collections.Generic;
            using System.Collections.Immutable;
            using System.Linq;

            public static class Sequences
            {
                // The case of DataModelExtensions: a check of duplicates over a projection.
                /// <nothrow/>
                public static bool HasNoDuplicates(IEnumerable<string> keys)
                {
                    HashSet<string> KeySet = new();

                    foreach (string Key in keys)
                        if (!KeySet.Add(Key))
                            return false;

                    return true;
                }

                /// <nothrow/>
                public static bool AllPositive(IEnumerable<int> values) => values.All(p => p > 0);

                /// <nothrow/>
                public static int Total(IEnumerable<int> values) => values.Count();

                // A sequence parameter is the argument of another one, and the source of a condition.
                /// <precondition condition="values.Any()" cref="System.ArgumentException"/>
                /// <nothrow/>
                public static int First(IEnumerable<int> values) => Total(values) > 0 ? values.First() : 0;

                // Dafny proves the bound on the length of the arguments, and the precondition of First, from the elements of the collection.
                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Check()
                {
                    ImmutableArray<int> Items = [1, 2, 3];

                    return Total(Items) == 3 && First(Items) == 1;
                }

                /// <nothrow/>
                public static bool Chains()
                {
                    ImmutableArray<int> Items = [1, 2, 3];

                    return AllPositive(Items.Select(p => p > 0 ? p : 1)) && Total(Items.Where(p => p > 1).Reverse()) == 2;
                }

                // Enumerating the default value of an immutable array throws in C#, which is the precondition of its Elements function.
                /// <precondition condition="!pairs.IsDefault" cref="System.ArgumentException"/>
                /// <nothrow/>
                public static bool Names(ImmutableArray<(string Name, int Size)> pairs)
                    => HasNoDuplicates(pairs.Select(p => p.Name));
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];
        CSharpCompilation Compilation = EndToEnd.CreateNetCompilation("Sequences", Trees);
        Diagnostic[] ErrorList = [.. Compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error)];

        Assert.That(ErrorList, Is.Empty, "The program compiles.");

        TranslationResult Result = EndToEnd.Translate(Compilation, Trees);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), $"{Result.UnsupportedFeature.Message} {Result.UnsupportedFeature.Location.GetLineSpan()}");

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }
}
