namespace CSharpV.Cawd.Translation;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates float and double to the floating-point model of the framework (see the Floating Point section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    // The arithmetic operators, the comparisons and the IEEE 754 equality on float and double are functions of the model. % is not supported.
    private bool TryWriteFloatBinary(DafnyWriter writer, IBinaryOperation binary)
    {
        if (binary.OperatorMethod is not null || !TypeRules.IsFloatType(binary.LeftOperand.Type) || binary.LeftOperand.Type is not ITypeSymbol Type)
            return false;

        Location BinaryLocation = binary.Syntax.GetLocation();
        string Function = ValueText.FloatArithmeticTable.TryGetValue(binary.OperatorKind, out string? Arithmetic) ? $"{Arithmetic}{TypeRules.GetFloatSize(Type)}" :
                          OperatorRules.FloatComparisonTable.TryGetValue(binary.OperatorKind, out string? Comparison) ? Comparison :
                          binary.OperatorKind == BinaryOperatorKind.Remainder ? throw UnsupportedException.Create(UnsupportedCode.FloatingPoint, $"The operator % is applied to the floating-point type {Type.ToDisplayString()}.", BinaryLocation) :
                          throw UnsupportedException.Create(UnsupportedCode.UnsupportedOperator, $"The operator of {binary.Syntax} is not supported.", BinaryLocation);
        bool IsAbandoned = false;

        ValueText.WriteFloatFunction(writer, binary, Function, p => Recovery.WriteSibling(ref IsAbandoned, () => WriteValue(p, binary.LeftOperand)), p => Recovery.WriteSibling(ref IsAbandoned, () => WriteValue(p, binary.RightOperand)));
        ErrorRecovery.ThrowIfAbandoned(IsAbandoned);
        return true;
    }

    // Negate64(<<operand>>) for -, and the operand for +.
    private bool TryWriteFloatUnary(DafnyWriter writer, IUnaryOperation unary)
    {
        if (unary.OperatorMethod is not null || !TypeRules.IsFloatType(unary.Operand.Type) || unary.Operand.Type is not ITypeSymbol Type)
            return false;

        if (unary.OperatorKind == UnaryOperatorKind.Minus)
        {
            Counterpart WholeCounterpart = Counterpart.Of(unary.Syntax);

            writer.Write($"Negate{TypeRules.GetFloatSize(Type)}", OperatorRules.GetOperatorCounterpart(unary));
            writer.Write("(", WholeCounterpart);
            WriteValue(writer, unary.Operand);
            writer.Write(")", WholeCounterpart);
        }
        else if (unary.OperatorKind == UnaryOperatorKind.Plus)
        {
            WriteValue(writer, unary.Operand);
        }
        else
        {
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedOperator, $"The operator of {unary.Syntax} is not supported.", unary.Syntax.GetLocation());
        }

        return true;
    }

    // The implicit conversions to float and double: IntegerToFloat64(<<value>> as int) from an integer type or char, and Float32ToFloat64(<<value>>) from float.
    private void WriteToFloat(DafnyWriter writer, IOperation operand, ITypeSymbol source, ITypeSymbol destination, Counterpart counterpart)
    {
        string Size = TypeRules.GetFloatSize(destination);

        if (TypeRules.IsFloatType(source))
        {
            if (TypeRules.GetFloatSize(source) == Size)
            {
                WriteValue(writer, operand);
            }
            else
            {
                writer.WriteText(Size == "64" ? "Float32ToFloat64(" : "Float64ToFloat32(", counterpart);
                WriteValue(writer, operand);
                writer.Write(")", counterpart);
            }

            return;
        }

        writer.WriteText($"IntegerToFloat{Size}(", counterpart);
        WriteValue(writer, operand);
        writer.WriteText(" as int)", counterpart);
    }

    // A cast from or to float or double: a conversion to float or double, or, from float or double to an integer type or char, (FloatTruncate(<<value>>) as
    // <<type>>), whose operand must be finite and whose value must be in the range of the type, or Saturate64_<<t>>(<<value>>) in an unchecked expression.
    private bool TryWriteFloatCast(DafnyWriter writer, IConversionOperation conversion, ITypeSymbol source, ITypeSymbol destination)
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
            writer.WriteText($"Saturate{TypeRules.GetFloatSize(source)}_{Types.GetNumericName(destination)}(", WholeCounterpart);
            WriteValue(writer, conversion.Operand);
            writer.Write(")", WholeCounterpart);
            return true;
        }

        writer.WriteText("(FloatTruncate(", WholeCounterpart);
        WriteValue(writer, conversion.Operand);
        writer.WriteText(") as ", WholeCounterpart);
        Types.WriteType(writer, destination, WholeCounterpart, CastLocation);
        writer.Write(")", WholeCounterpart);
        return true;
    }
}
