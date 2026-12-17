namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates the values of <see cref="System.ReadOnlySpan{T}"/> and <see cref="System.Span{T}"/>, the only supported ref structs (see the Spans section of
/// the specification).
/// </content>
internal sealed partial class TranslationSession
{
    private const string FromArrayName = "FromArray";
    private const string FromStringName = "FromString";
    private const string AsReadOnlyName = "AsReadOnly";
    private const string SetItemName = "SetItem";
    private const string LengthGetterName = "get_Length";
    private const string ItemGetterName = "get_Item";
    private const string SliceName = "Slice";

    /// <summary>
    /// Gets the fixed names that the model of <see cref="System.ReadOnlySpan{T}"/> declares in addition to its members.
    /// </summary>
    public static ImmutableArray<string> SpanModelNames { get; } = ["Valid", "Objects", FromArrayName, FromStringName];

    /// <summary>
    /// Gets the fixed names that the model of <see cref="System.Span{T}"/> declares in addition to its members.
    /// </summary>
    public static ImmutableArray<string> WritableSpanModelNames { get; } = ["Valid", "Objects", FromArrayName, AsReadOnlyName, SetItemName];

    // The indexer of a writable span, whose element is written with SetItem.
    private static bool IsWritableSpanElement(IPropertySymbol property)
        => property.IsIndexer && TypeRules.IsWritableSpan(property.ContainingType);

    // The scoped modifier of a parameter of a span type, which only restricts where C# lets the span escape.
    private static bool IsScopedSpan(IParameterSymbol parameter)
        => parameter.ScopedKind == ScopedKind.ScopedValue && TypeRules.IsSpan(parameter.Type);

    // An implicit span conversion of C# 14, from an array, a string or another span, without a user-defined operator.
    private static bool IsSpanConversion(IConversionOperation conversion)
        => conversion.GetConversion().IsSpan;

    // The span over a new array: new <<elementType>>[<<length>>], or the array display of the elements of the initializer, whose length C# requires to be that
    // of the initializer. The operations of the expression are the length, followed by the elements of the initializer, if any.
    private void WriteStackAlloc(DafnyWriter writer, IOperation stackAlloc)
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
            WriteArrayDisplay(Creation, ArrayType, [.. PartList.Skip(1)], StackAllocCounterpart, StackAllocLocation);
        }
        else
        {
            if (ArrayType.ElementType is ITypeParameterSymbol)
                throw UnsupportedException.Create(UnsupportedCode.TypeParameterArrayCreation, $"The stackalloc expression {stackAlloc.Syntax} has a type parameter as its element type.", StackAllocLocation);

            Creation.Write("new", StackAllocCounterpart);
            Creation.WriteSpace();
            WriteType(Creation, ArrayType.ElementType, StackAllocCounterpart, StackAllocLocation);
            Creation.Write("[", StackAllocCounterpart);
            WriteValue(Creation, PartList[0]);
            Creation.Write("]", StackAllocCounterpart);
        }

        WriteSpanOverNewArray(writer, stackAlloc, SpanType, ArrayType, Creation, StackAllocCounterpart);
    }

    // The array type whose elements a writable span views.
    private IArrayTypeSymbol GetSpanArrayType(IOperation operation, INamedTypeSymbol spanType)
    {
        Compilation Compilation = operation.SemanticModel?.Compilation ?? compilations.First(p => p.ContainsSyntaxTree(operation.Syntax.SyntaxTree));

        return Compilation.CreateArrayTypeSymbol(spanType.TypeArguments[0]);
    }

    // <<#name>><<<elementType>>>.FromArray(<<array>>), with the array created into a temporary variable, as a creation that is hoisted.
    private void WriteSpanOverNewArray(DafnyWriter writer, IOperation creation, INamedTypeSymbol spanType, IArrayTypeSymbol arrayType, DafnyWriter arrayCreation, Counterpart counterpart)
    {
        Location CreationLocation = creation.Syntax.GetLocation();
        DafnyWriter Array = WriteValueTemporary(GetCurrentBody(creation), arrayCreation, arrayType.WithNullableAnnotation(NullableAnnotation.NotAnnotated), counterpart, CreationLocation);

        RequireType(spanType);
        writer.Write(GetTypeName(spanType, IdentifierKind.Datatype, CreationLocation), counterpart);
        WriteTypeArguments(writer, spanType, counterpart, CreationLocation);
        writer.Write(".", counterpart);
        writer.Write(FromArrayName, counterpart);
        writer.Write("(", counterpart);
        writer.Append(Array);
        writer.Write(")", counterpart);
    }

    // <<#name>><<<elementType>>>.FromArray(<<array>>) for a read-only or writable span, <<#name>><char16>.FromString(<<string>>) for a read-only span, and
    // <<span>>.AsReadOnly() from a writable span to a read-only span. Other span conversions, between spans of different element types, are not supported.
    private void WriteSpanConversion(DafnyWriter writer, IConversionOperation conversion)
    {
        Location ConversionLocation = conversion.Syntax.GetLocation();
        Counterpart ValueCounterpart = Counterpart.Of(conversion.Operand.Syntax);
        ITypeSymbol? Source = conversion.Operand.Type;

        if (conversion.Type is not INamedTypeSymbol Destination || !TypeRules.IsSpan(Destination))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedExpression, $"The conversion of {conversion.Operand.Syntax} from {Source?.ToDisplayString()} to {conversion.Type?.ToDisplayString()} is not supported.", ConversionLocation);

        if (Source is INamedTypeSymbol { IsRefLikeType: true } RefStruct && !TypeRules.IsSpan(RefStruct))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedSymbolKind, $"The structure {RefStruct.ToDisplayString()} is a ref struct.", ConversionLocation, RefStruct);

        if (Source is INamedTypeSymbol WritableSource && TypeRules.IsWritableSpan(WritableSource) && TypeRules.IsReadOnlySpan(Destination) && WritableSource.TypeArguments[0].Equals(Destination.TypeArguments[0], SymbolEqualityComparer.Default))
        {
            WriteValue(writer, conversion.Operand);
            writer.Write(".", ValueCounterpart);
            writer.Write(AsReadOnlyName, ValueCounterpart);
            writer.Write("()", ValueCounterpart);
            return;
        }

        string FunctionName = Source is IArrayTypeSymbol ? FromArrayName :
                              Source?.SpecialType == SpecialType.System_String && TypeRules.IsReadOnlySpan(Destination) ? FromStringName :
                              string.Empty;

        if (FunctionName.Length == 0)
            throw UnsupportedException.Create(UnsupportedCode.VarianceConversion, $"The value {conversion.Operand.Syntax} is converted from {Source?.ToDisplayString()} to {Destination.ToDisplayString()}, which relies on variance.", ConversionLocation);

        if (Source is IArrayTypeSymbol Array && !Array.ElementType.Equals(Destination.TypeArguments[0], SymbolEqualityComparer.Default))
            throw UnsupportedException.Create(UnsupportedCode.VarianceConversion, $"The array {conversion.Operand.Syntax} is converted to {Destination.ToDisplayString()}, which relies on array covariance.", ConversionLocation);

        RequireType(Destination);
        writer.Write(GetTypeName(Destination, IdentifierKind.Datatype, ConversionLocation), ValueCounterpart);
        WriteTypeArguments(writer, Destination, ValueCounterpart, ConversionLocation);
        writer.Write(".", ValueCounterpart);
        writer.Write(FunctionName, ValueCounterpart);
        writer.Write("(", ValueCounterpart);
        WriteValue(writer, conversion.Operand);
        writer.Write(")", ValueCounterpart);
    }
}
