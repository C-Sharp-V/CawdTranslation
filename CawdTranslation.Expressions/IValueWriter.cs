namespace CSharpV.Cawd.Translation.Expressions;

using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;

/// <summary>
/// Writes the values of expressions. The code that translates a kind of expression uses it to translate the operands, without depending on the code that
/// translates the other kinds.
/// </summary>
internal interface IValueWriter
{
    /// <summary>
    /// Writes the translation of the operation of an expression.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="operation">The operation.</param>
    /// <exception cref="UnsupportedException">The expression is not supported.</exception>
    void WriteValue(DafnyWriter writer, IOperation operation);
}
