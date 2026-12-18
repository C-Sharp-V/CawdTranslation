namespace CSharpV.Cawd.Translation.Analysis.Test;

using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;

[TestFixture]
internal class SupportRulesTest
{
    // The translation library doesn't reject a compilation with errors: an extension block that declares a field, which C# rejects, still has a field symbol.
    [Test]
    public void TestExtensionMemberThatIsNotMethodOrProperty()
    {
        const string Source = "public static class Extensions { extension(int x) { public int Field; } }";

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        INamedTypeSymbol Extension = Compilation.GetTypeByMetadataName("Extensions")?.GetTypeMembers().Single() ?? throw new AssertionException("The extension block is not found.");

        Assert.That(() => SupportRules.CheckExtensionBlock(Extension), Throws.TypeOf<UnsupportedException>().With.Message.EqualTo("CAWD2023: The extension member Field is not a method or a property."));
    }

    [TestCase("extension(scoped System.ReadOnlySpan<int> x) { public int First() => x[0]; }", "CAWD2023: The receiver of the extension block for System.ReadOnlySpan<int> has a modifier.", TestName = "A scoped receiver.")]
    [TestCase("extension(int x) { public int Twice => x * 2; public int Half() => x / 2; }", null, TestName = "A property and a method.")]
    public void TestExtensionBlock(string block, string? expected)
    {
        string Source = $"public static class Extensions {{ {block} }}";

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        INamedTypeSymbol Extension = Compilation.GetTypeByMetadataName("Extensions")?.GetTypeMembers().Single() ?? throw new AssertionException("The extension block is not found.");

        if (expected is null)
            Assert.That(() => SupportRules.CheckExtensionBlock(Extension), Throws.Nothing);
        else
            Assert.That(() => SupportRules.CheckExtensionBlock(Extension), Throws.TypeOf<UnsupportedException>().With.Message.EqualTo(expected));
    }

    [TestCase("public static Person operator +(Person a, Person b) => a;", "CAWD1018: The record Person declares its own equality operators.", TestName = "An operator.")]
    [TestCase("public Person(int value) { }", null, TestName = "A constructor with a parameter of another type.")]
    public void TestRecord(string members, string? expected)
    {
        string Source = $"public record Person {{ {members} }}";

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        INamedTypeSymbol Person = Compilation.GetTypeByMetadataName("Person") ?? throw new AssertionException("The record is not found.");

        if (expected is null)
            Assert.That(() => SupportRules.CheckRecord(Person, Location.None), Throws.Nothing);
        else
            Assert.That(() => SupportRules.CheckRecord(Person, Location.None), Throws.TypeOf<UnsupportedException>().With.Message.EqualTo(expected));
    }

    [TestCase("Field", "field", TestName = "A field.")]
    [TestCase("Changed", "event", TestName = "An event.")]
    [TestCase(".ctor", "constructor", TestName = "A constructor.")]
    [TestCase(".cctor", "constructor", TestName = "A static constructor.")]
    [TestCase("op_Addition", "operator", TestName = "An operator.")]
    [TestCase("op_Implicit", "operator", TestName = "A conversion.")]
    [TestCase("Method", null, TestName = "A method.")]
    public void TestGeneratedMember(string name, string? kind)
    {
        const string Source = """
            public class Holder
            {
                public int Field;
                public event System.EventHandler? Changed;
                static Holder() { }
                public Holder() { }
                public static Holder operator +(Holder a, Holder b) => a;
                public static implicit operator int(Holder a) => 0;
                public void Method() { }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        INamedTypeSymbol Holder = Compilation.GetTypeByMetadataName("Holder") ?? throw new AssertionException("The type is not found.");
        ISymbol Member = Holder.GetMembers(name).First();

        if (kind is null)
            Assert.That(() => SupportRules.CheckGeneratedMember(Holder, Member), Throws.Nothing);
        else
            Assert.That(() => SupportRules.CheckGeneratedMember(Holder, Member), Throws.TypeOf<UnsupportedException>().With.Message.EqualTo($"CAWD1002: The generated {kind} {Member.ToDisplayString()} of Holder is not supported in a type written by hand."));
    }

    [TestCase("var f = (int x = 1) => x;", TestName = "A default value.")]
    [TestCase("var f = (params int[] x) => x.Length;", TestName = "A params parameter.")]
    [TestCase("SpanReader f = (scoped System.ReadOnlySpan<int> x) => x.Length;", TestName = "A scoped parameter.")]
    [TestCase("Reader f = (ref int x) => x;", TestName = "A ref parameter.")]
    public void TestLambdaParameter(string statement)
    {
        string Source = $$"""
            public delegate int Reader(ref int x);

            public delegate int SpanReader(scoped System.ReadOnlySpan<int> x);

            public class Holder
            {
                public void Run()
                {
                    {{statement}}
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        SyntaxTree Tree = Compilation.SyntaxTrees.Single();
        ParameterSyntax Declaration = Tree.GetRoot().DescendantNodes().OfType<ParenthesizedLambdaExpressionSyntax>().Single().ParameterList.Parameters.Single();
        IParameterSymbol Parameter = Compilation.GetSemanticModel(Tree).GetDeclaredSymbol(Declaration) as IParameterSymbol ?? throw new AssertionException("The parameter has no symbol.");

        Assert.That(() => SupportRules.CheckLambdaParameter(Parameter), Throws.TypeOf<UnsupportedException>().With.Message.EqualTo("CAWD2015: The parameter x of a lambda has a modifier or a default value, or is a discard."));
    }
}
