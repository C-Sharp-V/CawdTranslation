namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;

/// <summary>
/// Performs one translation: translates the listed symbols and their dependencies, names their identifiers, and collects the Dafny files.
/// </summary>
/// <param name="options">The options of the translation.</param>
/// <param name="framework">The description of the CAWD framework.</param>
/// <param name="compilations">The compilations whose code can be translated.</param>
internal sealed partial class TranslationSession(TranslatorOptions options, FrameworkDescription framework, ImmutableArray<Compilation> compilations) : IDisposable
{
    private readonly NameTable Names = new();
    private readonly List<DafnyFile> FileList = [];
    private readonly HashSet<INamedTypeSymbol> HandledSet = new(SymbolEqualityComparer.Default);
    private readonly Queue<INamedTypeSymbol> DependencyQueue = new();
    private readonly Dictionary<SyntaxTree, SemanticModel> ModelTable = [];

    /// <summary>
    /// Translates symbols and their dependencies.
    /// </summary>
    /// <param name="symbols">The symbols to translate.</param>
    /// <returns>The result of the translation, with the unsupported features encountered if there are any.</returns>
    public TranslationResult Run(ReadOnlySpan<ISymbol> symbols)
    {
        StartProgress(symbols);

        foreach (ISymbol Symbol in symbols)
        {
            _ = RecoverSymbol(Symbol, () => TranslateListed(Symbol));
            TranslateDependencies();

            // A listed type that is not translated, such as an embedded type, is complete as well.
            if (Symbol is INamedTypeSymbol Listed)
                CompleteTypeProgress(Listed.OriginalDefinition);
        }

        EndProgress();

        ImmutableArray<Unsupported> Features = GetUnsupportedFeatures();
        TranslationStatus Status = Features.IsEmpty ? TranslationStatus.Success : TranslationStatus.Unsupported;

        return new TranslationResult { Status = Status, UnsupportedFeatures = Features, DafnyFiles = [.. FileList], IdentifiersHashTable = Names.ToImmutable(), TrustedAssemblies = TrustedAssemblies, UnverifiedSymbols = UnverifiedSymbols };
    }

    /// <inheritdoc/>
    public void Dispose()
        => Names.Dispose();

    /// <summary>
    /// Records a type as a dependency of the symbol being translated. It is translated after that symbol, unless it is already translated, or declared in the framework.
    /// </summary>
    /// <param name="type">The type.</param>
    public void RequireType(INamedTypeSymbol type)
    {
        // A type referenced by a condition of a contract is a type of the compilation where the condition is bound, replaced by the type of the original one.
        INamedTypeSymbol Type = ToOriginalType(type);

        if (IsEmbedded(Type))
            return;

        if (DeferredDependencyList is List<INamedTypeSymbol> DeferredList)
        {
            DeferredList.Add(Type.OriginalDefinition);
        }
        else
        {
            CountType(Type.OriginalDefinition);
            DependencyQueue.Enqueue(Type.OriginalDefinition);
        }
    }

    /// <summary>
    /// Gets the name of an identifier, and records it in the table of identifiers.
    /// </summary>
    /// <param name="kind">The kind of name.</param>
    /// <param name="fullIdentifier">The fully prefixed form of the identifier.</param>
    /// <param name="source">The C# identifier.</param>
    /// <param name="location">The location of the identifier, reported if its name collides with that of another identifier.</param>
    /// <returns>The name.</returns>
    /// <exception cref="UnsupportedException">The name collides with that of another identifier.</exception>
    public string GetName(IdentifierKind kind, string fullIdentifier, string source, Location location)
        => Names.TryAdd(kind, fullIdentifier, source, location, out string Name, out Unsupported Feature) ? Name : throw new UnsupportedException(Feature);

    /// <summary>
    /// Gets the name of a type.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="kind">The kind of name, such as <see cref="IdentifierKind.Trait"/> for the trait of a class.</param>
    /// <param name="location">The location of the reference to the type.</param>
    /// <returns>The name.</returns>
    /// <exception cref="UnsupportedException">The name collides with that of another identifier.</exception>
    public string GetTypeName(INamedTypeSymbol type, IdentifierKind kind, Location location)
        => GetName(kind, Identifiers.GetTypeId(type), type.Name, location);

    /// <summary>
    /// Gets the semantic model of a syntax tree of one of the compilations.
    /// </summary>
    /// <param name="tree">The syntax tree.</param>
    /// <returns>The semantic model.</returns>
    public SemanticModel GetSemanticModel(SyntaxTree tree)
    {
        if (!ModelTable.TryGetValue(tree, out SemanticModel? Model))
        {
            Model = compilations.First(p => p.ContainsSyntaxTree(tree)).GetSemanticModel(tree);
            ModelTable.Add(tree, Model);
        }

        return Model;
    }

