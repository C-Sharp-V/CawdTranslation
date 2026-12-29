namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class ContractTest
{
    private const string Members = """
                /// <precondition condition="amount &gt; 0" cref="System.ArgumentOutOfRangeException"/>
                /// <postcondition condition="result == Balance"/>
                /// <nothrow/>
                public int Deposit(int amount) { Balance = amount; return Balance; }

                /// <precondition condition="x != null" cref="System.ArgumentNullException"/>
                /// <postcondition condition="result &gt;= 0 &amp;&amp;
                ///   result &lt;= 10"/>
                public int Risky(string? x) { if (x == null) throw new System.InvalidOperationException(); return 1; }

                /// <precondition condition="value &gt;= 0" cref="System.ArgumentOutOfRangeException" accessor="set"/>
                /// <postcondition condition="Balance == value" accessor="set"/>
                /// <nothrow/>
                public int Limit { get { int t = Balance; return t; } set { Balance = value; } }

                /// <precondition condition="items.Length &gt; 0" cref="System.ArgumentException"/>
                /// <postcondition condition="result == items[0]"/>
                /// <nothrow/>
                public static int First(int[] items) => items[0];
        """;

    [Test]
    public void TestMethod()
    {
        string Content = Translate(CreateCompilation(Members)).DafnyFiles[0].Content;
        string Amount = Names.Get(IdentifierKind.Parameter, "M:My.Account.Deposit(System.Int32)/amount");
        string Balance = Names.Get(IdentifierKind.Field, "F:My.Account.Balance");

        Assert.That(Content, Does.Contain($"returns (result: int32)\n        requires ({Amount} > 0)\n        modifies (iset o: object {{:nowarn}} | true)\n        ensures (result == {Balance})\n"), "Preconditions come before the frame, postconditions after it.");
    }

    [Test]
    public void TestThrowingMethod()
    {
        string Content = Translate(CreateCompilation(Members)).DafnyFiles[0].Content;

        Assert.That(Content, Does.Contain("ensures result.Normal? ==> (((result.value >= 0) && (result.value <= 10)))\n"), "The postcondition of a throwing method holds on normal termination, and result is its value.");
    }

    [Test]
    public void TestSetter()
    {
        string Content = Translate(CreateCompilation(Members)).DafnyFiles[0].Content;
        string Value = Names.Get(IdentifierKind.Parameter, "M:My.Account.set_Limit(System.Int32)/value");
        string Balance = Names.Get(IdentifierKind.Field, "F:My.Account.Balance");
        string Getter = Names.Get(IdentifierKind.Method, "get_Limit");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain($"({Value}: int32)\n        requires ({Value} >= 0)\n        modifies (iset o: object {{:nowarn}} | true)\n        ensures ({Balance} == {Value})\n"), "The tags with accessor=\"set\" apply to the setter.");
        Assert.That(Content, Does.Contain($"method {Getter}() returns (result: int32)\n        modifies (iset o: object {{:nowarn}} | true)\n    {{"), "The tags with accessor=\"set\" don't apply to the getter.");
    }

    [Test]
    public void TestStaticMethod()
    {
        string Content = Translate(CreateCompilation(Members)).DafnyFiles[0].Content;
        string Items = Names.Get(IdentifierKind.Parameter, "M:My.Account.First(System.Int32[])/items");

        Assert.That(Content, Does.Contain($"requires (ArrayLength({Items}) > 0)\n        reads *\n        ensures (result == {Items}[0])\n"), "First is a pure method, translated to a function with the clauses of its contract.");
    }

    [Test]
    public void TestCounterpart()
    {
        Compilation Compilation = CreateCompilation(Members);
        string Source = Compilation.SyntaxTrees.Single().ToString();
        DafnyFile File = Translate(Compilation).DafnyFiles[0];
        string Content = File.Content;
        int Requires = Content.IndexOf("requires (", StringComparison.Ordinal);
        int Zero = Content.IndexOf("0)", Requires, StringComparison.Ordinal);
        TokenMapping Mapping = File.TokenMap.First(p => p.DafnySpan.Start == Zero);
        int Expected = Source.IndexOf("amount &gt; 0", StringComparison.Ordinal) + "amount &gt; ".Length;

        Assert.That(Mapping.CSharpSpan.Start, Is.EqualTo(Expected), "A token of a condition maps to its position in the condition attribute.");
    }

    [Test]
    public void TestGenericMethod()
    {
        const string Extra = """
            /// <precondition condition="items.Length &gt; 0" cref="System.ArgumentException">The array is not empty.</precondition>
            /// <postcondition condition="result == items[0]">The result is the first item.</postcondition>
            /// <nothrow/>
            public static T Pick<T>(T[] items) where T : class => items[0];
            """;
        const string PickId = "M:My.Account.Pick``1(``0[])";

        string Content = Translate(CreateCompilation(Extra)).DafnyFiles[0].Content;
        string Items = Names.Get(IdentifierKind.Parameter, $"{PickId}/items");

        Assert.That(Content, Does.Contain($"        requires (ArrayLength({Items}) > 0)\n        reads *\n        ensures (result == {Items}[0])\n"), "The tags written as elements apply, and the type parameters of the synthetic method are those of the method.");
    }

    [Test]
    public void TestRequiredField()
    {
        const string Extra = """
            public required string Tag;

            /// <nothrow/>
            public static Account Make() => new Account { Tag = "a" };
            """;

        Assert.That(Translate(CreateCompilation(Extra)).Status, Is.EqualTo(TranslationStatus.Success), "A field given to an initializer constructor has no precondition.");
    }

    [Test]
    public void TestConstructor()
    {
        string Content = Translate(CreateConstructorCompilation(), "My.Account").DafnyFiles[0].Content;
        string Id = Names.Get(IdentifierKind.Parameter, "M:My.Account.#ctor(System.Int32)/id");
        string IdField = Names.Get(IdentifierKind.Field, "F:My.Account.Id");
        string Balance = Names.Get(IdentifierKind.Field, "F:My.Account.Balance");
        string Body = Names.Get(IdentifierKind.ConstructorBody, "M:My.Account.#ctor(System.Int32)");
        string Constructor = Names.Get(IdentifierKind.Constructor, "M:My.Account.#ctor(System.Int32)");
        string Ensures = $"        modifies (iset o: object {{:nowarn}} | true)\n        ensures (({IdField} == {Id}) && ({Balance} == 0))\n";

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain($"method {Body}({Id}: int32)\n        requires ({Id} > 0)\n        requires this.{IdField} == {Id}\n{Ensures}"), "The preconditions of the body method come before its phase one facts.");
        Assert.That(Content, Does.Contain($"constructor {Constructor}({Id}: int32)\n        requires ({Id} > 0)\n{Ensures}"), "The Dafny constructor has the clauses of the constructor.");
    }

    [Test]
    public void TestInitializerConstructor()
    {
        string Content = Translate(CreateConstructorCompilation(), "My.Account").DafnyFiles[0].Content;
        const string InitId = "M:My.Account.#ctor(System.Int32)/init/Floor";
        string Id = Names.Get(IdentifierKind.Parameter, "M:My.Account.#ctor(System.Int32)/id");
        string Floor = Names.Get(IdentifierKind.Parameter, $"{InitId}/Floor");
        string Constructor = Names.Get(IdentifierKind.Constructor, InitId);

        Assert.That(Content, Does.Contain($"constructor {Constructor}({Id}: int32, {Floor}: int32)\n        requires ({Id} > 0)\n        requires ({Floor} >= 0)\n        modifies"), "The preconditions of the init accessor follow those of the constructor, with value replaced by the parameter of the member.");
    }

    [TestCase("My.Point", "M:My.Point.#ctor(System.Int32)", "x", "get_X", "(result.{Getter}() == {Parameter})")]
    [TestCase("My.Size", "M:My.Size.#ctor(System.Int32)", "w", "get_W", "((result.{Getter}() == {Parameter}) && (result.{Getter}() >= 0))")]
    public void TestStructureConstructor(string typeName, string constructorId, string parameterName, string getterName, string expected)
    {
        string Content = Translate(CreateConstructorCompilation(), typeName).DafnyFiles[0].Content;
        string Parameter = Names.Get(IdentifierKind.Parameter, $"{constructorId}/{parameterName}");
        string Ensures = expected.Replace("{Getter}", Names.Get(IdentifierKind.Method, getterName), StringComparison.Ordinal).Replace("{Parameter}", Parameter, StringComparison.Ordinal);

        Assert.That(Content, Does.Contain($"        requires ({Parameter} >= 0)\n        modifies (iset o: object {{:nowarn}} | true)\n        ensures {Ensures}\n"), "In a postcondition of a structure constructor, this is the result.");
    }

    [Test]
    public void TestPureGetter()
    {
        string Content = TranslateAll(CreateGetterCompilation(), "My.Square", "My.ShapeExtensions");
        string Double = Names.Get(IdentifierKind.Method, "get_Double");
        string L = Names.Get(IdentifierKind.Field, "F:My.Shape.L");

        Assert.That(Content, Does.Contain($"function {Double}(): (result: int32)\n        requires ({L} > 0)\n        reads *\n        ensures (result == ({L} * 2))\n"), "The requires clauses come before reads *, and the ensures clauses after it.");
    }

    [Test]
    public void TestStateFreeGetter()
    {
        string Content = TranslateAll(CreateGetterCompilation(), "My.Square", "My.ShapeExtensions");
        string Three = Names.Get(IdentifierKind.Method, "get_Three");

        Assert.That(Content, Does.Contain($"function {Three}(): (result: int32)\n        ensures (result == 3)\n    {{"));
    }

    [Test]
    public void TestVirtualGetter()
    {
        string Content = TranslateAll(CreateGetterCompilation(), "My.Square", "My.ShapeExtensions");
        string Area = Names.Get(IdentifierKind.Method, "get_Area");
        string Header = $"function {Area}(): (result: int32)\n        reads *\n";

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain($"{Header}        ensures (result >= 0)\n}}"), "The function of the interface has the clauses of its getter.");
        Assert.That(Content, Does.Contain($"{Header}        ensures (result >= 0)\n\n    function "), "The function of the virtual getter has its clauses.");
        Assert.That(Content, Does.Contain($"{Header}        ensures (result >= 1)\n    {{"), "The function of the class has the clauses of the most derived override.");
    }

    [Test]
    public void TestExtensionGetter()
    {
        string Content = TranslateAll(CreateGetterCompilation(), "My.Square", "My.ShapeExtensions");
        string L = Names.Get(IdentifierKind.Field, "F:My.Shape.L");

        Assert.That(Content, Does.Match($@"static function \w+\(\w+: \w+\): \(result: int32\)\n        reads \*\n        ensures \(result == \(\w+\.{L} \+ 1\)\)\n"));
    }

    [Test]
    public void TestBypassedAccessor()
    {
        string Content = TranslateAll(CreateBypassCompilation(), "My.User");
        string Floor = Names.Get(IdentifierKind.Parameter, "M:My.Account.#ctor(System.Int32,System.Int32)/floor");
        string FloorField = Names.Get(IdentifierKind.Field, "P:My.Account.Floor");
        string W = Names.Get(IdentifierKind.Parameter, "M:My.Size.#ctor(System.Int32)/w");
        string WField = Names.Get(IdentifierKind.Field, "P:My.Size.W");
        string Make = $"{Names.Get(IdentifierKind.Trait, "T:My.Account")}.{Names.Get(IdentifierKind.Method, "Make(System.Int32)")}";

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain($"        assert ({Floor} >= 0);\n        {FloorField} := {Floor};\n"), "A phase one assignment checks the preconditions of the accessor.");
        Assert.That(Content, Does.Contain($"        var h_1: int32 := {Make}({W});\n        assert (h_1 >= 0);\n        {WField} := h_1;\n"), "In a structure constructor, a call is evaluated into a temporary before the asserts.");
        Assert.That(Content, Does.Contain($"        var h_2: int32 := {Make}(3);\n        assert (h_2 > 0);\n        var "), "A with expression on a record checks the preconditions before the creation.");
        Assert.That(Content, Does.Contain($"        assert (2 >= 0);\n        var "), "A with expression on a structure is hoisted after the asserts.");
    }

    [Test]
    public void TestReferenceParameters()
    {
        const string Extra = """
            /// <precondition condition="n &gt; 0" cref="System.ArgumentException"/>
            /// <postcondition condition="n &gt; 1 &amp;&amp; m == n"/>
            /// <nothrow/>
            public void Bump(ref int n, out int m) { n = n + 1; m = n; }

            /// <precondition condition="n &gt; 0" cref="System.ArgumentException"/>
            /// <postcondition condition="result == n"/>
            public int Risky(ref int n) { if (n > 5) throw new System.InvalidOperationException(); return n; }
            """;
        const string BumpId = "M:My.Account.Bump(System.Int32@,System.Int32@)";
        const string RiskyId = "M:My.Account.Risky(System.Int32@)";

        string Content = Translate(CreateCompilation(Extra)).DafnyFiles[0].Content;
        string IncomingN = Names.Get(IdentifierKind.IncomingValue, $"{BumpId}/n");
        string N = Names.Get(IdentifierKind.Parameter, $"{BumpId}/n");
        string M = Names.Get(IdentifierKind.Parameter, $"{BumpId}/m");
        string RiskyN = Names.Get(IdentifierKind.IncomingValue, $"{RiskyId}/n");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain($"        requires ({IncomingN} > 0)\n        modifies (iset o: object {{:nowarn}} | true)\n        ensures (({N} > 1) && ({M} == {N}))\n"), "A ref parameter is its incoming value in a precondition, and its final value in a postcondition.");
        Assert.That(Content, Does.Contain($"        requires ({RiskyN} > 0)\n        modifies (iset o: object {{:nowarn}} | true)\n        ensures result.Normal? ==> ((result.value.0 == result.value.1))\n"), "In a method that can throw, a ref parameter is a position of the normal result.");
    }

    [TestCase("/// <postcondition condition=\"Make() &gt; 0\"/>\n/// <nothrow/>\npublic void Bad() { }\n/// <nothrow/>\npublic int Make() { ; return 1; }", "CAWD6002: The condition Make() > 0 of My.Account.Bad() calls My.Account.Make(), which is not a pure method: its body is not an expression or a return statement, which only argument guards can precede.")]
    [TestCase("/// <precondition condition=\"Balance &gt;\" cref=\"System.ArgumentException\"/>\n/// <nothrow/>\npublic void Bad() { }", "CAWD6001: The condition Balance > of the precondition tag of My.Account.Bad() is not valid.")]
    [TestCase("/// <postcondition condition=\"result &gt; 0\"/>\n/// <nothrow/>\npublic void Bad() { }", "CAWD6001: The condition result > 0 of the postcondition tag of My.Account.Bad() is not valid.")]
    [TestCase("/// <postcondition condition=\"Balance == old Balance + 1\"/>\n/// <nothrow/>\npublic void Bad() { Balance++; }", "CAWD6001: The condition Balance == old Balance + 1 of the postcondition tag of My.Account.Bad() is not valid.")]
    [TestCase("/// <precondition condition=\"result &gt; 0\" cref=\"System.ArgumentException\"/>\n/// <nothrow/>\npublic int Bad() => 1;", "CAWD6001: The condition result > 0 of the precondition tag of My.Account.Bad() is not valid.")]
    [TestCase("/// <precondition condition=\"Balance &gt; 0\"/>\n/// <nothrow/>\npublic void Bad() { }", "CAWD6001: The precondition tag of My.Account.Bad() is malformed: it has no condition or no cref attribute.")]
    [TestCase("/// <postcondition/>\n/// <nothrow/>\npublic void Bad() { }", "CAWD6001: The postcondition tag of My.Account.Bad() is malformed: it has no condition attribute.")]
    [TestCase("/// <postcondition condition=\"Balance &gt; 0\" cref=\"System.ArgumentException\"/>\n/// <nothrow/>\npublic void Bad() { }", "CAWD6001: The postcondition tag of My.Account.Bad() has the attribute cref, which is not valid.")]
    [TestCase("/// <postcondition condition=\"Balance &gt; 0\" accessor=\"get\"/>\n/// <nothrow/>\npublic void Bad() { }", "CAWD6001: The accessor attribute of the postcondition tag of My.Account.Bad() is not valid.")]
    [TestCase("/// <postcondition condition=\"Balance &gt; 0\" accessor=\"get\"/>\n/// <nothrow/>\npublic int Bad { set { Balance = value; } }", "CAWD6001: The accessor attribute of the postcondition tag of My.Account.Bad.set is not valid.")]
    [TestCase("/// <precondition condition=\"x &gt; 0\" cref=\"System.ArgumentException\"/>\n/// <nothrow/>\npublic void Bad(out int x) { x = 1; }", "CAWD6001: The condition x > 0 of the precondition tag of My.Account.Bad(out int) is not valid.")]
    [TestCase("/// <precondition condition=\"Secret &gt; 0\" cref=\"System.ArgumentException\"/>\n/// <nothrow/>\npublic void Bad() { }\nprivate int Secret;", "CAWD6001: The condition Secret > 0 of the precondition tag of My.Account.Bad() is not valid.")]
    [TestCase("/// <precondition condition=\"(Balance = 1) &gt; 0\" cref=\"System.ArgumentException\"/>\n/// <nothrow/>\npublic void Bad() { }", "CAWD6001: The condition (Balance = 1) > 0 of the precondition tag of My.Account.Bad() is not valid.")]
    [TestCase("/// <precondition condition=\"Unknown &gt; 0\" cref=\"System.ArgumentException\"/>\n/// <nothrow/>\npublic void Bad() { }", "CAWD6001: The condition Unknown > 0 of the precondition tag of My.Account.Bad() is not valid.")]
    [TestCase("/// <precondition condition=\"++Balance &gt; 0\" cref=\"System.ArgumentException\"/>\n/// <nothrow/>\npublic void Bad() { }", "CAWD6001: The condition ++Balance > 0 of the precondition tag of My.Account.Bad() is not valid.")]
    [TestCase("/// <precondition condition=\"o is Hidden[]\" cref=\"System.ArgumentException\"/>\n/// <nothrow/>\npublic void Bad(int[]? o) { }\nprivate class Hidden { }", "CAWD6001: The condition o is Hidden[] of the precondition tag of My.Account.Bad(int[]?) is not valid.")]
    [TestCase("/// <precondition condition=\"Balance &gt; 0\" cref=\"System.ArgumentException\"/>\npublic Account() { }", "CAWD6001: The condition Balance > 0 of the precondition tag of My.Account.Account() is not valid.")]
    [TestCase("/// <precondition condition=\"value &gt; Balance\" cref=\"System.ArgumentException\" accessor=\"set\"/>\npublic int Bad { get; init; }", "CAWD6005: The condition value > Balance of the precondition tag of My.Account.Bad.init uses this, but an assignment bypasses the accessor.")]
    [TestCase("/// <precondition condition=\"value.Length &gt; Balance\" cref=\"System.ArgumentException\" accessor=\"set\"/>\npublic required string Bad { get; set; }\n/// <nothrow/>\npublic static Account Make() => new Account { Bad = \"a\" };", "CAWD6005: The condition value.Length > Balance of the precondition tag of My.Account.Bad.set uses this, but an assignment bypasses the accessor.")]
    public void TestInvalidCondition(string extra, string expected)
        => Assert.That(Translate(CreateCompilation(extra)).UnsupportedFeature.Message, Is.EqualTo(expected));

    private static Microsoft.CodeAnalysis.CSharp.CSharpCompilation CreateCompilation(string members)
        => Sample.CreateCompilation(source: $$"""
            #nullable enable
            namespace My
            {
                public class Account
                {
                    public int Balance;

                    {{members}}
                }
            }
            """);

    private static Microsoft.CodeAnalysis.CSharp.CSharpCompilation CreateConstructorCompilation()
        => Sample.CreateCompilation(source: """
            #nullable enable
            namespace My
            {
                public class Account
                {
                    public readonly int Id;
                    public int Balance;

                    /// <precondition condition="id &gt; 0" cref="System.ArgumentOutOfRangeException"/>
                    /// <postcondition condition="Id == id &amp;&amp; Balance == 0"/>
                    public Account(int id) { Id = id; Balance = 0; }

                    /// <precondition condition="value &gt;= 0" cref="System.ArgumentOutOfRangeException" accessor="set"/>
                    public int Floor { get; init; }

                    /// <nothrow/>
                    public static Account Make() => new Account(1) { Floor = 2 };
                }

                /// <precondition condition="x &gt;= 0" cref="System.ArgumentOutOfRangeException"/>
                /// <postcondition condition="X == x"/>
                public readonly struct Point(int x)
                {
                    public int X { get; } = x;
                }

                public readonly struct Size
                {
                    public int W { get; }

                    /// <precondition condition="w &gt;= 0" cref="System.ArgumentOutOfRangeException"/>
                    /// <postcondition condition="W == w &amp;&amp; this.W &gt;= 0"/>
                    public Size(int w) { W = w; }
                }
            }
            """);

    private static Microsoft.CodeAnalysis.CSharp.CSharpCompilation CreateGetterCompilation()
        => Sample.CreateCompilation(source: """
            #nullable enable
            namespace My
            {
                public interface IShape
                {
                    /// <postcondition condition="result &gt;= 0"/>
                    int Area { get; }
                }

                public class Shape : IShape
                {
                    public int L;

                    /// <precondition condition="L &gt; 0" cref="System.InvalidOperationException"/>
                    /// <postcondition condition="result == L * 2"/>
                    public int Double => L * 2;

                    /// <postcondition condition="result &gt;= 0"/>
                    public virtual int Area => 0;

                    /// <postcondition condition="result == 3"/>
                    public int Three => 3;
                }

                public class Square : Shape
                {
                    /// <postcondition condition="result &gt;= 1"/>
                    public override int Area => 1;
                }

                public static class ShapeExtensions
                {
                    extension(Shape shape)
                    {
                        /// <postcondition condition="result == shape.L + 1"/>
                        public int Next => shape.L + 1;
                    }
                }
            }
            """);

    private static Microsoft.CodeAnalysis.CSharp.CSharpCompilation CreateBypassCompilation()
        => Sample.CreateCompilation(source: """
            #nullable enable
            namespace My
            {
                public class Account
                {
                    public Account(int floor, int limit) { Floor = floor; Limit = Make(limit); }

                    /// <precondition condition="value &gt;= 0" cref="System.ArgumentOutOfRangeException" accessor="set"/>
                    public int Floor { get; init; }

                    /// <precondition condition="value &lt; 100" cref="System.ArgumentOutOfRangeException" accessor="set"/>
                    public int Limit { get; set; }

                    /// <nothrow/>
                    public static int Make(int x) { ; return x; }
                }

                public record Person(int Id)
                {
                    /// <precondition condition="value &gt; 0" cref="System.ArgumentOutOfRangeException" accessor="set"/>
                    public int Age { get; init; }
                }

                public readonly struct Size
                {
                    /// <precondition condition="value &gt;= 0" cref="System.ArgumentOutOfRangeException" accessor="set"/>
                    public int W { get; init; }

                    public Size(int w) { W = Account.Make(w); }
                }

                public static class User
                {
                    /// <nothrow/>
                    public static void Use(Person p, Size s)
                    {
                        Person q = p with { Age = Account.Make(3) };
                        Size t = s with { W = 2 };
                    }
                }
            }
            """);

    private static string TranslateAll(Compilation compilation, params IEnumerable<string> typeNames)
    {
        ISymbol[] Symbols = [.. typeNames.Select(p => compilation.GetTypeByMetadataName(p) ?? throw new AssertionException($"No type {p}."))];
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(compilation, Symbols);

        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        return string.Join("\n", Result.DafnyFiles.Select(p => p.Content));
    }

    private static TranslationResult Translate(Compilation compilation, string typeName = "My.Account")
    {
        INamedTypeSymbol Type = compilation.GetTypeByMetadataName(typeName) ?? throw new AssertionException($"No type {typeName}.");

        return new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(compilation, [Type]);
    }
}
