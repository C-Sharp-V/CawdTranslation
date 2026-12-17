namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Decides which methods are pure methods, and translates them to Dafny functions (see the Pure Methods section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    private readonly HashSet<IMethodSymbol> PureMethodSet = new(SymbolEqualityComparer.Default);
    private readonly Dictionary<IMethodSymbol, string> ImpureReasonTable = new(SymbolEqualityComparer.Default);
    private readonly HashSet<IMethodSymbol> PureMethodInProgressSet = new(SymbolEqualityComparer.Default);
    private readonly HashSet<IMethodSymbol> StateFreeMethodSet = new(SymbolEqualityComparer.Default);
    private readonly Dictionary<IMethodSymbol, string> StatefulReasonTable = new(SymbolEqualityComparer.Default);
    private readonly HashSet<IMethodSymbol> StateFreeMethodInProgressSet = new(SymbolEqualityComparer.Default);

    /// <summary>
    /// Gets whether a method is a pure method, translated to a Dafny function.
    /// </summary>
    /// <param name="method">The method, as called or declared.</param>
    /// <returns><see langword="true"/> if the method has source in a compilation of the list and is a pure method; otherwise, <see langword="false"/>.</returns>
    public bool IsPureMethod(IMethodSymbol method)
        => GetMethodSource(method) is IMethodSymbol Source && GetImpureReason(Source) is null;

    // A pure method that reads no mutable state, and is translated without the reads * clause.
    private bool IsStateFreePureMethod(IMethodSymbol method)
        => GetMethodSource(method) is IMethodSymbol Source && GetStatefulReason(Source) is null;

    // The declaration of a method with source in a compilation of the list, or null for a method without source.
    private IMethodSymbol? GetMethodSource(IMethodSymbol method)
    {
        IMethodSymbol Definition = method.OriginalDefinition;

        // A member of an extension block is in the compilation that declares it.
        return Sources.IsOwnSource(Definition) || (!Definition.DeclaringSyntaxReferences.IsEmpty && Definition.ContainingType.IsExtension)
            ? Definition
            : Sources.TryResolve(Definition.ContainingType, out INamedTypeSymbol? SourceType)
                ? SourceType.GetMembers(Definition.Name).OfType<IMethodSymbol>().FirstOrDefault(p => Identifiers.GetMemberId(p) == Identifiers.GetMemberId(Definition))
                : null;
    }

    // The reason why a method is not a pure method, or null if it is one. The methods that call each other are pure methods if none of them has another reason not
    // to be: a method being examined is assumed to be pure, and a result that may rely on this assumption is remembered only for the method that started it.
    private string? GetImpureReason(IMethodSymbol method)
    {
        if (PureMethodSet.Contains(method) || PureMethodInProgressSet.Contains(method))
            return null;

        if (ImpureReasonTable.TryGetValue(method, out string? Known))
            return Known;

        string? Reason = GetShapeImpureReason(method);

        if (Reason is null && GetPureGetterExpression(method) is IOperation Expression)
        {
            _ = PureMethodInProgressSet.Add(method);

            try
            {
                Reason = FindHoistedPart(Expression, isEffectChecked: true) is IOperation Part ? $"its expression contains {Part.Syntax}{GetCalleeImpureReason(Part)}" : null;
            }
            finally
            {
                _ = PureMethodInProgressSet.Remove(method);
            }
        }

        if (Reason is not null)
            ImpureReasonTable[method] = Reason;
        else if (PureMethodInProgressSet.Count == 0)
            _ = PureMethodSet.Add(method);

        return Reason;
    }

    // For a part that calls a method of the compilation that is not a pure method, the reason of that method, so that the message leads to the cause.
    private string GetCalleeImpureReason(IOperation part)
        => part is IInvocationOperation Invocation && GetMethodSource(Invocation.TargetMethod) is IMethodSymbol Source && GetImpureReason(Source) is string Reason
            ? $", and {Source.Name} is not a pure method: {Reason}"
            : string.Empty;

    // The reasons that the declaration of a method gives, before its expression is examined.
    private string? GetShapeImpureReason(IMethodSymbol method)
        => method.MethodKind != MethodKind.Ordinary ? "it is not an ordinary method" :
           method.ContainingType.TypeKind == TypeKind.Interface ? "it is declared in an interface" :
           method.IsVirtual || method.IsAbstract || method.IsOverride ? "it is virtual, abstract or an override" :
           !method.IsStatic && !method.ContainingType.IsExtension && !SymbolEqualityComparer.Default.Equals(Names.GetRootMethod(method), method) ? "it implements an interface method" :
           Excluded.IsGeneratedMember(method) || Excluded.IsUnverifiedMember(method) ? "it is generated or unverified" :
           method.ReturnsVoid ? "it doesn't return a value" :
           method.IsAsync || TypeRules.IsTaskType(method.ReturnType) ? "it is asynchronous" :
           method.Parameters.Any(p => p.RefKind is RefKind.Ref or RefKind.Out) ? "it has an out or ref parameter" :
           GetPureGetterExpression(method) is null ? "its body is not an expression or a single return statement" :
           null;

    // The reason why a method is not a state-free pure method, or null if it is one. As for pure methods, the methods that call each other are state-free if none
    // of them reads mutable state otherwise.
    private string? GetStatefulReason(IMethodSymbol method)
    {
        if (GetImpureReason(method) is string ImpureReason)
            return ImpureReason;

        if (StateFreeMethodSet.Contains(method) || StateFreeMethodInProgressSet.Contains(method))
            return null;

        if (StatefulReasonTable.TryGetValue(method, out string? Known))
            return Known;

        if (GetPureGetterExpression(method) is not IOperation Expression)
            return null;

        string? Reason;
        _ = StateFreeMethodInProgressSet.Add(method);

        try
        {
            Reason = FindStatefulPart(Expression, member: null) is IOperation Part ? $"it reads mutable state in {Part.Syntax}" :
                     FindStatefulContractPart(method) is IOperation ContractPart ? $"its contract reads mutable state in {ContractPart.Syntax}" :
                     null;
        }
        finally
        {
            _ = StateFreeMethodInProgressSet.Remove(method);
        }

        if (Reason is not null)
            StatefulReasonTable[method] = Reason;
        else if (StateFreeMethodInProgressSet.Count == 0)
            _ = StateFreeMethodSet.Add(method);

        return Reason;
    }

    // The first part of a condition of the contract of a method that reads mutable state, or null if none does. A function without the reads * clause cannot
    // read mutable state in its requires and ensures clauses either. The return value of a postcondition is a local variable of the synthetic method that never
    // changes, and is allowed as a parameter is. A method called in a condition is a symbol of the compilation where the condition is bound, and its own
    // conditions are bound in the original compilation.
    private IOperation? FindStatefulContractPart(IMethodSymbol method)
    {
        foreach (BoundCondition Condition in Conditions.GetBoundConditions(Sources.ToOriginalMethod(method)))
        {
            if (FindStatefulPart(Condition.Operation, Condition.Synthetic) is IOperation Part)
                return Part;
        }

        return null;
    }

    // The message of a condition or a lambda that calls a method of the compilation that is not a pure method, or not a state-free one, or null for another part.
    private string? GetImpureCallMessage(IOperation part, bool isStateFreeRequired)
    {
        if (part is not IInvocationOperation Invocation || GetMethodSource(Invocation.TargetMethod) is not IMethodSymbol Source)
            return null;

        string? Reason = isStateFreeRequired ? GetStatefulReason(Source) : GetImpureReason(Source);

        return Reason is null ? null : $"calls {Source.ToDisplayString()}, which is not a {(isStateFreeRequired ? "state-free " : string.Empty)}pure method: {Reason}";
    }

    // What a condition contains that would be hoisted: the call of a method that is not a pure method, with the reason, or another part.
    private string GetHoistedConditionText(IOperation part)
        => GetImpureCallMessage(part, isStateFreeRequired: false) ?? "contains a call, a creation or a pattern variable";

    // <<static>> function <<#name>><<typeParameters>>(<<parameters>>): <<returnType>>, with the clauses of the method, reads * unless it is state-free, and its
    // expression as body.
    private void WritePureMethod(DafnyWriter writer, IMethodSymbol method, MethodDeclarationSyntax syntax, string name, Counterpart nameCounterpart)
    {
        BodyText.WriteStaticModifier(writer, method, nameCounterpart);
        writer.Write("function", nameCounterpart);
        writer.WriteSpace();
        writer.Write(name, nameCounterpart);
        WriteMethodTypeParameters(writer, method, syntax.TypeParameterList, nameCounterpart);
        WriteParameters(writer, method, syntax.ParameterList);
        writer.WriteText(": ", nameCounterpart);
        WriteFunctionResultType(writer, method.ReturnType, Counterpart.Of(syntax.ReturnType), syntax.ReturnType.GetLocation(), method, nameCounterpart);
        writer.WriteLine();
        WriteRequiresClauses(writer, method);
        WriteFunctionTail(writer, method, IsStateFreePureMethod(method), nameCounterpart);
        WritePureMethodBody(writer, method, nameCounterpart);
    }

    // reads * unless the function is state-free, followed by its ensures clauses.
    private void WriteFunctionTail(DafnyWriter writer, IMethodSymbol member, bool isStateFree, Counterpart nameCounterpart)
    {
        if (!isStateFree)
        {
            writer.Indent();
            writer.WriteText("reads *", nameCounterpart);
            writer.WriteLine();
            writer.Unindent();
        }

        WriteEnsuresClauses(writer, member, isThrowing: false, isFunction: true);
    }

    private void WritePureMethodBody(DafnyWriter writer, IMethodSymbol method, Counterpart nameCounterpart)
    {
        if (GetPureGetterExpression(method) is not IOperation Expression)
            throw new InvalidOperationException($"The pure method {method.ToDisplayString()} has no expression.");

        WriteFunctionBody(writer, Expression, nameCounterpart);
    }
}
