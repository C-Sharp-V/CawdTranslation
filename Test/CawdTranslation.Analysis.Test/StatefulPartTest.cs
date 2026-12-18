namespace CSharpV.Cawd.Translation.Analysis.Test;

using System.Linq;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;

[TestFixture]
internal class StatefulPartTest
{
    [TestCase("p + 1", "", TestName = "A built-in operator on a parameter.")]
    [TestCase("-p", "", TestName = "A built-in unary operator.")]
    [TestCase("(long)p", "", TestName = "A built-in conversion.")]
    [TestCase("p > 0 ? p : 0", "", TestName = "A conditional expression.")]
    [TestCase("typeof(int)", "", TestName = "A typeof expression.")]
    [TestCase("(p, p) == (p, 1)", "(p, p) == (p, 1)", TestName = "A comparison of tuples, which is not a binary operation.")]
    [TestCase("Field", "Field", TestName = "A mutable field.")]
    [TestCase("ReadOnlyField + Constant", "", TestName = "A readonly field and a constant.")]
    [TestCase("Auto", "", TestName = "An auto-property without set accessor.")]
    [TestCase("Mutable", "Mutable", TestName = "An auto-property with a set accessor.")]
    [TestCase("Make()", "", TestName = "A call of a pure method that reads no state.")]
    [TestCase("Next()", "Next()", TestName = "A call of a method with an effect.")]
    [TestCase("a.Length", "", TestName = "The length of an array.")]
    [TestCase("a[0]", "a[0]", TestName = "An element of an array.")]
    [TestCase("s + s", "", TestName = "A concatenation of strings.")]
    [TestCase("s == s", "", TestName = "A comparison of strings.")]
    [TestCase("s[^1]", "", TestName = "An index from the end of a string.")]
    [TestCase("s[1..]", "", TestName = "A range of a string.")]
    [TestCase("u == v", "", TestName = "A comparison of records whose fields are compared without state.")]
    [TestCase("m == n", "m == n", TestName = "A comparison of records whose comparison depends on itself.")]
    [TestCase("seq.Count()", "", TestName = "A LINQ call on a sequence parameter.")]
    [TestCase("a.Count()", "a.Count()", TestName = "A LINQ call on an array.")]
    [TestCase("seq.ToList()", "seq.ToList()", TestName = "A materialization to a class.")]
    [TestCase("seq.Concat(seq).Count()", "", TestName = "A chain whose second source is a sequence parameter.")]
    [TestCase("seq.Concat(a).Count()", "seq.Concat(a)", TestName = "A chain whose second source is an array.")]
    [TestCase("s != s", "", TestName = "A comparison of strings with !=.")]
    [TestCase("q == null", "", TestName = "A comparison of a nullable value.")]
    [TestCase("q.HasValue && q.GetValueOrDefault() > 0", "", TestName = "Members of a nullable value type.")]
    [TestCase("q ?? 0", "", TestName = "A coalesce expression.")]
    [TestCase("c == d", "", TestName = "A comparison of records with a declared Equals method.")]
    [TestCase("x == y", "", TestName = "A comparison of classes with an equality operator.")]
    [TestCase("-x", "-x", TestName = "A user-defined unary operator.")]
    [TestCase("(int)x", "(int)x", TestName = "A user-defined conversion.")]
    [TestCase("list[^1]", "list[^1]", TestName = "An index from the end of a list.")]
    [TestCase("span[^1]", "span[^1]", TestName = "An index from the end of a span, which reads its elements.")]
    [TestCase("span[1..].Length", "", TestName = "A range of a span.")]
    [TestCase("(ImmutableArray<int>)[.. seq]", "", TestName = "A spread of a sequence parameter in a structure.")]
    [TestCase("(ImmutableArray<int>)[.. a]", ".. a", TestName = "A spread of an array in a structure.")]
    [TestCase("new List<int>()", "new List<int>()", TestName = "The creation of a class.")]
    [TestCase("seq.ToImmutableArray()", "", TestName = "A materialization to a structure.")]
    [TestCase("e == f", "e == f", TestName = "A comparison of records with a declared Equals method and a mutable field.")]
    [TestCase("x == 1", "", TestName = "A comparison with an equality operator whose operands have different types.")]
    [TestCase("ver == ver", "", TestName = "A comparison of a framework type whose equality operator is not a framework function.")]
    [TestCase("wspan[1..].Length", "", TestName = "A range of a writable span.")]
    [TestCase("g == h", "g == h", TestName = "A comparison of records with a field that is not readonly.")]
    public void TestFindStatefulPart(string expression, string expected)
        => Assert.That(FindStatefulPart(expression), Is.EqualTo(expected));

