namespace CSharpV.Cawd.Translation.Expressions;

using System;
using System.Collections.Generic;
using System.Linq;
using CSharpV.Cawd.Translation.Analysis;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;

/// <summary>
/// Translates types (see the Types section of the specification).
/// </summary>
/// <param name="options">The options of the translation.</param>
/// <param name="framework">The description of the CAWD framework.</param>
/// <param name="sources">The compilations of the translation.</param>
/// <param name="names">The names of the translation.</param>
/// <param name="analysis">The analysis of methods and expressions.</param>
/// <param name="invariants">The invariants of the types.</param>
/// <param name="dependencies">Records the types that the translated code depends on.</param>
internal sealed partial class TypeWriter(TranslatorOptions options, FrameworkDescription framework, SourceCompilations sources, DafnyNames names, MethodAnalysis analysis, InvariantConditions invariants, DependencyTracker dependencies)
{
    /// <summary>
    /// Writes the translation of a type. All its tokens have the same counterpart.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The type.</param>
    /// <param name="counterpart">The counterpart of the tokens, the C# type or what stands for it.</param>
    /// <param name="location">The location reported if the type is not supported.</param>
    /// <exception cref="UnsupportedException">The type is not supported.</exception>
    public void WriteType(DafnyWriter writer, ITypeSymbol type, Counterpart counterpart, Location location)
    {
        if (TryGetSpecialTypeName(type, location, out string? SpecialName))
        {
            writer.Write(SpecialName, counterpart);
            return;
        }

        switch (type)
        {
            case IArrayTypeSymbol Array:
                WriteArrayType(writer, Array, counterpart, location);
                break;
            case ITypeParameterSymbol TypeParameter:
                WriteTypeParameterType(writer, TypeParameter, counterpart, location);
                break;
            case INamedTypeSymbol Named:
                WriteNamedType(writer, Named, counterpart, location);
                break;
            case IPointerTypeSymbol or IFunctionPointerTypeSymbol:
                throw UnsupportedException.Create(UnsupportedCode.PointerType, $"The pointer type {type.ToDisplayString()} is not supported.", location, type);
            default:
                throw UnsupportedException.Create(UnsupportedCode.UnsupportedType, $"The type {type.ToDisplayString()} is not supported.", location, type);
        }
    }

    /// <summary>
    /// Writes the type arguments of a named type, including those of its containing types, from the outermost, or nothing if it has none.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The named type.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    /// <param name="location">The location reported if a type argument is not supported.</param>
    /// <exception cref="UnsupportedException">A type argument is not supported.</exception>
    public void WriteTypeArguments(DafnyWriter writer, INamedTypeSymbol type, Counterpart counterpart, Location location)
    {
        for (INamedTypeSymbol? Level = type; Level is not null; Level = Level.ContainingType)
            SupportRules.CheckStringTypeArguments(Level.TypeParameters, Level.TypeArguments, location);

        List<ITypeSymbol> ArgumentList = TypeRules.GetAllTypeArguments(type);

        if (ArgumentList.Count > 0)
            WriteTypeList(writer, "<", ArgumentList, ">", counterpart, location);
    }

    /// <summary>
    /// Writes the trait of a class, or the datatype of a structure, instead of the subset type of a type with invariants, as in an extends clause.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The type.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    /// <param name="location">The location for errors.</param>
    /// <exception cref="UnsupportedException">The type is not supported.</exception>
    public void WriteTraitType(DafnyWriter writer, ITypeSymbol type, Counterpart counterpart, Location location)
    {
        if (type is INamedTypeSymbol Named)
            WriteDeclaredType(writer, Named, counterpart, location, isTrait: true);
        else
            WriteType(writer, type, counterpart, location);
    }

    /// <summary>
    /// Writes the type arguments that a type declaration passes to its trait: the names of all its type parameters, or nothing if it has none.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The declared type.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    public void WriteOwnTypeArguments(DafnyWriter writer, INamedTypeSymbol type, Counterpart counterpart)
        => WriteTypeArguments(writer, type, counterpart, DeclarationRules.GetLocation(type));

    /// <summary>
    /// Writes the type of a sequence, <c>seq&lt;&lt;&lt;elementType&gt;&gt;&gt;</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="elementType">The type of the elements.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    /// <param name="location">The location for errors.</param>
    /// <exception cref="UnsupportedException">The type of the elements is not supported.</exception>
    public void WriteSequenceType(DafnyWriter writer, ITypeSymbol elementType, Counterpart counterpart, Location location)
    {
        writer.WriteText("seq<", counterpart);
        WriteType(writer, elementType, counterpart, location);
        writer.Write(">", counterpart);
    }

