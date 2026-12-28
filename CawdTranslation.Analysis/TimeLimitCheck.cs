namespace CSharpV.Cawd.Translation.Analysis;

using Microsoft.CodeAnalysis;

/// <summary>
/// Represents an elapsed check of a loop: a comparison of the elapsed time of a stopwatch with a limit that doesn't change during the loop, or the call of a method that contains it (see the Loops With a Time Limit section of the specification).
/// </summary>
/// <param name="Syntax">The comparison or the call.</param>
/// <param name="Limit">The limit.</param>
/// <param name="IsReachedWhenTrue">Whether the check is <see langword="true"/> when the limit is reached, rather than when it is not.</param>
/// <param name="IsInCondition">Whether the check is in the condition of the loop, rather than in its body.</param>
internal sealed record TimeLimitCheck(SyntaxNode Syntax, IOperation Limit, bool IsReachedWhenTrue, bool IsInCondition);
