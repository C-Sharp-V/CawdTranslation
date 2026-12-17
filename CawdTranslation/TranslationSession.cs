namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

/// <summary>
/// Performs one translation: translates the listed symbols and their dependencies, names their identifiers, and collects the Dafny files.
/// </summary>
internal sealed partial class TranslationSession : IDeclarationGenerator, IDisposable
{
    #region Init
    /// <summary>
    /// Initializes a new instance of the <see cref="TranslationSession"/> class.
    /// </summary>
    /// <param name="options">The options of the translation.</param>
    /// <param name="framework">The description of the CAWD framework.</param>
    /// <param name="compilations">The compilations whose code can be translated.</param>
    /// <param name="isBuildingFramework">Whether the session generates the declarations of the framework for the framework builder, in which case a .NET assembly is never an external assembly.</param>
    public TranslationSession(TranslatorOptions options, FrameworkDescription framework, ImmutableArray<Compilation> compilations, bool isBuildingFramework = false)
    {
        Options = options;
        Framework = framework;
        Sources = new(compilations);
        Progress = new(options.Heartbeat);
        Names = new(framework);
        Externals = new(framework, Sources, isBuildingFramework);
        Catalog = new(framework, Sources, Externals);
        Conditions = new(Sources, Recovery);
        Members = new(framework, Sources, Externals, Excluded, this);
        Analysis = new(framework, Sources, Externals, Excluded, Names, Catalog, Conditions, Members, State);
    }
    #endregion

    private readonly List<DafnyFile> FileList = [];
    private readonly HashSet<INamedTypeSymbol> HandledSet = new(SymbolEqualityComparer.Default);
    private readonly Queue<INamedTypeSymbol> DependencyQueue = new();
    private readonly TranslatorOptions Options;
    private readonly FrameworkDescription Framework;
    private readonly SourceCompilations Sources;
    private readonly ExcludedCode Excluded = new();
    private readonly ErrorRecovery Recovery = new();
    private readonly TranslationProgress Progress;
    private readonly ContractConditions Conditions;
    private readonly MemberResolver Members;
    private readonly TranslationState State = new();

    #region Properties
    /// <summary>
    /// Gets the names of the identifiers of the translation.
    /// </summary>
    public DafnyNames Names { get; }

    /// <summary>
    /// Gets the external types.
    /// </summary>
    public ExternalTypes Externals { get; }

    /// <summary>
    /// Gets the contracts of the methods declared in the framework.
    /// </summary>
    public CatalogContracts Catalog { get; }

    /// <summary>
    /// Gets the analysis of the methods and of their expressions.
    /// </summary>
    public MethodAnalysis Analysis { get; }
    #endregion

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

        return new TranslationResult { Status = Status, UnsupportedFeatures = Features, DafnyFiles = [.. FileList], IdentifiersHashTable = Names.ToImmutable(), TrustedAssemblies = Externals.TrustedAssemblies, UnverifiedSymbols = Excluded.UnverifiedSymbols };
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

    private void TranslateListed(ISymbol symbol)
    {
        if (symbol is INamedTypeSymbol Embedded && DeclarationRules.IsEmbedded(Embedded))
            return;

        if (symbol is INamedTypeSymbol Listed)
            Excluded.CollectUnverifiedSymbols(Listed);

        // A generated or unverified type is declared only if translated code uses it, as a dependency.
        if (symbol is INamedTypeSymbol ListedType && Excluded.IsExcludedType(ListedType))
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

        Excluded.CollectUnverifiedSymbols(type);

        if (Excluded.IsExcludedType(type))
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

        if (Framework.TryGetType(type, out _))
            return;

        if (!Externals.IsExternalType(type))
            throw Externals.CreateUnresolvedTypeException(type, Location.None);

        TranslateExternalType(type);
    }

    private static void CheckStructure(INamedTypeSymbol type)
    {
        SupportRules.CheckUnion(type, DeclarationRules.GetLocation(type));

        if (type.TypeKind == TypeKind.Struct && !type.IsReadOnly)
            throw UnsupportedException.Create(UnsupportedCode.MutableStructure, $"The structure {type.ToDisplayString()} is not readonly.", DeclarationRules.GetLocation(type));
    }
}
