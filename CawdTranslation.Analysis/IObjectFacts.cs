namespace CSharpV.Cawd.Translation.Analysis;

using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;

/// <summary>
/// Writes, in the body of a member, what the proof of the contract helpers <c>IsUnmodified</c> and <c>ModifiesOnly</c> needs (see the Contract Helpers section of the specification).
/// </summary>
internal interface IObjectFacts
{
    /// <summary>
    /// Writes the clauses of a loop, on indented lines: the helpers of the postconditions of the member.
    /// </summary>
    void WriteLoopClauses();

    /// <summary>
    /// Writes the label before a call, and arranges for what the call doesn't change to be stated after its line, if the method or the constructor is known to change only its receiver.
    /// </summary>
    /// <param name="method">The called method or constructor.</param>
    /// <param name="call">The text of the translated call.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    void WriteCallFacts(IMethodSymbol method, string call, Counterpart counterpart);
}
