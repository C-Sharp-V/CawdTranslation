namespace CSharpV.Cawd.Translation.Expressions;

using System;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates the creation of frozen collections, <c>ToFrozenDictionary</c> and <c>ToFrozenSet</c>, on the source of a LINQ call (see the Frozen Collections section of the specification).
/// </summary>
/// <param name="hoister">Hoists the parts of expressions.</param>
/// <param name="parts">Writes the parts of calls.</param>
/// <param name="sequences">Translates the sources and the queries of LINQ calls to Dafny expressions on sequences.</param>
internal sealed class FrozenCollectionWriter(ValueHoister hoister, CallParts parts, SequenceWriter sequences)
{
    /// <summary>
    /// Writes the creation of a frozen collection into a temporary variable, with the test of the exception thrown for a duplicate key.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="invocation">The call that creates the collection.</param>
    /// <exception cref="UnsupportedException">The creation is not supported.</exception>
    /// <remarks>
    /// var &lt;&lt;temporary&gt;&gt;: Outcome&lt;&lt;&lt;type&gt;&gt;&gt; := FrozenDictionaryOf(&lt;&lt;keys&gt;&gt;, &lt;&lt;values&gt;&gt;);, with its exception exit, or
    /// var &lt;&lt;temporary&gt;&gt;: &lt;&lt;type&gt;&gt; := FrozenSetOf(&lt;&lt;items&gt;&gt;);, where the keys and the values are LinqSelect of the sequence of the source.
    /// </remarks>
    public void WriteFrozenCreation(DafnyWriter writer, IInvocationOperation invocation)
    {
        Counterpart NameCounterpart = LinqRules.GetLinqCounterpart(invocation);
        Location CreationLocation = invocation.Syntax.GetLocation();
        IMethodSymbol Method = (invocation.TargetMethod.ReducedFrom ?? invocation.TargetMethod).OriginalDefinition;
        int ComparerOrdinal = Method.Parameters.Length - 1;
        ITypeSymbol Type = invocation.Type ?? throw new InvalidOperationException($"The call {invocation.Syntax} has no type.");

        if (Method.Parameters[ComparerOrdinal].Type is not INamedTypeSymbol { Name: "IEqualityComparer" } || !IsUntranslatedComparer(LinqRules.GetLinqArgument(invocation, ComparerOrdinal)))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall, $"The comparer of {invocation.Syntax} is not omitted, null or a property of StringComparer.", CreationLocation);

        BodyContext Context = hoister.GetCurrentBody(invocation);
        DafnyWriter Source = sequences.TranslateLinqSource(invocation);
        DafnyWriter Call = new();

        if (Method.Name == LinqRules.ToFrozenSetName)
        {
            ValueText.WriteParts(Call, NameCounterpart, "FrozenSetOf(", Source, ")");
            Context.Checks?.WriteCallCheck(NameCounterpart);
            writer.Append(Context.DirectOperation == invocation ? Call : hoister.WriteValueTemporary(Context, Call, Type, NameCounterpart, CreationLocation));
            return;
        }

        DafnyWriter Keys = new();
        DafnyWriter Values = new();

        ValueText.WriteParts(Keys, NameCounterpart, "LinqSelect(", Source, ", ", sequences.TranslateLinqArgument(invocation, 1), ")");

        if (Method.Parameters.Length == 4)
            ValueText.WriteParts(Values, NameCounterpart, "LinqSelect(", Source, ", ", sequences.TranslateLinqArgument(invocation, 2), ")");
        else
            Values.Append(Source);

        ValueText.WriteParts(Call, NameCounterpart, "FrozenDictionaryOf(", Keys, ", ", Values, ")");
        writer.Append(parts.WriteThrowingCall(Context, Type, Call, NameCounterpart));
    }

    // A comparer that the translation doesn't write, since the comparer of a frozen collection is not known to Dafny: omitted, null, or a static property of
    // StringComparer, which reads no state.
    private static bool IsUntranslatedComparer(IOperation? comparer)
        => LinqRules.IsDefaultComparer(comparer) ||
           (comparer is IConversionOperation { IsImplicit: true } Conversion ? Conversion.Operand : comparer) is IPropertyReferenceOperation { Property: { IsStatic: true, ContainingType: { Name: "StringComparer", ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } } } };
}
