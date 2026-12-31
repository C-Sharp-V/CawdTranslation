namespace CSharpV.Cawd.Translation.Analysis;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Reads the contract tags of the code members, and binds their conditions, as specified in the Condition Validity section of the C#V Analyzer Specification (see the Contracts section of the specification).
/// </summary>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="recovery">Records the tags and the conditions that are not valid.</param>
internal sealed class ContractConditions(SourceCompilations sources, ErrorRecovery recovery)
{
    /// <summary>
    /// The name of the synthetic method where conditions are bound.
    /// </summary>
    public const string SyntheticMethodName = "__cawd_conditions";

    /// <summary>
    /// The name of the variable of the synthetic method that has a condition as its initial value.
    /// </summary>
    public const string ConditionVariableName = "__cawd_condition";

    /// <summary>
    /// The keyword of C#V that stands for the return value in a postcondition.
    /// </summary>
    public const string ResultKeyword = "result";

    /// <summary>
    /// The name of the attribute of a contract tag that has its condition.
    /// </summary>
    public const string ConditionAttributeName = "condition";

    /// <summary>
    /// The name of the class of the synthetic methods where the conditions of the contract catalog are bound.
    /// </summary>
    public const string CatalogSyntheticTypeName = "__cawd_catalog";

    /// <summary>
    /// The name of the variable that stands for the return value in a synthetic method. It has the length of the <c>result</c> keyword that it replaces, so that the spans of the condition don't change: its second letter is the Cyrillic small letter ie.
    /// </summary>
    public const string ReturnValueVariableName = Unsupported.ReturnValueVariableName;

    private const string ConditionPlaceholder = "true";
    private const string PostconditionTagName = "postcondition";
    private const string PreconditionTagName = "precondition";
    private const string AccessorAttributeName = "accessor";
    private const string CrefAttributeName = "cref";
    private const string GetAccessorValue = "get";
    private const string SetAccessorValue = "set";
    private const string OldKeyword = "old";

    private const string PostconditionFeature = "csharpv-postcondition";
    private const string PostconditionFeatureValue = "true";

    // The kinds that the C#V compiler adds, which the stock Roslyn packages that the library is compiled against don't name.
    private const SyntaxKind ResultExpressionKind = (SyntaxKind)9500;
    private const SyntaxKind OldExpressionKind = (SyntaxKind)9502;

    private readonly Dictionary<IMethodSymbol, List<BoundCondition>> BoundConditionTable = new(SymbolEqualityComparer.Default);

    /// <summary>
    /// Gets the bound conditions of the contracts of a code member, in the order of the tags.
    /// </summary>
    /// <param name="member">The code member.</param>
    /// <returns>The bound conditions.</returns>
    /// <exception cref="UnsupportedException">A tag is malformed, or a condition is not valid.</exception>
    public List<BoundCondition> GetBoundConditions(IMethodSymbol member)
    {
        IMethodSymbol Member = DeclarationRules.ToExtensionMember(member.OriginalDefinition);

        if (BoundConditionTable.TryGetValue(Member, out List<BoundCondition>? Cached))
            return Cached;

        List<ContractCondition> ConditionList = GetContractConditions(Member);
        List<BoundCondition> BoundList = ConditionList.Count == 0 ? [] : BindConditions(Member, ConditionList);

        BoundConditionTable[Member] = BoundList;
        return BoundList;
    }

    /// <summary>
    /// Gets the bound preconditions of a code member, in the order of the tags.
    /// </summary>
    /// <param name="member">The code member.</param>
    /// <exception cref="UnsupportedException">A tag is malformed, or a condition is not valid.</exception>
    public List<BoundCondition> GetPreconditions(IMethodSymbol member)
        => [.. GetBoundConditions(member).Where(p => !p.Condition.IsPostcondition)];

