namespace CSharpV.Cawd.Translation.Analysis;

using System.Diagnostics;
using Microsoft.CodeAnalysis;

/// <summary>
/// A condition of the contract catalog, bound in a synthetic method that stands for its member (see the Binding section of the framework specification).
/// </summary>
/// <param name="Member">The member whose contract has the condition, which can be a member whose documentation is inherited.</param>
/// <param name="IsPostcondition">Whether the condition is a postcondition.</param>
/// <param name="Text">The text of the condition.</param>
[DebuggerDisplay("{Text,nq}")]
internal record CatalogCondition(IMethodSymbol Member, bool IsPostcondition, string Text)
{
    /// <summary>
    /// Gets the operation of the condition, or <see langword="null"/> if the condition cannot be bound.
    /// </summary>
    public IOperation? Operation { get; init; }

    /// <summary>
    /// Gets the synthetic method where the condition is bound, whose parameters stand for those of the member, or <see langword="null"/> if the condition cannot be bound.
    /// </summary>
    public IMethodSymbol? Synthetic { get; init; }

    /// <summary>
    /// Gets the reason why the condition cannot be translated, or an empty string.
    /// </summary>
    public string Failure { get; init; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether the condition compares a value type with <see langword="null"/>, and always holds. The default is <see langword="false"/>.
    /// </summary>
    public bool IsValueTypeNullTest { get; init; }
}
