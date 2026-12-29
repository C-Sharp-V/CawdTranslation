namespace CSharpV.Cawd.Translation.Analysis;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Decides whether a member of .NET can run the <c>Equals</c>, <c>GetHashCode</c>, <c>CompareTo</c> or <c>ToString</c> method of a type of the compilations (see the Read-Only Methods section of the specification).
/// </summary>
internal sealed class UserCodeRules
{
    // The methods that .NET can call on a value.
    private static readonly ImmutableArray<string> CalledNames = [nameof(Equals), nameof(GetHashCode), nameof(ToString), "CompareTo", "PrintMembers"];

    // The members of sequences and of collections without keys that compare elements or convert them to a string.
    private static readonly ImmutableArray<string> ComparingNames = [.. CalledNames, "Contains", "IndexOf", "LastIndexOf", "Remove", "Replace", "Sort", "BinarySearch", "SequenceEqual"];

    // The types whose other members don't compare elements.
    private static readonly ImmutableArray<string> PlainTypeNames = ["List", "Queue", "Stack", "ImmutableArray", "Enumerable", "ImmutableArrayExtensions", "Span", "ReadOnlySpan"];

    private readonly HashSet<ITypeSymbol> InProgressSet = new(SymbolEqualityComparer.Default);

    /// <summary>
    /// Finds a type whose methods a member of .NET can call, and that can be declared in the compilations.
    /// </summary>
    /// <param name="member">The method, the constructor or the accessor.</param>
    /// <param name="receiver">The receiver, or <see langword="null"/> if there is none.</param>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The type, or <see langword="null"/> if the member can only run the code of .NET.</returns>
    public ITypeSymbol? FindCalledType(IMethodSymbol member, IOperation? receiver, IEnumerable<IArgumentOperation> arguments)
    {
        IMethodSymbol Method = member.ReducedFrom ?? member;
        INamedTypeSymbol Type = Method.ContainingType;
        bool IsPlainRead = member.AssociatedSymbol is IPropertySymbol { IsIndexer: false };

        if (IsPlainRead || (PlainTypeNames.Contains(Type.Name) && !ComparingNames.Contains(Method.Name)))
            return null;

        // The values of a dictionary are compared only by the methods that search one.
        bool IsKeyOnly = Type.Name.Contains("Dictionary", StringComparison.Ordinal) && Method.Name != "ContainsValue" && !CalledNames.Contains(Method.Name);
        IEnumerable<ITypeSymbol> TypeList = Type.IsGenericType
            ? IsKeyOnly ? Type.TypeArguments.Take(1) : Type.TypeArguments
            : [.. member.TypeArguments, .. GetObjectTypes(Type, receiver, arguments)];

        return TypeList.FirstOrDefault(p => !IsKnownType(p));
    }

    /// <summary>
    /// Gets whether the values of a type can only have the comparisons, the hash code and the string of .NET, or those that C# generates for a record.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if no method of the compilations runs; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// The value of an interface, of a type parameter or of a class that is not sealed can have a type that is not known. A record has no derived record, which is
    /// not supported. Arrays are compared as references.
    /// </remarks>
    public bool IsKnownType(ITypeSymbol type)
    {
        if (type is IArrayTypeSymbol || type.TypeKind is TypeKind.Enum or TypeKind.Delegate)
            return true;

        if (type is not INamedTypeSymbol Named || !HasNoDerivedType(Named))
            return false;

        if (!InProgressSet.Add(Named))
            return true;

        try
        {
            return Named.TypeArguments.All(IsKnownType) && (Named.IsTupleType || Named.DeclaringSyntaxReferences.IsEmpty || HasGeneratedMethods(Named));
        }
        finally
        {
            _ = InProgressSet.Remove(Named);
        }
    }

    // A record of the compilations has no derived record, which is not supported.
    private static bool HasNoDerivedType(INamedTypeSymbol type)
        => type.IsSealed || type.IsValueType || (type.IsRecord && !type.DeclaringSyntaxReferences.IsEmpty);

    // The types of the values that a member receives as objects.
    private static IEnumerable<ITypeSymbol> GetObjectTypes(INamedTypeSymbol type, IOperation? receiver, IEnumerable<IArgumentOperation> arguments)
    {
        if (type.SpecialType == SpecialType.System_Object && receiver?.Type is ITypeSymbol ReceiverType)
            yield return ReceiverType;

        foreach (IArgumentOperation Argument in arguments)
        {
            ITypeSymbol? ParameterType = Argument.Parameter?.Type;

            if (ParameterType?.SpecialType == SpecialType.System_Object && OperationRules.StripReferenceConversion(Argument.Value).Type is ITypeSymbol ValueType)
                yield return ValueType;
            else if (ParameterType is not null && TypeRules.GetEnumerableElementType(ParameterType) is ITypeSymbol { SpecialType: SpecialType.System_Object } ElementType)
                yield return ElementType;
        }
    }

    // Whether a type of the compilations, and its base classes, declare none of the methods. The methods generated for a record, and those of a structure,
    // call the methods of the fields.
    private bool HasGeneratedMethods(INamedTypeSymbol type)
    {
        for (INamedTypeSymbol? Current = type; Current is not null && !Current.DeclaringSyntaxReferences.IsEmpty; Current = Current.BaseType)
        {
            if (Current.GetMembers().Any(p => p is IMethodSymbol { IsImplicitlyDeclared: false, IsStatic: false } && CalledNames.Contains(p.Name.Split('.')[^1])))
                return false;

            if ((Current.IsRecord || Current.IsValueType) && !Current.GetMembers().OfType<IFieldSymbol>().Where(p => !p.IsStatic).All(p => IsKnownType(p.Type)))
                return false;
        }

        return true;
    }
}