    /// <summary>
    /// Gets the preconditions of the <see langword="set"/> or <see langword="init"/> accessor of a property, which a direct assignment bypasses, or none for a field.
    /// </summary>
    /// <param name="member">The member.</param>
    /// <exception cref="UnsupportedException">A tag is malformed, or a condition is not valid.</exception>
    /// <remarks>
    /// The preconditions of the set or init accessor of a property, or none for a field.
    /// </remarks>
    public List<BoundCondition> GetBypassedPreconditions(ISymbol member)
        => member is IPropertySymbol { SetMethod: IMethodSymbol Accessor } ? GetPreconditions(Accessor) : [];

    /// <summary>
    /// Gets whether a member of a <see langword="with"/> expression has an accessor with preconditions, which the expression bypasses.
    /// </summary>
    /// <param name="with">The expression.</param>
    /// <returns><see langword="true"/> if a precondition is bypassed; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="UnsupportedException">A tag is malformed, or a condition is not valid.</exception>
    /// <remarks>
    /// Whether a member of a with expression has an accessor with preconditions, which the with expression bypasses.
    /// </remarks>
    public bool HasBypassedPreconditions(IWithOperation with)
        => with.Initializer.Initializers.OfType<ISimpleAssignmentOperation>().Any(p => p.Target is IMemberReferenceOperation Target && GetBypassedPreconditions(sources.ToSourceSymbol(Target.Member.OriginalDefinition)).Count > 0);

    /// <summary>
    /// Gets whether a syntax node of a condition has a side effect.
    /// </summary>
    /// <param name="node">The syntax node.</param>
    /// <returns><see langword="true"/> if the node has a side effect; otherwise, <see langword="false"/>.</returns>
    public static bool HasSideEffect(SyntaxNode node)
        => node switch
        {
            AssignmentExpressionSyntax => true,
            PrefixUnaryExpressionSyntax Prefix => Prefix.IsKind(SyntaxKind.PreIncrementExpression) || Prefix.IsKind(SyntaxKind.PreDecrementExpression),
            PostfixUnaryExpressionSyntax Postfix => Postfix.IsKind(SyntaxKind.PostIncrementExpression) || Postfix.IsKind(SyntaxKind.PostDecrementExpression),
            AwaitExpressionSyntax or ThrowExpressionSyntax or StackAllocArrayCreationExpressionSyntax or ImplicitStackAllocArrayCreationExpressionSyntax => true,
            ArgumentSyntax Argument => Argument.RefKindKeyword.IsKind(SyntaxKind.OutKeyword) || Argument.RefKindKeyword.IsKind(SyntaxKind.RefKeyword),
            _ => false,
        };

    /// <summary>
    /// Reads the text of an attribute, whose entities are unescaped, and the position in the source of each of its characters.
    /// </summary>
    /// <param name="attribute">The attribute.</param>
    /// <param name="text">The text.</param>
    /// <param name="positionList">The positions, one for each character of the text.</param>
    /// <remarks>
    /// The text of an attribute is XML text, whose entities are unescaped: each character of the text has the position of its token in the source, or of its
    /// own character for a literal token.
    /// </remarks>
    public static void ReadAttributeText(XmlTextAttributeSyntax attribute, out string text, out ImmutableArray<int> positionList)
    {
        System.Text.StringBuilder Builder = new();
        ImmutableArray<int>.Builder PositionBuilder = ImmutableArray.CreateBuilder<int>();

        foreach (SyntaxToken Token in attribute.TextTokens)
        {
            string Value = Token.ValueText;
            bool IsLiteral = Value == Token.Text;

            for (int i = 0; i < Value.Length; i++)
                PositionBuilder.Add(IsLiteral ? Token.SpanStart + i : Token.SpanStart);

            _ = Builder.Append(Value);
        }

        text = Builder.ToString();
        positionList = PositionBuilder.ToImmutable();
    }