    [Test]
    public void TestUnsupportedArrayMember()
        => Assert.That(() => FindStatefulPart("a.Rank"), Throws.TypeOf<UnsupportedException>().With.Message.EqualTo("CAWD3012: The member get_Rank of an array is not supported."));

    [Test]
    public void TestStringEqualityFunction()
    {
        Compilation Compilation = Sample.CreateCompilation(source: string.Empty);
        using AnalysisServices Services = new(Compilation);
        INamedTypeSymbol StringType = Compilation.GetSpecialType(SpecialType.System_String);

        IMethodSymbol? Function = Services.Analysis.GetEqualityFunction(StringType);

        Assert.That(Function?.GetDocumentationCommentId(), Is.EqualTo(TestFramework.StringEqualityId));
    }

    // The first part of the expression that reads mutable state, or an empty string if there is none.
    private static string FindStatefulPart(string expression)
    {
        string Source = $$"""
            #nullable enable
            using System;
            using System.Collections.Generic;
            using System.Collections.Immutable;
            using System.Linq;

            namespace My
            {
                public record Point(int X, int Y);
                public record Node(int Value, Node? Next);

                public record Custom(int A)
                {
                    public virtual bool Equals(Custom? other) => other is not null && A == other.A;
                    public override int GetHashCode() => A;
                }

                public record Mutable(int A)
                {
                    public int B;
                    public virtual bool Equals(Mutable? other) => other is not null && A == other.A;
                    public override int GetHashCode() => A;
                }

                public record Loose(int A)
                {
                    public int B;
                }

                public class Money
                {
                    public int V;
                    public static bool operator ==(Money a, Money b) => a.V == b.V;
                    public static bool operator !=(Money a, Money b) => a.V != b.V;
                    public static bool operator ==(Money a, int b) => a.V == b;
                    public static bool operator !=(Money a, int b) => a.V != b;
                    public static Money operator -(Money a) => a;
                    public static explicit operator int(Money a) => a.V;
                    public override bool Equals(object? o) => o is Money m && m.V == V;
                    public override int GetHashCode() => V;
                }

                public class Holder
                {
                    public const int Constant = 2;
                    public int Field;
                    public readonly int ReadOnlyField = 1;
                    public int Auto { get; }
                    public int Mutable { get; set; }
                    public static int Make() => 1;
                    public int Next() => Field++;
                    public object Probe(int p, int[] a, string s, IEnumerable<int> seq, Point u, Point v, Node m, Node n, int? q, Custom c, Custom d, Money x, Money y, List<int> list, ReadOnlySpan<char> span, Span<char> wspan, Mutable e, Mutable f, Version ver, Loose g, Loose h) => {{expression}};
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source, isLinqReferenced: true);
        using AnalysisServices Services = new(Compilation);
        IMethodSymbol Probe = Compilation.GetTypeByMetadataName("My.Holder")?.GetMembers("Probe").OfType<IMethodSymbol>().Single() ?? throw new AssertionException("The method Probe is not found.");
        MethodDeclarationSyntax Declaration = (MethodDeclarationSyntax)Probe.DeclaringSyntaxReferences.Single().GetSyntax();
        ExpressionSyntax Body = Declaration.ExpressionBody?.Expression ?? throw new AssertionException("The method Probe has no expression body.");
        IOperation Operation = Compilation.GetSemanticModel(Declaration.SyntaxTree).GetOperation(Body) ?? throw new AssertionException("The expression has no operation.");

        Diagnostic[] ErrorList = [.. Compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error)];

        return ErrorList.Length > 0
            ? throw new AssertionException($"The program doesn't compile: {ErrorList[0]}")
            : Services.Analysis.FindStatefulPart(Operation, Probe)?.Syntax.ToString() ?? string.Empty;
    }
}
