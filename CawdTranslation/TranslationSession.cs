namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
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
    private readonly SourceCompilations Sources = new(compilations);
    private readonly ErrorRecovery Recovery = new();
    private readonly TranslationProgress Progress = new(options.Heartbeat);

    /// <summary>
    /// Translates symbols and their dependencies.
    /// </summary>
    /// <param name="symbols">The symbols to translate.</param>
    /// <returns>The result of the translation, with the unsupported features encountered if there are any.</returns>
    public TranslationResult Run(ReadOnlySpan<ISymbol> symbols)
    {
        Progress.Start(symbols);

        foreach (ISymbol Symbol in symbols)
        {
            _ = Recovery.RecoverSymbol(Symbol, () => TranslateListed(Symbol));
            TranslateDependencies();

            // A listed type that is not translated, such as an embedded type, is complete as well.
            if (Symbol is INamedTypeSymbol Listed)
                Progress.CompleteType(Listed.OriginalDefinition);
        }

        Progress.End();

        ImmutableArray<Unsupported> Features = Recovery.GetUnsupportedFeatures();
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
        INamedTypeSymbol Type = Sources.ToOriginalType(type);

        if (DeclarationRules.IsEmbedded(Type))
            return;

        if (DeferredDependencyList is List<INamedTypeSymbol> DeferredList)
        {
            DeferredList.Add(Type.OriginalDefinition);
        }
        else
        {
            Progress.CountType(Type.OriginalDefinition);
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

    private void TranslateListed(ISymbol symbol)
    {
        if (symbol is INamedTypeSymbol Embedded && DeclarationRules.IsEmbedded(Embedded))
            return;

        if (symbol is INamedTypeSymbol Listed)
            CollectUnverifiedSymbols(Listed);

        // A generated or unverified type is declared only if translated code uses it, as a dependency.
        if (symbol is INamedTypeSymbol Excluded && IsExcludedType(Excluded))
            return;

        Translate(symbol is INamedTypeSymbol Type ? Type.OriginalDefinition : throw SupportRules.UnsupportedKind(symbol));
    }

    private void TranslateDependencies()
    {
        while (DependencyQueue.Count > 0)
        {
            INamedTypeSymbol Dependency = DependencyQueue.Dequeue();

            _ = Recovery.RecoverSymbol(Dependency, () => Translate(Dependency));
        }
    }

    private void Translate(INamedTypeSymbol type)
    {
        if (!HandledSet.Add(type))
            return;

        Progress.StartType(type);

        try
        {
            TranslateHandled(type);
        }
        finally
        {
            Progress.CompleteType(type);
        }
    }

    private void TranslateHandled(INamedTypeSymbol type)
    {
        // A type with the source of another compilation of the list, seen through a compilation reference, is translated as the type of that compilation.
        if (!type.DeclaringSyntaxReferences.IsEmpty && !Sources.IsOwnSource(type) && Sources.TryResolve(type, out INamedTypeSymbol? Own))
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
            throw SupportRules.UnsupportedKind(type);
        }
    }

    // A symbol with no source is resolved in another compilation of the list, then in the framework, then as an external type (see the Referenced Assemblies
    // section).
    private void TranslateWithoutSource(INamedTypeSymbol type)
    {
        if (Sources.TryResolve(type, out INamedTypeSymbol? Source))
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

    private static void CheckStructure(INamedTypeSymbol type)
    {
        SupportRules.CheckUnion(type, DeclarationRules.GetLocation(type));

        if (type.TypeKind == TypeKind.Struct && !type.IsReadOnly)
            throw UnsupportedException.Create(UnsupportedCode.MutableStructure, $"The structure {type.ToDisplayString()} is not readonly.", DeclarationRules.GetLocation(type));
    }
}
