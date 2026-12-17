namespace CSharpV.Cawd.Translation.Analysis;

using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Gets the counterparts of declarations and calls in the C# source.
/// </summary>
internal static class CounterpartRules
{
    /// <summary>
    /// Gets the counterpart of the name of a call or a member access.
    /// </summary>
    /// <param name="syntax">The syntax node.</param>
    public static Counterpart GetCallNameCounterpart(SyntaxNode syntax)
        => syntax switch
        {
            InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax Access } => Counterpart.Of(Access.Name),
            InvocationExpressionSyntax Invocation => Counterpart.Of(Invocation.Expression),
            MemberAccessExpressionSyntax Access => Counterpart.Of(Access.Name),
            _ => Counterpart.Of(syntax),
        };

    /// <summary>
    /// Gets the counterpart of a symbol, its declaration.
    /// </summary>
    /// <param name="symbol">The symbol.</param>
    public static Counterpart CounterpartOf(ISymbol symbol)
        => symbol.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is SyntaxNode Node ? Counterpart.Of(Node) : Counterpart.Approximate;

    /// <summary>
    /// Gets the counterpart of a constructor: its name, or the name of its type.
    /// </summary>
    /// <param name="link">The constructor.</param>
    public static Counterpart GetConstructorCounterpart(ConstructorLink link)
        => link.Syntax is ConstructorDeclarationSyntax Syntax ? Counterpart.Of(Syntax.Identifier) :
           link.Primary is TypeDeclarationSyntax Primary ? Counterpart.Of(Primary.Identifier) :
           CounterpartOf(link.Class);
}
