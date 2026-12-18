namespace CSharpV.Cawd.Translation.Core;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

/// <summary>
/// Maps the spans of a copy of a syntax tree where conditions of contracts are bound to the spans of the source, where the conditions are the values of
/// <c>condition</c> attributes.
/// </summary>
internal sealed class SpanMap
{
    private readonly List<(int CopyStart, ImmutableArray<int> PositionList)> SegmentList = [];

    /// <summary>
    /// Gets the source syntax tree of the copy, or <see langword="null"/> if it is not known. The default is <see langword="null"/>.
    /// </summary>
    public SyntaxTree? SourceTree { get; init; }

    /// <summary>
    /// Adds the text of a condition.
    /// </summary>
    /// <param name="copyStart">The position of the first character of the text in the copy.</param>
    /// <param name="positionList">The position in the source of each character of the text.</param>
    public void Add(int copyStart, ImmutableArray<int> positionList)
        => SegmentList.Add((copyStart, positionList));

    /// <summary>
    /// Maps a span of the copy to the span of the source. A span outside the text of the conditions is unchanged.
    /// </summary>
    /// <param name="span">The span in the copy.</param>
    /// <returns>The span in the source.</returns>
    public TextSpan Map(TextSpan span)
    {
        foreach ((int CopyStart, ImmutableArray<int> PositionList) in SegmentList)
        {
            int First = span.Start - CopyStart;

            if (First < 0 || First >= PositionList.Length)
                continue;

            int Last = Math.Min(Math.Max(span.End - 1 - CopyStart, First), PositionList.Length - 1);
            int Start = PositionList[First];

            return TextSpan.FromBounds(Start, Math.Max(PositionList[Last] + 1, Start));
        }

        return span;
    }
}
