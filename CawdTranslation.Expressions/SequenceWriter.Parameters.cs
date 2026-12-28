namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates the parameters of type <c>IEnumerable&lt;T&gt;</c> of the methods of the compilations as sequences (see the Sequence Parameters section of the specification).
/// </content>
internal sealed partial class SequenceWriter
{
    // Whether the sequence of an array is written with the bound on its length, which a sequence parameter needs.
    private bool IsBoundingArrays;

    /// <summary>
    /// Writes the type of a sequence parameter, <c>BoundedSeq&lt;&lt;&lt;elementType&gt;&gt;&gt;</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="elementType">The type of the elements.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    /// <param name="location">The location for errors.</param>
    /// <exception cref="UnsupportedException">The type of the elements is not supported.</exception>
    /// <remarks>
    /// BoundedSeq&lt;&lt;&lt;elementType&gt;&gt;&gt;: the length of the sequence of a collection is less than 2^31, as the result of its Elements function, so that Count() can be
    /// converted to int32.
    /// </remarks>
    public void WriteSequenceParameterType(DafnyWriter writer, ITypeSymbol elementType, Counterpart counterpart, Location location)
    {
        writer.WriteText("BoundedSeq<", counterpart);
        types.WriteType(writer, elementType, counterpart, location);
        writer.Write(">", counterpart);
    }

