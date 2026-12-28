namespace CSharpV.Cawd.Translation.Analysis;

using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Decides which methods are pure methods, and which of them read no mutable state (see the Pure Methods section of the specification).
/// </content>
internal sealed partial class MethodAnalysis
{
    private readonly HashSet<IMethodSymbol> PureMethodSet = new(SymbolEqualityComparer.Default);

    private readonly HashSet<IMethodSymbol> PureMethodInProgressSet = new(SymbolEqualityComparer.Default);

    private readonly Dictionary<IMethodSymbol, string> ImpureReasonTable = new(SymbolEqualityComparer.Default);

    private readonly HashSet<IMethodSymbol> StateFreeMethodSet = new(SymbolEqualityComparer.Default);

    private readonly HashSet<IMethodSymbol> StateFreeMethodInProgressSet = new(SymbolEqualityComparer.Default);

    private readonly Dictionary<IMethodSymbol, string> StatefulReasonTable = new(SymbolEqualityComparer.Default);

    /// <summary>
    /// Gets whether a method is a pure method, translated to a Dafny function.
    /// </summary>
    /// <param name="method">The method, as called or declared.</param>
    /// <returns><see langword="true"/> if the method has source in a compilation of the list and is a pure method; otherwise, <see langword="false"/>.</returns>
    public bool IsPureMethod(IMethodSymbol method)
        => GetMethodSource(method) is IMethodSymbol Source && GetImpureReason(Source) is null;

    /// <summary>
    /// Gets the declaration of a method in the compilation that contains its source.
    /// </summary>
    /// <param name="method">The method, as called or declared.</param>
    /// <returns>The declaration, or <see langword="null"/> if the method has no source in a compilation of the list.</returns>
    public IMethodSymbol? GetMethodSource(IMethodSymbol method)
    {
        IMethodSymbol Definition = method.OriginalDefinition;

        // A member of an extension block is in the compilation that declares it.
        return sources.IsOwnSource(Definition) || (!Definition.DeclaringSyntaxReferences.IsEmpty && Definition.ContainingType.IsExtension)
            ? Definition
            : sources.TryResolve(Definition.ContainingType, out INamedTypeSymbol? SourceType)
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
                Reason = GetFunctionParts(method, Expression).Select(p => FindHoistedPart(p, isEffectChecked: true, isFunction: true)).FirstOrDefault(p => p is not null) is IOperation Part
                    ? $"its expression contains {Part.Syntax}{GetCalleeImpureReason(Part)}"
                    : null;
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

        string? Reason = FindStatefulReason(method, Expression);

        if (Reason is not null)
            StatefulReasonTable[method] = Reason;
        else if (StateFreeMethodInProgressSet.Count == 0)
            _ = StateFreeMethodSet.Add(method);

        return Reason;
    }

    // The part of the expression or of the contract that reads mutable state. The method is assumed to be state-free where it is called recursively.
    private string? FindStatefulReason(IMethodSymbol method, IOperation expression)
    {
        _ = StateFreeMethodInProgressSet.Add(method);

        try
        {
            return FindStatefulFunctionPart(method, expression) is IOperation Part ? $"it reads mutable state in {Part.Syntax}" :
                   FindStatefulContractPart(method) is IOperation ContractPart ? $"its contract reads mutable state in {ContractPart.Syntax}" :
                   null;
        }
        finally
        {
            _ = StateFreeMethodInProgressSet.Remove(method);
        }
    }

    // The first part of a condition of the contract of a method that reads mutable state, or null if none does. A function without the reads * clause cannot
    // read mutable state in its requires and ensures clauses either. The return value of a postcondition is a local variable of the synthetic method that never
    // changes, and is allowed as a parameter is. A method called in a condition is a symbol of the compilation where the condition is bound, and its own
    // conditions are bound in the original compilation.
    private IOperation? FindStatefulContractPart(IMethodSymbol method)
    {
        foreach (BoundCondition Condition in conditions.GetBoundConditions(sources.ToOriginalMethod(method)))
        {
            if (FindStatefulPart(Condition.Operation, Condition.Synthetic) is IOperation Part)
                return Part;
        }

        return null;
    }

