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
/// Reads, binds and translates the <c>&lt;invariant&gt;</c> tags of classes and structures, with the subset types and the conversion function that carry them
/// (see the Invariants section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    private const string InvariantTagName = "invariant";
    private const string InvariantValueName = "x";

    private readonly Dictionary<INamedTypeSymbol, List<BoundInvariant>> OwnInvariantTable = new(SymbolEqualityComparer.Default);

    /// <summary>
    /// Gets the invariants of a type: those of its base classes, from the most distant one, then its own, in the order of the source.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The invariants.</returns>
    /// <exception cref="UnsupportedException">A tag is not supported.</exception>
    private List<BoundInvariant> GetInvariants(INamedTypeSymbol type)
    {
        List<BoundInvariant> InvariantList = type.TypeKind == TypeKind.Class && type.BaseType is INamedTypeSymbol BaseType ? GetInvariants(BaseType) : [];

        InvariantList.AddRange(GetOwnInvariants(type.OriginalDefinition));
        return InvariantList;
    }

    /// <summary>
    /// Gets whether a type has invariants, its own or those of its base classes.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type has invariants; otherwise, <see langword="false"/>.</returns>
    private bool HasInvariants(ITypeSymbol type)
        => type is INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Struct } Named && GetInvariants(Named).Count > 0;

    private List<BoundInvariant> GetOwnInvariants(INamedTypeSymbol type)
    {
        INamedTypeSymbol Type = Sources.ToOriginalType(type).OriginalDefinition;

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
    /// Gets the <c>condition</c> attributes of the <c>&lt;invariant&gt;</c> tags of a part of a type.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="part">The part.</param>
    /// <returns>The attributes, with their unescaped text and the positions of its characters.</returns>
    /// <exception cref="UnsupportedException">A tag is on a type that doesn't support it, or is malformed.</exception>
    private static List<(XmlTextAttributeSyntax Attribute, string Text, ImmutableArray<int> PositionList)> GetInvariantTags(INamedTypeSymbol type, TypeDeclarationSyntax part)
    {
        List<(XmlTextAttributeSyntax Attribute, string Text, ImmutableArray<int> PositionList)> TagList = [];

        foreach (XmlNodeSyntax Node in part.GetLeadingTrivia().Select(p => p.GetStructure()).OfType<DocumentationCommentTriviaSyntax>().SelectMany(p => p.Content))
        {
            (XmlNameSyntax? Name, SyntaxList<XmlAttributeSyntax> Attributes) = Node switch
            {
                XmlElementSyntax Element => (Element.StartTag.Name, Element.StartTag.Attributes),
                XmlEmptyElementSyntax Empty => (Empty.Name, Empty.Attributes),
                _ => (null, default),
            };

            if (Name is null || Name.Prefix is not null || Name.LocalName.ValueText != InvariantTagName)
                continue;

            if (!(type.TypeKind == TypeKind.Struct || (type.TypeKind == TypeKind.Class && !type.IsStatic)))
                throw UnsupportedException.Create(UnsupportedCode.InvalidContractTag, $"The invariant tag of {type.ToDisplayString()} is not supported: only classes that are not static and structures have invariants.", Name.GetLocation());

            if (Attributes.FirstOrDefault(p => p.Name.Prefix is not null || p.Name.LocalName.ValueText != ContractConditions.ConditionAttributeName) is XmlAttributeSyntax Other)
                throw UnsupportedException.Create(UnsupportedCode.InvalidContractTag, $"The invariant tag of {type.ToDisplayString()} has the attribute {Other.Name}, which is not valid.", Other.GetLocation());

            if (Attributes.OfType<XmlTextAttributeSyntax>().FirstOrDefault() is not XmlTextAttributeSyntax Condition)
                throw UnsupportedException.Create(UnsupportedCode.InvalidContractTag, $"The invariant tag of {type.ToDisplayString()} is malformed: it has no condition attribute.", Name.GetLocation());

            ContractConditions.ReadAttributeText(Condition, out string Text, out ImmutableArray<int> PositionList);
            TagList.Add((Condition, Text, PositionList));
        }

        return TagList;
    }

    /// <summary>
    /// Binds the conditions of the invariant tags of a part of a type in a synthetic parameterless instance method added to the part, in a copy of its tree.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="part">The part.</param>
    /// <param name="tagList">The conditions.</param>
    /// <returns>The bound invariants.</returns>
    /// <exception cref="UnsupportedException">A condition is not valid, or reads mutable state.</exception>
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
        Compilation Original = Sources.GetCompilation(Tree);
        Compilation Copy = Original.ReplaceSyntaxTree(Tree, NewTree);
        SemanticModel Model = Copy.GetSemanticModel(NewTree);
        MethodDeclarationSyntax Bound = NewTree.GetRoot().GetAnnotatedNodes(Annotation).OfType<MethodDeclarationSyntax>().First();
        List<EqualsValueClauseSyntax> ClauseList = [.. Bound.DescendantNodes().OfType<VariableDeclaratorSyntax>().Where(p => p.Identifier.ValueText == ContractConditions.ConditionVariableName).Select(p => p.Initializer).OfType<EqualsValueClauseSyntax>()];
        SpanMap Map = new() { SourceTree = Tree };
        List<BoundInvariant> InvariantList = [];

        Sources.AddCopy(Model, Original);

        for (int i = 0; i < tagList.Count; i++)
            Map.Add(Bound.FullSpan.Start + OffsetList[i], tagList[i].PositionList);

        Counterpart.RegisterSpanMap(NewTree, Map);

        for (int i = 0; i < tagList.Count; i++)
        {
            EqualsValueClauseSyntax Clause = ClauseList[i];
            IOperation Operation = Model.GetOperation(Clause) is IVariableInitializerOperation Initializer ? Initializer.Value : throw new InvalidOperationException("The condition has no operation.");
            BoundInvariant Invariant = new(type, tagList[i].Attribute, tagList[i].Text, Operation);

            CheckInvariantValidity(Model, Invariant, Clause);
            InvariantList.Add(Invariant);
        }

        return InvariantList;
    }

    /// <summary>
    /// Checks that the condition of an invariant is valid, as specified in the Invariant Validity section of the C#V Analyzer Specification, and reads no
    /// mutable state.
    /// </summary>
    /// <param name="model">The semantic model of the copy.</param>
    /// <param name="invariant">The invariant.</param>
    /// <param name="clause">The initializer of the variable of the condition, in the synthetic method.</param>
    /// <exception cref="UnsupportedException">The condition is not valid, contains a call, a creation or a pattern variable, reads state that can change after
    /// construction through this or a static member, or reads mutable state through another value.</exception>
    private void CheckInvariantValidity(SemanticModel model, BoundInvariant invariant, EqualsValueClauseSyntax clause)
    {
        SyntaxNode Statement = (SyntaxNode?)clause.FirstAncestorOrSelf<BlockSyntax>() ?? clause;
        Location AttributeLocation = invariant.Attribute.GetLocation();
        bool HasError = model.GetDiagnostics(Statement.Span).Any(p => p.Severity == DiagnosticSeverity.Error) ||
                        clause.Value.DescendantNodesAndSelf().Any(p => ContractConditions.HasSideEffect(p) || p is BaseExpressionSyntax);

        if (HasError)
            throw UnsupportedException.Create(UnsupportedCode.InvalidContractTag, $"The condition {invariant.Text} of the invariant tag of {invariant.Type.ToDisplayString()} is not valid.", AttributeLocation);

        if (Analysis.FindHoistedPart(invariant.Operation, isEffectChecked: false) is IOperation HoistedPart)
            throw UnsupportedException.Create(UnsupportedCode.ConditionNeedsHoisting, $"The condition {invariant.Text} of the invariant tag of {invariant.Type.ToDisplayString()} {Analysis.GetHoistedConditionText(HoistedPart)}.", AttributeLocation);

        if (Analysis.FindStatefulPart(invariant.Operation, member: null) is not IOperation Part)
            return;

        if (IsReadThroughThisOrStatic(Part))
            throw UnsupportedException.Create(UnsupportedCode.InvalidContractTag, $"The condition {invariant.Text} of the invariant tag of {invariant.Type.ToDisplayString()} reads {Part.Syntax}, which can change after construction.", AttributeLocation);

        throw UnsupportedException.Create(UnsupportedCode.InvariantReadsMutableState, $"The condition {invariant.Text} of the invariant tag of {invariant.Type.ToDisplayString()} reads mutable state through {Part.Syntax}.", AttributeLocation);
    }

    // A member used through this, explicitly or implicitly, or a static member, which the analyzer reports.
    private static bool IsReadThroughThisOrStatic(IOperation part)
        => part is IMemberReferenceOperation { Instance: null or IInstanceReferenceOperation };

    /// <summary>
    /// Writes the invariant of a type: the conjunction of its invariants, or nothing if it has none.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The type.</param>
    /// <param name="thisReplacement">The translation of <c>this</c>, or <see langword="null"/> to translate it as in the members of the type.</param>
    private void WriteInvariant(DafnyWriter writer, INamedTypeSymbol type, string? thisReplacement)
    {
        List<BoundInvariant> InvariantList = GetInvariants(type);

        for (int i = 0; i < InvariantList.Count; i++)
        {
            BoundInvariant Invariant = InvariantList[i];
            Counterpart AttributeCounterpart = Invariant.AttributeCounterpart;

            if (i > 0)
                writer.WriteText(" && ", AttributeCounterpart);

            BodyContext? PreviousBody = State.CurrentBody;
            string? PreviousThis = ThisReplacement;

            State.CurrentBody = null;
            ThisReplacement = thisReplacement;

            try
            {
                _ = Recovery.Recover(() => WriteValue(writer, Invariant.Operation));
            }
            finally
            {
                State.CurrentBody = PreviousBody;
                ThisReplacement = PreviousThis;
            }
        }
    }

    /// <summary>
    /// Writes <c>ensures &lt;&lt;invariant&gt;&gt;</c> for a Dafny constructor of a class with invariants, where <c>x</c> is <c>this</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The class.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    private void WriteInvariantClause(DafnyWriter writer, INamedTypeSymbol type, Counterpart counterpart)
        => WriteInvariantClause(writer, EnsuresKeyword, type, counterpart);

    // <<keyword>> <<invariant>>, where x is this, or nothing if the type has no invariants.
    private void WriteInvariantClause(DafnyWriter writer, string keyword, INamedTypeSymbol type, Counterpart counterpart)
    {
        if (!HasInvariants(type))
            return;

        writer.Indent();
        writer.Write(keyword, counterpart);
        writer.WriteSpace();
        WriteInvariant(writer, type, thisReplacement: null);
        writer.WriteLine();
        writer.Unindent();
    }

    /// <summary>
    /// Writes <c>requires &lt;&lt;invariant&gt;&gt;</c> for an instance member, where <c>x</c> is <c>this</c>, if the member relies on the invariant of its
    /// instance.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="member">The code member, or a constructor for its body method.</param>
    private void WriteThisInvariantClause(DafnyWriter writer, IMethodSymbol member)
    {
        if (GetThisInvariantType(member) is INamedTypeSymbol Type)
            WriteInvariantClause(writer, RequiresKeyword, Type, GetInvariants(Type)[0].AttributeCounterpart);
    }

    /// <summary>
    /// Gets the type whose invariant an instance member requires of <c>this</c>: the class or the structure that declares its root method, so that the clause of
    /// an override is the clause of the member it overrides, or, for a local function that uses <c>this</c>, the type of its containing member.
    /// </summary>
    /// <param name="member">The code member.</param>
    /// <returns>The type, or <see langword="null"/> if the member requires no invariant.</returns>
    private INamedTypeSymbol? GetThisInvariantType(IMethodSymbol member)
    {
        if (member.IsStatic)
            return null;

        if (member.MethodKind == MethodKind.Constructor)
            return HasInvariants(member.ContainingType) ? member.ContainingType : null;

        if (member.MethodKind == MethodKind.LocalFunction)
            return !IsStaticLocalFunction(member) && DeclarationRules.GetContainingMember(member) is IMethodSymbol Containing ? GetThisInvariantType(Containing) : null;

        INamedTypeSymbol RootType = Names.GetRootMethod(member).ContainingType;

        // A function used by the invariant cannot require it: the subset type of the invariant would depend on itself.
        return HasInvariants(RootType) && !IsUsedByInvariant(member, RootType) ? RootType : null;
    }

    // Whether a getter or a pure method is called by the invariant of a type. The invariants are bound in a copy of the compilation, whose symbols are compared by
    // their documentation comment ID.
    private bool IsUsedByInvariant(IMethodSymbol member, INamedTypeSymbol type)
    {
        string? Id = member.OriginalDefinition.GetDocumentationCommentId();

        return Id is not null && GetInvariants(type).SelectMany(p => p.Operation.DescendantsAndSelf()).Any(p => p switch
        {
            IPropertyReferenceOperation Property => Property.Property.OriginalDefinition.GetMethod?.GetDocumentationCommentId() == Id,
            IInvocationOperation Invocation => Invocation.TargetMethod.OriginalDefinition.GetDocumentationCommentId() == Id,
            _ => false,
        });
    }

    /// <summary>
    /// Writes the subset types and the conversion function of a class or a structure with invariants, after its declaration.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The type.</param>
    /// <param name="nameCounterpart">The counterpart of the name of the type.</param>
    private void WriteInvariantDeclarations(DafnyWriter writer, INamedTypeSymbol type, Counterpart nameCounterpart)
    {
        if (!HasInvariants(type))
            return;

        Location TypeLocation = DeclarationRules.GetLocation(type);
        bool IsStructure = type.TypeKind == TypeKind.Struct;
        string BaseName = Names.GetTypeName(type, IsStructure ? IdentifierKind.Datatype : IdentifierKind.Trait, TypeLocation);
        string SubsetName = Names.GetTypeName(type, IdentifierKind.InvariantSubset, TypeLocation);
        string ConversionName = Names.GetTypeName(type, IdentifierKind.InvariantConversion, TypeLocation);

        writer.WriteLine();
        WriteSubsetType(writer, type, SubsetName, BaseName, isNullable: false, nameCounterpart);

        if (!IsStructure)
            WriteSubsetType(writer, type, Names.GetTypeName(type, IdentifierKind.NullableInvariantSubset, TypeLocation), $"{BaseName}?", isNullable: true, nameCounterpart);

        writer.WriteText("function {:axiom} ", nameCounterpart);
        writer.Write(ConversionName, nameCounterpart);
        WriteTypeParameters(writer, type, nameCounterpart);
        writer.WriteText($"({InvariantValueName}: ", nameCounterpart);
        writer.Write(BaseName, nameCounterpart);
        WriteOwnTypeArguments(writer, type, nameCounterpart);
        writer.WriteText("): ", nameCounterpart);
        writer.Write(SubsetName, nameCounterpart);
        WriteOwnTypeArguments(writer, type, nameCounterpart);
        writer.WriteLine();
        writer.Indent();
        writer.WriteText("ensures ", nameCounterpart);
        writer.Write(ConversionName, nameCounterpart);
        WriteOwnTypeArguments(writer, type, nameCounterpart);
        writer.WriteText($"({InvariantValueName}) == {InvariantValueName}", nameCounterpart);
        writer.WriteLine();
        writer.Unindent();
    }

    // type <<name>><<typeParameters>> = x: <<base>><<typeArguments>> | <<invariant>> witness *, with x != null ==> for the subset of values that can be null.
    private void WriteSubsetType(DafnyWriter writer, INamedTypeSymbol type, string name, string baseName, bool isNullable, Counterpart nameCounterpart)
    {
        writer.WriteText("type ", nameCounterpart);
        writer.Write(name, nameCounterpart);
        WriteTypeParameters(writer, type, nameCounterpart);
        writer.WriteText($" = {InvariantValueName}: ", nameCounterpart);
        writer.WriteText(baseName, nameCounterpart);
        WriteOwnTypeArguments(writer, type, nameCounterpart);
        writer.WriteText(" | ", nameCounterpart);

        if (isNullable)
            writer.WriteText($"{InvariantValueName} != null ==> ", nameCounterpart);

        WriteInvariant(writer, type, InvariantValueName);
        writer.WriteText(" witness *", nameCounterpart);
        writer.WriteLine();
    }

    // l_<<#name>><<typeArguments>>(<<value>>), the conversion of a value of the trait or the datatype of a type with invariants.
    private void WriteInvariantConversion(DafnyWriter writer, INamedTypeSymbol type, Counterpart counterpart, Action<DafnyWriter> writeValue)
    {
        Location TypeLocation = DeclarationRules.GetLocation(type);

        Dependencies.RequireType(type);
        writer.Write(Names.GetTypeName(type, IdentifierKind.InvariantConversion, TypeLocation), counterpart);
        WriteTypeArguments(writer, type, counterpart, TypeLocation);
        writer.Write("(", counterpart);
        writeValue(writer);
        writer.Write(")", counterpart);
    }
}
