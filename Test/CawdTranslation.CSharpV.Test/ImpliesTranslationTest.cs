namespace CSharpV.Cawd.Translation.CSharpV.Test;

using System;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;

// These tests compile programs that use the implies operator with the C#V compiler, without Dafny, so that they run with the fast tests.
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
}
