namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates <see langword="with"/> expressions on records, with their additional Dafny constructor, and on readonly structures, with a datatype update (see the With Expression and Structure With Expression sections of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    private void WriteWith(DafnyWriter writer, IWithOperation with)
    {
        Counterpart WithCounterpart = with.Syntax is WithExpressionSyntax Syntax ? Counterpart.Of(Syntax.WithKeyword) : Counterpart.Of(with.Syntax);
        Location WithLocation = with.Syntax.GetLocation();
        INamedTypeSymbol Type = Sources.ToSourceType(OperationRules.GetDeclaredType(with.Operand) as INamedTypeSymbol ?? throw new InvalidOperationException($"The with expression {with.Syntax} has no type."));
        List<ISimpleAssignmentOperation> AssignmentList = [.. with.Initializer.Initializers.OfType<ISimpleAssignmentOperation>()];

        if (AssignmentList.Count != with.Initializer.Initializers.Length || AssignmentList.Any(p => p.Target is not IMemberReferenceOperation { Member: IFieldSymbol or IPropertySymbol }))
            throw UnsupportedException.Create(UnsupportedCode.NestedInitializer, $"The with expression {with.Syntax} has a member that is not a field or a property.", WithLocation);

        if (Type.DeclaringSyntaxReferences.IsEmpty && Type is { IsRecord: true, TypeKind: TypeKind.Class } && Externals.IsExternalType(Type.OriginalDefinition))
        {
            WriteExternalWith(writer, with, Type, AssignmentList, WithCounterpart, WithLocation);
            return;
        }

        if (Type.DeclaringSyntaxReferences.IsEmpty)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedExpression, $"The with expression {with.Syntax} applies to {Type.ToDisplayString()}, which has no source.", WithLocation);

        RequireType(Type);

        // The values are evaluated in the order of the C# expression.
        Dictionary<ISymbol, DafnyWriter> ValueTable = new(SymbolEqualityComparer.Default);

        if (Type.TypeKind == TypeKind.Struct)
        {
            WriteStructureWith(writer, with, Type, AssignmentList, WithCounterpart);
            return;
        }

        DafnyWriter Receiver = new();
        WriteValue(Receiver, with.Operand);
        Receiver = WriteValueTemporary(GetCurrentBody(with), Receiver, Type.WithNullableAnnotation(NullableAnnotation.NotAnnotated), Counterpart.Of(with.Operand.Syntax), WithLocation);

        foreach (ISimpleAssignmentOperation Assignment in AssignmentList)
        {
            DafnyWriter Argument = new();
            DafnyWriter Value = new();
            ISymbol Member = Sources.ToSourceSymbol(((IMemberReferenceOperation)Assignment.Target).Member.OriginalDefinition);

            WriteValue(Argument, Assignment.Value);
            WriteBypassedAsserts(GetCurrentBody(with).Writer, Member, Argument);
            WriteNormalizedValue(Value, Member, p => p.Append(Argument));
            ValueTable[Member] = Value;
        }

        IMethodSymbol CopyConstructor = Type.OriginalDefinition.InstanceConstructors.First(DeclarationRules.IsGeneratedCopyConstructor);
        DafnyWriter Creation = new();
        List<InstanceField> FieldList = DeclarationRules.GetInstanceFields(Type.OriginalDefinition);

        Creation.Write("new", WithCounterpart);
        Creation.WriteSpace();
        Creation.Write(Names.GetTypeName(Type, IdentifierKind.Class, WithLocation), WithCounterpart);
        WriteTypeArguments(Creation, Type, WithCounterpart, WithLocation);
        Creation.Write(".", WithCounterpart);
        Creation.Write(Names.GetName(IdentifierKind.Constructor, Identifiers.GetMemberId(CopyConstructor), Type.Name, WithLocation), WithCounterpart);
        Creation.Write("(", WithCounterpart);

        for (int i = 0; i < FieldList.Count; i++)
        {
            if (i > 0)
                Creation.WriteText(", ", WithCounterpart);

            if (ValueTable.TryGetValue(FieldList[i].Member, out DafnyWriter? Value))
            {
                Creation.Append(Value);
            }
            else
            {
                Creation.Append(Receiver);
                Creation.Write(".", WithCounterpart);
                Creation.Write(Names.GetFieldName(FieldList[i].Member), WithCounterpart);
            }
        }

        Creation.Write(")", WithCounterpart);
        WriteCreationResult(writer, with, Creation, Type);
    }

    // var <<copy>>: <<type>> := <<receiver>>.<<#clone>>(); followed by <<copy>>.<<#init>>(<<value>>); for each member, as C# executes a with expression on
    // an external record, whose fields are not declared: the clone method, then the init accessor of each member, in the order of the source.
    private void WriteExternalWith(DafnyWriter writer, IWithOperation with, INamedTypeSymbol type, List<ISimpleAssignmentOperation> assignmentList, Counterpart counterpart, Location location)
    {
        BodyContext Context = GetCurrentBody(with);
        IMethodSymbol Clone = type.OriginalDefinition.GetMembers(MemberRules.RecordCloneName).OfType<IMethodSymbol>().FirstOrDefault(MemberRules.IsRecordClone) ?? throw CreateUndeclaredCloneException(with, type, location);

        if (!IsDeclaredExternalMethod(Clone) || !SymbolEqualityComparer.Default.Equals(Clone.ReturnType.OriginalDefinition, type.OriginalDefinition))
            throw CreateUndeclaredCloneException(with, type, location);

        INamedTypeSymbol CopyType = (INamedTypeSymbol)type.WithNullableAnnotation(NullableAnnotation.NotAnnotated);
        DafnyWriter Receiver = new();

        RequireType(type);
        WriteValue(Receiver, with.Operand);
        Receiver = WriteValueTemporary(Context, Receiver, CopyType, Counterpart.Of(with.Operand.Syntax), location);

        DafnyWriter Copy = new();

        Copy.Append(Receiver);
        Copy.Write(".", counterpart);
        Copy.Write(Names.GetFrameworkMemberName(Clone), counterpart);
        Copy.WriteText("()", counterpart);
        Copy = WriteValueTemporary(Context, Copy, CopyType, counterpart, location);

        foreach (ISimpleAssignmentOperation Assignment in assignmentList)
        {
            if (((IMemberReferenceOperation)Assignment.Target).Member is not IPropertySymbol { SetMethod: IMethodSymbol Setter } Property || !IsDeclaredExternalMethod(Setter))
                throw UnsupportedException.Create(UnsupportedCode.NestedInitializer, $"The member {((IMemberReferenceOperation)Assignment.Target).Member.Name} of the with expression {with.Syntax} is not a property of {type.ToDisplayString()} with a declared accessor.", Assignment.Syntax.GetLocation());

            DafnyWriter Prefix = new();
            DafnyWriter Value = new();

            WriteValue(Value, Assignment.Value);

            Prefix.Append(Copy);
            Prefix.Write(".", counterpart);
            WriteStore(Context, variable: null, Prefix, Property, Value, Counterpart.Of(Assignment.Syntax), counterpart);
        }

        writer.Append(Copy);
    }

    private static UnsupportedException CreateUndeclaredCloneException(IWithOperation with, INamedTypeSymbol type, Location location)
        => UnsupportedException.Create(UnsupportedCode.UnsupportedExpression, $"The with expression {with.Syntax} applies to {type.ToDisplayString()}, whose clone method is not declared.", location);

    // <<value>>.(<<#field1>> := <<value1>>, ..., <<#fieldK>> := <<valueK>>)
    private void WriteStructureWith(DafnyWriter writer, IWithOperation with, INamedTypeSymbol type, List<ISimpleAssignmentOperation> assignmentList, Counterpart counterpart)
    {
        HashSet<ISymbol> FieldSet = new(DeclarationRules.GetInstanceFields(type.OriginalDefinition).Select(p => p.Member), SymbolEqualityComparer.Default);

        WriteValue(writer, with.Operand);
        writer.WriteText(".(", counterpart);

        for (int i = 0; i < assignmentList.Count; i++)
        {
            ISymbol Member = Sources.ToSourceSymbol(((IMemberReferenceOperation)assignmentList[i].Target).Member.OriginalDefinition);

            if (!FieldSet.Contains(Member))
                throw UnsupportedException.Create(UnsupportedCode.NestedInitializer, $"The member {Member.Name} of the with expression {with.Syntax} is not a field or an auto-property.", assignmentList[i].Syntax.GetLocation());

            if (i > 0)
                writer.WriteText(", ", counterpart);

            DafnyWriter Argument = new();

            WriteValue(Argument, assignmentList[i].Value);

            // A with expression whose members have accessors with preconditions is hoisted, so that their asserts are written before it.
            if (GetBypassedPreconditions(Member).Count > 0)
                WriteBypassedAsserts(GetCurrentBody(with).Writer, Member, Argument);

            writer.Write(Names.GetFieldName(Member), Counterpart.Of(assignmentList[i].Target.Syntax));
            writer.WriteText(" := ", counterpart);
            WriteNormalizedValue(writer, Member, p => p.Append(Argument));
        }

        writer.Write(")", counterpart);
    }

    // Whether a member of a with expression has an accessor with preconditions, which the with expression bypasses.
    private bool HasBypassedPreconditions(IWithOperation with)
        => with.Initializer.Initializers.OfType<ISimpleAssignmentOperation>().Any(p => p.Target is IMemberReferenceOperation Target && GetBypassedPreconditions(Sources.ToSourceSymbol(Target.Member.OriginalDefinition)).Count > 0);
}
