namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <content>
/// Translates the normalizing <see langword="init"/> accessors of auto-properties, whose backing field gets the normalized value wherever the accessor is used
/// (see the Properties and Auto-Properties sections of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    // The translated values that replace the value parameter of a normalizing init accessor while its normalization is written.
    private readonly Dictionary<IParameterSymbol, DafnyWriter> ParameterSubstitutionTable = new(SymbolEqualityComparer.Default);

    /// <summary>
    /// Gets the normalization of a member that is an auto-property with a normalizing <see langword="init"/> accessor.
    /// </summary>
    /// <param name="member">The member.</param>
    /// <param name="normalization">The expression assigned to the backing field, with its conversion to the type of the property.</param>
    /// <param name="value">The value parameter of the accessor.</param>
    /// <returns><see langword="true"/> if the member has a normalizing <see langword="init"/> accessor; otherwise, <see langword="false"/>.</returns>
    private bool TryGetNormalization(ISymbol member, [NotNullWhen(true)] out IOperation? normalization, [NotNullWhen(true)] out IParameterSymbol? value)
    {
        normalization = null;
        value = null;

        if (member is not IPropertySymbol { SetMethod: { IsInitOnly: true } Init } ||
            Init.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is not AccessorDeclarationSyntax Accessor ||
            (Accessor.ExpressionBody?.Expression ?? (Accessor.Body?.Statements is [ExpressionStatementSyntax Statement] ? Statement.Expression : null)) is not AssignmentExpressionSyntax { Left: FieldExpressionSyntax } Assignment ||
            Sources.GetSemanticModel(Assignment.SyntaxTree).GetOperation(Assignment.Right) is not IOperation Operation)
        {
            return false;
        }

        normalization = OperationRules.GetConvertedOperation(Operation);
        value = Init.Parameters[0];
        return true;
    }

    // The normalization must read no mutable state and must not use this, as the computed expression of a lambda whose only parameter is value.
    private void CheckNormalization(IPropertySymbol property, Location location)
    {
        if (!TryGetNormalization(property, out IOperation? Normalization, out _))
            return;

        if (Analysis.FindStatefulPart(Normalization, member: null) is not null || Normalization.DescendantsAndSelf().Any(p => p is IInstanceReferenceOperation))
            throw UnsupportedException.Create(UnsupportedCode.InitAccessorWithBody, $"The normalization of the init accessor of {property.ToDisplayString()} reads mutable state or uses this.", location);
    }

    /// <summary>
    /// Writes the value assigned to a member through its <see langword="init"/> accessor: the normalization of the value for a normalizing accessor, where value
    /// is replaced by the translated value, and the value itself otherwise.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="member">The assigned member.</param>
    /// <param name="writeValue">Writes the translated value.</param>
    private void WriteNormalizedValue(DafnyWriter writer, ISymbol member, Action<DafnyWriter> writeValue)
    {
        if (!TryGetNormalization(member, out IOperation? Normalization, out IParameterSymbol? Value))
        {
            writeValue(writer);
            return;
        }

        DafnyWriter Translated = new();

        writeValue(Translated);
        ParameterSubstitutionTable[Value] = Translated;

        try
        {
            WriteValue(writer, Normalization);
        }
        finally
        {
            _ = ParameterSubstitutionTable.Remove(Value);
        }
    }

    private bool IsNormalizedMember(ISymbol member)
        => TryGetNormalization(member, out _, out _);
}
