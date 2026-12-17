namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates local functions to methods of the type that contains the member where they are declared, with their captured variables as added parameters (see the Local Function Statement section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    private string GetLocalFunctionName(IMethodSymbol localFunction)
        => GetName(IdentifierKind.Method, DeclarationRules.GetContainerId(localFunction), localFunction.Name, DeclarationRules.GetLocation(localFunction));

    // A local function is static if it has the static modifier, if the containing member is static, or if it doesn't use this, directly or through the
    // local functions it calls.
    private bool IsStaticLocalFunction(IMethodSymbol localFunction)
        => localFunction.IsStatic || DeclarationRules.GetContainingMember(localFunction).IsStatic || !UsesThis(localFunction, new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default));

    private bool UsesThis(IMethodSymbol localFunction, HashSet<IMethodSymbol> visitedSet)
    {
        if (!visitedSet.Add(localFunction))
            return false;

        IOperation Body = GetLocalFunctionOperation(localFunction);

        return Body.DescendantsAndSelf().Any(p => p is IInstanceReferenceOperation ||
                                                  (p is IInvocationOperation { TargetMethod.MethodKind: MethodKind.LocalFunction } Call && UsesThis(Call.TargetMethod.OriginalDefinition, visitedSet)));
    }

    private ILocalFunctionOperation GetLocalFunctionOperation(IMethodSymbol localFunction)
        => GetOperation<ILocalFunctionOperation>(localFunction.DeclaringSyntaxReferences[0].GetSyntax());

    /// <summary>
    /// Gets the variables of the containing member that a local function captures, directly or through the local functions it calls, in their order of declaration.
    /// A captured local variable must be initialized in its declaration and never assigned.
    /// </summary>
    /// <param name="localFunction">The local function.</param>
    /// <returns>The captured parameters and local variables.</returns>
    /// <exception cref="UnsupportedException">A captured variable is not initialized in its declaration, or is assigned.</exception>
    private List<ISymbol> GetCapturedVariables(IMethodSymbol localFunction)
    {
        HashSet<ISymbol> CapturedSet = new(SymbolEqualityComparer.Default);

        CollectCapturedVariables(localFunction, CapturedSet, new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default));

        foreach (ILocalSymbol Local in CapturedSet.OfType<ILocalSymbol>())
            CheckCapturedLocal(localFunction, Local);

        return [.. CapturedSet.OrderBy(p => p.Locations[0].SourceSpan.Start)];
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
                IParameterReferenceOperation Parameter => Parameter.Parameter,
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

    private void CheckCapturedLocal(IMethodSymbol localFunction, ILocalSymbol local)
    {
        if (!IsUnchangedLocal(DeclarationRules.GetContainingMember(localFunction), local))
            throw UnsupportedException.Create(UnsupportedCode.LocalFunctionCapture, $"The local function {localFunction.Name} captures the variable {local.Name}, which is not initialized in its declaration, or is assigned.", DeclarationRules.GetLocation(localFunction));
    }

    // A local variable that a local function or a lambda can capture is initialized in its declaration, or is a foreach or catch variable, and is not the
    // target of an assignment, an increment, a decrement or a ref or out argument anywhere in the containing member.
    private bool IsUnchangedLocal(ISymbol member, ILocalSymbol local)
    {
        SyntaxNode? Declaration = local.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax();
        bool IsInitialized = Declaration is VariableDeclaratorSyntax { Initializer: not null } or ForEachStatementSyntax or CatchDeclarationSyntax ||
                             (Declaration is SingleVariableDesignationSyntax && Declaration.FirstAncestorOrSelf<ForEachVariableStatementSyntax>() is ForEachVariableStatementSyntax ForEach && ForEach.Variable.Span.Contains(Declaration.Span));

        return IsInitialized && !member.DeclaringSyntaxReferences.Select(p => p.GetSyntax()).Any(p => Sources.GetSemanticModel(p.SyntaxTree).GetOperation(p) is IOperation Body &&
            Body.DescendantsAndSelf().OfType<ILocalReferenceOperation>().Any(q => q.Local.Equals(local, SymbolEqualityComparer.Default) && OperationRules.IsWrittenReference(q)));
    }

    /// <summary>
    /// Writes the method of a local function: [static] method <c>&lt;&lt;#name&gt;&gt;&lt;&lt;typeParameters&gt;&gt;(&lt;&lt;parameters&gt;&gt;, &lt;&lt;captured&gt;&gt;)</c>, with its body.
    /// </summary>
    /// <param name="writer">The writer of the type.</param>
    /// <param name="syntax">The local function.</param>
    private void WriteLocalFunction(DafnyWriter writer, LocalFunctionStatementSyntax syntax)
    {
        IMethodSymbol LocalFunction = Sources.GetSemanticModel(syntax.SyntaxTree).GetDeclaredSymbol(syntax) ?? throw new InvalidOperationException($"The local function {syntax.Identifier} has no symbol.");
        Counterpart NameCounterpart = Counterpart.Of(syntax.Identifier);

        SupportRules.CheckMemberModifiers(syntax.Modifiers, [SyntaxKind.StaticKeyword], LocalFunction);
        SupportRules.CheckAttributes(LocalFunction, AttributeTarget.Other);

        if (LocalFunction.RefKind != RefKind.None)
            throw UnsupportedException.Create(UnsupportedCode.RefReturnOrLocal, $"The ref return of the local function {LocalFunction.Name} is not supported.", syntax.ReturnType.GetLocation());

        bool IsThrowing = CanThrow(LocalFunction);
        List<ITypeParameterSymbol> TypeParameterList = DeclarationRules.GetLocalFunctionTypeParameters(LocalFunction);
        List<(string Name, ITypeSymbol Type, Counterpart Counterpart)> CapturedList = [.. GetCapturedVariables(LocalFunction).Select(p => (GetVariableName(p), GetMemberTypeOfVariable(p), NameCounterpart))];

        writer.WriteLine();

        if (IsStaticLocalFunction(LocalFunction))
        {
            writer.Write("static", NameCounterpart);
            writer.WriteSpace();
        }

        writer.Write("method", NameCounterpart);
        writer.WriteSpace();
        writer.Write(GetLocalFunctionName(LocalFunction), NameCounterpart);

        if (TypeParameterList.Count > 0)
        {
            writer.Write("<", NameCounterpart);

            for (int i = 0; i < TypeParameterList.Count; i++)
            {
                if (i > 0)
                    writer.WriteText(", ", NameCounterpart);

                WriteTypeParameter(writer, TypeParameterList[i], addedCounterpart: NameCounterpart);
            }

            writer.Write(">", NameCounterpart);
        }

        WriteParameters(writer, LocalFunction, syntax.ParameterList, CapturedList);
        WriteReturns(writer, TypeRules.GetResultType(LocalFunction), DeclarationRules.GetReferenceParameters(LocalFunction), Counterpart.Of(syntax.ReturnType), syntax.ReturnType.GetLocation(), IsThrowing);
        writer.WriteLine();
        WriteFrameWithContracts(writer, LocalFunction, NameCounterpart, IsThrowing);
        WriteBody(writer, LocalFunction, syntax.Body, syntax.Body?.Statements ?? [], syntax.ExpressionBody, NameCounterpart, IsThrowing);
    }

    private string GetVariableName(ISymbol variable)
        => variable is ILocalSymbol Local ? GetLocalName(Local) : GetParameterName((IParameterSymbol)variable);

    private static ITypeSymbol GetMemberTypeOfVariable(ISymbol variable)
        => variable is ILocalSymbol Local ? Local.Type : ((IParameterSymbol)variable).Type;

    // A call of a local function: <<#type>>.<<#name>> for a static one, with the type parameters of the containing method and of the local functions that contain it,
    // followed by its own type arguments, and the captured variables after the arguments.
    private void WriteLocalFunctionCall(DafnyWriter writer, IMethodSymbol localFunction, SyntaxNode syntax, System.Collections.Immutable.ImmutableArray<IArgumentOperation> arguments)
    {
        IMethodSymbol LocalFunction = localFunction.OriginalDefinition;
        Counterpart NameCounterpart = CounterpartRules.GetCallNameCounterpart(syntax);
        Location CallLocation = syntax.GetLocation();

        if (IsStaticLocalFunction(LocalFunction))
            WriteStaticPrefix(writer, LocalFunction.ContainingType, NameCounterpart, CallLocation);

        writer.Write(GetLocalFunctionName(LocalFunction), NameCounterpart);

        List<ITypeParameterSymbol> TypeParameterList = DeclarationRules.GetLocalFunctionTypeParameters(LocalFunction);
        List<ITypeParameterSymbol> EnclosingList = [.. TypeParameterList.Take(TypeParameterList.Count - LocalFunction.TypeParameters.Length)];

        SupportRules.CheckStringTypeArguments(localFunction.TypeParameters, localFunction.TypeArguments, CallLocation);

        if (EnclosingList.Count > 0 || !localFunction.TypeArguments.IsEmpty)
        {
            writer.Write("<", NameCounterpart);
            writer.WriteText(string.Join(", ", EnclosingList.Select(p => GetTypeParameterName(p, CallLocation))), NameCounterpart);

            for (int i = 0; i < localFunction.TypeArguments.Length; i++)
            {
                if (i > 0 || EnclosingList.Count > 0)
                    writer.WriteText(", ", NameCounterpart);

                WriteType(writer, localFunction.TypeArguments[i], NameCounterpart, CallLocation);
            }

            writer.Write(">", NameCounterpart);
        }

        WriteArguments(writer, arguments, NameCounterpart, extraNames: [.. GetCapturedVariables(LocalFunction).Select(GetVariableName)]);
    }
}
