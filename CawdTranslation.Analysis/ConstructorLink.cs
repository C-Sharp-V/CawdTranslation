namespace CSharpV.Cawd.Translation.Analysis;

using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Represents a constructor of a constructor chain, K0 to Kn (see the Constructor Chain section of the specification).
/// </summary>
/// <param name="Constructor">The constructor, with source.</param>
/// <param name="Syntax">The declaration of the constructor, or <see langword="null"/> for the implicit constructor of a class or for a primary constructor.</param>
/// <param name="Primary">The declaration of the type, for a primary constructor; otherwise, <see langword="null"/>.</param>
internal record ConstructorLink(IMethodSymbol Constructor, ConstructorDeclarationSyntax? Syntax, TypeDeclarationSyntax? Primary)
{
    /// <summary>
    /// Gets the class that declares the constructor.
    /// </summary>
    public INamedTypeSymbol Class => Constructor.ContainingType;

    /// <summary>
    /// Gets a value indicating whether the initializer of the constructor calls another constructor of the same class, with <c>this(...)</c>. The field initializers of the class are then evaluated by that other constructor.
    /// </summary>
    public bool CallsThis => Syntax?.Initializer?.ThisOrBaseKeyword.IsKind(SyntaxKind.ThisKeyword) == true;

    /// <summary>
    /// Gets the syntax that calls the next constructor: the initializer of a constructor, or the base type with arguments of a primary constructor.
    /// </summary>
    public SyntaxNode? InitializerSyntax => (SyntaxNode?)Syntax?.Initializer ?? Primary?.BaseList?.Types.OfType<PrimaryConstructorBaseTypeSyntax>().FirstOrDefault();

    /// <summary>
    /// Gets the arguments that the constructor passes to the next one.
    /// </summary>
    public IEnumerable<ArgumentSyntax> InitializerArguments
        => Syntax?.Initializer?.ArgumentList.Arguments ??
           Primary?.BaseList?.Types.OfType<PrimaryConstructorBaseTypeSyntax>().FirstOrDefault()?.ArgumentList.Arguments ??
           Enumerable.Empty<ArgumentSyntax>();

    /// <summary>
    /// Gets the parameter list of the constructor in the source, or <see langword="null"/> for an implicit constructor.
    /// </summary>
    public ParameterListSyntax? ParameterList => Syntax?.ParameterList ?? Primary?.ParameterList;
}
