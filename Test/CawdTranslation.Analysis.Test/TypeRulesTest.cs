namespace CSharpV.Cawd.Translation.Analysis.Test;

using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;
using NUnit.Framework;

[TestFixture]
internal class TypeRulesTest
{
    [TestCase("(int A, int B)", "(int C, int D)", true, TestName = "Tuples with other element names.")]
    [TestCase("(int A, int B)", "(int C, long D)", false, TestName = "Tuples with other element types.")]
    [TestCase("(int A, int B)", "(int A, int B, int C)", false, TestName = "Tuples with other numbers of elements.")]
    [TestCase("(int A, (int B, int C) D)", "(int E, (int F, int G) H)", true, TestName = "Nested tuples with other element names.")]
    [TestCase("(int A, int B)[]", "(int C, int D)[]", true, TestName = "Arrays of tuples with other element names.")]
    [TestCase("(int A, int B)[]", "(int C, int D)[,]", false, TestName = "Arrays with other ranks.")]
    [TestCase("int[]", "long[]", false, TestName = "Arrays with other element types.")]
    [TestCase("System.Func<(int A, int B)>", "System.Func<(int C, int D)>", true, TestName = "Generic types of tuples with other element names.")]
    [TestCase("System.Func<int>", "System.Func<long>", false, TestName = "Generic types with other type arguments.")]
    [TestCase("System.Func<int>", "System.Predicate<int>", false, TestName = "Other generic types.")]
    [TestCase("(int A, int B)[]", "(int A, int B)", false, TestName = "An array and a tuple.")]
    [TestCase("(int A, int B)", "System.Func<int>", false, TestName = "A tuple and another generic type.")]
    [TestCase("int", "int", true, TestName = "The same type.")]
    [TestCase("int", "long", false, TestName = "Types that are not generic.")]
    public void TestSameIgnoringTupleNames(string firstType, string secondType, bool expected)
    {
        Compilation Compilation = Sample.CreateCompilation(source: $"public class Shape {{ public void Run({firstType} first, {secondType} second) {{ }} }}");
        INamedTypeSymbol Shape = Compilation.GetTypeByMetadataName("Shape") ?? throw new AssertionException("The class Shape is not found.");
        IMethodSymbol Run = (IMethodSymbol)Shape.GetMembers("Run")[0];

        Assert.That(TypeRules.IsSameIgnoringTupleNames(Run.Parameters[0].Type, Run.Parameters[1].Type), Is.EqualTo(expected));
    }
}
