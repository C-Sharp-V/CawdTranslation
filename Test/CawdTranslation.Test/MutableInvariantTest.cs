namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class MutableInvariantTest
{
    private const string Types = """
                /// <invariant condition="Low &lt;= High"/>
                public class Range
                {
                    /// <nothrow/>
                    public int Low { get; private set; }

                    /// <nothrow/>
                    public int High { get; private set; }

                    /// <nothrow/>
                    public int Length => High - Low;

                    /// <nothrow/>
                    public void Clear()
                    {
                        Low = 0;
                        High = Low;
                    }

                    /// <nothrow/>
                    public void Log(Range other)
                    {
                        Clear();
                        int Sum = other.High;
                    }
                }

                /// <nothrow/>
                public class User
                {
                    /// <nothrow/>
                    public void Run() { }
                }
        """;

    private static readonly string Axiom = Names.Get(IdentifierKind.InvariantAxiom, "T:My.Range");
    private static readonly string Set = Names.Get(IdentifierKind.UncheckedInstances, "T:My.Range");
    private static readonly string Trait = Names.Get(IdentifierKind.Trait, "T:My.Range");
    private static readonly string Low = Names.Get(IdentifierKind.Field, "P:My.Range.Low");
    private static readonly string High = Names.Get(IdentifierKind.Field, "P:My.Range.High");
    private static readonly string GetLow = Names.Get(IdentifierKind.Method, "get_Low");
    private static readonly string GetHigh = Names.Get(IdentifierKind.Method, "get_High");

    [Test]
    public void TestDeclarations()
    {
        string Content = TranslateAll(CreateCompilation(Types), "My.Range");
        string Length = Names.Get(IdentifierKind.Method, "get_Length");
        string SetLow = Names.Get(IdentifierKind.Method, "set_Low");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain($"\nlemma {{:axiom}} {Axiom}(x: {Trait}, unchecked: set<object>)\n    ensures x !in unchecked ==> ((x.{GetLow}() <= x.{GetHigh}()))\n"));
        Assert.That(Content, Does.Match($@"function {Length}\(\): \w+\n        requires \({GetLow}\(\) <= {GetHigh}\(\)\)\n"), "A getter that relies on the invariant requires it.");
        Assert.That(Content, Does.Match($@"function {GetLow}\(\): \w+\n        reads "), "A getter used by the invariant doesn't require it.");
        Assert.That(Content, Does.Not.Contain(SetLow), "The set accessor of a property of the guarded state has no method.");
        Assert.That(Content, Does.Not.Contain(Names.Get(IdentifierKind.InvariantSubset, "T:My.Range")), "A mutable invariant doesn't give a subset type.");
    }

    [Test]
    public void TestWriter()
    {
        string Content = TranslateAll(CreateCompilation(Types), "My.Range");
        string Expected = $$"""
                    ghost var {{Set}}: set<{{Trait}}> := {};
                    {{Axiom}}(this, {{Set}});
                    {{Low}} := 0;
                    {{Set}} := {{Set}} + {this};
                    {{High}} := {{GetLow}}();
                    {{Set}} := {{Set}} + {this};
                    assert forall x <- {{Set}} :: (x.{{GetLow}}() <= x.{{GetHigh}}());
                }
            """;

        Assert.That(Content, Does.Contain(Expected.Replace("\r\n", "\n", StringComparison.Ordinal)));
    }

    [Test]
    public void TestReader()
    {
        string Content = TranslateAll(CreateCompilation(Types), "My.Range");
        string Clear = Names.Get(IdentifierKind.Method, "Clear");

        Assert.That(Content, Does.Match($@"        {Axiom}\(this, {{}}\);\n        {Clear}\(\);\n        {Axiom}\(this, {{}}\);\n        var \w+: int32 := \({Axiom}\((\w+), {{}}\); \1\.{GetHigh}\(\)\);\n"));
    }

    [Test]
    public void TestOtherTypes()
    {
        string Content = TranslateAll(CreateCompilation(Types), "My.User");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Not.Contain(Axiom));
        Assert.That(Content, Does.Not.Contain("ghost"));
    }

    [TestCase("/// <invariant condition=\"L &gt;= 0\"/>\npublic class Bad { public int L { get; set; } }", "My.Bad", "CAWD6001: The condition L >= 0 of the invariant tag of My.Bad reads L, which can change after construction.")]
    [TestCase("/// <invariant condition=\"L &gt;= 0\"/>\npublic class Bad { public int L { get; protected set; } }", "My.Bad", "CAWD6001: The condition L >= 0 of the invariant tag of My.Bad reads L, which can change after construction.")]
    [TestCase("/// <invariant condition=\"L &gt;= 0\"/>\npublic class Bad { private static int L; }", "My.Bad", "CAWD6001: The condition L >= 0 of the invariant tag of My.Bad reads L, which can change after construction.")]
    [TestCase("public class Base { internal int L; }\n/// <invariant condition=\"L &gt;= 0\"/>\npublic class Bad : Base { }", "My.Bad", "CAWD6001: The condition L >= 0 of the invariant tag of My.Bad reads L, which can change after construction.")]
    [TestCase("/// <invariant condition=\"Next == null || Next.L &gt;= 0\"/>\npublic class Bad { private int L; private Bad? Next; }", "My.Bad", "CAWD6006: The condition Next == null || Next.L >= 0 of the invariant tag of My.Bad reads mutable state through Next.L.")]
    [TestCase("/// <invariant condition=\"P &gt;= 0\"/>\npublic class Bad { private int L; /// <nothrow/>\npublic virtual int P => L; }", "My.Bad", "CAWD6001: The condition P >= 0 of the invariant tag of My.Bad reads P, which can change after construction.")]
    [TestCase("/// <invariant condition=\"L &gt;= 0\"/>\npublic class Bad { internal int L; }\n/// <unverified/>\npublic class Other { public static void Break(Bad bad) { bad.L = -1; } }", "My.Bad", "CAWD6015: The assignment of My.Bad.L is not verified, and could break the invariant of My.Bad.")]
    [TestCase("/// <invariant condition=\"L &gt;= 0\"/>\npublic class Bad { internal int L; }\npublic class Other { /// <unverified/>\npublic static void Break(Bad bad) { Set(ref bad.L); void Set(ref int x) { x = -1; } } }", "My.Bad", "CAWD6015: The assignment of My.Bad.L is not verified, and could break the invariant of My.Bad.")]
    public void TestUnsupported(string types, string typeName, string expected)
        => Assert.That(Translate(CreateCompilation(types), typeName).UnsupportedFeature.Message, Is.EqualTo(expected));

    [TestCase("public class User { public static void Run(Cell c) { c.L = 1; } }", "My.User")]
    [TestCase("public class User { public static void Run(Cell c) => c.L += 1; }", "My.User")]
    [TestCase("public class User { public static void Run(Cell c) { c.L++; } }", "My.User")]
    [TestCase("public class User { public User(Cell c) { c.L = 1; } }", "My.User")]
    [TestCase("public class User { static User() { Cell C = new Cell(); C.L = 1; } }", "My.User")]
    [TestCase("public class User { public static readonly Cell C = new Cell() { L = 1 }; }", "My.User")]
    [TestCase("public class User { public readonly Cell C = new Cell() { L = 1 }; public User() { } }", "My.User")]
    [TestCase("public class User { private readonly Cell C = new Cell(); public int P { get { C.L = 1; return 2; } } }", "My.User")]
    [TestCase("public class User { private readonly Cell C = new Cell(); public int P { get => 0; set { C.L = value; } } }", "My.User")]
    [TestCase("public readonly struct User { public User(Cell c) { c.L = 1; } }", "My.User")]
    [TestCase("public readonly struct User { public void Run(Cell c) { c.L = 1; } }", "My.User")]
    [TestCase("public static class User { public static void Run(this Cell c) { c.L = 1; } }", "My.User")]
    [TestCase("public record User { public void Run(Cell c) { c.L = 1; } }", "My.User")]
    [TestCase("public class User { public virtual void Run(Cell c) { c.L = 1; } }", "My.User")]
    [TestCase("public class User { public static void Run(Cell c) { if (c.L > 1) { Set(); } void Set() { c.L = 1; } } }", "My.User")]
    public void TestWriterKinds(string source, string typeName)
    {
        string Content = TranslateAll(
            CreateCompilation($$"""
                /// <invariant condition="L &gt;= 0"/>
                public class Cell { internal int L; }
                {{source}}
                """),
            typeName);
        string CellSet = Names.Get(IdentifierKind.UncheckedInstances, "T:My.Cell");
        int Record = Content.IndexOf($"{CellSet} := {CellSet} + {{", StringComparison.Ordinal);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain($"ghost var {CellSet}: "));
        Assert.That(Record, Is.Positive);
        Assert.That(Content.IndexOf($"assert forall x <- {CellSet} :: ", Math.Max(Record, 0), StringComparison.Ordinal), Is.Positive);
    }

    // The members that the invariant uses, directly or through other members, don't require it.
    [TestCase("""
        /// <invariant condition="InRange()"/>
        public class Good
        {
            private int L;

            /// <nothrow/>
            private int Twice => L;

            /// <nothrow/>
            private bool InRange() => L >= 0 && Twice >= 0;

            /// <nothrow/>
            public void Run() { L = 1; }
        }
        """, new[] { "InRange", "get_Twice" }, TestName = "A pure method that calls a getter")]
    [TestCase("""
        /// <invariant condition="IsEven(3)"/>
        public class Good
        {
            private int L;

            /// <nothrow/>
            private bool IsEven(int n) => n <= 0 ? L >= 0 : IsOdd(n - 1);

            /// <nothrow/>
            private bool IsOdd(int n) => n <= 0 ? L >= 0 : IsEven(n - 1);

            /// <nothrow/>
            public void Run() { L = 1; }
        }
        """, new[] { "IsEven(System.Int32)", "IsOdd(System.Int32)" }, TestName = "Pure methods that call each other")]
    [TestCase("""
        /// <invariant condition="Value &gt;= 0"/>
        public class Good
        {
            private int L;

            /// <nothrow/>
            private int Other => L;

            /// <nothrow/>
            /// <postcondition condition="result == Other"/>
            private int Value => L;

            /// <nothrow/>
            public void Run() { L = 1; }
        }
        """, new[] { "get_Value", "get_Other" }, TestName = "A getter whose postcondition uses another getter")]
    public void TestGuardedFunctions(string source, string[] functions)
    {
        string Content = TranslateAll(CreateCompilation(source), "My.Good");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain($"lemma {{:axiom}} {Names.Get(IdentifierKind.InvariantAxiom, "T:My.Good")}("));

        foreach (string Function in functions)
            Assert.That(Content, Does.Match($@"function {Names.Get(IdentifierKind.Method, Function)}\(.*\): .+\n        reads "));
    }

    [Test]
    public void TestUnguardedMethod()
    {
        const string Source = """
            /// <invariant condition="IsValid()"/>
            public class Bad
            {
                public int L;

                /// <nothrow/>
                private bool IsValid() => L >= 0;
            }
            """;

        Assert.That(Translate(CreateCompilation(Source), "My.Bad").UnsupportedFeature.Message, Is.EqualTo("CAWD6006: The condition IsValid() of the invariant tag of My.Bad reads mutable state through IsValid()."));
    }

    [TestCase("public void Run() { }", "Run()")]
    [TestCase("public int Size => 1;", "Size")]
    public void TestUnverifiedMember(string declaration, string name)
    {
        string Source = $$"""
            /// <invariant condition="L &gt;= 0"/>
            public class Bad
            {
                private int L;

                /// <unverified/>
                {{declaration}}
            }
            """;

        TranslationResult Result = Translate(CreateCompilation(Source), "My.Bad");

        Assert.That(Result.UnsupportedFeature.Message, Is.EqualTo($"CAWD6010: The unverified member My.Bad.{name} of My.Bad is not supported, since the type has invariants."));
    }

    [Test]
    public void TestChecksInLoopAndCalls()
    {
        const string Source = """
            /// <invariant condition="L &gt;= 0"/>
            public class Cell
            {
                private int L;

                /// <nothrow/>
                public void Run(int[] items, System.Span<int> span)
                {
                    L = 1;

                    foreach (int Item in items)
                        L = 2;

                    span[0] = 3;
                    Tools.Get(out int Value);
                }
            }

            public static class Tools
            {
                /// <nothrow/>
                public static void Get(out int x) { x = 1; }
            }
            """;

        string Content = TranslateAll(CreateCompilation(Source), "My.Cell");
        string CellAxiom = Names.Get(IdentifierKind.InvariantAxiom, "T:My.Cell");
        string CellSet = Names.Get(IdentifierKind.UncheckedInstances, "T:My.Cell");
        string L = Names.Get(IdentifierKind.Field, "F:My.Cell.L");
        string Check = $"assert forall x <- {CellSet} :: (x.{L} >= 0);";

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain($"{Check}\n            {CellSet} := {{}};\n            while j_1 < ArrayLength(q_1) as int\n                invariant {CellSet} == {{}}\n"), "The invariant is checked before the loop.");
        Assert.That(Content, Does.Contain($"j_1 := j_1 + 1;\n                {CellAxiom}(this, {CellSet});\n"), "The invariant is known at the beginning of an iteration.");
        Assert.That(Content, Does.Contain($"{Check}\n                {CellSet} := {{}};\n            }}\n            {CellAxiom}(this, {CellSet});\n"), "The invariant is checked at the end of an iteration, and known after the loop.");
        Assert.That(Content, Does.Match($@"{CellSet} := \{{\}};\n        \w+\.SetItem\(0, 3\);\n"), "The invariant is checked before the call that assigns an element of a span.");
        Assert.That(Content, Does.Match($@"{CellSet} := \{{\}};\n        var h_1: int32 := "), "The invariant is checked before a call with an out argument.");
    }

    [Test]
    public void TestUnverifiedRead()
    {
        const string Source = """
            /// <invariant condition="L &gt;= 0"/>
            public class Good { internal int L; }

            /// <unverified/>
            public class Other { public static int Get(Good good) => good.L; }
            """;

        Assert.That(TranslateAll(CreateCompilation(Source), "My.Good"), Does.Contain(Names.Get(IdentifierKind.InvariantAxiom, "T:My.Good")));
    }

    private static Microsoft.CodeAnalysis.CSharp.CSharpCompilation CreateCompilation(string types)
        => Sample.CreateCompilation(source: $$"""
            #nullable enable
            namespace My
            {
                {{types}}
            }
            """);

    private static TranslationResult Translate(Compilation compilation, params IEnumerable<string> typeNames)
    {
        ISymbol[] Symbols = [.. typeNames.Select(p => compilation.GetTypeByMetadataName(p) ?? throw new AssertionException($"No type {p}."))];

        return new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(compilation, Symbols);
    }

    private static string TranslateAll(Compilation compilation, params IEnumerable<string> typeNames)
    {
        TranslationResult Result = Translate(compilation, typeNames);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        return string.Join("\n", Result.DafnyFiles.Select(p => p.Content));
    }
}
