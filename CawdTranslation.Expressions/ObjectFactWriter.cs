namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Writes, in the members that need them, the facts of C# without which Dafny cannot prove the contract helpers <c>IsUnmodified</c> and <c>ModifiesOnly</c> (see the Contract Helpers section of the specification).
/// </summary>
/// <param name="sources">The compilations of the program.</param>
/// <param name="conditions">The conditions of contracts.</param>
/// <param name="types">Writes the types.</param>
/// <param name="sequences">Translates the elements of collections.</param>
/// <param name="contracts">Writes the conditions of contracts.</param>
/// <param name="rules">Finds the methods that change only their receiver.</param>
/// <param name="calls">Writes the helpers on calls.</param>
internal sealed class ObjectFactWriter(SourceCompilations sources, ContractConditions conditions, TypeWriter types, SequenceWriter sequences, ContractWriter contracts, ReceiverChangeRules rules, NamedCallWriter calls)
{
    /// <summary>
    /// Writes the facts at the beginning of a body, if the member or a method that it calls has a postcondition with one of the helpers.
    /// </summary>
    /// <param name="context">The context of the body.</param>
    /// <param name="nodes">The code of the body.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    public void StartBody(BodyContext context, IEnumerable<SyntaxNode> nodes, Counterpart counterpart)
    {
        calls.WriteSafetyFacts(context.Writer, nodes, counterpart);

        List<SyntaxNode> NodeList = [.. nodes.SelectMany(p => p.DescendantNodesAndSelf())];
        List<BoundCondition> ConditionList = [.. NodeList.OfType<ExpressionSyntax>().Select(FindCalledMethod).OfType<IMethodSymbol>().Append(context.Method).Distinct<IMethodSymbol>(SymbolEqualityComparer.Default).SelectMany(GetFrameConditions)];

        if (ConditionList.Count == 0)
            return;

        // The types of a called method that depend on its type parameters are those of the arguments.
        List<ITypeSymbol> TypeList = [.. NodeList.OfType<ExpressionSyntax>().Select(FindType).OfType<ITypeSymbol>()];

        TypeList.AddRange(GetContractTypes(context.Method));
        TypeList.AddRange(ConditionList.SelectMany(p => ProofRules.GetFrameHelpers(p).SelectMany(FrameHelperWriter.GetTypes).Where(q => SymbolEqualityComparer.Default.Equals(p.Condition.Member, context.Method) || !ReachableTypes.HasTypeParameter(q))));

        WriteTypeFacts(context.Writer, TypeList, counterpart);
        context.Facts = new ObjectFacts(contracts, rules, context);
    }

    // The types of the parameters, and of the expressions of the contract, about which the member may have to prove that something has not changed.
    private IEnumerable<ITypeSymbol> GetContractTypes(IMethodSymbol method)
    {
        IEnumerable<ITypeSymbol> SignatureTypes = method.Parameters.Select(p => p.Type).Append(method.ContainingType);
        IEnumerable<ITypeSymbol> ConditionTypes = conditions.GetBoundConditions(method).SelectMany(p => p.Operation.DescendantsAndSelf()).Select(p => p.Type).OfType<ITypeSymbol>();

        return SignatureTypes.Concat(ConditionTypes).Where(ReachableTypes.IsObjectType).Select(RemoveAnnotation);
    }

    private static ITypeSymbol RemoveAnnotation(ITypeSymbol type)
        => type.WithNullableAnnotation(NullableAnnotation.NotAnnotated);

    // The callers of a method with a condition that is not valid don't report it.
    private IEnumerable<BoundCondition> GetFrameConditions(IMethodSymbol method)
    {
        IMethodSymbol Source = sources.ToSourceSymbol(method.OriginalDefinition);

        try
        {
            return sources.IsOwnSource(Source) ? conditions.GetBoundConditions(Source).Where(ProofRules.HasFrameHelper) : [];
        }
        catch (UnsupportedException)
        {
            return [];
        }
    }

    private IMethodSymbol? FindCalledMethod(ExpressionSyntax node)
        => sources.GetSemanticModel(node.SyntaxTree).GetSymbolInfo(node).Symbol switch
        {
            IMethodSymbol Method => Method,
            IPropertySymbol Property => Property.GetMethod,
            _ => null,
        };

    // The type of a value. The name of a type in the code is not a value, and an exception is not always translated.
    private ITypeSymbol? FindType(ExpressionSyntax node)
    {
        SemanticModel Model = sources.GetSemanticModel(node.SyntaxTree);

        return Model.GetTypeInfo(node).Type is ITypeSymbol Type && ReachableTypes.IsObjectType(Type) && !IsException(Type) && Model.GetSymbolInfo(node).Symbol is not INamespaceOrTypeSymbol
            ? RemoveAnnotation(Type)
            : null;
    }

    private static bool IsException(ITypeSymbol type)
        => type is INamedTypeSymbol { Name: nameof(Exception), ContainingNamespace: { Name: nameof(System), ContainingNamespace.IsGlobalNamespace: true } } || (type.BaseType is INamedTypeSymbol Base && IsException(Base));

    // assume {:axiom} forall o: <<type>> :: !((o as object) is <<other>>) && ...;, for the types that no object has in common, which Dafny doesn't know since
    // classes are translated to traits, and assume {:axiom} forall o: <<collection>> | allocated(o) :: allocated(o.Elements());, since the elements of a
    // collection that exists are objects that exist.
    private void WriteTypeFacts(DafnyWriter writer, List<ITypeSymbol> typeList, Counterpart counterpart)
    {
        List<(ITypeSymbol Type, string Text)> TextList = [];

        foreach (ITypeSymbol Type in typeList)
            if (TryGetTypeText(Type, out string Text) && !TextList.Any(p => p.Text == Text))
                TextList.Add((Type, Text));

        for (int i = 0; i < TextList.Count; i++)
        {
            List<string> OtherList = [.. TextList.Skip(i + 1).Where(p => ReachableTypes.IsUnrelated(TextList[i].Type, p.Type)).Select(p => $"!((o as object) is {p.Text})")];

            if (OtherList.Count > 0)
                WriteAssumption(writer, $"forall o: {TextList[i].Text} {{:nowarn}} :: {string.Join(" && ", OtherList)}", counterpart);
        }

        foreach ((_, string Text) in TextList.Where(p => sequences.IsFrameworkCollection(p.Type)))
            WriteAssumption(writer, $"forall o: {Text} {{:nowarn}} | allocated(o) :: allocated(o.Elements())", counterpart);
    }

    // The types that are not supported are reported where they are used.
    private bool TryGetTypeText(ITypeSymbol type, out string text)
    {
        DafnyWriter Writer = new();

        try
        {
            types.WriteTraitType(Writer, type, Counterpart.Approximate, Location.None);
            text = Writer.Text;
            return true;
        }
        catch (UnsupportedException)
        {
            text = string.Empty;
            return false;
        }
    }

    private static void WriteAssumption(DafnyWriter writer, string condition, Counterpart counterpart)
    {
        writer.WriteText($"assume {{:axiom}} {condition};", counterpart);
        writer.WriteLine();
    }
}
