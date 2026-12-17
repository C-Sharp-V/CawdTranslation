namespace CSharpV.Cawd.Translation;

using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

/// <content>
/// Recognizes the code produced by a code generator, which is not translated, and declares the generated types that translated code uses (see the Generated
/// Code section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    /// <summary>
    /// Gets whether a method, a constructor or an accessor of a generated type is declared: a member declared by the type itself, accessible to the code of its
    /// assembly, whose declaration can be generated.
    /// </summary>
    /// <param name="method">The member.</param>
    /// <returns><see langword="true"/> if the member is declared; otherwise, <see langword="false"/>.</returns>
    private bool IsDeclaredGeneratedMethod(IMethodSymbol method)
        => Excluded.IsExcludedType(method.ContainingType) && IsGeneratedCandidate(method.OriginalDefinition, isCollection: false, isInternalVisible: true) && GetGenerationFailure(method) is null;

    /// <summary>
    /// Declares a generated type that translated code uses, as an external type, without recording its assembly as trusted. An enum is translated, since it has
    /// no code to verify.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <exception cref="UnsupportedException">The type is not a class, an interface, an enum or a structure, or its base class is not resolved.</exception>
    private void TranslateGeneratedType(INamedTypeSymbol type)
    {
        if (type.TypeKind == TypeKind.Enum)
        {
            TranslateEnum(type);
            return;
        }

        DafnyWriter Writer = new();
        string Name;

        if (type.TypeKind == TypeKind.Struct)
        {
            Name = Names.GetTypeName(type, IdentifierKind.Datatype, Location.None);
            WriteExternalStructure(Writer, type, Name, IsDeclaredGeneratedMethod);
        }
        else if (type.TypeKind == TypeKind.Interface)
        {
            Name = Names.GetTypeName(type, IdentifierKind.Interface, Location.None);
            WriteGeneratedTrait(Writer, type, Name, Externals.GetExternalBases(type), IsDeclaredGeneratedMethod);
        }
        else if (type.TypeKind == TypeKind.Class)
        {
            Name = Names.GetTypeName(type, IdentifierKind.Class, Location.None);
            WriteExternalClass(Writer, type, Name, IsDeclaredGeneratedMethod);
        }
        else
        {
            throw SupportRules.UnsupportedKind(type);
        }

        FileList.Add(new DafnyFile { Name = $"{Name}.dfy", Content = Writer.ToFile($"{Name}.dfy").Content });
    }

    /// <summary>
    /// Gets whether a generated member is declared: a member of a generated type that its declaration lists, or a method or an accessor of a type written by
    /// hand whose declaration can be generated.
    /// </summary>
    /// <param name="method">The generated member.</param>
    /// <returns><see langword="true"/> if the member is declared; otherwise, <see langword="false"/>.</returns>
    private bool IsDeclaredGeneratedMember(IMethodSymbol method)
        => Excluded.IsExcludedType(method.ContainingType)
            ? IsDeclaredGeneratedMethod(method)
            : method.MethodKind is MethodKind.Ordinary or MethodKind.PropertyGet or MethodKind.PropertySet && GetGenerationFailure(method) is null;

    // A use of a generated or unverified member that is not declared is not supported.
    private void CheckDeclaredGeneratedMember(IMethodSymbol method, Location location)
    {
        if (Excluded.IsExcludedMember(method) && !IsDeclaredGeneratedMember(method.OriginalDefinition))
            throw UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, $"The member {method.ToDisplayString()} is {(Excluded.IsGeneratedMember(method) ? "generated" : "unverified")} code, which is not declared.", location, method);
    }

    // The declaration without body of a generated method, or of the accessors of a generated property, of a type written by hand, once. A member whose
    // declaration cannot be generated is not declared. An instance method of a structure has the {:axiom} attribute, since a datatype has no abstract method.
    private void WriteGeneratedMember(DafnyWriter writer, INamedTypeSymbol type, ISymbol member, HashSet<ISymbol> writtenSet, ref bool isFirst)
    {
        if (!writtenSet.Add(member.OriginalDefinition))
            return;

        IEnumerable<IMethodSymbol> Methods = member is IPropertySymbol Property ? new[] { Property.GetMethod, Property.SetMethod }.OfType<IMethodSymbol>() : [(IMethodSymbol)member];

        foreach (IMethodSymbol Method in Methods.Where(IsDeclaredGeneratedMember))
        {
            BodyText.WriteSeparator(writer, ref isFirst);
            WriteGeneratedMethod(writer, Method, GetImplementedSignature(Method), isRedeclaration: type.TypeKind == TypeKind.Struct && !Method.IsStatic);
        }
    }

    // The redeclaration, with the {:axiom} attribute, of each generated instance method and accessor of a class written by hand, which Dafny requires in the
    // class since the trait declares them without body.
    private void WriteGeneratedRedeclarations(DafnyWriter writer, INamedTypeSymbol type, ref bool isFirst)
    {
        foreach (IMethodSymbol Method in GetSortedMembers(type).Where(p => !p.IsStatic && p.MethodKind is MethodKind.Ordinary or MethodKind.PropertyGet or MethodKind.PropertySet && Excluded.IsExcludedMember(p) && IsDeclaredGeneratedMember(p)))
        {
            BodyText.WriteSeparator(writer, ref isFirst);
            WriteGeneratedMethod(writer, Method, Method, isRedeclaration: true);
        }
    }
}