    /// <summary>
    /// Creates the exception thrown for a use of a sequence parameter that is not a source.
    /// </summary>
    /// <param name="reference">The use of the parameter.</param>
    /// <returns>The exception.</returns>
    public static UnsupportedException CreateSequenceParameterUse(IParameterReferenceOperation reference)
        => UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall,
                                       $"The sequence parameter {reference.Parameter.Name} is used other than as the source of a LINQ call, the collection of a foreach statement or the argument of a sequence parameter.",
                                       reference.Syntax.GetLocation());

    /// <summary>
    /// Writes the argument of a sequence parameter, or the receiver of an extension block member whose receiver parameter is one, the sequence of a source that reads no mutable state and has the element type of the parameter.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="argument">The value of the argument.</param>
    /// <param name="parameter">The parameter.</param>
    /// <exception cref="UnsupportedException">The argument is not such a source.</exception>
    public void WriteSequenceArgument(DafnyWriter writer, IOperation argument, IParameterSymbol parameter)
    {
        IOperation Source = analysis.StripSequenceNullCheck(argument);
        ITypeSymbol ElementType = ((INamedTypeSymbol)parameter.Type).TypeArguments[0];
        ISymbol? Caller = sources.GetSemanticModel(argument.Syntax.SyntaxTree).GetEnclosingSymbol(argument.Syntax.SpanStart);
        Location ArgumentLocation = argument.Syntax.GetLocation();

        // The literal null has no type.
        if (OperationRules.IsNullLiteral(Source))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall, $"The argument {argument.Syntax} of the sequence parameter {parameter.Name} is null.", ArgumentLocation);

        if (TypeRules.GetEnumerableElementType(OperationRules.GetDeclaredType(Source)) is not ITypeSymbol SourceElementType || !SourceElementType.Equals(ElementType, SymbolEqualityComparer.Default))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall, $"The elements of the argument {argument.Syntax} of the sequence parameter {parameter.Name} need a conversion.", ArgumentLocation);

        // The lambdas of a chain are not checked by FindStatefulPart, and a chain with lambdas that read mutable state or have effects is evaluated by a loop.
        bool IsStateful = !analysis.IsStateFreeLinqSource(Source) ||
                          analysis.FindStatefulPart(Source, Caller) is not null ||
                          (Source is IInvocationOperation Chain && LinqRules.IsLinqChain(Chain) && analysis.IsStatefulLinqCall(Chain));

        if (IsStateful)
            CheckMutableArgument(argument, Source, parameter);

        IsBoundingArrays = true;

        try
        {
            if (!TryWriteSequence(writer, Source, Counterpart.Of(argument.Syntax)))
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall, $"The argument {argument.Syntax} of the sequence parameter {parameter.Name} is not an array, a framework collection, a LINQ chain or a sequence parameter.", ArgumentLocation);
        }
        finally
        {
            IsBoundingArrays = false;
        }
    }

    // The argument can change after the call starts: the translation reads its elements once, which is the same only if nothing changes them before the method
    // has read them.
    private void CheckMutableArgument(IOperation argument, IOperation source, IParameterSymbol parameter)
    {
        List<IOperation> SourceList = source is IInvocationOperation Chain && LinqRules.IsLinqChain(Chain) ? [.. LinqRules.GetChainSources(Chain)] : [source];

        if (source is IInvocationOperation Stateful && LinqRules.IsLinqChain(Stateful) && LinqRules.GetLinqLambdas(Stateful).Any(analysis.IsStatefulLambda))
            throw CreateMutableArgument(argument, parameter, "has a lambda that reads mutable state or has effects.");

        GetCall(argument, out IMethodSymbol Method, out ImmutableArray<IArgumentOperation> Arguments);

        // The arguments are in the order of evaluation. A receiver is not one of them, and is evaluated first.
        IEnumerable<IArgumentOperation> LaterArguments = Arguments.Any(p => p.Value == argument) ? Arguments.SkipWhile(p => p.Value != argument).Skip(1) : Arguments;

        if (LaterArguments.FirstOrDefault(p => analysis.FindHoistedPart(p.Value, isEffectChecked: true) is not null) is IArgumentOperation Later)
            throw CreateMutableArgument(argument, parameter, $"can change before the call: {Later.Value.Syntax} is evaluated after it.");

        // An initializer runs after the constructor, but the translation can evaluate its values before.
        if (Method.MethodKind == MethodKind.Constructor && GetInitializer(argument) is IOperation Initializer && analysis.NeedsHoisting(Initializer))
            throw CreateMutableArgument(argument, parameter, $"can change before the call: {Initializer.Syntax} is evaluated after it.");

        // The elements of a view, or of a collection of the compilations, can depend on a field.
        if (readOnlyMethods.FindCause(Method, isAssigningFields: SourceList.All(p => TypeRules.IsContainer(OperationRules.GetDeclaredType(p)) || analysis.IsStateFreeLinqSource(p))) is string Cause)
            throw CreateMutableArgument(argument, parameter, $"can change during the call: {Cause}.");
    }

    private static UnsupportedException CreateMutableArgument(IOperation argument, IParameterSymbol parameter, string reason)
        => UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall, $"The argument {argument.Syntax} of the sequence parameter {parameter.Name} {reason}", argument.Syntax.GetLocation());

    private static IObjectOrCollectionInitializerOperation? GetInitializer(IOperation argument)
        => argument.Parent is IArgumentOperation { Parent: IObjectCreationOperation Creation } ? Creation.Initializer : null;

    // The method that receives a sequence, as an argument or as the receiver of a member of an extension block, and its arguments.
    private static void GetCall(IOperation argument, out IMethodSymbol method, out ImmutableArray<IArgumentOperation> arguments)
    {
        IOperation? Call = argument.Parent;

        while (Call is IArgumentOperation or IConversionOperation)
            Call = Call.Parent;

        (method, arguments) = Call switch
        {
            IInvocationOperation Invocation => (Invocation.TargetMethod, Invocation.Arguments),
            IObjectCreationOperation { Constructor: IMethodSymbol Constructor } Creation => (Constructor, Creation.Arguments),
            IPropertyReferenceOperation { Property.GetMethod: IMethodSymbol Getter } Property => (Getter, Property.Arguments),
            _ => throw new InvalidOperationException($"The argument {argument.Syntax} is not that of a call."),
        };
    }

    // A sequence parameter used as a source is the sequence itself. Any other use is written by ValueWriter.WriteValue, which rejects it.
    private void WriteSequenceParameter(DafnyWriter writer, IParameterReferenceOperation reference)
    {
        if (state.ParameterSubstitutionTable.TryGetValue(reference.Parameter, out DafnyWriter? Substitute))
            writer.Append(Substitute);
        else
            writer.Write(names.GetParameterName(reference.Parameter), Counterpart.Of(reference.Syntax));
    }
}
