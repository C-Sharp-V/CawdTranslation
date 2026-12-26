namespace CSharpV.Cawd.Translation.Core;

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;

/// <summary>
/// Describes what the CAWD framework declares, from the content of a framework manifest, and applies the rules of the CAWD Framework section of the specification to the symbols of a compilation.
/// </summary>
/// <param name="manifest">The content of the manifest, read from the framework or created by the framework builder.</param>
internal class FrameworkDescription(FrameworkManifest manifest)
{
    private const string StringEmptyId = "F:System.String.Empty";

    private readonly ImmutableDictionary<string, ManifestType> TypeTable = manifest.Types.ToImmutableDictionary(p => p.Id, StringComparer.Ordinal);
    private readonly ImmutableDictionary<string, ManifestFunction> FunctionTable = manifest.Functions.ToImmutableDictionary(p => p.Id, StringComparer.Ordinal);
    private readonly ImmutableDictionary<string, ImmutableArray<string>> MemberClausesTable = manifest.MemberClauses.ToImmutableDictionary(p => p.Id, p => p.Clauses, StringComparer.Ordinal);
    private readonly ImmutableDictionary<string, Version?> ContractVersionTable = manifest.Assemblies.ToImmutableDictionary(p => p.Name, p => p.ContractVersion, StringComparer.OrdinalIgnoreCase);
    private readonly ImmutableHashSet<string> RuntimeAssemblySet = manifest.RuntimeAssemblies.Concat(["netstandard", "mscorlib"]).ToImmutableHashSet(StringComparer.OrdinalIgnoreCase);
    private readonly ImmutableHashSet<string> ExcludedMethodSet = [.. manifest.ExcludedMethods];
    private readonly ImmutableDictionary<string, ImmutableArray<Version>> ExternalAssemblyTable = manifest.ExternalAssemblies.ToImmutableDictionary(p => p.Name, p => p.Versions, StringComparer.OrdinalIgnoreCase);

    // The followed types are computed when first needed. The table is concurrent, so that a translator can be shared between threads.
    private readonly ConcurrentDictionary<string, ImmutableHashSet<string>> FollowedTypeTable = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the version of the contract catalog package used to build the framework.
    /// </summary>
    public string CatalogVersion { get; } = manifest.CatalogVersion;

    /// <summary>
    /// Gets the documentation comment ID of the definition of a type reference in the format of the manifest: ``System.Collections.Generic.IReadOnlyList{`0}`` gives ``T:System.Collections.Generic.IReadOnlyList`1``.
    /// </summary>
    /// <param name="reference">The type reference.</param>
    /// <returns>The documentation comment ID of the generic definition of the referenced type.</returns>
    public static string ToDefinitionId(string reference)
    {
        StringBuilder Builder = new("T:", reference.Length + 2);
        int Depth = 0;
        int ArgumentCount = 0;

        foreach (char c in reference)
        {
            if (c == '{')
            {
                if (Depth++ == 0)
                    ArgumentCount = 1;
            }
            else if (c == '}')
            {
                if (--Depth == 0)
                    _ = Builder.Append('`').Append(ArgumentCount.ToString(CultureInfo.InvariantCulture));
            }
            else if (Depth == 0)
            {
                _ = Builder.Append(c);
            }
            else if (Depth == 1 && c == ',')
            {
                ArgumentCount++;
            }
        }

        return Builder.ToString();
    }

    /// <summary>
    /// Gets whether the computation of a root method can follow a member from a type to a base class or an interface of that type. From a type declared in the framework, only the base classes and the interfaces that the manifest declares for it are followed, directly or through the declared types. From another type, its direct base class and interfaces are followed, and the bases that are followed from them.
    /// </summary>
    /// <param name="type">The type that declares the member.</param>
    /// <param name="target">The base class or the interface that declares the overridden or implemented member.</param>
    /// <returns><see langword="true"/> if the member can be followed; otherwise, <see langword="false"/>.</returns>
    public bool IsFollowed(INamedTypeSymbol type, INamedTypeSymbol target)
    {
        HashSet<INamedTypeSymbol> VisitedSet = new(SymbolEqualityComparer.Default);
        Queue<INamedTypeSymbol> PendingQueue = new([type]);

        while (PendingQueue.Count > 0)
        {
            INamedTypeSymbol Current = PendingQueue.Dequeue();

            if (TryGetType(Current, out ManifestType? DeclaredType))
            {
                if (target.OriginalDefinition.GetDocumentationCommentId() is string TargetId && GetFollowedTypeSet(DeclaredType).Contains(TargetId))
                    return true;

                continue;
            }

            foreach (INamedTypeSymbol Base in GetDirectBases(Current).Where(p => VisitedSet.Add(p.OriginalDefinition)))
            {
                if (SymbolEqualityComparer.Default.Equals(Base.OriginalDefinition, target.OriginalDefinition))
                    return true;

                PendingQueue.Enqueue(Base);
            }
        }

        return false;
    }

