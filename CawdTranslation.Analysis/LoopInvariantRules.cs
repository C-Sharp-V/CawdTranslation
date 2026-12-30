namespace CSharpV.Cawd.Translation.Analysis;

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Recognizes the invariant calls, the decreases calls and the position reads of the helper class of the C-Sharp-V.LoopInvariant package (see the Loop Invariants section of the specification).
/// </summary>
internal static class LoopInvariantRules
{
    /// <summary>
    /// The full name of the helper class.
    /// </summary>
    public const string LoopClassName = "CSharpV.Contracts.Loop";

    /// <summary>
    /// The tool name of the <c>GeneratedCode</c> attribute of the helper class.
    /// </summary>
    public const string ToolName = "C-Sharp-V.LoopInvariant";

    /// <summary>
    /// The name of the method that states an invariant.
    /// </summary>
    public const string InvariantName = "Invariant";

    /// <summary>
    /// The name of the method that states why a loop ends.
    /// </summary>
    public const string DecreasesName = "Decreases";

    /// <summary>
    /// The name of the extension property that gives the position in a loop.
    /// </summary>
    public const string PositionName = "Position";

    private const string GeneratedCodeAttributeName = "System.CodeDom.Compiler.GeneratedCodeAttribute";

    /// <summary>
    /// Gets whether a type is the helper class: a static class, not nested, named <c>CSharpV.Contracts.Loop</c>, with the <c>GeneratedCode</c> attribute of the package.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type is the helper class; otherwise, <see langword="false"/>.</returns>
    public static bool IsLoopClass(INamedTypeSymbol? type)
        => type is { IsStatic: true, ContainingType: null } &&
           AttributeRules.GetFullName(type) == LoopClassName &&
           type.GetAttributes().Any(p => p.AttributeClass is INamedTypeSymbol AttributeClass && AttributeRules.GetFullName(AttributeClass) == GeneratedCodeAttributeName && p.ConstructorArguments is [{ Value: ToolName }, ..]);

    /// <summary>
    /// Gets whether a method is the <c>Invariant</c> method of the helper class.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> if the method states a loop invariant; otherwise, <see langword="false"/>.</returns>
    public static bool IsInvariantMethod(IMethodSymbol method)
        => method is { Name: InvariantName, IsStatic: true, ReturnsVoid: true, Parameters: [{ Type.SpecialType: SpecialType.System_Boolean }] } && IsLoopClass(method.ContainingType);

    /// <summary>
    /// Gets whether a method is the <c>Decreases</c> method of the helper class.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> if the method states why a loop ends; otherwise, <see langword="false"/>.</returns>
    public static bool IsDecreasesMethod(IMethodSymbol method)
        => method is { Name: DecreasesName, IsStatic: true, ReturnsVoid: true, Parameters: [{ Type.SpecialType: SpecialType.System_Int64 }, { IsParams: true, Type: IArrayTypeSymbol { ElementType.SpecialType: SpecialType.System_Int64 } }] } && IsLoopClass(method.ContainingType);

    /// <summary>
    /// Gets whether a method is one of the methods of the helper class.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> if the method states a loop invariant or why a loop ends; otherwise, <see langword="false"/>.</returns>
    public static bool IsLoopMethod(IMethodSymbol method)
        => IsInvariantMethod(method) || IsDecreasesMethod(method);

    /// <summary>
    /// Gets whether a node is in a loop of the method, local function or lambda that contains it.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns><see langword="true"/> if a loop contains the node; otherwise, <see langword="false"/>.</returns>
    public static bool IsInLoop(SyntaxNode node)
        => node.Ancestors()
               .TakeWhile(p => p is not (LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax))
               .Any(p => p is WhileStatementSyntax or ForStatementSyntax or CommonForEachStatementSyntax or DoStatementSyntax);

    /// <summary>
    /// Gets whether a property is the <c>Position</c> extension property of the helper class.
    /// </summary>
    /// <param name="property">The property.</param>
    /// <returns><see langword="true"/> if the property is the position in a loop; otherwise, <see langword="false"/>.</returns>
    public static bool IsPositionProperty(IPropertySymbol property)
        => property is { Name: PositionName, IsStatic: false, Type.SpecialType: SpecialType.System_Int32, ContainingType: { IsExtension: true } Block } && IsLoopClass(Block.ContainingType);

