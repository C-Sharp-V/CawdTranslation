namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Reads, binds and translates the <c>&lt;invariant&gt;</c> tags of classes and structures, with the subset types and the conversion function that carry them
/// (see the Invariants section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    private const string InvariantValueName = "x";

    /// <summary>
    /// Writes the invariant of a type: the conjunction of its invariants, or nothing if it has none.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The type.</param>
    /// <param name="thisReplacement">The translation of <c>this</c>, or <see langword="null"/> to translate it as in the members of the type.</param>
    private void WriteInvariant(DafnyWriter writer, INamedTypeSymbol type, string? thisReplacement)
    {
        List<BoundInvariant> InvariantList = Invariants.GetInvariants(type);

        for (int i = 0; i < InvariantList.Count; i++)
        {
            BoundInvariant Invariant = InvariantList[i];
            Counterpart AttributeCounterpart = Invariant.AttributeCounterpart;

            if (i > 0)
                writer.WriteText(" && ", AttributeCounterpart);

            BodyContext? PreviousBody = State.CurrentBody;
            string? PreviousThis = ThisReplacement;

            State.CurrentBody = null;
            ThisReplacement = thisReplacement;

            try
            {
                _ = Recovery.Recover(() => WriteValue(writer, Invariant.Operation));
            }
            finally
            {
                State.CurrentBody = PreviousBody;
                ThisReplacement = PreviousThis;
            }
        }
    }

    /// <summary>
    /// Writes <c>ensures &lt;&lt;invariant&gt;&gt;</c> for a Dafny constructor of a class with invariants, where <c>x</c> is <c>this</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The class.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    private void WriteInvariantClause(DafnyWriter writer, INamedTypeSymbol type, Counterpart counterpart)
        => WriteInvariantClause(writer, EnsuresKeyword, type, counterpart);

    // <<keyword>> <<invariant>>, where x is this, or nothing if the type has no invariants.
    private void WriteInvariantClause(DafnyWriter writer, string keyword, INamedTypeSymbol type, Counterpart counterpart)
    {
        if (!Invariants.HasInvariants(type))
            return;

        writer.Indent();
        writer.Write(keyword, counterpart);
        writer.WriteSpace();
        WriteInvariant(writer, type, thisReplacement: null);
        writer.WriteLine();
        writer.Unindent();
    }

    /// <summary>
    /// Writes <c>requires &lt;&lt;invariant&gt;&gt;</c> for an instance member, where <c>x</c> is <c>this</c>, if the member relies on the invariant of its
    /// instance.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="member">The code member, or a constructor for its body method.</param>
    private void WriteThisInvariantClause(DafnyWriter writer, IMethodSymbol member)
    {
        if (GetThisInvariantType(member) is INamedTypeSymbol Type)
            WriteInvariantClause(writer, RequiresKeyword, Type, Invariants.GetInvariants(Type)[0].AttributeCounterpart);
    }

    /// <summary>
    /// Gets the type whose invariant an instance member requires of <c>this</c>: the class or the structure that declares its root method, so that the clause of
    /// an override is the clause of the member it overrides, or, for a local function that uses <c>this</c>, the type of its containing member.
    /// </summary>
    /// <param name="member">The code member.</param>
    /// <returns>The type, or <see langword="null"/> if the member requires no invariant.</returns>
    private INamedTypeSymbol? GetThisInvariantType(IMethodSymbol member)
    {
        if (member.IsStatic)
            return null;

        if (member.MethodKind == MethodKind.Constructor)
            return Invariants.HasInvariants(member.ContainingType) ? member.ContainingType : null;

        if (member.MethodKind == MethodKind.LocalFunction)
            return !IsStaticLocalFunction(member) && DeclarationRules.GetContainingMember(member) is IMethodSymbol Containing ? GetThisInvariantType(Containing) : null;

        INamedTypeSymbol RootType = Names.GetRootMethod(member).ContainingType;

        // A function used by the invariant cannot require it: the subset type of the invariant would depend on itself.
        return Invariants.HasInvariants(RootType) && !IsUsedByInvariant(member, RootType) ? RootType : null;
    }

    // Whether a getter or a pure method is called by the invariant of a type. The invariants are bound in a copy of the compilation, whose symbols are compared by
    // their documentation comment ID.
    private bool IsUsedByInvariant(IMethodSymbol member, INamedTypeSymbol type)
    {
        string? Id = member.OriginalDefinition.GetDocumentationCommentId();

        return Id is not null && Invariants.GetInvariants(type).SelectMany(p => p.Operation.DescendantsAndSelf()).Any(p => p switch
        {
            IPropertyReferenceOperation Property => Property.Property.OriginalDefinition.GetMethod?.GetDocumentationCommentId() == Id,
            IInvocationOperation Invocation => Invocation.TargetMethod.OriginalDefinition.GetDocumentationCommentId() == Id,
            _ => false,
        });
    }

    /// <summary>
    /// Writes the subset types and the conversion function of a class or a structure with invariants, after its declaration.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The type.</param>
    /// <param name="nameCounterpart">The counterpart of the name of the type.</param>
    private void WriteInvariantDeclarations(DafnyWriter writer, INamedTypeSymbol type, Counterpart nameCounterpart)
    {
        if (!Invariants.HasInvariants(type))
            return;

        Location TypeLocation = DeclarationRules.GetLocation(type);
        bool IsStructure = type.TypeKind == TypeKind.Struct;
        string BaseName = Names.GetTypeName(type, IsStructure ? IdentifierKind.Datatype : IdentifierKind.Trait, TypeLocation);
        string SubsetName = Names.GetTypeName(type, IdentifierKind.InvariantSubset, TypeLocation);
        string ConversionName = Names.GetTypeName(type, IdentifierKind.InvariantConversion, TypeLocation);

        writer.WriteLine();
        WriteSubsetType(writer, type, SubsetName, BaseName, isNullable: false, nameCounterpart);

        if (!IsStructure)
            WriteSubsetType(writer, type, Names.GetTypeName(type, IdentifierKind.NullableInvariantSubset, TypeLocation), $"{BaseName}?", isNullable: true, nameCounterpart);

        writer.WriteText("function {:axiom} ", nameCounterpart);
        writer.Write(ConversionName, nameCounterpart);
        WriteTypeParameters(writer, type, nameCounterpart);
        writer.WriteText($"({InvariantValueName}: ", nameCounterpart);
        writer.Write(BaseName, nameCounterpart);
        Types.WriteOwnTypeArguments(writer, type, nameCounterpart);
        writer.WriteText("): ", nameCounterpart);
        writer.Write(SubsetName, nameCounterpart);
        Types.WriteOwnTypeArguments(writer, type, nameCounterpart);
        writer.WriteLine();
        writer.Indent();
        writer.WriteText("ensures ", nameCounterpart);
        writer.Write(ConversionName, nameCounterpart);
        Types.WriteOwnTypeArguments(writer, type, nameCounterpart);
        writer.WriteText($"({InvariantValueName}) == {InvariantValueName}", nameCounterpart);
        writer.WriteLine();
        writer.Unindent();
    }

    // type <<name>><<typeParameters>> = x: <<base>><<typeArguments>> | <<invariant>> witness *, with x != null ==> for the subset of values that can be null.
    private void WriteSubsetType(DafnyWriter writer, INamedTypeSymbol type, string name, string baseName, bool isNullable, Counterpart nameCounterpart)
    {
        writer.WriteText("type ", nameCounterpart);
        writer.Write(name, nameCounterpart);
        WriteTypeParameters(writer, type, nameCounterpart);
        writer.WriteText($" = {InvariantValueName}: ", nameCounterpart);
        writer.WriteText(baseName, nameCounterpart);
        Types.WriteOwnTypeArguments(writer, type, nameCounterpart);
        writer.WriteText(" | ", nameCounterpart);

        if (isNullable)
            writer.WriteText($"{InvariantValueName} != null ==> ", nameCounterpart);

        WriteInvariant(writer, type, InvariantValueName);
        writer.WriteText(" witness *", nameCounterpart);
        writer.WriteLine();
    }

    // l_<<#name>><<typeArguments>>(<<value>>), the conversion of a value of the trait or the datatype of a type with invariants.
    private void WriteInvariantConversion(DafnyWriter writer, INamedTypeSymbol type, Counterpart counterpart, Action<DafnyWriter> writeValue)
    {
        Location TypeLocation = DeclarationRules.GetLocation(type);

        Dependencies.RequireType(type);
        writer.Write(Names.GetTypeName(type, IdentifierKind.InvariantConversion, TypeLocation), counterpart);
        Types.WriteTypeArguments(writer, type, counterpart, TypeLocation);
        writer.Write("(", counterpart);
        writeValue(writer);
        writer.Write(")", counterpart);
    }
}
