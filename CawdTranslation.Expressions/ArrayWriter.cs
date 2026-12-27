namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates arrays, and the indices and the ranges of arrays, strings and spans (see the Arrays, and Ranges and Indices From the End sections of the specification).
/// </summary>
/// <param name="framework">The description of the CAWD framework.</param>
/// <param name="names">The names of the translation.</param>
/// <param name="types">Writes the types.</param>
/// <param name="hoister">Hoists the parts of expressions.</param>
/// <param name="recovery">Collects the unsupported features.</param>
/// <param name="state">The state of the translation of a body.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed class ArrayWriter(FrameworkDescription framework, DafnyNames names, TypeWriter types, ValueHoister hoister, ErrorRecovery recovery, TranslationState state, IValueWriter valueWriter)
{
    /// <summary>
    /// The name of the getter of the length of a string or a span.
    /// </summary>
    public const string LengthGetterName = "get_Length";

    /// <summary>
    /// The name of the getter of the indexer of a span.
    /// </summary>
    public const string ItemGetterName = "get_Item";

    private const string CharsName = "get_Chars";
    private const string SliceName = "Slice";
    private const string SubstringName = "Substring";

    /// <summary>
    /// Writes the length of an array, <c>ArrayLength(&lt;&lt;array&gt;&gt;)</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="property">The read of the property.</param>
    /// <exception cref="UnsupportedException">The property is another member of arrays.</exception>
    public void WriteArrayLength(DafnyWriter writer, IPropertyReferenceOperation property)
    {
        Counterpart LengthCounterpart = CounterpartRules.GetCallNameCounterpart(property.Syntax);

        if (property.Property.Name != MemberRules.LengthName || property.Instance is null)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedArrayMember, $"The member {property.Property.Name} of an array is not supported.", property.Syntax.GetLocation());

        writer.WriteText("ArrayLength(", LengthCounterpart);
        valueWriter.WriteValue(writer, property.Instance);
        writer.Write(")", LengthCounterpart);
    }

    /// <summary>
    /// Writes the access to an element of an array, <c>&lt;&lt;array&gt;&gt;[&lt;&lt;index&gt;&gt;]</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="element">The access.</param>
    /// <param name="array">The translated array, or <see langword="null"/> to translate that of the access.</param>
    /// <param name="index">The translated index, or <see langword="null"/> to translate that of the access.</param>
    /// <exception cref="UnsupportedException">The array or the index is not supported.</exception>
    public void WriteArrayElement(DafnyWriter writer, IArrayElementReferenceOperation element, DafnyWriter? array = null, DafnyWriter? index = null)
    {
        Counterpart Open = element.Syntax is ElementAccessExpressionSyntax Syntax ? Counterpart.Of(Syntax.ArgumentList.OpenBracketToken) : Counterpart.Of(element.Syntax);
        Counterpart Close = element.Syntax is ElementAccessExpressionSyntax Other ? Counterpart.Of(Other.ArgumentList.CloseBracketToken) : Counterpart.Of(element.Syntax);
        IOperation Index = element.Indices[0];

        if (index is null && (Index.Type is not ITypeSymbol IndexType || !TypeRules.IsIntegerType(IndexType)))
            throw UnsupportedException.Create(UnsupportedCode.RangeOrIndexFromEnd, $"The index {Index.Syntax} is a value of type System.Index or System.Range.", Index.Syntax.GetLocation());

        WriteTranslated(writer, array, element.ArrayReference);
        writer.Write("[", Open);
        WriteTranslated(writer, index, Index);
        writer.Write("]", Close);
    }

    // A part of an element access that may be translated already.
    private void WriteTranslated(DafnyWriter writer, DafnyWriter? translated, IOperation operation)
    {
        if (translated is null)
            valueWriter.WriteValue(writer, operation);
        else
            writer.Append(translated);
    }

    /// <summary>
    /// Translates the target of an assignment of an array element. The array and the index are hoisted if they are not parameters, local variables or constants, so that they are evaluated once and first.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="element">The access to the element.</param>
    /// <returns>The fragment.</returns>
    /// <exception cref="UnsupportedException">The array or the index is not supported.</exception>
    public DafnyWriter TranslateArrayElementTarget(BodyContext context, IArrayElementReferenceOperation element)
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

    /// <summary>
    /// Translates a part of the target of an assignment, which is hoisted if it is not a parameter, a local variable or a constant.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="part">The part.</param>
    /// <returns>The fragment.</returns>
    /// <exception cref="UnsupportedException">The part is not supported.</exception>
    public DafnyWriter TranslateTargetPart(BodyContext context, IOperation part)
    {
        if (part is IParameterReferenceOperation or ILocalReferenceOperation || part.ConstantValue.HasValue)
        {
            DafnyWriter Fragment = new();

            valueWriter.WriteValue(Fragment, part);
            return Fragment;
        }

        return hoister.WriteValueTemporary(context, hoister.TranslateValue(context, part, isDirect: true), OperationRules.GetDeclaredType(part), Counterpart.Of(part.Syntax), part.Syntax.GetLocation());
    }

    /// <summary>
    /// Writes the creation of an array, with its size or its elements.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="creation">The creation.</param>
    /// <exception cref="UnsupportedException">The array is not supported.</exception>
    public void WriteArrayCreation(DafnyWriter writer, IArrayCreationOperation creation)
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
            types.WriteType(Creation, Type.ElementType, CreationCounterpart, CreationLocation);
            Creation.Write("[", CreationCounterpart);
            valueWriter.WriteValue(Creation, creation.DimensionSizes[0]);
            Creation.Write("]", CreationCounterpart);
        }

        WriteCreationResult(writer, creation, Creation, Type);
    }

    /// <summary>
    /// Writes the creation of an array from its elements, <c>new &lt;&lt;elementType&gt;&gt;[&lt;&lt;count&gt;&gt;][&lt;&lt;elements&gt;&gt;]</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The type of the array.</param>
    /// <param name="elements">The elements.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    /// <param name="location">The location for errors.</param>
    /// <exception cref="UnsupportedException">The type of the elements, or an element, is not supported.</exception>
    public void WriteArrayDisplay(DafnyWriter writer, IArrayTypeSymbol type, List<IOperation> elements, Counterpart counterpart, Location location)
    {
        writer.Write("new", counterpart);
        writer.WriteSpace();
        types.WriteType(writer, type.ElementType, counterpart, location);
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

            recovery.WriteSibling(ref IsAbandoned, () => valueWriter.WriteValue(writer, Element));
        }

        writer.Write("]", counterpart);
        ErrorRecovery.ThrowIfAbandoned(IsAbandoned);
    }

    /// <summary>
    /// Writes a creation, in place in a direct position, and hoisted into a temporary variable elsewhere, whose type cannot be <see langword="null"/>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="creation">The creation.</param>
    /// <param name="fragment">The translated creation.</param>
    /// <param name="type">The type of the created object.</param>
    /// <exception cref="UnsupportedException">The type is not supported.</exception>
    /// <remarks>
    /// A creation is translated in place in a direct position, and hoisted into a temporary variable elsewhere, whose type cannot be null, even if the type of
    /// the creation has no nullable annotation, as for the implicit creation of a params array.
    /// </remarks>
    public void WriteCreationResult(DafnyWriter writer, IOperation creation, DafnyWriter fragment, ITypeSymbol type)
    {
        BodyContext Context = hoister.GetCurrentBody(creation);

        if (Context.DirectOperation == creation)
            writer.Append(fragment);
        else
            writer.Append(hoister.WriteValueTemporary(Context, fragment, type.WithNullableAnnotation(NullableAnnotation.NotAnnotated), Counterpart.Of(creation.Syntax), creation.Syntax.GetLocation()));
    }

    /// <summary>
    /// Translates the creation of an array from a sequence, which is assigned to a temporary variable first.
    /// </summary>
    /// <param name="creation">The creation.</param>
    /// <param name="type">The type of the array.</param>
    /// <param name="sequence">The translated sequence.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    /// <returns>The fragment.</returns>
    /// <exception cref="UnsupportedException">The type of the elements is not supported.</exception>
    public DafnyWriter TranslateArrayFromSequence(IOperation creation, IArrayTypeSymbol type, DafnyWriter sequence, Counterpart counterpart)
    {
        BodyContext Context = hoister.GetCurrentBody(creation);
        Location CreationLocation = creation.Syntax.GetLocation();
        string Temporary = Context.CreateTemporary();
        DafnyWriter Creation = new();

        BodyText.WriteTemporary(Context, Temporary, p => types.WriteSequenceType(p, type.ElementType, counterpart, CreationLocation), sequence, counterpart);
        Creation.Write("new", counterpart);
        Creation.WriteSpace();
        types.WriteType(Creation, type.ElementType, counterpart, CreationLocation);
        Creation.WriteText($"[|{Temporary}|](i requires 0 <= i < |{Temporary}| => {Temporary}[i])", counterpart);
        return Creation;
    }

    /// <summary>
    /// Writes the creation of an array from a sequence.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="creation">The creation.</param>
    /// <param name="type">The type of the array.</param>
    /// <param name="sequence">The translated sequence.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    /// <exception cref="UnsupportedException">The type of the elements is not supported.</exception>
    /// <remarks>
    /// var &lt;&lt;temporary&gt;&gt;: seq&lt;&lt;&lt;elementType&gt;&gt;&gt; := &lt;&lt;sequence&gt;&gt;; then the creation new &lt;&lt;elementType&gt;&gt;[|&lt;&lt;temporary&gt;&gt;|](i requires 0 &lt;= i &lt; |&lt;&lt;temporary&gt;&gt;| =&gt; &lt;&lt;temporary&gt;&gt;[i]).
    /// </remarks>
    public void WriteArrayFromSequence(DafnyWriter writer, IOperation creation, IArrayTypeSymbol type, DafnyWriter sequence, Counterpart counterpart)
        => WriteCreationResult(writer, creation, TranslateArrayFromSequence(creation, type, sequence, counterpart), type);

    /// <summary>
    /// Gets the name of a framework function of <see cref="string"/> or of a span: the length, the getter of the indexer, or a method whose parameters are integers.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="name">The name of the member.</param>
    /// <param name="parameterCount">The number of parameters.</param>
    /// <param name="location">The location for errors.</param>
    /// <returns>The name of the function.</returns>
    /// <exception cref="UnsupportedException">The framework doesn't declare the function.</exception>
    /// <remarks>
    /// The name of a framework function of System.String or of a span with a number of parameters: get_Length, the getter of the indexer, or a method whose
    /// parameters are integers.
    /// </remarks>
    public string GetIndexedFunctionName(INamedTypeSymbol type, string name, int parameterCount, Location location)
    {
        IMethodSymbol? Function = name == LengthGetterName
            ? type.GetMembers(MemberRules.LengthName).OfType<IPropertySymbol>().FirstOrDefault()?.GetMethod
            : name is CharsName or ItemGetterName
                ? type.GetMembers().OfType<IPropertySymbol>().FirstOrDefault(p => p.IsIndexer)?.GetMethod
                : type.GetMembers(name).OfType<IMethodSymbol>().FirstOrDefault(p => p.Parameters.Length == parameterCount && p.Parameters.All(q => q.Type.SpecialType == SpecialType.System_Int32));

        return Function is not null && framework.IsFunction(Function, out _)
            ? names.GetName(IdentifierKind.Method, Identifiers.GetSignature(names.GetRootMethod(Function.OriginalDefinition)), Function.Name, location)
            : throw UnsupportedException.Create(UnsupportedCode.RangeOrIndexFromEnd, $"The index or the range needs the framework function {name} of {type.ContainingNamespace.ToDisplayString()}.{type.Name}.", location);
    }

    /// <summary>
    /// Writes the access to an element of an array with an index from the end, or the creation of an array from a range.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="element">The access.</param>
    /// <exception cref="UnsupportedException">The index or the range is not supported.</exception>
    /// <remarks>
    /// &lt;&lt;array&gt;&gt;[(&lt;&lt;length&gt;&gt; - &lt;&lt;k&gt;&gt;)], or the creation of an array from the slice of a range.
    /// </remarks>
    public void WriteArrayIndexOrRange(DafnyWriter writer, IArrayElementReferenceOperation element)
    {
        IOperation Index = element.Indices[0];
        Counterpart IndexCounterpart = Counterpart.Of(Index.Syntax);
        Location ElementLocation = element.Syntax.GetLocation();
        ITypeSymbol ArrayType = OperationRules.GetDeclaredType(element.ArrayReference);
        DafnyWriter Receiver = TranslateIndexedReceiver(element.ArrayReference, ElementLocation);

        void Length(DafnyWriter p)
        {
            WriteLengthOf(p, Receiver, ArrayType, IndexCounterpart, ElementLocation);
        }

        if (Index is not IRangeOperation Range)
        {
            DafnyWriter Value = new();

            WriteIndex(Value, Index, Length, IndexCounterpart);
            WriteArrayElement(writer, element, Receiver, Value);
            return;
        }

        BodyContext Context = hoister.GetCurrentBody(element);
        ITypeSymbol ElementType = ((IArrayTypeSymbol)ArrayType).ElementType;
        DafnyWriter Slice = new();

        Slice.Append(Receiver);
        Slice.Write("[", IndexCounterpart);
        WriteRangeBound(Slice, Range.LeftOperand, Length, "0", IndexCounterpart);
        Slice.WriteText("..", IndexCounterpart);
        WriteRangeBound(Slice, Range.RightOperand, Length, null, IndexCounterpart);
        Slice.Write("]", IndexCounterpart);

        string Temporary = Context.CreateTemporary();
        DafnyWriter Creation = new();

        BodyText.WriteTemporary(Context, Temporary, p => types.WriteSequenceType(p, ElementType, IndexCounterpart, ElementLocation), Slice, IndexCounterpart);
        Creation.Write("new", IndexCounterpart);
        Creation.WriteSpace();
        types.WriteType(Creation, ElementType, IndexCounterpart, ElementLocation);
        Creation.WriteText($"[|{Temporary}|](i requires 0 <= i < |{Temporary}| => {Temporary}[i])", IndexCounterpart);
        WriteCreationResult(writer, element, Creation, ArrayType);
    }

    /// <summary>
    /// Writes the access to a string or a span with an index from the end or a range.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="indexer">The access.</param>
    /// <exception cref="UnsupportedException">The index or the range is not supported.</exception>
    /// <remarks>
    /// &lt;&lt;string&gt;&gt;.&lt;&lt;#chars&gt;&gt;((&lt;&lt;length&gt;&gt; - &lt;&lt;k&gt;&gt;)) for ^k, and the call of Substring for a range. A span has get_Item and Slice instead.
    /// </remarks>
    public void WriteImplicitIndexer(DafnyWriter writer, IImplicitIndexerReferenceOperation indexer)
    {
        Location IndexerLocation = indexer.Syntax.GetLocation();
        ITypeSymbol Type = OperationRules.GetDeclaredType(indexer.Instance);
        Counterpart IndexCounterpart = Counterpart.Of(indexer.Argument.Syntax);

        if (Type is not INamedTypeSymbol IndexedType || (IndexedType.SpecialType != SpecialType.System_String && !TypeRules.IsSpan(IndexedType)))
            throw UnsupportedException.Create(UnsupportedCode.RangeOrIndexFromEnd, $"The index or the range of {indexer.Syntax} is applied to a type other than an array, a string or a span.", IndexerLocation);

        bool IsSpanIndexed = TypeRules.IsSpan(IndexedType);
        string ElementName = IsSpanIndexed ? ItemGetterName : CharsName;
        string RangeName = IsSpanIndexed ? SliceName : SubstringName;

        DafnyWriter Receiver = TranslateIndexedReceiver(indexer.Instance, IndexerLocation);

        void Length(DafnyWriter p)
        {
            WriteLengthOf(p, Receiver, Type, IndexCounterpart, IndexerLocation);
        }

        writer.Append(Receiver);
        writer.Write(".", IndexCounterpart);

        if (indexer.Argument is not IRangeOperation Range)
        {
            writer.Write(GetIndexedFunctionName(IndexedType, ElementName, 1, IndexerLocation), IndexCounterpart);
            writer.Write("(", IndexCounterpart);
            WriteIndex(writer, indexer.Argument, Length, IndexCounterpart);
            writer.Write(")", IndexCounterpart);
            return;
        }

        DafnyWriter Start = new();
        WriteRangeBound(Start, Range.LeftOperand, Length, "0", IndexCounterpart);

        if (Range.RightOperand is null)
        {
            writer.Write(GetIndexedFunctionName(IndexedType, RangeName, 1, IndexerLocation), IndexCounterpart);
            writer.Write("(", IndexCounterpart);
            writer.Append(Start);
            writer.Write(")", IndexCounterpart);
            return;
        }

        writer.Write(GetIndexedFunctionName(IndexedType, RangeName, 2, IndexerLocation), IndexCounterpart);
        writer.Write("(", IndexCounterpart);
        writer.Append(Start);
        writer.WriteText(", (", IndexCounterpart);
        WriteIndex(writer, Range.RightOperand, Length, IndexCounterpart);
        writer.WriteText(" - ", IndexCounterpart);
        writer.Append(Start);
        writer.WriteText("))", IndexCounterpart);
    }

    // The receiver of an index from the end or a range is used several times: it is evaluated into a temporary variable if it is not a local variable, a
    // parameter or a constant.
    private DafnyWriter TranslateIndexedReceiver(IOperation receiver, Location location)
    {
        DafnyWriter Value = new();
        valueWriter.WriteValue(Value, receiver);

        // In a lambda that computes a value, a condition or the expression of a function, nothing is hoisted: the receiver is an expression without effect, and
        // writing it several times is equivalent to evaluating it once.
        bool IsInExpression = !state.IsHoistingPossible;

        return IsInExpression || receiver is ILocalReferenceOperation or IParameterReferenceOperation || receiver.ConstantValue.HasValue
            ? Value
            : hoister.WriteValueTemporary(hoister.GetCurrentBody(receiver), Value, OperationRules.GetDeclaredType(receiver), Counterpart.Of(receiver.Syntax), location);
    }

    // ArrayLength(<<receiver>>) for an array, and the call of the framework function get_Length for a string or a span.
    private void WriteLengthOf(DafnyWriter writer, DafnyWriter receiver, ITypeSymbol type, Counterpart counterpart, Location location)
    {
        if (type is IArrayTypeSymbol)
        {
            writer.WriteText("ArrayLength(", counterpart);
            writer.Append(receiver);
            writer.Write(")", counterpart);
            return;
        }

        writer.Append(receiver);
        writer.Write(".", counterpart);
        writer.Write(GetIndexedFunctionName((INamedTypeSymbol)type, LengthGetterName, 0, location), counterpart);
        writer.WriteText("()", counterpart);
    }

    // A bound of a range: the omitted value, the index, or (<<length>> - <<k>>) for ^k.
    private void WriteRangeBound(DafnyWriter writer, IOperation? bound, Action<DafnyWriter> length, string? omitted, Counterpart counterpart)
    {
        if (bound is not null)
            WriteIndex(writer, bound, length, counterpart);
        else if (omitted is not null)
            writer.Write(omitted, counterpart);
        else
            length(writer);
    }

    // An index: (<<length>> - <<k>>) for ^k, and the value otherwise. A value of type System.Index is not supported.
    private void WriteIndex(DafnyWriter writer, IOperation index, Action<DafnyWriter> length, Counterpart counterpart)
    {
        if (index is IUnaryOperation { OperatorKind: UnaryOperatorKind.Hat } Hat)
        {
            writer.Write("(", counterpart);
            length(writer);
            writer.WriteText(" - ", counterpart);
            valueWriter.WriteValue(writer, Hat.Operand);
            writer.Write(")", counterpart);
            return;
        }

        IOperation Value = OperationRules.StripImplicitConversion(index);

        if (Value.Type is not ITypeSymbol Type || !TypeRules.IsIntegerType(Type))
            throw UnsupportedException.Create(UnsupportedCode.RangeOrIndexFromEnd, $"The index {index.Syntax} is a value of type System.Index or System.Range.", index.Syntax.GetLocation());

        valueWriter.WriteValue(writer, Value);
    }
}
