namespace CSharpV.Cawd.Translation.Analysis;

using System.Diagnostics;
using Microsoft.CodeAnalysis;

/// <summary>
/// A condition of a contract, bound in the synthetic method of its code member, in a copy of the syntax tree of the member.
/// </summary>
/// <param name="Condition">The condition.</param>
/// <param name="Operation">The operation of the condition, converted to <see langword="bool"/>.</param>
/// <param name="Synthetic">The synthetic method where the condition is bound, whose parameters stand for those of the code member.</param>
/// <param name="ReturnValue">The local variable that stands for the return value in a postcondition, or <see langword="null"/>.</param>
[DebuggerDisplay("{Condition.Text,nq}")]
internal record BoundCondition(ContractCondition Condition, IOperation Operation, IMethodSymbol Synthetic, ILocalSymbol? ReturnValue);