    private static IEnumerable<INamedTypeSymbol> GetDirectBases(INamedTypeSymbol type)
        => type.BaseType is INamedTypeSymbol BaseType ? type.Interfaces.Prepend(BaseType) : type.Interfaces;

    /// <summary>
    /// Gets the declaration of a type in the framework, found by the documentation comment ID of its original definition, whatever the assembly that contains it.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="declaredType">The declaration of the type, if the framework declares it.</param>
    /// <returns><see langword="true"/> if the framework declares the type; otherwise, <see langword="false"/>.</returns>
    public bool TryGetType(ITypeSymbol type, [NotNullWhen(true)] out ManifestType? declaredType)
    {
        declaredType = null;
        return type.OriginalDefinition.GetDocumentationCommentId() is string Id && TypeTable.TryGetValue(Id, out declaredType);
    }

    /// <summary>
    /// Gets the framework function of a method or an accessor, if it is one.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="function">The function, if the method is a framework function.</param>
    /// <returns><see langword="true"/> if the method is a framework function; otherwise, <see langword="false"/>.</returns>
    public bool TryGetFunction(IMethodSymbol method, [NotNullWhen(true)] out ManifestFunction? function)
    {
        function = null;
        return GetId(method) is string Id && FunctionTable.TryGetValue(Id, out function);
    }

    /// <summary>
    /// Gets the <c>requires</c> and <c>ensures</c> clauses of a method or a function without body of the Dafny model of a derivable class, which a class derived
    /// from it redeclares with these clauses.
    /// </summary>
    /// <param name="method">The method or accessor.</param>
    /// <returns>The clauses, each on a single line, or an empty array if the manifest lists none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="method"/> is <see langword="null"/>.</exception>
    public ImmutableArray<string> GetMemberClauses(IMethodSymbol method)
    {
        ArgumentNullException.ThrowIfNull(method);

        return GetId(method) is string Id && MemberClausesTable.TryGetValue(Id, out ImmutableArray<string> Clauses) ? Clauses : [];
    }

    /// <summary>
    /// Gets whether a method or an accessor is a framework function.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="readsNoState">Whether the function reads no mutable state, if it is a framework function.</param>
    /// <returns><see langword="true"/> if the method is a framework function; otherwise, <see langword="false"/>.</returns>
    public bool IsFunction(IMethodSymbol method, out bool readsNoState)
    {
        readsNoState = false;

        if (GetId(method) is not string Id || !FunctionTable.TryGetValue(Id, out ManifestFunction? Function))
            return false;

        readsNoState = Function.ReadsNoState;
        return true;
    }

    /// <summary>
    /// Gets whether a method is a framework function that has a precondition, which must be met where it is called.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> if the method is such a function; otherwise, <see langword="false"/>.</returns>
    public bool HasPrecondition(IMethodSymbol method)
        => GetId(method) is string Id && FunctionTable.TryGetValue(Id, out ManifestFunction? Function) && Function.HasPrecondition;

    /// <summary>
    /// Gets whether the framework declares a method, a constructor or an accessor of a type that it declares: a public member, unless the manifest excludes it, with special rules for indexers.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> if the framework declares the method; otherwise, <see langword="false"/>.</returns>
    public bool IsDeclaredMethod(IMethodSymbol method)
        => TryGetType(method.ContainingType, out ManifestType? DeclaredType) &&
           method.DeclaredAccessibility == Accessibility.Public &&
           GetId(method) is string Id &&
           (method.AssociatedSymbol is IPropertySymbol { IsIndexer: true }
               ? IsDeclaredIndexerAccessor(method, DeclaredType, Id)
               : IsFunction(method, out _) || !ExcludedMethodSet.Contains(Id));

