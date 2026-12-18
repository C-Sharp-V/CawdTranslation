namespace CSharpV.Cawd.Translation.CSharpV.Test;

using System;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;

// These tests compile programs that use the implies operator with the C#V compiler and translate them, without Dafny, so that they run with the fast tests.
[TestFixture]
internal class ImpliesTranslationTest
{
    [Test]
    public void TestCompilerIsCSharpV()
    {
        ExpressionSyntax Expression = SyntaxFactory.ParseExpression("a implies b");

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Expression.Kind().ToString(), Is.EqualTo("ImpliesExpression"));
        Assert.That(Expression.ContainsDiagnostics, Is.False);
    }

    // A right operand that calls a method is evaluated in a statement, only when the left operand is true.
    [Test]
    public void TestHoistedRightOperand()
    {
        const string Source = """
            namespace Sample;

            public static class Checks
            {
                /// <nothrow/>
                public static bool IsPositive(int x) { ; return x > 0; }

                /// <nothrow/>
                public static bool Both(bool a, int x)
                {
                    bool r = a implies IsPositive(x);
                    return r;
                }
            }
            """;

        TranslationResult Result = CSharpVProgram.Translate(CSharpVProgram.Compile(Source));

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Result.Status, Is.EqualTo(TranslationStatus.Success), Result.UnsupportedFeature.Message);
        Assert.That(Result.DafnyFiles[0].Content, Does.Contain("var h_1: bool := !(p_").And.Contain("if !h_1\n"));
    }
}
