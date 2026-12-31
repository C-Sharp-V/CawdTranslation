namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// These tests translate calls of List<T>.AddRange, and verify them with Dafny.
[TestFixture]
internal class AddRangeEndToEndTest
{
    [Test]
    [Category("Collections")]
    public void TestSources()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System.Collections.Generic;
            using System.Collections.Immutable;
            using System.Linq;

            public class Animal { }

            public sealed class Cat : Animal { }

            public sealed class Numbers : List<int>
            {
                /// <nothrow/>
                public void AddTwice(int[] items)
                {
                    AddRange(items);
                    AddRange(items);
                }
            }

            public sealed class Holder
            {
                private readonly List<int> Items = new();

                /// <nothrow/>
                /// <postcondition condition="result &gt;= 2"/>
                public int AddTo(int first)
                {
                    this.Items.AddRange([first, Next(first)]);
                    return Items.Count;
                }

                private static int Next(int value) => value < int.MaxValue ? value + 1 : value;
            }

            public static class Program
            {
                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool AddArray()
                {
                    List<int> Result = [1];
                    int[] Items = [2, 3];

                    Result.AddRange(Items);
                    Items[0] = 9;
                    return Result.Count == 3 && Result[0] == 1 && Result[1] == 2 && Result[2] == 3;
                }

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool AddList()
                {
                    List<int> Items = [2, 3];
                    List<int> Result = [];

                    Result.AddRange(Items);
                    return Result.Count == 2 && Result[0] == 2 && Result[1] == 3;
                }

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool AddItself()
                {
                    List<int> Result = [1, 2];

                    Result.AddRange(Result);
                    return Result.Count == 4 && Result[2] == 1 && Result[3] == 2;
                }

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool AddElements(string text)
                {
                    List<string> Result = ["a"];

                    Result.AddRange(["--cores", text]);
                    Result.AddRange([]);
                    return Result.Count == 3 && Result[2] == text;
                }

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool AddSpread()
                {
                    List<int> Result = [];
                    int[] More = [5, 6];

                    Result.AddRange([4, .. More]);
                    return Result.Count == 3 && Result[0] == 4 && Result[2] == 6;
                }

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool AddSelect()
                {
                    List<int> Result = [];
                    int[] Items = [1, 2, 3];

                    Result.AddRange(Items.Select(p => p > 1 ? 1 : 0));
                    return Result.Count == 3 && Result[0] == 0 && Result[1] == 1;
                }

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool AddSkip()
                {
                    List<int> Others = [7, 8];
                    List<int> Result = [];

                    Result.AddRange(Others.Skip(1));
                    return Result.Count == 1 && Result[0] == 8;
                }

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool AddConcat()
                {
                    List<int> Others = [7, 8];
                    int[] Items = [1, 2, 3];
                    List<int> Result = [];

                    Result.AddRange(Others.Concat(Items));
                    return Result.Count == 5 && Result[1] == 8 && Result[2] == 1;
                }

                /// <nothrow/>
                public static int AddParameter(IEnumerable<int> items, ImmutableArray<int> others, IReadOnlyList<int> rest)
                {
                    List<int> Result = [];

                    Result.AddRange(items);
                    Result.AddRange(items.Where(p => p > 0));

                    if (!others.IsDefault)
                        Result.AddRange(others);

                    Result.AddRange(rest);
                    return Result.Count;
                }

                /// <nothrow/>
                /// <postcondition condition="result"/>
                public static bool AddDerived(Cat cat)
                {
                    Cat[] Cats = [cat];
                    List<Animal> Animals = [];

                    Animals.AddRange(Cats);
                    return Animals.Count == 1 && Animals[0] == cat;
                }

                /// <nothrow/>
                public static void AddOtherSources(List<string> texts, List<int> numbers, HashSet<string> names)
                {
                    texts.AddRange(numbers.Select(p => p > 0 ? "a" : "b"));
                    texts.AddRange(names.Skip(1));
                    texts.AddRange(new List<string>().Append("c"));
                }

                /// <nothrow/>
                public static void AddToOther(List<int> first, List<int> second, List<int>? third)
                {
                    if (first != second)
                        first.AddRange(second.Where(p => p > 0));

                    third?.AddRange(first);
                }
            }
            """;

        int ExitCode = Verify(Source, "SampleAddRange", out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }

    // Each of these methods throws an exception or gives another result in C#, and must not be proved.
    [TestCase("public static void Run(List<int> first, List<int> second) => first.AddRange(second.Where(p => p > 0));", TestName = "A chain on a list that can be the same.")]
    [TestCase("public static void Run(List<int> first) => first.AddRange(first.Select(p => p));", TestName = "A chain on the list itself.")]
    [TestCase("public static void Run(List<int> first, int[] items, List<int> second) => first.AddRange(items.Concat(second));", TestName = "The second source of a chain is a list that can be the same.")]
    [TestCase("public static void Run(List<(int A, int B)> first, List<(int X, int Y)> second) => first.AddRange(second.Skip(1));", TestName = "A chain on a list that can be the same, with other tuple names.")]
    [TestCase("public static void Run(List<int> first, List<int>? second) => first.AddRange(second!);", TestName = "A list that can be null.")]
    [TestCase("/// <postcondition condition=\"result == 1\"/>\npublic static int Run(int[] items) { List<int> Result = [1]; Result.AddRange(items); return Result.Count; }", TestName = "Another number of items.")]
    [Category("Collections")]
    public void TestNotProved(string method)
    {
        string Source = $$"""
            #nullable enable
            namespace Sample;

