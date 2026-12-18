namespace CSharpV.Cawd.Translation.Test;

using System;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using NUnit.Framework;

[TestFixture]
internal class NullConditionTest
{
    private const string RunId = "M:My.Shape.Run``1(System.String,My.Shape,``0,System.Func{System.Int32})";

    [TestCase("s is not null", "!(false)")]
    [TestCase("s != null", "true")]
    [TestCase("null != o", "true")]
    [TestCase("o == null", "false")]
    [TestCase("o is null", "false")]
    [TestCase("x is not null", "!(false)")]
    [TestCase("x != null", "true")]
    public void TestPreconditions(string condition, string expected)
    {
        string Tags = $"""
            /// <precondition condition="{condition}" cref="System.ArgumentNullException"/>
            /// <nothrow/>
            """;

        Assert.That(Translate(Tags, "return o;"), Does.Contain($"        requires {expected}\n"));
    }

    [Test]
    public void TestPostcondition()
    {
        const string Tags = """
            /// <nothrow/>
            /// <postcondition condition="result is not null"/>
            """;

        Assert.That(Translate(Tags, "return o;"), Does.Contain("        ensures !(false)\n"));
    }

    [Test]
    public void TestInvariant()
    {
        const string Source = """
            #nullable enable
            namespace My
            {
                /// <invariant condition="Name != null &amp;&amp; Name.Length &gt; 0"/>
                public class Label
                {
                    /// <nothrow/>
                    public Label() { Name = "a"; }

                    /// <nothrow/>
                    public string Name { get; }
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        INamedTypeSymbol Type = Compilation.GetTypeByMetadataName("My.Label") ?? throw new AssertionException("No type My.Label.");
        TranslationResult Result = new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(Compilation, [Type]);
        string Content = Result.Status == TranslationStatus.Success ? Result.DafnyFiles.First(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:My.Label")}.dfy").Content : Result.UnsupportedFeature.Message;

        Assert.That(Content, Does.Contain("true && ("));
    }

    [Test]
    public void TestGuards()
    {
        const string Body = """
            Shape Local = o;
            if (Local is null) throw new System.ArgumentNullException(nameof(o));
            if (null == s) { throw new System.ArgumentNullException(nameof(s)); }
            if (x == null) throw new System.ArgumentNullException(nameof(x));
            return o;
            """;

        string Shape = Names.Get(IdentifierKind.Trait, "T:My.Shape");
        string Local = Names.Get(IdentifierKind.Variable, $"{RunId}/Local");
        string O = Names.Get(IdentifierKind.Parameter, $"{RunId}/o");

        Assert.That(Translate("/// <nothrow/>", Body), Does.Contain(
            "    {\n" +
            $"        var {Local}: {Shape} := {O};\n" +
            $"        result := {O};\n" +
            "        return;\n" +
            "    }\n"));
    }

    [Test]
    public void TestGuardThatCanFail()
    {
        const string Body = """
            Shape? Other = null;
            if (Other is null) throw new System.ArgumentNullException(nameof(o));
            return o;
            """;

        string Other = Names.Get(IdentifierKind.Variable, $"{RunId}/Other");

        Assert.That(Translate("/// <nothrow/>", Body), Does.Contain($"        if ({Other} == null)\n"));
    }

    [TestCase("if (f is null) throw new System.ArgumentNullException(nameof(f)); return o;", "A value of type My.Shape is compared with null, but its type cannot be null.")]
    [TestCase("if (o is null) throw new System.ArgumentNullException(nameof(o)); else return f; return o;", "A value of type My.Shape is compared with null, but its type cannot be null.")]
    [TestCase("if (o is null) return f; return o;", "A value of type My.Shape is compared with null, but its type cannot be null.")]
    [TestCase("bool IsNull = o == null; return o;", "The value o is compared with null, but its type cannot be null.")]
    public void TestCodeComparisons(string body, string detail)
        => Assert.That(TranslateResult("/// <nothrow/>", body).UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(UnsupportedCode.NullComparison)}: {detail}"));

    [Test]
    public void TestLocationInCondition()
    {
        const string Condition = "g == g";
        const string Tags = $"""
            /// <precondition condition="{Condition}" cref="System.ArgumentException"/>
            /// <nothrow/>
            """;

        Compilation Compilation = CreateCompilation(Tags, "return o;");
        TranslationResult Result = Translate(Compilation);
        Location Location = Result.UnsupportedFeature.Location;
        SyntaxTree Tree = Compilation.SyntaxTrees.Single();
        int Start = Tree.GetText().ToString().IndexOf(Condition, StringComparison.Ordinal);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.UnsupportedFeature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(UnsupportedCode.FunctionComparison)}: The operator of {Condition} compares a Func value."));
        Assert.That(Location.SourceTree, Is.SameAs(Tree));
        Assert.That(Location.SourceSpan, Is.EqualTo(new TextSpan(Start, Condition.Length)));
    }

    private static string Translate(string tags, string body)
    {
        TranslationResult Result = TranslateResult(tags, body);

        return Result.Status == TranslationStatus.Success
            ? Result.DafnyFiles.First(p => p.Name == $"{Names.Get(IdentifierKind.Class, "T:My.Shape")}.dfy").Content
            : throw new AssertionException(Result.UnsupportedFeature.Message);
    }

    private static TranslationResult TranslateResult(string tags, string body)
        => Translate(CreateCompilation(tags, body));

    private static TranslationResult Translate(Compilation compilation)
    {
        INamedTypeSymbol Type = compilation.GetTypeByMetadataName("My.Shape") ?? throw new AssertionException("No type My.Shape.");

        return new Translator(new TranslatorOptions(), TestFramework.CreateDescription()).Translate(compilation, [Type]);
    }

    private static CSharpCompilation CreateCompilation(string tags, string body)
    {
        string Source = $$"""
            #nullable enable
            namespace My
            {
                public class Shape
                {
                    private Shape f = new Shape();

                    {{tags}}
                    public Shape Run<T>(string s, Shape o, T x, System.Func<int> g)
                    {
                        {{body}}
                    }
                }
            }
            """;

        return Sample.CreateCompilation(source: Source);
    }
}
