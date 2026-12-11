namespace CSharpV.Cawd.Translation;

using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;

/// <content>
/// Translates types (see the Types section of the specification).
/// </content>
internal sealed partial class TranslationSession
{
    private const string FuncPrefix = "System.Func`";

    // The datatype of the values of float and double, whose subset types are float32 and float64, and which declares the members of System.Single and
    // System.Double (see the Floating Point section of the specification).
    private const string FloatValueName = "FloatValue";

    // The newtypes with fixed names of the exact rational and integer types of MpfrDotNet, which declare their members, recognized by their documentation
    // comment ID since their assembly is not part of .NET (see the Exact Rationals section of the framework specification).
    private static readonly ImmutableDictionary<string, string> ExternalValueTypeNameTable = new Dictionary<string, string>
    {
        ["T:MpirDotNet.mpq_t"] = "rational",
        ["T:MpirDotNet.mpz_t"] = "integer",
    }.ToImmutableDictionary();

    private static readonly ImmutableDictionary<SpecialType, string> SpecialTypeNameTable = new Dictionary<SpecialType, string>
    {
        [SpecialType.System_Boolean] = "bool",
        [SpecialType.System_SByte] = "int8",
        [SpecialType.System_Byte] = "uint8",
        [SpecialType.System_Int16] = "int16",
        [SpecialType.System_UInt16] = "uint16",
        [SpecialType.System_Int32] = "int32",
        [SpecialType.System_UInt32] = "uint32",
        [SpecialType.System_Int64] = "int64",
        [SpecialType.System_UInt64] = "uint64",
        [SpecialType.System_Char] = "char16",
    }.ToImmutableDictionary();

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
            CheckStringTypeArguments(Level.TypeParameters, Level.TypeArguments, location);

        List<ITypeSymbol> ArgumentList = GetAllTypeArguments(type);

