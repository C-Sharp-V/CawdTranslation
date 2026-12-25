namespace CSharpV.Cawd.Translation.Expressions;

using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates the invariants of classes and structures to clauses, and to the subset types and the conversion function that carry them (see the Invariants section of the specification).
/// </summary>
/// <param name="names">The names of the translation.</param>
/// <param name="invariants">The invariants of the types.</param>
/// <param name="types">Writes the types.</param>
/// <param name="recovery">Collects the unsupported features.</param>
/// <param name="state">The state of the translation of a body.</param>
/// <param name="typeParameters">Writes type parameters.</param>
/// <param name="captures">Finds what local functions capture: the variables of the containing member, and <c>this</c>.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed class InvariantWriter(DafnyNames names, InvariantConditions invariants, TypeWriter types, ErrorRecovery recovery, TranslationState state, TypeParameterWriter typeParameters, LocalFunctionCaptures captures, IValueWriter valueWriter)
{
    /// <summary>
    /// The keyword of a precondition clause.
    /// </summary>
    public const string RequiresKeyword = "requires";

    /// <summary>
    /// The keyword of a postcondition clause.
    /// </summary>
    public const string EnsuresKeyword = "ensures";

    /// <summary>
    /// The name of the instance in the declarations of the invariants of a type.
    /// </summary>
    public const string InvariantValueName = "x";

    /// <summary>
    /// Writes <c>ensures &lt;&lt;invariant&gt;&gt;</c> for a Dafny constructor of a class with invariants, where <c>x</c> is <c>this</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The class.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    public void WriteInvariantClause(DafnyWriter writer, INamedTypeSymbol type, Counterpart counterpart)
        => WriteInvariantClause(writer, EnsuresKeyword, type, counterpart);

    /// <summary>
    /// Writes <c>requires &lt;&lt;invariant&gt;&gt;</c> for an instance member, where <c>x</c> is <c>this</c>, if the member relies on the invariant of its
    /// instance.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="member">The code member, or a constructor for its body method.</param>
    public void WriteThisInvariantClause(DafnyWriter writer, IMethodSymbol member)
    {
        if (GetThisInvariantType(member) is INamedTypeSymbol Type)
            WriteInvariantClause(writer, RequiresKeyword, Type, invariants.GetInvariants(Type)[0].AttributeCounterpart);
    }

    /// <summary>
    /// Writes the subset types and the conversion function of a class or a structure with invariants, after its declaration.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The type.</param>
    /// <param name="nameCounterpart">The counterpart of the name of the type.</param>
    public void WriteInvariantDeclarations(DafnyWriter writer, INamedTypeSymbol type, Counterpart nameCounterpart)
    {
        if (!invariants.HasInvariants(type))
            return;

        Location TypeLocation = DeclarationRules.GetLocation(type);
        bool IsStructure = type.TypeKind == TypeKind.Struct;
        string BaseName = names.GetTypeName(type, IsStructure ? IdentifierKind.Datatype : IdentifierKind.Trait, TypeLocation);
        string SubsetName = names.GetTypeName(type, IdentifierKind.InvariantSubset, TypeLocation);
        string ConversionName = names.GetTypeName(type, IdentifierKind.InvariantConversion, TypeLocation);

        writer.WriteLine();
        WriteSubsetType(writer, type, SubsetName, BaseName, isNullable: false, nameCounterpart);

        if (!IsStructure)
            WriteSubsetType(writer, type, names.GetTypeName(type, IdentifierKind.NullableInvariantSubset, TypeLocation), $"{BaseName}?", isNullable: true, nameCounterpart);

        writer.WriteText("function {:axiom} ", nameCounterpart);
        writer.Write(ConversionName, nameCounterpart);
        typeParameters.WriteTypeParameters(writer, type, nameCounterpart);
        writer.WriteText($"({InvariantValueName}: ", nameCounterpart);
        writer.Write(BaseName, nameCounterpart);
        types.WriteOwnTypeArguments(writer, type, nameCounterpart);
        writer.WriteText("): ", nameCounterpart);
        writer.Write(SubsetName, nameCounterpart);
        types.WriteOwnTypeArguments(writer, type, nameCounterpart);
        writer.WriteLine();
        writer.Indent();
        writer.WriteText("ensures ", nameCounterpart);
        writer.Write(ConversionName, nameCounterpart);
        types.WriteOwnTypeArguments(writer, type, nameCounterpart);
        writer.WriteText($"({InvariantValueName}) == {InvariantValueName}", nameCounterpart);
        writer.WriteLine();
        writer.Unindent();
    }

    /// <summary>
    /// Writes the conditions of invariants, separated by <c>&amp;&amp;</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="invariantList">The invariants.</param>
    /// <param name="thisReplacement">The translation of <c>this</c>, or <see langword="null"/> to translate it as in the members of the type.</param>
    public void WriteConditions(DafnyWriter writer, List<BoundInvariant> invariantList, string? thisReplacement)
    {
        for (int i = 0; i < invariantList.Count; i++)
        {
            BoundInvariant Invariant = invariantList[i];
            Counterpart AttributeCounterpart = Invariant.AttributeCounterpart;

            if (i > 0)
                writer.WriteText(" && ", AttributeCounterpart);

            BodyContext? PreviousBody = state.CurrentBody;
            string? PreviousThis = state.ThisReplacement;
            bool WasInMethodClause = state.IsInMethodClause;

            state.CurrentBody = null;
            state.ThisReplacement = thisReplacement;
            state.IsInMethodClause = false;

            try
            {
                _ = recovery.Recover(() => valueWriter.WriteValue(writer, Invariant.Operation));
            }
            finally
            {
                state.CurrentBody = PreviousBody;
                state.ThisReplacement = PreviousThis;
                state.IsInMethodClause = WasInMethodClause;
            }
        }
    }

    // <<keyword>> <<invariant>>, where x is this, or nothing if the type has no invariants.
    private void WriteInvariantClause(DafnyWriter writer, string keyword, INamedTypeSymbol type, Counterpart counterpart)
    {
        if (!invariants.HasInvariants(type))
            return;

        writer.Indent();
        writer.Write(keyword, counterpart);
        writer.WriteSpace();
        WriteInvariant(writer, type, thisReplacement: null);
        writer.WriteLine();
        writer.Unindent();
    }

    private INamedTypeSymbol? GetThisInvariantType(IMethodSymbol member)
    {
        if (member.IsStatic)
            return null;

        if (member.MethodKind == MethodKind.Constructor)
            return invariants.HasInvariants(member.ContainingType) ? member.ContainingType : null;

        if (member.MethodKind == MethodKind.LocalFunction)
            return !captures.IsStaticLocalFunction(member) && DeclarationRules.GetContainingMember(member) is IMethodSymbol Containing ? GetThisInvariantType(Containing) : null;

        INamedTypeSymbol RootType = names.GetRootMethod(member).ContainingType;

        // A function used by the invariant cannot require it: the subset type of the invariant would depend on itself.
        return invariants.HasInvariants(RootType) && !IsUsedByInvariant(member, RootType) ? RootType : null;
    }

    // type <<name>><<typeParameters>> = x: <<base>><<typeArguments>> | <<invariant>> witness *, with x != null ==> for the subset of values that can be null.
    private void WriteSubsetType(DafnyWriter writer, INamedTypeSymbol type, string name, string baseName, bool isNullable, Counterpart nameCounterpart)
    {
        writer.WriteText("type ", nameCounterpart);
        writer.Write(name, nameCounterpart);
        typeParameters.WriteTypeParameters(writer, type, nameCounterpart);
        writer.WriteText($" = {InvariantValueName}: ", nameCounterpart);
        writer.WriteText(baseName, nameCounterpart);
        types.WriteOwnTypeArguments(writer, type, nameCounterpart);
        writer.WriteText(" | ", nameCounterpart);

        if (isNullable)
            writer.WriteText($"{InvariantValueName} != null ==> ", nameCounterpart);

        WriteInvariant(writer, type, InvariantValueName);
        writer.WriteText(" witness *", nameCounterpart);
        writer.WriteLine();
    }

    private void WriteInvariant(DafnyWriter writer, INamedTypeSymbol type, string? thisReplacement)
        => WriteConditions(writer, invariants.GetInvariants(type), thisReplacement);

    // Whether a getter or a pure method is called by the invariant of a type. The invariants are bound in a copy of the compilation, whose symbols are compared by
    // their documentation comment ID.
    private bool IsUsedByInvariant(IMethodSymbol member, INamedTypeSymbol type)
    {
        string? Id = member.OriginalDefinition.GetDocumentationCommentId();

        return Id is not null && invariants.GetInvariants(type).SelectMany(p => p.Operation.DescendantsAndSelf()).Any(p => p switch
        {
            IPropertyReferenceOperation Property => Property.Property.OriginalDefinition.GetMethod?.GetDocumentationCommentId() == Id,
            IInvocationOperation Invocation => Invocation.TargetMethod.OriginalDefinition.GetDocumentationCommentId() == Id,
            _ => false,
        });
    }
}
