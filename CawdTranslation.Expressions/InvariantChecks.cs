namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;

/// <summary>
/// Writes the checks of the invariants over mutable state in a body, and the statements that apply them (see the Invariants Over Mutable State section of the specification).
/// </summary>
/// <param name="invariants">Translates the invariants over mutable state.</param>
/// <param name="writer">The writer of the body.</param>
/// <param name="uncheckedSets">The sets of the unchecked instances, one for each class whose state the member writes.</param>
/// <param name="thisTypes">The classes of <c>this</c> that have invariants over mutable state.</param>
/// <param name="thisName">The translation of <c>this</c>.</param>
/// <param name="nameCounterpart">The counterpart of the name of the member, where an invariant that is not kept is reported.</param>
internal sealed class InvariantChecks(MutableInvariantWriter invariants, DafnyWriter writer, List<UncheckedSet> uncheckedSets, List<INamedTypeSymbol> thisTypes, string thisName, Counterpart nameCounterpart) : IInvariantChecks
{
    private const string EmptySet = "{}";

    /// <inheritdoc cref="IInvariantChecks.WriteCallCheck"/>
    public void WriteCallCheck(Counterpart counterpart)
    {
        WriteLoopCheck(counterpart);

        if (thisTypes.Count > 0)
            writer.NextLineAction = () => WriteThisFacts(counterpart);
    }

    /// <inheritdoc cref="IInvariantChecks.WriteExitCheck"/>
    public void WriteExitCheck()
        => uncheckedSets.ForEach(WriteAssert);

    /// <inheritdoc cref="IInvariantChecks.WriteLoopCheck"/>
    public void WriteLoopCheck(Counterpart counterpart)
    {
        foreach (UncheckedSet Set in uncheckedSets)
        {
            WriteAssert(Set);
            WriteStatement($"{Set.Name} := {EmptySet};", counterpart);
        }
    }

    /// <inheritdoc cref="IInvariantChecks.WriteLoopClauses"/>
    public void WriteLoopClauses(Counterpart counterpart)
        => uncheckedSets.ForEach(p => WriteStatement($"invariant {p.Name} == {EmptySet}", counterpart));

    /// <inheritdoc cref="IInvariantChecks.WriteThisFacts"/>
    public void WriteThisFacts(Counterpart counterpart)
        => thisTypes.ForEach(p => WriteStatement(GetFact(p, thisName), counterpart));

    /// <inheritdoc cref="IInvariantChecks.GetUncheckedSet"/>
    public string GetUncheckedSet(INamedTypeSymbol type)
    {
        // Two constructed types of a generic class can be the same type at run time, so their sets are joined.
        List<string> NameList = [.. uncheckedSets.Where(p => SymbolEqualityComparer.Default.Equals(p.Type.OriginalDefinition, type.OriginalDefinition)).Select(p => p.Name)];

        return NameList.Count > 0 ? string.Join(" + ", NameList) : EmptySet;
    }

    /// <inheritdoc cref="IInvariantChecks.WriteAssignment"/>
    public void WriteAssignment(INamedTypeSymbol type, string receiver, Counterpart counterpart, Action writeAssignment)
    {
        ArgumentNullException.ThrowIfNull(writeAssignment);

        UncheckedSet Set = uncheckedSets.Find(p => SymbolEqualityComparer.Default.Equals(p.Type, type)) ?? throw new InvalidOperationException($"The assignment of the state of {type.ToDisplayString()} is not expected.");

        if (receiver != thisName)
            WriteStatement(GetFact(type, receiver), counterpart);

        // Nothing can be assumed of the instance on the line that follows the assignment, before it is recorded as unchecked.
        writer.NextLineAction = null;
        writeAssignment();
        WriteStatement($"{Set.Name} := {Set.Name} + {{{receiver}}};", counterpart);
    }

    private void WriteAssert(UncheckedSet set)
        => WriteStatement($"assert forall {InvariantWriter.InvariantValueName} <- {set.Name} :: {invariants.GetInvariantText(set.Type, InvariantWriter.InvariantValueName)};", nameCounterpart);

    private string GetFact(INamedTypeSymbol type, string receiver)
        => $"{invariants.GetAxiomName(type)}({receiver}, {GetUncheckedSet(type)});";

    private void WriteStatement(string text, Counterpart counterpart)
    {
        writer.WriteText(text, counterpart);
        writer.WriteLine();
    }
}
