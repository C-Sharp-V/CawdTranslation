namespace CSharpV.Cawd.Translation.Analysis;

using System;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;

/// <summary>
/// Writes, in the body of a member, the checks of the invariants over mutable state and the statements that apply them (see the Invariants Over Mutable State section of the specification).
/// </summary>
internal interface IInvariantChecks
{
    /// <summary>
    /// Writes the check of the unchecked instances before a call, and arranges for the invariants of <c>this</c> to be applied after the line of the call.
    /// </summary>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    void WriteCallCheck(Counterpart counterpart);

    /// <summary>
    /// Writes the check of the unchecked instances before an exit.
    /// </summary>
    void WriteExitCheck();

    /// <summary>
    /// Writes the check of the unchecked instances before a loop, at the end of its body or before a <see langword="continue"/> statement.
    /// </summary>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    void WriteLoopCheck(Counterpart counterpart);

    /// <summary>
    /// Writes the clauses of a loop, on indented lines: there is no unchecked instance.
    /// </summary>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    void WriteLoopClauses(Counterpart counterpart);

    /// <summary>
    /// Writes the statements that apply the invariants of <c>this</c>.
    /// </summary>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    void WriteThisFacts(Counterpart counterpart);

    /// <summary>
    /// Gets the set of the unchecked instances of a class.
    /// </summary>
    /// <param name="type">The class.</param>
    /// <returns>The set, which is empty if the member doesn't write the state of the class.</returns>
    string GetUncheckedSet(INamedTypeSymbol type);

    /// <summary>
    /// Writes an assignment of the guarded state of an instance, which is then unchecked.
    /// </summary>
    /// <param name="type">The class that declares the state.</param>
    /// <param name="receiver">The translated instance.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    /// <param name="writeAssignment">Writes the assignment.</param>
    void WriteAssignment(INamedTypeSymbol type, string receiver, Counterpart counterpart, Action writeAssignment);
}
