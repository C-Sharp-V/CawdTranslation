namespace CSharpV.Cawd.Framework.Test;

using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// These tests translate miscellaneous members of String, Char, List<T> and ImmutableArray<T>, and verify them with Dafny.
[TestFixture]
[Category("Features")]
internal class MiscellaneousEndToEndTest
{
    [Test]
    public void TestStringAndCharMembers()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            public static class Texts
            {
                // The cases of AdptCore: IndexOf with a start index, and a scan of digits.
                /// <nothrow/>
                /// <precondition condition="index &gt;= 0 &amp;&amp; index &lt; text.Length" cref="System.ArgumentOutOfRangeException"/>
                public static int NextBar(string text, int index)
                    => text[index] == '|' ? text.IndexOf('|', index + 1) : -1;

                /// <nothrow/>
                public static int SkipDigits(string text)
                {
                    int Result = 0;

                    while (Result < text.Length && char.IsAsciiDigit(text[Result]))
                        Result++;

                    return Result;
                }

                /// <nothrow/>
                public static string Content(string text)
                    => text.Trim();

                // The members are specified on the characters.
                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Literals()
                    => "|a|b".IndexOf('|', 1) == 2 && "|a|b".IndexOf('|', 3) == -1 && "  a b\t".Trim() == "a b" && "\n".Trim().Length == 0;

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Characters()
                    => char.IsAsciiDigit('7') && !char.IsAsciiDigit('x') && char.IsAsciiLetterOrDigit('Q') && !char.IsAsciiLetterOrDigit('_') &&
                       char.IsWhiteSpace(' ') && char.IsWhiteSpace('\u3000') && !char.IsWhiteSpace('a');
            }
            """;

        AssertVerifies(Source, "Texts");
    }

    [Test]
    public void TestCollectionMembers()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System.Collections.Generic;
            using System.Collections.Immutable;

            public static class Lists
            {
                // The cases of AdptCore: IndexOf and Remove on a list, SetItem on an immutable array.
                /// <nothrow/>
                public static string Find(List<string> names, string name)
                {
                    int Index = names.IndexOf(name);
                    return Index >= 0 ? names[Index] : string.Empty;
                }

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Removed(List<string> names, string name)
                {
                    int Count = names.Count;
                    bool IsRemoved = names.Remove(name);
                    return IsRemoved ? names.Count == Count - 1 : names.Count == Count;
                }

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Replaced()
                {
                    ImmutableArray<int> Values = [1, 2, 3];
                    ImmutableArray<int> Updated = Values.SetItem(1, 5);
                    return Updated.Length == 3 && Updated[1] == 5 && Updated[2] == 3 && Values[1] == 2;
                }
            }
            """;

        AssertVerifies(Source, "Lists");
    }

    [Test]
    public void TestDerivedCollectionsAndAdd()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;
            using System.Collections.Generic;
            using System.Collections.Immutable;
            using System.Linq;

            public sealed class TypeDictionary() : Dictionary<string, List<string>>(StringComparer.Ordinal)
            {
            }

            public sealed class NameList : List<string>
            {
            }

            public static class Tables
            {
                // The case of AdptCore: a foreach statement over a class derived from Dictionary, with a deconstruction.
                /// <nothrow/>
                public static int CountTypes(TypeDictionary table)
                {
                    int Count = 0;

                    foreach ((string NamespaceName, List<string> TypeNameList) in table)
                        if (Count < 1000 && NamespaceName.Length > 0)
                            Count++;

                    return Count;
                }

                // A class derived from a framework collection is also a source of LINQ calls and spread elements.
                /// <nothrow/>
                public static bool HasEmpty(NameList names)
                    => names.Any(p => p.Length == 0);

                /// <nothrow/>
                public static string[] Copy(NameList names)
                    => [.. names];

                // The case of AdptCore: Add on an immutable array.
                /// <nothrow/>
                public static ImmutableArray<string> Put(ImmutableArray<string> items, string item)
                    => items.IsDefault ? [item] : items.Add(item);

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Added()
                {
                    ImmutableArray<int> Values = [1, 2];
                    ImmutableArray<int> Updated = Values.Add(3);
                    return Updated.Length == 3 && Updated[2] == 3 && Values.Length == 2;
                }
            }
            """;

        AssertVerifies(Source, "Tables");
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
