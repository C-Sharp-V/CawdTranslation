namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates <see langword="with"/> expressions (see the With Expressions section of the specification).
/// </summary>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="externals">The external types.</param>
/// <param name="excluded">The generated and unverified code.</param>
/// <param name="names">The names of the translation.</param>
/// <param name="conditions">The conditions of contracts.</param>
/// <param name="members">Resolves the members.</param>
/// <param name="types">Writes the types.</param>
/// <param name="hoister">Hoists the parts of expressions.</param>
/// <param name="dependencies">Records the types that the translated code depends on.</param>
/// <param name="arrays">Translates arrays, indices and ranges.</param>
/// <param name="contracts">Translates contracts to clauses.</param>
/// <param name="normalizations">Translates normalizing accessors.</param>
/// <param name="targets">Translates the targets of assignments, with the reads and the stores of their values.</param>
/// <param name="mutableInvariants">Translates the invariants over mutable state.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed class WithWriter(SourceCompilations sources, ExternalTypes externals, ExcludedCode excluded, DafnyNames names, ContractConditions conditions, MemberResolver members, TypeWriter types, ValueHoister hoister, DependencyTracker dependencies, ArrayWriter arrays, ContractWriter contracts, NormalizationWriter normalizations, TargetWriter targets, MutableInvariantWriter mutableInvariants, IValueWriter valueWriter)
{
    /// <summary>
    /// Writes a <see langword="with"/> expression: a datatype update for a structure, and a copy whose members are assigned for a record.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="with">The expression.</param>
    /// <exception cref="UnsupportedException">The type has no copy constructor that can be called, or a member is not supported.</exception>
    public void WriteWith(DafnyWriter writer, IWithOperation with)
    {
        Counterpart WithCounterpart = with.Syntax is WithExpressionSyntax Syntax ? Counterpart.Of(Syntax.WithKeyword) : Counterpart.Of(with.Syntax);
        Location WithLocation = with.Syntax.GetLocation();
        INamedTypeSymbol Type = sources.ToSourceType(OperationRules.GetDeclaredType(with.Operand) as INamedTypeSymbol ?? throw new InvalidOperationException($"The with expression {with.Syntax} has no type."));
        List<ISimpleAssignmentOperation> AssignmentList = [.. with.Initializer.Initializers.OfType<ISimpleAssignmentOperation>()];

        if (!AreMemberAssignments(with, AssignmentList))
            throw UnsupportedException.Create(UnsupportedCode.NestedInitializer, $"The with expression {with.Syntax} has a member that is not a field or a property.", WithLocation);

        if (Type.DeclaringSyntaxReferences.IsEmpty && Type is { IsRecord: true, TypeKind: TypeKind.Class } && externals.IsExternalType(Type.OriginalDefinition))
        {
            WriteExternalWith(writer, with, Type, AssignmentList, WithCounterpart, WithLocation);
            return;
        }

        CheckTranslatedType(with, Type);
        dependencies.RequireType(Type);

        if (Type.TypeKind == TypeKind.Struct)
        {
            WriteStructureWith(writer, with, Type, AssignmentList, WithCounterpart);
            return;
        }

        DafnyWriter Receiver = new();
        valueWriter.WriteValue(Receiver, with.Operand);
        Receiver = hoister.WriteValueTemporary(hoister.GetCurrentBody(with), Receiver, Type.WithNullableAnnotation(NullableAnnotation.NotAnnotated), Counterpart.Of(with.Operand.Syntax), WithLocation);

        Dictionary<ISymbol, DafnyWriter> ValueTable = TranslateAssignedValues(with, AssignmentList);
        IMethodSymbol CopyConstructor = Type.OriginalDefinition.InstanceConstructors.First(DeclarationRules.IsGeneratedCopyConstructor);
        DafnyWriter Creation = new();

        Creation.Write("new", WithCounterpart);
        Creation.WriteSpace();
        Creation.Write(names.GetTypeName(Type, IdentifierKind.Class, WithLocation), WithCounterpart);
        types.WriteTypeArguments(Creation, Type, WithCounterpart, WithLocation);
        Creation.Write(".", WithCounterpart);
        Creation.Write(names.GetName(IdentifierKind.Constructor, Identifiers.GetMemberId(CopyConstructor), Type.Name, WithLocation), WithCounterpart);
        Creation.Write("(", WithCounterpart);
        WriteCopiedFields(Creation, Type, ValueTable, Receiver, WithCounterpart);
        Creation.Write(")", WithCounterpart);
        WriteRecordCreation(writer, with, Type, Receiver, Creation, WithCounterpart);
    }

    private static bool AreMemberAssignments(IWithOperation with, List<ISimpleAssignmentOperation> assignmentList)
        => assignmentList.Count == with.Initializer.Initializers.Length && assignmentList.All(p => p.Target is IMemberReferenceOperation { Member: IFieldSymbol or IPropertySymbol });

    private void CheckTranslatedType(IWithOperation with, INamedTypeSymbol type)
    {
        if (type.DeclaringSyntaxReferences.IsEmpty)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedExpression, $"The with expression {with.Syntax} applies to {type.ToDisplayString()}, which has no source.", with.Syntax.GetLocation());

        if (excluded.IsExcludedType(type))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedExpression, $"The with expression {with.Syntax} applies to {type.ToDisplayString()}, which is not translated.", with.Syntax.GetLocation());
    }

    // The values are evaluated in the order of the C# expression.
    private Dictionary<ISymbol, DafnyWriter> TranslateAssignedValues(IWithOperation with, List<ISimpleAssignmentOperation> assignmentList)
    {
        Dictionary<ISymbol, DafnyWriter> ValueTable = new(SymbolEqualityComparer.Default);

        foreach (ISimpleAssignmentOperation Assignment in assignmentList)
        {
            DafnyWriter Argument = new();
            DafnyWriter Value = new();
            ISymbol Member = sources.ToSourceSymbol(((IMemberReferenceOperation)Assignment.Target).Member.OriginalDefinition);

            valueWriter.WriteValue(Argument, Assignment.Value);
            contracts.WriteBypassedAsserts(hoister.GetCurrentBody(with).Writer, Member, Argument);
            normalizations.WriteNormalizedValue(Value, Member, p => p.Append(Argument));
            ValueTable[Member] = Value;
        }

        return ValueTable;
    }

    // The arguments of the copy constructor: the assigned values, and the fields of the receiver.
    private void WriteCopiedFields(DafnyWriter writer, INamedTypeSymbol type, Dictionary<ISymbol, DafnyWriter> valueTable, DafnyWriter receiver, Counterpart counterpart)
    {
        List<InstanceField> FieldList = DeclarationRules.GetInstanceFields(type.OriginalDefinition);

        for (int i = 0; i < FieldList.Count; i++)
        {
            if (i > 0)
                writer.WriteText(", ", counterpart);

            if (valueTable.TryGetValue(FieldList[i].Member, out DafnyWriter? Value))
            {
                writer.Append(Value);
            }
            else
            {
                writer.Append(receiver);
                writer.Write(".", counterpart);
                writer.Write(names.GetFieldName(FieldList[i].Member), counterpart);
            }
        }
    }

    // The creation, or, for a record with invariants over mutable state, its temporary variable, followed by the asserts of these invariants, which the values
    // of the receiver can prove.
    private void WriteRecordCreation(DafnyWriter writer, IWithOperation with, INamedTypeSymbol type, DafnyWriter receiver, DafnyWriter creation, Counterpart counterpart)
    {
        BodyContext Context = hoister.GetCurrentBody(with);

        mutableInvariants.WriteFacts(Context, type, receiver.Text, counterpart);
        Context.Checks?.WriteCallCheck(counterpart);

        if (!mutableInvariants.IsCheckedAtCreation(type))
        {
            arrays.WriteCreationResult(writer, with, creation, type);
            return;
        }

        DafnyWriter Copy = hoister.WriteValueTemporary(Context, creation, type.WithNullableAnnotation(NullableAnnotation.NotAnnotated), counterpart, with.Syntax.GetLocation());

        mutableInvariants.WriteCreationAsserts(Context.Writer, type, Copy.Text, counterpart);
        writer.Append(Copy);
    }

    // var <<copy>>: <<type>> := <<receiver>>.<<#clone>>(); followed by <<copy>>.<<#init>>(<<value>>); for each member, as C# executes a with expression on
    // an external record, whose fields are not declared: the clone method, then the init accessor of each member, in the order of the source.
    private void WriteExternalWith(DafnyWriter writer, IWithOperation with, INamedTypeSymbol type, List<ISimpleAssignmentOperation> assignmentList, Counterpart counterpart, Location location)
    {
        BodyContext Context = hoister.GetCurrentBody(with);
        IMethodSymbol Clone = type.OriginalDefinition.GetMembers(MemberRules.RecordCloneName).OfType<IMethodSymbol>().FirstOrDefault(MemberRules.IsRecordClone) ?? throw CreateUndeclaredCloneException(with, type, location);

        if (!members.IsDeclaredExternalMethod(Clone) || !SymbolEqualityComparer.Default.Equals(Clone.ReturnType.OriginalDefinition, type.OriginalDefinition))
            throw CreateUndeclaredCloneException(with, type, location);

        INamedTypeSymbol CopyType = (INamedTypeSymbol)type.WithNullableAnnotation(NullableAnnotation.NotAnnotated);
        DafnyWriter Receiver = new();

        dependencies.RequireType(type);
        valueWriter.WriteValue(Receiver, with.Operand);
        Receiver = hoister.WriteValueTemporary(Context, Receiver, CopyType, Counterpart.Of(with.Operand.Syntax), location);

        DafnyWriter Copy = new();

        Copy.Append(Receiver);
        Copy.Write(".", counterpart);
        Copy.Write(names.GetFrameworkMemberName(Clone), counterpart);
        Copy.WriteText("()", counterpart);
        Context.Checks?.WriteCallCheck(counterpart);
        Copy = hoister.WriteValueTemporary(Context, Copy, CopyType, counterpart, location);

        foreach (ISimpleAssignmentOperation Assignment in assignmentList)
        {
            if (((IMemberReferenceOperation)Assignment.Target).Member is not IPropertySymbol { SetMethod: IMethodSymbol Setter } Property || !members.IsDeclaredExternalMethod(Setter))
                throw UnsupportedException.Create(UnsupportedCode.NestedInitializer, $"The member {((IMemberReferenceOperation)Assignment.Target).Member.Name} of the with expression {with.Syntax} is not a property of {type.ToDisplayString()} with a declared accessor.", Assignment.Syntax.GetLocation());

            DafnyWriter Prefix = new();
            DafnyWriter Value = new();

            valueWriter.WriteValue(Value, Assignment.Value);

            Prefix.Append(Copy);
            Prefix.Write(".", counterpart);
            targets.WriteStore(Context, variable: null, Prefix, Property, Value, Counterpart.Of(Assignment.Syntax), counterpart);
        }

        writer.Append(Copy);
    }

    // <<value>>.(<<#field1>> := <<value1>>, ..., <<#fieldK>> := <<valueK>>)
    private void WriteStructureWith(DafnyWriter writer, IWithOperation with, INamedTypeSymbol type, List<ISimpleAssignmentOperation> assignmentList, Counterpart counterpart)
    {
        HashSet<ISymbol> FieldSet = new(DeclarationRules.GetInstanceFields(type.OriginalDefinition).Select(p => p.Member), SymbolEqualityComparer.Default);

        valueWriter.WriteValue(writer, with.Operand);
        writer.WriteText(".(", counterpart);

        for (int i = 0; i < assignmentList.Count; i++)
        {
            ISymbol Member = sources.ToSourceSymbol(((IMemberReferenceOperation)assignmentList[i].Target).Member.OriginalDefinition);

            if (!FieldSet.Contains(Member))
                throw UnsupportedException.Create(UnsupportedCode.NestedInitializer, $"The member {Member.Name} of the with expression {with.Syntax} is not a field or an auto-property.", assignmentList[i].Syntax.GetLocation());

            if (i > 0)
                writer.WriteText(", ", counterpart);

            DafnyWriter Argument = new();

            valueWriter.WriteValue(Argument, assignmentList[i].Value);

            // A with expression whose members have accessors with preconditions is hoisted, so that their asserts are written before it.
            if (conditions.GetBypassedPreconditions(Member).Count > 0)
                contracts.WriteBypassedAsserts(hoister.GetCurrentBody(with).Writer, Member, Argument);

            writer.Write(names.GetFieldName(Member), Counterpart.Of(assignmentList[i].Target.Syntax));
            writer.WriteText(" := ", counterpart);
            normalizations.WriteNormalizedValue(writer, Member, p => p.Append(Argument));
        }

        writer.Write(")", counterpart);
    }

    private static UnsupportedException CreateUndeclaredCloneException(IWithOperation with, INamedTypeSymbol type, Location location)
        => UnsupportedException.Create(UnsupportedCode.UnsupportedExpression, $"The with expression {with.Syntax} applies to {type.ToDisplayString()}, whose clone method is not declared.", location);
}
