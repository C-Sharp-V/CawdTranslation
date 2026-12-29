namespace CSharpV.Cawd.Framework;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using CSharpV.Contracts.Catalog;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

/// <content>
/// Reads the reference assemblies, and resolves and checks the declared types of the manifest source (see the Reference Assemblies, Operations and Exception
/// Classes sections of the specification).
/// </content>
internal sealed partial class FrameworkBuilder
{
    private const string ExceptionId = "T:System.Exception";

    /// <summary>
    /// Loads the reference assemblies and the external assemblies into a compilation without source.
    /// </summary>
    /// <returns>The compilation.</returns>
    /// <exception cref="BuilderException">The directory of the reference assemblies doesn't exist or contains no assembly, or an external assembly doesn't
    /// exist.</exception>
    private CSharpCompilation LoadReferences()
    {
        string[] PathList = Directory.Exists(inputs.ReferenceDirectory) ? Directory.GetFiles(inputs.ReferenceDirectory, "*.dll") : [];

        if (PathList.Length == 0)
            throw new BuilderException(BuilderExitCode.EnvironmentError, $"The reference assemblies were not found in '{inputs.ReferenceDirectory}'");

        foreach (string ExternalPath in inputs.ExternalAssemblyPaths)
            if (!File.Exists(ExternalPath))
                throw new BuilderException(BuilderExitCode.EnvironmentError, $"The external assembly was not found at '{ExternalPath}'");

        Array.Sort(PathList, StringComparer.Ordinal);
        return CSharpCompilation.Create("CawdFramework", syntaxTrees: [], [.. PathList.Concat(inputs.ExternalAssemblyPaths).Select(p => MetadataReference.CreateFromFile(p))]);
    }

    // The names of the reference assemblies, sorted with ordinal comparison.
    private ImmutableArray<string> GetRuntimeAssemblies()
        => [.. Directory.GetFiles(inputs.ReferenceDirectory, "*.dll").Select(Path.GetFileNameWithoutExtension).OfType<string>().Order(StringComparer.Ordinal)];

    /// <summary>
    /// Checks the external assemblies of the manifest source, and that each declared type is in a reference assembly, or in an external assembly whose loaded
    /// version is listed.
    /// </summary>
    /// <param name="source">The manifest source.</param>
    /// <param name="typeList">The declared types.</param>
    /// <param name="runtimeAssemblies">The names of the reference assemblies.</param>
    /// <exception cref="BuilderException">An external assembly is listed twice, a type is in an assembly that is not listed, or the loaded version of an external
    /// assembly is not listed.</exception>
    private static void CheckAssemblies(ManifestSource source, List<(ManifestType Declared, INamedTypeSymbol Symbol)> typeList, ImmutableArray<string> runtimeAssemblies)
    {
        HashSet<string> RuntimeSet = new(runtimeAssemblies, StringComparer.OrdinalIgnoreCase);
        Dictionary<string, ManifestExternalAssembly> ExternalTable = new(StringComparer.OrdinalIgnoreCase);

        foreach (ManifestExternalAssembly External in source.ExternalAssemblies)
            if (!ExternalTable.TryAdd(External.Name, External))
                throw new BuilderException($"External assembly listed more than once in the manifest source: {External.Name}");

        foreach ((ManifestType Declared, INamedTypeSymbol Symbol) in typeList)
        {
            AssemblyIdentity Identity = Symbol.ContainingAssembly.Identity;

            if (RuntimeSet.Contains(Identity.Name))
                continue;

            if (!ExternalTable.TryGetValue(Identity.Name, out ManifestExternalAssembly? External))
                throw new BuilderException($"'{Declared.Id}' is in '{Identity.Name}', which is neither a reference assembly nor an external assembly of the manifest source");

            if (!External.Versions.Contains(Identity.Version))
                throw new BuilderException($"Version {Identity.Version} of the external assembly '{Identity.Name}' is not listed in the manifest source");
        }
    }

