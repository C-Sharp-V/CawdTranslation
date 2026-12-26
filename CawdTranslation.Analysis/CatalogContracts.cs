namespace CSharpV.Cawd.Translation.Analysis;

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Contracts.Catalog;
using CSharpV.Models;
using Microsoft.CodeAnalysis;

/// <summary>
/// Decides whether a method declared in the framework can throw, from its contract in the contract catalog (see the Throwing Methods section of the specification).
/// </summary>
/// <param name="framework">The description of the CAWD framework.</param>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="externals">The external types.</param>
internal sealed class CatalogContracts(FrameworkDescription framework, SourceCompilations sources, ExternalTypes externals)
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
               Contract.ThrowBehavior != ThrowBehavior.NoThrow &&
               Contract.Exceptions.Any(p => !IsArgumentExceptionName(p));
    }

    /// <summary>
    /// Gets the preconditions and the postconditions of the effective contract of a member without source, each with the member that states it: the
    /// preconditions of a member, if it has any, replace those it inherits, and its postconditions are added to those it inherits.
    /// </summary>
    /// <param name="method">The method, the constructor or the accessor.</param>
    /// <returns>The conditions, not bound, the preconditions first.</returns>
    public List<CatalogCondition> GetConditions(IMethodSymbol method)
    {
        List<(IMethodSymbol Member, MemberContract Contract)> ChainList = [];

        foreach ((IMethodSymbol? Member, MemberContract? Contract) in GetContractChain(method.OriginalDefinition))
            if (Member is not null && Contract is not null)
                ChainList.Add((Member, Contract));

        (IMethodSymbol Member, MemberContract Contract) Closest = ChainList.FirstOrDefault(p => p.Contract.Preconditions.Length > 0);
        IEnumerable<CatalogCondition> Preconditions = Closest.Contract is null ? [] : Closest.Contract.Preconditions.Select(p => new CatalogCondition(Closest.Member, IsPostcondition: false, p.Condition));
        IEnumerable<CatalogCondition> Postconditions = Enumerable.Reverse(ChainList).SelectMany(p => p.Contract.Postconditions.Select(q => new CatalogCondition(p.Member, IsPostcondition: true, q.Condition)));

        return [.. Preconditions, .. Postconditions];
    }

    // The effective contract of a method, or of an accessor in the entries of its property, combined with the inherited contracts.
    private MemberContract? GetFrameworkContract(IMethodSymbol method)
        => CombineContracts(GetContractChain(method).Select(p => p.Contract));

    // The contracts of the chain of inherited documentation of a method or an accessor, each with its member, from the member itself. A property of the chain
    // can have no accessor of this kind.
    private IEnumerable<(IMethodSymbol? Member, MemberContract? Contract)> GetContractChain(IMethodSymbol method)
        => method.AssociatedSymbol is not IPropertySymbol Property ? GetMethodChain(method).Select(p => ((IMethodSymbol?)p.Member, (MemberContract?)p.Entry.Contract)) :
           method.MethodKind == MethodKind.PropertyGet ? GetPropertyChain(Property).Select(p => (p.Member.GetMethod, p.Entry.GetterContract)) :
           GetPropertyChain(Property).Select(p => (p.Member.SetMethod, p.Entry.SetterContract));

    // The entries of the chain of inherited documentation, from the member to the entry that inherits nothing. The chain is abandoned, and only the entry of
    // the member itself is returned, if it comes back to a member already queried or if an inherited member has no entry.
    private List<(IMethodSymbol Member, MethodContract Entry)> GetMethodChain(IMethodSymbol method)
    {
        if (QueryMethod(method) is not MethodContract Entry)
            return [];

        List<(IMethodSymbol Member, MethodContract Entry)> ChainList = [(method, Entry)];
        HashSet<string> VisitedSet = new(StringComparer.Ordinal) { GetId(method) };
        IMethodSymbol Current = method;

        while (ChainList[^1].Entry.InheritDoc is FullMemberName Name)
        {
            IMethodSymbol? Next = Name == FullMemberName.Empty ? GetInheritedMethod(Current) : FindMember<IMethodSymbol>(Name);

            if (Next is null || !VisitedSet.Add(GetId(Next)) || QueryMethod(Next) is not MethodContract NextEntry)
                return [(method, Entry)];

            Current = Next;
            ChainList.Add((Next, NextEntry));
        }

        return ChainList;
    }

    private List<(IPropertySymbol Member, PropertyContract Entry)> GetPropertyChain(IPropertySymbol property)
    {
        if (QueryProperty(property) is not PropertyContract Entry)
            return [];

        List<(IPropertySymbol Member, PropertyContract Entry)> ChainList = [(property, Entry)];
        HashSet<string> VisitedSet = new(StringComparer.Ordinal) { GetId(property) };
        IPropertySymbol Current = property;

        while (ChainList[^1].Entry.InheritDoc is FullMemberName Name)
        {
            IPropertySymbol? Next = Name == FullMemberName.Empty ? GetInheritedProperty(Current) : FindMember<IPropertySymbol>(Name);

            if (Next is null || !VisitedSet.Add(GetId(Next)) || QueryProperty(Next) is not PropertyContract NextEntry)
                return [(property, Entry)];

            Current = Next;
            ChainList.Add((Next, NextEntry));
        }

        return ChainList;
    }

    // The contracts of a chain, from the member to the entry that inherits nothing, are combined starting from the end, each completing the contract it inherits.
    // A null contract adds nothing, and the result is null only if all contracts are null.
    private static MemberContract? CombineContracts(IEnumerable<MemberContract?> chain)
    {
        MemberContract? Effective = null;

        foreach (MemberContract? Local in chain.Reverse())
            Effective = Effective is null ? Local : CombineContract(Effective, Local ?? MemberContract.Empty);

        return Effective;
    }

    // The rules of the Inherited Contracts section of the data model specification, except that a local NoThrow removes the inherited exceptions.
    private static MemberContract CombineContract(MemberContract inherited, MemberContract local)
        => new(local.Preconditions.Length > 0 ? local.Preconditions : inherited.Preconditions,
               [.. inherited.Postconditions, .. local.Postconditions],
               local.ThrowBehavior == ThrowBehavior.NoThrow ? local.Exceptions : [.. inherited.Exceptions, .. local.Exceptions],
               local.ThrowBehavior != ThrowBehavior.Unspecified ? local.ThrowBehavior : inherited.ThrowBehavior);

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
    private bool TryGetContractAssembly(INamedTypeSymbol type, [NotNullWhen(true)] out string? assembly, [NotNullWhen(true)] out Version? version)
    {
        bool IsDeclared = framework.TryGetType(type.OriginalDefinition, out ManifestType? DeclaredType);

        assembly = IsDeclared && DeclaredType is not null ? DeclaredType.Assembly : type.ContainingAssembly?.Identity.Name;
        version = null;

        return assembly is not null && (IsDeclared ? framework.TryGetContractVersion(assembly, out version) : externals.TryGetExternalContractVersion(type.ContainingAssembly, out version));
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
        => sources.FindType($"{name.Namespace}.{name.TypeName}") is INamedTypeSymbol Type
            ? Type.GetMembers().OfType<TSymbol>().FirstOrDefault(p => GetId(p).EndsWith($".{name.Signature}", StringComparison.Ordinal))
            : null;

    // An exception documented by a contract is an argument exception if its type derives from System.ArgumentException. A type that is not found is not one.
    private bool IsArgumentExceptionName(FullTypeName name)
        => sources.FindType($"{name.Namespace}.{name.TypeName}") is INamedTypeSymbol Type && TypeRules.IsArgumentException(Type);
}
