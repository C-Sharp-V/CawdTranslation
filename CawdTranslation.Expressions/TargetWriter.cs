namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Collections.Generic;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates the targets of assignments, with the reads and the stores of their values (see the Assignments section of the specification).
/// </summary>
/// <param name="names">The names of the translation.</param>
/// <param name="members">Resolves the members.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="boxed">The boxed local variables.</param>
/// <param name="hoister">Hoists the parts of expressions.</param>
/// <param name="parts">Writes the parts of calls.</param>
/// <param name="arrays">Translates arrays, indices and ranges.</param>
/// <param name="fields">Translates the accesses to fields.</param>
/// <param name="annotationSignatures">Finds the methods that have a dispatcher.</param>
/// <param name="argumentLists">Translates the receivers, the type arguments and the arguments of calls.</param>
/// <param name="contracts">Translates contracts to clauses.</param>
/// <param name="mutableInvariants">Translates the invariants over mutable state.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed class TargetWriter(DafnyNames names, MemberResolver members, MethodAnalysis analysis, BoxedVariables boxed, ValueHoister hoister, CallParts parts, ArrayWriter arrays, FieldWriter fields, AnnotationSignatures annotationSignatures, ArgumentWriter argumentLists, ContractWriter contracts, MutableInvariantWriter mutableInvariants, IValueWriter valueWriter)
{
    // The prefixes of property targets accessed through base, whose virtual or overriding accessors are called with their implementation method.
    private readonly HashSet<DafnyWriter> BasePrefixSet = [];

    // The translated index of the element access targets, by the prefix of their collection.
    private readonly Dictionary<DafnyWriter, DafnyWriter> IndexerArgumentTable = [];

    // The receivers of extension property targets, given as the first argument of the calls of their accessors.
    private readonly Dictionary<DafnyWriter, DafnyWriter> ExtensionReceiverTable = [];

    // The classes of the field targets that are in the guarded state of a class with invariants over mutable state.
    private readonly Dictionary<DafnyWriter, INamedTypeSymbol> GuardedTargetTable = [];

    /// <summary>
    /// Translates the target of an assignment: a local variable, an out or ref parameter, a field that is not readonly, or a property with a set accessor.
    /// A receiver that is not this, a parameter or a local variable is hoisted into a temporary variable, so that it is evaluated once and first.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="target">The target.</param>
    /// <param name="prefix">The receiver of a property followed by a dot, or the prefix of a static property.</param>
    /// <param name="property">The property, or <see langword="null"/> if the target is a variable or a field.</param>
    /// <returns>The translated variable or field, or <see langword="null"/> for a property.</returns>
    public DafnyWriter? TranslateTarget(BodyContext context, IOperation target, out DafnyWriter prefix, out IPropertySymbol? property)
    {
        Location TargetLocation = target.Syntax.GetLocation();
        Counterpart TargetCounterpart = Counterpart.Of(target.Syntax);

        prefix = new();
        property = null;

        switch (target)
        {
            case ILocalReferenceOperation BoxedLocal when boxed.IsBoxed(BoxedLocal.Local):
                DafnyWriter BoxedTarget = new();

                fields.WriteBoxedVariable(BoxedTarget, BoxedLocal);
                return BoxedTarget;
            case ILocalReferenceOperation:
                break;
            case IParameterReferenceOperation Parameter when !DeclarationRules.IsReferenceParameter(Parameter.Parameter):
                throw UnsupportedException.Create(UnsupportedCode.ParameterAssignment, $"The parameter {Parameter.Parameter.Name} is assigned.", TargetLocation);
            case IParameterReferenceOperation:
                break;
            case IFieldReferenceOperation Field when MemberRules.IsTupleElement(Field.Field):
                throw UnsupportedException.Create(UnsupportedCode.TupleElementAssignment, $"The tuple element {target.Syntax} is assigned.", TargetLocation);
            case IFieldReferenceOperation Field when fields.IsStructureLocal(Field):
                break;
            case IPropertyReferenceOperation Property when fields.IsStructureLocal(Property):
                DafnyWriter Local = new();

                Local.Write(names.GetFieldName(Property.Property.OriginalDefinition), TargetCounterpart);
                return Local;
            case IFieldReferenceOperation { Field.IsReadOnly: true } Field:
                throw UnsupportedException.Create(UnsupportedCode.ReadonlyFieldAssignment, $"The readonly field {Field.Field.Name} is assigned outside the first phase of a constructor.", TargetLocation);
            case IFieldReferenceOperation { Instance.Type: ITypeParameterSymbol } Field:
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedAssignmentTarget, $"The field {Field.Field.Name} is assigned through a value of a type parameter type.", TargetLocation);
            case IFieldReferenceOperation { Instance: null or IInstanceReferenceOperation or IParameterReferenceOperation or ILocalReferenceOperation }:
                break;
            case IFieldReferenceOperation { Instance: IOperation Instance } Field:
                members.CheckDeclaredField(Field.Field, TargetLocation);

                DafnyWriter Receiver = hoister.WriteValueTemporary(context, hoister.TranslateValue(context, Instance, isDirect: true), Instance.Type ?? Field.Field.ContainingType, Counterpart.Of(Instance.Syntax), TargetLocation);
                DafnyWriter Hoisted = new();

                Hoisted.Append(Receiver);
                Hoisted.Write(".", TargetCounterpart);
                Hoisted.Write(names.GetFieldName(Field.Field.OriginalDefinition), TargetCounterpart);
                AddFieldTarget(Hoisted, Field.Field);
                return Hoisted;
            case IPropertyReferenceOperation Property:
                property = Property.Property;
                prefix = TranslatePropertyPrefix(context, Property);
                return null;
            case IArrayElementReferenceOperation Element:
                return arrays.TranslateArrayElementTarget(context, Element);
            default:
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedAssignmentTarget, $"The target {target.Syntax} is not supported.", TargetLocation);
        }

        DafnyWriter Fragment = new();

        if (target is IFieldReferenceOperation Reference)
        {
            fields.WriteFieldReference(Fragment, Reference);
            AddFieldTarget(Fragment, Reference.Field);
        }
        else
        {
            valueWriter.WriteValue(Fragment, target);
        }

        return Fragment;
    }

    /// <summary>
    /// Records that a translated target is a field, whose assignments are checked if the class of the field has invariants over mutable state.
    /// </summary>
    /// <param name="target">The translated field.</param>
    /// <param name="field">The field.</param>
    public void AddFieldTarget(DafnyWriter target, IFieldSymbol field)
    {
        if (mutableInvariants.FindGuardedType(field) is INamedTypeSymbol Type)
            GuardedTargetTable[target] = Type;
    }

    /// <summary>
    /// Gets whether the assigned value can be a call in a direct position: the target is a variable, or a field whose assignments are not checked. The call of a
    /// checked assignment is hoisted, since the invariants apply after the call, but not after the assignment.
    /// </summary>
    /// <param name="variable">The translated variable or field, or <see langword="null"/> for a property.</param>
    /// <returns><see langword="true"/> if the call can be in a direct position; otherwise, <see langword="false"/>.</returns>
    public bool IsDirectTarget(DafnyWriter? variable)
        => variable is not null && !GuardedTargetTable.ContainsKey(variable);

    /// <summary>
    /// Translates the value of a target, read in the translation of a compound assignment, an increment or a decrement.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="variable">The translated variable, or <see langword="null"/> for a property.</param>
    /// <param name="prefix">The prefix of the property.</param>
    /// <param name="property">The property, or <see langword="null"/> for a variable.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    /// <param name="location">The location for errors.</param>
    /// <returns>The fragment.</returns>
    /// <exception cref="UnsupportedException">The <c>get</c> accessor is not supported.</exception>
    /// <remarks>
    /// The value of a target, read in the translation of a compound assignment, an increment or a decrement: the call of the get accessor of a property.
    /// A get accessor that is not a pure getter is called into a temporary variable, with its exception exit if it can throw.
    /// </remarks>
    public DafnyWriter ReadTarget(BodyContext context, DafnyWriter? variable, DafnyWriter prefix, IPropertySymbol? property, Counterpart counterpart, Location location)
    {
        if (variable is not null)
            return variable;

        IMethodSymbol Getter = property?.GetMethod ?? throw new InvalidOperationException("The property has no get accessor.");

        // An element that is read is an element access, which is supported only through a framework function.
        if (property.IsIndexer && !members.IsFrameworkFunction(Getter))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedElementAccess, $"The element of {property.ContainingType.ToDisplayString()} is read, but its get accessor is not a framework function.", location);

        DafnyWriter Read = new();
        string ReceiverText = MutableInvariantWriter.GetReceiverText(prefix.Text);
        bool HasOpening = !property.IsStatic && mutableInvariants.TryWriteOpening(Read, mutableInvariants.FindReadType(Getter), ReceiverText, isThis: prefix.IsEmpty || ReceiverText == "this", counterpart);

        Read.Append(prefix);
        Read.Write(GetAccessorName(Getter, prefix, location), counterpart);
        argumentLists.WriteAccessorTypeArguments(Read, Getter, counterpart, location);
        WriteAccessorArguments(Read, prefix, value: null, counterpart);

        if (HasOpening)
            Read.Write(")", counterpart);

        if (property.IsIndexer || analysis.IsPureGetterRead(Getter))
            return Read;

        IMethodSymbol Resolved = members.ResolveMember(Getter, location);

        if (analysis.CanThrow(Resolved))
            return parts.WriteThrowingCall(context, Getter.ReturnType, Read, counterpart);

        context.Checks?.WriteCallCheck(counterpart);
        return hoister.WriteValueTemporary(context, Read, Getter.ReturnType, counterpart, location);
    }

    /// <summary>
    /// Writes the assignment of a value to a variable, or the call of the <c>set</c> accessor of a property.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="variable">The translated variable, or <see langword="null"/> for a property.</param>
    /// <param name="prefix">The prefix of the property.</param>
    /// <param name="property">The property, or <see langword="null"/> for a variable.</param>
    /// <param name="value">The translated value.</param>
    /// <param name="operatorCounterpart">The counterpart of the operator.</param>
    /// <param name="semicolon">The counterpart of the semicolon.</param>
    /// <exception cref="UnsupportedException">The <c>set</c> accessor is not supported.</exception>
    /// <remarks>
    /// &lt;&lt;variable&gt;&gt; := &lt;&lt;value&gt;&gt;;, or &lt;&lt;prefix&gt;&gt;&lt;&lt;#setName&gt;&gt;(&lt;&lt;value&gt;&gt;); for a property, hoisted if the set accessor can throw.
    /// </remarks>
    public void WriteStore(BodyContext context, DafnyWriter? variable, DafnyWriter prefix, IPropertySymbol? property, DafnyWriter value, Counterpart operatorCounterpart, Counterpart semicolon)
    {
        if (variable is not null)
        {
            if (GuardedTargetTable.TryGetValue(variable, out INamedTypeSymbol? GuardedType))
                WriteGuardedAssignment(context, GuardedType, variable, value, operatorCounterpart, semicolon);
            else
                WriteVariableAssignment(context.Writer, variable, value, operatorCounterpart, semicolon);

            return;
        }

        // The assignment of an auto-property whose assignments are checked bypasses its accessor, which has no method.
        if (property is not null && mutableInvariants.FindGuardedType(property) is INamedTypeSymbol PropertyType)
            WriteBackingFieldStore(context, PropertyType, prefix, property, value, operatorCounterpart, semicolon);
        else if (property is not null && MemberRules.IsWritableSpanElement(property))
            WriteSpanElementStore(context, prefix, value, operatorCounterpart, semicolon);
        else
            WriteSetterCall(context, prefix, property?.SetMethod, value, operatorCounterpart, semicolon);
    }

    private void WriteBackingFieldStore(BodyContext context, INamedTypeSymbol type, DafnyWriter prefix, IPropertySymbol property, DafnyWriter value, Counterpart operatorCounterpart, Counterpart semicolon)
    {
        DafnyWriter BackingField = new();
        ISymbol Member = members.ResolveMember(property.SetMethod ?? throw new InvalidOperationException("The property has no set accessor."), Location.None).AssociatedSymbol ?? property;

        BackingField.Append(prefix);
        BackingField.Write(names.GetFieldName(Member.OriginalDefinition), operatorCounterpart);
        contracts.WriteBypassedAsserts(context.Writer, Member.OriginalDefinition, value);
        WriteGuardedAssignment(context, type, BackingField, value, operatorCounterpart, semicolon);
    }

    // <<span>>.SetItem(<<index>>, <<value>>), the write through the reference that the indexer of a writable span returns.
    private void WriteSpanElementStore(BodyContext context, DafnyWriter prefix, DafnyWriter value, Counterpart operatorCounterpart, Counterpart semicolon)
    {
        DafnyWriter Call = new();

        Call.Append(prefix);
        Call.Write(SpanWriter.SetItemName, operatorCounterpart);
        WriteAccessorArguments(Call, prefix, value, operatorCounterpart);
        context.Checks?.WriteCallCheck(operatorCounterpart);
        context.Writer.Append(Call);
        BodyText.EndStatement(context.Writer, semicolon);
    }

    private void WriteSetterCall(BodyContext context, DafnyWriter prefix, IMethodSymbol? setMethod, DafnyWriter value, Counterpart operatorCounterpart, Counterpart semicolon)
    {
        DafnyWriter Call = new();
        IMethodSymbol DeclaredSetter = setMethod ?? throw new InvalidOperationException("The property has no set accessor.");
        IMethodSymbol Setter = members.ResolveMember(DeclaredSetter, Location.None);

        Call.Append(prefix);
        Call.Write(GetAccessorName(Setter, prefix, Location.None), operatorCounterpart);
        argumentLists.WriteAccessorTypeArguments(Call, DeclaredSetter, operatorCounterpart, Location.None);
        WriteAccessorArguments(Call, prefix, value, operatorCounterpart);

        if (analysis.CanThrow(Setter))
        {
            _ = parts.WriteThrowingCall(context, returnType: null, Call, operatorCounterpart);
            return;
        }

        context.Checks?.WriteCallCheck(operatorCounterpart);
        context.Facts?.WriteCallFacts(Setter, Call.Text, operatorCounterpart);
        context.Writer.Append(Call);
        BodyText.EndStatement(context.Writer, semicolon);
    }

    private static void WriteVariableAssignment(DafnyWriter writer, DafnyWriter variable, DafnyWriter value, Counterpart operatorCounterpart, Counterpart semicolon)
    {
        writer.Append(variable);
        writer.WriteText(" := ", operatorCounterpart);
        writer.Append(value);
        BodyText.EndStatement(writer, semicolon);
    }

    // The assignment of a field of the guarded state of a class, whose instance is then unchecked.
    private static void WriteGuardedAssignment(BodyContext context, INamedTypeSymbol type, DafnyWriter field, DafnyWriter value, Counterpart operatorCounterpart, Counterpart semicolon)
    {
        IInvariantChecks Checks = context.Checks ?? throw new InvalidOperationException($"The assignment of {field.Text} is not expected in {context.Method.ToDisplayString()}.");

        Checks.WriteAssignment(type, MutableInvariantWriter.GetReceiverText(field.Text), operatorCounterpart, () => WriteVariableAssignment(context.Writer, field, value, operatorCounterpart, semicolon));
    }

    // The receiver of a property that is assigned, followed by a dot, hoisted if it is not this, a parameter or a local variable.
    private DafnyWriter TranslatePropertyPrefix(BodyContext context, IPropertyReferenceOperation property)
    {
        Location TargetLocation = property.Syntax.GetLocation();
        Counterpart NameCounterpart = CounterpartRules.GetCallNameCounterpart(property.Syntax);
        IPropertySymbol Property = property.Property;
        DafnyWriter Prefix = new();

        if (!IsAssignableProperty(Property))
            throw UnsupportedException.Create(UnsupportedCode.ReadonlyFieldAssignment, $"The property {Property.Name} is assigned outside the first phase of a constructor.", TargetLocation);

        if (DeclarationRules.IsExtensionMember(Property))
            return TranslateExtensionPropertyPrefix(context, property);

        if (Property.IsIndexer && property.Arguments.Length != 1)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedElementAccess, $"The element access {property.Syntax} is not supported.", TargetLocation);

        if (Property.SetMethod is IMethodSymbol Setter)
            parts.CheckExternalReceiver(property.Instance?.Type, Setter, TargetLocation);

        if (Property.IsStatic)
            parts.WriteStaticPrefix(Prefix, Property.ContainingType, NameCounterpart, TargetLocation);
        else
            WriteTargetReceiver(context, Prefix, property, NameCounterpart);

        // The index of an element access is evaluated after the collection, and once, as an array index.
        if (Property.IsIndexer)
            IndexerArgumentTable[Prefix] = arrays.TranslateTargetPart(context, property.Arguments[0].Value);

        return Prefix;
    }

    // The indexer of a writable span has no set accessor: it returns a reference to the element, which is written with SetItem.
    private static bool IsAssignableProperty(IPropertySymbol property)
        => MemberRules.IsWritableSpanElement(property) || property.SetMethod is { IsInitOnly: false };

    private void WriteTargetReceiver(BodyContext context, DafnyWriter prefix, IPropertyReferenceOperation property, Counterpart nameCounterpart)
    {
        INamedTypeSymbol ContainingType = property.Property.ContainingType;

        if (property.Instance is null or IInstanceReferenceOperation or IParameterReferenceOperation or ILocalReferenceOperation)
        {
            argumentLists.WriteReceiver(prefix, property.Instance, ContainingType, nameCounterpart, out bool IsBase);

            if (IsBase)
                _ = BasePrefixSet.Add(prefix);
        }
        else
        {
            prefix.Append(hoister.WriteValueTemporary(context, hoister.TranslateValue(context, property.Instance, isDirect: true), property.Instance.Type ?? ContainingType, Counterpart.Of(property.Instance.Syntax), property.Syntax.GetLocation()));
            prefix.Write(".", nameCounterpart);
        }
    }

    // The name of an accessor of a property target: the implementation method of a virtual or overriding accessor accessed through base, and the accessor
    // method otherwise.
    private string GetAccessorName(IMethodSymbol accessor, DafnyWriter prefix, Location location)
        => DeclarationRules.IsExtensionMember(accessor) ? names.GetName(IdentifierKind.Method, Identifiers.GetSignature(DeclarationRules.GetExtensionImplementation(accessor)), accessor.Name, location) :
           (BasePrefixSet.Contains(prefix) && (accessor.IsVirtual || accessor.IsOverride)) || annotationSignatures.CallsAnnotationImplementation(accessor) ? names.GetName(IdentifierKind.ImplementationMethod, Identifiers.GetMemberId(accessor.OriginalDefinition), accessor.Name, location) :
           names.GetName(IdentifierKind.Method, names.GetMethodSignature(accessor.OriginalDefinition), accessor.Name, location);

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

    // The prefix of an extension property target: <<#class>>., with the receiver, evaluated into a temporary variable if needed, given to the accessors.
    private DafnyWriter TranslateExtensionPropertyPrefix(BodyContext context, IPropertyReferenceOperation property)
    {
        Counterpart NameCounterpart = CounterpartRules.GetCallNameCounterpart(property.Syntax);
        Location TargetLocation = property.Syntax.GetLocation();
        IMethodSymbol Accessor = property.Property.SetMethod ?? property.Property.GetMethod ?? throw new InvalidOperationException($"The property {property.Property.Name} has no accessor.");
        DafnyWriter Prefix = new();

        parts.WriteStaticPrefix(Prefix, DeclarationRules.GetExtensionImplementation(Accessor).ContainingType, NameCounterpart, TargetLocation);

        if (property.Instance is IOperation Instance)
        {
            DafnyWriter Receiver = Instance is IParameterReferenceOperation or ILocalReferenceOperation
                ? hoister.TranslateValue(context, Instance)
                : hoister.WriteValueTemporary(context, hoister.TranslateValue(context, Instance, isDirect: true), OperationRules.GetDeclaredType(Instance), Counterpart.Of(Instance.Syntax), TargetLocation);

            ExtensionReceiverTable[Prefix] = Receiver;
        }

        return Prefix;
    }
}
