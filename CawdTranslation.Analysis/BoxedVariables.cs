namespace CSharpV.Cawd.Translation.Analysis;

using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Decides which local variables are boxed, since a closure captures them and they are modified (see the Closures section of the specification).
/// </summary>
/// <param name="sources">The compilations of the translation.</param>
internal sealed class BoxedVariables(SourceCompilations sources)
{
    private readonly Dictionary<ILocalSymbol, bool> BoxedTable = new(SymbolEqualityComparer.Default);

    /// <summary>
    /// Gets whether a local variable is boxed: a lambda converted to a closure type captures it, and it is assigned after its declaration.
    /// </summary>
    /// <param name="local">The local variable.</param>
    /// <returns><see langword="true"/> if the variable is boxed; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="UnsupportedException">The variable must be boxed, and cannot be.</exception>
    public bool IsBoxed(ILocalSymbol local)
    {
        if (BoxedTable.TryGetValue(local, out bool IsCached))
            return IsCached;

        bool Result = false;

        if (local.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is SyntaxNode Declaration &&
            Declaration.Ancestors().FirstOrDefault(p => p is MemberDeclarationSyntax or AccessorDeclarationSyntax) is SyntaxNode Member)
        {
            SemanticModel Model = sources.GetSemanticModel(Declaration.SyntaxTree);
            List<IOperation> ReferenceList = [.. Member.DescendantNodes().Select(p => Model.GetOperation(p)).OfType<ILocalReferenceOperation>().Where(p => p.Local.Equals(local, SymbolEqualityComparer.Default))];

            Result = ReferenceList.Any(OperationRules.IsWrittenReference) && ReferenceList.Any(p => IsCapturedByClosure(p, Declaration));

            if (Result)
                CheckBoxedDeclaration(local, Declaration);
        }

        BoxedTable[local] = Result;
        return Result;
    }

    // A reference inside a lambda converted to a closure type, which doesn't contain the declaration of the variable.
    private static bool IsCapturedByClosure(IOperation reference, SyntaxNode declaration)
    {
        for (IOperation? Current = reference.Parent; Current is not null; Current = Current.Parent)
            if (Current is IAnonymousFunctionOperation Lambda && Lambda.Parent is IDelegateCreationOperation Creation && TypeRules.IsClosureType(Creation.Type) && !Lambda.Syntax.Span.Contains(declaration.Span))
                return true;

        return false;
    }

    // A boxed variable is declared by a local declaration statement, with an initializer.
    private static void CheckBoxedDeclaration(ILocalSymbol local, SyntaxNode declaration)
    {
        if (declaration is not VariableDeclaratorSyntax { Initializer: not null, Parent.Parent: LocalDeclarationStatementSyntax { UsingKeyword.RawKind: 0 } })
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedCapture, $"The variable {local.Name} is captured by a closure and assigned, and is not declared by a local declaration with an initializer.", declaration.GetLocation());
    }
}
