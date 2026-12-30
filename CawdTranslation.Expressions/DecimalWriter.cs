namespace CSharpV.Cawd.Translation.Expressions;

using System;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates the operators and the conversions of <see langword="decimal"/> (see the Decimal section of the specification).
/// </summary>
/// <param name="types">Writes the types.</param>
/// <param name="recovery">Collects the unsupported features.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed class DecimalWriter(TypeWriter types, ErrorRecovery recovery, IValueWriter valueWriter)
{
    /// <summary>
    /// Writes an arithmetic operator on <see langword="decimal"/>, which is a function of the model. The comparisons are Dafny operators.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="binary">The operator.</param>
    /// <returns><see langword="true"/> if the operator is an arithmetic operator on <see langword="decimal"/>; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="UnsupportedException">The operator is not supported, such as <c>%</c>.</exception>
    public bool TryWriteDecimalBinary(DafnyWriter writer, IBinaryOperation binary)
    {
        if (binary.OperatorMethod is not null || !TypeRules.IsDecimalType(binary.Type) || !TypeRules.IsDecimalType(binary.LeftOperand.Type))
            return false;

        string Function = ValueText.GetDecimalFunction(binary.OperatorKind, binary);
        bool IsAbandoned = false;

        ValueText.WriteFloatFunction(writer, binary, Function, p => recovery.WriteSibling(ref IsAbandoned, () => valueWriter.WriteValue(p, binary.LeftOperand)), p => recovery.WriteSibling(ref IsAbandoned, () => valueWriter.WriteValue(p, binary.RightOperand)));
        ErrorRecovery.ThrowIfAbandoned(IsAbandoned);
        return true;
    }

    /// <summary>
    /// Writes a sign operator on <see langword="decimal"/>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="unary">The operator.</param>
    /// <returns><see langword="true"/> if the operand is a <see langword="decimal"/>; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="UnsupportedException">The operand is not supported.</exception>
    public bool TryWriteDecimalUnary(DafnyWriter writer, IUnaryOperation unary)
    {
        if (unary.OperatorMethod is not null || !TypeRules.IsDecimalType(unary.Operand.Type))
            return false;

        WriteSign(writer, unary, p => valueWriter.WriteValue(p, unary.Operand));
        return true;
    }

    /// <summary>
    /// Writes <c>NegateDecimal(&lt;&lt;value&gt;&gt;)</c> for the operator <c>-</c>, or the value for the operator <c>+</c>, the only unary operators of <see langword="decimal"/>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="unary">The operator.</param>
    /// <param name="value">Writes the value of the operand.</param>
    public static void WriteSign(DafnyWriter writer, IUnaryOperation unary, Action<DafnyWriter> value)
    {
        if (unary.OperatorKind != UnaryOperatorKind.Minus)
        {
            value(writer);
            return;
        }

        Counterpart WholeCounterpart = Counterpart.Of(unary.Syntax);

        writer.Write("NegateDecimal", OperatorRules.GetOperatorCounterpart(unary));
        writer.Write("(", WholeCounterpart);
        value(writer);
        writer.Write(")", WholeCounterpart);
    }

    /// <summary>
    /// Writes the conversion of an integer or a <see langword="char"/> to <see langword="decimal"/>, <c>DecimalOfInteger(&lt;&lt;value&gt;&gt; as int)</c>, which is exact.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="operand">The number.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    /// <exception cref="UnsupportedException">The number is not supported.</exception>
    public void WriteToDecimal(DafnyWriter writer, IOperation operand, Counterpart counterpart)
    {
        writer.WriteText("DecimalOfInteger(", counterpart);
        valueWriter.WriteValue(writer, operand);
        writer.WriteText(" as int)", counterpart);
    }

    /// <summary>
    /// Writes a cast from or to <see langword="decimal"/>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="conversion">The cast.</param>
    /// <param name="source">The type of the operand.</param>
    /// <param name="destination">The type to which it is converted.</param>
    /// <returns><see langword="true"/> if one of the types is <see langword="decimal"/>; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="UnsupportedException">The cast is not supported.</exception>
    /// <remarks>
    /// A cast to an integer type or char is (DecimalTruncate(&lt;&lt;value&gt;&gt;) as &lt;&lt;type&gt;&gt;), including in an unchecked expression: .NET throws an exception for a value out of the range of the type in both contexts.
    /// </remarks>
    public bool TryWriteDecimalCast(DafnyWriter writer, IConversionOperation conversion, ITypeSymbol source, ITypeSymbol destination)
    {
        if (!TypeRules.IsDecimalType(source) && !TypeRules.IsDecimalType(destination))
            return false;

        Counterpart WholeCounterpart = Counterpart.Of(conversion.Syntax);

        if (TypeRules.IsDecimalType(source) && TypeRules.IsDecimalType(destination))
        {
            valueWriter.WriteValue(writer, conversion.Operand);
        }
        else if (TypeRules.IsNumericSource(source))
        {
            WriteToDecimal(writer, conversion.Operand, WholeCounterpart);
        }
        else if (TypeRules.IsNumericSource(destination))
        {
            writer.WriteText("(DecimalTruncate(", WholeCounterpart);
            valueWriter.WriteValue(writer, conversion.Operand);
            writer.WriteText(") as ", WholeCounterpart);
            types.WriteType(writer, destination, WholeCounterpart, conversion.Syntax.GetLocation());
            writer.Write(")", WholeCounterpart);
        }
        else
        {
            throw UnsupportedException.Create(UnsupportedCode.DecimalType, $"The cast {conversion.Syntax} is not between decimal and an integer type or char.", conversion.Syntax.GetLocation());
        }

        return true;
    }
}