    /// <summary>
    /// Gets the location of a symbol in the source, or <see cref="Location.None"/> if it has no source.
    /// </summary>
    /// <param name="symbol">The symbol.</param>
    /// <returns>The location.</returns>
    public static Location GetLocation(ISymbol symbol)
        => symbol.Locations.FirstOrDefault(p => p.IsInSource) ?? Location.None;

    /// <summary>
    /// Gets whether a type is embedded: a type with the <c>Microsoft.CodeAnalysis.EmbeddedAttribute</c> attribute, that class itself, or a type nested in an embedded type.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type is embedded; otherwise, <see langword="false"/>.</returns>
    public static bool IsEmbedded(INamedTypeSymbol type)
    {
        for (INamedTypeSymbol? Current = type; Current is not null; Current = Current.ContainingType)
            if (AttributeRules.GetFullName(Current) == AttributeRules.EmbeddedAttributeName || Current.GetAttributes().Any(p => p.AttributeClass is INamedTypeSymbol Class && AttributeRules.GetFullName(Class) == AttributeRules.EmbeddedAttributeName))
                return true;

        return false;
    }

    private void TranslateListed(ISymbol symbol)
    {
        if (symbol is INamedTypeSymbol Embedded && IsEmbedded(Embedded))
            return;

        if (symbol is INamedTypeSymbol Listed)
            CollectUnverifiedSymbols(Listed);

        // A generated or unverified type is declared only if translated code uses it, as a dependency.
        if (symbol is INamedTypeSymbol Excluded && IsExcludedType(Excluded))
            return;

        Translate(symbol is INamedTypeSymbol Type ? Type.OriginalDefinition : throw UnsupportedKind(symbol));
    }

    private void TranslateDependencies()
    {
        while (DependencyQueue.Count > 0)
        {
            INamedTypeSymbol Dependency = DependencyQueue.Dequeue();

            _ = RecoverSymbol(Dependency, () => Translate(Dependency));
        }
    }

    private void Translate(INamedTypeSymbol type)
    {
        if (!HandledSet.Add(type))
            return;

        StartTypeProgress(type);

        try
        {
            TranslateHandled(type);
        }
        finally
        {
            CompleteTypeProgress(type);
        }
    }

    private void TranslateHandled(INamedTypeSymbol type)
    {
        // A type with the source of another compilation of the list, seen through a compilation reference, is translated as the type of that compilation.
        if (!type.DeclaringSyntaxReferences.IsEmpty && !IsOwnSource(type) && TryResolveInCompilations(type, out INamedTypeSymbol? Own))
        {
            Translate(Own);
            return;
        }

        CollectUnverifiedSymbols(type);

        if (IsExcludedType(type))
        {
            TranslateGeneratedType(type);
            return;
        }

        if (type.DeclaringSyntaxReferences.IsEmpty)
        {
            TranslateWithoutSource(type);
            return;
        }

        if (type.TypeKind == TypeKind.Enum)
        {
            TranslateEnum(type);
        }
        else if (type.TypeKind == TypeKind.Interface)
        {
            TranslateInterface(type);
        }
        else if (type.TypeKind == TypeKind.Class)
        {
            TranslateClass(type);
        }
        else if (type.TypeKind == TypeKind.Struct)
        {
            CheckStructure(type);
            TranslateStructure(type);
        }
        else if (type.TypeKind == TypeKind.Delegate)
        {
            TranslateDelegate(type);
        }
        else
        {
            throw UnsupportedKind(type);
        }
    }

    // A symbol with no source is resolved in another compilation of the list, then in the framework, then as an external type (see the Referenced Assemblies
    // section).
    private void TranslateWithoutSource(INamedTypeSymbol type)
    {
        if (TryResolveInCompilations(type, out INamedTypeSymbol? Source))
        {
            Translate(Source);
            return;
        }

        if (framework.TryGetType(type, out _))
            return;

        if (!IsExternalType(type))
            throw CreateUnresolvedTypeException(type, Location.None);

        TranslateExternalType(type);
    }

