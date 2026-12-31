namespace CSharpV.Cawd.Framework.Test;

using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// These tests translate the framework members that the scans of DataModelExtensions and AdptCore reported, and verify them with Dafny.
[TestFixture]
internal class ScanMembersEndToEndTest
{
    [Test]
    [Category("Features")]
    public void TestStringMembers()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;

            public static class Texts
            {
                // The cases of DataModelExtensions: Split, LastIndexOf, IndexOfAny and Join.
                /// <nothrow/>
                public static int CountParts(string text)
                {
                    string[] PartList = text.Split('.');
                    return PartList.Length;
                }

                /// <nothrow/>
                public static int SuffixStart(string text)
                    => text.LastIndexOf('[');

                /// <nothrow/>
                public static int ParametersIndex(string text)
                    => text.IndexOfAny(['(', ':']);

                /// <nothrow/>
                public static string Joined(string?[] parts)
                    => string.Join('.', parts);

                // The members are specified on the characters.
                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Positions()
                    => "a[b[c".LastIndexOf('[') == 3 && "abc".LastIndexOf('[') == -1;

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool AnyPositions()
                    => "a:b(c".IndexOfAny(['(', ':']) == 1 && "abc".IndexOfAny(['(', ':']) == -1;

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Splits()
                {
                    string[] PartList = "a,,b".Split(',');
                    string[] EntryList = " a , ,b".Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    string[] EmptyList = string.Empty.Split(',', StringSplitOptions.RemoveEmptyEntries);
                    return PartList.Length == 3 && PartList[1].Length == 0 && PartList[2] == "b" && EntryList.Length == 2 && EntryList[0] == "a" &&
                           EmptyList.Length == 0;
                }

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Joins()
                    => string.Join('.', new string?[] { "a", null, "b" }) == "a..b" && string.Join('.', new string?[0]).Length == 0;
            }
            """;

        AssertVerifies(Source, "Texts");
    }

    [Test]
    [Category("Features")]
    public void TestCharactersAndParsing()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System.Globalization;

            public static class Characters
            {
                // The case of DataModelExtensions: the categories of the characters of an identifier.
                /// <nothrow/>
                public static bool IsStartCharacter(char character)
                    => character == '_' ||
                       char.GetUnicodeCategory(character) is UnicodeCategory.UppercaseLetter
                                                          or UnicodeCategory.LowercaseLetter
                                                          or UnicodeCategory.OtherLetter;

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Categories()
                    => char.GetUnicodeCategory('A') == UnicodeCategory.UppercaseLetter && char.GetUnicodeCategory('z') == UnicodeCategory.LowercaseLetter &&
                       char.GetUnicodeCategory('_') == UnicodeCategory.ConnectorPunctuation && char.GetUnicodeCategory('7') == UnicodeCategory.DecimalDigitNumber &&
                       char.GetUnicodeCategory('(') == UnicodeCategory.OpenPunctuation && char.GetUnicodeCategory(' ') == UnicodeCategory.SpaceSeparator;

                // The case of DataModelExtensions: a number of digits only, parsed with NumberStyles.None.
                /// <nothrow/>
                public static bool TryParseNumber(string text, out int value)
                    => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);

                /// <nothrow/>
                public static bool TryParseSigned(string text, out int value)
                    => int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Numbers()
                    => int.TryParse("42", NumberStyles.None, CultureInfo.InvariantCulture, out int Value) && Value == 42 &&
                       int.TryParse("7\0", NumberStyles.None, CultureInfo.InvariantCulture, out int Padded) && Padded == 7 &&
                       !int.TryParse("-1", NumberStyles.None, CultureInfo.InvariantCulture, out int Negative) && Negative == 0 &&
                       !int.TryParse(string.Empty, NumberStyles.None, CultureInfo.InvariantCulture, out _) &&
                       !int.TryParse("4a", NumberStyles.None, CultureInfo.InvariantCulture, out _);
            }
            """;

