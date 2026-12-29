namespace CSharpV.Cawd.Translation.Analysis;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Reads the <c>&lt;invariant&gt;</c> tags of classes and structures, and binds their conditions (see the Invariants section of the specification).
/// </summary>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="conditions">The conditions of contracts.</param>
internal sealed class InvariantConditions(SourceCompilations sources, MethodAnalysis analysis, ContractConditions conditions)
{
    private const string InvariantTagName = "invariant";

    private readonly Dictionary<INamedTypeSymbol, List<BoundInvariant>> OwnInvariantTable = new(SymbolEqualityComparer.Default);

    // Whether each member is in the guarded state of its class.
    private readonly Dictionary<ISymbol, bool> GuardedTable = new(SymbolEqualityComparer.Default);

    // The getters and the pure methods whose expression is being examined, which can call each other.
    private readonly HashSet<IMethodSymbol> GuardedFunctionInProgressSet = new(SymbolEqualityComparer.Default);

    /// <summary>
    /// Gets the immutable invariants of a type: those of its base classes, from the most distant one, then its own, in the order of the source.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The invariants.</returns>
    /// <exception cref="UnsupportedException">A tag is not supported.</exception>
    public List<BoundInvariant> GetInvariants(INamedTypeSymbol type)
    {
        List<BoundInvariant> InvariantList = type.TypeKind == TypeKind.Class && type.BaseType is INamedTypeSymbol BaseType ? GetInvariants(BaseType) : [];

        InvariantList.AddRange(GetOwnInvariants(type.OriginalDefinition).Where(p => !p.IsMutable));
        return InvariantList;
    }

