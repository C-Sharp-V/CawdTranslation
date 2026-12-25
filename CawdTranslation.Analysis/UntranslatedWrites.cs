namespace CSharpV.Cawd.Translation.Analysis;

using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Finds the assignments, in code that is not translated, of the state read by invariants over mutable state, which would not be checked (see the Invariants Over Mutable State section of the specification).
/// </summary>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="excluded">Recognizes the code that is not verified.</param>
/// <param name="invariants">The invariants of the types.</param>
internal sealed class UntranslatedWrites(SourceCompilations sources, ExcludedCode excluded, InvariantConditions invariants)
{
    /// <summary>
    /// Checks that no code that is not translated assigns the guarded state of a class with invariants over mutable state.
    /// </summary>
    /// <param name="type">The class.</param>
    /// <exception cref="UnsupportedException">Generated or unverified code assigns this state.</exception>
    public void CheckWrites(INamedTypeSymbol type)
    {
        if (!invariants.HasMutableInvariants(type))
            return;

        HashSet<string> NameSet = [.. type.GetMembers().Where(invariants.IsGuardedMember).Select(p => p.Name)];

        foreach (SyntaxTree Tree in sources.GetCompilation(type.DeclaringSyntaxReferences[0].SyntaxTree).SyntaxTrees)
        {
            SemanticModel Model = sources.GetSemanticModel(Tree);

            foreach (IdentifierNameSyntax Name in Tree.GetRoot().DescendantNodes().OfType<IdentifierNameSyntax>().Where(p => NameSet.Contains(p.Identifier.ValueText)))
                CheckReference(type, Model, Name);
        }
    }

    private void CheckReference(INamedTypeSymbol type, SemanticModel model, IdentifierNameSyntax name)
    {
        ExpressionSyntax Reference = name.Parent is MemberAccessExpressionSyntax Access && Access.Name == name ? Access : name;

        if (model.GetSymbolInfo(name).Symbol is not ISymbol { Kind: SymbolKind.Field or SymbolKind.Property } Member ||
            !SymbolEqualityComparer.Default.Equals(Member.ContainingType.OriginalDefinition, type.OriginalDefinition) ||
            !invariants.IsGuardedMember(Member) ||
            !IsWritten(model, Reference) ||
            GetEnclosingMember(model, name) is not ISymbol Enclosing ||
            !excluded.IsExcludedMember(Enclosing))
        {
            return;
        }

        throw UnsupportedException.Create(UnsupportedCode.UncheckedInvariantWrite, $"The assignment of {Member.ToDisplayString()} is not verified, and could break the invariant of {type.ToDisplayString()}.", Reference.GetLocation());
    }

    // The target of an assignment, a ref or out argument, or an expression whose address or reference is taken.
    private static bool IsWritten(SemanticModel model, ExpressionSyntax reference)
        => reference.Parent is RefExpressionSyntax || reference.Parent.IsKind(SyntaxKind.AddressOfExpression) ||
           (model.GetOperation(reference) is IMemberReferenceOperation Operation && OperationRules.IsWrittenReference(Operation));

    private static ISymbol? GetEnclosingMember(SemanticModel model, SyntaxNode node)
    {
        ISymbol? Enclosing = model.GetEnclosingSymbol(node.SpanStart);

        return Enclosing is IMethodSymbol { MethodKind: MethodKind.LocalFunction or MethodKind.AnonymousFunction } Nested ? DeclarationRules.GetContainingMember(Nested) : Enclosing;
    }
}
