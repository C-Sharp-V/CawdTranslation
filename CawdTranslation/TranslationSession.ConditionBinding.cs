namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Binds the conditions of the contracts of a code member, as specified in the Condition Validity section of the C#V Analyzer Specification: the conditions are
/// written in a synthetic method added next to the member, in a copy of its syntax tree, whose parameters stand for those of the member, and are bound in a
/// compilation where the copy replaces the tree (see the Contracts section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    private const string SyntheticMethodName = "__cawd_conditions";
    private const string ConditionVariableName = "__cawd_condition";
    private const string ResultKeyword = "result";
    private const string OldKeyword = "old";
    private const string ConditionPlaceholder = "true";
    private const string PostconditionFeature = "csharpv-postcondition";
    private const string PostconditionFeatureValue = "true";

    // The kinds that the C#V compiler adds, which the stock Roslyn packages that the library is compiled against don't name.
    private const SyntaxKind ResultExpressionKind = (SyntaxKind)9500;
    private const SyntaxKind OldExpressionKind = (SyntaxKind)9502;

    // The return value of a postcondition is a local variable whose name has the length of the keyword, so that the spans of the condition don't change: its
    // second letter is the Cyrillic small letter ie.
    private const string ReturnValueVariableName = "rеsult";

    private readonly Dictionary<IMethodSymbol, List<BoundCondition>> BoundConditionTable = new(SymbolEqualityComparer.Default);

    // The compilations where conditions are bound, with the compilation whose tree they replace.
    private readonly Dictionary<IAssemblySymbol, Compilation> ConditionCompilationTable = new(SymbolEqualityComparer.Default);

    /// <summary>
    /// Gets the bound conditions of the contracts of a code member, in the order of the tags.
    /// </summary>
    /// <param name="member">The code member.</param>
    /// <returns>The bound conditions.</returns>
    /// <exception cref="UnsupportedException">A tag is malformed, or a condition is not valid.</exception>
    private List<BoundCondition> GetBoundConditions(IMethodSymbol member)
    {
        IMethodSymbol Member = member.OriginalDefinition;

        if (BoundConditionTable.TryGetValue(Member, out List<BoundCondition>? Cached))
            return Cached;

        List<ContractCondition> ConditionList = GetContractConditions(Member);
        List<BoundCondition> BoundList = ConditionList.Count == 0 ? [] : BindConditions(Member, ConditionList);

        BoundConditionTable[Member] = BoundList;
        return BoundList;
    }

    private List<BoundCondition> BindConditions(IMethodSymbol member, List<ContractCondition> conditionList)
    {
        SyntaxNode Declaration = GetDocumentedDeclarations(member).First();
        TypeDeclarationSyntax Container = Declaration as TypeDeclarationSyntax ?? Declaration.Parent as TypeDeclarationSyntax ?? throw new InvalidOperationException($"The member {member.Name} is not in a type.");
        SyntaxTree Tree = Declaration.SyntaxTree;
        SyntaxAnnotation Annotation = new();
        List<SyntaxAnnotation> ConditionAnnotationList = [.. conditionList.Select(_ => new SyntaxAnnotation())];
        string MethodText = CreateSyntheticMethod(member, Declaration, conditionList);
        MemberDeclarationSyntax Parsed = SyntaxFactory.ParseMemberDeclaration(MethodText) ?? throw new InvalidOperationException("The synthetic method doesn't parse.");
        MemberDeclarationSyntax Synthetic = InsertConditions(Parsed, conditionList, ConditionAnnotationList, Tree.Options).WithAdditionalAnnotations(Annotation);
        SyntaxNode NewRoot = Tree.GetRoot().ReplaceNode(Container, Container.AddMembers(Synthetic));
        SyntaxTree NewTree = Tree.WithRootAndOptions(NewRoot, Tree.Options);
        Compilation Original = compilations.First(p => p.ContainsSyntaxTree(Tree));
        Compilation Copy = Original.ReplaceSyntaxTree(Tree, NewTree);
        SemanticModel Model = Copy.GetSemanticModel(NewTree);
        MethodDeclarationSyntax Bound = NewTree.GetRoot().GetAnnotatedNodes(Annotation).OfType<MethodDeclarationSyntax>().First();
        IMethodSymbol SyntheticSymbol = Model.GetDeclaredSymbol(Bound) ?? throw new InvalidOperationException("The synthetic method has no symbol.");
        List<EqualsValueClauseSyntax> ClauseList = [.. GetConditionClauses(Bound)];
        SpanMap Map = new() { SourceTree = Tree };
        List<BoundCondition> BoundList = [];

        ModelTable[NewTree] = Model;
        ConditionCompilationTable[Copy.Assembly] = Original;

        for (int i = 0; i < conditionList.Count; i++)
            Map.Add(NewTree.GetRoot().GetAnnotatedNodes(ConditionAnnotationList[i]).First().FullSpan.Start, conditionList[i].PositionList);

        Counterpart.RegisterSpanMap(NewTree, Map);

        for (int i = 0; i < conditionList.Count; i++)
        {
            ContractCondition Condition = conditionList[i];
            EqualsValueClauseSyntax Clause = ClauseList[i];
            IOperation Operation = Model.GetOperation(Clause) is IVariableInitializerOperation Initializer ? Initializer.Value : throw new InvalidOperationException("The condition has no operation.");
            ILocalSymbol? ReturnValue = Clause.FirstAncestorOrSelf<BlockSyntax>()?.Statements.OfType<LocalDeclarationStatementSyntax>().SelectMany(p => p.Declaration.Variables)
                                              .Where(p => p.Identifier.ValueText == ReturnValueVariableName).Select(p => Model.GetDeclaredSymbol(p)).OfType<ILocalSymbol>().FirstOrDefault();

            // A condition that is not valid is reported, and left out of the contract.
            if (Recover(() => CheckConditionValidity(Model, Condition, Clause, Operation, SyntheticSymbol)))
                BoundList.Add(new BoundCondition(Condition, Operation, SyntheticSymbol, ReturnValue));
        }

        return BoundList;
    }

    /// <summary>
    /// Creates the text of the synthetic method of a code member, with a block for each condition, where a placeholder stands for the condition.
    /// </summary>
    /// <param name="member">The code member.</param>
    /// <param name="declaration">The declaration of the member.</param>
    /// <param name="conditionList">The conditions.</param>
    /// <returns>The text of the method.</returns>
    private static string CreateSyntheticMethod(IMethodSymbol member, SyntaxNode declaration, List<ContractCondition> conditionList)
    {
        StringBuilder Builder = new();
        string? ReturnType = GetReturnTypeText(member, declaration);

        _ = Builder.Append(member.IsStatic ? "\nstatic void " : "\nvoid ").Append(SyntheticMethodName);

        if (declaration is MethodDeclarationSyntax { TypeParameterList: TypeParameterListSyntax TypeParameters })
            _ = Builder.Append(TypeParameters.ToString());

        _ = Builder.Append('(').Append(string.Join(", ", GetSyntheticParameters(member, declaration))).Append(')');

        if (declaration is MethodDeclarationSyntax Method)
            _ = Builder.Append(' ').Append(string.Join(" ", Method.ConstraintClauses.Select(p => p.ToString())));

        _ = Builder.Append("\n{\n");

        foreach (ContractCondition Condition in conditionList)
        {
            _ = Builder.Append("{ ");

            if (Condition.IsPostcondition && ReturnType is not null)
                _ = Builder.Append(ReturnType).Append(' ').Append(ReturnValueVariableName).Append(" = default!; ");

            _ = Builder.Append("bool ").Append(ConditionVariableName).Append(" = ").Append(ConditionPlaceholder).Append("\n; }\n");
        }

        return Builder.Append("}\n").ToString();
    }

    // The conditions are inserted as nodes, since the synthetic method is parsed as regular code, where old e doesn't parse. Each condition replaces its
    // placeholder, and gets an annotation that gives its position in the copy.
    private static MemberDeclarationSyntax InsertConditions(MemberDeclarationSyntax method, List<ContractCondition> conditionList, List<SyntaxAnnotation> annotationList, ParseOptions options)
    {
        List<ExpressionSyntax> PlaceholderList = [.. GetConditionClauses(method).Select(p => p.Value)];
        Dictionary<SyntaxNode, int> IndexTable = [];

        for (int i = 0; i < PlaceholderList.Count; i++)
            IndexTable[PlaceholderList[i]] = i;

        return method.ReplaceNodes(PlaceholderList, (original, _) => ParseCondition(conditionList[IndexTable[original]], options).WithAdditionalAnnotations(annotationList[IndexTable[original]]));
    }

    private static IEnumerable<EqualsValueClauseSyntax> GetConditionClauses(SyntaxNode method)
        => method.DescendantNodes().OfType<VariableDeclaratorSyntax>().Where(p => p.Identifier.ValueText == ConditionVariableName).Select(p => p.Initializer).OfType<EqualsValueClauseSyntax>();

    // A postcondition is parsed as the C#V compiler parses it, where result and old are keywords, and a precondition as regular code.
    private static ExpressionSyntax ParseCondition(ContractCondition condition, ParseOptions options)
        => condition.IsPostcondition
            ? ReplaceResultKeyword(SyntaxFactory.ParseExpression(condition.Text, options: GetPostconditionOptions(options)))
            : SyntaxFactory.ParseExpression(condition.Text, options: options);

    // With this feature, the C#V compiler parses an expression as the condition of a postcondition. The stock compiler ignores it.
    private static ParseOptions GetPostconditionOptions(ParseOptions options)
        => options.WithFeatures(options.Features.ToImmutableDictionary().SetItem(PostconditionFeature, PostconditionFeatureValue));

    // The return value of a method, or of a get accessor, or null for a member that has none.
    private static string? GetReturnTypeText(IMethodSymbol member, SyntaxNode declaration)
        => declaration switch
        {
            MethodDeclarationSyntax Method when TypeRules.IsTaskType(member.ReturnType) => TaskRules.GetTaskResultText(Method.ReturnType),
            MethodDeclarationSyntax Method when !member.ReturnsVoid => Method.ReturnType.ToString(),
            BasePropertyDeclarationSyntax Property when member.MethodKind == MethodKind.PropertyGet => Property.Type.ToString(),
            _ => null,
        };

    // The parameters of the member, without modifier, default value or attribute, and value for a set accessor.
    private static IEnumerable<string> GetSyntheticParameters(IMethodSymbol member, SyntaxNode declaration)
    {
        ParameterListSyntax? ParameterList = declaration switch
        {
            BaseMethodDeclarationSyntax Method => Method.ParameterList,
            TypeDeclarationSyntax Type => Type.ParameterList,
            _ => null,
        };

        foreach (ParameterSyntax Parameter in ParameterList?.Parameters ?? default)
            yield return $"{Parameter.Type} {Parameter.Identifier.Text}";

        if (member.MethodKind == MethodKind.PropertySet && declaration is BasePropertyDeclarationSyntax Property)
            yield return $"{Property.Type} value";
    }

    // The result keyword is replaced by the local variable of the return value, whose name has the same length, except where result is an identifier, as
    // specified in the Condition Validity section of the C#V Analyzer Specification.
    private static ExpressionSyntax ReplaceResultKeyword(ExpressionSyntax expression)
        => expression.ReplaceNodes(expression.DescendantNodesAndSelf().OfType<ExpressionSyntax>().Where(IsResultKeyword), (original, _) => SyntaxFactory.IdentifierName(ReturnValueVariableName).WithTriviaFrom(original));

    // The C#V compiler parses the keyword as a node of its own, and the stock compiler as an identifier.
    private static bool IsResultKeyword(ExpressionSyntax expression)
        => expression.IsKind(ResultExpressionKind) || (expression is IdentifierNameSyntax Name && IsResultIdentifier(Name));

    private static bool IsResultIdentifier(IdentifierNameSyntax name)
        => name.Identifier.Text == ResultKeyword && !IsMemberName(name) && !SyntaxFacts.IsInTypeOnlyContext(name) && GetMemberAccessRoot(name).Parent is not ExpressionColonSyntax;

    private static bool IsMemberName(IdentifierNameSyntax name)
        => name.Parent switch
        {
            MemberAccessExpressionSyntax MemberAccess => MemberAccess.Name == name,
            QualifiedNameSyntax or AliasQualifiedNameSyntax or MemberBindingExpressionSyntax or NameColonSyntax or NameEqualsSyntax => true,
            _ => false,
        };

    private static ExpressionSyntax GetMemberAccessRoot(ExpressionSyntax expression)
    {
        ExpressionSyntax Root = expression;

        while (Root.Parent is MemberAccessExpressionSyntax MemberAccess && MemberAccess.Expression == Root)
            Root = MemberAccess;

        return Root;
    }

    /// <summary>
    /// Checks the rules of the Condition Validity section of the C#V Analyzer Specification on a bound condition.
    /// </summary>
    /// <param name="model">The semantic model of the copy.</param>
    /// <param name="condition">The condition.</param>
    /// <param name="clause">The initializer of the variable of the condition, in the synthetic method.</param>
    /// <param name="operation">The operation of the condition.</param>
    /// <param name="synthetic">The synthetic method.</param>
    /// <exception cref="UnsupportedException">The condition is not valid.</exception>
    private static void CheckConditionValidity(SemanticModel model, ContractCondition condition, EqualsValueClauseSyntax clause, IOperation operation, IMethodSymbol synthetic)
    {
        IMethodSymbol Member = condition.Member;
        SyntaxNode Statement = (SyntaxNode?)clause.FirstAncestorOrSelf<BlockSyntax>() ?? clause;
        bool HasError = model.GetDiagnostics(Statement.Span).Any(p => p.Severity == DiagnosticSeverity.Error) ||
                        (condition.IsPostcondition && (DeclaresKeywordVariable(clause.Value) || HasInvalidOldOperand(clause.Value) || UsesVariableMissingOnEntry(model, clause.Value, condition))) ||
                        clause.Value.DescendantNodesAndSelf().Any(p => HasSideEffect(p) || p is BaseExpressionSyntax) ||
                        ReferencesInaccessibleOrOutSymbol(model, clause.Value, synthetic, condition) ||
                        AccessesProtectedMemberOutsideThis(operation) ||
                        (Member.MethodKind == MethodKind.Constructor && !condition.IsPostcondition && OperationRules.UsesThis(operation));

        if (HasError)
            throw UnsupportedException.Create(UnsupportedCode.InvalidContractTag, $"The condition {condition.Text} of the {(condition.IsPostcondition ? PostconditionTagName : PreconditionTagName)} tag of {Member.ToDisplayString()} is not valid.", condition.Attribute.GetLocation());
    }

    // A variable declared in a postcondition must be called @result or @old if its name is result or old.
    private static bool DeclaresKeywordVariable(ExpressionSyntax expression)
        => expression.DescendantNodesAndSelf().Any(p => GetDeclaredIdentifier(p).Text is ResultKeyword or OldKeyword);

    private static IEnumerable<PrefixUnaryExpressionSyntax> GetOldOperators(SyntaxNode node)
        => node.DescendantNodesAndSelf().OfType<PrefixUnaryExpressionSyntax>().Where(p => p.IsKind(OldExpressionKind));

    // The return value, replaced by its variable, and the value of another old operator don't exist on entry.
    private static bool HasInvalidOldOperand(ExpressionSyntax expression)
        => GetOldOperators(expression).Any(old => old.Operand.DescendantNodesAndSelf().Any(p => p.IsKind(OldExpressionKind) || (p is IdentifierNameSyntax Name && Name.Identifier.Text == ReturnValueVariableName)));

    // The operand of old cannot use an out parameter, which is not assigned on entry, or a variable declared in the condition outside the operand. The parameters
    // of the synthetic method have no modifier: the modifier is read on the parameter of the member at the same position.
    private static bool UsesVariableMissingOnEntry(SemanticModel model, ExpressionSyntax expression, ContractCondition condition)
        => GetOldOperators(expression).Any(old => old.Operand.DescendantNodesAndSelf().Any(p => IsMissingOnEntry(model.GetSymbolInfo(p).Symbol, expression, old.Operand, condition.Member)));

    private static bool IsMissingOnEntry(ISymbol? symbol, ExpressionSyntax expression, ExpressionSyntax operand, IMethodSymbol member)
        => (symbol is IParameterSymbol { ContainingSymbol: IMethodSymbol { Name: SyntheticMethodName } } Parameter && Parameter.Ordinal >= 0 && Parameter.Ordinal < member.Parameters.Length && member.Parameters[Parameter.Ordinal].RefKind == RefKind.Out) ||
           (symbol is ILocalSymbol or IParameterSymbol or IRangeVariableSymbol &&
            symbol.DeclaringSyntaxReferences.Any(p => p.SyntaxTree == expression.SyntaxTree && expression.Span.Contains(p.Span) && !operand.Span.Contains(p.Span)));

    private static SyntaxToken GetDeclaredIdentifier(SyntaxNode node)
        => node switch
        {
            ParameterSyntax Parameter => Parameter.Identifier,
            SingleVariableDesignationSyntax Designation => Designation.Identifier,
            FromClauseSyntax From => From.Identifier,
            LetClauseSyntax Let => Let.Identifier,
            JoinClauseSyntax Join => Join.Identifier,
            JoinIntoClauseSyntax JoinInto => JoinInto.Identifier,
            QueryContinuationSyntax Continuation => Continuation.Identifier,
            _ => default,
        };

    private static bool HasSideEffect(SyntaxNode node)
        => node switch
        {
            AssignmentExpressionSyntax => true,
            PrefixUnaryExpressionSyntax Prefix => Prefix.IsKind(SyntaxKind.PreIncrementExpression) || Prefix.IsKind(SyntaxKind.PreDecrementExpression),
            PostfixUnaryExpressionSyntax Postfix => Postfix.IsKind(SyntaxKind.PostIncrementExpression) || Postfix.IsKind(SyntaxKind.PostDecrementExpression),
            AwaitExpressionSyntax or ThrowExpressionSyntax or StackAllocArrayCreationExpressionSyntax or ImplicitStackAllocArrayCreationExpressionSyntax => true,
            ArgumentSyntax Argument => Argument.RefKindKeyword.IsKind(SyntaxKind.OutKeyword) || Argument.RefKindKeyword.IsKind(SyntaxKind.RefKeyword),
            _ => false,
        };

    // A precondition doesn't reference an out parameter of the member, and every member and type it references is at least as accessible as the member.
    private static bool ReferencesInaccessibleOrOutSymbol(SemanticModel model, ExpressionSyntax expression, IMethodSymbol synthetic, ContractCondition condition)
    {
        foreach (SyntaxNode Node in expression.DescendantNodesAndSelf())
        {
            ISymbol? Symbol = model.GetSymbolInfo(Node).Symbol;

            if (!condition.IsPostcondition && Symbol is IParameterSymbol Parameter && Parameter.ContainingSymbol.Equals(synthetic, SymbolEqualityComparer.Default) &&
                Parameter.Ordinal < condition.Member.Parameters.Length && condition.Member.Parameters[Parameter.Ordinal].RefKind == RefKind.Out)
            {
                return true;
            }

            if (Symbol is not null && !IsAccessibleToClients(Symbol, condition.Member))
                return true;
        }

        return false;
    }

    private static bool IsAccessibleToClients(ISymbol symbol, IMethodSymbol member)
        => symbol switch
        {
            ITypeSymbol Type => IsTypeAccessibleToClients(Type, member),
            IMethodSymbol { MethodKind: MethodKind.AnonymousFunction or MethodKind.LocalFunction } => true,
            IMethodSymbol Method => IsMemberAccessibleToClients(Method.ReducedFrom ?? Method, member) && Method.TypeArguments.All(p => IsTypeAccessibleToClients(p, member)),
            IFieldSymbol or IPropertySymbol or IEventSymbol => IsMemberAccessibleToClients(symbol, member),
            _ => true,
        };

    private static bool IsMemberAccessibleToClients(ISymbol symbol, IMethodSymbol member)
        => symbol.ContainingType is { IsAnonymousType: true } || IsAtLeastAsAccessible(GetEffectiveAccessibility(symbol), GetEffectiveAccessibility(GetAccessibilitySymbol(member)));

    private static bool IsTypeAccessibleToClients(ITypeSymbol type, IMethodSymbol member)
        => type switch
        {
            IArrayTypeSymbol Array => IsTypeAccessibleToClients(Array.ElementType, member),
            INamedTypeSymbol { IsAnonymousType: true } => true,
            INamedTypeSymbol Named => IsAtLeastAsAccessible(GetEffectiveAccessibility(Named), GetEffectiveAccessibility(GetAccessibilitySymbol(member))) && Named.TypeArguments.All(p => IsTypeAccessibleToClients(p, member)),
            _ => true,
        };

    // The accessibility of an accessor is that of its own modifier, or else that of its property.
    private static ISymbol GetAccessibilitySymbol(IMethodSymbol member)
        => member.AssociatedSymbol is IPropertySymbol Property && member.DeclaredAccessibility == Accessibility.NotApplicable ? Property : member;

    private static Accessibility GetEffectiveAccessibility(ISymbol symbol)
    {
        Accessibility Result = symbol.DeclaredAccessibility;

        for (INamedTypeSymbol? Container = symbol.ContainingType; Container is not null; Container = Container.ContainingType)
            Result = RestrictAccessibility(Result, Container.DeclaredAccessibility);

        return Result;
    }

    private static bool IsAtLeastAsAccessible(Accessibility first, Accessibility second)
        => first == second ||
           first == Accessibility.Public ||
           second == Accessibility.Private ||
           (first == Accessibility.ProtectedOrInternal && second != Accessibility.Public) ||
           (second == Accessibility.ProtectedAndInternal && first != Accessibility.Private);

    // Only protected and internal are not comparable, and a member that is both is visible to the derived types of the same assembly.
    private static Accessibility RestrictAccessibility(Accessibility first, Accessibility second)
        => IsAtLeastAsAccessible(first, second) ? second :
           IsAtLeastAsAccessible(second, first) ? first :
           Accessibility.ProtectedAndInternal;

    private static bool AccessesProtectedMemberOutsideThis(IOperation operation)
    {
        foreach (IOperation Item in operation.DescendantsAndSelf())
        {
            (ISymbol? Member, IOperation? Instance) = Item switch
            {
                IMemberReferenceOperation Reference => (Reference.Member, Reference.Instance),
                IInvocationOperation Invocation => (Invocation.TargetMethod, Invocation.Instance),
                _ => (null, null),
            };

            if (Member is { IsStatic: false, DeclaredAccessibility: Accessibility.Protected or Accessibility.ProtectedOrInternal or Accessibility.ProtectedAndInternal } &&
                Instance is not IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.ContainingTypeInstance })
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Gets the type of the compilation of a symbol from the compilation where a condition is bound: the type with the same documentation comment ID in the
    /// compilation whose tree the copy replaces.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The type of the original compilation, or the type itself.</returns>
    private INamedTypeSymbol ToOriginalType(INamedTypeSymbol type)
        => ConditionCompilationTable.TryGetValue(type.ContainingAssembly, out Compilation? Original) &&
           DocumentationCommentId.GetFirstSymbolForDeclarationId(Identifiers.GetTypeId(type.OriginalDefinition), Original) is INamedTypeSymbol OriginalType
            ? OriginalType
            : type;

    /// <summary>
    /// Gets the method of the compilation of a symbol from the compilation where a condition is bound: the method with the same documentation comment ID in the
    /// compilation whose tree the copy replaces.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns>The method of the original compilation, or the method itself.</returns>
    private IMethodSymbol ToOriginalMethod(IMethodSymbol method)
        => ConditionCompilationTable.TryGetValue(method.ContainingAssembly, out Compilation? Original) &&
           method.OriginalDefinition.GetDocumentationCommentId() is string Id &&
           DocumentationCommentId.GetFirstSymbolForDeclarationId(Id, Original) is IMethodSymbol OriginalMethod
            ? OriginalMethod
            : method;
}
