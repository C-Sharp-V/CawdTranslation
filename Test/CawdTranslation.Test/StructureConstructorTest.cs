namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class StructureConstructorTest
{
    private const string Frame = "        modifies (iset o: object {:nowarn} | true)\n";
    private const string MainId = "M:My.Size.#ctor(System.Int32,System.Int32)";

    private const string Source = """
        #nullable enable
        namespace My
        {
            public readonly struct Size
            {
                public readonly int D;

                public Size(int w, int h)
                {
                    W = w;
                    H = h;
                    D = 3;

                    if (w < 0)
                    {
                        W = 0;
                        return;
                    }

                    int t = D + 1;
                    Check();
                }

                public Size(int w) : this(w, w) { }

                public Size(bool b) : this() { W = b ? 1 : 0; }

                public Size(string s) => W = s.Length;

                public int W { get; init; }
                public int H { get; init; }

                /// <nothrow/>
                public bool Valid() => W >= 0;

                /// <nothrow/>
                public void Check() { bool v = Valid(); }
            }
        }
        """;

    [Test]
    public void TestBody()
    {
        const string Expected = $$"""
                static method {Main}({w}: int32, {h}: int32) returns (result: {Size})
            {{Frame}}    {
                    var {D}: int32 := 0;
                    var {W}: int32 := 0;
                    var {H}: int32 := 0;
                    {W} := {w};
                    {H} := {h};
                    {D} := 3;
                    if ({w} < 0)
                    {
                        {W} := 0;
                        result := {Value};
                        return;
                    }
                    var {t}: int32 := ({D} + 1);
                    {Value}.{Check}();
                    result := {Value};
                }

            """;

        Assert.That(TranslateSize(), Does.Contain(Expand(Expected)));
    }

    [Test]
    public void TestInitializers()
    {
        const string This = $$"""
                    var h_1: {Size} := {Size}.{Main}({w1}, {w1});
                    var {D}: int32 := h_1.{D};
                    var {W}: int32 := h_1.{W};
                    var {H}: int32 := h_1.{H};
                    result := {Value};

            """;
        const string Default = $$"""
                    var h_1: {Size} := {Constructor}(0, 0, 0);
                    var {D}: int32 := h_1.{D};
                    var {W}: int32 := h_1.{W};
                    var {H}: int32 := h_1.{H};
                    {W} := (if {b} then 1 else 0);
                    result := {Value};

            """;

        string Content = TranslateSize();

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain(Expand(This)), "this(w, w) calls the other constructor, and the field initializers are not evaluated.");
        Assert.That(Content, Does.Contain(Expand(Default)), "this() without a declared constructor uses the default value.");
    }

    [Test]
    public void TestExpressionBody()
    {
        const string Expected = $$"""
                    var {D}: int32 := 0;
                    var {W}: int32 := 0;
                    var {H}: int32 := 0;
                    {W} := {s}.{Length}();
                    result := {Value};

            """;

        Assert.That(TranslateSize(), Does.Contain(Expand(Expected)));
    }

    [Test]
    public void TestFieldInitializer()
    {
        const string Point = "namespace My { public readonly struct Point { public readonly int X = 7; public Point(int y) { Y = y; } public int Y { get; init; } } }";
        const string ConstructorId = "M:My.Point.#ctor(System.Int32)";

        Compilation Compilation = Sample.CreateCompilation(source: Point);
        INamedTypeSymbol Type = Compilation.GetTypeByMetadataName("My.Point") ?? throw new AssertionException("No type My.Point.");
        string Content = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, [Type]).DafnyFiles[0].Content;
        string X = Names.Get(IdentifierKind.Field, "F:My.Point.X");
        string Y = Names.Get(IdentifierKind.Field, "P:My.Point.Y");
        string Parameter = Names.Get(IdentifierKind.Parameter, $"{ConstructorId}/y");

        Assert.That(Content, Does.Contain($"        var {X}: int32 := 7;\n        var {Y}: int32 := 0;\n        {Y} := {Parameter};\n"));
    }

    private static string Expand(string text)
    {
        string D = Names.Get(IdentifierKind.Field, "F:My.Size.D");
        string W = Names.Get(IdentifierKind.Field, "P:My.Size.W");
        string H = Names.Get(IdentifierKind.Field, "P:My.Size.H");
        string Constructor = Names.Get(IdentifierKind.DatatypeConstructor, "T:My.Size");
        Dictionary<string, string> NameTable = new()
        {
            ["{Value}"] = $"{Constructor}({D}, {W}, {H})",
            ["{Constructor}"] = Constructor,
            ["{Size}"] = Names.Get(IdentifierKind.Datatype, "T:My.Size"),
            ["{Main}"] = Names.Get(IdentifierKind.Constructor, MainId),
            ["{D}"] = D,
            ["{W}"] = W,
            ["{H}"] = H,
            ["{w}"] = Names.Get(IdentifierKind.Parameter, $"{MainId}/w"),
            ["{h}"] = Names.Get(IdentifierKind.Parameter, $"{MainId}/h"),
            ["{t}"] = Names.Get(IdentifierKind.Variable, $"{MainId}/t"),
            ["{w1}"] = Names.Get(IdentifierKind.Parameter, "M:My.Size.#ctor(System.Int32)/w"),
            ["{b}"] = Names.Get(IdentifierKind.Parameter, "M:My.Size.#ctor(System.Boolean)/b"),
            ["{s}"] = Names.Get(IdentifierKind.Parameter, "M:My.Size.#ctor(System.String)/s"),
            ["{Check}"] = Names.Get(IdentifierKind.Method, "Check"),
            ["{Length}"] = Names.Get(IdentifierKind.Method, "get_Length"),
        };

        string Result = text.Replace("\r\n", "\n", StringComparison.Ordinal);

        foreach (KeyValuePair<string, string> Entry in NameTable)
            Result = Result.Replace(Entry.Key, Entry.Value, StringComparison.Ordinal);

        return Result;
    }

    private static string TranslateSize()
    {
        Compilation Compilation = Sample.CreateCompilation(source: Source);
        INamedTypeSymbol Size = Compilation.GetTypeByMetadataName("My.Size") ?? throw new AssertionException("No type My.Size.");
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, [Size]);

        return Result.Status == TranslationStatus.Success
            ? Result.DafnyFiles.First(p => p.Name == $"{Names.Get(IdentifierKind.Datatype, "T:My.Size")}.dfy").Content
            : throw new AssertionException(Result.UnsupportedFeature.Message);
    }
}
