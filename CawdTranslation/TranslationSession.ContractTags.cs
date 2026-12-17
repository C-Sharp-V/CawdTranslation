namespace CSharpV.Cawd.Translation;

using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <content>
/// Reads the <c>&lt;precondition&gt;</c> and <c>&lt;postcondition&gt;</c> tags that apply to a code member from the syntax of documentation comments, as specified
/// in the C#V Analyzer Specification (see the Contracts section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    private const string PreconditionTagName = "precondition";
    private const string PostconditionTagName = "postcondition";
    private const string ConditionAttributeName = "condition";
    private const string CrefAttributeName = "cref";
    private const string AccessorAttributeName = "accessor";
    private const string GetAccessorValue = "get";
    private const string SetAccessorValue = "set";

    /// <summary>
    /// Gets the conditions of the contract tags that apply to a code member, in the order of the tags: the tags of a method or a constructor are in its
    /// documentation comment, those of a primary constructor in that of its type, and those of an accessor in that of its property, selected by their
    /// <c>accessor</c> attribute.
    /// </summary>
    /// <param name="member">The code member.</param>
    /// <returns>The conditions.</returns>
    /// <exception cref="UnsupportedException">A tag is malformed, or has an <c>accessor</c> attribute that is not valid.</exception>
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
                _ = Recovery.Recover(() => Attribute = GetConditionAttribute(member, Name, Attributes, IsPostcondition, Property));

                if (Attribute is XmlTextAttributeSyntax Condition)
                {
                    ReadAttributeText(Condition, out string Text, out ImmutableArray<int> PositionList);
                    ConditionList.Add(new ContractCondition(member, IsPostcondition, Condition, Text, PositionList));
                }
            }
        }

        return ConditionList;
    }

    // The declarations whose documentation comments hold the tags of a code member.
    private static IEnumerable<SyntaxNode> GetDocumentedDeclarations(IMethodSymbol member)
    {
        ISymbol Documented = member.MethodKind is MethodKind.PropertyGet or MethodKind.PropertySet && member.AssociatedSymbol is IPropertySymbol Property ? Property : member;

        return Documented.DeclaringSyntaxReferences.Select(p => p.GetSyntax())
                         .Where(p => p is BaseMethodDeclarationSyntax or BasePropertyDeclarationSyntax || (p is TypeDeclarationSyntax && member.MethodKind == MethodKind.Constructor));
    }

    /// <summary>
    /// Gets the <c>condition</c> attribute of a contract tag, if the tag applies to the code member.
    /// </summary>
    /// <param name="member">The code member.</param>
    /// <param name="name">The name of the tag.</param>
    /// <param name="attributes">The attributes of the tag.</param>
    /// <param name="isPostcondition">Whether the tag is a postcondition.</param>
    /// <param name="property">The property of an accessor, or <see langword="null"/>.</param>
    /// <returns>The attribute, or <see langword="null"/> if the tag applies to another accessor.</returns>
    /// <exception cref="UnsupportedException">The tag is malformed, or has an <c>accessor</c> attribute that is not valid.</exception>
    private static XmlTextAttributeSyntax? GetConditionAttribute(IMethodSymbol member, XmlNameSyntax name, SyntaxList<XmlAttributeSyntax> attributes, bool isPostcondition, IPropertySymbol? property)
    {
        Location TagLocation = name.GetLocation();
        string TagName = isPostcondition ? PostconditionTagName : PreconditionTagName;
        XmlAttributeSyntax? Condition = null;
        XmlAttributeSyntax? Accessor = null;
        bool HasCref = false;

        foreach (XmlAttributeSyntax Attribute in attributes)
        {
            string AttributeName = Attribute.Name.Prefix is null ? Attribute.Name.LocalName.ValueText : string.Empty;

            if (AttributeName == ConditionAttributeName)
            {
                Condition = Attribute;
                continue;
            }

            if (AttributeName == AccessorAttributeName)
            {
                Accessor = Attribute;
                continue;
            }

            if (AttributeName != CrefAttributeName || isPostcondition)
                throw UnsupportedException.Create(UnsupportedCode.InvalidContractTag, $"The {TagName} tag of {member.ToDisplayString()} has the attribute {Attribute.Name}, which is not valid.", Attribute.GetLocation());

            HasCref = true;
        }

        if (Condition is not XmlTextAttributeSyntax TextCondition || (!isPostcondition && !HasCref))
            throw UnsupportedException.Create(UnsupportedCode.InvalidContractTag, $"The {TagName} tag of {member.ToDisplayString()} is malformed: it has no condition{(isPostcondition ? string.Empty : " or no cref")} attribute.", TagLocation);

        if (Accessor is null)
            return TextCondition;

        string Value = Accessor is XmlTextAttributeSyntax AccessorText ? string.Concat(AccessorText.TextTokens.Select(p => p.ValueText)) : string.Empty;
        bool IsValid = property is not null &&
                       ((Value == GetAccessorValue && property.GetMethod is not null) || (Value == SetAccessorValue && property.SetMethod is not null));

        if (!IsValid)
            throw UnsupportedException.Create(UnsupportedCode.InvalidContractTag, $"The accessor attribute of the {TagName} tag of {member.ToDisplayString()} is not valid.", Accessor.GetLocation());

        bool IsGetter = member.MethodKind == MethodKind.PropertyGet;

        return Value == GetAccessorValue == IsGetter ? TextCondition : null;
    }

    // The text of an attribute is XML text, whose entities are unescaped: each character of the text has the position of its token in the source, or of its
    // own character for a literal token.
    private static void ReadAttributeText(XmlTextAttributeSyntax attribute, out string text, out ImmutableArray<int> positionList)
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
}
