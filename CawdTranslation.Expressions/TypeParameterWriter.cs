namespace CSharpV.Cawd.Translation.Expressions;

using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Writes the declarations of type parameters (see the Type Parameters section of the specification).
/// </summary>
/// <param name="framework">The description of the CAWD framework.</param>
/// <param name="names">The names of the translation.</param>
/// <param name="invariants">The invariants of the types.</param>
/// <param name="types">Writes the types.</param>
internal sealed class TypeParameterWriter(FrameworkDescription framework, DafnyNames names, InvariantConditions invariants, TypeWriter types)
{
    /// <summary>
    /// Writes the type parameters of a type declaration: those of its containing types, from the outermost, then its own, with their bounds. Nothing is written if there are none.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The declared type.</param>
    /// <param name="nameCounterpart">The counterpart of the name of the type, used by the tokens that have no C# token.</param>
    /// <exception cref="UnsupportedException">A constraint is not supported.</exception>
    public void WriteTypeParameters(DafnyWriter writer, INamedTypeSymbol type, Counterpart nameCounterpart)
    {
        List<ITypeParameterSymbol> ParameterList = TypeRules.GetAllTypeParameters(type);

        if (ParameterList.Count == 0)
            return;

        TypeParameterListSyntax? OwnList = ParameterList.Count == type.TypeParameters.Length ? GetTypeParameterList(type) : null;

        writer.Write("<", OwnList is null ? nameCounterpart : Counterpart.Of(OwnList.LessThanToken));

        for (int i = 0; i < ParameterList.Count; i++)
        {
            if (i > 0)
            {
                writer.Write(",", OwnList is null ? nameCounterpart : Counterpart.Of(OwnList.Parameters.GetSeparator(i - 1)));
                writer.WriteSpace();
            }

            WriteTypeParameter(writer, ParameterList[i], ParameterList[i].ContainingType.Equals(type, SymbolEqualityComparer.Default) ? null : nameCounterpart);
        }

        writer.Write(">", OwnList is null ? nameCounterpart : Counterpart.Of(OwnList.GreaterThanToken));
    }

    /// <summary>
    /// Writes the declaration of a type parameter, with its bound.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="typeParameter">The type parameter.</param>
    /// <param name="addedCounterpart">The counterpart of all the tokens, such as the name of a nested type for a type parameter of its containing type, or <see langword="null"/> to use the constraints.</param>
    /// <exception cref="UnsupportedException">A constraint is not supported.</exception>
    public void WriteTypeParameter(DafnyWriter writer, ITypeParameterSymbol typeParameter, Counterpart? addedCounterpart)
    {
        Location ParameterLocation = DeclarationRules.GetLocation(typeParameter);
        SupportRules.CheckAttributes(typeParameter, AttributeTarget.Other);
        writer.Write(names.GetTypeParameterName(typeParameter, ParameterLocation), addedCounterpart ?? CounterpartRules.CounterpartOf(typeParameter));

        TypeParameterConstraintClauseSyntax? Clause = GetConstraintClause(typeParameter);
        List<TypeConstraintSyntax> TypeConstraintList = Clause?.Constraints.OfType<TypeConstraintSyntax>().ToList() ?? [];

        if (typeParameter.HasReferenceTypeConstraint)
        {
            if (typeParameter.ReferenceTypeConstraintNullableAnnotation == NullableAnnotation.Annotated)
                throw UnsupportedConstraint(typeParameter, "class?", ParameterLocation);

            // The class constraint gives the equality characteristic, since Dafny rejects object as a bound.
            Counterpart ClassCounterpart = addedCounterpart ?? CounterpartOf(Clause?.Constraints.OfType<ClassOrStructConstraintSyntax>().FirstOrDefault(), typeParameter);
            writer.Write("(", ClassCounterpart);
            writer.Write("==", ClassCounterpart);
            writer.Write(")", ClassCounterpart);
        }

        if (typeParameter.HasValueTypeConstraint || typeParameter.HasUnmanagedTypeConstraint || typeParameter.HasConstructorConstraint || typeParameter.AllowsRefLikeType)
            throw UnsupportedConstraint(typeParameter, "struct, unmanaged, new() or allows ref struct", ParameterLocation);

        for (int i = 0; i < typeParameter.ConstraintTypes.Length; i++)
        {
            Location ConstraintLocation = i < TypeConstraintList.Count ? TypeConstraintList[i].GetLocation() : ParameterLocation;
            Counterpart ConstraintCounterpart = addedCounterpart ?? (i < TypeConstraintList.Count ? Counterpart.Of(TypeConstraintList[i]) : CounterpartRules.CounterpartOf(typeParameter));

            WriteTypeBound(writer, typeParameter, typeParameter.ConstraintTypes[i], typeParameter.ConstraintNullableAnnotations[i], ConstraintCounterpart, ConstraintLocation);
        }
    }

