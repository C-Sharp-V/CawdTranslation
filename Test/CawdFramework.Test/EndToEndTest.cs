namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// These tests translate programs with the framework embedded in the translation library, the output of the builder, and verify them with Dafny.
[TestFixture]
[Category("Builder")]
internal class EndToEndTest
{
    [Test]
    public void TestReferenceProgram()
    {
        ImmutableArray<SyntaxTree> Trees = EndToEnd.ReadSources(EndToEnd.ReferenceProgramFile);

        AssertVerifies(EndToEnd.CreateNetCompilation("Reference", Trees), Trees);
    }

    [Test]
    public void TestDataModelForNet()
    {
        ImmutableArray<SyntaxTree> Trees = EndToEnd.ReadSources(EndToEnd.DataModelDirectory);

        AssertVerifies(EndToEnd.CreateNetCompilation(EndToEnd.DataModelAssemblyName, Trees), Trees);
    }

    [Test]
    public void TestDataModelForNetStandard()
    {
        ImmutableArray<SyntaxTree> Trees = EndToEnd.ReadSources(EndToEnd.DataModelDirectory);

        AssertVerifies(EndToEnd.CreateNetStandardCompilation(EndToEnd.DataModelAssemblyName, Trees), Trees);
    }

    [Test]
    public void TestElementAssignments()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System.Collections.Generic;

            public static class Tables
            {
                /// <nothrow/>
                public static void Set(Dictionary<string, int> prices, List<int> counts)
                {
                    prices["a"] = 1;

                    if (counts.Count > 0 && counts[0] >= 0 && counts[0] < 1000)
                        counts[0] += 1;
                }
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];

