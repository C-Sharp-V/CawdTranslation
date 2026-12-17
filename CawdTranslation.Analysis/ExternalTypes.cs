namespace CSharpV.Cawd.Translation.Analysis;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Contracts.Catalog;
using Microsoft.CodeAnalysis;

/// <summary>
/// Recognizes the external types: the types of the referenced assemblies that the contract catalog knows, and records the assemblies that are trusted (see the
/// External Assemblies and External Types sections of the specification).
/// </summary>
/// <param name="framework">The description of the CAWD framework.</param>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="isBuildingFramework">Whether the declarations of the framework are being generated, in which case a .NET assembly is never an external assembly.</param>
internal sealed class ExternalTypes(FrameworkDescription framework, SourceCompilations sources, bool isBuildingFramework)
{
    // The contract version of each referenced assembly that is external, or null for one that is not, by its identity.
    private readonly Dictionary<AssemblyIdentity, Version?> ExternalAssemblyTable = [];

    // The trusted assemblies, by name.
    private readonly SortedDictionary<string, TrustedAssembly> TrustedAssemblyTable = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the trusted assemblies of the translation, sorted by name.
    /// </summary>
    public ImmutableArray<TrustedAssembly> TrustedAssemblies => [.. TrustedAssemblyTable.Values];

    /// <summary>
    /// Gets the contract version of an external assembly: an assembly that is not the assembly of a compilation of the list, nor a .NET assembly when the
    /// session builds the framework, and for which the contract catalog has a version that is not greater than its version, the highest such version.
    /// </summary>
    /// <param name="assembly">The assembly.</param>
    /// <param name="contractVersion">The contract version, if the assembly is external.</param>
    /// <returns><see langword="true"/> if the assembly is external; otherwise, <see langword="false"/>.</returns>
    public bool TryGetExternalContractVersion(IAssemblySymbol? assembly, [NotNullWhen(true)] out Version? contractVersion)
    {
        contractVersion = null;

        if (assembly is null)
            return false;

        AssemblyIdentity Identity = assembly.Identity;

        if (!ExternalAssemblyTable.TryGetValue(Identity, out Version? Cached))
        {
            Cached = IsExternalCandidate(Identity) && ContractCatalog.TryGetAssemblyVersionList(Identity.Name, out ImmutableArray<Version> VersionList)
                ? VersionList.LastOrDefault(p => p <= Identity.Version)
                : null;

            ExternalAssemblyTable[Identity] = Cached;
        }

        contractVersion = Cached;
        return contractVersion is not null;
    }

    /// <summary>
    /// Gets whether a type is an external type: a type without source of an external assembly, that is not embedded, not declared in the framework, and not a
    /// ref struct.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type is external; otherwise, <see langword="false"/>.</returns>
    public bool IsExternalType(INamedTypeSymbol type)
        => !type.IsRefLikeType && IsOfExternalAssembly(type);

    /// <summary>
    /// Gets whether a type is a type without source of an external assembly, that is not a built-in type, not embedded and not declared in the framework: an
    /// external type, or a ref struct that would be one. The framework builder uses it to audit the .NET types left to the contract catalog.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type is of an external assembly; otherwise, <see langword="false"/>.</returns>
    public bool IsOfExternalAssembly(INamedTypeSymbol type)
        => type.DeclaringSyntaxReferences.IsEmpty &&
           !IsBuiltInType(type) &&
           !DeclarationRules.IsEmbedded(type) &&
           !framework.TryGetType(type, out _) &&
           TryGetExternalContractVersion(type.ContainingAssembly, out _);

