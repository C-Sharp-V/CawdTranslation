namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates float and double to the floating-point model of the framework (see the Floating Point section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    private const int DoubleSignificandBits = 52;
    private const int DoubleExponentBias = 1075;
    private const long DoubleFractionMask = 0xF_FFFF_FFFF_FFFF;
    private const int DoubleExponentMask = 0x7FF;

    // The functions of the arithmetic operators, followed by the size of the type, such as Add64.
    private static readonly ImmutableDictionary<BinaryOperatorKind, string> FloatArithmeticTable = new Dictionary<BinaryOperatorKind, string>
    {
        [BinaryOperatorKind.Add] = "Add",
        [BinaryOperatorKind.Subtract] = "Subtract",
        [BinaryOperatorKind.Multiply] = "Multiply",
        [BinaryOperatorKind.Divide] = "Divide",
    }.ToImmutableDictionary();

    // The functions of the comparison operators and of the IEEE 754 equality, for both types.
    private static readonly ImmutableDictionary<BinaryOperatorKind, string> FloatComparisonTable = new Dictionary<BinaryOperatorKind, string>
    {
        [BinaryOperatorKind.LessThan] = "FloatLess",
        [BinaryOperatorKind.LessThanOrEqual] = "FloatLessOrEqual",
        [BinaryOperatorKind.GreaterThan] = "FloatGreater",
        [BinaryOperatorKind.GreaterThanOrEqual] = "FloatGreaterOrEqual",
        [BinaryOperatorKind.Equals] = "FloatEqual",
        [BinaryOperatorKind.NotEquals] = "FloatNotEqual",
    }.ToImmutableDictionary();

    private static bool IsFloatType(ITypeSymbol? type)
        => type?.SpecialType is SpecialType.System_Single or SpecialType.System_Double;

    // 32 for float and 64 for double, the suffix of the names of the functions of the model.
    private static string GetFloatSize(ITypeSymbol type)
        => type.SpecialType == SpecialType.System_Single ? "32" : "64";

    /// <summary>
    /// Formats a float or a double as a Dafny value of the model: <c>FloatValue.NaN</c>, <c>FloatValue.PosInf</c> or <c>FloatValue.NegInf</c> for the special
    /// values, and <c>Literal64(&lt;&lt;v&gt;&gt;, &lt;&lt;m&gt;&gt;, &lt;&lt;k&gt;&gt;)</c> for a finite value v = m * 2^k, with m odd, where v is written as its exact
    /// decimal value. Negative zero is zero.
    /// </summary>
    /// <param name="value">The value, a float converted to double for a float.</param>
    /// <param name="size">The size of the type, <c>32</c> for a float or <c>64</c> for a double.</param>
    /// <returns>The Dafny value.</returns>
    internal static string FormatFloat(double value, string size)
    {
        if (double.IsNaN(value))
            return $"{FloatValueName}.NaN";

        if (double.IsInfinity(value))
            return $"{FloatValueName}.{(value > 0 ? "PosInf" : "NegInf")}";

        if (value == 0)
            return $"Literal{size}(0.0, 0, 0)";

        long Bits = BitConverter.DoubleToInt64Bits(value);
        int Exponent = (int)((Bits >> DoubleSignificandBits) & DoubleExponentMask);
        long Fraction = Bits & DoubleFractionMask;
        long Significand = Exponent == 0 ? Fraction : Fraction | (1L << DoubleSignificandBits);
        int Power = Math.Max(Exponent, 1) - DoubleExponentBias;

        while ((Significand & 1) == 0)
        {
            Significand >>= 1;
            Power++;
        }

        BigInteger Mantissa = Bits < 0 ? -Significand : Significand;

        return $"Literal{size}({FormatExactDecimal(Mantissa, Power)}, {Mantissa.ToString(CultureInfo.InvariantCulture)}, {Power.ToString(CultureInfo.InvariantCulture)})";
    }

    // The decimal expansion of m * 2^k, which is finite: m * 2^k = m * 5^-k / 10^-k for k < 0.
    private static string FormatExactDecimal(BigInteger mantissa, int power)
    {
        string Sign = mantissa.Sign < 0 ? "-" : string.Empty;
        BigInteger Magnitude = BigInteger.Abs(mantissa);

        if (power >= 0)
            return $"{Sign}{(Magnitude << power).ToString(CultureInfo.InvariantCulture)}.0";

        int Decimals = -power;
        string Digits = (Magnitude * BigInteger.Pow(5, Decimals)).ToString(CultureInfo.InvariantCulture).PadLeft(Decimals + 1, '0');

        return $"{Sign}{Digits[..^Decimals]}.{Digits[^Decimals..]}";
    }

    // The arithmetic operators, the comparisons and the IEEE 754 equality on float and double are functions of the model. % is not supported.
    private bool TryWriteFloatBinary(DafnyWriter writer, IBinaryOperation binary)
    {
        if (binary.OperatorMethod is not null || !IsFloatType(binary.LeftOperand.Type) || binary.LeftOperand.Type is not ITypeSymbol Type)
            return false;

        Location BinaryLocation = binary.Syntax.GetLocation();
        string Function = FloatArithmeticTable.TryGetValue(binary.OperatorKind, out string? Arithmetic) ? $"{Arithmetic}{GetFloatSize(Type)}" :
                          FloatComparisonTable.TryGetValue(binary.OperatorKind, out string? Comparison) ? Comparison :
                          binary.OperatorKind == BinaryOperatorKind.Remainder ? throw UnsupportedException.Create(UnsupportedCode.FloatingPoint, $"The operator % is applied to the floating-point type {Type.ToDisplayString()}.", BinaryLocation) :
                          throw UnsupportedException.Create(UnsupportedCode.UnsupportedOperator, $"The operator of {binary.Syntax} is not supported.", BinaryLocation);
        bool IsAbandoned = false;

        WriteFloatFunction(writer, binary, Function, p => WriteSibling(ref IsAbandoned, () => WriteValue(p, binary.LeftOperand)), p => WriteSibling(ref IsAbandoned, () => WriteValue(p, binary.RightOperand)));
        ThrowIfAbandoned(IsAbandoned);
        return true;
    }

    // <<function>>(<<left>>, <<right>>), where the name of the function has the operator as its counterpart.
    private static void WriteFloatFunction(DafnyWriter writer, IOperation operation, string function, Action<DafnyWriter> left, Action<DafnyWriter> right)
    {
        Counterpart WholeCounterpart = Counterpart.Of(operation.Syntax);

        writer.Write(function, GetOperatorCounterpart(operation));
        writer.Write("(", WholeCounterpart);
        left(writer);
        writer.Write(",", WholeCounterpart);
        writer.WriteSpace();
        right(writer);
        writer.Write(")", WholeCounterpart);
    }

    // Negate64(<<operand>>) for -, and the operand for +.
    private bool TryWriteFloatUnary(DafnyWriter writer, IUnaryOperation unary)
    {
        if (unary.OperatorMethod is not null || !IsFloatType(unary.Operand.Type) || unary.Operand.Type is not ITypeSymbol Type)
            return false;

        if (unary.OperatorKind == UnaryOperatorKind.Minus)
        {
            Counterpart WholeCounterpart = Counterpart.Of(unary.Syntax);

            writer.Write($"Negate{GetFloatSize(Type)}", GetOperatorCounterpart(unary));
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

    // The new value of a compound assignment or of an increment of a float or a double: <<function>>(<<read>>, <<value>>).
    private static void WriteFloatCompound(DafnyWriter writer, BinaryOperatorKind kind, ITypeSymbol type, IOperation operation, DafnyWriter read, Action<DafnyWriter> value)
    {
        if (!FloatArithmeticTable.TryGetValue(kind, out string? Arithmetic))
        {
            throw kind == BinaryOperatorKind.Remainder
                ? UnsupportedException.Create(UnsupportedCode.FloatingPoint, $"The operator % is applied to the floating-point type {type.ToDisplayString()}.", operation.Syntax.GetLocation())
                : UnsupportedException.Create(UnsupportedCode.UnsupportedOperator, $"The operator of the compound assignment {operation.Syntax} is not supported.", operation.Syntax.GetLocation());
        }

        WriteFloatFunction(writer, operation, $"{Arithmetic}{GetFloatSize(type)}", p => p.Append(read), value);
    }

    // The implicit conversions to float and double: IntegerToFloat64(<<value>> as int) from an integer type or char, and Float32ToFloat64(<<value>>) from float.
    private void WriteToFloat(DafnyWriter writer, IOperation operand, ITypeSymbol source, ITypeSymbol destination, Counterpart counterpart)
    {
        string Size = GetFloatSize(destination);

        if (IsFloatType(source))
        {
            if (GetFloatSize(source) == Size)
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
        if (!IsFloatType(source) && !IsFloatType(destination))
            return false;

        Counterpart WholeCounterpart = Counterpart.Of(conversion.Syntax);
        Location CastLocation = conversion.Syntax.GetLocation();

        if (IsFloatType(destination) && (IsFloatType(source) || IsNumericSource(source)))
        {
            WriteToFloat(writer, conversion.Operand, source, destination, WholeCounterpart);
            return true;
        }

        if (!IsNumericSource(destination))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedCast, $"The cast {conversion.Syntax} is not between numeric types and char.", CastLocation);

        if (IsUnchecked(conversion.Syntax))
        {
            writer.WriteText($"Saturate{GetFloatSize(source)}_{GetNumericName(destination)}(", WholeCounterpart);
            WriteValue(writer, conversion.Operand);
            writer.Write(")", WholeCounterpart);
            return true;
        }

        writer.WriteText("(FloatTruncate(", WholeCounterpart);
        WriteValue(writer, conversion.Operand);
        writer.WriteText(") as ", WholeCounterpart);
        WriteType(writer, destination, WholeCounterpart, CastLocation);
        writer.Write(")", WholeCounterpart);
        return true;
    }
}
