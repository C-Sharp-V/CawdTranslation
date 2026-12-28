namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates the invariants over mutable state: their axiom, the checks of the members that write this state, and the places where the axiom is applied (see the Invariants Over Mutable State section of the specification).
/// </summary>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="names">The names of the translation.</param>
/// <param name="conditions">The conditions of contracts.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="invariants">The invariants of the types.</param>
/// <param name="types">Writes the types.</param>
/// <param name="state">The state of the translation of a body.</param>
/// <param name="typeParameters">Writes type parameters.</param>
/// <param name="invariantClauses">Translates the conditions of invariants.</param>
internal sealed class MutableInvariantWriter(SourceCompilations sources, DafnyNames names, ContractConditions conditions, MethodAnalysis analysis, InvariantConditions invariants, TypeWriter types, TranslationState state, TypeParameterWriter typeParameters, InvariantWriter invariantClauses)
{
    private const string ThisName = "this";

    // The documentation comment IDs of the getters and pure methods that the invariant of each class calls, directly or indirectly.
    private readonly Dictionary<INamedTypeSymbol, HashSet<string>> UsedFunctionTable = new(SymbolEqualityComparer.Default);

    /// <summary>
    /// Gets the name of the axiom of a class.
    /// </summary>
    /// <param name="type">The class.</param>
    /// <returns>The name.</returns>
    /// <exception cref="UnsupportedException">The name collides with that of another identifier.</exception>
    public string GetAxiomName(INamedTypeSymbol type)
        => names.GetTypeName(type.OriginalDefinition, IdentifierKind.InvariantAxiom, DeclarationRules.GetLocation(type.OriginalDefinition));

    /// <summary>
    /// Gets the text of the invariant over mutable state that a class declares.
    /// </summary>
    /// <param name="type">The class.</param>
    /// <param name="receiver">The translated instance.</param>
    /// <returns>The text.</returns>
    public string GetInvariantText(INamedTypeSymbol type, string receiver)
    {
        DafnyWriter Condition = new();

        invariantClauses.WriteConditions(Condition, invariants.GetOwnMutableInvariants(type), receiver);
        return Condition.Text;
    }

    /// <summary>
    /// Writes the axiom of a class with invariants over mutable state, after its declaration.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The class.</param>
    /// <param name="nameCounterpart">The counterpart of the name of the class.</param>
    /// <exception cref="UnsupportedException">A condition is not supported.</exception>
    public void WriteAxiom(DafnyWriter writer, INamedTypeSymbol type, Counterpart nameCounterpart)
    {
        if (!invariants.HasMutableInvariants(type))
            return;

        writer.WriteLine();
        writer.WriteText("lemma {:axiom} ", nameCounterpart);
        writer.Write(GetAxiomName(type), nameCounterpart);
        typeParameters.WriteTypeParameters(writer, type, nameCounterpart);
        writer.WriteText($"({InvariantWriter.InvariantValueName}: ", nameCounterpart);
        writer.Write(names.GetTypeName(type, IdentifierKind.Trait, DeclarationRules.GetLocation(type)), nameCounterpart);
        types.WriteOwnTypeArguments(writer, type, nameCounterpart);
        writer.WriteText(", unchecked: set<object>)", nameCounterpart);
        writer.WriteLine();
        writer.Indent();
        writer.WriteText($"{InvariantWriter.EnsuresKeyword} {InvariantWriter.InvariantValueName} !in unchecked ==> (", nameCounterpart);
        invariantClauses.WriteConditions(writer, invariants.GetOwnMutableInvariants(type), InvariantWriter.InvariantValueName);
        writer.Write(")", nameCounterpart);
        writer.WriteLine();
        writer.Unindent();
    }

    /// <summary>
    /// Writes <c>requires &lt;&lt;mutableInvariant&gt;&gt;</c> for the function of a getter or a pure method that relies on it.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="member">The getter or the method.</param>
    public void WriteFunctionClause(DafnyWriter writer, IMethodSymbol member)
    {
        if (FindClauseType(member) is not INamedTypeSymbol Type)
            return;

        List<BoundInvariant> InvariantList = invariants.GetOwnMutableInvariants(Type);

        writer.Indent();
        writer.Write(InvariantWriter.RequiresKeyword, InvariantList[0].AttributeCounterpart);
        writer.WriteSpace();
        invariantClauses.WriteConditions(writer, InvariantList, thisReplacement: null);
        writer.WriteLine();
        writer.Unindent();
    }

