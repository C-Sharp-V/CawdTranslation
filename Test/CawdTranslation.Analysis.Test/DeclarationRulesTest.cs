namespace CSharpV.Cawd.Translation.Analysis.Test;

using System;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;

[TestFixture]
internal class DeclarationRulesTest
{
    [TestCase("public int Reset() => start = 0;", "CAWD2014: The parameter start of the primary constructor of My.Counter is assigned.", TestName = "An assignment.")]
    [TestCase("public int Next() => start++;", "CAWD2014: The parameter start of the primary constructor of My.Counter is assigned.", TestName = "A postfix increment.")]
    [TestCase("public int Next() => --start;", "CAWD2014: The parameter start of the primary constructor of My.Counter is assigned.", TestName = "A prefix decrement.")]
    [TestCase("public void Reset() => Change(ref start);\nprivate static void Change(ref int x) { }", "CAWD2014: The parameter start of the primary constructor of My.Counter is assigned.", TestName = "A ref argument.")]
    [TestCase("public void Reset() { (start, _) = (1, 2); }", "CAWD2014: The parameter start of the primary constructor of My.Counter is assigned.", TestName = "A deconstruction.")]
    [TestCase("public void Reset() { start += 1; }", "CAWD2014: The parameter start of the primary constructor of My.Counter is assigned.", TestName = "A compound assignment.")]
    [TestCase("public bool Parse() => int.TryParse(string.Empty, out start);", "CAWD2014: The parameter start of the primary constructor of My.Counter is assigned.", TestName = "An out argument.")]
    [TestCase("public int Get() => start;", null, TestName = "A read.")]
    [TestCase("public int Get() { int y = 0; y = start; return y; }", null, TestName = "A read on the right side of an assignment.")]
    [TestCase("public int Get() { int y = start; return y; }", null, TestName = "A read in the initializer of a local variable.")]
    [TestCase("public int Negate() => -start;", null, TestName = "A negation.")]
    [TestCase("public int Complement() => ~start;", null, TestName = "A complement.")]
    [TestCase("public int Read() => Read(in start);\nprivate static int Read(in int x) => x;", null, TestName = "An in argument.")]
    public void TestCapturedParameters(string members, string? expected)
    {
        string Source = $$"""
            namespace My
            {
                public class Counter(int start)
                {
                    {{members}}
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        INamedTypeSymbol Counter = Compilation.GetTypeByMetadataName("My.Counter") ?? throw new AssertionException("The type My.Counter is not found.");

        Assert.That(Compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error), Is.Empty);

        if (expected is null)
            Assert.That(DeclarationRules.GetCapturedParameters(Counter).Select(p => p.Parameter.Name), Is.EqualTo(["start"]));
        else
            Assert.That(() => DeclarationRules.GetCapturedParameters(Counter), Throws.TypeOf<UnsupportedException>().With.Message.EqualTo(expected));
    }

    [TestCase("init => field = value.Trim();", true, TestName = "An expression body that assigns the field.")]
    [TestCase("init { field = value.Trim(); }", true, TestName = "A block that assigns the field.")]
    [TestCase("init;", false, TestName = "An accessor without body.")]
    [TestCase("init { }", false, TestName = "An empty block.")]
    [TestCase("init { field = value; field = value; }", false, TestName = "A block with two statements.")]
    [TestCase("init { return; }", false, TestName = "A block whose statement is not an expression.")]
    [TestCase("init => field += value;", false, TestName = "A compound assignment.")]
    [TestCase("init => Other = value;", false, TestName = "An assignment of another member.")]
    public void TestNormalizingInit(string accessor, bool expected)
    {
        CompilationUnitSyntax Unit = SyntaxFactory.ParseCompilationUnit($"public class C {{ public string Other = string.Empty; public string P {{ get; {accessor} }} }}");
        AccessorDeclarationSyntax Init = Unit.DescendantNodes().OfType<AccessorDeclarationSyntax>().Single(p => p.Keyword.IsKind(SyntaxKind.InitKeyword));

        Assert.That(DeclarationRules.IsNormalizingInit(Init), Is.EqualTo(expected));
    }

    [Test]
    public void TestInstanceAndStaticFields()
    {
        const string Source = """
            namespace My
            {
                public class Holder
                {
                    public int A;
                    public static int B;
                    public const int C = 1;
                    public int P { get; set; }
                    public static int Q { get; }
                    public int R => 0;
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        INamedTypeSymbol Holder = Compilation.GetTypeByMetadataName("My.Holder") ?? throw new AssertionException("The type My.Holder is not found.");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(DeclarationRules.GetInstanceFields(Holder).Select(p => p.Member.Name), Is.EqualTo(["A", "P"]));
        Assert.That(DeclarationRules.GetStaticFields(Holder).Select(p => p.Member.Name), Is.EqualTo(["B", "Q"]));
    }

    [Test]
    public void TestTypeParametersOfLocalFunctionInLambda()
    {
        const string Source = """
            public class Holder
            {
                public int Run<T>()
                {
                    System.Func<int> f = () =>
                    {
                        int Local<U>() => 0;
                        return Local<int>();
                    };

                    return f();
                }
            }
            """;

        Compilation Compilation = Sample.CreateCompilation(source: Source);
        SyntaxTree Tree = Compilation.SyntaxTrees.Single();
        LocalFunctionStatementSyntax Declaration = Tree.GetRoot().DescendantNodes().OfType<LocalFunctionStatementSyntax>().Single();
        IMethodSymbol Local = Compilation.GetSemanticModel(Tree).GetDeclaredSymbol(Declaration) ?? throw new AssertionException("The local function has no symbol.");

        Assert.That(DeclarationRules.GetLocalFunctionTypeParameters(Local).Select(p => p.Name), Is.EqualTo(["T", "U"]));
    }
}