    /// <summary>
    /// Gets whether a statement is an invariant call or a decreases call, and its invocation.
    /// </summary>
    /// <param name="model">The semantic model of the statement.</param>
    /// <param name="statement">The statement.</param>
    /// <param name="invocation">The invocation of the call.</param>
    /// <param name="isDecreases">Whether the statement is a decreases call.</param>
    /// <returns><see langword="true"/> if the statement is an invariant call or a decreases call; otherwise, <see langword="false"/>.</returns>
    public static bool IsLoopCall(SemanticModel model, StatementSyntax statement, [NotNullWhen(true)] out InvocationExpressionSyntax? invocation, out bool isDecreases)
    {
        invocation = null;
        isDecreases = false;

        if (statement is not ExpressionStatementSyntax { Expression: InvocationExpressionSyntax Invocation } ||
            model.GetSymbolInfo(Invocation).Symbol is not IMethodSymbol Method ||
            !IsLoopMethod(Method))
        {
            return false;
        }

        invocation = Invocation;
        isDecreases = IsDecreasesMethod(Method);
        return true;
    }

    /// <summary>
    /// Gets whether a member access is a read of the position in a loop.
    /// </summary>
    /// <param name="model">The semantic model of the member access.</param>
    /// <param name="node">The member access.</param>
    /// <returns><see langword="true"/> if the node is a position read; otherwise, <see langword="false"/>.</returns>
    public static bool IsPositionRead(SemanticModel model, MemberAccessExpressionSyntax node)
        => model.GetSymbolInfo(node).Symbol is IPropertySymbol Property && IsPositionProperty(Property);

    /// <summary>
    /// Gets the symbols of a name chain: a name of a local variable, a parameter, a field, a property or a type, <see langword="this"/>, or a member access of a field or a property on a name chain, without <see langword="this"/> and without the type that qualifies a static member.
    /// </summary>
    /// <param name="model">The semantic model of the expression.</param>
    /// <param name="expression">The expression.</param>
    /// <param name="symbols">The symbols of the names, from left to right.</param>
    /// <returns><see langword="true"/> if the expression is a name chain; otherwise, <see langword="false"/>.</returns>
    public static bool TryGetChainSymbols(SemanticModel model, ExpressionSyntax expression, [NotNullWhen(true)] out List<ISymbol>? symbols)
    {
        symbols = expression switch
        {
            ThisExpressionSyntax => [],
            NameSyntax Name => GetNameSymbols(model, Name),
            MemberAccessExpressionSyntax { RawKind: (int)SyntaxKind.SimpleMemberAccessExpression } Access => GetAccessSymbols(model, Access),
            _ => null,
        };

        return symbols is not null;
    }

    /// <summary>
    /// Finds the <see langword="foreach"/> statement that a position read refers to: the innermost one that encloses it in the same body and whose collection is a name chain with the same symbols as the receiver.
    /// </summary>
    /// <param name="model">The semantic model of the position read.</param>
    /// <param name="read">The position read.</param>
    /// <returns>The <see langword="foreach"/> statement, or <see langword="null"/> if the receiver is not a name chain or matches no enclosing statement.</returns>
    public static CommonForEachStatementSyntax? FindPositionLoop(SemanticModel model, MemberAccessExpressionSyntax read)
    {
        if (!TryGetChainSymbols(model, read.Expression, out List<ISymbol>? ReceiverSymbols))
            return null;

        // An position read in a lambda or a local function is not in an invariant of the enclosing loops, and no foreach statement encloses the member that
        // contains the read. An invariant condition is in the body of its loop, so an enclosing foreach statement contains it in its body.
        IEnumerable<SyntaxNode> AncestorList = read.Ancestors().TakeWhile(p => p is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or MemberDeclarationSyntax));

        foreach (CommonForEachStatementSyntax Loop in AncestorList.OfType<CommonForEachStatementSyntax>())
        {
            if (TryGetChainSymbols(model, Loop.Expression, out List<ISymbol>? CollectionSymbols) && CollectionSymbols.SequenceEqual(ReceiverSymbols, SymbolEqualityComparer.Default))
                return Loop;
        }

        return null;
    }

    // A type, or a variable, a field or a property used by its name alone.
    private static List<ISymbol>? GetNameSymbols(SemanticModel model, NameSyntax name)
        => model.GetSymbolInfo(name).Symbol switch
        {
            INamedTypeSymbol Type => [Type],
            ISymbol { Kind: SymbolKind.Local or SymbolKind.Parameter or SymbolKind.Field or SymbolKind.Property } Symbol when name is IdentifierNameSyntax => [Symbol],
            _ => null,
        };

    private static List<ISymbol>? GetAccessSymbols(SemanticModel model, MemberAccessExpressionSyntax access)
    {
        if (model.GetSymbolInfo(access).Symbol is INamedTypeSymbol Type)
            return [Type];

        if (model.GetSymbolInfo(access.Name).Symbol is not ISymbol { Kind: SymbolKind.Field or SymbolKind.Property } Member || !TryGetChainSymbols(model, access.Expression, out List<ISymbol>? Prefix))
            return null;

        // The type that qualifies a static member is left out, as this is, so that Shape.Stored and Stored have the same symbols.
        return Member.IsStatic && Prefix is [INamedTypeSymbol] ? [Member] : [.. Prefix, Member];
    }
}
