namespace CSharpV.Cawd.Translation.Expressions;

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

/// <summary>
/// The clauses that the contract catalog gives to a generated declaration.
/// </summary>
internal record CatalogClauses
{
    /// <summary>
    /// Gets the instance without clause.
    /// </summary>
    public static CatalogClauses Empty { get; } = new();

    /// <summary>
    /// Gets the <c>requires</c> clauses, with their keyword.
    /// </summary>
    public ImmutableArray<string> Requires { get; init; } = [];

    /// <summary>
    /// Gets the <c>ensures</c> clauses, with their keyword.
    /// </summary>
    public ImmutableArray<string> Ensures { get; init; } = [];

    /// <summary>
    /// Gets the types that the clauses use.
    /// </summary>
    public ImmutableArray<INamedTypeSymbol> Dependencies { get; init; } = [];

    /// <summary>
    /// Gets the conditions that give no clause, except those that always hold, each with the reason.
    /// </summary>
    public ImmutableArray<(string Condition, string Reason)> Untranslated { get; init; } = [];
}