        AssertVerifies(EndToEnd.CreateNetCompilation("Tables", Trees), Trees);
    }

    [Test]
    public void TestReadOnlyCollections()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;
            using System.Collections.Generic;

            public static class Views
            {
                /// <nothrow/>
                public static int Last(IReadOnlyList<int> list)
                    => list.Count > 0 ? list[list.Count - 1] : 0;

                /// <nothrow/>
                public static int Added(List<string> list)
                {
                    list.Clear();
                    list.Add("a");
                    IReadOnlyList<string> View = list;

                    if (View.Count != 1 || View[0] != "a")
                        throw new InvalidOperationException();

                    return View.Count;
                }

                /// <nothrow/>
                public static bool Has(IReadOnlyDictionary<string, int> table, Dictionary<string, int> prices, string key)
                {
                    IReadOnlyDictionary<string, int> View = prices;
                    return table.ContainsKey(key) && View.ContainsKey(key);
                }

                /// <nothrow/>
                public static int Distinct(SortedSet<string> names, IReadOnlySet<string> others)
                {
                    int Count = 0;

                    foreach (string Name in others)
                        if (Count < 1000)
                            Count++;

                    names.Clear();
                    return names.Count + Count;
                }
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];

        AssertVerifies(EndToEnd.CreateNetCompilation("Views", Trees), Trees);
    }

    [Test]
    public void TestMutableCollections()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;
            using System.Collections.Generic;

            public static class Queues
            {
                /// <nothrow/>
                public static int Drain(Queue<string> queue, Stack<int> stack)
                {
                    queue.Clear();
                    queue.Enqueue("a");
                    stack.Clear();

                    if (stack.Count != 0)
                        throw new InvalidOperationException();

                    return queue.Count;
                }

                /// <nothrow/>
                public static int First(IList<int> list, ICollection<string> names)
                {
                    names.Clear();
                    return list.Count > 0 && names.Count == 0 ? list[0] : 0;
                }

                /// <nothrow/>
                public static bool Keys(SortedDictionary<string, int> table, Dictionary<string, int> prices)
                {
                    int Count = 0;

                    foreach (string Key in prices.Keys)
                        if (Count < 1000)
                            Count++;

                    return table.ContainsKey("a") && table.Keys.Count >= 0 && Count >= 0;
                }
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];

        AssertVerifies(EndToEnd.CreateNetCompilation("Queues", Trees), Trees);
    }

    [Test]
    public void TestOtherCollections()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;
            using System.Collections.Concurrent;
            using System.Collections.Generic;
            using System.Collections.Immutable;
            using System.Collections.ObjectModel;

            public static class Others
            {
                /// <nothrow/>
                public static int Immutable(ImmutableList<string> names)
                {
                    ImmutableList<string> Empty = names.Clear();

                    if (Empty.Count != 0)
                        throw new InvalidOperationException();

                    return names.Count;
                }

                /// <nothrow/>
                public static int Views(ReadOnlyCollection<int> view, ObservableCollection<string> items)
                {
                    items.Clear();
                    items.Add("a");
                    return view.Count > 0 ? view[0] : items.Count;
                }

                /// <nothrow/>
                public static bool Tables(ConcurrentDictionary<string, int> table, ImmutableDictionary<string, int> prices, IReadOnlyDictionary<string, int> view)
                    => table.ContainsKey("a") || prices.ContainsKey("b") || view.ContainsKey("c");

                /// <nothrow/>
                public static ImmutableList<int> Create()
                    => ImmutableList.Create<int>();
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];

        AssertVerifies(EndToEnd.CreateNetCompilation("Others", Trees), Trees);
    }

    [Test]
    public void TestDerivedFromFrameworkClasses()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System.Collections.Generic;
            using System.IO;
            using System.Text;

            public sealed class EmptyStream : Stream
            {
                public override bool CanRead => true;

                public override bool CanSeek => false;

                public override bool CanWrite => false;

                public override long Length => 0;

                public override long Position { get => 0; set { } }

                public override void Flush() { }

                public override int Read(byte[] buffer, int offset, int count) => 0;

                public override long Seek(long offset, SeekOrigin origin) => 0;

                public override void SetLength(long value) { }

                public override void Write(byte[] buffer, int offset, int count) { }
            }

            public sealed class NullWriter : TextWriter
            {
                public override Encoding Encoding => Encoding.UTF8;
            }

            public sealed class LengthComparer : Comparer<string>
            {
                public override int Compare(string? x, string? y) => 0;
            }

            public sealed class SameComparer : EqualityComparer<string>
            {
                public override bool Equals(string? x, string? y) => true;

                public override int GetHashCode(string obj) => 0;
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];

        AssertVerifies(EndToEnd.CreateNetCompilation("Derived", Trees), Trees);
    }

    [Test]
    public void TestValueTypes()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;
            using System.Numerics;

            public static class Values
            {
                /// <nothrow/>
                public static long Durations()
                {
                    TimeSpan Hour = TimeSpan.FromHours(1);
                    TimeSpan Two = Hour + Hour;

                    if (Two.Ticks != 72_000_000_000L || Two.Hours != 2 || Two < Hour)
                        throw new InvalidOperationException();

                    return Two.Ticks;
                }

                /// <nothrow/>
                public static int Dates()
                {
                    DateTime Date = new DateTime(2024, 2, 29);

                    if (Date.Year != 2024 || Date.Month != 2 || Date.Day != 29 || Date.Hour != 0)
                        throw new InvalidOperationException();

                    DateOnly Day = DateOnly.FromDayNumber(100);
                    DateOnly Next = Day.AddDays(1);
                    return Next > Day ? 1 : 0;
                }

                /// <nothrow/>
                public static bool Times(TimeOnly time)
                {
                    TimeSpan Zero = default;
                    return Zero == TimeSpan.FromTicks(0) && time.Add(TimeSpan.FromHours(24)) == time;
                }

                /// <nothrow/>
                public static BigInteger Numbers(BigInteger x)
                {
                    BigInteger Sum = x + 1;
                    Int128 Wrapped = Int128.MaxValue + Int128.One;

                    if (Wrapped != Int128.MinValue || Sum - x != BigInteger.One)
                        throw new InvalidOperationException();

                    return Sum;
                }

                /// <nothrow/>
                public static bool Ids(Guid a, Guid b)
                    => a == b || a != default;
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];

        AssertVerifies(EndToEnd.CreateNetCompilation("Values", Trees), Trees);
    }

    [Test]
    public void TestStringRangesInLambdas()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;

            public class Person
            {
                public string Name { get; init => field = value.Length > 20 ? value[..20] : value; } = "unnamed";

                /// <nothrow/>
                public static Func<string, char> Last()
                    => t => t.Length > 0 ? t[^1] : 'a';
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];

        AssertVerifies(EndToEnd.CreateNetCompilation("People", Trees), Trees);
    }

    [Test]
    public void TestFrameworkStructureDefaults()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System.Collections.Immutable;
            using System.Threading;

            public class Batch
            {
                private ImmutableArray<int> Items;

                /// <nothrow/>
                public bool IsEmpty()
                {
                    CancellationToken Token = default;
                    return Items.IsDefault || Items.Length == 0;
                }
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];

        AssertVerifies(EndToEnd.CreateNetCompilation("Batches", Trees), Trees);
    }

    [Test]
    public void TestDifferentAnnotations()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System.Collections.Generic;

            public interface IFormatter
            {
                /// <nothrow/>
                string? Format(string? text);

                /// <nothrow/>
                int Use(string text);
            }

            public class NameComparer : IEqualityComparer<string?>
            {
                /// <nothrow/>
                public bool Equals(string? x, string? y) => x == y;

                /// <nothrow/>
                public int GetHashCode(string obj) => obj.Length;
            }

            public class Formatter : IFormatter
            {
                public string Format(string? text) => text ?? "none";

                public int Use(string? text) => text is null ? 0 : 1;

                /// <nothrow/>
                public static int UseNull(Formatter formatter) => formatter.Use(null);
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];

        AssertVerifies(EndToEnd.CreateNetCompilation("Formatters", Trees), Trees);
    }

    [Test]
    public void TestDifferentAnnotationsOfAccessors()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            public interface INamed
            {
                string? Name { get; }

                /// <nothrow/>
                string Label { set; }
            }

            public class Shape : INamed
            {
                private string? LabelValue;

                public string Name => "shape";

                /// <nothrow/>
                public string? Label { set { LabelValue = value; } }

                /// <nothrow/>
                public static int Length(Shape shape) => shape.Name.Length;

                /// <nothrow/>
                public static bool HasName(INamed named) => named.Name != null;

                /// <nothrow/>
                public static void Clear(Shape shape)
                {
                    shape.Label = null;
                }
            }

            public class Base
            {
                /// <nothrow/>
                public virtual string? Describe
                {
                    get
                    {
                        string? Text = null;
                        return Text;
                    }
                }
            }

            public class Derived : Base
            {
                /// <nothrow/>
                public override string Describe
                {
                    get
                    {
                        string Text = "derived";
                        return Text;
                    }
                }
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];

        AssertVerifies(EndToEnd.CreateNetCompilation("Shapes", Trees), Trees);
    }

    [Test]
    public void TestWidenedGetter()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            public interface INamed
            {
                string Name { get; }
            }

            public class Shape : INamed
            {
                public string? Name => null;
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];
        TranslationResult Result = EndToEnd.Translate(EndToEnd.CreateNetCompilation("Shapes", Trees), Trees);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        // The interface promises a name, which the getter doesn't give: Dafny reports it in the dispatcher function.
        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.Not.Zero);
        Assert.That(Output, Does.Contain("because it might be null"));
    }

    [Test]
    public void TestNarrowedParameterWithoutDisallowNull()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            public interface ICounter
            {
                int Count(string? text);
            }

            public class Counter : ICounter
            {
                public int Count(string text) => text.Length;
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];
        TranslationResult Result = EndToEnd.Translate(EndToEnd.CreateNetCompilation("Counters", Trees), Trees);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        // The interface allows null, which the method doesn't accept: Dafny reports it in the dispatcher.
        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.Not.Zero);
        Assert.That(Output, Does.Contain("because it might be null"));
    }

    [Test]
    public void TestDerivedFromDerivableCollection()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;
            using System.Collections.Generic;

            public sealed class MemberDictionary() : Dictionary<string, List<string>>(StringComparer.Ordinal);

            public static class Members
            {
                /// <nothrow/>
                public static bool Fill(MemberDictionary members)
                {
                    if (!members.ContainsKey("a"))
                        members.Add("a", new List<string>());

                    return members.ContainsKey("a") && members.Count >= 0;
                }
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];

        AssertVerifies(EndToEnd.CreateNetCompilation("Members", Trees), Trees);
    }

    [Test]
    public void TestDerivedFromList()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System.Collections.Generic;

            public class NameList : List<string>
            {
                /// <nothrow/>
                public void Replace(string name, string other)
                {
                    Add(name);
                    this[Count - 1] = other;
                    RemoveAt(Count - 1);
                }
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];

        AssertVerifies(EndToEnd.CreateNetCompilation("Names", Trees), Trees);
    }

    [Test]
    public void TestDerivedFromListPrecondition()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System.Collections.Generic;

            public class NameList : List<string>
            {
                /// <nothrow/>
                public void RemoveFirst()
                {
                    RemoveAt(0);
                }
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];
        TranslationResult Result = EndToEnd.Translate(EndToEnd.CreateNetCompilation("Names", Trees), Trees);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        // The list can be empty: the precondition of RemoveAt, copied from the model of List<T>, is not proved.
        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.Not.Zero);
        Assert.That(Output, Does.Contain("a precondition for this call could not be proved"));
    }

    [Test]
    public void TestBaseConstructorGuarantees()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;
            using System.Collections.Generic;

            /// <postcondition condition="Count == 0"/>
            public class Names() : List<string>;

            public class NameList : List<string>
            {
                /// <precondition condition="capacity &gt;= 0" cref="System.ArgumentOutOfRangeException"/>
                /// <postcondition condition="Count == 1"/>
                public NameList(string name, int capacity) : base(capacity)
                {
                    Add(name);
                }
            }

            /// <postcondition condition="Count == 0 &amp;&amp; !ContainsKey(&quot;a&quot;)"/>
            public sealed class MemberDictionary() : Dictionary<string, List<string>>(StringComparer.Ordinal);

            public static class Creations
            {
                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Create()
                {
                    // A creation can modify any object, so each fact is checked right after its creation.
                    Names Empty = new();
                    bool IsEmpty = Empty.Count == 0;
                    NameList One = new("a", 10);
                    bool HasOne = One.Count == 1;
                    MemberDictionary Members = new();

                    return IsEmpty && HasOne && Members.Count == 0 && !Members.ContainsKey("a");
                }
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];

        AssertVerifies(EndToEnd.CreateNetCompilation("Creations", Trees), Trees);
    }

    [Test]
    public void TestBaseConstructorPrecondition()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System.Collections.Generic;

            public class NameList : List<string>
            {
                public NameList(int capacity) : base(capacity - 1)
                {
                }
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];
        TranslationResult Result = EndToEnd.Translate(EndToEnd.CreateNetCompilation("Names", Trees), Trees);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        // The argument can be negative, or overflow: the precondition of the constructor of List<T>, copied from its model, is not proved.
        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.Not.Zero);
        Assert.That(Output, Does.Contain("a precondition for this call could not be proved"));
    }

    [Test]
    public void TestDerivedFromCollectionAndHashSet()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System.Collections.Generic;
            using System.Collections.ObjectModel;

            public class Items : Collection<string>
            {
                /// <nothrow/>
                /// <postcondition condition="result"/>
                public bool Fill()
                {
                    Clear();
                    Add("a");
                    Insert(0, "b");
                    this[1] = "c";
                    RemoveAt(0);
                    return Count == 1 && IndexOf("c") < 1;
                }
            }

            /// <postcondition condition="Count == 0"/>
            public class TagSet() : HashSet<string>
            {
                /// <nothrow/>
                /// <postcondition condition="result"/>
                public bool Fill(string tag, string other)
                {
                    Clear();
                    bool IsAdded = Add(tag);
                    bool IsAddedAgain = Add(tag);
                    bool HasOther = Remove(other);
                    return IsAdded && !IsAddedAgain && !Contains(other) && Count <= 1;
                }
            }

            public static class Sets
            {
                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Create(string tag)
                {
                    TagSet Tags = new();
                    bool IsEmpty = Tags.Count == 0 && !Tags.Contains(tag);
                    Tags.Add(tag);
                    IReadOnlySet<string> View = Tags;
                    return IsEmpty && View.Contains(tag) == Tags.Contains(tag) && Tags.Contains(tag);
                }
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];

        AssertVerifies(EndToEnd.CreateNetCompilation("Sets", Trees), Trees);
    }

    [Test]
    public void TestDerivedFromCollectionPrecondition()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System.Collections.ObjectModel;

            public class Items : Collection<string>
            {
                /// <nothrow/>
                public void InsertSecond(string item)
                {
                    Insert(1, item);
                }
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];
        TranslationResult Result = EndToEnd.Translate(EndToEnd.CreateNetCompilation("Items", Trees), Trees);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        // The collection can be empty: the precondition of Insert, copied from the model of Collection<T>, is not proved.
        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.Not.Zero);
        Assert.That(Output, Does.Contain("a precondition for this call could not be proved"));
    }

    [Test]
    public void TestQueueStackAndDictionaryContracts()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System.Collections.Generic;

            public static class Containers
            {
                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Queue(Queue<int> queue)
                {
                    queue.Clear();
                    queue.Enqueue(1);
                    queue.Enqueue(2);
                    int First = queue.Dequeue();
                    bool HasNext = queue.TryPeek(out int Next);
                    return First == 1 && HasNext && Next == 2 && queue.Peek() == 2 && queue.Count == 1;
                }

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Stack(Stack<int> stack)
                {
                    stack.Clear();
                    stack.Push(1);
                    stack.Push(2);
                    int Top = stack.Pop();
                    bool HasNext = stack.TryPop(out int Next);
                    bool IsEmpty = !stack.TryPeek(out int Last);
                    return Top == 2 && HasNext && Next == 1 && IsEmpty && stack.Count == 0;
                }

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Sorted(SortedDictionary<string, int> table, SortedList<string, int> list, string key, string other)
                {
                    table.Clear();
                    table.Add(key, 1);
                    table[other] = 2;
                    bool HasBoth = table.ContainsKey(key) && table.ContainsKey(other) && table.Count <= 2;
                    list.Clear();
                    list.Add(key, 1);
                    int Index = list.IndexOfKey(key);
                    return HasBoth && Index == 0 && list.GetValueAtIndex(Index) == 1 && list.Count == 1;
                }

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Ordered(OrderedDictionary<string, int> table, string key, string other)
                {
                    table.Clear();
                    table.Add(key, 1);
                    bool IsAdded = table.TryAdd(other, 2, out int Index);
                    KeyValuePair<string, int> First = table.GetAt(0);
                    return table.Count == (IsAdded ? 2 : 1) && First.Value == 1 && table.IndexOf(key) >= 0 && (!IsAdded || Index == 1);
                }
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];

        AssertVerifies(EndToEnd.CreateNetCompilation("Containers", Trees), Trees);
    }

    [Test]
    public void TestQueuePrecondition()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System.Collections.Generic;

            public static class Queues
            {
                /// <nothrow/>
                public static int First(Queue<int> queue)
                    => queue.Dequeue();
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];
        TranslationResult Result = EndToEnd.Translate(EndToEnd.CreateNetCompilation("Queues", Trees), Trees);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        // The queue can be empty: the precondition of Dequeue, which throws InvalidOperationException on an empty queue, is not proved.
        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.Not.Zero);
        Assert.That(Output, Does.Contain("a precondition for this call could not be proved"));
    }

    [Test]
    public void TestNullableTypeParameter()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System.Collections.Immutable;

            public static class Reader
            {
                // ImmutableDictionary.GetValueOrDefault<TKey, TValue> returns TValue?, the nullable form of TValue.
                public static string Read(IImmutableDictionary<string, string> names, IImmutableDictionary<string, int> counts)
                {
                    string? Name = ImmutableDictionary.GetValueOrDefault(names, "a");
                    int Count = ImmutableDictionary.GetValueOrDefault(counts, "a");

                    return Count > 0 ? Name ?? string.Empty : string.Empty;
                }
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];

        AssertVerifies(EndToEnd.CreateNetCompilation("Reader", Trees), Trees);
    }

    [Test]
    public void TestNullableTypeParameterOfType()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System.Threading;

            public static class Locals
            {
                // AsyncLocal<T> is an external type, whose property Value is a T?: its accessors have the nullable form of T.
                /// <nothrow/>
                public static string Read(AsyncLocal<string> name, AsyncLocal<int> count)
                {
                    name.Value = "a";
                    count.Value = 1;
                    string? Name = name.Value;
                    return count.Value > 0 ? Name ?? string.Empty : string.Empty;
                }
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];

        AssertVerifies(EndToEnd.CreateNetCompilation("Locals", Trees), Trees);
    }

    [Test]
    public void TestFailedRemoveKeepsOtherKeys()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System.Collections.Generic;

            // A Remove that returns false leaves the other keys or elements in place, so key is still there unless Remove removed it.
            public static class Removals
            {
                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Dictionary(Dictionary<string, int> table, string key, string other)
                    => !table.ContainsKey(key) || table.Remove(other) || table.ContainsKey(key);

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Sorted(SortedDictionary<string, int> table, SortedList<string, int> list, string key, string other)
                    => (!table.ContainsKey(key) || table.Remove(other) || table.ContainsKey(key)) &&
                       (!list.ContainsKey(key) || list.Remove(other) || list.ContainsKey(key));

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Ordered(OrderedDictionary<string, int> table, string key, string other)
                {
                    if (!table.ContainsKey(key))
                        return true;

                    bool IsRemoved = table.Remove(other);
                    bool IsRemovedAgain = table.Remove(other, out int Value);
                    return IsRemoved || IsRemovedAgain || table.ContainsKey(key);
                }

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Set(HashSet<string> set, string item, string other)
                    => !set.Contains(item) || set.Remove(other) || set.Contains(item);
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];

        AssertVerifies(EndToEnd.CreateNetCompilation("Removals", Trees), Trees);
    }

    [Test]
    public void TestDictionaryContracts()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System.Collections.Generic;

            public sealed class Registry : Dictionary<string, int>
            {
                /// <nothrow/>
                /// <postcondition condition="result"/>
                public bool Reset(string name)
                {
                    Clear();
                    Add(name, 0);
                    return ContainsKey(name) && Count == 1;
                }
            }

            public static class Tables
            {
                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Register(Dictionary<string, int> table, string name)
                {
                    if (!table.ContainsKey(name))
                        table.Add(name, 0);

                    bool Found = table.TryGetValue(name, out int Value);
                    return Found && table.ContainsKey(name);
                }
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];

        AssertVerifies(EndToEnd.CreateNetCompilation("Tables", Trees), Trees);
    }

    [Test]
    public void TestGeneratedType()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            public partial class Settings;

            public static class Reader
            {
                public static int Read(Settings settings)
                {
                    int Local = settings.Count;
                    int Shared = Settings.Default.Count;

                    return Local < Shared ? Local : Shared;
                }
            }
            """;

        // The generated part has a goto statement, which is not supported: it is not translated.
        const string Generated = """
            // <auto-generated/>
            #nullable enable
            namespace Sample;

            public partial class Settings
            {
                private int Field;

                public static Settings Default { get; } = new Settings();

                public int Count
                {
                    get
                    {
                        goto Done;
                    Done:
                        return Field;
                    }
                }
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source), CSharpSyntaxTree.ParseText(Generated)];

        AssertVerifies(EndToEnd.CreateNetCompilation("Settings", Trees), Trees);
    }

    [Test]
    public void TestGeneratedMembers()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            public partial class Patterns
            {
                private static partial int Compute();

                public partial int Scale(int value);

                public int Twice()
                {
                    int Value = Compute();
                    int Scaled = Scale(Value);

                    return Scaled;
                }
            }
            """;

        // The generated implementations have goto statements, which are not supported: they are not translated.
        const string Generated = """
            // <auto-generated/>
            #nullable enable
            namespace Sample;

            public partial class Patterns
            {
                private static partial int Compute()
                {
                    goto Done;
                Done:
                    return 1;
                }

                public partial int Scale(int value)
                {
                    goto Done;
                Done:
                    return value;
                }
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source), CSharpSyntaxTree.ParseText(Generated)];

        AssertVerifies(EndToEnd.CreateNetCompilation("Patterns", Trees), Trees);
    }

    [Test]
    public void TestDictionaryIndexer()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System.Collections.Generic;

            public sealed class Entry
            {
                public int Count { get; init; }
            }

            public sealed class EntryTable : Dictionary<string, Entry>
            {
            }

            public class Tables
            {
                public EntryTable EntryTable { get; } = new();

                // The cases of AdptCore: a write, and a read of a key known to be in the dictionary.
                /// <nothrow/>
                public void Store(string name, int count)
                    => EntryTable[name] = new Entry { Count = count };

                /// <nothrow/>
                public Entry Find(string name)
                    => EntryTable.ContainsKey(name) ? EntryTable[name] : new Entry();

                // The value read is the value written.
                /// <nothrow/>
                /// <postcondition condition="result == count"/>
                public static int StoreAndRead(Dictionary<string, int> table, string name, int count)
                {
                    table[name] = count;
                    return table[name];
                }

                // The value of a key is kept by the methods that don't change it.
                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Kept(Dictionary<string, int> table, string name, string other)
                {
                    table[name] = 1;

                    if (!table.TryAdd(other, 2))
                        return true;

                    bool IsFound = table.TryGetValue(name, out int Value);
                    return IsFound && Value == 1 && table[name] == 1 && table[other] == 2;
                }

                // KeyNotFoundException is a precondition.
                /// <nothrow/>
                /// <precondition condition="table.ContainsKey(name)" cref="System.Collections.Generic.KeyNotFoundException"/>
                public static int Read(Dictionary<string, int> table, string name)
                    => table[name];
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];

        AssertVerifies(EndToEnd.CreateNetCompilation("Tables", Trees), Trees);
    }

    [Test]
    public void TestOtherDictionaryIndexers()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System.Collections.Generic;

            public static class Tables
            {
                // The value read is the value written, and the value of a key is kept by the methods that don't change it.
                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Sorted(SortedDictionary<string, int> table, string name)
                {
                    table[name] = 1;
                    bool IsFound = table.TryGetValue(name, out int Value);
                    bool HasValue = table.ContainsValue(2);
                    return IsFound && Value == 1 && table[name] == 1;
                }

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool List(SortedList<string, int> list, string name, string other)
                {
                    list[name] = 1;

                    if (list.ContainsKey(other))
                        return true;

                    list.Add(other, 2);

                    int Index = list.IndexOfKey(name);
                    return Index >= 0 && list[name] == 1 && list[other] == 2;
                }

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool Ordered(OrderedDictionary<string, int> table, string name)
                {
                    if (table.ContainsKey(name))
                        return true;

                    table.Insert(0, name, 1);
                    bool IsRead = table[name] == 1;
                    return IsRead && table.Remove(name, out int Removed) && Removed == 1;
                }
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];

        AssertVerifies(EndToEnd.CreateNetCompilation("Tables", Trees), Trees);
    }

    [Test]
    public void TestDictionaryReadWithoutKey()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System.Collections.Generic;

            public static class Prices
            {
                // Nothing tells that the key is in the dictionary.
                /// <nothrow/>
                public static int Get(Dictionary<string, int> prices, string name)
                    => prices[name];
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];
        TranslationResult Result = EndToEnd.Translate(EndToEnd.CreateNetCompilation("Prices", Trees), Trees);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), $"{Result.UnsupportedFeature.Message} {Result.UnsupportedFeature.Location.GetLineSpan()}");

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.Not.Zero);
        Assert.That(Output, Does.Contain("function precondition could not be proved"));
    }

    [Test]
    public void TestElementReadWithoutFunction()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System.Collections.Generic;

            public static class Tables
            {
                /// <nothrow/>
                public static void Increment(System.Collections.Concurrent.ConcurrentDictionary<string, int> prices)
                {
                    prices["a"] += 1;
                }
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];
        TranslationResult Result = EndToEnd.Translate(EndToEnd.CreateNetCompilation("Tables", Trees), Trees);

        Assert.That(Result.UnsupportedFeature.Message, Is.EqualTo("CAWD5014: The element of System.Collections.Concurrent.ConcurrentDictionary<string, int> is read, but its get accessor is not a framework function."));
    }

    [Test]
    public void TestTypeOf()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System;

            public static class Types
            {
                /// <nothrow/>
                /// <postcondition condition="result == typeof(T)"/>
                public static Type Of<T>() => typeof(T);

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool IsInt() => Of<int>() == typeof(int);

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool AreDistinct() => typeof(nint) != typeof(nuint) && typeof(object) != typeof(object[]);

                /// <nothrow/>
                public static string Name() => typeof(string).Name;
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];

        AssertVerifies(EndToEnd.CreateNetCompilation("Types", Trees), Trees);
    }

    [Test]
    public void TestUnverifiedCode()
    {
        // The unverified members use goto statements, which are not supported: they are not translated, and their contracts are trusted.
        const string Source = """
            #nullable enable
            namespace Sample;

            public interface IScaler
            {
                /// <precondition condition="value &gt;= 0" cref="System.ArgumentOutOfRangeException"/>
                /// <postcondition condition="result &gt;= value"/>
                /// <nothrow/>
                int Scale(int value);
            }

            /// <unverified>Only called by the serializer.</unverified>
            public static class Converter
            {
                /// <precondition condition="value &gt; 0 &amp;&amp; value &lt; 100" cref="System.ArgumentOutOfRangeException"/>
                /// <postcondition condition="result == value + 1"/>
                /// <nothrow/>
                public static int Next(int value)
                {
                    goto Done;
                Done:
                    return value + 1;
                }
            }

            public class Doubler : IScaler
            {
                /// <unverified>Optimized by hand.</unverified>
                /// <precondition condition="value &gt;= 0" cref="System.ArgumentOutOfRangeException"/>
                /// <postcondition condition="result &gt;= value"/>
                /// <nothrow/>
                public int Scale(int value)
                {
                    goto Done;
                Done:
                    return value * 2;
                }

                /// <postcondition condition="result == 3"/>
                /// <nothrow/>
                public static int Three()
                {
                    int Value = Converter.Next(2);

                    return Value;
                }

                /// <precondition condition="value &gt;= 0" cref="System.ArgumentOutOfRangeException"/>
                /// <postcondition condition="result &gt;= value"/>
                /// <nothrow/>
                public int ScaleTwice(int value)
                {
                    int Once = Scale(value);
                    int Twice = Scale(Once);

                    return Twice;
                }
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];

        AssertVerifies(EndToEnd.CreateNetCompilation("Unverified", Trees), Trees);
    }

    private static void AssertVerifies(CSharpCompilation compilation, ImmutableArray<SyntaxTree> trees)
    {
        Diagnostic[] ErrorList = [.. compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error)];

        Assert.That(ErrorList, Is.Empty, "The program compiles.");

        TranslationResult Result = EndToEnd.Translate(compilation, trees);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        int ExitCode = EndToEnd.Verify(Result, out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }
}
