namespace CSharpV.Cawd.Translation.Analysis;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;

/// <summary>
/// Answers the questions of the translation about types that depend only on the types themselves.
/// </summary>
internal static class TypeRules
{
    // The namespaces of the collections that contain their elements.
    private static readonly string[] ContainerNamespaces = ["System.Collections.Generic", "System.Collections.Immutable", "System.Collections.Concurrent"];

    /// <summary>
    /// The full name of <see cref="System.ArgumentException"/>.
    /// </summary>
    public const string ArgumentExceptionName = "System.ArgumentException";

    /// <summary>
    /// The name of the datatype of the values of <see langword="float"/> and <see langword="double"/>.
    /// </summary>
    /// <remarks>
    /// The datatype of the values of float and double, whose subset types are float32 and float64, and which declares the members of System.Single and
    /// System.Double (see the Floating Point section of the specification).
    /// </remarks>
    public const string FloatValueName = "FloatValue";

    /// <summary>
    /// The documentation comment ID of <see cref="System.ReadOnlySpan{T}"/>.
    /// </summary>
    public const string ReadOnlySpanId = "T:System.ReadOnlySpan`1";

    /// <summary>
    /// The documentation comment ID of <see cref="System.Collections.Immutable.ImmutableArray{T}"/>.
    /// </summary>
    public const string ImmutableArrayId = "T:System.Collections.Immutable.ImmutableArray`1";

    /// <summary>
    /// The documentation comment ID of <see cref="System.Span{T}"/>.
    /// </summary>
    public const string WritableSpanId = "T:System.Span`1";

    private const string TaskNamespace = "System.Threading.Tasks";
    private const string FlagsAttributeName = "System.FlagsAttribute";
    private const string MpfrDotNetName = "MpfrDotNet";
    private const string FuncPrefix = "System.Func`";

    /// <summary>
    /// The names of the newtypes of the exact rational and integer types of MpfrDotNet, by documentation comment ID.
    /// </summary>
    /// <remarks>
    /// The newtypes with fixed names of the exact rational and integer types of MpfrDotNet, which declare their members, recognized by their documentation
    /// comment ID since their assembly is not part of .NET (see the Exact Rationals section of the framework specification).
    /// </remarks>
    public static readonly ImmutableDictionary<string, string> ExternalValueTypeNameTable = new Dictionary<string, string>
    {
        ["T:MpirDotNet.mpq_t"] = "rational",
        ["T:MpirDotNet.mpz_t"] = "integer",
    }.ToImmutableDictionary();