    /// <summary>
    /// Writes <c>assert &lt;&lt;mutableInvariant&gt;&gt;;</c> for an instance that has just been created, for its class and each of its base classes.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The class of the instance.</param>
    /// <param name="receiver">The translated instance.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    /// <param name="excludedType">The class whose invariant is not asserted, or <see langword="null"/> if there is none.</param>
    public void WriteCreationAsserts(DafnyWriter writer, INamedTypeSymbol type, string receiver, Counterpart counterpart, INamedTypeSymbol? excludedType = null)
    {
        foreach (INamedTypeSymbol Declaring in invariants.GetMutableInvariantTypes(type).Where(p => !SymbolEqualityComparer.Default.Equals(p.OriginalDefinition, excludedType?.OriginalDefinition)))
        {
            writer.WriteText($"assert {GetInvariantText(Declaring, receiver)};", counterpart);
            writer.WriteLine();
        }
    }

    /// <summary>
    /// Gets whether the instances of a class are checked where they are created by a <see langword="with"/> expression: the class or one of its base classes has invariants over mutable state.
    /// </summary>
    /// <param name="type">The class.</param>
    /// <returns><see langword="true"/> if the instances are checked; otherwise, <see langword="false"/>.</returns>
    public bool IsCheckedAtCreation(INamedTypeSymbol type)
        => invariants.GetMutableInvariantTypes(type).Count > 0;

    /// <summary>
    /// Writes the statements that apply the axioms of the class of an instance, and of its base classes, to the instance.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="type">The class of the instance.</param>
    /// <param name="receiver">The translated instance.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    public void WriteFacts(BodyContext context, INamedTypeSymbol type, string receiver, Counterpart counterpart)
    {
        foreach (INamedTypeSymbol Declaring in invariants.GetMutableInvariantTypes(type))
        {
            context.Writer.WriteText($"{GetAxiomName(Declaring)}({receiver}, {GetUncheckedSet(context, Declaring)});", counterpart);
            context.Writer.WriteLine();
        }
    }

    /// <summary>
    /// Finds the class whose axiom is useful to read a member: a member of its guarded state, or a getter or a pure method that relies on its invariant.
    /// </summary>
    /// <param name="member">The field, the getter or the method.</param>
    /// <returns>The class, or <see langword="null"/> if there is none.</returns>
    public INamedTypeSymbol? FindReadType(ISymbol member)
    {
        ISymbol State = member is IMethodSymbol { MethodKind: MethodKind.PropertyGet, AssociatedSymbol: ISymbol Property } ? Property : member;

        return (State is IMethodSymbol ? null : FindGuardedType(State)) ?? (member is IMethodSymbol Function ? FindClauseType(Function) : null);
    }

    /// <summary>
    /// Finds the class whose guarded state contains a member, if the class has invariants over mutable state.
    /// </summary>
    /// <param name="member">The member.</param>
    /// <returns>The class, or <see langword="null"/> if the assignments of the member are not checked.</returns>
    public INamedTypeSymbol? FindGuardedType(ISymbol member)
        => sources.ToSourceSymbol(member) is ISymbol Source && invariants.IsGuardedMember(Source) ? Source.ContainingType : null;

    /// <summary>
    /// Gets the instance of a translated field, which is followed by a dot and the name of the field.
    /// </summary>
    /// <param name="reference">The translated field, or only its instance followed by a dot.</param>
    /// <returns>The instance, which is <c>this</c> if it is implicit.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reference"/> is <see langword="null"/>.</exception>
    public static string GetReceiverText(string reference)
    {
        ArgumentNullException.ThrowIfNull(reference);

        int Index = reference.LastIndexOf('.');

        return Index > 0 ? reference[..Index] : ThisName;
    }

