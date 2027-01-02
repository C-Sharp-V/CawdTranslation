namespace CSharpV.Cawd.Translation.Analysis;

using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Finds the static fields and auto-properties that are never assigned, although they are not read-only (see the Helpers on Calls section of the specification).
/// </summary>
/// <param name="sources">The compilations of the program.</param>
internal sealed class StaticValueRules(SourceCompilations sources)
{
    private const string ThreadStaticName = "System.ThreadStaticAttribute";

    private readonly Dictionary<ISymbol, string?> ReasonTable = new(SymbolEqualityComparer.Default);

    /// <summary>
    /// Finds why the value of a static field or auto-property can change.
    /// </summary>
    /// <param name="member">The field or the auto-property, declared in the program.</param>
    /// <returns>The end of a sentence that gives the reason, or <see langword="null"/> if the value never changes after the initialization of the type.</returns>
    public string? FindChangeReason(ISymbol member)
    {
        // The member can come from the copy of a compilation where a condition is bound.
        ISymbol Member = sources.ToOriginalType(member.ContainingType).OriginalDefinition.GetMembers(member.Name).First(p => p.Kind == member.Kind);

        if (!ReasonTable.TryGetValue(Member, out string? Reason))
        {
            Reason = IsThreadStatic(Member) ? "has a different value for each thread" :
                     GetWriter(Member) is not ISymbol Writer ? null :
                     GuardedState.IsWritableFromOtherAssemblies(Member.ContainingType, Writer) ? "can be changed by another assembly" :
                     FindWrite(Member) is IdentifierNameSyntax Write ? $"is changed in {GetPlace(Write)}" :
                     null;
            ReasonTable.Add(Member, Reason);
        }

        return Reason;
    }

    // The symbol whose accessibility decides who can write the member, if it is not read-only.
    private static ISymbol? GetWriter(ISymbol member)
        => member is IPropertySymbol Property ? Property.SetMethod :
           member is IFieldSymbol { IsReadOnly: true } ? null :
           member;

    // The attribute of an auto-property is on its field.
    private static bool IsThreadStatic(ISymbol member)
        => member.ContainingType.GetMembers().OfType<IFieldSymbol>()
                 .Where(p => p.Equals(member, SymbolEqualityComparer.Default) || (p.AssociatedSymbol is ISymbol Associated && Associated.Equals(member, SymbolEqualityComparer.Default)))
                 .SelectMany(p => p.GetAttributes())
                 .Any(p => p.AttributeClass?.ToDisplayString() == ThreadStaticName);

    private IdentifierNameSyntax? FindWrite(ISymbol member)
        => sources.GetCompilation(member.DeclaringSyntaxReferences[0].SyntaxTree).SyntaxTrees.SelectMany(p => p.GetRoot().DescendantNodes())
                  .OfType<IdentifierNameSyntax>()
                  .FirstOrDefault(p => p.Identifier.ValueText == member.Name && IsReference(p, member) && IsWrite(GetAccess(p)) && !IsInStaticConstructor(p, member.ContainingType));

    private bool IsReference(IdentifierNameSyntax name, ISymbol member)
        => member.Equals(sources.GetSemanticModel(name.SyntaxTree).GetSymbolInfo(name).Symbol?.OriginalDefinition, SymbolEqualityComparer.Default);

    // The whole expression that gives access to the member, such as (Type.Name).
    private static ExpressionSyntax GetAccess(ExpressionSyntax expression)
        => expression.Parent switch
        {
            MemberAccessExpressionSyntax Access when Access.Name == expression => GetAccess(Access),
            ParenthesizedExpressionSyntax Parenthesized => GetAccess(Parenthesized),
            PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression } Suppressed => GetAccess(Suppressed),
            _ => expression,
        };

    // A reference to a field is a write, since the field can be changed through it.
    private bool IsWrite(ExpressionSyntax access)
        => access.Parent switch
        {
            AssignmentExpressionSyntax Assignment => Assignment.Left == access,
            PrefixUnaryExpressionSyntax Prefix => Prefix.Kind() is SyntaxKind.PreIncrementExpression or SyntaxKind.PreDecrementExpression or SyntaxKind.AddressOfExpression,
            PostfixUnaryExpressionSyntax => true,
            RefExpressionSyntax or MakeRefExpressionSyntax => true,
            ArgumentSyntax Argument => Argument.RefKindKeyword.Kind() is SyntaxKind.RefKeyword or SyntaxKind.OutKeyword || IsDeconstructed(Argument),
            MemberAccessExpressionSyntax Receiver => IsReferenceReceiver(sources.GetSemanticModel(Receiver.SyntaxTree).GetSymbolInfo(Receiver).Symbol),
            _ => false,
        };

    private static bool IsDeconstructed(ArgumentSyntax argument)
        => argument.Parent is TupleExpressionSyntax Tuple &&
           Tuple.Parent switch
           {
               AssignmentExpressionSyntax Assignment => Assignment.Left == Tuple,
               ArgumentSyntax Outer => IsDeconstructed(Outer),
               _ => false,
           };

    // An extension member can take its receiver by reference.
    private static bool IsReferenceReceiver(ISymbol? member)
        => member is IMethodSymbol { ReducedFrom.Parameters: [{ RefKind: RefKind.Ref }, ..] } or { ContainingType: { IsExtension: true, ExtensionParameter.RefKind: RefKind.Ref } };

    // As for a readonly field, the static constructor can set the value, but not a lambda or a local function that it declares.
    private static bool IsInStaticConstructor(IdentifierNameSyntax node, INamedTypeSymbol type)
        => node.Ancestors().FirstOrDefault(p => p is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or ConstructorDeclarationSyntax) is ConstructorDeclarationSyntax Constructor &&
           type.StaticConstructors.Any(p => p.DeclaringSyntaxReferences.Any(q => q.GetSyntax() == Constructor));

    private static string GetPlace(IdentifierNameSyntax node)
    {
        FileLinePositionSpan Span = node.SyntaxTree.GetLineSpan(node.Span);
        string Line = $"line {Span.StartLinePosition.Line + 1}";

        return Span.Path.Length > 0 ? $"{Line} of {Path.GetFileName(Span.Path)}" : Line;
    }
}
