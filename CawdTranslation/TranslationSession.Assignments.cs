namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates expression statements: assignments, increments, decrements, calls, creations, assertions and argument guards (see the Expression Statement, Assertions and Argument Guards sections of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    // The prefixes of property targets accessed through base, whose virtual or overriding accessors are called with their implementation method.
    private readonly HashSet<DafnyWriter> BasePrefixSet = [];

    // The translated index of the element access targets, by the prefix of their collection.
    private readonly Dictionary<DafnyWriter, DafnyWriter> IndexerArgumentTable = [];

    private void WriteExpressionStatement(BodyContext context, IOperation operation, Counterpart semicolon)
    {
        DafnyWriter Writer = context.Writer;

        switch (operation)
        {
            // In the static constructor, a readonly static field, or the backing field of a get-only static auto-property, is a const field: its value is only evaluated.
            case ISimpleAssignmentOperation Discard when Discard.Target is IDiscardOperation || (context.Method.MethodKind == MethodKind.StaticConstructor && IsConstStaticTarget(Discard.Target)):
                DafnyWriter Value = Hoister.TranslateValue(context, Discard.Value, isDirect: true);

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
                Tuples.WriteDeconstruction(context, Deconstruction);
                break;
            case IInvocationOperation Invocation when MemberRules.IsExternalValueDispose(Invocation):
                WriteExternalValueDispose(context, Invocation, semicolon);
                break;
            case IInvocationOperation Invocation when MemberRules.IsDebugAssert(Invocation.TargetMethod):
                WriteAssertion(context, Invocation);
                BodyText.EndStatement(Writer, semicolon);
                break;
            case IInvocationOperation Invocation when GuardRules.IsArgumentGuard(Invocation.TargetMethod):
                if (Guards.WriteArgumentGuard(context, Invocation))
                    BodyText.EndStatement(Writer, semicolon);

                break;
            case IConditionalAccessOperation { WhenNotNull: IAssignmentOperation } Assigned:
                throw UnsupportedException.Create(UnsupportedCode.NullConditional, $"The null-conditional operator in {Assigned.Syntax} is the target of an assignment.", Assigned.Syntax.GetLocation());
            case IConditionalAccessOperation ConditionalAccess:
                WriteConditionalStatement(context, ConditionalAccess, semicolon);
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

    // <<call>>; for a method that returns void, and var _ := <<call>>; otherwise. A call of a method that can throw and returns void gives only its hoisted statements.
    private void WriteCallStatement(BodyContext context, IOperation operation, Counterpart semicolon)
    {
        DafnyWriter Value = Hoister.TranslateValue(context, operation, isDirect: true);

        if (Value.IsEmpty)
            return;

        if (operation.Type?.SpecialType != SpecialType.System_Void)
            context.Writer.WriteText("var _ := ", Counterpart.Of(operation.Syntax));

        context.Writer.Append(Value);
        BodyText.EndStatement(context.Writer, semicolon);
    }

    // <<target>> := <<value>>;, or the call of the set accessor of a property.
    private void WriteAssignment(BodyContext context, ISimpleAssignmentOperation assignment, Counterpart semicolon)
    {
        DafnyWriter? Variable = TranslateTarget(context, assignment.Target, out DafnyWriter Prefix, out IPropertySymbol? Property);

        // In a constructor of a structure, the assignment of an auto-property bypasses its accessor: the value is then not direct, since the asserts of the
        // preconditions of the accessor use it.
        ISymbol? Bypassed = assignment.Target is IPropertyReferenceOperation Local && Fields.IsStructureLocal(Local) ? Local.Property.OriginalDefinition : null;
        bool HasAsserts = Bypassed is not null && Conditions.GetBypassedPreconditions(Bypassed).Count > 0;
        DafnyWriter Value = Hoister.TranslateValue(context, assignment.Value, isDirect: Variable is not null && !HasAsserts);

        if (Bypassed is not null)
            Contracts.WriteBypassedAsserts(context.Writer, Bypassed, Value);

        WriteStore(context, Variable, Prefix, Property, Value, OperatorRules.GetOperatorCounterpart(assignment), semicolon);
    }

    /// <summary>
    /// Translates the target of an assignment: a local variable, an out or ref parameter, a field that is not readonly, or a property with a set accessor.
    /// A receiver that is not this, a parameter or a local variable is hoisted into a temporary variable, so that it is evaluated once and first.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="target">The target.</param>
    /// <param name="prefix">The receiver of a property followed by a dot, or the prefix of a static property.</param>
    /// <param name="property">The property, or <see langword="null"/> if the target is a variable or a field.</param>
    /// <returns>The translated variable or field, or <see langword="null"/> for a property.</returns>
    private DafnyWriter? TranslateTarget(BodyContext context, IOperation target, out DafnyWriter prefix, out IPropertySymbol? property)
    {
        Location TargetLocation = target.Syntax.GetLocation();
        Counterpart TargetCounterpart = Counterpart.Of(target.Syntax);

        prefix = new();
        property = null;

        switch (target)
        {
            case ILocalReferenceOperation BoxedLocal when Boxed.IsBoxed(BoxedLocal.Local):
                DafnyWriter BoxedTarget = new();

                Fields.WriteBoxedVariable(BoxedTarget, BoxedLocal);
                return BoxedTarget;
            case ILocalReferenceOperation:
                break;
            case IParameterReferenceOperation Parameter when !DeclarationRules.IsReferenceParameter(Parameter.Parameter):
                throw UnsupportedException.Create(UnsupportedCode.ParameterAssignment, $"The parameter {Parameter.Parameter.Name} is assigned.", TargetLocation);
            case IParameterReferenceOperation:
                break;
            case IFieldReferenceOperation Field when MemberRules.IsTupleElement(Field.Field):
                throw UnsupportedException.Create(UnsupportedCode.TupleElementAssignment, $"The tuple element {target.Syntax} is assigned.", TargetLocation);
            case IFieldReferenceOperation Field when Fields.IsStructureLocal(Field):
                break;
            case IPropertyReferenceOperation Property when Fields.IsStructureLocal(Property):
                DafnyWriter Local = new();

                Local.Write(Names.GetFieldName(Property.Property.OriginalDefinition), TargetCounterpart);
                return Local;
            case IFieldReferenceOperation { Field.IsReadOnly: true } Field:
                throw UnsupportedException.Create(UnsupportedCode.ReadonlyFieldAssignment, $"The readonly field {Field.Field.Name} is assigned outside the first phase of a constructor.", TargetLocation);
            case IFieldReferenceOperation { Instance.Type: ITypeParameterSymbol } Field:
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedAssignmentTarget, $"The field {Field.Field.Name} is assigned through a value of a type parameter type.", TargetLocation);
            case IFieldReferenceOperation { Instance: null or IInstanceReferenceOperation or IParameterReferenceOperation or ILocalReferenceOperation }:
                break;
            case IFieldReferenceOperation { Instance: IOperation Instance } Field:
                DafnyWriter Receiver = Hoister.WriteValueTemporary(context, Hoister.TranslateValue(context, Instance, isDirect: true), Instance.Type ?? Field.Field.ContainingType, Counterpart.Of(Instance.Syntax), TargetLocation);
                DafnyWriter Hoisted = new();

                Hoisted.Append(Receiver);
                Hoisted.Write(".", TargetCounterpart);
                Hoisted.Write(Names.GetFieldName(Field.Field.OriginalDefinition), TargetCounterpart);
                return Hoisted;
            case IPropertyReferenceOperation Property:
                property = Property.Property;
                prefix = TranslatePropertyPrefix(context, Property);
                return null;
            case IArrayElementReferenceOperation Element:
                return Arrays.TranslateArrayElementTarget(context, Element);
            default:
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedAssignmentTarget, $"The target {target.Syntax} is not supported.", TargetLocation);
        }

        DafnyWriter Fragment = new();

        if (target is IFieldReferenceOperation Reference)
            Fields.WriteFieldReference(Fragment, Reference);
        else
            WriteValue(Fragment, target);

        return Fragment;
    }

    // The receiver of a property that is assigned, followed by a dot, hoisted if it is not this, a parameter or a local variable.
    private DafnyWriter TranslatePropertyPrefix(BodyContext context, IPropertyReferenceOperation property)
    {
        Location TargetLocation = property.Syntax.GetLocation();
        Counterpart NameCounterpart = CounterpartRules.GetCallNameCounterpart(property.Syntax);
        IPropertySymbol Property = property.Property;
        DafnyWriter Prefix = new();

        // The indexer of a writable span has no set accessor: it returns a reference to the element, which is written with SetItem.
        bool IsSpanElement = MemberRules.IsWritableSpanElement(Property);

        if (!IsSpanElement && (Property.SetMethod is null || Property.SetMethod.IsInitOnly))
            throw UnsupportedException.Create(UnsupportedCode.ReadonlyFieldAssignment, $"The property {Property.Name} is assigned outside the first phase of a constructor.", TargetLocation);

        if (DeclarationRules.IsExtensionMember(Property))
            return TranslateExtensionPropertyPrefix(context, property);

        if (Property.IsIndexer && property.Arguments.Length != 1)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedElementAccess, $"The element access {property.Syntax} is not supported.", TargetLocation);

        if (Property.SetMethod is IMethodSymbol Setter)
            Parts.CheckExternalReceiver(property.Instance?.Type, Setter, TargetLocation);

        if (Property.IsStatic)
        {
            Parts.WriteStaticPrefix(Prefix, Property.ContainingType, NameCounterpart, TargetLocation);
        }
        else if (property.Instance is null or IInstanceReferenceOperation or IParameterReferenceOperation or ILocalReferenceOperation)
        {
            WriteReceiver(Prefix, property.Instance, Property.ContainingType, NameCounterpart, out bool IsBase);

            if (IsBase)
                _ = BasePrefixSet.Add(Prefix);
        }
        else
        {
            Prefix.Append(Hoister.WriteValueTemporary(context, Hoister.TranslateValue(context, property.Instance, isDirect: true), property.Instance.Type ?? Property.ContainingType, Counterpart.Of(property.Instance.Syntax), TargetLocation));
            Prefix.Write(".", NameCounterpart);
        }

        // The index of an element access is evaluated after the collection, and once, as an array index.
        if (Property.IsIndexer)
            IndexerArgumentTable[Prefix] = Arrays.TranslateTargetPart(context, property.Arguments[0].Value);

        return Prefix;
    }

    // The name of an accessor of a property target: the implementation method of a virtual or overriding accessor accessed through base, and the accessor
    // method otherwise.
    private string GetAccessorName(IMethodSymbol accessor, DafnyWriter prefix, Location location)
        => DeclarationRules.IsExtensionMember(accessor) ? Names.GetName(IdentifierKind.Method, Identifiers.GetSignature(DeclarationRules.GetExtensionImplementation(accessor)), accessor.Name, location) :
           (BasePrefixSet.Contains(prefix) && (accessor.IsVirtual || accessor.IsOverride)) || AnnotationSignatures.CallsAnnotationImplementation(accessor) ? Names.GetName(IdentifierKind.ImplementationMethod, Identifiers.GetMemberId(accessor.OriginalDefinition), accessor.Name, location) :
           Names.GetName(IdentifierKind.Method, Identifiers.GetSignature(Names.GetRootMethod(accessor.OriginalDefinition)), accessor.Name, location);

    // (<<value>>), preceded by the receiver of an extension property target, or by the index of an element access.
    private void WriteAccessorArguments(DafnyWriter writer, DafnyWriter prefix, DafnyWriter? value, Counterpart counterpart)
    {
        bool HasReceiver = ExtensionReceiverTable.TryGetValue(prefix, out DafnyWriter? Receiver) || IndexerArgumentTable.TryGetValue(prefix, out Receiver);

        writer.Write("(", counterpart);

        if (Receiver is not null)
            writer.Append(Receiver);

        if (value is not null)
        {
            if (HasReceiver)
                writer.WriteText(", ", counterpart);

            writer.Append(value);
        }

        writer.Write(")", counterpart);
    }

    // The value of a target, read in the translation of a compound assignment, an increment or a decrement: the call of the get accessor of a property.
    // A get accessor that is not a pure getter is called into a temporary variable, with its exception exit if it can throw.
    private DafnyWriter ReadTarget(BodyContext context, DafnyWriter? variable, DafnyWriter prefix, IPropertySymbol? property, Counterpart counterpart, Location location)
    {
        if (variable is not null)
            return variable;

        IMethodSymbol Getter = property?.GetMethod ?? throw new InvalidOperationException("The property has no get accessor.");

        // An element that is read is an element access, which is supported only through a framework function.
        if (property.IsIndexer && !Members.IsFrameworkFunction(Getter))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedElementAccess, $"The element of {property.ContainingType.ToDisplayString()} is read, but its get accessor is not a framework function.", location);

        DafnyWriter Read = new();

        Read.Append(prefix);
        Read.Write(GetAccessorName(Getter, prefix, location), counterpart);
        WriteAccessorTypeArguments(Read, Getter, counterpart, location);
        WriteAccessorArguments(Read, prefix, value: null, counterpart);

        if (property.IsIndexer || Analysis.IsPureGetterRead(Getter))
            return Read;

        IMethodSymbol Resolved = Members.ResolveMember(Getter, location);

        return Analysis.CanThrow(Resolved)
            ? Parts.WriteThrowingCall(context, Getter.ReturnType, Read, counterpart)
            : Hoister.WriteValueTemporary(context, Read, Getter.ReturnType, counterpart, location);
    }

    // <<variable>> := <<value>>;, or <<prefix>><<#setName>>(<<value>>); for a property, hoisted if the set accessor can throw.
    private void WriteStore(BodyContext context, DafnyWriter? variable, DafnyWriter prefix, IPropertySymbol? property, DafnyWriter value, Counterpart operatorCounterpart, Counterpart semicolon)
    {
        DafnyWriter Writer = context.Writer;

        if (variable is not null)
        {
            Writer.Append(variable);
            Writer.WriteText(" := ", operatorCounterpart);
            Writer.Append(value);
            BodyText.EndStatement(Writer, semicolon);
            return;
        }

        DafnyWriter Call = new();

        // <<span>>.SetItem(<<index>>, <<value>>), the write through the reference that the indexer of a writable span returns.
        if (property is not null && MemberRules.IsWritableSpanElement(property))
        {
            Call.Append(prefix);
            Call.Write(SpanWriter.SetItemName, operatorCounterpart);
            WriteAccessorArguments(Call, prefix, value, operatorCounterpart);
            Writer.Append(Call);
            BodyText.EndStatement(Writer, semicolon);
            return;
        }

        IMethodSymbol Setter = Members.ResolveMember(property?.SetMethod ?? throw new InvalidOperationException("The property has no set accessor."), Location.None);

        Call.Append(prefix);
        Call.Write(GetAccessorName(Setter, prefix, Location.None), operatorCounterpart);
        WriteAccessorTypeArguments(Call, property.SetMethod, operatorCounterpart, Location.None);
        WriteAccessorArguments(Call, prefix, value, operatorCounterpart);

        if (Analysis.CanThrow(Setter))
        {
            _ = Parts.WriteThrowingCall(context, returnType: null, Call, operatorCounterpart);
            return;
        }

        Writer.Append(Call);
        BodyText.EndStatement(Writer, semicolon);
    }

    // <<target>> := <<target>> <<operator>> (<<value>>);, with the conversions of the target before and after the operation.
    private void WriteCompoundAssignment(BodyContext context, ICompoundAssignmentOperation compound, Counterpart semicolon)
    {
        Counterpart OperatorCounterpart = OperatorRules.GetOperatorCounterpart(compound);
        Location CompoundLocation = compound.Syntax.GetLocation();
        ITypeSymbol? OperandType = compound.Value.Type;
        ITypeSymbol? TargetType = compound.Target.Type;

        if (OperandType is null || TargetType is null)
            throw new InvalidOperationException($"The compound assignment {compound.Syntax} has no type.");

        if (compound.OperatorMethod is IMethodSymbol ExternalMethod && MemberRules.IsExternalValueMember(ExternalMethod))
        {
            WriteExternalValueAssignment(context, compound, ExternalMethod, compound.Value, semicolon);
            return;
        }

        string? Function = OperatorRules.GetBitwiseFunction(compound.OperatorKind);
        bool IsShift = compound.OperatorKind is BinaryOperatorKind.LeftShift or BinaryOperatorKind.RightShift or BinaryOperatorKind.UnsignedRightShift;
        ITypeSymbol OperatorType = IsShift ? GetShiftOperatorType(compound, TargetType) : OperandType;
        bool IsString = TargetType.SpecialType == SpecialType.System_String && compound.OperatorKind == BinaryOperatorKind.Add;
        bool IsEnum = TargetType.TypeKind == TypeKind.Enum;
        bool IsFloat = TypeRules.IsFloatType(TargetType) && TypeRules.IsFloatType(OperandType);
        string? Operator = null;
        bool IsSupported = IsString || IsFloat ||
                           (IsEnum && (compound.OperatorKind is BinaryOperatorKind.Add or BinaryOperatorKind.Subtract || (Function is not null && !IsShift))) ||
                           (!IsEnum && TypeRules.IsIntegerType(OperatorType) && (Function is not null || OperatorRules.ArithmeticOperatorTable.TryGetValue(compound.OperatorKind, out Operator)));

        if (!IsSupported || (compound.OperatorMethod is not null && !IsString))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedOperator, $"The operator of the compound assignment {compound.Syntax} is not supported.", CompoundLocation);

        if (Operator is not null)
            OperatorRules.CheckDivision(compound.OperatorKind, OperatorType, CompoundLocation);

        if (IsEnum && Function is not null && !TypeRules.IsFlagsEnum(TargetType))
            throw UnsupportedException.Create(UnsupportedCode.BitwiseOperator, $"The operator of {compound.Syntax} is applied to the enum {TargetType.ToDisplayString()}, which doesn't have the Flags attribute.", CompoundLocation);

        DafnyWriter? Variable = TranslateTarget(context, compound.Target, out DafnyWriter Prefix, out IPropertySymbol? Property);
        DafnyWriter Read = ReadTarget(context, Variable, Prefix, Property, Counterpart.Of(compound.Target.Syntax), CompoundLocation);
        DafnyWriter Value = Hoister.TranslateValue(context, compound.Value);
        DafnyWriter NewValue = new();

        if (IsString)
            Equalities.WriteStringFunction(NewValue, (INamedTypeSymbol)TargetType, MethodAnalysis.ConcatName, p => p.Append(Read), p => p.Append(Value), OperatorCounterpart, CompoundLocation, compound.Syntax.ToString());
        else if (IsFloat)
            ValueText.WriteFloatCompound(NewValue, compound.OperatorKind, TargetType, compound, Read, p => p.Append(Value));
        else if (IsEnum)
            WriteEnumCompound(NewValue, compound, TargetType, Function, Read, Value, OperatorCounterpart);
        else
            WriteIntegerCompound(NewValue, TargetType, OperatorType, Function, Operator, Read, Value, OperatorCounterpart, CompoundLocation);

        WriteStore(context, Variable, Prefix, Property, NewValue, OperatorCounterpart, semicolon);
    }

    // C# converts the target of a shift of a type smaller than int to int.
    private ITypeSymbol GetShiftOperatorType(ICompoundAssignmentOperation compound, ITypeSymbol targetType)
        => targetType.SpecialType is SpecialType.System_SByte or SpecialType.System_Byte or SpecialType.System_Int16 or SpecialType.System_UInt16 or SpecialType.System_Char
            ? Sources.GetSemanticModel(compound.Syntax.SyntaxTree).Compilation.GetSpecialType(SpecialType.System_Int32)
            : targetType;

    // <<target>> <<operator>> (<<value>>), or <<function>>_<<t>>(<<target>>, <<value>>), with the conversions of the target before and after the operation.
    private void WriteIntegerCompound(DafnyWriter writer, ITypeSymbol targetType, ITypeSymbol operatorType, string? function, string? dafnyOperator, DafnyWriter read, DafnyWriter value, Counterpart counterpart, Location location)
    {
        bool HasOutConversion = !Types.HasSameDafnyType(targetType, operatorType);

        if (HasOutConversion)
            writer.Write("(", counterpart);

        if (function is not null)
        {
            writer.WriteText($"{function}_{Types.GetNumericName(operatorType)}(", counterpart);
            Conversions.WriteNumericConversion(writer, p => p.Append(read), targetType, operatorType, counterpart);
            writer.WriteText(", ", counterpart);
            writer.Append(value);
            writer.Write(")", counterpart);
        }
        else
        {
            if (HasOutConversion)
                writer.Write("(", counterpart);

            Conversions.WriteNumericConversion(writer, p => p.Append(read), targetType, operatorType, counterpart);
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
            Types.WriteType(writer, targetType, counterpart, location);
            writer.Write(")", counterpart);
        }
    }

    // (<<target>> + (<<value>> as <<#enum>>)) for an enum, or the bitwise function of an enum with the Flags attribute.
    private void WriteEnumCompound(DafnyWriter writer, ICompoundAssignmentOperation compound, ITypeSymbol enumType, string? function, DafnyWriter read, DafnyWriter value, Counterpart counterpart)
    {
        if (function is not null)
        {
            Operators.WriteEnumBitwise(writer, function, enumType, p => p.Append(read), p => p.Append(value), counterpart);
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
            Types.WriteType(writer, enumType, counterpart, Location.None);
            writer.Write(")", counterpart);
        }

        writer.Write(")", counterpart);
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

        if (increment.OperatorMethod is not null || Type is null || !(TypeRules.IsCastType(Type) || TypeRules.IsFloatType(Type)))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedOperator, $"The operator of {increment.Syntax} is not supported.", increment.Syntax.GetLocation());

        DafnyWriter? Variable = TranslateTarget(context, increment.Target, out DafnyWriter Prefix, out IPropertySymbol? Property);
        DafnyWriter Read = ReadTarget(context, Variable, Prefix, Property, Counterpart.Of(increment.Target.Syntax), increment.Syntax.GetLocation());
        DafnyWriter NewValue = new();
        BinaryOperatorKind Kind = increment.Kind == OperationKind.Increment ? BinaryOperatorKind.Add : BinaryOperatorKind.Subtract;

        // x++ on a float or a double is x + 1, computed by the function of the model.
        if (TypeRules.IsFloatType(Type))
        {
            ValueText.WriteFloatCompound(NewValue, Kind, Type, increment, Read, p => p.WriteText(ValueText.FormatFloat(1, TypeRules.GetFloatSize(Type)), OperatorCounterpart));
        }
        else
        {
            NewValue.Append(Read);
            NewValue.WriteText(increment.Kind == OperationKind.Increment ? " + 1" : " - 1", OperatorCounterpart);
        }

        WriteStore(context, Variable, Prefix, Property, NewValue, OperatorCounterpart, semicolon);
    }

    // assert <<condition>>, where the other arguments are not evaluated, and nothing can be hoisted from the condition.
    private void WriteAssertion(BodyContext context, IInvocationOperation invocation)
    {
        IOperation Condition = invocation.Arguments.First(p => p.Parameter?.Ordinal == 0).Value;

        if (Analysis.NeedsHoisting(Condition))
            throw UnsupportedException.Create(UnsupportedCode.AssertionNeedsHoisting, $"The condition {Condition.Syntax} of an assertion contains a call, a creation, a pattern variable or a throw expression.", Condition.Syntax.GetLocation());

        DafnyWriter Value = Hoister.TranslateValue(context, Condition);

        context.Writer.WriteText("assert ", Counterpart.Of(invocation.Syntax));
        context.Writer.Append(Value);
    }
}
