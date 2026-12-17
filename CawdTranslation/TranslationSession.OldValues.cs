namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates the old values of the C#V compiler in postconditions, as specified in the C#V Extensions section of the specification.
/// </content>
internal sealed partial class TranslationSession
{
    // The name of the C#V old operator. Its operator kind is not declared by the Roslyn assemblies that the library is built against, but by those of the C#V
    // compiler, which the caller uses to create the compilation.
    private const string OldName = "Old";

    // The incoming values of the ref parameters of the code member, which replace the parameters of the synthetic method in the operand of an old value.
    private readonly Dictionary<IParameterSymbol, DafnyWriter> OldValueParameterTable = new(SymbolEqualityComparer.Default);

    // The code member whose condition is being written, or null outside a condition.
    private IMethodSymbol? ConditionMember;

    // Whether the postconditions being written are those of a function, which has no old state.
    private bool IsWritingFunctionContract;

    private static bool IsOld(UnaryOperatorKind kind)
        => string.Equals(kind.ToString(), OldName, StringComparison.Ordinal);

    // old(<<operand>>) if the operand reads mutable state, and <<operand>> otherwise, since Dafny warns about old applied to an expression that doesn't read the
    // heap. In a function, the state on entry is the state on exit.
    private void WriteOldValue(DafnyWriter writer, IUnaryOperation old)
    {
        IOperation Operand = old.Operand;
        bool IsReadingState = FindStatefulPart(Operand, member: null) is not null;

        if (ConditionMember is { MethodKind: MethodKind.Constructor } Constructor && (IsReadingState || OperationRules.UsesThis(Operand)))
            throw UnsupportedException.Create(UnsupportedCode.OldValueInConstructor, $"The old value {old.Syntax} in a postcondition of {Constructor.ToDisplayString()} reads mutable state or uses this.", old.Syntax.GetLocation());

        if (!IsReadingState || IsWritingFunctionContract)
        {
            WriteOldOperand(writer, Operand);
            return;
        }

        Counterpart OperatorCounterpart = GetOperatorCounterpart(old);

        writer.Write("old", OperatorCounterpart);
        writer.Write("(", OperatorCounterpart);
        WriteOldOperand(writer, Operand);
        writer.Write(")", OperatorCounterpart);
    }

    // In the operand, a ref parameter is its incoming value.
    private void WriteOldOperand(DafnyWriter writer, IOperation operand)
    {
        Dictionary<IParameterSymbol, DafnyWriter> SavedTable = new(SymbolEqualityComparer.Default);

        foreach (KeyValuePair<IParameterSymbol, DafnyWriter> Entry in OldValueParameterTable)
        {
            SavedTable[Entry.Key] = ParameterSubstitutionTable[Entry.Key];
            ParameterSubstitutionTable[Entry.Key] = Entry.Value;
        }

        try
        {
            WriteValue(writer, operand);
        }
        finally
        {
            foreach (KeyValuePair<IParameterSymbol, DafnyWriter> Entry in SavedTable)
                ParameterSubstitutionTable[Entry.Key] = Entry.Value;
        }
    }

    // The incoming value of each ref parameter of the code member, for the parameter of the synthetic method at the same position.
    private void SetOldValueParameters(BoundCondition condition)
    {
        IMethodSymbol Member = condition.Condition.Member;
        IMethodSymbol Synthetic = condition.Synthetic;

        OldValueParameterTable.Clear();

        for (int i = 0; i < Synthetic.Parameters.Length && i < Member.Parameters.Length; i++)
        {
            if (Member.Parameters[i].RefKind != RefKind.Ref)
                continue;

            DafnyWriter Incoming = new();

            Incoming.WriteText(GetIncomingName(Member.Parameters[i]), condition.Condition.AttributeCounterpart);
            OldValueParameterTable[Synthetic.Parameters[i]] = Incoming;
        }
    }
}
