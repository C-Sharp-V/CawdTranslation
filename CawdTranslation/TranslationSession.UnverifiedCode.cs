namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <content>
/// Recognizes the types and members excluded from the verification with the <c>&lt;unverified&gt;</c> tag, which are handled as generated code, and reports
/// them (see the Unverified Code section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    private const string UnverifiedTagName = "unverified";

    private static readonly Regex WhiteSpaceRegex = new(@"\s+", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    // Whether each type is unverified, by its original definition.
    private readonly Dictionary<INamedTypeSymbol, bool> UnverifiedTypeTable = new(SymbolEqualityComparer.Default);

    // The types whose tagged types and members have been collected.
    private readonly HashSet<INamedTypeSymbol> UnverifiedCollectedSet = new(SymbolEqualityComparer.Default);

    // The tagged types and members, by name.
    private readonly SortedDictionary<string, UnverifiedSymbol> UnverifiedSymbolTable = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the types and members with an <c>&lt;unverified&gt;</c> tag, sorted by name.
    /// </summary>
    private ImmutableArray<UnverifiedSymbol> UnverifiedSymbols => [.. UnverifiedSymbolTable.Values];

    /// <summary>
    /// Gets whether a type is unverified: the documentation comment of one of its declarations has an <c>&lt;unverified&gt;</c> tag, or it is nested in an
    /// unverified type.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type is unverified; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is <see langword="null"/>.</exception>
    public bool IsUnverifiedType(INamedTypeSymbol type)
    {
        ArgumentNullException.ThrowIfNull(type);

        INamedTypeSymbol Type = type.OriginalDefinition;

        if (!UnverifiedTypeTable.TryGetValue(Type, out bool Cached))
        {
            Cached = (Type.ContainingType is INamedTypeSymbol Containing && IsUnverifiedType(Containing)) || TryGetUnverifiedTag(Type, out _, out _);
            UnverifiedTypeTable[Type] = Cached;
        }

        return Cached;
    }

    /// <summary>
    /// Gets whether a member is unverified: the documentation comment of one of its declarations, or of one of the parts of a partial member, has an
    /// <c>&lt;unverified&gt;</c> tag, or its type is unverified. An accessor is unverified if its property is.
    /// </summary>
    /// <param name="member">The member.</param>
    /// <returns><see langword="true"/> if the member is unverified; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="member"/> is <see langword="null"/>.</exception>
    public bool IsUnverifiedMember(ISymbol member)
    {
        ArgumentNullException.ThrowIfNull(member);

        ISymbol Member = (member is IMethodSymbol { AssociatedSymbol: IPropertySymbol Property } ? Property : member).OriginalDefinition;

        return (Member.ContainingType is INamedTypeSymbol Containing && IsUnverifiedType(Containing)) || GetPartialParts(Member).Any(p => TryGetUnverifiedTag(p, out _, out _));
    }

    // A type or a member excluded from the verification, as generated or unverified code.
    private bool IsExcludedType(INamedTypeSymbol type)
        => IsGeneratedType(type) || IsUnverifiedType(type);

    private bool IsExcludedMember(ISymbol member)
        => IsGeneratedMember(member) || IsUnverifiedMember(member);

    // An unverified member that is not generated, whose declaration has the clauses of its contracts.
    private bool IsTrustedUnverifiedMember(ISymbol member)
        => !IsGeneratedMember(member) && IsUnverifiedMember(member);

    // The parts of a member, both of them for a partial method or property.
    private static IEnumerable<ISymbol> GetPartialParts(ISymbol member)
        => member switch
        {
            IMethodSymbol { PartialImplementationPart: IMethodSymbol Implementation } => [member, Implementation],
            IPropertySymbol { PartialImplementationPart: IPropertySymbol Implementation } => [member, Implementation],
            _ => [member],
        };

    // The first <unverified> tag in the documentation comments of the declarations of a symbol, with its normalized content and the location of the name of
    // the symbol in that declaration.
    private static bool TryGetUnverifiedTag(ISymbol symbol, out string description, out Location location)
    {
        description = string.Empty;
        location = Location.None;

        foreach (SyntaxReference Reference in symbol.DeclaringSyntaxReferences)
        {
            SyntaxNode Declaration = Reference.GetSyntax();
            SyntaxNode Commented = Declaration is VariableDeclaratorSyntax ? Declaration.Parent?.Parent ?? Declaration : Declaration;

            foreach (DocumentationCommentTriviaSyntax Comment in Commented.GetLeadingTrivia().Select(p => p.GetStructure()).OfType<DocumentationCommentTriviaSyntax>())
            {
                if (TryGetUnverifiedElement(Comment, out description))
                {
                    location = GetNameLocation(symbol, Declaration);
                    return true;
                }
            }
        }

        return false;
    }

    private static bool TryGetUnverifiedElement(DocumentationCommentTriviaSyntax comment, out string description)
    {
        description = string.Empty;

        if (comment.Content.OfType<XmlEmptyElementSyntax>().Any(p => p.Name.LocalName.ValueText == UnverifiedTagName))
            return true;

        if (comment.Content.OfType<XmlElementSyntax>().FirstOrDefault(p => p.StartTag.Name.LocalName.ValueText == UnverifiedTagName) is not XmlElementSyntax Element)
            return false;

        string Text = string.Concat(Element.Content.Select(p => p is XmlTextSyntax TextNode ? string.Concat(TextNode.TextTokens.Select(t => t.IsKind(SyntaxKind.XmlTextLiteralNewLineToken) ? " " : t.ValueText)) : p.ToString()));

        description = WhiteSpaceRegex.Replace(Text, " ").Trim();
        return true;
    }

    // The location of the name of a symbol in one of its declarations, or of the whole declaration if its name cannot be found.
    private static Location GetNameLocation(ISymbol symbol, SyntaxNode declaration)
        => symbol.Locations.FirstOrDefault(p => p.SourceTree == declaration.SyntaxTree && declaration.Span.Contains(p.SourceSpan)) ?? declaration.GetLocation();

    // Records the tagged types and members of a type with source that is listed or translated, once. The members and the nested types of an unverified type
    // are not recorded separately.
    private void CollectUnverifiedSymbols(INamedTypeSymbol type)
    {
        INamedTypeSymbol Type = type.OriginalDefinition;

        if (Type.DeclaringSyntaxReferences.IsEmpty || IsGeneratedType(Type) || !UnverifiedCollectedSet.Add(Type))
            return;

        if (IsUnverifiedType(Type))
        {
            ISymbol Tagged = Type;

            while (!TryGetUnverifiedTag(Tagged, out _, out _) && Tagged.ContainingType is INamedTypeSymbol Containing)
                Tagged = Containing;

            RecordUnverifiedSymbol(Tagged);
            return;
        }

        foreach (ISymbol Member in Type.GetMembers().Where(p => !p.IsImplicitlyDeclared && !IsGeneratedMember(p)))
        {
            if (Member is INamedTypeSymbol Nested)
                CollectUnverifiedSymbols(Nested);
            else if (Member is not IMethodSymbol { AssociatedSymbol: not null } && GetPartialParts(Member).Any(p => TryGetUnverifiedTag(p, out _, out _)))
                RecordUnverifiedSymbol(Member);
        }
    }

    private void RecordUnverifiedSymbol(ISymbol symbol)
    {
        foreach (ISymbol Part in GetPartialParts(symbol))
        {
            if (TryGetUnverifiedTag(Part, out string Description, out Location TagLocation))
            {
                string Name = symbol.ToDisplayString();

                UnverifiedSymbolTable[Name] = new UnverifiedSymbol { Name = Name, Description = Description, Location = TagLocation };
                return;
            }
        }
    }

    // An unverified member of a type that is not unverified must be a method or a property, of a type without invariants.
    private void CheckUnverifiedMember(INamedTypeSymbol type, ISymbol member)
    {
        string? Kind = member switch
        {
            IFieldSymbol => "field",
            IEventSymbol => "event",
            IMethodSymbol { MethodKind: MethodKind.Constructor or MethodKind.StaticConstructor } => "constructor",
            IMethodSymbol { MethodKind: MethodKind.UserDefinedOperator or MethodKind.Conversion } => "operator",
            _ => null,
        };

        if (Kind is not null)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedUnverifiedMember, $"The unverified {Kind} {member.ToDisplayString()} of {type.ToDisplayString()} is not supported in a verified type.", DeclarationRules.GetLocation(member), member);

        if (HasInvariants(type))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedUnverifiedMember, $"The unverified member {member.ToDisplayString()} of {type.ToDisplayString()} is not supported, since the type has invariants.", DeclarationRules.GetLocation(member), member);
    }
}
