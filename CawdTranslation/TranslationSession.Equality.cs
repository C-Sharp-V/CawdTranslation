namespace CSharpV.Cawd.Translation;

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

/// <summary>
/// Translates the comparison of two values with <c>==</c>, according to their type (see the Binary Operators, Strings, Tuples, Nullable Value Types, Record Equality and Structure Equality sections of the specification).
/// </summary>
internal sealed partial class TranslationSession
{
    private const string EqualityOperatorName = "op_Equality";

    private readonly HashSet<INamedTypeSymbol> StateFreeInProgressSet = new(SymbolEqualityComparer.Default);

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
            INamedTypeSymbol Named => IsSimpleEquality(Named) || IsReferenceEquality(Named) || GetEqualityFunction(Named) is not null,
            _ => false,
        };

    /// <summary>
    /// Gets whether the comparison of two values of a type with <c>==</c> reads no mutable state.
    /// </summary>
    /// <param name="type">The type of both operands.</param>
    /// <returns><see langword="true"/> if the comparison reads no mutable state; otherwise, <see langword="false"/>.</returns>
    public bool IsStateFreeEquality(ITypeSymbol type)
        => type switch
        {
            INamedTypeSymbol { IsTupleType: true } Tuple => Tuple.TupleElements.All(p => IsStateFreeEquality(p.Type)),
            INamedTypeSymbol Named when Named.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T => IsStateFreeEquality(Named.TypeArguments[0]),
            INamedTypeSymbol Named when GetEqualityFunction(Named) is IMethodSymbol Function => IsStateFreeFunction(Named, Function),
            _ => true,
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
        else if (type is INamedTypeSymbol Named && !IsExternalValueType(Named) && GetEqualityFunction(Named) is IMethodSymbol Function)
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

    private static bool IsSimpleEquality(INamedTypeSymbol type)
        => IsIntegerType(type) || IsFloatType(type) || type.SpecialType is SpecialType.System_Boolean or SpecialType.System_Char || type.TypeKind == TypeKind.Enum;

    // Classes, interfaces and arrays are compared by reference, unless an equality function compares them.
    private bool IsReferenceEquality(INamedTypeSymbol type)
        => type.TypeKind is TypeKind.Class or TypeKind.Interface && GetEqualityFunction(type) is null;

    // The equality function of a string, a record, a readonly record structure, or a framework type whose op_Equality operator is a framework function.
    private IMethodSymbol? GetEqualityFunction(INamedTypeSymbol type)
    {
        IMethodSymbol? Operator = type.GetMembers(EqualityOperatorName).OfType<IMethodSymbol>().FirstOrDefault(p => p.Parameters.Length == 2 && p.Parameters.All(q => q.Type.Equals(type, SymbolEqualityComparer.Default)));

        return Operator is null || type.SpecialType == SpecialType.System_String
            ? Operator
            : !type.DeclaringSyntaxReferences.IsEmpty
                ? type.IsRecord ? Operator : null
                : framework.IsFunction(Operator, out _) ? Operator : null;
    }

    private bool IsStateFreeFunction(INamedTypeSymbol type, IMethodSymbol function)
        => type.DeclaringSyntaxReferences.IsEmpty
            ? framework.IsFunction(function, out bool ReadsNoState) && ReadsNoState
            : IsStateFreeRecordEquality(type);

    /// <summary>
    /// Gets whether the equality function of a record or a readonly record structure reads no mutable state: all its fields are readonly, and their comparisons read no mutable state. A record whose comparison depends on itself is not state-free.
    /// </summary>
    /// <param name="type">The record or the structure.</param>
    /// <returns><see langword="true"/> if the equality function reads no mutable state; otherwise, <see langword="false"/>.</returns>
    public bool IsStateFreeRecordEquality(INamedTypeSymbol type)
    {
        INamedTypeSymbol Definition = type.OriginalDefinition;

        if (!StateFreeInProgressSet.Add(Definition))
            return false;

        try
        {
            // The expression of a declared Equals method reads no mutable state, which is checked when the equality function is written.
            return GetDeclaredEquals(Definition) is null
                ? GetInstanceFields(Definition).All(p => p.IsReadOnly && IsStateFreeEquality(p.Type))
                : GetInstanceFields(Definition).All(p => p.IsReadOnly);
        }
        finally
        {
            _ = StateFreeInProgressSet.Remove(Definition);
        }
    }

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
            RequireType(type);
            writer.Write(GetTypeName(type, type.TypeKind == TypeKind.Struct ? IdentifierKind.Datatype : IdentifierKind.Trait, location), counterpart);
            WriteTypeArguments(writer, type, counterpart, location);
            writer.Write(".", counterpart);
        }

        writer.Write(GetName(IdentifierKind.Method, Identifiers.GetSignature(function), function.Name, location), counterpart);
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
