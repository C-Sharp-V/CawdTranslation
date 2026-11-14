namespace CSharpV.Cawd.Translation;

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates the values of <see cref="System.ReadOnlySpan{T}"/>, the only supported ref struct (see the Spans section of the specification).
/// </summary>
internal sealed partial class TranslationSession
{
    /// <summary>
    /// The documentation comment ID of <see cref="System.ReadOnlySpan{T}"/>.
    /// </summary>
    public const string ReadOnlySpanId = "T:System.ReadOnlySpan`1";

    private const string FromArrayName = "FromArray";
    private const string FromStringName = "FromString";
    private const string LengthGetterName = "get_Length";
    private const string ItemGetterName = "get_Item";
    private const string SliceName = "Slice";

    /// <summary>
    /// Gets the fixed names that the model of <see cref="System.ReadOnlySpan{T}"/> declares in addition to its members.
    /// </summary>
    public static ImmutableArray<string> SpanModelNames { get; } = ["Valid", "Objects", FromArrayName, FromStringName];

    /// <summary>
    /// Gets whether a type is <see cref="System.ReadOnlySpan{T}"/>, with any type argument.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type is a read-only span; otherwise, <see langword="false"/>.</returns>
    private static bool IsReadOnlySpan(ITypeSymbol? type)
        => type is INamedTypeSymbol Named && Named.OriginalDefinition.GetDocumentationCommentId() == ReadOnlySpanId;

    // A params parameter is supported for a single-dimensional array and for a span.
    private static bool IsSupportedParamsType(ITypeSymbol type)
        => type is IArrayTypeSymbol { Rank: 1 } || IsReadOnlySpan(type);

    // The scoped modifier of a parameter of a span type, which only restricts where C# lets the span escape.
    private static bool IsScopedSpan(IParameterSymbol parameter)
        => parameter.ScopedKind == ScopedKind.ScopedValue && IsReadOnlySpan(parameter.Type);

    // An implicit span conversion of C# 14, from an array, a string or another span, without a user-defined operator.
    private static bool IsSpanConversion(IConversionOperation conversion)
        => conversion.GetConversion().IsSpan;

    // <<#name>><<<elementType>>>.FromArray(<<array>>) or <<#name>><char16>.FromString(<<string>>). Other span conversions, from a Span<T>, including stackalloc, or between spans of
    // different element types, are not supported.
    private void WriteSpanConversion(DafnyWriter writer, IConversionOperation conversion)
    {
        Location ConversionLocation = conversion.Syntax.GetLocation();
        Counterpart ValueCounterpart = Counterpart.Of(conversion.Operand.Syntax);
        ITypeSymbol? Source = conversion.Operand.Type;
        string FunctionName = Source is IArrayTypeSymbol ? FromArrayName
            : Source?.SpecialType == SpecialType.System_String ? FromStringName
            : string.Empty;

        if (conversion.Type is not INamedTypeSymbol Destination || !IsReadOnlySpan(Destination))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedExpression, $"The conversion of {conversion.Operand.Syntax} from {Source?.ToDisplayString()} to {conversion.Type?.ToDisplayString()} is not supported.", ConversionLocation);

        if (Source is INamedTypeSymbol { IsRefLikeType: true } RefStruct && !IsReadOnlySpan(RefStruct))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedSymbolKind, $"The structure {RefStruct.ToDisplayString()} is a ref struct.", ConversionLocation, RefStruct);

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