            using System.Collections.Generic;
            using System.Linq;

            public static class Program
            {
                /// <nothrow/>
                {{method}}
            }
            """;

        int ExitCode = Verify(Source, "SampleAddRangeNotProved", out string Output);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.EqualTo(4), Output);
        Assert.That(Output, Does.Contain(" verified, 1 error"));
    }

    [TestCase("List<int> list", "null!", "CAWD5030: The argument null of List<T>.AddRange is null.")]
    [TestCase("List<int> list, IEnumerable<int>? items", "items!", "CAWD5030: The argument items of List<T>.AddRange is not an array, a framework collection, a LINQ chain, a sequence parameter or a collection expression.")]
    [TestCase("List<int> list, int[] items", "items.Select(p => p + list.Count)", "CAWD5030: The LINQ chain items.Select(p => p + list.Count) is the argument of List<T>.AddRange, and has a lambda that reads mutable state or has effects.")]
    [TestCase("List<int> list, IReadOnlyList<int> items", "items.Where(p => p > 0)", "CAWD5030: The source items of a LINQ chain given to List<T>.AddRange can be a view of the list.")]
    [TestCase("List<int> list, System.Collections.ObjectModel.ReadOnlyCollection<int> items", "items.Skip(1)", "CAWD5030: The source items of a LINQ chain given to List<T>.AddRange can be a view of the list.")]
    [TestCase("List<int> list", "new System.Collections.ObjectModel.ReadOnlyCollection<int>(list).Skip(1)", "CAWD5030: The source new System.Collections.ObjectModel.ReadOnlyCollection<int>(list) of a LINQ chain given to List<T>.AddRange can be a view of the list.")]
    [TestCase("List<int> list", "Make().Skip(1)", "CAWD5030: The LINQ chain Make().Skip(1), given to List<T>.AddRange, reads a list, and the call contains a part that is evaluated before. Assign this part to a variable first.")]
    [TestCase("List<long> list, int[] items", "[.. items]", "CAWD5016: The elements of the spread element .. items are converted to the element type of the collection.")]
    public void TestUnsupported(string parameters, string argument, string message)
    {
        string Source = $$"""
            #nullable enable
            namespace Sample;

            using System.Collections.Generic;
            using System.Linq;

            public static class Program
            {
                /// <nothrow/>
                public static void Run({{parameters}}) => list.AddRange({{argument}});

                /// <nothrow/>
                public static List<int> Make() => new();
            }
            """;
        TranslationResult Result = Translate(Source, "SampleAddRangeUnsupported");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Unsupported));
        Assert.That(Result.UnsupportedFeature.Message, Is.EqualTo(message));
    }

    [TestCase("public static void Run(List<int> list, Queue<IEnumerable<int>> items) => list.AddRange([.. items.Peek()]);", "CAWD5016: The source items.Peek() of a spread element is not an array, a framework collection or a LINQ chain.")]
    [TestCase("public static void Run(List<int> list, Queue<IEnumerable<int>> items) => list.AddRange(items.Peek());", "CAWD5030: The argument items.Peek() of List<T>.AddRange is not an array, a framework collection, a LINQ chain, a sequence parameter or a collection expression.")]
    [TestCase("public static void Run<T>(List<T> list, List<int> items) => list.AddRange(items.Select(p => list[0]));", "CAWD5030: The LINQ chain items.Select(p => list[0]) is the argument of List<T>.AddRange, and has a lambda that reads mutable state or has effects.")]
    [TestCase("public static void Run<T>(List<T[]> list, List<int[]> items, T[] other) => list.AddRange(items.Select(p => other));", "CAWD5030: The source items of a LINQ chain given to List<T>.AddRange can be a view of the list.")]
    [TestCase("public static void Run<T>(List<int> list, List<T> items) => list.AddRange(items.Select(p => 1));", "CAWD5030: The source items of a LINQ chain given to List<T>.AddRange can be a view of the list.")]
    [TestCase("public static void Run<T>(List<int> list, List<List<T>> items) => list.AddRange(items.Select(p => 1));", "CAWD5030: The source items of a LINQ chain given to List<T>.AddRange can be a view of the list.")]
    public void TestUnsupportedMethod(string method, string message)
        => Assert.That(TranslateMethod(method).UnsupportedFeatures.Select(p => p.Message), Does.Contain(message));

    [TestCase("public static void Run(List<int> list, List<int> items) => list.AddRange(items.ToList().Skip(1));")]
    [TestCase("public static void Run(List<int> list, Dictionary<int, string> items) => list.AddRange(items.Keys.Skip(1));")]
    [TestCase("public static void Run(List<int> list, List<string> items) => list.AddRange(items.Select(p => p.Length));")]
    [TestCase("public static void Run(List<int> list) => list.AddRange([]);")]
    [TestCase("public static void Run(List<int> list, int[] items) => list.AddRange([1, .. items, 2]);")]
    [TestCase("public static void Run(List<List<int>> list, List<Bag> items) => list.AddRange(items);")]
    [TestCase("public static void Run(List<List<int>> list, Bag[] items) => list.AddRange([.. items]);")]
    [TestCase("public static void Run(List<int> list, Bag items) => list.AddRange(items.Skip(1));")]
    [TestCase("public static void Run(List<int> list, int[] items, List<string> others) => list.AddRange(items.Concat(others.Skip(1).Select(p => p.Length)));")]
    public void TestSupportedMethod(string method)
    {
        TranslationResult Result = TranslateMethod(method);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
    }

    // A class that implements a read-only interface as a view of a list would read it while AddRange changes it.
    [Test]
    public void TestOwnView()
    {
        const string Source = """
            #nullable enable
            namespace Sample;

