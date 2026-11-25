namespace CSharpV.Cawd.Translation;

using System.Diagnostics;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

/// <summary>
/// Represents the counterpart of a Dafny token in the C# source.
/// </summary>
/// <param name="FilePath">The path of the C# file that contains the counterpart.</param>
/// <param name="Span">The span of the counterpart in the C# file.</param>
/// <param name="IsApproximate">Whether the counterpart is approximate, and is resolved from the neighboring tokens when the file is complete.</param>
[DebuggerDisplay("{FilePath,nq} {Span}")]
internal record Counterpart(string FilePath, TextSpan Span, bool IsApproximate)
{
    // The copies of syntax trees where the conditions of contracts are bound, whose spans are mapped to the source.
#pragma warning disable IDE0028 // Collection initialization can be simplified: on netstandard2.0, ConditionalWeakTable is not a collection, and a collection expression doesn't compile.
    private static readonly ConditionalWeakTable<SyntaxTree, SpanMap> SpanMapTable = new();
#pragma warning restore IDE0028

    /// <summary>
    /// Gets the approximate counterpart, for a token whose counterpart no rule gives.
    /// </summary>
    public static Counterpart Approximate { get; } = new(string.Empty, default, IsApproximate: true);

    /// <summary>
    /// Records the map of the spans of a copy of a syntax tree where the conditions of contracts are bound.
    /// </summary>
    /// <param name="copy">The copy of the syntax tree.</param>
    /// <param name="map">The map of its spans to the source.</param>
    public static void RegisterSpanMap(SyntaxTree copy, SpanMap map)
        => SpanMapTable.Add(copy, map);

    /// <summary>
    /// Creates the counterpart of a C# token.
    /// </summary>
    /// <param name="token">The C# token.</param>
    /// <returns>The counterpart.</returns>
    public static Counterpart Of(SyntaxToken token)
        => new(token.SyntaxTree?.FilePath ?? string.Empty, MapSpan(token.SyntaxTree, token.Span), IsApproximate: false);

    /// <summary>
    /// Creates the counterpart of a C# node, which spans all its tokens.
    /// </summary>
    /// <param name="node">The C# node.</param>
    /// <returns>The counterpart.</returns>
    public static Counterpart Of(SyntaxNode node)
        => new(node.SyntaxTree.FilePath, MapSpan(node.SyntaxTree, node.Span), IsApproximate: false);

    /// <summary>
    /// Gets whether a syntax tree is a copy where the conditions of contracts are bound.
    /// </summary>
    /// <param name="tree">The syntax tree.</param>
    /// <returns><see langword="true"/> if the tree is such a copy; otherwise, <see langword="false"/>.</returns>
    public static bool IsConditionTree(SyntaxTree? tree)
        => tree is not null && SpanMapTable.TryGetValue(tree, out _);

    /// <summary>
    /// Maps a location in a copy where the conditions of contracts are bound to the location in the source, where the conditions are the values of
    /// <c>condition</c> attributes. Another location is unchanged.
    /// </summary>
    /// <param name="location">The location.</param>
    /// <returns>The location in the source.</returns>
    public static Location MapLocation(Location location)
        => location.SourceTree is SyntaxTree Tree && SpanMapTable.TryGetValue(Tree, out SpanMap? Map) && Map.SourceTree is SyntaxTree Source
            ? Location.Create(Source, Map.Map(location.SourceSpan))
            : location;

    private static TextSpan MapSpan(SyntaxTree? tree, TextSpan span)
        => tree is not null && SpanMapTable.TryGetValue(tree, out SpanMap? Map) ? Map.Map(span) : span;
}
