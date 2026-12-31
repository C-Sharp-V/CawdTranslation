namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// These tests give arrays and lists to IEnumerable<T> parameters, which the translation reads once, at the call, and verify the result with Dafny.
[TestFixture]
internal class MutableSequenceEndToEndTest
{
    private const string Header = """
        #nullable enable
        namespace Sample;

        using System;
        using System.Collections.Generic;
        using System.Collections.Immutable;
        using System.Collections.ObjectModel;
        using System.Linq;

        """;

    // The types that only the rejected methods use.
    private const string CodeTypes = """
        public sealed class Keeper(IEnumerable<int> items)
        {
            public int Count() => items.Count();
        }

        public sealed class Sized
        {
            /// <nothrow/>
            public Sized(IEnumerable<int> items) => Size = items.Count();

            public int Size { get; }

            public int Label { get; init; }
        }

        public class Coded
        {
            public Coded() => Size = Tools.Log(1);

            public int Size { get; }
        }

        public class Derived : Coded
        {
        }

        public class Initialized
        {
            public int Size { get; } = Tools.Log(1);
        }

        public class Holder
        {
            public List<int> Items { get; } = Tools.SharedList;

            public int Checked { get; set => field = Tools.Log(value); }

            public int Counted => Tools.Log(1);

            public virtual int Replaceable { get; set; }
        }

        public sealed class Key(int size) : IEquatable<Key>
        {
            public int Size { get; } = size;

            public static Key operator +(Key a, Key b) => new(Tools.Log(1));

            public static Key operator ++(Key key) => new(Tools.Log(1));

            public static Key operator -(Key key) => new(Tools.Log(1));

            public static explicit operator int(Key key) => Tools.Log(1);

            public void Deconstruct(out int a, out int b) => a = b = Tools.Log(1);

            public bool Equals(Key? other) => Tools.Log(1) == 1;

            public override bool Equals(object? obj) => obj is Key Other && Equals(Other);

            public override int GetHashCode() => Tools.Log(1);

            public override string ToString() => $"{Tools.Log(1)}";
        }

        public struct Point
        {
            public int X { get; set; }
        }

        public sealed class Row
        {
            public int Count => 1;

            public int this[int index] { get => index; set => Tools.Log(value); }
        }

        public readonly struct Meter(int size)
        {
            public int Size { get; } = size;

            public static implicit operator Meter(int size) => new(Tools.Log(size));
        }

        /// <unverified/>
        public class Generated(int size)
        {
            public int Size { get; } = Tools.Log(size);
        }

        public class Plain(int size)
        {
            public int Size { get; } = size;
        }

        public class Based() : Plain(Tools.Log(1))
        {
        }

        public class Rebased() : Coded()
        {
        }

        public sealed record Pair(Key First, int Second);

        public class Opened
        {
        }

        public sealed record Node(Node? Next, Opened Value);

        public sealed class Custom : IEnumerable<int>
        {
            public IEnumerator<int> GetEnumerator() => throw new NotSupportedException();

            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        }

        """;

