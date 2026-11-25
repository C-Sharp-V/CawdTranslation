namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

/// <summary>
/// Records the unsupported features and resumes the translation after each of them (see the Error Recovery section of the specification).
/// </summary>
internal sealed partial class TranslationSession
{
    private readonly List<Unsupported> UnsupportedFeatureList = [];
    private readonly HashSet<ISymbol> UnsupportedSymbolSet = new(SymbolEqualityComparer.Default);
    private int TentativeDepth;

    // Runs a unit of the translation, and records the unsupported feature that abandons it, if any.
    private bool Recover(Action translate)
    {
        try
        {
            translate();
            return true;
        }
        catch (UnsupportedException args) when (TentativeDepth == 0)
        {
            Record(args);
            return false;
        }
    }

    // Runs a unit whose failure makes a symbol unsupported.
    private bool RecoverSymbol(ISymbol symbol, Action translate)
    {
        if (Recover(translate))
            return true;

        _ = UnsupportedSymbolSet.Add(symbol.OriginalDefinition);
        return false;
    }

    // Runs a statement, and restores the state of the body if it is abandoned.
    private void RecoverStatement(BodyContext context, Action translate)
    {
        int JumpTargetCount = context.JumpTargetStack.Count;
        int TryRegionCount = context.TryRegionStack.Count;
        bool IsReassigning = context.IsReassigning;
        IOperation? DirectOperation = context.DirectOperation;
        bool IsHoistingReads = context.IsHoistingReads;
        HashSet<ISymbol>? StructureMembers = context.StructureMembers;
        string? StructureValue = context.StructureValue;

        if (Recover(translate))
            return;

        while (context.JumpTargetStack.Count > JumpTargetCount)
            _ = context.JumpTargetStack.Pop();

        while (context.TryRegionStack.Count > TryRegionCount)
            _ = context.TryRegionStack.Pop();

        context.IsReassigning = IsReassigning;
        context.DirectOperation = DirectOperation;
        context.IsHoistingReads = IsHoistingReads;
        context.StructureMembers = StructureMembers;
        context.StructureValue = StructureValue;
    }

    // Runs a translation whose failure is returned to the caller rather than recorded.
    private void RunTentatively(Action translate)
    {
        TentativeDepth++;

        try
        {
            translate();
        }
        finally
        {
            TentativeDepth--;
        }
    }

    // Writes one of the sub-expressions of an expression. The others are still written if it is abandoned, and the caller then abandons the expression with
    // ThrowIfAbandoned.
    private void WriteSibling(ref bool isAbandoned, Action write)
    {
        if (!Recover(write))
            isAbandoned = true;
    }

    private static void ThrowIfAbandoned(bool isAbandoned)
    {
        if (isAbandoned)
            throw UnsupportedException.CreateAbandoned();
    }

    // A feature caused by a symbol is recorded at the first location where the symbol is found only.
    private void Record(UnsupportedException exception)
    {
        if (exception.IsReported)
            return;

        if (exception.Cause is ISymbol Cause && !UnsupportedSymbolSet.Add(Cause.OriginalDefinition))
            return;

        // A feature found in a contract condition is reported in the condition attribute, not in the copy where the condition is bound.
        Unsupported Feature = exception.Feature;
        Location Location = Counterpart.MapLocation(Feature.Location);

        UnsupportedFeatureList.Add(Location == Feature.Location ? Feature : new Unsupported { Code = Feature.Code, Message = Feature.Message, Location = Location });
    }

    private bool IsUnsupportedSymbol(ISymbol symbol)
        => UnsupportedSymbolSet.Contains(symbol.OriginalDefinition);

    // The same feature, at the same location, is reported once.
    private ImmutableArray<Unsupported> GetUnsupportedFeatures()
    {
        HashSet<(UnsupportedCode, string, Location)> FeatureSet = [];
        ImmutableArray<Unsupported>.Builder Builder = ImmutableArray.CreateBuilder<Unsupported>();

        foreach (Unsupported Feature in UnsupportedFeatureList)
            if (FeatureSet.Add((Feature.Code, Feature.Message, Feature.Location)))
                Builder.Add(Feature);

        return Builder.ToImmutable();
    }
}
