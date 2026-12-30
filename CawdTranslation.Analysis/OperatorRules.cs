namespace CSharpV.Cawd.Translation.Analysis;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Gives the Dafny operators and functions that translate the operators of C#.
/// </summary>
internal static class OperatorRules
{
    /// <summary>
    /// The name of the method of an equality operator.
    /// </summary>
    public const string EqualityOperatorName = "op_Equality";

    /// <summary>
    /// The name of the method of an inequality operator.
    /// </summary>
    public const string InequalityOperatorName = "op_Inequality";

    // The name of the C#V old operator. Its operator kind is not declared by the Roslyn assemblies that the library is built against, but by those of the C#V
    // compiler, which the caller uses to create the compilation.
    private const string OldName = "Old";
    private const string ImpliesOperator = "==>";

    // The name of the C#V implies operator. Its operator kind is not declared by the Roslyn assemblies that the library is built against, but by those of the C#V
    // compiler, which the caller uses to create the compilation.
    private const string ImpliesName = "Implies";

    /// <summary>
    /// The Dafny operators of the arithmetic operators.
    /// </summary>
    public static readonly ImmutableDictionary<BinaryOperatorKind, string> ArithmeticOperatorTable = new Dictionary<BinaryOperatorKind, string>
    {
        [BinaryOperatorKind.Add] = "+",
        [BinaryOperatorKind.Subtract] = "-",
        [BinaryOperatorKind.Multiply] = "*",
        [BinaryOperatorKind.Divide] = "/",
        [BinaryOperatorKind.Remainder] = "%",
    }.ToImmutableDictionary();

    /// <summary>
    /// The Dafny operators of the order comparisons.
    /// </summary>
    public static readonly ImmutableDictionary<BinaryOperatorKind, string> ComparisonOperatorTable = new Dictionary<BinaryOperatorKind, string>
    {
        [BinaryOperatorKind.LessThan] = "<",
        [BinaryOperatorKind.LessThanOrEqual] = "<=",
        [BinaryOperatorKind.GreaterThan] = ">",
        [BinaryOperatorKind.GreaterThanOrEqual] = ">=",
    }.ToImmutableDictionary();

    /// <summary>
    /// The names of the methods of C# that define the comparison operators of a type.
    /// </summary>
    public static readonly ImmutableDictionary<string, string> ComparisonMethodTable = new Dictionary<string, string>
    {
        ["=="] = EqualityOperatorName,
        ["!="] = InequalityOperatorName,
        ["<"] = "op_LessThan",
        ["<="] = "op_LessThanOrEqual",
        [">"] = "op_GreaterThan",
        [">="] = "op_GreaterThanOrEqual",
    }.ToImmutableDictionary(StringComparer.Ordinal);

    /// <summary>
    /// The prefixes of the functions of the framework that compare floating-point values.
    /// </summary>
    /// <remarks>
    /// The functions of the comparison operators and of the IEEE 754 equality, for both types.
    /// </remarks>
    public static readonly ImmutableDictionary<BinaryOperatorKind, string> FloatComparisonTable = new Dictionary<BinaryOperatorKind, string>
    {
        [BinaryOperatorKind.LessThan] = "FloatLess",
        [BinaryOperatorKind.LessThanOrEqual] = "FloatLessOrEqual",
        [BinaryOperatorKind.GreaterThan] = "FloatGreater",
        [BinaryOperatorKind.GreaterThanOrEqual] = "FloatGreaterOrEqual",
        [BinaryOperatorKind.Equals] = "FloatEqual",
        [BinaryOperatorKind.NotEquals] = "FloatNotEqual",
    }.ToImmutableDictionary();

    private static readonly ImmutableDictionary<BinaryOperatorKind, string> BooleanOperatorTable = new Dictionary<BinaryOperatorKind, string>
    {
        [BinaryOperatorKind.ConditionalAnd] = "&&",
        [BinaryOperatorKind.ConditionalOr] = "||",
        [BinaryOperatorKind.And] = "&&",
        [BinaryOperatorKind.Or] = "||",
        [BinaryOperatorKind.ExclusiveOr] = "!=",
    }.ToImmutableDictionary();

