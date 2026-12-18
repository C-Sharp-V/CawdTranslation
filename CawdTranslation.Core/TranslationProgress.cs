namespace CSharpV.Cawd.Translation.Core;

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Estimates the progress of a translation, and signals it to a callback.
/// </summary>
/// <param name="heartbeat">The callback, which receives the progress as a percentage, or <see langword="null"/> if there is none.</param>
internal sealed class TranslationProgress(Action<int>? heartbeat)
{
    private const int FinalPercentage = 100;

    private readonly Dictionary<INamedTypeSymbol, long> WeightTable = new(SymbolEqualityComparer.Default);
    private readonly HashSet<INamedTypeSymbol> CompletedSet = new(SymbolEqualityComparer.Default);
    private long TotalWeight;
    private long CompletedWeight;
    private long CurrentWeight;
    private long CurrentLimit;
    private int LastPercentage;

    /// <summary>
    /// Starts the translation. The listed types are known from the start. Their dependencies are added to the total when they are discovered.
    /// </summary>
    /// <param name="symbols">The listed symbols.</param>
    public void Start(ReadOnlySpan<ISymbol> symbols)
    {
        foreach (ISymbol Symbol in symbols)
            if (Symbol is INamedTypeSymbol Type)
                CountType(Type.OriginalDefinition);

        Report();
    }

    /// <summary>
    /// Adds a type to the total, unless it is already counted.
    /// </summary>
    /// <param name="type">The type.</param>
    public void CountType(INamedTypeSymbol type)
    {
        if (WeightTable.ContainsKey(type))
            return;

        long Weight = GetWeight(type);

        WeightTable.Add(type, Weight);
        TotalWeight += Weight;
    }

    /// <summary>
    /// Starts the translation of a type.
    /// </summary>
    /// <param name="type">The type.</param>
    public void StartType(INamedTypeSymbol type)
    {
        CountType(type);
        CurrentWeight = 0;
        CurrentLimit = WeightTable[type];
        Report();
    }

    /// <summary>
    /// Starts the translation of a member, which advances the progress within the type being translated by the length of its source.
    /// </summary>
    /// <param name="member">The declaration of the member.</param>
    public void StartMember(MemberDeclarationSyntax member)
    {
        Report();
        CurrentWeight += member.Span.Length;
    }

    /// <summary>
    /// Completes the translation of a type.
    /// </summary>
    /// <param name="type">The type.</param>
    public void CompleteType(INamedTypeSymbol type)
    {
        CurrentWeight = 0;
        CurrentLimit = 0;

        if (WeightTable.TryGetValue(type, out long Weight) && CompletedSet.Add(type))
            CompletedWeight += Weight;
    }

    /// <summary>
    /// Ends the translation.
    /// </summary>
    public void End()
        => heartbeat?.Invoke(FinalPercentage);

    /// <summary>
    /// Signals the current progress, which never decreases.
    /// </summary>
    public void Report()
    {
        if (heartbeat is null)
            return;

        LastPercentage = Math.Max(LastPercentage, GetPercentage());
        heartbeat(LastPercentage);
    }

    // A type weighs the length of its source, without its nested types, which are translated separately. A type without source weighs almost nothing.
    private static long GetWeight(INamedTypeSymbol type)
        => 1 + GetSourceLength(type) - type.GetTypeMembers().Sum(GetSourceLength);

    private static long GetSourceLength(INamedTypeSymbol type)
        => type.DeclaringSyntaxReferences.Sum(p => (long)p.Span.Length);

    // The estimate stays below 100 until the end, since a dependency can still be discovered.
    private int GetPercentage()
    {
        long Done = CompletedWeight + Math.Min(CurrentWeight, CurrentLimit);

        return TotalWeight == 0 ? 0 : (int)Math.Min(FinalPercentage - 1, Done * FinalPercentage / TotalWeight);
    }
}
