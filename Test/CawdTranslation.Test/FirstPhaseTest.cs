namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class FirstPhaseTest
{
    private const string Source = """
        #nullable enable
        namespace My
        {
            public class Item
            {
                public int N;
            }
            public class Base
            {
                public Base(int a, int b = 5, params int[] rest) { }
            }
            public class Derived : Base
            {
                private readonly Item First = new Item();
                private readonly int Count = Compute();
                public Derived(int x) : base(b: x, a: Compute()) { }
                public Derived() : base(1, 2, 3, 4) { }
                /// <nothrow/>
                public static int Compute() { ; return 1; }
            }
            public class Holder
            {
                public static readonly Item Shared = new Item();
                public static int Total = Derived.Compute();
            }
        }
        """;

    private const string FieldInitializers = """
                var h_1: {Item} := new {ItemClass}.{ItemConstructor}();
                {First} := h_1;
                var h_2: int32 := {Derived}.{Compute}();
                {Count} := h_2;

        """;

    [Test]
    public void TestNamedArgumentsOutOfOrder()
    {
        const string Expected = $$"""
                    var h_3: int32 := {Derived}.{Compute}();
                    var h_4: array<int32> := new int32[0];
                    var {a}: int32 := h_3;
                    var {b}: int32 := {x};
                    var {rest}: array<int32> := h_4;
                    new;

            """;

        Assert.That(TranslateType("My.Derived"), Does.Contain(Expand(FieldInitializers + Expected)));
    }

    [Test]
    public void TestOmittedAndParamsArguments()
    {
        const string Expected = """
                    var {a}: int32 := 1;
                    var {b}: int32 := 2;
                    var {rest}: array<int32> := new int32[2][3, 4];
                    new;

            """;

        Assert.That(TranslateType("My.Derived"), Does.Contain(Expand(FieldInitializers + Expected)));
    }

    [Test]
    public void TestStaticInitializers()
    {
        const string Expected = """
            {
                var h_1: {Item} := new {ItemClass}.{ItemConstructor}();
                var _ := h_1;
                var h_2: int32 := {Derived}.{Compute}();
                {State}().{Total} := h_2;
            }

            """;

        Assert.That(TranslateType("My.Holder"), Does.Contain(Expand(Expected)));
    }

    private static string Expand(string text)
    {
        const string BaseId = "M:My.Base.#ctor(System.Int32,System.Int32,System.Int32[])";

        Dictionary<string, string> NameTable = new()
        {
            ["{Item}"] = Names.Get(IdentifierKind.Trait, "T:My.Item"),
            ["{ItemClass}"] = Names.Get(IdentifierKind.Class, "T:My.Item"),
            ["{ItemConstructor}"] = Names.Get(IdentifierKind.Constructor, "M:My.Item.#ctor"),
            ["{First}"] = Names.Get(IdentifierKind.Field, "F:My.Derived.First"),
            ["{Count}"] = Names.Get(IdentifierKind.Field, "F:My.Derived.Count"),
            ["{Derived}"] = Names.Get(IdentifierKind.Trait, "T:My.Derived"),
            ["{Compute}"] = Names.Get(IdentifierKind.Method, "Compute"),
            ["{a}"] = Names.Get(IdentifierKind.Parameter, $"{BaseId}/a"),
            ["{b}"] = Names.Get(IdentifierKind.Parameter, $"{BaseId}/b"),
            ["{rest}"] = Names.Get(IdentifierKind.Parameter, $"{BaseId}/rest"),
            ["{x}"] = Names.Get(IdentifierKind.Parameter, "M:My.Derived.#ctor(System.Int32)/x"),
            ["{State}"] = Names.Get(IdentifierKind.StaticStateFunction, "T:My.Holder"),
            ["{Total}"] = Names.Get(IdentifierKind.Field, "F:My.Holder.Total"),
        };

        string Result = text.Replace("\r\n", "\n", StringComparison.Ordinal);

        foreach (KeyValuePair<string, string> Entry in NameTable)
            Result = Result.Replace(Entry.Key, Entry.Value, StringComparison.Ordinal);

        return Result;
    }

    private static string TranslateType(string typeName)
    {
        Compilation Compilation = Sample.CreateCompilation(source: Source);
        INamedTypeSymbol Type = Compilation.GetTypeByMetadataName(typeName) ?? throw new AssertionException($"No type {typeName}.");
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, [Type]);
        string FileName = $"{Names.Get(IdentifierKind.Class, $"T:{typeName}")}.dfy";

        return Result.Status == TranslationStatus.Success
            ? Result.DafnyFiles.First(p => p.Name == FileName).Content
            : throw new AssertionException(Result.UnsupportedFeature.Message);
    }
}
