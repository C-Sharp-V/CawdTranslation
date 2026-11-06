namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Contracts.Catalog;
using CSharpV.Models;
using Microsoft.CodeAnalysis;

/// <summary>
/// Decides whether a method declared in the framework can throw, from its contract in the contract catalog (see the Throwing Methods section of the specification).
/// </summary>
internal sealed partial class TranslationSession
{
    private const string MethodPrefix = "M:";
    private const string PropertyPrefix = "P:";

    /// <summary>
    /// Gets whether a method declared in the framework can throw: its contract documents an exception that is not an argument exception, and doesn't state that it doesn't throw.
    /// A method or an accessor without contract, and a framework function, cannot throw.
    /// </summary>
    /// <param name="method">The method, without source.</param>
    /// <returns><see langword="true"/> if the method can throw; otherwise, <see langword="false"/>.</returns>
    public bool FrameworkMethodCanThrow(IMethodSymbol method)
    {
        IMethodSymbol Method = method.OriginalDefinition;

        return !framework.IsFunction(Method, out _) &&
               GetFrameworkContract(Method) is MemberContract Contract &&
               !Contract.NoThrow &&
               Contract.Exceptions.Any(p => !IsArgumentExceptionName(p));
    }

    // The contract of a method, or of an accessor in the entry of its property, with the inherited documentation.
    private MemberContract? GetFrameworkContract(IMethodSymbol method)
        => method.AssociatedSymbol is IPropertySymbol Property
            ? GetPropertyEntry(Property) is PropertyContract Entry
                ? method.MethodKind == MethodKind.PropertyGet ? Entry.GetterContract : Entry.SetterContract
                : null
            : GetMethodEntry(method)?.Contract;

    // The chain of inherited documentation is followed until an entry that inherits nothing. It is abandoned, and the entry of the member itself gives the
    // contract, if it comes back to a member already queried or if an inherited member has no entry.
    private MethodContract? GetMethodEntry(IMethodSymbol method)
    {
        MethodContract? Entry = QueryMethod(method);
        HashSet<string> VisitedSet = new(StringComparer.Ordinal) { GetId(method) };
        IMethodSymbol Current = method;
        MethodContract? Inherited = Entry;

        while (Inherited?.InheritDoc is FullMemberName Name)
        {
            IMethodSymbol? Next = Name == FullMemberName.Empty ? GetInheritedMethod(Current) : FindMember<IMethodSymbol>(Name);

            if (Next is null || !VisitedSet.Add(GetId(Next)) || QueryMethod(Next) is not MethodContract NextEntry)
                return Entry;

            Current = Next;
            Inherited = NextEntry;
        }

        return Inherited;
    }

    private PropertyContract? GetPropertyEntry(IPropertySymbol property)
    {
        PropertyContract? Entry = QueryProperty(property);
        HashSet<string> VisitedSet = new(StringComparer.Ordinal) { GetId(property) };
        IPropertySymbol Current = property;
        PropertyContract? Inherited = Entry;

        while (Inherited?.InheritDoc is FullMemberName Name)
        {
            IPropertySymbol? Next = Name == FullMemberName.Empty ? GetInheritedProperty(Current) : FindMember<IPropertySymbol>(Name);

            if (Next is null || !VisitedSet.Add(GetId(Next)) || QueryProperty(Next) is not PropertyContract NextEntry)
                return Entry;

            Current = Next;
            Inherited = NextEntry;
        }

        return Inherited;
    }

    private static string GetId(ISymbol symbol)
        => symbol.OriginalDefinition.GetDocumentationCommentId() ?? symbol.Name;

    private MethodContract? QueryMethod(IMethodSymbol method)
        => TryGetContractAssembly(method.ContainingType, out string? Assembly, out Version? Version) &&
           ContractCatalog.TryGetMethodContract(Assembly, Version, GetId(method)[MethodPrefix.Length..], out MethodContract Contract)
            ? Contract
            : null;

    private PropertyContract? QueryProperty(IPropertySymbol property)
        => TryGetContractAssembly(property.ContainingType, out string? Assembly, out Version? Version) &&
           ContractCatalog.TryGetPropertyContract(Assembly, Version, GetId(property)[PropertyPrefix.Length..], out PropertyContract Contract)
            ? Contract
            : null;

    // The assembly of a type in the manifest if the framework declares it, and the assembly that contains it otherwise, with its contract version: the version
    // of the manifest, or the contract version of an external assembly.
    private bool TryGetContractAssembly(INamedTypeSymbol type, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? assembly, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Version? version)
    {
        bool IsDeclared = framework.TryGetType(type.OriginalDefinition, out ManifestType? DeclaredType);

        assembly = IsDeclared && DeclaredType is not null ? DeclaredType.Assembly : type.ContainingAssembly?.Identity.Name;
        version = null;

        return assembly is not null && (IsDeclared ? framework.TryGetContractVersion(assembly, out version) : TryGetExternalContractVersion(type.ContainingAssembly, out version));
    }

    // The method that a method overrides, or the first interface method that it implements and that has an entry in the catalog.
    private IMethodSymbol? GetInheritedMethod(IMethodSymbol method)
    {
        if (method.OverriddenMethod is IMethodSymbol Overridden)
            return Overridden.OriginalDefinition;

        foreach (IMethodSymbol Member in method.ContainingType.AllInterfaces.SelectMany(p => p.GetMembers().OfType<IMethodSymbol>()))
            if (SymbolEqualityComparer.Default.Equals(method.ContainingType.FindImplementationForInterfaceMember(Member)?.OriginalDefinition, method) && QueryMethod(Member) is not null)
                return Member.OriginalDefinition;

        return null;
    }

    private IPropertySymbol? GetInheritedProperty(IPropertySymbol property)
    {
        if (property.OverriddenProperty is IPropertySymbol Overridden)
            return Overridden.OriginalDefinition;

        foreach (IPropertySymbol Member in property.ContainingType.AllInterfaces.SelectMany(p => p.GetMembers().OfType<IPropertySymbol>()))
            if (SymbolEqualityComparer.Default.Equals(property.ContainingType.FindImplementationForInterfaceMember(Member)?.OriginalDefinition, property) && QueryProperty(Member) is not null)
                return Member.OriginalDefinition;

        return null;
    }

    // The member named by an inherited documentation, found in the compilations by the name of its type and its signature.
    private TSymbol? FindMember<TSymbol>(FullMemberName name)
        where TSymbol : class, ISymbol
    {
        foreach (Compilation Compilation in compilations)
            if (Compilation.GetTypeByMetadataName($"{name.Namespace}.{name.TypeName}") is INamedTypeSymbol Type)
                return Type.GetMembers().OfType<TSymbol>().FirstOrDefault(p => GetId(p).EndsWith($".{name.Signature}", StringComparison.Ordinal));

        return null;
    }

    // An exception documented by a contract is an argument exception if its type derives from System.ArgumentException. A type that is not found is not one.
    private bool IsArgumentExceptionName(FullTypeName name)
        => compilations.Select(p => p.GetTypeByMetadataName($"{name.Namespace}.{name.TypeName}")).FirstOrDefault(p => p is not null) is INamedTypeSymbol Type && IsArgumentException(Type);
}