    /// <summary>
    /// Writes the beginning of <c>(&lt;&lt;axiom&gt;&gt;(&lt;&lt;receiver&gt;&gt;, &lt;&lt;unchecked&gt;&gt;); &lt;&lt;read&gt;&gt;)</c>, if the axiom is applied to a read at this place.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The class whose axiom is applied, or <see langword="null"/> if there is none.</param>
    /// <param name="receiver">The translated receiver.</param>
    /// <param name="isThis">Whether the receiver is <c>this</c>.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    /// <returns><see langword="true"/> if the read must be followed by a closing parenthesis; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// The axiom is not applied in a function, nor in a Dafny lambda, which can be evaluated later, while an instance is unchecked. In a body, it is applied to this with
    /// statements, except where no statement can be written, such as the condition of a loop.
    /// </remarks>
    public bool TryWriteOpening(DafnyWriter writer, INamedTypeSymbol? type, string receiver, bool isThis, Counterpart counterpart)
    {
        if (type is null || state.PureLambdaDepth > 0 || !(state.IsInMethodClause || (state.CurrentBody is not null && (!isThis || state.IsAppliedToThis))))
            return false;

        string Unchecked = state.CurrentBody is BodyContext Context ? GetUncheckedSet(Context, type) : "{}";

        writer.WriteText($"({GetAxiomName(type)}({receiver}, {Unchecked}); ", counterpart);
        return true;
    }

    /// <summary>
    /// Starts the body of a member: declares the sets of the unchecked instances of the classes whose state it writes, and applies the invariants of <c>this</c>.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="hasThis">Whether the body can use <c>this</c>.</param>
    /// <param name="nodes">The code translated in the body.</param>
    /// <param name="nameCounterpart">The counterpart of the name of the member.</param>
    /// <param name="isFirstBody">Whether the body is that of the constructor whose body method is called first.</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="nodes"/> is <see langword="null"/>.</exception>
    public void StartBody(BodyContext context, bool hasThis, IEnumerable<SyntaxNode> nodes, Counterpart nameCounterpart, bool isFirstBody = false)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(nodes);

        INamedTypeSymbol Containing = context.Method.ContainingType;
        List<INamedTypeSymbol> ThisTypeList = hasThis ? invariants.GetMutableInvariantTypes(Containing) : [];
        List<INamedTypeSymbol> WrittenTypeList = [.. nodes.Where(p => p is not LocalFunctionStatementSyntax).SelectMany(FindWrittenTypes)];

        if (hasThis && context.Method.MethodKind == MethodKind.Constructor && invariants.HasMutableInvariants(Containing))
            WrittenTypeList.Insert(0, Containing);

        if (ThisTypeList.Count == 0 && WrittenTypeList.Count == 0)
            return;

        List<UncheckedSet> SetList = [];

