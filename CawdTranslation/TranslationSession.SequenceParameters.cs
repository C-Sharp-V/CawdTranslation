namespace CSharpV.Cawd.Translation;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates the parameters of type <c>IEnumerable&lt;T&gt;</c> of the methods of the compilations as sequences (see the Sequence Parameters section of the
/// specification).
/// </content>
internal sealed partial class TranslationSession
{
    /// <summary>
    /// Gets whether a parameter is a sequence parameter: a parameter of type <c>IEnumerable&lt;T&gt;</c> that cannot be <see langword="null"/>, neither
    /// <see langword="ref"/>, <see langword="out"/>, <see langword="in"/> nor <see langword="params"/>, of a method or a constructor with source.
    /// </summary>
    /// <param name="parameter">The parameter.</param>
    /// <returns><see langword="true"/> if the parameter is a sequence parameter; otherwise, <see langword="false"/>.</returns>
    private bool IsSequenceParameter(IParameterSymbol parameter)
        => parameter is { RefKind: RefKind.None, IsParams: false, Type: INamedTypeSymbol { NullableAnnotation: NullableAnnotation.NotAnnotated } Type } &&
           Type.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T &&
           parameter.ContainingSymbol is IMethodSymbol { MethodKind: MethodKind.Ordinary or MethodKind.Constructor } Method &&
           Sources.IsOwnSource(Method.OriginalDefinition);

    // BoundedSeq<<<elementType>>>: the length of the sequence of a collection is less than 2^31, as the result of its Elements function, so that Count() can be
    // converted to int32.
    private void WriteSequenceParameterType(DafnyWriter writer, ITypeSymbol elementType, Counterpart counterpart, Location location)
    {
        writer.WriteText("BoundedSeq<", counterpart);
        WriteType(writer, elementType, counterpart, location);
        writer.Write(">", counterpart);
    }

    // A reference to a sequence parameter, after its implicit conversion if any.
    private bool IsSequenceParameterReference(IOperation operation)
        => OperationRules.StripImplicitConversion(operation) is IParameterReferenceOperation Reference && IsSequenceParameter(Reference.Parameter);

    // A sequence parameter used as a source is the sequence itself. Any other use is written by WriteValue, which rejects it.
    private void WriteSequenceParameter(DafnyWriter writer, IParameterReferenceOperation reference)
    {
        if (ParameterSubstitutionTable.TryGetValue(reference.Parameter, out DafnyWriter? Substitute))
            writer.Append(Substitute);
        else
            writer.Write(Names.GetParameterName(reference.Parameter), Counterpart.Of(reference.Syntax));
    }

    private static UnsupportedException CreateSequenceParameterUse(IParameterReferenceOperation reference)
        => UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall,
                                       $"The sequence parameter {reference.Parameter.Name} is used other than as the source of a LINQ call, the collection of a foreach statement or the argument of a sequence parameter.",
                                       reference.Syntax.GetLocation());

    // The argument of a sequence parameter is the sequence of a source that reads no mutable state and has the element type of the parameter.
    private void WriteSequenceArgument(DafnyWriter writer, IArgumentOperation argument, IParameterSymbol parameter)
    {
        IOperation Source = OperationRules.StripImplicitConversion(argument.Value);
        ITypeSymbol ElementType = ((INamedTypeSymbol)parameter.Type).TypeArguments[0];
        ISymbol? Caller = Sources.GetSemanticModel(argument.Syntax.SyntaxTree).GetEnclosingSymbol(argument.Syntax.SpanStart);
        Location ArgumentLocation = argument.Value.Syntax.GetLocation();

        if (TypeRules.GetEnumerableElementType(OperationRules.GetDeclaredType(Source)) is not ITypeSymbol SourceElementType || !SourceElementType.Equals(ElementType, SymbolEqualityComparer.Default))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall, $"The elements of the argument {argument.Value.Syntax} of the sequence parameter {parameter.Name} need a conversion.", ArgumentLocation);

        // The lambdas of a chain are not checked by FindStatefulPart, and a chain with lambdas that read mutable state or have effects is evaluated by a loop.
        bool IsStateful = !IsStateFreeLinqSource(Source) ||
                          FindStatefulPart(Source, Caller) is not null ||
                          (Source is IInvocationOperation Chain && LinqRules.IsLinqChain(Chain) && IsStatefulLinqCall(Chain));

        if (IsStateful || !TryWriteSequence(writer, Source, Counterpart.Of(argument.Value.Syntax)))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall, $"The argument {argument.Value.Syntax} of the sequence parameter {parameter.Name} is not an immutable collection, a LINQ chain on one or a sequence parameter that reads no mutable state.", ArgumentLocation);
    }
}