    /// <summary>
    /// Resolves the declared types of the manifest source in the reference assemblies, in the ordinal order of their documentation comment IDs, and checks their
    /// base class and interfaces.
    /// </summary>
    /// <param name="source">The manifest source.</param>
    /// <param name="references">The compilation of the reference assemblies.</param>
    /// <returns>The declared types with their symbols, and the assembly that contains them.</returns>
    /// <exception cref="BuilderException">An ID is unknown, a type is listed twice, a base is not a base of the type in .NET, or a type that is not modeled is
    /// not a class or an interface.</exception>
    private static List<(ManifestType Declared, INamedTypeSymbol Symbol)> ResolveTypes(ManifestSource source, CSharpCompilation references)
    {
        HashSet<string> IdSet = new(StringComparer.Ordinal);
        List<(ManifestType Declared, INamedTypeSymbol Symbol)> TypeList = [];

        foreach (ManifestType Type in source.Types)
        {
            if (!IdSet.Add(Type.Id))
                throw new BuilderException($"Type listed more than once in the manifest source: {Type.Id}");

            if (DocumentationCommentId.GetFirstSymbolForDeclarationId(Type.Id, references) is not INamedTypeSymbol Symbol)
                throw new BuilderException($"Unknown documentation comment ID in the manifest source: {Type.Id}");

            CheckBases(Type, Symbol);

            CheckDeclaredType(Type, Symbol);
            TypeList.Add((Type with { Assembly = Symbol.ContainingAssembly.Identity.Name }, Symbol));
        }

        return [.. TypeList.OrderBy(p => p.Declared.Id, StringComparer.Ordinal)];
    }

    // The properties of a declared type must be consistent with each other, and with the type in .NET.
    private static void CheckDeclaredType(ManifestType type, INamedTypeSymbol symbol)
    {
        if (!type.IsModeled && symbol.TypeKind is not (TypeKind.Class or TypeKind.Interface))
            throw new BuilderException($"The manifest source is not valid: the type {type.Id} is not a class or an interface, and must be modeled.");

        if (type.ElementsReadsNoState && !type.IsCollection)
            throw new BuilderException($"The manifest source is not valid: the type {type.Id} has an Elements function that reads no mutable state, but is not a collection.");

        if (type.HasDefault && !(type.IsModeled && symbol.TypeKind == TypeKind.Struct && symbol.IsReadOnly))
            throw new BuilderException($"The manifest source is not valid: the type {type.Id} has a default value, but is not a modeled readonly structure.");
    }

    // An accepted type is a known type, listed once, that the framework doesn't declare, including the exception classes, with a reason.
    private static void CheckAcceptedTypes(ManifestSource source, List<(ManifestType Declared, INamedTypeSymbol Symbol)> typeList, CSharpCompilation references)
    {
        HashSet<string> DeclaredSet = new(typeList.Select(p => p.Declared.Id), StringComparer.Ordinal);
        HashSet<string> IdSet = new(StringComparer.Ordinal);

        foreach (AcceptedType Type in source.AcceptedTypes)
        {
            if (!IdSet.Add(Type.Id))
                throw new BuilderException($"Accepted type listed more than once in the manifest source: {Type.Id}");

            if (DocumentationCommentId.GetFirstSymbolForDeclarationId(Type.Id, references) is not INamedTypeSymbol)
                throw new BuilderException($"Unknown documentation comment ID in the manifest source: {Type.Id}");

            if (DeclaredSet.Contains(Type.Id))
                throw new BuilderException($"Accepted type declared in the framework: {Type.Id}");

            if (string.IsNullOrWhiteSpace(Type.Reason))
                throw new BuilderException($"Accepted type without reason in the manifest source: {Type.Id}");
        }
    }

    // Each declared base class and interface must be a base of the type in .NET.
    private static void CheckBases(ManifestType type, INamedTypeSymbol symbol)
    {
        HashSet<string> NetBaseSet = new(TypeRules.GetNetBases(symbol).Select(Identifiers.GetTypeReference), StringComparer.Ordinal);
        IEnumerable<string> DeclaredList = type.BaseClass is string BaseClass ? type.Interfaces.Prepend(BaseClass) : type.Interfaces;

        foreach (string Base in DeclaredList)
            if (!NetBaseSet.Contains(Base))
                throw new BuilderException($"'{Base}' is not a base of '{type.Id}' in .NET");
    }

