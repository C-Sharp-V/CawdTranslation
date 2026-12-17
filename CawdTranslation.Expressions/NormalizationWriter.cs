namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Translates the normalizing <see langword="init"/> accessors of auto-properties (see the Properties and Auto-Properties sections of the specification).
/// </summary>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="state">The state of the translation of a body.</param>
/// <param name="valueWriter">Writes the values of expressions.</param>
internal sealed class NormalizationWriter(SourceCompilations sources, MethodAnalysis analysis, TranslationState state, IValueWriter valueWriter)
{
    /// <summary>
    /// Checks that the normalization of a property reads no mutable state and doesn't use <c>this</c>.
    /// </summary>
    /// <param name="property">The property.</param>
    /// <param name="location">The location for errors.</param>
    /// <exception cref="UnsupportedException">The normalization reads mutable state or uses <c>this</c>.</exception>
    public void CheckNormalization(IPropertySymbol property, Location location)
    {
        if (!TryGetNormalization(property, out IOperation? Normalization, out _))
            return;

        if (analysis.FindStatefulPart(Normalization, member: null) is not null || Normalization.DescendantsAndSelf().Any(p => p is IInstanceReferenceOperation))
            throw UnsupportedException.Create(UnsupportedCode.InitAccessorWithBody, $"The normalization of the init accessor of {property.ToDisplayString()} reads mutable state or uses this.", location);
    }

    /// <summary>
    /// Writes the value assigned to a member through its <see langword="init"/> accessor: the normalization of the value for a normalizing accessor, where value
    /// is replaced by the translated value, and the value itself otherwise.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="member">The assigned member.</param>
    /// <param name="writeValue">Writes the translated value.</param>
    public void WriteNormalizedValue(DafnyWriter writer, ISymbol member, Action<DafnyWriter> writeValue)
    {
        if (!TryGetNormalization(member, out IOperation? Normalization, out IParameterSymbol? Value))
        {
            writeValue(writer);
            return;
        }

        DafnyWriter Translated = new();

        writeValue(Translated);
        state.ParameterSubstitutionTable[Value] = Translated;

        try
        {
            valueWriter.WriteValue(writer, Normalization);
        }
        finally
        {
            _ = state.ParameterSubstitutionTable.Remove(Value);
        }
    }

    /// <summary>
    /// Gets whether a member is an auto-property with a normalizing <see langword="init"/> accessor.
    /// </summary>
    /// <param name="member">The member.</param>
    /// <returns><see langword="true"/> if the member is such a property; otherwise, <see langword="false"/>.</returns>
    public bool IsNormalizedMember(ISymbol member)
        => TryGetNormalization(member, out _, out _);

    private bool TryGetNormalization(ISymbol member, [NotNullWhen(true)] out IOperation? normalization, [NotNullWhen(true)] out IParameterSymbol? value)
    {
        normalization = null;
        value = null;

        if (member is not IPropertySymbol { SetMethod: { IsInitOnly: true } Init } ||
            Init.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is not AccessorDeclarationSyntax Accessor ||
            (Accessor.ExpressionBody?.Expression ?? (Accessor.Body?.Statements is [ExpressionStatementSyntax Statement] ? Statement.Expression : null)) is not AssignmentExpressionSyntax { Left: FieldExpressionSyntax } Assignment ||
            sources.GetSemanticModel(Assignment.SyntaxTree).GetOperation(Assignment.Right) is not IOperation Operation)
        {
            return false;
        }

        normalization = OperationRules.GetConvertedOperation(Operation);
        value = Init.Parameters[0];
        return true;
    }
}
