namespace CSharpV.Cawd.Framework.Test;

using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// These tests translate programs with the framework built from the contract catalog, without Dafny, so that they run with the fast tests. They check parts of
// the Dafny text that don't depend on the names of the translation.
[TestFixture]
internal class TranslationTest
{
    [TestCase("""
        using System;
        using System.Collections.Frozen;
        using System.Collections.Generic;
        using System.Linq;

        public static class Tables
        {
            public static FrozenDictionary<string, string> Freeze(Dictionary<string, (int FirstIndex, string Condition)> table)
                => table.ToFrozenDictionary(p => p.Key, p => p.Value.Condition, StringComparer.Ordinal);

            public static FrozenDictionary<string, string> ByName(string[] names)
                => names.ToFrozenDictionary(p => p);

            /// <nothrow/>
            public static FrozenSet<string> Words()
                => new[] { "true", "false", "null" }.ToFrozenSet(StringComparer.Ordinal);
        }
        """, new[] { "FrozenDictionaryOf(LinqSelect(", ".Elements(), ", "FrozenSetOf(" }, TestName = "Frozen collections.")]
    [TestCase("""
        public static class Joins
        {
            /// <nothrow/>
            public static string Join() { string[] Parts = ["a", "b"]; return string.Join('.', Parts); }
        }
        """, new[] { "?[h_1.Length](i requires 0 <= i < h_1.Length reads h_1 => h_1[i]);" }, TestName = "An array whose elements are not nullable passed to a parameter whose elements are.")]
    [TestCase("""
        public static class Joins
        {
            /// <nothrow/>
            public static string Join(string[] parts) => string.Join('.', parts);
        }
        """, new[] { "static method ", "?[h_1.Length](i requires 0 <= i < h_1.Length reads h_1 => h_1[i]);" }, TestName = "A parameter whose elements are not nullable passed to a parameter whose elements are.")]
    [TestCase("""
        using System.Collections.Generic;

        public static class Pairs
        {
            public static int Second(OrderedDictionary<string, int> table)
            {
                (string Key, int Value) = table.GetAt(0);
                return Value + Key.Length;
            }
        }
        """, new[] { ":= h_1." }, TestName = "The deconstruction of a key and value pair.")]
    [TestCase("""
        public static class Statics
        {
            /// <nothrow/>
            public static bool IsDigit(char c) => char.IsAsciiDigit(c) && 1.CompareTo(2) < 0 && double.IsNaN(0.0);
        }
        """, new[] { "(1 as int32).", "FloatValue." }, TestName = "Members of integer and floating-point types.")]
    [TestCase("""
        public static class Switches
        {
            /// <nothrow/>
            public static int Code(string s) => s switch { "a" => 1, _ => 2 };
        }
        """, new[] { "then 1 else 2)" }, TestName = "A switch expression whose last arm is a discard.")]
    [TestCase("""
        using System;

        public static class Spans
        {
            /// <nothrow/>
            public static int Length(ReadOnlySpan<char> s, Span<int> t) => s.Length + t.Length;
        }
        """, new[] { "<char16>", "<int32>" }, TestName = "Spans.")]
    [TestCase("""
        using System.Collections.Generic;
        using System.Linq;

        public static class Longest
        {
            /// <nothrow/>
            public static string? Of(IEnumerable<string> words) => words.MaxBy(w => w.Length);
        }
        """, new[] { "(if |", "| > 0 then LinqMaxByInt32(", "else null)" }, TestName = "MaxBy on elements of a reference type.")]
    [TestCase("""
        /// <invariant condition="IsValid()"/>
        public class Counter
        {
            public int Count { get; }

            /// <nothrow/>
            public bool IsValid() => Count >= 0;

            /// <nothrow/>
            public int Twice() => Count * 2;
        }
        """, new[] { "witness *" }, TestName = "An invariant that calls a pure method.")]
    [TestCase("""
        public delegate T Maker<T>(T x);

        public static class Makers
        {
            /// <nothrow/>
            public static int Run(Maker<int> maker) => maker(1);
        }
        """, new[] { "<int32>" }, TestName = "A generic delegate type.")]
    [TestCase("""
        public interface IShape
        {
            int Area();
        }

        public class Square : IShape
        {
            /// <nothrow/>
            public int Area() => 4;
        }

        public static class Locals
        {
            public static int Total(Square s)
            {
                int Area<T>(T shape) where T : IShape => shape.Area();
                return Area(s);
            }
        }
        """, new[] { " extends i_" }, TestName = "A type constraint of a local function.")]
    [TestCase("""
        public class Base
        {
            public int P { get; set; }
        }

        public class Derived : Base
        {
            /// <nothrow/>
            public void Set() { base.P = 1; }

            /// <nothrow/>
            public static int Pair() => Make<int, string>(1, "a");

            /// <nothrow/>
            public static int Make<T, U>(T t, U u) => 1;

            /// <nothrow/>
            public static void Forward(ref int x) => Change(ref x);

            /// <nothrow/>
            public static void Change(ref int x) => x = 1;
        }
        """, new[] { "<int32, t_" }, TestName = "A base property, a call with two type arguments and a ref parameter passed by reference.")]
    [TestCase("""
        using System.Collections.Generic;

        public static class Sets
        {
            /// <nothrow/>
            public static int Count() { HashSet<int> h = new HashSet<int> { 1 }; return h.Count; }
        }
        """, new[] { "var _ := h_1." }, TestName = "A collection initializer whose Add method returns a value.")]
    public void TestTranslation(string source, string[] fragments)
    {
        TranslationResult Result = Translate(source);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        string Content = string.Join("\n", Result.DafnyFiles.Select(p => p.Content));

        using System.IDisposable Scope = Assert.EnterMultipleScope();

        foreach (string Fragment in fragments)
            Assert.That(Content, Does.Contain(Fragment));
    }