    private List<ContractCondition> GetContractConditions(IMethodSymbol member)
    {
        List<ContractCondition> ConditionList = [];
        IPropertySymbol? Property = member.AssociatedSymbol as IPropertySymbol;

        foreach (SyntaxNode Documented in GetDocumentedDeclarations(member))
        {
            foreach (XmlNodeSyntax Node in Documented.GetLeadingTrivia().Select(p => p.GetStructure()).OfType<DocumentationCommentTriviaSyntax>().SelectMany(p => p.Content))
            {
                (XmlNameSyntax Name, SyntaxList<XmlAttributeSyntax> Attributes) = Node switch
                {
                    XmlElementSyntax Element => (Element.StartTag.Name, Element.StartTag.Attributes),
                    XmlEmptyElementSyntax Empty => (Empty.Name, Empty.Attributes),
                    _ => (SyntaxFactory.XmlName(string.Empty), default),
                };

                bool IsPostcondition = Name.LocalName.ValueText == PostconditionTagName;

                if (Name.Prefix is not null || !(IsPostcondition || Name.LocalName.ValueText == PreconditionTagName))
                    continue;

                XmlTextAttributeSyntax? Attribute = null;

                // A malformed tag is reported, and the other tags are still read.
                _ = recovery.Recover(() => Attribute = GetConditionAttribute(member, Name, Attributes, IsPostcondition, Property));

                if (Attribute is XmlTextAttributeSyntax Condition)
                {
                    ReadAttributeText(Condition, out string Text, out ImmutableArray<int> PositionList);
                    ConditionList.Add(new ContractCondition(member, IsPostcondition, Condition, Text, PositionList));
                }
            }
        }

        return ConditionList;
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
        Compilation Original = sources.GetCompilation(Tree);
        Compilation Copy = sources.AddProof(Original.ReplaceSyntaxTree(Tree, NewTree), Original, Tree.Options, conditionList.Select(p => p.Text));
        SemanticModel Model = Copy.GetSemanticModel(NewTree);
        MethodDeclarationSyntax Bound = NewTree.GetRoot().GetAnnotatedNodes(Annotation).OfType<MethodDeclarationSyntax>().First();
        IMethodSymbol SyntheticSymbol = Model.GetDeclaredSymbol(Bound) ?? throw new InvalidOperationException("The synthetic method has no symbol.");
        List<EqualsValueClauseSyntax> ClauseList = [.. GetConditionClauses(Bound)];
        SpanMap Map = new() { SourceTree = Tree };
        List<BoundCondition> BoundList = [];

        sources.AddCopy(Model, Original);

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
            if (recovery.Recover(() => CheckConditionValidity(Model, Condition, Clause, Operation, SyntheticSymbol)))
                BoundList.Add(new BoundCondition(Condition, Operation, SyntheticSymbol, ReturnValue));
        }

