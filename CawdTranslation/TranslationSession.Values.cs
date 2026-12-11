namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates the expressions of bodies from their operations, which give the implicit conversions applied by C# (see the Expressions section of the specification). In this version of the implementation, calls and creations are not translated yet.
/// </summary>
internal sealed partial class TranslationSession
{
    private const string InequalityOperatorName = "op_Inequality";
    private const string ConcatName = "Concat";
    private const string StringLiteralName = "StringLiteral";
    private const string IntegerTextName = "IntegerText";

    private static readonly ImmutableDictionary<BinaryOperatorKind, string> ArithmeticOperatorTable = new Dictionary<BinaryOperatorKind, string>
    {
        [BinaryOperatorKind.Add] = "+",
        [BinaryOperatorKind.Subtract] = "-",
        [BinaryOperatorKind.Multiply] = "*",
        [BinaryOperatorKind.Divide] = "/",
        [BinaryOperatorKind.Remainder] = "%",
    }.ToImmutableDictionary();

    private static readonly ImmutableDictionary<BinaryOperatorKind, string> ComparisonOperatorTable = new Dictionary<BinaryOperatorKind, string>
    {
        [BinaryOperatorKind.LessThan] = "<",
        [BinaryOperatorKind.LessThanOrEqual] = "<=",
        [BinaryOperatorKind.GreaterThan] = ">",
        [BinaryOperatorKind.GreaterThanOrEqual] = ">=",
    }.ToImmutableDictionary();

    private static readonly ImmutableDictionary<BinaryOperatorKind, string> BooleanOperatorTable = new Dictionary<BinaryOperatorKind, string>
    {
        [BinaryOperatorKind.ConditionalAnd] = "&&",
        [BinaryOperatorKind.ConditionalOr] = "||",
        [BinaryOperatorKind.And] = "&&",
        [BinaryOperatorKind.Or] = "||",
        [BinaryOperatorKind.ExclusiveOr] = "!=",
    }.ToImmutableDictionary();

    // The name of the C#V implies operator. Its operator kind is not declared by the Roslyn assemblies that the library is built against, but by those of the C#V
    // compiler, which the caller uses to create the compilation.
    private const string ImpliesName = "Implies";
    private const string ImpliesOperator = "==>";

