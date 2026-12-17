namespace CSharpV.Cawd.Translation;

using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates the length, the elements and the creation of arrays, including collection expressions of array types (see the Arrays section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    // A collection expression of an array type: an array display, or, with spread elements, the array created from the sequence of its parts.
    private void WriteCollectionExpression(DafnyWriter writer, ICollectionExpressionOperation collection)
    {
        CheckCollectionArguments(collection);

        Counterpart OpenCounterpart = collection.Syntax is CollectionExpressionSyntax Syntax ? Counterpart.Of(Syntax.OpenBracketToken) : Counterpart.Of(collection.Syntax);

        // A writable span is created over a new array, which has the elements of the collection expression.
        if (collection.Type is INamedTypeSymbol SpanType && TypeRules.IsWritableSpan(SpanType))
        {
            IArrayTypeSymbol ArrayType = Spans.GetSpanArrayType(collection, SpanType);

            Spans.WriteSpanOverNewArray(writer, collection, SpanType, ArrayType, TranslateArrayOfCollection(collection, ArrayType, OpenCounterpart), OpenCounterpart);
            return;
        }

        if (collection.Type is not IArrayTypeSymbol { Rank: 1 } Type)
        {
            WriteCollection(writer, collection, collection.Type, GetCollectionParts(collection), OpenCounterpart);
            return;
        }

        Arrays.WriteCreationResult(writer, collection, TranslateArrayOfCollection(collection, Type, OpenCounterpart), Type);
    }

    // The arguments of a with element are given to the constructor or the builder method of the collection, and the translation doesn't pass them.
    private static void CheckCollectionArguments(ICollectionExpressionOperation collection)
    {
        if (collection.Syntax is CollectionExpressionSyntax Syntax && Syntax.Elements.OfType<WithElementSyntax>().FirstOrDefault() is WithElementSyntax With)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedCollectionExpression, $"The collection {Syntax} has the arguments {With}.", With.GetLocation());
    }

    // The creation of an array with the elements of a collection expression: an array display, or, with spread elements, the array created from the sequence
    // of its parts.
    private DafnyWriter TranslateArrayOfCollection(ICollectionExpressionOperation collection, IArrayTypeSymbol type, Counterpart counterpart)
    {
        DafnyWriter Creation = new();

        if (!collection.Elements.Any(p => p is ISpreadOperation))
        {
            Arrays.WriteArrayDisplay(Creation, type, [.. collection.Elements], counterpart, collection.Syntax.GetLocation());
            return Creation;
        }

        DafnyWriter Sequence = new();
        bool IsAbandoned = false;

        for (int i = 0; i < collection.Elements.Length; i++)
        {
            if (i > 0)
                Sequence.WriteText(" + ", counterpart);

            IOperation Element = collection.Elements[i];

            Recovery.WriteSibling(ref IsAbandoned, () => WriteSequencePart(Sequence, Element, type.ElementType, counterpart));
        }

        ErrorRecovery.ThrowIfAbandoned(IsAbandoned);
        return Arrays.TranslateArrayFromSequence(collection, type, Sequence, counterpart);
    }

    // [<<element>>] for an element, <<source>>[..] for a spread array, and <<source>>.Elements() for a spread framework collection.
    private void WriteSequencePart(DafnyWriter writer, IOperation element, ITypeSymbol elementType, Counterpart counterpart)
    {
        if (element is not ISpreadOperation Spread)
        {
            writer.Write("[", counterpart);
            WriteValue(writer, element);
            writer.Write("]", counterpart);
            return;
        }

        CheckSpreadConversion(Spread, elementType);

        Counterpart SpreadCounterpart = Spread.Syntax is SpreadElementSyntax Syntax ? Counterpart.Of(Syntax.OperatorToken) : Counterpart.Of(Spread.Syntax);

        if (!Sequences.TryWriteSequence(writer, Spread.Operand, SpreadCounterpart))
            throw UnsupportedException.Create(UnsupportedCode.SpreadElement, $"The source {Spread.Operand.Syntax} of a spread element is not an array, a framework collection or a LINQ chain.", Spread.Syntax.GetLocation());
    }
}
