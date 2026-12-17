namespace CSharpV.Cawd.Translation.Expressions;

using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates the operators and the conversions of <see langword="float"/> and <see langword="double"/> (see the Floating Point section of the specification).
/// </summary>
/// <param name="types">Writes the types.</param>
/// <param name="recovery">Collects the unsupported features.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed class FloatingPointWriter(TypeWriter types, ErrorRecovery recovery, IValueWriter valueWriter)
{
    /// <summary>
    /// Writes an arithmetic operator, a comparison or an equality on <see langword="float"/> or <see langword="double"/>, which are functions of the model.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="binary">The operator.</param>
    /// <returns><see langword="true"/> if the operands are of one of these types; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="UnsupportedException">The operator is not supported, such as <c>%</c>.</exception>
    public bool TryWriteFloatBinary(DafnyWriter writer, IBinaryOperation binary)
    {
        if (binary.OperatorMethod is not null || !TypeRules.IsFloatType(binary.LeftOperand.Type) || binary.LeftOperand.Type is not ITypeSymbol Type)
            return false;

        Location BinaryLocation = binary.Syntax.GetLocation();
        string Function = ValueText.FloatArithmeticTable.TryGetValue(binary.OperatorKind, out string? Arithmetic) ? $"{Arithmetic}{TypeRules.GetFloatSize(Type)}" :
                          OperatorRules.FloatComparisonTable.TryGetValue(binary.OperatorKind, out string? Comparison) ? Comparison :
                          binary.OperatorKind == BinaryOperatorKind.Remainder ? throw UnsupportedException.Create(UnsupportedCode.FloatingPoint, $"The operator % is applied to the floating-point type {Type.ToDisplayString()}.", BinaryLocation) :
                          throw UnsupportedException.Create(UnsupportedCode.UnsupportedOperator, $"The operator of {binary.Syntax} is not supported.", BinaryLocation);
        bool IsAbandoned = false;

        ValueText.WriteFloatFunction(writer, binary, Function, p => recovery.WriteSibling(ref IsAbandoned, () => valueWriter.WriteValue(p, binary.LeftOperand)), p => recovery.WriteSibling(ref IsAbandoned, () => valueWriter.WriteValue(p, binary.RightOperand)));
        ErrorRecovery.ThrowIfAbandoned(IsAbandoned);
        return true;
    }

    /// <summary>
    /// Writes a sign operator on <see langword="float"/> or <see langword="double"/>: <c>Negate64(&lt;&lt;operand&gt;&gt;)</c> for <c>-</c>, and the operand for <c>+</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="unary">The operator.</param>
    /// <returns><see langword="true"/> if the operand is of one of these types; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="UnsupportedException">The operator is not supported.</exception>
    public bool TryWriteFloatUnary(DafnyWriter writer, IUnaryOperation unary)
    {
        if (unary.OperatorMethod is not null || !TypeRules.IsFloatType(unary.Operand.Type) || unary.Operand.Type is not ITypeSymbol Type)
            return false;

        if (unary.OperatorKind == UnaryOperatorKind.Minus)
        {
            Counterpart WholeCounterpart = Counterpart.Of(unary.Syntax);

            writer.Write($"Negate{TypeRules.GetFloatSize(Type)}", OperatorRules.GetOperatorCounterpart(unary));
            writer.Write("(", WholeCounterpart);
            valueWriter.WriteValue(writer, unary.Operand);
            writer.Write(")", WholeCounterpart);
        }
        else if (unary.OperatorKind == UnaryOperatorKind.Plus)
        {
            valueWriter.WriteValue(writer, unary.Operand);
        }
        else
        {
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedOperator, $"The operator of {unary.Syntax} is not supported.", unary.Syntax.GetLocation());
        }

        return true;
    }

    /// <summary>
    /// Writes the implicit conversion of a number to <see langword="float"/> or <see langword="double"/>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="operand">The number.</param>
    /// <param name="source">The type of the number.</param>
    /// <param name="destination">The type to which it is converted.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    /// <exception cref="UnsupportedException">The number is not supported.</exception>
    /// <remarks>
    /// The implicit conversions to float and double: IntegerToFloat64(&lt;&lt;value&gt;&gt; as int) from an integer type or char, and Float32ToFloat64(&lt;&lt;value&gt;&gt;) from float.
    /// </remarks>
    public void WriteToFloat(DafnyWriter writer, IOperation operand, ITypeSymbol source, ITypeSymbol destination, Counterpart counterpart)
    {
        string Size = TypeRules.GetFloatSize(destination);

        if (TypeRules.IsFloatType(source))
        {
            if (TypeRules.GetFloatSize(source) == Size)
            {
                valueWriter.WriteValue(writer, operand);
            }
            else
            {
                writer.WriteText(Size == "64" ? "Float32ToFloat64(" : "Float64ToFloat32(", counterpart);
                valueWriter.WriteValue(writer, operand);
                writer.Write(")", counterpart);
            }

            return;
        }

        writer.WriteText($"IntegerToFloat{Size}(", counterpart);
        valueWriter.WriteValue(writer, operand);
        writer.WriteText(" as int)", counterpart);
    }

    /// <summary>
    /// Writes a cast from or to <see langword="float"/> or <see langword="double"/>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="conversion">The cast.</param>
    /// <param name="source">The type of the operand.</param>
    /// <param name="destination">The type to which it is converted.</param>
    /// <returns><see langword="true"/> if one of the types is <see langword="float"/> or <see langword="double"/>; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="UnsupportedException">The cast is not supported.</exception>
    /// <remarks>
    /// A cast from or to float or double: a conversion to float or double, or, from float or double to an integer type or char, (FloatTruncate(&lt;&lt;value&gt;&gt;) as
    /// &lt;&lt;type&gt;&gt;), whose operand must be finite and whose value must be in the range of the type, or Saturate64_&lt;&lt;t&gt;&gt;(&lt;&lt;value&gt;&gt;) in an unchecked expression.
    /// </remarks>
    public bool TryWriteFloatCast(DafnyWriter writer, IConversionOperation conversion, ITypeSymbol source, ITypeSymbol destination)
    {
        if (!TypeRules.IsFloatType(source) && !TypeRules.IsFloatType(destination))
            return false;

        Counterpart WholeCounterpart = Counterpart.Of(conversion.Syntax);
        Location CastLocation = conversion.Syntax.GetLocation();

        if (TypeRules.IsFloatType(destination) && (TypeRules.IsFloatType(source) || TypeRules.IsNumericSource(source)))
        {
            WriteToFloat(writer, conversion.Operand, source, destination, WholeCounterpart);
            return true;
        }

        if (!TypeRules.IsNumericSource(destination))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedCast, $"The cast {conversion.Syntax} is not between numeric types and char.", CastLocation);

        if (OperationRules.IsUnchecked(conversion.Syntax))
        {
            writer.WriteText($"Saturate{TypeRules.GetFloatSize(source)}_{types.GetNumericName(destination)}(", WholeCounterpart);
            valueWriter.WriteValue(writer, conversion.Operand);
            writer.Write(")", WholeCounterpart);
            return true;
        }

        writer.WriteText("(FloatTruncate(", WholeCounterpart);
        valueWriter.WriteValue(writer, conversion.Operand);
        writer.WriteText(") as ", WholeCounterpart);
        types.WriteType(writer, destination, WholeCounterpart, CastLocation);
        writer.Write(")", WholeCounterpart);
        return true;
    }
}
