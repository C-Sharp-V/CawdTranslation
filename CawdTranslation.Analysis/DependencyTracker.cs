namespace CSharpV.Cawd.Translation.Analysis;

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;

/// <summary>
/// Records the types that the translated code depends on, and that remain to be translated.
/// </summary>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="progress">The progress of the translation, where the types are counted.</param>
internal sealed class DependencyTracker(SourceCompilations sources, TranslationProgress progress)
{
    private readonly Queue<INamedTypeSymbol> DependencyQueue = new();

    private readonly Dictionary<string, INamedTypeSymbol> ExternalTypeTable = new(StringComparer.Ordinal);

    // The dependencies of a translation that may be abandoned, or null outside such a translation.
    private List<INamedTypeSymbol>? DeferredDependencyList;

    /// <summary>
    /// Records a type as a dependency of the symbol being translated. It is translated after that symbol, unless it is already translated, or declared in the framework.
    /// </summary>
    /// <param name="type">The type.</param>
    public void RequireType(INamedTypeSymbol type)
    {
        // A type referenced by a condition of a contract is a type of the compilation where the condition is bound, replaced by the type of the original one.
        INamedTypeSymbol Type = GetFirstSymbol(sources.ToOriginalType(type).OriginalDefinition);

        if (DeclarationRules.IsEmbedded(Type))
            return;

        if (DeferredDependencyList is List<INamedTypeSymbol> DeferredList)
        {
            DeferredList.Add(Type);
        }
        else
        {
            progress.CountType(Type);
            DependencyQueue.Enqueue(Type);
        }
    }

    /// <summary>
    /// Runs a translation whose dependencies are added to a list instead of being required.
    /// </summary>
    /// <param name="dependencyList">The list.</param>
    /// <param name="translate">The translation.</param>
    /// <exception cref="UnsupportedException">The translation is abandoned.</exception>
    public void RunDeferred(List<INamedTypeSymbol> dependencyList, Action translate)
    {
        List<INamedTypeSymbol>? PreviousList = DeferredDependencyList;
        DeferredDependencyList = dependencyList;

        try
        {
            translate();
        }
        finally
        {
            DeferredDependencyList = PreviousList;
        }
    }

    /// <summary>
    /// Gets the next type to translate, and removes it.
    /// </summary>
    /// <param name="type">The type, if there is one.</param>
    /// <returns><see langword="true"/> if there is a type to translate; otherwise, <see langword="false"/>.</returns>
    public bool TryTakeNext([NotNullWhen(true)] out INamedTypeSymbol? type)
        => DependencyQueue.TryDequeue(out type);

    // A type without a source can have another symbol in the copy of a compilation where conditions are bound, which has more references: it is translated once.
    private INamedTypeSymbol GetFirstSymbol(INamedTypeSymbol type)
    {
        if (!type.DeclaringSyntaxReferences.IsEmpty)
            return type;

        string Id = $"{type.ContainingAssembly.Identity.GetDisplayName()}/{Identifiers.GetTypeId(type)}";

        if (!ExternalTypeTable.TryGetValue(Id, out INamedTypeSymbol? First))
        {
            First = type;
            ExternalTypeTable.Add(Id, First);
        }

        return First;
    }
}
