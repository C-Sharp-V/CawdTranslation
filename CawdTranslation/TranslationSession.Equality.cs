namespace CSharpV.Cawd.Translation;

using System;
using System.Linq;
using Microsoft.CodeAnalysis;

/// <content>
/// Translates the comparison of two values with <c>==</c>, according to their type (see the Binary Operators, Strings, Tuples, Nullable Value Types, Record Equality and Structure Equality sections of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    /// <summary>
    /// Gets whether <c>==</c> is supported for a type.
    /// </summary>
    /// <param name="type">The type of both operands.</param>
    /// <returns><see langword="true"/> if <c>==</c> is supported; otherwise, <see langword="false"/>.</returns>
    public bool IsEqualitySupported(ITypeSymbol type)
        => type switch
        {
            ITypeParameterSymbol TypeParameter => TypeParameter.HasReferenceTypeConstraint,
            IArrayTypeSymbol => true,
            INamedTypeSymbol { IsTupleType: true } Tuple => Tuple.TupleElements.All(p => IsEqualitySupported(p.Type)),
            INamedTypeSymbol Named when Named.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T => IsEqualitySupported(Named.TypeArguments[0]),
            INamedTypeSymbol Named => TypeRules.IsSimpleEquality(Named) || IsReferenceEquality(Named) || Analysis.GetEqualityFunction(Named) is not null,
            _ => false,
        };

    /// <summary>
    /// Writes the comparison of two values with <c>==</c>. Two values of <c>mpq_t</c> or <c>mpz_t</c> with the same form are compared with Dafny's <c>==</c>,
    /// which is the value equality of MpfrDotNet, including for <c>null</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The type of both operands.</param>
    /// <param name="left">Writes the left operand.</param>
    /// <param name="right">Writes the right operand.</param>
    /// <param name="counterpart">The counterpart of the added tokens.</param>
    /// <param name="location">The location reported if the comparison is not supported.</param>
    public void WriteEquality(DafnyWriter writer, ITypeSymbol type, Action<DafnyWriter> left, Action<DafnyWriter> right, Counterpart counterpart, Location location)
    {
        if (type is INamedTypeSymbol { IsTupleType: true } Tuple)
        {
            WriteTupleEquality(writer, Tuple, left, right, counterpart, location);
        }
        else if (type is INamedTypeSymbol Nullable && Nullable.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
        {
            WriteNullableEquality(writer, Nullable.TypeArguments[0], left, right, counterpart, location);
        }
        else if (type is INamedTypeSymbol Named && !TypeRules.IsExternalValueType(Named) && Analysis.GetEqualityFunction(Named) is IMethodSymbol Function)
        {
            WriteFunctionEquality(writer, Named, Function, left, right, counterpart, location);
        }
        else
        {
            writer.Write("(", counterpart);
            left(writer);
            writer.WriteText(" == ", counterpart);
            right(writer);
            writer.Write(")", counterpart);
        }
    }

    // Classes, interfaces and arrays are compared by reference, unless an equality function compares them.
    private bool IsReferenceEquality(INamedTypeSymbol type)
        => type.TypeKind is TypeKind.Class or TypeKind.Interface && Analysis.GetEqualityFunction(type) is null;

    private void WriteTupleEquality(DafnyWriter writer, INamedTypeSymbol tuple, Action<DafnyWriter> left, Action<DafnyWriter> right, Counterpart counterpart, Location location)
    {
        writer.Write("(", counterpart);

        for (int i = 0; i < tuple.TupleElements.Length; i++)
        {
            int Index = i;

            if (i > 0)
                writer.WriteText(" && ", counterpart);

            WriteEquality(writer, tuple.TupleElements[i].Type, p => WriteElement(p, left, Index, counterpart), p => WriteElement(p, right, Index, counterpart), counterpart, location);
        }

        writer.Write(")", counterpart);
    }

    private static void WriteElement(DafnyWriter writer, Action<DafnyWriter> tuple, int index, Counterpart counterpart)
    {
        tuple(writer);
        writer.WriteText($".{index}", counterpart);
    }

    // Two nullable values are equal if both have no value, or both have a value and their values are equal.
    private void WriteNullableEquality(DafnyWriter writer, ITypeSymbol underlying, Action<DafnyWriter> left, Action<DafnyWriter> right, Counterpart counterpart, Location location)
    {
        writer.Write("(", counterpart);
        left(writer);
        writer.WriteText(".HasValue? == ", counterpart);
        right(writer);
        writer.WriteText(".HasValue? && (", counterpart);
        left(writer);
        writer.WriteText(".NoValue? || ", counterpart);
        WriteEquality(writer, underlying, p => WriteValue(p, left, counterpart), p => WriteValue(p, right, counterpart), counterpart, location);
        writer.WriteText("))", counterpart);
    }

    private static void WriteValue(DafnyWriter writer, Action<DafnyWriter> nullable, Counterpart counterpart)
    {
        nullable(writer);
        writer.WriteText(".Value", counterpart);
    }

    private void WriteFunctionEquality(DafnyWriter writer, INamedTypeSymbol type, IMethodSymbol function, Action<DafnyWriter> left, Action<DafnyWriter> right, Counterpart counterpart, Location location)
        => WriteStaticFunctionCall(writer, type, function, [left, right], counterpart, location);

    // <<#type>><<typeArguments>>.<<#name>>(<<argument1>>, ..., <<argumentN>>), where the type is the trait of a class or the datatype of a structure, or
    // rational or integer for mpq_t and mpz_t.
    private void WriteStaticFunctionCall(DafnyWriter writer, INamedTypeSymbol type, IMethodSymbol function, Action<DafnyWriter>[] arguments, Counterpart counterpart, Location location)
    {
        if (!TryWriteExternalValueStaticPrefix(writer, type, counterpart, location))
        {
            Dependencies.RequireType(type);
            writer.Write(Names.GetTypeName(type, type.TypeKind == TypeKind.Struct ? IdentifierKind.Datatype : IdentifierKind.Trait, location), counterpart);
            Types.WriteTypeArguments(writer, type, counterpart, location);
            writer.Write(".", counterpart);
        }

        writer.Write(Names.GetName(IdentifierKind.Method, Identifiers.GetSignature(function), function.Name, location), counterpart);
        writer.Write("(", counterpart);

        for (int i = 0; i < arguments.Length; i++)
        {
            if (i > 0)
                writer.WriteText(", ", counterpart);

            arguments[i](writer);
        }

        writer.Write(")", counterpart);
    }
}
