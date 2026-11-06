namespace CSharpV.Cawd.Translation;

using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Translates the type parameters of declarations, with their bounds (see the Type Parameters section of the specification).
/// </summary>
internal sealed partial class TranslationSession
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
        List<ITypeParameterSymbol> ParameterList = GetAllTypeParameters(type);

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
    /// Writes the type arguments that a type declaration passes to its trait: the names of all its type parameters, or nothing if it has none.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The declared type.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    public void WriteOwnTypeArguments(DafnyWriter writer, INamedTypeSymbol type, Counterpart counterpart)
        => WriteTypeArguments(writer, type, counterpart, GetLocation(type));

    private static List<ITypeParameterSymbol> GetAllTypeParameters(INamedTypeSymbol type)
    {
        List<ITypeParameterSymbol> ParameterList = type.ContainingType is INamedTypeSymbol Containing ? GetAllTypeParameters(Containing) : [];
        ParameterList.AddRange(type.TypeParameters);

        return ParameterList;
    }

    private static TypeParameterListSyntax? GetTypeParameterList(INamedTypeSymbol type)
        => type.DeclaringSyntaxReferences.Select(p => p.GetSyntax()).OfType<TypeDeclarationSyntax>().Select(p => p.TypeParameterList).FirstOrDefault(p => p is not null);

    // A type parameter of a containing type has the name of the nested type as the counterpart of all its tokens.
    private void WriteTypeParameter(DafnyWriter writer, ITypeParameterSymbol typeParameter, Counterpart? addedCounterpart)
    {
        Location ParameterLocation = GetLocation(typeParameter);
        CheckAttributes(typeParameter, AttributeTarget.Other);
        writer.Write(GetTypeParameterName(typeParameter, ParameterLocation), addedCounterpart ?? CounterpartOf(typeParameter));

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
            Counterpart ConstraintCounterpart = addedCounterpart ?? (i < TypeConstraintList.Count ? Counterpart.Of(TypeConstraintList[i]) : CounterpartOf(typeParameter));

            WriteTypeBound(writer, typeParameter, typeParameter.ConstraintTypes[i], typeParameter.ConstraintNullableAnnotations[i], ConstraintCounterpart, ConstraintLocation);
        }
    }

    private void WriteTypeBound(DafnyWriter writer, ITypeParameterSymbol typeParameter, ITypeSymbol constraint, NullableAnnotation annotation, Counterpart counterpart, Location location)
    {
        if (constraint is not INamedTypeSymbol Named || Named.TypeKind is not (TypeKind.Class or TypeKind.Interface) || annotation == NullableAnnotation.Annotated)
            throw UnsupportedConstraint(typeParameter, constraint.ToDisplayString(), location);

        if (HasInvariants(Named))
            throw UnsupportedException.Create(UnsupportedCode.InvariantTypeAsBound, $"The constraint {constraint.ToDisplayString()} of the type parameter {typeParameter.Name} is a class with invariants.", location);

        if (HasBases(Named))
            throw UnsupportedException.Create(UnsupportedCode.ConstraintWithBases, $"The constraint {constraint.ToDisplayString()} of the type parameter {typeParameter.Name} has bases.", location);

        writer.WriteSpace();
        writer.Write("extends", counterpart);
        writer.WriteSpace();
        WriteType(writer, Named.WithNullableAnnotation(NullableAnnotation.NotAnnotated), counterpart, location);
    }

    // A class used as a constraint must have no base class other than object and no interface, and an interface no base interface,
    // in the CAWD framework for a type that it declares.
    private bool HasBases(INamedTypeSymbol type)
        => framework.TryGetType(type, out ManifestType? DeclaredType)
            ? !DeclaredType.Interfaces.IsEmpty || (DeclaredType.BaseClass is string BaseClass && FrameworkDescription.ToDefinitionId(BaseClass) != "T:System.Object")
            : !type.Interfaces.IsEmpty || (type.BaseType is INamedTypeSymbol BaseType && BaseType.SpecialType != SpecialType.System_Object);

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

    private static Counterpart CounterpartOf(ISymbol symbol)
        => symbol.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is SyntaxNode Node ? Counterpart.Of(Node) : Counterpart.Approximate;

    private static Counterpart CounterpartOf(SyntaxNode? node, ISymbol fallback)
        => node is not null ? Counterpart.Of(node) : CounterpartOf(fallback);

    private static UnsupportedException UnsupportedConstraint(ITypeParameterSymbol typeParameter, string constraint, Location location)
        => UnsupportedException.Create(UnsupportedCode.UnsupportedConstraint, $"The constraint {constraint} of the type parameter {typeParameter.Name} is not supported.", location);

    // string is not supported as the type argument of a type parameter with the class constraint, through which the code could compare strings by reference.
    private static void CheckStringTypeArguments(ImmutableArray<ITypeParameterSymbol> typeParameters, ImmutableArray<ITypeSymbol> typeArguments, Location location)
    {
        for (int i = 0; i < typeParameters.Length && i < typeArguments.Length; i++)
            if (typeArguments[i].SpecialType == SpecialType.System_String && typeParameters[i].HasReferenceTypeConstraint)
                throw UnsupportedException.Create(UnsupportedCode.StringConversion, $"The type argument string of the type parameter {typeParameters[i].Name} has the class constraint.", location);
    }
}