    /// <summary>
    /// Creates the exception for a type without source that is not resolved: a ref struct of an external assembly is not supported as a kind of symbol, and
    /// another type has no source and is not declared in the framework.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="location">The location of the use of the type.</param>
    /// <returns>The exception.</returns>
    public UnsupportedException CreateUnresolvedTypeException(INamedTypeSymbol type, Location location)
        => type.IsRefLikeType && IsOfExternalAssembly(type.OriginalDefinition)
            ? UnsupportedException.Create(UnsupportedCode.UnsupportedSymbolKind, $"The structure {type.ToDisplayString()} is a ref struct.", location, type)
            : UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, $"The type {type.ToDisplayString()} has no source, and is not declared in the CAWD framework.", location, type);

    /// <summary>
    /// Gets whether a method is an extension member of an external static class, whose implementation method, a static method of that class, represents it.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="implementation">The implementation method, if the method is such a member.</param>
    /// <returns><see langword="true"/> if the method is an extension member of an external class; otherwise, <see langword="false"/>.</returns>
    public bool IsExternalExtensionMember(IMethodSymbol method, [NotNullWhen(true)] out IMethodSymbol? implementation)
    {
        implementation = DeclarationRules.IsExtensionMember(method) && method.DeclaringSyntaxReferences.IsEmpty ? method.OriginalDefinition.AssociatedExtensionImplementation : null;

        return implementation is not null && IsExternalType(implementation.ContainingType);
    }

    /// <summary>
    /// Gets whether a type used by a generated declaration is resolved: a type of the compilations, a type declared in the framework, or an external type.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type is resolved; otherwise, <see langword="false"/>.</returns>
    public bool IsResolvedType(INamedTypeSymbol type)
        => !type.DeclaringSyntaxReferences.IsEmpty || sources.TryResolve(type.OriginalDefinition, out _) || framework.TryGetType(type, out _) || IsExternalType(type.OriginalDefinition);

    /// <summary>
    /// Gets the base class and the interfaces of an external type that are resolved. An interface that is not resolved is left out.
    /// </summary>
    /// <param name="type">The type.</param>
    public List<INamedTypeSymbol> GetExternalBases(INamedTypeSymbol type)
    {
        IEnumerable<INamedTypeSymbol> Bases = type.BaseType is INamedTypeSymbol BaseType && BaseType.SpecialType != SpecialType.System_Object
            ? type.Interfaces.Prepend(BaseType)
            : type.Interfaces;

        return [.. Bases.Where(IsResolvedType)];
    }

    /// <summary>
    /// Gets the resolved base classes and interfaces of an external class, directly or indirectly.
    /// </summary>
    /// <param name="type">The class.</param>
    public List<INamedTypeSymbol> GetExternalInheritedTypes(INamedTypeSymbol type)
    {
        List<INamedTypeSymbol> TypeList = [];

        for (INamedTypeSymbol? Base = type.BaseType; Base is not null && Base.SpecialType != SpecialType.System_Object && IsResolvedType(Base); Base = Base.BaseType)
            TypeList.Add(Base);

        TypeList.AddRange(type.AllInterfaces.Where(IsResolvedType));
        return TypeList;
    }

    /// <summary>
    /// Records an assembly as trusted, if it is external.
    /// </summary>
    /// <param name="assembly">The assembly.</param>
    public void AddTrustedAssembly(IAssemblySymbol assembly)
    {
        if (TryGetExternalContractVersion(assembly, out Version? ContractVersion) && !TrustedAssemblyTable.ContainsKey(assembly.Identity.Name))
            TrustedAssemblyTable.Add(assembly.Identity.Name, new TrustedAssembly { Name = assembly.Identity.Name, Version = assembly.Identity.Version, ContractVersion = ContractVersion });
    }

    private bool IsExternalCandidate(AssemblyIdentity identity)
        => identity.Name.Length > 0 &&
           !sources.HasAssembly(identity.Name) &&
           !(isBuildingFramework && framework.IsRuntimeAssembly(identity.Name));

    // A type that the translation maps to a Dafny type of its own, or rejects with its own code, whatever assembly declares it.
    private static bool IsBuiltInType(INamedTypeSymbol type)
        => TypeRules.SpecialTypeNameTable.ContainsKey(type.SpecialType) ||
           type.SpecialType is SpecialType.System_IntPtr or SpecialType.System_UIntPtr or SpecialType.System_Single or SpecialType.System_Double or SpecialType.System_Decimal ||
           type.SpecialType is SpecialType.System_Object or SpecialType.System_String or SpecialType.System_Void ||
           type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T ||
           type.IsTupleType;
}
