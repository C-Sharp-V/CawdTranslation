namespace CSharpV.Cawd.Translation.Statements.Test;

using System;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using NUnit.Framework;

[TestFixture]
internal class GuardWriterTest
{
    [TestCase("ThrowIfZero(x)", "assert (x != 0)")]
    [TestCase("ThrowIfNegative(x)", "assert (x >= 0)")]
    [TestCase("ThrowIfNegativeOrZero(x)", "assert (x > 0)")]
    [TestCase("ThrowIfEqual(x, y)", "assert (x != y)")]
    [TestCase("ThrowIfNotEqual(x, y)", "assert (x == y)")]
    [TestCase("ThrowIfGreaterThan(x, y)", "assert (x <= y)")]
    [TestCase("ThrowIfGreaterThanOrEqual(x, y)", "assert (x < y)")]
    [TestCase("ThrowIfLessThan(x, y)", "assert (x >= y)")]
    [TestCase("ThrowIfLessThanOrEqual(x, y)", "assert (x > y)")]
    [TestCase("ThrowIfZero(real)", "assert FloatNotEqual(real, Literal64(0.0, 0, 0))")]
    [TestCase("ThrowIfNegativeOrZero(single)", "assert FloatGreater(single, Literal32(0.0, 0, 0))")]
    [TestCase("ThrowIfZero(money)", "assert (money != LiteralDecimal(0.0, 0))")]
    [TestCase("ThrowIfNegativeOrZero(money)", "assert (money > LiteralDecimal(0.0, 0))")]
    [TestCase("ThrowIfGreaterThan(money, money)", "assert (money <= money)")]
    [TestCase("ThrowIfEqual(real, real)", "assert (real != real)")]
    [TestCase("ThrowIfNotEqual(single, single)", "assert (single == single)")]
    public void TestComparisonGuard(string call, string expected)
    {
        string Text = WriteGuard($"System.ArgumentOutOfRangeException.{call}", out bool IsWritten);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(IsWritten, Is.True);
        Assert.That(Text, Is.EqualTo(expected));
    }

    [TestCase("maybe", true, "assert (maybe != null)")]
    [TestCase("never", false, "")]
    public void TestNullGuard(string argument, bool isWritten, string expected)
    {
        string Text = WriteGuard($"System.ArgumentNullException.ThrowIfNull({argument})", out bool IsWritten);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(IsWritten, Is.EqualTo(isWritten));
        Assert.That(Text, Is.EqualTo(expected));
    }

    [TestCase("System.ArgumentOutOfRangeException.ThrowIfNegative(real)", "The throw helper ArgumentOutOfRangeException.ThrowIfNegative is not supported with these arguments. It throws for negative zero: use ThrowIfLessThan(real, 0).")]
    [TestCase("System.ArgumentOutOfRangeException.ThrowIfNegative(money)", "The throw helper ArgumentOutOfRangeException.ThrowIfNegative is not supported with these arguments. It throws for negative zero: use ThrowIfLessThan(money, 0).")]
    [TestCase("System.ArgumentOutOfRangeException.ThrowIfNegative(big)", "The throw helper ArgumentOutOfRangeException.ThrowIfNegative is not supported with these arguments.")]
    [TestCase("System.ArgumentOutOfRangeException.ThrowIfZero(big)", "The throw helper ArgumentOutOfRangeException.ThrowIfZero is not supported with these arguments.")]
    [TestCase("System.ArgumentOutOfRangeException.ThrowIfGreaterThan(text, text)", "The throw helper ArgumentOutOfRangeException.ThrowIfGreaterThan is not supported with these arguments.")]
    [TestCase("System.ArgumentOutOfRangeException.ThrowIfEqual(version, version)", "The throw helper ArgumentOutOfRangeException.ThrowIfEqual is not supported with these arguments.")]
    [TestCase("System.ArgumentNullException.ThrowIfNull(x)", "The argument x of ThrowIfNull has a type that is not supported.")]
    public void TestUnsupportedGuard(string call, string expected)
    {
        UnsupportedException? Exception = Assert.Throws<UnsupportedException>(() => WriteGuard(call, out _));

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Exception?.Feature.Code, Is.EqualTo(UnsupportedCode.UnsupportedArgumentGuard));
        Assert.That(Exception?.Feature.Message, Is.EqualTo($"{Unsupported.GetIdentifier(UnsupportedCode.UnsupportedArgumentGuard)}: {expected}"));
    }

    [TestCase("if (never is null) throw new System.Exception();", true)]
    [TestCase("if (never == null) throw new System.Exception();", true)]
    [TestCase("if (null == never) throw new System.Exception();", true)]
    [TestCase("if (maybe is null) throw new System.Exception();", false)]
    [TestCase("if (never != null) throw new System.Exception();", false)]
    [TestCase("if (never is null) x = 0;", false)]
    [TestCase("if (never is null) throw new System.Exception(); else x = 0;", false)]
    public void TestNeverNullGuard(string statement, bool expected)
    {
        using GuardServices Services = CreateServices(statement, out MethodDeclarationSyntax Method);
        IfStatementSyntax Statement = Method.DescendantNodes().OfType<IfStatementSyntax>().Single();

        Assert.That(GuardRules.IsNeverNullGuard(Statement, Services.Sources), Is.EqualTo(expected));
    }

    private static string WriteGuard(string call, out bool isWritten)
    {
        using GuardServices Services = CreateServices($"{call};", out MethodDeclarationSyntax Method);
        IInvocationOperation Invocation = Services.Sources.GetOperation<IInvocationOperation>(Method.DescendantNodes().OfType<InvocationExpressionSyntax>().Single());
        IMethodSymbol Symbol = Services.Sources.GetSemanticModel(Method.SyntaxTree).GetDeclaredSymbol(Method) ?? throw new InvalidOperationException("The method has no symbol.");
        BodyContext Context = new(new DafnyWriter(), Symbol, isThrowing: false, []);

        isWritten = Services.Guards.WriteArgumentGuard(Context, Invocation);
        return Context.Writer.Text;
    }

    private static GuardServices CreateServices(string statement, out MethodDeclarationSyntax method)
    {
        CSharpCompilation Compilation = Sample.CreateCompilation(source: $$"""
            #nullable enable
            public class Foo
            {
                public void Test(int x, int y, double real, float single, string text, System.Version version, decimal money, System.Int128 big, object never, object? maybe)
                {
                    {{statement}}
                }
            }
            """);

        method = Compilation.SyntaxTrees[0].GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Single();
        return new GuardServices(Compilation);
    }
}
