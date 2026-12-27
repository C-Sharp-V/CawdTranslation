namespace CSharpV.Cawd.Translation.Statements;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Represents a <see langword="foreach"/> statement being translated.
/// </summary>
/// <param name="Statement">The statement.</param>
/// <param name="Info">The semantic information of the statement.</param>
/// <param name="Collection">The collection.</param>
/// <param name="CollectionType">The declared type of the collection.</param>
/// <param name="ElementType">The type of the elements of the collection.</param>
internal sealed record ForeachLoop(CommonForEachStatementSyntax Statement, ForEachStatementInfo Info, IOperation Collection, ITypeSymbol CollectionType, ITypeSymbol ElementType)
{
    /// <summary>
    /// Gets a value indicating whether the collection is an array.
    /// </summary>
    public required bool IsArray { get; init; }

    /// <summary>
    /// Gets a value indicating whether the collection is a span.
    /// </summary>
    public required bool IsSpan { get; init; }

    /// <summary>
    /// Gets a value indicating whether the collection is a LINQ chain or a sequence parameter.
    /// </summary>
    public required bool IsChain { get; init; }

    /// <summary>
    /// Gets the name of the variable that contains the collection, or the sequence of its elements.
    /// </summary>
    public string Sequence { get; init; } = string.Empty;

    /// <summary>
    /// Gets the name of the variable that contains the index of the next element.
    /// </summary>
    public string Index { get; init; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether the elements are read from the collection itself, when they are reached.
    /// </summary>
    public bool IsIndexed => IsArray || IsSpan;
}