        if (ArgumentList.Count > 0)
            WriteTypeList(writer, "<", ArgumentList, ">", counterpart, location);
    }

    /// <summary>
    /// Gets the type arguments of a named type, preceded by those of its containing types, from the outermost.
    /// </summary>
    /// <param name="type">The named type.</param>
    /// <returns>The type arguments.</returns>
    public static List<ITypeSymbol> GetAllTypeArguments(INamedTypeSymbol type)
    {
        List<ITypeSymbol> ArgumentList = type.ContainingType is INamedTypeSymbol Containing ? GetAllTypeArguments(Containing) : [];
        ArgumentList.AddRange(type.TypeArguments);

        return ArgumentList;
    }

    private bool TryGetSpecialTypeName(ITypeSymbol type, Location location, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? name)
    {
        if (type.SpecialType is SpecialType.System_Single or SpecialType.System_Double)
        {
            name = type.SpecialType == SpecialType.System_Single ? "float32" : "float64";
            return true;
        }

        if (type.SpecialType == SpecialType.System_Decimal)
            throw UnsupportedException.Create(UnsupportedCode.DecimalType, "The type decimal is not supported.", location, type);

        if (type.SpecialType == SpecialType.System_Object)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedType, "The type object is not supported.", location, type);

        // nint and nuint have the size given by the options.
        name = type.SpecialType is SpecialType.System_IntPtr or SpecialType.System_UIntPtr
            ? $"{(type.SpecialType == SpecialType.System_UIntPtr ? "u" : string.Empty)}int{(options.NativeIntegerSize == NativeIntegerSize.Bits32 ? "32" : "64")}"
            : SpecialTypeNameTable.GetValueOrDefault(type.SpecialType);

        return name is not null;
    }

    private void WriteArrayType(DafnyWriter writer, IArrayTypeSymbol type, Counterpart counterpart, Location location)
    {
        if (type.Rank != 1)
            throw UnsupportedException.Create(UnsupportedCode.MultidimensionalArray, $"The multidimensional array type {type.ToDisplayString()} is not supported.", location);

        writer.Write("array", counterpart);

        if (CanBeNull(type))
            writer.Write("?", counterpart);

        WriteTypeList(writer, "<", [type.ElementType], ">", counterpart, location);
    }

    private void WriteTypeParameterType(DafnyWriter writer, ITypeParameterSymbol type, Counterpart counterpart, Location location)
    {
        if (TryWriteSubstitutedTypeParameter(writer, type, counterpart, location))
            return;

        if (type.NullableAnnotation != NullableAnnotation.Annotated)
            writer.Write(GetTypeParameterName(type, location), counterpart);
        else if (!TryWriteNullableForm(writer, type, counterpart, location))
            throw UnsupportedException.Create(UnsupportedCode.NullableTypeParameter, $"The nullable type parameter {type.ToDisplayString()} is not supported.", location);
    }

    private void WriteNamedType(DafnyWriter writer, INamedTypeSymbol type, Counterpart counterpart, Location location)
    {
        if (IsExternalValueType(type))
        {
            WriteExternalValueType(writer, type, counterpart, location);
            return;
        }

        if (IsTaskType(type))
            throw UnsupportedException.Create(UnsupportedCode.AsynchronousCode, $"The task type {type.ToDisplayString()} is only supported as the return type of a method, or as the type of a task variable.", location);

        if (type.IsTupleType)
            WriteTupleType(writer, type, counterpart, location);
        else if (type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
            WriteNullableValueType(writer, type, counterpart, location);
        else if (IsFuncType(type))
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
        bool IsSupported = IsIntegerType(Underlying) ||
                           Underlying.SpecialType is SpecialType.System_Boolean or SpecialType.System_Char ||
                           Underlying.TypeKind == TypeKind.Enum ||
                           Underlying.IsTupleType ||
                           (Underlying.TypeKind == TypeKind.Struct && Underlying.IsReadOnly);

        if (!IsSupported)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedType, $"The nullable value type {type.ToDisplayString()} is not supported.", location, type);

        writer.Write("Nullable", counterpart);
        WriteTypeList(writer, "<", [Underlying], ">", counterpart, location);
    }

    // A closure type, a delegate type other than a Func type, is written as the trait of a class.
    private void WriteDeclaredOrClosureType(DafnyWriter writer, INamedTypeSymbol type, Counterpart counterpart, Location location)
    {
        if (IsClosureType(type))
            CheckClosureType(type, location);

        WriteDeclaredType(writer, type, counterpart, location);
    }

    private void WriteFunctionType(DafnyWriter writer, INamedTypeSymbol type, Counterpart counterpart, Location location)
    {
        if (CanBeNull(type))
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

    // A parameter type or a result type that is itself an arrow type is enclosed in parentheses.
    private void WriteArrowOperand(DafnyWriter writer, ITypeSymbol type, Counterpart counterpart, Location location)
    {
        if (IsFuncType(type))
            WriteTypeList(writer, "(", [type], ")", counterpart, location);
        else
            WriteType(writer, type, counterpart, location);
    }

    /// <summary>
    /// Writes the trait of a class, or the datatype of a structure, instead of the subset type of a type with invariants, as in an extends clause.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The type.</param>
    /// <param name="counterpart">The counterpart of the tokens.</param>
    /// <param name="location">The location for errors.</param>
    /// <exception cref="UnsupportedException">The type is not supported.</exception>
    private void WriteTraitType(DafnyWriter writer, ITypeSymbol type, Counterpart counterpart, Location location)
    {
        if (type is INamedTypeSymbol Named)
            WriteDeclaredType(writer, Named, counterpart, location, isTrait: true);
        else
            WriteType(writer, type, counterpart, location);
    }

    // A class or a structure with invariants, and a span, is its subset type, e_<<#name>>, or d_<<#name>> if it can be null, unless the trait itself is written.
    private void WriteDeclaredType(DafnyWriter writer, INamedTypeSymbol type, Counterpart counterpart, Location location, bool isTrait = false)
    {
        if (type.TypeKind == TypeKind.Error)
            throw UnsupportedException.Create(UnsupportedCode.UnsupportedType, $"The type {type.ToDisplayString()} is not supported.", location, type);

        IdentifierKind Kind = type.TypeKind == TypeKind.Enum ? IdentifierKind.Enum :
                              type.TypeKind == TypeKind.Interface ? IdentifierKind.Interface :
                              type.TypeKind == TypeKind.Struct ? IdentifierKind.Datatype :
                              IdentifierKind.Trait;

        CheckUnion(type, location);

        if (Kind == IdentifierKind.Datatype && !type.IsReadOnly)
            throw UnsupportedException.Create(UnsupportedCode.MutableStructure, $"The structure {type.ToDisplayString()} is not readonly.", location);

        RequireType(type);

        if (!isTrait && Kind is IdentifierKind.Trait or IdentifierKind.Datatype && (HasInvariants(type) || IsSpan(type)))
        {
            IdentifierKind SubsetKind = Kind == IdentifierKind.Trait && CanBeNull(type) ? IdentifierKind.NullableInvariantSubset : IdentifierKind.InvariantSubset;

            writer.Write(GetTypeName(type, SubsetKind, location), counterpart);
            WriteTypeArguments(writer, type, counterpart, location);
            return;
        }

        writer.Write(GetTypeName(type, Kind, location), counterpart);

        if (Kind is IdentifierKind.Trait or IdentifierKind.Interface && CanBeNull(type))
            writer.Write("?", counterpart);

        WriteTypeArguments(writer, type, counterpart, location);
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

    private string GetTypeParameterName(ITypeParameterSymbol typeParameter, Location location)
    {
        ITypeParameterSymbol Named = ToImplementationTypeParameter(typeParameter);

        return Identifiers.TryGetTypeParameterId(Named, framework, out string Id, out Unsupported Feature)
            ? GetName(IdentifierKind.TypeParameter, Id, Named.Name, location)
            : throw new UnsupportedException(Feature);
    }

    // A class or interface type can be null unless its annotation is NotAnnotated, which includes the types of a nullable-disabled context.
    private static bool CanBeNull(ITypeSymbol type)
        => type.NullableAnnotation != NullableAnnotation.NotAnnotated;

    private static bool IsIntegerType(ITypeSymbol type)
        => type.SpecialType is SpecialType.System_SByte or SpecialType.System_Byte or SpecialType.System_Int16 or SpecialType.System_UInt16 or
                               SpecialType.System_Int32 or SpecialType.System_UInt32 or SpecialType.System_Int64 or SpecialType.System_UInt64 or
                               SpecialType.System_IntPtr or SpecialType.System_UIntPtr;
}
