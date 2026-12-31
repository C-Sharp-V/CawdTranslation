namespace CSharpV.Cawd.Translation.Analysis;

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

/// <summary>
/// Finds the types of the objects that a value can lead to, for the contract helper <c>IsUnmodified</c>, and the types that no object has in common (see the Contract Helpers section of the specification).
/// </summary>
internal static class ReachableTypes
{
    // The full names of types, without the annotations of nullable types.
    private static readonly SymbolDisplayFormat NameFormat = SymbolDisplayFormat.FullyQualifiedFormat;

    /// <summary>
    /// Gets the types of the objects that a value can lead to: its own type, those of its elements and of its fields, including those of the derived classes of its assembly, and so on.
    /// </summary>
    /// <param name="type">The type of the value.</param>
    /// <returns>The arrays, classes and interfaces, each one once.</returns>
    public static List<ITypeSymbol> Get(ITypeSymbol type)
    {
        List<ITypeSymbol> TypeList = [];
        HashSet<string> VisitedSet = new(StringComparer.Ordinal);
        Stack<ITypeSymbol> PendingStack = new([type]);

        while (PendingStack.Count > 0)
        {
            ITypeSymbol Current = PendingStack.Pop().WithNullableAnnotation(NullableAnnotation.NotAnnotated);

            if (!VisitedSet.Add(GetName(Current)))
                continue;

            if (IsObjectType(Current))
                TypeList.Add(Current);

            foreach (ITypeSymbol Part in GetParts(Current))
                PendingStack.Push(Part);
        }

        return TypeList;
    }

    /// <summary>
    /// Gets whether the values of a type are objects that can change: an array, a class or an interface, other than <see cref="object"/>, <see cref="string"/>, <see cref="IEnumerable{T}"/>, the delegates and the types of MpfrDotNet, which are translated as values.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the values of the type are such objects; otherwise, <see langword="false"/>.</returns>
    public static bool IsObjectType(ITypeSymbol type)
        => type is IArrayTypeSymbol { Rank: 1 } ||
           (type is INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Interface, IsStatic: false, IsAnonymousType: false } &&
            type.OriginalDefinition.SpecialType is not (SpecialType.System_Object or SpecialType.System_String or SpecialType.System_Collections_IEnumerable or SpecialType.System_Collections_Generic_IEnumerable_T) &&
            !TypeRules.IsExternalValueType(type));

    /// <summary>
    /// Gets whether no object can have both types: C# has a single base class, and an object has one runtime type.
    /// </summary>
    /// <param name="type">The first type.</param>
    /// <param name="other">The second type.</param>
    /// <returns><see langword="true"/> if no object has both types; <see langword="false"/> if it is not known.</returns>
    /// <remarks>
    /// An array of a class can be an array of a derived class at run time. Two constructed types of a generic type with type parameters can be the same type.
    /// </remarks>
    public static bool IsUnrelated(ITypeSymbol type, ITypeSymbol other)
        => (type, other) switch
        {
            (IArrayTypeSymbol Array, IArrayTypeSymbol OtherArray) => IsUnrelatedElement(Array.ElementType, OtherArray.ElementType),
            (IArrayTypeSymbol, INamedTypeSymbol Named) => Named.TypeKind == TypeKind.Class,
            (INamedTypeSymbol Named, IArrayTypeSymbol) => Named.TypeKind == TypeKind.Class,
            (INamedTypeSymbol Named, INamedTypeSymbol OtherNamed) => IsUnrelatedNamed(Named, OtherNamed),
            _ => false,
        };

    private static bool IsUnrelatedElement(ITypeSymbol type, ITypeSymbol other)
        => !HasTypeParameter(type) && !HasTypeParameter(other) && GetName(type) != GetName(other) && ((type.IsValueType && other.IsValueType) || type.IsValueType != other.IsValueType || IsUnrelated(type, other));

    private static bool IsUnrelatedNamed(INamedTypeSymbol type, INamedTypeSymbol other)
    {
        bool IsClass = type.TypeKind == TypeKind.Class;
        bool IsOtherClass = other.TypeKind == TypeKind.Class;

        return IsClass && IsOtherClass
            ? IsUnrelatedClass(type, other)
            : (IsClass && type.IsSealed && !HasInterface(type, other)) || (IsOtherClass && other.IsSealed && !HasInterface(other, type));
    }

    private static bool IsUnrelatedClass(INamedTypeSymbol type, INamedTypeSymbol other)
        => GetDefinition(type) == GetDefinition(other)
            ? !HasTypeParameter(type) && !HasTypeParameter(other) && GetName(type) != GetName(other)
            : !HasBase(type, other) && !HasBase(other, type);

    private static bool HasBase(INamedTypeSymbol type, INamedTypeSymbol other)
        => type.BaseType is INamedTypeSymbol Base && (GetDefinition(Base) == GetDefinition(other) || HasBase(Base, other));

    private static bool HasInterface(INamedTypeSymbol type, INamedTypeSymbol other)
        => type.AllInterfaces.Any(p => GetDefinition(p) == GetDefinition(other));

    /// <summary>
    /// Gets whether a type contains a type parameter.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type contains a type parameter; otherwise, <see langword="false"/>.</returns>
    public static bool HasTypeParameter(ITypeSymbol type)
        => type switch
        {
            ITypeParameterSymbol => true,
            IArrayTypeSymbol Array => HasTypeParameter(Array.ElementType),
            INamedTypeSymbol Named => TypeRules.GetAllTypeArguments(Named).Any(HasTypeParameter),
            _ => false,
        };

    // The types are those of different compilations, since a condition is bound in a copy of the code: their symbols cannot be compared.
    private static string GetName(ITypeSymbol type)
        => type.ToDisplayString(NameFormat);

    private static string GetDefinition(INamedTypeSymbol type)
        => GetName(type.OriginalDefinition);

    private static IEnumerable<ITypeSymbol> GetParts(ITypeSymbol type)
        => type switch
        {
            IArrayTypeSymbol Array => [Array.ElementType],
            INamedTypeSymbol { TypeKind: not (TypeKind.Enum or TypeKind.Delegate) } Named => [.. TypeRules.GetAllTypeArguments(Named), .. GetFieldTypes(Named)],
            _ => [],
        };

    // The fields of a class of the program include those of its derived classes, whose instances it can designate, and an interface leads to the classes that
    // implement it.
    private static IEnumerable<ITypeSymbol> GetFieldTypes(INamedTypeSymbol type)
    {
        if (type.DeclaringSyntaxReferences.IsEmpty)
            return [];

        IEnumerable<INamedTypeSymbol> TypeList =
            type.TypeKind == TypeKind.Class ? [type, .. GuardedState.GetTypeAndDerivedTypes(type).Where(p => !SymbolEqualityComparer.Default.Equals(p, type.OriginalDefinition) && !p.IsGenericType)] :
            type.TypeKind == TypeKind.Interface ? GuardedState.GetTypesOf(type.ContainingAssembly).Where(p => p.TypeKind == TypeKind.Class && !p.IsGenericType && HasInterface(p, type)) :
            [type];

        return TypeList.SelectMany(GetOwnAndBaseFields).Select(p => p.Type);
    }

    private static IEnumerable<IFieldSymbol> GetOwnAndBaseFields(INamedTypeSymbol type)
    {
        for (INamedTypeSymbol? Current = type; Current is not null; Current = Current.BaseType)
            foreach (IFieldSymbol Field in Current.GetMembers().OfType<IFieldSymbol>().Where(p => !p.IsStatic))
                yield return Field;
    }
}
