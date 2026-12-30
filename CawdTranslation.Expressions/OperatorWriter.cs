namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates casts, the <see langword="as"/> operator, the bitwise and shift operators, the operators on enums, and the operators and conversions that framework types declare (see the Cast Expression, As Operator, Bitwise and Shift Operators, Enums and Binary Operators sections of the specification).
/// </summary>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="types">Writes the types.</param>
/// <param name="hoister">Hoists the parts of expressions.</param>
/// <param name="conversions">Writes conversions.</param>
/// <param name="parts">Writes the parts of calls.</param>
/// <param name="floatingPoint">Translates floating-point operators.</param>
/// <param name="decimals">Writes the operators and the conversions of <see langword="decimal"/>.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed class OperatorWriter(MethodAnalysis analysis, TypeWriter types, ValueHoister hoister, ConversionWriter conversions, CallParts parts, FloatingPointWriter floatingPoint, DecimalWriter decimals, IValueWriter valueWriter)
{
    /// <summary>
    /// Writes a cast between integer types, <see langword="char"/> and enums, <c>(&lt;&lt;expression&gt;&gt; as &lt;&lt;type&gt;&gt;)</c>, or <c>Wrap_&lt;&lt;t&gt;&gt;(&lt;&lt;expression&gt;&gt; as int)</c> in an unchecked expression.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="conversion">The cast.</param>
    /// <exception cref="UnsupportedException">The cast is not supported.</exception>
    public void WriteCast(DafnyWriter writer, IConversionOperation conversion)
    {
        if (conversion.Operand.Type is not ITypeSymbol Source || conversion.Type is not ITypeSymbol Destination)
            throw CreateUnsupportedCast(conversion);

        if (TypeRules.IsNullableOf(Source, Destination))
        {
            WriteNullableCast(writer, conversion);
            return;
        }

        if (TryWriteRealCast(writer, conversion, Source, Destination))
            return;

        if (!TypeRules.IsCastType(Source) || !TypeRules.IsCastType(Destination))
            throw CreateUnsupportedCast(conversion);

        if (OperationRules.IsUnchecked(conversion.Syntax))
            WriteUncheckedCast(writer, conversion, Destination);
        else if (types.HasSameDafnyType(Source, Destination))
            valueWriter.WriteValue(writer, conversion.Operand);
        else
            WriteCheckedCast(writer, conversion, Destination);
    }

    // Writes a cast from or to decimal, float or double.
    private bool TryWriteRealCast(DafnyWriter writer, IConversionOperation conversion, ITypeSymbol source, ITypeSymbol destination)
        => decimals.TryWriteDecimalCast(writer, conversion, source, destination) || floatingPoint.TryWriteFloatCast(writer, conversion, source, destination);

    private static UnsupportedException CreateUnsupportedCast(IConversionOperation conversion)
        => UnsupportedException.Create(UnsupportedCode.UnsupportedCast, $"The cast {conversion.Syntax} is not between integer types, char and enums.", conversion.Syntax.GetLocation());

    private static Counterpart GetCastTypeCounterpart(IConversionOperation conversion)
        => conversion.Syntax is CastExpressionSyntax Cast ? Counterpart.Of(Cast.Type) : Counterpart.Of(conversion.Syntax);

    private void WriteUncheckedCast(DafnyWriter writer, IConversionOperation conversion, ITypeSymbol destination)
    {
        Counterpart WholeCounterpart = Counterpart.Of(conversion.Syntax);
        bool IsEnum = destination.TypeKind == TypeKind.Enum;
        string Target = types.GetNumericName(IsEnum ? GetUnderlyingType(destination) : destination);

        if (IsEnum)
            writer.Write("(", WholeCounterpart);

        writer.WriteText($"Wrap_{Target}(", WholeCounterpart);
        valueWriter.WriteValue(writer, conversion.Operand);
        writer.WriteText(" as int)", WholeCounterpart);

        if (IsEnum)
        {
            writer.WriteText(" as ", WholeCounterpart);
            types.WriteType(writer, destination, GetCastTypeCounterpart(conversion), conversion.Syntax.GetLocation());
            writer.Write(")", WholeCounterpart);
        }
    }

    private void WriteCheckedCast(DafnyWriter writer, IConversionOperation conversion, ITypeSymbol destination)
    {
        Counterpart WholeCounterpart = Counterpart.Of(conversion.Syntax);
        Counterpart TypeCounterpart = GetCastTypeCounterpart(conversion);

        writer.Write("(", WholeCounterpart);
        valueWriter.WriteValue(writer, conversion.Operand);
        writer.WriteText(" as ", TypeCounterpart);
        types.WriteType(writer, destination, TypeCounterpart, conversion.Syntax.GetLocation());
        writer.Write(")", WholeCounterpart);
    }

    /// <summary>
    /// Writes the <see langword="as"/> operator: the expression for a type it converts to, or a conditional expression that tests the type for a derived type.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="conversion">The operator.</param>
    /// <exception cref="UnsupportedException">The operator is not between classes or interfaces.</exception>
    public void WriteAs(DafnyWriter writer, IConversionOperation conversion)
    {
        ITypeSymbol Source = OperationRules.GetDeclaredType(conversion.Operand);
        Counterpart AsCounterpart = conversion.Syntax is BinaryExpressionSyntax Syntax ? Counterpart.Of(Syntax.OperatorToken) : Counterpart.Of(conversion.Syntax);
        Location AsLocation = conversion.Syntax.GetLocation();

        if (conversion.Type is not INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Interface } Destination || Source.TypeKind is not (TypeKind.Class or TypeKind.Interface))
            throw UnsupportedException.Create(UnsupportedCode.AsOperator, $"The as operator in {conversion.Syntax} is not between classes or interfaces.", AsLocation);

        if (TypeRules.IsSameOrBase(Destination, Source))
        {
            conversions.CheckFollowedBase(Destination, Source, $"The as operator in {conversion.Syntax}", AsLocation);
            valueWriter.WriteValue(writer, conversion.Operand);
            return;
        }

        if (!TypeRules.IsSameOrBase(Source, Destination))
            throw UnsupportedException.Create(UnsupportedCode.AsOperator, $"The types of the as operator in {conversion.Syntax} are not related.", AsLocation);

        conversions.CheckFollowedBase(Source, Destination, $"The as operator in {conversion.Syntax}", AsLocation);

        DafnyWriter Value = new();
        valueWriter.WriteValue(Value, conversion.Operand);

        writer.WriteText("(if ", AsCounterpart);

        if (TypeRules.CanBeNull(Source))
        {
            writer.Append(Value);
            writer.WriteText(" != null && ", AsCounterpart);
        }

        writer.Append(Value);
        writer.WriteText(" is ", AsCounterpart);
        conversions.WriteNonNullTypeName(writer, Destination, AsCounterpart, AsLocation);
        writer.WriteText(" then ", AsCounterpart);
        conversions.WriteConvertedValue(writer, Value, Destination, AsCounterpart, AsLocation);
        writer.WriteText(" else null)", AsCounterpart);
    }

    /// <summary>
    /// Writes a bitwise or shift operator on integer types, or an operator on enums.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="binary">The operator.</param>
    /// <returns><see langword="true"/> if the operator is one of these; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="UnsupportedException">The operator is not supported.</exception>
    public bool TryWriteBitwiseOrEnum(DafnyWriter writer, IBinaryOperation binary)
    {
        ITypeSymbol? Left = binary.LeftOperand.Type;
        ITypeSymbol? Right = binary.RightOperand.Type;
        Counterpart OperatorCounterpart = OperatorRules.GetOperatorCounterpart(binary);
        string? Function = OperatorRules.GetBitwiseFunction(binary.OperatorKind);

        if (Left is null || Right is null)
            return false;

        if (Function is not null && TypeRules.IsIntegerType(Left))
        {
            writer.WriteText($"{Function}_{types.GetNumericName(binary.Type ?? Left)}(", OperatorCounterpart);
            valueWriter.WriteValue(writer, binary.LeftOperand);
            writer.WriteText(", ", OperatorCounterpart);
            valueWriter.WriteValue(writer, binary.RightOperand);
            writer.Write(")", OperatorCounterpart);
            return true;
        }

        bool IsEnumOperator = Left.TypeKind == TypeKind.Enum || Right.TypeKind == TypeKind.Enum;

        return IsEnumOperator && TryWriteEnumOperator(writer, binary, Left, Right, Function);
    }

    private bool TryWriteEnumOperator(DafnyWriter writer, IBinaryOperation binary, ITypeSymbol left, ITypeSymbol right, string? function)
    {
        Counterpart OperatorCounterpart = OperatorRules.GetOperatorCounterpart(binary);

        if (function is not null && binary.OperatorKind is BinaryOperatorKind.And or BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr)
        {
            CheckFlagsEnum(binary, left);
            WriteEnumBitwise(writer, function, left, p => valueWriter.WriteValue(p, binary.LeftOperand), p => valueWriter.WriteValue(p, binary.RightOperand), OperatorCounterpart);
            return true;
        }

        if (binary.OperatorKind is not (BinaryOperatorKind.Add or BinaryOperatorKind.Subtract))
            return false;

        WriteEnumArithmetic(writer, binary, left, right, OperatorCounterpart);
        return true;
    }

    private static void CheckFlagsEnum(IBinaryOperation binary, ITypeSymbol type)
    {
        if (!TypeRules.IsFlagsEnum(type))
            throw UnsupportedException.Create(UnsupportedCode.BitwiseOperator, $"The operator of {binary.Syntax} is applied to the enum {type.ToDisplayString()}, which doesn't have the Flags attribute.", binary.Syntax.GetLocation());
    }

    /// <summary>
    /// Writes a bitwise function applied to the values of an enum, <c>(BitAnd_&lt;&lt;u&gt;&gt;(&lt;&lt;x&gt;&gt; as &lt;&lt;u&gt;&gt;, &lt;&lt;y&gt;&gt; as &lt;&lt;u&gt;&gt;) as &lt;&lt;#enum&gt;&gt;)</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="function">The name of the function, without its type.</param>
    /// <param name="enumType">The enum.</param>
    /// <param name="left">Writes the left operand.</param>
    /// <param name="right">Writes the right operand, or <see langword="null"/> for a function with one operand.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    /// <exception cref="UnsupportedException">The enum is not supported.</exception>
    public void WriteEnumBitwise(DafnyWriter writer, string function, ITypeSymbol enumType, Action<DafnyWriter> left, Action<DafnyWriter>? right, Counterpart counterpart)
    {
        string Underlying = types.GetNumericName(GetUnderlyingType(enumType));

        writer.WriteText($"({function}_{Underlying}(", counterpart);
        left(writer);
        writer.WriteText($" as {Underlying}", counterpart);

        if (right is not null)
        {
            writer.WriteText(", ", counterpart);
            right(writer);
            writer.WriteText($" as {Underlying}", counterpart);
        }

        writer.WriteText(") as ", counterpart);
        types.WriteType(writer, enumType, counterpart, Location.None);
        writer.Write(")", counterpart);
    }

    /// <summary>
    /// Writes the <c>~</c> operator on an integer type, or on an enum with the <c>Flags</c> attribute.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="unary">The operator.</param>
    /// <exception cref="UnsupportedException">The enum doesn't have the <c>Flags</c> attribute.</exception>
    /// <remarks>
    /// BitNot_&lt;&lt;t&gt;&gt;(&lt;&lt;x&gt;&gt;) on an integer type, and (BitNot_&lt;&lt;u&gt;&gt;(&lt;&lt;x&gt;&gt; as &lt;&lt;u&gt;&gt;) as &lt;&lt;#enum&gt;&gt;) on an enum with the Flags attribute.
    /// </remarks>
    public void WriteBitNot(DafnyWriter writer, IUnaryOperation unary)
    {
        ITypeSymbol? Type = unary.Operand.Type;
        Counterpart OperatorCounterpart = OperatorRules.GetOperatorCounterpart(unary);

        if (Type is not null && TypeRules.IsIntegerType(Type))
        {
            writer.WriteText($"BitNot_{types.GetNumericName(Type)}(", OperatorCounterpart);
            valueWriter.WriteValue(writer, unary.Operand);
            writer.Write(")", OperatorCounterpart);
            return;
        }

        if (Type is null || !TypeRules.IsFlagsEnum(Type))
            throw UnsupportedException.Create(UnsupportedCode.BitwiseOperator, $"The operator of {unary.Syntax} is applied to a type that is not an integer type or an enum with the Flags attribute.", unary.Syntax.GetLocation());

        WriteEnumBitwise(writer, "BitNot", Type, p => valueWriter.WriteValue(p, unary.Operand), right: null, OperatorCounterpart);
    }

    /// <summary>
    /// Writes a call of <c>Enum.IsDefined</c>: the comparison of the value with each distinct value of the members of the enum, in increasing order, or <see langword="false"/> if it has no member.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="invocation">The call.</param>
    /// <exception cref="UnsupportedException">The argument is not supported.</exception>
    public void WriteIsDefined(DafnyWriter writer, IInvocationOperation invocation)
    {
        Counterpart IsDefinedCounterpart = CounterpartRules.GetCallNameCounterpart(invocation.Syntax);
        IOperation Value = OperationRules.StripImplicitConversion(invocation.Arguments[^1].Value);
        ITypeSymbol? EnumType = invocation.TargetMethod.IsGenericMethod
            ? invocation.TargetMethod.TypeArguments[0]
            : (invocation.Arguments[0].Value as ITypeOfOperation)?.TypeOperand;

        if (EnumType is not INamedTypeSymbol { TypeKind: TypeKind.Enum } DefinedEnum || !DefinedEnum.Equals(Value.Type, SymbolEqualityComparer.Default))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedExpression, $"Enum.IsDefined in {invocation.Syntax} is not applied to an enum type, with a value of that type.", invocation.Syntax.GetLocation());

        List<object> ValueList = [
            .. DefinedEnum.GetMembers().OfType<IFieldSymbol>().Where(p => p.HasConstantValue && p.ConstantValue is not null).Select(p => p.ConstantValue ?? 0)
                   .GroupBy(p => Convert.ToDecimal(p, CultureInfo.InvariantCulture))
                   .OrderBy(p => p.Key)
                   .Select(p => p.First()),
        ];

        if (ValueList.Count == 0)
        {
            writer.Write("false", IsDefinedCounterpart);
            return;
        }

        DafnyWriter Tested = new();

        valueWriter.WriteValue(Tested, Value);
        writer.Write("(", IsDefinedCounterpart);

        for (int i = 0; i < ValueList.Count; i++)
        {
            if (i > 0)
                writer.WriteText(" || ", IsDefinedCounterpart);

            writer.Append(Tested);
            writer.WriteText($" == {ValueText.FormatConstant(ValueList[i])}", IsDefinedCounterpart);
        }

        writer.Write(")", IsDefinedCounterpart);
    }

    /// <summary>
    /// Writes a call of <c>Enum.HasFlag</c>, <c>(BitAnd_&lt;&lt;u&gt;&gt;(&lt;&lt;x&gt;&gt; as &lt;&lt;u&gt;&gt;, &lt;&lt;y&gt;&gt; as &lt;&lt;u&gt;&gt;) == (&lt;&lt;y&gt;&gt; as &lt;&lt;u&gt;&gt;))</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="invocation">The call.</param>
    /// <exception cref="UnsupportedException">The argument doesn't have the type of the enum.</exception>
    public void WriteHasFlag(DafnyWriter writer, IInvocationOperation invocation)
    {
        IOperation X = OperationRules.StripImplicitConversion(invocation.Instance ?? throw new InvalidOperationException("HasFlag has no receiver."));
        IOperation Y = OperationRules.StripImplicitConversion(invocation.Arguments[0].Value);
        Counterpart HasFlagCounterpart = CounterpartRules.GetCallNameCounterpart(invocation.Syntax);

        if (X.Type is not ITypeSymbol EnumType || !TypeRules.IsFlagsEnum(EnumType) || !EnumType.Equals(Y.Type, SymbolEqualityComparer.Default))
            throw UnsupportedException.Create(UnsupportedCode.BitwiseOperator, $"HasFlag in {invocation.Syntax} is not called on an enum with the Flags attribute, with an argument of the same type.", invocation.Syntax.GetLocation());

        string Underlying = types.GetNumericName(GetUnderlyingType(EnumType));
        DafnyWriter Flag = new();

        valueWriter.WriteValue(Flag, Y);
        writer.WriteText($"(BitAnd_{Underlying}(", HasFlagCounterpart);
        valueWriter.WriteValue(writer, X);
        writer.WriteText($" as {Underlying}, ", HasFlagCounterpart);
        writer.Append(Flag);
        writer.WriteText($" as {Underlying}) == (", HasFlagCounterpart);
        writer.Append(Flag);
        writer.WriteText($" as {Underlying}))", HasFlagCounterpart);
    }

    /// <summary>
    /// Writes the operator of a framework type, <c>&lt;&lt;#type&gt;&gt;.&lt;&lt;#name&gt;&gt;(&lt;&lt;operands&gt;&gt;)</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="operation">The operator.</param>
    /// <param name="method">The method of the operator.</param>
    /// <param name="operands">Writes each operand.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    /// <exception cref="UnsupportedException">The operator is not declared by a framework type.</exception>
    /// <remarks>
    /// &lt;&lt;#type&gt;&gt;.&lt;&lt;#name&gt;&gt;(&lt;&lt;operands&gt;&gt;), with the operator of a framework type. Other user-defined operators and conversions are not supported.
    /// </remarks>
    public void WriteOperatorFunction(DafnyWriter writer, IOperation operation, IMethodSymbol method, Action<DafnyWriter>[] operands, Counterpart counterpart)
    {
        Location OperationLocation = operation.Syntax.GetLocation();

        if (!analysis.IsFrameworkOperator(method) && MemberRules.IsExternalValueMember(method))
            throw MemberRules.CreateExternalValueMemberException(method, OperationLocation);

        if (!analysis.IsFrameworkOperator(method))
            throw UnsupportedException.Create(UnsupportedCode.UserDefinedOperator, $"The operator {method.Name} of {method.ContainingType.ToDisplayString()} in {operation.Syntax} is not supported: only the operators of framework types that the framework declares as framework functions are.", OperationLocation);

        parts.WriteStaticFunctionCall(writer, method.ContainingType, method.OriginalDefinition, operands, counterpart, OperationLocation);
    }

    /// <summary>
    /// Writes the operator of a framework type, in place as a call of a framework function, or hoisted as a read if the expression contains a hoisted call.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="operation">The operator.</param>
    /// <param name="method">The method of the operator.</param>
    /// <param name="operands">The operands.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    /// <exception cref="UnsupportedException">The operator is not declared by a framework type.</exception>
    public void WriteOperatorCall(DafnyWriter writer, IOperation operation, IMethodSymbol method, IOperation[] operands, Counterpart counterpart)
    {
        Action<DafnyWriter>[] OperandList = Array.ConvertAll(operands, p => new Action<DafnyWriter>(q => valueWriter.WriteValue(q, p)));

        hoister.WriteRead(writer, operation, p => WriteOperatorFunction(p, operation, method, OperandList, counterpart));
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
    public Action<DafnyWriter> GetLiftedOperation(IBinaryOperation binary, ITypeSymbol operandType, DafnyWriter left, DafnyWriter right, Counterpart counterpart)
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

        if (GetLiftedBitwise(binary, operandType, LeftValue, RightValue, counterpart) is Action<DafnyWriter> Bitwise)
            return Bitwise;

        if (operandType.TypeKind == TypeKind.Enum && !OperatorRules.ComparisonOperatorTable.ContainsKey(binary.OperatorKind))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedOperator, $"The lifted operator of {binary.Syntax} on the enum {operandType.ToDisplayString()} is not supported.", BinaryLocation);

        if (TypeRules.IsDecimalType(operandType) && !OperatorRules.ComparisonOperatorTable.ContainsKey(binary.OperatorKind))
        {
            string Function = ValueText.GetDecimalFunction(binary.OperatorKind, binary);

            return p => ValueText.WriteFloatFunction(p, binary, Function, LeftValue, RightValue);
        }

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

    // The call of the function of a bitwise operator on integers or on the values of an enum, or null for another operator.
    private Action<DafnyWriter>? GetLiftedBitwise(IBinaryOperation binary, ITypeSymbol operandType, Action<DafnyWriter> left, Action<DafnyWriter> right, Counterpart counterpart)
    {
        if (OperatorRules.GetBitwiseFunction(binary.OperatorKind) is not string Function)
            return null;

        if (TypeRules.IsIntegerType(operandType))
        {
            string ResultName = types.GetNumericName(TypeRules.GetNullableUnderlyingType(binary.Type ?? throw new InvalidOperationException($"The operation {binary.Syntax} has no type.")));

            return p =>
            {
                p.WriteText($"{Function}_{ResultName}(", counterpart);
                left(p);
                p.WriteText(", ", counterpart);
                right(p);
                p.Write(")", counterpart);
            };
        }

        bool IsEnumOperator = operandType.TypeKind == TypeKind.Enum && binary.OperatorKind is BinaryOperatorKind.And or BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr;

        if (IsEnumOperator)
            CheckFlagsEnum(binary, operandType);

        return IsEnumOperator ? p => WriteEnumBitwise(p, Function, operandType, left, right, counterpart) : null;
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
    public Action<DafnyWriter> GetLiftedOperation(IUnaryOperation unary, ITypeSymbol operandType, DafnyWriter operand, Counterpart counterpart)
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
                p.WriteText($"BitNot_{types.GetNumericName(operandType)}(", counterpart);
                Value(p);
                p.Write(")", counterpart);
            };
        }

        if (unary.OperatorKind == UnaryOperatorKind.BitwiseNegation && TypeRules.IsFlagsEnum(operandType))
            return p => WriteEnumBitwise(p, "BitNot", operandType, Value, right: null, counterpart);

        if (TypeRules.IsDecimalType(operandType))
            return p => DecimalWriter.WriteSign(p, unary, Value);

        string Operator = GetLiftedUnaryOperator(unary, operandType);

        return p =>
        {
            p.WriteText(Operator, counterpart);
            Value(p);
        };
    }

    private static string GetLiftedUnaryOperator(IUnaryOperation unary, ITypeSymbol operandType)
        => unary.OperatorKind == UnaryOperatorKind.Not && operandType.SpecialType == SpecialType.System_Boolean ? "!" :
           unary.OperatorKind == UnaryOperatorKind.Minus && operandType.SpecialType is SpecialType.System_Int32 or SpecialType.System_Int64 or SpecialType.System_IntPtr ? "-" :
           unary.OperatorKind == UnaryOperatorKind.Plus && TypeRules.IsIntegerType(operandType) ? string.Empty :
           throw UnsupportedException.Create(UnsupportedCode.UnsupportedOperator, $"The operator of {unary.Syntax} is not supported.", unary.Syntax.GetLocation());

    // <<x>>.Value, for a cast from a nullable value type to its underlying type.
    private void WriteNullableCast(DafnyWriter writer, IConversionOperation conversion)
    {
        Counterpart CastCounterpart = conversion.Syntax is CastExpressionSyntax Cast ? Counterpart.Of(Cast.Type) : Counterpart.Of(conversion.Syntax);

        valueWriter.WriteValue(writer, conversion.Operand);
        writer.WriteText(".Value", CastCounterpart);
    }

    // (<<x>> + (<<y>> as <<#enum>>)) for an enum and its underlying type, and ((<<x>> - <<y>>) as <<underlyingType>>) for two operands of the enum type.
    private void WriteEnumArithmetic(DafnyWriter writer, IBinaryOperation binary, ITypeSymbol left, ITypeSymbol right, Counterpart counterpart)
    {
        Counterpart WholeCounterpart = Counterpart.Of(binary.Syntax);
        string Operator = binary.OperatorKind == BinaryOperatorKind.Add ? "+" : "-";

        if (left.TypeKind == TypeKind.Enum && right.TypeKind == TypeKind.Enum)
        {
            writer.Write("(", WholeCounterpart);
            ValueText.WriteBinaryOperation(writer, binary, p => valueWriter.WriteValue(p, binary.LeftOperand), Operator, p => valueWriter.WriteValue(p, binary.RightOperand));
            writer.WriteText(" as ", counterpart);
            types.WriteType(writer, GetUnderlyingType(left), counterpart, Location.None);
            writer.Write(")", WholeCounterpart);
            return;
        }

        ITypeSymbol EnumType = left.TypeKind == TypeKind.Enum ? left : right;

        ValueText.WriteBinaryOperation(writer, binary, p => WriteAsEnum(p, binary.LeftOperand, EnumType, counterpart), Operator, p => WriteAsEnum(p, binary.RightOperand, EnumType, counterpart));
    }

    private static void WriteNullableValue(DafnyWriter writer, DafnyWriter nullable, Counterpart counterpart)
    {
        writer.Append(nullable);
        writer.WriteText(".Value", counterpart);
    }

    private static ITypeSymbol GetUnderlyingType(ITypeSymbol enumType)
        => ((INamedTypeSymbol)enumType).EnumUnderlyingType ?? throw new InvalidOperationException($"The enum {enumType.ToDisplayString()} has no underlying type.");

    // An operand of the underlying type is converted to the enum, since Dafny requires both operands of an operator to have the same type.
    private void WriteAsEnum(DafnyWriter writer, IOperation operand, ITypeSymbol enumType, Counterpart counterpart)
    {
        if (operand.Type?.TypeKind == TypeKind.Enum || operand.ConstantValue.HasValue)
        {
            valueWriter.WriteValue(writer, operand);
            return;
        }

        writer.Write("(", counterpart);
        valueWriter.WriteValue(writer, operand);
        writer.WriteText(" as ", counterpart);
        types.WriteType(writer, enumType, counterpart, Location.None);
        writer.Write(")", counterpart);
    }
}
