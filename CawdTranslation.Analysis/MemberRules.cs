namespace CSharpV.Cawd.Translation.Analysis;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using CSharpV.Cawd.Translation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Recognizes the members of .NET and MpfrDotNet that have their own translation.
/// </summary>
internal static class MemberRules
{
    /// <summary>
    /// The name of the property that gives the number of elements of an array, a span or a string.
    /// </summary>
    public const string LengthName = "Length";

    /// <summary>
    /// The name of the method that C# generates to copy a record.
    /// </summary>
    public const string RecordCloneName = "<Clone>$";

    private const string AssertName = "Assert";
    private const string DebugName = "System.Diagnostics.Debug";
    private const string EnumName = "System.Enum";
    private const string DisposeName = "Dispose";
    private const string ItemPrefix = "Item";

    // The alternatives suggested for the members of mpq_t and mpz_t that the framework doesn't declare, by name.
    private static readonly ImmutableDictionary<string, string> ExternalValueAlternativeTable = new Dictionary<string, string>
    {
        ["op_Division"] = "use Quotient(divisor, Rounding.TowardNegativeInfinity) with a positive divisor, since / truncates toward zero",
        ["op_Modulus"] = "use Remainder(divisor, Rounding.TowardNegativeInfinity) with a positive divisor, since % truncates toward zero",
        ["op_LeftShift"] = "multiply by a power of two",
        ["op_RightShift"] = "divide by a power of two",
        ["ToString"] = "the translation doesn't model the text of a value",
        ["Clone"] = "use the copy constructor",
        ["SetNumerator"] = "create a new instance, since an instance is modeled by its value",
        ["SetDenominator"] = "create a new instance, since an instance is modeled by its value",
        ["Canonicalize"] = "every value is already canonical",
        ["Swap"] = "swap the variables",
        ["Equals"] = "use Equals with an argument of the same type, or ==",
        ["CompareTo"] = "use CompareTo with an argument of a numeric type, mpq_t or mpz_t",
    }.ToImmutableDictionary();

    /// <summary>
    /// Gets whether a member is declared by <see cref="System.Array"/>.
    /// </summary>
    /// <param name="member">The member.</param>
    /// <returns><see langword="true"/> if the member is declared by <see cref="System.Array"/>; otherwise, <see langword="false"/>.</returns>
    public static bool IsArrayMember(ISymbol member)
        => member.ContainingType?.SpecialType == SpecialType.System_Array;

    /// <summary>
    /// Gets whether a method is <see cref="System.Enum.HasFlag"/>.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> if the method is <see cref="System.Enum.HasFlag"/>; otherwise, <see langword="false"/>.</returns>
    public static bool IsHasFlag(IMethodSymbol method)
        => method.Name == nameof(Enum.HasFlag) && AttributeRules.GetFullName(method.ContainingType) == EnumName;

    /// <summary>
    /// Gets whether a method is one of the overloads of <c>Enum.IsDefined</c>.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> if the method is <c>Enum.IsDefined</c>; otherwise, <see langword="false"/>.</returns>
    public static bool IsEnumIsDefined(IMethodSymbol method)
        => method.Name == nameof(Enum.IsDefined) && AttributeRules.GetFullName(method.ContainingType) == EnumName;

    /// <summary>
    /// Gets whether a member is declared by <see cref="System.Nullable{T}"/>.
    /// </summary>
    /// <param name="member">The member.</param>
    /// <returns><see langword="true"/> if the member is declared by <see cref="System.Nullable{T}"/>; otherwise, <see langword="false"/>.</returns>
    public static bool IsNullableMember(ISymbol member)
        => member.ContainingType?.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;

    /// <summary>
    /// Gets whether a method is the <c>Invoke</c> method of a <c>Func</c> delegate type.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> if the method invokes a <c>Func</c>; otherwise, <see langword="false"/>.</returns>
    public static bool IsFunctionInvoke(IMethodSymbol method)
        => method.MethodKind == MethodKind.DelegateInvoke && TypeRules.IsFuncType(method.ContainingType);

    /// <summary>
    /// Gets whether a field is an element of a tuple.
    /// </summary>
    /// <param name="field">The field.</param>
    /// <returns><see langword="true"/> if the field is an element of a tuple; otherwise, <see langword="false"/>.</returns>
    public static bool IsTupleElement(IFieldSymbol field)
        => field.ContainingType.IsTupleType;