        AssertVerifies(Source, "Characters");
    }

    [Test]
    [Category("Features")]
    public void TestCollectionMembers()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;
            using System.Collections.Generic;
            using System.Collections.Immutable;

            public static class Lists
            {
                // The cases of DataModelExtensions: FindIndex and TrueForAll with a lambda, IsEmpty, and a set with a comparer.
                /// <nothrow/>
                public static int TypeStartIndex(List<string> parts)
                    => parts.FindIndex(p => p.Contains('<', StringComparison.Ordinal));

                /// <nothrow/>
                public static bool AreAllNamed(List<string> parts)
                    => parts.TrueForAll(p => p.Length > 0);

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Empty()
                {
                    ImmutableArray<int> NoValue = [];
                    ImmutableArray<int> Values = [1];
                    return NoValue.IsEmpty && !Values.IsEmpty;
                }

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool HasNoDuplicate(string first, string second)
                {
                    HashSet<string> KeySet = new(StringComparer.Ordinal);
                    bool IsFirstAdded = KeySet.Add(first);
                    return IsFirstAdded;
                }
            }
            """;

        AssertVerifies(Source, "Lists");
    }

    [Test]
    [Category("Features")]
    public void TestSpanMembers()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;
            using System.Globalization;

            public static class Spans
            {
                // The cases of AdptCore: AsSpan with a start index and a length, StartsWith on spans, and TryParse of a span.
                /// <nothrow/>
                /// <precondition condition="start &gt;= 0 &amp;&amp; start &lt;= text.Length" cref="System.ArgumentOutOfRangeException"/>
                public static bool HasPrefix(string text, int start)
                    => text.AsSpan(start).StartsWith("T:", StringComparison.Ordinal);

                /// <nothrow/>
                public static bool TryParseArity(ReadOnlySpan<char> text, out int arity)
                {
                    arity = 0;

                    return text.Length > 0 && text[0] != '0' && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out arity);
                }

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Prefixes()
                    => "M:T:x".AsSpan(2).StartsWith("T:", StringComparison.Ordinal) && !"M:T:x".AsSpan(1).StartsWith("T:", StringComparison.Ordinal);

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Arity()
                    => int.TryParse("a12".AsSpan(1, 2), NumberStyles.None, CultureInfo.InvariantCulture, out int Value) && Value == 12;
            }
            """;

        AssertVerifies(Source, "Spans");
    }

    [Test]
    [Category("Features")]
    public void TestRevealedMembers()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;
            using System.Collections.Immutable;

            public static class Revealed
            {
                // The cases of DataModelExtensions: a string created from a character, Split with an array of separators and AddRange.
                /// <nothrow/>
                public static int IndexOfCharacter(string text, char value)
                    => text.IndexOf(new string(value, 1), StringComparison.Ordinal);

                /// <nothrow/>
                public static int CountParts(string text)
                {
                    string[] PartList = text.Split(new[] { ',', ';' });
                    return PartList.Length;
                }

                // The cases of AdptCore: IndexOf with a start index, CompareTo and RemoveAt.
                /// <nothrow/>
                /// <precondition condition="position &gt;= 0 &amp;&amp; position &lt;= text.Length" cref="System.ArgumentOutOfRangeException"/>
                public static int NextElement(string text, int position)
                    => text.IndexOf("<e", position, StringComparison.Ordinal);

                /// <nothrow/>
                public static int Compare(int x, int y)
                    => y.CompareTo(x);

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Strings()
                    => new string('a', 2) == "aa" && new string('b', 0).Length == 0 && "abab".IndexOf("b", 2, StringComparison.Ordinal) == 3 &&
                       "abab".IndexOf("b", 4, StringComparison.Ordinal) == -1;

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Splits()
                {
                    string[] PartList = "a,b;c".Split(new[] { ',', ';' });
                    string[] WordList = "a b".Split((char[]?)null);
                    return PartList.Length == 3 && PartList[2] == "c" && WordList.Length == 2 && WordList[1] == "b";
                }

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Comparisons()
                    => 3.CompareTo(5) < 0 && 5.CompareTo(5) == 0 && 7.CompareTo(5) > 0;

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Arrays()
                {
                    ImmutableArray<int> First = [1, 2];
                    ImmutableArray<int> Second = [3];
                    ImmutableArray<int> All = First.AddRange(Second);
                    ImmutableArray<int> Rest = All.RemoveAt(0);
                    return All.Length == 3 && All[2] == 3 && Rest.Length == 2 && Rest[0] == 2;
                }
            }
            """;

        AssertVerifies(Source, "Revealed");
    }

    [Test]
    [Category("Features")]
    public void TestWidenedArrayArgument()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;

            public static class Joins
            {
                // The case of DataModelExtensions: a string[] passed to the string?[] parameter of string.Join, a framework function.
                /// <nothrow/>
                public static string ToQualifiedName(params ReadOnlySpan<string> parts)
                    => string.Join('.', parts.ToArray());

                // A parameter of type string[] passed to the same parameter makes the method a Dafny method, since the copy of the array is hoisted.
                /// <nothrow/>
                public static string Join(string[] parts)
                    => string.Join('.', parts);

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Joined()
                {
                    string[] Parts = ["a", "b"];
                    return string.Join('.', Parts) == "a.b" && Parts[0] == "a";
                }
            }
            """;

        AssertVerifies(Source, "Joins");
    }

    [Test]
    [Category("Features")]
    public void TestOrdinalComparerInRecordEquality()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;
            using System.Collections.Immutable;
            using System.Linq;

            // The case of DataModelExtensions: SequenceEqual with StringComparer.Ordinal in the Equals method of a record.
            public record Segment(string Identifier, ImmutableArray<string> TypeArguments)
            {
                /// <nothrow/>
                public virtual bool Equals(Segment? other)
                    => other is not null &&
                       string.Equals(Identifier, other.Identifier, StringComparison.Ordinal) &&
                       !TypeArguments.IsDefault && !other.TypeArguments.IsDefault &&
                       TypeArguments.SequenceEqual(other.TypeArguments, StringComparer.Ordinal);

                /// <nothrow/>
                public override int GetHashCode()
                    => Identifier.Length;
            }

            public static class Segments
            {
                // The equality operator calls the Equals method, whose translation is the equality function of the record.
                /// <nothrow/>
                public static bool Same(Segment first, Segment second)
                    => first == second;
            }
            """;

        AssertVerifies(Source, "Segments");
    }

    [Test]
    [Category("Features")]
    public void TestArrayTrueForAllAndCompareOrdinal()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;

            public static class Checks
            {
                // The case of DataModelExtensions: Array.TrueForAll with a lambda and with a method group.
                /// <nothrow/>
                public static bool AreLowerBounds(string[] bounds)
                    => Array.TrueForAll(bounds, p => string.Equals(p, "0", StringComparison.Ordinal));

                /// <nothrow/>
                public static bool IsName(string text)
                    => text.Length > 0;

                /// <nothrow/>
                public static bool AreNames(string[] names)
                    => Array.TrueForAll(names, IsName);

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Empty()
                {
                    string[] NoName = [];
                    return Array.TrueForAll(NoName, IsName);
                }

                // The case of AdptCore: CompareOrdinal as the last criterion of a comparison.
                /// <nothrow/>
                public static int Compare(string x, string y)
                    => string.CompareOrdinal(y, x);

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Ordinals()
                    => string.CompareOrdinal("a", "b") < 0 && string.CompareOrdinal("b", "a") > 0 && string.CompareOrdinal("ab", "ab") == 0 &&
                       string.CompareOrdinal("a", "ab") < 0 && string.CompareOrdinal(null, "a") < 0 && string.CompareOrdinal(null, null) == 0;
            }
            """;

        AssertVerifies(Source, "Checks");
    }

    [Test]
    [Category("Features")]
    public void TestContainsInLambdasAndInitValues()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;
            using System.Collections.Frozen;
            using System.Collections.Immutable;
            using System.Linq;

            public sealed class Documentation
            {
                public ImmutableArray<string> Preconditions { get; init; } = [];

                public bool IsDeclaredNotToThrow { get; init; }
            }

            public static class Patterns
            {
                // The cases of AdptCore: Contains of an immutable array and of a frozen set in lambdas, and a method group.
                /// <nothrow/>
                /// <precondition condition="!parameters.IsDefault" cref="System.ArgumentException"/>
                public static Func<string, bool> GetPredicate(ImmutableArray<string> parameters, bool isInherited)
                    => isInherited ? p => parameters.Contains(p) || p.Length == 0 : parameters.Contains;

                /// <nothrow/>
                public static bool HasLangword(string[] words, FrozenSet<string> langwordSet)
                    => words.Any(p => langwordSet.Contains(p));

                // The case of AdptCore: a call in the value of an init member.
                /// <nothrow/>
                public static ImmutableArray<string> Generate(string text)
                    => [text];

                /// <nothrow/>
                public static Documentation Merge(string text, bool isDeclaredNotToThrow)
                    => new()
                    {
                        Preconditions = Generate(text),
                        IsDeclaredNotToThrow = isDeclaredNotToThrow,
                    };
            }
            """;

        AssertVerifies(Source, "Patterns");
    }

    [Test]
    [Category("Features")]
    public void TestFrozenCollections()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;
            using System.Collections.Frozen;
            using System.Collections.Generic;

            // The case of AdptCore: a class whose property is initialized with the empty frozen dictionary, a framework function, so that its constructor has
            // no effect, and the value of the init member, a creation that can throw, is evaluated before the creation.
            public sealed class PatternList
            {
                private PatternList()
                {
                }

                internal FrozenDictionary<string, string> ConditionTable { get; private init; } = FrozenDictionary<string, string>.Empty;

                public static PatternList Create(Dictionary<string, (int FirstIndex, string Condition)> entryTable)
                    => new() { ConditionTable = entryTable.ToFrozenDictionary(p => p.Key, p => p.Value.Condition, StringComparer.Ordinal) };
            }

            public static class Tables
            {
                // The case of AdptCore: ToFrozenDictionary with a key selector, an element selector and a comparer, which throws for two equal keys.
                public static FrozenDictionary<string, string> Freeze(Dictionary<string, (int FirstIndex, string Condition)> table)
                    => table.ToFrozenDictionary(p => p.Key, p => p.Value.Condition, StringComparer.Ordinal);

                // ToFrozenSet doesn't throw: the comparer keeps one of the elements it finds equal.
                /// <nothrow/>
                public static FrozenSet<string> Words()
                    => new[] { "true", "false", "null" }.ToFrozenSet(StringComparer.Ordinal);

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Single()
                {
                    FrozenSet<string> Set = new[] { "true" }.ToFrozenSet();
                    return Set.Count == 1;
                }
            }
            """;

        AssertVerifies(Source, "Tables");
    }

    [Test]
    public void TestOtherComparerInRecordEquality()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;
            using System.Collections.Immutable;
            using System.Linq;

            // OrdinalIgnoreCase doesn't compare strings as their == operator.
            public record Segment(ImmutableArray<string> TypeArguments)
            {
                /// <nothrow/>
                public virtual bool Equals(Segment? other)
                    => other is not null && !TypeArguments.IsDefault && !other.TypeArguments.IsDefault && TypeArguments.SequenceEqual(other.TypeArguments, StringComparer.OrdinalIgnoreCase);

                /// <nothrow/>
                public override int GetHashCode()
                    => 0;
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];
        TranslationResult Result = EndToEnd.Translate(EndToEnd.CreateNetCompilation("Segments", Trees), Trees);

        Assert.That(Result.UnsupportedFeature.Message, Does.StartWith("CAWD1018: The Equals method of Sample.Segment contains StringComparer.OrdinalIgnoreCase"));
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
