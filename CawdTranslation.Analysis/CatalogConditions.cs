namespace CSharpV.Cawd.Translation.Analysis;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Binds the conditions of the contract catalog, whose members have no source, in synthetic static methods (see the Binding section of the framework specification).
/// </summary>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="catalog">The contracts of the catalog.</param>
internal sealed class CatalogConditions(SourceCompilations sources, CatalogContracts catalog)
{
    /// <summary>
    /// The name of the parameter that stands for <see langword="this"/> in a synthetic method.
    /// </summary>
    public const string ThisParameterName = "__cawd_this";

    /// <summary>
    /// The name of the parameter that stands for the return value in a synthetic method.
    /// </summary>
    public const string ResultParameterName = ContractConditions.ReturnValueVariableName;

    private const string SyntheticMethodPrefix = "__cawd_condition_";
    private const string ConditionPlaceholder = "true";

    // The errors of a comparison of a value type with null, by an operator, by a pattern, and by a pattern on a span.
    private static readonly HashSet<string> ValueTypeNullTestSet = new(StringComparer.Ordinal) { "CS0019", "CS0037", "CS9135" };

    // The warnings on the dereference of a reference that can be null, and on the value of a nullable value that can be null.
    private static readonly HashSet<string> NullDereferenceSet = new(StringComparer.Ordinal) { "CS8602", "CS8629" };

