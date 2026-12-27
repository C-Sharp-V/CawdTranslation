namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates the values of <see cref="System.ReadOnlySpan{T}"/> and <see cref="System.Span{T}"/>, the only supported ref structs (see the Spans section of the specification).
/// </summary>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="names">The names of the translation.</param>
/// <param name="types">Writes the types.</param>
/// <param name="hoister">Hoists the parts of expressions.</param>
/// <param name="dependencies">Records the types that the translated code depends on.</param>
/// <param name="arrays">Translates arrays, and the indices and the ranges of arrays, strings and spans.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed class SpanWriter(SourceCompilations sources, DafnyNames names, TypeWriter types, ValueHoister hoister, DependencyTracker dependencies, ArrayWriter arrays, IValueWriter valueWriter)
{
    /// <summary>
    /// The name of the method of the model that assigns an element of a writable span.
    /// </summary>
    public const string SetItemName = "SetItem";

    private const string FromArrayName = "FromArray";
    private const string FromStringName = "FromString";
    private const string AsReadOnlyName = "AsReadOnly";

    /// <summary>
    /// Gets the fixed names that the model of <see cref="System.ReadOnlySpan{T}"/> declares in addition to its members.
    /// </summary>
    public static ImmutableArray<string> SpanModelNames { get; } = ["Valid", "Objects", FromArrayName, FromStringName];

    /// <summary>
    /// Gets the fixed names that the model of <see cref="System.Span{T}"/> declares in addition to its members.
    /// </summary>
    public static ImmutableArray<string> WritableSpanModelNames { get; } = ["Valid", "Objects", FromArrayName, AsReadOnlyName, SetItemName];

    /// <summary>
    /// Gets whether a parameter of a span type has the <see langword="scoped"/> modifier, which only restricts where C# lets the span escape.
    /// </summary>
    /// <param name="parameter">The parameter.</param>
    /// <returns><see langword="true"/> if the parameter has the modifier; otherwise, <see langword="false"/>.</returns>
    public static bool IsScopedSpan(IParameterSymbol parameter)
        => parameter.ScopedKind == ScopedKind.ScopedValue && TypeRules.IsSpan(parameter.Type);

    /// <summary>
    /// Gets whether a conversion is an implicit span conversion of C# 14, from an array, a string or another span, without a user-defined operator.
    /// </summary>
    /// <param name="conversion">The conversion.</param>
    /// <returns><see langword="true"/> if the conversion is a span conversion; otherwise, <see langword="false"/>.</returns>
    public static bool IsSpanConversion(IConversionOperation conversion)
        => conversion.GetConversion().IsSpan;

    /// <summary>
    /// Writes a <see langword="stackalloc"/> expression: the span over a new array.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="stackAlloc">The expression, whose operations are the length, followed by the elements of the initializer, if any.</param>
    /// <exception cref="UnsupportedException">The type of the elements, or an element, is not supported.</exception>
    /// <remarks>
    /// The span over a new array: new &lt;&lt;elementType&gt;&gt;[&lt;&lt;length&gt;&gt;], or the array display of the elements of the initializer, whose length C# requires to be that
    /// of the initializer. The operations of the expression are the length, followed by the elements of the initializer, if any.
    /// </remarks>
    public void WriteStackAlloc(DafnyWriter writer, IOperation stackAlloc)
    {
        INamedTypeSymbol SpanType = stackAlloc.Type as INamedTypeSymbol ?? throw new InvalidOperationException($"The expression {stackAlloc.Syntax} has no span type.");
        IArrayTypeSymbol ArrayType = GetSpanArrayType(stackAlloc, SpanType);
        Counterpart StackAllocCounterpart = Counterpart.Of(stackAlloc.Syntax);
        Location StackAllocLocation = stackAlloc.Syntax.GetLocation();
        List<IOperation> PartList = [.. stackAlloc.ChildOperations];
        bool HasInitializer = stackAlloc.Syntax is ImplicitStackAllocArrayCreationExpressionSyntax or StackAllocArrayCreationExpressionSyntax { Initializer: not null };
        DafnyWriter Creation = new();

        if (HasInitializer)
        {
            arrays.WriteArrayDisplay(Creation, ArrayType, [.. PartList.Skip(1)], StackAllocCounterpart, StackAllocLocation);
        }
        else
        {
            if (ArrayType.ElementType is ITypeParameterSymbol)
                throw UnsupportedException.Create(UnsupportedCode.TypeParameterArrayCreation, $"The stackalloc expression {stackAlloc.Syntax} has a type parameter as its element type.", StackAllocLocation);

            Creation.Write("new", StackAllocCounterpart);
            Creation.WriteSpace();
            types.WriteType(Creation, ArrayType.ElementType, StackAllocCounterpart, StackAllocLocation);
            Creation.Write("[", StackAllocCounterpart);
            valueWriter.WriteValue(Creation, PartList[0]);
            Creation.Write("]", StackAllocCounterpart);
        }

        WriteSpanOverNewArray(writer, stackAlloc, SpanType, ArrayType, Creation, StackAllocCounterpart);
    }

    /// <summary>
    /// Gets the type of the array whose elements a writable span views.
    /// </summary>
    /// <param name="operation">The expression that creates the span.</param>
    /// <param name="spanType">The type of the span.</param>
    /// <returns>The type of the array.</returns>
    public IArrayTypeSymbol GetSpanArrayType(IOperation operation, INamedTypeSymbol spanType)
    {
        Compilation Compilation = operation.SemanticModel?.Compilation ?? sources.GetCompilation(operation.Syntax.SyntaxTree);

        return Compilation.CreateArrayTypeSymbol(spanType.TypeArguments[0]);
    }

    /// <summary>
    /// Writes a span over a new array, created into a temporary variable, as a creation that is hoisted.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="creation">The creation.</param>
    /// <param name="spanType">The type of the span.</param>
    /// <param name="arrayType">The type of the array.</param>
    /// <param name="arrayCreation">The translated creation of the array.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    /// <exception cref="UnsupportedException">The type of the elements is not supported.</exception>
    /// <remarks>
    /// &lt;&lt;#name&gt;&gt;&lt;&lt;&lt;elementType&gt;&gt;&gt;.FromArray(&lt;&lt;array&gt;&gt;), with the array created into a temporary variable, as a creation that is hoisted.
    /// </remarks>
    public void WriteSpanOverNewArray(DafnyWriter writer, IOperation creation, INamedTypeSymbol spanType, IArrayTypeSymbol arrayType, DafnyWriter arrayCreation, Counterpart counterpart)
    {
        Location CreationLocation = creation.Syntax.GetLocation();
        DafnyWriter Array = hoister.WriteValueTemporary(hoister.GetCurrentBody(creation), arrayCreation, arrayType.WithNullableAnnotation(NullableAnnotation.NotAnnotated), counterpart, CreationLocation);

        dependencies.RequireType(spanType);
        writer.Write(names.GetTypeName(spanType, IdentifierKind.Datatype, CreationLocation), counterpart);
        types.WriteTypeArguments(writer, spanType, counterpart, CreationLocation);
        writer.Write(".", counterpart);
        writer.Write(FromArrayName, counterpart);
        writer.Write("(", counterpart);
        writer.Append(Array);
        writer.Write(")", counterpart);
    }

    /// <summary>
    /// Writes the conversion of an array, a string or a writable span to a span.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="conversion">The conversion.</param>
    /// <exception cref="UnsupportedException">The conversion is between spans of different element types.</exception>
    /// <remarks>
    /// &lt;&lt;#name&gt;&gt;&lt;&lt;&lt;elementType&gt;&gt;&gt;.FromArray(&lt;&lt;array&gt;&gt;) for a read-only or writable span, &lt;&lt;#name&gt;&gt;&lt;char16&gt;.FromString(&lt;&lt;string&gt;&gt;) for a read-only span, and
    /// &lt;&lt;span&gt;&gt;.AsReadOnly() from a writable span to a read-only span. Other span conversions, between spans of different element types, are not supported.
    /// </remarks>
    public void WriteSpanConversion(DafnyWriter writer, IConversionOperation conversion)
    {
        Location ConversionLocation = conversion.Syntax.GetLocation();
        Counterpart ValueCounterpart = Counterpart.Of(conversion.Operand.Syntax);
        ITypeSymbol? Source = conversion.Operand.Type;

        if (conversion.Type is not INamedTypeSymbol Destination || !TypeRules.IsSpan(Destination))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedExpression, $"The conversion of {conversion.Operand.Syntax} from {Source?.ToDisplayString()} to {conversion.Type?.ToDisplayString()} is not supported.", ConversionLocation);

        if (Source is INamedTypeSymbol { IsRefLikeType: true } RefStruct && !TypeRules.IsSpan(RefStruct))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedSymbolKind, $"The structure {RefStruct.ToDisplayString()} is a ref struct.", ConversionLocation, RefStruct);

        if (IsReadOnlyView(Source, Destination))
        {
            valueWriter.WriteValue(writer, conversion.Operand);
            writer.Write(".", ValueCounterpart);
            writer.Write(AsReadOnlyName, ValueCounterpart);
            writer.Write("()", ValueCounterpart);
            return;
        }

        string FunctionName = GetCreationFunctionName(conversion, Destination);

        dependencies.RequireType(Destination);
        writer.Write(names.GetTypeName(Destination, IdentifierKind.Datatype, ConversionLocation), ValueCounterpart);
        types.WriteTypeArguments(writer, Destination, ValueCounterpart, ConversionLocation);
        writer.Write(".", ValueCounterpart);
        writer.Write(FunctionName, ValueCounterpart);
        writer.Write("(", ValueCounterpart);
        valueWriter.WriteValue(writer, conversion.Operand);
        writer.Write(")", ValueCounterpart);
    }

    // Whether a conversion is from a writable span to a read-only span of the same elements.
    private static bool IsReadOnlyView(ITypeSymbol? source, INamedTypeSymbol destination)
        => source is INamedTypeSymbol WritableSource && TypeRules.IsWritableSpan(WritableSource) && TypeRules.IsReadOnlySpan(destination) && WritableSource.TypeArguments[0].Equals(destination.TypeArguments[0], SymbolEqualityComparer.Default);

    // The function that creates a span from an array or a string.
    private static string GetCreationFunctionName(IConversionOperation conversion, INamedTypeSymbol destination)
    {
        ITypeSymbol? Source = conversion.Operand.Type;

        if (Source is IArrayTypeSymbol Array && !Array.ElementType.Equals(destination.TypeArguments[0], SymbolEqualityComparer.Default))
            throw UnsupportedException.Create(UnsupportedCode.VarianceConversion, $"The array {conversion.Operand.Syntax} is converted to {destination.ToDisplayString()}, which relies on array covariance.", conversion.Syntax.GetLocation());

        bool IsString = Source?.SpecialType == SpecialType.System_String && TypeRules.IsReadOnlySpan(destination);

        return Source is IArrayTypeSymbol ? FromArrayName :
               IsString ? FromStringName :
               throw UnsupportedException.Create(UnsupportedCode.VarianceConversion, $"The value {conversion.Operand.Syntax} is converted from {Source?.ToDisplayString()} to {destination.ToDisplayString()}, which relies on variance.", conversion.Syntax.GetLocation());
    }
}