    private static TypeParameterListSyntax? GetTypeParameterList(INamedTypeSymbol type)
        => type.DeclaringSyntaxReferences.Select(p => p.GetSyntax()).OfType<TypeDeclarationSyntax>().Select(p => p.TypeParameterList).FirstOrDefault(p => p is not null);

    private static TypeParameterConstraintClauseSyntax? GetConstraintClause(ITypeParameterSymbol typeParameter)
    {
        ISymbol Declaring = (ISymbol?)typeParameter.DeclaringMethod ?? typeParameter.ContainingType;

        foreach (SyntaxNode Declaration in Declaring.DeclaringSyntaxReferences.Select(p => p.GetSyntax()))
        {
            SyntaxList<TypeParameterConstraintClauseSyntax> Clauses = Declaration switch
            {
                TypeDeclarationSyntax Type => Type.ConstraintClauses,
                MethodDeclarationSyntax Method => Method.ConstraintClauses,
                LocalFunctionStatementSyntax LocalFunction => LocalFunction.ConstraintClauses,
                _ => default,
            };

            foreach (TypeParameterConstraintClauseSyntax Clause in Clauses)
                if (Clause.Name.Identifier.ValueText == typeParameter.Name)
                    return Clause;
        }

        return null;
    }

    private static Counterpart CounterpartOf(SyntaxNode? node, ISymbol fallback)
        => node is not null ? Counterpart.Of(node) : CounterpartRules.CounterpartOf(fallback);

    private void WriteTypeBound(DafnyWriter writer, ITypeParameterSymbol typeParameter, ITypeSymbol constraint, NullableAnnotation annotation, Counterpart counterpart, Location location)
    {
        if (constraint is not INamedTypeSymbol Named || Named.TypeKind is not (TypeKind.Class or TypeKind.Interface) || annotation == NullableAnnotation.Annotated)
            throw UnsupportedConstraint(typeParameter, constraint.ToDisplayString(), location);

        if (invariants.HasInvariants(Named))
            throw UnsupportedException.Create(UnsupportedCode.InvariantTypeAsBound, $"The constraint {constraint.ToDisplayString()} of the type parameter {typeParameter.Name} is a class with invariants.", location);

        if (HasBases(Named))
            throw UnsupportedException.Create(UnsupportedCode.ConstraintWithBases, $"The constraint {constraint.ToDisplayString()} of the type parameter {typeParameter.Name} has bases.", location);

        writer.WriteSpace();
        writer.Write("extends", counterpart);
        writer.WriteSpace();
        types.WriteType(writer, Named.WithNullableAnnotation(NullableAnnotation.NotAnnotated), counterpart, location);
    }

    private static UnsupportedException UnsupportedConstraint(ITypeParameterSymbol typeParameter, string constraint, Location location)
        => UnsupportedException.Create(UnsupportedCode.UnsupportedConstraint, $"The constraint {constraint} of the type parameter {typeParameter.Name} is not supported.", location);

    // A class used as a constraint must have no base class other than object and no interface, and an interface no base interface,
    // in the CAWD framework for a type that it declares.
    private bool HasBases(INamedTypeSymbol type)
        => framework.TryGetType(type, out ManifestType? DeclaredType)
            ? !DeclaredType.Interfaces.IsEmpty || (DeclaredType.BaseClass is string BaseClass && FrameworkDescription.ToDefinitionId(BaseClass) != "T:System.Object")
            : !type.Interfaces.IsEmpty || (type.BaseType is INamedTypeSymbol BaseType && BaseType.SpecialType != SpecialType.System_Object);
}
