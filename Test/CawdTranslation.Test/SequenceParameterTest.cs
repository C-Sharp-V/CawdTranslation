namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class SequenceParameterTest
{
    private const string Tools = """
        public static class Tools
        {
            /// <nothrow/>
            public static int Total(IEnumerable<int> values) => values.Sum();

            /// <nothrow/>
            public static int Twice(IEnumerable<int> values) => Total(values) * 2;

            /// <nothrow/>
            public static bool AnyAbove(IEnumerable<int> values, int limit) => values.Any(x => x > limit) || values.Concat(values).Any();

            /// <precondition condition="values.Any()" cref="System.ArgumentException"/>
            /// <nothrow/>
            public static int Count(IEnumerable<int> values)
            {
                int n = 0;

                foreach (int v in values)
                    n++;

                return n;
            }
        }
        """;

    [Test]
    public void TestSequenceParameters()
    {
        const string Source = $$"""
            #nullable enable
            namespace My
            {
                using System.Collections.Generic;
                using System.Collections.Immutable;
                using System.Linq;

                {{Tools}}

                public class Shape
                {
                    private readonly ImmutableArray<int> items = [];

                    /// <nothrow/>
                    public void Run()
                    {
                        int t = Tools.Total(items.Select(x => x + 1));
                        int c = Tools.Count(items);
                        System.Func<int, bool> f = x => Tools.AnyAbove(items, x);
                    }
                }
            }
            """;

        TranslationResult Result = Translate(Source, "My.Shape", "My.Tools");

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);

        string ToolsContent = GetContent(Result, "T:My.Tools");
        string ShapeContent = GetContent(Result, "T:My.Shape");
        string ToolsTrait = Names.Get(IdentifierKind.Trait, "T:My.Tools");
        string Total = Names.Get(IdentifierKind.Method, "Total(System.Collections.Generic.IEnumerable{System.Int32})");
        string Count = Names.Get(IdentifierKind.Method, "Count(System.Collections.Generic.IEnumerable{System.Int32})");
        string AnyAbove = Names.Get(IdentifierKind.Method, "AnyAbove(System.Collections.Generic.IEnumerable{System.Int32},System.Int32)");
        string TotalValues = Names.Get(IdentifierKind.Parameter, "M:My.Tools.Total(System.Collections.Generic.IEnumerable{System.Int32})/values");
        string TwiceValues = Names.Get(IdentifierKind.Parameter, "M:My.Tools.Twice(System.Collections.Generic.IEnumerable{System.Int32})/values");
        string CountValues = Names.Get(IdentifierKind.Parameter, "M:My.Tools.Count(System.Collections.Generic.IEnumerable{System.Int32})/values");
        string Items = Names.Get(IdentifierKind.Field, "F:My.Shape.items");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ToolsContent, Does.Contain($"    static function {Total}({TotalValues}: BoundedSeq<int32>): int32\n    {{\n        LinqSumInt32({TotalValues})\n    }}\n"), "A sequence parameter has a sequence type, and is the sequence of a source.");
        Assert.That(ToolsContent, Does.Contain($"{ToolsTrait}.{Total}({TwiceValues})"), "A sequence parameter is the argument of another sequence parameter.");
        Assert.That(ToolsContent, Does.Contain($"static function {AnyAbove}("), "A pure method with a sequence parameter is a function.");
        Assert.That(ToolsContent, Does.Contain($"        requires (|{CountValues}| > 0)\n"), "A condition uses a sequence parameter as a source.");
        Assert.That(ToolsContent, Does.Contain($"var q_1: seq<int32> := {CountValues};"), "A sequence parameter is the collection of a foreach statement.");
        Assert.That(ShapeContent, Does.Contain($"{ToolsTrait}.{Total}(LinqSelect({Items}.Elements(), "), "A chain is the argument of a sequence parameter.");
        Assert.That(ShapeContent, Does.Contain($"{ToolsTrait}.{Count}({Items}.Elements())"), "An immutable collection is the argument of a sequence parameter.");
        Assert.That(ShapeContent, Does.Contain($"{ToolsTrait}.{AnyAbove}({Items}.Elements(), "), "A lambda can call a state-free pure method with a sequence argument.");
    }

    // A method that cannot change the array or the list receives its elements at the call.
    [TestCase("int[] a = [1]; int t = Tools.Total(a);", "(ArrayElements(<<a>>))")]
    [TestCase("int[] a = [1]; int t = Tools.Total(a.Select(x => x));", "(LinqSelect(ArrayElements(<<a>>), ")]
    [TestCase("List<int> a = []; int t = Tools.Total(a);", "(<<a>>.Elements())")]
    [TestCase("int[] a = [1]; int t = Tools.Count(a);", "(ArrayElements(<<a>>))")]
    public void TestMutableArgument(string body, string expected)
    {
        string Source = $$"""
            #nullable enable
            namespace My
            {
                using System.Collections.Generic;
                using System.Linq;

                {{Tools}}

                public class Shape
                {
                    /// <nothrow/>
                    public void Run()
                    {
                        {{body}}
                    }
                }
            }
            """;

        TranslationResult Result = Translate(Source, "My.Shape", "My.Tools");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        Assert.That(GetContent(Result, "T:My.Shape"), Does.Contain(expected.Replace("<<a>>", Names.Get(IdentifierKind.Variable, "M:My.Shape.Run/a"), StringComparison.Ordinal)));
    }

    [TestCase("int[] a = [1]; int t = Tools.Print(a);", "a", "CAWD5030: The argument a of the sequence parameter values can change during the call: Print calls Show().")]
    [TestCase("int[] a = [1]; int t = Tools.Sum(a, Tools.Next());", "a", "CAWD5030: The argument a of the sequence parameter values can change before the call: Tools.Next() is evaluated after it.")]
    [TestCase("int t = Tools.Total(items.Select(x => x + count));", "items.Select(x => x + count)", "CAWD5030: The argument items.Select(x => x + count) of the sequence parameter values has a lambda that reads mutable state or has effects.")]
    [TestCase("ImmutableArray<Derived> d = []; int t = Tools.Size(d);", "d", "CAWD5030: The elements of the argument d of the sequence parameter values need a conversion.")]
    public void TestUnsupportedArgument(string body, string argument, string message)
    {
        string Source = $$"""
            #nullable enable
            namespace My
            {
                using System.Collections.Generic;
                using System.Collections.Immutable;
                using System.Linq;

                public class Base { }

                public class Derived : Base { }

                public static class Tools
                {
                    /// <nothrow/>
                    public static int Total(IEnumerable<int> values) => values.Sum();

                    /// <nothrow/>
                    public static int Size(IEnumerable<Base> values) => values.Count();

                    /// <nothrow/>
                    public static int Sum(IEnumerable<int> values, int other) => values.Sum() + other;

                    /// <nothrow/>
                    public static int Next() { int n = 1; return n; }

                    /// <nothrow/>
                    public static void Show() { }

                    /// <nothrow/>
                    public static int Print(IEnumerable<int> values) { Show(); return values.Sum(); }
                }

                public class Shape
                {
                    private readonly ImmutableArray<int> items = [];
                    private int count;

                    /// <nothrow/>
                    public void Run()
                    {
                        {{body}}
                    }
                }
            }
            """;

        TranslationResult Result = Translate(Source, "My.Shape");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.UnsupportedFeature.Message, Is.EqualTo(message));
        Assert.That(Result.UnsupportedFeature.Location.SourceTree?.GetText().ToString(Result.UnsupportedFeature.Location.SourceSpan), Is.EqualTo(argument));
    }

    [TestCase("values == null", "false")]
    [TestCase("values is null", "false")]
    [TestCase("values != null", "true")]
    [TestCase("values is not null", "true")]
    public void TestNullTest(string test, string expected)
    {
        string Source = $$"""
            #nullable enable
            namespace My
            {
                using System.Collections.Generic;

                public static class Tools
                {
                    /// <nothrow/>
                    public static bool Test(IEnumerable<int> values) => {{test}};
                }
            }
            """;

        TranslationResult Result = Translate(Source, "My.Tools");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        Assert.That(GetContent(Result, "T:My.Tools"), Does.Contain($": BoundedSeq<int32>): bool\n    {{\n        {expected}\n    }}\n"), "A sequence parameter is never null.");
    }

    [TestCase("public static IEnumerable<int> Same(IEnumerable<int> values) => values;")]
    [TestCase("public static int Size(IEnumerable<int> values) => Other(values);\n/// <nothrow/>\npublic static int Other<T>(T item) => 0;")]
    [TestCase("public static void Store(IEnumerable<int> values) { IEnumerable<int> copy = values; }")]
    public void TestUnsupportedUse(string declaration)
    {
        string Source = $$"""
            #nullable enable
            namespace My
            {
                using System.Collections.Generic;

                public static class Tools
                {
                    /// <nothrow/>
                    {{declaration}}
                }
            }
            """;

        Assert.That(Translate(Source, "My.Tools").UnsupportedFeature.Message, Is.EqualTo("CAWD5030: The sequence parameter values is used other than as the source of a LINQ call, the collection of a foreach statement or the argument of a sequence parameter."));
    }

    private static string GetContent(TranslationResult result, string typeId)
        => result.DafnyFiles.First(p => p.Name == $"{Names.Get(IdentifierKind.Class, typeId)}.dfy").Content;

    private static TranslationResult Translate(string source, params ReadOnlySpan<string> typeNames)
    {
        Compilation Compilation = Sample.CreateCompilation(source: source, isLinqReferenced: true);
        List<INamedTypeSymbol> TypeList = [];

        foreach (string TypeName in typeNames)
            TypeList.Add(Compilation.GetTypeByMetadataName(TypeName) ?? throw new AssertionException($"No type {TypeName}."));

        return new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, [.. TypeList]);
    }
}
