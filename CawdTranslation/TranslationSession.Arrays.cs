namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates the length, the elements and the creation of arrays, including collection expressions of array types (see the Arrays section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    private const string LengthName = "Length";

    private static bool IsArrayMember(ISymbol member)
        => member.ContainingType?.SpecialType == SpecialType.System_Array;

    // ArrayLength(<<array>>). Other members of arrays are not supported.
    private void WriteArrayLength(DafnyWriter writer, IPropertyReferenceOperation property)
    {
        Counterpart LengthCounterpart = GetCallNameCounterpart(property.Syntax);

        if (property.Property.Name != LengthName || property.Instance is null)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedArrayMember, $"The member {property.Property.Name} of an array is not supported.", property.Syntax.GetLocation());

        writer.WriteText("ArrayLength(", LengthCounterpart);
        WriteValue(writer, property.Instance);
        writer.Write(")", LengthCounterpart);
    }

    // <<array>>[<<index>>], with a single index. An index from the end and a range are translated with ranges.
    private void WriteArrayElement(DafnyWriter writer, IArrayElementReferenceOperation element, DafnyWriter? array = null, DafnyWriter? index = null)
    {
        Counterpart Open = element.Syntax is ElementAccessExpressionSyntax Syntax ? Counterpart.Of(Syntax.ArgumentList.OpenBracketToken) : Counterpart.Of(element.Syntax);
        Counterpart Close = element.Syntax is ElementAccessExpressionSyntax Other ? Counterpart.Of(Other.ArgumentList.CloseBracketToken) : Counterpart.Of(element.Syntax);
        IOperation Index = element.Indices[0];

        if (index is null && (Index.Type is not ITypeSymbol IndexType || !TypeRules.IsIntegerType(IndexType)))
            throw UnsupportedException.Create(UnsupportedCode.RangeOrIndexFromEnd, $"The index {Index.Syntax} is a value of type System.Index or System.Range.", Index.Syntax.GetLocation());

        if (array is null)
            WriteValue(writer, element.ArrayReference);
        else
            writer.Append(array);

        writer.Write("[", Open);

        if (index is null)
            WriteValue(writer, Index);
        else
            writer.Append(index);

        writer.Write("]", Close);
    }

    // The target of an assignment of an array element: the array and the index are hoisted if they are not parameters, local variables or constants, so
    // that they are evaluated once and first.
    private DafnyWriter TranslateArrayElementTarget(BodyContext context, IArrayElementReferenceOperation element)
    {
        DafnyWriter Array = TranslateTargetPart(context, element.ArrayReference);
        DafnyWriter Index = new();

        if (OperationRules.IsIndexFromEnd(element.Indices[0]))
            WriteIndex(Index, element.Indices[0], p => WriteLengthOf(p, Array, OperationRules.GetDeclaredType(element.ArrayReference), Counterpart.Of(element.Indices[0].Syntax), element.Syntax.GetLocation()), Counterpart.Of(element.Indices[0].Syntax));
        else
            Index = TranslateTargetPart(context, element.Indices[0]);
        DafnyWriter Target = new();

        WriteArrayElement(Target, element, Array, Index);
        return Target;
    }

    private DafnyWriter TranslateTargetPart(BodyContext context, IOperation part)
    {
        if (part is IParameterReferenceOperation or ILocalReferenceOperation || part.ConstantValue.HasValue)
        {
            DafnyWriter Fragment = new();

            WriteValue(Fragment, part);
            return Fragment;
        }

        return WriteValueTemporary(context, TranslateValue(context, part, isDirect: true), OperationRules.GetDeclaredType(part), Counterpart.Of(part.Syntax), part.Syntax.GetLocation());
    }

    // new <<elementType>>[<<size>>], or new <<elementType>>[<<count>>][<<elements>>] with an initializer, in place in a direct position and hoisted elsewhere.
    private void WriteArrayCreation(DafnyWriter writer, IArrayCreationOperation creation)
    {
        IArrayTypeSymbol Type = creation.Type as IArrayTypeSymbol ?? throw new InvalidOperationException($"The array creation {creation.Syntax} has no array type.");
        Counterpart CreationCounterpart = Counterpart.Of(creation.Syntax);
        Location CreationLocation = creation.Syntax.GetLocation();
        DafnyWriter Creation = new();

        if (creation.DimensionSizes.Length != 1)
            throw UnsupportedException.Create(UnsupportedCode.MultidimensionalArray, $"The multidimensional array creation {creation.Syntax} is not supported.", CreationLocation);

        if (creation.Initializer is IArrayInitializerOperation Initializer)
        {
            WriteArrayDisplay(Creation, Type, [.. Initializer.ElementValues], CreationCounterpart, CreationLocation);
        }
        else
        {
            if (Type.ElementType is ITypeParameterSymbol)
                throw UnsupportedException.Create(UnsupportedCode.TypeParameterArrayCreation, $"The array creation {creation.Syntax} has a type parameter as its element type.", CreationLocation);

            Creation.Write("new", CreationCounterpart);
            Creation.WriteSpace();
            WriteType(Creation, Type.ElementType, CreationCounterpart, CreationLocation);
            Creation.Write("[", CreationCounterpart);
            WriteValue(Creation, creation.DimensionSizes[0]);
            Creation.Write("]", CreationCounterpart);
        }

        WriteCreationResult(writer, creation, Creation, Type);
    }

    // new <<elementType>>[<<count>>][<<elements>>]
    private void WriteArrayDisplay(DafnyWriter writer, IArrayTypeSymbol type, List<IOperation> elements, Counterpart counterpart, Location location)
    {
        writer.Write("new", counterpart);
        writer.WriteSpace();
        WriteType(writer, type.ElementType, counterpart, location);
        writer.WriteText($"[{elements.Count.ToString(CultureInfo.InvariantCulture)}]", counterpart);

        if (elements.Count == 0)
            return;

        bool IsAbandoned = false;

        writer.Write("[", counterpart);

        for (int i = 0; i < elements.Count; i++)
        {
            if (i > 0)
                writer.WriteText(", ", counterpart);

            IOperation Element = elements[i];

            WriteSibling(ref IsAbandoned, () => WriteValue(writer, Element));
        }

        writer.Write("]", counterpart);
        ThrowIfAbandoned(IsAbandoned);
    }

    // A creation is translated in place in a direct position, and hoisted into a temporary variable elsewhere, whose type cannot be null, even if the type of
    // the creation has no nullable annotation, as for the implicit creation of a params array.
    private void WriteCreationResult(DafnyWriter writer, IOperation creation, DafnyWriter fragment, ITypeSymbol type)
    {
        BodyContext Context = GetCurrentBody(creation);

        if (Context.DirectOperation == creation)
            writer.Append(fragment);
        else
            writer.Append(WriteValueTemporary(Context, fragment, type.WithNullableAnnotation(NullableAnnotation.NotAnnotated), Counterpart.Of(creation.Syntax), creation.Syntax.GetLocation()));
    }

    // A collection expression of an array type: an array display, or, with spread elements, the array created from the sequence of its parts.
    private void WriteCollectionExpression(DafnyWriter writer, ICollectionExpressionOperation collection)
    {
        CheckCollectionArguments(collection);

        Counterpart OpenCounterpart = collection.Syntax is CollectionExpressionSyntax Syntax ? Counterpart.Of(Syntax.OpenBracketToken) : Counterpart.Of(collection.Syntax);

        // A writable span is created over a new array, which has the elements of the collection expression.
        if (collection.Type is INamedTypeSymbol SpanType && TypeRules.IsWritableSpan(SpanType))
        {
            IArrayTypeSymbol ArrayType = GetSpanArrayType(collection, SpanType);

            WriteSpanOverNewArray(writer, collection, SpanType, ArrayType, TranslateArrayOfCollection(collection, ArrayType, OpenCounterpart), OpenCounterpart);
            return;
        }

        if (collection.Type is not IArrayTypeSymbol { Rank: 1 } Type)
        {
            WriteCollection(writer, collection, collection.Type, GetCollectionParts(collection), OpenCounterpart);
            return;
        }

        WriteCreationResult(writer, collection, TranslateArrayOfCollection(collection, Type, OpenCounterpart), Type);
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
            WriteArrayDisplay(Creation, type, [.. collection.Elements], counterpart, collection.Syntax.GetLocation());
            return Creation;
        }

        DafnyWriter Sequence = new();
        bool IsAbandoned = false;

        for (int i = 0; i < collection.Elements.Length; i++)
        {
            if (i > 0)
                Sequence.WriteText(" + ", counterpart);

            IOperation Element = collection.Elements[i];

            WriteSibling(ref IsAbandoned, () => WriteSequencePart(Sequence, Element, type.ElementType, counterpart));
        }

        ThrowIfAbandoned(IsAbandoned);
        return TranslateArrayFromSequence(collection, type, Sequence, counterpart);
    }

    // var <<temporary>>: seq<<<elementType>>> := <<sequence>>; then the creation new <<elementType>>[|<<temporary>>|](i requires 0 <= i < |<<temporary>>| => <<temporary>>[i]).
    private void WriteArrayFromSequence(DafnyWriter writer, IOperation creation, IArrayTypeSymbol type, DafnyWriter sequence, Counterpart counterpart)
        => WriteCreationResult(writer, creation, TranslateArrayFromSequence(creation, type, sequence, counterpart), type);

    private DafnyWriter TranslateArrayFromSequence(IOperation creation, IArrayTypeSymbol type, DafnyWriter sequence, Counterpart counterpart)
    {
        BodyContext Context = GetCurrentBody(creation);
        Location CreationLocation = creation.Syntax.GetLocation();
        string Temporary = Context.CreateTemporary();
        DafnyWriter Creation = new();

        WriteTemporary(Context, Temporary, p => WriteSequenceType(p, type.ElementType, counterpart, CreationLocation), sequence, counterpart);
        Creation.Write("new", counterpart);
        Creation.WriteSpace();
        WriteType(Creation, type.ElementType, counterpart, CreationLocation);
        Creation.WriteText($"[|{Temporary}|](i requires 0 <= i < |{Temporary}| => {Temporary}[i])", counterpart);
        return Creation;
    }

    private void WriteSequenceType(DafnyWriter writer, ITypeSymbol elementType, Counterpart counterpart, Location location)
    {
        writer.WriteText("seq<", counterpart);
        WriteType(writer, elementType, counterpart, location);
        writer.Write(">", counterpart);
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

        if (!TryWriteSequence(writer, Spread.Operand, SpreadCounterpart))
            throw UnsupportedException.Create(UnsupportedCode.SpreadElement, $"The source {Spread.Operand.Syntax} of a spread element is not an array, a framework collection or a LINQ chain.", Spread.Syntax.GetLocation());
    }
}
