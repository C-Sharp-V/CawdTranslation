namespace CSharpV.Cawd.Translation;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <content>
/// Translates expressions (see the Expressions section of the specification). In this version of the implementation, only constants, parameters and expressions without hoisted parts are translated.
/// </content>
internal sealed partial class TranslationSession
{
    /// <summary>
    /// Gets whether an expression is a constant or a parameter, which are the values of phase one facts.
    /// </summary>
    /// <param name="expression">The expression.</param>
    /// <returns><see langword="true"/> if the expression is a constant or a parameter; otherwise, <see langword="false"/>.</returns>
    public bool IsConstantOrParameter(ExpressionSyntax expression)
    {
        SemanticModel Model = Sources.GetSemanticModel(expression.SyntaxTree);

        return Model.GetConstantValue(expression).HasValue ||
               (expression is IdentifierNameSyntax && Model.GetSymbolInfo(expression).Symbol is IParameterSymbol);
    }
}
