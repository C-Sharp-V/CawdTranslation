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
/// Translates the creations of collections from collection expressions and LINQ calls (see the Collection Expressions section of the specification).
/// </summary>
/// <param name="framework">The description of the CAWD framework.</param>
/// <param name="names">The names of the translation.</param>
/// <param name="members">Resolves the members.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="types">Writes the types.</param>
/// <param name="hoister">Hoists the parts of expressions.</param>
/// <param name="conversions">Writes conversions.</param>
/// <param name="parts">Writes the parts of calls.</param>
/// <param name="recovery">Collects the unsupported features.</param>
/// <param name="dependencies">Records the types that the translated code depends on.</param>
/// <param name="sequences">Translates sequences and LINQ calls.</param>
/// <param name="arrays">Translates arrays, indices and ranges.</param>
/// <param name="spans">Translates spans.</param>
/// <param name="argumentLists">Translates the receivers, the type arguments and the arguments of calls.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed class CollectionWriter(FrameworkDescription framework, DafnyNames names, MemberResolver members, MethodAnalysis analysis, TypeWriter types, ValueHoister hoister, ConversionWriter conversions, CallParts parts, ErrorRecovery recovery, DependencyTracker dependencies, SequenceWriter sequences, ArrayWriter arrays, SpanWriter spans, ArgumentWriter argumentLists, IValueWriter valueWriter)
{
    /// <summary>
    /// The name of the method of the model of an immutable array that converts it to a read-only list.
    /// </summary>
    public const string ToReadOnlyListName = "ToReadOnlyList";

    private const string FromElementsName = "FromElements";
    private const string AddName = "Add";

    /// <summary>
    /// Writes a collection expression: an array, a span, or a collection of a class or of a structure.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="collection">The collection expression.</param>
    /// <exception cref="UnsupportedException">The type of the collection, or an element, is not supported.</exception>
    /// <remarks>
    /// A collection expression of an array type: an array display, or, with spread elements, the array created from the sequence of its parts.
    /// </remarks>
    public void WriteCollectionExpression(DafnyWriter writer, ICollectionExpressionOperation collection)
    {
        CheckCollectionArguments(collection);

        Counterpart OpenCounterpart = collection.Syntax is CollectionExpressionSyntax Syntax ? Counterpart.Of(Syntax.OpenBracketToken) : Counterpart.Of(collection.Syntax);

        // A writable span is created over a new array, which has the elements of the collection expression.
        if (collection.Type is INamedTypeSymbol SpanType && TypeRules.IsWritableSpan(SpanType))
        {
            IArrayTypeSymbol ArrayType = spans.GetSpanArrayType(collection, SpanType);

            spans.WriteSpanOverNewArray(writer, collection, SpanType, ArrayType, TranslateArrayOfCollection(collection, ArrayType, OpenCounterpart), OpenCounterpart);
            return;
        }

        if (collection.Type is not IArrayTypeSymbol { Rank: 1 } Type)
        {
            WriteCollection(writer, collection, collection.Type, GetCollectionParts(collection), OpenCounterpart);
            return;
        }

        arrays.WriteCreationResult(writer, collection, TranslateArrayOfCollection(collection, Type, OpenCounterpart), Type);
    }

    /// <summary>
    /// Writes a LINQ query or a materialization, where a value is expected.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="invocation">The call.</param>
    /// <exception cref="UnsupportedException">The call is a chain used as a value, or is not supported.</exception>
    /// <remarks>
    /// A query or a materialization, written where a value is expected. A chain is translated only as the source of another call, a spread element or the
    /// collection of a foreach statement.
    /// </remarks>
    public void WriteLinqCall(DafnyWriter writer, IInvocationOperation invocation)
    {
        string Name = invocation.TargetMethod.Name;
        Location CallLocation = invocation.Syntax.GetLocation();

        LinqRules.CheckLinqCall(invocation);

        if (LinqRules.ChainNames.Contains(Name))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall, $"The LINQ chain {invocation.Syntax} is not consumed in the expression where it is written.", CallLocation);

        if (LinqRules.QueryNames.Contains(Name))
        {
            sequences.WriteLinqQuery(writer, invocation);
            return;
        }

        if (invocation.Type is not IArrayTypeSymbol ArrayType)
        {
            IOperation Source = LinqRules.GetRequiredLinqArgument(invocation, 0);

            WriteCollection(writer, invocation, invocation.Type, [(Source, true, Counterpart.Of(Source.Syntax))], LinqRules.GetLinqCounterpart(invocation));
            return;
        }

        DafnyWriter Sequence = sequences.TranslateLinqSource(invocation);

        arrays.WriteArrayFromSequence(writer, invocation, ArrayType, Sequence, LinqRules.GetLinqCounterpart(invocation));
    }

    /// <summary>
    /// Writes the call of an <c>Add</c> method as an expression statement.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="method">The method.</param>
    /// <param name="returnType">The return type of the call.</param>
    /// <param name="call">The translated call.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    public void WriteAddStatement(BodyContext context, IMethodSymbol method, ITypeSymbol returnType, DafnyWriter call, Counterpart counterpart)
    {
        if (analysis.CanThrow(method))
        {
            _ = parts.WriteThrowingCall(context, method.ReturnsVoid ? null : returnType, call, counterpart);
            return;
        }

        context.Checks?.WriteCallCheck(counterpart);

        if (!method.ReturnsVoid)
            context.Writer.WriteText("var _ := ", counterpart);

        context.Writer.Append(call);
        BodyText.EndStatement(context.Writer, counterpart);
    }

    private void WriteCollection(DafnyWriter writer, IOperation creation, ITypeSymbol? type, List<(IOperation Value, bool IsSpread, Counterpart Counterpart)> partList, Counterpart counterpart)
    {
        if (type is INamedTypeSymbol { TypeKind: TypeKind.Struct } Structure && sequences.IsFrameworkCollection(Structure))
        {
            WriteStructureCollection(writer, creation, Structure, partList, counterpart);
            return;
        }

        if (type is INamedTypeSymbol { TypeKind: TypeKind.Class } Class)
        {
            WriteClassCollection(writer, creation, Class, partList, counterpart);
            return;
        }

        throw UnsupportedException.Create(UnsupportedCode.UnsupportedCollectionExpression, $"The collection {creation.Syntax} is not of an array type, a class with an Add method, or a framework collection that is a readonly structure.", creation.Syntax.GetLocation());
    }

    // The parts of a collection expression. A spread element whose elements need a conversion other than an identity or a reference conversion is not supported.
    private List<(IOperation Value, bool IsSpread, Counterpart Counterpart)> GetCollectionParts(ICollectionExpressionOperation collection)
    {
        List<(IOperation Value, bool IsSpread, Counterpart Counterpart)> PartList = [];

        foreach (IOperation Element in collection.Elements)
        {
            if (Element is not ISpreadOperation Spread)
            {
                PartList.Add((Element, false, Counterpart.Of(Element.Syntax)));
                continue;
            }

            CheckSpreadConversion(Spread, collection.Type is ITypeSymbol CollectionType ? TypeRules.GetEnumerableElementType(CollectionType) : null);
            PartList.Add((Spread.Operand, true, Spread.Syntax is SpreadElementSyntax Syntax ? Counterpart.Of(Syntax.OperatorToken) : Counterpart.Of(Spread.Syntax)));
        }

        return PartList;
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
            arrays.WriteArrayDisplay(Creation, type, [.. collection.Elements], counterpart, collection.Syntax.GetLocation());
            return Creation;
        }

        DafnyWriter Sequence = new();
        bool IsAbandoned = false;

        for (int i = 0; i < collection.Elements.Length; i++)
        {
            if (i > 0)
                Sequence.WriteText(" + ", counterpart);

            IOperation Element = collection.Elements[i];

            recovery.WriteSibling(ref IsAbandoned, () => WriteSequencePart(Sequence, Element, type.ElementType, counterpart));
        }

        ErrorRecovery.ThrowIfAbandoned(IsAbandoned);
        return arrays.TranslateArrayFromSequence(collection, type, Sequence, counterpart);
    }

    /// <summary>
    /// Writes the conversion of an immutable array to <c>IReadOnlyList&lt;T&gt;</c> or <c>IReadOnlyCollection&lt;T&gt;</c>, a call of a framework method that is hoisted:
    /// <c>&lt;&lt;#structure&gt;&gt;&lt;&lt;typeArguments&gt;&gt;.ToReadOnlyList(&lt;&lt;value&gt;&gt;)</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="conversion">The conversion.</param>
    /// <param name="source">The type of the array.</param>
    /// <param name="destination">The type of the interface.</param>
    /// <exception cref="UnsupportedException">The value or a type is not supported.</exception>
    /// <exception cref="InvalidOperationException">The conversion is outside a body.</exception>
    public void WriteStructureConversion(DafnyWriter writer, IConversionOperation conversion, INamedTypeSymbol source, ITypeSymbol destination)
    {
        BodyContext Context = hoister.GetCurrentBody(conversion);
        Counterpart ValueCounterpart = Counterpart.Of(conversion.Operand.Syntax);
        Location ValueLocation = conversion.Operand.Syntax.GetLocation();
        DafnyWriter Call = new();

        parts.WriteStaticPrefix(Call, source, ValueCounterpart, ValueLocation);
        Call.WriteText($"{ToReadOnlyListName}(", ValueCounterpart);
        valueWriter.WriteValue(Call, conversion.Operand);
        Call.Write(")", ValueCounterpart);
        writer.Append(hoister.WriteValueTemporary(Context, Call, destination.WithNullableAnnotation(NullableAnnotation.NotAnnotated), ValueCounterpart, ValueLocation));
    }

    // <<#structure>><<typeArguments>>.FromElements(<<part1>> + ... + <<partN>>), or FromElements([]) for an empty collection. A structure is a value, so this
    // is not a creation, and it is translated in place.
    private void WriteStructureCollection(DafnyWriter writer, IOperation creation, INamedTypeSymbol type, List<(IOperation Value, bool IsSpread, Counterpart Counterpart)> partList, Counterpart counterpart)
    {
        Location CreationLocation = creation.Syntax.GetLocation();

        parts.WriteStaticPrefix(writer, type, counterpart, CreationLocation);
        writer.WriteText($"{FromElementsName}(", counterpart);

        if (partList.Count == 0)
            writer.WriteText("[]", counterpart);

        for (int i = 0; i < partList.Count; i++)
        {
            if (i > 0)
                writer.WriteText(" + ", counterpart);

            (IOperation Value, bool IsSpread, Counterpart PartCounterpart) = partList[i];

            if (!IsSpread)
            {
                writer.Write("[", counterpart);
                valueWriter.WriteValue(writer, Value);
                writer.Write("]", counterpart);
            }
            else if (!sequences.TryWriteSequence(writer, Value, PartCounterpart))
            {
                throw UnsupportedException.Create(UnsupportedCode.SpreadElement, $"The source {Value.Syntax} of a spread element is not an array, a framework collection or a LINQ chain.", Value.Syntax.GetLocation());
            }
        }

        writer.Write(")", counterpart);
    }

    // The collection is created into a temporary variable with its parameterless constructor, then Add is called for each element, and for each element of the
    // sources of the spread elements, as in a foreach statement.
    private void WriteClassCollection(DafnyWriter writer, IOperation creation, INamedTypeSymbol type, List<(IOperation Value, bool IsSpread, Counterpart Counterpart)> partList, Counterpart counterpart)
    {
        BodyContext Context = hoister.GetCurrentBody(creation);
        Location CreationLocation = creation.Syntax.GetLocation();
        IMethodSymbol? Constructor = type.InstanceConstructors.FirstOrDefault(p => p.Parameters.IsEmpty);

        if (Constructor is null || FindAddMethod(type) is not IMethodSymbol Add)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedCollectionExpression, $"The collection {creation.Syntax} is of the class {type.ToDisplayString()}, which doesn't have a parameterless constructor and an Add method.", CreationLocation);

        if (type.DeclaringSyntaxReferences.IsEmpty && (!framework.TryGetType(type.OriginalDefinition, out _) || !framework.IsDeclaredMethod(Constructor.OriginalDefinition)))
            throw UnsupportedException.Create(UnsupportedCode.SymbolWithoutSource, $"The constructor {Constructor.ToDisplayString()} has no source, and is not declared in the CAWD framework.", CreationLocation, Constructor);

        DafnyWriter Creation = new();

        dependencies.RequireType(type);
        Creation.Write("new", counterpart);
        Creation.WriteSpace();
        Creation.Write(names.GetTypeName(type, IdentifierKind.Class, CreationLocation), counterpart);
        types.WriteTypeArguments(Creation, type, counterpart, CreationLocation);
        Creation.Write(".", counterpart);
        Creation.Write(names.GetName(IdentifierKind.Constructor, Identifiers.GetMemberId(Constructor.OriginalDefinition), type.Name, CreationLocation), counterpart);
        Creation.WriteText("()", counterpart);
        Context.Checks?.WriteCallCheck(counterpart);

        DafnyWriter Temporary = hoister.WriteValueTemporary(Context, Creation, type.WithNullableAnnotation(NullableAnnotation.NotAnnotated), counterpart, CreationLocation);

        foreach ((IOperation Value, bool IsSpread, Counterpart PartCounterpart) in partList)
        {
            if (IsSpread)
            {
                WriteSpreadAdds(Context, Temporary, Add, Value, PartCounterpart);
                continue;
            }

            DafnyWriter Element = new();

            valueWriter.WriteValue(Element, Value);
            WriteAdd(Context, Temporary, Add, Element, PartCounterpart, Value.Syntax.GetLocation());
        }

        writer.Append(Temporary);
    }

    // [<<element>>] for an element, <<source>>[..] for a spread array, and <<source>>.Elements() for a spread framework collection.
    private void WriteSequencePart(DafnyWriter writer, IOperation element, ITypeSymbol elementType, Counterpart counterpart)
    {
        if (element is not ISpreadOperation Spread)
        {
            writer.Write("[", counterpart);
            valueWriter.WriteValue(writer, element);
            writer.Write("]", counterpart);
            return;
        }

        CheckSpreadConversion(Spread, elementType);

        Counterpart SpreadCounterpart = Spread.Syntax is SpreadElementSyntax Syntax ? Counterpart.Of(Syntax.OperatorToken) : Counterpart.Of(Spread.Syntax);

        if (!sequences.TryWriteSequence(writer, Spread.Operand, SpreadCounterpart))
            throw UnsupportedException.Create(UnsupportedCode.SpreadElement, $"The source {Spread.Operand.Syntax} of a spread element is not an array, a framework collection or a LINQ chain.", Spread.Syntax.GetLocation());
    }

    // The elements of a spread element are added to the collection as they are: their conversion to the element type of the collection must be an identity, or a
    // reference conversion to a base that their type follows.
    private void CheckSpreadConversion(ISpreadOperation spread, ITypeSymbol? collectionElementType)
    {
        Location SpreadLocation = spread.Syntax.GetLocation();

        if (!spread.ElementConversion.IsIdentity && !spread.ElementConversion.IsReference)
            throw UnsupportedException.Create(UnsupportedCode.SpreadElement, $"The elements of the spread element {spread.Syntax} are converted to the element type of the collection.", SpreadLocation);

        if (spread.ElementConversion.IsReference && spread.ElementType is ITypeSymbol SpreadType && collectionElementType is not null)
            conversions.CheckFollowedBase(collectionElementType, SpreadType, $"The spread element {spread.Syntax}", SpreadLocation);
    }

    // The instance Add method with one parameter of the element type of the class, declared by the class or a base class.
    private static IMethodSymbol? FindAddMethod(INamedTypeSymbol type)
    {
        if (TypeRules.GetEnumerableElementType(type) is not ITypeSymbol ElementType)
            return null;

        for (INamedTypeSymbol? Current = type; Current is not null; Current = Current.BaseType)
        {
            IMethodSymbol? Add = Current.GetMembers(AddName).OfType<IMethodSymbol>().FirstOrDefault(p => !p.IsStatic && p.Parameters.Length == 1 && p.Parameters[0].Type.Equals(ElementType, SymbolEqualityComparer.Default));

            if (Add is not null)
                return Add;
        }

        return null;
    }

    // The statement foreach (var <<item>> in <<source>>) <<temporary>>.Add(<<item>>);, as specified for a foreach statement, where the iteration variable is a
    // temporary variable.
    private void WriteSpreadAdds(BodyContext context, DafnyWriter temporary, IMethodSymbol add, IOperation source, Counterpart counterpart)
    {
        DafnyWriter Writer = context.Writer;
        IOperation Source = OperationRules.StripImplicitConversion(source);
        ITypeSymbol SourceType = OperationRules.GetDeclaredType(Source);
        Location SourceLocation = source.Syntax.GetLocation();
        bool IsArray = SourceType is IArrayTypeSymbol { Rank: 1 };
        ITypeSymbol ElementType = (LinqRules.IsLinqChain(Source) ? TypeRules.GetEnumerableElementType(Source.Type ?? SourceType) : TypeRules.GetEnumerableElementType(SourceType)) ?? add.Parameters[0].Type;
        string Suffix = (++context.ForeachCount).ToString(CultureInfo.InvariantCulture);
        string Sequence = $"q_{Suffix}";
        string Index = $"j_{Suffix}";
        DafnyWriter Value = new();

        if (IsArray)
            valueWriter.WriteValue(Value, Source);
        else if (!sequences.TryWriteSequence(Value, Source, counterpart))
            throw UnsupportedException.Create(UnsupportedCode.SpreadElement, $"The source {source.Syntax} of a spread element is not an array, a framework collection or a LINQ chain.", SourceLocation);

        Writer.Write("{", counterpart);
        Writer.WriteLine();
        Writer.Indent();
        Writer.WriteText($"var {Sequence}: ", counterpart);

        if (IsArray)
            types.WriteType(Writer, SourceType, counterpart, SourceLocation);
        else
            types.WriteSequenceType(Writer, ElementType, counterpart, SourceLocation);

        Writer.WriteText(" := ", counterpart);
        Writer.Append(Value);
        Writer.Write(";", counterpart);
        Writer.WriteLine();
        Writer.WriteText($"var {Index}: int := 0;", counterpart);
        Writer.WriteLine();
        Writer.WriteText(IsArray ? $"while {Index} < ArrayLength({Sequence}) as int" : $"while {Index} < |{Sequence}|", counterpart);
        Writer.WriteLine();
        BodyText.WriteInBlock(Writer, counterpart, () =>
        {
            string Item = context.CreateTemporary();
            DafnyWriter ItemValue = new();

            Writer.WriteText($"var {Item}: ", counterpart);
            types.WriteType(Writer, ElementType, counterpart, SourceLocation);
            Writer.WriteText($" := {Sequence}[{Index}];", counterpart);
            Writer.WriteLine();
            Writer.WriteText($"{Index} := {Index} + 1;", counterpart);
            Writer.WriteLine();
            ItemValue.WriteText(Item, counterpart);
            WriteAdd(context, temporary, add, ItemValue, counterpart, SourceLocation);
        });
        Writer.Unindent();
        Writer.Write("}", counterpart);
        Writer.WriteLine();
    }

    // <<temporary>>.<<#add>>(<<element>>);, as an expression statement.
    private void WriteAdd(BodyContext context, DafnyWriter temporary, IMethodSymbol add, DafnyWriter element, Counterpart counterpart, Location location)
    {
        IMethodSymbol Method = members.ResolveMember(add, location);
        DafnyWriter Call = new();

        Call.Append(temporary);
        Call.Write(".", counterpart);
        Call.Write(names.GetName(IdentifierKind.Method, Identifiers.GetSignature(names.GetRootMethod(add.OriginalDefinition)), add.Name, location), counterpart);
        argumentLists.WriteAccessorTypeArguments(Call, add, counterpart, location);
        Call.Write("(", counterpart);
        Call.Append(element);
        Call.Write(")", counterpart);
        WriteAddStatement(context, Method, add.ReturnType, Call, counterpart);
    }
}