    /// <summary>
    /// Gets whether a type has immutable invariants, its own or those of its base classes.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type has invariants; otherwise, <see langword="false"/>.</returns>
    public bool HasInvariants(ITypeSymbol type)
        => type is INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Struct } Named && GetInvariants(Named).Count > 0;

    /// <summary>
    /// Gets the invariants that a type declares, immutable or mutable, without those of its base classes.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <exception cref="UnsupportedException">A tag is not supported.</exception>
    public List<BoundInvariant> GetOwnInvariants(INamedTypeSymbol type)
    {
        INamedTypeSymbol Type = sources.ToOriginalType(type).OriginalDefinition;

        if (OwnInvariantTable.TryGetValue(Type, out List<BoundInvariant>? Cached))
            return Cached;

        // A cycle through a base class cannot happen, but the entry protects the binding of a condition that names the type.
        OwnInvariantTable[Type] = [];

        List<BoundInvariant> InvariantList = [];

        foreach (TypeDeclarationSyntax Part in Type.DeclaringSyntaxReferences.Select(p => p.GetSyntax()).OfType<TypeDeclarationSyntax>())
        {
            List<(XmlTextAttributeSyntax Attribute, string Text, ImmutableArray<int> PositionList)> TagList = GetInvariantTags(Type, Part);

            if (TagList.Count > 0)
                InvariantList.AddRange(BindInvariants(Type, Part, TagList));
        }

        OwnInvariantTable[Type] = InvariantList;
        return InvariantList;
    }

    /// <summary>
    /// Gets the invariants over mutable state that a class declares (see the Invariants Over Mutable State section of the specification).
    /// </summary>
    /// <param name="type">The class.</param>
    /// <returns>The invariants, in the order of the source.</returns>
    /// <exception cref="UnsupportedException">A tag is not supported.</exception>
    public List<BoundInvariant> GetOwnMutableInvariants(INamedTypeSymbol type)
        => type.TypeKind == TypeKind.Class ? [.. GetOwnInvariants(type.OriginalDefinition).Where(p => p.IsMutable)] : [];

    /// <summary>
    /// Gets whether a class declares invariants over mutable state.
    /// </summary>
    /// <param name="type">The class.</param>
    /// <returns><see langword="true"/> if the class declares such invariants; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="UnsupportedException">A tag is not supported.</exception>
    public bool HasMutableInvariants(INamedTypeSymbol type)
        => GetOwnMutableInvariants(type).Count > 0;

    /// <summary>
    /// Gets the classes that declare invariants over mutable state, among a class and its base classes.
    /// </summary>
    /// <param name="type">The class.</param>
    /// <returns>The classes, from the most distant base class.</returns>
    /// <exception cref="UnsupportedException">A tag is not supported.</exception>
    public List<INamedTypeSymbol> GetMutableInvariantTypes(INamedTypeSymbol type)
    {
        List<INamedTypeSymbol> TypeList = [];

        for (INamedTypeSymbol? Current = type; Current is not null; Current = Current.BaseType)
            if (HasMutableInvariants(Current))
                TypeList.Insert(0, Current);

        return TypeList;
    }

    /// <summary>
    /// Gets whether a member is in the guarded state of a class that declares invariants over mutable state, so that its assignments are checked.
    /// </summary>
    /// <param name="member">The member, a symbol of its source.</param>
    /// <returns><see langword="true"/> if the assignments of the member are checked; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="UnsupportedException">A tag is not supported.</exception>
    public bool IsGuardedMember(ISymbol member)
        => member.ContainingType is INamedTypeSymbol Type && HasMutableInvariants(Type) && IsGuardedState(member);

    private static List<(XmlTextAttributeSyntax Attribute, string Text, ImmutableArray<int> PositionList)> GetInvariantTags(INamedTypeSymbol type, TypeDeclarationSyntax part)
    {
        List<(XmlTextAttributeSyntax Attribute, string Text, ImmutableArray<int> PositionList)> TagList = [];

        foreach (XmlNodeSyntax Node in part.GetLeadingTrivia().Select(p => p.GetStructure()).OfType<DocumentationCommentTriviaSyntax>().SelectMany(p => p.Content))
        {
            if (!TryGetInvariantTag(Node, out XmlNameSyntax? Name, out SyntaxList<XmlAttributeSyntax> Attributes))
                continue;

            XmlTextAttributeSyntax Condition = GetInvariantAttribute(type, Name, Attributes);

            ContractConditions.ReadAttributeText(Condition, out string Text, out ImmutableArray<int> PositionList);
            TagList.Add((Condition, Text, PositionList));
        }

        return TagList;
    }

    private static bool TryGetInvariantTag(XmlNodeSyntax node, [NotNullWhen(true)] out XmlNameSyntax? name, out SyntaxList<XmlAttributeSyntax> attributes)
    {
        (name, attributes) = node switch
        {
            XmlElementSyntax Element => (Element.StartTag.Name, Element.StartTag.Attributes),
            XmlEmptyElementSyntax Empty => (Empty.Name, Empty.Attributes),
            _ => (null, default),
        };

        return name is { Prefix: null } && name.LocalName.ValueText == InvariantTagName;
    }

    // The condition attribute of an invariant tag, which is its only attribute.
    private static XmlTextAttributeSyntax GetInvariantAttribute(INamedTypeSymbol type, XmlNameSyntax name, SyntaxList<XmlAttributeSyntax> attributes)
    {
        if (!(type.TypeKind == TypeKind.Struct || (type.TypeKind == TypeKind.Class && !type.IsStatic)))
            throw UnsupportedException.Create(UnsupportedCode.InvalidContractTag, $"The invariant tag of {type.ToDisplayString()} is not supported: only classes that are not static and structures have invariants.", name.GetLocation());

        if (attributes.FirstOrDefault(p => p.Name.Prefix is not null || p.Name.LocalName.ValueText != ContractConditions.ConditionAttributeName) is XmlAttributeSyntax Other)
            throw UnsupportedException.Create(UnsupportedCode.InvalidContractTag, $"The invariant tag of {type.ToDisplayString()} has the attribute {Other.Name}, which is not valid.", Other.GetLocation());

        XmlTextAttributeSyntax? Condition = attributes.OfType<XmlTextAttributeSyntax>().FirstOrDefault();

        return Condition ?? throw UnsupportedException.Create(UnsupportedCode.InvalidContractTag, $"The invariant tag of {type.ToDisplayString()} is malformed: it has no condition attribute.", name.GetLocation());
    }

    private List<BoundInvariant> BindInvariants(INamedTypeSymbol type, TypeDeclarationSyntax part, List<(XmlTextAttributeSyntax Attribute, string Text, ImmutableArray<int> PositionList)> tagList)
    {
        StringBuilder Builder = new();
        List<int> OffsetList = [];

        _ = Builder.Append("\nvoid ").Append(ContractConditions.SyntheticMethodName).Append("()\n{\n");

        foreach ((XmlTextAttributeSyntax _, string Text, ImmutableArray<int> _) in tagList)
        {
            _ = Builder.Append("{ bool ").Append(ContractConditions.ConditionVariableName).Append(" = ");
            OffsetList.Add(Builder.Length);
            _ = Builder.Append(Text).Append("\n; }\n");
        }

        _ = Builder.Append("}\n");

        SyntaxTree Tree = part.SyntaxTree;
        SyntaxAnnotation Annotation = new();
        MemberDeclarationSyntax Synthetic = (SyntaxFactory.ParseMemberDeclaration(Builder.ToString()) ?? throw new InvalidOperationException("The synthetic method doesn't parse.")).WithAdditionalAnnotations(Annotation);
        SyntaxTree NewTree = Tree.WithRootAndOptions(Tree.GetRoot().ReplaceNode(part, part.AddMembers(Synthetic)), Tree.Options);
        Compilation Original = sources.GetCompilation(Tree);
        Compilation Copy = Original.ReplaceSyntaxTree(Tree, NewTree);
        SemanticModel Model = Copy.GetSemanticModel(NewTree);
        MethodDeclarationSyntax Bound = NewTree.GetRoot().GetAnnotatedNodes(Annotation).OfType<MethodDeclarationSyntax>().First();
        List<EqualsValueClauseSyntax> ClauseList = [.. Bound.DescendantNodes().OfType<VariableDeclaratorSyntax>().Where(p => p.Identifier.ValueText == ContractConditions.ConditionVariableName).Select(p => p.Initializer).OfType<EqualsValueClauseSyntax>()];
        SpanMap Map = new() { SourceTree = Tree };
        List<BoundInvariant> InvariantList = [];

        sources.AddCopy(Model, Original);

        for (int i = 0; i < tagList.Count; i++)
            Map.Add(Bound.FullSpan.Start + OffsetList[i], tagList[i].PositionList);

        Counterpart.RegisterSpanMap(NewTree, Map);

        for (int i = 0; i < tagList.Count; i++)
        {
            EqualsValueClauseSyntax Clause = ClauseList[i];
            IOperation Operation = Model.GetOperation(Clause) is IVariableInitializerOperation Initializer ? Initializer.Value : throw new InvalidOperationException("The condition has no operation.");
            BoundInvariant Invariant = new(type, tagList[i].Attribute, tagList[i].Text, Operation, IsMutable: false);

            CheckInvariantValidity(Model, Invariant, Clause, out bool IsMutable);
            InvariantList.Add(Invariant with { IsMutable = IsMutable });
        }

        return InvariantList;
    }

    private void CheckInvariantValidity(SemanticModel model, BoundInvariant invariant, EqualsValueClauseSyntax clause, out bool isMutable)
    {
        Location AttributeLocation = invariant.Attribute.GetLocation();

        if (HasError(model, clause))
            throw UnsupportedException.Create(UnsupportedCode.InvalidContractTag, $"The condition {invariant.Text} of the invariant tag of {invariant.Type.ToDisplayString()} is not valid.", AttributeLocation);

        if (analysis.FindHoistedPart(invariant.Operation, isEffectChecked: false) is IOperation HoistedPart)
            throw UnsupportedException.Create(UnsupportedCode.ConditionNeedsHoisting, $"The condition {invariant.Text} of the invariant tag of {invariant.Type.ToDisplayString()} {analysis.GetHoistedConditionText(HoistedPart)}.", AttributeLocation);

        isMutable = analysis.FindStatefulPart(invariant.Operation, member: null) is not null;

        if (isMutable && FindUnguardedPart(invariant.Operation, invariant.Type) is IOperation Part)
            throw CreateUnguardedPartException(invariant, Part);
    }

    private static bool HasError(SemanticModel model, EqualsValueClauseSyntax clause)
    {
        SyntaxNode Statement = (SyntaxNode?)clause.FirstAncestorOrSelf<BlockSyntax>() ?? clause;

        return model.GetDiagnostics(Statement.Span).Any(p => p.Severity == DiagnosticSeverity.Error && !p.IsWarningAsError) ||
               clause.Value.DescendantNodesAndSelf().Any(p => ContractConditions.HasSideEffect(p) || p is BaseExpressionSyntax);
    }

    private static UnsupportedException CreateUnguardedPartException(BoundInvariant invariant, IOperation part)
        => IsReadThroughThisOrStatic(part)
            ? UnsupportedException.Create(UnsupportedCode.InvalidContractTag, $"The condition {invariant.Text} of the invariant tag of {invariant.Type.ToDisplayString()} reads {part.Syntax}, which can change after construction.", invariant.Attribute.GetLocation())
            : UnsupportedException.Create(UnsupportedCode.InvariantReadsMutableState, $"The condition {invariant.Text} of the invariant tag of {invariant.Type.ToDisplayString()} reads mutable state through {part.Syntax}.", invariant.Attribute.GetLocation());

    // The first part of a condition that reads mutable state other than the guarded state of the class that declares the tag.
    private IOperation? FindUnguardedPart(IOperation operation, INamedTypeSymbol type)
        => analysis.FindStatefulPart(operation, member: null, p => IsGuardedRead(p, type));

    // A read, through this, of a member of the guarded state of the class, or a call of a getter or of a pure method that only reads such state. The condition is
    // bound in a copy of the compilation, whose symbols are replaced with those of the source.
    private bool IsGuardedRead(IOperation part, INamedTypeSymbol type)
    {
        ISymbol? Member = part switch
        {
            IFieldReferenceOperation { Instance: IInstanceReferenceOperation } Field => Field.Field,
            IPropertyReferenceOperation { Instance: IInstanceReferenceOperation, Property.IsIndexer: false } Property => Property.Property,
            IInvocationOperation { Instance: IInstanceReferenceOperation } Invocation => Invocation.TargetMethod,
            _ => null,
        };

        bool IsOwnMember = Member is not null && SymbolEqualityComparer.Default.Equals(sources.ToOriginalType(Member.ContainingType).OriginalDefinition, type.OriginalDefinition);

        return IsOwnMember && Member switch
        {
            null => false,
            IPropertySymbol { GetMethod: IMethodSymbol Getter } Property when IsGuardedState(Property) => HasGuardedContract(sources.ToOriginalMethod(Getter), type),
            IPropertySymbol { GetMethod: IMethodSymbol Getter } => IsGuardedFunction(sources.ToOriginalMethod(Getter), type),
            IMethodSymbol Method => IsGuardedFunction(sources.ToOriginalMethod(Method), type),
            _ => IsGuardedState(Member),
        };
    }

    private bool IsGuardedState(ISymbol member)
    {
        ISymbol Member = member.OriginalDefinition;

        if (!GuardedTable.TryGetValue(Member, out bool IsGuarded))
        {
            IsGuarded = GuardedState.IsGuarded(Member);
            GuardedTable[Member] = IsGuarded;
        }

        return IsGuarded;
    }

    // A getter or a pure method that cannot be overridden and implements no interface member, whose expression and contracts read only the guarded state.
    private bool IsGuardedFunction(IMethodSymbol method, INamedTypeSymbol type)
    {
        bool IsFunction = method.MethodKind == MethodKind.PropertyGet ? analysis.IsPureGetter(method) : analysis.IsPureMethod(method);

        if (!IsFunction || method.IsVirtual || method.IsAbstract || method.IsOverride || GuardedState.ImplementsInterface(method.ContainingType, method) || analysis.GetPureGetterExpression(method) is not IOperation Expression)
            return false;

        if (!GuardedFunctionInProgressSet.Add(method))
            return true;

        try
        {
            return analysis.FindStatefulFunctionPart(method, Expression, p => IsGuardedRead(p, type)) is null && HasGuardedContract(method, type);
        }
        finally
        {
            _ = GuardedFunctionInProgressSet.Remove(method);
        }
    }

    private bool HasGuardedContract(IMethodSymbol method, INamedTypeSymbol type)
        => conditions.GetBoundConditions(method).All(p => analysis.FindStatefulPart(p.Operation, p.Synthetic, q => IsGuardedRead(q, type)) is null);

    // A member used through this, explicitly or implicitly, or a static member, which the analyzer reports.
    private static bool IsReadThroughThisOrStatic(IOperation part)
        => part is IMemberReferenceOperation { Instance: null or IInstanceReferenceOperation };
}
