namespace CSharpV.Cawd.Translation;

using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates the conditions of contracts to the <c>requires</c> and <c>ensures</c> clauses of methods (see the Contract Clauses and Conditions sections of the
/// specification).
/// </summary>
internal sealed partial class TranslationSession
{
    private const string RequiresKeyword = "requires";
    private const string EnsuresKeyword = "ensures";

    // The translated values that replace the local variables of the synthetic method of a condition, such as its return value.
    private readonly Dictionary<ILocalSymbol, string> LocalSubstitutionTable = new(SymbolEqualityComparer.Default);

    // The type parameters of the code member that replace those of the synthetic method of a condition.
    private readonly Dictionary<ITypeParameterSymbol, ITypeParameterSymbol> TypeParameterSubstitutionTable = new(SymbolEqualityComparer.Default);

    /// <summary>
    /// Writes the frame clause of a method, preceded by a <c>requires</c> clause for each precondition of its code member, and followed by an <c>ensures</c>
    /// clause for each postcondition, written <c>ensures result.Normal? ==&gt; (&lt;&lt;postcondition&gt;&gt;)</c> for a method that can throw.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="member">The code member.</param>
    /// <param name="counterpart">The counterpart of the frame clause.</param>
    /// <param name="isThrowing">Whether the method can throw.</param>
    private void WriteFrameWithContracts(DafnyWriter writer, IMethodSymbol member, Counterpart counterpart, bool isThrowing)
    {
        WriteRequiresClauses(writer, member);
        WriteFrame(writer, counterpart);
        WriteEnsuresClauses(writer, member, isThrowing);
    }

    /// <summary>
    /// Writes a <c>requires</c> clause for each precondition of a code member.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="member">The code member.</param>
    private void WriteRequiresClauses(DafnyWriter writer, IMethodSymbol member)
    {
        // The Dafny constructors cannot use this in a requires clause, and their body methods get the invariant after their facts.
        if (member.MethodKind != MethodKind.Constructor)
            WriteThisInvariantClause(writer, member);

        foreach (BoundCondition Condition in GetPreconditions(member))
            _ = Recover(() => WriteClause(writer, RequiresKeyword, Condition, GetParameterWriters(member, Condition, isPostcondition: false, isThrowing: false), returnValue: null, thisReplacement: null, isGuarded: false));

        // Constructors get no clause from nullable analysis attributes.
        if (member.MethodKind != MethodKind.Constructor)
            WriteAttributeRequiresClauses(writer, member);
    }

    /// <summary>
    /// Writes an <c>ensures</c> clause for each postcondition of a code member.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="member">The code member.</param>
    /// <param name="isThrowing">Whether the method can throw.</param>
    /// <param name="thisReplacement">The translation of <c>this</c>, or <see langword="null"/> to translate it as in the members of the type.</param>
    /// <param name="isFunction">Whether the clauses are those of a function, where an old value is its operand.</param>
    private void WriteEnsuresClauses(DafnyWriter writer, IMethodSymbol member, bool isThrowing, string? thisReplacement = null, bool isFunction = false)
    {
        IsWritingFunctionContract = isFunction;

        try
        {
            foreach (BoundCondition Condition in GetBoundConditions(member).Where(p => p.Condition.IsPostcondition))
                _ = Recover(() => WriteClause(writer, EnsuresKeyword, Condition, GetParameterWriters(member, Condition, isPostcondition: true, isThrowing), GetReturnValueName(member, isThrowing), thisReplacement, isGuarded: isThrowing));
        }
        finally
        {
            IsWritingFunctionContract = false;
        }

        if (member.MethodKind != MethodKind.Constructor)
            WriteAttributeEnsuresClauses(writer, member, isThrowing);
    }

    /// <summary>
    /// Writes a <c>requires</c> clause for each precondition of the accessor of a member given to an initializer constructor, where <c>value</c> is the parameter
    /// of the member.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="member">The member.</param>
    /// <param name="parameter">The name of the parameter of the member.</param>
    private void WriteInitMemberRequiresClauses(DafnyWriter writer, ISymbol member, string parameter)
    {
        if (member is not IPropertySymbol { SetMethod: IMethodSymbol Accessor })
            return;

        foreach (BoundCondition Condition in GetPreconditions(Accessor))
        {
            DafnyWriter Value = new();

            _ = Recover(() =>
            {
                CheckBypassedPrecondition(Condition);
                Value.WriteText(parameter, CounterpartOf(member));
                WriteClause(writer, RequiresKeyword, Condition, [Value], returnValue: null, thisReplacement: null, isGuarded: false);
            });
        }
    }

    /// <summary>
    /// Writes <c>assert &lt;&lt;condition&gt;&gt;;</c> for each precondition of the accessor of a member that an assignment bypasses, where <c>value</c> is the
    /// assigned value.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="member">The assigned member.</param>
    /// <param name="value">The translation of the assigned value, which is not a call nor a creation.</param>
    /// <exception cref="UnsupportedException">A precondition uses <c>this</c>.</exception>
    private void WriteBypassedAsserts(DafnyWriter writer, ISymbol member, DafnyWriter value)
    {
        foreach (BoundCondition Condition in GetBypassedPreconditions(member))
        {
            Counterpart AttributeCounterpart = Condition.Condition.AttributeCounterpart;

            CheckBypassedPrecondition(Condition);
            writer.Write("assert", AttributeCounterpart);
            writer.WriteSpace();
            WriteCondition(writer, Condition, [value], returnValue: null, thisReplacement: null);
            writer.Write(";", AttributeCounterpart);
            writer.WriteLine();
        }
    }

    // The preconditions of the set or init accessor of a property, or none for a field.
    private List<BoundCondition> GetBypassedPreconditions(ISymbol member)
        => member is IPropertySymbol { SetMethod: IMethodSymbol Accessor } ? GetPreconditions(Accessor) : [];

    private List<BoundCondition> GetPreconditions(IMethodSymbol member)
        => [.. GetBoundConditions(member).Where(p => !p.Condition.IsPostcondition)];

    /// <summary>
    /// Checks that a precondition of an accessor that an assignment bypasses doesn't use <c>this</c>.
    /// </summary>
    /// <param name="condition">The precondition.</param>
    /// <exception cref="UnsupportedException">The precondition uses <c>this</c>.</exception>
    private static void CheckBypassedPrecondition(BoundCondition condition)
    {
        if (UsesThis(condition.Operation))
            throw UnsupportedException.Create(UnsupportedCode.BypassedAccessorPreconditionWithThis, $"The condition {condition.Condition.Text} of the precondition tag of {condition.Condition.Member.ToDisplayString()} uses this, but an assignment bypasses the accessor.", condition.Condition.Attribute.GetLocation());
    }

    private static bool UsesThis(IOperation operation)
        => operation.DescendantsAndSelf().Any(p => p is IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.ContainingTypeInstance });

    // The translations of the parameters of the code member, with the condition attribute as their counterpart.
    private List<DafnyWriter> GetParameterWriters(IMethodSymbol member, BoundCondition condition, bool isPostcondition, bool isThrowing)
    {
        List<IParameterSymbol> ReferenceParameterList = GetReferenceParameters(member);
        List<DafnyWriter> WriterList = [];

        foreach (IParameterSymbol Parameter in member.Parameters)
        {
            DafnyWriter Name = new();

            Name.WriteText(GetConditionParameterName(Parameter, ReferenceParameterList, isPostcondition, isThrowing), condition.Condition.AttributeCounterpart);
            WriterList.Add(Name);
        }

        return WriterList;
    }

    // A ref parameter is its incoming value in a precondition. In a postcondition, an out or ref parameter is its final value: its return value, or its
    // position in the normal result of a method that can throw.
    private string GetConditionParameterName(IParameterSymbol parameter, List<IParameterSymbol> referenceParameterList, bool isPostcondition, bool isThrowing)
        => !isPostcondition ? (parameter.RefKind == RefKind.Ref ? GetIncomingName(parameter) : GetParameterName(parameter))
            : isThrowing && IsReferenceParameter(parameter) ? $"{ResultKeyword}.value.{referenceParameterList.IndexOf(parameter) + 1}"
            : GetParameterName(parameter);

    private void WriteClause(DafnyWriter writer, string keyword, BoundCondition condition, List<DafnyWriter> parameterList, string? returnValue, string? thisReplacement, bool isGuarded)
    {
        Counterpart AttributeCounterpart = condition.Condition.AttributeCounterpart;

        writer.Indent();
        writer.Write(keyword, AttributeCounterpart);
        writer.WriteSpace();

        if (isGuarded)
            writer.WriteText("result.Normal? ==> (", AttributeCounterpart);

        WriteCondition(writer, condition, parameterList, returnValue, thisReplacement);

        if (isGuarded)
            writer.Write(")", AttributeCounterpart);

        writer.WriteLine();
        writer.Unindent();
    }

    // In a postcondition, result is the return value of the method: result, or result.value if the method can throw, or result.value.0 if it also has out or
    // ref parameters.
    private static string GetReturnValueName(IMethodSymbol member, bool isThrowing)
        => !isThrowing ? ResultKeyword
            : GetReferenceParameters(member).Count > 0 ? $"{ResultKeyword}.value.0"
            : $"{ResultKeyword}.value";

    /// <summary>
    /// Writes the translation of a condition, where the parameters of the synthetic method are replaced by <paramref name="parameterList"/>, and its return value
    /// by <paramref name="returnValue"/>. A condition is not in a statement, so nothing can be hoisted from it.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="condition">The bound condition.</param>
    /// <param name="parameterList">The translations of the parameters of the code member.</param>
    /// <param name="returnValue">The translation of the return value, or <see langword="null"/> in a precondition.</param>
    /// <param name="thisReplacement">The translation of <c>this</c>, or <see langword="null"/> to translate it as in the members of the type.</param>
    /// <exception cref="UnsupportedException">The condition contains a call, a creation or a pattern variable.</exception>
    private void WriteCondition(DafnyWriter writer, BoundCondition condition, List<DafnyWriter> parameterList, string? returnValue, string? thisReplacement)
    {
        IOperation Operation = condition.Operation;
        IMethodSymbol Member = condition.Condition.Member;

        if (FindHoistedPart(Operation, isEffectChecked: false) is IOperation Part)
            throw UnsupportedException.Create(UnsupportedCode.ConditionNeedsHoisting, $"The condition {condition.Condition.Text} of {Member.ToDisplayString()} {GetHoistedConditionText(Part)}.", condition.Condition.Attribute.GetLocation());

        IMethodSymbol Synthetic = condition.Synthetic;
        BodyContext? PreviousBody = CurrentBody;
        string? PreviousThis = ThisReplacement;

        CurrentBody = null;
        ThisReplacement = thisReplacement;
        ConditionMember = Member;
        SetOldValueParameters(condition);

        for (int i = 0; i < Synthetic.Parameters.Length && i < parameterList.Count; i++)
            ParameterSubstitutionTable[Synthetic.Parameters[i]] = parameterList[i];

        for (int i = 0; i < Synthetic.TypeParameters.Length && i < Member.TypeParameters.Length; i++)
            TypeParameterSubstitutionTable[Synthetic.TypeParameters[i]] = Member.TypeParameters[i];

        if (condition.ReturnValue is ILocalSymbol ReturnValue && returnValue is not null)
            LocalSubstitutionTable[ReturnValue] = returnValue;

        try
        {
            WriteValue(writer, Operation);
        }
        finally
        {
            CurrentBody = PreviousBody;
            ThisReplacement = PreviousThis;
            ConditionMember = null;
            OldValueParameterTable.Clear();

            foreach (IParameterSymbol Parameter in Synthetic.Parameters)
                _ = ParameterSubstitutionTable.Remove(Parameter);

            foreach (ITypeParameterSymbol TypeParameter in Synthetic.TypeParameters)
                _ = TypeParameterSubstitutionTable.Remove(TypeParameter);

            if (condition.ReturnValue is ILocalSymbol Local)
                _ = LocalSubstitutionTable.Remove(Local);
        }
    }
}
