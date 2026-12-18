namespace CSharpV.Cawd.Translation.Test;

using System;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class StaticMemberTest
{
    private const string Frame = "modifies (iset o: object {:nowarn} | true)";

    [Test]
    public void TestStaticState()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                public class Counter
                {
                    public const int Limit = 10;
                    private static int count;
                    private static readonly int start = 5;
                    private static string? name;
                    public static int Total { get; set; } = 1;
                    static Counter() { }
                }
            }
            """;

        string State = Names.Get(IdentifierKind.StaticStateTrait, "T:My.Counter");
        string Function = Names.Get(IdentifierKind.StaticStateFunction, "T:My.Counter");
        string Initializer = Names.Get(IdentifierKind.StaticInitializer, "T:My.Counter");
        string Count = Names.Get(IdentifierKind.Field, "F:My.Counter.count");
        string Start = Names.Get(IdentifierKind.Field, "F:My.Counter.start");
        string Name = Names.Get(IdentifierKind.Field, "F:My.Counter.name");
        string Total = Names.Get(IdentifierKind.Field, "P:My.Counter.Total");
        string GetTotal = Names.Get(IdentifierKind.Method, "get_Total");
        string SetTotal = Names.Get(IdentifierKind.Method, "set_Total(System.Int32)");
        string Value = Names.Get(IdentifierKind.Parameter, "M:My.Counter.set_Total(System.Int32)/value");
        string String = Names.Get(IdentifierKind.Trait, TestFramework.StringId);
        string Content = Translate(Source, "My.Counter").DafnyFiles[0].Content;

        string ExpectedAccessors = $$"""
                static function {{GetTotal}}(): int32
                    reads *
                {
                    {{Function}}().{{Total}}
                }

                static method {{SetTotal}}({{Value}}: int32)
                    {{Frame}}
                {
                    {{Function}}().{{Total}} := {{Value}};
                }
            """;

        string ExpectedState = $$"""
            trait {{State}} extends object
            {
                var {{Count}}: int32
                const {{Start}}: int32
                var {{Name}}: {{String}}?
                var {{Total}}: int32
            }

            function {:axiom} {{Function}}(): {{State}}

            method {{Initializer}}()
                {{Frame}}
            {
                {{Function}}().{{Count}} := 0;
                var _ := 5;
                {{Function}}().{{Name}} := null;
                {{Function}}().{{Total}} := 1;
            }

            """;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Contain(Normalize(ExpectedAccessors)));
        Assert.That(Content, Does.EndWith(Normalize(ExpectedState)));
        Assert.That(Content, Does.Not.Contain("Limit"), "A const field gives no declaration.");
    }

    [Test]
    public void TestNoStaticInitializer()
    {
        const string Source = "namespace My { public class Counter { private static int count; } }";

        string Content = Translate(Source, "My.Counter").DafnyFiles[0].Content;

        Assert.That(Content, Does.Not.Contain(Names.Get(IdentifierKind.StaticInitializer, "T:My.Counter")), "A class without initializer nor static constructor has no static initializer.");
    }

    [Test]
    public void TestStaticClass()
    {
        const string Source = "namespace My { public static class Tools { public static int Count { get; } } }";

        string Content = Translate(Source, "My.Tools").DafnyFiles[0].Content;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Content, Does.Not.Contain("class c_"));
        Assert.That(Content, Does.Contain("const f_"));
    }

    [TestCase("public class Box<T> { static int count; }", "My.Box`1", UnsupportedCode.StaticFieldInGenericType, "The generic class My.Box<T> has static fields or static auto-properties.")]
    [TestCase("#nullable enable\npublic class Box { static string name; }", "My.Box", UnsupportedCode.StaticFieldWithoutInitializer, "The static field name has no default value and no initializer.")]
    [TestCase("public class Box { const decimal Ratio = 0.5m; }", "My.Box", UnsupportedCode.DecimalType, "The type decimal is not supported.")]
    public void TestUnsupported(string declarations, string typeName, UnsupportedCode code, string detail)
    {
        string Source = declarations.StartsWith('#') ? $"{declarations.Split('\n')[0]}\nnamespace My {{ {declarations.Split('\n')[1]} }}" : $"namespace My {{ {declarations} }}";

        Assert.That(Translate(Source, typeName).UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(code)}: {detail}"));
    }

    private static TranslationResult Translate(string source, string typeName)
    {
        Compilation Compilation = Sample.CreateCompilation(source: source);
        INamedTypeSymbol Type = Compilation.GetTypeByMetadataName(typeName) ?? throw new AssertionException($"The type {typeName} is not found.");

        return new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, [Type]);
    }

    private static string Normalize(string text)
        => text.Replace("\r\n", "\n", StringComparison.Ordinal);
}
