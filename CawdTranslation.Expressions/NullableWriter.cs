namespace CSharpV.Cawd.Translation.Expressions;

using System;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates the expressions of nullable value types, with the <c>Nullable</c> datatype of the framework, and the <c>??</c> operator (see the Nullable Value Types and Null-Coalescing Operator sections of the specification).
/// </summary>
/// <param name="types">Writes the types.</param>
/// <param name="hoister">Hoists the parts of expressions.</param>
/// <param name="defaults">The default values of types.</param>
/// <param name="equalities">Writes the comparisons of values.</param>
/// <param name="blocks">Writes the statements of the hoisted operators that evaluate an operand only under a condition, with their throw expressions.</param>
/// <param name="operators">Translates casts, the <see langword="as"/> operator, the bitwise and shift operators, the operators on enums, and the operators and conversions that framework types declare.</param>
/// <param name="state">The state of the translation of a body.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed class NullableWriter(TypeWriter types, ValueHoister hoister, DefaultValues defaults, EqualityWriter equalities, HoistedBlockWriter blocks, OperatorWriter operators, TranslationState state, IValueWriter valueWriter)
{
    private const string HasValueName = "HasValue";
    private const string GetValueOrDefaultName = "GetValueOrDefault";

    /// <summary>
    /// Writes the implicit conversion of a value from the underlying type, <c>HasValue(&lt;&lt;value&gt;&gt;)</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="operand">The value.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    /// <exception cref="UnsupportedException">The value is not supported.</exception>
    public void WriteHasValue(DafnyWriter writer, IOperation operand, Counterpart counterpart)
    {
        writer.WriteText("HasValue(", counterpart);
        valueWriter.WriteValue(writer, operand);
        writer.Write(")", counterpart);
    }

    /// <summary>
    /// Writes the read of the <c>HasValue</c> or <c>Value</c> property, <c>&lt;&lt;x&gt;&gt;.HasValue?</c> or <c>&lt;&lt;x&gt;&gt;.Value</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="property">The read.</param>
    /// <exception cref="UnsupportedException">The receiver is not supported.</exception>
    public void WriteNullableProperty(DafnyWriter writer, IPropertyReferenceOperation property)
    {
        Counterpart NameCounterpart = CounterpartRules.GetCallNameCounterpart(property.Syntax);

        valueWriter.WriteValue(writer, property.Instance ?? throw new InvalidOperationException($"The property {property.Syntax} has no receiver."));
        writer.WriteText(property.Property.Name == HasValueName ? ".HasValue?" : ".Value", NameCounterpart);
    }

    /// <summary>
    /// Writes a call of <c>GetValueOrDefault</c>, <c>(if &lt;&lt;x&gt;&gt;.HasValue? then &lt;&lt;x&gt;&gt;.Value else &lt;&lt;default&gt;&gt;)</c>, with the argument of the call if it has one.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="invocation">The call.</param>
    /// <exception cref="UnsupportedException">The underlying type has no default value.</exception>
    public void WriteGetValueOrDefault(DafnyWriter writer, IInvocationOperation invocation)
    {
        Counterpart NameCounterpart = CounterpartRules.GetCallNameCounterpart(invocation.Syntax);
        IOperation Instance = invocation.Instance ?? throw new InvalidOperationException($"The call {invocation.Syntax} has no receiver.");
        DafnyWriter Value = new();

        if (invocation.TargetMethod.Name != GetValueOrDefaultName)
            throw UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, $"The member {invocation.TargetMethod.ToDisplayString()} has no source, and is not declared in the CAWD framework.", invocation.Syntax.GetLocation(), invocation.TargetMethod);

        valueWriter.WriteValue(Value, Instance);
        writer.WriteText("(if ", NameCounterpart);
        writer.Append(Value);
        writer.WriteText(".HasValue? then ", NameCounterpart);
        writer.Append(Value);
        writer.WriteText(".Value else ", NameCounterpart);

        if (invocation.Arguments.Length > 0)
            valueWriter.WriteValue(writer, invocation.Arguments[0].Value);
        else
            defaults.WriteDefaultValue(writer, TypeRules.GetNullableUnderlyingType(OperationRules.GetDeclaredType(Instance)), invocation);

        writer.Write(")", NameCounterpart);
    }

    /// <summary>
    /// Writes the comparison of a value of a nullable value type with <see langword="null"/>, <c>&lt;&lt;x&gt;&gt;.NoValue?</c> or <c>&lt;&lt;x&gt;&gt;.HasValue?</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="binary">The comparison.</param>
    /// <returns><see langword="true"/> if the operator is such a comparison; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="UnsupportedException">The value is not supported.</exception>
    public bool TryWriteNullableNullComparison(DafnyWriter writer, IBinaryOperation binary)
    {
        IOperation Left = binary.LeftOperand;
        IOperation Right = binary.RightOperand;
        IOperation? Value = OperationRules.IsNullValue(Right) && TypeRules.IsNullableValueType(Left.Type) ? Left :
                            OperationRules.IsNullValue(Left) && TypeRules.IsNullableValueType(Right.Type) ? Right :
                            null;

        if (Value is null)
            return false;

        valueWriter.WriteValue(writer, Value);
        writer.WriteText(binary.OperatorKind == BinaryOperatorKind.Equals ? ".NoValue?" : ".HasValue?", OperatorRules.GetOperatorCounterpart(binary));
        return true;
    }

    /// <summary>
    /// Writes a binary operator lifted to nullable value types: the operation on the values if both operands have one, and <c>NoValue</c> otherwise.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="binary">The operator.</param>
    /// <exception cref="UnsupportedException">The operator is not supported.</exception>
    public void WriteLiftedBinary(DafnyWriter writer, IBinaryOperation binary)
    {
        Counterpart OperatorCounterpart = OperatorRules.GetOperatorCounterpart(binary);
        Location BinaryLocation = binary.Syntax.GetLocation();
        ITypeSymbol OperandType = TypeRules.GetNullableUnderlyingType(binary.LeftOperand.Type ?? throw new InvalidOperationException($"The operand of {binary.Syntax} has no type."));
        DafnyWriter Left = new();
        DafnyWriter Right = new();
        bool IsEquality = binary.OperatorKind is BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals;

        if (IsEquality && TryWriteNullableNullComparison(writer, binary))
            return;

        CheckLiftedOperand(binary, OperandType);
        valueWriter.WriteValue(Left, binary.LeftOperand);
        valueWriter.WriteValue(Right, binary.RightOperand);

        if (IsEquality)
        {
            if (binary.OperatorKind == BinaryOperatorKind.NotEquals)
                writer.Write("!", OperatorCounterpart);

            equalities.WriteEquality(writer, binary.LeftOperand.Type, p => p.Append(Left), p => p.Append(Right), OperatorCounterpart, BinaryLocation);
            return;
        }

        WriteLiftedOperation(writer, binary, OperandType, Left, Right);
    }

    private static void CheckLiftedOperand(IBinaryOperation binary, ITypeSymbol operandType)
    {
        if (TypeRules.IsFloatType(operandType))
            throw UnsupportedException.Create(UnsupportedCode.FloatingPoint, $"The operator of {binary.Syntax} on a nullable floating-point type is not supported.", binary.Syntax.GetLocation());

        if (operandType.SpecialType == SpecialType.System_Boolean && binary.OperatorKind is BinaryOperatorKind.And or BinaryOperatorKind.Or)
            throw UnsupportedException.Create(UnsupportedCode.LiftedBooleanLogic, $"The operator of {binary.Syntax} on bool? is not supported.", binary.Syntax.GetLocation());
    }

    // A comparison is false if an operand has no value, and the result of another operator has no value.
    private void WriteLiftedOperation(DafnyWriter writer, IBinaryOperation binary, ITypeSymbol operandType, DafnyWriter left, DafnyWriter right)
    {
        Counterpart OperatorCounterpart = OperatorRules.GetOperatorCounterpart(binary);
        Action<DafnyWriter> Operation = operators.GetLiftedOperation(binary, operandType, left, right, OperatorCounterpart);
        bool IsComparison = OperatorRules.ComparisonOperatorTable.ContainsKey(binary.OperatorKind);

        writer.WriteText(IsComparison ? "(" : "(if ", OperatorCounterpart);
        writer.Append(left);
        writer.WriteText(".HasValue? && ", OperatorCounterpart);
        writer.Append(right);
        writer.WriteText(IsComparison ? ".HasValue? && " : ".HasValue? then HasValue(", OperatorCounterpart);
        Operation(writer);
        writer.WriteText(IsComparison ? ")" : ") else NoValue)", OperatorCounterpart);
    }

    /// <summary>
    /// Writes a unary operator lifted to a nullable value type: the operation on the value if the operand has one, and <c>NoValue</c> otherwise.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="unary">The operator.</param>
    /// <exception cref="UnsupportedException">The operator is not supported.</exception>
    public void WriteLiftedUnary(DafnyWriter writer, IUnaryOperation unary)
    {
        Counterpart OperatorCounterpart = OperatorRules.GetOperatorCounterpart(unary);
        ITypeSymbol OperandType = TypeRules.GetNullableUnderlyingType(unary.Operand.Type ?? throw new InvalidOperationException($"The operand of {unary.Syntax} has no type."));
        DafnyWriter Value = new();

        valueWriter.WriteValue(Value, unary.Operand);

        Action<DafnyWriter> Operation = operators.GetLiftedOperation(unary, OperandType, Value, OperatorCounterpart);

        writer.WriteText("(if ", OperatorCounterpart);
        writer.Append(Value);
        writer.WriteText(".HasValue? then HasValue(", OperatorCounterpart);
        Operation(writer);
        writer.WriteText(") else NoValue)", OperatorCounterpart);
    }

    /// <summary>
    /// Writes the <c>??</c> operator: the left operand if it cannot be <see langword="null"/>, or a conditional expression, hoisted if the right operand contains a hoisted part or is a throw expression.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="coalesce">The operator.</param>
    /// <exception cref="UnsupportedException">The type of the left operand is not supported.</exception>
    public void WriteCoalesce(DafnyWriter writer, ICoalesceOperation coalesce)
    {
        Counterpart OperatorCounterpart = coalesce.Syntax is BinaryExpressionSyntax Syntax ? Counterpart.Of(Syntax.OperatorToken) : Counterpart.Of(coalesce.Syntax);
        ITypeSymbol LeftType = OperationRules.GetDeclaredType(coalesce.Value);

        if (TypeRules.IsNullableValueType(LeftType))
        {
            WriteNullableCoalesce(writer, coalesce, OperatorCounterpart);
            return;
        }

        if (TryWriteExternalValueCoalesce(writer, coalesce, LeftType, OperatorCounterpart))
            return;

        if (LeftType.TypeKind is not (TypeKind.Class or TypeKind.Interface or TypeKind.Array))
            throw UnsupportedException.Create(UnsupportedCode.NullCoalescingOperand, $"The left operand {coalesce.Value.Syntax} of ?? has a type that is not supported.", coalesce.Syntax.GetLocation());

        if (!TypeRules.CanBeNull(LeftType))
        {
            valueWriter.WriteValue(writer, coalesce.Value);
            return;
        }

        DafnyWriter Left = new();
        valueWriter.WriteValue(Left, coalesce.Value);

        if (state.IsInFunction && GuardRules.IsArgumentThrow(coalesce.WhenNull))
        {
            WriteAssertedValue(writer, Left, " != null", Left, HoistedBlockWriter.GetThrowCounterpart(coalesce.WhenNull));
            return;
        }

        if (hoister.IsHoistedOperand(coalesce.WhenNull))
        {
            BodyContext Context = hoister.GetCurrentBody(coalesce);
            DafnyWriter Main = Context.Writer;
            ITypeSymbol Type = coalesce.Type ?? LeftType;
            string Temporary = Context.CreateTemporary();

            BodyText.WriteTemporary(Context, Temporary, p => types.WriteType(p, Type, OperatorCounterpart, coalesce.Syntax.GetLocation()), value: null, OperatorCounterpart);
            Main.WriteText("if ", OperatorCounterpart);
            Main.Append(Left);
            Main.WriteText(" != null", OperatorCounterpart);
            Main.WriteLine();
            Main.Write("{", OperatorCounterpart);
            Main.WriteLine();
            Main.Indent();
            Main.WriteText($"{Temporary} := ", OperatorCounterpart);
            Main.Append(Left);
            Main.Write(";", OperatorCounterpart);
            Main.WriteLine();
            Main.Unindent();
            Main.Write("}", OperatorCounterpart);
            Main.WriteLine();
            Main.Write("else", OperatorCounterpart);
            Main.WriteLine();
            blocks.WriteHoistedAssignmentBlock(Main, Temporary, coalesce.WhenNull, OperatorCounterpart);
            writer.Write(Temporary, OperatorCounterpart);
            return;
        }

        writer.WriteText("(if ", OperatorCounterpart);
        writer.Append(Left);
        writer.WriteText(" != null then ", OperatorCounterpart);
        writer.Append(Left);
        writer.WriteText(" else ", OperatorCounterpart);
        valueWriter.WriteValue(writer, coalesce.WhenNull);
        writer.Write(")", OperatorCounterpart);
    }

    /// <summary>
    /// Gets whether the translation of a value of an external value type is a <c>Nullable</c> value.
    /// </summary>
    /// <param name="operation">The value.</param>
    /// <returns><see langword="true"/> if the translation is a <c>Nullable</c> value; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// Whether the translation of a value of mpq_t or mpz_t is a Nullable value: from the declared type of what it reads, since the type of the operation follows
    /// the null state that C# computes.
    /// </remarks>
    public static bool IsNullableExternalValue(IOperation operation)
        => operation switch
        {
            { ConstantValue: { HasValue: true, Value: null } } => true,
            IParameterReferenceOperation Parameter => TypeRules.CanBeNull(Parameter.Parameter.Type),
            ILocalReferenceOperation Local => TypeRules.CanBeNull(Local.Local.Type),
            IFieldReferenceOperation Field => TypeRules.CanBeNull(Field.Field.Type),
            IPropertyReferenceOperation Property => TypeRules.CanBeNull(Property.Property.Type),
            IInvocationOperation Invocation => TypeRules.CanBeNull(Invocation.TargetMethod.ReturnType),
            IObjectCreationOperation or IThrowOperation or IConditionalAccessInstanceOperation => false,
            IBinaryOperation { OperatorMethod: IMethodSymbol Method } => TypeRules.CanBeNull(Method.ReturnType),
            IUnaryOperation { OperatorMethod: IMethodSymbol Method } => TypeRules.CanBeNull(Method.ReturnType),
            IConversionOperation { OperatorMethod: IMethodSymbol Method } => TypeRules.CanBeNull(Method.ReturnType),
            IConversionOperation Conversion => IsNullableExternalValue(Conversion.Operand),
            ICoalesceOperation Coalesce => IsNullableExternalValue(Coalesce.WhenNull),
            IConditionalOperation { WhenFalse: IOperation WhenFalse } Conditional => IsNullableExternalValue(Conditional.WhenTrue) || IsNullableExternalValue(WhenFalse),
            IArrayElementReferenceOperation { ArrayReference.Type: IArrayTypeSymbol Array } => TypeRules.CanBeNull(Array.ElementType),
            IDefaultValueOperation => true,
            _ => operation.Type is null || TypeRules.CanBeNull(operation.Type),
        };

    // x ?? y on mpq_t or mpz_t: (if <<x>>.HasValue? then <<x>>.Value else <<y>>), or <<x>> if x cannot be null.
    private bool TryWriteExternalValueCoalesce(DafnyWriter writer, ICoalesceOperation coalesce, ITypeSymbol leftType, Counterpart counterpart)
    {
        if (!TypeRules.IsExternalValueType(leftType))
            return false;

        if (IsNullableExternalValue(coalesce.Value))
            WriteNullableCoalesce(writer, coalesce, counterpart);
        else
            valueWriter.WriteValue(writer, coalesce.Value);

        return true;
    }

    // (assert <<x>><<test>>; <<value>>), for x ?? throw e in a function, where e is an argument exception.
    private static void WriteAssertedValue(DafnyWriter writer, DafnyWriter tested, string test, DafnyWriter value, Counterpart counterpart)
    {
        writer.WriteText("(assert ", counterpart);
        writer.Append(tested);
        writer.WriteText($"{test}; ", counterpart);
        writer.Append(value);
        writer.Write(")", counterpart);
    }

    // (if <<x>>.HasValue? then <<x>>.Value else <<y>>), or <<x>> rather than <<x>>.Value if the result is nullable, hoisted if y contains a hoisted part.
    private void WriteNullableCoalesce(DafnyWriter writer, ICoalesceOperation coalesce, Counterpart counterpart)
    {
        bool IsNullableResult = TypeRules.IsNullableValueType(coalesce.Type) || (TypeRules.IsExternalValueType(coalesce.Type) && IsNullableExternalValue(coalesce.WhenNull));
        DafnyWriter Left = new();

        valueWriter.WriteValue(Left, coalesce.Value);

        DafnyWriter Taken = new();
        Taken.Append(Left);

        if (!IsNullableResult)
            Taken.WriteText(".Value", counterpart);

        if (state.IsInFunction && GuardRules.IsArgumentThrow(coalesce.WhenNull))
        {
            WriteAssertedValue(writer, Left, ".HasValue?", Taken, HoistedBlockWriter.GetThrowCounterpart(coalesce.WhenNull));
            return;
        }

        if (hoister.IsHoistedOperand(coalesce.WhenNull))
        {
            BodyContext Context = hoister.GetCurrentBody(coalesce);
            DafnyWriter Main = Context.Writer;
            ITypeSymbol Type = coalesce.Type ?? throw new InvalidOperationException($"The expression {coalesce.Syntax} has no type.");
            string Temporary = Context.CreateTemporary();

            BodyText.WriteTemporary(Context, Temporary, p => types.WriteType(p, Type, counterpart, coalesce.Syntax.GetLocation()), value: null, counterpart);
            Main.WriteText("if ", counterpart);
            Main.Append(Left);
            Main.WriteText(".HasValue?", counterpart);
            Main.WriteLine();
            BodyText.WriteInBlock(Context, counterpart, () =>
            {
                Main.WriteText($"{Temporary} := ", counterpart);
                Main.Append(Taken);
                Main.Write(";", counterpart);
                Main.WriteLine();
            });
            Main.Write("else", counterpart);
            Main.WriteLine();
            blocks.WriteHoistedAssignmentBlock(Main, Temporary, coalesce.WhenNull, counterpart);
            writer.Write(Temporary, counterpart);
            return;
        }

        writer.WriteText("(if ", counterpart);
        writer.Append(Left);
        writer.WriteText(".HasValue? then ", counterpart);
        writer.Append(Taken);
        writer.WriteText(" else ", counterpart);
        valueWriter.WriteValue(writer, coalesce.WhenNull);
        writer.Write(")", counterpart);
    }
}
