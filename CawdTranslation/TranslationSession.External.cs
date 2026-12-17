namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using CSharpV.Contracts.Catalog;
using Microsoft.CodeAnalysis;

/// <content>
/// Declares the external types: the types of the referenced assemblies that the contract catalog knows, with declarations generated from their metadata, as the
/// framework builder generates those of the framework (see the External Assemblies and External Types sections of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    // The contract version of each referenced assembly that is external, or null for one that is not, by its identity.
    private readonly Dictionary<AssemblyIdentity, Version?> ExternalAssemblyTable = [];

    // The trusted assemblies, by name.
    private readonly SortedDictionary<string, TrustedAssembly> TrustedAssemblyTable = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the trusted assemblies of the translation, sorted by name.
    /// </summary>
    private ImmutableArray<TrustedAssembly> TrustedAssemblies => [.. TrustedAssemblyTable.Values];

    /// <summary>
    /// Gets a value indicating whether the session generates the declarations of the framework for the framework builder, in which case a .NET assembly is
    /// never an external assembly. The default is <see langword="false"/>.
    /// </summary>
    public bool IsBuildingFramework { get; init; }

    /// <summary>
    /// Gets the contract version of an external assembly: an assembly that is not the assembly of a compilation of the list, nor a .NET assembly when the
    /// session builds the framework, and for which the contract catalog has a version that is not greater than its version, the highest such version.
    /// </summary>
    /// <param name="assembly">The assembly.</param>
    /// <param name="contractVersion">The contract version, if the assembly is external.</param>
    /// <returns><see langword="true"/> if the assembly is external; otherwise, <see langword="false"/>.</returns>
    private bool TryGetExternalContractVersion(IAssemblySymbol? assembly, [NotNullWhen(true)] out Version? contractVersion)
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

    private bool IsExternalCandidate(AssemblyIdentity identity)
        => identity.Name.Length > 0 &&
           !compilations.Any(p => string.Equals(p.Assembly.Identity.Name, identity.Name, StringComparison.OrdinalIgnoreCase)) &&
           !(IsBuildingFramework && framework.IsRuntimeAssembly(identity.Name));

    /// <summary>
    /// Gets whether a type is an external type: a type without source of an external assembly, that is not embedded, not declared in the framework, and not a
    /// ref struct.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type is external; otherwise, <see langword="false"/>.</returns>
    private bool IsExternalType(INamedTypeSymbol type)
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

    // A type that the translation maps to a Dafny type of its own, or rejects with its own code, whatever assembly declares it.
    private static bool IsBuiltInType(INamedTypeSymbol type)
        => TypeRules.SpecialTypeNameTable.ContainsKey(type.SpecialType) ||
           type.SpecialType is SpecialType.System_IntPtr or SpecialType.System_UIntPtr or SpecialType.System_Single or SpecialType.System_Double or SpecialType.System_Decimal ||
           type.SpecialType is SpecialType.System_Object or SpecialType.System_String or SpecialType.System_Void ||
           type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T ||
           type.IsTupleType;

    /// <summary>
    /// Creates the exception for a type without source that is not resolved: a ref struct of an external assembly is not supported as a kind of symbol, and
    /// another type has no source and is not declared in the framework.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="location">The location of the use of the type.</param>
    /// <returns>The exception.</returns>
    private UnsupportedException CreateUnresolvedTypeException(INamedTypeSymbol type, Location location)
        => type.IsRefLikeType && IsOfExternalAssembly(type.OriginalDefinition)
            ? UnsupportedException.Create(UnsupportedCode.UnsupportedSymbolKind, $"The structure {type.ToDisplayString()} is a ref struct.", location, type)
            : UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, $"The type {type.ToDisplayString()} has no source, and is not declared in the CAWD framework.", location, type);

    /// <summary>
    /// Gets whether a method, a constructor or an accessor of an external type is declared: a public member declared by the type itself, other than an accessor
    /// of an indexer, whose declaration can be generated, which excludes operators, conversions and explicit interface implementations.
    /// </summary>
    /// <param name="method">The member.</param>
    /// <returns><see langword="true"/> if the member is declared; otherwise, <see langword="false"/>.</returns>
    private bool IsDeclaredExternalMethod(IMethodSymbol method)
        => !DeclarationRules.IsExtensionMember(method) &&
           IsExternalType(method.ContainingType.OriginalDefinition) &&
           IsGeneratedCandidate(method.OriginalDefinition, isCollection: false, isInternalVisible: false) &&
           GetGenerationFailure(method) is null;

    // An extension member of an external static class, whose implementation method, a static method of that class, represents it.
    private bool IsExternalExtensionMember(IMethodSymbol method, [NotNullWhen(true)] out IMethodSymbol? implementation)
    {
        implementation = DeclarationRules.IsExtensionMember(method) && method.DeclaringSyntaxReferences.IsEmpty ? method.OriginalDefinition.AssociatedExtensionImplementation : null;

        return implementation is not null && IsExternalType(implementation.ContainingType);
    }

    // An extension member of an external static class is not declared itself: its uses are calls of its implementation method, which must be declared.
    private IMethodSymbol ResolveExternalExtensionMember(IMethodSymbol member, IMethodSymbol implementation, Location location)
        => IsDeclaredExternalMethod(implementation)
            ? implementation
            : throw UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, $"The extension member {member.ToDisplayString()} of the external type {implementation.ContainingType.ToDisplayString()} has an implementation method that is not declared.", location, member);

    // An instance member declared by an external type is a member of the Dafny type of the receiver only if the external type is a base that the receiver's
    // type follows: a type declared in the framework only extends the bases that the manifest declares for it.
    private void CheckExternalReceiver(ITypeSymbol? receiverType, IMethodSymbol method, Location location)
    {
        INamedTypeSymbol DeclaringType = method.ContainingType;

        if (method.IsStatic ||
            receiverType is not INamedTypeSymbol Receiver ||
            SymbolEqualityComparer.Default.Equals(Receiver.OriginalDefinition, DeclaringType.OriginalDefinition) ||
            !method.DeclaringSyntaxReferences.IsEmpty ||
            framework.IsDeclaredMethod(method.OriginalDefinition) ||
            !IsDeclaredExternalMethod(method) ||
            framework.IsFollowed(Receiver, DeclaringType))
        {
            return;
        }

        throw UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, $"The member {method.ToDisplayString()} of the external type {DeclaringType.ToDisplayString()} is used through {Receiver.ToDisplayString()}, which doesn't derive from it in the CAWD framework.", location);
    }

    /// <summary>
    /// Translates an external type into the declarations generated from its metadata, and records its assembly as trusted.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <exception cref="UnsupportedException">The type is not a class, an interface, an enum or a structure, or its base class is not resolved.</exception>
    private void TranslateExternalType(INamedTypeSymbol type)
    {
        DafnyWriter Writer = new();
        string Name;

        if (type.TypeKind == TypeKind.Enum)
        {
            Name = GetTypeName(type, IdentifierKind.Enum, Location.None);
            Writer.WriteText($"newtype {Name} = ", Counterpart.Approximate);
            WriteType(Writer, type.EnumUnderlyingType ?? throw SupportRules.UnsupportedKind(type), Counterpart.Approximate, Location.None);
            Writer.WriteLine();
        }
        else if (type.TypeKind == TypeKind.Struct)
        {
            Name = GetTypeName(type, IdentifierKind.Datatype, Location.None);
            WriteExternalStructure(Writer, type, Name, IsDeclaredExternalMethod);
        }
        else if (type.TypeKind == TypeKind.Interface)
        {
            Name = GetTypeName(type, IdentifierKind.Interface, Location.None);
            WriteGeneratedTrait(Writer, type, Name, GetExternalBases(type), IsDeclaredExternalMethod);
        }
        else if (type.TypeKind == TypeKind.Class)
        {
            Name = GetTypeName(type, IdentifierKind.Class, Location.None);
            WriteExternalClass(Writer, type, Name, IsDeclaredExternalMethod);
        }
        else
        {
            throw SupportRules.UnsupportedKind(type);
        }

        FileList.Add(new DafnyFile { Name = $"{Name}.dfy", Content = Writer.ToFile($"{Name}.dfy").Content });
        AddTrustedAssembly(type.ContainingAssembly);
    }

    private void AddTrustedAssembly(IAssemblySymbol assembly)
    {
        if (TryGetExternalContractVersion(assembly, out Version? ContractVersion) && !TrustedAssemblyTable.ContainsKey(assembly.Identity.Name))
            TrustedAssemblyTable.Add(assembly.Identity.Name, new TrustedAssembly { Name = assembly.Identity.Name, Version = assembly.Identity.Version, ContractVersion = ContractVersion });
    }

    // The base class and the interfaces of an external type that are resolved. An interface that is not resolved is left out.
    private List<INamedTypeSymbol> GetExternalBases(INamedTypeSymbol type)
    {
        IEnumerable<INamedTypeSymbol> Bases = type.BaseType is INamedTypeSymbol BaseType && BaseType.SpecialType != SpecialType.System_Object
            ? type.Interfaces.Prepend(BaseType)
            : type.Interfaces;

        return [.. Bases.Where(IsResolvedType)];
    }

    // The trait of an external or generated class, followed by its class, unless it is abstract or static. The base class must be resolved.
    private void WriteExternalClass(DafnyWriter writer, INamedTypeSymbol type, string name, Func<IMethodSymbol, bool> isDeclared)
    {
        if (type.BaseType is INamedTypeSymbol BaseType && BaseType.SpecialType != SpecialType.System_Object && !IsResolvedType(BaseType))
            throw UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, $"The base class {BaseType.ToDisplayString()} of the external type {type.ToDisplayString()} has no source, and is not declared in the CAWD framework.", Location.None, BaseType);

        string TraitName = GetTypeName(type, IdentifierKind.Trait, Location.None);

        WriteGeneratedTrait(writer, type, TraitName, GetExternalBases(type), isDeclared);

        if (type.IsAbstract || type.IsStatic)
            return;

        writer.WriteLine();
        WriteGeneratedClass(writer, type, name, TraitName, GetExternalInheritedTypes(type), isDeclared, IsDeclaredWithoutBody);
    }

    // The resolved base classes and interfaces of an external class, directly or indirectly.
    private List<INamedTypeSymbol> GetExternalInheritedTypes(INamedTypeSymbol type)
    {
        List<INamedTypeSymbol> TypeList = [];

        for (INamedTypeSymbol? Base = type.BaseType; Base is not null && Base.SpecialType != SpecialType.System_Object && IsResolvedType(Base); Base = Base.BaseType)
            TypeList.Add(Base);

        TypeList.AddRange(type.AllInterfaces.Where(IsResolvedType));
        return TypeList;
    }

    // A declared method of an external or generated type, or a method declared in the framework that is not a function.
    private bool IsDeclaredWithoutBody(IMethodSymbol method)
        => method.MethodKind is MethodKind.Ordinary or MethodKind.PropertyGet or MethodKind.PropertySet &&
           (IsDeclaredExternalMethod(method) || IsDeclaredGeneratedMethod(method) || (framework.IsDeclaredMethod(method.OriginalDefinition) && !framework.IsFunction(method.OriginalDefinition, out _)));

    // datatype <<#name>><<typeParameters>> = <<#constructor>>() { <<methods>> }: a readonly structure is a datatype without fields, whose default value exists.
    // Only the static methods of a structure that is not readonly are declared, since its values are not supported.
    private void WriteExternalStructure(DafnyWriter writer, INamedTypeSymbol type, string name, Func<IMethodSymbol, bool> isDeclared)
    {
        writer.WriteText($"datatype {name}", Counterpart.Approximate);
        WriteGeneratedTypeParameters(writer, [.. TypeRules.GetAllTypeParameters(type)]);
        writer.WriteText($" = {GetTypeName(type, IdentifierKind.DatatypeConstructor, Location.None)}()", Counterpart.Approximate);
        writer.WriteLine();
        writer.Write("{", Counterpart.Approximate);
        writer.WriteLine();
        writer.Indent();

        foreach (IMethodSymbol Method in GetSortedMembers(type).Where(p => (type.IsReadOnly || p.IsStatic) && isDeclared(p)))
            WriteGeneratedMethod(writer, Method, Method, isRedeclaration: false);

        writer.Unindent();
        writer.Write("}", Counterpart.Approximate);
        writer.WriteLine();
    }
}