    private static readonly SymbolDisplayFormat TypeFormat = SymbolDisplayFormat.FullyQualifiedFormat.WithMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier |
                                                                                                                              SymbolDisplayMiscellaneousOptions.UseSpecialTypes |
                                                                                                                              SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers);

    private readonly Dictionary<IMethodSymbol, List<CatalogCondition>> ConditionTable = new(SymbolEqualityComparer.Default);

    /// <summary>
    /// Gets the conditions of the effective contract of a member in the catalog, bound, the preconditions first.
    /// </summary>
    /// <param name="method">The method, the constructor or the accessor, without source.</param>
    /// <returns>The conditions.</returns>
    public List<CatalogCondition> GetConditions(IMethodSymbol method)
    {
        IMethodSymbol Method = method.OriginalDefinition;

        if (!ConditionTable.TryGetValue(Method, out List<CatalogCondition>? ConditionList))
        {
            BindType(Method.ContainingType);
            ConditionList = ConditionTable.TryGetValue(Method, out List<CatalogCondition>? BoundList) ? BoundList : [];
        }

        return ConditionList;
    }

    // The conditions of all the members of a type are bound in a single tree.
    private void BindType(INamedTypeSymbol type)
    {
        List<IMethodSymbol> MemberList = [];
        List<CatalogCondition> ConditionList = [];

        foreach (IMethodSymbol Member in type.GetMembers().OfType<IMethodSymbol>())
        {
            List<CatalogCondition> MemberConditionList = catalog.GetConditions(Member);

            ConditionTable[Member] = MemberConditionList;

            if (MemberConditionList.Count == 0)
                continue;

            MemberList.Add(Member);
            ConditionList.AddRange(MemberConditionList);
        }

        if (ConditionList.Count == 0)
            return;

        List<CatalogCondition> BoundList = BindConditions(type, ConditionList);
        int Position = 0;

        foreach (IMethodSymbol Member in MemberList)
        {
            int Count = ConditionTable[Member].Count;

            ConditionTable[Member] = BoundList.GetRange(Position, Count);
            Position += Count;
        }
    }

    // Consecutive conditions of the same member are the statements of one synthetic method, so that C# knows what the first ones guarantee to the next ones.
    private List<CatalogCondition> BindConditions(INamedTypeSymbol type, List<CatalogCondition> conditionList)
    {
        if (sources.FindReferencingCompilation(type.ContainingAssembly) is not Compilation Original)
            return [.. conditionList.Select(p => p with { Failure = "no compilation references the assembly" })];

        ParseOptions Options = Original.SyntaxTrees.FirstOrDefault()?.Options ?? CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest);
        SyntaxTree Tree = CreateTree(conditionList, Options);
        Compilation Copy = sources.AddProof(Original.WithOptions(((CSharpCompilationOptions)Original.Options).WithAllowUnsafe(true)).AddSyntaxTrees(Tree), Original, Options, conditionList.Select(p => p.Text));
        SemanticModel Model = Copy.GetSemanticModel(Tree);
        List<Diagnostic> DiagnosticList = [.. Model.GetDiagnostics()];
        List<IfStatementSyntax> StatementList = [.. Tree.GetRoot().DescendantNodes().OfType<IfStatementSyntax>()];
        List<CatalogCondition> BoundList = [];

        sources.AddCopy(Model, Original);

        for (int i = 0; i < conditionList.Count; i++)
        {
            IfStatementSyntax Statement = StatementList[i];
            ExpressionSyntax Expression = ((ParenthesizedExpressionSyntax)((PrefixUnaryExpressionSyntax)Statement.Condition).Operand).Expression;
            MethodDeclarationSyntax Container = Statement.Ancestors().OfType<MethodDeclarationSyntax>().First();
            List<Diagnostic> OwnList = [.. DiagnosticList.Where(p => Container.ParameterList.Span.Contains(p.Location.SourceSpan) || Statement.Span.Contains(p.Location.SourceSpan))];
            Diagnostic? Error = OwnList.FirstOrDefault(p => IsError(p) && !ProofRules.IsIgnoredError(Model, p));
            Diagnostic? Dereference = OwnList.FirstOrDefault(p => NullDereferenceSet.Contains(p.Id));

            BoundList.Add(Error is not null ? conditionList[i] with { Failure = GetMessage(Error), IsValueTypeNullTest = IsNullTestOfValueType(Error, Statement) } :
                          Dereference is not null ? conditionList[i] with { Failure = GetMessage(Dereference) } :
                          conditionList[i] with { Operation = Model.GetOperation(Expression), Synthetic = Model.GetDeclaredSymbol(Container) });
        }

        return BoundList;
    }

    // An experimental member is reported as an error whose identifier is not that of a C# diagnostic. A warning that the project reports as an error, such as
    // that of an argument that can be null, doesn't make the condition invalid.
    private static bool IsError(Diagnostic diagnostic)
        => diagnostic.Severity == DiagnosticSeverity.Error && !diagnostic.IsWarningAsError && diagnostic.Id.StartsWith("CS", StringComparison.Ordinal);

    private static bool IsNullTestOfValueType(Diagnostic error, SyntaxNode statement)
        => ValueTypeNullTestSet.Contains(error.Id) &&
           statement.FindNode(error.Location.SourceSpan).DescendantNodesAndSelf().Any(p => p.IsKind(SyntaxKind.NullLiteralExpression));

    private static string GetMessage(Diagnostic diagnostic)
        => $"{diagnostic.Id}: {diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture)}";

    private static SyntaxTree CreateTree(List<CatalogCondition> conditionList, ParseOptions options)
    {
        StringBuilder Builder = new();
        int MethodCount = 0;

        _ = Builder.Append("#nullable enable\ninternal static unsafe class ").Append(ContractConditions.CatalogSyntheticTypeName).Append("\n{\n");

        for (int i = 0; i < conditionList.Count; i++)
        {
            bool IsFirst = i == 0 || !IsSameMethod(conditionList[i - 1], conditionList[i]);
            bool IsLast = i + 1 == conditionList.Count || !IsSameMethod(conditionList[i], conditionList[i + 1]);

            if (IsFirst)
                AppendHeader(Builder, conditionList[i], $"{SyntheticMethodPrefix}{++MethodCount}");

            _ = Builder.Append("if (!(").Append(ConditionPlaceholder).Append(")) return false;\n");

            if (IsLast)
                _ = Builder.Append("return true;\n}\n");
        }

        SyntaxNode Root = CSharpSyntaxTree.ParseText(Builder.Append("}\n").ToString(), (CSharpParseOptions)options).GetRoot();
        List<LiteralExpressionSyntax> PlaceholderList = [.. Root.DescendantNodes().OfType<IfStatementSyntax>().Select(p => p.Condition.DescendantNodes().OfType<LiteralExpressionSyntax>().First())];
        Dictionary<SyntaxNode, int> IndexTable = [];

        for (int i = 0; i < PlaceholderList.Count; i++)
            IndexTable[PlaceholderList[i]] = i;

        SyntaxNode NewRoot = Root.ReplaceNodes(PlaceholderList, (original, _) => ParseCondition(conditionList[IndexTable[original]], options));

        return CSharpSyntaxTree.Create((CSharpSyntaxNode)NewRoot, (CSharpParseOptions)options);
    }

    private static bool IsSameMethod(CatalogCondition first, CatalogCondition second)
        => first.IsPostcondition == second.IsPostcondition && first.Member.Equals(second.Member, SymbolEqualityComparer.Default);

    // The condition is enclosed in parentheses, so that a text that is not a single expression cannot give more than one statement.
    private static ExpressionSyntax ParseCondition(CatalogCondition condition, ParseOptions options)
    {
        ExpressionSyntax Parsed = ContractConditions.ParseConditionText(condition.Text, condition.IsPostcondition, options);

        return Parsed.ReplaceNodes(Parsed.DescendantNodesAndSelf().OfType<ThisExpressionSyntax>(), (original, _) => SyntaxFactory.IdentifierName(ThisParameterName).WithTriviaFrom(original));
    }

    private static void AppendHeader(StringBuilder builder, CatalogCondition condition, string name)
    {
        IMethodSymbol Member = condition.Member;
        List<ITypeParameterSymbol> TypeParameterList = [.. TypeRules.GetAllTypeParameters(Member.ContainingType), .. Member.TypeParameters];
        List<string> ParameterList = [.. Member.Parameters.Where(p => condition.IsPostcondition || p.RefKind != RefKind.Out).Select(p => $"{p.Type.ToDisplayString(TypeFormat)} @{p.Name}")];

        if (!Member.IsStatic && Member.MethodKind != MethodKind.Constructor)
            ParameterList.Add($"{Member.ContainingType.ToDisplayString(TypeFormat)} {ThisParameterName}");

        if (condition.IsPostcondition && TypeRules.GetResultType(Member) is ITypeSymbol ResultType)
            ParameterList.Add($"{ResultType.ToDisplayString(TypeFormat)} {ResultParameterName}");

        _ = builder.Append("private static bool ").Append(name);

        if (TypeParameterList.Count > 0)
            _ = builder.Append('<').Append(string.Join(", ", TypeParameterList.Select(p => p.Name))).Append('>');

        _ = builder.Append('(').Append(string.Join(", ", ParameterList)).Append(')');

        foreach (ITypeParameterSymbol TypeParameter in TypeParameterList)
            AppendConstraints(builder, TypeParameter);

        _ = builder.Append("\n{\n");
    }

    private static void AppendConstraints(StringBuilder builder, ITypeParameterSymbol typeParameter)
    {
        List<string> ConstraintList = [];

        if (typeParameter.HasUnmanagedTypeConstraint)
            ConstraintList.Add("unmanaged");
        else if (typeParameter.HasValueTypeConstraint)
            ConstraintList.Add("struct");
        else if (typeParameter.HasReferenceTypeConstraint)
            ConstraintList.Add("class");
        else if (typeParameter.HasNotNullConstraint)
            ConstraintList.Add("notnull");

        ConstraintList.AddRange(typeParameter.ConstraintTypes.Select(p => p.ToDisplayString(TypeFormat)));

        if (typeParameter.HasConstructorConstraint && !typeParameter.HasValueTypeConstraint)
            ConstraintList.Add("new()");

        if (typeParameter.AllowsRefLikeType)
            ConstraintList.Add("allows ref struct");

        if (ConstraintList.Count > 0)
            _ = builder.Append(" where ").Append(typeParameter.Name).Append(" : ").Append(string.Join(", ", ConstraintList));
    }
}