    /// <summary>
    /// Gets whether a method is a pure method that reads no mutable state, translated without the <c>reads *</c> clause.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> if the method is a state-free pure method; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// A pure method that reads no mutable state, and is translated without the reads * clause.
    /// </remarks>
    public bool IsStateFreePureMethod(IMethodSymbol method)
        => GetMethodSource(method) is IMethodSymbol Source && GetStatefulReason(Source) is null;

    /// <summary>
    /// Gets the message for a part that calls a method of the compilation that is not a pure method, or not a state-free one.
    /// </summary>
    /// <param name="part">The part.</param>
    /// <param name="isStateFreeRequired">Whether the method must be state-free.</param>
    /// <returns>The message, or <see langword="null"/> for another part.</returns>
    /// <remarks>
    /// The message of a condition or a lambda that calls a method of the compilation that is not a pure method, or not a state-free one, or null for another part.
    /// </remarks>
    public string? GetImpureCallMessage(IOperation part, bool isStateFreeRequired)
    {
        if (part is not IInvocationOperation Invocation || GetMethodSource(Invocation.TargetMethod) is not IMethodSymbol Source)
            return null;

        string? Reason = isStateFreeRequired ? GetStatefulReason(Source) : GetImpureReason(Source);

        return Reason is null ? null : $"calls {Source.ToDisplayString()}, which is not a {(isStateFreeRequired ? "state-free " : string.Empty)}pure method: {Reason}";
    }

    /// <summary>
    /// Gets what a condition contains that would be hoisted: the call of a method that is not a pure method, with the reason, or another part.
    /// </summary>
    /// <param name="part">The part of the condition.</param>
    /// <remarks>
    /// What a condition contains that would be hoisted: the call of a method that is not a pure method, with the reason, or another part.
    /// </remarks>
    public string GetHoistedConditionText(IOperation part)
        => GetImpureCallMessage(part, isStateFreeRequired: false) ?? "contains a call, a creation or a pattern variable";

    // The reasons that the declaration of a method gives, before its expression is examined.
    private string? GetShapeImpureReason(IMethodSymbol method)
        => GetDeclarationImpureReason(method) ?? GetSignatureImpureReason(method) ?? (GetPureGetterExpression(method) is null ? "its body is not an expression or a return statement, which only argument guards can precede" : null);

    private string? GetDeclarationImpureReason(IMethodSymbol method)
        => method.MethodKind != MethodKind.Ordinary ? "it is not an ordinary method" :
           method.ContainingType.TypeKind == TypeKind.Interface ? "it is declared in an interface" :
           method.IsVirtual || method.IsAbstract || method.IsOverride ? "it is virtual, abstract or an override" :
           !method.IsStatic && !method.ContainingType.IsExtension && !SymbolEqualityComparer.Default.Equals(names.GetRootMethod(method), method) ? "it implements an interface method" :
           excluded.IsGeneratedMember(method) || excluded.IsUnverifiedMember(method) ? "it is generated or unverified" :
           null;

    private static string? GetSignatureImpureReason(IMethodSymbol method)
        => method.ReturnsVoid ? "it doesn't return a value" :
           method.IsAsync || TypeRules.IsTaskType(method.ReturnType) ? "it is asynchronous" :
           method.Parameters.Any(p => p.RefKind is RefKind.Ref or RefKind.Out) ? "it has an out or ref parameter" :
           null;

    // For a part that calls a method of the compilation that is not a pure method, the reason of that method, so that the message leads to the cause.
    private string GetCalleeImpureReason(IOperation part)
        => part is IInvocationOperation Invocation && GetMethodSource(Invocation.TargetMethod) is IMethodSymbol Source && GetImpureReason(Source) is string Reason
            ? $", and {Source.Name} is not a pure method: {Reason}"
            : string.Empty;
}