    /// <summary>
    /// The names of the Dafny types of the special types of C#.
    /// </summary>
    public static readonly ImmutableDictionary<SpecialType, string> SpecialTypeNameTable = new Dictionary<SpecialType, string>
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
        [SpecialType.System_Decimal] = "decimal128",
    }.ToImmutableDictionary();

    /// <summary>
    /// Gets whether a value of a type can be <see langword="null"/>, according to its nullable annotation.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type is not annotated as not nullable; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// A class or interface type can be null unless its annotation is NotAnnotated, which includes the types of a nullable-disabled context.
    /// </remarks>
    public static bool CanBeNull(ITypeSymbol type)
        => type.NullableAnnotation != NullableAnnotation.NotAnnotated;

    /// <summary>
    /// Gets whether a type is a reference type or a type parameter whose values are never <see langword="null"/>.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type is not a value type and cannot be <see langword="null"/>; otherwise, <see langword="false"/>.</returns>
    public static bool IsNeverNull(ITypeSymbol type)
        => !type.IsValueType && !CanBeNull(type);

    /// <summary>
    /// Gets whether a type is an integer type, including the native integer types.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type is an integer type; otherwise, <see langword="false"/>.</returns>
    public static bool IsIntegerType(ITypeSymbol type)
        => type.SpecialType is SpecialType.System_SByte or SpecialType.System_Byte or SpecialType.System_Int16 or SpecialType.System_UInt16 or
                               SpecialType.System_Int32 or SpecialType.System_UInt32 or SpecialType.System_Int64 or SpecialType.System_UInt64 or
                               SpecialType.System_IntPtr or SpecialType.System_UIntPtr;

    /// <summary>
    /// Gets whether a type is an integer type or <see langword="char"/>.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type is an integer type or <see langword="char"/>; otherwise, <see langword="false"/>.</returns>
    public static bool IsNumericSource(ITypeSymbol type)
        => IsIntegerType(type) || type.SpecialType == SpecialType.System_Char;

    /// <summary>
    /// Gets whether a type can be the operand or the result of a numeric cast.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type is an integer type, <see langword="char"/> or an enum; otherwise, <see langword="false"/>.</returns>
    public static bool IsCastType(ITypeSymbol type)
        => IsIntegerType(type) || type.SpecialType == SpecialType.System_Char || type.TypeKind == TypeKind.Enum;

    /// <summary>
    /// Gets whether a type is a floating-point type.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type is <see langword="float"/> or <see langword="double"/>; otherwise, <see langword="false"/>.</returns>
    public static bool IsFloatType(ITypeSymbol? type)
        => type?.SpecialType is SpecialType.System_Single or SpecialType.System_Double;

    /// <summary>
    /// Gets whether a type is <see langword="decimal"/>.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type is <see langword="decimal"/>; otherwise, <see langword="false"/>.</returns>
    public static bool IsDecimalType(ITypeSymbol? type)
        => type?.SpecialType == SpecialType.System_Decimal;

    /// <summary>
    /// Gets the size of a floating-point type, in bits, used as a suffix in the names of the functions of the framework.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The text <c>32</c> or <c>64</c>.</returns>
    public static string GetFloatSize(ITypeSymbol type)
        => type.SpecialType == SpecialType.System_Single ? "32" : "64";

    /// <summary>
    /// Gets whether a type is an enum with the <see cref="System.FlagsAttribute"/> attribute.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type is an enum with the attribute; otherwise, <see langword="false"/>.</returns>
    public static bool IsFlagsEnum(ITypeSymbol type)
        => type is INamedTypeSymbol { TypeKind: TypeKind.Enum } Enum && Enum.GetAttributes().Any(p => p.AttributeClass is INamedTypeSymbol Class && AttributeRules.GetFullName(Class) == FlagsAttributeName);

    /// <summary>
    /// Gets whether the values of a type are compared with the equality of Dafny.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type is an integer type, a floating-point type, <see langword="decimal"/>, <see langword="bool"/>, <see langword="char"/> or an enum; otherwise, <see langword="false"/>.</returns>
    public static bool IsSimpleEquality(INamedTypeSymbol type)
        => IsIntegerType(type) || IsFloatType(type) || IsDecimalType(type) || type.SpecialType is SpecialType.System_Boolean or SpecialType.System_Char || type.TypeKind == TypeKind.Enum;

    /// <summary>
    /// Gets whether a type is <c>mpq_t</c> or <c>mpz_t</c> of MpfrDotNet, recognized by its documentation comment ID and the name of its assembly.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type is <c>mpq_t</c> or <c>mpz_t</c>, nullable or not; otherwise, <see langword="false"/>.</returns>
    public static bool IsExternalValueType([NotNullWhen(true)] ITypeSymbol? type)
        => type is INamedTypeSymbol { ContainingAssembly.Name: MpfrDotNetName } Named && ExternalValueTypeNameTable.ContainsKey(Identifiers.GetTypeId(Named));

    /// <summary>
    /// Gets whether a type is a nullable value type.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type is a nullable value type; otherwise, <see langword="false"/>.</returns>
    public static bool IsNullableValueType(ITypeSymbol? type)
        => type?.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;

    /// <summary>
    /// Gets the underlying type of a nullable value type.
    /// </summary>
    /// <param name="type">The nullable value type.</param>
    public static ITypeSymbol GetNullableUnderlyingType(ITypeSymbol type)
        => ((INamedTypeSymbol)type).TypeArguments[0];

    /// <summary>
    /// Gets whether a type is the nullable value type of another type.
    /// </summary>
    /// <param name="inputType">The type.</param>
    /// <param name="underlyingType">The other type.</param>
    /// <returns><see langword="true"/> if <paramref name="inputType"/> is the nullable value type of <paramref name="underlyingType"/>; otherwise, <see langword="false"/>.</returns>
    public static bool IsNullableOf(ITypeSymbol inputType, ITypeSymbol underlyingType)
        => inputType is INamedTypeSymbol Nullable && Nullable.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T && Nullable.TypeArguments[0].Equals(underlyingType, SymbolEqualityComparer.Default);

    /// <summary>
    /// Gets whether two types are the same, except for the names of the elements of their tuple types, at any depth, which Dafny tuples don't have.
    /// </summary>
    /// <param name="inputType">The type.</param>
    /// <param name="otherType">The other type.</param>
    /// <returns><see langword="true"/> if the types only differ in these names, or don't differ; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// A tuple literal conversion such as that of (string.Empty, 0), whose first element is named Empty, to (string Name, int Count) only changes the names.
    /// </remarks>
    public static bool IsSameIgnoringTupleNames(ITypeSymbol inputType, ITypeSymbol otherType)
        => inputType.Equals(otherType, SymbolEqualityComparer.Default) ||
           (inputType, otherType) switch
           {
               (INamedTypeSymbol { IsTupleType: true } InputTuple, INamedTypeSymbol { IsTupleType: true } OtherTuple)
                   => InputTuple.TupleElements.Length == OtherTuple.TupleElements.Length &&
                      InputTuple.TupleElements.Zip(OtherTuple.TupleElements, (p, q) => IsSameIgnoringTupleNames(p.Type, q.Type)).All(p => p),
               (INamedTypeSymbol { IsGenericType: true } InputGeneric, INamedTypeSymbol { IsGenericType: true } OtherGeneric)
                   => InputGeneric.OriginalDefinition.Equals(OtherGeneric.OriginalDefinition, SymbolEqualityComparer.Default) &&
                      InputGeneric.TypeArguments.Zip(OtherGeneric.TypeArguments, IsSameIgnoringTupleNames).All(p => p),
               (IArrayTypeSymbol InputArray, IArrayTypeSymbol OtherArray)
                   => InputArray.Rank == OtherArray.Rank && IsSameIgnoringTupleNames(InputArray.ElementType, OtherArray.ElementType),
               _ => false,
           };

    /// <summary>
    /// Gets whether a type is one of the <c>Func</c> delegate types.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type is a <c>Func</c> delegate type; otherwise, <see langword="false"/>.</returns>
    public static bool IsFuncType(ITypeSymbol? type)
        => type is INamedTypeSymbol { TypeKind: TypeKind.Delegate } Named && AttributeRules.GetFullName(Named.OriginalDefinition).StartsWith(FuncPrefix, StringComparison.Ordinal);

    /// <summary>
    /// Gets whether a type is a closure type: a delegate type other than a <c>Func</c> type, whose values are closures.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type is a closure type; otherwise, <see langword="false"/>.</returns>
    public static bool IsClosureType(ITypeSymbol? type)
        => type is INamedTypeSymbol { TypeKind: TypeKind.Delegate } && !IsFuncType(type);

    /// <summary>
    /// Gets whether a type is a task type: <c>Task</c>, <c>Task&lt;TResult&gt;</c>, <c>ValueTask</c> or <c>ValueTask&lt;TResult&gt;</c>.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type is a task type; otherwise, <see langword="false"/>.</returns>
    public static bool IsTaskType(ITypeSymbol? type)
        => type is INamedTypeSymbol { Name: "Task" or "ValueTask", Arity: <= 1 } Named &&
           Named.ContainingType is null &&
           Named.ContainingNamespace.ToDisplayString() == TaskNamespace;

    /// <summary>
    /// Gets the result type of a method: the type argument of <c>Task&lt;TResult&gt;</c> or <c>ValueTask&lt;TResult&gt;</c>, none for <see langword="void"/>, <c>Task</c> and <c>ValueTask</c>, and the return type otherwise. A property accessor of a task type keeps its return type, which is not supported.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns>The result type, or <see langword="null"/> if the method has none.</returns>
    public static ITypeSymbol? GetResultType(IMethodSymbol method)
        => method.ReturnsVoid ? null : IsTaskType(method.ReturnType) && method.MethodKind is MethodKind.Ordinary or MethodKind.LocalFunction ? GetTaskResultType(method.ReturnType) : method.ReturnType;

    /// <summary>
    /// Gets the type of the result of a task.
    /// </summary>
    /// <param name="taskType">The type of the task.</param>
    /// <returns>The type, or <see langword="null"/> if the task has no result.</returns>
    public static ITypeSymbol? GetTaskResultType(ITypeSymbol? taskType)
        => taskType is INamedTypeSymbol { TypeArguments: [ITypeSymbol Result] } ? Result : null;

    /// <summary>
    /// Gets the type of the values that the <see langword="return"/> statements of a method give.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns>The type, the result type of the task for an async method, or <see langword="null"/> if an async method has no result.</returns>
    public static ITypeSymbol? GetReturnValueType(IMethodSymbol method)
        => method.IsAsync ? GetResultType(method) : method.ReturnType;

    /// <summary>
    /// Gets whether a type is <see cref="System.ReadOnlySpan{T}"/>, with any type argument.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type is a read-only span; otherwise, <see langword="false"/>.</returns>
    public static bool IsReadOnlySpan(ITypeSymbol? type)
        => type is INamedTypeSymbol Named && Named.OriginalDefinition.GetDocumentationCommentId() == ReadOnlySpanId;

    /// <summary>
    /// Gets whether a type is <see cref="System.Span{T}"/>, with any type argument.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type is a writable span; otherwise, <see langword="false"/>.</returns>
    public static bool IsWritableSpan(ITypeSymbol? type)
        => type is INamedTypeSymbol Named && Named.OriginalDefinition.GetDocumentationCommentId() == WritableSpanId;

    /// <summary>
    /// Gets whether a type is a span, read-only or writable.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type is a span; otherwise, <see langword="false"/>.</returns>
    public static bool IsSpan(ITypeSymbol? type)
        => IsReadOnlySpan(type) || IsWritableSpan(type);

    /// <summary>
    /// Gets whether a type is supported as the type of a <see langword="params"/> parameter.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type is an array with one dimension or a read-only span; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// A params parameter is supported for a single-dimensional array and for a read-only span. The arguments of a params Span&lt;T&gt; parameter would be a new buffer.
    /// </remarks>
    public static bool IsSupportedParamsType(ITypeSymbol type)
        => type is IArrayTypeSymbol { Rank: 1 } || IsReadOnlySpan(type);

    /// <summary>
    /// Gets whether a type is an array, or a collection of .NET that contains its elements.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type contains its elements; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// The interfaces, and the collections of other namespaces, such as <c>Collection&lt;T&gt;</c>, can be a view of a list.
    /// </remarks>
    public static bool IsContainer(ITypeSymbol type)
        => type is IArrayTypeSymbol || (type.TypeKind != TypeKind.Interface && type.DeclaringSyntaxReferences.IsEmpty && ContainerNamespaces.Contains(type.ContainingNamespace?.ToDisplayString()));

    /// <summary>
    /// Gets the type of the elements of a type that can be enumerated.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The type of the elements, or <see langword="null"/> if the type doesn't implement <see cref="IEnumerable{T}"/>.</returns>
    public static ITypeSymbol? GetEnumerableElementType(ITypeSymbol type)
    {
        if (type is IArrayTypeSymbol Array)
            return Array.ElementType;

        IEnumerable<INamedTypeSymbol> CandidateList = type is INamedTypeSymbol Named ? [Named, .. type.AllInterfaces] : type.AllInterfaces;

        return CandidateList.FirstOrDefault(p => p.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T)?.TypeArguments[0];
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

    /// <summary>
    /// Gets the type parameters of a type, after those of the types that contain it.
    /// </summary>
    /// <param name="type">The type.</param>
    public static List<ITypeParameterSymbol> GetAllTypeParameters(INamedTypeSymbol type)
    {
        List<ITypeParameterSymbol> ParameterList = type.ContainingType is INamedTypeSymbol Containing ? GetAllTypeParameters(Containing) : [];
        ParameterList.AddRange(type.TypeParameters);

        return ParameterList;
    }

    /// <summary>
    /// Gets the bases of a type in .NET: its base classes, from the nearest, and all its interfaces.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The base classes and the interfaces, as types constructed with the type parameters of the type.</returns>
    public static List<INamedTypeSymbol> GetNetBases(INamedTypeSymbol type)
    {
        List<INamedTypeSymbol> BaseList = [];

        for (INamedTypeSymbol? Base = type.BaseType; Base is not null; Base = Base.BaseType)
            BaseList.Add(Base);

        BaseList.AddRange(type.AllInterfaces);
        return BaseList;
    }

    /// <summary>
    /// Gets whether a type is another type, one of its base classes or one of its interfaces.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="other">The other type.</param>
    /// <returns><see langword="true"/> if <paramref name="type"/> is <paramref name="other"/> or one of its bases; otherwise, <see langword="false"/>.</returns>
    public static bool IsSameOrBase(ITypeSymbol type, ITypeSymbol other)
        => other.Equals(type, SymbolEqualityComparer.Default) ||
           (other.BaseType is INamedTypeSymbol Base && IsSameOrBase(type, Base)) ||
           other.AllInterfaces.Contains(type, SymbolEqualityComparer.Default);

    /// <summary>
    /// Gets whether a type is <see cref="System.ArgumentException"/> or derives from it.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type is <see cref="System.ArgumentException"/> or derives from it; otherwise, <see langword="false"/>.</returns>
    public static bool IsArgumentException(ITypeSymbol? type)
    {
        for (ITypeSymbol? Type = type; Type is not null; Type = Type.BaseType)
            if (Type is INamedTypeSymbol Named && AttributeRules.GetFullName(Named) == ArgumentExceptionName)
                return true;

        return false;
    }
}
