namespace CSharpV.Cawd.Translation.Analysis.Test;

using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;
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
}
