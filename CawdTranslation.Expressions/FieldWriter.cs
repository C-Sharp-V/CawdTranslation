namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Collections.Generic;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates the accesses to fields and to boxed variables (see the Fields section of the specification).
/// </summary>
/// <param name="framework">The description of the CAWD framework.</param>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="members">Resolves the members.</param>
/// <param name="names">The names of the translation.</param>
/// <param name="types">Writes the types.</param>
/// <param name="hoister">Hoists the parts of expressions.</param>
/// <param name="parts">Writes the parts of calls.</param>
/// <param name="dependencies">Records the types that the translated code depends on.</param>
/// <param name="state">The state of the translation of a body.</param>
/// <param name="tuples">Translates tuples.</param>
/// <param name="mutableInvariants">Translates the invariants over mutable state.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed class FieldWriter(FrameworkDescription framework, SourceCompilations sources, MemberResolver members, DafnyNames names, TypeWriter types, ValueHoister hoister, CallParts parts, DependencyTracker dependencies, TranslationState state, TupleWriter tuples, MutableInvariantWriter mutableInvariants, IValueWriter valueWriter)
{
    private const string CellValueName = "Value";

    /// <summary>
    /// Writes the access to a field of the static state of a class: the call of the function of the static state, followed by the name of the field.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="member">The static field, or the static auto-property.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    public void WriteStaticFieldAccess(DafnyWriter writer, ISymbol member, Counterpart counterpart)
    {
        writer.Write(names.GetTypeName(member.ContainingType, IdentifierKind.StaticStateFunction, DeclarationRules.GetLocation(member)), counterpart);
        writer.WriteText("().", counterpart);
        writer.Write(names.GetFieldName(member), counterpart);
    }

    /// <summary>
    /// Writes a read of a field, hoisted when the expression contains a hoisted call.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="field">The read of the field.</param>
    /// <exception cref="UnsupportedException">The field has no source, or is a field of a generated or unverified type.</exception>
    /// <remarks>
    /// A read of a field, hoisted when the expression contains a hoisted call. string.Empty is translated as the constant "".
    /// </remarks>
    public void WriteFieldAccess(DafnyWriter writer, IFieldReferenceOperation field)
    {
        if (MemberRules.IsTupleElement(field.Field))
        {
            tuples.WriteTupleElement(writer, field);
            return;
        }

        if (field.Field.IsStatic && field.Field.Name == nameof(string.Empty) && field.Field.ContainingType.SpecialType == SpecialType.System_String)
        {
            writer.WriteText("StringLiteral([])", Counterpart.Of(field.Syntax));
            return;
        }

        if (framework.IsFieldFunction(field.Field))
        {
            WriteFieldFunctionCall(writer, field);
            return;
        }

        hoister.WriteRead(writer, field, p => WriteFieldValue(p, field));
    }

    // <<#type>>.<<#name>>(), for a static readonly field that the framework declares as a function.
    private void WriteFieldFunctionCall(DafnyWriter writer, IFieldReferenceOperation field)
    {
        Counterpart NameCounterpart = field.Syntax is MemberAccessExpressionSyntax Access ? Counterpart.Of(Access.Name) : Counterpart.Of(field.Syntax);

        parts.WriteStaticPrefix(writer, field.Field.ContainingType, NameCounterpart, field.Syntax.GetLocation());
        writer.Write(names.GetFieldName(field.Field.OriginalDefinition), NameCounterpart);
        writer.WriteText("()", NameCounterpart);
    }

    // The reference to the field, after the axiom of its class for the guarded state of a class with invariants over mutable state.
    private void WriteFieldValue(DafnyWriter writer, IFieldReferenceOperation field)
    {
        DafnyWriter Reference = new();

        WriteFieldReference(Reference, field);

        Counterpart FieldCounterpart = Counterpart.Of(field.Syntax);
        bool HasOpening = mutableInvariants.TryWriteOpening(writer, mutableInvariants.FindReadType(field.Field), MutableInvariantWriter.GetReceiverText(Reference.Text), field.Instance is IInstanceReferenceOperation, FieldCounterpart);

        writer.Append(Reference);

        if (HasOpening)
            writer.Write(")", FieldCounterpart);
    }

    /// <summary>
    /// Writes a reference to a field: <c>&lt;&lt;receiver&gt;&gt;.&lt;&lt;#name&gt;&gt;</c>, or <c>&lt;&lt;#name&gt;&gt;</c> for a field of <c>this</c>, and <c>&lt;&lt;#stateFunction&gt;&gt;().&lt;&lt;#name&gt;&gt;</c> for a static field.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="field">The reference.</param>
    /// <exception cref="UnsupportedException">The field has no source, or is a field of a generated or unverified type.</exception>
    /// <remarks>
    /// &lt;&lt;receiver&gt;&gt;.&lt;&lt;#name&gt;&gt;, or &lt;&lt;#name&gt;&gt; for a field of this, and &lt;&lt;#stateFunction&gt;&gt;().&lt;&lt;#name&gt;&gt; for a static field. A receiver of a type parameter type is
    /// converted to the class that declares the field.
    /// </remarks>
    public void WriteFieldReference(DafnyWriter writer, IFieldReferenceOperation field)
    {
        Counterpart NameCounterpart = field.Syntax is MemberAccessExpressionSyntax Access ? Counterpart.Of(Access.Name) : Counterpart.Of(field.Syntax);
        IFieldSymbol Field = sources.ToSourceSymbol(field.Field.OriginalDefinition);

        members.CheckDeclaredField(Field, field.Syntax.GetLocation());

        if (Field.IsStatic && !Field.ContainingType.DeclaringSyntaxReferences.IsEmpty)
        {
            dependencies.RequireType(Field.ContainingType);
            WriteStaticFieldAccess(writer, Field, NameCounterpart);
            return;
        }

        if (Field.ContainingType.DeclaringSyntaxReferences.IsEmpty)
            throw UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, $"The field {Field.ToDisplayString()} has no source, and is not declared in the CAWD framework.", field.Syntax.GetLocation(), Field);

        dependencies.RequireType(Field.ContainingType);

        switch (field.Instance)
        {
            case IInstanceReferenceOperation when state.ThisReplacement is string Replacement:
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
                valueWriter.WriteValue(writer, Instance);
                writer.WriteText(" as ", InstanceCounterpart);
                writer.Write(names.GetTypeName(Field.ContainingType, IdentifierKind.Trait, Instance.Syntax.GetLocation()), InstanceCounterpart);
                types.WriteTypeArguments(writer, field.Field.ContainingType, InstanceCounterpart, Instance.Syntax.GetLocation());
                writer.Write(")", InstanceCounterpart);
                writer.Write(".", NameCounterpart);
                break;
            case IOperation Instance:
                valueWriter.WriteValue(writer, Instance);
                writer.Write(".", NameCounterpart);
                break;
            default:
                throw new InvalidOperationException($"The instance field {Field.Name} has no receiver.");
        }

        writer.Write(names.GetFieldName(Field), NameCounterpart);
    }

    /// <summary>
    /// Writes the use of a captured parameter of a primary constructor: the field that keeps its value, <c>&lt;&lt;#name&gt;&gt;</c>, or the field of the value that
    /// replaces <c>this</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="parameter">The reference to the parameter.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> or <paramref name="parameter"/> is <see langword="null"/>.</exception>
    public void WriteCapturedParameterRead(DafnyWriter writer, IParameterReferenceOperation parameter)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(parameter);

        Counterpart NameCounterpart = Counterpart.Of(parameter.Syntax);

        if (state.ThisReplacement is string Replacement)
        {
            writer.WriteText(Replacement, NameCounterpart);
            writer.Write(".", NameCounterpart);
        }

        writer.Write(names.GetFieldName(parameter.Parameter), NameCounterpart);
    }

    /// <summary>
    /// Gets whether a reference is a field or an auto-property of <c>this</c> in a constructor of a structure, which is the local variable of its field.
    /// </summary>
    /// <param name="reference">The reference.</param>
    /// <returns><see langword="true"/> if the reference is such a local variable; otherwise, <see langword="false"/>.</returns>
    public bool IsStructureLocal(IMemberReferenceOperation reference)
        => state.CurrentBody is { StructureMembers: HashSet<ISymbol> MemberSet } &&
           reference.Instance is IInstanceReferenceOperation { Syntax: not BaseExpressionSyntax } &&
           MemberSet.Contains(reference.Member.OriginalDefinition);

    /// <summary>
    /// Writes the variable of a boxed local, <c>&lt;&lt;#name&gt;&gt;.Value</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="local">The reference to the local variable.</param>
    public void WriteBoxedVariable(DafnyWriter writer, ILocalReferenceOperation local)
    {
        Counterpart LocalCounterpart = Counterpart.Of(local.Syntax);

        writer.Write(names.GetLocalName(local.Local), LocalCounterpart);
        writer.WriteText($".{CellValueName}", LocalCounterpart);
    }
}
