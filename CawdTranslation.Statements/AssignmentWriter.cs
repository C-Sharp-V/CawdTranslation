namespace CSharpV.Cawd.Translation.Statements;

using System;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Expressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates the expression statements: assignments, increments and calls (see the Expression Statement section of the specification).
/// </summary>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="conditions">The conditions of contracts.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="types">Writes the types.</param>
/// <param name="hoister">Hoists the parts of expressions.</param>
/// <param name="conversions">Writes conversions.</param>
/// <param name="equalities">Writes the comparisons of values.</param>
/// <param name="tuples">Translates tuples.</param>
/// <param name="guards">Translates argument guards.</param>
/// <param name="operators">Translates operators and casts.</param>
/// <param name="fields">Translates the accesses to fields.</param>
/// <param name="contracts">Translates contracts to clauses.</param>
/// <param name="targets">Translates the targets of assignments, with the reads and the stores of their values.</param>
/// <param name="conditionalAccesses">Translates the null-conditional operators.</param>
/// <param name="state">The state of the translation of a body.</param>
internal sealed class AssignmentWriter(SourceCompilations sources, ContractConditions conditions, MethodAnalysis analysis, TypeWriter types, ValueHoister hoister, ConversionWriter conversions, EqualityWriter equalities, TupleWriter tuples, GuardWriter guards, OperatorWriter operators, FieldWriter fields, ContractWriter contracts, TargetWriter targets, ConditionalAccessWriter conditionalAccesses, TranslationState state)
{
    /// <summary>
    /// Writes an expression statement.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="operation">The expression.</param>
    /// <param name="semicolon">The counterpart of the semicolon.</param>
    /// <exception cref="UnsupportedException">The expression is not supported as a statement.</exception>
    public void WriteExpressionStatement(BodyContext context, IOperation operation, Counterpart semicolon)
    {
        DafnyWriter Writer = context.Writer;

        switch (operation)
        {
            // In the static constructor, a readonly static field, or the backing field of a get-only static auto-property, is a const field: its value is only evaluated.
            case ISimpleAssignmentOperation Discard when Discard.Target is IDiscardOperation || (context.Method.MethodKind == MethodKind.StaticConstructor && IsConstStaticTarget(Discard.Target)):
                DafnyWriter Value = hoister.TranslateValue(context, Discard.Value, isDirect: true);

                Writer.WriteText("var _ := ", Counterpart.Of(Discard.Syntax));
                Writer.Append(Value);
                BodyText.EndStatement(Writer, semicolon);
                break;
            case ISimpleAssignmentOperation Assignment:
                WriteAssignment(context, Assignment, semicolon);
                break;
            case ICompoundAssignmentOperation Compound:
                WriteCompoundAssignment(context, Compound, semicolon);
                break;
            case IIncrementOrDecrementOperation Increment:
                WriteIncrement(context, Increment, semicolon);
                break;
            case IDeconstructionAssignmentOperation Deconstruction:
                tuples.WriteDeconstruction(context, Deconstruction);
                break;
            case IInvocationOperation Invocation when MemberRules.IsExternalValueDispose(Invocation):
                WriteExternalValueDispose(context, Invocation, semicolon);
                break;
            case IInvocationOperation Invocation when MemberRules.IsDebugAssert(Invocation.TargetMethod):
                WriteAssertion(context, Invocation);
                BodyText.EndStatement(Writer, semicolon);
                break;
            case IInvocationOperation Invocation when LoopInvariantRules.IsLoopMethod(Invocation.TargetMethod):
                throw CreateMisplacedException(Invocation);
            case IInvocationOperation Invocation when GuardRules.IsArgumentGuard(Invocation.TargetMethod):
                if (guards.WriteArgumentGuard(context, Invocation))
                    BodyText.EndStatement(Writer, semicolon);

                break;
            case IConditionalAccessOperation { WhenNotNull: IAssignmentOperation } Assigned:
                throw UnsupportedException.Create(UnsupportedCode.NullConditional, $"The null-conditional operator in {Assigned.Syntax} is the target of an assignment.", Assigned.Syntax.GetLocation());
            case IConditionalAccessOperation ConditionalAccess:
                conditionalAccesses.WriteConditionalStatement(context, ConditionalAccess, () => WriteExpressionStatement(context, ConditionalAccess.WhenNotNull, semicolon));
                break;
            case IInvocationOperation or IObjectCreationOperation:
                WriteCallStatement(context, operation, semicolon);
                break;
            case ICoalesceAssignmentOperation:
                throw UnsupportedException.Create(UnsupportedCode.NullCoalescingAssignment, $"The operator ??= in {operation.Syntax} is not supported.", operation.Syntax.GetLocation());
            case IAwaitOperation:
                WriteCallStatement(context, operation, semicolon);
                break;
            default:
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedExpression, $"The expression statement {operation.Syntax} is not supported.", operation.Syntax.GetLocation());
        }
    }

    private static bool IsConstStaticTarget(IOperation target)
        => target is IFieldReferenceOperation { Field: { IsStatic: true, IsReadOnly: true } } or IPropertyReferenceOperation { Property: { IsStatic: true, SetMethod: null } };

    // <<target>> := <<value>>;, or the call of the set accessor of a property.
    private void WriteAssignment(BodyContext context, ISimpleAssignmentOperation assignment, Counterpart semicolon)
    {
        DafnyWriter? Variable = targets.TranslateTarget(context, assignment.Target, out DafnyWriter Prefix, out IPropertySymbol? Property);

        // In a constructor of a structure, the assignment of an auto-property bypasses its accessor: the value is then not direct, since the asserts of the
        // preconditions of the accessor use it.
        ISymbol? Bypassed = assignment.Target is IPropertyReferenceOperation Local && fields.IsStructureLocal(Local) ? Local.Property.OriginalDefinition : null;
        bool HasAsserts = Bypassed is not null && conditions.GetBypassedPreconditions(Bypassed).Count > 0;
        DafnyWriter Value = hoister.TranslateValue(context, assignment.Value, isDirect: targets.IsDirectTarget(Variable) && !HasAsserts);

        if (Bypassed is not null)
            contracts.WriteBypassedAsserts(context.Writer, Bypassed, Value);

        targets.WriteStore(context, Variable, Prefix, Property, Value, OperatorRules.GetOperatorCounterpart(assignment), semicolon);
    }

    // <<target>> := <<target>> <<operator>> (<<value>>);, with the conversions of the target before and after the operation.
    private void WriteCompoundAssignment(BodyContext context, ICompoundAssignmentOperation compound, Counterpart semicolon)
    {
        Counterpart OperatorCounterpart = OperatorRules.GetOperatorCounterpart(compound);
        Location CompoundLocation = compound.Syntax.GetLocation();

        if (compound.Value.Type is not ITypeSymbol OperandType || compound.Target.Type is not ITypeSymbol TargetType)
            throw new InvalidOperationException($"The compound assignment {compound.Syntax} has no type.");

        if (compound.OperatorMethod is IMethodSymbol ExternalMethod && MemberRules.IsExternalValueMember(ExternalMethod))
        {
            WriteExternalValueAssignment(context, compound, ExternalMethod, compound.Value, semicolon);
            return;
        }

        ITypeSymbol OperatorType = IsShift(compound) ? GetShiftOperatorType(compound, TargetType) : OperandType;

        CheckCompoundOperator(compound, TargetType, OperandType, OperatorType);

        DafnyWriter? Variable = targets.TranslateTarget(context, compound.Target, out DafnyWriter Prefix, out IPropertySymbol? Property);
        DafnyWriter Read = targets.ReadTarget(context, Variable, Prefix, Property, Counterpart.Of(compound.Target.Syntax), CompoundLocation);
        DafnyWriter Value = hoister.TranslateValue(context, compound.Value);
        DafnyWriter NewValue = new();

        WriteCompoundValue(NewValue, compound, TargetType, OperatorType, Read, Value);
        targets.WriteStore(context, Variable, Prefix, Property, NewValue, OperatorCounterpart, semicolon);
    }

    private static void CheckCompoundOperator(ICompoundAssignmentOperation compound, ITypeSymbol targetType, ITypeSymbol operandType, ITypeSymbol operatorType)
    {
        if (IsStringCompound(compound, targetType))
            return;

        Location CompoundLocation = compound.Syntax.GetLocation();

        if (compound.OperatorMethod is not null || !IsCompoundSupported(compound, targetType, operandType, operatorType))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedOperator, $"The operator of the compound assignment {compound.Syntax} is not supported.", CompoundLocation);

        bool IsBitwise = OperatorRules.GetBitwiseFunction(compound.OperatorKind) is not null;

        if (targetType.TypeKind == TypeKind.Enum)
            CheckEnumCompound(compound, targetType, IsBitwise);
        else if (!IsBitwise && !TypeRules.IsFloatType(targetType) && !TypeRules.IsDecimalType(targetType))
            OperatorRules.CheckDivision(compound.OperatorKind, operatorType, CompoundLocation);
    }

    private static void CheckEnumCompound(ICompoundAssignmentOperation compound, ITypeSymbol targetType, bool isBitwise)
    {
        if (isBitwise && !TypeRules.IsFlagsEnum(targetType))
            throw UnsupportedException.Create(UnsupportedCode.BitwiseOperator, $"The operator of {compound.Syntax} is applied to the enum {targetType.ToDisplayString()}, which doesn't have the Flags attribute.", compound.Syntax.GetLocation());
    }

    private static bool IsCompoundSupported(ICompoundAssignmentOperation compound, ITypeSymbol targetType, ITypeSymbol operandType, ITypeSymbol operatorType)
        => (TypeRules.IsFloatType(targetType) && TypeRules.IsFloatType(operandType)) ||
           (TypeRules.IsDecimalType(targetType) && TypeRules.IsDecimalType(operandType)) ||
           (targetType.TypeKind == TypeKind.Enum ? IsEnumCompoundSupported(compound) : IsIntegerCompoundSupported(compound, operatorType));

    private static bool IsShift(ICompoundAssignmentOperation compound)
        => compound.OperatorKind is BinaryOperatorKind.LeftShift or BinaryOperatorKind.RightShift or BinaryOperatorKind.UnsignedRightShift;

    private static bool IsStringCompound(ICompoundAssignmentOperation compound, ITypeSymbol targetType)
        => targetType.SpecialType == SpecialType.System_String && compound.OperatorKind == BinaryOperatorKind.Add;

    private static bool IsEnumCompoundSupported(ICompoundAssignmentOperation compound)
        => compound.OperatorKind is BinaryOperatorKind.Add or BinaryOperatorKind.Subtract || (OperatorRules.GetBitwiseFunction(compound.OperatorKind) is not null && !IsShift(compound));

    private static bool IsIntegerCompoundSupported(ICompoundAssignmentOperation compound, ITypeSymbol operatorType)
        => TypeRules.IsIntegerType(operatorType) && (OperatorRules.GetBitwiseFunction(compound.OperatorKind) is not null || OperatorRules.ArithmeticOperatorTable.ContainsKey(compound.OperatorKind));

    // The value of a compound assignment whose operator is supported.
    private void WriteCompoundValue(DafnyWriter writer, ICompoundAssignmentOperation compound, ITypeSymbol targetType, ITypeSymbol operatorType, DafnyWriter read, DafnyWriter value)
    {
        Counterpart OperatorCounterpart = OperatorRules.GetOperatorCounterpart(compound);
        Location CompoundLocation = compound.Syntax.GetLocation();
        string? Function = OperatorRules.GetBitwiseFunction(compound.OperatorKind);

        if (IsStringCompound(compound, targetType))
            equalities.WriteStringFunction(writer, (INamedTypeSymbol)targetType, MethodAnalysis.ConcatName, p => p.Append(read), p => p.Append(value), OperatorCounterpart, CompoundLocation, compound.Syntax.ToString());
        else if (TypeRules.IsFloatType(targetType) || TypeRules.IsDecimalType(targetType))
            ValueText.WriteFloatCompound(writer, compound.OperatorKind, targetType, compound, read, p => p.Append(value));
        else if (targetType.TypeKind == TypeKind.Enum)
            WriteEnumCompound(writer, compound, targetType, Function, read, value, OperatorCounterpart);
        else
            WriteIntegerCompound(writer, targetType, operatorType, Function, Function is null ? OperatorRules.ArithmeticOperatorTable[compound.OperatorKind] : null, read, value, OperatorCounterpart, CompoundLocation);
    }

    private static UnsupportedException CreateMisplacedException(IInvocationOperation invocation)
    {
        string Subject = LoopInvariantRules.IsInvariantMethod(invocation.TargetMethod) ? "loop invariant" : "call";
        string Problem = LoopInvariantRules.IsInLoop(invocation.Syntax)
            ? "is not among the first statements of the body of a while, for or foreach statement, or the last statements of the body of a do statement"
            : "is not in a loop";

        return UnsupportedException.Create(UnsupportedCode.MisplacedLoopInvariant, $"The {Subject} {invocation.Syntax} {Problem}.", invocation.Syntax.GetLocation());
    }

    // <<target>> := <<target>> + 1; or <<target>> := <<target>> - 1;, for an integer type, char or an enum.
    private void WriteIncrement(BodyContext context, IIncrementOrDecrementOperation increment, Counterpart semicolon)
    {
        Counterpart OperatorCounterpart = OperatorRules.GetOperatorCounterpart(increment);
        ITypeSymbol? Type = increment.Target.Type;

        if (increment.OperatorMethod is IMethodSymbol ExternalMethod && MemberRules.IsExternalValueMember(ExternalMethod))
        {
            WriteExternalValueAssignment(context, increment, ExternalMethod, value: null, semicolon);
            return;
        }

        if (increment.OperatorMethod is not null || Type is null || !(TypeRules.IsCastType(Type) || TypeRules.IsFloatType(Type) || TypeRules.IsDecimalType(Type)))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedOperator, $"The operator of {increment.Syntax} is not supported.", increment.Syntax.GetLocation());

        DafnyWriter? Variable = targets.TranslateTarget(context, increment.Target, out DafnyWriter Prefix, out IPropertySymbol? Property);
        DafnyWriter Read = targets.ReadTarget(context, Variable, Prefix, Property, Counterpart.Of(increment.Target.Syntax), increment.Syntax.GetLocation());
        DafnyWriter NewValue = new();

        WriteIncrementedValue(NewValue, increment, Type, Read, OperatorCounterpart);
        targets.WriteStore(context, Variable, Prefix, Property, NewValue, OperatorCounterpart, semicolon);
    }

    // <<read>> + 1 or <<read>> - 1. x++ on a float, a double or a decimal is x + 1, computed by the function of the model.
    private static void WriteIncrementedValue(DafnyWriter writer, IIncrementOrDecrementOperation increment, ITypeSymbol type, DafnyWriter read, Counterpart operatorCounterpart)
    {
        bool IsIncrement = increment.Kind == OperationKind.Increment;

        if (TypeRules.IsFloatType(type) || TypeRules.IsDecimalType(type))
        {
            string One = TypeRules.IsDecimalType(type) ? ValueText.FormatDecimal(1) : ValueText.FormatFloat(1, TypeRules.GetFloatSize(type));

            ValueText.WriteFloatCompound(writer, IsIncrement ? BinaryOperatorKind.Add : BinaryOperatorKind.Subtract, type, increment, read, p => p.WriteText(One, operatorCounterpart));
        }
        else
        {
            writer.Append(read);
            writer.WriteText(IsIncrement ? " + 1" : " - 1", operatorCounterpart);
        }
    }

    // Only a receiver that contains a hoisted part, such as a call that can have an effect, is evaluated.
    private void WriteExternalValueDispose(BodyContext context, IInvocationOperation invocation, Counterpart semicolon)
    {
        if (invocation.Instance is not IOperation Instance || !analysis.NeedsHoisting(Instance))
            return;

        DafnyWriter Value = hoister.TranslateValue(context, Instance, isDirect: true);

        context.Writer.WriteText("var _ := ", Counterpart.Of(invocation.Syntax));
        context.Writer.Append(Value);
        BodyText.EndStatement(context.Writer, semicolon);
    }

    // assert <<condition>>, where the other arguments are not evaluated, and nothing can be hoisted from the condition.
    private void WriteAssertion(BodyContext context, IInvocationOperation invocation)
    {
        IOperation Condition = invocation.Arguments.First(p => p.Parameter?.Ordinal == 0).Value;
        DafnyWriter Value;

        state.InPlaceCondition = Condition.Syntax;

        try
        {
            if (analysis.NeedsHoisting(Condition))
                throw UnsupportedException.Create(UnsupportedCode.AssertionNeedsHoisting, $"The condition {Condition.Syntax} of an assertion contains a call, a creation, a pattern variable or a throw expression.", Condition.Syntax.GetLocation());

            Value = hoister.TranslateValue(context, Condition);
        }
        finally
        {
            state.InPlaceCondition = null;
        }

        context.Writer.WriteText("assert ", Counterpart.Of(invocation.Syntax));
        context.Writer.Append(Value);
    }

    // <<call>>; for a method that returns void, and var _ := <<call>>; otherwise. A call of a method that can throw and returns void gives only its hoisted statements.
    private void WriteCallStatement(BodyContext context, IOperation operation, Counterpart semicolon)
    {
        DafnyWriter Value = hoister.TranslateValue(context, operation, isDirect: true);

        if (Value.IsEmpty)
            return;

        if (operation.Type?.SpecialType != SpecialType.System_Void)
            context.Writer.WriteText("var _ := ", Counterpart.Of(operation.Syntax));

        context.Writer.Append(Value);
        BodyText.EndStatement(context.Writer, semicolon);
    }

    // <<target>> := <<#type>>.<<#operator>>(<<target>>, <<value>>);, for a compound assignment or an increment with an operator of mpq_t or mpz_t, with the
    // target read as a value, and the result converted back to the form of the target.
    private void WriteExternalValueAssignment(BodyContext context, IOperation operation, IMethodSymbol method, IOperation? value, Counterpart semicolon)
    {
        IOperation Target = operation is ICompoundAssignmentOperation Compound ? Compound.Target : ((IIncrementOrDecrementOperation)operation).Target;
        Counterpart OperatorCounterpart = OperatorRules.GetOperatorCounterpart(operation);
        DafnyWriter? Variable = targets.TranslateTarget(context, Target, out DafnyWriter Prefix, out IPropertySymbol? Property);
        DafnyWriter Read = targets.ReadTarget(context, Variable, Prefix, Property, Counterpart.Of(Target.Syntax), operation.Syntax.GetLocation());
        DafnyWriter? Value = value is null ? null : hoister.TranslateValue(context, value);
        bool IsNullableTarget = TypeRules.CanBeNull(Property?.Type ?? OperationRules.GetDeclaredType(Target));
        bool IsWrapped = IsNullableTarget && !TypeRules.CanBeNull(method.ReturnType);
        DafnyWriter NewValue = new();

        void Operand(DafnyWriter p)
        {
            p.Append(Read);

            if (IsNullableTarget && !TypeRules.CanBeNull(method.Parameters[0].Type))
                p.WriteText(".Value", OperatorCounterpart);
        }

        Action<DafnyWriter>[] OperandList = Value is null ? [Operand] : [Operand, p => p.Append(Value)];

        if (IsWrapped)
            NewValue.WriteText("HasValue(", OperatorCounterpart);

        operators.WriteOperatorFunction(NewValue, operation, method, OperandList, OperatorCounterpart);

        if (IsWrapped)
            NewValue.Write(")", OperatorCounterpart);

        targets.WriteStore(context, Variable, Prefix, Property, NewValue, OperatorCounterpart, semicolon);
    }

    // C# converts the target of a shift of a type smaller than int to int.
    private ITypeSymbol GetShiftOperatorType(ICompoundAssignmentOperation compound, ITypeSymbol targetType)
        => targetType.SpecialType is SpecialType.System_SByte or SpecialType.System_Byte or SpecialType.System_Int16 or SpecialType.System_UInt16 or SpecialType.System_Char
            ? sources.GetSemanticModel(compound.Syntax.SyntaxTree).Compilation.GetSpecialType(SpecialType.System_Int32)
            : targetType;

    // (<<target>> + (<<value>> as <<#enum>>)) for an enum, or the bitwise function of an enum with the Flags attribute.
    private void WriteEnumCompound(DafnyWriter writer, ICompoundAssignmentOperation compound, ITypeSymbol enumType, string? function, DafnyWriter read, DafnyWriter value, Counterpart counterpart)
    {
        if (function is not null)
        {
            operators.WriteEnumBitwise(writer, function, enumType, p => p.Append(read), p => p.Append(value), counterpart);
            return;
        }

        writer.Write("(", counterpart);
        writer.Append(read);
        writer.WriteText(compound.OperatorKind == BinaryOperatorKind.Add ? " + " : " - ", counterpart);

        if (compound.Value.Type?.TypeKind == TypeKind.Enum || compound.Value.ConstantValue.HasValue)
        {
            writer.Append(value);
        }
        else
        {
            writer.Write("(", counterpart);
            writer.Append(value);
            writer.WriteText(" as ", counterpart);
            types.WriteType(writer, enumType, counterpart, Location.None);
            writer.Write(")", counterpart);
        }

        writer.Write(")", counterpart);
    }

    // <<target>> <<operator>> (<<value>>), or <<function>>_<<t>>(<<target>>, <<value>>), with the conversions of the target before and after the operation.
    private void WriteIntegerCompound(DafnyWriter writer, ITypeSymbol targetType, ITypeSymbol operatorType, string? function, string? dafnyOperator, DafnyWriter read, DafnyWriter value, Counterpart counterpart, Location location)
    {
        bool HasOutConversion = !types.HasSameDafnyType(targetType, operatorType);

        if (HasOutConversion)
            writer.Write("(", counterpart);

        if (function is not null)
        {
            writer.WriteText($"{function}_{types.GetNumericName(operatorType)}(", counterpart);
            conversions.WriteNumericConversion(writer, p => p.Append(read), targetType, operatorType, counterpart);
            writer.WriteText(", ", counterpart);
            writer.Append(value);
            writer.Write(")", counterpart);
        }
        else
        {
            if (HasOutConversion)
                writer.Write("(", counterpart);

            conversions.WriteNumericConversion(writer, p => p.Append(read), targetType, operatorType, counterpart);
            writer.WriteText($" {dafnyOperator} ", counterpart);
            writer.Write("(", counterpart);
            writer.Append(value);
            writer.Write(")", counterpart);

            if (HasOutConversion)
                writer.Write(")", counterpart);
        }

        if (HasOutConversion)
        {
            writer.WriteText(" as ", counterpart);
            types.WriteType(writer, targetType, counterpart, location);
            writer.Write(")", counterpart);
        }
    }
}
