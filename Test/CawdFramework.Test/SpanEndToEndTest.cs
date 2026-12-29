namespace CSharpV.Cawd.Framework.Test;

using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// These tests translate code that uses ReadOnlySpan<T>, and verify it with Dafny.
[TestFixture]
[Category("Collections")]
internal class SpanEndToEndTest
{
    [Test]
    public void TestSpans()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;
            using System.Collections.Immutable;

            public static class Spans
            {
                // The case of DataModelExtensions: a params span, enumerated.
                /// <nothrow/>
                public static bool HasEmpty(params ReadOnlySpan<string> items)
                {
                    foreach (string Item in items)
                        if (Item.Length == 0)
                            return true;

                    return false;
                }

                /// <nothrow/>
                /// <postcondition condition="result == items.Length"/>
                public static int Count(params ReadOnlySpan<string> items)
                    => items.Length;

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Separate()
                    => Count("a", "", "b") == 3 && Count() == 0;

                /// <nothrow/>
                public static bool Calls()
                    => HasEmpty("a", "");

                // A span over an array sees a write to the array.
                /// <nothrow/>
                /// <precondition condition="values.Length == 3" cref="System.ArgumentException"/>
                /// <postcondition condition="result == 5"/>
                public static int Aliasing(int[] values)
                {
                    ReadOnlySpan<int> View = values;
                    values[0] = 5;
                    return View[0];
                }

                // A span over a string, with an index from the end and a range.
                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Text()
                {
                    ReadOnlySpan<char> View = "abc";
                    ReadOnlySpan<char> Tail = View[1..];
                    return View.Length == 3 && View[^1] == 'c' && Tail.Length == 2 && Tail[0] == 'b' && View.Slice(0, 1)[0] == 'a';
                }

                // A collection expression, the default value and a scoped parameter.
                /// <nothrow/>
                /// <postcondition condition="result == 3"/>
                public static int Others()
                {
                    ReadOnlySpan<int> Values = [1, 2];
                    ReadOnlySpan<int> Empty = default;
                    return Values.Length + Empty.Length + Length(Values[..1]);
                }

                // The members that DataModelExtensions uses: AsSpan on an immutable array and on a string, and the searches of MemoryExtensions.
                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Members()
                {
                    ImmutableArray<int> Values = [1, 2];
                    ReadOnlySpan<int> View = Values.AsSpan();
                    return View.Length == 2 && View[1] == 2 && !"aaa".AsSpan().ContainsAnyExcept('a') && "ab".AsSpan().ContainsAnyExcept('a');
                }

                /// <nothrow/>
                public static bool IsNumber(string text)
                    => text.Length > 0 && !text.AsSpan().ContainsAnyExceptInRange('0', '9');

                /// <nothrow/>
                /// <postcondition condition="result == values.Length"/>
                public static int Length(scoped ReadOnlySpan<int> values)
                    => values.IsEmpty ? 0 : values.Length;
            }
            """;

        AssertVerifies(Source, "Spans");
    }

    [Test]
    public void TestWritableSpans()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;

            public static class WritableSpans
            {
                // A write through a span is a write of the array, seen through the array and through a read-only span over it.
                /// <nothrow/>
                /// <precondition condition="values.Length == 3" cref="System.ArgumentException"/>
                /// <postcondition condition="result == 14"/>
                public static int Write(int[] values)
                {
                    Span<int> View = values;
                    ReadOnlySpan<int> ReadOnly = View;
                    View[1] = 7;
                    return ReadOnly[1] + values[1];
                }

                // A slice views the same memory, and a compound assignment reads then writes the element.
                /// <nothrow/>
                /// <precondition condition="values.Length == 4 &amp;&amp; values[1] == 2" cref="System.ArgumentException"/>
                /// <postcondition condition="result == 5"/>
                public static int Slice(int[] values)
                {
                    Span<int> Tail = values.AsSpan(1, 2);
                    Tail[0] += 3;
                    return values[1];
                }

                // stackalloc and collection expressions create new arrays.
                /// <nothrow/>
                /// <postcondition condition="result == 7"/>
                public static int Buffers()
                {
                    Span<int> Zeroes = stackalloc int[2];
                    Span<int> Pair = stackalloc[] { 3, 4 };
                    Span<int> List = [5, 6];
                    return Pair[0] + List[0] - Zeroes.Length + 1;
                }

                // A range on a span reads no mutable state, and can be used in a lambda.
                /// <nothrow/>
                public static bool Tails(string text)
                {
                    Func<string, bool> HasTail = p => p.Length > 1 && p.AsSpan()[1..].Length > 0;
                    return HasTail(text);
                }
            }
            """;

        AssertVerifies(Source, "WritableSpans");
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