    /// <summary>
    /// Gets whether the framework declares a field of a type that it declares: only its public <see langword="const"/> fields, <see cref="string.Empty"/>, and its fields listed with the framework functions.
    /// </summary>
    /// <param name="field">The field.</param>
    /// <returns><see langword="true"/> if the framework declares the field; otherwise, <see langword="false"/>.</returns>
    public bool IsDeclaredField(IFieldSymbol field)
        => TryGetType(field.ContainingType, out _) &&
           field.DeclaredAccessibility == Accessibility.Public &&
           (field.IsConst || field.OriginalDefinition.GetDocumentationCommentId() == StringEmptyId || IsFieldFunction(field));

    /// <summary>
    /// Gets whether the framework declares a static readonly field as a function without parameters.
    /// </summary>
    /// <param name="field">The field.</param>
    /// <returns><see langword="true"/> if the field is declared as a function; otherwise, <see langword="false"/>.</returns>
    public bool IsFieldFunction(IFieldSymbol field)
        => field.OriginalDefinition.GetDocumentationCommentId() is string Id && FunctionTable.ContainsKey(Id);

    /// <summary>
    /// Gets whether an assembly is a .NET assembly, whose types only the framework declares.
    /// </summary>
    /// <param name="assemblyName">The name of the assembly.</param>
    /// <returns><see langword="true"/> if the assembly is in the reference pack of the framework, or is <c>netstandard</c> or <c>mscorlib</c>; otherwise, <see langword="false"/>.</returns>
    public bool IsRuntimeAssembly(string assemblyName)
        => RuntimeAssemblySet.Contains(assemblyName);

    /// <summary>
    /// Gets the version of the contracts that the framework uses for the methods of an assembly.
    /// </summary>
    /// <param name="assemblyName">The name of the assembly, as in the manifest.</param>
    /// <param name="contractVersion">The contract version, if the assembly has contracts.</param>
    /// <returns><see langword="true"/> if the manifest lists the assembly with a contract version; otherwise, <see langword="false"/>.</returns>
    public bool TryGetContractVersion(string assemblyName, [NotNullWhen(true)] out Version? contractVersion)
    {
        contractVersion = null;
        return ContractVersionTable.TryGetValue(assemblyName, out contractVersion) && contractVersion is not null;
    }

    /// <summary>
    /// Gets the versions of an external assembly that the declarations of its types are valid for.
    /// </summary>
    /// <param name="assemblyName">The name of the assembly, as in the manifest.</param>
    /// <param name="versions">The versions, if the manifest lists the assembly as an external assembly.</param>
    /// <returns><see langword="true"/> if the manifest lists the assembly as an external assembly; otherwise, <see langword="false"/>.</returns>
    public bool TryGetExternalAssemblyVersions(string assemblyName, out ImmutableArray<Version> versions)
        => ExternalAssemblyTable.TryGetValue(assemblyName, out versions);

    private static string? GetId(IMethodSymbol method)
        => method.OriginalDefinition.GetDocumentationCommentId();

    // The followed types of a declared type are its declared base class and interfaces, and those of the declared types among them, transitively.
    private ImmutableHashSet<string> GetFollowedTypeSet(ManifestType declaredType)
        => FollowedTypeTable.GetOrAdd(declaredType.Id, _ => ComputeFollowedTypeSet(declaredType));

    private ImmutableHashSet<string> ComputeFollowedTypeSet(ManifestType declaredType)
    {
        HashSet<string> FollowedSet = new(StringComparer.Ordinal);
        Queue<ManifestType> PendingQueue = new([declaredType]);

        while (PendingQueue.Count > 0)
        {
            ManifestType Current = PendingQueue.Dequeue();
            IEnumerable<string> ReferenceList = Current.BaseClass is string BaseClass ? Current.Interfaces.Prepend(BaseClass) : Current.Interfaces;

            foreach (string Reference in ReferenceList)
                if (FollowedSet.Add(ToDefinitionId(Reference)) && TypeTable.TryGetValue(ToDefinitionId(Reference), out ManifestType? Followed))
                    PendingQueue.Enqueue(Followed);
        }

        return [.. FollowedSet];
    }

    // The get accessor of an indexer is declared only if it is a framework function, and its set accessor only for a collection.
    private bool IsDeclaredIndexerAccessor(IMethodSymbol accessor, ManifestType declaredType, string id)
        => accessor.MethodKind == MethodKind.PropertyGet
            ? IsFunction(accessor, out _)
            : declaredType.IsCollection && !ExcludedMethodSet.Contains(id);
}
