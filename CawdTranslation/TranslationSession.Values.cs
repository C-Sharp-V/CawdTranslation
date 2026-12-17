namespace CSharpV.Cawd.Translation;

using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates the expressions of bodies from their operations, which give the implicit conversions applied by C# (see the Expressions section of the specification). In this version of the implementation, calls and creations are not translated yet.
/// </content>
internal sealed partial class TranslationSession
{
    private const string StringLiteralName = "StringLiteral";
    private const string IntegerTextName = "IntegerText";

    /// <inheritdoc/>
    public void WriteValue(DafnyWriter writer, IOperation operation)
    {
        CheckImplicitAnnotationConversion(operation);

        if (!TryWriteExternalValueForm(writer, operation))
            WriteOperationValue(writer, operation);
    }

    // The translation of the operation of an expression, in the form given by its type.
    private void WriteOperationValue(DafnyWriter writer, IOperation operation)
    {
        Counterpart ValueCounterpart = Counterpart.Of(operation.Syntax);

        if (operation.ConstantValue.HasValue)
        {
            writer.WriteText(operation.ConstantValue.Value is null && (TypeRules.IsNullableValueType(operation.Type) || TypeRules.IsExternalValueType(operation.Type)) ? "NoValue" : ValueText.FormatConstant(operation.ConstantValue.Value), ValueCounterpart);
            return;
        }

        switch (operation)
        {
            case ILocalReferenceOperation Local when State.LocalSubstitutionTable.TryGetValue(Local.Local, out string? Substitute):
                writer.WriteText(Substitute, ValueCounterpart);
                break;
            case ILocalReferenceOperation Local when TypeRules.IsTaskType(Local.Local.Type):
                throw TaskRules.CreateNotTaskExpression(operation);
            case ILocalReferenceOperation Local when Boxed.IsBoxed(Local.Local):
                Hoister.WriteRead(writer, Local, p => WriteBoxedVariable(p, Local));
                break;
            case ILocalReferenceOperation Local:
                writer.Write(Names.GetLocalName(Local.Local), ValueCounterpart);
                break;

            // A sequence parameter is written as a source by TryWriteSequence, and has no other use.
            case IParameterReferenceOperation Parameter when Analysis.IsSequenceParameter(Parameter.Parameter):
                throw CreateSequenceParameterUse(Parameter);
            case IParameterReferenceOperation Parameter when State.ParameterSubstitutionTable.TryGetValue(Parameter.Parameter, out DafnyWriter? Substitute):
                writer.Append(Substitute);
                break;
            case IParameterReferenceOperation Parameter:
                writer.Write(Names.GetParameterName(Parameter.Parameter), ValueCounterpart);
                break;
            case IInstanceReferenceOperation when State.ThisReplacement is string Replacement:
                writer.WriteText(Replacement, ValueCounterpart);
                break;
            case IInstanceReferenceOperation when State.CurrentBody?.StructureValue is string StructureValue:
                writer.WriteText(StructureValue, ValueCounterpart);
                break;

            // In a type with invariants, this has the type of the trait or the datatype, which is converted to the subset type.
            case IInstanceReferenceOperation { Type: INamedTypeSymbol ThisType } when Invariants.HasInvariants(ThisType):
                Conversions.WriteInvariantConversion(writer, ThisType, ValueCounterpart, p => p.Write("this", ValueCounterpart));
                break;
            case IInstanceReferenceOperation:
                writer.Write("this", ValueCounterpart);
                break;
            case IFieldReferenceOperation Field:
                WriteFieldAccess(writer, Field);
                break;
            case IUnaryOperation { OperatorKind: UnaryOperatorKind.Hat } or IRangeOperation:
                throw UnsupportedException.Create(UnsupportedCode.RangeOrIndexFromEnd, $"The index or the range {operation.Syntax} is a value of type System.Index or System.Range.", operation.Syntax.GetLocation());
            case IUnaryOperation Old when OperatorRules.IsOld(Old.OperatorKind):
                WriteOldValue(writer, Old);
                break;
            case IUnaryOperation Unary:
                WriteUnary(writer, Unary);
                break;
            case IBinaryOperation Binary:
                WriteBinary(writer, Binary);
                break;
            case IConditionalOperation Conditional:
                WriteConditional(writer, Conditional);
                break;
            case IInvocationOperation Invocation:
                WriteInvocation(writer, Invocation);
                break;
            case IObjectCreationOperation Creation:
                WriteCreation(writer, Creation);
                break;
            case IPropertyReferenceOperation Property:
                WritePropertyRead(writer, Property);
                break;
            case IDefaultValueOperation Default:
                Defaults.WriteDefaultValue(writer, Default.Type, Default);
                break;
            case IConversionOperation { IsTryCast: true } As:
                Operators.WriteAs(writer, As);
                break;
            case IArrayElementReferenceOperation Element when Element.Indices[0] is IRangeOperation:
                WriteArrayIndexOrRange(writer, Element);
                break;
            case IArrayElementReferenceOperation Element when OperationRules.IsIndexFromEnd(Element.Indices[0]):
                Hoister.WriteRead(writer, Element, p => WriteArrayIndexOrRange(p, Element));
                break;
            case IImplicitIndexerReferenceOperation Indexer:
                Hoister.WriteRead(writer, Indexer, p => WriteImplicitIndexer(p, Indexer));
                break;
            case IConditionalAccessOperation ConditionalAccess:
                WriteConditionalAccess(writer, ConditionalAccess);
                break;
            case IConditionalAccessInstanceOperation ConditionalInstance:
                WriteConditionalReceiver(writer, ConditionalInstance);
                break;
            case IInterpolatedStringOperation Interpolated:
                WriteInterpolatedString(writer, Interpolated);
                break;
            case IWithOperation With:
                WriteWith(writer, With);
                break;
            case IDelegateCreationOperation Creation:
                WriteDelegateCreation(writer, Creation);
                break;
            case IArrayElementReferenceOperation Element:
                Hoister.WriteRead(writer, Element, p => WriteArrayElement(p, Element));
                break;
            case IArrayCreationOperation ArrayCreation:
                WriteArrayCreation(writer, ArrayCreation);
                break;
            case ICollectionExpressionOperation Collection:
                WriteCollectionExpression(writer, Collection);
                break;
            case IConversionOperation { Operand: IDefaultValueOperation } DefaultConversion:
                Defaults.WriteDefaultValue(writer, DefaultConversion.Type, DefaultConversion);
                break;
            case IConversionOperation Conversion:
                WriteConversion(writer, Conversion);
                break;
            case ICoalesceOperation Coalesce:
                Nullables.WriteCoalesce(writer, Coalesce);
                break;
            case ITupleOperation Tuple:
                Tuples.WriteTupleLiteral(writer, Tuple);
                break;
            case ITupleBinaryOperation TupleBinary:
                Tuples.WriteTupleBinary(writer, TupleBinary);
                break;
            case ISwitchExpressionOperation SwitchExpression:
                SwitchExpressions.WriteSwitchExpression(writer, SwitchExpression);
                break;
            case IIsTypeOperation IsType:
                Patterns.WriteIsType(writer, IsType);
                break;
            case IIsPatternOperation IsPattern:
                Patterns.WriteIsPattern(writer, IsPattern);
                break;
            case ITypeOfOperation TypeOf:
                TypeOfs.WriteTypeOf(writer, TypeOf);
                break;
            case ICoalesceAssignmentOperation:
                throw UnsupportedException.Create(UnsupportedCode.NullCoalescingAssignment, $"The operator ??= in {operation.Syntax} is not supported.", operation.Syntax.GetLocation());
            case IAssignmentOperation or IIncrementOrDecrementOperation:
                throw UnsupportedException.Create(UnsupportedCode.AssignmentAsValue, $"The assignment {operation.Syntax} is used as a value.", operation.Syntax.GetLocation());
            case IAwaitOperation Await:
                Tasks.WriteAwait(writer, Await);
                break;
            case IOperation StackAlloc when OperationRules.IsStackAlloc(StackAlloc):
                WriteStackAlloc(writer, StackAlloc);
                break;
            default:
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedExpression, $"The expression {operation.Syntax} is not supported.", operation.Syntax.GetLocation());
        }
    }

    // A read of a field, hoisted when the expression contains a hoisted call. string.Empty is translated as the constant "".
    private void WriteFieldAccess(DafnyWriter writer, IFieldReferenceOperation field)
    {
        if (MemberRules.IsTupleElement(field.Field))
        {
            Tuples.WriteTupleElement(writer, field);
            return;
        }

        if (field.Field.IsStatic && field.Field.Name == nameof(string.Empty) && field.Field.ContainingType.SpecialType == SpecialType.System_String)
        {
            writer.WriteText("StringLiteral([])", Counterpart.Of(field.Syntax));
            return;
        }

        Hoister.WriteRead(writer, field, p => WriteFieldReference(p, field));
    }

    // <<receiver>>.<<#name>>, or <<#name>> for a field of this, and <<#stateFunction>>().<<#name>> for a static field. A receiver of a type parameter type is
    // converted to the class that declares the field.
    private void WriteFieldReference(DafnyWriter writer, IFieldReferenceOperation field)
    {
        Counterpart NameCounterpart = field.Syntax is MemberAccessExpressionSyntax Access ? Counterpart.Of(Access.Name) : Counterpart.Of(field.Syntax);
        IFieldSymbol Field = Sources.ToSourceSymbol(field.Field.OriginalDefinition);

        if (Field.IsStatic && !Field.ContainingType.DeclaringSyntaxReferences.IsEmpty)
        {
            Dependencies.RequireType(Field.ContainingType);
            WriteStaticFieldAccess(writer, Field, NameCounterpart);
            return;
        }

        if (Field.ContainingType.DeclaringSyntaxReferences.IsEmpty)
            throw UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, $"The field {Field.ToDisplayString()} has no source, and is not declared in the CAWD framework.", field.Syntax.GetLocation(), Field);

        Dependencies.RequireType(Field.ContainingType);

        switch (field.Instance)
        {
            case IInstanceReferenceOperation when State.ThisReplacement is string Replacement:
                writer.WriteText(Replacement, Counterpart.Of(field.Instance.Syntax));
                writer.Write(".", NameCounterpart);
                break;
            case IInstanceReferenceOperation { IsImplicit: true }:
            case IInstanceReferenceOperation when IsStructureLocal(field):
                break;
            case IInstanceReferenceOperation:
                writer.Write("this", Counterpart.Of(field.Instance.Syntax));
                writer.Write(".", NameCounterpart);
                break;
            case IOperation { Type: ITypeParameterSymbol } Instance:
                Counterpart InstanceCounterpart = Counterpart.Of(Instance.Syntax);

                writer.Write("(", InstanceCounterpart);
                WriteValue(writer, Instance);
                writer.WriteText(" as ", InstanceCounterpart);
                writer.Write(Names.GetTypeName(Field.ContainingType, IdentifierKind.Trait, Instance.Syntax.GetLocation()), InstanceCounterpart);
                Types.WriteTypeArguments(writer, field.Field.ContainingType, InstanceCounterpart, Instance.Syntax.GetLocation());
                writer.Write(")", InstanceCounterpart);
                writer.Write(".", NameCounterpart);
                break;
            case IOperation Instance:
                WriteValue(writer, Instance);
                writer.Write(".", NameCounterpart);
                break;
            default:
                throw new InvalidOperationException($"The instance field {Field.Name} has no receiver.");
        }

        writer.Write(Names.GetFieldName(Field), NameCounterpart);
    }

    // An identity or reference conversion adds nothing, and an implicit numeric conversion adds (<<expression>> as <<type>>).
    private void WriteConversion(DafnyWriter writer, IConversionOperation conversion)
    {
        CommonConversion Conversion = conversion.Conversion;
        ITypeSymbol? Source = conversion.Operand.Type;
        ITypeSymbol? Destination = conversion.Type;
        Location ConversionLocation = conversion.Syntax.GetLocation();

        // A union conversion calls a constructor of the union, which is an operator method of the conversion.
        if (Conversion.IsUnion)
            throw UnsupportedException.Create(UnsupportedCode.UnionType, $"The union {Destination?.ToDisplayString()} is not supported.", ConversionLocation);

        if (conversion.OperatorMethod is IMethodSymbol ConversionMethod)
        {
            Operators.WriteOperatorCall(writer, conversion, ConversionMethod, [conversion.Operand], Counterpart.Of(conversion.Syntax));
            return;
        }

        if (!conversion.IsImplicit)
        {
            Operators.WriteCast(writer, conversion);
            return;
        }

        if (conversion.Operand is IInterpolatedStringOperation && Destination?.SpecialType != SpecialType.System_String)
            throw UnsupportedException.Create(UnsupportedCode.InterpolatedString, $"The interpolated string {conversion.Operand.Syntax} is converted to {Destination?.ToDisplayString()}.", ConversionLocation);

        if (Conversion.IsIdentity || (Source is not null && Destination is not null && IsSameIgnoringTupleNames(Source, Destination)))
        {
            if (Source is not null && Destination is not null && Conversions.HasDifferentNestedAnnotations(Source, Destination, ConversionLocation))
                throw UnsupportedException.Create(UnsupportedCode.NullableAnnotationConversion, $"The value {conversion.Operand.Syntax} is converted from {Source.ToDisplayString()} to {Destination.ToDisplayString()}, which differ in the nullable annotations of their type arguments or elements.", ConversionLocation);

            WriteValue(writer, conversion.Operand);
        }
        else if (Conversion.IsReference && Source is not null && Destination is not null)
        {
            if (Source.SpecialType == SpecialType.System_String && Destination.SpecialType != SpecialType.System_String)
                throw UnsupportedException.Create(UnsupportedCode.StringConversion, $"The string {conversion.Operand.Syntax} is converted to {Destination.ToDisplayString()}.", ConversionLocation);

            if (IsVarianceConversion(Source, Destination))
                throw UnsupportedException.Create(UnsupportedCode.VarianceConversion, $"The value {conversion.Operand.Syntax} is converted from {Source.ToDisplayString()} to {Destination.ToDisplayString()}, which relies on variance.", ConversionLocation);

            if (Source is IArrayTypeSymbol && Destination is not IArrayTypeSymbol)
                throw UnsupportedException.Create(UnsupportedCode.ArrayConversion, $"The array {conversion.Operand.Syntax} is converted to {Destination.ToDisplayString()}.", ConversionLocation);

            if (Source is IArrayTypeSymbol && Destination is IArrayTypeSymbol)
                throw UnsupportedException.Create(UnsupportedCode.VarianceConversion, $"The array {conversion.Operand.Syntax} is converted to {Destination.ToDisplayString()}, which relies on array covariance.", ConversionLocation);

            if (Destination.SpecialType == SpecialType.System_Object)
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedType, "The type object is not supported.", ConversionLocation, Destination);

            Conversions.CheckFollowedBase(Destination, Source, $"The value {conversion.Operand.Syntax}", ConversionLocation);
            WriteValue(writer, conversion.Operand);
        }
        else if (Conversion.IsNullable && Source is not null && Destination is not null && TypeRules.IsNullableOf(Destination, Source))
        {
            Nullables.WriteHasValue(writer, conversion.Operand, Counterpart.Of(conversion.Syntax));
        }
        else if (Conversion.IsNumeric && Source is not null && Destination is not null && TypeRules.IsFloatType(Destination) && (TypeRules.IsNumericSource(Source) || TypeRules.IsFloatType(Source)))
        {
            FloatingPoint.WriteToFloat(writer, conversion.Operand, Source, Destination, Counterpart.Of(conversion.Operand.Syntax));
        }
        else if (Conversion.IsNumeric && Source is not null && Destination is not null && TypeRules.IsNumericSource(Source) && TypeRules.IsIntegerType(Destination))
        {
            Conversions.WriteNumericConversion(writer, p => WriteValue(p, conversion.Operand), Source, Destination, Counterpart.Of(conversion.Operand.Syntax));
        }
        else if (IsSpanConversion(conversion))
        {
            WriteSpanConversion(writer, conversion);
        }
        else
        {
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedExpression, $"The conversion of {conversion.Operand.Syntax} from {Source?.ToDisplayString()} to {Destination?.ToDisplayString()} is not supported.", ConversionLocation);
        }
    }

    // Whether two types are the same, except for the names of the elements of their tuple types, at any depth, which Dafny tuples don't have: a tuple
    // literal conversion such as that of (string.Empty, 0), whose first element is named Empty, to (string Name, int Count) only changes the names.
    private static bool IsSameIgnoringTupleNames(ITypeSymbol source, ITypeSymbol destination)
        => source.Equals(destination, SymbolEqualityComparer.Default) ||
           (source, destination) switch
           {
               (INamedTypeSymbol { IsTupleType: true } SourceTuple, INamedTypeSymbol { IsTupleType: true } DestinationTuple)
                   => SourceTuple.TupleElements.Length == DestinationTuple.TupleElements.Length &&
                      SourceTuple.TupleElements.Zip(DestinationTuple.TupleElements, (p, q) => IsSameIgnoringTupleNames(p.Type, q.Type)).All(p => p),
               (INamedTypeSymbol { IsGenericType: true } SourceGeneric, INamedTypeSymbol { IsGenericType: true } DestinationGeneric)
                   => SourceGeneric.OriginalDefinition.Equals(DestinationGeneric.OriginalDefinition, SymbolEqualityComparer.Default) &&
                      SourceGeneric.TypeArguments.Zip(DestinationGeneric.TypeArguments, IsSameIgnoringTupleNames).All(p => p),
               (IArrayTypeSymbol SourceArray, IArrayTypeSymbol DestinationArray)
                   => SourceArray.Rank == DestinationArray.Rank && IsSameIgnoringTupleNames(SourceArray.ElementType, DestinationArray.ElementType),
               _ => false,
           };

    // Roslyn gives no conversion between types that differ only in nullable annotations: the value is compared with the type of where it is stored or passed.
    private void CheckImplicitAnnotationConversion(IOperation operation)
    {
        Location ValueLocation = operation.Syntax.GetLocation();

        if (IsWidenedArrayArgument(operation, out _))
            return;

        if (operation.Type is ITypeSymbol Source && !TypeRules.IsTaskType(Source) && OperationRules.GetTargetType(operation) is ITypeSymbol Destination && Source.Equals(Destination, SymbolEqualityComparer.Default) && Conversions.HasDifferentNestedAnnotations(Source, Destination, ValueLocation))
            throw UnsupportedException.Create(UnsupportedCode.NullableAnnotationConversion, $"The value {operation.Syntax} is converted from {Source.ToDisplayString()} to {Destination.ToDisplayString()}, which differ in the nullable annotations of their type arguments or elements.", ValueLocation);
    }

    // A reference conversion to a generic type that the source reaches only with other type arguments relies on the variance of that type.
    private static bool IsVarianceConversion(ITypeSymbol source, ITypeSymbol destination)
        => source is INamedTypeSymbol NamedSource &&
           destination is INamedTypeSymbol { IsGenericType: true } Named &&
           !NamedSource.Equals(Named, SymbolEqualityComparer.Default) &&
           !TypeRules.GetNetBases(NamedSource).Any(p => p.Equals(Named, SymbolEqualityComparer.Default));

    // !<<operand>> on bool, -<<operand>> on int, long and nint, and <<operand>> for +.
    private void WriteUnary(DafnyWriter writer, IUnaryOperation unary)
    {
        Counterpart OperatorCounterpart = OperatorRules.GetOperatorCounterpart(unary);
        ITypeSymbol? Type = unary.Operand.Type;
        Location UnaryLocation = unary.Syntax.GetLocation();

        if (unary.IsLifted)
        {
            Nullables.WriteLiftedUnary(writer, unary);
            return;
        }

        if (unary.OperatorMethod is IMethodSymbol UnaryMethod)
        {
            Operators.WriteOperatorCall(writer, unary, UnaryMethod, [unary.Operand], OperatorCounterpart);
            return;
        }

        if (FloatingPoint.TryWriteFloatUnary(writer, unary))
            return;

        if (unary.OperatorKind == UnaryOperatorKind.BitwiseNegation)
        {
            Operators.WriteBitNot(writer, unary);
            return;
        }

        if (unary.OperatorKind == UnaryOperatorKind.Not && Type?.SpecialType == SpecialType.System_Boolean)
        {
            writer.Write("!", OperatorCounterpart);
        }
        else if (unary.OperatorKind == UnaryOperatorKind.Minus && Type?.SpecialType is SpecialType.System_Int32 or SpecialType.System_Int64 or SpecialType.System_IntPtr)
        {
            writer.Write("-", OperatorCounterpart);
        }
        else if (unary.OperatorKind != UnaryOperatorKind.Plus || Type is null || !TypeRules.IsIntegerType(Type))
        {
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedOperator, $"The operator of {unary.Syntax} is not supported.", UnaryLocation);
        }

        WriteValue(writer, unary.Operand);
    }

    private void WriteBinary(DafnyWriter writer, IBinaryOperation binary)
    {
        Location BinaryLocation = binary.Syntax.GetLocation();
        ITypeSymbol? Type = binary.LeftOperand.Type;

        if ((binary.OperatorKind is BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.ConditionalOr || OperatorRules.IsImplies(binary.OperatorKind)) && Hoister.IsHoistedOperand(binary.RightOperand))
        {
            Blocks.WriteHoistedLogical(writer, binary);
            return;
        }

        if (binary.IsLifted)
        {
            Nullables.WriteLiftedBinary(writer, binary);
            return;
        }

        if (FloatingPoint.TryWriteFloatBinary(writer, binary))
            return;

        // The comparisons of mpq_t and mpz_t are their operators, with the order of null of MpfrDotNet, and the overload that C# chooses.
        if (binary.OperatorMethod is IMethodSymbol ExternalMethod && MemberRules.IsExternalValueMember(ExternalMethod))
        {
            Operators.WriteOperatorCall(writer, binary, ExternalMethod, [binary.LeftOperand, binary.RightOperand], OperatorRules.GetOperatorCounterpart(binary));
            return;
        }

        if (binary.OperatorKind is BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals)
        {
            WriteEqualityOperator(writer, binary);
            return;
        }

        if (binary.OperatorKind == BinaryOperatorKind.Add && (IsString(binary.LeftOperand) || IsString(binary.RightOperand)))
        {
            Equalities.WriteStringFunction(writer, binary, MethodAnalysis.ConcatName);
            return;
        }

        if (binary.OperatorMethod is IMethodSymbol BinaryMethod)
        {
            Operators.WriteOperatorCall(writer, binary, BinaryMethod, [binary.LeftOperand, binary.RightOperand], OperatorRules.GetOperatorCounterpart(binary));
            return;
        }

        if (Operators.TryWriteBitwiseOrEnum(writer, binary))
            return;

        if (OperatorRules.GetDafnyOperator(binary.OperatorKind, Type) is not string Operator)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedOperator, $"The operator of {binary.Syntax} is not supported.", BinaryLocation);

        if (Type is not null)
            OperatorRules.CheckDivision(binary.OperatorKind, Type, BinaryLocation);

        bool IsAbandoned = false;

        ValueText.WriteBinaryOperation(writer, binary, p => Recovery.WriteSibling(ref IsAbandoned, () => WriteValue(p, binary.LeftOperand)), Operator, p => Recovery.WriteSibling(ref IsAbandoned, () => WriteValue(p, binary.RightOperand)));
        ErrorRecovery.ThrowIfAbandoned(IsAbandoned);
    }

    // == and != compare according to the type of the operands: integers, bool, enums and references directly, strings, records and structures with their equality function.
    private void WriteEqualityOperator(DafnyWriter writer, IBinaryOperation binary)
    {
        if (TypeRules.IsFuncType(OperationRules.StripReferenceConversion(binary.LeftOperand).Type) || TypeRules.IsFuncType(OperationRules.StripReferenceConversion(binary.RightOperand).Type))
            throw UnsupportedException.Create(UnsupportedCode.FunctionComparison, $"The operator of {binary.Syntax} compares a Func value.", binary.Syntax.GetLocation());

        if (IsActionComparison(binary))
            throw UnsupportedException.Create(UnsupportedCode.FunctionComparison, $"The operator of {binary.Syntax} compares two action values.", binary.Syntax.GetLocation());

        if (Nullables.TryWriteNullableNullComparison(writer, binary) || TryWriteConditionNullComparison(writer, binary))
            return;

        Location BinaryLocation = binary.Syntax.GetLocation();
        IOperation Left = OperationRules.StripReferenceConversion(binary.LeftOperand);
        IOperation Right = OperationRules.StripReferenceConversion(binary.RightOperand);
        ITypeSymbol? Type = binary.OperatorMethod?.Parameters[0].Type ?? Left.Type ?? Right.Type;
        bool IsEquals = binary.OperatorKind == BinaryOperatorKind.Equals;

        if (Type?.SpecialType == SpecialType.System_String)
        {
            if (IsNullComparison(Left, Right))
                CheckNullComparison(binary, Left, Right);

            Equalities.WriteStringFunction(writer, binary, IsEquals ? OperatorRules.EqualityOperatorName : OperatorRules.InequalityOperatorName);
            return;
        }

        if (Type is null)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedOperator, $"The operator of {binary.Syntax} is not supported.", BinaryLocation);

        CheckEqualityOperands(binary, Left, Right, Type);

        bool IsDirect = Type is ITypeParameterSymbol or IArrayTypeSymbol || (Type is INamedTypeSymbol Named && (TypeRules.IsSimpleEquality(Named) || Equalities.IsReferenceEquality(Named)));

        if (IsDirect)
        {
            ValueText.WriteBinaryOperation(writer, binary, p => WriteValue(p, Left), IsEquals ? "==" : "!=", p => WriteValue(p, Right));
            return;
        }

        if (Type.IsTupleType || Type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
            throw new InvalidOperationException($"The comparison {binary.Syntax} of tuples or nullable value types is translated before.");

        if (!IsEquals)
            writer.Write("!", OperatorRules.GetOperatorCounterpart(binary));

        Equalities.WriteEquality(writer, Type, p => WriteValue(p, Left), p => WriteValue(p, Right), OperatorRules.GetOperatorCounterpart(binary), BinaryLocation);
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
            if (!TypeParameter.HasReferenceTypeConstraint || !type.Equals(left.Type, SymbolEqualityComparer.Default) || !type.Equals(right.Type, SymbolEqualityComparer.Default))
                throw UnsupportedException.Create(UnsupportedCode.TypeParameterEquality, $"The operator of {binary.Syntax} compares values of the type parameter {TypeParameter.Name}, which doesn't have the class constraint, or with a value of another type.", BinaryLocation);

            return;
        }

        if (!Equalities.IsEqualitySupported(type) || left.Type is not ITypeSymbol LeftType || right.Type is not ITypeSymbol RightType || !(TypeRules.IsSameOrBase(LeftType, RightType) || TypeRules.IsSameOrBase(RightType, LeftType)))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedOperator, $"The operator of {binary.Syntax} is not supported.", BinaryLocation);
    }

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

    private static bool IsString(IOperation operand)
        => OperationRules.StripReferenceConversion(operand).Type?.SpecialType == SpecialType.System_String;

    // (if <<condition>> then <<whenTrue>> else <<whenFalse>>), or a temporary variable assigned in the branches of an if statement if a branch contains hoisted parts.
    private void WriteConditional(DafnyWriter writer, IConditionalOperation conditional)
    {
        if (conditional.WhenFalse is null || conditional.Syntax is not ConditionalExpressionSyntax Syntax)
            throw new InvalidOperationException($"The conditional operation {conditional.Syntax} is not an expression.");

        Counterpart WholeCounterpart = Counterpart.Of(Syntax);

        if (Hoister.IsHoistedOperand(conditional.WhenTrue) || Hoister.IsHoistedOperand(conditional.WhenFalse))
        {
            Blocks.WriteHoistedConditional(writer, conditional, Syntax);
            return;
        }

        writer.Write("(", WholeCounterpart);
        writer.Write("if", WholeCounterpart);
        writer.WriteSpace();
        WriteValue(writer, conditional.Condition);
        writer.WriteSpace();
        writer.Write("then", Counterpart.Of(Syntax.QuestionToken));
        writer.WriteSpace();
        WriteValue(writer, conditional.WhenTrue);
        writer.WriteSpace();
        writer.Write("else", Counterpart.Of(Syntax.ColonToken));
        writer.WriteSpace();
        WriteValue(writer, conditional.WhenFalse);
        writer.Write(")", WholeCounterpart);
    }
}
