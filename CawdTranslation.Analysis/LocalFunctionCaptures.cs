namespace CSharpV.Cawd.Translation.Analysis;

using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Finds what local functions capture: the variables of the containing member, and <c>this</c> (see the Local Function Statement section of the specification).
/// </summary>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
internal sealed class LocalFunctionCaptures(SourceCompilations sources, MethodAnalysis analysis)
{
    /// <summary>
    /// Gets whether the method of a local function is static: the local function has the static modifier, the containing member is static, or the local function doesn't use <c>this</c>, directly or through the local functions it calls.
    /// </summary>
    /// <param name="localFunction">The local function.</param>
    /// <returns><see langword="true"/> if the method is static; otherwise, <see langword="false"/>.</returns>
    public bool IsStaticLocalFunction(IMethodSymbol localFunction)
        => localFunction.IsStatic || DeclarationRules.GetContainingMember(localFunction).IsStatic || !UsesThis(localFunction, new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default));

    /// <summary>
    /// Gets the variables of the containing member that a local function captures, directly or through the local functions it calls, in their order of declaration.
    /// A captured local variable must be initialized in its declaration and never assigned.
    /// </summary>
    /// <param name="localFunction">The local function.</param>
    /// <returns>The captured parameters and local variables.</returns>
    /// <exception cref="UnsupportedException">A captured variable is not initialized in its declaration, or is assigned.</exception>
    public List<ISymbol> GetCapturedVariables(IMethodSymbol localFunction)
    {
        HashSet<ISymbol> CapturedSet = new(SymbolEqualityComparer.Default);

        CollectCapturedVariables(localFunction, CapturedSet, new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default));

        foreach (ILocalSymbol Local in CapturedSet.OfType<ILocalSymbol>())
            CheckCapturedLocal(localFunction, Local);

        return [.. CapturedSet.OrderBy(p => p.Locations[0].SourceSpan.Start)];
    }

    private bool UsesThis(IMethodSymbol localFunction, HashSet<IMethodSymbol> visitedSet)
    {
        if (!visitedSet.Add(localFunction))
            return false;

        IOperation Body = GetLocalFunctionOperation(localFunction);

        // A captured parameter of a primary constructor is a field of this.
        return Body.DescendantsAndSelf().Any(p => p is IInstanceReferenceOperation ||
                                                  (p is IParameterReferenceOperation Parameter && DeclarationRules.IsCapturedParameterUse(Parameter)) ||
                                                  (p is IInvocationOperation { TargetMethod.MethodKind: MethodKind.LocalFunction } Call && UsesThis(Call.TargetMethod.OriginalDefinition, visitedSet)));
    }

    private void CollectCapturedVariables(IMethodSymbol localFunction, HashSet<ISymbol> capturedSet, HashSet<IMethodSymbol> visitedSet)
    {
        if (!visitedSet.Add(localFunction))
            return;

        foreach (IOperation Operation in GetLocalFunctionOperation(localFunction).DescendantsAndSelf())
        {
            ISymbol? Variable = Operation switch
            {
                ILocalReferenceOperation Local => Local.Local,
                IParameterReferenceOperation Parameter when !DeclarationRules.IsCapturedParameterUse(Parameter) => Parameter.Parameter,
                _ => null,
            };

            if (Variable is not null && !IsDeclaredIn(Variable, localFunction))
                _ = capturedSet.Add(Variable);

            if (Operation is IInvocationOperation { TargetMethod.MethodKind: MethodKind.LocalFunction } Call)
                CollectCapturedVariables(Call.TargetMethod.OriginalDefinition, capturedSet, visitedSet);
        }

        // A local function that is called captures what the callee captures, except its own variables.
        _ = capturedSet.RemoveWhere(p => IsDeclaredIn(p, localFunction));
    }

    private void CheckCapturedLocal(IMethodSymbol localFunction, ILocalSymbol local)
    {
        if (!analysis.IsUnchangedLocal(DeclarationRules.GetContainingMember(localFunction), local))
            throw UnsupportedException.Create(UnsupportedCode.LocalFunctionCapture, $"The local function {localFunction.Name} captures the variable {local.Name}, which is not initialized in its declaration, or is assigned.", DeclarationRules.GetLocation(localFunction));
    }

    private ILocalFunctionOperation GetLocalFunctionOperation(IMethodSymbol localFunction)
        => sources.GetOperation<ILocalFunctionOperation>(localFunction.DeclaringSyntaxReferences[0].GetSyntax());

    // Whether a variable is declared in a local function, or in a local function or a lambda that it contains.
    private static bool IsDeclaredIn(ISymbol variable, IMethodSymbol localFunction)
    {
        for (ISymbol? Container = variable.ContainingSymbol; Container is IMethodSymbol Method; Container = Method.ContainingSymbol)
        {
            if (Method.Equals(localFunction, SymbolEqualityComparer.Default))
                return true;

            if (Method.MethodKind is not (MethodKind.LocalFunction or MethodKind.AnonymousFunction))
                return false;
        }

        return false;
    }
}
