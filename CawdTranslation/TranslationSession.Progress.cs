namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <content>
/// Estimates the progress of the translation, and signals it to the heartbeat callback of the options.
/// </content>
internal sealed partial class TranslationSession
{
    private const int FinalPercentage = 100;

    private readonly Dictionary<INamedTypeSymbol, long> WeightTable = new(SymbolEqualityComparer.Default);
    private readonly HashSet<INamedTypeSymbol> CompletedSet = new(SymbolEqualityComparer.Default);
    private long TotalWeight;
    private long CompletedWeight;
    private long CurrentWeight;
    private long CurrentLimit;
    private int LastPercentage;

    // The listed types are known from the start. Their dependencies are added to the total when they are discovered.
    private void StartProgress(ReadOnlySpan<ISymbol> symbols)
    {
        foreach (ISymbol Symbol in symbols)
            if (Symbol is INamedTypeSymbol Type)
                CountType(Type.OriginalDefinition);

        ReportProgress();
    }

    private void CountType(INamedTypeSymbol type)
    {
        if (WeightTable.ContainsKey(type))
            return;

        long Weight = GetWeight(type);

        WeightTable.Add(type, Weight);
        TotalWeight += Weight;
    }

    // A type weighs the length of its source, without its nested types, which are translated separately. A type without source weighs almost nothing.
    private static long GetWeight(INamedTypeSymbol type)
        => 1 + GetSourceLength(type) - type.GetTypeMembers().Sum(GetSourceLength);

    private static long GetSourceLength(INamedTypeSymbol type)
        => type.DeclaringSyntaxReferences.Sum(p => (long)p.Span.Length);

    private void StartTypeProgress(INamedTypeSymbol type)
    {
        CountType(type);
        CurrentWeight = 0;
        CurrentLimit = WeightTable[type];
        ReportProgress();
    }

    // A member advances the progress within the type being translated, by the length of its source.
    private void StartMemberProgress(MemberDeclarationSyntax member)
    {
        ReportProgress();
        CurrentWeight += member.Span.Length;
    }

    private void CompleteTypeProgress(INamedTypeSymbol type)
    {
        CurrentWeight = 0;
        CurrentLimit = 0;

        if (WeightTable.TryGetValue(type, out long Weight) && CompletedSet.Add(type))
            CompletedWeight += Weight;
    }

    private void ReportProgress()
    {
        if (options.Heartbeat is not Action<int> Heartbeat)
            return;

        LastPercentage = Math.Max(LastPercentage, GetPercentage());
        Heartbeat(LastPercentage);
    }

    // The estimate stays below 100 until the end, since a dependency can still be discovered.
    private int GetPercentage()
    {
        long Done = CompletedWeight + Math.Min(CurrentWeight, CurrentLimit);

        return TotalWeight == 0 ? 0 : (int)Math.Min(FinalPercentage - 1, Done * FinalPercentage / TotalWeight);
    }

    private void EndProgress()
        => options.Heartbeat?.Invoke(FinalPercentage);
}