            using System.Collections;
            using System.Collections.Generic;

            public sealed class View(List<int> list) : IReadOnlyCollection<int>
            {
                private readonly List<int> Items = list;
                public int Count => Items.Count;
                public IEnumerator<int> GetEnumerator() => Items.GetEnumerator();
                IEnumerator IEnumerable.GetEnumerator() => Items.GetEnumerator();
            }

            public static class Program
            {
                /// <nothrow/>
                public static void Run(List<int> list)
                {
                    IReadOnlyCollection<int> Items = new View(list);
                    list.AddRange(Items);
                }
            }
            """;
        TranslationResult Result = Translate(Source, "SampleAddRangeView");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Unsupported));
        Assert.That(Result.UnsupportedFeature.Message, Is.EqualTo("CAWD2002: The method Sample.View.GetEnumerator() has the signature of System.Collections.IEnumerable.GetEnumerator(), which it doesn't override or implement."));
    }

    // The delegate receives a collection, and the method takes the sequence of its elements at the call.
    [TestCase("=> list.AddRange", "System.Collections.Generic.List<int>.AddRange(System.Collections.Generic.IEnumerable<int>)")]
    [TestCase("=> Take", "Sample.Program.Take(System.Collections.Generic.IEnumerable<int>)")]
    public void TestMethodGroup(string body, string method)
    {
        string Source = $$"""
            #nullable enable
            namespace Sample;

            using System;
            using System.Collections.Generic;

            public static class Program
            {
                /// <nothrow/>
                public static Action<IEnumerable<int>> Run(List<int> list) {{body}};

                /// <nothrow/>
                public static void Take(IEnumerable<int> items) { }
            }
            """;
        TranslationResult Result = Translate(Source, "SampleAddRangeMethodGroup");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Unsupported));
        Assert.That(Result.UnsupportedFeature.Message, Is.EqualTo($"CAWD2018: The method {method} is converted to System.Action<System.Collections.Generic.IEnumerable<int>>, and has a sequence parameter."));
    }

    private static TranslationResult TranslateMethod(string method)
        => Translate($$"""
            #nullable enable
            namespace Sample;

            using System;
            using System.Collections.Generic;
            using System.Linq;

            public sealed class Bag : List<int>
            {
                /// <nothrow/>
                public void AddRest(List<int> items) => AddRange(items.Skip(1));
            }

            public static class Program
            {
                /// <nothrow/>
                {{method}}
            }
            """, "SampleAddRangeMethod");

    private static TranslationResult Translate(string source, string assemblyName)
    {
        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(source)];
        CSharpCompilation Compilation = EndToEnd.CreateNetCompilation(assemblyName, Trees);
        Diagnostic[] ErrorList = [.. Compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error)];

        Assert.That(ErrorList, Is.Empty, "The program compiles.");

        return EndToEnd.Translate(Compilation, Trees);
    }

    private static int Verify(string source, string assemblyName, out string output)
    {
        TranslationResult Result = Translate(source, assemblyName);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), $"{Result.UnsupportedFeature.Message} {Result.UnsupportedFeature.Location.GetLineSpan()}");

        return EndToEnd.Verify(Result, out output);
    }
}