    // Each framework function must be a method, an accessor or a static readonly field of the reference assemblies.
    private static void CheckFunctions(ManifestSource source, CSharpCompilation references)
    {
        foreach (ManifestFunction Function in source.Functions)
            if (DocumentationCommentId.GetFirstSymbolForDeclarationId(Function.Id, references) is not (IMethodSymbol or IFieldSymbol { IsStatic: true, IsReadOnly: true }))
                throw new BuilderException($"Unknown documentation comment ID in the manifest source: {Function.Id}");
    }

    /// <summary>
    /// Adds <c>System.Exception</c> and every public class of the reference assemblies that derives from it to the declared types, as derivable classes whose
    /// base class is their base class in .NET, without interfaces. A class that the manifest source lists keeps its values, and is derivable.
    /// </summary>
    /// <param name="typeList">The declared types, which receive the exception classes, in the ordinal order of their IDs.</param>
    /// <param name="references">The compilation of the reference assemblies.</param>
    /// <param name="runtimeAssemblies">The names of the reference assemblies, whose exception classes are added, rather than those of external assemblies.</param>
    private static void AddExceptionClasses(List<(ManifestType Declared, INamedTypeSymbol Symbol)> typeList, CSharpCompilation references, ImmutableArray<string> runtimeAssemblies)
    {
        if (DocumentationCommentId.GetFirstSymbolForDeclarationId(ExceptionId, references) is not INamedTypeSymbol Exception)
            return;

        Dictionary<string, int> IndexTable = typeList.Select((p, i) => (p.Declared.Id, i)).ToDictionary(p => p.Id, p => p.i, StringComparer.Ordinal);

        HashSet<string> RuntimeSet = new(runtimeAssemblies, StringComparer.OrdinalIgnoreCase);

        foreach (INamedTypeSymbol Class in GetPublicTypes(references).Where(p => RuntimeSet.Contains(p.ContainingAssembly.Identity.Name) && IsException(p, Exception)))
        {
            string Id = Identifiers.GetTypeId(Class);

            if (IndexTable.TryGetValue(Id, out int Index))
            {
                typeList[Index] = (typeList[Index].Declared with { IsDerivable = true }, typeList[Index].Symbol);
                continue;
            }

            string? BaseClass = Class.BaseType is INamedTypeSymbol Base && IsException(Base, Exception) ? Identifiers.GetTypeReference(Base) : null;
            ManifestType Declared = new(Id, Class.ContainingAssembly.Identity.Name, BaseClass, [], IsCollection: false, ElementsReadsNoState: false, IsDerivable: true, IsModeled: false, HasDefault: false);

            IndexTable.Add(Id, typeList.Count);
            typeList.Add((Declared, Class));
        }

        typeList.Sort((x, y) => string.CompareOrdinal(x.Declared.Id, y.Declared.Id));
    }

    // System.Exception, or a class that derives from it.
    private static bool IsException(INamedTypeSymbol type, INamedTypeSymbol exception)
    {
        for (INamedTypeSymbol? Current = type; Current is not null; Current = Current.BaseType)
            if (SymbolEqualityComparer.Default.Equals(Current, exception))
                return true;

        return false;
    }

    // The public types of the reference assemblies, nested types included.
    private static IEnumerable<INamedTypeSymbol> GetPublicTypes(CSharpCompilation references)
    {
        foreach (IAssemblySymbol Assembly in references.References.Select(references.GetAssemblyOrModuleSymbol).OfType<IAssemblySymbol>())
            foreach (INamedTypeSymbol Type in GetPublicTypes(Assembly.GlobalNamespace))
                yield return Type;
    }

    private static IEnumerable<INamedTypeSymbol> GetPublicTypes(INamespaceOrTypeSymbol container)
    {
        foreach (ISymbol Member in container.GetMembers())
        {
            if (Member is INamespaceSymbol Namespace)
            {
                foreach (INamedTypeSymbol Type in GetPublicTypes(Namespace))
                    yield return Type;
            }
            else if (Member is INamedTypeSymbol { DeclaredAccessibility: Accessibility.Public } Type)
            {
                yield return Type;

                foreach (INamedTypeSymbol Nested in GetPublicTypes(Type))
                    yield return Nested;
            }
        }
    }

