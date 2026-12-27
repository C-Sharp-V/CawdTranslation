namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Globalization;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Represents a value in a comparison of tuples: an operand, an element of an operand, or the value of one of these.
/// </summary>
/// <param name="Type">The type of the value, or <see langword="null"/> if C# gives it no type: <see langword="null"/>, or a tuple literal with such an element.</param>
/// <param name="Literal">The tuple literal, if the value is a tuple literal without type.</param>
/// <param name="Write">Writes the value.</param>
internal sealed record TupleOperand(ITypeSymbol? Type, ITupleOperation? Literal, Action<DafnyWriter> Write)
{
    /// <summary>
    /// Gets a value indicating whether the value is the constant <see langword="null"/>, without type.
    /// </summary>
    public bool IsNull => Type is null && Literal is null;

    /// <summary>
    /// Gets a value indicating whether the type of the value is a nullable value type.
    /// </summary>
    public bool IsNullable => TypeRules.IsNullableValueType(Type);

    /// <summary>
    /// Gets the number of elements of the value, or zero if it is not a tuple.
    /// </summary>
    public int Length => Literal?.Elements.Length ?? (Type is INamedTypeSymbol { IsTupleType: true } Tuple ? Tuple.TupleElements.Length : 0);

    /// <summary>
    /// Creates the value of an operation.
    /// </summary>
    /// <param name="operation">The operation, without implicit conversion.</param>
    /// <param name="write">Writes the value.</param>
    public static TupleOperand Create(IOperation operation, Action<DafnyWriter> write)
        => new(operation.Type is null ? null : OperationRules.GetDeclaredType(operation), operation.Type is null ? operation as ITupleOperation : null, write);

    /// <summary>
    /// Gets an element of a tuple, <c>&lt;&lt;tuple&gt;&gt;.&lt;&lt;index&gt;&gt;</c>.
    /// </summary>
    /// <param name="index">The index of the element, from 0.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    /// <exception cref="InvalidOperationException">The value is not a tuple.</exception>
    public TupleOperand GetElement(int index, Counterpart counterpart)
    {
        return Literal is not null ? Create(Literal.Elements[index], WriteElement) :
               Type is INamedTypeSymbol { IsTupleType: true } Tuple ? new TupleOperand(Tuple.TupleElements[index].Type, Literal: null, WriteElement) :
               throw new InvalidOperationException("The compared value is not a tuple.");

        void WriteElement(DafnyWriter writer)
        {
            Write(writer);
            writer.WriteText($".{index.ToString(CultureInfo.InvariantCulture)}", counterpart);
        }
    }

    /// <summary>
    /// Gets the value of a nullable value, written by the caller, or the value itself if its type is not a nullable value type.
    /// </summary>
    /// <param name="write">Writes the value.</param>
    public TupleOperand GetValue(Action<DafnyWriter> write)
        => this with { Type = Type is not null && IsNullable ? TypeRules.GetNullableUnderlyingType(Type) : Type, Write = write };

    /// <summary>
    /// Writes the value converted to a nullable value type: the value itself, or <c>HasValue(&lt;&lt;value&gt;&gt;)</c> if its type is not a nullable value type.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    public void WriteNullable(DafnyWriter writer, Counterpart counterpart)
    {
        if (IsNullable)
        {
            Write(writer);
            return;
        }

        writer.WriteText("HasValue(", counterpart);
        Write(writer);
        writer.Write(")", counterpart);
    }
}
