namespace CSharpV.Cawd.Translation.Analysis.Test;

using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Test;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;
using NUnit.Framework;

[TestFixture]
internal class OperatorRulesTest
{
    [TestCase(BinaryOperatorKind.Add, SpecialType.System_Int32, "+", TestName = "An arithmetic operator on integers.")]
    [TestCase(BinaryOperatorKind.LessThan, SpecialType.System_Int64, "<", TestName = "A comparison of integers.")]
    [TestCase(BinaryOperatorKind.ConditionalAnd, SpecialType.System_Boolean, "&&", TestName = "A logical operator.")]
    [TestCase(BinaryOperatorKind.Add, SpecialType.System_Boolean, null, TestName = "An arithmetic operator on bool.")]
    [TestCase(BinaryOperatorKind.LessThan, SpecialType.System_Boolean, null, TestName = "A comparison of bool.")]
    [TestCase(BinaryOperatorKind.ConditionalAnd, SpecialType.System_Int32, null, TestName = "A logical operator on integers.")]
    [TestCase(BinaryOperatorKind.Add, SpecialType.System_String, null, TestName = "A concatenation of strings.")]
    public void TestDafnyOperator(BinaryOperatorKind kind, SpecialType type, string? expected)
    {
        Compilation Compilation = Sample.CreateCompilation();

        Assert.That(OperatorRules.GetDafnyOperator(kind, Compilation.GetSpecialType(type)), Is.EqualTo(expected));
    }

    [Test]
    public void TestDafnyOperatorOfEnum()
    {
        Compilation Compilation = Sample.CreateCompilation(source: "public enum Color { Red, Green }");
        INamedTypeSymbol Color = Compilation.GetTypeByMetadataName("Color") ?? throw new AssertionException("The enum Color is not found.");

        using System.IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(OperatorRules.GetDafnyOperator(BinaryOperatorKind.LessThan, Color), Is.EqualTo("<"));
        Assert.That(OperatorRules.GetDafnyOperator(BinaryOperatorKind.Add, Color), Is.Null);
        Assert.That(OperatorRules.GetDafnyOperator(BinaryOperatorKind.Add, type: null), Is.Null);
    }

    [TestCase(BinaryOperatorKind.Divide, SpecialType.System_Int32, "CAWD5003: The operator / is applied to the signed type int.", TestName = "A division of int.")]
    [TestCase(BinaryOperatorKind.Remainder, SpecialType.System_Int64, "CAWD5003: The operator % is applied to the signed type long.", TestName = "A remainder of long.")]
    [TestCase(BinaryOperatorKind.Divide, SpecialType.System_SByte, "CAWD5003: The operator / is applied to the signed type sbyte.", TestName = "A division of sbyte.")]
    [TestCase(BinaryOperatorKind.Divide, SpecialType.System_Int16, "CAWD5003: The operator / is applied to the signed type short.", TestName = "A division of short.")]
    [TestCase(BinaryOperatorKind.Divide, SpecialType.System_IntPtr, "CAWD5003: The operator / is applied to the signed type nint.", TestName = "A division of nint.")]
    [TestCase(BinaryOperatorKind.Divide, SpecialType.System_UInt32, null, TestName = "A division of uint.")]
    [TestCase(BinaryOperatorKind.Multiply, SpecialType.System_Int32, null, TestName = "A multiplication of int.")]
    public void TestDivision(BinaryOperatorKind kind, SpecialType type, string? expected)
    {
        Compilation Compilation = Sample.CreateCompilation();
        ITypeSymbol Type = Compilation.GetSpecialType(type);

        if (expected is null)
            Assert.That(() => OperatorRules.CheckDivision(kind, Type, Location.None), Throws.Nothing);
        else
            Assert.That(() => OperatorRules.CheckDivision(kind, Type, Location.None), Throws.TypeOf<UnsupportedException>().With.Message.EqualTo(expected));
    }
}
