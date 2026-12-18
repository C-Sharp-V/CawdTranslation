namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class CollectionTest
{
    private const string RunId = "M:My.Shape.Run(System.Int32[],System.Int32[],System.Int32,System.Collections.Immutable.ImmutableArray{System.Int32})";
    private const string Frame = "modifies (iset o: object {:nowarn} | true)";

    [Test]
    public void TestClassCollectionExpressions()
    {
        const string Body = "List<int> l = [1, k, .. a, .. s2.Where(x => x > 0)]; List<int> l2 = [];";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var h_1: {ListTrait}<int32> := new {ListClass}<int32>.{ListConstructor}();",
            "h_1.{Add}(1);",
            "h_1.{Add}({k});",
            "{",
            "    var q_1: array<int32> := {a};",
            "    var j_1: int := 0;",
            "    while j_1 < ArrayLength(q_1) as int",
            "    {",
            "        var h_2: int32 := q_1[j_1];",
            "        j_1 := j_1 + 1;",
            "        h_1.{Add}(h_2);",
            "    }",
            "}",
            "{",
            "    var q_2: seq<int32> := LinqWhere({s2}[..], (({x}: int32) => ({x} > 0)));",
            "    var j_2: int := 0;",
            "    while j_2 < |q_2|",
            "    {",
            "        var h_3: int32 := q_2[j_2];",
            "        j_2 := j_2 + 1;",
            "        h_1.{Add}(h_3);",
            "    }",
            "}",
            "var {l}: {ListTrait}<int32> := h_1;",
            "var h_4: {ListTrait}<int32> := new {ListClass}<int32>.{ListConstructor}();",
            "var {l2}: {ListTrait}<int32> := h_4;")));
    }

    [Test]
    public void TestStructureCollectionExpressions()
    {
        const string Body = "ImmutableArray<int> i = [1, .. a, .. im]; ImmutableArray<int> i2 = []; System.Func<ImmutableArray<int>, ImmutableArray<int>> f = t => [.. t, 1];";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {i}: {Immutable}<int32> := {Immutable}<int32>.FromElements([1] + {a}[..] + {im}.Elements());",
            "var {i2}: {Immutable}<int32> := {Immutable}<int32>.FromElements([]);",
            "var {f}: {Immutable}<int32> -> {Immutable}<int32> := (({t}: {Immutable}<int32>) => {Immutable}<int32>.FromElements({t}.Elements() + [1]));")));
    }

    [Test]
    public void TestMaterializations()
    {
        const string Body = "List<int> l = a.Where(x => x > 0).ToList(); ImmutableArray<int> i = a.ToImmutableArray();";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var h_1: {ListTrait}<int32> := new {ListClass}<int32>.{ListConstructor}();",
            "{",
            "    var q_1: seq<int32> := LinqWhere({a}[..], (({x}: int32) => ({x} > 0)));",
            "    var j_1: int := 0;",
            "    while j_1 < |q_1|",
            "    {",
            "        var h_2: int32 := q_1[j_1];",
            "        j_1 := j_1 + 1;",
            "        h_1.{Add}(h_2);",
            "    }",
            "}",
            "var {l}: {ListTrait}<int32> := h_1;",
            "var {i}: {Immutable}<int32> := {Immutable}<int32>.FromElements({a}[..]);")));
    }

    [Test]
    public void TestStructureInitializers()
    {
        const string Body = "Size z = new Size { W = 1 }; Size z2 = new Size(2) { H = Get() }; Size z3 = new Size { W = 1, H = 2 };";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var h_1: {Size} := {SizeConstructor}(0, 0);",
            "var {z}: {Size} := h_1.({W} := 1);",
            "var h_2: {Size} := {Size}.{SizeCreate}(2);",
            "var h_3: int32 := {Get}();",
            "var {z2}: {Size} := h_2.({H} := h_3);",
            "var h_4: {Size} := {SizeConstructor}(0, 0);",
            "var {z3}: {Size} := h_4.({W} := 1, {H} := 2);")));
    }

    [Test]
    public void TestParamsArrays()
    {
        const string Body = "int n = Sum(1, k, 3); int n2 = Sum(); int n3 = Sum(a);";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var h_1: array<int32> := new int32[3][1, {k}, 3];",
            "var {n}: int32 := {Sum}(h_1);",
            "var h_2: array<int32> := new int32[0];",
            "var {n2}: int32 := {Sum}(h_2);",
            "var {n3}: int32 := {Sum}({a});")));
    }

    [Test]
    public void TestElementAssignments()
    {
        const string Body = "List<int> l = new(); l[k] = 1; l[0] += 2; l[Get()] = 3;";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines(
            "var {l}: {ListTrait}<int32> := new {ListClass}<int32>.{ListConstructor}();",
            "{l}.{SetItem}({k}, 1);",
            "{l}.{SetItem}(0, {l}.{GetItem}(0) + (2));",
            "var h_1: int32 := {Get}();",
            "{l}.{SetItem}(h_1, 3);")));
    }

    [Test]
    public void TestFrameworkStructureDefault()
    {
        const string Body = "ImmutableArray<int> d = default;";

        Assert.That(TranslateRun(Body), Is.EqualTo(Lines("var {d}: {Immutable}<int32> := {Immutable}<int32>.{ImmutableDefault};")));
    }

    [TestCase("ImmutableArray<int> c = im with { };", UnsupportedCode.UnsupportedExpression, "The with expression im with { } applies to System.Collections.Immutable.ImmutableArray<int>, which has no source.")]
    [TestCase("IList<int> il = [1];", UnsupportedCode.UnsupportedCollectionExpression, "The collection [1] is not of an array type, a class with an Add method, or a framework collection that is a readonly structure.")]
    [TestCase("Box b = [1];", UnsupportedCode.UnsupportedCollectionExpression, "The collection [1] is of the class My.Box, which doesn't have a parameterless constructor and an Add method.")]
    [TestCase("Wide w = [1];", UnsupportedCode.UnsupportedCollectionExpression, "The collection [1] is of the class My.Wide, which doesn't have a parameterless constructor and an Add method.")]
    [TestCase("SortedSet<int> ss = [1];", UnsupportedCode.SymbolWithoutSource, "The constructor System.Collections.Generic.SortedSet<int>.SortedSet() has no source, and is not declared in the CAWD framework.")]
    [TestCase("List<long> l = [.. a];", UnsupportedCode.SpreadElement, "The elements of the spread element .. a are converted to the element type of the collection.")]
    [TestCase("long[] l = [.. a];", UnsupportedCode.SpreadElement, "The elements of the spread element .. a are converted to the element type of the collection.")]
    [TestCase("List<int> l = [.. (IEnumerable<int>)a];", UnsupportedCode.SpreadElement, "The source (IEnumerable<int>)a of a spread element is not an array, a framework collection or a LINQ chain.")]
    [TestCase("ImmutableArray<int> i = [.. (IEnumerable<int>)a];", UnsupportedCode.SpreadElement, "The source (IEnumerable<int>)a of a spread element is not an array, a framework collection or a LINQ chain.")]
    [TestCase("List<int> l = [with(capacity: 4), 1];", UnsupportedCode.UnsupportedCollectionExpression, "The collection [with(capacity: 4), 1] has the arguments with(capacity: 4).")]
    [TestCase("ImmutableArray<int> i = [with(), 1];", UnsupportedCode.UnsupportedCollectionExpression, "The collection [with(), 1] has the arguments with().")]
    [TestCase("System.Func<int[], ImmutableArray<int>> f = t => [.. t];", UnsupportedCode.LambdaWithState, "The lambda t => [.. t] contains .. t, which reads mutable state, has an effect, or is not supported in a lambda.")]
    public void TestUnsupported(string body, UnsupportedCode code, string detail)
        => Assert.That(Translate(Source(body)).UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(code)}: {detail}"));

    private static string Lines(params IEnumerable<string> lines)
        => string.Concat(lines.Select(p => $"        {Expand(p)}\n"));

    private static string Expand(string line)
    {
        Dictionary<string, string> NameTable = new()
        {
            ["{ListTrait}"] = Names.Get(IdentifierKind.Trait, TestFramework.ListId),
            ["{ListClass}"] = Names.Get(IdentifierKind.Class, TestFramework.ListId),
            ["{ListConstructor}"] = Names.Get(IdentifierKind.Constructor, "M:System.Collections.Generic.List`1.#ctor"),
            ["{Add}"] = Names.Get(IdentifierKind.Method, "Add(`0)"),
            ["{GetItem}"] = Names.Get(IdentifierKind.Method, "get_Item(System.Int32)"),
            ["{SetItem}"] = Names.Get(IdentifierKind.Method, "set_Item(System.Int32,`0)"),
            ["{Immutable}"] = Names.Get(IdentifierKind.Datatype, TestFramework.ImmutableArrayId),
            ["{ImmutableDefault}"] = Names.Get(IdentifierKind.DatatypeConstructor, TestFramework.ImmutableArrayId),
            ["{Size}"] = Names.Get(IdentifierKind.Datatype, "T:My.Size"),
            ["{SizeConstructor}"] = Names.Get(IdentifierKind.DatatypeConstructor, "T:My.Size"),
            ["{SizeCreate}"] = Names.Get(IdentifierKind.Constructor, "M:My.Size.#ctor(System.Int32)"),
            ["{W}"] = Names.Get(IdentifierKind.Field, "P:My.Size.W"),
            ["{H}"] = Names.Get(IdentifierKind.Field, "P:My.Size.H"),
            ["{Get}"] = Names.Get(IdentifierKind.Method, "Get"),
            ["{Sum}"] = Names.Get(IdentifierKind.Method, "Sum(System.Int32[])"),
            ["{x}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/1/x"),
            ["{t}"] = Names.Get(IdentifierKind.Parameter, $"{RunId}/1/t"),
        };

        string Result = line;

        foreach (KeyValuePair<string, string> Entry in NameTable)
            Result = Result.Replace(Entry.Key, Entry.Value, StringComparison.Ordinal);

        foreach (string Parameter in new[] { "a", "s2", "k", "im" })
            Result = Result.Replace($"{{{Parameter}}}", Names.Get(IdentifierKind.Parameter, $"{RunId}/{Parameter}"), StringComparison.Ordinal);

        foreach (string Local in new[] { "d", "l", "l2", "i", "i2", "f", "z", "z2", "z3", "n", "n2", "n3" })
            Result = Result.Replace($"{{{Local}}}", Names.Get(IdentifierKind.Variable, $"{RunId}/{Local}"), StringComparison.Ordinal);

        return Result;
    }

    // The statements of the body of Run, without the braces of the body.
    private static string TranslateRun(string body)
    {
        TranslationResult Result = Translate(Source(body));

        if (Result.Status != TranslationStatus.Success)
            throw new AssertionException(Result.UnsupportedFeature.Message);

        const string Header = $"{Frame}\n    {{\n";
        string Content = Result.DafnyFiles.First(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:My.Shape")}.dfy").Content;
        string Run = Names.Get(IdentifierKind.Method, RunId[(RunId.IndexOf(".Run(", StringComparison.Ordinal) + 1)..]);
        int Start = Content.IndexOf(Header, Content.IndexOf($"method {Run}(", StringComparison.Ordinal), StringComparison.Ordinal) + Header.Length;
        int End = Content.IndexOf("\n    }\n", Start - 1, StringComparison.Ordinal) + 1;

        return Content[Start..End];
    }

    private static string Source(string body)
        => $$"""
            #nullable enable
            using System.Collections.Generic;
            using System.Collections.Immutable;
            using System.Linq;
            namespace My
            {
                public readonly struct Size
                {
                    public Size(int w) { W = w; H = 0; }
                    public int W { get; init; }
                    public int H { get; init; }
                }
                public class Box : IEnumerable<int>
                {
                    public Box(int size) { }
                    public void Add(int item) { }
                    public IEnumerator<int> GetEnumerator() => throw new System.NotSupportedException();
                    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
                }
                public class Wide : IEnumerable<int>
                {
                    public void Add(long item) { }
                    public IEnumerator<int> GetEnumerator() => throw new System.NotSupportedException();
                    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
                }
                public class Shape
                {
                    /// <nothrow/>
                    public int Get() { ; return 1; }
                    /// <nothrow/>
                    public int Sum(params int[] values) { ; return 0; }

                    /// <nothrow/>
                    public void Run(int[] a, int[] s2, int k, ImmutableArray<int> im)
                    {
                        {{body}}
                    }
                }
            }
            """;

    private static TranslationResult Translate(string source)
    {
        Compilation Compilation = Sample.CreateCompilation(source: source, isLinqReferenced: true);
        INamedTypeSymbol Shape = Compilation.GetTypeByMetadataName("My.Shape") ?? throw new AssertionException("No type My.Shape.");

        return new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, [Shape]);
    }
}