    // A derivable type must be a class, and its declared base class, if any, must be derivable.
    private static void CheckDerivableTypes(List<(ManifestType Declared, INamedTypeSymbol Symbol)> typeList)
    {
        Dictionary<string, ManifestType> TypeTable = typeList.ToDictionary(p => p.Declared.Id, p => p.Declared, StringComparer.Ordinal);

        foreach ((ManifestType Declared, INamedTypeSymbol Symbol) in typeList.Where(p => p.Declared.IsDerivable))
        {
            if (Symbol.TypeKind != TypeKind.Class)
                throw new BuilderException($"The manifest source is not valid: the derivable type {Declared.Id} is not a class.");

            if (Declared.BaseClass is string BaseClass && (!TypeTable.TryGetValue(FrameworkDescription.ToDefinitionId(BaseClass), out ManifestType? Base) || !Base.IsDerivable))
                throw new BuilderException($"The manifest source is not valid: the base class {BaseClass} of the derivable type {Declared.Id} is not derivable.");
        }
    }

    // A generated type cannot extend a modeled type: it would have to redeclare the members of the model with their clauses, which only the model states.
    private static void CheckGeneratedBases(List<(ManifestType Declared, INamedTypeSymbol Symbol)> typeList)
    {
        Dictionary<string, ManifestType> TypeTable = typeList.ToDictionary(p => p.Declared.Id, p => p.Declared, StringComparer.Ordinal);

        foreach (ManifestType Declared in typeList.Select(p => p.Declared).Where(p => !p.IsModeled))
            foreach (string Base in Declared.Interfaces.Prepend(Declared.BaseClass ?? string.Empty).Where(p => p.Length > 0))
                if (TypeTable.TryGetValue(FrameworkDescription.ToDefinitionId(Base), out ManifestType? BaseType) && BaseType.IsModeled)
                    throw new BuilderException($"The manifest source is not valid: the generated type {Declared.Id} declares the modeled base {Base}.");
    }

    /// <summary>
    /// Creates the content of the manifest: the declared types with their assembly, the framework functions, the assemblies of the declared types with their
    /// contract version, the names of the reference assemblies, and the external assemblies.
    /// </summary>
    /// <param name="source">The manifest source.</param>
    /// <param name="typeList">The declared types.</param>
    /// <param name="runtimeAssemblies">The names of the reference assemblies.</param>
    /// <param name="excludedMethods">The excluded methods.</param>
    /// <returns>The manifest.</returns>
    private FrameworkManifest CreateManifest(ManifestSource source, List<(ManifestType Declared, INamedTypeSymbol Symbol)> typeList, ImmutableArray<string> runtimeAssemblies, ImmutableArray<string> excludedMethods)
    {
        List<ManifestAssembly> AssemblyList = [];

        foreach (IAssemblySymbol Assembly in typeList.Select(p => p.Symbol.ContainingAssembly).Distinct<IAssemblySymbol>(SymbolEqualityComparer.Default).OrderBy(p => p.Identity.Name, StringComparer.Ordinal))
            AssemblyList.Add(new ManifestAssembly(Assembly.Identity.Name, GetContractVersion(Assembly.Identity)));

        return new FrameworkManifest(inputs.CatalogVersion,
                                     inputs.ReferencePackVersion,
                                     runtimeAssemblies,
                                     [.. source.ExternalAssemblies.OrderBy(p => p.Name, StringComparer.Ordinal)],
                                     [.. AssemblyList],
                                     [.. typeList.Select(p => p.Declared)],
                                     [.. source.Functions.OrderBy(p => p.Id, StringComparer.Ordinal)],
                                     MemberClauses: [],
                                     excludedMethods);
    }

    // The highest version of the catalog for the assembly that is not greater than the version of the reference assembly, or null if there is none.
    private static Version? GetContractVersion(AssemblyIdentity identity)
        => ContractCatalog.TryGetAssemblyVersionList(identity.Name, out ImmutableArray<Version> VersionList)
            ? VersionList.LastOrDefault(p => p <= identity.Version)
            : null;
}