    [Test]
    [Category("Collections")]
    public void TestCalls()
    {
        const string Source = Header + """
            public sealed record Item(int Size);

            public sealed class Box
            {
                private readonly int[] Values = [1, 2];
                private int Calls;

                /// <nothrow/>
                public Box(IEnumerable<int> items) => Calls = items.Count();

                /// <nothrow/>
                public int Count => Calls;

                /// <nothrow/>
                public int CountOwn() => Tools.CountPositive(Values);

                /// <nothrow/>
                public int Register(IEnumerable<int> items)
                {
                    Calls = items.Count();

                    return Calls;
                }

                /// <nothrow/>
                public int RegisterOwn() => Register(Values);
            }

            public static class Tools
            {
                /// <nothrow/>
                public static int CountPositive(IEnumerable<int> items) => items.Count(p => p > 0);

                /// <precondition cref="ArgumentException" condition="items.Any()"/>
                /// <nothrow/>
                public static int GetFirst(IEnumerable<int> items) => items.First();

                /// <nothrow/>
                public static int CountReversed(IEnumerable<int> items) => CountPositive(items.Reverse());

                /// <nothrow/>
                public static bool HasPositive(this IEnumerable<int> items) => CountPositive(items) > 0;

                /// <nothrow/>
                /// <postcondition condition="result == items.Count()"/>
                public static int Measure(IEnumerable<int> items)
                {
                    int Result = items.Count();

                    return Result;
                }

                /// <nothrow/>
                public static List<int> KeepPositive(IEnumerable<int> items)
                {
                    List<int> Result = [];

                    foreach (int Item in items)
                        if (Item > 0)
                            Result.Add(Item);

                    return Result;
                }

                /// <nothrow/>
                public static int[] Fill(IEnumerable<int> items, ref int last)
                {
                    int[] Result = new int[2];
                    HashSet<int> Known = new();
                    Dictionary<int, Item> Table = new();

                    foreach (int Value in items)
                    {
                        if (Known.Add(Value))
                            Table[Value] = new Item(Value);

                        last = Value;
                        Result[0] = Value;
                    }

                    return Result;
                }
            }

            public static class Program
            {
                /// <nothrow/>
                /// <precondition cref="ArgumentException" condition="Tools.CountPositive(values) == 0"/>
                /// <postcondition condition="result == 0"/>
                public static int CountNone(int[] values) => Tools.CountPositive(values);

                /// <nothrow/>
                public static void Run(List<int> list, IReadOnlyList<int> view)
                {
                    int[] Values = [1, -2, 3];

                    if (Tools.GetFirst(Values) != 1 || Tools.GetFirst(Values.Select(p => p > 0 ? 2 : 0)) != 2)
                        Fail();

                    Values[0] = -1;

                    if (Tools.GetFirst(Values) != -1)
                        Fail();

                    int Last = 0;
                    bool HasPositive = Values.HasPositive();
                    int Direct = Tools.CountPositive(list);
                    int Projected = Tools.CountPositive(list.Select(p => 1));
                    int Reversed = Tools.CountReversed(Values);
                    List<int> Kept = Tools.KeepPositive(list);
                    int[] Filled = Tools.Fill(list, ref Last);
                    Box Created = new(list);
                    List<int> Viewed = Tools.KeepPositive(view);
                }

                /// <nothrow/>
                /// <postcondition condition="result == values.Length"/>
                public static int MeasureAll(int[] values) => Tools.Measure(values);

                /// <precondition cref="ArgumentException" condition="false"/>
                /// <nothrow/>
                public static void Fail()
                {
                }
            }
            """;

        TranslationResult Result = Translate(Source, "SampleMutableSequences");

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }

    // The call reads the elements before the rest of the expression changes them.
    [Test]
    [Category("Collections")]
    public void TestOrder()
    {
        TranslationResult Result = TranslateCall("list.Clear(); list.Add(1); int n = Tools.Size(list) * 10 + Tools.Grow(list); if (n != 10) Fail();", """
            /// <nothrow/>
            /// <postcondition condition="result == 0"/>
            /// <postcondition condition="list.Count == 2"/>
            public static int Grow(List<int> list)
            {
                list.Clear();
                list.Add(1);
                list.Add(2);
                return 0;
            }

            /// <nothrow/>
            public static int Size(IEnumerable<int> items) => items.Count() < 5 ? items.Count() : 5;
            """, types: string.Empty);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }

