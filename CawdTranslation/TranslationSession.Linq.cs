namespace CSharpV.Cawd.Translation;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates LINQ calls to Dafny expressions on sequences: chains, queries and materializations (see the LINQ section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    // A query or a materialization, written where a value is expected. A chain is translated only as the source of another call, a spread element or the
    // collection of a foreach statement.
    private void WriteLinqCall(DafnyWriter writer, IInvocationOperation invocation)
    {
        string Name = invocation.TargetMethod.Name;
        Location CallLocation = invocation.Syntax.GetLocation();

        LinqRules.CheckLinqCall(invocation);

        if (LinqRules.ChainNames.Contains(Name))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedLinqCall, $"The LINQ chain {invocation.Syntax} is not consumed in the expression where it is written.", CallLocation);

        if (LinqRules.QueryNames.Contains(Name))
        {
            Sequences.WriteLinqQuery(writer, invocation);
            return;
        }

        if (invocation.Type is not IArrayTypeSymbol ArrayType)
        {
            IOperation Source = LinqRules.GetRequiredLinqArgument(invocation, 0);

            WriteCollection(writer, invocation, invocation.Type, [(Source, true, Counterpart.Of(Source.Syntax))], LinqRules.GetLinqCounterpart(invocation));
            return;
        }

        DafnyWriter Sequence = Sequences.TranslateLinqSource(invocation);

        Arrays.WriteArrayFromSequence(writer, invocation, ArrayType, Sequence, LinqRules.GetLinqCounterpart(invocation));
    }
}
