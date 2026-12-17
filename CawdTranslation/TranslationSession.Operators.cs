namespace CSharpV.Cawd.Translation;

using System;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates the operators and conversions declared by framework types, which the framework declares as framework functions, and the operators lifted to
/// nullable value types (see the Binary Operators and Nullable Value Types sections of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    // An operator or a conversion of a type declared in the framework, other than System.String, that the framework declares as a framework function.
    private bool IsFrameworkOperator(IMethodSymbol method)
        => method.DeclaringSyntaxReferences.IsEmpty &&
           method.ContainingType.SpecialType != SpecialType.System_String &&
           framework.IsFunction(method.OriginalDefinition, out _);

    // <<#type>>.<<#name>>(<<operands>>), with the operator of a framework type. Other user-defined operators and conversions are not supported.
    private void WriteOperatorFunction(DafnyWriter writer, IOperation operation, IMethodSymbol method, Action<DafnyWriter>[] operands, Counterpart counterpart)
    {
        Location OperationLocation = operation.Syntax.GetLocation();

        if (!IsFrameworkOperator(method) && MemberRules.IsExternalValueMember(method))
            throw MemberRules.CreateExternalValueMemberException(method, OperationLocation);

        if (!IsFrameworkOperator(method))
            throw UnsupportedException.Create(UnsupportedCode.UserDefinedOperator, $"The operator {method.Name} of {method.ContainingType.ToDisplayString()} in {operation.Syntax} is not supported: only the operators of framework types that the framework declares as framework functions are.", OperationLocation);

        WriteStaticFunctionCall(writer, method.ContainingType, method.OriginalDefinition, operands, counterpart, OperationLocation);
    }

    // The operator of a framework type, translated in place as a call of a framework function, or hoisted as a read if the expression contains a hoisted call.
    private void WriteOperatorCall(DafnyWriter writer, IOperation operation, IMethodSymbol method, IOperation[] operands, Counterpart counterpart)
    {
        Action<DafnyWriter>[] OperandList = Array.ConvertAll(operands, p => new Action<DafnyWriter>(q => WriteValue(q, p)));

        WriteRead(writer, operation, p => WriteOperatorFunction(p, operation, method, OperandList, counterpart));
    }

    /// <summary>
    /// Gets the writer of a lifted binary operator applied to the values of its operands, <c>&lt;&lt;x&gt;&gt;.Value</c> and <c>&lt;&lt;y&gt;&gt;.Value</c>: a Dafny
    /// operator, a bitwise or shift function, a bitwise function of an enum with the <c>Flags</c> attribute, or the operator of a framework type.
    /// </summary>
    /// <param name="binary">The binary operation.</param>
    /// <param name="operandType">The underlying type of the operands.</param>
    /// <param name="left">The translated left operand, of a nullable value type.</param>
    /// <param name="right">The translated right operand, of a nullable value type.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    /// <returns>The writer of the operation.</returns>
    /// <exception cref="UnsupportedException">The operator is not supported on the type.</exception>
    private Action<DafnyWriter> GetLiftedOperation(IBinaryOperation binary, ITypeSymbol operandType, DafnyWriter left, DafnyWriter right, Counterpart counterpart)
    {
        Location BinaryLocation = binary.Syntax.GetLocation();
        void LeftValue(DafnyWriter p)
        {
            WriteNullableValue(p, left, counterpart);
        }

        void RightValue(DafnyWriter p)
        {
            WriteNullableValue(p, right, counterpart);
        }

        if (binary.OperatorMethod is IMethodSymbol Method)
            return p => WriteOperatorFunction(p, binary, Method, [LeftValue, RightValue], counterpart);

        if (OperatorRules.GetBitwiseFunction(binary.OperatorKind) is string Function)
        {
            if (TypeRules.IsIntegerType(operandType))
            {
                string ResultName = GetNumericName(TypeRules.GetNullableUnderlyingType(binary.Type ?? throw new InvalidOperationException($"The operation {binary.Syntax} has no type.")));

                return p =>
                {
                    p.WriteText($"{Function}_{ResultName}(", counterpart);
                    LeftValue(p);
                    p.WriteText(", ", counterpart);
                    RightValue(p);
                    p.Write(")", counterpart);
                };
            }

            if (operandType.TypeKind == TypeKind.Enum && binary.OperatorKind is BinaryOperatorKind.And or BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr)
            {
                return TypeRules.IsFlagsEnum(operandType)
                    ? p => WriteEnumBitwise(p, Function, operandType, LeftValue, RightValue, counterpart)
                    : throw UnsupportedException.Create(UnsupportedCode.BitwiseOperator, $"The operator of {binary.Syntax} is applied to the enum {operandType.ToDisplayString()}, which doesn't have the Flags attribute.", BinaryLocation);
            }
        }

        if (operandType.TypeKind == TypeKind.Enum && !OperatorRules.ComparisonOperatorTable.ContainsKey(binary.OperatorKind))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedOperator, $"The lifted operator of {binary.Syntax} on the enum {operandType.ToDisplayString()} is not supported.", BinaryLocation);

        if (OperatorRules.GetDafnyOperator(binary.OperatorKind, operandType) is not string Operator)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedOperator, $"The operator of {binary.Syntax} is not supported.", BinaryLocation);

        OperatorRules.CheckDivision(binary.OperatorKind, operandType, BinaryLocation);

        return p =>
        {
            LeftValue(p);
            p.WriteText($" {Operator} ", counterpart);
            RightValue(p);
        };
    }

    /// <summary>
    /// Gets the writer of a lifted unary operator applied to the value of its operand, <c>&lt;&lt;x&gt;&gt;.Value</c>.
    /// </summary>
    /// <param name="unary">The unary operation.</param>
    /// <param name="operandType">The underlying type of the operand.</param>
    /// <param name="operand">The translated operand, of a nullable value type.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    /// <returns>The writer of the operation.</returns>
    /// <exception cref="UnsupportedException">The operator is not supported on the type.</exception>
    private Action<DafnyWriter> GetLiftedOperation(IUnaryOperation unary, ITypeSymbol operandType, DafnyWriter operand, Counterpart counterpart)
    {
        void Value(DafnyWriter p)
        {
            WriteNullableValue(p, operand, counterpart);
        }

        if (unary.OperatorMethod is IMethodSymbol Method)
            return p => WriteOperatorFunction(p, unary, Method, [Value], counterpart);

        if (unary.OperatorKind == UnaryOperatorKind.BitwiseNegation && TypeRules.IsIntegerType(operandType))
        {
            return p =>
            {
                p.WriteText($"BitNot_{GetNumericName(operandType)}(", counterpart);
                Value(p);
                p.Write(")", counterpart);
            };
        }

        if (unary.OperatorKind == UnaryOperatorKind.BitwiseNegation && TypeRules.IsFlagsEnum(operandType))
            return p => WriteEnumBitwise(p, "BitNot", operandType, Value, right: null, counterpart);

        string Operator = unary.OperatorKind == UnaryOperatorKind.Not && operandType.SpecialType == SpecialType.System_Boolean ? "!" :
                          unary.OperatorKind == UnaryOperatorKind.Minus && operandType.SpecialType is SpecialType.System_Int32 or SpecialType.System_Int64 or SpecialType.System_IntPtr ? "-" :
                          unary.OperatorKind == UnaryOperatorKind.Plus && TypeRules.IsIntegerType(operandType) ? string.Empty :
                          throw UnsupportedException.Create(UnsupportedCode.UnsupportedOperator, $"The operator of {unary.Syntax} is not supported.", unary.Syntax.GetLocation());

        return p =>
        {
            p.WriteText(Operator, counterpart);
            Value(p);
        };
    }

    private static void WriteNullableValue(DafnyWriter writer, DafnyWriter nullable, Counterpart counterpart)
    {
        writer.Append(nullable);
        writer.WriteText(".Value", counterpart);
    }
}