    /// <summary>
    /// Writes the type of a sequence parameter, <c>BoundedSeq&lt;&lt;&lt;elementType&gt;&gt;&gt;</c>.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="elementType">The type of the elements.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    /// <param name="location">The location for errors.</param>
    /// <exception cref="UnsupportedException">The type of the elements is not supported.</exception>
    /// <remarks>
    /// BoundedSeq&lt;&lt;&lt;elementType&gt;&gt;&gt;: the length of the sequence of a collection is less than 2^31, as the result of its Elements function, so that Count() can be
    /// converted to int32.
    /// </remarks>
    public void WriteSequenceParameterType(DafnyWriter writer, ITypeSymbol elementType, Counterpart counterpart, Location location)
    {
        writer.WriteText("BoundedSeq<", counterpart);
        WriteType(writer, elementType, counterpart, location);
        writer.Write(">", counterpart);
    }

    /// <summary>
    /// Writes the type of the field or the parameter that keeps the value of a captured variable: the type of a sequence parameter for a sequence parameter, and otherwise the type of the variable.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="variable">The captured variable, or the member whose value a field keeps.</param>
    /// <param name="type">The type of the variable.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    /// <param name="location">The location for errors.</param>
    /// <exception cref="UnsupportedException">The type is not supported.</exception>
    /// <remarks>
    /// BoundedSeq&lt;&lt;&lt;elementType&gt;&gt;&gt; for a sequence parameter, whose value is the sequence of its argument.
    /// </remarks>
    public void WriteVariableType(DafnyWriter writer, ISymbol variable, ITypeSymbol type, Counterpart counterpart, Location location)
    {
        if (variable is IParameterSymbol Parameter && analysis.IsSequenceParameter(Parameter) && type is INamedTypeSymbol { TypeArguments: [ITypeSymbol ElementType] })
            WriteSequenceParameterType(writer, ElementType, counterpart, location);
        else
            WriteType(writer, type, counterpart, location);
    }