    // The elements are those at the call, and nothing more is known.
    [TestCase("Values[0] = -1; if (Tools.GetFirst(Values) != 1) Fail();", TestName = "An element changes before the call.")]
    [TestCase("if (Tools.Count(list) != 3) Fail();", TestName = "The elements of a parameter.")]
    [TestCase("int[]? Null = list.Count > 5 ? null : Values; int n = Tools.Count(Null!);", TestName = "An array that can be null.")]
    [Category("Collections")]
    public void TestNotProved(string statements)
    {
        TranslationResult Result = TranslateCall(statements, method: string.Empty, types: string.Empty);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.EqualTo(4), Output);
        Assert.That(Output, Does.Contain(" verified, 1 error"));
    }

    // Methods that can change the collection while they read it.
    [TestCase("foreach (int v in items) Log(v);", "Run calls Log(v)")]
    [TestCase("Shared[0] = items.Count();", "Run changes Shared[0]")]
    [TestCase("Shared[0]++;", "Run changes Shared[0]")]
    [TestCase("Shared[0] += 1;", "Run changes Shared[0]")]
    [TestCase("(Shared[0], int n) = (1, 2);", "Run changes (Shared[0], int n)")]
    [TestCase("int[] alias = Shared; alias[0] = 1;", "Run changes alias[0]")]
    [TestCase("int[] own = [1]; own = Shared; own[0] = 1;", "Run changes own[0]")]
    [TestCase("int[] own = [1]; Get(out own); own[0] = 1;", "Run calls Get(out own)")]
    [TestCase("int[] own = items.Any() ? Shared : [1]; own[0] = 1;", "Run changes own[0]")]
    [TestCase("int[][] own = [Shared]; own[0][0] = 1;", "Run changes own[0][0]")]
    [TestCase("List<int[]> own = [Shared]; own[0][0] = 1;", "Run changes own[0][0]")]
    [TestCase("ref int r = ref Shared[0]; r = 1;", "Run contains r = ref Shared[0]")]
    [TestCase("Span<int> span = Shared; span[0] = 1;", "Run changes span[0]")]
    [TestCase("SharedList.Add(1);", "Run calls SharedList.Add(1)")]
    [TestCase("SharedList[0] = 1;", "Run changes SharedList[0]")]
    [TestCase("List<int> alias = SharedList; alias.Clear();", "Run calls alias.Clear()")]
    [TestCase("Collection<int> view = new(SharedList); view.Add(1);", "Run calls view.Add(1)")]
    [TestCase("List<int> own = []; own.CopyTo(Shared);", "Run calls own.CopyTo(Shared)")]
    [TestCase("Array.Clear(Shared);", "Run calls Array.Clear(Shared)")]
    [TestCase("Action change = () => Shared[0] = 1; change();", "Run changes Shared[0]")]
    [TestCase("SharedAction();", "Run calls SharedAction()")]
    [TestCase("Change(); void Change() => Shared[0] = 1;", "Run calls Change()")]
    [TestCase("Action change = Change; void Change() => Shared[0] = 1;", "Run uses the method Change")]
    [TestCase("int n = items.Select(p => Log(p)).Count();", "Run calls Log(p)")]
    [TestCase("int n = items.Count(Predicate);", "Run calls items.Count(Predicate)")]
    [TestCase("int n = new Coded().Size;", "Run calls the constructor of Coded, which has code")]
    [TestCase("int n = new Initialized().Size;", "Run calls Tools.Log(1)")]
    [TestCase("int n = new Derived().Size;", "Run calls the constructor of Coded, which has code")]
    [TestCase("Holder h = new() { Items = { 1 } };", "Run calls 1")]
    [TestCase("Holder h = new(); h.Checked = 1;", "Run changes h.Checked")]
    [TestCase("int n = new Holder().Counted;", "Run reads new Holder().Counted")]
    [TestCase("HashSet<Key> set = new(); set.Add(new Key(1));", "Run calls new(), which can run a method of Sample.Key such as Equals")]
    [TestCase("List<Key> own = []; bool b = own.Contains(new Key(1));", "Run calls own.Contains(new Key(1)), which can run a method of Sample.Key such as Equals")]
    [TestCase("string s = $\"{new Key(1)}\";", "Run calls the ToString method of Sample.Key in {new Key(1)}")]
    [TestCase("string s = \"a\" + new Key(1);", "Run calls the ToString method of Sample.Key in \"a\" + new Key(1)")]
    [TestCase("Key k = new Key(1) + new Key(2);", "Run uses the operator of new Key(1) + new Key(2)")]
    [TestCase("int n = (int)new Key(1);", "Run uses the operator of (int)new Key(1)")]
    [TestCase("(int a, int b) = new Key(1);", "Run calls the Deconstruct method in (int a, int b) = new Key(1)")]
    [TestCase("foreach (int v in new Custom()) { }", "Run enumerates new Custom()")]
    [TestCase("Func<int> late = () => items.Count();", "Run uses a sequence parameter in () => items.Count()")]
    [TestCase("lock (Shared) { }", "Run contains lock (Shared) { }")]
    [TestCase("Changed += () => { };", "Run contains Changed += () => { }")]
    [TestCase("Dictionary<int, int> own = new(); _ = own.TryGetValue(1, out Shared[0]);", "Run changes Shared[0]")]
    [TestCase("Point p = new() { X = 1 }; Point r = p with { X = 2 };", "Run creates p with { X = 2 }")]
    [TestCase("bool b = new Key(1) is (1, 2);", "Run calls the Deconstruct method in (1, 2)")]
    [TestCase("int n = new Row()[^1];", "Run reads new Row()[^1]")]
    [TestCase("Row row = new(); row[0] = 1;", "Run changes row[0]")]
    [TestCase("bool b = items.Contains(1, SharedComparer);", "Run calls items.Contains(1, SharedComparer)")]
    [TestCase("HashSet<int> set = new(SharedComparer);", "Run creates new(SharedComparer)")]
    [TestCase("List<int> own = new(new Custom());", "Run creates new(new Custom())")]
    [TestCase("string s = \"a\"; s += new Key(1);", "Run calls the ToString method of Sample.Key in s += new Key(1)")]
    [TestCase("Key k = new Key(1); k += new Key(1);", "Run uses the operator of k += new Key(1)")]
    [TestCase("Key k = new Key(1); k++;", "Run uses the operator of k++")]
    [TestCase("Key k = -new Key(1);", "Run uses the operator of -new Key(1)")]
    [TestCase("foreach (Meter m in items) { }", "Run converts the elements of items")]
    [TestCase("foreach ((int a, int b) in new Key[] { new(1) }) { }", "Run converts the elements of new Key[] { new(1) }")]
    [TestCase("SharedList.Capacity = 1;", "Run changes SharedList.Capacity")]
    [TestCase("Holder h = new(); h.Replaceable = 1;", "Run changes h.Replaceable")]
    [TestCase("SharedList[^1] = 1;", "Run changes SharedList[^1]")]
    [TestCase("List<int> own = []; bool b = own.Equals(new Key(1));", "Run calls own.Equals(new Key(1)), which can run a method of System.Collections.Generic.List<int> such as Equals")]
    [TestCase("int n = new Based().Size;", "Run calls Tools.Log(1)")]
    [TestCase("int n = new Rebased().Size;", "Run calls the constructor of Coded, which has code")]
    [TestCase("int[] own = [1]; Span<int> span = own; span.Clear();", "Run calls span.Clear()")]
    [TestCase("List<int> own = new(SharedList); List<int> alias = own; alias.Add(1);", "Run calls alias.Add(1)")]
    [TestCase("List<int> own; own = SharedList; own.Add(1);", "Run calls own.Add(1)")]
    [TestCase("Dictionary<Key, int> own = null!; int n = own[new Key(1)];", "Run calls own[new Key(1)], which can run a method of Sample.Key such as Equals")]
    [TestCase("Dictionary<Key, int> own = null!; own[new Key(1)] = 1;", "Run changes own[new Key(1)]")]
    [TestCase("bool b = object.Equals(new Key(1), null);", "Run calls object.Equals(new Key(1), null)")]
    [TestCase("string? s = new Key(1).ToString();", "Run calls new Key(1).ToString()")]
    [TestCase("Dictionary<int, Key> own = new(); bool b = own.ContainsValue(new Key(1));", "Run calls own.ContainsValue(new Key(1)), which can run a method of Sample.Key such as Equals")]
    [TestCase("HashSet<Pair> own = new();", "Run calls new(), which can run a method of Sample.Pair such as Equals")]
    [TestCase("HashSet<(int, Key)> own = new();", "Run calls new(), which can run a method of (int, Sample.Key) such as Equals")]
    [TestCase("HashSet<Opened> own = new();", "Run calls new(), which can run a method of Sample.Opened such as Equals")]
    [TestCase("HashSet<Node> own = new();", "Run calls new(), which can run a method of Sample.Node such as Equals")]
    public void TestRejectedBody(string statements, string cause)
    {
        TranslationResult Result = TranslateCall("Tools.Run(Values);", $$"""
            public static event Action? Changed;

            public static Action SharedAction { get; set; } = () => { };

            public static IEqualityComparer<int> SharedComparer { get; } = EqualityComparer<int>.Default;

            /// <nothrow/>
            public static void Run(IEnumerable<int> items)
            {
                {{statements}}
            }
            """, CodeTypes);

        Assert.That(GetMessages(Result), Does.Contain($"CAWD5030: The argument Values of the sequence parameter items can change during the call: {cause}."));
    }

    [TestCase("public static async Task Run(IEnumerable<int> items) { int n = items.Count(); await Task.Yield(); }", "Run is async")]
    [TestCase("/// <unverified/>\npublic static void Run(IEnumerable<int> items) { }", "Run is generated or unverified")]
    [TestCase("public static Func<int> Run(IEnumerable<int> items) => () => items.Count();", "Run uses a sequence parameter in () => items.Count()")]
    [TestCase("public static Func<int> Run(IEnumerable<int> items) => Late(items); public static Func<int> Late(IEnumerable<int> items) => () => items.Count();", "Run calls a method that is not read-only: Late uses a sequence parameter in () => items.Count()")]
    [TestCase("public static void Run(IEnumerable<int> items) { int n = Total(items); } public static int Total(IEnumerable<int> items) { int n = items.Count(); return n; }", "Run calls Total(items)")]
    [TestCase("public static extern Func<int> Run(IEnumerable<int> items);", "Run has no body")]
    [TestCase("public static Func<int> Run(IEnumerable<int> items) { int n = Tools.CountLate(items); return () => 1; } public static int CountLate(IEnumerable<int> items) { Shared[0] = 1; return items.Count(); }", "Run calls Tools.CountLate(items)")]
    public void TestRejectedMethod(string method, string cause)
    {
        string Variable = method.Contains("Task Run", StringComparison.Ordinal) ? "Task t = " : method.Contains("void Run", StringComparison.Ordinal) ? string.Empty : "Func<int> f = ";
        TranslationResult Result = TranslateCall($"{Variable}Tools.Run(Values);", method, types: string.Empty);

        Assert.That(GetMessages(Result), Does.Contain($"CAWD5030: The argument Values of the sequence parameter items can change during the call: {cause}."));
    }

    [TestCase("int n = new Shape().Area(Values);", "Values", "can change during the call: Area can be overridden, or is an override")]
    [TestCase("int n = new Disk().Size(Values);", "Values", "can change during the call: Size implements a method of an interface")]
    [TestCase("Keeper k = new(Values);", "Values", "can change during the call: the constructor of Keeper calls the constructor of Keeper, which keeps a sequence parameter")]
    [TestCase("int n = Tools.Add(Values, Tools.Log(1));", "Values", "can change before the call: Tools.Log(1) is evaluated after it")]
    [TestCase("Sized s = new(Values) { Label = Tools.Log(1) };", "Values", "can change before the call: { Label = Tools.Log(1) } is evaluated after it")]
    [TestCase("int Limit = 0; Limit++; int n = Tools.Count(Values.Where(p => p > Limit));", "Values.Where(p => p > Limit)", "has a lambda that reads mutable state or has effects")]
    [TestCase("int n = Tools.Store(Shape.View);", "Shape.View", "can change during the call: Store changes Shape.Total")]
    [TestCase("Queue<IEnumerable<int>> Queue = new(); int n = Tools.Count(Queue.Peek());", "Queue.Peek()", "is not an array, a framework collection, a LINQ chain or a sequence parameter")]
    public void TestRejectedCall(string statements, string argument, string reason)
    {
        TranslationResult Result = TranslateCall(statements, method: string.Empty, CodeTypes);

        Assert.That(GetMessages(Result), Does.Contain($"CAWD5030: The argument {argument} of the sequence parameter items {reason}."));
    }

    [TestCase("public sealed class Made { private readonly int Size = Tools.Log(1); /// <nothrow/>\npublic Made(IEnumerable<int> items) { } }", "calls Tools.Log(1)")]
    [TestCase("public sealed class Made { /// <nothrow/>\npublic Made(IEnumerable<int> items) : this(Tools.Log(1)) { } /// <nothrow/>\npublic Made(int size) { } }", "calls the constructor of Made, which has code")]
    [TestCase("public sealed class Made : Coded { /// <nothrow/>\npublic Made(IEnumerable<int> items) { } }", "calls the constructor of Coded, which has code")]
    [TestCase("public sealed class Made : Plain { /// <nothrow/>\npublic Made(IEnumerable<int> items) : base(Tools.Log(1)) { } }", "calls Tools.Log(1)")]
    [TestCase("public sealed class Made(IEnumerable<int> items) : Plain(Tools.Log(1)) { public int Total { get; } = items.Count(); }", "calls Tools.Log(1)")]
    [TestCase("public sealed class Made(IEnumerable<int> items) { public int Total { get; } = Tools.Log(items.Count()); }", "calls Tools.Log(items.Count())")]
    [TestCase("public sealed class Made : Generated { /// <nothrow/>\npublic Made(IEnumerable<int> items) : base(1) { } }", "calls the constructor of Generated, whose code is not known")]
    [TestCase("public sealed record Made(IEnumerable<int> Items);", "calls the constructor of Made, which keeps a sequence parameter")]
    [TestCase("public sealed class Made { /// <nothrow/>\npublic Made(IEnumerable<int> items) => Tools.Shared[0] = 1; }", "changes Tools.Shared[0]")]
    public void TestRejectedConstructor(string type, string cause)
        => Assert.That(GetMessages(TranslateConstructor(type)), Does.Contain($"CAWD5030: The argument Values of the sequence parameter {(type.Contains("Items", StringComparison.Ordinal) ? "Items" : "items")} can change during the call: the constructor of Made {cause}."));

    [TestCase("public sealed class Made { private readonly int Size; /// <nothrow/>\npublic Made(IEnumerable<int> items) { Size = items.Count(); } }")]
    [TestCase("public sealed class Made : Plain { /// <nothrow/>\npublic Made(IEnumerable<int> items) : base(1) { } }")]
    [TestCase("public sealed class Made(IEnumerable<int> items) : Plain(items.Count()) { public int Total { get; } = items.Count(); }")]
    [TestCase("public sealed class Made : Endless { /// <nothrow/>\npublic Made(IEnumerable<int> items) { } }")]
    [TestCase("public sealed class Made : Empty { /// <nothrow/>\npublic Made(IEnumerable<int> items) { } }")]
    public void TestAcceptedConstructor(string type)
        => Assert.That(GetMessages(TranslateConstructor(type)), Has.None.StartsWith("CAWD5030"));

    // An immutable collection is accepted by any method, and the same method accepts an array if it only assigns a field.
    [TestCase("ImmutableArray<int> Fixed = [1]; int n = Tools.Log(1) + Tools.Later(Fixed);")]
    [TestCase("int n = Tools.Store(Values);")]
    [TestCase("int n = Tools.Use(Values, Values.Length, \"a\");")]
    [TestCase("int n = Tools.Use(list, list.Count, null);")]
    public void TestAccepted(string statements)
    {
        TranslationResult Result = TranslateCall(statements, """
            public static int Later(IEnumerable<int> items)
            {
                Log(1);
                return items.Count();
            }

            /// <nothrow/>
            public static int Use(IEnumerable<int> items, int count, string? name)
            {
                string Text = name ?? string.Empty;
                HashSet<string> Names = new(StringComparer.Ordinal);
                Dictionary<string, List<int>> Table = new();
                List<int> Copy = [.. items.Where(p => p > 0)];
                int[] Sizes = new int[3];
                (int Low, int High) = (0, 1);
                Mark First = new(1) { Label = "x" };
                Mark Second = First with { Size = 2 };

                for (int i = 0; i < Sizes.Length; i++)
                    Sizes[i] = i;

                foreach (int Item in items.Where(p => p > 1))
                {
                    if (Item == Low || !items.Contains(Item))
                        continue;

                    if (Names.Add($"{Text}{Item}"))
                        Copy.Add(Item);
                }

                Table["a"] = Copy;
                Copy = new List<int>();
                Copy.AddRange(items);
                Copy.Clear();

                int Kind = count switch
                {
                    0 => Low,
                    > 5 when Text.Length > 0 => High,
                    _ => First == Second ? 1 : First.Size,
                };

                return Kind;
            }
            """, """
            public sealed record Mark(int Size)
            {
                public string Label { get; init; } = string.Empty;
            }

            """);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
    }

    // Parts that cannot change the collection.
    [TestCase("Func<int, bool> f = IsPositive; int n = items.Count(IsPositive);")]
    [TestCase("HashSet<Chain> set = new(); set.Add(new Chain(null, [1])); set.Add(new Chain(null, [2]));")]
    [TestCase("HashSet<(int, string)> set = new(); set.Add((1, \"a\"));")]
    [TestCase("HashSet<Level> set = new(); set.Add(Level.Low);")]
    [TestCase("bool b = Level.Low.HasFlag(Level.High) || Enum.IsDefined(Level.Low);")]
    [TestCase("Chain a = new(null, [1]); bool b = a.Equals(a);")]
    [TestCase("System.Diagnostics.Debug.Assert(items.Count() >= 0);")]
    [TestCase("int? maybe = items.Count(); int n = maybe.GetValueOrDefault() + (maybe.HasValue ? maybe.Value : 0);")]
    [TestCase("string s = \"abc\"; char c = s[^1]; string t = nameof(items);")]
    [TestCase("int n = Down(items, 2) + Down(items, 3);")]
    [TestCase("int n = items.Positive;")]
    [TestCase("int n = items.CountAbove(1);")]
    [TestCase("int[] own; own = new int[2]; own[0] = 1; own = items.ToArray(); own[0] = 1;")]
    [TestCase("List<int> own = null!; own = items.ToList(); own.Add(1); own[0] = 2;")]
    public void TestAcceptedBody(string statements)
    {
        TranslationResult Result = TranslateCall("Tools.Run(Values); int n = Values.Positive + Values.CountAbove(2);", $$"""
            /// <nothrow/>
            public static void Run(IEnumerable<int> items)
            {
                {{statements}}
            }

            /// <nothrow/>
            public static bool IsPositive(int value) => value > 0;

            /// <nothrow/>
            public static int Down(IEnumerable<int> items, int depth) => depth > 0 ? Down(items, depth - 1) : items.Count();
            """, """
            public sealed record Chain(Chain? Next, int[] Sizes);

            [Flags]
            public enum Level
            {
                Low = 1,
                High = 2,
            }

            public static class Sequences
            {
                extension(IEnumerable<int> source)
                {
                    /// <nothrow/>
                    public int Positive => source.Count(p => p > 0);

                    /// <nothrow/>
                    public int CountAbove(int limit) => source.Count(p => p > limit);
                }
            }

            """);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
    }

    [Test]
    public void TestStateOfCall()
    {
        TranslationResult Result = TranslateCall("Func<int, bool> f = p => Tools.Count(Values) > p;", method: string.Empty, types: string.Empty);

        Assert.That(Result.UnsupportedFeature.Message, Is.EqualTo("CAWD5021: The lambda p => Tools.Count(Values) > p contains Values, which reads mutable state, has an effect, or is not supported in a lambda."));
    }

    private static TranslationResult TranslateConstructor(string type)
        => TranslateCall("Made m = new(Values);", method: string.Empty, $"{CodeTypes}public class Empty {{ }}\n\npublic class Endless {{ private readonly Endless Next = new(); }}\n\n{type.Replace("/// <nothrow/>", "\n/// <nothrow/>", StringComparison.Ordinal)}\n\n");

    // The other features that the rejected methods use can be unsupported too.
    private static string[] GetMessages(TranslationResult result)
        => [.. result.UnsupportedFeatures.Select(p => p.Message)];

    private static TranslationResult TranslateCall(string statements, string method, string types)
        => Translate($$"""
            {{Header}}
            using System.Threading.Tasks;

            public interface ISized
            {
                /// <nothrow/>
                int Size(IEnumerable<int> items);
            }

            public sealed class Disk : ISized
            {
                public int Size(IEnumerable<int> items) => items.Count();
            }

            public class Shape
            {
                public static int Total { get; set; }

                public static IReadOnlyList<int> View { get; } = new List<int>();

                /// <nothrow/>
                public virtual int Area(IEnumerable<int> items) => items.Count();
            }

            {{types}}
            public static class Tools
            {
                public static readonly int[] Shared = [1, 2, 3];

                public static readonly List<int> SharedList = [];

                public static readonly Func<int, bool> Predicate = p => p > 0;

                /// <nothrow/>
                public static int Log(int value)
                {
                    if (Shared.Length > 0)
                        Shared[0] = value;

                    return value;
                }

                /// <nothrow/>
                public static void Get(out int[] values) => values = Shared;

                /// <nothrow/>
                public static int Count(IEnumerable<int> items) => items.Count(p => p > 0);

                /// <precondition cref="ArgumentException" condition="items.Any()"/>
                /// <nothrow/>
                public static int GetFirst(IEnumerable<int> items) => items.First();

                /// <nothrow/>
                public static int Add(IEnumerable<int> items, int value) => value > 0 ? items.Count() : 0;

                /// <nothrow/>
                public static int Store(IEnumerable<int> items)
                {
                    Shape.Total = 1;
                    return items.Count();
                }

                {{method}}
            }

            public static class Program
            {
                /// <nothrow/>
                public static void Start(List<int> list)
                {
                    int[] Values = [1, 2, 3];

                    {{statements}}
                }

                /// <precondition cref="ArgumentException" condition="false"/>
                /// <nothrow/>
                public static void Fail()
                {
                }
            }
            """, "SampleMutableSequenceCall");

    private static TranslationResult Translate(string source, string assemblyName)
    {
        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(source)];
        CSharpCompilation Compilation = EndToEnd.CreateNetCompilation(assemblyName, Trees);
        Diagnostic[] ErrorList = [.. Compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error)];

        Assert.That(ErrorList, Is.Empty, "The program compiles.");

        return EndToEnd.Translate(Compilation, Trees);
    }
}
