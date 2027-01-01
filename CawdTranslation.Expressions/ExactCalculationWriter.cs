namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Collections.Generic;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates the argument of the contract helper <c>Fits</c>: a calculation on exact numbers, which cannot overflow (see the Contract Helpers section of the specification).
/// </summary>
/// <param name="types">Writes the types.</param>
/// <param name="sequences">Translates the sources of LINQ calls.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed class ExactCalculationWriter(TypeWriter types, SequenceWriter sequences, IValueWriter valueWriter)
{
    private const string TimeSpanName = "System.TimeSpan";
    private const string DateTimeName = "System.DateTime";

    // The limits of the integer types, by the names of their Dafny types.
    private static readonly Dictionary<string, (string Lower, string Upper)> LimitTable = new(StringComparer.Ordinal)
    {
        ["int8"] = ("-0x80", "< 0x80"),
        ["uint8"] = ("0", "< 0x100"),
        ["int16"] = ("-0x8000", "< 0x8000"),
        ["uint16"] = ("0", "< 0x1_0000"),
        ["int32"] = ("-0x8000_0000", "< 0x8000_0000"),
        ["uint32"] = ("0", "< 0x1_0000_0000"),
        ["int64"] = ("-0x8000_0000_0000_0000", "< 0x8000_0000_0000_0000"),
        ["uint64"] = ("0", "< 0x1_0000_0000_0000_0000"),
        ["char16"] = ("0", "< 0x1_0000"),
    };

    private static readonly Dictionary<BinaryOperatorKind, string> OperatorTable = new()
    {
        [BinaryOperatorKind.Add] = "+",
        [BinaryOperatorKind.Subtract] = "-",
        [BinaryOperatorKind.Multiply] = "*",
    };

    /// <summary>
    /// Writes a call of <c>Fits</c>: <c>(&lt;&lt;lower&gt;&gt; &lt;= &lt;&lt;calculation&gt;&gt; &lt; &lt;&lt;upper&gt;&gt;)</c>, where the calculation has the Dafny type <c>int</c>, or <c>real</c> for <see langword="decimal"/>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="call">The call.</param>
    /// <exception cref="UnsupportedException">The argument is not a calculation, or its type is not supported.</exception>
    public void WriteFits(DafnyWriter writer, IInvocationOperation call)
    {
        IOperation Calculation = LinqRules.GetRequiredLinqArgument(call, 0);
        Counterpart NameCounterpart = LinqRules.GetLinqCounterpart(call);
        DafnyWriter Exact = new();

        if (GetLimits(call.TargetMethod.TypeArguments[0]) is not (string Lower, string Upper))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedHelper, $"The type {call.TargetMethod.TypeArguments[0].ToDisplayString()} of the calculation {Calculation.Syntax} is not supported by the contract helper Fits.", Calculation.Syntax.GetLocation());

        if (!TryWriteCalculation(Exact, Calculation))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedHelper, $"The argument {Calculation.Syntax} of the contract helper Fits is not a calculation: an arithmetic operator, a cast between integer types or a sum.", Calculation.Syntax.GetLocation());

        ValueText.WriteParts(writer, NameCounterpart, $"({Lower} <= ", Exact, $" {Upper})");
    }

    private (string Lower, string Upper)? GetLimits(ITypeSymbol type)
        => TypeRules.IsNumericSource(type) ? LimitTable[types.GetNumericName(type)] :
           TypeRules.IsDecimalType(type) ? ("-79228162514264337593543950335.0", "<= 79228162514264337593543950335.0") :
           IsTimeType(type, TimeSpanName) ? LimitTable["int64"] :
           IsTimeType(type, DateTimeName) ? ("0", "<= MaxDateTimeTicks") :
           null;

    private static bool IsTimeType(ITypeSymbol? type, string name)
        => type is INamedTypeSymbol Named && AttributeRules.GetFullName(Named) == name;

    // An operand is a calculation, or a value translated as elsewhere, whose own conditions must be proved.
    private void WriteOperand(DafnyWriter writer, IOperation operand)
    {
        if (TryWriteCalculation(writer, operand))
            return;

        Counterpart ValueCounterpart = Counterpart.Of(operand.Syntax);

        if (operand.ConstantValue.HasValue && !TypeRules.IsDecimalType(operand.Type))
        {
            valueWriter.WriteValue(writer, operand);
            return;
        }

        bool IsTimeSpan = IsTimeType(operand.Type, TimeSpanName);
        string Function = IsTimeSpan ? "TimeSpanTicksOf(" : IsTimeType(operand.Type, DateTimeName) ? "DateTimeTicksOf(" : string.Empty;

        writer.WriteText($"({Function}", ValueCounterpart);
        valueWriter.WriteValue(writer, operand);
        writer.WriteText($"{(Function.Length > 0 ? ")" : string.Empty)} as {(TypeRules.IsDecimalType(operand.Type) ? "real" : "int")})", ValueCounterpart);
    }

    // A calculation in an unchecked expression wraps around: it is a value, not a calculation on exact numbers.
    private bool TryWriteCalculation(DafnyWriter writer, IOperation operation)
        => !operation.ConstantValue.HasValue &&
           !OperationRules.IsUnchecked(operation.Syntax) &&
           operation switch
           {
               IConversionOperation Conversion => TryWriteConversion(writer, Conversion),
               IUnaryOperation Unary => TryWriteSign(writer, Unary),
               IBinaryOperation Binary => TryWriteBinary(writer, Binary),
               IInvocationOperation Invocation => TryWriteSum(writer, Invocation),
               _ => false,
           };

    // A conversion between integer types doesn't change an exact number, even if the type is smaller: only the final result is compared.
    private bool TryWriteConversion(DafnyWriter writer, IConversionOperation conversion)
    {
        if (conversion.Operand.Type is not ITypeSymbol Source || conversion.Type is not ITypeSymbol Destination)
            return false;

        if ((TypeRules.IsNumericSource(Source) && TypeRules.IsNumericSource(Destination)) || (TypeRules.IsDecimalType(Source) && TypeRules.IsDecimalType(Destination)))
        {
            WriteOperand(writer, conversion.Operand);
            return true;
        }

        DafnyWriter Exact = new();

        if (!TypeRules.IsNumericSource(Source) || !TypeRules.IsDecimalType(Destination) || !TryWriteCalculation(Exact, conversion.Operand))
            return false;

        ValueText.WriteParts(writer, Counterpart.Of(conversion.Syntax), "(", Exact, " as real)");
        return true;
    }

    private bool TryWriteSign(DafnyWriter writer, IUnaryOperation unary)
    {
        if (!IsExactType(unary.Type) || unary.OperatorKind is not (UnaryOperatorKind.Minus or UnaryOperatorKind.Plus))
            return false;

        Counterpart OperatorCounterpart = OperatorRules.GetOperatorCounterpart(unary);

        writer.WriteText(unary.OperatorKind == UnaryOperatorKind.Minus ? "(-" : "(", OperatorCounterpart);
        WriteOperand(writer, unary.Operand);
        writer.Write(")", OperatorCounterpart);
        return true;
    }

    // (<<left>> <<operator>> <<right>>), or <<function>>(<<left>>, <<right>>): CsDiv and CsMod for the division of integers, which truncates, and RealProduct and
    // RealQuotient for decimal, which are those of the preconditions of its operators.
    private bool TryWriteBinary(DafnyWriter writer, IBinaryOperation binary)
    {
        if (!IsExactType(binary.Type) || binary.LeftOperand.Type is not ITypeSymbol LeftType || !IsExactType(LeftType) || !IsExactType(binary.RightOperand.Type))
            return false;

        Counterpart OperatorCounterpart = OperatorRules.GetOperatorCounterpart(binary);
        DafnyWriter Left = new();
        DafnyWriter Right = new();
        string? Function = GetFunctionName(binary.OperatorKind, LeftType);
        string? Operator = OperatorTable.GetValueOrDefault(binary.OperatorKind);

        if (Function is null && Operator is null)
            return false;

        WriteOperand(Left, binary.LeftOperand);
        WriteOperand(Right, binary.RightOperand);

        if (Function is not null)
            ValueText.WriteParts(writer, OperatorCounterpart, $"{Function}(", Left, ", ", Right, ")");
        else
            ValueText.WriteParts(writer, OperatorCounterpart, "(", Left, $" {Operator} ", Right, ")");

        return true;
    }

    private static string? GetFunctionName(BinaryOperatorKind operatorKind, ITypeSymbol type)
        => (operatorKind, TypeRules.IsNumericSource(type), TypeRules.IsDecimalType(type)) switch
        {
            (BinaryOperatorKind.Divide, true, _) => "CsDiv",
            (BinaryOperatorKind.Remainder, true, _) => "CsMod",
            (BinaryOperatorKind.Divide, _, true) => "RealQuotient",
            (BinaryOperatorKind.Multiply, _, true) => "RealProduct",
            _ => null,
        };

    // LinqTotal<<suffix>>(<<sequence>>), the exact sum of the elements, or of the values of a function.
    private bool TryWriteSum(DafnyWriter writer, IInvocationOperation invocation)
    {
        if (!LinqRules.IsLinqMethod(invocation.TargetMethod) || invocation.TargetMethod.Name != "Sum")
            return false;

        LinqRules.CheckLinqCall(invocation);

        Counterpart NameCounterpart = LinqRules.GetLinqCounterpart(invocation);
        DafnyWriter Sequence = sequences.TranslateLinqSource(invocation);

        if (LinqRules.GetLinqArgument(invocation, 1) is not null)
        {
            DafnyWriter Selected = new();

            ValueText.WriteParts(Selected, NameCounterpart, "LinqSelect(", Sequence, ", ", sequences.TranslateLinqArgument(invocation, 1), ")");
            Sequence = Selected;
        }

        ValueText.WriteParts(writer, NameCounterpart, $"LinqTotal{LinqRules.GetLinqIntegerSuffix(invocation.TargetMethod.ReturnType)}(", Sequence, ")");
        return true;
    }

    private static bool IsExactType(ITypeSymbol? type)
        => type is not null && (TypeRules.IsNumericSource(type) || TypeRules.IsDecimalType(type) || IsTimeType(type, TimeSpanName) || IsTimeType(type, DateTimeName));
}
