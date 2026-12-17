namespace CSharpV.Cawd.Translation;

using System;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates the creation of frozen collections, ToFrozenDictionary and ToFrozenSet, on the source of a LINQ call (see the Frozen Collections section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    // A comparer that the translation doesn't write, since the comparer of a frozen collection is not known to Dafny: omitted, null, or a static property of
    // StringComparer, which reads no state.
    private static bool IsUntranslatedComparer(IOperation? comparer)
        => LinqRules.IsDefaultComparer(comparer) ||
           (comparer is IConversionOperation { IsImplicit: true } Conversion ? Conversion.Operand : comparer) is IPropertyReferenceOperation { Property: { IsStatic: true, ContainingType: { Name: "StringComparer", ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } } } };

    // var <<temporary>>: Outcome<<<type>>> := FrozenDictionaryOf(<<keys>>, <<values>>);, with its exception exit, or
    // var <<temporary>>: <<type>> := FrozenSetOf(<<items>>);, where the keys and the values are LinqSelect of the sequence of the source.
    private void WriteFrozenCreation(DafnyWriter writer, IInvocationOperation invocation)
    {
        Counterpart NameCounterpart = LinqRules.GetLinqCounterpart(invocation);
        Location CreationLocation = invocation.Syntax.GetLocation();
        IMethodSymbol Method = (invocation.TargetMethod.ReducedFrom ?? invocation.TargetMethod).OriginalDefinition;
        int ComparerOrdinal = Method.Parameters.Length - 1;
        ITypeSymbol Type = invocation.Type ?? throw new InvalidOperationException($"The call {invocation.Syntax} has no type.");

        if (Method.Parameters[ComparerOrdinal].Type is not INamedTypeSymbol { Name: "IEqualityComparer" } || !IsUntranslatedComparer(LinqRules.GetLinqArgument(invocation, ComparerOrdinal)))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall, $"The comparer of {invocation.Syntax} is not omitted, null or a property of StringComparer.", CreationLocation);

        BodyContext Context = Hoister.GetCurrentBody(invocation);
        DafnyWriter Source = TranslateLinqSource(invocation);
        DafnyWriter Call = new();

        if (Method.Name == LinqRules.ToFrozenSetName)
        {
            ValueText.WriteParts(Call, NameCounterpart, "FrozenSetOf(", Source, ")");
            writer.Append(Context.DirectOperation == invocation ? Call : Hoister.WriteValueTemporary(Context, Call, Type, NameCounterpart, CreationLocation));
            return;
        }

        DafnyWriter Keys = new();
        DafnyWriter Values = new();

        ValueText.WriteParts(Keys, NameCounterpart, "LinqSelect(", Source, ", ", TranslateLinqArgument(invocation, 1), ")");

        if (Method.Parameters.Length == 4)
            ValueText.WriteParts(Values, NameCounterpart, "LinqSelect(", Source, ", ", TranslateLinqArgument(invocation, 2), ")");
        else
            Values.Append(Source);

        ValueText.WriteParts(Call, NameCounterpart, "FrozenDictionaryOf(", Keys, ", ", Values, ")");
        writer.Append(Parts.WriteThrowingCall(Context, Type, Call, NameCounterpart));
    }
}