    /// <summary>
    /// Gets the Dafny operator that translates a binary operator.
    /// </summary>
    /// <param name="kind">The kind of operator.</param>
    /// <param name="type">The type of the operands.</param>
    /// <returns>The operator, or <see langword="null"/> if the translation is not a Dafny operator.</returns>
    /// <remarks>
    /// Arithmetic operators apply to integer types, ordered comparisons to integer types, decimal and enums, and logical operators to bool. The implies operator applies only to bool.
    /// </remarks>
    public static string? GetDafnyOperator(BinaryOperatorKind kind, ITypeSymbol? type)
        => type is null ? null :
           TypeRules.IsIntegerType(type) && ArithmeticOperatorTable.TryGetValue(kind, out string? Arithmetic) ? Arithmetic :
           (TypeRules.IsIntegerType(type) || TypeRules.IsDecimalType(type) || type.TypeKind == TypeKind.Enum) && ComparisonOperatorTable.TryGetValue(kind, out string? Comparison) ? Comparison :
           type.SpecialType == SpecialType.System_Boolean && BooleanOperatorTable.TryGetValue(kind, out string? Boolean) ? Boolean :
           type.SpecialType == SpecialType.System_Boolean && IsImplies(kind) ? ImpliesOperator :
           null;

    /// <summary>
    /// Gets the prefix of the function of the framework that translates a bitwise operator.
    /// </summary>
    /// <param name="kind">The kind of operator.</param>
    /// <returns>The prefix, or <see langword="null"/> if the operator is not a bitwise operator.</returns>
    public static string? GetBitwiseFunction(BinaryOperatorKind kind)
        => kind == BinaryOperatorKind.And ? "BitAnd" :
           kind == BinaryOperatorKind.Or ? "BitOr" :
           kind == BinaryOperatorKind.ExclusiveOr ? "BitXor" :
           kind == BinaryOperatorKind.LeftShift ? "ShiftLeft" :
           kind == BinaryOperatorKind.RightShift ? "ShiftRight" :
           kind == BinaryOperatorKind.UnsignedRightShift ? "UnsignedShiftRight" :
           null;

    /// <summary>
    /// Gets whether an operator is the <c>implies</c> operator of C#V.
    /// </summary>
    /// <param name="kind">The kind of operator.</param>
    /// <returns><see langword="true"/> if the operator is <c>implies</c>; otherwise, <see langword="false"/>.</returns>
    public static bool IsImplies(BinaryOperatorKind kind)
        => string.Equals(kind.ToString(), ImpliesName, StringComparison.Ordinal);

    /// <summary>
    /// Gets whether an operator is the <c>old</c> operator of C#V.
    /// </summary>
    /// <param name="kind">The kind of operator.</param>
    /// <returns><see langword="true"/> if the operator is <c>old</c>; otherwise, <see langword="false"/>.</returns>
    public static bool IsOld(UnaryOperatorKind kind)
        => string.Equals(kind.ToString(), OldName, StringComparison.Ordinal);

    /// <summary>
    /// Checks that a division or a remainder is not applied to a signed type, whose result is different in Dafny.
    /// </summary>
    /// <param name="kind">The kind of operator.</param>
    /// <param name="type">The type of the operands.</param>
    /// <param name="location">The location reported if the code is not supported.</param>
    /// <exception cref="UnsupportedException">The type is a signed integer type.</exception>
    /// <remarks>
    /// / and % are supported on unsigned integer types only, since Dafny division rounds differently for negative operands.
    /// </remarks>
    public static void CheckDivision(BinaryOperatorKind kind, ITypeSymbol type, Location location)
    {
        if (kind is BinaryOperatorKind.Divide or BinaryOperatorKind.Remainder && type.SpecialType is SpecialType.System_SByte or SpecialType.System_Int16 or SpecialType.System_Int32 or SpecialType.System_Int64 or SpecialType.System_IntPtr)
            throw UnsupportedException.Create(UnsupportedCode.SignedDivision, $"The operator {(kind == BinaryOperatorKind.Divide ? "/" : "%")} is applied to the signed type {type.ToDisplayString()}.", location);
    }

    /// <summary>
    /// Gets the counterpart of the translation of an operator, its token in the C# source.
    /// </summary>
    /// <param name="operation">The operation.</param>
    public static Counterpart GetOperatorCounterpart(IOperation operation)
        => operation.Syntax switch
        {
            AssignmentExpressionSyntax Assignment => Counterpart.Of(Assignment.OperatorToken),
            PrefixUnaryExpressionSyntax Prefix => Counterpart.Of(Prefix.OperatorToken),
            PostfixUnaryExpressionSyntax Postfix => Counterpart.Of(Postfix.OperatorToken),
            BinaryExpressionSyntax Binary => Counterpart.Of(Binary.OperatorToken),
            _ => Counterpart.Of(operation.Syntax),
        };
}
