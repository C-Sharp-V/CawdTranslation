namespace CSharpV.Cawd.Translation.Expressions;

using System.Collections.Immutable;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates the contract helpers, the members of the class <c>Proof</c>, in the conditions of contracts (see the Contract Helpers section of the specification).
/// </summary>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="sequences">Translates the sources of LINQ calls.</param>
/// <param name="calculations">Writes calculations with exact numbers.</param>
/// <param name="frames">Writes the helpers on objects.</param>
/// <param name="calls">Writes the helpers on calls.</param>
/// <param name="state">The state of the translation of a body.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed class ProofWriter(MethodAnalysis analysis, SequenceWriter sequences, ExactCalculationWriter calculations, FrameHelperWriter frames, NamedCallWriter calls, TranslationState state, IValueWriter valueWriter)
{
    // The quantifiers can have no trigger, which Dafny reports as a warning.
    private const string QuantifierAttribute = "{:nowarn}";

    /// <summary>
    /// Writes an operation that uses a helper: a call, the count or an element of a sequence, or the declaration of a variable that holds a sequence.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="operation">The operation.</param>
    /// <returns><see langword="true"/> if the operation is written; <see langword="false"/> if it is not that of a helper.</returns>
    /// <exception cref="UnsupportedException">The helper is not supported, or is used in a way that is not supported.</exception>
    public bool TryWriteHelper(DafnyWriter writer, IOperation operation)
    {
        switch (operation)
        {
            case IPropertyReferenceOperation Member when ProofRules.IsSequenceMember(Member):
                WriteSequenceMember(writer, Member);
                return true;
            case IIsPatternOperation IsPattern when ProofRules.IsSequenceVariable(IsPattern):
                writer.WriteText("true", Counterpart.Of(IsPattern.Syntax));
                return true;
            case IUnaryOperation when ProofRules.IsSequence(operation):
                // The operator is written as for any old value.
                CheckSequenceUse(operation);
                return false;
            case IInvocationOperation Split when ProofRules.IsSequence(Split):
                CheckSequenceUse(Split);
                WriteSplit(writer, Split);
                return true;
            case IInvocationOperation Invocation when ProofRules.IsHelper(Invocation.TargetMethod):
                WriteCall(writer, Invocation);
                return true;
            case IPropertyReferenceOperation or ILocalReferenceOperation when ProofRules.IsSequence(operation):
                CheckSequenceUse(operation);
                _ = sequences.TryWriteSequence(writer, operation, Counterpart.Of(operation.Syntax));
                return true;
            default:
                return false;
        }
    }

    private void WriteCall(DafnyWriter writer, IInvocationOperation call)
    {
        switch (call.TargetMethod.Name)
        {
            case ProofRules.ForAllName:
                WriteRangeQuantifier(writer, call, "forall");
                break;
            case ProofRules.ExistsName:
                WriteRangeQuantifier(writer, call, "exists");
                break;
            case ProofRules.ForAllPairsName:
                WritePairQuantifier(writer, call);
                break;
            case ProofRules.HasSameElementsName:
                WriteSameElements(writer, call);
                break;
            case ProofRules.FitsName:
                calculations.WriteFits(writer, call);
                break;
            case ProofRules.IsUnmodifiedName:
                frames.WriteIsUnmodified(writer, call);
                break;
            case ProofRules.ModifiesOnlyName:
                frames.WriteModifiesOnly(writer, call);
                break;
            case ProofRules.SucceedsName:
                calls.WriteSucceeds(writer, call);
                break;
            case ProofRules.IsSafeCallName:
                calls.WriteIsSafeCall(writer, call);
                break;
            case ProofRules.IsNewName:
                frames.WriteIsNew(writer, call);
                break;
            default:
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedHelper, $"The contract helper {call.TargetMethod.Name} is not supported.", call.Syntax.GetLocation());
        }
    }

    // SplitText(<<text>>, <<separator>>).
    private void WriteSplit(DafnyWriter writer, IInvocationOperation call)
        => ValueText.WriteParts(writer, LinqRules.GetLinqCounterpart(call), "SplitText(", sequences.TranslateLinqArgument(call, 0), ", ", sequences.TranslateLinqArgument(call, 1), ")");

    // HasSameElements(<<items>>, <<other>>), whose postcondition states what a caller needs: the same count, and the elements of one are those of the other.
    private void WriteSameElements(DafnyWriter writer, IInvocationOperation call)
    {
        IOperation Items = LinqRules.GetRequiredLinqArgument(call, 0);
        IOperation Other = LinqRules.GetRequiredLinqArgument(call, 1);
        ITypeSymbol? ItemType = TypeRules.GetEnumerableElementType(OperationRules.GetDeclaredType(ProofRules.ResolveSequence(Items)));
        ITypeSymbol? OtherType = TypeRules.GetEnumerableElementType(OperationRules.GetDeclaredType(ProofRules.ResolveSequence(Other)));

        if (ItemType is null || !ItemType.Equals(OtherType, SymbolEqualityComparer.Default))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedHelper, $"The elements of {Items.Syntax} and {Other.Syntax} in {call.Syntax} have different types.", call.Syntax.GetLocation());

        ValueText.WriteParts(writer, LinqRules.GetLinqCounterpart(call), "HasSameElements(", sequences.TranslateLinqSequence(call, Items), ", ", sequences.TranslateLinqSequence(call, Other), ")");
    }

    // (forall <<i>>: int32 | <<start>> <= <<i>> < <<end>> :: <<condition>>), or the same with exists.
    private void WriteRangeQuantifier(DafnyWriter writer, IInvocationOperation call, string quantifier)
    {
        Counterpart NameCounterpart = LinqRules.GetLinqCounterpart(call);
        string Bound = state.CreateBoundVariable();

        ValueText.WriteParts(writer, NameCounterpart, $"({quantifier} {Bound}: int32 {QuantifierAttribute} | ", sequences.TranslateLinqArgument(call, 0), $" <= {Bound} < ", sequences.TranslateLinqArgument(call, 1), " :: ");
        WriteFunctionResult(writer, LinqRules.GetRequiredLinqArgument(call, 2), [CreateText(Bound, NameCounterpart)], NameCounterpart);
        writer.Write(")", NameCounterpart);
    }

    // (forall <<i>>, <<j>> | <<lower>> <= <<i>> < <<j>> < <<upper>> :: <<condition>>), on the elements at the positions i and j.
    private void WritePairQuantifier(DafnyWriter writer, IInvocationOperation call)
    {
        Counterpart NameCounterpart = LinqRules.GetLinqCounterpart(call);
        string First = state.CreateBoundVariable();
        string Second = state.CreateBoundVariable();
        DafnyWriter FirstElement = new();
        DafnyWriter SecondElement = new();

        sequences.GetIndexedForm(call, LinqRules.GetRequiredLinqArgument(call, 0), out DafnyWriter Element, out DafnyWriter? Lower, out DafnyWriter Upper);
        ValueText.WriteParts(FirstElement, NameCounterpart, Element, $"[{First}]");
        ValueText.WriteParts(SecondElement, NameCounterpart, Element, $"[{Second}]");
        ValueText.WriteParts(writer, NameCounterpart, $"(forall {First}: int, {Second}: int {QuantifierAttribute} | ", Lower ?? CreateText("0", NameCounterpart), $" <= {First} < {Second} < ", Upper, " :: ");
        WriteFunctionResult(writer, LinqRules.GetRequiredLinqArgument(call, 1), [FirstElement, SecondElement], NameCounterpart);
        writer.Write(")", NameCounterpart);
    }

    // The result of a function for the variables of a quantifier. The parameters of a lambda are replaced with their values in its body, which is then a part of
    // the quantifier and not of a Dafny function, so that it can read mutable state.
    private void WriteFunctionResult(DafnyWriter writer, IOperation function, ImmutableArray<DafnyWriter> arguments, Counterpart counterpart)
    {
        if (!ProofRules.IsHelperLambda(function, out IAnonymousFunctionOperation? Lambda))
        {
            writer.Write("(", counterpart);
            valueWriter.WriteValue(writer, function);
            writer.Write(")(", counterpart);

            for (int i = 0; i < arguments.Length; i++)
                ValueText.WriteParts(writer, counterpart, i > 0 ? ", " : string.Empty, arguments[i]);

            writer.Write(")", counterpart);
            return;
        }

        if (Lambda.Body.Operations is not [IReturnOperation { ReturnedValue: IOperation Value }])
            throw UnsupportedException.Create(UnsupportedCode.LambdaWithState, $"The body of the lambda {Lambda.Syntax} is not an expression or a block with only a return statement.", Lambda.Syntax.GetLocation());

        ImmutableArray<IParameterSymbol> Parameters = Lambda.Symbol.Parameters;

        for (int i = 0; i < Parameters.Length; i++)
            state.ParameterSubstitutionTable[Parameters[i]] = arguments[i];

        try
        {
            valueWriter.WriteValue(writer, Value);
        }
        finally
        {
            foreach (IParameterSymbol Parameter in Parameters)
                _ = state.ParameterSubstitutionTable.Remove(Parameter);
        }
    }

    // (|<<sequence>>| as int32) or <<sequence>>[<<index>>].
    private void WriteSequenceMember(DafnyWriter writer, IPropertyReferenceOperation member)
    {
        Counterpart MemberCounterpart = Counterpart.Of(member.Syntax);
        DafnyWriter Sequence = new();

        _ = sequences.TryWriteSequence(Sequence, member.Instance ?? member, MemberCounterpart);

        if (member.Property.IsIndexer)
        {
            ValueText.WriteParts(writer, MemberCounterpart, Sequence, "[");
            valueWriter.WriteValue(writer, member.Arguments[0].Value);
            writer.Write("]", MemberCounterpart);
        }
        else
        {
            ValueText.WriteParts(writer, MemberCounterpart, "(|", Sequence, "| as int32)");
        }
    }

    // A sequence has no translation as an object: it can only be the source of a LINQ call, the argument of a helper or of a sequence parameter, the operand of
    // old, or the receiver of its count and of its indexer.
    private void CheckSequenceUse(IOperation sequence)
    {
        IOperation Current = sequence;

        while (Current.Parent is IConversionOperation { IsImplicit: true } || (Current.Parent is IUnaryOperation Unary && OperatorRules.IsOld(Unary.OperatorKind)))
            Current = Current.Parent;

        bool IsSupported = Current.Parent switch
        {
            IArgumentOperation { Parent: IInvocationOperation Invocation } when LinqRules.IsLinqMethod(Invocation.TargetMethod) || ProofRules.IsHelper(Invocation.TargetMethod) => true,
            IArgumentOperation { Parameter: IParameterSymbol Parameter } => analysis.IsSequenceParameter(Parameter.OriginalDefinition),
            IPropertyReferenceOperation Member => ProofRules.IsSequenceMember(Member),
            IIsPatternOperation IsPattern => ProofRules.IsSequenceVariable(IsPattern),
            _ => false,
        };

        if (!IsSupported)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedHelper, $"The sequence {sequence.Syntax} is used other than as the source of a LINQ call, the argument of a contract helper or of a sequence parameter, or for its count and its elements.", sequence.Syntax.GetLocation());
    }

    private static DafnyWriter CreateText(string text, Counterpart counterpart)
    {
        DafnyWriter Writer = new();

        Writer.WriteText(text, counterpart);
        return Writer;
    }
}
