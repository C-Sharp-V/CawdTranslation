namespace CSharpV.Cawd.Translation.Analysis;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Numerics;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Writes the Dafny text of values that don't depend on the state of the session.
/// </summary>
internal static class ValueText
{
    private const int DoubleSignificandBits = 52;
    private const int DoubleExponentMask = 0x7FF;
    private const long DoubleFractionMask = 0xF_FFFF_FFFF_FFFF;
    private const int DoubleExponentBias = 1075;

    /// <summary>
    /// The prefixes of the functions of the framework for the arithmetic operators of floating-point values.
    /// </summary>
    /// <remarks>
    /// The functions of the arithmetic operators, followed by the size of the type, such as Add64.
    /// </remarks>
    public static readonly ImmutableDictionary<BinaryOperatorKind, string> FloatArithmeticTable = new Dictionary<BinaryOperatorKind, string>
    {
        [BinaryOperatorKind.Add] = "Add",
        [BinaryOperatorKind.Subtract] = "Subtract",
        [BinaryOperatorKind.Multiply] = "Multiply",
        [BinaryOperatorKind.Divide] = "Divide",
    }.ToImmutableDictionary();

    /// <summary>
    /// Gets the Dafny text of a constant.
    /// </summary>
    /// <param name="value">The value of the constant.</param>
    /// <exception cref="InvalidOperationException">The type of the constant is not supported.</exception>
    /// <remarks>
    /// A negative integer is enclosed in parentheses, a char is its UTF-16 code unit, a string is the sequence of its code units, and a float, a double or a decimal is
    /// a literal of the model.
    /// </remarks>
    public static string FormatConstant(object? value)
        => value switch
        {
            null => "null",
            bool Boolean => Boolean ? "true" : "false",
            char Character => ((int)Character).ToString(CultureInfo.InvariantCulture),
            string Text => $"StringLiteral([{string.Join(", ", Text.Select(p => ((int)p).ToString(CultureInfo.InvariantCulture)))}])",
            double Double => FormatFloat(Double, "64"),
            float Single => FormatFloat(Single, "32"),
            decimal Decimal => FormatDecimal(Decimal),
            IFormattable Number when Number.ToString(null, CultureInfo.InvariantCulture) is string Digits => Digits[0] == '-' ? $"({Digits})" : Digits,
            _ => throw new InvalidOperationException($"The constant {value} has a type that is not supported."),
        };

