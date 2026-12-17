namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class ExtensionTest
{
    private const string Frame = "        modifies (iset o: object {:nowarn} | true)\n";

    private const string Source = """
        #nullable enable
        namespace My
        {
            public class Box
            {
                public int V;
            }
            public static class BoxExtensions
            {
                extension(Box box)
                {
                    /// <nothrow/>
                    public bool Check(int x) => box.V > x;
                    public bool IsPositive => box.V > 0;
                    /// <nothrow/>
                    public int Doubled { get { int t = box.V; return t; } set { box.V = value; } }
                }

                extension(Box)
                {
                    /// <nothrow/>
                    public static Box Make() => new Box();
                }
            }
            public class User
            {
                /// <nothrow/>
                public void Run(Box b)
                {
                    bool c = b.Check(1);
                    bool p = b.IsPositive;
                    int d = b.Doubled;
                    b.Doubled = 3;
                    b.Doubled |= 1;
                    Box m = Box.Make();
                }
            }
        }
        """;

    [Test]
    public void TestMembers()
    {
        string Content = TranslateFile("My.User", "My.BoxExtensions");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain(Expand("    static function {Check}({CheckBox}: {Box}, {x}: int32): bool\n        reads *\n    {\n        ({CheckBox}.{V} > {x})\n    }\n")), "An instance extension method has the receiver as its first parameter, and a pure method is a static function.");
        Assert.That(Content, Does.Contain(Expand("    static function {IsPositive}({PositiveBox}: {Box}): bool\n        reads *\n    {\n        ({PositiveBox}.{V} > 0)\n    }\n")), "A pure getter is a static function.");
        Assert.That(Content, Does.Contain(Expand($"    static method {{SetDoubled}}({{SetBox}}: {{Box}}, {{value}}: int32)\n{Frame}    {{\n        {{SetBox}}.{{V}} := {{value}};\n    }}\n")), "A set accessor is a static method.");
        Assert.That(Content, Does.Contain(Expand($"    static method {{Make}}() returns (result: {{Box}})\n{Frame}")), "A static extension method has no receiver.");
    }

    [Test]
    public void TestUses()
    {
        const string Expected = """
                    var {c}: bool := {Extensions}.{Check}({b}, 1);
                    var {p}: bool := {Extensions}.{IsPositive}({b});
                    var {d}: int32 := {Extensions}.{GetDoubled}({b});
                    {Extensions}.{SetDoubled}({b}, 3);
                    var h_1: int32 := {Extensions}.{GetDoubled}({b});
                    {Extensions}.{SetDoubled}({b}, BitOr_int32(h_1, 1));
                    var {m}: {Box} := {Extensions}.{Make}();

            """;

        Assert.That(TranslateFile("My.User", "My.User"), Does.Contain(Expand(Expected)));
    }

    [TestCase("public static class Ext { extension(ref int i) { public void Bump() { } } }", UnsupportedCode.UnsupportedExtensionMember, "The receiver of the extension block for int has a modifier.")]
    [TestCase("public static class Ext { extension(My.Box b) { public static My.Box operator +(My.Box l, My.Box r) => l; } }", UnsupportedCode.UnsupportedExtensionMember, "The extension operator op_Addition is not supported.")]
    public void TestUnsupported(string declarations, UnsupportedCode code, string detail)
    {
        Compilation Compilation = Sample.CreateCompilation(source: $"namespace My {{ public class Box {{ }} {declarations} }}");
        INamedTypeSymbol Type = Compilation.GetTypeByMetadataName("My.Ext") ?? throw new AssertionException("No type My.Ext.");
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, [Type]);

        Assert.That(Result.UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(code)}: {detail}"));
    }

    [Test]
    public void TestGenericBlockAndOutParameter()
    {
        const string Generic = """
            #nullable enable
            namespace My
            {
                public class Box { public int V; }
                public static class Ext
                {
                    extension<T>(T[] items)
                    {
                        /// <nothrow/>
                        public T Pick<U>(U u, T d) => d;
                    }

                    extension(Box b)
                    {
                        /// <nothrow/>
                        public void Take(out int x) { x = b.V; }
                    }
                }
                public class User
                {
                    /// <nothrow/>
                    public void Run(int[] a, Box b) { int f = a.Pick(true, 3); b.Take(out int x); }
                }
            }
            """;
        const string PickId = "M:My.Ext.Pick``2(``0[],``1,``0)";
        const string RunId = "M:My.User.Run(System.Int32[],My.Box)";

        Compilation Compilation = Sample.CreateCompilation(source: Generic);
        INamedTypeSymbol Type = Compilation.GetTypeByMetadataName("My.User") ?? throw new AssertionException("No type My.User.");
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, [Type]);
        string Extensions = Result.DafnyFiles.First(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:My.Ext")}.dfy").Content;
        string User = Result.DafnyFiles.First(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:My.User")}.dfy").Content;
        string Trait = Names.Get(IdentifierKind.Trait, "T:My.Ext");
        string Pick = Names.Get(IdentifierKind.Method, "Pick``2(``0[],``1,``0)");
        string Take = Names.Get(IdentifierKind.Method, "Take(My.Box,System.Int32@)");
        string T = Names.Get(IdentifierKind.TypeParameter, "Pick``2(``0[],``1,``0)/T");
        string U = Names.Get(IdentifierKind.TypeParameter, "Pick``2(``0[],``1,``0)/U");
        string Items = Names.Get(IdentifierKind.Parameter, $"{PickId}/items");
        string UValue = Names.Get(IdentifierKind.Parameter, $"{PickId}/u");
        string D = Names.Get(IdentifierKind.Parameter, $"{PickId}/d");
        string A = Names.Get(IdentifierKind.Parameter, $"{RunId}/a");
        string F = Names.Get(IdentifierKind.Variable, $"{RunId}/f");
        string X = Names.Get(IdentifierKind.Variable, $"{RunId}/x");
        string BoxParameter = Names.Get(IdentifierKind.Parameter, $"{RunId}/b");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Extensions, Does.Contain($"    static function {Pick}<{T}, {U}>({Items}: array<{T}>, {UValue}: {U}, {D}: {T}): {T}\n    {{\n        {D}\n    }}\n"), "The type parameters of the block come before those of the member, and a pure method that reads no mutable state has no reads clause.");
        Assert.That(User, Does.Contain($"        var {F}: int32 := {Trait}.{Pick}<int32, bool>({A}, true, 3);\n"), "A call passes the type arguments of the block and of the member.");
        Assert.That(User, Does.Contain($"        var h_1: int32 := {Trait}.{Take}({BoxParameter});\n        {X} := h_1;\n"), "An out argument is a return value of the implementation method.");
    }

    private static string Expand(string text)
    {
        const string CheckId = "M:My.BoxExtensions.Check(My.Box,System.Int32)";
        const string SetId = "M:My.BoxExtensions.set_Doubled(My.Box,System.Int32)";

        Dictionary<string, string> NameTable = new()
        {
            ["{Extensions}"] = Names.Get(IdentifierKind.Trait, "T:My.BoxExtensions"),
            ["{Box}"] = Names.Get(IdentifierKind.Trait, "T:My.Box"),
            ["{V}"] = Names.Get(IdentifierKind.Field, "F:My.Box.V"),
            ["{Check}"] = Names.Get(IdentifierKind.Method, "Check(My.Box,System.Int32)"),
            ["{CheckBox}"] = Names.Get(IdentifierKind.Parameter, $"{CheckId}/box"),
            ["{x}"] = Names.Get(IdentifierKind.Parameter, $"{CheckId}/x"),
            ["{IsPositive}"] = Names.Get(IdentifierKind.Method, "get_IsPositive(My.Box)"),
            ["{PositiveBox}"] = Names.Get(IdentifierKind.Parameter, "M:My.BoxExtensions.get_IsPositive(My.Box)/box"),
            ["{GetDoubled}"] = Names.Get(IdentifierKind.Method, "get_Doubled(My.Box)"),
            ["{SetDoubled}"] = Names.Get(IdentifierKind.Method, "set_Doubled(My.Box,System.Int32)"),
            ["{SetBox}"] = Names.Get(IdentifierKind.Parameter, $"{SetId}/box"),
            ["{value}"] = Names.Get(IdentifierKind.Parameter, $"{SetId}/value"),
            ["{Make}"] = Names.Get(IdentifierKind.Method, "Make"),
            ["{b}"] = Names.Get(IdentifierKind.Parameter, "M:My.User.Run(My.Box)/b"),
        };

        string Result = text.Replace("\r\n", "\n", StringComparison.Ordinal);

        foreach (KeyValuePair<string, string> Entry in NameTable)
            Result = Result.Replace(Entry.Key, Entry.Value, StringComparison.Ordinal);

        foreach (string Local in new[] { "c", "p", "d", "m" })
            Result = Result.Replace($"{{{Local}}}", Names.Get(IdentifierKind.Variable, $"M:My.User.Run(My.Box)/{Local}"), StringComparison.Ordinal);

        return Result;
    }

    private static string TranslateFile(string typeName, string fileTypeName)
    {
        Compilation Compilation = Sample.CreateCompilation(source: Source);
        INamedTypeSymbol Type = Compilation.GetTypeByMetadataName(typeName) ?? throw new AssertionException($"No type {typeName}.");
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, [Type]);
        string FileName = $"{Names.Get(IdentifierKind.Class, $"T:{fileTypeName}")}.dfy";

        return Result.Status == TranslationStatus.Success
            ? Result.DafnyFiles.First(p => p.Name == FileName).Content
            : throw new AssertionException(Result.UnsupportedFeature.Message);
    }
}
