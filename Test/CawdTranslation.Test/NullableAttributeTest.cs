namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class NullableAttributeTest
{
    private const string Members = """
                public string? Name;
                public static string? Shared;
                public int? Count;
                public string? Label => Name;

                /// <nothrow/>
                public void Check([NotNull] string? a, [DisallowNull] int? b, [NotNull][DisallowNull] string c) { if (a == null) throw new System.ArgumentNullException(nameof(a)); }

                /// <nothrow/>
                public bool TryGet([NotNullWhen(true)] out string? value) { value = Name; return value != null; }

                /// <nothrow/>
                public int Ignored([NotNullWhen(true)] out string? value) { value = Name; return 0; }

                /// <nothrow/>
                [return: NotNull]
                public string? Make() => "a";

                /// <nothrow/>
                [return: NotNullIfNotNull(nameof(s))]
                public string? Echo(string? s) => s;

                /// <nothrow/>
                public void Copy(string? s, [NotNullIfNotNull(nameof(s))] ref string? t) { t = s; }

                /// <nothrow/>
                public void CopyFrom(string s, [NotNullIfNotNull(nameof(s))] ref string? t) { t = s; }

                /// <nothrow/>
                [MemberNotNull(nameof(Name), nameof(Count))]
                public void Init() { Name = "a"; Count = 1; }

                /// <nothrow/>
                [MemberNotNullWhen(true, nameof(Label), nameof(Shared))]
                public bool IsReady() => Name != null && Shared != null;

                [DoesNotReturn]
                public void Fail() { throw new System.InvalidOperationException(); }

                /// <nothrow/>
                public void Require([DoesNotReturnIf(false)] bool ok, [DoesNotReturnIf(true)] bool bad) { }

                public string? Risky([NotNull] string? a) { if (a == null) throw new System.InvalidOperationException(); return a; }

                public string? Fixed { [return: NotNull] get => "x"; }

                public static string? Global { get; }

                /// <nothrow/>
                [MemberNotNull(nameof(Global))]
                public static void Setup() { }
        """;

    [TestCase("Check", "        requires {b}.HasValue?\n        modifies (iset o: object {:nowarn} | true)\n        ensures {a} != null\n    {")]
    [TestCase("TryGet", "        modifies (iset o: object {:nowarn} | true)\n        ensures result == true ==> {value} != null\n    {")]
    [TestCase("Ignored", "        modifies (iset o: object {:nowarn} | true)\n    {")]
    [TestCase("Make", "?)\n        ensures result != null\n    {")]
    [TestCase("Echo", "?)\n        ensures {s} != null ==> result != null\n    {")]
    [TestCase("Copy", "        modifies (iset o: object {:nowarn} | true)\n        ensures {s} != null ==> {t} != null\n    {")]
    [TestCase("CopyFrom", "        modifies (iset o: object {:nowarn} | true)\n        ensures {t} != null\n    {")]
    [TestCase("Init", "        modifies (iset o: object {:nowarn} | true)\n        ensures this.{Name} != null && this.{Count}.HasValue?\n    {")]
    [TestCase("Setup", "        modifies (iset o: object {:nowarn} | true)\n        ensures {Global} != null\n    {")]
    [TestCase("IsReady", "        reads *\n        ensures result == true ==> (this.{Label}() != null && {Shared} != null)\n    {")]
    [TestCase("Fail", "        modifies (iset o: object {:nowarn} | true)\n        ensures result.Normal? ==> (false)\n    {")]
    [TestCase("Require", "        modifies (iset o: object {:nowarn} | true)\n        ensures {ok}\n        ensures !{bad}\n    {")]
    [TestCase("Risky", "        modifies (iset o: object {:nowarn} | true)\n        ensures result.Normal? ==> ({a} != null)\n    {")]
    public void TestMethod(string methodName, string expected)
    {
        Compilation Compilation = CreateCompilation(Members);
        INamedTypeSymbol Type = Compilation.GetTypeByMetadataName("My.Box") ?? throw new AssertionException("No type My.Box.");
        IMethodSymbol Method = Type.GetMembers(methodName).OfType<IMethodSymbol>().Single();
        string Id = Method.GetDocumentationCommentId() ?? throw new AssertionException($"No ID for {methodName}.");
        string Content = Translate(Compilation).DafnyFiles[0].Content;
        string Expected = expected.Replace("{Name}", Names.Get(IdentifierKind.Field, "F:My.Box.Name"), StringComparison.Ordinal)
                                  .Replace("{Count}", Names.Get(IdentifierKind.Field, "F:My.Box.Count"), StringComparison.Ordinal)
                                  .Replace("{Label}", Names.Get(IdentifierKind.Method, "get_Label"), StringComparison.Ordinal)
                                  .Replace("{Global}", $"{Names.Get(IdentifierKind.Trait, "T:My.Box")}.{Names.Get(IdentifierKind.Method, "get_Global")}()", StringComparison.Ordinal)
                                  .Replace("{Shared}", $"{Names.Get(IdentifierKind.StaticStateFunction, "T:My.Box")}().{Names.Get(IdentifierKind.Field, "F:My.Box.Shared")}", StringComparison.Ordinal);

        foreach (IParameterSymbol Parameter in Method.Parameters)
            Expected = Expected.Replace($"{{{Parameter.Name}}}", Names.Get(IdentifierKind.Parameter, $"{Id}/{Parameter.Name}"), StringComparison.Ordinal);

        // Make, Echo and IsReady are pure methods, translated to functions.
        string Name = $" {Names.Get(IdentifierKind.Method, Id[(Id.IndexOf("Box.", StringComparison.Ordinal) + 4)..])}(";
        int MethodStart = Content.IndexOf($"method{Name}", StringComparison.Ordinal);
        int Start = MethodStart >= 0 ? MethodStart : Content.IndexOf($"function{Name}", StringComparison.Ordinal);
        int End = Content.IndexOf("\n    {", Start, StringComparison.Ordinal) + "\n    {".Length;

        Assert.That(Content[Start..End], Does.EndWith(Expected));
    }

    [Test]
    public void TestPureGetter()
    {
        string Content = Translate(CreateCompilation(Members)).DafnyFiles[0].Content;
        string Fixed = Names.Get(IdentifierKind.Method, "get_Fixed");

        Assert.That(Content, Does.Contain($"function {Fixed}(): (result: "), "A function whose getter has an ensures clause names its result.");
        Assert.That(Content, Does.Contain("?)\n        ensures result != null\n    {"), "A state-free getter has no reads clause.");
    }

    [TestCase("[MemberNotNull(nameof(Make))]\npublic void Bad() { }\npublic string? Make() => null;", "CAWD6008: The member Make named by an attribute of My.Box.Bad() is not a field or a property whose get accessor is a pure getter.")]
    [TestCase("[MemberNotNull(\"Unknown\")]\npublic void Bad() { }", "CAWD6008: The member Unknown named by an attribute of My.Box.Bad() is not a field or a property whose get accessor is a pure getter.")]
    public void TestUnsupportedMember(string members, string expected)
        => Assert.That(Translate(CreateCompilation(members)).UnsupportedFeature.Message, Is.EqualTo(expected));

    [Test]
    public void TestConstructor()
    {
        string Content = Translate(CreateCompilation("public string? Name;\n[MemberNotNull(nameof(Name))]\npublic Box([DisallowNull] string? name) { Name = name; }")).DafnyFiles[0].Content;

        Assert.That(Content, Does.Not.Contain("requires").And.Not.Contain("ensures"), "Constructors get no clause from attributes.");
    }

    private static Microsoft.CodeAnalysis.CSharp.CSharpCompilation CreateCompilation(string members)
        => Sample.CreateCompilation(source: $$"""
            #nullable enable
            using System.Diagnostics.CodeAnalysis;
            namespace My
            {
                public class Box
                {
                    {{members}}
                }
            }
            """);

    private static TranslationResult Translate(Compilation compilation)
    {
        INamedTypeSymbol Type = compilation.GetTypeByMetadataName("My.Box") ?? throw new AssertionException("No type My.Box.");

        return new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(compilation, [Type]);
    }
}
