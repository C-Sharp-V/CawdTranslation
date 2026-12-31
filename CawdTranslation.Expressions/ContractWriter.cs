namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates the conditions of contracts and the nullable analysis attributes to the <c>requires</c> and <c>ensures</c> clauses of methods (see the Contract Clauses and Conditions sections of the specification).
/// </summary>
/// <param name="names">The names of the translation.</param>
/// <param name="conditions">The conditions of contracts.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="parts">Writes the parts of calls.</param>
/// <param name="recovery">Collects the unsupported features.</param>
/// <param name="dependencies">Records the types that the translated code depends on.</param>
/// <param name="state">The state of the translation of a body.</param>
/// <param name="fields">Translates the accesses to fields and to boxed variables.</param>
/// <param name="invariantClauses">Translates the invariants of classes and structures to clauses, and to the subset types and the conversion function that carry them.</param>
/// <param name="mutableInvariants">Translates the invariants over mutable state.</param>
/// <param name="types">Writes the types.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed class ContractWriter(DafnyNames names, ContractConditions conditions, MethodAnalysis analysis, CallParts parts, ErrorRecovery recovery, DependencyTracker dependencies, TranslationState state, FieldWriter fields, InvariantWriter invariantClauses, MutableInvariantWriter mutableInvariants, TypeWriter types, IValueWriter valueWriter)
{
    private const string DisallowNullAttributeName = "DisallowNullAttribute";
    private const string NotNullWhenAttributeName = "NotNullWhenAttribute";
    private const string DoesNotReturnIfAttributeName = "DoesNotReturnIfAttribute";
    private const string NotNullAttributeName = "NotNullAttribute";
    private const string NotNullIfNotNullAttributeName = "NotNullIfNotNullAttribute";
    private const string MemberNotNullAttributeName = "MemberNotNullAttribute";
    private const string MemberNotNullWhenAttributeName = "MemberNotNullWhenAttribute";
    private const string DoesNotReturnAttributeName = "DoesNotReturnAttribute";
    private const string ImpliesText = " ==> ";
    private const string NotNullText = " != null";
    private const string NullableAttributeNamespace = "System.Diagnostics.CodeAnalysis";

    // Whether the conditions being written are those of a function, which has no old state, and can be called while an instance is unchecked.
    private bool IsWritingFunctionContract;

    // The code member whose condition is being written, or null outside a condition.
    private IMethodSymbol? ConditionMember;

    // The incoming values of the ref parameters of the code member, which replace the parameters of the synthetic method in the operand of an old value.
    private readonly Dictionary<IParameterSymbol, DafnyWriter> OldValueParameterTable = new(SymbolEqualityComparer.Default);

    /// <summary>
    /// Writes the frame clause of a method, preceded by a <c>requires</c> clause for each precondition of its code member, and followed by an <c>ensures</c>
    /// clause for each postcondition, written <c>ensures result.Normal? ==&gt; (&lt;&lt;postcondition&gt;&gt;)</c> for a method that can throw.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="member">The code member.</param>
    /// <param name="counterpart">The counterpart of the frame clause.</param>
    /// <param name="isThrowing">Whether the method can throw.</param>
    public void WriteFrameWithContracts(DafnyWriter writer, IMethodSymbol member, Counterpart counterpart, bool isThrowing)
    {
        WriteRequiresClauses(writer, member);
        BodyText.WriteFrame(writer, counterpart);
        WriteEnsuresClauses(writer, member, isThrowing);
    }

    /// <summary>
    /// Writes a <c>requires</c> clause for each precondition of a code member.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="member">The code member.</param>
    /// <param name="isFunction">Whether the clauses are those of a function.</param>
    public void WriteRequiresClauses(DafnyWriter writer, IMethodSymbol member, bool isFunction = false)
    {
        // The Dafny constructors cannot use this in a requires clause, and their body methods get the invariant after their facts.
        if (member.MethodKind != MethodKind.Constructor)
            invariantClauses.WriteThisInvariantClause(writer, member);

        if (isFunction)
            mutableInvariants.WriteFunctionClause(writer, member);

        IsWritingFunctionContract = isFunction;

        try
        {
            foreach (BoundCondition Condition in conditions.GetPreconditions(member))
                _ = recovery.Recover(() => WriteClause(writer, InvariantWriter.RequiresKeyword, Condition, GetParameterWriters(member, Condition, isPostcondition: false, isThrowing: false), returnValue: null, thisReplacement: null, isGuarded: false));
        }
        finally
        {
            IsWritingFunctionContract = false;
        }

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
    public void WriteEnsuresClauses(DafnyWriter writer, IMethodSymbol member, bool isThrowing, string? thisReplacement = null, bool isFunction = false)
    {
        IsWritingFunctionContract = isFunction;

        try
        {
            foreach (BoundCondition Condition in conditions.GetBoundConditions(member).Where(p => p.Condition.IsPostcondition))
                _ = recovery.Recover(() => WriteClause(writer, InvariantWriter.EnsuresKeyword, Condition, GetParameterWriters(member, Condition, isPostcondition: true, isThrowing), GetReturnValueName(member, isThrowing), thisReplacement, isGuarded: isThrowing));
        }
        finally
        {
            IsWritingFunctionContract = false;
        }

        if (member.MethodKind != MethodKind.Constructor)
            WriteAttributeEnsuresClauses(writer, member, isThrowing);
    }

    /// <summary>
    /// Writes an <c>invariant</c> clause of a loop for each helper that states what is not modified, and that is a top-level part of a postcondition: a loop hides what was not modified before it.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="member">The code member that contains the loop.</param>
    public void WriteLoopFrameClauses(DafnyWriter writer, IMethodSymbol member)
    {
        foreach (BoundCondition Condition in conditions.GetBoundConditions(member).Where(p => p.Condition.IsPostcondition))
        {
            // The final value of a ref or out parameter, and the return value, are not known in the loop.
            foreach (IInvocationOperation Helper in ProofRules.GetTopLevelFrameHelpers(Condition.Operation).Where(p => !UsesFinalValue(p, Condition)))
                _ = recovery.Recover(() => WriteClause(writer, "invariant", Condition with { Operation = Helper }, GetParameterWriters(member, Condition, isPostcondition: true, isThrowing: false), returnValue: null, state.ThisReplacement, isGuarded: false));
        }
    }

    private static bool UsesFinalValue(IOperation operation, BoundCondition condition)
        => operation.Descendants().Any(p => p is IParameterReferenceOperation { Parameter: IParameterSymbol Parameter } && Parameter.Ordinal < condition.Condition.Member.Parameters.Length && condition.Condition.Member.Parameters[Parameter.Ordinal].RefKind is RefKind.Ref or RefKind.Out) ||
           operation.Descendants().Any(p => p is ILocalReferenceOperation Local && SymbolEqualityComparer.Default.Equals(Local.Local, condition.ReturnValue));

    /// <summary>
    /// Writes a <c>requires</c> clause for each precondition of the accessor of a member given to an initializer constructor, where <c>value</c> is the parameter
    /// of the member.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="member">The member.</param>
    /// <param name="parameter">The name of the parameter of the member.</param>
    public void WriteInitMemberRequiresClauses(DafnyWriter writer, ISymbol member, string parameter)
    {
        if (member is not IPropertySymbol { SetMethod: IMethodSymbol Accessor })
            return;

        foreach (BoundCondition Condition in conditions.GetPreconditions(Accessor))
        {
            DafnyWriter Value = new();

            _ = recovery.Recover(() =>
            {
                CheckBypassedPrecondition(Condition);
                Value.WriteText(parameter, CounterpartRules.CounterpartOf(member));
                WriteClause(writer, InvariantWriter.RequiresKeyword, Condition, [Value], returnValue: null, thisReplacement: null, isGuarded: false);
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
    public void WriteBypassedAsserts(DafnyWriter writer, ISymbol member, DafnyWriter value)
    {
        foreach (BoundCondition Condition in conditions.GetBypassedPreconditions(member))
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

    /// <summary>
    /// Writes an <c>ensures</c> clause for each fact on a created object: <c>ensures var &lt;&lt;parameter&gt;&gt;: &lt;&lt;type&gt;&gt; := &lt;&lt;argument&gt;&gt;; (&lt;&lt;precondition&gt;&gt;) ==&gt; &lt;&lt;postcondition&gt;&gt;</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="facts">The facts.</param>
    /// <param name="createdValue">The Dafny expression of the object.</param>
    /// <exception cref="UnsupportedException">A condition or an argument is not supported.</exception>
    public void WriteCreationFacts(DafnyWriter writer, CreationFacts facts, string createdValue)
    {
        foreach (BoundCondition Postcondition in facts.Postconditions)
        {
            Counterpart AttributeCounterpart = Postcondition.Condition.AttributeCounterpart;

            writer.Indent();
            writer.Write(InvariantWriter.EnsuresKeyword, AttributeCounterpart);
            writer.WriteSpace();
            WriteUsedArguments(writer, [.. facts.Preconditions, Postcondition], facts.Creation, AttributeCounterpart);

            foreach (BoundCondition Precondition in facts.Preconditions)
            {
                writer.Write("(", AttributeCounterpart);
                WriteCreationCondition(writer, Precondition, createdValue);
                writer.WriteText(") ==> ", AttributeCounterpart);
            }

            writer.Write("(", AttributeCounterpart);
            WriteCreationCondition(writer, Postcondition, createdValue);
            writer.Write(")", AttributeCounterpart);
            writer.WriteLine();
            writer.Unindent();
        }
    }

    private void WriteCreationCondition(DafnyWriter writer, BoundCondition condition, string createdValue)
        => WriteCondition(writer, condition, GetParameterWriters(condition.Condition.Member, condition, isPostcondition: false, isThrowing: false), returnValue: null, createdValue);

    private void WriteUsedArguments(DafnyWriter writer, ImmutableArray<BoundCondition> conditionList, IObjectCreationOperation creation, Counterpart counterpart)
    {
        ImmutableArray<IParameterSymbol> Parameters = conditionList[0].Condition.Member.Parameters;
        HashSet<int> WrittenSet = [];

        foreach (IArgumentOperation Argument in conditionList.SelectMany(p => StaticInitialization.GetUsedArguments(p, creation)))
        {
            if (Argument.Parameter is not IParameterSymbol { Ordinal: int Ordinal } || !WrittenSet.Add(Ordinal))
                continue;

            writer.WriteText($"var {names.GetParameterName(Parameters[Ordinal])}: ", counterpart);
            types.WriteType(writer, Parameters[Ordinal].Type, counterpart, Argument.Syntax.GetLocation());
            writer.WriteText(" := ", counterpart);
            valueWriter.WriteValue(writer, Argument.Value);
            writer.WriteText("; ", counterpart);
        }
    }

    /// <summary>
    /// Checks that a precondition of an accessor that an assignment bypasses doesn't use <c>this</c>.
    /// </summary>
    /// <param name="condition">The precondition.</param>
    /// <exception cref="UnsupportedException">The precondition uses <c>this</c>.</exception>
    public static void CheckBypassedPrecondition(BoundCondition condition)
    {
        if (OperationRules.UsesThis(condition.Operation))
            throw UnsupportedException.Create(UnsupportedCode.BypassedAccessorPreconditionWithThis, $"The condition {condition.Condition.Text} of the precondition tag of {condition.Condition.Member.ToDisplayString()} uses this, but an assignment bypasses the accessor.", condition.Condition.Attribute.GetLocation());
    }

    /// <summary>
    /// Writes the old value of an expression: <c>old(&lt;&lt;operand&gt;&gt;)</c> if the operand reads mutable state, and <c>&lt;&lt;operand&gt;&gt;</c> otherwise.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="old">The old value.</param>
    /// <exception cref="UnsupportedException">The old value is in a postcondition of a constructor, and reads mutable state or uses <c>this</c>.</exception>
    /// <remarks>
    /// old(&lt;&lt;operand&gt;&gt;) if the operand reads mutable state, and &lt;&lt;operand&gt;&gt; otherwise, since Dafny warns about old applied to an expression that doesn't read the
    /// heap. In a function, the state on entry is the state on exit.
    /// </remarks>
    public void WriteOldValue(DafnyWriter writer, IUnaryOperation old)
    {
        IOperation Operand = old.Operand;
        bool IsReadingState = analysis.FindStatefulPart(Operand, member: null) is not null;

        if (ConditionMember is { MethodKind: MethodKind.Constructor } Constructor && (IsReadingState || OperationRules.UsesThis(Operand)))
            throw UnsupportedException.Create(UnsupportedCode.OldValueInConstructor, $"The old value {old.Syntax} in a postcondition of {Constructor.ToDisplayString()} reads mutable state or uses this.", old.Syntax.GetLocation());

        if (!IsReadingState || IsWritingFunctionContract)
        {
            WriteOldOperand(writer, Operand);
            return;
        }

        Counterpart OperatorCounterpart = OperatorRules.GetOperatorCounterpart(old);

        writer.Write("old", OperatorCounterpart);
        writer.Write("(", OperatorCounterpart);
        WriteOldOperand(writer, Operand);
        writer.Write(")", OperatorCounterpart);
    }

    /// <summary>
    /// Gets whether the attributes of a member give it <c>ensures</c> clauses, which name the result of a function.
    /// </summary>
    /// <param name="member">The member.</param>
    /// <returns><see langword="true"/> if the member has such clauses; otherwise, <see langword="false"/>.</returns>
    public bool HasAttributeEnsuresClauses(IMethodSymbol member)
        => GetAttributeEnsuresClauses(member, isThrowing: false).Count > 0;

    private void WriteAttributeRequiresClauses(DafnyWriter writer, IMethodSymbol member)
    {
        List<IParameterSymbol> ReferenceParameterList = DeclarationRules.GetReferenceParameters(member);

        foreach (IParameterSymbol Parameter in member.Parameters.Where(p => p.RefKind != RefKind.Out && CanHoldNull(p.Type)))
        {
            if (FindNullableAttribute(Parameter.GetAttributes(), DisallowNullAttributeName) is not AttributeData Attribute)
                continue;

            string Name = GetConditionParameterName(Parameter, ReferenceParameterList, isPostcondition: false, isThrowing: false);

            WriteAttributeClause(writer, InvariantWriter.RequiresKeyword, GetAttributeCounterpart(Attribute), isGuarded: false, (p, c) => WriteNotNull(p, Name, Parameter.Type, c));
        }
    }

    private void WriteAttributeEnsuresClauses(DafnyWriter writer, IMethodSymbol member, bool isThrowing)
    {
        foreach ((Counterpart Counterpart, Action<DafnyWriter, Counterpart> Write) in GetAttributeEnsuresClauses(member, isThrowing))
            WriteAttributeClause(writer, InvariantWriter.EnsuresKeyword, Counterpart, isThrowing, Write);
    }

    private void WriteClause(DafnyWriter writer, string keyword, BoundCondition condition, List<DafnyWriter> parameterList, string? returnValue, string? thisReplacement, bool isGuarded)
    {
        Counterpart AttributeCounterpart = condition.Condition.AttributeCounterpart;

        writer.Indent();
        writer.Write(keyword, AttributeCounterpart);
        writer.WriteSpace();

        if (isGuarded)
            writer.WriteText("result.Normal? ==> (", AttributeCounterpart);

        state.IsInMethodClause = !IsWritingFunctionContract;

        try
        {
            WriteCondition(writer, condition, parameterList, returnValue, thisReplacement);
        }
        finally
        {
            state.IsInMethodClause = false;
        }

        if (isGuarded)
            writer.Write(")", AttributeCounterpart);

        writer.WriteLine();
        writer.Unindent();
    }

    // The translations of the parameters of the code member, with the condition attribute as their counterpart.
    private List<DafnyWriter> GetParameterWriters(IMethodSymbol member, BoundCondition condition, bool isPostcondition, bool isThrowing)
    {
        List<IParameterSymbol> ReferenceParameterList = DeclarationRules.GetReferenceParameters(member);
        List<DafnyWriter> WriterList = [];

        foreach (IParameterSymbol Parameter in member.Parameters)
        {
            DafnyWriter Name = new();

            Name.WriteText(GetConditionParameterName(Parameter, ReferenceParameterList, isPostcondition, isThrowing), condition.Condition.AttributeCounterpart);
            WriterList.Add(Name);
        }

        return WriterList;
    }

    private void WriteCondition(DafnyWriter writer, BoundCondition condition, List<DafnyWriter> parameterList, string? returnValue, string? thisReplacement)
    {
        IOperation Operation = condition.Operation;
        IMethodSymbol Member = condition.Condition.Member;

        if (analysis.FindHoistedPart(Operation, isEffectChecked: false) is IOperation Part)
            throw UnsupportedException.Create(UnsupportedCode.ConditionNeedsHoisting, $"The condition {condition.Condition.Text} of {Member.ToDisplayString()} {analysis.GetHoistedConditionText(Part)}.", condition.Condition.Attribute.GetLocation());

        IMethodSymbol Synthetic = condition.Synthetic;
        BodyContext? PreviousBody = state.CurrentBody;
        string? PreviousThis = state.ThisReplacement;

        state.CurrentBody = null;
        state.ThisReplacement = thisReplacement;
        state.CurrentCondition = condition.Condition;
        ConditionMember = Member;
        SetOldValueParameters(condition);

        for (int i = 0; i < Synthetic.Parameters.Length && i < parameterList.Count; i++)
            state.ParameterSubstitutionTable[Synthetic.Parameters[i]] = parameterList[i];

        for (int i = 0; i < Synthetic.TypeParameters.Length && i < Member.TypeParameters.Length; i++)
            names.Substitute(Synthetic.TypeParameters[i], Member.TypeParameters[i]);

        if (condition.ReturnValue is ILocalSymbol ReturnValue && returnValue is not null)
            state.LocalSubstitutionTable[ReturnValue] = returnValue;

        try
        {
            valueWriter.WriteValue(writer, Operation);
        }
        finally
        {
            state.CurrentBody = PreviousBody;
            state.ThisReplacement = PreviousThis;
            state.CurrentCondition = null;
            ConditionMember = null;
            OldValueParameterTable.Clear();

            foreach (IParameterSymbol Parameter in Synthetic.Parameters)
                _ = state.ParameterSubstitutionTable.Remove(Parameter);

            foreach (ITypeParameterSymbol TypeParameter in Synthetic.TypeParameters)
                names.RemoveSubstitution(TypeParameter);

            if (condition.ReturnValue is ILocalSymbol Local)
                _ = state.LocalSubstitutionTable.Remove(Local);
        }
    }

    private static void WriteAttributeClause(DafnyWriter writer, string keyword, Counterpart counterpart, bool isGuarded, Action<DafnyWriter, Counterpart> write)
    {
        writer.Indent();
        writer.Write(keyword, counterpart);
        writer.WriteSpace();

        if (isGuarded)
            writer.WriteText("result.Normal? ==> (", counterpart);

        write(writer, counterpart);

        if (isGuarded)
            writer.Write(")", counterpart);

        writer.WriteLine();
        writer.Unindent();
    }

    private List<(Counterpart Counterpart, Action<DafnyWriter, Counterpart> Write)> GetAttributeEnsuresClauses(IMethodSymbol member, bool isThrowing)
    {
        List<(Counterpart Counterpart, Action<DafnyWriter, Counterpart> Write)> ClauseList = [];
        List<IParameterSymbol> ReferenceParameterList = DeclarationRules.GetReferenceParameters(member);
        string ReturnValue = GetReturnValueName(member, isThrowing);
        bool ReturnsBool = member.ReturnType.SpecialType == SpecialType.System_Boolean;

        foreach (IParameterSymbol Parameter in member.Parameters)
        {
            string Name = GetConditionParameterName(Parameter, ReferenceParameterList, isPostcondition: true, isThrowing);

            if (CanHoldNull(Parameter.Type))
            {
                AddNotNullClauses(ClauseList, Parameter, Name, ReturnsBool ? ReturnValue : null);
                AddIfNotNullClause(ClauseList, member, Parameter, Name, ReferenceParameterList);
            }

            if (Parameter.Type.SpecialType == SpecialType.System_Boolean && FindNullableAttribute(Parameter.GetAttributes(), DoesNotReturnIfAttributeName) is AttributeData DoesNotReturnIf &&
                GetBoolArgument(DoesNotReturnIf) is string Value)
            {
                ClauseList.Add((GetAttributeCounterpart(DoesNotReturnIf), (p, c) => p.WriteText(Value == "true" ? $"!{Name}" : Name, c)));
            }
        }

        AddReturnClauses(ClauseList, member, ReturnValue);
        AddMemberClauses(ClauseList, member, ReturnValue, ReturnsBool);
        return ClauseList;
    }

    // The clauses of NotNull and, in a member that returns a Boolean value, NotNullWhen.
    private static void AddNotNullClauses(List<(Counterpart Counterpart, Action<DafnyWriter, Counterpart> Write)> clauseList, IParameterSymbol parameter, string name, string? returnedBool)
    {
        ImmutableArray<AttributeData> Attributes = parameter.GetAttributes();

        if (FindNullableAttribute(Attributes, NotNullAttributeName) is AttributeData NotNull)
            clauseList.Add((GetAttributeCounterpart(NotNull), (p, c) => WriteNotNull(p, name, parameter.Type, c)));

        if (returnedBool is not null && FindNullableAttribute(Attributes, NotNullWhenAttributeName) is AttributeData NotNullWhen && GetBoolArgument(NotNullWhen) is string When)
            clauseList.Add((GetAttributeCounterpart(NotNullWhen), (p, c) => WriteWhen(p, returnedBool, When, c, q => WriteNotNull(q, name, parameter.Type, c))));
    }

    // The clause of NotNullIfNotNull on an out or ref parameter.
    private void AddIfNotNullClause(List<(Counterpart Counterpart, Action<DafnyWriter, Counterpart> Write)> clauseList, IMethodSymbol member, IParameterSymbol parameter, string name, List<IParameterSymbol> referenceParameterList)
    {
        if (DeclarationRules.IsReferenceParameter(parameter) && FindNullableAttribute(parameter.GetAttributes(), NotNullIfNotNullAttributeName) is AttributeData IfNotNull &&
            FindNamedParameter(member, IfNotNull) is IParameterSymbol Source)
        {
            string SourceName = GetConditionParameterName(Source, referenceParameterList, isPostcondition: false, isThrowing: false);

            clauseList.Add((GetAttributeCounterpart(IfNotNull), (p, c) => WriteIfNotNull(p, Source, SourceName, c, q => WriteNotNull(q, name, parameter.Type, c))));
        }
    }

    // In the operand, a ref parameter is its incoming value.
    private void WriteOldOperand(DafnyWriter writer, IOperation operand)
    {
        Dictionary<IParameterSymbol, DafnyWriter> SavedTable = new(SymbolEqualityComparer.Default);

        foreach (KeyValuePair<IParameterSymbol, DafnyWriter> Entry in OldValueParameterTable)
        {
            SavedTable[Entry.Key] = state.ParameterSubstitutionTable[Entry.Key];
            state.ParameterSubstitutionTable[Entry.Key] = Entry.Value;
        }

        try
        {
            valueWriter.WriteValue(writer, operand);
        }
        finally
        {
            foreach (KeyValuePair<IParameterSymbol, DafnyWriter> Entry in SavedTable)
                state.ParameterSubstitutionTable[Entry.Key] = Entry.Value;
        }
    }

    // In a postcondition, result is the return value of the method: result, or result.value if the method can throw, or result.value.0 if it also has out or
    // ref parameters.
    private static string GetReturnValueName(IMethodSymbol member, bool isThrowing)
        => !isThrowing ? ContractConditions.ResultKeyword :
           DeclarationRules.GetReferenceParameters(member).Count > 0 ? $"{ContractConditions.ResultKeyword}.value.0" :
           $"{ContractConditions.ResultKeyword}.value";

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

            Incoming.WriteText(names.GetIncomingName(Member.Parameters[i]), condition.Condition.AttributeCounterpart);
            OldValueParameterTable[Synthetic.Parameters[i]] = Incoming;
        }
    }

    private void AddReturnClauses(List<(Counterpart Counterpart, Action<DafnyWriter, Counterpart> Write)> clauseList, IMethodSymbol member, string returnValue)
    {
        if (member.ReturnsVoid || TypeRules.IsTaskType(member.ReturnType) || !CanHoldNull(member.ReturnType))
            return;

        ImmutableArray<AttributeData> Attributes = member.GetReturnTypeAttributes();
        List<IParameterSymbol> ReferenceParameterList = DeclarationRules.GetReferenceParameters(member);

        if (FindNullableAttribute(Attributes, NotNullAttributeName) is AttributeData NotNull)
            clauseList.Add((GetAttributeCounterpart(NotNull), (p, c) => WriteNotNull(p, returnValue, member.ReturnType, c)));

        if (FindNullableAttribute(Attributes, NotNullIfNotNullAttributeName) is AttributeData IfNotNull && FindNamedParameter(member, IfNotNull) is IParameterSymbol Source)
        {
            string SourceName = GetConditionParameterName(Source, ReferenceParameterList, isPostcondition: false, isThrowing: false);

            clauseList.Add((GetAttributeCounterpart(IfNotNull), (p, c) => WriteIfNotNull(p, Source, SourceName, c, q => WriteNotNull(q, returnValue, member.ReturnType, c))));
        }
    }

    private void AddMemberClauses(List<(Counterpart Counterpart, Action<DafnyWriter, Counterpart> Write)> clauseList, IMethodSymbol member, string returnValue, bool returnsBool)
    {
        ImmutableArray<AttributeData> Attributes = member.GetAttributes();

        foreach (AttributeData Attribute in Attributes.Where(p => IsNullableAttribute(p, MemberNotNullAttributeName)))
        {
            List<ISymbol> MemberList = GetNotNullMembers(member, Attribute, Attribute.ConstructorArguments);

            if (MemberList.Count > 0)
                clauseList.Add((GetAttributeCounterpart(Attribute), (p, c) => WriteMembersNotNull(p, MemberList, c)));
        }

        if (returnsBool)
        {
            foreach (AttributeData Attribute in Attributes.Where(p => IsNullableAttribute(p, MemberNotNullWhenAttributeName)))
            {
                List<ISymbol> MemberList = GetNotNullMembers(member, Attribute, Attribute.ConstructorArguments.Skip(1));

                if (MemberList.Count > 0 && GetBoolArgument(Attribute) is string When)
                    clauseList.Add((GetAttributeCounterpart(Attribute), (p, c) => WriteWhen(p, returnValue, When, c, q => WriteMembersNotNull(q, MemberList, c, isGrouped: true))));
            }
        }

        if (FindNullableAttribute(Attributes, DoesNotReturnAttributeName) is AttributeData DoesNotReturn)
            clauseList.Add((GetAttributeCounterpart(DoesNotReturn), (p, c) => p.Write("false", c)));
    }

    // A ref parameter is its incoming value in a precondition. In a postcondition, an out or ref parameter is its final value: its return value, or its
    // position in the normal result of a method that can throw.
    private string GetConditionParameterName(IParameterSymbol parameter, List<IParameterSymbol> referenceParameterList, bool isPostcondition, bool isThrowing)
        => !isPostcondition ? (parameter.RefKind == RefKind.Ref ? names.GetIncomingName(parameter) : names.GetParameterName(parameter)) :
           isThrowing && DeclarationRules.IsReferenceParameter(parameter) ? $"{ContractConditions.ResultKeyword}.value.{referenceParameterList.IndexOf(parameter) + 1}" :
           names.GetParameterName(parameter);

    private static AttributeData? FindNullableAttribute(IEnumerable<AttributeData> attributes, string name)
        => attributes.FirstOrDefault(p => IsNullableAttribute(p, name));

    private static Counterpart GetAttributeCounterpart(AttributeData attribute)
        => attribute.ApplicationSyntaxReference?.GetSyntax() is SyntaxNode Syntax ? Counterpart.Of(Syntax) : Counterpart.Approximate;

    // The bool argument of an attribute, as a Dafny literal.
    private static string? GetBoolArgument(AttributeData attribute)
        => attribute.ConstructorArguments.FirstOrDefault().Value is bool Value ? (Value ? "true" : "false") : null;

    // <<result>> == <<b>> ==> <<condition>>
    private static void WriteWhen(DafnyWriter writer, string returnValue, string when, Counterpart counterpart, Action<DafnyWriter> writeCondition)
    {
        writer.WriteText($"{returnValue} == {when}{ImpliesText}", counterpart);
        writeCondition(writer);
    }

    // The parameter named by the argument of a NotNullIfNotNull attribute.
    private static IParameterSymbol? FindNamedParameter(IMethodSymbol member, AttributeData attribute)
        => attribute.ConstructorArguments.FirstOrDefault().Value is string Name ? member.Parameters.FirstOrDefault(p => p.Name == Name) : null;

    // <<q>> != null ==> <<condition>>, or only the condition if q cannot be null.
    private static void WriteIfNotNull(DafnyWriter writer, IParameterSymbol source, string sourceName, Counterpart counterpart, Action<DafnyWriter> writeCondition)
    {
        if (CanHoldNull(source.Type))
        {
            WriteNotNull(writer, sourceName, source.Type, counterpart);
            writer.WriteText(ImpliesText, counterpart);
        }

        writeCondition(writer);
    }

    private static bool IsNullableAttribute(AttributeData attribute, string name)
        => attribute.AttributeClass is INamedTypeSymbol Class && Class.Name == name && Class.ContainingNamespace.ToDisplayString() == NullableAttributeNamespace;

    private List<ISymbol> GetNotNullMembers(IMethodSymbol member, AttributeData attribute, IEnumerable<TypedConstant> arguments)
    {
        List<ISymbol> MemberList = [];

        foreach (TypedConstant Argument in arguments)
        {
            IEnumerable<TypedConstant> Names = Argument.Kind == TypedConstantKind.Array ? Argument.Values : [Argument];

            foreach (string Name in Names.Select(p => p.Value).OfType<string>())
            {
                ISymbol Named = FindNotNullMember(member.ContainingType, Name) ?? throw UnsupportedException.Create(UnsupportedCode.UnsupportedNotNullMember, $"The member {Name} named by an attribute of {member.ToDisplayString()} is not a field or a property whose get accessor is a pure getter.", GetAttributeLocation(attribute));
                ITypeSymbol Type = Named is IFieldSymbol Field ? Field.Type : ((IPropertySymbol)Named).Type;

                if (CanHoldNull(Type))
                    MemberList.Add(Named);
            }
        }

        return MemberList;
    }

    // <<m1>> != null && ... && <<mN>> != null, in parentheses after ==>.
    private void WriteMembersNotNull(DafnyWriter writer, List<ISymbol> memberList, Counterpart counterpart, bool isGrouped = false)
    {
        bool IsParenthesized = isGrouped && memberList.Count > 1;

        if (IsParenthesized)
            writer.Write("(", counterpart);

        for (int i = 0; i < memberList.Count; i++)
        {
            if (i > 0)
                writer.WriteText(" && ", counterpart);

            DafnyWriter Access = new();
            WriteNotNullMemberAccess(Access, memberList[i], counterpart);
            writer.Append(Access);

            ITypeSymbol Type = memberList[i] is IFieldSymbol Field ? Field.Type : ((IPropertySymbol)memberList[i]).Type;

            if (TypeRules.IsNullableValueType(Type))
                writer.WriteText(".HasValue?", counterpart);
            else
                writer.WriteText(NotNullText, counterpart);
        }

        if (IsParenthesized)
            writer.Write(")", counterpart);
    }

    // A value of the type can be null: a nullable value type, or a reference type annotated as nullable.
    private static bool CanHoldNull(ITypeSymbol type)
        => TypeRules.IsNullableValueType(type) || (type.IsReferenceType && type.NullableAnnotation == NullableAnnotation.Annotated);

    // <<name>> != null, or <<name>>.HasValue? for a nullable value type.
    private static void WriteNotNull(DafnyWriter writer, string name, ITypeSymbol type, Counterpart counterpart)
        => writer.WriteText(TypeRules.IsNullableValueType(type) ? $"{name}.HasValue?" : $"{name}{NotNullText}", counterpart);

    // this.<<#field>>, the static field in the static state, this.<<#getter>>(), or <<#type>>.<<#getter>>() for a static property.
    private void WriteNotNullMemberAccess(DafnyWriter writer, ISymbol member, Counterpart counterpart)
    {
        dependencies.RequireType(member.ContainingType);

        if (member is IFieldSymbol)
        {
            if (member.IsStatic)
            {
                fields.WriteStaticFieldAccess(writer, member, counterpart);
                return;
            }

            writer.WriteText("this.", counterpart);
            writer.Write(names.GetFieldName(member), counterpart);
            return;
        }

        IMethodSymbol Getter = ((IPropertySymbol)member).GetMethod ?? throw new InvalidOperationException($"The property {member.Name} has no get accessor.");
        Location MemberLocation = DeclarationRules.GetLocation(member);

        if (member.IsStatic)
            parts.WriteStaticPrefix(writer, member.ContainingType, counterpart, MemberLocation);
        else
            writer.WriteText("this.", counterpart);

        writer.Write(names.GetName(IdentifierKind.Method, names.GetMethodSignature(Getter), Getter.Name, MemberLocation), counterpart);
        writer.WriteText("()", counterpart);
    }

    // A field, or a property whose get accessor is a pure getter, of the type or of one of its base types.
    private ISymbol? FindNotNullMember(INamedTypeSymbol type, string name)
    {
        for (INamedTypeSymbol? Current = type; Current is not null; Current = Current.BaseType)
        {
            if (Current.GetMembers(name).FirstOrDefault() is ISymbol Member)
                return IsNotNullMember(Member) ? Member : null;
        }

        return null;
    }

    private static Location GetAttributeLocation(AttributeData attribute)
        => attribute.ApplicationSyntaxReference?.GetSyntax().GetLocation() ?? Location.None;

    private bool IsNotNullMember(ISymbol member)
        => member is IFieldSymbol || (member is IPropertySymbol { GetMethod: IMethodSymbol Getter } && !member.DeclaringSyntaxReferences.IsEmpty && analysis.IsPureGetter(Getter.OriginalDefinition));
}
