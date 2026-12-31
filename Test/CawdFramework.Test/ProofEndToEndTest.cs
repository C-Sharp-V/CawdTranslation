namespace CSharpV.Cawd.Framework.Test;

using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// These tests translate code whose contracts use the helpers of the class Proof, and verify it with Dafny.
[TestFixture]
[Category("Collections")]
internal class ProofEndToEndTest
{
    // A guard that checks each element in a loop, and a caller that proves the condition.
    private const string Content = """
            /// <nothrow/>
            /// <precondition condition="items.Content.All(x => x &gt; 0)" cref="System.ArgumentException"/>
            /// <postcondition condition="items.Length == 0 || result &gt; 0"/>
            public static int First(ReadOnlySpan<int> items)
                => items.Length == 0 ? 0 : items[0];

            /// <nothrow/>
            public static int Constant()
                => First([1, 2]);

            /// <nothrow/>
            /// <precondition condition="span.Content is var c &amp;&amp; Proof.ForAll(0, c.Count, i => c[i] &gt; i)" cref="System.ArgumentException"/>
            /// <postcondition condition="result"/>
            public static bool Positions(ReadOnlySpan<int> span)
                => span.Length < 2 || span[1] > 1;
        """;

    private const string Search = """
            /// <nothrow/>
            /// <precondition condition="Proof.Exists(0, items.Length, i => items[i] == value) &amp;&amp; items.Length &lt;= 2" cref="System.ArgumentException"/>
            /// <postcondition condition="result &gt;= 0 &amp;&amp; result &lt; items.Length &amp;&amp; items[result] == value"/>
            public static int Find(int[] items, int value)
                => items[0] == value ? 0 : 1;

            /// <nothrow/>
            /// <precondition condition="items.Length == 2 &amp;&amp; items[1] == 5" cref="System.ArgumentException"/>
            public static int Use(int[] items)
                => Find(items, 5);
        """;

    private const string Pairs = """
            /// <nothrow/>
            /// <precondition condition="items.Length &gt;= 3 &amp;&amp; Proof.ForAllPairs(items, (x, y) => x &lt; y)" cref="System.ArgumentException"/>
            /// <postcondition condition="result"/>
            public static bool IsSorted(int[] items)
                => items[0] < items[2];

            /// <nothrow/>
            public static bool Use()
                => IsSorted([1, 2, 5]);
        """;

    private const string Fits = """
            /// <nothrow/>
            /// <precondition condition="Proof.Fits(left + right)" cref="System.ArgumentException"/>
            /// <postcondition condition="result == left + right"/>
            public static int Add(int left, int right)
                => left + right;

            /// <nothrow/>
            /// <precondition condition="Proof.Fits(date + duration)" cref="System.ArgumentException"/>
            public static DateTime Later(DateTime date, TimeSpan duration)
                => date + duration;

            /// <nothrow/>
            /// <precondition condition="Proof.Fits(price * count)" cref="System.ArgumentException"/>
            public static decimal Total(decimal price, int count)
                => price * count;

            /// <nothrow/>
            public static int Use(byte value)
                => Add(value, int.MaxValue - 255);
        """;

    private const string Split = """
            /// <nothrow/>
            public static bool IsValid(string part)
                => part.Length > 0;

            /// <nothrow/>
            /// <precondition condition="Proof.Split(name, '.').All(x => IsValid(x))" cref="System.ArgumentException"/>
            /// <postcondition condition="result"/>
            public static bool Check(string name)
            {
                string[] Parts = name.Split('.');

                return IsValid(Parts[0]);
            }

            /// <nothrow/>
            public static bool Use()
                => Check("a.b");
        """;

    [TestCase(Content, "", "", 0)]
    [TestCase(Content, "First([1, 2])", "First([1, 0])", 1)]
    [TestCase(Content, "span[1] > 1", "span[1] > 2", 1)]
    [TestCase(Search, "", "", 0)]
    [TestCase(Search, "items[1] == 5", "items[1] == 6", 1)]
    [TestCase(Pairs, "", "", 0)]
    [TestCase(Pairs, "IsSorted([1, 2, 5])", "IsSorted([1, 5, 2])", 1)]
    [TestCase(Fits, "", "", 0)]
    [TestCase(Fits, "int.MaxValue - 255", "int.MaxValue - 254", 1)]
    [TestCase(Fits, "Proof.Fits(date + duration)", "date &gt; date - duration", 3)]
    [TestCase(Split, "", "", 0)]
    [TestCase(Split, "Check(\"a.b\")", "Check(\"a..b\")", 1)]
    public void TestVerify(string members, string original, string replacement, int errorCount)
    {
        string Members = original.Length > 0 ? members.Replace(original, replacement, System.StringComparison.Ordinal) : members;
        string Source = $$"""
            #nullable enable
            namespace Sample;

            using System;
            using System.Linq;

            public static class Program
            {
            {{Members}}
            }
            """;

        Assert.That(original.Length == 0 || Members != members, Is.True, "The text to replace is in the members.");

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];
        TranslationResult Result = EndToEnd.Translate(EndToEnd.CreateNetCompilation("Sample", Trees), Trees);

        Assert.That(Result.UnsupportedFeatures.Select(p => p.Message), Is.Empty);

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        using System.IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, errorCount == 0 ? Is.Zero : Is.Not.Zero, Output);
        Assert.That(Output, Does.Contain($"{errorCount} error"), Output);
    }
}
