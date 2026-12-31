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
    [TestCase("""
        public interface IShape { }

        public class Shape : IShape { }

        public static class Casts
        {
            /// <nothrow/>
            public static Shape? Of(IShape? s) => s as Shape;
        }
        """, new[] { " != null && ", " else null)" }, TestName = "The as operator on a value that can be null.")]
    [TestCase("""
        public class Item { }

        public record Box<T>(T Value) where T : class;

        public static class Equalities
        {
            /// <nothrow/>
            public static bool Same<T>(T a, T b) where T : class => a == b;

            /// <nothrow/>
            public static bool Same(Box<Item> a, Box<Item> b) => a == b;
        }
        """, new[] { "(==)>(", "(==)> extends object" }, TestName = "Equality on a type parameter with the class constraint.")]
    [TestCase("""
        public static class Tuples
        {
            /// <nothrow/>
            public static int Second((int, int) p)
            {
                var (_, y) = p;
                (_, int z) = p;
                return y + z;
            }
        }
        """, new[] { " := h_1.1;", " := h_2.1;" }, TestName = "Discards in deconstructions.")]
    [TestCase("""
        public static class Ranges
        {
            /// <nothrow/>
            public static int[] Tail(int[] a) => a.Length > 0 ? a[1..] : a;
        }
        """, new[] { "[1..ArrayLength(" }, TestName = "A range without an end on an array.")]
    [TestCase("""
        public static class Parser
        {
            public static int Parse(string s, out int rest)
            {
                if (s.Length == 0)
                    throw new System.InvalidOperationException();

                rest = 1;
                return 2;
            }

            public static int Use(string s)
            {
                int v = Parse(s, out int r);
                return v + r;
            }
        }
        """, new[] { "Outcome<(int32, int32)>", " := h_1.value.0;" }, TestName = "A call that can throw, with an out argument and a result.")]
    [TestCase("""
        public readonly struct Sample
        {
            public Sample(double d) { D = d; }

            public double D { get; }
        }

        public static class Samples
        {
            /// <nothrow/>
            public static double Of()
            {
                Sample s = default;
                return s.D;
            }
        }
        """, new[] { "(Literal64(0.0, 0, 0));" }, TestName = "The default value of a structure with a floating-point property.")]
    [TestCase("""
        public readonly struct Size
        {
            public Size(int w)
            {
                W = w;
                H = W + 1;
            }

            public int W { get; }

            public int H { get; }
        }
        """, new[] { " := (f_" }, TestName = "A structure constructor that reads an auto-property it assigned.")]
    [TestCase("""
        public interface IShape { }

        public class Shape : IShape
        {
            public int Size { get; init; }

            /// <nothrow/>
            public static bool Is(IShape? s) => s is Shape q and { Size: 1 };
        }
        """, new[] { " is t_", ") && (((p_", " as t_" }, TestName = "A declaration pattern followed by a pattern on the narrowed value.")]
    [TestCase("""
        public class Bag
        {
            public int Count { get; private set; }

            /// <nothrow/>
            public void Add() { Count++; }
        }

        public static class Generics
        {
            /// <nothrow/>
            public static void Run<T, U>(T x, U y, Bag b, System.Collections.Generic.List<T> list, System.Collections.Generic.List<U> other)
            {
                System.Action a = () => { list.Add(x); other.Add(y); b.Add(); };
                a();
            }
        }
        """, new[] { " := new r_", "> extends t_" }, TestName = "An Action lambda in a generic method, whose closure has type parameters.")]
    [TestCase("""
        public class Bag
        {
            public int Count { get; private set; }

            /// <nothrow/>
            public void Add(int x, int y) { Count += x + y; }
        }

        public static class Actions
        {
            /// <nothrow/>
            public static void Run(Bag b)
            {
                System.Action<int, int> a = (x, y) => b.Add(x, y);
                a(1, 2);
            }
        }
        """, new[] { "class r_" }, TestName = "An Action with two parameters.")]
    [TestCase("""
        public delegate int Maker();

        public class Bag
        {
            public int Count { get; private set; }

            /// <nothrow/>
            public int Next() { Count++; return Count; }

            /// <nothrow/>
            public int Run()
            {
                Maker m = Next;
                return m();
            }
        }
        """, new[] { " := new r_", "(this);" }, TestName = "A method group with effects converted to a declared delegate with a result.")]
    [TestCase("""
        public class Pure
        {
            private readonly int K = 2;

            /// <nothrow/>
            public static int Add(int x, int y) => x + y;

            /// <nothrow/>
            public int Scale(int x) => x * K;

            /// <nothrow/>
            public int Run()
            {
                System.Func<int, int, int> f = Add;
                System.Func<int, int> g = this.Scale;
                return f(1, 2) + g(3);
            }
        }
        """, new[] { "((i_1: int32, i_2: int32) => t_", " => this.m_" }, TestName = "Method groups of pure methods with two parameters and with a receiver.")]
    [TestCase("""
        public readonly struct Point
        {
            public Point(int x)
            {
                X = x;
                Y = Twice(this);
            }

            public int X { get; }

            public int Y { get; }

            /// <nothrow/>
            public static int Twice(Point p) => p.X * 2;
        }
        """, new[] { "(y_" }, TestName = "This in a structure constructor, which is the value built from the locals.")]
    [TestCase("""
        public enum Color { Red, Green, Blue }

        public static class Colors
        {
            /// <nothrow/>
            public static Color Next(Color c, int k)
            {
                Color d = c;
                d += k;
                d -= k;
                return d;
            }
        }
        """, new[] { " + (p_", " as u_" }, TestName = "Compound assignments of an enum with an integer variable.")]
    [TestCase("""
        public class Counter
        {
            private readonly System.Threading.Lock Gate = new();

            public int Count { get; private set; }

            /// <nothrow/>
            public void Run()
            {
                lock (Gate)
                {
                    Count++;
                }
            }
        }
        """, new[] { "label l_1:" }, TestName = "A lock statement on a System.Threading.Lock.")]
    [TestCase("""
        public class Shape
        {
            public int Size { get; init; }

            /// <nothrow/>
            public static int Run(Shape? o)
            {
                switch (o)
                {
                    case { Size: 1 } s:
                        return s.Size;
                    default:
                        return 0;
                }
            }
        }
        """, new[] { "label sw_1:", " != null && (h_1.m_" }, TestName = "A switch section with a recursive pattern that declares a variable.")]
    [TestCase("""
        public interface INamer
        {
            string? Name(int k);
        }

        public class Namer : INamer
        {
            public string Name(int k)
            {
                if (k < 0)
                    throw new System.InvalidOperationException();

                return "a";
            }
        }
        """, new[] { "result := if h_1.Thrown? then Thrown(h_1.exception) else Normal(h_1.value);" }, TestName = "A dispatcher for a method that can throw, whose result type differs from that of the method it implements.")]
    [TestCase("""
        public interface ISetter
        {
            void Set([System.Diagnostics.CodeAnalysis.DisallowNull] string? s);
        }

        public class Setter : ISetter
        {
            public int Count { get; private set; }

            /// <nothrow/>
            public void Set(string s) { Count += s.Length; }
        }
        """, new[] { "assume {:axiom} p_", " != null;\n        result := b_" }, TestName = "A dispatcher for a parameter with the DisallowNull attribute.")]
    [TestCase("""
        public interface ILabel
        {
            string? Text { get; }
        }

        public class Label : ILabel
        {
            public string Text => "a";
        }
        """, new[] { "    {\n        b_" }, TestName = "A dispatcher function for a pure getter whose type differs from that of the getter it implements.")]
    [TestCase("""
        public class Base
        {
            public int Count { get; protected set; }

            public virtual string? Text { get { Count++; return null; } }
        }

        public class Derived : Base
        {
            public override string Text { get { Count++; return "a"; } }
        }
        """, new[] { "result := if h_1.Thrown? then Thrown(h_1.exception) else Normal(h_1.value);" }, TestName = "A dispatcher for an overriding getter whose type differs from that of the getter it overrides.")]
    [TestCase("""
        public class Items : System.Collections.Generic.HashSet<int>
        {
            public Items()
                : base(System.Collections.Generic.EqualityComparer<int>.Default)
            {
            }
        }
        """, new[] { "function {:axiom} " }, TestName = "The framework functions without body redeclared in a class derived from a framework class.")]
    [TestCase("""
        public class Bag
        {
            public int Count { get; private set; }

            /// <nothrow/>
            public int Next() { Count++; return Count; }

            public virtual int Text => Next();
        }
        """, new[] { "method b_" }, TestName = "A virtual property with an expression body that is not a pure getter.")]
    [TestCase("""
        public record Empty;

        public static class Records
        {
            /// <nothrow/>
            public static bool Same(Empty a, Empty b) => a == b;
        }
        """, new[] { " != null && true)" }, TestName = "The equality of a record without fields.")]
    [TestCase("""
        public record Mutable
        {
            public int X { get; set; }
        }

        public static class Records
        {
            /// <nothrow/>
            public static bool Same(Mutable a, Mutable b) => a == b;
        }
        """, new[] { "?)\n        reads *\n" }, TestName = "The equality of a record with a mutable property, which reads the heap.")]
    [TestCase("""
        public readonly struct Point
        {
            public static readonly int Origin = Make();

            public Point(int x) { X = x; }

            public int X { get; }

            /// <nothrow/>
            public static int Make() { ; return 0; }
        }

        public static class Points
        {
            /// <nothrow/>
            public static int Of() => Point.Origin;
        }
        """, new[] { "\ntrait z_", "\nfunction {:axiom} s_" }, TestName = "The static state of a structure.")]
    [TestCase("""
        public class Limit(int bound)
        {
            public int Bound { get; } = bound;

            /// <nothrow/>
            public bool Above(int x) => x > bound;
        }

        public readonly struct Range(int low)
        {
            /// <nothrow/>
            public bool Contains(int x) { int b = low; return x >= b; }
        }
        """, new[] { " > f_", " := f_", " := p_" }, TestName = "Captured parameters of primary constructors, read from their fields.")]
    [TestCase("""
        /// <invariant condition="low &gt;= 0"/>
        public class Range(int low)
        {
            /// <nothrow/>
            public int Get() => low;
        }
        """, new[] { "| (x.f_" }, TestName = "An invariant that reads a captured parameter of a primary constructor.")]
    [TestCase("""
        public delegate T Converter<S, T>(S x);

        public static class Converters
        {
            /// <nothrow/>
            public static int Run(Converter<long, int> converter) => converter(1);
        }
        """, new[] { "<int64, int32>" }, TestName = "A delegate type with two type parameters.")]
    [TestCase("""
        public static class Loops
        {
            public static int Count()
            {
                int n = 0;
                do { n++; } while (Next(n) < 3);
                return n;
            }

            private static int Next(int n)
            {
                System.ArgumentOutOfRangeException.ThrowIfNegative(n);
                return n + 1;
            }
        }
        """, new[] { "while " }, TestName = "A do statement whose condition contains a call.")]
    [TestCase("""
        public sealed class Size
        {
            /// <nothrow/>
            /// <precondition condition="width &gt; 0" cref="System.ArgumentException"/>
            /// <postcondition condition="Width == width"/>
            public Size(int width)
            {
                Width = width;
            }

            public int Width { get; }
        }

        public static class Sizes
        {
            public static readonly Size Small = new(3);

            /// <nothrow/>
            public static int Get() => Small.Width;
        }
        """, new[] { "ensures var p_" }, TestName = "A static readonly field whose constructor has a postcondition.")]
    [TestCase("""
        using System.Threading.Tasks;

        public static class Pauses
        {
            /// <nothrow/>
            public static async Task Wait(int count)
            {
                if (count >= 0)
                    await Task.Delay(count).ConfigureAwait(false);
            }
        }
        """, new[] { " >= (-1));\n" }, TestName = "The precondition of an awaited pause.")]
    [TestCase("""
        public static class Guards
        {
            /// <nothrow/>
            /// <precondition condition="x &gt; 0 &amp;&amp; x &lt;= 1" cref="System.ArgumentOutOfRangeException"/>
            public static double Check(double x)
            {
                System.ArgumentOutOfRangeException.ThrowIfZero(x);
                System.ArgumentOutOfRangeException.ThrowIfNegativeOrZero(x);
                System.ArgumentOutOfRangeException.ThrowIfEqual(x, 2);
                System.ArgumentOutOfRangeException.ThrowIfGreaterThan(x, 1);
                return x;
            }
        }
        """, new[] { "assert FloatNotEqual(p_", "assert FloatGreater(p_", " != Literal64(2.0", ") <= 0);" }, TestName = "Throw helpers on floating-point values.")]
    [TestCase("""
        public class Holder<T>(T content)
        {
            /// <nothrow/>
            public T Content { get; } = content;
        }

        public static class Values
        {
            /// <nothrow/>
            public static T Same<T>(T value) => value;

            /// <nothrow/>
            public static T Pick<T>(int n, Holder<T> holder, T value)
                => n > 0 ? (n > 1 ? holder.Content : Same(value)) : (n switch { 0 => n switch { 1 => holder.Content, _ => value }, _ => Same(value) });
        }
        """, new[] { "var h_1: g_", "then p_" }, TestName = "The value of a type parameter in nested conditional and switch expressions.")]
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
    [TestCase("""
        public readonly struct Money
        {
            public Money(int v) { V = v; }

            public int V { get; }

            /// <nothrow/>
            public static Money operator +(Money a, Money b) => new Money(a.V + b.V);
        }

        public static class Sums
        {
            /// <nothrow/>
            public static Money? Add(Money? a, Money? b) => a + b;
        }
        """, "CAWD2019: The operator op_Addition of Sample.Money is not supported.", TestName = "A lifted binary operator of a structure.")]
    [TestCase("""
        public readonly struct Money
        {
            public Money(int v) { V = v; }

            public int V { get; }

            /// <nothrow/>
            public static Money operator -(Money a) => new Money(-a.V);
        }

        public static class Sums
        {
            /// <nothrow/>
            public static Money? Negate(Money? a) => -a;
        }
        """, "CAWD2019: The operator op_UnaryNegation of Sample.Money is not supported.", TestName = "A lifted unary operator of a structure.")]
    [TestCase("""
        public class Shape
        {
            public int Count { get; set; }

            public int Bump
            {
                get
                {
                    Count++;
                    return Count;
                }
            }

            /// <nothrow/>
            public static bool Is(Shape s) => s is { Bump: 1 };
        }
        """, "CAWD5024: The member Bump of a pattern is not a field or a property whose get accessor is a pure getter or a framework function.", TestName = "A pattern on a property with an effect.")]
    [TestCase("""
        public static class Generics
        {
            /// <nothrow/>
            public static T Or<T>(T a, T b) where T : class => a ?? b;
        }
        """, "CAWD5029: The left operand a of ?? has a type that is not supported.", TestName = "?? on a type parameter.")]
    [TestCase("""
        public static class Generics
        {
            /// <nothrow/>
            public static string? Text<T>(T a) where T : class => a?.ToString();
        }
        """, "CAWD5010: The receiver of a?.ToString() has a type that is not supported.", TestName = "?. on a type parameter.")]
    [TestCase("""
        public class Box { public int V; }

        public static class Boxes
        {
            /// <nothrow/>
            public static void Set(Box? b) { b?.V = 1; }
        }
        """, "CAWD5010: The null-conditional operator in b?.V = 1 is the target of an assignment.", TestName = "A null-conditional assignment.")]
    [TestCase("""
        public static class Streams
        {
            /// <nothrow/>
            public static async System.Threading.Tasks.Task Run(System.Collections.Generic.IAsyncEnumerable<int> e)
            {
                await foreach (int x in e) { }
            }
        }
        """, "CAWD6003: An await foreach statement is not supported.", TestName = "An await foreach statement.")]
    [TestCase("""
        public static class Spans
        {
            /// <nothrow/>
            public static void Run(System.Span<int> s)
            {
                foreach (ref int x in s)
                    x = 1;
            }
        }
        """, "CAWD2022: A ref iteration variable is not supported.", TestName = "A ref iteration variable.")]
    [TestCase("""
        public static class Loops
        {
            /// <nothrow/>
            public static void Run(int[] a)
            {
                for (ref int r = ref a[0]; r < 3; r++) { }
            }
        }
        """, "CAWD2022: A ref local is not supported.", TestName = "A ref local in a for statement.")]
    [TestCase("""
        public static class Locks
        {
            /// <nothrow/>
            public static void Run<T>(T o) where T : class
            {
                lock (o) { }
            }
        }
        """, "CAWD4012: The lock on o of type T is not supported.", TestName = "A lock on a type parameter.")]
    [TestCase("""
        public static class Iterators
        {
            /// <nothrow/>
            public static System.Collections.Generic.IEnumerable<int> Run()
            {
                yield return 1;
            }
        }
        """, "CAWD4018: The method Sample.Iterators.Run() uses yield.", TestName = "An iterator.")]
    [TestCase("""
        public class Shape { }

        public class Square : Shape { }

        public class Bag
        {
            public int Count { get; private set; }

            /// <nothrow/>
            public void Run(System.Collections.Generic.List<Square> a)
            {
                Count++;
                System.Collections.Generic.IReadOnlyList<Shape> r = a;
            }
        }
        """, "CAWD3007: The value a is converted from System.Collections.Generic.List<Sample.Square> to System.Collections.Generic.IReadOnlyList<Sample.Shape>, which relies on variance.", TestName = "A variance conversion in a method.")]
    [TestCase("""
        public class Vector
        {
            public int X { get; init; }

            /// <nothrow/>
            public static Vector operator +(Vector a, Vector b) => new Vector { X = a.X + b.X };
        }

        public class Bag
        {
            public int Count { get; private set; }

            /// <nothrow/>
            public void Run(Vector v, Vector w)
            {
                Count++;
                v += w;
            }
        }
        """, "CAWD2019: The operator op_Addition of Sample.Vector is not supported.", TestName = "A compound assignment with a user-defined operator.")]
    [TestCase("""
        public class Vector
        {
            public int X { get; init; }

            /// <nothrow/>
            public static Vector operator ++(Vector a) => new Vector { X = a.X + 1 };
        }

        public class Bag
        {
            public int Count { get; private set; }

            /// <nothrow/>
            public void Run(Vector v)
            {
                Count++;
                v++;
            }
        }
        """, "CAWD2019: The operator op_Increment of Sample.Vector is not supported.", TestName = "An increment with a user-defined operator.")]
    [TestCase("""
        public interface ILabel
        {
            int Size { get; }
        }

        public class Label : ILabel
        {
            int ILabel.Size => 1;
        }
        """, "CAWD2001: The explicit interface implementation Sample.Label.Sample.ILabel.Size is not supported.", TestName = "An explicit interface implementation of a property.")]
    [TestCase("""
        using System;
        using System.Collections.Frozen;
        using System.Collections.Generic;

        public static class Sets
        {
            public static FrozenSet<string> Freeze(List<string> list) => list.ToFrozenSet((IEqualityComparer<string>)StringComparer.Ordinal);
        }
        """, "CAWD5030: The comparer of list.ToFrozenSet((IEqualityComparer<string>)StringComparer.Ordinal) is not omitted, null or a property of StringComparer.", TestName = "A comparer converted explicitly.")]
    [TestCase("""
        using System;
        using System.Collections.Frozen;
        using System.Collections.Generic;

        public static class Sets
        {
            public static FrozenSet<string> Freeze(List<string> list, IEqualityComparer<string> comparer) => list.ToFrozenSet(comparer);
        }
        """, "CAWD5030: The comparer of list.ToFrozenSet(comparer) is not omitted, null or a property of StringComparer.", TestName = "A comparer given as a parameter.")]
    [TestCase("""
        using System;
        using System.Collections.Frozen;
        using System.Collections.Generic;

        public static class Comparers
        {
            public static IEqualityComparer<string> Value => StringComparer.Ordinal;
        }

        public static class Sets
        {
            public static FrozenSet<string> Freeze(List<string> list) => list.ToFrozenSet(Comparers.Value);
        }
        """, "CAWD5030: The comparer of list.ToFrozenSet(Comparers.Value) is not omitted, null or a property of StringComparer.", TestName = "A comparer that is a static property of another class.")]
    [TestCase("""
        using System.Collections.Frozen;
        using System.Collections.Generic;

        public static class StringComparer
        {
            public static IEqualityComparer<string> Ordinal => System.StringComparer.Ordinal;
        }

        public static class Sets
        {
            public static FrozenSet<string> Freeze(List<string> list) => list.ToFrozenSet(StringComparer.Ordinal);
        }
        """, "CAWD5030: The comparer of list.ToFrozenSet(StringComparer.Ordinal) is not omitted, null or a property of StringComparer.", TestName = "A comparer of a class named StringComparer outside System.")]
    [TestCase("""
        public static class Actions
        {
            public static System.Action Both(System.Action first, System.Action second) => first + second;
        }
        """, "CAWD5011: The operator of first + second is not supported.", TestName = "An operator on delegates.")]
    [TestCase("""
        public static class Actions
        {
            public static System.Action Make() => delegate { };
        }
        """, "CAWD3019: The conversion of delegate { } to System.Action is not supported: only lambdas and method groups are converted to delegates.", TestName = "An anonymous method.")]
    [TestCase("""
        public static class Elements
        {
            public static int Get(int[] items, System.Index i) => items[i];
        }
        """, "CAWD5015: The index i is a value of type System.Index or System.Range.", TestName = "An array element at a value of type Index.")]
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
