namespace CSharpV.Cawd.Translation.Analysis;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;

/// <summary>
/// Records the unsupported features and resumes the translation after each of them (see the Error Recovery section of the specification).
/// </summary>
internal sealed class ErrorRecovery
{
    private readonly List<Unsupported> UnsupportedFeatureList = [];
    private readonly HashSet<ISymbol> UnsupportedSymbolSet = new(SymbolEqualityComparer.Default);
    private int TentativeDepth;

    /// <summary>
    /// Runs a unit of the translation, and records the unsupported feature that abandons it, if any.
    /// </summary>
    /// <param name="translate">The unit of the translation.</param>
    /// <returns><see langword="true"/> if the unit is complete; <see langword="false"/> if it is abandoned.</returns>
    /// <exception cref="UnsupportedException">The unit is abandoned during a translation run by <see cref="RunTentatively"/>.</exception>
    public bool Recover(Action translate)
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

    /// <summary>
    /// Runs a unit of the translation whose failure makes a symbol unsupported.
    /// </summary>
    /// <param name="symbol">The symbol.</param>
    /// <param name="translate">The unit of the translation.</param>
    /// <returns><see langword="true"/> if the unit is complete; <see langword="false"/> if it is abandoned.</returns>
    /// <exception cref="UnsupportedException">The unit is abandoned during a translation run by <see cref="RunTentatively"/>.</exception>
    public bool RecoverSymbol(ISymbol symbol, Action translate)
    {
        if (Recover(translate))
            return true;

        _ = UnsupportedSymbolSet.Add(symbol.OriginalDefinition);
        return false;
    }

    /// <summary>
    /// Runs the translation of a statement, and restores the state of the body if it is abandoned.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="translate">The translation of the statement.</param>
    /// <exception cref="UnsupportedException">The statement is abandoned during a translation run by <see cref="RunTentatively"/>.</exception>
    public void RecoverStatement(BodyContext context, Action translate)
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

    /// <summary>
    /// Runs a translation whose failure is returned to the caller rather than recorded.
    /// </summary>
    /// <param name="translate">The translation.</param>
    /// <exception cref="UnsupportedException">The translation is abandoned.</exception>
    public void RunTentatively(Action translate)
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

    /// <summary>
    /// Writes one of the sub-expressions of an expression. The others are still written if it is abandoned, and the caller then abandons the expression with
    /// <see cref="ThrowIfAbandoned"/>.
    /// </summary>
    /// <param name="isAbandoned">Whether a sub-expression is abandoned, set to <see langword="true"/> if this one is.</param>
    /// <param name="write">Writes the sub-expression.</param>
    /// <exception cref="UnsupportedException">The sub-expression is abandoned during a translation run by <see cref="RunTentatively"/>.</exception>
    public void WriteSibling(ref bool isAbandoned, Action write)
    {
        if (!Recover(write))
            isAbandoned = true;
    }

    /// <summary>
    /// Abandons an expression if one of its sub-expressions is abandoned.
    /// </summary>
    /// <param name="isAbandoned">Whether a sub-expression is abandoned.</param>
    /// <exception cref="UnsupportedException">A sub-expression is abandoned. Its unsupported feature is already recorded.</exception>
    public static void ThrowIfAbandoned(bool isAbandoned)
    {
        if (isAbandoned)
            throw UnsupportedException.CreateAbandoned();
    }

    /// <summary>
    /// Gets whether a symbol is already known as unsupported.
    /// </summary>
    /// <param name="symbol">The symbol.</param>
    /// <returns><see langword="true"/> if the symbol is unsupported; otherwise, <see langword="false"/>.</returns>
    public bool IsUnsupportedSymbol(ISymbol symbol)
        => UnsupportedSymbolSet.Contains(symbol.OriginalDefinition);

    /// <summary>
    /// Gets the unsupported features recorded, in order. The same feature, at the same location, is reported once.
    /// </summary>
    public ImmutableArray<Unsupported> GetUnsupportedFeatures()
    {
        HashSet<(UnsupportedCode, string, Location)> FeatureSet = [];
        ImmutableArray<Unsupported>.Builder Builder = ImmutableArray.CreateBuilder<Unsupported>();

        foreach (Unsupported Feature in UnsupportedFeatureList)
            if (FeatureSet.Add((Feature.Code, Feature.Message, Feature.Location)))
                Builder.Add(Feature);

        return Builder.ToImmutable();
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
}
