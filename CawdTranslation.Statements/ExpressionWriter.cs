namespace CSharpV.Cawd.Translation.Statements;

using System;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Cawd.Translation.Expressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates the values of expressions, each kind of operation with its own writer (see the Expressions section of the specification).
/// </summary>
/// <param name="names">The names of the translation.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="invariants">The invariants of the types.</param>
/// <param name="boxed">The boxed local variables.</param>
/// <param name="hoister">Hoists the parts of expressions.</param>
/// <param name="defaults">The default values of types.</param>
/// <param name="conversions">Writes conversions.</param>
/// <param name="equalities">Writes the comparisons of values.</param>
/// <param name="recovery">Collects the unsupported features.</param>
/// <param name="state">The state of the translation of a body.</param>
/// <param name="floatingPoint">Translates floating-point operators.</param>
/// <param name="decimals">Writes the operators and the conversions of <see langword="decimal"/>.</param>
/// <param name="tuples">Translates tuples.</param>
/// <param name="patterns">Translates patterns.</param>
/// <param name="tasks">Translates asynchronous code.</param>
/// <param name="typeOfs">Translates typeof expressions.</param>
/// <param name="blocks">Writes the statements of hoisted operators.</param>
/// <param name="operators">Translates operators and casts.</param>
/// <param name="nullables">Translates nullable values.</param>
/// <param name="switchExpressions">Translates switch expressions.</param>
/// <param name="arrays">Translates arrays, indices and ranges.</param>
/// <param name="spans">Translates spans.</param>
/// <param name="interpolatedStrings">Translates interpolated strings.</param>
/// <param name="fields">Translates the accesses to fields.</param>
/// <param name="contracts">Translates contracts to clauses.</param>
/// <param name="methodCalls">Translates the calls of methods.</param>
/// <param name="collections">Translates the creations of collections.</param>
/// <param name="invocations">Translates invocations and creations.</param>
/// <param name="withExpressions">Translates with expressions.</param>
/// <param name="conditionalAccesses">Translates null-conditional operators.</param>
/// <param name="lambdas">Translates the lambdas and the method groups converted to <c>Func</c> types.</param>
/// <param name="timeLimits">Translates the loops with a time limit.</param>
/// <param name="proofs">Translates the contract helpers.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed class ExpressionWriter(DafnyNames names, MethodAnalysis analysis, InvariantConditions invariants, BoxedVariables boxed, ValueHoister hoister, DefaultValues defaults, ConversionWriter conversions, EqualityWriter equalities, ErrorRecovery recovery, TranslationState state, FloatingPointWriter floatingPoint, DecimalWriter decimals, TupleWriter tuples, PatternWriter patterns, TaskWriter tasks, TypeOfWriter typeOfs, HoistedBlockWriter blocks, OperatorWriter operators, NullableWriter nullables, SwitchExpressionWriter switchExpressions, ArrayWriter arrays, SpanWriter spans, InterpolatedStringWriter interpolatedStrings, FieldWriter fields, ContractWriter contracts, MethodCallWriter methodCalls, CollectionWriter collections, InvocationWriter invocations, WithWriter withExpressions, ConditionalAccessWriter conditionalAccesses, LambdaWriter lambdas, TimeLimitWriter timeLimits, ProofWriter proofs, IValueWriter valueWriter)
{
    /// <summary>
    /// Writes the value of an expression, in the form expected where it is used.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="operation">The expression.</param>
    /// <exception cref="UnsupportedException">The expression is not supported.</exception>
    public void WriteExpressionValue(DafnyWriter writer, IOperation operation)
    {
        CheckImplicitAnnotationConversion(operation);
        timeLimits.WriteCheckedValue(writer, operation, p => WriteValueInForm(p, operation));
    }

    private void WriteValueInForm(DafnyWriter writer, IOperation operation)
    {
        if (!TryWriteExternalValueForm(writer, operation))
            WriteOperationValue(writer, operation);
    }

    // C# has no conversion between mpq_t and mpq_t?, but their Dafny types differ: a value is converted to the form where it is stored, passed or dereferenced,
    // HasValue(<<value>>) where null is allowed, and <<value>>.Value elsewhere, whose precondition Dafny proves, where C# would throw NullReferenceException.
    private bool TryWriteExternalValueForm(DafnyWriter writer, IOperation operation)
    {
        if (!TypeRules.IsExternalValueType(operation.Type) || GetExpectedExternalNullability(operation) is not bool IsNullableExpected || NullableWriter.IsNullableExternalValue(operation) == IsNullableExpected)
            return false;

        Counterpart ValueCounterpart = Counterpart.Of(operation.Syntax);

        if (IsNullableExpected)
        {
            writer.WriteText("HasValue(", ValueCounterpart);
            WriteOperationValue(writer, operation);
            writer.Write(")", ValueCounterpart);
        }
        else
        {
            WriteOperationValue(writer, operation);
            writer.WriteText(".Value", ValueCounterpart);
        }

        return true;
    }

    // The translation of the operation of an expression, in the form given by its type.
    private void WriteOperationValue(DafnyWriter writer, IOperation operation)
    {
        Counterpart ValueCounterpart = Counterpart.Of(operation.Syntax);

        if (OperationRules.IsNullLiteral(operation) && TypeRules.IsNullableValueType(operation.Type))
        {
            defaults.WriteDefaultValue(writer, operation.Type, operation);
            return;
        }

        if (operation.ConstantValue.HasValue)
        {
            writer.WriteText(operation.ConstantValue.Value is null && TypeRules.IsExternalValueType(operation.Type) ? "NoValue" : ValueText.FormatConstant(operation.ConstantValue.Value), ValueCounterpart);
            return;
        }

        if (!proofs.TryWriteHelper(writer, operation) && !TryWriteReference(writer, operation) && !TryWriteOperator(writer, operation) && !TryWriteCreatedValue(writer, operation))
            WriteOtherOperation(writer, operation);
    }

    // The operations that read a variable, a member or an element.
    private bool TryWriteReference(DafnyWriter writer, IOperation operation)
    {
        switch (operation)
        {
            case ILocalReferenceOperation Local:
                WriteLocal(writer, Local);
                break;
            case IParameterReferenceOperation Parameter:
                WriteParameter(writer, Parameter);
                break;
            case IInstanceReferenceOperation This:
                WriteThis(writer, This);
                break;
            case IFieldReferenceOperation Field:
                fields.WriteFieldAccess(writer, Field);
                break;
            case IPropertyReferenceOperation Position when LoopInvariantRules.IsPositionProperty(Position.Property):
                WriteLoopPosition(writer, Position);
                break;
            case IPropertyReferenceOperation Property:
                methodCalls.WritePropertyRead(writer, Property);
                break;
            case IArrayElementReferenceOperation Element:
                WriteElementRead(writer, Element);
                break;
            case IImplicitIndexerReferenceOperation Indexer:
                hoister.WriteRead(writer, Indexer, p => arrays.WriteImplicitIndexer(p, Indexer));
                break;
            case IConditionalAccessInstanceOperation ConditionalInstance:
                conditionalAccesses.WriteConditionalReceiver(writer, ConditionalInstance);
                break;
            default:
                return false;
        }

        return true;
    }

    // The operators, the patterns and the conversions.
    private bool TryWriteOperator(DafnyWriter writer, IOperation operation)
    {
        if (analysis.IsSequenceNullTest(operation, out bool Result))
        {
            writer.WriteText(Result ? "true" : "false", Counterpart.Of(operation.Syntax));
            return true;
        }

        switch (operation)
        {
            case IUnaryOperation { OperatorKind: UnaryOperatorKind.Hat } or IRangeOperation:
                throw UnsupportedException.Create(UnsupportedCode.RangeOrIndexFromEnd, $"The index or the range {operation.Syntax} is a value of type System.Index or System.Range.", operation.Syntax.GetLocation());
            case IUnaryOperation Unary:
                WriteUnaryValue(writer, Unary);
                break;
            case IBinaryOperation Binary:
                WriteBinary(writer, Binary);
                break;
            case ICoalesceOperation Coalesce:
                nullables.WriteCoalesce(writer, Coalesce);
                break;
            case ITupleBinaryOperation TupleBinary:
                tuples.WriteTupleBinary(writer, TupleBinary);
                break;
            case IIsTypeOperation IsType:
                patterns.WriteIsType(writer, IsType);
                break;
            case IIsPatternOperation IsPattern:
                patterns.WriteIsPattern(writer, IsPattern);
                break;
            case IConversionOperation Conversion:
                WriteConversionValue(writer, Conversion);
                break;
            default:
                return false;
        }

        return true;
    }

    private void WriteUnaryValue(DafnyWriter writer, IUnaryOperation unary)
    {
        if (OperatorRules.IsOld(unary.OperatorKind))
            contracts.WriteOldValue(writer, unary);
        else
            WriteUnary(writer, unary);
    }

    private void WriteConversionValue(DafnyWriter writer, IConversionOperation conversion)
    {
        if (conversion.IsTryCast)
            operators.WriteAs(writer, conversion);
        else if (OperationRules.IsConvertedDefaultValue(conversion))
            defaults.WriteDefaultValue(writer, conversion.Type, conversion);
        else
            WriteConversion(writer, conversion);
    }

    // The operations that create a value.
    private bool TryWriteCreatedValue(DafnyWriter writer, IOperation operation)
    {
        switch (operation)
        {
            case IObjectCreationOperation Creation:
                invocations.WriteCreation(writer, Creation);
                break;
            case IDefaultValueOperation Default:
                defaults.WriteDefaultValue(writer, Default.Type, Default);
                break;
            case IDelegateCreationOperation Creation:
                lambdas.WriteDelegateCreation(writer, Creation);
                break;
            case IArrayCreationOperation ArrayCreation:
                arrays.WriteArrayCreation(writer, ArrayCreation);
                break;
            case ICollectionExpressionOperation Collection:
                collections.WriteCollectionExpression(writer, Collection);
                break;
            case ITupleOperation Tuple:
                tuples.WriteTupleLiteral(writer, Tuple);
                break;
            case IInterpolatedStringOperation Interpolated:
                interpolatedStrings.WriteInterpolatedString(writer, Interpolated);
                break;
            case IWithOperation With:
                withExpressions.WriteWith(writer, With);
                break;
            case ITypeOfOperation TypeOf:
                typeOfs.WriteTypeOf(writer, TypeOf);
                break;
            default:
                return false;
        }

        return true;
    }

    private void WriteOtherOperation(DafnyWriter writer, IOperation operation)
    {
        switch (operation)
        {
            case IConditionalOperation Conditional:
                WriteConditional(writer, Conditional);
                break;
            case IInvocationOperation Invocation:
                invocations.WriteInvocation(writer, Invocation);
                break;
            case IConditionalAccessOperation ConditionalAccess:
                conditionalAccesses.WriteConditionalAccess(writer, ConditionalAccess);
                break;
            case ISwitchExpressionOperation SwitchExpression:
                switchExpressions.WriteSwitchExpression(writer, SwitchExpression);
                break;
            case ICoalesceAssignmentOperation:
                throw UnsupportedException.Create(UnsupportedCode.NullCoalescingAssignment, $"The operator ??= in {operation.Syntax} is not supported.", operation.Syntax.GetLocation());
            case IAssignmentOperation or IIncrementOrDecrementOperation:
                throw UnsupportedException.Create(UnsupportedCode.AssignmentAsValue, $"The assignment {operation.Syntax} is used as a value.", operation.Syntax.GetLocation());
            case IAwaitOperation Await:
                tasks.WriteAwait(writer, Await);
                break;
            case IOperation StackAlloc when OperationRules.IsStackAlloc(StackAlloc):
                spans.WriteStackAlloc(writer, StackAlloc);
                break;
            default:
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedExpression, $"The expression {operation.Syntax} is not supported.", operation.Syntax.GetLocation());
        }
    }

    private void WriteLocal(DafnyWriter writer, ILocalReferenceOperation local)
    {
        Counterpart LocalCounterpart = Counterpart.Of(local.Syntax);

        if (state.LocalSubstitutionTable.TryGetValue(local.Local, out string? Substitute))
            writer.WriteText(Substitute, LocalCounterpart);
        else if (TypeRules.IsTaskType(local.Local.Type))
            throw TaskRules.CreateNotTaskExpression(local);
        else if (boxed.IsBoxed(local.Local))
            hoister.WriteRead(writer, local, p => fields.WriteBoxedVariable(p, local));
        else
            writer.Write(names.GetLocalName(local.Local), LocalCounterpart);
    }

    private void WriteParameter(DafnyWriter writer, IParameterReferenceOperation parameter)
    {
        // A sequence parameter is written as a source by TryWriteSequence, and has no other use.
        if (analysis.IsSequenceParameter(parameter.Parameter))
            throw SequenceWriter.CreateSequenceParameterUse(parameter);

        if (state.ParameterSubstitutionTable.TryGetValue(parameter.Parameter, out DafnyWriter? Substitute))
            writer.Append(Substitute);
        else if (DeclarationRules.IsCapturedParameterUse(parameter))
            fields.WriteCapturedParameterRead(writer, parameter);
        else
            writer.Write(names.GetParameterName(parameter.Parameter), Counterpart.Of(parameter.Syntax));
    }

    private void WriteThis(DafnyWriter writer, IInstanceReferenceOperation instance)
    {
        Counterpart ThisCounterpart = Counterpart.Of(instance.Syntax);

        // In a type with invariants, this has the type of the trait or the datatype, which is converted to the subset type.
        if ((state.ThisReplacement ?? state.CurrentBody?.StructureValue) is string Replacement)
            writer.WriteText(Replacement, ThisCounterpart);
        else if (instance.Type is INamedTypeSymbol ThisType && invariants.HasInvariants(ThisType))
            conversions.WriteInvariantConversion(writer, ThisType, ThisCounterpart, p => p.Write("this", ThisCounterpart));
        else
            writer.Write("this", ThisCounterpart);
    }

    private void WriteLoopPosition(DafnyWriter writer, IPropertyReferenceOperation position)
    {
        if (!state.LoopPositionTable.TryGetValue(position.Syntax, out string? PositionText))
            throw UnsupportedException.Create(UnsupportedCode.MisplacedLoopPosition, $"The loop position {position.Syntax} is not in the condition of a loop invariant.", position.Syntax.GetLocation());

        writer.WriteText(PositionText, Counterpart.Of(position.Syntax));
    }

    private void WriteElementRead(DafnyWriter writer, IArrayElementReferenceOperation element)
    {
        if (element.Indices[0] is IRangeOperation)
            arrays.WriteArrayIndexOrRange(writer, element);
        else if (OperationRules.IsIndexFromEnd(element.Indices[0]))
            hoister.WriteRead(writer, element, p => arrays.WriteArrayIndexOrRange(p, element));
        else
            hoister.WriteRead(writer, element, p => arrays.WriteArrayElement(p, element));
    }

    // Whether the place of a value of mpq_t or mpz_t allows null: true for a variable, a parameter, a field, a property or a return value that can be null, false
    // for one that cannot and for the receiver of a member, or null if the place doesn't constrain the form of the value.
    private static bool? GetExpectedExternalNullability(IOperation operation)
        => operation.Parent switch
        {
            IInvocationOperation Invocation when Invocation.Instance == operation => false,
            IPropertyReferenceOperation Property when Property.Instance == operation => false,
            IBinaryOperation { OperatorMethod: IMethodSymbol Method } Binary => TypeRules.CanBeNull(Method.Parameters[Binary.LeftOperand == operation ? 0 : 1].Type),
            IUnaryOperation { OperatorMethod: IMethodSymbol Method } => TypeRules.CanBeNull(Method.Parameters[0].Type),
            IConversionOperation { OperatorMethod: IMethodSymbol Method } => TypeRules.CanBeNull(Method.Parameters[0].Type),
            ICompoundAssignmentOperation { OperatorMethod: IMethodSymbol Method } Compound when Compound.Value == operation => TypeRules.CanBeNull(Method.Parameters[1].Type),
            IConditionalOperation Conditional when Conditional.Condition != operation => NullableWriter.IsNullableExternalValue(Conditional),
            _ => OperationRules.GetTargetType(operation) is ITypeSymbol Target && TypeRules.IsExternalValueType(Target) ? TypeRules.CanBeNull(Target) : null,
        };

    // Roslyn gives no conversion between types that differ only in nullable annotations: the value is compared with the type of where it is stored or passed.
    private void CheckImplicitAnnotationConversion(IOperation operation)
    {
        Location ValueLocation = operation.Syntax.GetLocation();

        if (analysis.IsWidenedArrayArgument(operation, out _))
            return;

        if (operation.Type is ITypeSymbol Source && !TypeRules.IsTaskType(Source) && OperationRules.GetTargetType(operation) is ITypeSymbol Destination && Source.Equals(Destination, SymbolEqualityComparer.Default) && conversions.HasDifferentNestedAnnotations(Source, Destination, ValueLocation))
            throw UnsupportedException.Create(UnsupportedCode.NullableAnnotationConversion, $"The value {operation.Syntax} is converted from {Source.ToDisplayString()} to {Destination.ToDisplayString()}, which differ in the nullable annotations of their type arguments or elements.", ValueLocation);
    }

    // !<<operand>> on bool, -<<operand>> on int, long and nint, and <<operand>> for +.
    private void WriteUnary(DafnyWriter writer, IUnaryOperation unary)
    {
        Counterpart OperatorCounterpart = OperatorRules.GetOperatorCounterpart(unary);

        if (unary.IsLifted)
        {
            nullables.WriteLiftedUnary(writer, unary);
            return;
        }

        if (unary.OperatorMethod is IMethodSymbol UnaryMethod)
        {
            operators.WriteOperatorCall(writer, unary, UnaryMethod, [unary.Operand], OperatorCounterpart);
            return;
        }

        if (floatingPoint.TryWriteFloatUnary(writer, unary) || decimals.TryWriteDecimalUnary(writer, unary))
            return;

        if (unary.OperatorKind == UnaryOperatorKind.BitwiseNegation)
        {
            operators.WriteBitNot(writer, unary);
            return;
        }

        WriteUnaryOperator(writer, unary, OperatorCounterpart);
        valueWriter.WriteValue(writer, unary.Operand);
    }

    // ! or -, or nothing for +.
    private static void WriteUnaryOperator(DafnyWriter writer, IUnaryOperation unary, Counterpart operatorCounterpart)
    {
        ITypeSymbol? Type = unary.Operand.Type;

        if (unary.OperatorKind == UnaryOperatorKind.Not && Type?.SpecialType == SpecialType.System_Boolean)
            writer.Write("!", operatorCounterpart);
        else if (unary.OperatorKind == UnaryOperatorKind.Minus && Type?.SpecialType is SpecialType.System_Int32 or SpecialType.System_Int64 or SpecialType.System_IntPtr)
            writer.Write("-", operatorCounterpart);
        else if (unary.OperatorKind != UnaryOperatorKind.Plus || Type is null || !TypeRules.IsIntegerType(Type))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedOperator, $"The operator of {unary.Syntax} is not supported.", unary.Syntax.GetLocation());
    }

    private void WriteBinary(DafnyWriter writer, IBinaryOperation binary)
    {
        bool IsLogical = binary.OperatorKind is BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.ConditionalOr || OperatorRules.IsImplies(binary.OperatorKind);

        if (IsLogical && hoister.IsHoistedOperand(binary.RightOperand))
        {
            blocks.WriteHoistedLogical(writer, binary);
            return;
        }

        if (binary.IsLifted)
        {
            nullables.WriteLiftedBinary(writer, binary);
            return;
        }

        if (floatingPoint.TryWriteFloatBinary(writer, binary) || decimals.TryWriteDecimalBinary(writer, binary) || TryWriteBinaryCall(writer, binary) || operators.TryWriteBitwiseOrEnum(writer, binary))
            return;

        WriteDafnyBinary(writer, binary);
    }

    // The operators that are translated to calls, and the comparisons with == and !=, which depend on the type of the operands.
    private bool TryWriteBinaryCall(DafnyWriter writer, IBinaryOperation binary)
    {
        // The comparisons of mpq_t and mpz_t are their operators, with the order of null of MpfrDotNet, and the overload that C# chooses.
        if (binary.OperatorMethod is IMethodSymbol ExternalMethod && MemberRules.IsExternalValueMember(ExternalMethod))
            operators.WriteOperatorCall(writer, binary, ExternalMethod, [binary.LeftOperand, binary.RightOperand], OperatorRules.GetOperatorCounterpart(binary));
        else if (binary.OperatorKind is BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals)
            WriteEqualityOperator(writer, binary);
        else if (binary.OperatorKind == BinaryOperatorKind.Add && (IsString(binary.LeftOperand) || IsString(binary.RightOperand)))
            equalities.WriteStringFunction(writer, binary, MethodAnalysis.ConcatName);
        else if (binary.OperatorMethod is IMethodSymbol BinaryMethod)
            operators.WriteOperatorCall(writer, binary, BinaryMethod, [binary.LeftOperand, binary.RightOperand], OperatorRules.GetOperatorCounterpart(binary));
        else
            return false;

        return true;
    }

    // An operator that Dafny also has.
    private void WriteDafnyBinary(DafnyWriter writer, IBinaryOperation binary)
    {
        Location BinaryLocation = binary.Syntax.GetLocation();
        ITypeSymbol? Type = binary.LeftOperand.Type;

        if (OperatorRules.GetDafnyOperator(binary.OperatorKind, Type) is not string Operator)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedOperator, $"The operator of {binary.Syntax} is not supported.", BinaryLocation);

        if (Type is not null)
            OperatorRules.CheckDivision(binary.OperatorKind, Type, BinaryLocation);

        bool IsAbandoned = false;

        ValueText.WriteBinaryOperation(writer, binary, p => recovery.WriteSibling(ref IsAbandoned, () => valueWriter.WriteValue(p, binary.LeftOperand)), Operator, p => recovery.WriteSibling(ref IsAbandoned, () => valueWriter.WriteValue(p, binary.RightOperand)));
        ErrorRecovery.ThrowIfAbandoned(IsAbandoned);
    }

    // (if <<condition>> then <<whenTrue>> else <<whenFalse>>), or a temporary variable assigned in the branches of an if statement if a branch contains hoisted parts.
    private void WriteConditional(DafnyWriter writer, IConditionalOperation conditional)
    {
        if (conditional.WhenFalse is null || conditional.Syntax is not ConditionalExpressionSyntax Syntax)
            throw new InvalidOperationException($"The conditional operation {conditional.Syntax} is not an expression.");

        Counterpart WholeCounterpart = Counterpart.Of(Syntax);

        if (state.IsInFunction && (GuardRules.IsArgumentThrow(conditional.WhenTrue) || GuardRules.IsArgumentThrow(conditional.WhenFalse)))
        {
            WriteAssertedConditional(writer, conditional, conditional.WhenFalse);
            return;
        }

        if (hoister.IsHoistedOperand(conditional.WhenTrue) || hoister.IsHoistedOperand(conditional.WhenFalse))
        {
            blocks.WriteHoistedConditional(writer, conditional, Syntax);
            return;
        }

        writer.Write("(", WholeCounterpart);
        writer.Write("if", WholeCounterpart);
        writer.WriteSpace();
        valueWriter.WriteValue(writer, conditional.Condition);
        writer.WriteSpace();
        writer.Write("then", Counterpart.Of(Syntax.QuestionToken));
        writer.WriteSpace();
        valueWriter.WriteValue(writer, conditional.WhenTrue);
        writer.WriteSpace();
        writer.Write("else", Counterpart.Of(Syntax.ColonToken));
        writer.WriteSpace();
        valueWriter.WriteValue(writer, conditional.WhenFalse);
        writer.Write(")", WholeCounterpart);
    }

    // (assert <<condition>>; <<whenTrue>>) or (assert !(<<condition>>); <<whenFalse>>), for a conditional expression in a function whose other branch throws an
    // argument exception.
    private void WriteAssertedConditional(DafnyWriter writer, IConditionalOperation conditional, IOperation whenFalse)
    {
        bool IsThrownWhenTrue = GuardRules.IsArgumentThrow(conditional.WhenTrue);
        Counterpart ThrowCounterpart = HoistedBlockWriter.GetThrowCounterpart(IsThrownWhenTrue ? conditional.WhenTrue : whenFalse);

        writer.WriteText(IsThrownWhenTrue ? "(assert !(" : "(assert ", ThrowCounterpart);
        valueWriter.WriteValue(writer, conditional.Condition);
        writer.WriteText(IsThrownWhenTrue ? "); " : "; ", ThrowCounterpart);
        valueWriter.WriteValue(writer, IsThrownWhenTrue ? whenFalse : conditional.WhenTrue);
        writer.Write(")", ThrowCounterpart);
    }

    // An identity or reference conversion adds nothing, and an implicit numeric conversion adds (<<expression>> as <<type>>).
    private void WriteConversion(DafnyWriter writer, IConversionOperation conversion)
    {
        // A union conversion calls a constructor of the union, which is an operator method of the conversion.
        if (conversion.Conversion.IsUnion)
            throw UnsupportedException.Create(UnsupportedCode.UnionType, $"The union {conversion.Type?.ToDisplayString()} is not supported.", conversion.Syntax.GetLocation());

        if (conversion.OperatorMethod is IMethodSymbol ConversionMethod)
        {
            operators.WriteOperatorCall(writer, conversion, ConversionMethod, [conversion.Operand], Counterpart.Of(conversion.Syntax));
            return;
        }

        if (!conversion.IsImplicit)
        {
            operators.WriteCast(writer, conversion);
            return;
        }

        WriteImplicitConversion(writer, conversion);
    }

    private void WriteImplicitConversion(DafnyWriter writer, IConversionOperation conversion)
    {
        ITypeSymbol? Source = conversion.Operand.Type;
        ITypeSymbol? Destination = conversion.Type;
        Location ConversionLocation = conversion.Syntax.GetLocation();

        if (conversion.Operand is IInterpolatedStringOperation && Destination?.SpecialType != SpecialType.System_String)
            throw UnsupportedException.Create(UnsupportedCode.InterpolatedString, $"The interpolated string {conversion.Operand.Syntax} is converted to {Destination?.ToDisplayString()}.", ConversionLocation);

        if (IsSameValue(conversion))
        {
            CheckNestedAnnotations(conversion);
            valueWriter.WriteValue(writer, conversion.Operand);
        }
        else if (Source is null || Destination is null || !TryWriteChangedType(writer, conversion, Source, Destination))
        {
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedExpression, $"The conversion of {conversion.Operand.Syntax} from {Source?.ToDisplayString()} to {Destination?.ToDisplayString()} is not supported.", ConversionLocation);
        }
    }

    private static bool IsSameValue(IConversionOperation conversion)
        => conversion.Conversion.IsIdentity ||
           (conversion is { Operand.Type: ITypeSymbol Source, Type: ITypeSymbol Destination } && TypeRules.IsSameIgnoringTupleNames(Source, Destination));

    private void CheckNestedAnnotations(IConversionOperation conversion)
    {
        if (conversion is { Operand.Type: ITypeSymbol Source, Type: ITypeSymbol Destination } && conversions.HasDifferentNestedAnnotations(Source, Destination, conversion.Syntax.GetLocation()))
            throw CreateNestedAnnotationException(conversion, Source, Destination);
    }

    // Writes an implicit conversion between two different types, if it is supported.
    private bool TryWriteChangedType(DafnyWriter writer, IConversionOperation conversion, ITypeSymbol source, ITypeSymbol destination)
    {
        CommonConversion Conversion = conversion.Conversion;

        if (Conversion.IsReference)
            WriteReferenceConversion(writer, conversion, source, destination);
        else if (Conversion.IsNullable && TypeRules.IsNullableOf(destination, source))
            nullables.WriteHasValue(writer, conversion.Operand, Counterpart.Of(conversion.Syntax));
        else if (Conversion.IsNumeric && TypeRules.IsFloatType(destination) && (TypeRules.IsNumericSource(source) || TypeRules.IsFloatType(source)))
            floatingPoint.WriteToFloat(writer, conversion.Operand, source, destination, Counterpart.Of(conversion.Operand.Syntax));
        else if (Conversion.IsNumeric && TypeRules.IsDecimalType(destination) && TypeRules.IsNumericSource(source))
            decimals.WriteToDecimal(writer, conversion.Operand, Counterpart.Of(conversion.Operand.Syntax));
        else if (Conversion.IsNumeric && TypeRules.IsNumericSource(source) && TypeRules.IsIntegerType(destination))
            conversions.WriteNumericConversion(writer, p => valueWriter.WriteValue(p, conversion.Operand), source, destination, Counterpart.Of(conversion.Operand.Syntax));
        else if (SpanWriter.IsSpanConversion(conversion))
            spans.WriteSpanConversion(writer, conversion);
        else
            return TryWriteStructureConversion(writer, conversion, source, destination);

        return true;
    }

    private void WriteReferenceConversion(DafnyWriter writer, IConversionOperation conversion, ITypeSymbol source, ITypeSymbol destination)
    {
        Location ConversionLocation = conversion.Syntax.GetLocation();

        if (source.SpecialType == SpecialType.System_String && destination.SpecialType != SpecialType.System_String)
            throw UnsupportedException.Create(UnsupportedCode.StringConversion, $"The string {conversion.Operand.Syntax} is converted to {destination.ToDisplayString()}.", ConversionLocation);

        if (IsVarianceConversion(source, destination))
            throw UnsupportedException.Create(UnsupportedCode.VarianceConversion, $"The value {conversion.Operand.Syntax} is converted from {source.ToDisplayString()} to {destination.ToDisplayString()}, which relies on variance.", ConversionLocation);

        if (source is IArrayTypeSymbol)
        {
            throw destination is IArrayTypeSymbol
                ? UnsupportedException.Create(UnsupportedCode.VarianceConversion, $"The array {conversion.Operand.Syntax} is converted to {destination.ToDisplayString()}, which relies on array covariance.", ConversionLocation)
                : UnsupportedException.Create(UnsupportedCode.ArrayConversion, $"The array {conversion.Operand.Syntax} is converted to {destination.ToDisplayString()}.", ConversionLocation);
        }

        if (destination.SpecialType == SpecialType.System_Object)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedType, "The type object is not supported.", ConversionLocation, destination);

        conversions.CheckFollowedBase(destination, source, $"The value {conversion.Operand.Syntax}", ConversionLocation);
        valueWriter.WriteValue(writer, conversion.Operand);
    }

    // Writes the conversion of a collection that is a structure, such as ImmutableArray<T>, to a collection interface.
    private bool TryWriteStructureConversion(DafnyWriter writer, IConversionOperation conversion, ITypeSymbol source, ITypeSymbol destination)
    {
        Location ConversionLocation = conversion.Syntax.GetLocation();

        if (!OperationRules.IsCollectionStructureConversion(conversion) ||
            source is not INamedTypeSymbol { TypeArguments: [ITypeSymbol SourceElement] } Structure ||
            destination is not INamedTypeSymbol { TypeArguments: [ITypeSymbol DestinationElement] })
        {
            return false;
        }

        if (conversions.GetDafnyTypeText(SourceElement, ConversionLocation) != conversions.GetDafnyTypeText(DestinationElement, ConversionLocation))
            throw CreateNestedAnnotationException(conversion, source, destination);

        collections.WriteStructureConversion(writer, conversion, Structure, destination);
        return true;
    }

    private static UnsupportedException CreateNestedAnnotationException(IConversionOperation conversion, ITypeSymbol source, ITypeSymbol destination)
        => UnsupportedException.Create(UnsupportedCode.NullableAnnotationConversion, $"The value {conversion.Operand.Syntax} is converted from {source.ToDisplayString()} to {destination.ToDisplayString()}, which differ in the nullable annotations of their type arguments or elements.", conversion.Syntax.GetLocation());

    // A reference conversion to a generic type that the source reaches only with other type arguments relies on the variance of that type.
    private static bool IsVarianceConversion(ITypeSymbol source, ITypeSymbol destination)
        => source is INamedTypeSymbol NamedSource &&
           destination is INamedTypeSymbol { IsGenericType: true } Named &&
           !NamedSource.Equals(Named, SymbolEqualityComparer.Default) &&
           !TypeRules.GetNetBases(NamedSource).Any(p => p.Equals(Named, SymbolEqualityComparer.Default));

    // == and != compare according to the type of the operands: integers, bool, enums and references directly, strings, records and structures with their equality function.
    private void WriteEqualityOperator(DafnyWriter writer, IBinaryOperation binary)
    {
        CheckComparedFunctions(binary);

        if (nullables.TryWriteNullableNullComparison(writer, binary) || TryWriteConditionNullComparison(writer, binary))
            return;

        IOperation Left = OperationRules.StripReferenceConversion(binary.LeftOperand);
        IOperation Right = OperationRules.StripReferenceConversion(binary.RightOperand);

        if ((binary.OperatorMethod?.Parameters[0].Type ?? Left.Type ?? Right.Type) is not ITypeSymbol Type)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedOperator, $"The operator of {binary.Syntax} is not supported.", binary.Syntax.GetLocation());

        if (Type.SpecialType == SpecialType.System_String)
        {
            if (IsNullComparison(Left, Right))
                CheckNullComparison(binary, Left, Right);

            equalities.WriteStringFunction(writer, binary, binary.OperatorKind == BinaryOperatorKind.Equals ? OperatorRules.EqualityOperatorName : OperatorRules.InequalityOperatorName);
            return;
        }

        CheckEqualityOperands(binary, Left, Right, Type);
        WriteTypedEquality(writer, binary, Left, Right, Type);
    }

    private static void CheckComparedFunctions(IBinaryOperation binary)
    {
        if (TypeRules.IsFuncType(OperationRules.StripReferenceConversion(binary.LeftOperand).Type) || TypeRules.IsFuncType(OperationRules.StripReferenceConversion(binary.RightOperand).Type))
            throw UnsupportedException.Create(UnsupportedCode.FunctionComparison, $"The operator of {binary.Syntax} compares a Func value.", binary.Syntax.GetLocation());

        if (ClosureWriter.IsActionComparison(binary))
            throw UnsupportedException.Create(UnsupportedCode.FunctionComparison, $"The operator of {binary.Syntax} compares two action values.", binary.Syntax.GetLocation());
    }

    private void WriteTypedEquality(DafnyWriter writer, IBinaryOperation binary, IOperation left, IOperation right, ITypeSymbol type)
    {
        bool IsEquals = binary.OperatorKind == BinaryOperatorKind.Equals;

        // A closure is only compared with null here: CheckComparedFunctions rejects the other comparisons.
        bool IsDirect = type is ITypeParameterSymbol or IArrayTypeSymbol || TypeRules.IsClosureType(type) || (type is INamedTypeSymbol Named && (TypeRules.IsSimpleEquality(Named) || equalities.IsReferenceEquality(Named)));

        if (IsDirect)
        {
            ValueText.WriteBinaryOperation(writer, binary, p => valueWriter.WriteValue(p, left), IsEquals ? "==" : "!=", p => valueWriter.WriteValue(p, right));
            return;
        }

        if (type.IsTupleType || type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
            throw new InvalidOperationException($"The comparison {binary.Syntax} of tuples or nullable value types is translated before.");

        if (!IsEquals)
            writer.Write("!", OperatorRules.GetOperatorCounterpart(binary));

        equalities.WriteEquality(writer, type, p => valueWriter.WriteValue(p, left), p => valueWriter.WriteValue(p, right), OperatorRules.GetOperatorCounterpart(binary), binary.Syntax.GetLocation());
    }

    private static bool IsString(IOperation operand)
        => OperationRules.StripReferenceConversion(operand).Type?.SpecialType == SpecialType.System_String;

    // In a contract condition, a comparison with null of a value whose type cannot be null is the constant that it always gives: the condition states what the
    // translation already assumes.
    private static bool TryWriteConditionNullComparison(DafnyWriter writer, IBinaryOperation binary)
    {
        IOperation Left = OperationRules.StripImplicitConversion(binary.LeftOperand);
        IOperation Right = OperationRules.StripImplicitConversion(binary.RightOperand);

        if (!Counterpart.IsConditionTree(binary.Syntax.SyntaxTree) || !IsNullComparison(Left, Right))
            return false;

        IOperation Other = Left.Type is null ? Right : Left;

        if (Other.Type is null || !TypeRules.IsNeverNull(OperationRules.GetDeclaredType(Other)))
            return false;

        writer.Write(binary.OperatorKind == BinaryOperatorKind.Equals ? "false" : "true", Counterpart.Of(binary.Syntax));
        return true;
    }

    private void CheckEqualityOperands(IBinaryOperation binary, IOperation left, IOperation right, ITypeSymbol type)
    {
        Location BinaryLocation = binary.Syntax.GetLocation();

        if (IsNullComparison(left, right))
        {
            CheckNullComparison(binary, left, right);
            return;
        }

        if (type is ITypeParameterSymbol TypeParameter)
        {
            if (!TypeParameter.HasReferenceTypeConstraint || !HaveSameType(left, right, type))
                throw UnsupportedException.Create(UnsupportedCode.TypeParameterEquality, $"The operator of {binary.Syntax} compares values of the type parameter {TypeParameter.Name}, which doesn't have the class constraint, or with a value of another type.", BinaryLocation);

            return;
        }

        if (!equalities.IsEqualitySupported(type) || !AreRelatedTypes(left.Type, right.Type))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedOperator, $"The operator of {binary.Syntax} is not supported.", BinaryLocation);
    }

    private static bool HaveSameType(IOperation left, IOperation right, ITypeSymbol type)
        => type.Equals(left.Type, SymbolEqualityComparer.Default) && type.Equals(right.Type, SymbolEqualityComparer.Default);

    private static bool AreRelatedTypes(ITypeSymbol? left, ITypeSymbol? right)
        => left is not null && right is not null && (TypeRules.IsSameOrBase(left, right) || TypeRules.IsSameOrBase(right, left));

    // Whether an operand of an equality is the null literal.
    private static bool IsNullComparison(IOperation left, IOperation right)
        => left.Type is null || right.Type is null;

    // A comparison with null is supported only if the other operand has a type that can be null.
    private static void CheckNullComparison(IBinaryOperation binary, IOperation left, IOperation right)
    {
        IOperation Other = left.Type is null ? right : left;

        if (Other.Type is null || !TypeRules.CanBeNull(Other.Type))
            throw UnsupportedException.Create(UnsupportedCode.NullComparison, $"The value {Other.Syntax} is compared with null, but its type cannot be null.", binary.Syntax.GetLocation());
    }
}
