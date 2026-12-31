namespace CSharpV.Cawd.Translation.Expressions;

using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates the contract helpers on objects, <c>IsUnmodified</c>, <c>ModifiesOnly</c> and <c>IsNew</c> (see the Contract Helpers section of the specification).
/// </summary>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="types">Writes the types.</param>
/// <param name="sequences">Translates the elements of collections.</param>
/// <param name="dependencies">Records the types that the translated code depends on.</param>
/// <param name="state">The state of the translation of a body.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed class FrameHelperWriter(MethodAnalysis analysis, TypeWriter types, SequenceWriter sequences, DependencyTracker dependencies, TranslationState state, IValueWriter valueWriter)
{
    private const string TrueText = "true";

    /// <summary>
    /// Writes a call of <c>IsUnmodified</c>: the value is the same as on entry, and no object of a type that it leads to has changed.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="call">The call.</param>
    /// <exception cref="UnsupportedException">The helper is not in a postcondition where it is supported, or a type is not supported.</exception>
    /// <remarks>
    /// (&lt;&lt;value&gt;&gt; == old(&lt;&lt;value&gt;&gt;) &amp;&amp; &lt;&lt;array&gt;&gt;[..] == old(&lt;&lt;array&gt;&gt;[..]) &amp;&amp; (forall o: &lt;&lt;type&gt;&gt; | old(allocated(o)) :: unchanged(o)) &amp;&amp; ...).
    /// </remarks>
    public void WriteIsUnmodified(DafnyWriter writer, IInvocationOperation call)
    {
        Counterpart NameCounterpart = LinqRules.GetLinqCounterpart(call);

        if (!CheckPostcondition(writer, call, NameCounterpart))
            return;

        IOperation Value = OperationRules.StripImplicitConversion(LinqRules.GetRequiredLinqArgument(call, 0));
        List<object> PartList = [];

        if (analysis.FindStatefulPart(Value, member: null) is not null || TypeRules.IsSpan(Value.Type))
        {
            DafnyWriter Text = TranslateValue(call, Value);

            PartList.AddRange([Text, " == old(", Text, ")"]);
        }

        // Dafny doesn't deduce that the sequence of the elements is the same from the fact that each of them is.
        if (Value.Type is IArrayTypeSymbol { Rank: 1, NullableAnnotation: not NullableAnnotation.Annotated })
        {
            DafnyWriter Text = TranslateValue(call, Value);

            PartList.AddRange([PartList.Count > 0 ? " && " : string.Empty, Text, "[..] == old(", Text, "[..])"]);
        }

        foreach (ITypeSymbol Type in GetTypes(Value))
        {
            string Variable = state.CreateBoundVariable();

            PartList.AddRange([PartList.Count > 0 ? " && " : string.Empty, $"(forall {Variable}: ", TranslateType(Type, call, NameCounterpart), $" {{:nowarn}} | old(allocated({Variable})) :: unchanged({Variable}))"]);
        }

        if (PartList.Count == 0)
            PartList.Add(TrueText);

        ValueText.WriteParts(writer, NameCounterpart, ["(", .. PartList, ")"]);
    }

    /// <summary>
    /// Writes a call of <c>ModifiesOnly</c>: no object that existed on entry has changed, except those of the arguments.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="call">The call.</param>
    /// <exception cref="UnsupportedException">The helper is not in a postcondition where it is supported, or an argument is not an object, a sequence of objects or a span.</exception>
    /// <remarks>
    /// (forall o: object | old(allocated(o)) &amp;&amp; o != old(&lt;&lt;object&gt;&gt;) &amp;&amp; !(o is &lt;&lt;type&gt;&gt; &amp;&amp; (o as &lt;&lt;type&gt;&gt;) in old(&lt;&lt;elements&gt;&gt;)) :: unchanged(o)), and for a span, that the positions
    /// of its array out of the span have not changed.
    /// </remarks>
    public void WriteModifiesOnly(DafnyWriter writer, IInvocationOperation call)
    {
        Counterpart NameCounterpart = LinqRules.GetLinqCounterpart(call);

        if (!CheckPostcondition(writer, call, NameCounterpart))
            return;

        string Variable = state.CreateBoundVariable();
        List<object> PartList = [$"(forall {Variable}: object {{:nowarn}} | old(allocated({Variable}))"];
        List<object> SpanPartList = [];

        foreach (IOperation Argument in GetArguments(call))
        {
            if (TypeRules.IsSpan(Argument.Type))
                AddSpan(Argument, Variable, PartList, SpanPartList);
            else if (ProofRules.IsSequence(Argument))
                AddElements(call, Argument, Variable, PartList, NameCounterpart);
            else if (Argument.Type is ITypeSymbol Type && ReachableTypes.IsObjectType(Type))
                PartList.AddRange([$" && {Variable} != ", TranslateOldValue(call, Argument)]);
            else
                throw CreateUnsupportedArgument(call, Argument);
        }

        ValueText.WriteParts(writer, NameCounterpart, ["(", .. PartList, $" :: unchanged({Variable}))", .. SpanPartList, ")"]);
    }

    /// <summary>
    /// Writes a call of <c>IsNew</c>: <c>fresh(&lt;&lt;value&gt;&gt;)</c>, for a value that is not <see langword="null"/>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="call">The call.</param>
    /// <exception cref="UnsupportedException">The helper is not in a postcondition where it is supported, or the value is not an object.</exception>
    public void WriteIsNew(DafnyWriter writer, IInvocationOperation call)
    {
        Counterpart NameCounterpart = LinqRules.GetLinqCounterpart(call);
        IOperation Value = OperationRules.StripImplicitConversion(LinqRules.GetRequiredLinqArgument(call, 0));

        if (Value.Type is not ITypeSymbol Type || !ReachableTypes.IsObjectType(Type) || ProofRules.IsSequence(Value))
            throw CreateUnsupportedArgument(call, Value);

        // A function creates no object.
        if (!CheckPostcondition(writer, call, NameCounterpart, functionText: "false"))
            return;

        DafnyWriter Text = TranslateValue(call, Value);
        bool IsNullable = TypeRules.CanBeNull(OperationRules.GetDeclaredType(Value));

        ValueText.WriteParts(writer, NameCounterpart, IsNullable ? ["(", Text, " != null && fresh(", Text, "))"] : ["fresh(", Text, ")"]);
    }

    /// <summary>
    /// Gets the types of the objects that a call of a helper states something about.
    /// </summary>
    /// <param name="call">The call of <c>IsUnmodified</c> or <c>ModifiesOnly</c>.</param>
    /// <returns>The types.</returns>
    public static IEnumerable<ITypeSymbol> GetTypes(IInvocationOperation call)
        => call.TargetMethod.Name == ProofRules.IsUnmodifiedName
            ? GetTypes(OperationRules.StripImplicitConversion(LinqRules.GetRequiredLinqArgument(call, 0)))
            : GetArguments(call).SelectMany(GetArgumentTypes).Where(ReachableTypes.IsObjectType);

    private static IEnumerable<ITypeSymbol> GetArgumentTypes(IOperation argument)
        => ProofRules.IsSequence(argument)
            ? GetElementType(argument) is ITypeSymbol Element ? [Element] : []
            : argument.Type is ITypeSymbol Type ? [Type] : [];

    private static List<ITypeSymbol> GetTypes(IOperation value)
        => (ProofRules.IsSequence(value) ? GetElementType(value) : value.Type) is ITypeSymbol Type ? ReachableTypes.Get(Type) : [];

    private static ITypeSymbol? GetElementType(IOperation sequence)
        => TypeRules.GetEnumerableElementType(OperationRules.GetDeclaredType(ProofRules.ResolveSequence(sequence)))?.WithNullableAnnotation(NullableAnnotation.NotAnnotated);

    // The arguments, and the elements of those that are tuples.
    private static IEnumerable<IOperation> GetArguments(IInvocationOperation call)
        => call.Arguments.SelectMany(p => GetElements(p.Value));

    private static IEnumerable<IOperation> GetElements(IOperation argument)
        => OperationRules.StripImplicitConversion(argument) is ITupleOperation Tuple ? Tuple.Elements.SelectMany(GetElements) : [OperationRules.StripImplicitConversion(argument)];

    private static UnsupportedException CreateUnsupportedArgument(IInvocationOperation call, IOperation argument)
        => UnsupportedException.Create(UnsupportedCode.UnsupportedHelper, $"The argument {argument.Syntax} of the contract helper {call.TargetMethod.Name} is not an object that can change.", argument.Syntax.GetLocation());

    // The state on entry exists only in the postconditions of a method that is neither a constructor nor asynchronous. A function changes nothing.
    private bool CheckPostcondition(DafnyWriter writer, IInvocationOperation call, Counterpart counterpart, string functionText = TrueText)
    {
        if (state.CurrentCondition is not { IsPostcondition: true, Member: { MethodKind: not (MethodKind.Constructor or MethodKind.StaticConstructor), IsAsync: false } Member } || TypeRules.IsTaskType(Member.ReturnType))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedHelper, $"The contract helper {call.TargetMethod.Name} is supported only in the postconditions of a method that is neither a constructor nor asynchronous.", call.Syntax.GetLocation());

        if (state.IsInMethodClause)
            return true;

        writer.WriteText(functionText, counterpart);
        return false;
    }

    private void AddElements(IInvocationOperation call, IOperation sequence, string variable, List<object> partList, Counterpart counterpart)
    {
        if (GetElementType(sequence) is not ITypeSymbol ElementType || !ReachableTypes.IsObjectType(ElementType))
            throw CreateUnsupportedArgument(call, sequence);

        DafnyWriter Type = TranslateType(ElementType, call, counterpart);

        partList.AddRange([$" && !({variable} is ", Type, $" && ({variable} as ", Type, ") in ", TranslateOldValue(call, sequence), ")"]);
    }

    // A span that cannot be written changes nothing.
    private void AddSpan(IOperation span, string variable, List<object> partList, List<object> spanPartList)
    {
        if (!TypeRules.IsWritableSpan(span.Type))
            return;

        DafnyWriter Span = new();
        string Position = state.CreateBoundVariable();

        valueWriter.WriteValue(Span, span);
        partList.AddRange([" && !(", Span, $".WritableSpan? && {variable} == ", Span, ".Array)"]);
        spanPartList.AddRange([" && (", Span, $".WritableSpan? ==> forall {Position}: int {{:nowarn}} | 0 <= {Position} < ", Span, ".Array.Length && !(", Span, $".Start <= {Position} < ", Span, ".Start + ", Span, ".Count) :: ", Span, $".Array[{Position}] == old(", Span, $".Array[{Position}]))"]);
    }

    private DafnyWriter TranslateOldValue(IInvocationOperation call, IOperation value)
    {
        DafnyWriter Text = TranslateValue(call, value);

        // An old value is already that on entry.
        if (analysis.FindStatefulPart(value, member: null) is null || (value is IUnaryOperation Unary && OperatorRules.IsOld(Unary.OperatorKind)))
            return Text;

        DafnyWriter Old = new();

        ValueText.WriteParts(Old, Counterpart.Of(value.Syntax), "old(", Text, ")");
        return Old;
    }

    // The value, or the elements of a span or of a sequence given by a helper.
    private DafnyWriter TranslateValue(IInvocationOperation call, IOperation value)
    {
        if (TypeRules.IsSpan(value.Type) || ProofRules.IsSequence(value))
            return sequences.TranslateLinqSequence(call, value);

        DafnyWriter Text = new();

        valueWriter.WriteValue(Text, value);
        return Text;
    }

    private DafnyWriter TranslateType(ITypeSymbol type, IInvocationOperation call, Counterpart counterpart)
    {
        DafnyWriter Text = new();

        if (type is INamedTypeSymbol Named)
            dependencies.RequireType(Named);

        types.WriteTraitType(Text, type, counterpart, call.Syntax.GetLocation());
        return Text;
    }
}