        foreach (INamedTypeSymbol Type in WrittenTypeList.Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default))
        {
            int Count = SetList.Count(p => SymbolEqualityComparer.Default.Equals(p.Type.OriginalDefinition, Type.OriginalDefinition));
            string Name = names.GetTypeName(Type.OriginalDefinition, IdentifierKind.UncheckedInstances, DeclarationRules.GetLocation(Type.OriginalDefinition));
            UncheckedSet Set = new(Type, Count == 0 ? Name : $"{Name}_{Count}");

            SetList.Add(Set);
            WriteDeclaration(context.Writer, Set, isFirstBody && SymbolEqualityComparer.Default.Equals(Type, Containing) ? $"{{{ThisName}}}" : "{}", nameCounterpart);
        }

        context.Checks = new InvariantChecks(this, context.Writer, SetList, ThisTypeList, state.ThisReplacement ?? ThisName, nameCounterpart);
        context.Checks.WriteThisFacts(nameCounterpart);
    }

    private static string GetUncheckedSet(BodyContext context, INamedTypeSymbol type)
        => context.Checks?.GetUncheckedSet(type) ?? "{}";

    // ghost var <<name>>: set<<<#trait>><<typeArguments>>> := <<value>>;
    private void WriteDeclaration(DafnyWriter writer, UncheckedSet set, string value, Counterpart counterpart)
    {
        Location TypeLocation = DeclarationRules.GetLocation(set.Type.OriginalDefinition);

        writer.WriteText($"ghost var {set.Name}: set<", counterpart);
        writer.Write(names.GetTypeName(set.Type.OriginalDefinition, IdentifierKind.Trait, TypeLocation), counterpart);
        types.WriteTypeArguments(writer, set.Type, counterpart, TypeLocation);
        writer.WriteText($"> := {value};", counterpart);
        writer.WriteLine();
    }

    // The classes whose guarded state is assigned by a node, outside the local functions and the closures that it contains, which are writers on their own account.
    private IEnumerable<INamedTypeSymbol> FindWrittenTypes(SyntaxNode node)
    {
        SemanticModel Model = sources.GetSemanticModel(node.SyntaxTree);

        return node.DescendantNodesAndSelf(p => p == node || !(p is LocalFunctionStatementSyntax || IsClosure(Model, p)))
                   .Select(p => GetAssignedExpression(p) is ExpressionSyntax Target && Model.GetOperation(Target) is IMemberReferenceOperation Reference ? FindGuardedType(Reference.Member) : null)
                   .OfType<INamedTypeSymbol>();
    }

    // The target of an assignment, an increment or a decrement, except in a with expression, which creates an instance with the assigned values.
    private static ExpressionSyntax? GetAssignedExpression(SyntaxNode node)
        => node switch
        {
            AssignmentExpressionSyntax Assignment when !Assignment.Parent.IsKind(SyntaxKind.WithInitializerExpression) => Assignment.Left,
            PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.PreIncrementExpression or (int)SyntaxKind.PreDecrementExpression } Prefix => Prefix.Operand,
            PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.PostIncrementExpression or (int)SyntaxKind.PostDecrementExpression } Postfix => Postfix.Operand,
            _ => null,
        };

    private static bool IsClosure(SemanticModel model, SyntaxNode node)
        => node is LambdaExpressionSyntax && model.GetOperation(node) is IAnonymousFunctionOperation { Parent: IDelegateCreationOperation Creation } && TypeRules.IsClosureType(Creation.Type);

    // The class whose invariant the function of a getter or a pure method requires. The clause is that of the root method, since an override cannot require more.
    private INamedTypeSymbol? FindClauseType(IMethodSymbol member)
    {
        IMethodSymbol Root = names.GetRootMethod(sources.ToOriginalMethod(sources.ToSourceSymbol(member.OriginalDefinition))).OriginalDefinition;
        INamedTypeSymbol Type = Root.ContainingType;

        return !Root.IsStatic && invariants.HasMutableInvariants(Type) && IsStatefulFunction(Root) && !IsBareAutoProperty(Root) && !GetUsedFunctions(Type).Contains(Identifiers.GetMemberId(Root)) ? Type : null;
    }

    private bool IsStatefulFunction(IMethodSymbol method)
        => method.MethodKind == MethodKind.PropertyGet
            ? analysis.IsPureGetter(method) && !analysis.IsStateFreeGetter(method)
            : method.MethodKind == MethodKind.Ordinary && analysis.IsPureMethod(method) && !analysis.IsStateFreePureMethod(method);

    // The function of an auto-property without contract only reads its backing field, and needs no invariant.
    private bool IsBareAutoProperty(IMethodSymbol method)
        => method.AssociatedSymbol is IPropertySymbol Property &&
           Property.DeclaringSyntaxReferences.Any(p => p.GetSyntax() is PropertyDeclarationSyntax Syntax && DeclarationRules.IsAutoProperty(Syntax)) &&
           conditions.GetBoundConditions(method).Count == 0;

    private HashSet<string> GetUsedFunctions(INamedTypeSymbol type)
    {
        if (UsedFunctionTable.TryGetValue(type, out HashSet<string>? Cached))
            return Cached;

        HashSet<string> UsedSet = new(StringComparer.Ordinal);

        foreach (BoundInvariant Invariant in invariants.GetOwnMutableInvariants(type))
            CollectUsedFunctions(Invariant.Operation, UsedSet);

        UsedFunctionTable[type] = UsedSet;
        return UsedSet;
    }

    private void CollectUsedFunctions(IOperation operation, HashSet<string> usedSet)
    {
        foreach (IOperation Part in operation.DescendantsAndSelf())
        {
            IMethodSymbol? Called = Part switch
            {
                IPropertyReferenceOperation Property => Property.Property.GetMethod,
                IInvocationOperation Invocation => Invocation.TargetMethod,
                _ => null,
            };

            if (Called is null || Called.DeclaringSyntaxReferences.IsEmpty)
                continue;

            // The invariants are bound in a copy of the compilation.
            IMethodSymbol Function = sources.ToOriginalMethod(Called.OriginalDefinition);

            if (!usedSet.Add(Identifiers.GetMemberId(Function)))
                continue;

            if (analysis.GetPureGetterExpression(Function) is IOperation Expression)
                foreach (IOperation FunctionPart in analysis.GetFunctionParts(Function, Expression))
                    CollectUsedFunctions(FunctionPart, usedSet);

            foreach (BoundCondition Condition in conditions.GetBoundConditions(Function))
                CollectUsedFunctions(Condition.Operation, usedSet);
        }
    }
}