    [TestCase("""
        using System.Collections.Frozen;
        using System.Collections.Generic;
        using System.Linq;

        public static class Tables
        {
            /// <nothrow/>
            public static FrozenSet<string> Words(string[] words) => words.ToFrozenSet(EqualityComparer<string>.Default);
        }
        """, "CAWD5030: The comparer of words.ToFrozenSet(EqualityComparer<string>.Default) is not omitted, null or a property of StringComparer.", TestName = "A frozen set with another comparer.")]
    [TestCase("""
        using System.Collections.Generic;
        using System.Linq;

        public static class Longest
        {
            /// <nothrow/>
            public static int Of<T>(IEnumerable<T> items, System.Func<T, int> key) => items.MaxBy(key) is T ? 1 : 0;
        }
        """, "CAWD5030: The element type T of items.MaxBy(key) is not known to be a value type or a reference type.", TestName = "MaxBy on elements of an unconstrained type.")]
    [TestCase("""
        public class Grid
        {
            private readonly int[] Cells = new int[4];

            public int this[int i] { get => Cells[i]; set => Cells[i] = value; }

            public void Bump(Grid g) { g[0] += 1; }
        }
        """, "CAWD2009: The indexer of Sample.Grid is not supported.", TestName = "An indexer.")]
    [TestCase("""
        public class Item
        {
            private static int Counter;

            public Item(int a) : this() { A = a; }

            public Item() { }

            public int A { get; set; }

            public int B { get; init; }

            /// <nothrow/>
            public static Item Make(int x) => new Item(x) { B = Next() };

            /// <nothrow/>
            public static int Next() { Counter++; return Counter; }
        }
        """, "CAWD5018: The value of the member B in the initializer of new Item(x) { B = Next() } contains a call.", TestName = "An initializer with a call, after a constructor with an initializer.")]
    [TestCase("""
        public class Switches
        {
            private int Field;

            /// <nothrow/>
            public int Next() => ++Field;

            /// <nothrow/>
            public int Code(int x) => x switch { 1 => Next(), _ => 0 };
        }
        """, "CAWD5002: The assignment ++Field is used as a value.", TestName = "A switch expression with a call in an arm.")]
    public void TestUnsupported(string source, string expected)
        => Assert.That(Translate(source).UnsupportedFeature.Message, Is.EqualTo(expected));

    // The program is in the namespace Sample, with nullable reference types enabled, and must compile.
    private static TranslationResult Translate(string source)
    {
        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText($"#nullable enable\nnamespace Sample;\n\n{source}")];
        CSharpCompilation Compilation = EndToEnd.CreateNetCompilation("Sample", Trees);
        Diagnostic? Error = Compilation.GetDiagnostics().FirstOrDefault(p => p.Severity == DiagnosticSeverity.Error);

        return Error is null ? EndToEnd.Translate(Compilation, Trees) : throw new AssertionException($"The program doesn't compile: {Error}");
    }
}