    /// <summary>
    /// Checks that a closure type is declared in the framework, as the action types, <see cref="Predicate{T}"/> and <see cref="Comparison{T}"/>, or in a compilation of the translation.
    /// </summary>
    /// <param name="type">The closure type.</param>
    /// <param name="location">The location for errors.</param>
    /// <exception cref="UnsupportedException">The closure type is not declared there.</exception>
    /// <remarks>
    /// A closure type must be declared in the framework, as the action types, Predicate&lt;T&gt; and Comparison&lt;T&gt;, or in a compilation of the list.
    /// </remarks>
    public void CheckClosureType(INamedTypeSymbol type, Location location)
    {
        if (!framework.TryGetType(type.OriginalDefinition, out _) && type.DeclaringSyntaxReferences.IsEmpty && !sources.TryResolve(type, out _))
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedDelegateType, $"The delegate type {type.ToDisplayString()} is not supported: only Func types, and the delegate types declared in the framework or in the compilation are.", location);
    }

    private void WriteArrayType(DafnyWriter writer, IArrayTypeSymbol type, Counterpart counterpart, Location location)
    {
        if (type.Rank != 1)
            throw UnsupportedException.Create(UnsupportedCode.MultidimensionalArray, $"The multidimensional array type {type.ToDisplayString()} is not supported.", location);

        writer.Write("array", counterpart);

        if (TypeRules.CanBeNull(type))
            writer.Write("?", counterpart);

        WriteTypeList(writer, "<", [type.ElementType], ">", counterpart, location);
    }

    private void WriteTypeParameterType(DafnyWriter writer, ITypeParameterSymbol type, Counterpart counterpart, Location location)
    {
        if (TryWriteSubstitutedTypeParameter(writer, type, counterpart, location))
            return;

        if (type.NullableAnnotation != NullableAnnotation.Annotated)
            writer.Write(names.GetTypeParameterName(type, location), counterpart);
        else if (!TryWriteNullableForm(writer, type, counterpart, location))
            throw UnsupportedException.Create(UnsupportedCode.NullableTypeParameter, $"The nullable type parameter {type.ToDisplayString()} is not supported.", location);
    }

    private void WriteNamedType(DafnyWriter writer, INamedTypeSymbol type, Counterpart counterpart, Location location)
    {
        if (TypeRules.IsExternalValueType(type))
        {
            WriteExternalValueType(writer, type, counterpart, location);
            return;
        }

        if (TypeRules.IsTaskType(type))
            throw UnsupportedException.Create(UnsupportedCode.AsynchronousCode, $"The task type {type.ToDisplayString()} is only supported as the return type of a method, or as the type of a task variable.", location);

        if (type.IsTupleType)
            WriteTupleType(writer, type, counterpart, location);
        else if (type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
            WriteNullableValueType(writer, type, counterpart, location);
        else if (TypeRules.IsFuncType(type))
            WriteFunctionType(writer, type, counterpart, location);
        else
            WriteDeclaredOrClosureType(writer, type, counterpart, location);
    }

    private void WriteTupleType(DafnyWriter writer, INamedTypeSymbol type, Counterpart counterpart, Location location)
    {
        if (type.TupleElements.Length is < 2 or > 7)
            throw UnsupportedException.Create(UnsupportedCode.TupleArity, $"The tuple type {type.ToDisplayString()} doesn't have between 2 and 7 elements.", location);

        WriteTypeList(writer, "(", [.. type.TupleElements.Select(p => p.Type)], ")", counterpart, location);
    }

    private void WriteNullableValueType(DafnyWriter writer, INamedTypeSymbol type, Counterpart counterpart, Location location)
    {
        ITypeSymbol Underlying = type.TypeArguments[0];
        bool IsSupported = TypeRules.IsIntegerType(Underlying) ||
                           Underlying.SpecialType is SpecialType.System_Boolean or SpecialType.System_Char ||
                           Underlying.TypeKind == TypeKind.Enum ||
                           Underlying.IsTupleType ||
                           (Underlying.TypeKind == TypeKind.Struct && Underlying.IsReadOnly);

        if (!IsSupported)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedType, $"The nullable value type {type.ToDisplayString()} is not supported.", location, type);

        writer.Write("Nullable", counterpart);
        WriteTypeList(writer, "<", [Underlying], ">", counterpart, location);
    }

    private void WriteFunctionType(DafnyWriter writer, INamedTypeSymbol type, Counterpart counterpart, Location location)
    {
        if (TypeRules.CanBeNull(type))
            throw UnsupportedException.Create(UnsupportedCode.NullableFunction, $"The function type {type.ToDisplayString()} can be null.", location);

        List<ITypeSymbol> ParameterList = [.. type.TypeArguments.Take(type.TypeArguments.Length - 1)];

        if (ParameterList.Count == 1)
            WriteArrowOperand(writer, ParameterList[0], counterpart, location);
        else
            WriteTypeList(writer, "(", ParameterList, ")", counterpart, location);

        writer.WriteSpace();
        writer.Write("->", counterpart);
        writer.WriteSpace();
        WriteArrowOperand(writer, type.TypeArguments[^1], counterpart, location);
    }

    // A closure type, a delegate type other than a Func type, is written as the trait of a class.
    private void WriteDeclaredOrClosureType(DafnyWriter writer, INamedTypeSymbol type, Counterpart counterpart, Location location)
    {
        if (TypeRules.IsClosureType(type))
            CheckClosureType(type, location);

        WriteDeclaredType(writer, type, counterpart, location);
    }

    // A class or a structure with invariants, and a span, is its subset type, e_<<#name>>, or d_<<#name>> if it can be null, unless the trait itself is written.
    private void WriteDeclaredType(DafnyWriter writer, INamedTypeSymbol type, Counterpart counterpart, Location location, bool isTrait = false)
    {
        if (type.TypeKind == TypeKind.Error)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedType, $"The type {type.ToDisplayString()} is not supported.", location, type);

        IdentifierKind Kind = GetDeclaredKind(type);

        SupportRules.CheckUnion(type, location);

        if (Kind == IdentifierKind.Datatype && !type.IsReadOnly)
            throw UnsupportedException.Create(UnsupportedCode.MutableStructure, $"The structure {type.ToDisplayString()} is not readonly.", location);

        dependencies.RequireType(type);

        if (!isTrait && HasSubsetType(type, Kind))
        {
            IdentifierKind SubsetKind = Kind == IdentifierKind.Trait && TypeRules.CanBeNull(type) ? IdentifierKind.NullableInvariantSubset : IdentifierKind.InvariantSubset;

            writer.Write(names.GetTypeName(type, SubsetKind, location), counterpart);
            WriteTypeArguments(writer, type, counterpart, location);
            return;
        }

        writer.Write(names.GetTypeName(type, Kind, location), counterpart);

        if (Kind is IdentifierKind.Trait or IdentifierKind.Interface && TypeRules.CanBeNull(type))
            writer.Write("?", counterpart);

        WriteTypeArguments(writer, type, counterpart, location);
    }

    private static IdentifierKind GetDeclaredKind(INamedTypeSymbol type)
        => type.TypeKind == TypeKind.Enum ? IdentifierKind.Enum :
           type.TypeKind == TypeKind.Interface ? IdentifierKind.Interface :
           type.TypeKind == TypeKind.Struct ? IdentifierKind.Datatype :
           IdentifierKind.Trait;

    // Whether a type is written as the subset type of the instances that satisfy its invariants.
    private bool HasSubsetType(INamedTypeSymbol type, IdentifierKind kind)
        => kind is IdentifierKind.Trait or IdentifierKind.Datatype && (invariants.HasInvariants(type) || TypeRules.IsSpan(type));

    // A parameter type or a result type that is itself an arrow type is enclosed in parentheses.
    private void WriteArrowOperand(DafnyWriter writer, ITypeSymbol type, Counterpart counterpart, Location location)
    {
        if (TypeRules.IsFuncType(type))
            WriteTypeList(writer, "(", [type], ")", counterpart, location);
        else
            WriteType(writer, type, counterpart, location);
    }

    private void WriteTypeList(DafnyWriter writer, string open, List<ITypeSymbol> typeList, string close, Counterpart counterpart, Location location)
    {
        writer.Write(open, counterpart);

        for (int i = 0; i < typeList.Count; i++)
        {
            if (i > 0)
            {
                writer.Write(",", counterpart);
                writer.WriteSpace();
            }

            WriteType(writer, typeList[i], counterpart, location);
        }

        writer.Write(close, counterpart);
    }
}
