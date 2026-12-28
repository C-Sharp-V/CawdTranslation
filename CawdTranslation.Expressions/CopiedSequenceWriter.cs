namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates the elements that a collection copies when it is created or modified: the parts of collection expressions, and the argument of <c>List&lt;T&gt;.AddRange</c> (see the Spread Elements and Copied Sequences sections of the specification).
/// </summary>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="conversions">Writes conversions.</param>
/// <param name="recovery">Collects the unsupported features.</param>
/// <param name="sequences">Translates sequences and LINQ calls.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed class CopiedSequenceWriter(MethodAnalysis analysis, ConversionWriter conversions, ErrorRecovery recovery, SequenceWriter sequences, IValueWriter valueWriter)
{
    private const string MethodText = "List<T>.AddRange";

    // The namespaces of the collections that contain their elements. Those of other namespaces, and the interfaces, can be a view of a list.
    private static readonly string[] ContainerNamespaces = ["System.Collections.Generic", "System.Collections.Immutable", "System.Collections.Concurrent"];

    /// <summary>
    /// Writes the sequence of the parts of a collection expression, <c>&lt;&lt;part1&gt;&gt; + ... + &lt;&lt;partN&gt;&gt;</c>, or <c>[]</c> if there is none.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="collection">The collection expression.</param>
    /// <param name="elementType">The type of the elements of the collection.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    /// <exception cref="UnsupportedException">An element is not supported.</exception>
    public void WriteParts(DafnyWriter writer, ICollectionExpressionOperation collection, ITypeSymbol elementType, Counterpart counterpart)
    {
        bool IsAbandoned = false;

        if (collection.Elements.IsEmpty)
            writer.WriteText("[]", counterpart);

        for (int i = 0; i < collection.Elements.Length; i++)
        {
            if (i > 0)
                writer.WriteText(" + ", counterpart);

            IOperation Element = collection.Elements[i];

            recovery.WriteSibling(ref IsAbandoned, () => WritePart(writer, Element, elementType, counterpart));
        }

        ErrorRecovery.ThrowIfAbandoned(IsAbandoned);
    }

    /// <summary>
    /// Checks the conversion of the elements of a spread element, which are added to the collection as they are: it must be an identity, or a reference conversion to a base that their type follows.
    /// </summary>
    /// <param name="spread">The spread element.</param>
    /// <param name="collectionElementType">The type of the elements of the collection, if it is known.</param>
    /// <exception cref="UnsupportedException">The elements are converted.</exception>
    public void CheckSpreadConversion(ISpreadOperation spread, ITypeSymbol? collectionElementType)
    {
        Location SpreadLocation = spread.Syntax.GetLocation();

        if (!spread.ElementConversion.IsIdentity && !spread.ElementConversion.IsReference)
            throw UnsupportedException.Create(UnsupportedCode.SpreadElement, $"The elements of the spread element {spread.Syntax} are converted to the element type of the collection.", SpreadLocation);

        if (spread.ElementConversion.IsReference && spread.ElementType is ITypeSymbol SpreadType && collectionElementType is not null)
            conversions.CheckFollowedBase(collectionElementType, SpreadType, $"The spread element {spread.Syntax}", SpreadLocation);
    }

    /// <summary>
    /// Writes the argument of a copied sequence parameter: the sequence of the elements of the argument, at the time of the call.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="argument">The argument.</param>
    /// <param name="parameter">The parameter.</param>
    /// <exception cref="UnsupportedException">The argument is not a source, its elements need a conversion, or it can read the list while the method changes it.</exception>
    public void WriteArgument(DafnyWriter writer, IArgumentOperation argument, IParameterSymbol parameter)
    {
        SyntaxNode ArgumentSyntax = argument.Value.Syntax;
        Location ArgumentLocation = ArgumentSyntax.GetLocation();
        Counterpart ArgumentCounterpart = Counterpart.Of(ArgumentSyntax);
        ITypeSymbol ElementType = ((INamedTypeSymbol)parameter.Type).TypeArguments[0];
        IOperation Source = analysis.StripSequenceNullCheck(argument.Value);

        if (OperationRules.IsNullLiteral(Source))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall, $"The argument {ArgumentSyntax} of {MethodText} is null.", ArgumentLocation);

        if (Source is ICollectionExpressionOperation Collection)
        {
            WriteParts(writer, Collection, ElementType, Collection.Syntax is CollectionExpressionSyntax Syntax ? Counterpart.Of(Syntax.OpenBracketToken) : ArgumentCounterpart);
            return;
        }

        CheckElementConversion(Source, ElementType, ArgumentSyntax);

        DafnyWriter Sequence = new();
        List<IOperation> ListSources = Source is IInvocationOperation Chain && LinqRules.IsLinqChain(Chain) ? GetListSources(Chain, argument, ElementType) : [];

        if (!sequences.TryWriteSequence(Sequence, Source, ArgumentCounterpart))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall, $"The argument {ArgumentSyntax} of {MethodText} is not an array, a framework collection, a LINQ chain, a sequence parameter or a collection expression.", ArgumentLocation);

        if (ListSources.Count == 0)
        {
            writer.Append(Sequence);
            return;
        }

        writer.Write("(", ArgumentCounterpart);

        foreach (IOperation ListSource in ListSources)
        {
            writer.WriteText("assert ", ArgumentCounterpart);
            WriteReceiver(writer, argument, ArgumentCounterpart);
            writer.WriteText(" != ", ArgumentCounterpart);
            valueWriter.WriteValue(writer, ListSource);
            writer.WriteText("; ", ArgumentCounterpart);
        }

        writer.Append(Sequence);
        writer.Write(")", ArgumentCounterpart);
    }

    // [<<element>>] for an element, <<source>>[..] for a spread array, and <<source>>.Elements() for a spread framework collection.
    private void WritePart(DafnyWriter writer, IOperation element, ITypeSymbol elementType, Counterpart counterpart)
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

    private void CheckElementConversion(IOperation source, ITypeSymbol elementType, SyntaxNode argumentSyntax)
    {
        if (TypeRules.GetEnumerableElementType(OperationRules.GetDeclaredType(source)) is ITypeSymbol SourceElementType && !SourceElementType.Equals(elementType, SymbolEqualityComparer.Default))
            conversions.CheckFollowedBase(elementType, SourceElementType, $"The argument {argumentSyntax} of {MethodText}", argumentSyntax.GetLocation());
    }

    private void WriteReceiver(DafnyWriter writer, IArgumentOperation argument, Counterpart counterpart)
    {
        IOperation Receiver = GetReceiver(argument);

        if (Receiver is IInstanceReferenceOperation { IsImplicit: true })
            writer.Write("this", counterpart);
        else
            valueWriter.WriteValue(writer, Receiver);
    }

    private static IOperation GetReceiver(IArgumentOperation argument)
        => argument.Parent is IInvocationOperation { Instance: IOperation Instance } ? Instance : throw new InvalidOperationException($"The argument {argument.Syntax} is not that of a method with a receiver.");

    // The sources of a chain that can be the list. A chain is evaluated while the method adds the elements, and .NET throws an exception if it reads the list.
    // A lambda that reads mutable state could also see the added elements.
    private List<IOperation> GetListSources(IInvocationOperation chain, IArgumentOperation argument, ITypeSymbol elementType)
    {
        if (LinqRules.GetLinqLambdas(chain).Any(analysis.IsStatefulLambda))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall, $"The LINQ chain {chain.Syntax} is the argument of {MethodText}, and has a lambda that reads mutable state or has effects.", chain.Syntax.GetLocation());

        List<IOperation> ListSources = [.. GetChainSources(chain).Where(p => IsPossibleList(p, elementType))];

        // The list and the source are written again in the assertion.
        return ListSources.Count == 0 || (!analysis.NeedsHoisting(GetReceiver(argument)) && !analysis.NeedsHoisting(chain))
            ? ListSources
            : throw UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall, $"The LINQ chain {chain.Syntax}, given to {MethodText}, reads a list, and the call contains a part that is evaluated before. Assign this part to a variable first.", chain.Syntax.GetLocation());
    }

    private static IEnumerable<IOperation> GetChainSources(IInvocationOperation chain)
    {
        foreach (int Ordinal in chain.TargetMethod.Name == "Concat" ? new[] { 0, 1 } : [0])
        {
            IOperation Source = OperationRules.StripImplicitConversion(LinqRules.GetRequiredLinqArgument(chain, Ordinal));

            if (Source is IInvocationOperation Nested && LinqRules.IsLinqChain(Nested))
                foreach (IOperation NestedSource in GetChainSources(Nested))
                    yield return NestedSource;
            else
                yield return Source;
        }
    }

    // Whether a source can be the list. A source that can be a view of the list, or a list whose type is not known to be different, is not supported.
    private bool IsPossibleList(IOperation source, ITypeSymbol elementType)
    {
        if (analysis.IsStateFreeLinqSource(source) || (source is IInvocationOperation Call && LinqRules.IsLinqMaterialization(Call)))
            return false;

        ITypeSymbol Type = OperationRules.GetDeclaredType(source);

        if (Type is IArrayTypeSymbol)
            return false;

        if (GetListElementType(Type) is ITypeSymbol ListElementType)
        {
            // A list that the chain creates is another list.
            if (source is IObjectCreationOperation)
                return false;

            if (TypeRules.IsSameIgnoringTupleNames(ListElementType, elementType))
                return true;

            if (!ContainsTypeParameter(ListElementType) && !ContainsTypeParameter(elementType))
                return false;
        }
        else if (Type.TypeKind != TypeKind.Interface && ContainerNamespaces.Contains(Type.ContainingNamespace?.ToDisplayString()))
        {
            return false;
        }

        throw UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall, $"The source {source.Syntax} of a LINQ chain given to {MethodText} can be a view of the list.", source.Syntax.GetLocation());
    }

    private static ITypeSymbol? GetListElementType(ITypeSymbol type)
    {
        for (ITypeSymbol? Current = type; Current is not null; Current = Current.BaseType)
            if (Current is INamedTypeSymbol Named && MethodAnalysis.IsList(Named))
                return Named.TypeArguments[0];

        return null;
    }

    private static bool ContainsTypeParameter(ITypeSymbol type)
        => type switch
        {
            ITypeParameterSymbol => true,
            IArrayTypeSymbol Array => ContainsTypeParameter(Array.ElementType),
            INamedTypeSymbol Named => Named.TypeArguments.Any(ContainsTypeParameter),
            _ => false,
        };
}