    /// <summary>
    /// Gets the position of an element in its tuple, from 0.
    /// </summary>
    /// <param name="field">The field.</param>
    /// <remarks>
    /// The position of an element in its tuple, from 0, given by the name ItemN of the field that corresponds to it.
    /// </remarks>
    public static int GetTupleIndex(IFieldSymbol field)
    {
        IFieldSymbol Item = field.CorrespondingTupleField ?? field;

        return int.Parse(Item.Name[ItemPrefix.Length..], CultureInfo.InvariantCulture) - 1;
    }

    /// <summary>
    /// Gets whether a property is the indexer of a writable span.
    /// </summary>
    /// <param name="property">The property.</param>
    /// <returns><see langword="true"/> if the property is the indexer of a writable span; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// The indexer of a writable span, whose element is written with SetItem.
    /// </remarks>
    public static bool IsWritableSpanElement(IPropertySymbol property)
        => property.IsIndexer && TypeRules.IsWritableSpan(property.ContainingType);

    /// <summary>
    /// Gets whether a method is one of the overloads of <c>Debug.Assert</c>.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> if the method is <c>Debug.Assert</c>; otherwise, <see langword="false"/>.</returns>
    public static bool IsDebugAssert(IMethodSymbol method)
        => method.Name == AssertName && AttributeRules.GetFullName(method.ContainingType) == DebugName;

    /// <summary>
    /// Gets whether a method is the <c>Equals</c> method of a record with a source, for the type of the record.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> if the method compares two values of the record; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// Equals(&lt;&lt;record&gt;&gt;) of a record of the compilation, generated or declared, is translated as its equality function.
    /// </remarks>
    public static bool IsRecordEqualsCall(IMethodSymbol method)
        => method.ContainingType is { IsRecord: true } Record &&
           !Record.DeclaringSyntaxReferences.IsEmpty &&
           method.Name == nameof(Equals) &&
           method.Parameters.Length == 1 &&
           method.Parameters[0].Type.Equals(Record, SymbolEqualityComparer.Default);

    /// <summary>
    /// Gets whether a method is the one that C# generates to copy a record.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> if the method copies a record; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// The clone method of a class record, which C# calls for a with expression, with a name that cannot be referenced in C#.
    /// </remarks>
    public static bool IsRecordClone(IMethodSymbol method)
        => method is { MethodKind: MethodKind.Ordinary, Name: RecordCloneName, Parameters.IsEmpty: true, ContainingType: { IsRecord: true, TypeKind: TypeKind.Class } };

    /// <summary>
    /// Gets whether a method is declared by one of the exact rational and integer types of MpfrDotNet.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> if the method is declared by one of these types; otherwise, <see langword="false"/>.</returns>
    public static bool IsExternalValueMember(IMethodSymbol method)
        => TypeRules.IsExternalValueType(method.ContainingType);

    /// <summary>
    /// Gets whether a call disposes of an exact rational or integer.
    /// </summary>
    /// <param name="invocation">The call.</param>
    /// <returns><see langword="true"/> if the call disposes of such a value; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// Dispose() on mpq_t or mpz_t has no effect: an instance is modeled by its value, which remains available.
    /// </remarks>
    public static bool IsExternalValueDispose(IInvocationOperation invocation)
        => invocation.TargetMethod is { Name: DisposeName, Parameters.IsEmpty: true } && TypeRules.IsExternalValueType(invocation.TargetMethod.ContainingType);

    /// <summary>
    /// Gets whether an exact rational or integer is created from a string.
    /// </summary>
    /// <param name="creation">The creation.</param>
    /// <returns><see langword="true"/> if the value is created from a string; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// A creation of mpq_t or mpz_t from a string, translated to the constant value of the text.
    /// </remarks>
    public static bool IsExternalValueStringCreation(IObjectCreationOperation creation)
        => TypeRules.IsExternalValueType(creation.Type) && creation.Constructor is IMethodSymbol { Parameters: [{ Type.SpecialType: SpecialType.System_String }, ..] };

    /// <summary>
    /// Creates the exception reported for a member of an exact rational or integer type that is not supported.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="location">The location reported if the code is not supported.</param>
    /// <returns>The exception, whose message gives an alternative if there is one.</returns>
    /// <remarks>
    /// A member of mpq_t or mpz_t that the framework doesn't declare, such as the members that modify an instance.
    /// </remarks>
    public static UnsupportedException CreateExternalValueMemberException(IMethodSymbol method, Location location)
    {
        string Detail = ExternalValueAlternativeTable.TryGetValue(method.Name, out string? Alternative)
            ? $"The member {method.ToDisplayString()} is not supported: {Alternative}."
            : $"The member {method.ToDisplayString()} is not supported: the CAWD framework doesn't declare it.";

        return UnsupportedException.Create(UnsupportedCode.RationalMember, Detail, location, method);
    }
}