        return BoundList;
    }

    // The declarations whose documentation comments hold the tags of a code member.
    private static IEnumerable<SyntaxNode> GetDocumentedDeclarations(IMethodSymbol member)
    {
        ISymbol Documented = member.MethodKind is MethodKind.PropertyGet or MethodKind.PropertySet && member.AssociatedSymbol is IPropertySymbol Property ? Property : member;

        return Documented.DeclaringSyntaxReferences.Select(p => p.GetSyntax())
                         .Where(p => p is BaseMethodDeclarationSyntax or BasePropertyDeclarationSyntax || (p is TypeDeclarationSyntax && member.MethodKind == MethodKind.Constructor));
    }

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

    private static void CheckConditionValidity(SemanticModel model, ContractCondition condition, EqualsValueClauseSyntax clause, IOperation operation, IMethodSymbol synthetic)
    {
        IMethodSymbol Member = condition.Member;
        SyntaxNode Statement = (SyntaxNode?)clause.FirstAncestorOrSelf<BlockSyntax>() ?? clause;
        bool HasError = ProofRules.HasError(model, Statement) ||
                        (condition.IsPostcondition && (DeclaresKeywordVariable(clause.Value) || HasInvalidOldOperand(clause.Value) || UsesVariableMissingOnEntry(model, clause.Value, condition))) ||
                        ProofRules.HasInvalidPart(model, clause.Value) ||
                        ReferencesInaccessibleOrOutSymbol(model, clause.Value, synthetic, condition) ||
                        AccessesProtectedMemberOutsideThis(operation) ||
                        (Member.MethodKind == MethodKind.Constructor && !condition.IsPostcondition && OperationRules.UsesThis(operation));

        if (HasError)
            throw UnsupportedException.Create(UnsupportedCode.InvalidContractTag, $"The condition {condition.Text} of the {(condition.IsPostcondition ? PostconditionTagName : PreconditionTagName)} tag of {Member.ToDisplayString()} is not valid.", condition.Attribute.GetLocation());
    }

    private static XmlTextAttributeSyntax? GetConditionAttribute(IMethodSymbol member, XmlNameSyntax name, SyntaxList<XmlAttributeSyntax> attributes, bool isPostcondition, IPropertySymbol? property)
    {
        string TagName = isPostcondition ? PostconditionTagName : PreconditionTagName;

        if (attributes.FirstOrDefault(p => !IsValidAttribute(p, isPostcondition)) is XmlAttributeSyntax Invalid)
            throw UnsupportedException.Create(UnsupportedCode.InvalidContractTag, $"The {TagName} tag of {member.ToDisplayString()} has the attribute {Invalid.Name}, which is not valid.", Invalid.GetLocation());

        if (FindCondition(attributes, isPostcondition) is not XmlTextAttributeSyntax TextCondition)
            throw UnsupportedException.Create(UnsupportedCode.InvalidContractTag, $"The {TagName} tag of {member.ToDisplayString()} is malformed: it has no condition{(isPostcondition ? string.Empty : " or no cref")} attribute.", name.GetLocation());

        bool IsTagOfMember = FindAttribute(attributes, AccessorAttributeName) is not XmlAttributeSyntax Accessor || IsTagOfAccessor(member, TagName, Accessor, property);

        return IsTagOfMember ? TextCondition : null;
    }

    // The condition attribute of a tag, or null if it is missing, or if a precondition has no cref attribute.
    private static XmlTextAttributeSyntax? FindCondition(SyntaxList<XmlAttributeSyntax> attributes, bool isPostcondition)
        => isPostcondition || FindAttribute(attributes, CrefAttributeName) is not null ? FindAttribute(attributes, ConditionAttributeName) as XmlTextAttributeSyntax : null;

    private static XmlAttributeSyntax? FindAttribute(SyntaxList<XmlAttributeSyntax> attributes, string name)
        => attributes.LastOrDefault(p => GetAttributeName(p) == name);

    // Whether a tag with an accessor attribute applies to a member, which is an accessor of the property.
    private static bool IsTagOfAccessor(IMethodSymbol member, string tagName, XmlAttributeSyntax accessor, IPropertySymbol? property)
    {
        string Value = accessor is XmlTextAttributeSyntax AccessorText ? string.Concat(AccessorText.TextTokens.Select(p => p.ValueText)) : string.Empty;

        if (!IsAccessorOf(property, Value))
            throw UnsupportedException.Create(UnsupportedCode.InvalidContractTag, $"The accessor attribute of the {tagName} tag of {member.ToDisplayString()} is not valid.", accessor.GetLocation());

        bool IsGetter = member.MethodKind == MethodKind.PropertyGet;

        return Value == GetAccessorValue == IsGetter;
    }

    private static string GetAttributeName(XmlAttributeSyntax attribute)
        => attribute.Name.Prefix is null ? attribute.Name.LocalName.ValueText : string.Empty;

    private static bool IsValidAttribute(XmlAttributeSyntax attribute, bool isPostcondition)
    {
        string AttributeName = GetAttributeName(attribute);

        return AttributeName is ConditionAttributeName or AccessorAttributeName || (AttributeName == CrefAttributeName && !isPostcondition);
    }

    private static bool IsAccessorOf(IPropertySymbol? property, string value)
        => value switch
        {
            GetAccessorValue => property?.GetMethod is not null,
            SetAccessorValue => property?.SetMethod is not null,
            _ => false,
        };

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

    // A postcondition is parsed as the C#V compiler parses it, where result and old are keywords, and a precondition as regular code.
    private static ExpressionSyntax ParseCondition(ContractCondition condition, ParseOptions options)
        => ParseConditionText(condition.Text, condition.IsPostcondition, options);

    /// <summary>
    /// Parses the text of a condition. In a postcondition, the <c>result</c> keyword is replaced by the variable of the return value.
    /// </summary>
    /// <param name="text">The text of the condition.</param>
    /// <param name="isPostcondition">Whether the condition is a postcondition.</param>
    /// <param name="options">The options of the syntax tree where the condition is bound.</param>
    /// <returns>The expression.</returns>
    public static ExpressionSyntax ParseConditionText(string text, bool isPostcondition, ParseOptions options)
        => isPostcondition
            ? ReplaceResultKeyword(SyntaxFactory.ParseExpression(text, options: GetPostconditionOptions(options)))
            : SyntaxFactory.ParseExpression(text, options: options);

    // A variable declared in a postcondition must be called @result or @old if its name is result or old.
    private static bool DeclaresKeywordVariable(ExpressionSyntax expression)
        => expression.DescendantNodesAndSelf().Any(p => GetDeclaredIdentifier(p).Text is ResultKeyword or OldKeyword);

    // The return value, replaced by its variable, and the value of another old operator don't exist on entry.
    private static bool HasInvalidOldOperand(ExpressionSyntax expression)
        => GetOldOperators(expression).Any(old => old.Operand.DescendantNodesAndSelf().Any(p => p.IsKind(OldExpressionKind) || (p is IdentifierNameSyntax Name && Name.Identifier.Text == ReturnValueVariableName)));

    // The operand of old cannot use an out parameter, which is not assigned on entry, or a variable declared in the condition outside the operand. The parameters
    // of the synthetic method have no modifier: the modifier is read on the parameter of the member at the same position.
    private static bool UsesVariableMissingOnEntry(SemanticModel model, ExpressionSyntax expression, ContractCondition condition)
        => GetOldOperators(expression).Any(old => old.Operand.DescendantNodesAndSelf().Any(p => IsMissingOnEntry(model.GetSymbolInfo(p).Symbol, expression, old.Operand, condition.Member)));

    // A precondition doesn't reference an out parameter of the member, and every member and type it references is at least as accessible as the member.
    private static bool ReferencesInaccessibleOrOutSymbol(SemanticModel model, ExpressionSyntax expression, IMethodSymbol synthetic, ContractCondition condition)
    {
        foreach (SyntaxNode Node in expression.DescendantNodesAndSelf())
        {
            ISymbol? Symbol = model.GetSymbolInfo(Node).Symbol;

            if (!condition.IsPostcondition && Symbol is IParameterSymbol Parameter && Parameter.ContainingSymbol.Equals(synthetic, SymbolEqualityComparer.Default) &&
                Parameter.Ordinal >= 0 && Parameter.Ordinal < condition.Member.Parameters.Length && condition.Member.Parameters[Parameter.Ordinal].RefKind == RefKind.Out)
            {
                return true;
            }

            if (Symbol is not null && !IsAccessibleToClients(Symbol, condition.Member))
                return true;
        }

        return false;
    }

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

    // The result keyword is replaced by the local variable of the return value, whose name has the same length, except where result is an identifier, as
    // specified in the Condition Validity section of the C#V Analyzer Specification.
    private static ExpressionSyntax ReplaceResultKeyword(ExpressionSyntax expression)
        => expression.ReplaceNodes(expression.DescendantNodesAndSelf().OfType<ExpressionSyntax>().Where(IsResultKeyword), (original, _) => SyntaxFactory.IdentifierName(ReturnValueVariableName).WithTriviaFrom(original));

    // With this feature, the C#V compiler parses an expression as the condition of a postcondition. The stock compiler ignores it.
    private static ParseOptions GetPostconditionOptions(ParseOptions options)
        => options.WithFeatures(options.Features.ToImmutableDictionary().SetItem(PostconditionFeature, PostconditionFeatureValue));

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

    private static IEnumerable<PrefixUnaryExpressionSyntax> GetOldOperators(SyntaxNode node)
        => node.DescendantNodesAndSelf().OfType<PrefixUnaryExpressionSyntax>().Where(p => p.IsKind(OldExpressionKind));

    private static bool IsMissingOnEntry(ISymbol? symbol, ExpressionSyntax expression, ExpressionSyntax operand, IMethodSymbol member)
        => (symbol is IParameterSymbol { ContainingSymbol: IMethodSymbol { Name: SyntheticMethodName } } Parameter && Parameter.Ordinal >= 0 && Parameter.Ordinal < member.Parameters.Length && member.Parameters[Parameter.Ordinal].RefKind == RefKind.Out) ||
           (symbol is ILocalSymbol or IParameterSymbol or IRangeVariableSymbol &&
            symbol.DeclaringSyntaxReferences.Any(p => p.SyntaxTree == expression.SyntaxTree && expression.Span.Contains(p.Span) && !operand.Span.Contains(p.Span)));

    private static bool IsAccessibleToClients(ISymbol symbol, IMethodSymbol member)
        => symbol switch
        {
            ITypeSymbol Type => IsTypeAccessibleToClients(Type, member),
            IMethodSymbol { MethodKind: MethodKind.AnonymousFunction or MethodKind.LocalFunction } => true,
            IMethodSymbol Method => IsMemberAccessibleToClients(Method.ReducedFrom ?? Method, member) && Method.TypeArguments.All(p => IsTypeAccessibleToClients(p, member)),
            IFieldSymbol or IPropertySymbol or IEventSymbol => IsMemberAccessibleToClients(symbol, member),
            _ => true,
        };

    // The C#V compiler parses the keyword as a node of its own, and the stock compiler as an identifier.
    private static bool IsResultKeyword(ExpressionSyntax expression)
        => expression.IsKind(ResultExpressionKind) || (expression is IdentifierNameSyntax Name && IsResultIdentifier(Name));

    private static bool IsTypeAccessibleToClients(ITypeSymbol type, IMethodSymbol member)
        => type switch
        {
            IArrayTypeSymbol Array => IsTypeAccessibleToClients(Array.ElementType, member),
            INamedTypeSymbol { IsAnonymousType: true } => true,
            INamedTypeSymbol Named => IsAtLeastAsAccessible(GetEffectiveAccessibility(Named), GetEffectiveAccessibility(GetAccessibilitySymbol(member))) && Named.TypeArguments.All(p => IsTypeAccessibleToClients(p, member)),
            _ => true,
        };

    private static bool IsMemberAccessibleToClients(ISymbol symbol, IMethodSymbol member)
        => symbol.ContainingType is { IsAnonymousType: true } || IsAtLeastAsAccessible(GetEffectiveAccessibility(symbol), GetEffectiveAccessibility(GetAccessibilitySymbol(member)));

    private static bool IsResultIdentifier(IdentifierNameSyntax name)
        => name.Identifier.Text == ResultKeyword && !IsMemberName(name) && !SyntaxFacts.IsInTypeOnlyContext(name) && GetMemberAccessRoot(name).Parent is not ExpressionColonSyntax;

    private static Accessibility GetEffectiveAccessibility(ISymbol symbol)
    {
        Accessibility Result = symbol.DeclaredAccessibility;

        for (INamedTypeSymbol? Container = symbol.ContainingType; Container is not null; Container = Container.ContainingType)
            Result = RestrictAccessibility(Result, Container.DeclaredAccessibility);

        return Result;
    }

    // The accessibility of an accessor is that of its own modifier, or else that of its property.
    private static ISymbol GetAccessibilitySymbol(IMethodSymbol member)
        => member.AssociatedSymbol is IPropertySymbol Property && member.DeclaredAccessibility == Accessibility.NotApplicable ? Property : member;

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

    // Only protected and internal are not comparable, and a member that is both is visible to the derived types of the same assembly.
    private static Accessibility RestrictAccessibility(Accessibility first, Accessibility second)
        => IsAtLeastAsAccessible(first, second) ? second :
           IsAtLeastAsAccessible(second, first) ? first :
           Accessibility.ProtectedAndInternal;

    private static bool IsAtLeastAsAccessible(Accessibility first, Accessibility second)
        => first == second ||
           first == Accessibility.Public ||
           second == Accessibility.Private ||
           (first == Accessibility.ProtectedOrInternal && second != Accessibility.Public) ||
           (second == Accessibility.ProtectedAndInternal && first != Accessibility.Private);
}
