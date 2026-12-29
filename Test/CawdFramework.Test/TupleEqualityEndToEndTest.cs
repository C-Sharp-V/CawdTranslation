namespace CSharpV.Cawd.Framework.Test;

using System;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

// These tests translate and verify comparisons of tuples with nullable tuples, null, default values and floating-point elements.
[TestFixture]
[Category("Collections")]
internal class TupleEqualityEndToEndTest
{
    [TestCase("(int, int)? x = (1, 2); (int, int) y = (1, 2); return Check(x == y) + Check(y == x) + Check(x == (1, 2));", TestName = "A nullable tuple equal to a tuple")]
    [TestCase("(int, int)? x = null; (int, int) y = (0, 0); return Check(x != y) + Check(y != x) + Check(x == default);", TestName = "Null is different from any tuple")]
    [TestCase("(int, int)? x = (1, 2); (long, int) y = (1, 2); (long, int) z = (1, 3); return Check(x == y) + Check(x != z);", TestName = "Elements of different integer types")]
    [TestCase("(int?, int) x = (null, 1); (int, int)? y = null; return Check(x == (null, 1)) + Check((y, 1) == (null, 1)) + Check((null, 1) == (null, 1));", TestName = "Literals with null")]
    [TestCase("((int?, int)?, int) x = ((null, 1), 2); return Check(x == ((null, 1), 2));", TestName = "A nested literal with null")]
    [TestCase("(int, int?) x = (0, null); return Check(x == default) + Check(x == (0, (int?)null)) + Check(x != (0, default(int)));", TestName = "Default values")]
    [TestCase("int? x = default(int); int? y = default; return Check(x == 0) + Check(x != default) + Check(y == default);", TestName = "The default value of the underlying type")]
    [TestCase("(double, int) x = (double.NaN, 1); (double, int)? y = (0.5, 1); return Check(x != (double.NaN, 1)) + Check(y == (0.5, 1));", TestName = "NaN is different from itself")]
    public void TestVerified(string body)
    {
        int ExitCode = Verify(body, out string Output);

        Assert.That(ExitCode, Is.Zero, Output);
    }

    [TestCase("(int, int)? x = null; (int, int) y = (0, 0); return Check(x == y);", TestName = "Null is not equal to a tuple")]
    [TestCase("int? x = default(int); return Check(x == null);", TestName = "The default value of the underlying type is not null")]
    [TestCase("(double, int) x = (double.NaN, 1); return Check(x == (double.NaN, 1));", TestName = "NaN is not equal to itself")]
    public void TestNotVerified(string body)
    {
        int ExitCode = Verify(body, out string Output);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(ExitCode, Is.Not.Zero);
        Assert.That(Output, Does.Contain("function precondition could not be proved"));
        Assert.That(Output, Does.Contain(" 1 error"));
    }

    private static int Verify(string body, out string output)
    {
        string Source = $$"""
            #nullable enable
            namespace Sample
            {
                public static class User
                {
                    public static int Use() { {{body}} }

                    /// <precondition condition="condition" cref="System.ArgumentException"/>
                    /// <nothrow/>
                    public static int Check(bool condition) => condition ? 1 : 0;
                }
            }
            """;

        ImmutableArray<SyntaxTree> Trees = [CSharpSyntaxTree.ParseText(Source)];
        CSharpCompilation Compilation = EndToEnd.CreateNetCompilation("Sample", Trees);

        Assert.That(Compilation.GetDiagnostics().Where(p => p.Severity == DiagnosticSeverity.Error), Is.Empty);

        TranslationResult Result = EndToEnd.Translate(Compilation, Trees);

        Assert.That(Result.UnsupportedFeatures.Select(p => p.Message), Is.Empty);
        return EndToEnd.Verify(Result, out output);
    }
}
