namespace CSharpV.Cawd.Translation;

using System;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates the creation of frozen collections, ToFrozenDictionary and ToFrozenSet, on the source of a LINQ call (see the Frozen Collections section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    private const string FrozenDictionaryName = "System.Collections.Frozen.FrozenDictionary";
    private const string FrozenSetName = "System.Collections.Frozen.FrozenSet";
    private const string ToFrozenDictionaryName = "ToFrozenDictionary";
    private const string ToFrozenSetName = "ToFrozenSet";

    // ToFrozenDictionary with a key selector, and an element selector or not, or ToFrozenSet, with an optional comparer.
    private static bool IsFrozenCreation(IMethodSymbol method)
        => (method.ReducedFrom ?? method).OriginalDefinition is { IsExtensionMethod: true, ContainingType: INamedTypeSymbol Type } Method &&
           ((AttributeRules.GetFullName(Type) == FrozenDictionaryName && Method.Name == ToFrozenDictionaryName && Method.Parameters.Length >= 2 && TypeRules.IsFuncType(Method.Parameters[1].Type)) ||
            (AttributeRules.GetFullName(Type) == FrozenSetName && Method.Name == ToFrozenSetName));

    // A comparer that the translation doesn't write, since the comparer of a frozen collection is not known to Dafny: omitted, null, or a static property of
    // StringComparer, which reads no state.
    private static bool IsUntranslatedComparer(IOperation? comparer)
        => IsDefaultComparer(comparer) ||
           (comparer is IConversionOperation { IsImplicit: true } Conversion ? Conversion.Operand : comparer) is IPropertyReferenceOperation { Property: { IsStatic: true, ContainingType: { Name: "StringComparer", ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } } } };

    // var <<temporary>>: Outcome<<<type>>> := FrozenDictionaryOf(<<keys>>, <<values>>);, with its exception exit, or
    // var <<temporary>>: <<type>> := FrozenSetOf(<<items>>);, where the keys and the values are LinqSelect of the sequence of the source.
    private void WriteFrozenCreation(DafnyWriter writer, IInvocationOperation invocation)
    {
        Counterpart NameCounterpart = GetLinqCounterpart(invocation);
        Location CreationLocation = invocation.Syntax.GetLocation();
        IMethodSymbol Method = (invocation.TargetMethod.ReducedFrom ?? invocation.TargetMethod).OriginalDefinition;
        int ComparerOrdinal = Method.Parameters.Length - 1;
        ITypeSymbol Type = invocation.Type ?? throw new InvalidOperationException($"The call {invocation.Syntax} has no type.");

        if (Method.Parameters[ComparerOrdinal].Type is not INamedTypeSymbol { Name: "IEqualityComparer" } || !IsUntranslatedComparer(GetLinqArgument(invocation, ComparerOrdinal)))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall, $"The comparer of {invocation.Syntax} is not omitted, null or a property of StringComparer.", CreationLocation);

        BodyContext Context = GetCurrentBody(invocation);
        DafnyWriter Source = TranslateLinqSource(invocation);
        DafnyWriter Call = new();

        if (Method.Name == ToFrozenSetName)
        {
            WriteParts(Call, NameCounterpart, "FrozenSetOf(", Source, ")");
            writer.Append(Context.DirectOperation == invocation ? Call : WriteValueTemporary(Context, Call, Type, NameCounterpart, CreationLocation));
            return;
        }

        DafnyWriter Keys = new();
        DafnyWriter Values = new();

        WriteParts(Keys, NameCounterpart, "LinqSelect(", Source, ", ", TranslateLinqArgument(invocation, 1), ")");

        if (Method.Parameters.Length == 4)
            WriteParts(Values, NameCounterpart, "LinqSelect(", Source, ", ", TranslateLinqArgument(invocation, 2), ")");
        else
            Values.Append(Source);

        WriteParts(Call, NameCounterpart, "FrozenDictionaryOf(", Keys, ", ", Values, ")");
        writer.Append(WriteThrowingCall(Context, Type, Call, NameCounterpart));
    }
}