    private bool TryResolveInCompilations(INamedTypeSymbol type, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out INamedTypeSymbol? source)
    {
        AssemblyIdentity Identity = type.ContainingAssembly.Identity;
        source = null;

        foreach (Compilation Item in compilations)
        {
            AssemblyIdentity ItemIdentity = Item.Assembly.Identity;

            if (!string.Equals(ItemIdentity.Name, Identity.Name, StringComparison.OrdinalIgnoreCase))
                continue;

            if (ItemIdentity.Version != Identity.Version)
                throw UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, $"The type {type.ToDisplayString()} belongs to version {Identity.Version} of the assembly {Identity.Name}, but the compilation of that assembly has version {ItemIdentity.Version}.", Location.None, type);

            source = DocumentationCommentId.GetFirstSymbolForDeclarationId(Identifiers.GetTypeId(type), Item) as INamedTypeSymbol
                     ?? throw UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, $"The type {type.ToDisplayString()} is not found in the compilation of the assembly {Identity.Name}.", Location.None, type);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Gets the symbol of the source of a type of another compilation of the list, constructed with the same type arguments, or the type itself if it has a
    /// source or belongs to no compilation of the list.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The type with a source, or the type itself.</returns>
    /// <exception cref="UnsupportedException">The type belongs to another version of the assembly of a compilation, or is not found in it.</exception>
    private INamedTypeSymbol ToSourceType(INamedTypeSymbol type)
        => IsOwnSource(type) || !TryResolveInCompilations(type.OriginalDefinition, out INamedTypeSymbol? Source) ? type
            : type.IsGenericType && !type.IsUnboundGenericType && !type.Equals(type.OriginalDefinition, SymbolEqualityComparer.Default) ? Source.Construct([.. type.TypeArguments])
            : Source;

    /// <summary>
    /// Gets the symbol of the source of a member of a type of another compilation of the list, the member with the same documentation comment ID, in the type
    /// constructed with the same type arguments, or the member itself if it has a source or its type belongs to no compilation of the list.
    /// </summary>
    /// <typeparam name="T">The kind of member.</typeparam>
    /// <param name="member">The member.</param>
    /// <returns>The member with a source, or the member itself.</returns>
    /// <exception cref="UnsupportedException">The member is not found in the compilation of its assembly.</exception>
    private T ToSourceSymbol<T>(T member)
        where T : class, ISymbol
    {
        if (IsOwnSource(member) || member.ContainingType is not INamedTypeSymbol Containing)
            return member;

        INamedTypeSymbol SourceType = ToSourceType(Containing);

        if (SourceType.Equals(Containing, SymbolEqualityComparer.Default))
            return member;

        string MemberId = Identifiers.GetMemberId(member.OriginalDefinition);
        T Source = SourceType.GetMembers(member.Name).OfType<T>().FirstOrDefault(p => Identifiers.GetMemberId(p.OriginalDefinition) == MemberId)
                   ?? throw UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, $"The member {member.ToDisplayString()} is not found in the compilation of the assembly {Containing.ContainingAssembly.Identity.Name}.", Location.None, member);

        return Source is IMethodSymbol { IsGenericMethod: true } Method && member is IMethodSymbol { IsGenericMethod: true } Constructed && !Constructed.Equals(Constructed.OriginalDefinition, SymbolEqualityComparer.Default)
            ? (T)(ISymbol)Method.Construct([.. Constructed.TypeArguments])
            : Source;
    }

    /// <summary>
    /// Gets whether a symbol has a source that the translation uses as is: the source of a compilation of the list, or of a copy where conditions are bound. A
    /// symbol of another compilation of the list seen through a compilation reference has a source too, but can be a copy that Roslyn makes for the referencing
    /// compilation, whose members are not the symbols of the semantic model of the source: it is replaced by the symbol of that compilation. A symbol with a
    /// source whose assembly is not the assembly of a compilation of the list is used as is.
    /// </summary>
    /// <param name="symbol">The symbol.</param>
    /// <returns><see langword="true"/> if the symbol is used as is; otherwise, <see langword="false"/>.</returns>
    private bool IsOwnSource(ISymbol symbol)
        => !symbol.DeclaringSyntaxReferences.IsEmpty &&
           (symbol.ContainingAssembly is not IAssemblySymbol Assembly ||
            compilations.Any(p => SymbolEqualityComparer.Default.Equals(p.Assembly, Assembly)) ||
            ConditionCompilationTable.ContainsKey(Assembly) ||
            !compilations.Any(p => string.Equals(p.Assembly.Identity.Name, Assembly.Identity.Name, StringComparison.OrdinalIgnoreCase)));

    private static void CheckStructure(INamedTypeSymbol type)
    {
        CheckUnion(type, GetLocation(type));

        if (type.TypeKind == TypeKind.Struct && !type.IsReadOnly)
            throw UnsupportedException.Create(UnsupportedCode.MutableStructure, $"The structure {type.ToDisplayString()} is not readonly.", GetLocation(type));
    }

    private static void CheckUnion(INamedTypeSymbol type, Location location)
    {
        if (type.IsUnion)
            throw UnsupportedException.Create(UnsupportedCode.UnionType, $"The union {type.ToDisplayString()} is not supported.", location);
    }

    private static UnsupportedException UnsupportedKind(ISymbol symbol)
        => UnsupportedException.Create(UnsupportedCode.UnsupportedSymbolKind, $"The symbol {symbol.ToDisplayString()} is not a class, a record, an interface, an enum, a readonly structure or a delegate type.", GetLocation(symbol));
}