    /// <summary>
    /// Writes the translation of the operation of an expression.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="operation">The operation.</param>
    /// <exception cref="UnsupportedException">The expression is not supported.</exception>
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
            writer.WriteText(operation.ConstantValue.Value is null && (IsNullableValueType(operation.Type) || IsExternalValueType(operation.Type)) ? "NoValue" : FormatConstant(operation.ConstantValue.Value), ValueCounterpart);
            return;
        }

        switch (operation)
        {
            case ILocalReferenceOperation Local when LocalSubstitutionTable.TryGetValue(Local.Local, out string? Substitute):
                writer.WriteText(Substitute, ValueCounterpart);
                break;
            case ILocalReferenceOperation Local when IsTaskType(Local.Local.Type):
                throw CreateNotTaskExpression(operation);
            case ILocalReferenceOperation Local when IsBoxed(Local.Local):
                WriteRead(writer, Local, p => WriteBoxedVariable(p, Local));
                break;
            case ILocalReferenceOperation Local:
                writer.Write(GetLocalName(Local.Local), ValueCounterpart);
                break;

            // A sequence parameter is written as a source by TryWriteSequence, and has no other use.
            case IParameterReferenceOperation Parameter when IsSequenceParameter(Parameter.Parameter):
                throw CreateSequenceParameterUse(Parameter);
            case IParameterReferenceOperation Parameter when ParameterSubstitutionTable.TryGetValue(Parameter.Parameter, out DafnyWriter? Substitute):
                writer.Append(Substitute);
                break;
            case IParameterReferenceOperation Parameter:
                writer.Write(GetParameterName(Parameter.Parameter), ValueCounterpart);
                break;
            case IInstanceReferenceOperation when ThisReplacement is string Replacement:
                writer.WriteText(Replacement, ValueCounterpart);
                break;
            case IInstanceReferenceOperation when CurrentBody?.StructureValue is string StructureValue:
                writer.WriteText(StructureValue, ValueCounterpart);
                break;

            // In a type with invariants, this has the type of the trait or the datatype, which is converted to the subset type.
            case IInstanceReferenceOperation { Type: INamedTypeSymbol ThisType } when HasInvariants(ThisType):
                WriteInvariantConversion(writer, ThisType, ValueCounterpart, p => p.Write("this", ValueCounterpart));
                break;
            case IInstanceReferenceOperation:
                writer.Write("this", ValueCounterpart);
                break;
            case IFieldReferenceOperation Field:
                WriteFieldAccess(writer, Field);
                break;
            case IUnaryOperation { OperatorKind: UnaryOperatorKind.Hat } or IRangeOperation:
                throw UnsupportedException.Create(UnsupportedCode.RangeOrIndexFromEnd, $"The index or the range {operation.Syntax} is a value of type System.Index or System.Range.", operation.Syntax.GetLocation());
            case IUnaryOperation Old when IsOld(Old.OperatorKind):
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
                WriteDefaultValue(writer, Default.Type, Default);
                break;
            case IConversionOperation { IsTryCast: true } As:
                WriteAs(writer, As);
                break;
            case IArrayElementReferenceOperation Element when Element.Indices[0] is IRangeOperation:
                WriteArrayIndexOrRange(writer, Element);
                break;
            case IArrayElementReferenceOperation Element when IsIndexFromEnd(Element.Indices[0]):
                WriteRead(writer, Element, p => WriteArrayIndexOrRange(p, Element));
                break;
            case IImplicitIndexerReferenceOperation Indexer:
                WriteRead(writer, Indexer, p => WriteImplicitIndexer(p, Indexer));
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
                WriteRead(writer, Element, p => WriteArrayElement(p, Element));
                break;
            case IArrayCreationOperation ArrayCreation:
                WriteArrayCreation(writer, ArrayCreation);
                break;
            case ICollectionExpressionOperation Collection:
                WriteCollectionExpression(writer, Collection);
                break;
            case IConversionOperation { Operand: IDefaultValueOperation } DefaultConversion:
                WriteDefaultValue(writer, DefaultConversion.Type, DefaultConversion);
                break;
            case IConversionOperation Conversion:
                WriteConversion(writer, Conversion);
                break;
            case ICoalesceOperation Coalesce:
                WriteCoalesce(writer, Coalesce);
                break;
            case ITupleOperation Tuple:
                WriteTupleLiteral(writer, Tuple);
                break;
            case ITupleBinaryOperation TupleBinary:
                WriteTupleBinary(writer, TupleBinary);
                break;
            case ISwitchExpressionOperation SwitchExpression:
                WriteSwitchExpression(writer, SwitchExpression);
                break;
            case IIsTypeOperation IsType:
                WriteIsType(writer, IsType);
                break;
            case IIsPatternOperation IsPattern:
                WriteIsPattern(writer, IsPattern);
                break;
            case ITypeOfOperation TypeOf:
                WriteTypeOf(writer, TypeOf);
                break;
            case ICoalesceAssignmentOperation:
                throw UnsupportedException.Create(UnsupportedCode.NullCoalescingAssignment, $"The operator ??= in {operation.Syntax} is not supported.", operation.Syntax.GetLocation());
            case IAssignmentOperation or IIncrementOrDecrementOperation:
                throw UnsupportedException.Create(UnsupportedCode.AssignmentAsValue, $"The assignment {operation.Syntax} is used as a value.", operation.Syntax.GetLocation());
            case IAwaitOperation Await:
                WriteAwait(writer, Await);
                break;
            case IOperation StackAlloc when IsStackAlloc(StackAlloc):
                WriteStackAlloc(writer, StackAlloc);
                break;
            default:
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedExpression, $"The expression {operation.Syntax} is not supported.", operation.Syntax.GetLocation());
        }
    }

    // A read of a field, hoisted when the expression contains a hoisted call. string.Empty is translated as the constant "".
    private void WriteFieldAccess(DafnyWriter writer, IFieldReferenceOperation field)
    {
        if (IsTupleElement(field.Field))
        {
            WriteTupleElement(writer, field);
            return;
        }

        if (field.Field.IsStatic && field.Field.Name == nameof(string.Empty) && field.Field.ContainingType.SpecialType == SpecialType.System_String)
        {
            writer.WriteText("StringLiteral([])", Counterpart.Of(field.Syntax));
            return;
        }

        WriteRead(writer, field, p => WriteFieldReference(p, field));
    }

    // <<receiver>>.<<#name>>, or <<#name>> for a field of this, and <<#stateFunction>>().<<#name>> for a static field. A receiver of a type parameter type is
    // converted to the class that declares the field.
    private void WriteFieldReference(DafnyWriter writer, IFieldReferenceOperation field)
    {
        Counterpart NameCounterpart = field.Syntax is MemberAccessExpressionSyntax Access ? Counterpart.Of(Access.Name) : Counterpart.Of(field.Syntax);
        IFieldSymbol Field = ToSourceSymbol(field.Field.OriginalDefinition);

        if (Field.IsStatic && !Field.ContainingType.DeclaringSyntaxReferences.IsEmpty)
        {
            RequireType(Field.ContainingType);
            WriteStaticFieldAccess(writer, Field, NameCounterpart);
            return;
        }

        if (Field.ContainingType.DeclaringSyntaxReferences.IsEmpty)
            throw UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, $"The field {Field.ToDisplayString()} has no source, and is not declared in the CAWD framework.", field.Syntax.GetLocation(), Field);

        RequireType(Field.ContainingType);

        switch (field.Instance)
        {
            case IInstanceReferenceOperation when ThisReplacement is string Replacement:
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
                writer.Write(GetTypeName(Field.ContainingType, IdentifierKind.Trait, Instance.Syntax.GetLocation()), InstanceCounterpart);
                WriteTypeArguments(writer, field.Field.ContainingType, InstanceCounterpart, Instance.Syntax.GetLocation());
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

        writer.Write(GetFieldName(Field), NameCounterpart);
    }

    // The default value of a type, written default or default(T), as for a field without initializer.
    private void WriteDefaultValue(DafnyWriter writer, ITypeSymbol? type, IOperation operation)
    {
        if (type is null || !HasDefault(type))
            throw UnsupportedException.Create(UnsupportedCode.StructureWithoutDefault, $"The type {type?.ToDisplayString()} of {operation.Syntax} has no default value.", operation.Syntax.GetLocation());

        WriteDefault(writer, type, Counterpart.Of(operation.Syntax));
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
            WriteOperatorCall(writer, conversion, ConversionMethod, [conversion.Operand], Counterpart.Of(conversion.Syntax));
            return;
        }

        if (!conversion.IsImplicit)
        {
            WriteCast(writer, conversion);
            return;
        }

        if (conversion.Operand is IInterpolatedStringOperation && Destination?.SpecialType != SpecialType.System_String)
            throw UnsupportedException.Create(UnsupportedCode.InterpolatedString, $"The interpolated string {conversion.Operand.Syntax} is converted to {Destination?.ToDisplayString()}.", ConversionLocation);

        if (Conversion.IsIdentity || (Source is not null && Destination is not null && IsSameIgnoringTupleNames(Source, Destination)))
        {
            if (Source is not null && Destination is not null && HasDifferentNestedAnnotations(Source, Destination, ConversionLocation))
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

            CheckFollowedBase(Destination, Source, $"The value {conversion.Operand.Syntax}", ConversionLocation);
            WriteValue(writer, conversion.Operand);
        }
        else if (Conversion.IsNullable && Source is not null && Destination is not null && IsNullableOf(Destination, Source))
        {
            WriteHasValue(writer, conversion.Operand, Counterpart.Of(conversion.Syntax));
        }
        else if (Conversion.IsNumeric && Source is not null && Destination is not null && IsFloatType(Destination) && (IsNumericSource(Source) || IsFloatType(Source)))
        {
            WriteToFloat(writer, conversion.Operand, Source, Destination, Counterpart.Of(conversion.Operand.Syntax));
        }
        else if (Conversion.IsNumeric && Source is not null && Destination is not null && IsNumericSource(Source) && IsIntegerType(Destination))
        {
            WriteNumericConversion(writer, p => WriteValue(p, conversion.Operand), Source, Destination, Counterpart.Of(conversion.Operand.Syntax));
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

        if (operation.Type is ITypeSymbol Source && !IsTaskType(Source) && GetTargetType(operation) is ITypeSymbol Destination && Source.Equals(Destination, SymbolEqualityComparer.Default) && HasDifferentNestedAnnotations(Source, Destination, ValueLocation))
            throw UnsupportedException.Create(UnsupportedCode.NullableAnnotationConversion, $"The value {operation.Syntax} is converted from {Source.ToDisplayString()} to {Destination.ToDisplayString()}, which differ in the nullable annotations of their type arguments or elements.", ValueLocation);
    }

    // The type of the variable, parameter, field, property or return value that receives a value, if any.
    private static ITypeSymbol? GetTargetType(IOperation operation)
        => operation.Parent switch
        {
            IReturnOperation Return when Return.ReturnedValue == operation => operation.SemanticModel?.GetEnclosingSymbol(operation.Syntax.SpanStart) is IMethodSymbol Method ? GetReturnValueType(Method) : null,
            IVariableInitializerOperation { Parent: IVariableDeclaratorOperation Declarator } => Declarator.Symbol.Type,
            IArgumentOperation Argument => Argument.Parameter?.Type,
            ISimpleAssignmentOperation Assignment when Assignment.Value == operation => Assignment.Target.Type,
            IFieldInitializerOperation Field => Field.InitializedFields.FirstOrDefault()?.Type,
            IPropertyInitializerOperation Property => Property.InitializedProperties.FirstOrDefault()?.Type,
            _ => null,
        };

    // Dafny type parameters are invariant: types that differ in the nullable annotations of their type arguments or elements, at any depth, are different Dafny
    // types. The annotation of the type itself, such as string and string?, gives a subset type, to which a value converts.
    private bool HasDifferentNestedAnnotations(ITypeSymbol source, ITypeSymbol destination, Location location)
        => !source.Equals(destination, SymbolEqualityComparer.IncludeNullability) &&
           GetDafnyTypeText(source.WithNullableAnnotation(NullableAnnotation.NotAnnotated), location) != GetDafnyTypeText(destination.WithNullableAnnotation(NullableAnnotation.NotAnnotated), location);

    private string GetDafnyTypeText(ITypeSymbol type, Location location)
    {
        DafnyWriter Writer = new();

        WriteType(Writer, type, Counterpart.Approximate, location);
        return Writer.Text;
    }

    // A reference conversion to a generic type that the source reaches only with other type arguments relies on the variance of that type.
    private static bool IsVarianceConversion(ITypeSymbol source, ITypeSymbol destination)
        => source is INamedTypeSymbol NamedSource &&
           destination is INamedTypeSymbol { IsGenericType: true } Named &&
           !NamedSource.Equals(Named, SymbolEqualityComparer.Default) &&
           !GetNetBases(NamedSource).Any(p => p.Equals(Named, SymbolEqualityComparer.Default));

    private static bool IsNumericSource(ITypeSymbol type)
        => IsIntegerType(type) || type.SpecialType == SpecialType.System_Char;

    // (<<expression>> as <<type>>), or the expression alone if both types have the same Dafny type.
    private void WriteNumericConversion(DafnyWriter writer, Action<DafnyWriter> value, ITypeSymbol source, ITypeSymbol destination, Counterpart counterpart)
    {
        Location NoLocation = Location.None;

        if (TryGetSpecialTypeName(source, NoLocation, out string? SourceName) && TryGetSpecialTypeName(destination, NoLocation, out string? DestinationName) && SourceName == DestinationName)
        {
            value(writer);
            return;
        }

        writer.Write("(", counterpart);
        value(writer);
        writer.WriteText(" as ", counterpart);
        WriteType(writer, destination, counterpart, NoLocation);
        writer.Write(")", counterpart);
    }

    // !<<operand>> on bool, -<<operand>> on int, long and nint, and <<operand>> for +.
    private void WriteUnary(DafnyWriter writer, IUnaryOperation unary)
    {
        Counterpart OperatorCounterpart = GetOperatorCounterpart(unary);
        ITypeSymbol? Type = unary.Operand.Type;
        Location UnaryLocation = unary.Syntax.GetLocation();

        if (unary.IsLifted)
        {
            WriteLiftedUnary(writer, unary);
            return;
        }

        if (unary.OperatorMethod is IMethodSymbol UnaryMethod)
        {
            WriteOperatorCall(writer, unary, UnaryMethod, [unary.Operand], OperatorCounterpart);
            return;
        }

        if (TryWriteFloatUnary(writer, unary))
            return;

        if (unary.OperatorKind == UnaryOperatorKind.BitwiseNegation)
        {
            WriteBitNot(writer, unary);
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
        else if (unary.OperatorKind != UnaryOperatorKind.Plus || Type is null || !IsIntegerType(Type))
        {
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedOperator, $"The operator of {unary.Syntax} is not supported.", UnaryLocation);
        }

        WriteValue(writer, unary.Operand);
    }

    private void WriteBinary(DafnyWriter writer, IBinaryOperation binary)
    {
        Location BinaryLocation = binary.Syntax.GetLocation();
        ITypeSymbol? Type = binary.LeftOperand.Type;

        if ((binary.OperatorKind is BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.ConditionalOr || IsImplies(binary.OperatorKind)) && IsHoistedOperand(binary.RightOperand))
        {
            WriteHoistedLogical(writer, binary);
            return;
        }

        if (binary.IsLifted)
        {
            WriteLiftedBinary(writer, binary);
            return;
        }

        if (TryWriteFloatBinary(writer, binary))
            return;

        // The comparisons of mpq_t and mpz_t are their operators, with the order of null of MpfrDotNet, and the overload that C# chooses.
        if (binary.OperatorMethod is IMethodSymbol ExternalMethod && IsExternalValueMember(ExternalMethod))
        {
            WriteOperatorCall(writer, binary, ExternalMethod, [binary.LeftOperand, binary.RightOperand], GetOperatorCounterpart(binary));
            return;
        }

        if (binary.OperatorKind is BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals)
        {
            WriteEqualityOperator(writer, binary);
            return;
        }

        if (binary.OperatorKind == BinaryOperatorKind.Add && (IsString(binary.LeftOperand) || IsString(binary.RightOperand)))
        {
            WriteStringFunction(writer, binary, ConcatName);
            return;
        }

        if (binary.OperatorMethod is IMethodSymbol BinaryMethod)
        {
            WriteOperatorCall(writer, binary, BinaryMethod, [binary.LeftOperand, binary.RightOperand], GetOperatorCounterpart(binary));
            return;
        }

        if (TryWriteBitwiseOrEnum(writer, binary))
            return;

        if (GetDafnyOperator(binary.OperatorKind, Type) is not string Operator)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedOperator, $"The operator of {binary.Syntax} is not supported.", BinaryLocation);

        if (Type is not null)
            CheckDivision(binary.OperatorKind, Type, BinaryLocation);

        bool IsAbandoned = false;

        WriteBinaryOperation(writer, binary, p => WriteSibling(ref IsAbandoned, () => WriteValue(p, binary.LeftOperand)), Operator, p => WriteSibling(ref IsAbandoned, () => WriteValue(p, binary.RightOperand)));
        ThrowIfAbandoned(IsAbandoned);
    }

    // Arithmetic operators apply to integer types, ordered comparisons to integer types and enums, and logical operators to bool. The implies operator applies only to bool.
    private static string? GetDafnyOperator(BinaryOperatorKind kind, ITypeSymbol? type)
        => type is null ? null
            : IsIntegerType(type) && ArithmeticOperatorTable.TryGetValue(kind, out string? Arithmetic) ? Arithmetic
            : (IsIntegerType(type) || type.TypeKind == TypeKind.Enum) && ComparisonOperatorTable.TryGetValue(kind, out string? Comparison) ? Comparison
            : type.SpecialType == SpecialType.System_Boolean && BooleanOperatorTable.TryGetValue(kind, out string? Boolean) ? Boolean
            : type.SpecialType == SpecialType.System_Boolean && IsImplies(kind) ? ImpliesOperator
            : null;

    private static bool IsImplies(BinaryOperatorKind kind)
        => string.Equals(kind.ToString(), ImpliesName, StringComparison.Ordinal);

    // (<<left>> <<operator>> <<right>>), where the parentheses have the whole expression as their counterpart.
    private static void WriteBinaryOperation(DafnyWriter writer, IOperation operation, Action<DafnyWriter> left, string dafnyOperator, Action<DafnyWriter> right)
    {
        Counterpart WholeCounterpart = Counterpart.Of(operation.Syntax);

        writer.Write("(", WholeCounterpart);
        left(writer);
        writer.WriteSpace();
        writer.Write(dafnyOperator, GetOperatorCounterpart(operation));
        writer.WriteSpace();
        right(writer);
        writer.Write(")", WholeCounterpart);
    }

    // / and % are supported on unsigned integer types only, since Dafny division rounds differently for negative operands.
    private static void CheckDivision(BinaryOperatorKind kind, ITypeSymbol type, Location location)
    {
        if (kind is BinaryOperatorKind.Divide or BinaryOperatorKind.Remainder && type.SpecialType is SpecialType.System_SByte or SpecialType.System_Int16 or SpecialType.System_Int32 or SpecialType.System_Int64 or SpecialType.System_IntPtr)
            throw UnsupportedException.Create(UnsupportedCode.SignedDivision, $"The operator {(kind == BinaryOperatorKind.Divide ? "/" : "%")} is applied to the signed type {type.ToDisplayString()}.", location);
    }

    // == and != compare according to the type of the operands: integers, bool, enums and references directly, strings, records and structures with their equality function.
    private void WriteEqualityOperator(DafnyWriter writer, IBinaryOperation binary)
    {
        if (IsFuncType(StripReferenceConversion(binary.LeftOperand).Type) || IsFuncType(StripReferenceConversion(binary.RightOperand).Type))
            throw UnsupportedException.Create(UnsupportedCode.FunctionComparison, $"The operator of {binary.Syntax} compares a Func value.", binary.Syntax.GetLocation());

        if (IsActionComparison(binary))
            throw UnsupportedException.Create(UnsupportedCode.FunctionComparison, $"The operator of {binary.Syntax} compares two action values.", binary.Syntax.GetLocation());

        if (TryWriteNullableNullComparison(writer, binary) || TryWriteConditionNullComparison(writer, binary))
            return;

        Location BinaryLocation = binary.Syntax.GetLocation();
        IOperation Left = StripReferenceConversion(binary.LeftOperand);
        IOperation Right = StripReferenceConversion(binary.RightOperand);
        ITypeSymbol? Type = binary.OperatorMethod?.Parameters[0].Type ?? Left.Type ?? Right.Type;
        bool IsEquals = binary.OperatorKind == BinaryOperatorKind.Equals;

        if (Type?.SpecialType == SpecialType.System_String)
        {
            if (IsNullComparison(Left, Right))
                CheckNullComparison(binary, Left, Right);

            WriteStringFunction(writer, binary, IsEquals ? EqualityOperatorName : InequalityOperatorName);
            return;
        }

        if (Type is null)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedOperator, $"The operator of {binary.Syntax} is not supported.", BinaryLocation);

        CheckEqualityOperands(binary, Left, Right, Type);

        bool IsDirect = Type is ITypeParameterSymbol or IArrayTypeSymbol || (Type is INamedTypeSymbol Named && (IsSimpleEquality(Named) || IsReferenceEquality(Named)));

        if (IsDirect)
        {
            WriteBinaryOperation(writer, binary, p => WriteValue(p, Left), IsEquals ? "==" : "!=", p => WriteValue(p, Right));
            return;
        }

        if (Type.IsTupleType || Type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
            throw new InvalidOperationException($"The comparison {binary.Syntax} of tuples or nullable value types is translated before.");

        if (!IsEquals)
            writer.Write("!", GetOperatorCounterpart(binary));

        WriteEquality(writer, Type, p => WriteValue(p, Left), p => WriteValue(p, Right), GetOperatorCounterpart(binary), BinaryLocation);
    }

    // C# compares references as object, so the operands are taken before their conversion to object.
    private static IOperation StripReferenceConversion(IOperation operand)
        => operand is IConversionOperation { IsImplicit: true } Conversion && (Conversion.Conversion.IsReference || Conversion.Conversion.IsIdentity || Conversion.Operand.Type is null)
            ? StripReferenceConversion(Conversion.Operand)
            : operand;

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

        if (!IsEqualitySupported(type) || left.Type is not ITypeSymbol LeftType || right.Type is not ITypeSymbol RightType || !(IsSameOrBase(LeftType, RightType) || IsSameOrBase(RightType, LeftType)))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedOperator, $"The operator of {binary.Syntax} is not supported.", BinaryLocation);
    }

    // In a contract condition, a comparison with null of a value whose type cannot be null is the constant that it always gives: the condition states what the
    // translation already assumes.
    private static bool TryWriteConditionNullComparison(DafnyWriter writer, IBinaryOperation binary)
    {
        IOperation Left = StripImplicitConversion(binary.LeftOperand);
        IOperation Right = StripImplicitConversion(binary.RightOperand);

        if (!Counterpart.IsConditionTree(binary.Syntax.SyntaxTree) || !IsNullComparison(Left, Right))
            return false;

        IOperation Other = Left.Type is null ? Right : Left;

        if (Other.Type is null || !IsNeverNull(GetDeclaredType(Other)))
            return false;

        writer.Write(binary.OperatorKind == BinaryOperatorKind.Equals ? "false" : "true", Counterpart.Of(binary.Syntax));
        return true;
    }

    // Whether a type is a reference type or a type parameter, whose values cannot be null in the translation.
    private static bool IsNeverNull(ITypeSymbol type)
        => !type.IsValueType && !CanBeNull(type);

    // Whether an operand of an equality is the null literal.
    private static bool IsNullComparison(IOperation left, IOperation right)
        => left.Type is null || right.Type is null;

    // A comparison with null is supported only if the other operand has a type that can be null.
    private static void CheckNullComparison(IBinaryOperation binary, IOperation left, IOperation right)
    {
        IOperation Other = left.Type is null ? right : left;

        if (Other.Type is null || !CanBeNull(Other.Type))
            throw UnsupportedException.Create(UnsupportedCode.NullComparison, $"The value {Other.Syntax} is compared with null, but its type cannot be null.", binary.Syntax.GetLocation());
    }

    // Whether a type is another type or one of its bases, directly or indirectly.
    private static bool IsSameOrBase(ITypeSymbol type, ITypeSymbol other)
        => other.Equals(type, SymbolEqualityComparer.Default) ||
           (other.BaseType is INamedTypeSymbol Base && IsSameOrBase(type, Base)) ||
           other.AllInterfaces.Contains(type, SymbolEqualityComparer.Default);

    // A value of a type converts to a base class or an interface of that type in Dafny only if the type follows it: a type declared in the framework only
    // extends the bases that the manifest declares for it, directly or through the declared types (see the Expressions section of the specification).
    private void CheckFollowedBase(ITypeSymbol baseType, ITypeSymbol type, string subject, Location location)
    {
        if (baseType is not INamedTypeSymbol Base ||
            type is not INamedTypeSymbol Derived ||
            SymbolEqualityComparer.Default.Equals(Base.OriginalDefinition, Derived.OriginalDefinition) ||
            !IsSameOrBase(Base, Derived) ||
            framework.IsFollowed(Derived, Base))
        {
            return;
        }

        string DerivedName = Derived.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString();
        string BaseName = Base.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString();

        throw UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, $"{subject} relies on the conversion of {DerivedName} to {BaseName}, which {DerivedName} doesn't derive from in the CAWD framework.", location);
    }

    private static bool IsString(IOperation operand)
        => StripReferenceConversion(operand).Type?.SpecialType == SpecialType.System_String;

    private static bool IsStringOperand(IOperation operand)
        => StripReferenceConversion(operand).Type is null or { SpecialType: SpecialType.System_String };

    // <<#string>>.<<#name>>(<<left>>, <<right>>), with a framework function of System.String.
    private void WriteStringFunction(DafnyWriter writer, IBinaryOperation binary, string functionName)
    {
        Location BinaryLocation = binary.Syntax.GetLocation();
        IOperation Left = StripReferenceConversion(binary.LeftOperand);
        IOperation Right = StripReferenceConversion(binary.RightOperand);

        if (!IsStringOperand(Left) || !IsStringOperand(Right))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedOperator, $"The operator of {binary.Syntax} has an operand that is not a string.", BinaryLocation);

        INamedTypeSymbol StringType = (INamedTypeSymbol)(Left.Type ?? Right.Type ?? throw new InvalidOperationException("Both operands are null."));

        WriteStringFunction(writer, StringType, functionName, p => WriteValue(p, Left), p => WriteValue(p, Right), GetOperatorCounterpart(binary), BinaryLocation, binary.Syntax.ToString());
    }

    /// <summary>
    /// Writes <c>&lt;&lt;#string&gt;&gt;.&lt;&lt;#name&gt;&gt;(&lt;&lt;left&gt;&gt;, &lt;&lt;right&gt;&gt;)</c>, a call of a framework function of <c>System.String</c> with two strings.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="stringType">The type <c>System.String</c>.</param>
    /// <param name="functionName">The name of the function, such as <c>op_Equality</c>.</param>
    /// <param name="left">Writes the left operand.</param>
    /// <param name="right">Writes the right operand.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    /// <param name="location">The location reported if the function is not declared in the framework.</param>
    /// <param name="description">The C# expression, for the message reported if the function is not declared.</param>
    /// <exception cref="UnsupportedException">The framework doesn't declare the function.</exception>
    private void WriteStringFunction(DafnyWriter writer, INamedTypeSymbol stringType, string functionName, Action<DafnyWriter> left, Action<DafnyWriter> right, Counterpart counterpart, Location location, string description)
    {
        if (FindStringFunction(stringType, functionName) is not IMethodSymbol Function || !framework.IsFunction(Function, out _))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedOperator, $"The operator of {description} needs the framework function {functionName}(System.String,System.String).", location);

        WriteFunctionEquality(writer, stringType, Function, left, right, counterpart, location);
    }

    // The static method of System.String with this name and two string parameters, such as op_Equality or Concat.
    private static IMethodSymbol? FindStringFunction(INamedTypeSymbol stringType, string functionName)
        => stringType.GetMembers(functionName).OfType<IMethodSymbol>().FirstOrDefault(p => p.IsStatic && p.Parameters.Length == 2 && p.Parameters.All(q => q.Type.SpecialType == SpecialType.System_String));

    // (if <<condition>> then <<whenTrue>> else <<whenFalse>>), or a temporary variable assigned in the branches of an if statement if a branch contains hoisted parts.
    private void WriteConditional(DafnyWriter writer, IConditionalOperation conditional)
    {
        if (conditional.WhenFalse is null || conditional.Syntax is not ConditionalExpressionSyntax Syntax)
            throw new InvalidOperationException($"The conditional operation {conditional.Syntax} is not an expression.");

        Counterpart WholeCounterpart = Counterpart.Of(Syntax);

        if (IsHoistedOperand(conditional.WhenTrue) || IsHoistedOperand(conditional.WhenFalse))
        {
            WriteHoistedConditional(writer, conditional, Syntax);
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