    /// <summary>
    /// Formats a float or a double as a Dafny value of the model: <c>FloatValue.NaN</c>, <c>FloatValue.PosInf</c> or <c>FloatValue.NegInf</c> for the special
    /// values, and <c>Literal64(&lt;&lt;v&gt;&gt;, &lt;&lt;m&gt;&gt;, &lt;&lt;k&gt;&gt;)</c> for a finite value v = m * 2^k, with m odd, where v is written as its exact
    /// decimal value. Negative zero is zero.
    /// </summary>
    /// <param name="value">The value, a float converted to double for a float.</param>
    /// <param name="size">The size of the type, <c>32</c> for a float or <c>64</c> for a double.</param>
    /// <returns>The Dafny value.</returns>
    public static string FormatFloat(double value, string size)
    {
        if (double.IsNaN(value))
            return $"{TypeRules.FloatValueName}.NaN";

        if (double.IsInfinity(value))
            return $"{TypeRules.FloatValueName}.{(value > 0 ? "PosInf" : "NegInf")}";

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

    /// <summary>
    /// Formats a decimal as a literal of the model, <c>LiteralDecimal(&lt;&lt;v&gt;&gt;, &lt;&lt;s&gt;&gt;)</c>, where v is the exact value and s its number of decimals, without trailing zeros. Negative zero is zero.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The literal.</returns>
    public static string FormatDecimal(decimal value)
    {
        string[] Parts = value.ToString(CultureInfo.InvariantCulture).Split('.');
        string Integer = value == 0 ? "0" : Parts[0];
        string Fraction = Parts.Length > 1 ? Parts[1].TrimEnd('0') : string.Empty;

        return $"LiteralDecimal({Integer}.{(Fraction.Length > 0 ? Fraction : "0")}, {Fraction.Length.ToString(CultureInfo.InvariantCulture)})";
    }

    /// <summary>
    /// Gets the function of the framework for an arithmetic operator of <see langword="decimal"/>, such as <c>AddDecimal</c>.
    /// </summary>
    /// <param name="kind">The kind of operator.</param>
    /// <param name="operation">The operation, for errors.</param>
    /// <returns>The name of the function.</returns>
    /// <exception cref="UnsupportedException">The operator is not supported.</exception>
    public static string GetDecimalFunction(BinaryOperatorKind kind, IOperation operation)
        => FloatArithmeticTable.TryGetValue(kind, out string? Arithmetic)
            ? $"{Arithmetic}Decimal"
            : throw (kind == BinaryOperatorKind.Remainder
                ? UnsupportedException.Create(UnsupportedCode.DecimalType, "The operator % is applied to the type decimal.", operation.Syntax.GetLocation())
                : UnsupportedException.Create(UnsupportedCode.UnsupportedOperator, $"The operator of {operation.Syntax} is not supported.", operation.Syntax.GetLocation()));

    /// <summary>
    /// Writes a binary operation, in parentheses.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="operation">The operation.</param>
    /// <param name="left">Writes the left operand.</param>
    /// <param name="dafnyOperator">The operator.</param>
    /// <param name="right">Writes the right operand.</param>
    /// <remarks>
    /// (&lt;&lt;left&gt;&gt; &lt;&lt;operator&gt;&gt; &lt;&lt;right&gt;&gt;), where the parentheses have the whole expression as their counterpart.
    /// </remarks>
    public static void WriteBinaryOperation(DafnyWriter writer, IOperation operation, Action<DafnyWriter> left, string dafnyOperator, Action<DafnyWriter> right)
    {
        Counterpart WholeCounterpart = Counterpart.Of(operation.Syntax);

        writer.Write("(", WholeCounterpart);
        left(writer);
        writer.WriteSpace();
        writer.Write(dafnyOperator, OperatorRules.GetOperatorCounterpart(operation));
        writer.WriteSpace();
        right(writer);
        writer.Write(")", WholeCounterpart);
    }

    /// <summary>
    /// Writes the call of a function of the framework with two floating-point or <see langword="decimal"/> operands.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="operation">The operation.</param>
    /// <param name="function">The name of the function.</param>
    /// <param name="left">Writes the left operand.</param>
    /// <param name="right">Writes the right operand.</param>
    /// <remarks>
    /// &lt;&lt;function&gt;&gt;(&lt;&lt;left&gt;&gt;, &lt;&lt;right&gt;&gt;), where the name of the function has the operator as its counterpart.
    /// </remarks>
    public static void WriteFloatFunction(DafnyWriter writer, IOperation operation, string function, Action<DafnyWriter> left, Action<DafnyWriter> right)
    {
        Counterpart WholeCounterpart = Counterpart.Of(operation.Syntax);

        writer.Write(function, OperatorRules.GetOperatorCounterpart(operation));
        writer.Write("(", WholeCounterpart);
        left(writer);
        writer.Write(",", WholeCounterpart);
        writer.WriteSpace();
        right(writer);
        writer.Write(")", WholeCounterpart);
    }

    /// <summary>
    /// Writes the value of a compound assignment to a floating-point or <see langword="decimal"/> target.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="kind">The kind of operator.</param>
    /// <param name="type">The type of the target.</param>
    /// <param name="operation">The operation.</param>
    /// <param name="read">The value of the target.</param>
    /// <param name="value">Writes the right operand.</param>
    /// <exception cref="UnsupportedException">The operator is not supported.</exception>
    /// <remarks>
    /// The new value of a compound assignment or of an increment of a float, a double or a decimal: &lt;&lt;function&gt;&gt;(&lt;&lt;read&gt;&gt;, &lt;&lt;value&gt;&gt;).
    /// </remarks>
    public static void WriteFloatCompound(DafnyWriter writer, BinaryOperatorKind kind, ITypeSymbol type, IOperation operation, DafnyWriter read, Action<DafnyWriter> value)
    {
        if (TypeRules.IsDecimalType(type))
        {
            WriteFloatFunction(writer, operation, GetDecimalFunction(kind, operation), p => p.Append(read), value);
            return;
        }

        if (!FloatArithmeticTable.TryGetValue(kind, out string? Arithmetic))
        {
            throw kind == BinaryOperatorKind.Remainder
                ? UnsupportedException.Create(UnsupportedCode.FloatingPoint, $"The operator % is applied to the floating-point type {type.ToDisplayString()}.", operation.Syntax.GetLocation())
                : UnsupportedException.Create(UnsupportedCode.UnsupportedOperator, $"The operator of the compound assignment {operation.Syntax} is not supported.", operation.Syntax.GetLocation());
        }

        WriteFloatFunction(writer, operation, $"{Arithmetic}{TypeRules.GetFloatSize(type)}", p => p.Append(read), value);
    }

    /// <summary>
    /// Writes parts that are either text or fragments already translated.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="counterpart">The counterpart of the text.</param>
    /// <param name="parts">The parts, of type <see langword="string"/> or <see cref="DafnyWriter"/>.</param>
    public static void WriteParts(DafnyWriter writer, Counterpart counterpart, params ReadOnlySpan<object> parts)
    {
        foreach (object Part in parts)
        {
            if (Part is DafnyWriter Fragment)
                writer.Append(Fragment);
            else
                writer.WriteText((string)Part, counterpart);
        }
    }

    /// <summary>
    /// Writes the sum of a sequence of integers.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="query">The call of <c>Sum</c>.</param>
    /// <param name="sequence">The sequence.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    /// <remarks>
    /// LinqSum&lt;&lt;suffix&gt;&gt;(&lt;&lt;sequence&gt;&gt;), whose precondition states that no partial sum overflows.
    /// </remarks>
    public static void WriteLinqSum(DafnyWriter writer, IInvocationOperation query, DafnyWriter sequence, Counterpart counterpart)
        => WriteParts(writer, counterpart, $"LinqSum{LinqRules.GetLinqIntegerSuffix(query.TargetMethod.ReturnType)}(", sequence, ")");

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
}
