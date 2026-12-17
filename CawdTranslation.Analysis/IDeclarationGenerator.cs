namespace CSharpV.Cawd.Translation.Analysis;

using Microsoft.CodeAnalysis;

/// <summary>
/// Tells whether the declaration of a member without translated source can be generated. The analysis of the code uses it without depending on the code that
/// writes declarations.
/// </summary>
internal interface IDeclarationGenerator
{
    /// <summary>
    /// Gets the feature that prevents the generation of the declaration of a member.
    /// </summary>
    /// <param name="method">The member.</param>
    /// <returns>The unsupported feature, or <see langword="null"/> if the declaration can be generated.</returns>
    Unsupported? GetGenerationFailure(IMethodSymbol method);
}
